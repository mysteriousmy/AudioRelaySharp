#!/usr/bin/env bash
# Run the binary from each layout without touching the user's installed packages.
set -euo pipefail
folder="$(realpath "$1")"
d="$(mktemp -d)"
trap 'rm -rf "$d"' EXIT
tar -xzf "$folder"/*.tar.gz -C "$d"
deb=("$folder"/*.deb)
[[ ${#deb[@]} == 1 ]] || { echo 'Provide one Linux edition at a time' >&2; exit 1; }
dpkg-deb -x "${deb[0]}" "$d/deb"
desktop-file-validate "$d/deb/usr/share/applications/AudioRelaySharp.desktop"
info=$("$d/deb/usr/bin/audiorelaysharp" --version)
echo "$info"
if [[ ${deb[0]} == *-compatible.deb ]]; then
  [[ "$info" == *'Compatible'*'NativeAOT 10.'* ]]
else
  [[ "$info" == *'NativeAOT 11.'* ]]
fi
"$d"/AudioRelaySharp-*-linux-*/AudioRelaySharp --check-opus
"$d"/AudioRelaySharp-*-linux-*/AudioRelaySharp --check-local
"$d/deb/usr/bin/audiorelaysharp" --check-local
"$folder"/*.AppImage --appimage-extract-and-run --check-local
echo 'Verified portable, Debian and AppImage audio loopback.'
