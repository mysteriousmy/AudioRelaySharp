(() => {
  'use strict';
  const root = document.documentElement;
  const zh = root.lang === 'zh-CN';
  const manual = root.dataset.kind === 'doc';
  const narrow = matchMedia('(max-width: 920px)');
  const menu = document.querySelector('[data-menu]');
  const nav = document.getElementById(menu.getAttribute('aria-controls'));
  const input = document.getElementById('search');
  const searchBox = document.querySelector('.search-box');
  const results = document.querySelector('.results');
  const directory = document.querySelector('.directory');
  const lightbox = document.querySelector('.lightbox');

  function setMenu(open) {
    nav.classList.toggle('open', open);
    menu.setAttribute('aria-expanded', String(open));
  }
  menu.addEventListener('click', () => setMenu(!nav.classList.contains('open')));
  narrow.addEventListener?.('change', () => setMenu(false));
  document.addEventListener('click', event => {
    if (!menu.contains(event.target) && (!nav.contains(event.target) || event.target.closest('a'))) {
      setMenu(false);
    }
  });

  document.querySelector('.theme').addEventListener('click', () => {
    const value = root.dataset.theme === 'dark' ? 'light' : 'dark';
    root.dataset.theme = value;
    try { localStorage.setItem('audiorelaysharp:theme', value); } catch {}
  });

  // Language links always point to the translated chapter, even without scripts.
  const alternate = document.querySelector('[data-lang]');
  const translated = new URL(alternate.href);
  function updateLanguageLink() {
    translated.hash = location.hash;
    alternate.href = translated.href;
  }
  updateLanguageLink();
  window.addEventListener('hashchange', updateLanguageLink);

  document.querySelectorAll('dialog').forEach(dialog => {
    dialog.addEventListener('click', event => {
      if (event.target === dialog || event.target.closest('[data-close]')) dialog.close();
    });
  });
  if (lightbox.showModal) {
    const image = lightbox.querySelector('img');
    document.addEventListener('click', event => {
      const link = event.target.closest('[data-zoom]');
      if (!link || event.defaultPrevented || event.ctrlKey || event.metaKey ||
          event.altKey || event.shiftKey || event.button !== 0) return;
      event.preventDefault();
      image.alt = link.querySelector('img')?.alt || link.textContent;
      image.src = link.href;
      lightbox.classList.remove('expanded');
      lightbox.showModal();
      lightbox.scrollTop = lightbox.scrollLeft = 0;
    });
    image.addEventListener('click', () => lightbox.classList.toggle('expanded'));
  }

  document.addEventListener('click', async event => {
    const button = event.target.closest('button[data-copy]');
    if (!button || button.disabled) return;
    const original = [...button.childNodes];
    button.disabled = true;
    try {
      await navigator.clipboard.writeText(button.dataset.copy);
      button.textContent = zh ? '已复制' : 'Copied';
    } catch {
      const code = button.parentElement.querySelector('code');
      const range = document.createRange();
      range.selectNodeContents(code);
      const selection = window.getSelection();
      selection.removeAllRanges();
      selection.addRange(range);
      button.textContent = zh ? '已选中，请手动复制' : 'Selected — copy manually';
    }
    setTimeout(() => {
      button.replaceChildren(...original);
      button.disabled = false;
    }, 2000);
  });

  // Load only the active language, on demand. Local scripts work from an extracted ZIP.
  const prefix = manual ? '' : 'docs/';
  let loading = false;
  function note(text) {
    const p = document.createElement('p');
    p.textContent = text;
    results.append(p);
  }
  function loadIndex() {
    if (window.handbookIndex || loading) return;
    loading = true;
    const script = document.createElement('script');
    script.src = prefix + 'search-' + root.lang + '.js';
    script.onload = search;
    script.onerror = () => {
      results.replaceChildren();
      note(zh ? '索引加载失败，请从目录打开章节。' : 'Search unavailable. Open a chapter from the handbook.');
      if (directory) directory.hidden = false;
      loading = false;
    };
    document.head.append(script);
  }

  function excerpt(link, text, token) {
    const i = token ? text.toLowerCase().indexOf(token) : -1;
    const small = document.createElement('small');
    if (i < 0) {
      small.textContent = text.slice(0, 86);
    } else {
      const start = Math.max(0, i - 20);
      const end = i + token.length;
      const mark = document.createElement('mark');
      mark.textContent = text.slice(i, end);
      small.append((start ? '…' : '') + text.slice(start, i), mark, text.slice(end, end + 56).trimEnd());
      if (text.length > end + 56) small.append('…');
    }
    link.append(small);
  }

  function search() {
    const terms = input.value.toLowerCase().trim().split(/\s+/).filter(Boolean);
    results.replaceChildren();
    if (directory) {
      directory.hidden = terms.length > 0;
      nav.scrollTop = 0;
      if (!terms.length) return;
    }
    if (!window.handbookIndex) {
      note(zh ? '正在载入手册…' : 'Loading the handbook…');
      loadIndex();
      return;
    }
    if (!terms.length) note(zh ? '常用教程' : 'Popular guides');
    const matches = [];
    for (const chapter of window.handbookIndex) {
      if (!terms.length && !/^(quick-start|phone-mic|browser-mic|headset|listen|troubleshooting)[.-]/.test(chapter.url)) continue;
      const title = chapter.title.toLowerCase();
      let best;
      // Show one result per chapter, linked directly to the closest relevant heading.
      for (const entry of chapter.entries) {
        const label = entry.label.toLowerCase();
        const body = entry.text.toLowerCase();
        let score = 0;
        for (const term of terms) {
          if (title.includes(term)) score += 8;
          else if (label.includes(term)) score += 5;
          else if (body.includes(term)) score += 1;
          else { score = -1; break; }
        }
        if (score >= 0 && (!best || score > best.score)) best = { chapter, entry, score };
      }
      if (best) matches.push(best);
    }
    matches.sort((a, b) => b.score - a.score);
    if (!matches.length) note(zh ? '没有找到相关章节，试试更短的关键词。' : 'No matches. Try a shorter phrase.');
    for (const { chapter, entry } of matches) {
      const link = document.createElement('a');
      link.href = prefix + chapter.url + (entry.anchor ? '#' + entry.anchor : '');
      link.textContent = chapter.title;
      if (terms.length) {
        const text = (entry.label + ' ' + entry.text).trim();
        excerpt(link, text, terms.find(term => text.toLowerCase().includes(term)));
      }
      results.append(link);
    }
  }

  function openSearch() {
    if (manual) {
      if (narrow.matches) setMenu(true);
    } else if (searchBox.showModal) {
      setMenu(false);
      if (!searchBox.open) searchBox.showModal();
    } else {
      location.href = prefix + (zh ? 'index-zh-CN.html' : 'index.html');
      return;
    }
    input.focus();
    input.select();
    search();
  }
  document.querySelectorAll('.search-start').forEach(button => button.addEventListener('click', openSearch));
  input.addEventListener('focus', loadIndex);
  input.addEventListener('input', search);
  document.addEventListener('keydown', event => {
    if (event.isComposing || lightbox.open) return;
    const key = event.key;
    if (key === 'Escape' && !searchBox?.open) {
      if (input.value) {
        input.value = '';
        search();
        input.focus();
      } else if (nav.classList.contains('open')) {
        setMenu(false);
        menu.focus();
      } else if (event.target === input) input.blur();
    }
    if ((key === '/' && event.target !== input) ||
        ((event.metaKey || event.ctrlKey) && key.toLowerCase() === 'k')) {
      event.preventDefault();
      openSearch();
      return;
    }
    if (event.target === input && !event.shiftKey && key === 'Enter' && results.querySelector('a')) {
      event.preventDefault();
      results.querySelector('a').click();
    }
    if ((key === 'ArrowDown' || key === 'ArrowUp') && (event.target === input || results.contains(event.target))) {
      const links = [input, ...results.querySelectorAll('a')];
      event.preventDefault();
      const pos = links.indexOf(event.target) + (key === 'ArrowDown' ? 1 : -1);
      links[(pos + links.length) % links.length].focus();
    }
  });
})();
