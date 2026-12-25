"""Platform installers built from the exact portable release trees."""
from __future__ import annotations

import hashlib
import io
import os
from pathlib import Path
import shutil
import subprocess
import time
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
PROJECT = "https://github.com/mysteriousmy/AudioRelaySharp"
APP = "AudioRelaySharp"
RUNTIMES = {
    "x64": ("x86_64", 944632, "2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d"),
    "arm64": ("aarch64", 936456, "00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444"),
}
DEB_ARCH = {"x64": "amd64", "arm64": "arm64"}
RTC_ARM = "libdatachannel-v0.25.0-windows-arm64"
RTC_ARM_HASH = "6d241725f9ea071630b71d3ae0a590c819e0606ea63b7640ac264980295ddcd6"
RTC_DLL = {
    "x64": "39ff41497d059067a34fd9cc691236a0b5dff7af5ad6b1f6df3f9887b907b7e6",
    "arm64": "15e3fc9ba9a447a6bd4ea27a64466dc0e4eb22b7e7e616bdcc5c0814c51eb420",
}


def download(url: str, sha256: str) -> bytes:
    """Refuse upstream replacements. Retry transient network errors only."""
    for attempt in range(3):
        try:
            with urllib.request.urlopen(url, timeout=60) as stream:
                data = stream.read()
            if hashlib.sha256(data).hexdigest() != sha256:
                raise SystemExit(f"Checksum mismatch for {url}")
            return data
        except OSError:
            if attempt == 2:
                raise
            time.sleep(2 ** attempt)


def windows_rtc(arch: str, native: Path, staging: Path):
    dll = staging / "datachannel.dll"
    if arch == "x64":
        shutil.copyfile(native / dll.name, dll)
    else:
        url = f"https://github.com/paullouisageneau/libdatachannel/releases/download/v0.25.0/{RTC_ARM}.zip"
        with zipfile.ZipFile(io.BytesIO(download(url, RTC_ARM_HASH))) as source:
            dll.write_bytes(source.read(f"{RTC_ARM}/bin/datachannel.dll"))
            notices = staging / "licenses/libdatachannel-arm64"
            notices.mkdir()
            for name in ("libjuice", "libsrtp", "OpenSSL", "usrsctp"):
                file = name + ".txt"
                (notices / file).write_bytes(source.read(f"{RTC_ARM}/share/licenses/{file}"))
            (notices / "LICENSE").write_bytes(source.read(f"{RTC_ARM}/LICENSE"))
    if hashlib.sha256(dll.read_bytes()).hexdigest() != RTC_DLL[arch]:
        raise SystemExit(f"Wrong libdatachannel binary for win-{arch}")


def windows(staging: Path, version: str, arch: str, compatible: bool) -> Path:
    compiler = shutil.which("ISCC.exe")
    if not compiler:
        for key in ("ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA"):
            root = Path(os.environ.get(key, "."))
            for folder in (root, root / "Programs"):
                path = folder / "Inno Setup 6/ISCC.exe"
                if path.is_file():
                    compiler = str(path)
                    break
            if compiler:
                break
    if not compiler:
        raise SystemExit("Inno Setup 6.3+ is required to build the Windows installer")
    output = staging.name + "-setup"
    edition = "Compatible" if compatible else "Standard"
    subprocess.run([compiler, "/Qp", f"/DAppVersion={version}", f"/DAppArch={arch}", f"/DAppEdition={edition}",
                    f"/DAppSource={staging}", f"/O{staging.parent}", f"/F{output}",
                    ROOT / "scripts/windows.iss"], check=True)
    return staging.parent / (output + ".exe")


def linux_tree(staging: Path, base: Path) -> Path:
    dest = base / "usr/lib/audiorelaysharp"
    shutil.copytree(staging, dest)
    (base / "usr/bin").mkdir(parents=True)
    (base / "usr/bin/audiorelaysharp").symlink_to("../lib/audiorelaysharp/AudioRelaySharp")
    desktop = base / "usr/share/applications/AudioRelaySharp.desktop"
    desktop.parent.mkdir(parents=True)
    shutil.copyfile(ROOT / "scripts/AudioRelaySharp.desktop", desktop)
    for size, source in (("128x128", "relay-128.png"), ("scalable", "relay.svg")):
        icons = base / "usr/share/icons/hicolor" / size / "apps"
        icons.mkdir(parents=True)
        shutil.copyfile(ROOT / "assets" / source, icons / (APP + Path(source).suffix))
    return dest


def linux(staging: Path, version: str, arch: str, compatible: bool) -> list[Path]:
    folder = staging.parent
    deb = folder / (staging.name + ".deb")
    appimage = folder / (staging.name + ".AppImage")
    base = folder / (staging.name + ".AppDir")
    dest = linux_tree(staging, base)
    package = "audiorelaysharp-compatible" if compatible else "audiorelaysharp"
    documentation = base / "usr/share/doc" / package
    documentation.mkdir(parents=True)
    shutil.copyfile(ROOT / "LICENSE", documentation / "copyright")
    control = base / "DEBIAN"
    control.mkdir()
    size = sum((p.stat().st_size + 1023) // 1024 for p in base.rglob("*") if p.is_file() and not p.is_symlink())
    alternatives = ("Conflicts: audiorelaysharp\nReplaces: audiorelaysharp\n"
                    f"Provides: audiorelaysharp (= {version})\n") if compatible else ""
    (control / "control").write_text(f"""Package: {package}
Version: {version}
Architecture: {DEB_ARCH[arch]}
{alternatives}Section: sound
Priority: optional
Maintainer: AudioRelaySharp contributors <95456790+mysteriousmy@users.noreply.github.com>
Homepage: {PROJECT}
Installed-Size: {size}
Depends: libc6 (>= 2.27), libgcc-s1 | libgcc1, libstdc++6, zlib1g, libssl3t64 | libssl3 | libssl1.1, libicu78 | libicu76 | libicu74 | libicu72 | libicu70 | libicu67 | libicu66 | libicu63 | libicu60 | libicu-dev, libopus0,
 libpipewire-0.3-0t64 | libpipewire-0.3-0 (>= 0.3.50) | libpulse0, pipewire-bin (>= 0.3.50) | pulseaudio-utils,
 libx11-6, libxext6, libxi6, libxrandr2, libwayland-client0, libxkbcommon0, libfontconfig1
Recommends: wireplumber | pulseaudio, libvulkan1, libegl1, libgles2
Description: Stream desktop audio and microphones across a local network
 Share desktop playback, listen to another device, or use a phone as a
 microphone. Includes PipeWire and PulseAudio routing and the browser player.
""", encoding="utf-8")
    for entry in base.rglob("*"):
        if not entry.is_symlink():
            entry.chmod(0o755 if entry.is_dir() or entry == dest / APP else 0o644)
    subprocess.run(["dpkg-deb", "--root-owner-group", "-Zxz", "-z5", "--build", base, deb], check=True)
    shutil.rmtree(control)

    # The type-2 runtime locates the SquashFS immediately after the ELF.
    machine, length, digest = RUNTIMES[arch]
    runtime = download(f"https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-{machine}", digest)
    if len(runtime) != length or runtime[8:11] != b"AI\x02":
        raise SystemExit("Unexpected AppImage runtime format")
    shutil.copyfile(ROOT / "scripts/AudioRelaySharp.desktop", base / "AudioRelaySharp.desktop")
    shutil.copyfile(ROOT / "assets/relay-128.png", base / "AudioRelaySharp.png")
    (base / ".DirIcon").symlink_to("AudioRelaySharp.png")
    (base / "AppRun").symlink_to("usr/lib/audiorelaysharp/AudioRelaySharp")
    squash = folder / (staging.name + ".squashfs")
    subprocess.run(["mksquashfs", base, squash, "-noappend", "-all-root", "-no-xattrs",
                    "-no-progress", "-comp", "zstd", "-b", "131072"], check=True)
    with appimage.open("wb") as output, squash.open("rb") as source:
        output.write(runtime)
        shutil.copyfileobj(source, output)
    appimage.chmod(0o755)
    return [deb, appimage]


def mac(staging: Path) -> Path:
    dmg = staging.parent / (staging.name + ".dmg")
    image = staging.parent / "dmg-root"
    image.mkdir()
    shutil.copytree(staging / (APP + ".app"), image / (APP + ".app"))
    (image / "Applications").symlink_to("/Applications")
    subprocess.run(["hdiutil", "create", "-volname", APP, "-srcfolder", image, "-format", "UDZO",
                    "-fs", "HFS+", dmg], check=True)
    subprocess.run(["hdiutil", "verify", dmg], check=True)
    mount = staging.parent / "mounted"
    mount.mkdir()
    subprocess.run(["hdiutil", "attach", "-readonly", "-nobrowse", "-mountpoint", mount, dmg], check=True)
    try:
        if os.readlink(mount / "Applications") != "/Applications":
            raise SystemExit("Missing Applications shortcut")
        app = mount / (APP + ".app")
        subprocess.run(["codesign", "--verify", "--strict", "--deep", app], check=True)
        binary = app / "Contents/MacOS" / APP
        subprocess.run(["lipo", binary, "-verify_arch", "x86_64", "arm64"], check=True)
        subprocess.run([binary, "--check-opus"], check=True, timeout=45)
        with subprocess.Popen([binary, "--check-local"]) as check:
            try:
                status = check.wait(timeout=45)
            except subprocess.TimeoutExpired:
                # Keep a native stack trace for diagnosing a stalled shutdown.
                try:
                    subprocess.run(["sample", str(check.pid), "1", "-file", "/dev/stdout"], timeout=15)
                finally:
                    check.kill()
                raise
            if status:
                raise SystemExit(f"Mounted app self-test failed ({status})")
    finally:
        subprocess.run(["hdiutil", "detach", mount], check=True)
    return dmg
