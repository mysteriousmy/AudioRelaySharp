#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
font="${1:-/usr/share/fonts/noto-cjk/NotoSansCJK-Regular.ttc}"
work=$(mktemp)
trap 'unlink "$work"' EXIT
subset() {
  pyftsubset "$font" --font-number=2 --output-file="$1" --text-file="$work" --name-IDs='*' --name-languages='*'
}
cat src/Browser/Program.cs src/UI/{PlaybackPicker,ThemePicker,StudioTheme,UpdatePanel}.cs src/Browser/wwwroot/*.js > "$work"
subset src/Browser/wwwroot/Chinese.otf
# Keep platform fonts for Latin text. Only add the characters used by this app.
python3 -c 'import sys; print("".join(sorted(set(c for c in sys.stdin.read() if ord(c)>255))))' \
  < <(cat src/{Core,Desktop,Desktop/Mac,Android,UI}/*.cs) > "$work"
subset src/UI/Chinese.otf
