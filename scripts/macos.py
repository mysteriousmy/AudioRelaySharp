"""Assemble and sign the universal macOS bundle without touching any user identities by default."""
from __future__ import annotations

import hashlib
import plistlib
import shutil
import struct
import subprocess
import sys
from pathlib import Path

import native_opus

BUNDLE = "AudioRelaySharp.app"
IDENTIFIER = "org.audiorelaysharp.app"
EXECUTABLE = "AudioRelaySharp"
MAC_PRIVACY = {
    "NSMicrophoneUsageDescription": "Send the selected microphone to an approved device.",
    "NSAudioCaptureUsageDescription": "Share system audio with approved devices without recording the screen.",
    "NSLocalNetworkUsageDescription": "Discover and connect to nearby audio devices and serve the local web player.",
}
ZH_PRIVACY = {
    "NSMicrophoneUsageDescription": "将选定的麦克风声音发送给已确认的设备。",
    "NSAudioCaptureUsageDescription": "向已确认的设备共享系统播放声音，不录制屏幕。",
    "NSLocalNetworkUsageDescription": "发现并连接附近的音频设备，提供局域网浏览器播放服务。",
}


def executable(*names):
    for name in names:
        path = shutil.which(name)
        if path:
            return path
    raise SystemExit("Missing macOS packaging tool. Install " + " or ".join(names))


def bundle(folder: Path, arm: Path, x64: Path, icon: Path, version: str, minimum: str, identity: str | None):
    lipo = executable("lipo", "llvm-lipo")
    native = sys.platform == "darwin"
    if identity and not native:
        raise SystemExit("--mac-identity uses the macOS keychain and requires a Mac")
    signer = executable("codesign" if native else "rcodesign")
    contents = folder / BUNDLE / "Contents"
    resources = contents / "Resources"
    binary = contents / "MacOS" / EXECUTABLE
    binary.parent.mkdir(parents=True)
    resources.mkdir(parents=True, exist_ok=True)
    major, minor, patch = (int(part) for part in version.split("."))
    info = {
        "CFBundleName": EXECUTABLE,
        "CFBundleDisplayName": EXECUTABLE,
        "CFBundleExecutable": EXECUTABLE,
        "CFBundleIdentifier": IDENTIFIER,
        "CFBundleShortVersionString": version,
        "CFBundleVersion": str(major * 10000 + minor * 100 + patch),
        "CFBundlePackageType": "APPL",
        "CFBundleInfoDictionaryVersion": "6.0",
        "CFBundleDevelopmentRegion": "en",
        "CFBundleLocalizations": ["en", "zh-Hans"],
        "CFBundleSupportedPlatforms": ["MacOSX"],
        "CFBundleIconFile": icon.name,
        "LSMinimumSystemVersion": minimum,
        "NSPrincipalClass": "NSApplication",
        "NSHighResolutionCapable": True,
        **MAC_PRIVACY,
    }
    (contents / "Info.plist").write_bytes(plistlib.dumps(info))
    for lang, strings in (("zh-Hans", ZH_PRIVACY), ("en", MAC_PRIVACY)):
        directory = resources / (lang + ".lproj")
        directory.mkdir()
        (directory / "InfoPlist.strings").write_bytes(plistlib.dumps(strings))
    shutil.copyfile(icon, resources / icon.name)
    subprocess.run([lipo, "-create", x64 / EXECUTABLE, arm / EXECUTABLE, "-output", binary], check=True)
    binary.chmod(0o755)
    subprocess.run([lipo, binary, "-verify_arch", "x86_64", "arm64"], check=True)

    # Seal the finished bundle including Web, icon and localized privacy notices. No credentials, no upload.
    entitlements = folder.parent / "audio.entitlements"
    entitlements.write_bytes(plistlib.dumps({"com.apple.security.device.audio-input": True}))
    app = contents.parent
    if native:
        args = [signer, "--force", "--sign", identity or "-", "--entitlements", entitlements]
        if identity:
            args.extend(["--options", "runtime", "--timestamp"])
        subprocess.run([*args, app], check=True)
        subprocess.run([signer, "--verify", "--deep", "--strict", app], check=True)
    else:
        subprocess.run([signer, "sign", "--timestamp-url", "none", "--entitlements-xml-file",
                        entitlements, app], check=True)
        # rcodesign 0.29's verify expects a CMS certificate even on an ad-hoc signature.
        # Check the bundle seals directly. Gatekeeper trust is a separate macOS test.
        verify({p.relative_to(contents).as_posix(): p.read_bytes() for p in contents.rglob("*") if p.is_file()},
               version, minimum)
    if not identity:
        print("Local macOS preview only. Ad-hoc signed, without Developer ID or notarization.")


def check(valid, what):
    if not valid:
        raise SystemExit(f"Invalid macOS bundle ({what})")


def verify(files, version, minimum):
    """Verify both Mach-O slices and their signed resources. Does not assert publisher identity."""
    info = plistlib.loads(files["Info.plist"])
    check(info["CFBundleIdentifier"] == IDENTIFIER and info["CFBundleExecutable"] == EXECUTABLE and
          info["CFBundleShortVersionString"] == version and info["LSMinimumSystemVersion"] == minimum, "Info.plist")
    check(all(info.get(key) for key in MAC_PRIVACY), "permission descriptions")
    check(files["Resources/" + info["CFBundleIconFile"]].startswith(b"icns"), "app icon")
    for locale in ("en", "zh-Hans"):
        strings = plistlib.loads(files[f"Resources/{locale}.lproj/InfoPlist.strings"])
        check(all(strings.get(key) for key in MAC_PRIVACY), "localized permissions")
    manifest = files["_CodeSignature/CodeResources"]
    resources = plistlib.loads(manifest)["files2"]
    check(set(resources) == {k for k in files if k.startswith("Resources/")}, "resource list")
    for name, hashes in resources.items():
        check(hashlib.sha256(files[name]).digest() == hashes["hash2"], name)

    image = memoryview(files["MacOS/" + EXECUTABLE])
    check(struct.unpack_from(">II", image) == (0xcafebabe, 2), "universal header")
    arches = {0x01000007, 0x0100000c}  # x86_64, arm64
    for index in (0, 1):
        cpu, _, start, size, alignment = struct.unpack_from(">5I", image, 8 + index * 20)
        check(cpu in arches and alignment <= 20 and start % (1 << alignment) == 0, "architecture")
        arches.remove(cpu)
        code = image[start:start + size]
        native_opus.check_image(files["MacOS/" + EXECUTABLE], start, start + size)
        magic, target, _, kind, count = struct.unpack_from("<5I", code)
        check(len(code) == size and (magic, target, kind) == (0xfeedfacf, cpu, 2), "Mach-O executable")
        offset = 32
        signature = system = None
        for _ in range(count):
            cmd, length = struct.unpack_from("<II", code, offset)
            check(length >= 8 and offset + length <= size, "load command")
            if cmd == 0x1d:  # LC_CODE_SIGNATURE
                signature = struct.unpack_from("<II", code, offset + 8)
            if cmd == 0x32:  # LC_BUILD_VERSION
                system = struct.unpack_from("<II", code, offset + 8)
            offset += length
        major, minor = map(int, minimum.split("."))
        check(system == (1, (major << 16) | (minor << 8)), "macOS deployment target")
        check(signature is not None, "missing code signature")
        limit, length = signature
        signed = code[limit:limit + length]
        magic, total, count = struct.unpack_from(">3I", signed)
        check(magic == 0xfade0cc0 and total <= len(signed) and count <= 64, "signature header")
        slots = {}
        for i in range(count):
            slot, pos = struct.unpack_from(">II", signed, 12 + 8*i)
            length = struct.unpack_from(">I", signed, pos + 4)[0]
            check(pos + length <= total, "signature slot")
            slots[slot] = bytes(signed[pos:pos + length])
        check(plistlib.loads(slots[5][8:]) == {"com.apple.security.device.audio-input": True}, "entitlements")
        directory = slots[0]
        magic, _, _, _, hashes, ident, special, pages, end, width, algorithm, _, power = struct.unpack_from(
            ">9I4B", directory)
        check(magic == 0xfade0c02 and end == limit and (width, algorithm) == (32, 2) and
              12 <= power <= 16 and special >= 5, "SHA-256 code directory")
        check(directory[ident:].split(b"\0", 1)[0] == IDENTIFIER.encode(), "signed identifier")
        step = 1 << power
        check(pages == (limit + step - 1) // step, "code page count")
        for i in range(pages):
            digest = hashlib.sha256(code[i*step:min(limit, (i+1)*step)]).digest()
            check(digest == directory[hashes + i*width:hashes + (i+1)*width], f"code page {i}")
        for slot, payload in {1: files["Info.plist"], 2: slots[2], 3: manifest, 5: slots[5], 7: slots.get(7)}.items():
            if payload is not None:
                offset = hashes - slot*width
                check(hashlib.sha256(payload).digest() == directory[offset:offset+width], f"special slot {slot}")
