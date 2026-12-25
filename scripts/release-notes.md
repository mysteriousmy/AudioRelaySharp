## Update checks and smaller desktop executables · 版本提醒与桌面主程序瘦身

- **Settings → Updates** shows the installed version and checks GitHub for a new stable release. Desktop and Android check once a day while idle. The web player offers the same controls at the bottom of the page, with automatic checks off by default.
- **View release** opens the download page. You choose when to install. **Skip this version** silences just that reminder.
- On small Windows displays the initial window fits the work area so you can reach Settings without maximizing it.
- Both editions of Windows and Linux now pack the x64 and ARM64 main programs with **UPX 5.3.1**. The APK keeps its 16 KiB page alignment. macOS keeps its signed universal app. The web player uses Brotli.
- Updated to **AwAUI 0.3.21** and **AwAUI.Arc.Core 0.3.9**. Android uses the upstream Vulkan resize handling when you rotate the screen.

- **设置 → 软件更新** 可查看当前版本、手动检查 GitHub 正式版。桌面和 Android 默认每天在空闲时检查一次。网页播放器的开关在页面底部，默认关闭。
- 点「查看新版」打开下载页，自行选择安装时间。点「忽略此版本」只关闭该版本的提醒。
- Windows 首次打开窗口时会根据屏幕可用空间调整大小，小屏幕上也能直接点到底部的「设置」。
- Windows 和 Linux 的 x64、ARM64 常规版与兼容版均采用 **UPX 5.3.1** 压缩主程序。Android 保留 16 KiB 内存页对齐，macOS 保留通用程序签名，网页继续使用 Brotli。
- 升级到 **AwAUI 0.3.21** 和 **AwAUI.Arc.Core 0.3.9**，Android 旋转屏幕时使用上游的 Vulkan 尺寸调整逻辑。

### Downloads · 下载

Most computers can use **Standard**. For older x64 CPUs without SSE4.2 or POPCNT, choose **Compatible**. Both editions share settings and pairings.

大多数电脑选**常规版**。如果旧电脑的 64 位 CPU 缺少 SSE4.2 或 POPCNT，请选 **Compatible 兼容版**。两版共用设置和配对记录。

| Platform / 平台 | Standard · .NET 11 常规版 | Compatible · .NET 10 兼容版 |
| --- | --- | --- |
| Windows x64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-x64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-x64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-x64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-x64-compatible.zip) |
| Windows ARM64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-arm64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-arm64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-arm64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-win-arm64-compatible.zip) |
| Linux x64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-x64-compatible.tar.gz) |
| Linux ARM64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-linux-arm64-compatible.tar.gz) |
| Arch Linux x64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/audiorelaysharp-bin-0.3.3-1-x86_64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/audiorelaysharp-compatible-bin-0.3.3-1-x86_64.pkg.tar.zst) |
| Arch Linux ARM64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/audiorelaysharp-bin-0.3.3-1-aarch64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/audiorelaysharp-compatible-bin-0.3.3-1-aarch64.pkg.tar.zst) |

[Android 8+ · APK](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-android.apk) · [macOS 15+ · DMG](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-osx-universal.dmg) · [Mac ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-osx-universal.zip) · [Web](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-web.zip) · [Source](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/AudioRelaySharp-0.3.3-source.zip) · [SHA256SUMS](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.3.3/SHA256SUMS)

### Compatibility · 兼容范围

- **x64** · Standard requires x86-64-v2. Compatible still needs CX16 (CMPXCHG16B). We tested the latter on a QEMU Penryn CPU. 常规版需要 x86-64-v2，兼容版仍需 CX16。兼容版已通过 QEMU 模拟的酷睿 2 双核 Penryn 测试。
- **Windows** · Both x64 builds target Windows 7 SP1 or newer. Windows 7 support is experimental. Use WSS when WebRTC is unavailable. ARM64 requires Windows 10 or newer and only Standard requires LSE. Win7 SP1 x64 属于实验支持，网页端可回退到 WSS。ARM64 需要 Windows 10 或更新版本，常规版还需要 LSE。
- **Linux** · Both editions target glibc 2.27 (Ubuntu 18.04) with PipeWire or PulseAudio. Both ARM64 builds target Armv8-A. 两版都以 glibc 2.27 为最低目标，支持 X11 和 Wayland。ARM64 的指令集要求相同。
- **Android, macOS and Web** · The existing builds stay on .NET 11. Every desktop package includes the same browser player. 这三个平台沿用 .NET 11，桌面包均内置网页播放器。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.3/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.3/README.zh-CN.md) · [Tests / 兼容性验证](https://github.com/mysteriousmy/AudioRelaySharp/blob/v0.3.3/docs/verification.md) · [Changes / 变更记录](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.3.1...v0.3.3)

Verify downloads against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). First-time Windows setup preselects VB-CABLE. Clear the checkbox if you only want to listen. You can install it later in Routing. Setup selects CABLE In 16 Ch for incoming audio when available.

请核对下载文件的 SHA-256。Windows 程序未签名，macOS 仅有临时签名，未通过 Apple 公证。首次交互安装默认勾选 VB-CABLE，仅收听电脑声音时可取消。也可以在「音频路由」中安装，检测到 CABLE In 16 Ch 后自动将其设为接收端。VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 提供，欢迎[捐赠支持](https://vb-audio.com/Services/licensing.htm)。
