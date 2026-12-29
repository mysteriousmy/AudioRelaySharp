#!/usr/bin/env bash
# Run only after the tag, platform tests and signed APKs have all passed.
set -euo pipefail
: "${GITHUB_SHA:?}" "${GITHUB_REF_NAME:?}" "${GH_REPO:?}" "${GITHUB_REPOSITORY:?}" "${GH_TOKEN:?}"
tag="$GITHUB_REF_NAME"
[[ "$GITHUB_REF_TYPE" == tag && "$tag" =~ ^v[0-9]+\.[0-9]+\.[0-9]+$ && "$GH_REPO" == "$GITHUB_REPOSITORY" ]]
dir="$(realpath "$1")"
repo="repos/$GH_REPO"
[[ "$(gh api "$repo/commits/$tag" --jq .sha)" == "$GITHUB_SHA" ]]
(cd "$dir" && sha256sum --strict --check SHA256SUMS)
[[ "$(wc -l < "$dir/SHA256SUMS")" == 31 ]]
# A retry may resume our own draft. Never replace an existing public release.
marker="<!-- verified-build:$GITHUB_SHA -->"
draft=$(gh api --paginate "$repo/releases?per_page=100" | jq -r --arg tag "$tag" '.[] | select(.tag_name == $tag) | .id')
if [[ -n "$draft" ]]; then
  gh api "$repo/releases/$draft" | jq -e --arg marker "$marker" '.draft and (.body | contains($marker))' >/dev/null \
    || { echo 'Refusing to overwrite a published release or an unrelated draft.' >&2; exit 1; }
else
  notes=$(mktemp)
  trap 'rm -f "$notes"' EXIT
  cat scripts/release-notes.md > "$notes"
  printf '\n%s\n' "$marker" >> "$notes"
  gh release create "$tag" --verify-tag --draft --title "AudioRelaySharp $tag" --notes-file "$notes"
  draft=$(gh release view "$tag" --json databaseId --jq .databaseId)
fi
gh release upload "$tag" "$dir"/* --clobber
local_hashes=$(cd "$dir" && sha256sum -- * | LC_ALL=C sort)
remote_hashes=$(gh api "$repo/releases/$draft/assets?per_page=100" \
  --jq '.[] | select(.state == "uploaded") | ((.digest | sub("^sha256:"; "")) + "  " + .name)' | LC_ALL=C sort)
diff -u <(echo "$local_hashes") <(echo "$remote_hashes")
[[ "$(gh api "$repo/commits/$tag" --jq .sha)" == "$GITHUB_SHA" ]]
gh release edit "$tag" --draft=false --latest
gh release view "$tag" --json url,isDraft,assets --jq '{url,isDraft,files:(.assets|length)}'
