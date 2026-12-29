#!/usr/bin/env python3
"""Build the static libopus used in Windows, macOS and Android NativeAOT releases."""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tarfile
import tempfile
import xml.etree.ElementTree as ET
from pathlib import Path

import installers

ROOT = Path(__file__).resolve().parents[1]
VERSION = "1.6.1"
SHA256 = "6ffcb593207be92584df15b32466ed64bbec99109f007c82205f0194572411a1"
ARCHIVE = f"opus-{VERSION}.tar.gz"
ANDROID_ABIS = {"arm64": "arm64-v8a", "x64": "x86_64", "arm": "armeabi-v7a"}
RIDS = (tuple(f"{system}-{cpu}" for system in ("win", "osx") for cpu in ("x64", "arm64"))
        + tuple(f"android-{cpu}" for cpu in ANDROID_ABIS))


def check_image(data: bytes, start: int = 0, end: int | None = None):
    # The marker is the actual opus_get_version_string result, not a .NET
    # version constant. Check each slice separately, including prebuilt inputs.
    if data.find(f"libopus {VERSION}\0".encode("ascii"), start, end) < 0:
        raise SystemExit(f"Missing static libopus {VERSION}. Publish with -p:ArsOpusRoot or use scripts/release.py")


def source(work: Path) -> Path:
    local = os.environ.get("ARS_OPUS_TARBALL")
    data = (Path(local).read_bytes() if local else
            installers.download(f"https://downloads.xiph.org/releases/opus/{ARCHIVE}", SHA256))
    if hashlib.sha256(data).hexdigest() != SHA256:
        raise SystemExit(f"Expected the official {ARCHIVE}")
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:gz") as package:
        package.extractall(work, filter="data")
    return work / f"opus-{VERSION}"


def zig_path(rid: str) -> Path:
    # Resolve the toolset pinned by the project SDK instead of choosing a
    # random installed Zig version. A clean checkout may need the initial restore.
    project = ROOT / "src/Desktop/AudioRelaySharp.csproj"
    command = ["dotnet", "msbuild", project, "-nologo", f"-p:RuntimeIdentifier={rid}",
               "-getProperty:HostRuntimeIdentifier,ZigVersion,NuGetPackageRoot"]
    for restore in (False, True):
        if restore:
            subprocess.run(["dotnet", "restore", project, "-r", rid], cwd=ROOT, check=True)
        # NuGetPackageRoot comes from the .nuget.g.props created by restore.
        props = json.loads(subprocess.check_output(command, cwd=ROOT))["Properties"]
        if props["NuGetPackageRoot"]:
            package = "vezel.zig.toolsets." + props["HostRuntimeIdentifier"]
            binary = Path(props["NuGetPackageRoot"]) / package / props["ZigVersion"] / "tools/zig"
            if binary.is_file():
                return binary
    raise SystemExit("Missing AotAnywhere Zig toolset. Set CMAKE_TOOLCHAIN_FILE to use another toolchain.")


def toolchain(rid: str, cpu: str) -> list[str]:
    target, arch = rid.split("-")
    if target == "android":
        sdk = Path(os.environ.get("ANDROID_HOME") or os.environ.get("ANDROID_SDK_ROOT") or Path.home() / "Android/Sdk")
        ndk = Path(os.environ.get("ANDROID_NDK_HOME", sdk / "ndk/28.2.13676358"))
        abi = ANDROID_ABIS[arch]
        return ["-G", "Ninja", f"-DCMAKE_TOOLCHAIN_FILE={ndk}/build/cmake/android.toolchain.cmake",
                f"-DANDROID_ABI={abi}", "-DANDROID_PLATFORM=android-26"]
    if target == "win" and sys.platform == "win32":
        return ["-A", "ARM64" if cpu == "aarch64" else "x64"]
    mac = target == "osx"
    minimum = ET.parse(ROOT / "src/Native/Desktop.props").findtext(".//AppleMinOSVersion")
    if mac and sys.platform == "darwin":
        arch = "arm64" if cpu == "aarch64" else cpu
        return [f"-DCMAKE_OSX_ARCHITECTURES={arch}", f"-DCMAKE_OSX_DEPLOYMENT_TARGET={minimum}"]

    # Cross builds can supply their own C toolchain, or use Zig as AotAnywhere does.
    if os.environ.get("CMAKE_TOOLCHAIN_FILE"):
        return ["-G", "Ninja"]
    zig = zig_path(rid)
    triple = f"{cpu}-macos.{minimum}" if mac else f"{cpu}-windows-gnu"
    return ["-G", "Ninja", "-DCMAKE_SYSTEM_NAME=" + ("Darwin" if mac else "Windows"),
            f"-DCMAKE_SYSTEM_PROCESSOR={cpu}", f"-DCMAKE_C_COMPILER={zig};cc;-target;{triple}",
            "-DCMAKE_TRY_COMPILE_TARGET_TYPE=STATIC_LIBRARY", "-DCMAKE_AR=llvm-ar",
            "-DCMAKE_RANLIB=llvm-ranlib"] + ([] if mac else ["-DCMAKE_RC_COMPILER=llvm-rc"])


def build(output: Path, *rids: str):
    with tempfile.TemporaryDirectory(prefix="ars-opus-") as folder:
        work = Path(folder)
        src = source(work)
        for rid in rids:
            if rid not in RIDS:
                raise SystemExit(f"Unsupported bundled Opus target {rid}")
            target, arch = rid.split("-")
            cpu = {"arm64": "aarch64", "arm": "armv7-a", "x64": "x86_64"}[arch]
            build_dir = work / rid
            subprocess.run(["cmake", "-S", ROOT / "src/Native/Opus", "-B", build_dir,
                            "-DCMAKE_BUILD_TYPE=Release", f"-DARS_OPUS_SOURCE={src}", f"-DARS_CPU={cpu}",
                            *toolchain(rid, cpu)], check=True)
            subprocess.run(["cmake", "--build", build_dir, "--config", "Release",
                            "--parallel", os.environ.get("CMAKE_BUILD_PARALLEL_LEVEL", "4")], check=True)
            binary, = (p for p in (build_dir / "out").iterdir() if p.suffix in (".lib", ".a"))
            dest = output / rid
            dest.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(binary, dest / ("opus.lib" if target == "win" else "libopus.a"))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("rids", nargs="+", choices=RIDS)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    build(args.output, *args.rids)
