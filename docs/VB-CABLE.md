# Windows 虚拟音频线

**VB-CABLE 由 [VB-Audio](https://www.vb-cable.com/) 开发，采用 Donationware 模式。欢迎通过[原厂许可与捐赠页面](https://vb-audio.com/Services/licensing.htm)支持作者。**

VB-CABLE is donationware by VB-Audio, available at [www.vb-cable.com](https://www.vb-cable.com/). All contributions are welcome. Please [donate or buy a license](https://vb-audio.com/Services/licensing.htm) if you find it useful.

AudioRelaySharp 自身采用 MIT 许可证。VB-CABLE 是独立的可选组件，适用原厂许可。请在部署前了解[原厂分发条件](https://vb-audio.com/Services/licensing.htm)。公司、机构等环境中，若最终用户无法独立识别或支持 VB-CABLE，分发者须购买相应数量的许可。A+B 和 C+D 等附加产品不包含在内。

## Use a phone as a Windows microphone

1. Keep **Install VB-CABLE** checked on the first interactive install, or choose **Routing → When others connect → Set up VB-CABLE as a microphone**. If you only listen to PC audio, you can skip this driver. An existing cable can also be selected manually.
2. Respond to the Windows security prompts. AudioRelaySharp runs the original setup in the background and checks the playback devices. No manual ZIP extraction is needed. Builds without the ZIP offer an explicit download from VB-Audio in the app.
3. Check **Receive on** for **CABLE In 16 Ch**. Choose **CABLE Output** as the mic in your calling app. Share on the PC and connect from the phone in microphone mode. Reconnect any existing stream. Per-device routes still take precedence.
4. If asked to restart, reopen AudioRelaySharp afterward. Older drivers may expose only **CABLE Input**. The app keeps the previous route in that case. If the device is busy (`0x8889000A`), close programs using exclusive audio or switch to **CABLE In 16 Ch** and reconnect.

## 用手机做 Windows 麦克风

1. 首次交互安装时，保留「安装 VB-CABLE 虚拟音频线」的勾选。便携版或之前跳过安装的用户可以进入「音频路由 → 其他设备连接我 → 配置 VB-CABLE 虚拟麦克风」。仅收听电脑声音时可以跳过。已有其他虚拟线也可以直接手选。
2. 点击「安装 VB-CABLE」，按 Windows 的管理员授权和驱动安全提示操作。应用会校验原厂包，在后台运行安装程序并重新读取音频设备。没有随附 ZIP 的版本提供「下载并安装 VB-CABLE」按钮，从 [VB-Audio](https://vb-audio.com/Cable/) 获取同一个包。
3. 在「接收对方的音频到」确认已选 **CABLE In 16 Ch**。会议或录音软件的麦克风选 **CABLE Output**。电脑开启共享后，手机连接电脑并发送默认麦克风，或在浏览器选择麦克风模式。已连接的设备需要重新连接。
4. 应用只更改对方主动连接时的默认接收设备。「我连接其他设备」、各设备独立路由及 Windows 全局默认设备不由应用调整。已设置独立路由的手机请检查其连接卡片中的接收设备。

## 没有声音或连接失败

- 如果 Windows 提示需要重启，请重启后重新打开应用。安装后正在等待 16 声道设备时，启动或刷新设备会再次检测并在找到后选中一次。手动更改接收设备或点击「取消自动切换」可停止等待。
- 如果只有 **CABLE Input**，请在 Windows 声音设置中检查 16 声道播放设备是否被禁用。旧版驱动（如 Windows 7 使用的版本）可能仅提供普通输入。应用会保留原路由，可以手动选择普通输入或其他虚拟线。
- [`0x8889000A` 表示音频端点正被占用](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudioclient-initialize)。退出占用该端点的独占音频应用，或将普通输入切换到 **CABLE In 16 Ch** 后重连。提升应用权限无法释放独占设备。网页端也会提示共享端设备被占用，具体设备名和错误码仅在电脑上显示。
- 升级安装默认不勾选驱动，无人值守安装会跳过驱动。取消授权不影响主程序安装。卸载 AudioRelaySharp 会保留可供其他软件使用的驱动。如需移除，请按 [VB-Audio 的说明](https://vb-audio.com/Cable/)操作。

## 只转发指定程序

将该程序的播放设备改为 **CABLE Input**，电脑采集源选 **监听 · CABLE Input** 或 **CABLE Output**。其他程序保留原来的播放设备。不要让同一音频线同时接收远端麦克风又作为回传给对方的播放源，以免回声。需要多个独立端点时使用不同的现有虚拟线。

## 附带文件

标准 Windows 包中是[未经改动的 VB-CABLE 基础包](https://download.vb-audio.com/Download_CABLE/VBCABLE_Driver_Pack46.zip)。打包和安装前都会校验 SHA-256，文件名为 `VBCABLE_Driver_Pack46.zip`。

```text
bc44e8974191a5a2427d6c979e2dab08dbb09925f3f435dfa2f0ba3e45b6eb90
```

使用 `scripts/release.py win-x64 --no-vbcable` 可生成不含该包的版本。
