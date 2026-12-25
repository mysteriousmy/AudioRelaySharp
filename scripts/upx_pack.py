"""Pack staged NativeAOT executables and inspect their original image in CI."""
from __future__ import annotations

import functools
import hashlib
import io
import os
from pathlib import Path
import platform
import subprocess
import sys
import tarfile
import tempfile
import zipfile

import installers

VERSION = "5.3.1"
# Select by build host, not the target RID. The same UPX handles PE and ELF.
ARCHIVES = {
    "amd64_linux.tar.xz": "a559745c9de96101f77cab4a71c396556181b748fcade73e51cc5a6268dcecad",
    "arm64_linux.tar.xz": "e227cff8f0458b9754c9fa8747d094237b34be0ad5466d6fc89d7cee542963a8",
    "win64.zip": "9ff51d1646153b33e8c595b02a4f042fe76be6e7f0abcb752918373ac1f9af04",
}


@functools.cache
def tool() -> bytes:
    if sys.platform == "win32":
        suffix = "win64.zip"  # x64 emulation on Windows 11 ARM64
    elif sys.platform == "linux" and platform.machine() in ("aarch64", "arm64", "x86_64", "amd64"):
        suffix = ("arm64" if platform.machine() in ("aarch64", "arm64") else "amd64") + "_linux.tar.xz"
    else:
        raise SystemExit("Windows and Linux release packaging requires a Windows or Linux x64/arm64 host.")
    name = f"upx-{VERSION}-{suffix}"
    expected = ARCHIVES[suffix]
    path = installers.ROOT / "artifacts" / "tools" / name
    if not path.is_file():
        data = installers.download(f"https://github.com/upx/upx/releases/download/v{VERSION}/{name}", expected)
        path.parent.mkdir(parents=True, exist_ok=True)
        with tempfile.TemporaryDirectory(dir=path.parent) as tmp:
            cached = Path(tmp) / name
            cached.write_bytes(data)
            cached.replace(path)
    data = path.read_bytes()
    if hashlib.sha256(data).hexdigest() != expected:
        raise SystemExit(f"UPX checksum mismatch. Remove {path} and retry.")
    if suffix.endswith(".zip"):
        with zipfile.ZipFile(io.BytesIO(data)) as z:
            return z.read(name.removesuffix(".zip") + "/upx.exe")
    with tarfile.open(fileobj=io.BytesIO(data), mode="r:xz") as tar:
        return tar.extractfile(name.removesuffix(".tar.xz") + "/upx").read()


def run(folder: Path, *args):
    upx = folder / ("upx.exe" if os.name == "nt" else "upx")
    if not upx.exists():
        upx.write_bytes(tool())
        upx.chmod(0o700)
    env = os.environ.copy()
    env.pop("UPX", None)
    subprocess.run([str(upx), "-q", *args], check=True, env=env, timeout=180)


def pack(original: Path, destination: Path):
    # Only the application image is ours to pack. Leave installer bootstraps,
    # vendor DLLs, signed drivers and the incremental publish output intact.
    windows = original.suffix == ".exe"
    options = ["--compress-icons=0", "--compress-resources=0", "--strip-relocs=0"] if windows else []
    with tempfile.TemporaryDirectory() as tmp:
        run(Path(tmp), "-7", *options, "-o", destination, original)
    destination.chmod(0o755)
    before, after = original.stat().st_size, destination.stat().st_size
    if not 0 < after < before:
        raise SystemExit(f"UPX did not reduce {destination.name}")
    print(f"UPX {VERSION} {destination.name}: {before} -> {after} bytes ({after / before:.1%})")


def inspect_image(data: bytes) -> bytes:
    """Test the shipped stream, then run the original ABI checks on its contents."""
    with tempfile.TemporaryDirectory() as tmp:
        folder = Path(tmp)
        name = "AudioRelaySharp.exe" if data.startswith(b"MZ") else "AudioRelaySharp"
        packed, unpacked = folder / name, folder / ("original-" + name)
        packed.write_bytes(data)
        run(folder, "-t", packed)
        run(folder, "-d", "-o", unpacked, packed)
        return unpacked.read_bytes()
