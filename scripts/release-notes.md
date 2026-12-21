## AudioRelaySharp v0.3.0

- **Linux x64 and ARM64** now target glibc 2.27 (Ubuntu 18.04). Existing PulseAudio desktops can share system sound, play incoming audio and create a virtual microphone for each connection. PipeWire remains the default on modern desktops.
- **Windows x64** adds experimental Windows 7 SP1 support in both the installer and portable build. The browser player falls back to secure WebSockets if the optional WebRTC library is unavailable. Windows ARM64 still targets Windows 10 on Arm or newer.
- **Audio** now uses the system libopus runtime on Linux. Earlier Windows versions capture the device mix directly and convert it to 48 kHz stereo.

**Older CPUs** · Windows and Linux x64 require [x86-64-v2](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/runtime#updated-minimum-hardware-requirements), including SSE4.2 and POPCNT. Windows ARM64 requires LSE.

## 更新内容

- **Linux x64 和 ARM64** 最低目标降到 glibc 2.27，对应 Ubuntu 18.04。已有 PulseAudio 的电脑可以直接收听、分享系统声音和按连接创建虚拟麦克风。新版桌面继续优先使用 PipeWire。
- **Windows x64** 安装包和便携版新增 Windows 7 SP1 实验兼容。可选 WebRTC 库不可用时，网页自动使用安全 WebSocket。Windows ARM64 仍需 Windows 10 on Arm 或更新版本。
- **音频** 在 Linux 下优先使用系统的 libopus 运行库。较早版本的 Windows 按设备混音格式采集，再转换为 48 kHz 双声道。

**旧电脑请先确认处理器** · Windows 和 Linux 的 x64 版需要 [x86-64-v2](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/runtime#updated-minimum-hardware-requirements)，包括 SSE4.2 和 POPCNT。Windows ARM64 版需要 LSE。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.0/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.0/README.zh-CN.md) · [Compatibility checks / 兼容性验证](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/docs/verification.md) · [Full changelog / 完整变更](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.2.6...v0.3.0)

| Platform / 平台 | Download / 下载 |
| --- | --- |
| Windows x64 / ARM64 | `-setup.exe` for installation, `.zip` for portable use |
| Linux x64 / ARM64 | `.deb` for Debian and Ubuntu, `.AppImage` or `.tar.gz` for other Linux desktops |
| Arch Linux | `audiorelaysharp-bin-…-x86_64.pkg.tar.zst` or `…-aarch64.pkg.tar.zst` · [pacman and AUR instructions / 安装指南](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.0/docs/aur.md) |
| macOS 15+ | Universal `.dmg` or `.zip` for Apple Silicon and Intel |
| Android 8+ | `android.apk` for arm64-v8a and x86_64 |
| Web | Included with desktop builds. The standalone client is in `web.zip`. |
| Source | `source.zip` includes build scripts and workflows. |

Download the matching CPU architecture. Verify the file against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). The installer does not install a driver.

Windows 请按处理器架构选择安装版或便携版。Linux 支持 Wayland 和 X11，可用 PipeWire 或 PulseAudio。Mac 通用版可打开 DMG 后拖入「应用程序」。Windows 程序未签名，Mac 仅有临时签名，未通过 Apple 公证。请按系统安全策略核验。

If you installed an Android development build, uninstall it before installing the official APK. This removes local settings and pairings. 使用开发证书签名的 Android 测试版需先卸载，卸载会删除本地设置和配对记录。
