# Release guide · 自动发布

The [Release workflow](https://github.com/mysteriousmy/AudioRelaySharp/actions/workflows/release.yml) builds from the checked-out commit. A branch run is a rehearsal. A matching version tag publishes the verified files. The [Tests workflow](https://github.com/mysteriousmy/AudioRelaySharp/actions/workflows/ci.yml) also runs on pushes to `main` and pull requests.

Desktop packages also contain the local service, CLI and TUI. Windows packages include `ars.cmd` for console launches. Run the PipeWire service test on Linux before tagging. The Android job uses the .NET 11.0.100.1 workload set to keep the Android AOT toolchain consistent across fresh runners. The optional model downloads and ONNX Runtime test fixtures stay outside every release archive.

Keep the English and Chinese change lists before the `### Downloads` heading in `scripts/release-notes.md`. The update dialog reads those bullet points. An asset is offered only when its exact name matches the expected platform, architecture, edition and package type.

## Preview a build

Run **Actions → Release → Run workflow** on a branch or use the GitHub CLI.

```sh
gh workflow run release.yml --ref main
gh run list --workflow release.yml --limit 3
gh run watch RUN_ID --exit-status
gh run download RUN_ID -n verified-packages -D artifacts/preview
python3 scripts/check-release.py artifacts/preview --complete
```

The final check uses the same revision of the repository, Python 3.10+, `readelf`, `dpkg-deb`, `bsdtar` and `unsquashfs`. Run it on Linux. Each successful platform job also retains its own files for a few days. Each preview APK uses a disposable development certificate. A branch run of Release cannot access the production signing environment and never creates a GitHub Release or pushes to AUR.

Packaging uses the official **UPX 5.3.1** for both the window and CLI NativeAOT executables in each Windows and Linux edition. `scripts/upx_pack.py` pins the tool archives by SHA-256 and checks the cache before use. `scripts/check-release.py` tests the compressed stream, unpacks a temporary copy and checks its architecture, runtime and platform requirements. The smoke tests run the packed programs. Installer stubs, third-party libraries and drivers retain their original packaging.

Keep the macOS universal binary intact for signing. Android verification checks both APK alignment and ELF load segments for 16 KiB pages. The web player uses Brotli with an uncompressed fallback.

Windows, macOS and Android builds compile the pinned libopus source and link it into the desktop CLI service and the Android NativeAOT library. Package checks look for its version string in the unpacked Windows executable, each Mach-O slice and all three Android libraries. Desktop smoke tests run `--check-opus` with a non-silent signal at all nine bitrates. The Linux runners install the system Opus library for this test. A development build that falls back to Concentus can pass `--check-local` but will fail `--check-opus`.

## Publish a version

1. Update `Version` in `Directory.Build.props`, refresh `scripts/release-notes.md` and merge the changes into `main`. Keep the form `MAJOR.MINOR.PATCH` with minor and patch below 1000. Android version codes increase as `MAJOR × 1,000,000 + MINOR × 1,000 + PATCH`.
2. Confirm the current version has passed a preview build. Push a new tag from the reviewed commit. The commands below use the version in the checkout.
3. Wait for **Publish verified GitHub Release**. Open [Releases](https://github.com/mysteriousmy/AudioRelaySharp/releases) and compare the assets against `SHA256SUMS`.

```sh
git switch main
git pull --ff-only
version=$(python3 -c "import xml.etree.ElementTree as E; print(E.parse('Directory.Build.props').findtext('.//Version'))")
git tag -a "v$version" -m "AudioRelaySharp $version"
git push origin "v$version"
```

A tag run uses the built-in `GITHUB_TOKEN`. Only the publishing job requests `contents: write`. The job checks the commit behind the tag, uploads to a draft, compares the server's SHA-256 digests with the local bytes, then publishes. The 31 versioned artifacts and one checksum file are separate from GitHub's two automatic source downloads. The [AUR workflow](aur.md) then checks the public Linux downloads and submits the recipe when enabled. Arch downloads remain available on GitHub if the AUR job fails.

| Job | Files | Verification |
| --- | --- | --- |
| Web and source | `web.zip`, `source.zip` | Compile WebAssembly AOT once, verify browser modules and source contents. The desktop builds reuse this same client. |
| Linux x64, ARM64 | Four each of `.tar.gz`, `.deb`, `.AppImage` | Check ELF machine types, glibc ≤ 2.27, launcher and package metadata. Run all three formats on Ubuntu 18.04 with a private PulseAudio server and X11 smoke test. Compare every application file against the portable archive. Run all three forms on the matching CPU. |
| Arch Linux | Four `.pkg.tar.zst` files | Repack all four Linux archives using offline `makepkg`. Check .SRCINFO, CPU type, symlinks, and the installed files against the portable archives. Exercise updates on a private local Git remote. |
| Windows x64, ARM64 | Four each of `.zip`, `-setup.exe` | Check PE types, x64 subsystem version and runtime imports, icon resources, libdatachannel and VB-CABLE hashes. Install per-user on each Windows runner, compare files, exercise local audio and WebRTC, then uninstall. |
| macOS universal | `.zip`, `.dmg` | Verify both slices and bundle signatures. Mount the disk image, check the Applications link and run the local audio test inside the mounted bundle. |
| Android | Three single-ABI APKs | Verify ARM64 (`android.apk`), ARMv7 (`android-arm32.apk`) and x86_64 (`android-x86_64.apk`) separately. Check the ELF class and machine, load segments, 16 KiB ZIP alignment and release certificate. |

Each Windows and Linux architecture gets two builds from the same source. Standard uses the root .NET 11 SDK. Compatible uses `scripts/compatible/global.json` and `-p:ArsCompatible=true` for the entire .NET 10 NativeAOT application. Each job receives the same web archive. Verify the framework inside the binary, check the installed version and run the Compatible Linux packages under QEMU with Penryn (x64) or Cortex-A53 (ARM64). Only the Standard Arch recipe enters the optional AUR publication workflow.

These checks exercise package integrity and synthetic audio. Test microphones, speakers, driver setup, network behavior and system permissions on target hardware before recommending a release for those scenarios. Windows executables are unsigned. macOS uses ad-hoc signing without notarization.

## Android key management

The release key is a PKCS#12 store with alias `audiorelaysharp`. Store and key use the same password. Keep an encrypted offline backup of the key and its password. Preserve this identity for all updates to `org.audiorelaysharp.app`.

The upstream repository uses a GitHub environment called `android-release` restricted to **tags matching `v*`**. The signing job has no source checkout. It receives the three temporary APKs and reads only the following values in the signing step.

| Name | Kind | Value |
| --- | --- | --- |
| `ANDROID_KEYSTORE_BASE64` | Environment secret | Base64 of the PKCS#12 file without line wrapping |
| `ANDROID_KEYSTORE_PASSWORD` | Environment secret | Store and key password |
| `ANDROID_CERT_SHA256` | Environment variable | Lowercase SHA-256 of the DER public certificate, without separators |

Official Android signing certificate starting at v0.2.5

```text
1c288e6feab4fdf4277926df26ce7c4262eb52861487491f0489cf860ff9bd02
```

Verify a download using `apksigner verify --verbose --print-certs FILE.apk`. Compare the certificate digest shown above. The public-key digest and APK file digest identify different data. For a fork, use a separate application ID, signing identity, environment and certificate digest. Never commit keystores, private signing data or passwords. See [GitHub environment protection](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments) and [Android signing](https://developer.android.com/studio/publish/app-signing).

## Recovery

If a runner or dependency download fails, inspect the failed step. Rerun failed jobs from the same run while the intermediate artifacts exist. If they expired, rerun the full workflow. A matching draft created for the same commit can be resumed. The publisher refuses to replace an existing public version or a draft it cannot identify. For source fixes after a release, update the version and push a fresh tag.

## 中文操作速查

1. **试构建** 在 GitHub 的「Actions → Release → Run workflow」中选择 `main`。成功后下载 `verified-packages`，里面有 31 个包和校验清单，含 Windows 和 Linux 的常规版及 Compatible 兼容版。分支构建使用临时 Android 证书，不会发布，也无法读取正式密钥。
2. **正式发布** 更新 `Directory.Build.props` 的版本与 `scripts/release-notes.md`，合并到主分支。确认同一提交的试构建通过后，运行上面的 `git tag` 与 `git push` 命令。标签必须与版本完全一致，包括前缀 `v`。正式标签也可以手动运行发布工作流。
3. **签名和校验** Android 签名只在受限环境运行。发布任务会先建立草稿，检查服务端的每个文件摘要及标签指向，全部一致才公开。32 个附件包括 31 个包和一份校验清单，Android 的 ARM64、ARM32 和 x86_64 各有一份 APK，另有 GitHub 自动生成的两份源码下载。正式发布后会调用 [AUR 工作流](aur.md#维护者操作)，启用后自动提交打包文件。
4. **更新和重试** 不要替换已经公开的版本。临时故障可以对原工作流重试。正式签名密钥不能随意重新生成，否则 Android 用户无法覆盖升级。请将密钥与密码妥善离线备份。
