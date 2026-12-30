"""Checks shared by local builds and the Pages workflow."""
from __future__ import annotations

import json
import re
import zipfile
from pathlib import Path, PurePosixPath
from urllib.parse import unquote, urljoin, urlsplit
from xml.etree import ElementTree as ET

from bs4 import BeautifulSoup

from chapters import CHAPTERS
from handbook import page


def ensure(condition, message):
    if not condition:
        raise ValueError(message)


def check_site(output: Path, site: str, assets: dict):
    """Fail before publishing broken chapters, downloads, anchors, or incomplete offline copies."""
    pages = {file.relative_to(output).as_posix(): BeautifulSoup(file.read_bytes(), 'html.parser',
             from_encoding='utf-8') for file in output.rglob('*.html')}
    slugs = ['index', 'downloads', *('docs/' + c.slug for c in CHAPTERS)]
    ensure(set(pages) == {page(slug, zh) for slug in slugs for zh in (0, 1)}, 'Missing or unexpected pages')
    canonical = {path: site + path.removesuffix('index.html') for path in pages}
    sitemap = ET.parse(output / 'sitemap.xml')
    mapped = [tag.text for tag in sitemap.iter('{http://www.sitemaps.org/schemas/sitemap/0.9}loc')]
    ensure(sorted(mapped) == sorted(canonical.values()), 'Sitemap mismatch')
    manifest = {item['href'] for item in assets.values()}

    ids = {}
    for path, doc in pages.items():
        names = [tag['id'] for tag in doc.find_all(id=True)]
        ids[path] = set(names)
        ensure(len(names) == len(ids[path]), f'{path}: duplicate IDs')

    def local(path, link):
        ensure(link and '\\' not in link, f'{path}: invalid {link!r}')
        target = urlsplit(link)
        if target.scheme == 'https' and not link.startswith(site):
            return
        # The extracted handbook cannot contain the ZIP itself or the online sitemap.
        if not target.scheme:
            ensure(not target.path.endswith(('.zip', '.xml')), f'{path}: missing offline target {link}')
        full = urljoin(site + path, link)
        ensure(full.startswith(site), f'{path}: link outside the project {link}')
        url = urlsplit(full[len(site):])
        dest = unquote(url.path)
        if not dest or dest.endswith('/'):
            dest += 'index.html'
        ensure('..' not in PurePosixPath(dest).parts and not dest.startswith('/') and
               (output / dest).is_file(), f'{path}: missing file {link}')
        if url.fragment:
            ensure(unquote(url.fragment) in ids.get(dest, set()), f'{path}: broken anchor {link}')

    for path, doc in pages.items():
        zh = path.endswith('-zh-CN.html')
        lang = 'zh-CN' if zh else 'en'
        slug = path.removesuffix('-zh-CN.html' if zh else '.html')
        ensure(doc.html['lang'] == lang and doc.title.get_text(strip=True)
               and doc.find('meta', attrs={'name': 'description'})['content']
               and len(doc.select('main h1')) == 1, f'{path}: incomplete heading or metadata')
        ensure(doc.find('link', rel='canonical')['href'] == canonical[path], f'{path}: canonical mismatch')
        alternates = {tag['hreflang']: tag['href'] for tag in doc.find_all('link', hreflang=True)}
        ensure(alternates == {'en': canonical[page(slug, False)], 'zh-CN': canonical[page(slug, True)],
                              'x-default': canonical[page(slug, False)]}, f'{path}: missing translation')
        ensure(doc.select_one('a[data-lang]')['href'] == page(slug.split('/')[-1], not zh),
               f'{path}: language switch misdirected')
        for tag in doc.select('[src], [href]'):
            link = tag.get('src') or tag['href']
            if tag.has_attr('src'):
                ensure(not urlsplit(link).scheme, f'{path}: offline resource required {link}')
            local(path, link)
        for img in doc.select('img'):
            ensure(img.has_attr('alt'), f'{path}: missing image alternative')
        for node in doc.select('[aria-controls],[aria-labelledby]'):
            name = node.get('aria-controls') or node.get('aria-labelledby')
            ensure(name in ids[path], f'{path}: missing ARIA target {name}')
        for script in doc.find_all('script', src=False):
            ensure(script.get('type') == 'application/ld+json' and
                   json.loads(script.string)['url'] == canonical[path], f'{path}: invalid structured data')
        if slug == 'downloads':
            ensure(manifest <= {a['href'] for a in doc.select('a[href]')}, f'{path}: missing downloads')
            for row in doc.select('.file'):
                item = assets[row.a['title']]
                ensure(row.a['href'] == item['href'] and row.code.string == item['sha'] ==
                       row.button['data-copy'], f'{path}: wrong SHA-256 for {item["name"]}')
        if slug == 'docs/install':
            ensure(all(file in doc.article.get_text() for file in
                       ('android.apk', 'android-x86_64.apk', 'android-arm32.apk')), 'Check Android guidance')
        if doc.article:
            counterpart = page(slug, not zh)
            for heading in doc.select('article h2[id],article h3[id]'):
                ensure(heading['id'] in ids[counterpart],
                       f'{path}: translated chapter lacks anchor {heading["id"]}')
            ensure('ARS-FIGURE-' not in doc.article.get_text() and
                   'ARS-ANCHOR-' not in doc.article.get_text(), f'{path}: unresolved markup')

    for sheet in (output / 'assets').glob('*.css'):
        for link in re.findall(r'url\(([^)]+)\)', sheet.read_text(encoding='utf-8')):
            local('assets/' + sheet.name, link.strip('"\''))
    for zh, lang in enumerate(['en', 'zh-CN']):
        index = 'docs/search-' + lang + '.js'
        script = (output / index).read_text(encoding='utf-8')
        chapters = json.loads(script.removeprefix('window.handbookIndex=').rstrip(';\n'))
        ensure([c['url'] for c in chapters] == [page(c.slug, zh) for c in CHAPTERS], 'Incomplete search')
        for chapter in chapters:
            for item in chapter['entries']:
                local(index, chapter['url'] + '#' + item['anchor'])
    with zipfile.ZipFile(output / 'AudioRelaySharp-handbook.zip') as offline:
        expected = {'AudioRelaySharp/' + f.relative_to(output).as_posix() for f in output.rglob('*')
                    if f.is_file() and f.suffix not in {'.zip', '.xml'}}
        ensure(set(offline.namelist()) == expected and not offline.testzip(), 'Incomplete handbook archive')
