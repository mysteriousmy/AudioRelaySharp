#!/usr/bin/env bash
# Exercise both virtual routes without opening any physical devices.
set -euo pipefail
program=$(realpath "${1:?pass the path to the published AudioRelaySharp binary}")
shift
runtime=$(mktemp -d)
export HOME="$runtime" XDG_RUNTIME_DIR="$runtime" PULSE_RUNTIME_PATH="$runtime/pulse"
export PULSE_SERVER="unix:$PULSE_RUNTIME_PATH/native" ARS_PRIVATE_AUDIO_TEST=1
export ARS_LINUX_AUDIO=pulse
mkdir -m700 "$PULSE_RUNTIME_PATH"
cleanup() {
  if [[ -n ${server:-} ]]; then
    kill "$server" 2>/dev/null || true
    wait "$server" || true
  fi
  rm -rf -- "$runtime"
}
trap cleanup EXIT
pulseaudio --daemonize=no -n --exit-idle-time=-1 --use-pid-file=no \
  -L module-native-protocol-unix -L "module-null-sink sink_name=fixture rate=48000" >"$runtime/log" 2>&1 &
server=$!
for i in {1..100}; do
  [[ -S $PULSE_RUNTIME_PATH/native ]] && break
  sleep 0.05
done
pactl info >/dev/null || { cat "$runtime/log"; exit 1; }
"$program" --devices | grep -F 'loop:fixture'
timeout 45s "$program" --check-pulse "$@"
for group in sinks sources modules; do
  listing=$(pactl list short "$group")
  if grep -F 'ars.device.' <<<"$listing"; then
    echo "PulseAudio left a virtual device behind" >&2
    exit 1
  fi
done
