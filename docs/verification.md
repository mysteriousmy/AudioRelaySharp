# AudioRelaySharp verification · 验证记录

## 0.3.0 Desktop compatibility · 桌面兼容

The [pre-release workflow](https://github.com/mysteriousmy/AudioRelaySharp/actions/runs/50864129593) verified 17 packages. Its Linux jobs used native x64 and ARM64 runners with Ubuntu 18.04 user space in containers. The audio checks used private devices and a generated 1 kHz tone. They do not measure Wi-Fi or physical end-to-end latency. The Windows 7 checks used an isolated QEMU guest. Compatibility with these older platforms is maintained by this project, outside the .NET 11 [supported OS list](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md).

| Target | Checks |
| --- | --- |
| Ubuntu 18.04 x64 | Verified glibc 2.27, APT installation, AppImage extract-and-run, portable launch, X11 window and local pairing. PulseAudio 11.1 virtual speaker → monitor → Opus/UDP or PCM/TCP → virtual microphone. Verified module removal. |
| Ubuntu 18.04 ARM64 | Verified glibc 2.27 on a native ARM64 runner. Installed the deb and checked all three formats, X11 and PulseAudio monitor → Opus/UDP → virtual microphone. Also verified local pairing under QEMU user emulation. |
| Modern Linux x64 | Tested native PipeWire per-peer routing, monitor capture and Opus/UDP in a private graph. |
| Windows 7 SP1 x64 | Ran the x64 Setup and uninstaller. The installed EXE matched the portable build byte for byte. Started the desktop, enumerated HDA endpoints and checked WASAPI loopback, identity reload, pairing, UDP/Opus and HTTPS. The desktop received music from a second local peer. A protocol test client received PCM over WSS after interactive approval. The optional WebRTC DLL was unavailable in this guest. |

Ubuntu 18.04 的两种架构都在对应的原生 CPU 上使用容器验证，覆盖三种发行格式、X11 和 PulseAudio。Windows 7 SP1 x64 在 QEMU 中完成安装、播放、回采和卸载测试。安装后的主程序与便携包逐字节一致。测试使用隔离虚拟声卡，未测试实体声卡或第三方虚拟驱动。网页测试使用 HTTPS/WSS 协议客户端，没有测试旧版浏览器。Linux 的音频诊断和安装包验证步骤见[构建指南](build.md#linux-x64)。

## 0.2.6 Android startup · Android 启动修复

Before merging [#1](https://github.com/mysteriousmy/AudioRelaySharp/pull/1), we reproduced the v0.2.5 crash on the Android 17 API 37.0 image. Android reported a successful launch, then the process exited in `PhoneWindow.getInsetsController()`. We checked the foreground activity, process and crash log for each run. The [merged revision](https://github.com/mysteriousmy/AudioRelaySharp/actions/runs/50837956275) also passed 76 .NET tests and 16 browser tests.

| Android 17 x86_64 image | Official v0.2.5 | Cold starts with the fix |
| --- | --- | --- |
| 37.0, 4 KiB pages | Crashed | 5/5 |
| 37.1, 16 KiB pages | Started | 5/5 |

The test APK was built from the patch with NativeAOT and a development certificate. Both emulators kept the correct status and navigation bar icon contrast after a theme change, restart and resume. Both also reached the main screen after declining the initial permissions. These checks cover emulators only.

旧版在 Android 17 的 37.0 镜像上报告启动成功后闪退。在两台 x86_64 模拟器上，修补版各通过 5 次冷启动，切换主题、重启、从后台恢复以及首次拒绝通知和局域网权限后都能正常显示。上述结果来自合并前的开发签名包，未覆盖 ARM64 真机。

## 0.2.5 release rehearsal · 发布演练

The [GitHub Actions rehearsal](https://github.com/mysteriousmy/AudioRelaySharp/actions/runs/50798344804) on 2026-12-21 used [commit dd38188](https://github.com/mysteriousmy/AudioRelaySharp/commit/dd381884b6ace9776b04976439a75d7e16a88248). All 76 .NET tests and 16 browser tests passed with no skips. The rehearsal produced 15 packages. Tag builds repeat these checks and add Android release signing and publication. See the [release guide](releasing.md) for the certificate digest and steps to repeat the checks.

| Target | What ran in the rehearsal |
| --- | --- |
| Linux x64 and ARM64 | Extracted the Debian package, checked the desktop entry and compared the installed files against the portable build. Ran the local audio check in all three layouts, including the AppImage in extract-and-run mode. |
| Windows x64 and ARM64 | Installed per user to a path containing spaces. Compared the files to the portable ZIP. Ran the audio loopback and WebRTC configuration checks, then uninstalled. |
| macOS 15 | Ran the idle UDP shutdown test. Built a universal app, mounted the DMG, checked both CPU slices, the signature and Applications link, then ran an Opus loopback inside the image. |
| Android | Checked two NativeAOT ABIs and 16 KiB ZIP alignment. A rehearsal APK uses a development certificate. |
| Web and source | Checked the WebAssembly modules and compared all desktop web assets to the web archive. Compared source files against the checkout. |

These tests use synthetic audio. They do not measure physical microphone or speaker latency, authorize OS capture prompts, test SmartScreen or Gatekeeper, or install a third-party audio driver. The Mac job launches the runner's native architecture. Both slices are inspected, but only one executes. Android package checks do not launch the app on a phone.

## Local PipeWire loopback · 本机音频回环

A separate run used the Linux x64 portable package downloaded from the rehearsal. The sender and receiver used a private PipeWire session, a virtual source and sink, and loopback networking. This test uses a generated 1 kHz signal without accessing a physical microphone.

```sh
# In the repository, with the portable archive extracted to the current directory
bash scripts/test-pipewire.sh ./AudioRelaySharp-0.2.5-linux-x64/AudioRelaySharp 30 --opus=128 --buffer=10
```

| 观测项 | 本次结果 |
| --- | --- |
| 音频设置 | 48 kHz，Opus 128 kbps，5 ms 帧，10 ms 缓冲，UDP |
| 测试长度与检测频率 | 30 秒，1000.00 Hz |
| 含预热的发送与接收 | 6,229 包发出，6,229 包收到 |
| 缺包、迟到、重新缓冲 | 均为 0 |
| 采集跳过、播放跳过、有效信号期间短读 | 均为 0 |
| 播放队列峰值 | 10 ms |

本机测试将两端放在同一个隔离网络中，只启用回环接口。结果反映该次软件音频链路的表现。真实局域网、蓝牙、系统驱动和硬件延迟仍需在目标设备上单独测量。

[试构建记录](https://github.com/mysteriousmy/AudioRelaySharp/actions/runs/50798344804)包含 Windows 双架构安装与卸载、Linux 三种包的运行、Mac 磁盘映像挂载和签名检查、Android 双架构检查，以及网页和源码内容比对。正式签名和公开发布仅在版本标签上执行。[发布指南](releasing.md#中文操作速查)列出了复核步骤。Windows 程序未签名，Mac 使用 ad-hoc 签名，未经过 Apple 公证。本轮没有在实体手机上验证录音授权和音频采集。

## Earlier tests · 历史记录

- [0.2.4 — Linux 窗口操作、Wayland、X11 与音频](verification-0.2.4.md)
- [0.2.3 — Windows、macOS 与浏览器](verification-0.2.3.md)
- [0.2.2](verification-0.2.2.md) · [0.2.1](verification-0.2.1.md) · [0.2.0](verification-0.2.0.md) · [0.1.0](verification-0.1.0.md)
