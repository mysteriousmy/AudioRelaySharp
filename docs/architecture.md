# 音频链路和安全边界

## 音频方向

发送和接收以当前屏幕所在设备为准。一台设备同时可以连接别的共享端，也可以接受其他设备的连接。双方先声明希望打开的方向，然后取交集。输出端和输入端都由本机用户选择。

| 参数 | 作用范围 | 生效时机 |
| --- | --- | --- |
| 音质 | 发起方选择，浏览器始终是发起方。一条连接双向共用同一档，不同连接可以不同 | 建立连接时 |
| 接收增益和播放缓冲 | 由每个接收端控制。原生独立路由中的缓冲优先于全局偏好 | 应用到正在播放的路由。调大可能重新预缓冲，调小会裁去旧包 |
| 原生传输 | 两端偏好中 TCP 优先级最高，其次 UDP，双方自动则先探测 UDP 并允许 TCP 回退 | 建立连接时 |
| 网页传输 | WebRTC DataChannel 优先，协商失败后走 WSS | 建立连接时。网页无需设置原生 UDP/TCP 偏好 |

原生主机在握手中声明可接受的编码。0.1 的 4 个编码编号保持不变。遇到没有声明能力的旧主机，只允许 PCM 和 Opus 96、160、256 kbps。若选择了新档位，应用提示升级或更换音质。默认配置为 Opus 128 kbps 和 10 ms，旧配置中的显式值优先于默认值。显式「自定义」标记与毫秒数一起保存，手动选到预设值也能保留该模式。

```mermaid
flowchart LR
    A[系统声音、麦克风或虚拟扬声器] --> B[采集环形缓冲]
    B --> C[每个接收方独立的增益和编码]
    C --> D{连接方式}
    D -->|原生| E[UDP 加密数据报或 TLS]
    D -->|浏览器| F[WebRTC 或 WebSocket]
    E --> G[重排和抖动缓冲]
    F --> H[Worker 与 AudioWorklet]
    H --> L[网页重排、解码、时钟校正与音量]
    L --> M[浏览器播放设备]
    G --> I[解码、时钟校正与音量]
    I --> J[播放环形缓冲]
    J --> K[扬声器、虚拟麦克风或音频线]
```

- `src/Core/AudioQuality.cs` 定义 48 kHz、16 位、双声道 PCM。每个基础块有 240 个采样帧、5 ms、960 字节，PCM 单向有效数据率 1536 kbps。Opus 使用可变码率，目标为 10、24、32、64、96、128、160、256、450 kbps。Linux 优先加载系统 `libopus.so.0`，缺少时使用 Concentus。Windows、macOS 和 Android 发行包通过 NativeAOT 的 `DirectPInvoke` 静态链接 libopus 1.6.1。C 包装函数将可变参数的编码器控制调用转换为固定签名，兼容 Apple ARM64 调用约定。网页使用独立的 libopus WASM。10、24、32 kbps 强制编码为单声道，解码输出保持双声道。10 kbps 每 4 个基础块合成 1 个 20 ms 语音包，接收端至少准备两包。其余档位每包 5 ms。
- 配对中的连接只保存混音和统计状态。方向协商完成后，`Meter` 在启动音频设备和网络收发前准备本方向所需的缓冲。仅发送时分配采集环形缓冲，仅接收时分配播放环形缓冲和重排队列。
- `SharedCapture` 对选中同一采集 ID 的会话只开一次物理输入，向每个订阅者独立写入有界缓冲。一个接收方卡住不会阻塞其他设备。虚拟设备按连接单独创建。每个原生方向独立编码或解码，无需共享接收时钟。
- `MediaPump` 在每条路由的专用线程完成编解码、增益和分数采样校正。平台回调只移动样本。每个播放队列有 64 个包槽，按序号重排、拒绝重复包、限制积压。实际缺包时 Opus 可调用解码器丢包隐藏，PCM 用零填充。设备尚有可播样本时允许乱序包迟到。源空闲时不会不断推进序号。
- 仅接收时，若已解码样本至少够设备读取一块且还剩 5 ms，播放线程会扣除 2 ms 调度余量，休眠 3–5 ms。余量不足时按包到达唤醒。发送与双向会话仍保持 1 ms 的空闲检查间隔。
- 原生自动网络目标从 15 ms 起步，稳定后逐步降低，重新缓冲时增加。网络自适应部分通常在 10–80 ms 内。设备处理块或周期性大批到包可提高实际下限。网页自动模式初始目标 20 ms，根据队列枯竭与稳定播放时长在 15–60 ms 调整。固定缓冲为 5–200 ms，按整包向上取整，实际仍受播放块和帧长限制。时钟校正采用左右声道共用相位的线性插值，原生上限 ±3000 ppm，网页上限 ±2000 ppm。
- 设备有时会每 10 ms 集中交付两个 5 ms 包。原生端用相邻序号的到达间隔、网页用两次渲染间的到包数判断。起播时会给首批音频预留空间，网页还会用 [AudioContext.baseLatency](https://developer.mozilla.org/en-US/docs/Web/API/AudioContext/baseLatency) 估算初始余量。该属性表示音频处理延迟，仅用于初始估计。进入稳定播放后，连续三组相近的批次才会提高缓冲下限。短时间内批次大小交替时保留较大的一组，再次耗尽时最多再留两包。稳定播放 10 秒后逐包减少额外余量，连续约 1–2 秒不再出现原来的批次就取消该下限。用户保存的档位不变。
- 网页回传区分本次回调刚刚提交的字节和仍未排空的旧数据。单次批量提交有明确的时间和包数上限，后续回调仍检查排队量。桌面端的 WSS 发送队列容量为 24 包，可容纳一次 4,096 帧回调。写入连接前会跳过已排队超过 30 ms 的音频，保留控制回显。
- 5 ms 只容纳一个常规音频包。原生解码器会为播放回调留出最多一包的余量，网页会等待一个渲染块。原生音频包到达时唤醒解码线程，硬件回调不在网络队列上等待。
- 显示的排队时间是网络抖动队列中的包跨度，不包括已解码样本和驱动队列。往返时间包括控制路径调度。延迟需要从输入信号到物理输出另行测量。
- 原生连接发起方在网络断开后按 300 ms 到 5 秒逐步退避，优先找回相同身份的新地址。手动断开、拒绝配对或身份不符不会自动重拨。临时停止共享允许重试。全局暂停保持路由并传输静音，静音和音量在本次进程内的自动重连中保留。接收方永远控制本地输出，远端只能衰减这一条连接的播放音量。

## 平台适配

| 目录 | 实现 |
| --- | --- |
| `src/Desktop/Wasapi.cs` | C# 用 LibraryImport、COM 虚表和共享事件模式调用 Core Audio。采集默认或指定渲染设备的 loopback，也可打开录音端点。不使用运行时 COM 包装或内核驱动。 |
| `src/Desktop/PipeWire.cs` | C# 调用 PipeWire 0.3 C ABI，直接创建音频流、Audio/Sink 和 Audio/Source。虚拟节点绑定流的生命周期，关闭连接后释放。刷新设备时才调用可选的 pw-dump。 |
| `src/Desktop/Linux/PulseAudioBackend.cs`、`PulseStream.cs` | 旧版 Linux 使用 libpulse 主循环，直接读写 PCM。pactl 枚举设备并为每个连接创建独立空输出与重映射输入，挂接虚拟麦克风前先协商设备延迟。 |
| `src/Desktop/DevicePcm.cs` | Windows 10 1703 之前使用定时轮询读取 WASAPI 回环设备的浮点混音格式。单声道复制、环绕声下混、任意分块重采样与 macOS 采集共用转换器。 |
| `src/Desktop/Mac` | 通过 LibraryImport 接入 AUHAL。按设备 UID 枚举输入、输出与虚拟线。系统声音使用私有 [Core Audio Tap](https://developer.apple.com/documentation/coreaudio/capturing-system-audio-with-core-audio-taps) 和临时聚合设备。 |
| `src/Android` | AudioRecord、AudioTrack、MediaProjection，接入系统播放捕获、音频焦点、可选语音处理、前台服务和通知。Android 重新打开应用不会默认开始录音。 |
| `src/Browser` | AwAUI WebAssembly AOT 界面控制会话和偏好。Dedicated Worker 处理 WebRTC DataChannel 或 WSS 及麦克风编码，AudioWorklet 重排、解码、补偿时钟并输出。两者直连，编译后的 Opus 模块在两边各有独立内存。选择 PCM 不加载 Opus。 |
| `src/UI` | AwAUI 共享视图，原生端使用 Arc 图标。音质和缓冲选择器在原生端与网页复用。波形、电平和统计曲线按绘制帧刷新，复用历史采样，关闭弹窗不影响音频。 |

常规桌面版和 Android 使用 .NET 11 NativeAOT。Windows 和 Linux 另有 .NET 10 NativeAOT 兼容版，x64 目标为 x86-64（运行时仍需 CX16），ARM64 目标为 Armv8-A。两版共用音频协议、设备身份和配置目录。.NET 10 读取旧配置时先补齐缺失的字段，再走统一校验，以保留静音、自动缓冲和主题等显式选择。浏览器目标单独编译为 WebAssembly AOT，并包含浏览器所需的运行时组件和 JS。原生平台也会使用操作系统库和已注明的第三方库。

Android 写入线程在等待音频样本超时后，会用已写入的帧数和 [AudioTrack 的播放位置](https://developer.android.com/reference/android/media/AudioTrack#getPlaybackHeadPosition()) 估算设备队列余量。若还能播完一整块且有额外余量，线程会在保留一块音频和 2 ms 调度时间的前提下，最多再等一块的时间。计算时按 32 位无符号计数器处理回绕，遇到超出设备容量的差值则放弃额外等待。

Mac 采集按硬件时钟读取交错 Float32，48 kHz 直接量化，其他采样率通过保留相位的窗函数 sinc 滤波转换。单声道输入复制到左右声道，单声道输出取左右平均。回放由 AUHAL 完成硬件采样率转换。回调使用预分配空间，设备状态轮询和连接错误处理在音频线程外。系统采集排除自身进程，停止时先关闭音频单元，再销毁私有聚合设备和 Tap。Core Audio Tap 不会注册可供其他应用选择的虚拟麦克风。

## 图形后端

Windows、Linux 和 Android 通过 `src/Native/VulkanFirstRenderer.cs` 共用选择逻辑。AwAUI 等第一个实际窗口可用后再创建 Vulkan 设备和交换链，提前请求的离屏预览使用软件渲染，避免预先绑定无法向该窗口提交画面的显卡。设置页显示当前后端的名称。网页沿用 AwAUI 的浏览器后端。

桌面端统一引用 `AwAUI.Desktop.App`。Windows 和 Linux 显式引用 `AwAUI.Rhi.Vulkan`，由 [AwAUI 的打包规则](https://github.com/AwAUI/AwAUI/pull/160)保留该后端。macOS 由框架注册 AppKit，使用 Metal 或软件渲染。

Windows 直接使用 [AwAUI 的 Vulkan 渲染目标](https://github.com/AwAUI/AwAUI/pull/159)。窗口绘制权、帧提交通知和回退时的清理由框架管理，应用不再重复通知。X11 的按钮和双击都调用 `Window.ToggleMaximize()`，由[框架同时请求水平和垂直最大化](https://github.com/AwAUI/AwAUI/pull/158)。应用等指针移动后才开始拖动，以免 Xfwm4 提前接管第二次点击。

Linux 通过 [`UseClientSideWindowDecorations()`](https://github.com/AwAUI/AwAUI/issues/162) 声明应用自行绘制标题栏，由 AwAUI 0.3.21 创建并释放平台后端。即使合成器没有提供服务端窗口装饰，自动模式也优先连接原生 Wayland。连接不可用时可回退到 X11，显式指定的 `AWAUI_LINUX_BACKEND` 仍优先。

Vulkan 初始化失败时释放未使用的渲染目标和设备，Windows 尝试 Direct3D 11，Linux 和 Android 真机尝试 OpenGL ES。平台后端也无法启用 GPU，或已启用的 Vulkan 设备在运行中丢失时，由 AwAUI 切换到软件渲染。桌面端的手动选择见[构建说明](build.md)。

Android 在 `SurfaceView` 提供有效的 `ANativeWindow` 后才绑定渲染目标。窗口句柄变化时保留设备并重新绑定目标。仅尺寸变化时由 [AwAUI 的 Vulkan 修复](https://github.com/AwAUI/AwAUI/pull/161) 调整现有目标，应用完整重绘第一帧。部分模拟器即使成功提交 Vulkan 帧也会整屏空白。启动时通过 [Android PixelCopy](https://developer.android.com/reference/android/view/PixelCopy) 在内存中对应用自己的首个非空帧取 8 × 8 样本。仅当样本全白、全黑或全透明时才间隔 160 ms 复查，两次都异常才请求回退。队列尚无数据时允许重试一次，读取失败不算空白。检查不保存样本，也不会逐帧读回。

`ranchu` 或 `generic` 模拟器的 OpenGL ES 也可能黑屏，原生窗口软件提交还可能阻塞 UI 线程。因此这些模拟器在 Vulkan 不可用时直接使用 `AndroidBitmapRenderer`，把软件绘制结果写入可复用的 Android Bitmap，由系统视图合成器显示。

## 主题与动效

`StudioTheme` 定义六组配色。启动时生成控件样式，波形、电平、雷达和统计曲线共用同一套色值。界面只接受内置主题名称，旧配置或未知名称回退到薄荷青。原生端在本机配置中分别保存 `Theme`、`Dark` 和 `ReduceMotion`，网页使用当前站点的 `ars.appearance`。这些选项不参与连接协商。

主题切换沿用 AwAUI 的样式过渡。选中色卡额外绘制一次 540 ms 的波形脉冲，随后停止请求重绘。减少动态效果时直接绘制静态预览。Android 11 及以上通过 [SetSystemBarsAppearance](https://learn.microsoft.com/en-us/dotnet/api/android.views.iwindowinsetscontroller.setsystembarsappearance?view=net-android-37.0) 同步状态栏和导航栏的图标明暗。

## 网络和身份

| 通道 | 用途 |
| --- | --- |
| UDP 24831 | 按网卡广播探测，刚启动或手动刷新时约每 260 ms 一次，之后约每 1.5 秒。共享端开启时发上线提示，设备约 5.2 秒无响应后移出附近列表。 |
| TCP 24832 | TLS 控制连接、首次身份确认、心跳、远端衰减和可选的媒体回退。 |
| UDP 24832 或协商的本地端口 | 原生音频。每次连接使用两组独立的 AES-GCM 密钥。验证探测包后采用实际映射端口，支持热点和部分 NAT。 |
| TCP 24833 | 仅在桌面主动启用浏览器访问时提供 HTTPS 和同源 WSS。浏览器可经本地 ICE 协商 WebRTC 的 UDP 端口，无外部 STUN 或 TURN 配置。 |

发现报文不加密，设备名称、地址、收发方向以及公开的证书指纹可被同网段设备看到。发现记录只用于寻找主机。不要在不信任的网络启用共享，也不要将端口映射到互联网。只支持 IPv4 局域网，路由器隔离或企业网络策略可能使发现和直连不可用。

原生端使用本机生成的自签名证书、客户端公钥签名挑战和首次人工核对代码。再次连接时固定主机证书指纹，按对端身份和本机所选收发端点记忆授权。信任上限为 128 条，保存 16 台主机，单实例最多同时接纳 16 个连接，包含尚未完成的握手。对方未同意前不会打开原生会话的音频设备。Android 可能先申请系统权限和准备前台服务。请核实当前配对方向，拒绝意外请求，遗失设备后清除配对。

浏览器由桌面通过 HTTPS 提供，必须先核验浏览器中的证书指纹。每个网页会话显示新的随机代码，由主机确认。当选择发送麦克风时，网页会先申请并打开麦克风，连接批准前不会把声音上传。关闭页面后停止采集。证书更换时请重新验证。浏览器配对码主要用来识别当前会话，无法替代证书校验。音质和播放缓冲存储在当前站点的 `localStorage` 中，禁用站点存储时仅在当前页面有效。

默认不录音到文件，不需要云端中继或登录。应用在本机保存名称、连接地址、选项、配对信息和私钥。Linux 通常位于 `~/.local/share/AudioRelaySharp`，Windows 位于 `%LOCALAPPDATA%\AudioRelaySharp`，macOS 位于 `~/Library/Application Support/AudioRelaySharp`，Android 使用应用私有目录。桌面可用 `ARS_PROFILE` 指定独立目录。不要分享 `identity.pfx`、`settings.json` 或含有真实地址和代码的调试日志。PFX 私钥由本机文件访问权限保护，未额外设置导出密码。该版本未经过独立安全审计。

Windows 7 SP1 x64 使用当前账户的 CNG 软件密钥容器持有 P-256 私钥。`identity.cng` 只记录随机容器标识和公开证书。复制该文件无法迁移私钥。其他系统继续使用原有的 `identity.pfx`。Win7 的客户端和服务端显式选择 TLS 1.2，并限制离线证书查询的等待时间。原有配对码、公钥证明和证书指纹检查保持不变。

## 软件更新和联网范围

桌面和 Android 在主窗口可见且没有活动连接或待审批请求时，使用现有界面定时器检查是否到期。启动后先等 15 秒。检查成功后间隔 24 小时，失败后间隔一小时。手动操作可以立即发起检查。同一窗口只保留一个进行中的请求，关闭自动检查会取消后台请求。网页播放器默认只允许手动检查，自动检查的选择保存在当前来源的浏览器存储中。

更新查询通过 HTTPS 访问 [GitHub 的正式版接口](https://api.github.com/repos/mysteriousmy/AudioRelaySharp/releases/latest)。请求不携带配对信息、音频、设备名称或本机应用版本。GitHub 可见来源 IP 和常规 HTTP 请求头。浏览器禁用来源页引用，仍可能发送跨域请求所需的 Origin。网络不可用时局域网音频仍可工作。

客户端只接受非草稿、非预发布且标签格式为 `v主版本.次版本.修订号` 的结果，按数字比较版本。忽略只影响对应版本的首页提醒。下载入口固定为项目的 [Releases 页面](https://github.com/mysteriousmy/AudioRelaySharp/releases/latest)，不会使用响应里的任意网址，也不会自动下载或运行安装包。

## 限制

应用没有主动绕开受保护内容、系统麦克风权限、驱动签名或应用录音策略。Android 厂商的电源策略、耳机蓝牙延迟、独占音频程序、系统的硬件时钟和浏览器后台节流都会影响结果。换网卡、重装系统、拔出设备、休眠唤醒等情形需要实机继续覆盖。
