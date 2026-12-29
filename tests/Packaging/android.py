"""Check that a wrong APK, ABI or ELF layout cannot pass Android packaging."""
import runpy
import struct
import sys
import unittest
import zipfile
from pathlib import Path

scripts = Path(__file__).resolve().parents[2] / "scripts"
sys.path.insert(0, str(scripts))
checks = runpy.run_path(str(scripts / "check-release.py"))
from release import NAME, android_library


class AndroidPackages(unittest.TestCase):
    def test_packages_are_disjoint(self):
        packages = {"android": "arm64-v8a", "android-arm32": "armeabi-v7a", "android-x86_64": "x86_64"}
        for target, abi in packages.items():
            expected = f"lib/{abi}/libRelay.Android.so"
            with zipfile.ZipFile(directory / f"{NAME}-{target}.apk") as apk:
                self.assertEqual(expected, android_library(target, apk.namelist()))
            wrong = [f"lib/{other}/libRelay.Android.so" for other in packages.values() if other != abi]
            cases = [[], [expected] * 2, [expected, "classes.dll"]]
            for other in wrong:
                cases.extend([[other], [expected, other]])
            for bad in cases:
                with self.subTest(target=target, files=bad), self.assertRaises(SystemExit):
                    android_library(target, bad)

    def test_real_armv7_library(self):
        check = checks["check_android_library"]
        with zipfile.ZipFile(directory / f"{NAME}-android-arm32.apk") as apk:
            data = apk.read("lib/armeabi-v7a/libRelay.Android.so")
        check(data, "arm")
        with self.assertRaisesRegex(SystemExit, "ELF64"):
            check(data, "arm64")
        headers, = struct.unpack_from("<I", data, 28)
        stride, count = struct.unpack_from("<HH", data, 42)
        load = next(pos for pos in range(headers, headers + stride * count, stride)
                    if struct.unpack_from("<I", data, pos)[0] == 1)
        for offset, fmt, value, reason in [(18, "<H", 183, "CPU"), (28, "<I", len(data), "program headers"),
                                           (load + 28, "<I", 4096, "16 KiB"), (load + 8, "<I", 1, "16 KiB")]:
            with self.subTest(offset=offset), self.assertRaisesRegex(SystemExit, reason):
                bad = bytearray(data)
                struct.pack_into(fmt, bad, offset, value)
                check(bad, "arm")


if __name__ == "__main__":
    directory = Path(sys.argv.pop(1))
    unittest.main()
