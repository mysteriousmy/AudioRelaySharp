# AudioRelaySharp website and handbook

- [Website](https://mysteriousmy.github.io/AudioRelaySharp/) · [官网](https://mysteriousmy.github.io/AudioRelaySharp/index-zh-CN.html)
- [Handbook](https://mysteriousmy.github.io/AudioRelaySharp/docs/) · [图文使用手册](https://mysteriousmy.github.io/AudioRelaySharp/docs/index-zh-CN.html)
- [Offline copy](https://mysteriousmy.github.io/AudioRelaySharp/AudioRelaySharp-handbook.zip)

Each chapter has a static English and Simplified Chinese URL. HTML includes the text, chapter links, screenshots, canonical URL and language alternatives. Search loads a small local index for the active language when needed. To read offline, extract the ZIP and open `AudioRelaySharp/docs/index.html` or `AudioRelaySharp/docs/index-zh-CN.html`.

## Edit the content

- Edit product and download copy in `site/templates/`. Keep both languages in the same template. The platform files, SHA-256 digests and sizes come from the latest stable GitHub release. A changed package layout requires updating `download_groups` in `site/build.py`.
- Edit illustrated chapters in the [GitHub Wiki](https://github.com/mysteriousmy/AudioRelaySharp/wiki). The first connection guide and CLI reference come from `docs/guide*.md` and `docs/cli.md`. Add bilingual chapters to `site/chapters.py` and keep existing slugs stable.
- Wiki screenshots use the existing standalone `<p>` lines with PNG images, widths and alternative text. The builder only imports known local screenshot paths. Raw Wiki HTML is not executed. The installation chapter also accounts for the older combined APK description in the Wiki.
- Change the shared header, themes, search and image preview in `base.html`, `base.css`, `preferences.js` and `site.js`. The landing page and reading view have separate styles and scripts.

## Build and preview locally

Use Python 3.10+ with Beautiful Soup 4, Jinja2 3.1+ and markdown-it-py, plus Git, the GitHub CLI and jq. On Ubuntu 24.04 the Python packages are `python3-bs4`, `python3-jinja2` and `python3-markdown-it`. From the repository root, run the following in Bash with an authenticated GitHub CLI.

```sh
repo=mysteriousmy/AudioRelaySharp
temp=$(mktemp -d)
git clone --depth 1 "https://github.com/$repo.wiki.git" "$temp/wiki"
gh api "repos/$repo/releases/latest" > "$temp/release.json"
gh release download "$(jq -r .tag_name "$temp/release.json")" -R "$repo" -p SHA256SUMS -D "$temp"
python3 site/build.py --wiki "$temp/wiki" --release "$temp/release.json" \
  --checksums "$temp/SHA256SUMS" --output "$temp/AudioRelaySharp" \
  --stars "$(gh api "repos/$repo" --jq .stargazers_count)"
python3 -m http.server 8080 --bind 127.0.0.1 --directory "$temp/AudioRelaySharp"
```

Open [the local site](http://127.0.0.1:8080/). Use an empty output directory for every build. The generator verifies the release manifest and checks the rendered pages, local links, image paths, search anchors, language pairs, sitemap and offline archive before it exits.

## Publish

[Website and handbook](https://github.com/mysteriousmy/AudioRelaySharp/actions/workflows/pages.yml) deploys to the `github-pages` environment from `main` on site changes, Wiki edits and successful runs of the Release workflow. Pull requests only run the build checks. For a manually republished asset, run the Pages workflow on `main` after updating `SHA256SUMS`. A failed check leaves the previous deployment in place.
