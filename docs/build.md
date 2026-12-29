# 构建、测试与发布

## 基础环境

使用 .NET SDK 11.0.100 或匹配 `global.json` 的 11.0 更新版。根解决方案包含桌面、音频服务、公共界面、核心和测试。Android 和浏览器各自独立构建，普通桌面开发不需要安装移动工作负载。

```sh
dotnet build -c Release
dotnet test tests/Relay.Tests -c Release
node --test tests/Browser/audio.test.mjs
dotnet run --project src/Desktop
```

开发运行使用常规 .NET 构建。发布脚本对 Windows、Linux、macOS、Android 使用项目中启用的 `PublishAot`，Web 使用 `RunAOTCompilation`。所有版本都不要求终端用户另装 .NET。不要把浏览器的 WebAssembly AOT 与原生平台的 NativeAOT 混为同一工具链。[.NET WebAssembly 构建工具](https://learn.microsoft.com/aspnet/core/blazor/webassembly-build-tools-and-aot)和 [Native AOT 部署](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)分别介绍两者。

依赖版本固定在各项目和 `Directory.Build.props`。当前使用 NuGet 正式版 AwAUI 0.3.28 和 AwAUI.Arc.Core 0.3.11。若要验证上游新修复，可将成套 AwAUI 包发布到本地 NuGet 源并覆盖 `AwVersion`，同时核对 Arc 版本，重新验证两种 Linux 后端和移动端。

AwAUI.UI 0.3.28 自带的组件生成器要求 Roslyn 5.12，.NET 10 SDK 使用 Roslyn 5.9。仅在 Compatible 构建中通过 `AwAUIEnableGenerators` 关闭该生成器。当前根组件 `Studio` 没有需要比较和复制的组件属性，沿用基类默认实现即可。新增带属性的组件或升级框架时，需复核此设置。

## 服务、终端与降噪测试

`src/Cli` 是独立音频服务、命令行和 TUI 的入口，`src/Service` 提供同用户的本地控制协议与窗口客户端。构建或发布 `src/Desktop` 时会同时生成同目录的 `audiorelaysharp-cli`。只需终端时可单独构建 `src/Cli`。详见[命令行使用说明](cli.md)。Linux 的隔离测试需要 PipeWire、`pw-cli`、WirePlumber、`dbus-run-session` 和 Python 3。窗口测试还需要 Xvfb、xauth、xdotool，Wayland 的测试要另外安装 niri、dbus-python 和 PyGObject。

```sh
dotnet build AudioRelaySharp.slnx -c Release
dotnet test tests/Relay.Tests -c Release -p:TestMacInterop=true
bash scripts/test-pipewire.sh --service src/Desktop/bin/Release/net11.0/audiorelaysharp-cli
bash scripts/test-pipewire.sh --window src/Desktop/bin/Release/net11.0/AudioRelaySharp
bash scripts/test-pipewire.sh --portal src/Desktop/bin/Release/net11.0/AudioRelaySharp
```

常规测试和发布均不下载 AI 模型。另有可选的数值对照测试，用 Python 的 ONNX Runtime 为 3 个上游模型生成固定输入和输出，然后在 C# 对比逐帧结果。下面的命令在 Linux 临时目录下载模型，校验文件并保留测试数据以便复查。请自行清理临时目录。使用绝对路径，避免把权重写入仓库。

```sh
root="$PWD"
fixtures="$(mktemp -d)"
python3 -m venv "$fixtures/venv"
"$fixtures/venv/bin/python" -m pip install numpy onnxruntime
(cd "$fixtures" && "$fixtures/venv/bin/python" "$root/tests/Voice/reference.py")
dotnet run --project tests/Voice -c Release -- "$fixtures"
(cd scripts/compatible && dotnet run --project ../../tests/Voice -c Release -p:ArsCompatible=true -- "$fixtures")
```

最后一行需要 .NET 10 SDK。生成测试数据和基准结果不需要给发行程序加入 Python、ONNX Runtime 或任何模型。

## 生成可分发包

打包脚本使用 Python 3.10+ 标准库。默认输出到 `artifacts/release/`，只在本地构建。脚本为桌面包同时构建浏览器客户端。每次建议在同一工作区按顺序发布不同 RID，避免共享的中间产物互相覆盖。发布版本、推送标签、签名和失败恢复见[自动发布指南](releasing.md)。

### 原生 Opus

Windows、macOS 和 Android 的发行脚本从 Xiph 下载 libopus 1.6.1 源码并校验 SHA-256，用 CMake 3.22+ 编译各目标的静态库，再链接到 NativeAOT 程序。无需另装 Opus DLL。离线构建可设置 `ARS_OPUS_TARBALL` 指向官方 `opus-1.6.1.tar.gz`，仍会校验哈希。使用 Python 3.10 或 3.11 时请安装最新补丁以支持 `tarfile` 的安全解压过滤。

- Windows 使用 Visual Studio C++ 工具和 Windows SDK。macOS 使用 Xcode 命令行工具。
- Android 使用 Ninja 和 NDK 28.2.13676358，默认从 `$ANDROID_HOME/ndk/` 查找，也可以设置 `ANDROID_NDK_HOME` 指向该版本的目录。
- Linux 交叉构建使用 Ninja、LLVM 的 `llvm-ar`、`llvm-ranlib`、`llvm-rc` 和项目还原的 Zig 工具链。Linux 本机发布沿用系统 `libopus.so.0`。

使用 `scripts/release.py` 时会自动完成上述步骤。如需自行调用 `dotnet publish`，可以先执行以下命令。请将 `ArsOpusRoot` 设为包含各 RID 子目录的绝对路径。

```sh
python3 scripts/native_opus.py win-x64 --output artifacts/opus
dotnet publish src/Desktop -c Release -r win-x64 -p:ArsOpusRoot="$PWD/artifacts/opus"
```

开发构建未指定 `ArsOpusRoot` 时，非 Linux 平台使用 Concentus。桌面程序的 `--check-opus` 会检查九个 Opus 档位的原生编码、解码和输出电平，若回退到 Concentus 则返回失败。`--check-local` 允许回退，同时显示实际使用的编解码器。

### Windows 和 Linux 的两套 NativeAOT 包

从 0.3.3 起，`scripts/release.py` 在 Windows 或 Linux 构建机上打包这两个平台时，会按构建机选择 [UPX 5.3.1](https://github.com/upx/upx/releases/tag/v5.3.1)，将官方压缩包缓存到 `artifacts/tools/`。每次使用前都按 `scripts/upx_pack.py` 中的固定 SHA-256 校验。离线打包时可以先将相应的官方归档放到此目录。

UPX 只处理打包目录中的 NativeAOT 主程序，所有安装格式复用该文件。Windows 图标、版本资源和重定位表保留。第三方 DLL、驱动和安装器外壳不经 UPX 处理。要获取未压缩的程序，可直接使用 `dotnet publish` 的输出，也可以对已校验的主程序副本运行 `upx -d`。macOS 通用包保持签名，网页使用 Brotli，Android 保留原生库的 16 KiB 对齐。

从 0.3.1 开始，`linux-x64`、`linux-arm64`、`win-x64` 和 `win-arm64` 各有两个目标。常规版沿用根目录的 .NET 11 SDK。目标名加上 `-compatible` 时，脚本在 `scripts/compatible` 目录解析 SDK，使用 .NET 10.0.405 或同一 10.0.4xx 系列的较新补丁，并对 Desktop、UI、Core 统一传入 `-p:ArsCompatible=true`。两个版本的中间产物互相隔离。

可将 .NET 10 SDK 与 .NET 11 SDK 安装在同一位置，或把 .NET 10 SDK 安装在仓库根目录的 `.dotnet/` 下。用以下命令确认 SDK 选择和测试结果。

```sh
dotnet --version
(
  cd scripts/compatible
  dotnet --version
  dotnet test ../../tests/Relay.Tests -c Release -p:ArsCompatible=true
)
```

两个版本共用一份 .NET 11 WebAssembly AOT 客户端。已有客户端可传 `--web-dir artifacts/browser/wwwroot` 或 `--web-zip 路径`，此时兼容版构建机只需要 .NET 10 SDK 和对应平台原生工具。没有预构建客户端时，先在根目录安装 .NET 11 的 `wasm-tools`。下面每行在相应平台执行，ARM64 主机把架构换成 `arm64`。

```sh
python3 scripts/release.py linux-x64 linux-x64-compatible --installers
python scripts/release.py win-x64 win-x64-compatible --installers
```

只需构建兼容版主程序时，可在 `scripts/compatible` 下执行 `dotnet publish ../../src/Desktop -c Release -r linux-x64 -p:ArsCompatible=true`。在 Linux 上交叉链接 Windows 7 x64 目标时，使用 `ARS_WIN_LINKER=xwin ARS_WINDOWS_SDK=/path/to/xwin bash scripts/cross-win.sh --compatible`。打包后用 `--version` 核对版本、NativeAOT 运行时与架构。

x64 常规版以 x86-64-v2 为基线。兼容版传给 .NET 10 原生编译器的是 `x86-64`，运行时仍使用 CMPXCHG16B（CX16）。Windows ARM64 常规版需要 LSE，两端的 ARM64 兼容版都指定 `armv8-a`。Linux ARM64 常规版本身已采用 Armv8-A。安装包的系统要求和运行时支持范围见[验证记录](verification.md)。

### Linux x64

安装 Clang、链接器、zlib 开发包和 Python 3。Ubuntu / Debian 的常用构建包包括 `clang`、`build-essential`、`zlib1g-dev`。安装器另需 `dpkg` 和 `squashfs-tools`。安装包测试还需要 `desktop-file-utils` 和 `binutils`。PipeWire 回路测试使用 PipeWire、WirePlumber、D-Bus 和 `pw-cli`，PulseAudio 回路测试使用 `pulseaudio` 和 `pactl`。界面需要正常的桌面会话。

```sh
dotnet workload install wasm-tools
python3 scripts/release.py linux-x64 web source --installers
python3 scripts/check-release.py
```

在 ARM64 主机上使用 `linux-arm64`。两个架构分别产生 tar.gz、DEB 和 AppImage，DEB 的架构字段为 `amd64` 或 `arm64`。AppImage 使用固定版本、按 SHA-256 校验的运行时，无需构建机提供 FUSE。单独测试某个架构时，可用 `--output artifacts/linux-test` 指定空目录，再运行 `bash scripts/test-linux-install.sh artifacts/linux-test`。

Linux 窗口由 AwAUI 的 Wayland 或 X11 后端直接创建，均不依赖 GTK 窗口。从 0.2.4 起，应用自行绘制标题栏和缩放区域。自动模式优先连接原生 Wayland，即使合成器没有提供服务端窗口装饰也会继续使用 Wayland。如果无法建立 Wayland 连接，且存在可用的 `DISPLAY`，则使用 X11。显式指定后端会跳过自动选择。设置页底部显示实际窗口后端与渲染器。先退出正在运行的实例，再按需执行其中一行。

```sh
AWAUI_LINUX_BACKEND=wayland ./AudioRelaySharp
AWAUI_LINUX_BACKEND=x11 ./AudioRelaySharp
AWAUI_LINUX_LOG=/tmp/ars-linux.log ./AudioRelaySharp
AWAUI_RENDERER=gles ./AudioRelaySharp
./AudioRelaySharp --software
```

默认走 Vulkan，日志中的 `[AudioRelaySharp] renderer:` 记录启动时实际使用的渲染器。选中 Vulkan 时会带上设备名，初始化失败时会注明原因并尝试 OpenGL ES。设为 `AWAUI_RENDERER=gles` 可跳过 Vulkan，`--software` 或 `AWAUI_RENDERER=software` 可跳过 GPU。清除环境变量后重启即可恢复自动选择。渲染选项只影响界面，Wayland 与 X11 都可使用 PipeWire 或 PulseAudio。

在 niri 会话中，原生 Wayland 窗口的最小化按钮可将应用收起到后台。再次运行同一配置目录的程序会唤回原进程的窗口。其他桌面使用窗口管理器的最小化功能。开启「关闭到托盘」后，也可以再次运行程序找回隐藏的窗口。应用只在能够监听配置目录中的 `window.lock` 时启用后台收起。

可选的窗口回归测试会在独立的网络、D-Bus 和 Xvfb 会话中操作窗口。需要支持用户命名空间的 Linux、util-linux、iproute2、Python 3 和带 XCB 的 Pillow、`dbus-run-session`、`xvfb-run`、`xauth`、`xdotool` 和 `xprop`。按需安装 Xfwm4、labwc 或 niri，分别运行对应测试。Wayland 测试在虚拟显示器内启动合成器，应用直接连接其 Wayland 套接字。

另装带 kiosk shell 的 Weston 可测试缺少服务端窗口装饰的桌面。此时 X11 和 Wayland 同时可用，测试会检查自动选择、两种显式指定的后端，以及 Wayland 连接失败时的 X11 回退。

```sh
python3 tests/Linux/titlebar.py artifacts/native-linux/AudioRelaySharp X11
python3 tests/Linux/titlebar.py artifacts/native-linux/AudioRelaySharp Wayland
python3 tests/Linux/titlebar.py artifacts/native-linux/AudioRelaySharp niri
python3 tests/Linux/titlebar.py artifacts/native-linux/AudioRelaySharp weston
```

从 0.3.0 起，发布 `linux-x64` 和 `linux-arm64` 时由 AotAnywhere 1.2.1 调用 Zig，使用 `x86_64-linux-gnu.2.27` 和 `aarch64-linux-gnu.2.27`。这两个目标的最低 glibc 为 2.27，运行时还需要 OpenSSL 和 ICU。构建主机仍须能运行所选版本的 SDK。打包检查使用 binutils 的 `readelf -WV` 检查 ELF 实际导入的版本。

音频服务自动选择 PipeWire 0.3.50+ 或 PulseAudio。可用 `ARS_LINUX_AUDIO=pipewire` 和 `ARS_LINUX_AUDIO=pulse` 覆盖。PulseAudio 需要 `libpulse.so.0` 与 `pactl`，虚拟设备还用到 `module-null-sink` 和 `module-remap-source`。系统 `libopus.so.0` 可用时走原生 Opus，缺少该库的便携环境仍可使用 Concentus。

单独验证一个架构时，给下面的脚本传入只含这一架构发行包的目录。Docker 测试会在全新 Ubuntu 18.04 容器中安装 DEB，运行三种格式的配对和音频自检，再用 Xvfb 测试 X11 启动。

```sh
bash scripts/test-bionic.sh artifacts/linux-test
# 或在已装 pulseaudio、pulseaudio-utils 的主机以普通用户启动隔离测试
bash scripts/test-pulse.sh artifacts/native-linux/AudioRelaySharp 8 --opus
bash scripts/test-pulse.sh artifacts/native-linux/AudioRelaySharp 8 --tcp
```

### 浏览器音频

常规发布直接使用仓库中的 `src/Browser/wwwroot/opus.wasm`，无须下载编解码器。网页与桌面端配套发布。若修改 `src/Browser/opus.c`，先激活 Emscripten 的构建环境，并准备 make、tar、sha256sum 和 [libopus 1.6.1 官方源包](https://opus-codec.org/downloads/)。脚本核对上游源包的 SHA-256，生成独立 WASM 模块和许可文本。省略参数时脚本会从 Xiph 下载源包。

```sh
bash scripts/build-web-opus.sh /path/to/opus-1.6.1.tar.gz
node tests/Browser/audio.test.mjs
dotnet publish src/Browser -c Release -o artifacts/wasm
```

### Windows x64

建议在 Windows 上安装 Visual Studio 的「使用 C++ 的桌面开发」工作负载和 Windows SDK。运行以下命令会下载并核对原厂 VB-CABLE ZIP，详见[分发说明](VB-CABLE.md)。

```powershell
dotnet workload install wasm-tools
python scripts/release.py win-x64 --installers
```

在 ARM64 主机上使用 `win-arm64`。制作 Setup 需要 [Inno Setup 6.3+](https://jrsoftware.org/isinfo.php)，省略 `--installers` 可只生成 ZIP。安装器默认安装到当前用户目录，提供开始菜单入口和可选的桌面快捷方式。含原厂包的安装器首次交互安装默认勾选 VB-CABLE，覆盖安装时默认不勾选。无人值守安装跳过驱动。Inno Setup 6.5 及以上在缺少内置中文翻译时使用仓库随附的语言文件。两个架构分别使用匹配的 WebRTC 库，使用 `AudioRelaySharp.exe --check-rtc` 可验证本机是否能创建 WebRTC 数据通道。

Windows 启动时优先尝试 Vulkan，无法初始化时尝试 Direct3D 11。若需排查显示问题，在新的 PowerShell 窗口中运行 `$env:AWAUI_RENDERER = "d3d11"` 后启动程序，可直接使用 Direct3D 11。也可运行 `.\AudioRelaySharp.exe --software` 以软件模式启动。关闭该 PowerShell 窗口后，变量不会影响其他会话。

应用图标由同一份 `assets/relay.svg` 派生。Windows 的 `ApplicationIcon` 使用多尺寸 `relay.ico`，AwAUI 使用嵌入的 `relay-128.png` 创建窗口大小图标。两种资源都由 `scripts/check-release.py` 核对。macOS 采用 `relay.icns`，修改后须重新打包并签名。

若希望纯应用包，追加 `--no-vbcable`，此时 Setup 不显示驱动选项，用户仍可在应用内主动下载并安装。如已有完整原厂 ZIP，可指定 `--vbcable <路径>`。运行 `AudioRelaySharp.exe --check-vb-cable` 可校验并试解压随附包，不会提权或安装。更换原厂包时应同步核对 `scripts/release.py`、`scripts/windows.iss` 和 `src/Cli/Windows/CablePackage.cs` 中的文件名、哈希和安装参数。Windows 版的可选 WebRTC 库需要匹配的 Microsoft Visual C++ 运行库，加载失败将协商 WebSocket。

### 在 Linux 上交叉发布 Windows 和 Mac

桌面项目在跨系统发布 `win-x64`、`win-arm64`、`osx-arm64` 和 `osx-x64` 时默认导入 [StuDev.AotAnywhere 1.2.1](https://www.nuget.org/packages/StuDev.AotAnywhere/1.2.1) 的 SDK 属性，NuGet 一并还原对应宿主的 Zig 工具。Windows 和 macOS 的本机发布仍使用各自的原生工具链。Linux 本机发布也通过 Zig 指定 glibc 2.27。

NativeAOT 的编译目标由 RID 决定。.NET 编译器生成目标平台机器码，AotAnywhere 负责链接。Windows 交叉构建使用 Zig 和 MinGW-w64 的导入库。macOS 交叉构建使用 Apple 系统库的链接声明，程序运行时由 macOS 提供实际框架。Wine 只用于部分测试。微软[未正式支持 NativeAOT 跨操作系统编译](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/cross-compile)，交付前应在目标平台实际运行。

只生成原生程序时可以直接执行以下命令，不需要 WebAssembly 工作负载。

```sh
bash scripts/cross-win.sh
python3 scripts/native_opus.py osx-arm64 osx-x64 --output artifacts/opus
dotnet publish src/Desktop -c Release -r osx-arm64 -p:ArsOpusRoot="$PWD/artifacts/opus" -o artifacts/osx-arm64
dotnet publish src/Desktop -c Release -r osx-x64 -p:ArsOpusRoot="$PWD/artifacts/opus" -o artifacts/osx-x64
```

完整包还需要 `wasm-tools`。在 Linux 上准备 LLVM 的 `llvm-lipo`、Python 3.10+、curl、tar 和 sha256sum。Mac 脚本优先使用 PATH 中的 `rcodesign`。Linux x64 和 arm64 缺少该工具时，脚本从[项目发布页](https://github.com/indygreg/apple-platform-rs/releases/tag/apple-codesign%2F0.29.0)下载固定的 0.29.0 到临时目录，校验 SHA-256 后使用，退出时清理。

```sh
dotnet workload install wasm-tools
dotnet publish src/Browser -c Release -o artifacts/wasm
python3 scripts/release.py win-x64 --web-dir artifacts/wasm/wwwroot
bash scripts/cross-mac.sh --web-dir artifacts/wasm/wwwroot
python3 scripts/check-release.py
```

从 Linux 生成 Windows 7 SP1 x64 兼容包时，使用 `ARS_WIN_LINKER=xwin ARS_WINDOWS_SDK=/path/to/xwin bash scripts/cross-win.sh`，自行提供 SDK、CRT 导入库和 LLVM lld-link。Windows 官方 x64 包通过 MSVC 链接 YY-Thunks 1.2.3 的 Win7 目标和 VC-LTL 5.3.1 的系统 CRT。两种方式都需要 NuGet 还原这两个构建依赖。默认的 AotAnywhere MinGW 交叉构建供新版 Windows 开发测试使用，不含这两个 MSVC 兼容库。Windows ARM64 的最低安装目标仍为 Windows 10 on Arm。

### macOS 15 及以上

在 Mac 上安装 Xcode 命令行工具，运行 `python3 scripts/release.py osx-universal`，使用系统的 `lipo` 和 `codesign`。可选 `--mac-arm64-dir` 和 `--mac-x64-dir` 指定预构建产物目录。打包时将两份程序合为 Universal 2，写入图标、权限文案和网页资源后再签名。默认仅生成 ad-hoc 签名的测试包。Developer ID 签名、公证和真机验收见 [Mac 说明](macos.md)。

在 64 位 Linux 上有 C 编译器时，可用 `dotnet test tests/Relay.Tests -c Release -p:TestMacInterop=true` 额外执行原生回调测试。该选项编译测试目录下的 C 模拟设备，只在测试进程中使用，不随桌面包分发。

### Android

需要 .NET Android 工作负载、JDK、Android SDK 37、匹配的 build-tools 与 NDK。0.3.3 使用 .NET SDK 11.0.101、.NET Android 37.2.31、JDK 21、build-tools 37.0.0 和 NDK 28.2.13676358 验证。若使用非默认安装路径，可用构建属性 `AndroidSdkDirectory`、`AndroidNdkDirectory` 和 `JavaSdkDirectory`。

```sh
dotnet workload install android --version 11.0.100.1
python3 scripts/release.py android android-arm32 android-x86_64
```

这条命令生成三份独立 APK。只构建某个架构时，保留对应的打包目标即可。每个 APK 都使用 NativeAOT，静态链接同一版本的 Opus。

| 打包目标 | .NET RID | Android ABI | 文件名后缀 |
| --- | --- | --- | --- |
| `android`（默认） | `android-arm64` | `arm64-v8a` | `-android.apk` |
| `android-arm32` | `android-arm` | `armeabi-v7a`（ARMv7 + NEON） | `-android-arm32.apk` |
| `android-x86_64` | `android-x64` | `x86_64` | `-android-x86_64.apk` |

连接设备后可用 `adb shell getprop ro.product.cpu.abilist` 查看系统支持的 ABI，优先选列表中最靠前的匹配项。三份 APK 共用应用 ID 和签名，同一设备只安装一份。复用多份预构建产物时，在 `--apk-dir` 下按 .NET RID 分目录，每个目录只放一份对应的 `*-Signed.apk`。

Android NativeAOT 处于[实验性支持阶段](https://learn.microsoft.com/dotnet/android/messages/xa1040)。未指定密钥时，本地构建使用 Android Debug 测试证书。从 v0.2.5 起，正式标签通过隔离的 GitHub Actions 环境[签署 APK](https://developer.android.com/tools/apksigner)并校验签名证书。密钥与密码不可提交到仓库。不同证书签名的 APK 不能直接相互覆盖安装。

### 复用已有原生产物

```sh
dotnet publish src/Desktop -r linux-x64 -c Release -o artifacts/native-linux
dotnet publish src/Browser -c Release -o artifacts/wasm
python3 scripts/release.py linux-x64 --linux-dir artifacts/native-linux --web-dir artifacts/wasm/wwwroot
```

同理可传入 `--win-dir` 与 `--apk-dir`。单独的 Web ZIP 供替换桌面程序同版本的 Web 目录，网页通过同源的 `/listen` 入口连接，不能双击 HTML 离线使用。Mac 包请在签名前放入 `Contents/Resources/Web`，修改后须重新签名。其他桌面发布目录若没有 Web，请在程序旁放入浏览器产物的 `wwwroot` 内容，目录名改为 `Web`。

### 校验与诊断

```sh
python3 scripts/check-release.py
(cd artifacts/release && sha256sum -c SHA256SUMS)
./artifacts/native-linux/AudioRelaySharp --devices
./artifacts/native-linux/AudioRelaySharp --check-local
bash scripts/test-pipewire.sh "$PWD/artifacts/native-linux/AudioRelaySharp" 60 --opus=128 --buffer=10
bash scripts/test-pipewire.sh "$PWD/artifacts/native-linux/AudioRelaySharp" 30 --opus=450 --buffer=0 --tcp
ARS_QUANTUM=4096 bash scripts/test-pipewire.sh "$PWD/artifacts/native-linux/AudioRelaySharp" 12
```

脚本启动独立 D-Bus、PipeWire 和 WirePlumber 环境，使用虚拟声卡和本机回环。省略 `--opus` 测试 PCM，单写 `--opus` 使用默认的 128 kbps。用 `--buffer=0` 测试自动缓冲，或传入 5–200 的 5 的倍数。输出单列预热和播放阶段的重新缓冲、播放设备读取不足及 1 kHz 测试音的最长连续低电平时长。测试仅覆盖软件链路。

Windows 使用 `Get-FileHash -Algorithm SHA256` 可核对单个文件。Android 使用 SDK 中的 `apksigner verify -v` 和 `zipalign -c -P 16 -v 4`。源码包按白名单生成，排除中间产物、密钥、用户配置和驱动。哈希用于核验文件内容，不能替代可信发布者的代码签名。

仓库包含用于界面的 Noto CJK 子集。修改中文词条后可安装 fonttools 并执行 `scripts/font.sh /path/to/NotoSansCJK-Regular.ttc` 重新生成，常规构建无需字体工具。
