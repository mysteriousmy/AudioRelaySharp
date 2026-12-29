<p align="center"><img src="assets/relay-128.png" width="76" alt=""></p>

<h1 align="center">AudioRelaySharp</h1>

<p align="center"><strong>English</strong> · <a href="README.zh-CN.md">简体中文</a></p>

<h3 align="center">📖 <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Home">User guide</a> · <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/中文使用教程">中文使用教程</a></h3>

<p align="center">
  Phone as a microphone · <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Use-an-Android-phone-as-a-PC-microphone">Android app</a> / <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Use-a-phone-as-a-microphone-without-an-app">Browser</a><br>
  <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Listen-to-computer-audio-on-a-phone">Listen on a phone</a> ·
  <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Two-way-audio-without-echo">Stop hearing yourself</a> ·
  <a href="https://github.com/mysteriousmy/AudioRelaySharp/wiki/Troubleshooting">Troubleshooting</a>
</p>

<p align="center">
  <a href="docs/guide.md"><strong>Headset &amp; voice setup</strong></a> ·
  <a href="docs/cli.md">CLI &amp; TUI</a> ·
  <a href="https://github.com/mysteriousmy/AudioRelaySharp/releases/latest">Download</a> ·
  <a href="#installation">Install</a> · <a href="#first-connection">First connection</a> ·
  <a href="#build-from-source">Build</a> · <a href="#license">License</a>
</p>

Listen to computer audio on your phone, turn a phone into a meeting microphone, or send different apps to different devices. AudioRelaySharp streams over your local network or USB tethering. The microphone, multi-device routing and all quality settings are free. There are no accounts, ads, subscriptions or time limits.

This independent project uses its own protocol. Use AudioRelaySharp on the other device or open the included web player. The official AudioRelay apps use a different protocol.

![Desktop studio showing nearby devices, quality and buffer settings](docs/images/en/desktop.png)

## Features

- **Listen, speak, or do both.** Capture system playback or a microphone. Mix and match send and receive directions for each connection. Pause all streams or change individual levels.
- **Set up a headset in one step.** Quick setup separates the phone mic from computer playback. [See which input to pick in your game or call](docs/guide.md#headset).
- **Hear what your mic sounds like.** Compare four seconds of raw and processed speech. Choose a voice preset, adjust ten EQ bands or download GTCRN, DeepFilterNet 3 or DeepFilterNet 2 for local noise suppression. All three downloads are optional.
- **Keep streaming after you quit.** In **Settings → Audio service**, turn off **Stop service when the window closes**. The window, [CLI and terminal dashboard](docs/cli.md) share a separate audio process. You can stop or restart it in Settings.
- **Control the mic from a game.** [Record a mute or push-to-talk shortcut](docs/guide.md#mute). Wayland shows the system assignment and offers desktop-specific bindings. On Android, check background restrictions in Settings.
- **Handle uneven networks.** Native clients support adaptive packet recovery on UDP, a separate return bitrate, manual IPv6 addresses and direct Android USB forwarding through ADB.
- **Route several devices at once.** On Linux, get a separate virtual speaker and microphone for each peer with PipeWire or PulseAudio. On Windows and macOS, select an existing audio endpoint or virtual cable.
- **Connect locally.** Discover nearby devices, enter an address manually or scan the desktop QR code. Review the requested directions and pair devices before sending audio.
- **Tune the stream.** Choose Opus or PCM, adjust the playback buffer while listening and inspect jitter, lost packets, queue depth and clock drift.
- **Use the same controls across devices.** Switch languages, pick one of six accent colors, use light or dark mode and reduce motion. Windows and Linux share a custom title bar. Linux supports native Wayland and X11.

<details>
<summary>Android, live statistics and the web player (Simplified Chinese screenshots)</summary>

<p>
  <img src="docs/images/android.png" width="30%" alt="Android with a two-way stream">
  <img src="docs/images/metrics.png" width="30%" alt="Live connection statistics">
  <img src="docs/images/browser.png" width="33%" alt="Web player with volume and quality controls">
</p>
</details>

## Installation

Get the assets from the [latest GitHub Release](https://github.com/mysteriousmy/AudioRelaySharp/releases/latest). Match the filename suffix below. Use **x64** for 64-bit Intel/AMD, **arm64** for 64-bit Arm. Native packages include the application runtime. A .NET SDK is only needed for building from source.

### Which edition should I download?

Most PCs can use **Standard**. If your 64-bit CPU lacks SSE4.2 or POPCNT, try **Compatible**. For instance, a Core 2 Duo with CX16 can use `win-x64-compatible-setup.exe` or `linux-x64-compatible.deb`. Both editions include the runtime and use the same audio protocol, features and settings. Choose one per device. Different devices can use different editions.

| CPU | Standard · .NET 11 NativeAOT | Compatible · .NET 10 NativeAOT |
| --- | --- | --- |
| Windows or Linux x64 | x86-64-v2, including SSE4.2 and POPCNT | x86-64 with CX16 (CMPXCHG16B) |
| Windows ARM64 | Armv8-A with LSE atomics | Armv8-A |
| Linux ARM64 | Armv8-A | Armv8-A, same CPU baseline |

Look for `-compatible` after the architecture, before the extension or `-setup.exe`. On Arch, choose `audiorelaysharp-compatible-bin`. Close the app before switching editions. Both Windows installers use the same location, and the Linux system packages replace each other. Check **Settings** or run `AudioRelaySharp --version` to confirm which edition is running.

On Linux, check `grep -m1 '^flags' /proc/cpuinfo` for `cx16` on older x64 machines. On slower devices, enable **Reduce motion** to refresh the waveform less often. See the [.NET 11 hardware requirements](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-11/runtime#updated-minimum-hardware-requirements) and [tested CPU models](docs/verification.md). The OS and its libraries must also support your processor.

### Download formats

| Platform | Choose a file | How to start |
| --- | --- | --- |
| Windows x64 or ARM64 | `win-x64-setup.exe` or `win-arm64-setup.exe` | Install for your user and open AudioRelaySharp from Start. |
| Windows portable | `win-x64.zip` or `win-arm64.zip` | Extract the entire archive. Keep `Web` and `datachannel.dll` beside `AudioRelaySharp.exe`. |
| Debian and Ubuntu | `linux-x64.deb` or `linux-arm64.deb` | Install with APT. Start from the applications menu or run `audiorelaysharp`. |
| Arch Linux and derivatives | `audiorelaysharp-bin-…-x86_64.pkg.tar.zst` or `…-aarch64.pkg.tar.zst` | Download the package from Releases and [install with pacman](docs/aur.md#install-on-arch-linux). |
| Other Linux distributions | `linux-x64.AppImage` or `linux-arm64.AppImage` | Make the file executable and run it. The matching `.tar.gz` is also available. |
| macOS 15 or newer | `osx-universal.dmg` or `osx-universal.zip` | Open the disk image and drag the app to Applications, or extract the entire app bundle. One build covers Apple Silicon and Intel. |
| Android 8+ · ARM64 | `android.apk` | Choose this for most phones and tablets (`arm64-v8a`). Grant microphone permission only when sending your mic. |
| Android 8+ · ARM32 | `android-arm32.apk` | For devices running 32-bit Android on ARMv7 with NEON (`armeabi-v7a`), including some phones with a 64-bit chip. |
| Android 8+ · x86_64 | `android-x86_64.apk` | For Intel/AMD Android devices and x86_64 emulators. When upgrading from the old combined APK, download this file manually once. |
| Web browser | Included in each desktop package | Choose **Web player** on the computer. `web.zip` is the matching static client for a desktop server. |
| Developers | `source.zip` | Includes the source, fonts, build scripts and GitHub Actions workflows. |

### Windows

The **x64** installer and ZIP target **Windows 7 SP1** and newer. Windows 7 compatibility is experimental. The **ARM64** build requires **Windows 10 on Arm** or newer. Choose x64 on a 64-bit Intel or AMD PC.

On Windows 7, pairing keys live in the current Windows account. When moving to another account or computer, let the app create a fresh profile and pair your devices again. Copying `identity.cng` alone cannot transfer the private key. If the graphics driver cannot start the UI, try `AudioRelaySharp.exe --software`.

Windows uses WASAPI loopback for desktop playback. If you only want to listen, clear **Install VB-CABLE**. The first interactive install selects this optional driver by default. Windows may ask for administrator approval and a restart. You can also install it later under **Routing → When others connect → Set up VB-CABLE as a microphone**.

The EXE and installer are unsigned. Verify the release checksums before running them. The optional WebRTC library may need the [Microsoft Visual C++ runtime](https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist). The web player can also use secure WebSockets.

### Linux

On first launch, Linux opens in Simplified Chinese for Chinese locales and English otherwise. The first non-empty value of `LC_ALL`, `LC_MESSAGES` and `LANG` selects the language. Choose **Settings → 简体中文** or **设置 → English** to switch. Upgrades keep your selection.

Both **x64 and ARM64** target **glibc 2.27** (Ubuntu 18.04). Use a supported, patched system for everyday use. These are project compatibility targets, outside the [official .NET 11 support matrix](https://github.com/dotnet/core/blob/main/release-notes/11.0/supported-os.md) on legacy systems.

- On recent desktops use PipeWire 0.3.50 or newer, a session manager such as WirePlumber and `pw-dump`.
- Older desktops can keep PulseAudio. The app uses `libpulse` for audio and `pactl` for virtual devices. On Ubuntu 18.04 the DEB is the easiest way to get the dependencies. Keep the default PulseAudio service running.
- Portable builds use system OpenSSL, ICU, font and windowing libraries. Install `libopus0` on Debian or Ubuntu for efficient Opus encoding.

Run `uname -m` to choose between `x86_64` and `aarch64`. In a directory containing one release, choose **one** of the following examples. Replace `x64` with `arm64` where appropriate.
For Compatible, replace `linux-x64` with `linux-x64-compatible` (or `linux-arm64-compatible`) and `audiorelaysharp-bin` with `audiorelaysharp-compatible-bin`.

```sh
# Debian / Ubuntu
sudo apt install ./AudioRelaySharp-*-linux-x64.deb

# Arch Linux, in a folder containing one release
sudo pacman -U --needed ./audiorelaysharp-bin-*-"$(uname -m)".pkg.tar.zst

# AppImage
chmod +x AudioRelaySharp-*-linux-x64.AppImage
./AudioRelaySharp-*-linux-x64.AppImage

# Portable archive
tar -xzf AudioRelaySharp-*-linux-x64.tar.gz
./AudioRelaySharp-*-linux-x64/AudioRelaySharp
```

**Arch Linux** — The local package includes the web player, launcher, desktop entry and icons. See [Arch installation and AUR status](docs/aur.md) for verification, local builds with `paru`, and the `paru` and `yay` commands to use after the first AUR upload.

If automatic detection picks the wrong server, run `ARS_LINUX_AUDIO=pulse audiorelaysharp` or `ARS_LINUX_AUDIO=pipewire audiorelaysharp`. If FUSE is unavailable, run the AppImage with `--appimage-extract-and-run`. On Wayland the client connects directly to the compositor. To force a backend, quit the running instance and set `AWAUI_LINUX_BACKEND=x11` or `AWAUI_LINUX_BACKEND=wayland` before the launch command. On niri, minimize hides the window. Launch the app again to restore the same session.

### macOS and Android

- **Mac** — This build is ad-hoc signed. It has no Apple Developer ID signature or notarization, so Gatekeeper may block it. Follow your system's security policy. See the [Mac guide](docs/macos.md) for local builds and permissions. Grant local network, system audio or microphone access as needed.
- **Android** — Releases starting with v0.2.5 use a dedicated signing certificate. An older development-signed APK cannot be upgraded in place. Uninstalling it removes local settings and pairings. Future releases signed with the same key can update the app normally. See the [release certificate fingerprint](docs/releasing.md#android-key-management). Android 10 or later is required to capture eligible app playback.

### Verify a download

Download `SHA256SUMS` beside the assets from the same release. On Linux run `sha256sum --ignore-missing -c SHA256SUMS`. On macOS use `shasum -a 256 FILE`, or use `Get-FileHash FILE -Algorithm SHA256` in PowerShell. Compare the result for the exact filename. A matching digest checks file integrity. Code signing is a separate check.

## Checking for updates

Open **Settings → Updates → Check for updates** on desktop or Android. Automatic checks are on by default. The app waits at least 15 seconds after startup and checks while the window is visible and idle. After a successful check it waits 24 hours. If GitHub is unreachable it waits an hour before trying again. Manual checks work even when automatic checks are off.

The **web player** has the same controls at the bottom of the page. Automatic checks start off and your choice applies to that site. To update a bundled web player, update the sharing computer and refresh the page.

Checks contact GitHub over HTTPS for the latest stable release. GitHub can see the request's IP address. Audio, device names and pairing data stay out of the request. Read the release highlights in the update dialog. **Download for this device** opens the matching GitHub asset in your browser. If no matching asset is available, open the release page. Verify the file, then run the installer or replace the portable build yourself. **Skip this version** hides that reminder and keeps the release available in Settings.

Windows and Linux packages use UPX for the main executable in both editions. Some security tools may flag packed files. Verify downloads against the release's `SHA256SUMS`. For an unpacked executable, use a local `dotnet publish` build as described in the [build guide](docs/build.md).

## First connection

**Quick setup** on the computer offers **Listen**, **Mic only** and **Headset**. Apply a mode, then select the same mode on the phone when connecting. Use the [hands-on guide](docs/guide.md) for the browser, sidetone fixes, mic monitoring and USB.

### Listen to your computer on a phone

1. Put both devices on the same trusted network. If the UI opens in Chinese, select **设置 → English** on each device.
2. On the computer, open **Routing → When others connect**. Set **Send from** to **System audio** or a specific playback device. Go back to **Studio** and select **Share audio**.
3. On the phone, choose the computer in **Devices → Connect**. Select your speaker or headphones under **Receive on**. Leave sending off if you only want to listen.
4. Compare the six digits on both screens. Confirm the requested directions on the computer. Start a song and check the level meter. If discovery fails, enter the computer's IP address. Include brackets for an IPv6 address with a port, e.g. `[fd00::12]:24832`. Discovery uses IPv4.
5. Open the chart on the device card for live statistics. **Pause** keeps the session open. **End** disconnects and releases the route.

<details>
<summary>See which audio direction to set on each device</summary>

![Linux routing. The left panel controls a shared computer and the right panel controls a connecting device.](docs/images/en/routing.png)

Use **When others connect** on the sharing device and **When I connect** on the connecting device. The two panels are independent. For listening only, send from the computer and receive on the phone. For microphone only, reverse the directions.

</details>

### Use your phone as a microphone

On the computer, choose a **Receive on** device under **When others connect**, then select **Share audio** in Studio. Connect from the phone and set **Send from** to **Default microphone**. Turn receiving off for microphone-only use, or wear headphones when streaming both ways. Pick the matching device in your meeting or recording app.

| Computer | Receive phone audio on | Select as the meeting microphone |
| --- | --- | --- |
| Linux | **Virtual mic per device** | The AudioRelaySharp input for your phone. On PulseAudio, select the input without the `_bus` suffix. |
| Windows | **CABLE In 16 Ch** on the computer | **CABLE Output** |
| macOS | An installed virtual device such as [BlackHole 2ch](https://github.com/ExistentialAudio/BlackHole) | The same virtual device |

On Windows, setup refreshes the device list and selects **CABLE In 16 Ch** for incoming connections when available. Older drivers may expose only **CABLE Input**. In that case your route stays unchanged. See the [VB-CABLE guide](docs/VB-CABLE.md) for existing cables and device conflicts. To stop recording, disconnect the stream or stop sharing from the Android notification.

**Hearing yourself in headphones connected to your phone?** On the computer, mute only **Send** for that phone. Keep **Receive** on. If the echo stops, check which playback device the computer sends back. [Follow the two-way audio guide](https://github.com/mysteriousmy/AudioRelaySharp/wiki/Two-way-audio-without-echo).

### Send different apps to different devices

On Linux, choose an independent virtual speaker and microphone for incoming connections. Connect a phone and a tablet. In the system mixer, route the music player to the phone's virtual speaker and a game to the tablet's. Each device has independent gain and mute controls. Virtual devices disappear on disconnect. The devices follow separate playback clocks, so this is unsuitable for sample-synchronized multi-room playback.

### Browser, Android playback and USB

- **Browser** — Open **Web player** on the computer, enable access, choose the correct network address and scan the QR code. Compare the full SHA-256 certificate fingerprint before trusting the self-signed site. If you cannot verify it, use a native client. Pick listen, microphone or both. The desktop asks for approval each time. The standalone Web archive requires the matching server. Opening the HTML file directly will not connect.
- **Android playback** — Choose app audio as the source and accept the Android system capture prompt. Protected media, calls and apps that disallow capture can be silent.
- **USB** — Connect a data cable and enable Android USB tethering. Scan again or enter the computer's USB interface address. USB debugging is unnecessary. Tethering can change the default network or use mobile data.

## Quality and latency

**The connecting device chooses quality. Each receiver controls its own playback buffer.** For two-way audio, set **Audio quality** to 128 kbps on the phone and **Send quality** to 32 kbps to hear stereo playback and send a mono mic. Both directions use the same quality by default and when connecting to older native hosts. Other clients can choose independently.

| Setting | Choices |
| --- | --- |
| Default | Opus 128 kbps, Movies & games, 10 ms, automatic native transport |
| Codec | Opus 10, 24, 32, 64, 96, 128, 160, 256 or 450 kbps, or 16-bit PCM at 1536 kbps per direction |
| Buffer | Auto, Movies & games 10 ms, Normal 25 ms, Music 100 ms, or Custom 5–200 ms in 5 ms steps |
| Transport | Native Auto prefers UDP with TCP fallback. A TCP preference takes priority, otherwise forced UDP requires UDP. The web player uses WebRTC or WSS. |

In **Studio → Stream preferences**, open **Audio quality** for codecs. Choose **Buffer → Custom** for the slider, then select **Apply buffer**.

Opus uses variable bitrate. The lowest three tiers encode mono. At 10 kbps the minimum buffer is 40 ms. A hardware callback can also raise the effective minimum. Reconnect after changing codec or devices. Adjust the buffer while listening. Per-device settings override global defaults.

On desktop and Android, open **Stream details** from the chart icon on a connection. Check the active codec and, when listening, compare your requested buffer with the playback target. **Buffer based on** explains when the audio device, packet duration or arrival pattern needs more headroom. Windows, macOS and Android releases include libopus 1.6.1. Linux prefers the system library and falls back to Concentus.

<p>
  <img src="docs/images/en/quality.png" width="32%" alt="Codec choices">
  <img src="docs/images/en/buffers.png" width="32%" alt="Buffer presets">
  <img src="docs/images/en/custom.png" width="32%" alt="Custom buffer slider">
</p>

## Troubleshooting

- **Can't find a device** — Check sharing, local network permissions and router client isolation. Restrict firewall access to trusted networks. Defaults are UDP 24831 for discovery, TCP/UDP 24832 for native sessions and TCP 24833 for the web player. WebRTC negotiates additional UDP ports.
- **Dropouts or delay** — Try Auto or Normal buffering. Check lost packets and underruns, then compare USB with Wi-Fi. The displayed RTT measures the control path. Bluetooth and audio hardware can add latency.
- **No sound** — Check both routing directions and mute states. A virtual speaker needs an application playing to it. Refresh and reconnect after changing physical devices.
- **Graphics issues** — Inspect the renderer in Settings. Windows, Linux and Android prefer Vulkan. Windows can fall back to Direct3D 11, Linux and Android to OpenGL ES. macOS uses Metal. Try `--software` on the desktop or enable **Reduce motion**.
- **Appearance** — Pick Mint, Ocean, Iris, Rose, Amber or Lime in Settings. Use the sun or moon button to toggle light and dark mode. The web player stores preferences per site.

![Theme and accessibility settings](docs/images/en/themes.png)

## Build from source

Install .NET SDK 11.0.100 or a compatible .NET 11 update, Python 3.10+ and Node.js 22+. The solution builds the desktop projects and tests. Android and Web are separate workloads.

For a Compatible build also install .NET SDK 10.0.405 (or a later 10.0.4xx patch). The packaging script selects it with [a separate global.json](scripts/compatible/global.json). Keep the .NET 11 WebAssembly player for both editions.

```sh
git clone https://github.com/mysteriousmy/AudioRelaySharp.git
cd AudioRelaySharp
dotnet build AudioRelaySharp.slnx -c Release
dotnet test tests/Relay.Tests -c Release
node --test tests/Browser/audio.test.mjs
dotnet run --project src/Desktop
```

For distribution, build the browser once. Then run the command for your target OS. Use `python` in place of `python3` where applicable.

Windows, macOS and Android packaging also needs CMake 3.22+ and a C compiler. Install Ninja for Android and Linux cross-builds. The script verifies and builds [libopus from source](docs/build.md#原生-opus) for each target architecture.

```sh
dotnet workload install wasm-tools
dotnet publish src/Browser -c Release -o artifacts/browser
python3 scripts/release.py web source --web-dir artifacts/browser/wwwroot

# Linux, with Clang, zlib headers, dpkg and squashfs-tools
python3 scripts/release.py linux-x64 --installers --web-dir artifacts/browser/wwwroot
python3 scripts/release.py linux-x64-compatible --installers --web-dir artifacts/browser/wwwroot
# Windows, with Visual Studio C++ tools, Windows SDK and Inno Setup 6.3+
python3 scripts/release.py win-x64 --installers --web-dir artifacts/browser/wwwroot
python3 scripts/release.py win-x64-compatible --installers --web-dir artifacts/browser/wwwroot
# macOS 15+, with Xcode command line tools
python3 scripts/release.py osx-universal --installers --web-dir artifacts/browser/wwwroot

# Android, with JDK, Android SDK 37 and NDK 28.2.13676358
dotnet workload install android --version 11.0.100.1
python3 scripts/release.py android android-arm32 android-x86_64

python3 scripts/check-release.py
```

Use `linux-arm64` or `win-arm64` on an Arm build host. Omit `--installers` for portable packages. Desktop and Android releases use NativeAOT. The browser uses WebAssembly AOT. Local APKs use a development key unless you supply your own signing configuration. See the [build guide](docs/build.md), [architecture](docs/architecture.md), [verification notes](docs/verification.md), [release guide](docs/releasing.md) and [release workflow](https://github.com/mysteriousmy/AudioRelaySharp/blob/main/.github/workflows/release.yml).

Linux releases pin the glibc ABI using AotAnywhere and Zig. Build Windows x64 with MSVC for the Windows 7 target. From Linux, use `ARS_WIN_LINKER=xwin ARS_WINDOWS_SDK=/path/to/xwin bash scripts/cross-win.sh` with an SDK and CRT import library tree. The default MinGW cross-build is for newer Windows versions. See the [compatibility tests](docs/verification.md).

## Acknowledgments

The Windows x64 compatibility build uses [YY-Thunks](https://github.com/Chuyu-Team/YY-Thunks) and [VC-LTL](https://github.com/Chuyu-Team/VC-LTL5). Thanks also to the [PulseAudio](https://www.freedesktop.org/wiki/Software/PulseAudio/) contributors.

Thanks to the contributors to [AwAUI](https://github.com/AwAUI/AwAUI) and [AwA.Arc](https://github.com/AwAUI/AwA.Arc) for the UI and icons, [.NET](https://github.com/dotnet/runtime) and [AotAnywhere](https://www.nuget.org/packages/StuDev.AotAnywhere) for the native toolchain, [PipeWire](https://pipewire.org/) for Linux routing, [Opus](https://opus-codec.org/) and [Concentus](https://github.com/lostromb/concentus) for audio coding, [libdatachannel](https://github.com/paullouisageneau/libdatachannel) for WebRTC, [QRCoder](https://github.com/codebude/QRCoder) for QR codes, [Noto](https://github.com/notofonts) for type, and [AppImage](https://appimage.org/) and [Inno Setup](https://jrsoftware.org/isinfo.php) for packaging.

## License

AudioRelaySharp uses the [MIT + NO CLAUDE License (MITNC-1.0)](LICENSE). This source-available license permits commercial use, modification and redistribution under its terms. Section 2 excludes Anthropic, PBC and the other parties defined there.

[Earlier versions](https://github.com/mysteriousmy/AudioRelaySharp/tree/2ece8d4e00a01740ff3a79726bab0fd22efafd91) and contributions already distributed under MIT retain their [original terms](licenses/AudioRelaySharp-legacy-MIT.txt). Dependencies keep their [own licenses](THIRD_PARTY.md).

The optional unchanged VB-CABLE package is donationware from [VB-Audio](https://www.vb-cable.com/). Please [support its authors and review the distribution terms](https://vb-audio.com/Services/licensing.htm). AudioRelaySharp is independent of AudioRelay and VB-Audio.
