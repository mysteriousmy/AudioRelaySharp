#!/usr/bin/env bash
# Run on each native Linux release runner. Bind only the packages and this test.
set -euo pipefail
folder=$(realpath "${1:?pass the release directory}")
script=$(realpath "$(dirname "$0")/test-pulse.sh")
archive=("$folder"/*.tar.gz)
[[ ${#archive[@]} == 1 ]] || { echo "Provide one Linux edition at a time" >&2; exit 1; }
cpu=
mounts=()
case "${archive[0]}" in
  *-linux-x64-compatible.tar.gz) cpu=Penryn-v1; emulator=qemu-x86_64-static ;;
  *-linux-arm64-compatible.tar.gz) cpu=cortex-a53; emulator=qemu-aarch64-static ;;
esac
if [[ -n "$cpu" ]]; then
  tool=$(command -v "$emulator") || { echo "Install qemu-user-static for the old CPU test" >&2; exit 1; }
  mounts+=(-v "$tool:/qemu:ro")
fi
docker run --rm -i -v "$folder:/packages:ro" -v "$script:/test-pulse.sh:ro" \
  "${mounts[@]}" ubuntu:18.04@sha256:152dc042452c496007f07ca9127571cb9c29697f42acbfad72324b2bb2e43c98 \
  bash -se -- "$cpu" <<'BIONIC'
export DEBIAN_FRONTEND=noninteractive
set -o pipefail
ldd --version | sed -n 1p
apt-get -o Acquire::Retries=3 update -qq
apt-get -o Acquire::Retries=3 install -y --no-install-recommends \
  /packages/*.deb pulseaudio pulseaudio-utils xvfb xauth xdotool fonts-dejavu-core >/tmp/apt.log || {
  tail -40 /tmp/apt.log
  exit 1
}
useradd --create-home relaytest
cd /tmp
tar xf /packages/*.tar.gz
runuser -u relaytest -- ./AudioRelaySharp-*-linux-*/AudioRelaySharp --check-local
runuser -u relaytest -- /packages/*.AppImage --appimage-extract-and-run --check-local
runuser -u relaytest -- audiorelaysharp --check-local
runuser -u relaytest -- audiorelaysharp --check-opus
if [[ -n "$1" ]]; then
  # Use 18.04's loader and libraries too. A recent host loader may require AVX.
  echo "Testing Compatible on $1"
  timeout 90 runuser -u relaytest -- /qemu -cpu "$1" /usr/bin/audiorelaysharp --check-local
fi
runuser -u relaytest -- bash /test-pulse.sh /usr/bin/audiorelaysharp 8 --opus
runuser -u relaytest -- xvfb-run -a -s '-screen 0 1366x900x24' bash -se <<'GUI'
export AWAUI_LINUX_BACKEND=x11
cd /usr/lib/audiorelaysharp
audiorelaysharp &
pid=$!
trap 'kill "$pid" 2>/dev/null || true' EXIT
timeout 20s xdotool search --sync --onlyvisible --pid "$pid" --name AudioRelaySharp getwindowgeometry
test -s "$HOME/.local/share/AudioRelaySharp/identity.pfx"
kill -0 "$pid"
GUI
BIONIC
