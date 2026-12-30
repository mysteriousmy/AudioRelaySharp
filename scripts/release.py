#!/usr/bin/env python3
"""Build or assemble local release packages. Nothing is uploaded or installed."""
from __future__ import annotations

import argparse
import hashlib
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

sys.dont_write_bytecode = True
import installers
import macos
import native_opus
import upx_pack

ROOT = Path(__file__).resolve().parents[1]
VERSION = ET.parse(ROOT / "Directory.Build.props").findtext(".//Version")
MAC_MINIMUM = ET.parse(ROOT / "src/Native/Desktop.props").findtext(".//AppleMinOSVersion")
NAME = f"AudioRelaySharp-{VERSION}"
COMPATIBLE = "-compatible"
EDITIONS = ("", COMPATIBLE)
DESKTOP_RIDS = ("linux-x64", "linux-arm64", "win-x64", "win-arm64")
ANDROID_TARGETS = {"android": "arm64", "android-arm32": "arm", "android-x86_64": "x64"}
ARCH_PACKAGES = {f"audiorelaysharp{edition}-bin-{VERSION}-1-{arch}.pkg.tar.zst": (arch, edition)
                 for arch in ("x86_64", "aarch64") for edition in EDITIONS}
CABLE = "VBCABLE_Driver_Pack46.zip"
CABLE_URL = "https://download.vb-audio.com/Download_CABLE/" + CABLE
CABLE_HASH = "bc44e8974191a5a2427d6c979e2dab08dbb09925f3f435dfa2f0ba3e45b6eb90"
TARGETS = tuple(rid + edition for rid in DESKTOP_RIDS for edition in EDITIONS) + (
    "osx-universal", "web", *ANDROID_TARGETS, "source")
SUFFIXES = (".zip", ".apk", ".tar.gz", ".deb", ".AppImage", ".exe", ".dmg")
SOURCE_FILES = ("LICENSE", ".gitignore", ".gitattributes", "README.md", "README.zh-CN.md", "THIRD_PARTY.md",
                "AudioRelaySharp.slnx", "Directory.Build.props", "global.json", "scripts/compatible/global.json",
                "scripts/aur/PKGBUILD.in")
SOURCE_DIRS = (".github", "assets", "docs", "licenses", "scripts", "site", "src", "tests")
SOURCE_SUFFIXES = {".cs", ".csproj", ".props", ".ico", ".icns", ".svg", ".png", ".webp", ".otf", ".md", ".txt",
                   ".sh", ".py", ".xml", ".css", ".html", ".js", ".mjs", ".desktop", ".wasm", ".c",
                   ".iss", ".isl", ".ps1", ".yml", ".yaml", ".cmake"}
SKIP_DIRS = {"bin", "obj", "TestResults", "__pycache__", ".git", ".vs", ".idea", "node_modules"}


def digest(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for block in iter(lambda: f.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def release_files(directory: Path):
    return sorted(p for p in directory.iterdir() if p.is_file() and
                  (p.name in ARCH_PACKAGES or (p.name.startswith(NAME + "-") and p.name.endswith(SUFFIXES))))


def checksums(directory: Path):
    lines = [f"{digest(path)}  {path.name}\n" for path in release_files(directory)]
    manifest = directory / "SHA256SUMS.tmp"
    manifest.write_text("".join(lines), encoding="ascii", newline="\n")
    manifest.replace(directory / "SHA256SUMS")


def source_files():
    for name in SOURCE_FILES:
        yield ROOT / name
    for directory in SOURCE_DIRS:
        for base, dirs, files in os.walk(ROOT / directory):
            dirs[:] = sorted(set(dirs) - SKIP_DIRS)
            for file in sorted(files):
                path = Path(base) / file
                if not path.is_symlink() and path.suffix in SOURCE_SUFFIXES:
                    yield path


def publish(project: str, destination: Path, rid: str | None = None, *, compatible=False, opus: Path | None = None):
    # The CLI resolves global.json from its working directory. The same source
    # graph builds with SDK 10 here while the browser and normal builds stay on 11.
    cwd = ROOT / "scripts/compatible" if compatible else ROOT
    command = ["dotnet", "publish", str(ROOT / "src" / project), "-c", "Release", "-o", str(destination)]
    if rid:
        command += ["-r", rid]
    if compatible:
        command.append("-p:ArsCompatible=true")
    if opus:
        command.append(f"-p:ArsOpusRoot={opus}")
    subprocess.run(command, cwd=cwd, check=True)
    return destination


def check_desktop_runtime(exe: bytes, compatible: bool):
    # Check prebuilt input too. A renamed standard binary cannot run on the
    # older CPUs, even though its PE/ELF machine and OS version are identical.
    # Use the --version label retained by LocalControl.PrintVersion in both
    # binaries. The thin GUI may contain no framework attributes after trimming.
    editions = ("Standard  ·  .NET 11".encode(), "Compatible  ·  .NET 10".encode())
    expected = editions[compatible]
    if expected not in exe or editions[not compatible] in exe or (compatible and b".NETCoreApp,Version=v11.0" in exe):
        raise SystemExit(f"Expected a {expected.decode()} NativeAOT desktop executable")


def zip_folder(staging: Path, result: Path):
    with zipfile.ZipFile(result, "w", zipfile.ZIP_DEFLATED, compresslevel=7) as archive:
        for path in sorted(staging.rglob("*")):
            if path.is_file():
                archive.write(path, path.relative_to(staging.parent))


def notices(folder: Path):
    folder.mkdir(parents=True, exist_ok=True)
    for name in ("LICENSE", "THIRD_PARTY.md"):
        shutil.copy2(ROOT / name, folder)
    shutil.copytree(ROOT / "licenses", folder / "licenses")


def copy_web(source: Path, folder: Path):
    for asset in ["index.html", "main.js", "appearance.js", "transport.js", "audio.js", "processor.js", "opus.js", "opus.wasm"]:
        if not (source / asset).is_file():
            raise SystemExit(f"Missing browser asset {asset} under {source}")
    # Repeated publishes can leave obsolete fingerprinted modules in the output directory.
    # The .NET 11 boot manifest embedded in dotnet.js names the current files.
    framework = source / "_framework"
    boot = (framework / "dotnet.js").read_text(encoding="utf-8")
    obsolete = [f.name for f in framework.glob("*.wasm") if f.name not in boot]
    if not any(f.name in boot for f in framework.glob("dotnet.native*.wasm")):
        raise SystemExit("Missing WebAssembly runtime referenced by dotnet.js")
    shutil.copytree(source, folder, ignore=shutil.ignore_patterns(
        "*.gz", "*.pdb", "*.pdb.br", "*.map", "*.map.br", "*.dbg", "*.dbg.br", "*.symbols*",
        *obsolete, *(name + ".br" for name in obsolete)))


def vb_cable(original: Path | None, folder: Path):
    path = folder / CABLE
    if original:
        shutil.copyfile(original, path)
    else:
        print("Fetching original VB-CABLE from VB-Audio")
        path.write_bytes(installers.download(CABLE_URL, CABLE_HASH))
    if digest(path) != CABLE_HASH:
        raise SystemExit("VB-CABLE package hash mismatch. Verify the vendor update or use --no-vbcable.")
    shutil.copy2(ROOT / "docs" / "VB-CABLE.md", folder)


def android_library(target, names):
    abi = native_opus.ANDROID_ABIS[ANDROID_TARGETS[target]]
    expected = f"lib/{abi}/libRelay.Android.so"
    native = [name for name in names if name.startswith("lib/") and not name.endswith("/")]
    if native != [expected]:
        raise SystemExit(f"Wrong libraries for {target}: expected {expected}, found {native}")
    if any(name.endswith(".dll") for name in names):
        raise SystemExit("Unexpected managed DLL in Android package")
    return expected


def package(target, options, temp, web):
    package_name = NAME + "-" + target
    staging = temp / package_name
    opus = temp / "opus"
    if target in ANDROID_TARGETS:
        rid = "android-" + ANDROID_TARGETS[target]
        if options.apk_dir:
            apkdir = options.apk_dir / rid
            if not apkdir.is_dir():
                apkdir = options.apk_dir
        else:
            apkdir = publish("Android", temp / target, rid, opus=opus)
        inputs = list(apkdir.glob("*-Signed.apk"))
        if len(inputs) != 1:
            raise SystemExit(f"Expected one *-Signed.apk for {rid} in {apkdir}, found {len(inputs)}")
        signed = inputs[0]
        with zipfile.ZipFile(signed) as apk:
            native_opus.check_image(apk.read(android_library(target, apk.namelist())))
        return [Path(shutil.copy2(signed, temp / (package_name + ".apk")))]
    if target == "source":
        result = temp / (package_name + ".zip")
        with zipfile.ZipFile(result, "w", zipfile.ZIP_DEFLATED) as archive:
            for path in source_files():
                archive.write(path, str(Path(package_name) / path.relative_to(ROOT)))
        return [result]
    notices(staging)
    mac = target == "osx-universal"
    copy_web(web, (staging / macos.BUNDLE / "Contents/Resources" if mac else staging) / "Web")
    shutil.copy2(ROOT / "README.md", staging)
    shutil.copy2(ROOT / "README.zh-CN.md", staging)
    (staging / "assets").mkdir()
    shutil.copyfile(ROOT / "assets/relay-128.png", staging / "assets/relay-128.png")
    shutil.copytree(ROOT / "docs", staging / "docs")
    if mac:
        # Dragging the app out of the DMG should also install all license notices.
        # Put them inside the signed bundle, before computing its resource seal.
        notices(staging / macos.BUNDLE / "Contents/Resources/Notices")
        if not (options.mac_arm64_dir and options.mac_x64_dir):
            native_opus.build(opus, "osx-arm64", "osx-x64")
        arm = options.mac_arm64_dir or publish("Desktop", temp / "native-osx-arm64", "osx-arm64", opus=opus)
        x64 = options.mac_x64_dir or publish("Desktop", temp / "native-osx-x64", "osx-x64", opus=opus)
        for folder in (arm, x64):
            native_opus.check_image((folder / macos.CLI).read_bytes())
        macos.bundle(staging, arm, x64, ROOT / "assets/relay.icns", VERSION, MAC_MINIMUM, options.mac_identity)
    elif target != "web":
        compatible = target.endswith(COMPATIBLE)
        rid = target.removesuffix(COMPATIBLE)
        platform, arch = rid.split("-")
        win = platform == "win"
        out = getattr(options, platform + ("_arm64_dir" if arch == "arm64" else "_dir"))
        if win and not out and not (opus / rid / "opus.lib").is_file():
            native_opus.build(opus, rid)
        out = out or publish("Desktop", temp / ("native-" + target), rid, compatible=compatible,
                             opus=opus if win else None)
        exe = "AudioRelaySharp.exe" if win else "AudioRelaySharp"
        cli = "audiorelaysharp-cli.exe" if win else "audiorelaysharp-cli"
        for name in (exe, cli):
            image = (out / name).read_bytes()
            check_desktop_runtime(image, compatible)
            if win and name == cli:
                native_opus.check_image(image)
            upx_pack.pack(out / name, staging / name)
        if win:
            # Keep existing scripts and interactive console users on the
            # same command, now pointing straight at the console executable.
            (staging / "ars.cmd").write_text(
                '@echo off\n"%~dp0audiorelaysharp-cli.exe" %*\nexit /b %errorlevel%\n',
                encoding="ascii", newline="\r\n")
            installers.windows_rtc(arch, out, staging)
            if not options.no_vbcable:
                vb_cable(options.vbcable, staging)
        else:
            shutil.copy2(ROOT / "assets/relay.svg", staging)
    if target.startswith("linux-"):
        result = temp / (package_name + ".tar.gz")
        def neutral_owner(info):
            info.uid = info.gid = 0
            info.uname = info.gname = "root"
            return info
        with tarfile.open(result, "w:gz", compresslevel=7) as archive:
            archive.add(staging, arcname=package_name, filter=neutral_owner)
    else:
        result = temp / (package_name + ".zip")
        zip_folder(staging, result)
    outputs = [result]
    if options.installers:
        if mac:
            outputs.append(installers.mac(staging))
        elif target.startswith("win-"):
            outputs.append(installers.windows(staging, VERSION, arch, compatible))
        elif target.startswith("linux-"):
            outputs.extend(installers.linux(staging, VERSION, arch, compatible))
    return outputs


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("targets", nargs="+", choices=TARGETS)
    parser.add_argument("--output", type=Path, default=ROOT / "artifacts/release")
    parser.add_argument("--linux-dir", type=Path, help="Prebuilt linux-x64 publish output")
    parser.add_argument("--win-dir", type=Path, help="Prebuilt win-x64 publish output")
    parser.add_argument("--win-arm64-dir", type=Path, help="Prebuilt win-arm64 publish output")
    parser.add_argument("--linux-arm64-dir", type=Path, help="Prebuilt linux-arm64 publish output")
    parser.add_argument("--installers", action="store_true", help="Build platform installers on the target OS")
    parser.add_argument("--mac-arm64-dir", type=Path, help="Prebuilt osx-arm64 publish output")
    parser.add_argument("--mac-x64-dir", type=Path, help="Prebuilt osx-x64 publish output")
    parser.add_argument("--mac-identity", help="Optional Developer ID Application identity on macOS. Default is ad-hoc.")
    client = parser.add_mutually_exclusive_group()
    client.add_argument("--web-dir", type=Path, help="Prebuilt Browser wwwroot")
    client.add_argument("--web-zip", type=Path, help="Reuse a matching browser release ZIP across jobs")
    parser.add_argument("--apk-dir", type=Path, help="One *-Signed.apk or one per android-<RID> subdirectory")
    group = parser.add_mutually_exclusive_group()
    group.add_argument("--vbcable", type=Path, help="Original VB-CABLE ZIP (otherwise fetched for Windows)")
    group.add_argument("--no-vbcable", action="store_true", help="Omit the bundled VB-CABLE ZIP and setup task (in-app download remains optional)")
    opts = parser.parse_args()
    out = opts.output.resolve()
    out.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix=".staging-", dir=out) as tmp:
        temp = Path(tmp)
        web = opts.web_dir
        if opts.web_zip:
            web = temp / "browser"
            prefix = NAME + "-web/Web/"
            with zipfile.ZipFile(opts.web_zip) as archive:
                for item in archive.namelist():
                    if not item.startswith(prefix) or item.endswith("/"):
                        continue
                    dest = (web / item.removeprefix(prefix)).resolve()
                    if not dest.is_relative_to(web):
                        raise SystemExit(f"Unsafe web asset path {item}")
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    dest.write_bytes(archive.read(item))
        if not web and set(opts.targets) - {*ANDROID_TARGETS, "source"}:
            web = publish("Browser", temp / "browser") / "wwwroot"
        targets = dict.fromkeys(opts.targets)
        android = ["android-" + ANDROID_TARGETS[t] for t in targets if t in ANDROID_TARGETS]
        if android and not opts.apk_dir:
            native_opus.build(temp / "opus", *android)
        packages = [p for t in targets for p in package(t, opts, temp, web)]
        for path in packages:
            path.replace(out / path.name)
            print(out / path.name)
        checksums(out)


if __name__ == "__main__":
    main()
