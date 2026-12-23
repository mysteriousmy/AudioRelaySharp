## Use your phone as a Windows microphone · 用手机给 Windows 当麦克风

- Windows Setup can now install **VB-CABLE**. You can also install it in **Routing** without unpacking a ZIP. When the driver is ready, AudioRelaySharp selects **CABLE In 16 Ch** for incoming streams if available. Pick **CABLE Output** as the microphone in your calling app. [Setup guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.2/docs/VB-CABLE.md)
- If Windows briefly holds an audio device during reconnection, AudioRelaySharp retries opening it. When it stays busy, the browser reports the problem and the PC shows the device and error code.
- Updated to **AwAUI 0.3.10** and **AwA.Arc 0.3.4**. AwAUI now handles Vulkan presentation on Windows and maximization on X11. Linux keeps native Wayland even when the compositor cannot draw title bars.

- Windows 安装器和「音频路由」都能直接安装 **VB-CABLE**，无需手动解压。安装后检测到 **CABLE In 16 Ch** 时，应用会将其设为默认接收设备。会议软件里的麦克风请选择 **CABLE Output**。[安装说明](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.2/docs/VB-CABLE.md)
- 重连时，如果 Windows 音频设备短暂被占用，应用会自动重试。若设备仍被占用，浏览器会提示原因，电脑端会显示设备名和错误码。
- 升级至 **AwAUI 0.3.10** 和 **AwA.Arc 0.3.4**。Windows Vulkan 窗口绘制和 X11 最大化已采用上游修复。Linux 使用框架的新选项，即使桌面不提供系统标题栏也能优先使用原生 Wayland。

### Downloads · 下载

Most computers can use **Standard**. For older x64 CPUs without SSE4.2 or POPCNT, choose **Compatible**. Both editions share settings and pairings.

大多数电脑选**常规版**。如果旧电脑的 64 位 CPU 缺少 SSE4.2 或 POPCNT，请选 **Compatible 兼容版**。两版共用设置和配对记录。

| Platform / 平台 | Standard · .NET 11 常规版 | Compatible · .NET 10 兼容版 |
| --- | --- | --- |
| Windows x64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-x64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-x64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-x64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-x64-compatible.zip) |
| Windows ARM64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-arm64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-arm64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-arm64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-win-arm64-compatible.zip) |
| Linux x64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-x64-compatible.tar.gz) |
| Linux ARM64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-linux-arm64-compatible.tar.gz) |
| Arch Linux x64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/audiorelaysharp-bin-0.3.2-1-x86_64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/audiorelaysharp-compatible-bin-0.3.2-1-x86_64.pkg.tar.zst) |
| Arch Linux ARM64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/audiorelaysharp-bin-0.3.2-1-aarch64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/audiorelaysharp-compatible-bin-0.3.2-1-aarch64.pkg.tar.zst) |

[Android 8+ · APK](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-android.apk) · [macOS 15+ · DMG](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-osx-universal.dmg) · [Mac ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-osx-universal.zip) · [Web](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-web.zip) · [Source](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/AudioRelaySharp-0.3.2-source.zip) · [SHA256SUMS](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.2/SHA256SUMS)

### Compatibility · 兼容范围

- **x64** · Standard requires x86-64-v2. Compatible still needs CX16 (CMPXCHG16B). We tested the latter on a QEMU Penryn CPU. 常规版需要 x86-64-v2，兼容版仍需 CX16。兼容版已通过 QEMU 模拟的酷睿 2 双核 Penryn 测试。
- **Windows** · Both x64 builds target Windows 7 SP1 or newer. Windows 7 support is experimental. Use WSS when WebRTC is unavailable. ARM64 requires Windows 10 or newer and only Standard requires LSE. Win7 SP1 x64 属于实验支持，网页端可回退到 WSS。ARM64 需要 Windows 10 或更新版本，常规版还需要 LSE。
- **Linux** · Both editions target glibc 2.27 (Ubuntu 18.04) with PipeWire or PulseAudio. Both ARM64 builds target Armv8-A. 两版都以 glibc 2.27 为最低目标，支持 X11 和 Wayland。ARM64 的指令集要求相同。
- **Android, macOS and Web** · The existing builds stay on .NET 11. Every desktop package includes the same browser player. 这三个平台沿用 .NET 11，桌面包均内置网页播放器。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.2/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.2/README.zh-CN.md) · [Tests / 兼容性验证](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.2/docs/verification.md) · [Changes / 变更记录](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.3.1...v0.3.2)

Verify downloads against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). First-time Windows setup preselects VB-CABLE. Clear the checkbox if you only want to listen. You can install it later in Routing. Setup selects CABLE In 16 Ch for incoming audio when available.

请核对下载文件的 SHA-256。Windows 程序未签名，macOS 仅有临时签名，未通过 Apple 公证。首次交互安装默认勾选 VB-CABLE，仅收听电脑声音时可取消。也可以在「音频路由」中安装，检测到 CABLE In 16 Ch 后自动将其设为接收端。VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 提供，欢迎[捐赠支持](https://vb-audio.com/Services/licensing.htm)。
