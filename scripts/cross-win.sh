#!/usr/bin/env bash
# The desktop project restores AotAnywhere when cross-linking by default.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ ${ARS_WIN_LINKER:-aotanywhere} == aotanywhere ]]; then
  exec dotnet publish src/Desktop -c Release -r win-x64 -o "${1:-artifacts/win-x64}" "${@:2}"
fi
[[ $ARS_WIN_LINKER == xwin ]] || { echo "ARS_WIN_LINKER must be aotanywhere or xwin" >&2; exit 1; }
# Optional fallback using local Windows SDK and CRT import libraries.
: "${ARS_WINDOWS_SDK:?Set ARS_WINDOWS_SDK to the root of a local xwin SDK and CRT tree}"
sdk="$(realpath "$ARS_WINDOWS_SDK")"
command -v lld-link >/dev/null
for path in crt/lib/x86_64/libcmt.lib sdk/lib/ucrt/x86_64/ucrt.lib sdk/lib/um/x86_64/synchronization.lib; do
  test -f "$sdk/$path" || { echo "Missing $sdk/$path" >&2; exit 1; }
done
temporary=$(mktemp -d)
trap 'rm -r -- "$temporary"' EXIT
# Import library names in the SDK and the compatibility object differ in case.
for name in Synchronization Gdi32 PowrProf Dnsapi DXGI; do
  ln -s "$sdk/sdk/lib/um/x86_64/${name,,}.lib" "$temporary/$name.lib"
done
export LIB="$temporary;$sdk/crt/lib/x86_64;$sdk/sdk/lib/ucrt/x86_64;$sdk/sdk/lib/um/x86_64"
dotnet publish src/Desktop -c Release -r win-x64 -p:UseAotAnywhere=false -p:DisableUnsupportedError=true \
  -p:IlcUseEnvironmentalTools=true -p:CppLinker=lld-link -p:EnableSourceLink=false \
  -p:NativeDebugSymbols=false -o "${1:-artifacts/win-x64}" "${@:2}"
