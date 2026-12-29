#!/usr/bin/env python3
"""Check a local package set against its hashes, expected assets and ABI."""
import argparse
import hashlib
import os
import re
import struct
import subprocess
import sys
import tarfile
import tempfile
import zipfile
from pathlib import Path, PurePosixPath

sys.dont_write_bytecode = True
import native_opus
import upx_pack
from release import (ANDROID_TARGETS, ARCH_PACKAGES, CABLE, CABLE_HASH, COMPATIBLE, DESKTOP_RIDS, EDITIONS,
                     MAC_MINIMUM, NAME, ROOT, VERSION, android_library, check_desktop_runtime, checksums, digest,
                     installers, macos, release_files, source_files)


def require(valid, message):
    if not valid:
        raise SystemExit(message)


def check_notice(data, name, source):
    require(data.get(name) == (ROOT / source).read_bytes(), f"Missing or outdated notice {name}")


def check_files(names):
    require(len(names) == len(set(names)), "Duplicate archive entries")
    for name in names:
        p = PurePosixPath(name)
        require(not p.is_absolute() and ".." not in p.parts and "\\" not in name and ":" not in name,
                f"Unexpected path {name}")
        require(not p.name.lower().endswith((".onnx", "_onnx.tar.gz", ".part")),
                f"Unexpected optional model or partial download {name}")
        require(p.suffix.lower() not in {".keystore", ".jks", ".pfx", ".cng", ".p12", ".key", ".pem", ".pdb", ".dbg"}
                and p.name not in {"settings.json", "instance.lock", ".env"}, f"Private or debug file {name}")


def check_windows_icons(exe, packed):
    # The Win32 shell uses the ICO resources in the PE. AwAUI creates both HWND
    # icons from a separate embedded bitmap when the application opens.
    require((ROOT / "assets/relay-128.png").read_bytes() in exe, "Missing or outdated window icon")
    ico = (ROOT / "assets/relay.ico").read_bytes()
    reserved, kind, count = struct.unpack_from("<HHH", ico)
    require((reserved, kind) == (0, 1) and 6 + count * 16 <= len(ico), "Invalid application icon")
    sizes = set()
    for index in range(count):
        width, height, length, start = struct.unpack_from("<BB6xII", ico, 6 + index * 16)
        require(width == height and length > 0 and start + length <= len(ico), "Invalid ICO image")
        require(ico[start:start + length] in packed, f"Missing or outdated {width or 256}px application icon")
        sizes.add(width or 256)
    require({16, 32, 256} <= sizes, "Incomplete application icon")


def check_pe(data, machine):
    require(data[:2] == b"MZ", "Missing Windows executable")
    offset = struct.unpack_from("<I", data, 0x3c)[0]
    require(data[offset:offset + 4] == b"PE\0\0", "Invalid PE signature")
    if machine:
        require(struct.unpack_from("<H", data, offset + 4)[0] == machine, "Wrong Windows CPU architecture")


def check_win7(exe):
    """Check the app's load-time imports. Optional WebRTC has its own prerequisites."""
    pe = struct.unpack_from("<I", exe, 0x3c)[0]
    opt = pe + 24
    require(struct.unpack_from("<H", exe, opt)[0] == 0x20b, "Expected PE32+")
    for field in (40, 48):
        require(struct.unpack_from("<HH", exe, opt + field) <= (6, 1), "PE requires a newer Windows version")
    count, = struct.unpack_from("<H", exe, pe + 6)
    sections = opt + struct.unpack_from("<H", exe, pe + 20)[0]

    def file_offset(rva):
        for pos in range(sections, sections + 40 * count, 40):
            address, size, start = struct.unpack_from("<III", exe, pos + 12)
            if address <= rva < address + size:
                return start + rva - address
        raise SystemExit(f"Invalid import RVA {rva:#x}")

    imports, size = struct.unpack_from("<II", exe, opt + 120)
    start = file_offset(imports)
    libraries = set()
    for pos in range(start, start + size, 20):
        name_rva, = struct.unpack_from("<I", exe, pos + 12)
        if not name_rva:
            break
        index = file_offset(name_rva)
        libraries.add(exe[index:exe.index(b"\0", index)].decode("ascii").lower())
    forbidden = sorted(name for name in libraries if name.startswith(("api-ms-win-", "ext-ms-win-",
                       "ucrtbase", "vcruntime", "msvcp14")))
    require("msvcrt.dll" in libraries and not forbidden,
            f"Unexpected Win7 imports {sorted(libraries)}. Build win-x64 with MSVC or xwin.")


def check_glibc(data):
    # Look at the version needs recorded by the ELF linker. Plain strings can
    # also occur in NativeAOT metadata and in optional library probes.
    with tempfile.TemporaryDirectory() as tmp:
        path = Path(tmp) / "AudioRelaySharp"
        path.write_bytes(data)
        info = subprocess.check_output(["readelf", "-WV", path], text=True, env={**os.environ, "LC_ALL": "C"})
    versions = [tuple(map(int, s.split("."))) for s in re.findall(r"Name: GLIBC_([0-9.]+)\b", info)]
    require(versions and "GLIBC_PRIVATE" not in info and max(versions) <= (2, 27),
            f"Expected glibc <= 2.27, found {sorted(set(versions))}")


def check_elf(data, arch):
    if arch == "arm":
        require(len(data) >= 52 and data.startswith(b"\x7fELF\x01\x01"), "Expected little-endian ELF32")
    else:
        require(len(data) >= 64 and data.startswith(b"\x7fELF\x02\x01"), "Expected little-endian ELF64")
    require(struct.unpack_from("<H", data, 18)[0] == {"arm": 40, "arm64": 183, "x64": 62}[arch],
            "Wrong ELF CPU architecture")


def check_android_library(data, arch):
    # zipalign checks offsets inside the APK. Android's loader also requires
    # every ELF PT_LOAD segment to be mappable on 16 KiB pages.
    check_elf(data, arch)
    require(struct.unpack_from("<H", data, 16)[0] == 3, "Expected an Android shared object")
    # p_flags follows p_type only in ELF64. Read p_type, p_offset, p_vaddr and p_align.
    if arch == "arm":
        table, = struct.unpack_from("<I", data, 28)
        stride, count = struct.unpack_from("<HH", data, 42)
        segment = struct.Struct("<III16xI")
    else:
        table, = struct.unpack_from("<Q", data, 32)
        stride, count = struct.unpack_from("<HH", data, 54)
        segment = struct.Struct("<I4xQQ24xQ")
    require(stride >= segment.size and table + stride * count <= len(data), "Invalid ELF program headers")
    pagesize = 16384
    found = False
    for index in range(count):
        kind, offset, address, alignment = segment.unpack_from(data, table + index * stride)
        if kind != 1:
            continue
        found = True
        require(alignment >= pagesize and (alignment & (alignment - 1)) == 0 and (address - offset) % alignment == 0,
                f"Android {arch} segment {index} is not aligned for 16 KiB pages")
    require(found, f"Android {arch} library has no loadable segments")


def check_linux_installer(path, arch, edition):
    """Extract only with host tools, including for foreign architectures."""
    with tempfile.TemporaryDirectory() as tmp:
        base = Path(tmp) / "root"
        if path.name in ARCH_PACKAGES:
            base.mkdir()
            subprocess.run(["bsdtar", "--no-same-owner", "-xf", path, "-C", base], check=True)
            info = (base / ".PKGINFO").read_text().splitlines()
            package = f"audiorelaysharp{edition}-bin"
            for field in (f"pkgname = {package}", f"pkgver = {VERSION}-1",
                          f"arch = {ARCH_PACKAGES[path.name][0]}"):
                require(field in info, f"Incorrect Arch package metadata, expected {field}")
            require(not (base / ".INSTALL").exists(), "Unexpected Arch install script")
            entry = base / "usr/bin/audiorelaysharp"
        elif path.suffix == ".deb":
            deps = subprocess.check_output(["dpkg-deb", "-f", path, "Depends"], text=True)
            for package in ("libc6 (>= 2.27)", "libssl1.1", "libicu60", "pulseaudio-utils", "libpulse0"):
                require(package in deps, f"Missing Debian dependency option {package}")
            for field, expected in [("Architecture", installers.DEB_ARCH[arch]), ("Package", "audiorelaysharp" + edition),
                                    ("Version", VERSION)]:
                actual = subprocess.check_output(["dpkg-deb", "-f", path, field], text=True).strip()
                require(actual == expected, f"Incorrect deb {field}: {actual}")
            if edition:
                for field in ("Conflicts", "Replaces"):
                    value = subprocess.check_output(["dpkg-deb", "-f", path, field], text=True)
                    require(value.strip() == "audiorelaysharp", f"Missing {field} for Compatible")
            subprocess.run(["dpkg-deb", "-x", path, base], check=True)
            entry = base / "usr/bin/audiorelaysharp"
        else:
            _, size, checksum = installers.RUNTIMES[arch]
            with path.open("rb") as source:
                runtime = source.read(size)
                check_elf(runtime, arch)
                require(hashlib.sha256(runtime).hexdigest() == checksum and source.read(4) == b"hsqs",
                        "Invalid AppImage runtime or SquashFS offset")
            subprocess.run(["unsquashfs", "-no-progress", "-offset", str(size), "-dest", base, path],
                           check=True, stdout=subprocess.DEVNULL)
            entry = base / "AppRun"
            require((base / ".DirIcon").is_file(), "Missing AppImage icon")
        folder = base / "usr/lib/audiorelaysharp"
        require(entry.resolve() == folder / "AudioRelaySharp" and entry.stat().st_mode & 0o111,
                "Invalid Linux launcher")
        cli = base / "usr/bin/audiorelaysharp-cli"
        require(cli.resolve() == folder / cli.name and cli.stat().st_mode & 0o111, "Invalid CLI launcher")
        desktop = base / "usr/share/applications/AudioRelaySharp.desktop"
        require(desktop.read_bytes() == (ROOT / "scripts/AudioRelaySharp.desktop").read_bytes(), "Invalid launcher")
        if path.suffix == ".AppImage":
            require((base / desktop.name).read_bytes() == desktop.read_bytes(), "Inconsistent AppImage launcher")
        actual = {p.relative_to(folder).as_posix(): digest(p) for p in folder.rglob("*") if p.is_file()}
        with tarfile.open(path.parent / f"{NAME}-linux-{arch}{edition}.tar.gz", "r:gz") as tar:
            expected = {i.name.split("/", 1)[1]: hashlib.sha256(tar.extractfile(i).read()).hexdigest()
                        for i in tar.getmembers() if i.isfile()}
        if path.name in ARCH_PACKAGES:
            # makepkg splits the app, documentation and licensing into separate /usr trees.
            docs = base / "usr/share/doc" / package
            icons = base / "usr/share/icons/hicolor"
            require(digest(icons / "scalable/apps/AudioRelaySharp.svg") == expected.pop("relay.svg"),
                    "Arch SVG icon mismatch")
            require(digest(icons / "128x128/apps/AudioRelaySharp.png") == expected["assets/relay-128.png"],
                    "Arch PNG icon mismatch")
            for name in list(expected):
                if name not in ("AudioRelaySharp", "audiorelaysharp-cli") and not name.startswith("Web/"):
                    require((docs / name).is_file() and digest(docs / name) == expected.pop(name),
                            f"Arch package mismatch for {name}")
        require(actual == expected, "Linux installer contents differ from the portable archive")


def verify(path, complete=False):
    if path.name in ARCH_PACKAGES:
        machine, edition = ARCH_PACKAGES[path.name]
        check_linux_installer(path, "arm64" if machine == "aarch64" else "x64", edition)
        return
    compatible = COMPATIBLE + "." in path.name or path.name.endswith(COMPATIBLE + "-setup.exe")
    arch = "arm64" if "-arm64" in path.name else "x64"
    if path.suffix in {".deb", ".AppImage"}:
        check_linux_installer(path, arch, COMPATIBLE if compatible else "")
        return
    if path.suffix == ".exe":
        # Inno's bootstrapper can be x86 on both platforms. Each native Windows
        # job installs and compares its payload with the matching ZIP.
        check_pe(path.read_bytes(), None)
        require(path.stat().st_size > 1000000, "Truncated Windows installer")
        return
    if path.suffix == ".dmg":
        with path.open("rb") as image:
            image.seek(-512, 2)
            require(image.read(4) == b"koly", "Invalid macOS UDIF image trailer")
        return
    prefix = path.name.removesuffix(".tar.gz").removesuffix(".zip") + "/"
    if path.name.endswith(".tar.gz"):
        with tarfile.open(path, "r:gz") as archive:
            items = archive.getmembers()
            require(all(i.isfile() or i.isdir() for i in items), "Unexpected link or special file")
            check_files([i.name for i in items])
            data = {i.name: archive.extractfile(i).read() for i in items if i.isfile()}
            for exe in (prefix + "audiorelaysharp-cli", prefix + "AudioRelaySharp"):
                require(archive.getmember(exe).mode & 0o111, "ELF is not executable")
                check_elf(data[exe], arch)
                original = upx_pack.inspect_image(data[exe])
                check_elf(original, arch)
                check_desktop_runtime(original, compatible)
                check_glibc(original)
            require((ROOT / "assets/relay-128.png").read_bytes() in original,
                    "Missing or outdated Linux window icon")
    else:
        with zipfile.ZipFile(path) as archive:
            check_files(archive.namelist())
            data = {n: archive.read(n) for n in archive.namelist() if not n.endswith("/")}
            if path.name.endswith("-osx-universal.zip"):
                contents = prefix + macos.BUNDLE + "/Contents/"
                for program in (macos.EXECUTABLE, macos.CLI):
                    exe = archive.getinfo(contents + "MacOS/" + program)
                    require((exe.external_attr >> 16) & 0o111, "Missing macOS executable bit")
                macos.verify({k.removeprefix(contents): v for k, v in data.items() if k.startswith(contents)},
                             VERSION, MAC_MINIMUM)
                for name in ("LICENSE", "THIRD_PARTY.md", "licenses/AudioRelaySharp-legacy-MIT.txt",
                             "licenses/AwAUI.txt", "licenses/Opus.txt"):
                    require(data[contents + "Resources/Notices/" + name] == data[prefix + name],
                            f"Missing or inconsistent macOS notice {name}")
                web_root = contents + "Resources/Web/"
                data.update({prefix + "Web/" + k.removeprefix(web_root): v for k, v in data.items()
                             if k.startswith(web_root)})
        if path.suffix == ".apk":
            target = path.stem.removeprefix(NAME + "-")
            require(target in ANDROID_TARGETS, f"Unexpected Android package {path.name}")
            binary = data[android_library(target, data)]
            check_android_library(binary, ANDROID_TARGETS[target])
            native_opus.check_image(binary)
            check_notice(data, "assets/licenses/AudioRelaySharp.txt", "LICENSE")
            check_notice(data, "assets/licenses/AudioRelaySharp-legacy-MIT.txt", "licenses/AudioRelaySharp-legacy-MIT.txt")
            return None
        if path.name.endswith("-source.zip"):
            expected = {prefix + f.relative_to(ROOT).as_posix() for f in source_files()}
            require(data.keys() == expected, "Source archive does not match this checkout's file list")
            for f in source_files():
                require(data[prefix + f.relative_to(ROOT).as_posix()] == f.read_bytes(), f"Outdated source {f}")
            return None
        if path.name.startswith(NAME + "-win-"):
            require(b'"%~dp0audiorelaysharp-cli.exe" %*' in data.get(prefix + "ars.cmd", b""),
                    "Missing terminal launcher")
            machine = 0xaa64 if arch == "arm64" else 0x8664
            check_pe(data[prefix+"datachannel.dll"], machine)
            for name in ("AudioRelaySharp.exe", "audiorelaysharp-cli.exe"):
                packed = data[prefix + name]
                check_pe(packed, machine)
                original = upx_pack.inspect_image(packed)
                check_pe(original, machine)
                check_desktop_runtime(original, compatible)
                if name == "AudioRelaySharp.exe":
                    check_windows_icons(original, packed)
                else:
                    native_opus.check_image(original)
                if arch == "x64" and (complete or path.with_name(path.stem + "-setup.exe").exists()):
                    check_win7(original)
            require(hashlib.sha256(data[prefix+"datachannel.dll"]).hexdigest() == installers.RTC_DLL[arch],
                    "Incorrect WebRTC library")
            if complete:
                require(prefix + CABLE in data, "Missing original VB-CABLE package")
            if prefix + CABLE in data:
                require(hashlib.sha256(data[prefix+CABLE]).hexdigest() == CABLE_HASH, "VB-CABLE ZIP changed")
                require(prefix+"VB-CABLE.md" in data, "Missing VB-Audio notice")
    for name in ("LICENSE", "licenses/AudioRelaySharp-legacy-MIT.txt"):
        check_notice(data, prefix + name, name)
    check_notice(data, prefix + "Web/AudioRelaySharp-LICENSE.txt", "LICENSE")
    check_notice(data, prefix + "Web/AudioRelaySharp-legacy-MIT.txt", "licenses/AudioRelaySharp-legacy-MIT.txt")
    for name in ["README.md", "README.zh-CN.md", "THIRD_PARTY.md", "licenses/AwAUI.txt",
                 "Web/index.html", "Web/processor.js", "Web/audio.js", "Web/transport.js",
                 "licenses/Opus.txt", "Web/opus.js", "Web/opus.wasm"]:
        require(prefix+name in data, f"Missing {name}")
    for asset in (ROOT / "src/Browser/wwwroot").iterdir():
        if asset.is_file():
            require(data.get(prefix+"Web/"+asset.name) == asset.read_bytes(),
                    f"Missing or outdated Web asset {asset.name}")
    framework = prefix + "Web/_framework/"
    boot = data[framework + "dotnet.js"]
    modules = [n for n in data if n.startswith(framework) and n.endswith(".wasm")]
    require(sum(n.startswith(framework + "dotnet.native") for n in modules) == 1, "Expected one WebAssembly runtime")
    for name in modules:
        require(data[name].startswith(b"\x00asm") and name.removeprefix(framework).encode() in boot,
                f"Broken or stale WebAssembly module {name}")
    return {n.removeprefix(prefix): hashlib.sha256(body).digest() for n, body in data.items()
            if n.startswith(prefix + "Web/")}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", nargs="?", type=Path, default=ROOT / "artifacts/release")
    parser.add_argument("--complete", action="store_true", help="Require exactly one full version for GitHub")
    parser.add_argument("--index", action="store_true", help="Generate a manifest after collecting CI artifacts")
    args = parser.parse_args()
    directory = args.directory
    if args.complete:
        suffixes = {"web.zip", "source.zip", "osx-universal.zip", "osx-universal.dmg"}
        suffixes.update(f"{target}.apk" for target in ANDROID_TARGETS)
        for rid in DESKTOP_RIDS:
            endings = (".tar.gz", ".deb", ".AppImage") if rid.startswith("linux-") else (".zip", "-setup.exe")
            suffixes.update(rid + edition + ext for edition in EDITIONS for ext in endings)
        expected = {f"{NAME}-{suffix}" for suffix in suffixes} | set(ARCH_PACKAGES)
        # A stale direct link can serve the wrong CPU edition even if all files pass.
        notes = (ROOT / "scripts/release-notes.md").read_text(encoding="utf-8")
        linked = set(re.findall(r"/AudioRelaySharp/releases/download/([^\s)]+)", notes))
        valid = {f"v{VERSION}/{name}" for name in expected | {"SHA256SUMS"}}
        require(linked <= valid, f"Stale release download links: {sorted(linked - valid)}")
        files = {p.name for p in directory.iterdir() if p.name != "SHA256SUMS"}
        require(files == expected, f"Missing {sorted(expected-files)}, unexpected {sorted(files-expected)}")
    if args.index:
        checksums(directory)
    hashes = (directory / "SHA256SUMS").read_text(encoding="ascii").splitlines()
    present = {p.name for p in release_files(directory)}
    require(hashes and len(hashes) == len(present), "Incorrect checksum file count")
    expected_web = None
    for line in hashes:
        digest_hex, name = line.split("  ",1)
        require(name in present, f"Unexpected file {name}")
        present.remove(name)
        package = directory / name
        require(digest(package) == digest_hex, f"Digest mismatch for {name}")
        web = verify(package, args.complete)
        if web:
            require(expected_web is None or web == expected_web, "Web client differs between packages")
            expected_web = web
        print(f"OK  {name}")


if __name__ == "__main__":
    main()
