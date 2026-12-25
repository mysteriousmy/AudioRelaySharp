#!/usr/bin/env bash
# The desktop project restores AotAnywhere when cross-linking by default.
set -euo pipefail
root=$(cd "$(dirname "$0")/.." && pwd)
cd "$root"
options=()
target=win-x64
if [[ ${1:-} == --compatible ]]; then
  shift
  target=win-x64-compatible
  options+=(-p:ArsCompatible=true)
fi
out="$(realpath -m "${1:-artifacts/$target}")"
temporary=$(mktemp -d)
trap 'rm -r -- "$temporary"' EXIT
options+=("-p:ArsOpusRoot=$temporary")
if [[ $target == *-compatible ]]; then cd scripts/compatible; fi
if [[ ${ARS_WIN_LINKER:-aotanywhere} == aotanywhere ]]; then
  python3 "$root/scripts/native_opus.py" win-x64 --output "$temporary"
  dotnet publish "$root/src/Desktop" -c Release -r win-x64 -o "$out" "${options[@]}" "${@:2}"
  exit 0
fi
[[ $ARS_WIN_LINKER == xwin ]] || { echo "ARS_WIN_LINKER must be aotanywhere or xwin" >&2; exit 1; }
# Optional fallback using local Windows SDK and CRT import libraries.
: "${ARS_WINDOWS_SDK:?Set ARS_WINDOWS_SDK to the root of a local xwin SDK and CRT tree}"
sdk="$(cd "$root" && realpath "$ARS_WINDOWS_SDK")"
command -v lld-link >/dev/null
for path in crt/lib/x86_64/libcmt.lib sdk/lib/ucrt/x86_64/ucrt.lib sdk/lib/um/x86_64/synchronization.lib; do
  test -f "$sdk/$path" || { echo "Missing $sdk/$path" >&2; exit 1; }
done
ARS_WINDOWS_SDK="$sdk" CMAKE_TOOLCHAIN_FILE="$root/src/Native/Opus/xwin.cmake" \
  python3 "$root/scripts/native_opus.py" win-x64 --output "$temporary"
# Import library names in the SDK and the compatibility object differ in case.
for name in Synchronization Gdi32 PowrProf Dnsapi DXGI; do
  ln -s "$sdk/sdk/lib/um/x86_64/${name,,}.lib" "$temporary/$name.lib"
done
export LIB="$temporary;$sdk/crt/lib/x86_64;$sdk/sdk/lib/ucrt/x86_64;$sdk/sdk/lib/um/x86_64"
dotnet publish "$root/src/Desktop" -c Release -r win-x64 -p:UseAotAnywhere=false -p:DisableUnsupportedError=true \
  -p:IlcUseEnvironmentalTools=true -p:CppLinker=lld-link -p:EnableSourceLink=false \
  -p:NativeDebugSymbols=false -o "$out" "${options[@]}" "${@:2}"
