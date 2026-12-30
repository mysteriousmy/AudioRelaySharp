#!/usr/bin/env python3
"""Build the bilingual GitHub Pages site. All inputs are local and read-only."""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import shutil
import zipfile
from pathlib import Path
from xml.etree import ElementTree as ET

from jinja2 import Environment, FileSystemLoader, StrictUndefined

from chapters import CHAPTERS, GROUPS
from check import check_site
from handbook import REPO, ROOT, page, render_chapter

SITE = Path(__file__).resolve().parent
URL = 'https://mysteriousmy.github.io/AudioRelaySharp/'
PLATFORMS = ('Windows', 'macOS', 'Linux', 'Android', 'Web')
ARCH = ('x64', 'arm64')


def load_release(data, checksums):
    tag = data['tag_name']
    if data['draft'] or data['prerelease'] or not re.fullmatch(r'v\d+\.\d+\.\d+', tag):
        raise ValueError('A stable release is required')
    assets = {}
    for entry in data['assets']:
        name = entry['name']
        link = f'{REPO}/releases/download/{tag}/{name}'
        if (not re.fullmatch(r'[\w.-]+', name) or entry['browser_download_url'] != link
                or entry['state'] != 'uploaded' or name in assets or entry['size'] <= 0
                or not re.fullmatch('sha256:[a-f0-9]{64}', entry['digest'])):
            raise ValueError(f'Invalid release asset {name}')
        assets[name] = dict(name=name, href=link, sha=entry['digest'][7:],
                            size=f"{entry['size'] / 1048576:.2f} MiB")
    if hashlib.sha256(checksums).hexdigest() != assets['SHA256SUMS']['sha']:
        raise ValueError('Manifest digest differs from the published release')
    expected = {k: v['sha'] for k, v in assets.items() if k != 'SHA256SUMS'}
    pairs = [line.split('  ', 1) for line in checksums.decode('ascii').splitlines()]
    if len(pairs) != len(expected) or {name: sha for sha, name in pairs} != expected:
        raise ValueError('SHA256SUMS and release assets disagree')
    return tag, assets


def download_groups(version, files, zh):
    prefix = 'AudioRelaySharp-' + version + '-'
    groups = {p: [] for p in PLATFORMS}

    def add(platform, cpu, fmt, file, compat=False):
        groups[platform].append(dict(cpu=cpu, fmt=fmt, compatible=compat, **files[file]))

    for compatible in (False, True):
        suffix = '-compatible' if compatible else ''
        for arch in ARCH:
            label = 'ARM64' if arch == 'arm64' else 'x64'
            stem = f'{arch}{suffix}'
            add('Windows', label, '安装程序' if zh else 'Installer', prefix + f'win-{stem}-setup.exe', compatible)
            add('Windows', label, '便携 ZIP' if zh else 'Portable ZIP', prefix + f'win-{stem}.zip', compatible)
            for ext, fmt in (('AppImage', 'AppImage'), ('deb', 'Debian / Ubuntu'), ('tar.gz', 'tar.gz')):
                add('Linux', label, fmt, prefix + f'linux-{stem}.{ext}', compatible)
            cpu = 'aarch64' if arch == 'arm64' else 'x86_64'
            package = re.compile(rf'audiorelaysharp{suffix}-bin-{re.escape(version)}-\d+-{cpu}\.pkg\.tar\.zst')
            (name,) = [file for file in files if package.fullmatch(file)]
            add('Linux', label, 'Arch Linux', name, compatible)
    for ext in ('dmg', 'zip'):
        add('macOS', 'Universal', ext.upper(), prefix + 'osx-universal.' + ext)
    for arch, abi, suffix in [('ARM64', 'arm64-v8a', ''), ('ARM32', 'armeabi-v7a', '-arm32'),
                              ('x86_64', 'x86_64', '-x86_64')]:
        add('Android', arch, 'APK · ' + abi, prefix + 'android' + suffix + '.apk')
    add('Web', 'WASM', 'Web ZIP', prefix + 'web.zip')
    return groups


def write_map(output, urls):
    ns = 'http://www.sitemaps.org/schemas/sitemap/0.9'
    ET.register_namespace('', ns)
    doc = ET.Element(f'{{{ns}}}urlset')
    for url in urls:
        node = ET.SubElement(doc, f'{{{ns}}}url')
        ET.SubElement(node, f'{{{ns}}}loc').text = url
    ET.indent(doc)
    ET.ElementTree(doc).write(output / 'sitemap.xml', encoding='utf-8', xml_declaration=True)


def build(output, wiki, tag, assets, stars):
    docs = output / 'docs'
    (docs / 'images').mkdir(parents=True)
    shutil.copytree(SITE / 'assets', output / 'assets')
    shutil.copyfile(ROOT / 'assets/relay.svg', output / 'assets/relay.svg')
    shutil.copyfile(ROOT / 'LICENSE', output / 'LICENSE.txt')
    env = Environment(loader=FileSystemLoader(SITE / 'templates'), autoescape=True,
                      undefined=StrictUndefined, trim_blocks=True, lstrip_blocks=True)
    env.globals.update(repo=REPO, tag=tag, platforms=PLATFORMS, stars=stars, site=URL,
                       chapters=CHAPTERS, groups=GROUPS, page=page)
    urls = []
    for zh in (False, True):
        loc = 'zh-CN' if zh else 'en'
        def t(en, cn):
            return cn if zh else en
        def link(slug):
            return page(slug, zh)
        def publish(slug, template, title, description, **params):
            name = link(slug)
            en, cn = (URL + page(slug, lang).removesuffix('index.html')
                      for lang in (False, True))
            canonical = cn if zh else en
            urls.append(canonical)
            content = env.get_template(template + '.html').render(
                zh=zh, lang=loc, t=t, link=link, title=title, description=description, canonical=canonical,
                other=page(slug.split('/')[-1], not zh), en=en, cn=cn, kind=template,
                root='../' if slug.startswith('docs/') else '', **params)
            (output / name).write_text(content, encoding='utf-8')

        publish('index', 'home',
                t('AudioRelaySharp · Wireless microphone and LAN audio streaming',
                  'AudioRelaySharp · 手机当电脑麦克风与局域网音频传输'),
                t('Use your phone as a PC microphone or wireless speaker. Stream both ways over Wi-Fi or USB with Windows, Linux, macOS, Android and the built-in web player. Free, no account required.',
                  '手机变电脑麦克风或无线音箱，用 Wi-Fi 或 USB 双向传输声音。支持 Windows、Linux、macOS、Android 和浏览器。免费使用，无需账号。'))
        publish('downloads', 'downloads',
                t('Download AudioRelaySharp', '下载 AudioRelaySharp') + ' ' + tag,
                t('Official downloads for Windows, macOS, Linux and Android. Choose the right architecture, compare editions and verify your file with SHA-256.',
                  '下载 AudioRelaySharp 官方安装包、免安装包与 Android APK，查看旧版电脑兼容选项、安装步骤及 SHA-256 校验值。'),
                packages=download_groups(tag[1:], assets, zh), manifest=assets['SHA256SUMS'],
                source_file=assets[f'AudioRelaySharp-{tag[1:]}-source.zip'])

        search = []
        for i, chapter in enumerate(CHAPTERS):
            info = render_chapter(chapter, zh, wiki, docs)
            title = chapter.title[zh]
            search.append(dict(url=link(chapter.slug), title=title, entries=info.pop('index')))
            publish('docs/' + chapter.slug, 'doc',
                    title + (' · AudioRelaySharp' if 'AudioRelaySharp' not in title else ''),
                    chapter=chapter, number=i, **info)
        # A local script also works when reading the extracted ZIP over file://.
        (docs / ('search-' + loc + '.js')).write_text(
            'window.handbookIndex=' + json.dumps(search, ensure_ascii=False, separators=(',', ':')) + ';\n',
            encoding='utf-8')
    write_map(output, urls)
    with zipfile.ZipFile(output / 'AudioRelaySharp-handbook.zip', 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as z:
        for file in sorted(output.rglob('*')):
            if file.is_file() and file.suffix not in {'.zip', '.xml'}:
                z.write(file, 'AudioRelaySharp/' + file.relative_to(output).as_posix())
    check_site(output, URL, assets)
    print(f'{tag}: {len(urls)} pages, {len(list((docs / "images").glob("*.png")))} illustrations, '
          f'{len(assets)} verified assets')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ('wiki', 'release', 'checksums', 'output'):
        parser.add_argument('--' + arg, type=Path, required=True)
    parser.add_argument('--stars', type=int, default=0)
    args = parser.parse_args()
    if args.output.exists() and any(args.output.iterdir()):
        parser.error('Choose a new or empty output directory')
    tag, files = load_release(json.loads(args.release.read_text(encoding='utf-8')), args.checksums.read_bytes())
    build(args.output, args.wiki, tag, files, args.stars)


if __name__ == '__main__':
    main()
