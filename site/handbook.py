"""Render the project Wiki and the two guides shipped with the application."""
from __future__ import annotations

import re
import shutil
import struct
from pathlib import Path
from urllib.parse import unquote, urlsplit

from bs4 import BeautifulSoup
from markdown_it import MarkdownIt

from chapters import CHAPTERS

ROOT = Path(__file__).resolve().parents[1]
REPO = 'https://github.com/mysteriousmy/AudioRelaySharp'
WIKI = REPO + '/wiki/'
IMAGES = 'https://raw.githubusercontent.com/wiki/mysteriousmy/AudioRelaySharp/images/'
BOOK = {name: (c.slug, i) for c in CHAPTERS if c.wiki for i, name in enumerate(c.wiki)}
MARKDOWN = MarkdownIt('commonmark', {'html': False}).enable('table')


def page(slug, zh):
    return slug + ('-zh-CN' if zh else '') + '.html'


def doc_link(href, zh):
    if href.startswith('#'):
        return href
    if href.startswith(WIKI):
        name, _, anchor = unquote(href[len(WIKI):]).partition('#')
        if name in BOOK:
            slug, lang = BOOK[name]
            return page(slug, lang) + ('#' + anchor if anchor else '')
        if not name:
            return page('index', zh)
    if href in ('cli.md', REPO + '/blob/v0.6.0/docs/cli.md', REPO + '/blob/main/docs/cli.md'):
        return page('terminal', zh)
    path, delim, anchor = href.partition('#')
    if path in ('guide.md', 'guide.zh-CN.md'):
        return page('quick-start', 'zh-CN' in path) + delim + anchor
    if href == REPO + '/releases/latest':
        return '../' + page('downloads', zh)
    if href in ('macos.md', 'VB-CABLE.md'):
        return REPO + '/blob/main/docs/' + href
    if href == '../src/Core/Voice/VoiceModels.cs':
        return REPO + '/blob/main/src/Core/Voice/VoiceModels.cs'
    if urlsplit(href).scheme == 'https' and urlsplit(href).hostname:
        return href
    raise ValueError(f'Unsupported documentation link {href!r}')


def terminal_guide(text, zh):
    # cli.md pairs paragraphs and uses bilingual table cells. Keep code blocks intact.
    blocks = []
    for block in text.split('\n\n'):
        if block.startswith('## '):
            block = '## ' + block[3:].split(' · ')[zh]
        elif block.startswith('|'):
            def cell(s):
                if ' / ' in s and re.search('[一-鿿]', s):
                    return s.split(' / ', 1)[zh]
                return s
            block = '\n'.join('|'.join(cell(part) for part in line.split('|'))
                              for line in block.splitlines())
        elif block.startswith(('```', '<a ')):
            pass
        elif bool(re.search('[一-鿿]', block)) != zh:
            continue
        blocks.append(block)
    return '\n\n'.join(blocks)


def read_chapter(chapter, zh, wiki):
    if chapter.wiki:
        file = wiki / (chapter.wiki[zh] + '.md')
        source = WIKI + file.stem
    else:
        file = ROOT / 'docs' / ('cli.md' if chapter.slug == 'terminal' else
                                'guide.zh-CN.md' if zh else 'guide.md')
        source = REPO + '/blob/main/docs/' + file.name
    if file.is_symlink() or not file.is_file():
        raise ValueError(f'Missing chapter {file}')
    raw = file.read_text(encoding='utf-8').strip()
    # The site supplies its own title, version, navigation and language selector.
    raw = re.sub(r'^# [^\n]+\n+', '', raw)
    if raw.startswith(('[', '**English**')):
        raw = raw.partition('\n\n')[2]
    raw = re.sub(r'\n+(?:---\n+)?\[← [^\n]+$', '', raw)
    if chapter.slug == 'terminal':
        raw = terminal_guide(raw, zh)
    if chapter.slug == 'install':
        # The original Wiki pre-dates the split into three Android packages.
        if zh:
            raw = raw.replace('打开 **[最新版下载页](' + REPO + '/releases/latest)**，展开 **Assets**。',
                              '打开 **[下载页](' + REPO + '/releases/latest)**，选择设备和处理器架构。')
            raw = raw.replace('| Android 8 及以上的 64 位设备 | `android.apk`，包含 arm64-v8a 与 x86_64 |',
                              '| Android 8+ · ARM64 | 大多数手机用 `android.apk`（arm64-v8a） |\n'
                              '| Android 8+ · ARM32 | 32 位 ARM 系统用 `android-arm32.apk`（ARMv7 和 NEON） |\n'
                              '| Android 8+ · x86_64 | Intel、AMD 设备或 x86_64 模拟器用 `android-x86_64.apk`。从旧合包升级时需手动覆盖安装一次 |')
        else:
            raw = raw.replace('** and expand **Assets**.', '** and select your platform.')
            raw = raw.replace('| 64-bit Android 8 or later | `android.apk` for arm64-v8a and x86_64 |',
                              '| Android 8+ · ARM64 | Most phones use `android.apk` (arm64-v8a) |\n'
                              '| Android 8+ · ARM32 | Use `android-arm32.apk` on 32-bit ARMv7 systems with NEON |\n'
                              '| Android 8+ · x86_64 | Use `android-x86_64.apk` on Intel or AMD devices and x86_64 emulators. Install it manually once when upgrading from the old combined APK |')
    return raw, source


def picture(url, wiki, output):
    if url.startswith(IMAGES):
        folder, name = wiki / 'images', url[len(IMAGES):]
    elif url.startswith('images/') or url.startswith(
            'https://raw.githubusercontent.com/mysteriousmy/AudioRelaySharp/v0.6.0/docs/images/'):
        folder, name = ROOT / 'docs/images', url.rsplit('/', 1)[1]
    else:
        raise ValueError(f'Unsupported screenshot {url}')
    src = folder / name
    if (not re.fullmatch(r'[a-z0-9-]+\.png', name) or folder.is_symlink()
            or src.is_symlink() or not src.is_file() or src.stat().st_size > 5_000_000):
        raise ValueError(f'Invalid screenshot {src}')
    with src.open('rb') as stream:
        if stream.read(16) != b'\x89PNG\r\n\x1a\n\x00\x00\x00\rIHDR':
            raise ValueError(f'Expected PNG in {src}')
        width, height = struct.unpack('>II', stream.read(8))
    target = output / 'images' / name
    if not target.exists():
        shutil.copyfile(src, target)
    return 'images/' + name, width, height


def render_chapter(chapter, zh, wiki, output):
    raw, source = read_chapter(chapter, zh, wiki)
    # Keep HTML disabled in Markdown. Only take the src, alt and display width
    # from the Wiki's standalone screenshot lines, never its links or markup.
    photos = []
    def photo_line(m):
        pictures = BeautifulSoup(m[0], 'html.parser').find_all('img')
        if not pictures:
            raise ValueError(f'Unknown HTML paragraph in {source}')
        photos.append(pictures)
        return f'ARS-FIGURE-{len(photos)}'

    raw = re.sub(r'^<p>.*</p>[ \t]*$', photo_line, raw, flags=re.M)
    raw = re.sub(r'^<a id="([\w-]+)"></a>$', r'ARS-ANCHOR-\1', raw, flags=re.M)
    doc = BeautifulSoup(MARKDOWN.render(raw), 'html.parser')
    if doc.find('img'):
        raise ValueError(f'Use a local screenshot block in {source}')
    for p in doc.find_all('p'):
        if p.string and p.string.startswith('ARS-ANCHOR-'):
            p.find_next('h2')['id'] = p.string.removeprefix('ARS-ANCHOR-')
            p.decompose()
        elif p.string and p.string.startswith('ARS-FIGURE-'):
            items = photos[int(p.string.removeprefix('ARS-FIGURE-')) - 1]
            group = doc.new_tag('div', attrs={'class': 'plates'})
            for img in items:
                path, w, h = picture(img['src'], wiki, output)
                fig = doc.new_tag('figure')
                fig['style'] = f'--width:{min(w, int(img["width"]))}px'
                link = doc.new_tag('a', href=path, attrs={'class': 'zoom', 'data-zoom': ''})
                link.append(doc.new_tag('img', src=path, alt=img['alt'], width=str(w),
                                        height=str(h), loading='lazy', decoding='async'))
                caption = doc.new_tag('figcaption')
                caption.string = img['alt']
                fig.extend([link, caption])
                group.append(fig)
            p.replace_with(group)
    for a in doc.find_all('a', href=True):
        if a.has_attr('data-zoom'):
            continue
        url = a['href']
        if url.endswith('.png'):
            a['href'] = picture(url, wiki, output)[0]
            a['data-zoom'] = ''
        else:
            a['href'] = doc_link(url, zh)
    for table in doc.find_all('table'):
        table.wrap(doc.new_tag('div', tabindex='0', attrs={'class': 'table-wrap'}))
    outline = []
    for num, head in enumerate(doc.find_all(['h2', 'h3']), 1):
        title = head.get_text(' ', strip=True)
        anchor = head.get('id', f'section-{num}')
        if chapter.slug == 'install' and head.name == 'h2':
            for platform in ('Windows', 'Linux', 'macOS', 'Android'):
                if title.startswith(platform):
                    anchor = platform.lower()
                    break
        head['id'] = anchor
        if head.name == 'h2':
            outline.append((anchor, title))
    # The offline index contains plain text, not Wiki HTML.
    index = [dict(anchor='', label='', text='')]
    for item in doc.find_all(recursive=False):
        if item.name in ('h2', 'h3'):
            index.append(dict(anchor=item['id'], label=item.get_text(' ', strip=True), text=''))
        else:
            index[-1]['text'] += item.get_text(' ', strip=True) + ' '
    intro = next((p.get_text(' ', strip=True) for p in doc.find_all('p') if p.get_text(strip=True)), '')
    return dict(html=str(doc), description=intro[:150].strip(), source=source, toc=outline, index=index)
