#!/usr/bin/env bash
# Use the public release bytes, including for a manual retry after an AUR outage.
set -euo pipefail
edition=
if [[ ${1:-} == --compatible ]]; then
    edition=-compatible
    shift
fi
tag=${1:?usage: download.sh [--compatible] vX.Y.Z EMPTY_DIRECTORY}
dir=${2:?a fresh directory for the download is required}
[[ $tag =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ ]] || {
    echo 'Expected a stable vMAJOR.MINOR.PATCH tag' >&2
    exit 1
}
repo=mysteriousmy/AudioRelaySharp
metadata=$(gh api "repos/$repo/releases/tags/$tag")
jq -e --arg tag "$tag" '.tag_name == $tag and .draft == false and .prerelease == false' \
    <<< "$metadata" >/dev/null || { echo 'Expected a published stable release.' >&2; exit 1; }

mkdir -p "$dir"
base="AudioRelaySharp-${tag#v}-linux"
files=(SHA256SUMS "$base-x64$edition.tar.gz" "$base-arm64$edition.tar.gz")
gh release download "$tag" --repo "$repo" --dir "$dir" \
    --pattern "${files[0]}" --pattern "${files[1]}" --pattern "${files[2]}"
for name in "${files[@]}"; do
    digest=$(jq -er --arg file "$name" \
        '.assets[] | select(.name == $file and .state == "uploaded") | .digest' <<< "$metadata")
    [[ $digest == "sha256:$(sha256sum "$dir/$name" | cut -d' ' -f1)" ]] || {
        echo "GitHub digest mismatch for $name" >&2
        exit 1
    }
    echo "Verified GitHub digest for $name"
done
