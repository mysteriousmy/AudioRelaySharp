#!/usr/bin/env bash
# Build both macOS slices with the project SDK, seal the bundle and make a local preview ZIP.
set -euo pipefail
cd "$(dirname "$0")/.."
if [[ "$(uname -s)" == Linux ]] && ! command -v rcodesign >/dev/null; then
  version=0.29.0
  cpu=$(uname -m)
  case "$cpu" in
    x86_64) digest=dbe85cedd8ee4217b64e9a0e4c2aef92ab8bcaaa41f20bde99781ff02e600002 ;;
    aarch64) digest=4af92c87ddf52f5f2d1258a3b4e56c7dcb8f1b2468df744976c5f139e031961f ;;
    *) echo "Install rcodesign on this host" >&2; exit 1 ;;
  esac
  temporary=$(mktemp -d)
  trap 'rm -rf -- "$temporary"' EXIT
  package="apple-codesign-$version-$cpu-unknown-linux-musl"
  echo "Fetching a pinned temporary rcodesign $version for this build"
  curl --proto '=https' --proto-redir '=https' --connect-timeout 20 --max-time 600 --retry 2 -fsSL \
    "https://github.com/indygreg/apple-platform-rs/releases/download/apple-codesign/$version/$package.tar.gz" \
    -o "$temporary/tool.tar.gz"
  (cd "$temporary"; echo "$digest  tool.tar.gz" | sha256sum --check -)
  tar -xOzf "$temporary/tool.tar.gz" "$package/rcodesign" > "$temporary/rcodesign"
  chmod 700 "$temporary/rcodesign"
  export PATH="$temporary:$PATH"
fi
python3 scripts/release.py osx-universal "$@"
