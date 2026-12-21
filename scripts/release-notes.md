## AudioRelaySharp v0.2.6

- **Android** — Fixed a startup crash on some Android 17 devices. The app now checks that the window is ready before adjusting the status and navigation bar icons. Install this APK over the official v0.2.5 APK to keep your settings and pairings. Thanks to [@dragove](https://github.com/dragove) for [#1](https://github.com/mysteriousmy/AudioRelaySharp/pull/1).
- **Arch Linux** — The release now includes native `.pkg.tar.zst` packages for x86_64 and aarch64. Download the package for your CPU and install it with pacman.

## 更新内容

- **Android** 修复部分 Android 17 设备启动闪退的问题。应用会在窗口就绪后设置状态栏和导航栏图标的明暗。使用官方 v0.2.5 的用户可直接覆盖安装，保留设置和配对记录。感谢 [@dragove](https://github.com/dragove) 提交的 [#1](https://github.com/mysteriousmy/AudioRelaySharp/pull/1)。
- **Arch Linux** 正式版首次提供 x86_64 和 aarch64 两种架构的 `.pkg.tar.zst` 包。下载后用 pacman 安装，无需 AUR 账号。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.2.6/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.2.6/README.zh-CN.md) · [Full changelog / 完整变更](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.2.5...v0.2.6)

| Platform / 平台 | Download / 下载 |
| --- | --- |
| Windows x64 / ARM64 | `-setup.exe` for installation, `.zip` for portable use |
| Linux x64 / ARM64 | `.deb` for Debian and Ubuntu, `.AppImage` or `.tar.gz` for other PipeWire desktops |
| Arch Linux | `audiorelaysharp-bin-…-x86_64.pkg.tar.zst` or `…-aarch64.pkg.tar.zst` · [pacman and AUR instructions / 安装指南](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.2.6/docs/aur.md) |
| macOS 15+ | Universal `.dmg` or `.zip` for Apple Silicon and Intel |
| Android 8+ | `android.apk` for arm64-v8a and x86_64 |
| Web | Included with desktop builds. The standalone client is in `web.zip`. |
| Source | `source.zip` includes build scripts and workflows. |

Download the matching CPU architecture. Verify the file against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). The installer does not install a driver.

Windows 请按处理器架构选择安装版或便携版。Linux 支持 Wayland 和 X11，需要 PipeWire。Mac 通用版可打开 DMG 后拖入「应用程序」。Windows 程序未签名，Mac 仅有临时签名，未通过 Apple 公证。请按系统安全策略核验。

If you installed an Android development build, uninstall it before installing the official APK. This removes local settings and pairings. 使用开发证书签名的 Android 测试版需先卸载，卸载会删除本地设置和配对记录。
