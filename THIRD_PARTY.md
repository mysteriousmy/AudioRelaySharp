# Third-party components

The original AudioRelaySharp sources are available under the [MIT license](LICENSE). Third-party components retain their own licenses. Notices for redistributed components are in [licenses](licenses/).

| Component | License and source |
| --- | --- |
| .NET 11 runtime, ASP.NET Core and .NET for Android | MIT and upstream notices. [Runtime](https://github.com/dotnet/runtime/tree/v11.0.0), [ASP.NET Core](https://github.com/dotnet/aspnetcore/tree/v11.0.0), [Android](https://github.com/dotnet/android) |
| .NET 10 runtime and ASP.NET Core (Compatible) | MIT · [Runtime](https://github.com/dotnet/runtime/tree/v10.0.16) and [notices](licenses/dotnet10-NOTICES.txt) · [ASP.NET Core](https://github.com/dotnet/aspnetcore/tree/v10.0.16) and [notices](licenses/aspnetcore10-NOTICES.txt) |
| AwAUI 0.3.21 | [MIT](licenses/AwAUI.txt) · [source](https://github.com/AwAUI/AwAUI/tree/v0.3.21) |
| AwAUI.Arc.Core 0.3.9 | [MIT](licenses/AwA.Arc.txt) · [source](https://github.com/AwAUI/AwA.Arc/tree/v0.3.9) · [icon and upstream notices](licenses/AwA.Arc-NOTICES.md) |
| UPX 5.3.1 (Windows and Linux application executables) | [License and special exception for packed programs](https://github.com/upx/upx/blob/v5.3.1/LICENSE) · [unmodified tool and source](https://github.com/upx/upx/releases/tag/v5.3.1). Use `upx -d` on a copy to decompress the executable. |
| Concentus 2.2.3 | [BSD-style notices](licenses/Concentus.txt) · [source](https://github.com/lostromb/concentus) |
| YY-Thunks 1.2.3, Windows x64 | [MIT](licenses/YY-Thunks.txt) · [corresponding source](https://github.com/Chuyu-Team/YY-Thunks/tree/b41fb80b8d316581eec0959600aeb0e7339d0e5e) |
| VC-LTL 5.3.1, Windows x64 | [EPL-2.0](licenses/VC-LTL.txt) · [corresponding source and build files](https://github.com/Chuyu-Team/VC-LTL5/tree/cba9ab9bda943d1659b3d89aef9227f53423f0d5) |
| libopus 1.6.1 for Windows, macOS, Android and the web player | [BSD-style notices](licenses/Opus.txt) · [Xiph source and checksums](https://opus-codec.org/downloads/) · [Native build script](scripts/native_opus.py) · [CMake](src/Native/Opus/CMakeLists.txt) · [WASM build script](scripts/build-web-opus.sh) |
| QRCoder 1.7.0 | [MIT](licenses/QRCoder.txt) · [source](https://github.com/codebude/QRCoder) |
| Subset of Noto Sans CJK SC and platform font data | [SIL OFL](licenses/Noto-OFL.txt) · [CJK source](https://github.com/notofonts/noto-cjk) · [Latin OFL](licenses/Noto-Latin-OFL.txt) · [Unicode data](licenses/UNICODE-LICENSE.txt) |

## Desktop build tools

Cross-builds use [StuDev.AotAnywhere 1.2.1](https://www.nuget.org/packages/StuDev.AotAnywhere/1.2.1) (MIT) and the Zig toolchain. See the [Zig license](licenses/Zig.txt) and [MinGW-w64 notice](licenses/MinGW-w64.txt) for the cross-linked runtime components. On Linux the Mac preview is sealed with [rcodesign](https://github.com/indygreg/apple-platform-rs). The packaging tools are not included in the application.

Windows Setup uses [Inno Setup](https://jrsoftware.org/isinfo.php). Each Linux AppImage embeds the unmodified [type-2 runtime, release 20251108](https://github.com/AppImage/type2-runtime/releases/tag/20251108). See the [runtime and dependency notices](licenses/AppImage-runtime.txt), [runtime source](https://github.com/AppImage/type2-runtime/tree/20251108) and [build instructions](https://github.com/AppImage/type2-runtime/blob/20251108/BUILD.md). The application files are stored separately in a SquashFS filesystem.

The Mac application uses Apple system frameworks. [BlackHole](https://github.com/ExistentialAudio/BlackHole) is an optional audio device installed separately by the user.

## Optional WebRTC library

Windows x64 packages copy the unmodified `datachannel.dll` from [MediaToolkit.WebRtc.Native.win-x64 0.24.6.1](https://www.nuget.org/packages/MediaToolkit.WebRtc.Native.win-x64/0.24.6.1). The source form of the MPL-covered components is available from [libdatachannel v0.24.6](https://github.com/paullouisageneau/libdatachannel/tree/v0.24.6), [its dependency tree](https://github.com/paullouisageneau/libdatachannel/tree/v0.24.6/deps), [libjuice](https://github.com/paullouisageneau/libjuice) and the [NuGet packager's source revision](https://github.com/Rukhlov/MediaToolkit.NetCore/tree/3ea7c24a093ee841d71b5fda05fe7e68e8ba8816). The [Mozilla Public License 2.0](licenses/MPL-2.0.txt) applies to that library. The Windows build also incorporates [OpenSSL](licenses/OpenSSL.txt), [libsrtp](licenses/libsrtp.txt) and [usrsctp](licenses/usrsctp.md). AudioRelaySharp calls the separate library using its public C interface.

Windows ARM64 packages include the unmodified [libdatachannel v0.25.0 ARM64 DLL](https://github.com/paullouisageneau/libdatachannel/releases/tag/v0.25.0), its license and its bundled dependency notices under `licenses/libdatachannel-arm64/`. Its [source code](https://github.com/paullouisageneau/libdatachannel/tree/v0.25.0) and [corresponding dependencies](https://github.com/paullouisageneau/libdatachannel/tree/v0.25.0/deps) are available upstream. The application selects the matching C structure layout for the two ABI versions.

Linux uses the system PipeWire or PulseAudio libraries. It can use system-provided libopus and libdatachannel. These libraries are not copied into the Linux archive. Native desktop and browser clients can still connect via the TLS paths when WebRTC is unavailable.

The Windows x64 release links the unmodified YY-Thunks and VC-LTL components from their NuGet packages. Their respective licenses apply to those components. VC-LTL source is available under EPL-2.0 at the revision linked above. AudioRelaySharp's own code remains under MIT.

The universal macOS package includes the browser player and uses the WSS fallback without a bundled WebRTC library.

The Windows installer includes [Simplified Chinese messages for Inno Setup](https://github.com/kira-96/Inno-Setup-Chinese-Simplified-Translation/tree/1ff90acc4ed4aee82b1cda43253243deee3daed4) under the [MIT license](licenses/Inno-Chinese.txt).

## Optional Windows driver

VB-CABLE is donationware by VB-Audio at [www.vb-cable.com](https://www.vb-cable.com/). All contributions are welcome. Please [donate or purchase a license](https://vb-audio.com/Services/licensing.htm) if it is useful. The default Windows archive includes an unchanged copy of the basic package under [VB-Audio's distribution conditions](https://vb-audio.com/Services/licensing.htm). Professional deployments can require additional licenses. See [the driver guide](docs/VB-CABLE.md). No driver is included in the source, Linux, Android or Web archives.

AudioRelaySharp is an independent project. It does not contain AudioRelay application code, assets or its protocol implementation.
