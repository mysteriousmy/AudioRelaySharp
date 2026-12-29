## AudioRelaySharp 0.6.2 · Lower desktop memory use / 降低桌面内存占用

- The desktop dashboard finds nearby devices without opening the local audio device list. Routing, microphone controls and connections load it when needed.
- Linux uses less memory for network discovery and PipeWire device scans. In one Linux x64 test, the idle audio service went from 69 to 31 MiB RSS. Results vary by system.
- The window skips redundant service updates while idle and draws the waveform with fewer temporary allocations. Live meters and pairing prompts keep updating.
- On first launch, Linux uses Simplified Chinese for Chinese locales and English everywhere else. Existing language preferences are preserved. AppImages launched from an externally mounted directory can now start the audio service.
- Android now has separate ARM64, ARM32 and x86_64 downloads. On x86_64, install the dedicated APK manually once to switch from the previous combined build.
- Before updating, close the window and stop any background service. For portable installs, replace the entire folder so the window and CLI stay in sync.

- 桌面首页可以直接发现附近设备。打开音频路由、麦克风、快捷场景或建立连接时，再读取本机音频设备。
- Linux 减少了局域网搜索和 PipeWire 设备扫描的内存占用。一次 Linux x64 对照测试中，空闲音频服务的常驻内存从约 69 降到 31 MiB。实际结果因设备而异。
- 窗口空闲时跳过重复的状态数据，波形绘制减少临时分配。音量表和配对请求继续实时更新。
- Linux 首次启动时，中文环境默认显示简体中文，其他环境默认显示英文。升级保留已有选择，修复由外部工具挂载 AppImage 时音频服务可能无法启动的问题。
- Android 新增 ARM32 支持。ARM64、ARM32 和 x86_64 分包下载。旧版 x86_64 用户请手动下载一次对应的 APK 覆盖安装。
- 升级前请退出窗口并停止后台音频服务。便携版请完整替换应用目录，保持窗口程序和命令行服务版本一致。

### Downloads · 下载

Most computers can use **Standard**. For older x64 CPUs without SSE4.2 or POPCNT, choose **Compatible**. Both editions share settings and pairings.

大多数电脑选**常规版**。如果旧电脑的 64 位 CPU 缺少 SSE4.2 或 POPCNT，请选 **Compatible 兼容版**。两版共用设置和配对记录。

| Platform / 平台 | Standard · .NET 11 常规版 | Compatible · .NET 10 兼容版 |
| --- | --- | --- |
| Windows x64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-x64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-x64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-x64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-x64-compatible.zip) |
| Windows ARM64 | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-arm64-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-arm64.zip) | [Setup](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-arm64-compatible-setup.exe) · [ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-win-arm64-compatible.zip) |
| Linux x64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-x64-compatible.tar.gz) |
| Linux ARM64 | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64.tar.gz) | [DEB](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64-compatible.deb) · [AppImage](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64-compatible.AppImage) · [tar.gz](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-linux-arm64-compatible.tar.gz) |
| Arch Linux x64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/audiorelaysharp-bin-0.6.2-1-x86_64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/audiorelaysharp-compatible-bin-0.6.2-1-x86_64.pkg.tar.zst) |
| Arch Linux ARM64 | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/audiorelaysharp-bin-0.6.2-1-aarch64.pkg.tar.zst) | [pacman](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/audiorelaysharp-compatible-bin-0.6.2-1-aarch64.pkg.tar.zst) |

**Android 8+** · [ARM64 · arm64-v8a](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-android.apk) · [ARM32 · armeabi-v7a](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-android-arm32.apk) · [x86_64](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-android-x86_64.apk)

Most phones use ARM64. Choose ARM32 for a 32-bit ARM system with NEON. Install one APK. 大多数手机选 ARM64，32 位 ARM 系统选 ARM32，x86_64 模拟器选 x86_64，三者只需安装一个。

[macOS 15+ · DMG](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-osx-universal.dmg) · [Mac ZIP](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-osx-universal.zip) · [Web](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-web.zip) · [Source](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/AudioRelaySharp-0.6.2-source.zip) · [SHA256SUMS](https://github.com/mysteriousmy/AudioRelaySharp/releases/download/v0.6.2/SHA256SUMS)

### Compatibility · 兼容范围

- **x64** · Standard requires x86-64-v2. Compatible still needs CX16 (CMPXCHG16B). We tested the latter on a QEMU Penryn CPU. 常规版需要 x86-64-v2，兼容版仍需 CX16。兼容版已通过 QEMU 模拟的酷睿 2 双核 Penryn 测试。
- **Windows** · Both x64 builds target Windows 7 SP1 or newer. Windows 7 support is experimental. Use WSS when WebRTC is unavailable. ARM64 requires Windows 10 or newer and only Standard requires LSE. Win7 SP1 x64 属于实验支持，网页端可回退到 WSS。ARM64 需要 Windows 10 或更新版本，常规版还需要 LSE。
- **Linux** · Both editions target glibc 2.27 (Ubuntu 18.04) with PipeWire or PulseAudio. Both ARM64 builds target Armv8-A. 两版都以 glibc 2.27 为最低目标，支持 X11 和 Wayland。ARM64 的指令集要求相同。
- **Android, macOS and Web** · The existing builds stay on .NET 11. Every desktop package includes the same browser player. 这三个平台沿用 .NET 11，桌面包均内置网页播放器。

[English guide](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/README.md) · [简体中文教程](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/README.zh-CN.md) · [Tests / 兼容性验证](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/docs/verification.md#release-062) · [Changes / 变更记录](https://github.com/mysteriousmy/AudioRelaySharp/compare/v0.6.1...v0.6.2)

Verify downloads against `SHA256SUMS`. Windows programs are unsigned. macOS builds are ad-hoc signed without Developer ID or notarization. The optional [VB-CABLE from VB-Audio](https://www.vb-cable.com/) is donationware. [Please support the authors](https://vb-audio.com/Services/licensing.htm). First-time Windows setup preselects VB-CABLE. Clear the checkbox if you only want to listen. You can install it later in Routing. Setup selects CABLE In 16 Ch for incoming audio when available.

请核对下载文件的 SHA-256。Windows 程序未签名，macOS 仅有临时签名，未通过 Apple 公证。首次交互安装默认勾选 VB-CABLE，仅收听电脑声音时可取消。也可以在「音频路由」中安装，检测到 CABLE In 16 Ch 后自动将其设为接收端。VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 提供，欢迎[捐赠支持](https://vb-audio.com/Services/licensing.htm)。
