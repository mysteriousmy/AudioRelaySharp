## Lighter audio streaming and clearer buffer diagnostics · 降低音频传输开销，看清实际缓冲

- Windows, macOS and Android now include **libopus 1.6.1**. All nine Opus bitrates use the native codec. Linux keeps using the system library when available.
- Each connection reserves audio buffers only for the directions you use. TCP and browser WebSocket transfers allocate less memory during playback. The desktop now acknowledges browser-initiated WebSocket disconnects.
- Live meters update in place. Open **Stream details** on desktop or Android to see the active codec, your requested buffer, the actual target and what limits it.
- When enough audio is ready to play, the receive-only thread wakes less often. The defaults stay at **Opus 128 kbps** and **Movies & games · 10 ms**.

- Windows、macOS 和 Android 内置 **libopus 1.6.1**，九档 Opus 均使用原生编解码。Linux 继续优先使用系统库。
- 连接按实际收发方向准备缓冲，减少仅收听、仅发送时的内存占用。TCP 和浏览器 WebSocket 传输减少了播放期间的内存分配。浏览器主动断开时，桌面端会正确回发关闭确认。
- 传输台局部刷新实时数据。在桌面或 Android 上点击曲线图标，打开「传输详情」，即可查看编解码器、请求缓冲、实际目标，以及影响目标的因素。
- 仅收听时，已解码音频充足就减少播放线程唤醒。默认值仍为 **Opus 128 kbps** 和 **电影游戏 · 10 ms**。

### Downloads · 下载

Most computers can use **Standard**. For older x64 CPUs without SSE4.2 or POPCNT, choose **Compatible**. Both editions share settings and pairings.

大多数电脑选**常规版**。如果旧电脑的 64 位 CPU 缺少 SSE4.2 或 POPCNT，请选 **Compatible 兼容版**。两版共用设置和配对记录。

| Platform / 平台 | Standard · .NET 11 常规版 | Compatible · .NET 10 兼容版 |
| --- | --- | --- |
| Windows x64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-x64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-x64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-x64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-x64-compatible.zip) |
| Windows ARM64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-arm64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-arm64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-arm64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-win-arm64-compatible.zip) |
| Linux x64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-x64-compatible.tar.gz) |
| Linux ARM64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-linux-arm64-compatible.tar.gz) |
| Arch Linux x64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/audiorelaysharp-bin-0.3.4-1-x86_64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/audiorelaysharp-compatible-bin-0.3.4-1-x86_64.pkg.tar.zst) |
| Arch Linux ARM64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/audiorelaysharp-bin-0.3.4-1-aarch64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/audiorelaysharp-compatible-bin-0.3.4-1-aarch64.pkg.tar.zst) |

[Android 8+ · APK](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-android.apk) · [macOS 15+ · DMG](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-osx-universal.dmg) · [Mac ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-osx-universal.zip) · [Web](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-web.zip) · [Source](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/AudioRelaySharp-0.3.4-source.zip) · [SHA256SUMS](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.4/SHA256SUMS)

### Compatibility · 兼容范围

- **x64** · Standard requires x86-64-v2. Compatible still needs CX16 (CMPXCHG16B). We tested the latter on a QEMU Penryn CPU. 常规版需要 x86-64-v2，兼容版仍需 CX16。兼容版已通过 QEMU 模拟的酷睿 2 双核 Penryn 测试。
- **Windows** · Both x64 builds target Windows 7 SP1 or newer. Windows 7 support is experimental. Use WSS when WebRTC is unavailable. ARM64 requires Windows 10 or newer and only Standard requires LSE. Win7 SP1 x64 属于实验支持，网页端可回退到 WSS。ARM64 需要 Windows 10 或更新版本，常规版还需要 LSE。
- **Linux** · Both editions target glibc 2.27 (Ubuntu 18.04) with PipeWire or PulseAudio. Both ARM64 builds target Armv8-A. 两版都以 glibc 2.27 为最低目标，支持 X11 和 Wayland。ARM64 的指令集要求相同。
- **Android, macOS and Web** · The existing builds stay on .NET 11. Every desktop package includes the same browser player. 这三个平台沿用 .NET 11，桌面包均内置网页播放器。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.4/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.4/README.zh-CN.md) · [Tests / 兼容性验证](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.4/docs/verification.md) · [Changes / 变更记录](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.3.3...v0.3.4)

Verify downloads against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). First-time Windows setup preselects VB-CABLE. Clear the checkbox if you only want to listen. You can install it later in Routing. Setup selects CABLE In 16 Ch for incoming audio when available.

请核对下载文件的 SHA-256。Windows 程序未签名，macOS 仅有临时签名，未通过 Apple 公证。首次交互安装默认勾选 VB-CABLE，仅收听电脑声音时可取消。也可以在「音频路由」中安装，检测到 CABLE In 16 Ch 后自动将其设为接收端。VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 提供，欢迎[捐赠支持](https://vb-audio.com/Services/licensing.htm)。
