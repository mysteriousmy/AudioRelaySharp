# Arch Linux and the AUR

[简体中文](#arch-linux-安装) · [Arch builds](https://github.com/mysteriousmy/AudioRelaySharp/actions/workflows/aur.yml) · [Release guide](releasing.md)

## Install on Arch Linux

The package is `audiorelaysharp-bin`. It uses the GitHub release built for your CPU. It includes the desktop app, web player, menu entry, icons and licenses. No .NET SDK is needed.

From **v0.3.1**, the **Compatible** edition is available on GitHub as `audiorelaysharp-compatible-bin`. Use that name in the download, installation and package check commands below for older x64 CPUs with CX16. These packages conflict because they install the same files. Choose one. The automated AUR submission still targets only `audiorelaysharp-bin`.

Starting with **v0.2.6**, [GitHub Releases](https://github.com/mysteriousmy/AudioRelaySharp/releases/latest) includes both Arch packages and `SHA256SUMS`. You can install the files with pacman even before the first AUR upload.

Download the package for `uname -m` and the matching checksum list to a clean directory. Run the following commands there. The package is unsigned. Inspect the source and verify the checksum before installation.

```sh
sha256sum --check --ignore-missing SHA256SUMS
sudo pacman -U --needed ./audiorelaysharp-bin-*-"$(uname -m)".pkg.tar.zst
pacman -Qkk audiorelaysharp-bin
audiorelaysharp --check-local
```

Launch **AudioRelaySharp** from the application menu or run `audiorelaysharp` as your regular user. Use PipeWire with a session manager such as WirePlumber, or keep your existing PulseAudio session. For optional browser WebRTC support, install `libdatachannel`. The encrypted WebSocket fallback is included.

**After the package is listed**, review the recipe and use one of these commands. Neither requires an AUR account for installation.

```sh
paru -S audiorelaysharp-bin
# or
yay -S audiorelaysharp-bin
```

Use `paru -Syu` or `yay -Syu` to pick up newer AUR versions. A local installation with the same name and version can stay installed. To remove it, run `sudo pacman -R audiorelaysharp-bin`. This leaves your user settings intact.

## Build or inspect the recipe

Download the `aur-recipe` artifact from a successful workflow and extract it. Review `PKGBUILD` before running it. In the folder containing `PKGBUILD`, `.SRCINFO`, `AudioRelaySharp.desktop` and `LICENSE`, run `makepkg -si` or `paru -Bi .` as a regular user. Use `paru -B .` to build without installing. Building needs the Arch `base-devel` tools.

To regenerate both packages from a published release in a Linux checkout, use Bash, Docker, Git, jq and an authenticated GitHub CLI. The build uses a pinned x86_64 Arch image. It repackages the two native executables offline and checks both ELF architectures. It does not emulate the ARM CPU.

```sh
tag=$(gh release view --repo mysteriousmy/AudioRelaySharp --json tagName --jq .tagName)
dist=$(mktemp -d)
bash scripts/aur/download.sh "$tag" "$dist"
bash scripts/aur/prepare.sh "$tag" "$dist" artifacts/aur 1
bash tests/Packaging/aur.sh artifacts/aur/recipe

# Optional Compatible packages, distributed on GitHub
compatible=$(mktemp -d)
bash scripts/aur/download.sh --compatible "$tag" "$compatible"
bash scripts/aur/prepare.sh --compatible "$tag" "$compatible" artifacts/aur-compatible 1
```

The outputs are `artifacts/aur/recipe/` and `artifacts/aur/packages/`. Each architecture has its own release URL and SHA-256 digest. The Git regression test allows only local file transport.

## Maintainer setup

1. Read the [AUR submission rules](https://wiki.archlinux.org/title/AUR_submission_guidelines). Check for name conflicts, review the license, dependencies and packaging changes before each release. The `-bin` suffix denotes a prebuilt application. Submit only the four recipe files to AUR.
2. [Register for AUR](https://aur.archlinux.org/register) when registration is open. Create a dedicated Ed25519 key outside the checkout. Add only the `.pub` line to **My Account → SSH Public Key**, preserving any other keys. Keep the private key backed up securely. A key can act on other packages managed by the same account.
3. In GitHub, restrict the `aur-publish` environment to branch `main` and tags matching `v*`. Store the private key as the environment secret `AUR_SSH_KEY`. Keep the repository variable `AUR_PUBLISH_ENABLED` set to `false` during setup. Only the isolated push job uses the key. Its SSH host key is pinned to the [official AUR fingerprint](https://aur.archlinux.org/).
4. Run the **AUR** workflow from `main` with the latest stable tag and `publish` unchecked. Review the recipe and try installing the package. Once the account, SSH key and package name are confirmed, enable publication and rerun with `publish` checked.

```sh
tag=$(gh release view --json tagName --jq .tagName)
gh workflow run aur.yml --ref main -f tag="$tag" -f publish=false
# After verification and key binding only
gh variable set AUR_PUBLISH_ENABLED --body true
gh workflow run aur.yml --ref main -f tag="$tag" -f publish=true
```

Each successful tagged **Release** run calls **AUR** with the published tag. Previews only build and test. Manual publication accepts the latest stable release. AUR uses the `master` branch. Identical retries do nothing. Downgrades and changed contents under the same version are rejected. For a packaging-only fix, raise `pkgrel`, e.g. `-f pkgrel=2` with the same tag. New upstream versions start at `1`. Rerun **AUR** alone after a transient failure. To pause pushes set `AUR_PUBLISH_ENABLED` to `false`.

## Arch Linux 安装

包名为 `audiorelaysharp-bin`，内含原生桌面程序、网页播放器、图标、菜单项和许可证，不用装 .NET SDK。

从 **v0.3.1** 起，GitHub 也提供 `audiorelaysharp-compatible-bin`，适用于支持 CX16 的旧款 x64 处理器。选择兼容版时，请在下面的 pacman 命令里使用这个包名。两版会安装到相同路径，只能选一个。自动提交到 AUR 的流程仍然只处理常规版。

从 **v0.2.6** 起，可直接在 [GitHub Releases](https://github.com/mysteriousmy/AudioRelaySharp/releases/latest) 下载两种架构的 Arch 安装包和校验清单 `SHA256SUMS`。AUR 首次上架前即可使用 pacman 安装。

把同一版本的校验文件和安装包放在干净目录下。Arch 包未做 PGP 签名，确认来源并检查对应文件显示 `OK` 后再安装。

```sh
sha256sum --check --ignore-missing SHA256SUMS
sudo pacman -U --needed ./audiorelaysharp-bin-*-"$(uname -m)".pkg.tar.zst
pacman -Qkk audiorelaysharp-bin
audiorelaysharp --check-local
```

从应用菜单启动 **AudioRelaySharp**，也可以运行 `audiorelaysharp`。使用 PipeWire 时需启用 WirePlumber 等会话管理器。已有 PulseAudio 的桌面可以直接使用。可选安装 `libdatachannel` 以使用浏览器 WebRTC。未安装时网页可用加密 WebSocket。

**首次上架后**，普通用户无需注册 AUR 账号。检查打包脚本后，任选一个助手安装。

```sh
paru -S audiorelaysharp-bin
# 或者
yay -S audiorelaysharp-bin
```

以后用 `paru -Syu` 或 `yay -Syu` 更新。通过 pacman 安装的同名包可以继续使用，无需重装。卸载命令为 `sudo pacman -R audiorelaysharp-bin`，用户配置会保留。

也可以下载 `aur-recipe`，解压后检查 `PKGBUILD`。安装 `base-devel` 后，在包含 `PKGBUILD` 的目录中用普通用户运行 `makepkg -si` 或 `paru -Bi .`。只想打包可执行 `paru -B .`。从 GitHub 已发布版本重新生成两种架构的包，见[上面的打包命令](#build-or-inspect-the-recipe)。

## 维护者操作

1. 按 [AUR 提交规范](https://wiki.archlinux.org/title/AUR_submission_guidelines)核对包名、依赖和许可证。AUR 仅接收 `PKGBUILD`、`.SRCINFO`、桌面入口和打包文件许可证。二进制文件来自 GitHub Release，两种架构分别校验 SHA-256。
2. 等[注册页面](https://aur.archlinux.org/register)开放后创建账号。登录后在「My Account → SSH Public Key」追加专用公钥的完整一行，只使用 `.pub` 文件。私钥在仓库外妥善备份。这把密钥可操作该账户维护的其他包。
3. GitHub 的 `aur-publish` 环境仅允许 `main` 分支和 `v*` 标签。在这个环境的 Secret 中保存 `AUR_SSH_KEY`，仓库变量 `AUR_PUBLISH_ENABLED` 初始设为 `false`。只有推送任务能使用私钥，连接时校验 [AUR 官方主机指纹](https://aur.archlinux.org/)。
4. 在「Actions → AUR → Run workflow」选 `main`，填入最新正式标签，先不勾选 `publish`。检查产物并试装。确认绑定成功且包名可用后，把仓库变量改为 `true`，再勾选 `publish` 运行。对应命令见[维护者设置](#maintainer-setup)。
5. 后续正式版本由 Release 成功发布后调用 AUR。分支试构建不上传。重复提交相同内容会跳过，禁止降级或覆盖同一版本。仅修正打包文件时，保留上游版本并把 `pkgrel` 从 `1` 加到 `2`。上游版本升级后从 `1` 开始。出错时只需重跑 AUR 工作流。将开关设回 `false` 可暂停提交。
