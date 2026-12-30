<p align="center"><img src="assets/relay-128.png" width="76" alt=""></p>

<h1 align="center">AudioRelaySharp</h1>

<p align="center"><a href="README.md">English</a> · <strong>简体中文</strong></p>

<h3 align="center"><a href="https://mysteriousmy.github.io/AudioRelaySharp/index-zh-CN.html">官网</a> · 📖 <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/index-zh-CN.html">中文使用教程</a> · <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/index.html">User guide</a></h3>

<p align="center">
  手机当电脑麦克风 · <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/phone-mic-zh-CN.html">Android App</a> / <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/browser-mic-zh-CN.html">免安装网页版</a><br>
  <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/listen-zh-CN.html">用手机听电脑声音</a> ·
  <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/headset-zh-CN.html">消除双向耳返</a> ·
  <a href="https://mysteriousmy.github.io/AudioRelaySharp/docs/troubleshooting-zh-CN.html">常见问题排查</a>
</p>

<p align="center">
  <a href="docs/guide.zh-CN.md"><strong>防耳返与降噪设置</strong></a> ·
  <a href="docs/cli.md">命令行与终端</a> ·
  <a href="https://mysteriousmy.github.io/AudioRelaySharp/downloads-zh-CN.html">下载最新版</a> ·
  <a href="#安装方式">安装方式</a> · <a href="#使用教程">首次连接</a> ·
  <a href="#自编译">自编译</a> · <a href="#许可协议">许可</a>
</p>

**在同一局域网内，把电脑声音传给手机，把手机用作麦克风，或者为不同应用分配独立的播放与录音设备。** 支持双向传输、多设备同时连接、USB 网络共享和浏览器接入。无账号、广告、订阅或麦克风时长限制。

![AudioRelaySharp 传输台](docs/images/desktop.png)

## 功能介绍

- **双向音频** 可以只听电脑声音、只发送手机麦克风，或同时收发。支持逐台调节音量和静音，也可以暂停全部传输。
- **防耳返** 「快捷场景 → 耳机双向」自动分开电脑声音和手机麦克风。[查看会议或游戏里该选哪个输入](docs/guide.zh-CN.md#headset)。
- **麦克风调音** 录一次 4 秒试音，对比处理前后。提供人声预设、十段均衡器、按住说话和三种按需下载的本地 AI 降噪模型，支持 GTCRN、DeepFilterNet 3 和 DeepFilterNet 2。
- **独立音频服务** 在「设置 → 音频服务」里启动、停止或重启。默认随窗口退出，关掉「关闭窗口时停止服务」就能在退出后继续传输。窗口和[命令行、终端面板](docs/cli.md)可控制同一进程。
- **游戏中快速闭麦** [录制静音或按住说话的快捷键](docs/guide.zh-CN.md#mute)。Wayland 可查看系统分配的按键，也能复制桌面绑定。Android 可在设置里检查后台运行限制。
- **传输与恢复** 原生端支持 UDP 自适应丢包恢复、双向独立码率、手动输入 IPv6 和 ADB USB 直连。
- **多设备路由** Linux 可通过 PipeWire 或 PulseAudio 为每台设备创建独立的虚拟扬声器和麦克风。Windows 和 macOS 可以使用已有的声卡端点或虚拟音频线。
- **局域网直连** 支持自动发现、手动填写地址、扫码打开网页。授权前可以核对配对码和请求的声音方向。
- **音质与延迟** 支持 Opus 和 PCM，可边听边调播放缓冲，查看抖动、缺帧、队列和时钟补偿。
- **界面与交互** 提供中英文、六种强调色、深浅模式和减少动效选项。Linux 和 Windows 共用自定义标题栏。Linux 原生支持 Wayland 和 X11。

<p>
  <img src="docs/images/android.png" width="30%" alt="Android 双向音频">
  <img src="docs/images/metrics.png" width="30%" alt="网络与播放设备统计">
  <img src="docs/images/browser.png" width="33%" alt="浏览器双向连接">
</p>

## 安装方式

从 [GitHub Releases](https://github.com/mysteriousmy/AudioRelaySharp/releases/latest) 按下表中的文件名后缀选择安装包。64 位 Intel 和 AMD 处理器选择 **x64**，64 位 Arm 处理器选择 **arm64**。使用发布包无需另装 .NET。两端请使用 AudioRelaySharp 或内置网页，本项目的协议与官方 AudioRelay 不互通。

### 常规版和兼容版怎么选？

大多数电脑直接选**常规版**。如果旧电脑的 64 位处理器缺少 SSE4.2 或 POPCNT，可以试试 **Compatible 兼容版**。例如，支持 CX16 的酷睿 2 双核可下载 `win-x64-compatible-setup.exe` 或 `linux-x64-compatible.deb`。两版功能和音频协议相同，能互相连接，每台设备选一版即可。

| 处理器 | 常规版 · .NET 11 NativeAOT | Compatible 兼容版 · .NET 10 NativeAOT |
| --- | --- | --- |
| Windows 或 Linux x64 | x86-64-v2，含 SSE4.2 和 POPCNT | x86-64 且支持 CX16（CMPXCHG16B） |
| Windows ARM64 | Armv8-A 且支持 LSE 原子指令 | Armv8-A |
| Linux ARM64 | Armv8-A | Armv8-A，指令集门槛相同 |

兼容版文件名在架构后多了 `-compatible`，Arch 包名为 `audiorelaysharp-compatible-bin`。切换版本前请先退出应用。两版共用设置，Windows 安装路径相同，Linux 系统安装包会互相替换。打开「设置」或运行 `AudioRelaySharp --version` 可确认当前版本。

在旧款 Linux x64 电脑上可用 `grep -m1 '^flags' /proc/cpuinfo` 查看有无 `cx16`。性能有限时，可以打开「设置 → 减少动态效果」，降低波形刷新频率。另见 [.NET 11 硬件要求](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/runtime#updated-minimum-hardware-requirements)和[已验证的 CPU 型号](docs/verification.md)。系统和依赖库也须支持该处理器。

### 安装包格式

| 平台 | 使用方式 |
| --- | --- |
| Windows 安装版 | 按架构选择 `win-x64-setup.exe` 或 `win-arm64-setup.exe`，安装到当前用户目录后从开始菜单启动。首次交互安装默认勾选 VB-CABLE，仅收听电脑声音时可取消勾选。 |
| Windows 便携版 | 解压 `win-x64.zip` 或 `win-arm64.zip`，打开 `AudioRelaySharp.exe`。请保留旁边的 `Web` 文件夹和 `datachannel.dll`。 |
| Debian、Ubuntu | 选择 `linux-x64.deb` 或 `linux-arm64.deb`。用 APT 安装后从应用菜单启动，或执行 `audiorelaysharp`。 |
| Arch Linux 及衍生版 | 从 Releases 下载文件名以 `x86_64.pkg.tar.zst` 或 `aarch64.pkg.tar.zst` 结尾的包，按[安装指南](docs/aur.md#arch-linux-安装)用 pacman 安装。 |
| 其他 Linux | 选择 `linux-x64.AppImage` 或 `linux-arm64.AppImage`，添加执行权限后直接运行。也可以下载同架构的 `.tar.gz`。 |
| macOS 15+ | 打开 `osx-universal.dmg`，把应用拖到「应用程序」。也可以解压 `osx-universal.zip`，保留完整的 `AudioRelaySharp.app`。同一份应用支持 Apple Silicon 和 Intel。 |
| Android 8+ · ARM64 | 大多数手机和平板选 `android.apk`（`arm64-v8a`）。按需允许局域网和通知权限，发送麦克风时再授予录音权限。 |
| Android 8+ · ARM32 | 运行 32 位 Android、支持 NEON 的 ARMv7 设备选 `android-arm32.apk`（`armeabi-v7a`）。部分 64 位芯片的手机也装了 32 位系统。 |
| Android 8+ · x86_64 | Intel、AMD 设备或 x86_64 模拟器选 `android-x86_64.apk`。从旧双架构版升级时，请手动下载一次这个包并覆盖安装。 |
| 浏览器 | 电脑上点击「浏览器连接」并开启，手机扫码或用现代浏览器访问电脑给出的 HTTPS 地址。桌面包内含网页，无需另行下载 Web 包。 |
| 源码 | `source.zip` 内含源码、字体、构建脚本及 GitHub Actions 工作流。 |

### Windows 系统要求

- **x64 安装版和便携版** 最低目标为 **Windows 7 SP1**，Win7 属于实验兼容。普通 64 位 Intel 和 AMD 电脑选 x64。
- **ARM64** 最低目标仍为 **Windows 10 on Arm**。
- Win7 的配对私钥保存在当前 Windows 用户的密钥容器中。换电脑或系统账户后，让应用新建配置并重新配对。单独复制 `identity.cng` 无法迁移私钥。可选 WebRTC 库无法加载时，网页会使用安全 WebSocket。遇到显卡兼容问题可通过 `AudioRelaySharp.exe --software` 启动。第三方虚拟音频线有独立的驱动要求。

### Linux 安装示例

Linux 首次启动时依次读取 `LC_ALL`、`LC_MESSAGES`、`LANG` 中第一个非空值。中文环境默认显示简体中文，其他环境默认显示英文。可在「Settings → 简体中文」或「设置 → English」中切换，升级保留已选语言。

x64 和 ARM64 发布包的最低目标都是 **glibc 2.27**，对应 **Ubuntu 18.04**。这里列的是本项目实测的兼容范围。旧系统已超出 [.NET 11 官方支持范围](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md)，日常使用建议选择仍有安全维护的系统。

- 新版桌面推荐 PipeWire 0.3.50 及以上版本、WirePlumber 等会话管理器和包含 `pw-dump` 的工具包。
- 较老的桌面可以继续用 PulseAudio。应用通过 `libpulse` 传输音频，通过 `pactl` 管理虚拟设备。在 Ubuntu 18.04 上推荐安装 DEB，以便自动补齐依赖，并保持系统的 PulseAudio 服务运行。
- 便携包依赖系统的 OpenSSL、ICU、字体和窗口系统库。Debian 和 Ubuntu 安装 `libopus0` 后即可使用系统的 Opus 编解码器。

先用 `uname -m` 确认架构，在只包含一个版本的下载目录里选择**其中一种**方式。若输出为 `aarch64`，把下面的 `x64` 改为 `arm64`。
安装兼容版时，下面的 `linux-x64` 改为 `linux-x64-compatible` 或 `linux-arm64-compatible`，Arch 包名改为 `audiorelaysharp-compatible-bin`。

```sh
# Debian 或 Ubuntu
sudo apt install ./AudioRelaySharp-*-linux-x64.deb

# Arch Linux，目录中只保留一个版本
sudo pacman -U --needed ./audiorelaysharp-bin-*-"$(uname -m)".pkg.tar.zst

# AppImage
chmod +x AudioRelaySharp-*-linux-x64.AppImage
./AudioRelaySharp-*-linux-x64.AppImage

# 便携压缩包
tar -xzf AudioRelaySharp-*-linux-x64.tar.gz
./AudioRelaySharp-*-linux-x64/AudioRelaySharp
```

**Arch Linux** 安装包内含网页播放器、命令行入口、应用菜单项和图标。校验方式、本地 `paru` 构建，以及 AUR 首次上架后可用的 `paru` 和 `yay` 命令，见 [Arch 安装与 AUR 发布指南](docs/aur.md#arch-linux-安装)。

若自动检测选错了音频服务，可以用 `ARS_LINUX_AUDIO=pulse audiorelaysharp` 或 `ARS_LINUX_AUDIO=pipewire audiorelaysharp` 手动指定。如果系统没有 FUSE，可以在运行 AppImage 时加上 `--appimage-extract-and-run`。

### 安装前注意

- **Windows** 主程序和安装器未做 Authenticode 签名。收听系统声音无需额外驱动。可选的 WebRTC 库可能需要 [Microsoft Visual C++ 运行库](https://learn.microsoft.com/zh-cn/cpp/windows/latest-supported-vc-redist)，也可以通过 WSS 连接网页。
- **Mac** 应用使用 ad-hoc 签名，没有 Developer ID 签名和 Apple 公证，Gatekeeper 可能阻止运行。请遵循系统安全策略。首次使用按需允许本地网络、系统音频录制或麦克风访问。详见 [Mac 指南](docs/macos.md)。
- **Android** 从 v0.2.5 起使用项目专用签名。旧开发测试版无法直接覆盖升级，卸载会丢失本地设置和配对记录。之后使用相同密钥签名的发行版可正常升级。参见[发行证书指纹](docs/releasing.md#android-key-management)。
- **校验** 从同一版本下载 `SHA256SUMS`。Linux 执行 `sha256sum --ignore-missing -c SHA256SUMS`。macOS 使用 `shasum -a 256 文件名`，PowerShell 使用 `Get-FileHash 文件名 -Algorithm SHA256`，逐项比对对应文件的摘要。校验值用于检查文件完整性，代码签名另行验证。

## 检查更新

桌面和 Android 客户端可在 **设置 → 软件更新** 点「检查更新」。自动检查默认开启。应用启动至少 15 秒后，会在窗口可见且空闲时查询一次。检查成功后间隔 24 小时，失败后等一小时再试。关闭自动检查后仍可手动查询。

**网页播放器**的开关在页面底部，默认关闭，选择只对当前站点生效。要更新随桌面版提供的网页，请先更新共享端，再刷新页面。

检查时会通过 HTTPS 查询 GitHub 上的最新正式版。GitHub 可以看到请求来源的 IP 地址，请求中不含音频、设备名称或配对信息。更新弹窗列出新版本的主要变化。「下载对应版本」会在浏览器中打开本机对应的 GitHub 安装包。没有匹配的文件时可前往发布页。下载并核对文件后，运行安装包或手动替换便携版。「忽略此版本」只收起该版本的提醒，仍可在设置中查看。

Windows 和 Linux 的常规版、兼容版均使用 UPX 压缩主程序。部分安全软件可能会对压缩程序发出警告。请核对发布页的 `SHA256SUMS`。需要未压缩的程序时，可按[构建说明](docs/build.md)在本地运行 `dotnet publish`。

## 使用教程

电脑打开「快捷场景」，选「只听声音」「只用麦克风」或「耳机双向」并应用。手机连接时选同一场景。浏览器接入、防耳返、试音和 USB 操作见[场景指南](docs/guide.zh-CN.md)。

Windows 把最小化、最大化或还原、关闭放在应用顶栏右侧。拖动空白处移动窗口，双击切换最大化，右键打开系统菜单。启用「关闭到托盘」后，点 × 继续后台传输，从托盘菜单选择「退出」可完全关闭。Mac 保留左上角的系统红黄绿按钮。

### 电脑声音传给手机

1. 两端加入同一 Wi-Fi。在电脑「音频路由 → 其他设备连接我」中，发送源选择「系统播放声音」，返回「传输台」开启共享。
2. 手机上点附近电脑的「连接」。若列表为空，输入电脑的 IP 地址。手动连接也支持 IPv6，带端口时写成 `[fd00::12]:24832`。自动发现使用 IPv4。手机保持「发送给对方」关闭、「接收音频到」默认扬声器。
3. 首次连接核对两端的六位数和传输方向，确认一致后允许。后续连接会记住授权。更换采集或播放端点可能需要再次确认。
4. 电脑播放音乐。连接卡片上的两条电平分别表示本机发送与接收。点曲线图标可查看往返、排队、抖动、缺帧、时钟补偿和重新缓冲次数。

默认监听保留电脑本身的播放。想只让手机出声，可把音乐应用的输出改到下面介绍的虚拟扬声器。不同系统中直接静音实体扬声器也可能使监听信号静音。

### 手机当电脑麦克风

在电脑「音频路由 → 其他设备连接我」中按下面的平台说明选择接收设备，回到「传输台」开启共享。手机主动连接电脑，将「发送给对方」设为「默认麦克风」。

- **Linux** 在电脑「其他设备连接我」的接收端选择「独立虚拟麦克风」。手机连接时发送端选择默认麦克风。连接后在会议软件中选对应手机的 AudioRelaySharp 录音设备，断开后自动移除。在 PulseAudio 下请选择名称不含 `_bus` 的输入设备。
- **Windows** 在安装器中勾选 VB-CABLE，或打开「音频路由 → 其他设备连接我 → 配置 VB-CABLE 虚拟麦克风」。按 Windows 提示授权后，应用会刷新设备列表并将接收端切到 **CABLE In 16 Ch**。会议软件的麦克风选 **CABLE Output**。只有普通输入时保留原路由。设备占用、需要重启等情况见 [VB-CABLE 指南](docs/VB-CABLE.md)。
- **macOS** 接收端选择已安装的 BlackHole 2ch 等虚拟设备，在会议软件中将同一设备选为麦克风。普通扬声器保持为系统输出。仅分享 Mac 系统声音时无需安装驱动。
- **双向对讲** 在两台设备同时保留发送和接收，建议戴耳机。Android 的设置可以启用设备提供的回声消除、降噪和音频焦点。
- **只用麦克风** 在手机连接对话框中关闭接收。传输中可单独静音、调节发送增益或暂停所有音频。暂停保持连接和音频设备，若要释放录音权限占用请断开，或在 Android 通知栏点「停止全部」。

**手机耳机里听到了自己的声音？** 在电脑上找到这部手机的连接卡片，只静音「发送」，保留「接收」。如果耳返消失，检查电脑发回手机的音源。[按图排查双向传输与耳返](https://mysteriousmy.github.io/AudioRelaySharp/docs/headset-zh-CN.html)。

### 多台设备独立路由

例如，想把游戏送到平板、音乐送到手机，并把两台设备的麦克风分别交给两个录音程序。

1. Linux 主机选「独立虚拟扬声器」和「独立虚拟麦克风」，打开共享。平板和手机分别选择双向连接。
2. 在系统音量面板里，让游戏输出到平板对应的虚拟扬声器，音乐输出到手机对应的扬声器。录音程序分别选择对应的虚拟麦克风。
3. 每台设备可独立调整音量、静音或断开。点连接卡片的调节图标保存独立路由，重连生效。需要把同一音源发给多台设备时直接选同一个物理输入或系统监听。

Windows 使用 WASAPI Loopback 监听选定的播放端点。每条独立应用路径需要相应的现有音频端点。项目没有自写内核驱动。各设备独立跟踪自己的播放时钟，不提供多房间采样级同步。

### 手机声音传给电脑或另一台手机

Android 10 及以上可以在「其他设备连接我」中选择「应用播放声音」，打开共享并按系统提示授权。接收端发现手机后连接。也可由手机主动连接，在发送源中选择应用声音。系统和源应用决定哪些音频可以捕获，通话、受保护内容或禁止内录的应用可能没有声音。结束系统授权会停止相关路由。

### 浏览器和 USB

- **浏览器** 打开桌面端的「浏览器连接」，选择正确的网卡。电脑使用本机自签名证书，先在浏览器证书详情中核对完整 SHA-256 指纹，再验证本次六位配对码。无法核验时请改用原生客户端。每次浏览器访问都需要电脑确认，可选收听、麦克风或双向。连接断开或关闭页面将释放浏览器音频。
- **USB** 用数据线连接，在 Android 设置中打开 USB 网络共享，等待电脑获得地址。两端按普通局域网方式连接。发现失败时，在手机输入电脑 USB 网卡的 IPv4 地址。无需 USB 调试。网络共享可能影响移动流量或默认网络。

## 主题颜色

在桌面或 Android 打开「设置 → 主题颜色」，在网页点击右上角的彩色音柱。六张波形预览分别对应薄荷青、海湾蓝、暮光紫、樱花粉、暖阳橙和青柠绿。点选立即生效，深色与浅色独立切换。每台设备独立保存外观，网页按访问地址记忆。

![设置页的六种配色](docs/images/themes.png)

切换时控件平滑变色，选中的波形会亮起一次。开启「减少动态效果」后直接换色。原生端也可以点窗口顶部的太阳或月亮切换明暗，保留当前主题颜色。

## 音质和缓冲由谁决定

**谁发起连接，谁选音质。谁在听，谁调自己的播放缓冲。** 例如电脑开启共享，手机点「连接」，电脑就按手机选的音质发送。可将「音频质量」设为 128 kbps，「双向发送音质」设为 32 kbps，听立体声的同时回传单声道语音。默认跟随接收，连接旧原生共享端时也会共用一档。手机的播放缓冲只管自己听到的电脑声音，电脑上的缓冲只管收到的手机麦克风。另一台平板或网页可以另选一档。

桌面、Android 和浏览器新配置默认使用 **Opus 128 kbps** 和 **电影游戏 · 10 ms**。原生端优先使用该设备的独立路由，未单独设置时才用传输台的默认值。升级保留原有偏好。网页按访问地址保存在本地浏览器中。

<p>
  <img src="docs/images/quality.png" width="32%" alt="浏览器音频质量，含 450 kbps 和 PCM">
  <img src="docs/images/buffers.png" width="32%" alt="播放缓冲的四种预设和自定义">
  <img src="docs/images/custom.png" width="32%" alt="自定义缓冲滑条">
</p>

- **音频质量** 可选 Opus 10、24、32、64、96、128、160、256、450 kbps，或 PCM 16 bit。Opus 是可变码率，前 3 档采用单声道。10 kbps 为语音优化，最低缓冲 40 ms。PCM 每方向约 1536 kbps，未计协议开销。更换音质需重新连接。
- **播放缓冲** 选择「自动」随网络调整，「电影游戏」10 ms，「普通」25 ms，「听音乐」100 ms。选「自定义」才会显示 5–200 ms 滑条，步长 5 ms。可以边听边调。增大缓冲时可能短暂停顿，调小时会跳过积压的音频。
- **浏览器** 在「传输方向」下方设置。仅发麦克风时隐藏本地播放选项。连接期间音质锁定，收听时可以随时调节音量和缓冲。桌面安装包已经带有配套网页。单独更新网页时请同步更新桌面端。
- **原生协议** 任一方指定 TCP 则用 TCP。否则任一方指定 UDP 时只用 UDP。双方都选自动时优先 UDP，探测失败再用 TCP。网页在可用时使用 WebRTC，协商失败时走 WSS。Mac 预览包不附带 libdatachannel，默认走 WSS。

缓冲档位表示希望预留的播放时间。比如选了 10 ms，如果声卡在 48 kHz 下每次交付 2,048 帧，单次回调就覆盖约 43 ms。播放器会为这一批音频预留空间，避免在下一批到达前播空。

桌面和 Android 上，点击连接卡片的曲线图标打开「传输详情」，可以看到正在使用的编解码器。收听时，比较「请求缓冲」和「目标缓冲」，再看「缓冲依据」，就能知道设备回调、语音帧或成批到包是否提高了缓冲下限。Windows、macOS 和 Android 发行包内置 libopus 1.6.1。Linux 优先使用系统库，缺少时回退到 Concentus。

## 让声音稳定、及时

| 现象 | 建议 |
| --- | --- |
| 首次使用 | 保持 128 kbps、传输自动和电影游戏低缓冲。稳定的有线或 USB 网络可以尝试 PCM。 |
| 想降低延迟 | 从 10 ms 开始，网络稳定时可尝试自定义 5 ms。音频帧长和播放设备的处理块会限制实际缓冲。连接统计中可以查看实际目标值。 |
| 断续或越来越慢 | 比较排队、迟到、重新缓冲和设备欠载。可增大缓冲，改用 USB，或关闭 Android 低延迟选项后重连。蓝牙编解码会引入额外延迟。 |
| 发现不到 | 确认对方开启共享、路由器未隔离客户端、授权正确。使用手动 IP。仅在可信局域网放行 UDP 24831、TCP 和 UDP 24832。网页另需 TCP 24833，WebRTC 会协商额外的本地 UDP 端口。 |
| 连接后无声 | 检查双方的发送与接收是否匹配、设备电平和应用路由。虚拟扬声器只有在一个程序向它播放时才有声音。更换音频设备后刷新列表并重新连接。 |
| 更换系统或证书 | 核验对方身份后在「设置」清除配对和历史记录，再重新配对。该操作会断开当前连接并删除所有已保存的授权、地址及独立路由。 |

传输台显示的往返时间只衡量控制路径。具体的回环测试方法与限制见[测试报告](docs/verification.md)。需要降低动画开销时，可在原生客户端的「设置」开启「减少动态效果」。

Windows、Linux 和 Android 启动时优先尝试 Vulkan。macOS 使用 AppKit 和 Metal。打开「设置」并滚动到底部即可查看当前窗口后端和实际渲染器。Vulkan 无法初始化时，Windows 会尝试 Direct3D 11，Linux 和 Android 真机会尝试 OpenGL ES。桌面端可加 `--software` 以软件模式启动。浏览器版由浏览器管理图形后端。

Linux 与 Windows 共用自定义标题栏。拖动应用名称或顶栏空白处移动窗口，双击最大化或还原，也可使用右上角的三个按钮。普通窗口的四边和四角都能调整大小。原生 Wayland 上的 niri 会把最小化处理为收起到后台，再次启动应用即可唤回同一个窗口。

Linux 默认优先使用原生 Wayland。也可以用 `AWAUI_LINUX_BACKEND=wayland ./AudioRelaySharp` 或 `AWAUI_LINUX_BACKEND=x11 ./AudioRelaySharp` 指定后端。自动选择逻辑及诊断命令见[构建说明](docs/build.md#linux-x64)。

## 自编译

准备 .NET SDK 11.0.100 或兼容的 .NET 11 更新版本、Python 3.10+ 和 Node.js 22+。桌面解决方案可独立构建。Android 和 Web 分别安装工作负载。

构建 Compatible 兼容版时，再安装 .NET SDK 10.0.405 或同一 10.0.4xx 系列的更新补丁。打包脚本会通过[单独的 global.json](scripts/compatible/global.json) 选择 SDK。两个版本共用 .NET 11 编译的 WebAssembly 播放器。

```sh
git clone https://github.com/mysteriousmy/AudioRelaySharp.git
cd AudioRelaySharp
dotnet build AudioRelaySharp.slnx -c Release
dotnet test tests/Relay.Tests -c Release
node --test tests/Browser/audio.test.mjs
dotnet run --project src/Desktop
```

制作桌面包时先生成一次网页，再选择适合当前系统的打包命令。Windows 上可将 `python3` 替换成 `python`。

Windows、macOS 和 Android 打包还需要 CMake 3.22+ 和 C 编译器，Android 及 Linux 交叉构建另需 Ninja。脚本会校验 libopus 源码并为每种架构[编译原生库](docs/build.md#原生-opus)。

```sh
dotnet workload install wasm-tools
dotnet publish src/Browser -c Release -o artifacts/browser
python3 scripts/release.py web source --web-dir artifacts/browser/wwwroot

# Linux，需要 Clang、zlib 开发包、dpkg 和 squashfs-tools
python3 scripts/release.py linux-x64 --installers --web-dir artifacts/browser/wwwroot
python3 scripts/release.py linux-x64-compatible --installers --web-dir artifacts/browser/wwwroot
# Windows，需要 Visual Studio C++ 工具、Windows SDK 和 Inno Setup 6.3+
python3 scripts/release.py win-x64 --installers --web-dir artifacts/browser/wwwroot
python3 scripts/release.py win-x64-compatible --installers --web-dir artifacts/browser/wwwroot
# macOS 15+，需要 Xcode 命令行工具
python3 scripts/release.py osx-universal --installers --web-dir artifacts/browser/wwwroot

# Android，需要 JDK、Android SDK 37 和 NDK 28.2.13676358
dotnet workload install android --version 11.0.100.1
python3 scripts/release.py android android-arm32 android-x86_64

python3 scripts/check-release.py
```

ARM64 机器改用 `linux-arm64` 或 `win-arm64`。只生成便携包可省略 `--installers`。桌面和 Android 采用 NativeAOT，浏览器采用 WebAssembly AOT。未配置正式签名时本地 APK 使用开发证书。更多细节见[构建与打包](docs/build.md)、[架构与安全](docs/architecture.md)、[验证记录](docs/verification.md)、[发布指南](docs/releasing.md)和[发布工作流](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/.github/workflows/release.yml)。

Linux 发行版使用 AotAnywhere 和 Zig 固定 glibc 目标。要生成兼容 Windows 7 的 x64 版本，请在 Windows 上使用 MSVC，或准备好 SDK、CRT 导入库和 lld-link，在 Linux 上执行 `ARS_WIN_LINKER=xwin ARS_WINDOWS_SDK=/path/to/xwin bash scripts/cross-win.sh`。默认的 MinGW 交叉构建面向较新的 Windows。详见[兼容性验证](docs/verification.md)。

## 鸣谢

Windows x64 兼容版用到了 [YY-Thunks](https://github.com/Chuyu-Team/YY-Thunks) 和 [VC-LTL](https://github.com/Chuyu-Team/VC-LTL5)。也感谢 [PulseAudio](https://www.freedesktop.org/wiki/Software/PulseAudio/) 的贡献者。

感谢 [AwAUI](https://github.com/AwAUI/AwAUI) 与 [AwA.Arc](https://github.com/AwAUI/AwA.Arc) 提供界面和图标，[.NET](https://github.com/dotnet/runtime) 与 [AotAnywhere](https://www.nuget.org/packages/StuDev.AotAnywhere) 提供原生工具链，[PipeWire](https://pipewire.org/) 提供 Linux 音频路由，[Opus](https://opus-codec.org/) 与 [Concentus](https://github.com/lostromb/concentus) 提供音频编解码，[libdatachannel](https://github.com/paullouisageneau/libdatachannel) 提供 WebRTC 支持。二维码、字体和安装包分别使用 [QRCoder](https://github.com/codebude/QRCoder)、[Noto](https://github.com/notofonts)、[AppImage](https://appimage.org/) 和 [Inno Setup](https://jrsoftware.org/isinfo.php)。

## 许可协议

AudioRelaySharp 采用 [MIT + NO CLAUDE 许可证（MITNC-1.0）](LICENSE)。这份源码可用许可允许在遵守条款的前提下商用、修改和再分发。第 2 节明确排除了 Anthropic, PBC 及该节定义的其他主体。

此前按 MIT 发布的[历史版本](https://github.com/mysteriousmy/AudioRelaySharp/tree/2ece8d4e00a01740ff3a79726bab0fd22efafd91)和已有贡献仍保留[原授权](licenses/AudioRelaySharp-legacy-MIT.txt)。依赖项沿用各自的[第三方许可](THIRD_PARTY.md)。本项目独立开发，与 AudioRelay 及 VB-Audio 无隶属关系。

Windows 标准包附带由 [VB-Audio](https://www.vb-cable.com/) 提供的未修改 VB-CABLE 基础包。VB-CABLE 采用 Donationware 模式，欢迎[捐赠或购买许可](https://vb-audio.com/Services/licensing.htm)。机构部署请查阅原厂条款。
