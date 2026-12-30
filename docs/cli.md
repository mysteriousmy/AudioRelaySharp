# AudioRelaySharp CLI & TUI · 命令行与终端

[User guide](guide.md) · [中文指南](guide.zh-CN.md) · [Command reference / 命令表](#commands)

The desktop package contains a window and a separate **audiorelaysharp-cli** executable. The CLI service owns the audio devices, network connections, pairing and streaming state. Opening a window attaches to that service or starts it on demand. Commands and the TUI use a local pipe scoped to the same OS user and profile. No display is required for the service.

桌面包包含窗口和独立的 **audiorelaysharp-cli** 程序。每个配置目录仅运行一个音频服务，负责设备、网络、配对和音频处理，不需要显示环境。打开窗口会优先接管已有服务，找不到时自动启动。命令行与 TUI 通过同一系统用户的本地管道控制服务。

| Platform / 平台 | Replace `AudioRelaySharp` below with / 下文命令对应的入口 |
| --- | --- |
| Linux system package / Linux 系统包 | `audiorelaysharp-cli` or `audiorelaysharp` / `audiorelaysharp-cli` 或 `audiorelaysharp` |
| Linux portable / Linux 便携版 | `./audiorelaysharp-cli`, `./AudioRelaySharp` or the AppImage path / `./audiorelaysharp-cli`、`./AudioRelaySharp` 或 AppImage 文件路径 |
| Windows PowerShell | `.\audiorelaysharp-cli.exe` or `.\ars.cmd` in the installation or extracted directory / 在安装或解压目录运行 `.\audiorelaysharp-cli.exe` 或 `.\ars.cmd` |
| macOS | `/Applications/AudioRelaySharp.app/Contents/MacOS/audiorelaysharp-cli` |

## Window and service lifetime · 窗口与服务

Open **Settings → Audio service**. **Stop service when the window closes** is on by default, including when you attach to a terminal service. Turn it off before quitting if audio should continue. The tray keeps the window process running until you select **Quit**. Stop or restart from the same card. Both interrupt current streams. To update portable builds, stop the service and replace the whole directory, keeping the window, CLI and Web files together.

打开 **设置 → 音频服务**。默认勾选 **关闭窗口时停止服务**，包括由终端启动后在窗口接管的服务。想继续传输，请先取消勾选。收起到托盘会保留窗口进程，选择托盘的 **退出** 才会应用该选项。也可以在这里停止或重启服务，两者都会中断传输。更新便携版前请先停止服务，再一起替换窗口、CLI、Web 和配套文件。

`audiorelaysharp-cli gui` opens or activates the window in the caller’s graphical session. An already running headless service can stay up. Use the same local account and profile for both. `status --json` includes `state.processId` and the service version.

在图形会话中运行 `audiorelaysharp-cli gui` 可打开或唤醒窗口。即使服务先前由无显示环境的终端启动，也可以在相同账号和配置下接管。`status --json` 会返回 `state.processId` 和服务版本。

## First run · 第一次运行

**Terminal A**. Leave this running under your own desktop account. It needs access to the audio session. Skip it if the window is already open. Set `ARS_PROFILE` to the same absolute directory in both terminals to use an isolated profile.

**终端 A**　以能访问音频设备的普通用户运行并保留此进程。已打开桌面窗口可以跳过。要隔离配置，可在两个终端都将 `ARS_PROFILE` 设成同一个绝对路径。

```sh
AudioRelaySharp serve
```

**Terminal B**. Preview a headset route before applying it. Use `listen` in place of `headset` to share only the computer's playback. Start the connection on your phone, then check the pending request.

**终端 B**　先预览，再应用耳机双向场景。只想听电脑声音时把 `headset` 换成 `listen`。在手机发起连接后查看授权请求。

```sh
AudioRelaySharp scene host headset preview
AudioRelaySharp scene host headset
AudioRelaySharp host on
AudioRelaySharp requests
```

Compare **both screens**, including device, direction and six-digit code. Replace `123456` with the actual code. `Pair` needs a local decision. `Verify` means the other end needs to approve the connection. Check the code there.

核对**两端**设备、方向和六位码，用实际数字替换 `123456`。`Pair` 需要在本机确认。看到 `Verify` 时，请到另一端核对并允许连接。

```sh
AudioRelaySharp allow 123456
AudioRelaySharp status --json
AudioRelaySharp mic off
AudioRelaySharp mic on
AudioRelaySharp tui
```

To initiate a connection on a second computer, use `AudioRelaySharp connect 192.168.1.12 headset`. A manual IPv6 example is `AudioRelaySharp connect '[fd00::12]:24832' listen`. Substitute your host's address.

第二台电脑也可用 `AudioRelaySharp connect 192.168.1.12 headset` 主动连接。IPv6 示例为 `AudioRelaySharp connect '[fd00::12]:24832' listen`。请替换为共享端的实际地址。命令返回连接编号后仍要核对配对，使用 `status` 查看是否已连接。

## Terminal controls · 终端面板

`tui` attaches to an existing service or starts one if needed. Exiting a TUI that started the service also stops it unless a window is attached. To control the lifetime independently, run `serve` first. Consoles without ANSI support accept commands one line at a time.

`tui` 优先连接已有服务，否则自己启动。退出由 TUI 启动的服务面板时，如没有窗口接管，服务也会停止。需要独立运行时请先启动 `serve`。不支持 ANSI 显示的旧控制台可以逐行输入命令。

| Key / 按键 | Action / 操作 |
| --- | --- |
| `↑` `↓` | Select peer or scroll details / 选择连接或滚动详情 |
| `←` `→` | Adjust selected receive gain by 5% / 调所选设备的接收音量 |
| `H` · `R` | Toggle sharing · scan / 开关共享、刷新发现 |
| `M` or Space · `P` | Toggle mic mute · pause or resume / 闭麦或开麦、暂停或恢复 |
| `X` | Disconnect selected peer / 断开所选连接 |
| `?` · Enter · Esc | Help · enter a command without the program name · cancel / 帮助、输入不带程序名的命令、取消 |
| `Q` | Leave this terminal / 退出面板 |

<a id="commands"></a>

## Commands · 命令表

Use `AudioRelaySharp --help` for the full syntax. Uppercase words below are placeholders. Choose one alternative separated by a slash. Square brackets denote optional arguments. Device IDs come from `devices`. A `KEY` comes from `status` or `state.links[].key` in JSON. Quote arguments that contain spaces.

使用 `AudioRelaySharp --help` 查看全部语法。下表大写单词代表参数，斜线表示多选一，方括号表示可选参数。设备 ID 取自 `devices`，连接编号 `KEY` 取自 `status` 或 JSON 的 `state.links[].key`。带空格的参数请加引号。

| Commands / 命令 | Purpose / 用途 |
| --- | --- |
| `serve [COMMAND …]` · `gui` · `tui` · `shutdown` | Foreground service with optional initial command, show window, dashboard or stop the owner / 前台服务及可选首条命令、显示窗口、终端面板、停止服务 |
| `status` · `devices` · `scan` · `saved` · `requests` | Session statistics, audio endpoints, nearby devices, saved targets, pairing prompts / 状态、音频设备、发现、已保存设备、配对请求 |
| `host on/off` · `web on/off` · `pause on/off` | Share, enable browser access, pause audio / 共享、网页访问、全局暂停 |
| `connect IP[:PORT] [MODE]` · `allow CODE` · `deny CODE` | Connect, accept or reject / 发起连接、同意或拒绝配对 |
| `disconnect KEY` · `disconnect all` · `forget all` | Disconnect one or all, or forget saved pairings / 断开一台、全部断开、忘记所有配对 |
| `scene TARGET MODE [preview]` · `ask-routing KEY` | Inspect or apply an automatic route, request a host-side check / 预览或应用场景、请电脑检查耳返 |
| `route TARGET SOURCE SINK [QUALITY [UPLINK]]` · `reset-route KEY` · `reset-route all` | Set device IDs, or clear a saved override / 指定端点、清除单台或全部独立路由 |
| `quality QUALITY [UPLINK]` · `volume 0..150` | Set default codecs on the initiating device, playback level / 发起端默认音质、本地播放音量 |
| `buffer auto/low/normal/music` · `buffer 5..200` | Playback buffer preset or custom milliseconds in steps of 5 / 接收缓冲预设，或以 5 ms 递增指定 |
| `transport auto/udp/tcp` · `fec auto/off/on` | Native transport and UDP repair on next connection / 下次连接使用的协议和 UDP 丢包修复 |
| `gain KEY send/receive/peer PERCENT` · `mute KEY send/receive on/off` | Per-link send/receive 0–150%, peer 0–100% and mute / 单路收发增益、对端增益和静音 |
| `shortcut down/up/toggle CHORD` | Use the exact binding copied from [Settings](guide.md#mute). Paired commands cap holds at 15 s. / 从[设置](guide.zh-CN.md#mute)复制完整绑定，单次按住上限 15 秒。禁用或改键后旧命令失效。 |
| `mic on/off/toggle` · `set ptt on/off` | Global mic, push to talk / 全局麦克风、按住说话。PTT 开启时不能用命令常开麦 |
| `voice original/meeting/noisy/podcast` · `voice ai off/gtcrn/df3/df2` | Restore original or select a preset, switch model / 还原原声或选择人声预设、切换模型 |
| `voice gain/cut/tail on/off` · `voice gate off` · `voice gate -75..-20` | Automatic gain, low cut, tail reduction, noise gate in dB / 自动增益、低切、尾音处理、噪声门 |
| `voice eq DB …` | Ten integers from −12 to 12, bass to treble / 由低到高十个整数，范围 ±12 dB |
| `models` · `models download MODEL` · `models import ABSOLUTE_PATH` | Show local files and URLs, fetch or import a pinned model / 列出模型及目录、下载、从绝对路径导入 |
| `test-mic raw/processed [KEY]` | Record and play a new four-second clip from a local mic or live virtual mic feed / 录制并播放本机或对端的 4 秒试音，每次重新采集 |
| `set name "Studio PC"` · `set reconnect/autoconnect on/off` | Change name, retry or connect on startup / 设备名称、断线重连或启动时连接 |
| `usb list` · `usb on/off [SERIAL]` · `cable install` | Authorized Android USB forwarding, Windows VB-CABLE installation / 已授权手机的 ADB 转发、Windows 虚拟音频线安装 |
| `update` | Check GitHub and print release highlights and download URL / 检查更新，打印版本摘要和下载地址 |

- `MODE` = `listen`, `mic` or `headset`. `TARGET` = `host`, `client` or an active `KEY`. Use `off` as a source or sink to disable one direction.
- `QUALITY` = `pcm`, `10`, `24`, `32`, `64`, `96`, `128`, `160`, `256` or `450`. `UPLINK` also accepts `same`. Only the connecting end sets codecs. Reconnect after changing a manual route or codec.
- `MODEL` = `gtcrn`, `df3` or `df2`. Download or import first and enable it separately. `voice original` also turns off AI.

- `MODE` 可选 `listen`、`mic` 或 `headset`。`TARGET` 可以是 `host`、`client` 或已连接设备的 `KEY`。将音源或接收设备设为 `off` 可关闭对应方向。
- `QUALITY` 可选 `pcm`、`10`、`24`、`32`、`64`、`96`、`128`、`160`、`256` 或 `450`。`UPLINK` 还可设为 `same`。音质由发起连接的一端决定，手动调整路由或编码后请重新连接。
- `MODEL` 可选 `gtcrn`、`df3` 或 `df2`。先下载或导入模型，再单独启用。`voice original` 会同时关闭 AI 降噪。

## Example · 示例

```sh
AudioRelaySharp quality 128 32
AudioRelaySharp buffer normal
AudioRelaySharp fec auto
AudioRelaySharp models download gtcrn
AudioRelaySharp voice meeting
AudioRelaySharp voice ai gtcrn
AudioRelaySharp voice eq 0 -2 -2 0 1 2 1 0 0 0
AudioRelaySharp voice gate -58
AudioRelaySharp voice original
```

For scripts, append `--json` to a single service command. Exit code 0 means the command succeeded. A successful `connect` starts an attempt. Wait for `state.links[].connected` and inspect `error`. A reply includes `ok` and `text`, with structured `state`, `devices` or `plan` when available. Protect pairing prompts and saved peer addresses in logs.

脚本对单条控制命令加 `--json`。退出码 0 表示命令已成功执行，`connect` 仅表示已开始连接，要继续检查 `state.links[].connected` 和 `error`。响应包含 `ok`、`text`，视命令提供 `state`、`devices` 或 `plan`。请勿公开包含配对码和设备地址的日志。
