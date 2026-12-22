#!/usr/bin/env bash
# Create an AUR source tree from an already verified GitHub release or a CI preview.
set -euo pipefail
export LC_ALL=C
root=$(cd "$(dirname "$0")/../.." && pwd)
edition=
if [[ ${1:-} == --compatible ]]; then
    edition=-compatible
    shift
fi
tag=${1:?usage: prepare.sh [--compatible] vX.Y.Z DIST [OUTPUT] [PKGREL]}
dist=${2:?a directory with SHA256SUMS and both Linux tarballs is required}
out=${3:-"$root/artifacts/aur$edition"}
pkgrel=${4:-1}
[[ $tag =~ ^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$ && $pkgrel =~ ^[1-9][0-9]*$ ]] || {
    echo 'Expected vMAJOR.MINOR.PATCH and a positive package revision.' >&2
    exit 1
}
version=${tag#v}
mkdir -p "$out"
out=$(realpath "$out")
stage=$(mktemp -d)
trap 'rm -r -- "$stage"' EXIT
mkdir "$stage/recipe" "$stage/archives"
cp "$root/LICENSE" "$root/scripts/AudioRelaySharp.desktop" "$stage/recipe/"
declare -A sums
for rid in x64 arm64; do
    name="AudioRelaySharp-$version-linux-$rid$edition.tar.gz"
    expected=$(awk -v file="$name" 'NF == 2 && $2 == file {print $1}' "$dist/SHA256SUMS")
    actual=$(sha256sum "$dist/$name" | cut -d' ' -f1)
    [[ $expected =~ ^[a-f0-9]{64}$ && $expected == "$actual" ]] || {
        echo "Missing, duplicate or incorrect digest for $name" >&2
        exit 1
    }
    sums[$rid]=$actual
    cp "$dist/$name" "$stage/archives/"
done
desktop=$(sha256sum "$stage/recipe/AudioRelaySharp.desktop" | cut -d' ' -f1)
sed -e "s/@VERSION@/$version/g" -e "s/@PKGREL@/$pkgrel/g" -e "s/@DESKTOP@/$desktop/g" \
    -e "s/@EDITION@/$edition/g" \
    -e "s/@X64@/${sums[x64]}/g" -e "s/@ARM64@/${sums[arm64]}/g" \
    "$root/scripts/aur/PKGBUILD.in" > "$stage/recipe/PKGBUILD"

# Run the recipe without network access, tokens, the checkout or host package database.
image=docker.io/library/archlinux:base-devel@sha256:77c25013573c376b92eb96021aa0e2920d7430c0cb81c44dcfe98838d4b05b4a
docker run --rm --network=none --cap-drop=ALL --security-opt=no-new-privileges \
    --user "$(id -u):$(id -g)" -e HOME=/tmp -e LC_ALL=C.UTF-8 \
    -v "$stage:/build" -v "$root/scripts/aur/check.sh:/check.sh:ro" \
    -w /build "$image" bash /check.sh "$version" "$pkgrel" "$edition"

mkdir -p "$out/recipe" "$out/packages"
install -m644 -t "$out/recipe" "$stage/recipe/"{PKGBUILD,.SRCINFO,LICENSE,AudioRelaySharp.desktop}
install -m644 -t "$out/packages" "$stage/"*.pkg.tar.zst
echo "Arch files for audiorelaysharp$edition-bin $version-$pkgrel are in $out/recipe"
