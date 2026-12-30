(() => {
  'use strict';
  const zh = document.documentElement.lang === 'zh-CN';
  const rail = document.getElementById('chapters');
  const current = rail.querySelector('[aria-current=page]');
  const outline = Array.from(document.querySelectorAll('aside a[href^="#"]'),
    link => ({ link, heading: document.getElementById(link.hash.slice(1)) }));
  const toolbar = document.querySelector('.topbar');

  function alignRail() {
    if (rail.clientHeight && current.offsetTop + current.offsetHeight > rail.clientHeight) {
      rail.scrollTop = current.offsetTop - rail.clientHeight * .5;
    }
  }
  alignRail();
  matchMedia('(min-width: 921px)').addEventListener?.('change', alignRail);

  let active, pending = false;
  function highlight() {
    pending = false;
    if (!outline.length || !outline[0].link.offsetWidth) return;
    const threshold = toolbar.offsetHeight + 50;
    let next = outline[0].link;
    for (const item of outline) {
      if (item.heading.getBoundingClientRect().top > threshold) break;
      next = item.link;
    }
    if (innerHeight + scrollY >= document.documentElement.scrollHeight - 2) {
      next = outline[outline.length - 1].link;
    }
    if (next === active) return;
    active?.removeAttribute('aria-current');
    next.setAttribute('aria-current', 'location');
    active = next;
    const rail = next.parentElement;
    if (next.offsetTop < rail.scrollTop || next.offsetTop + next.offsetHeight > rail.scrollTop + rail.clientHeight) {
      rail.scrollTop = next.offsetTop - rail.clientHeight * .5;
    }
  }
  function schedule() {
    if (pending) return;
    pending = true;
    requestAnimationFrame(highlight);
  }
  window.addEventListener('scroll', schedule, { passive: true });
  window.addEventListener('resize', schedule);
  window.addEventListener('load', schedule);
  schedule();

  document.querySelectorAll('pre > code').forEach(code => {
    const pre = code.parentElement;
    const block = document.createElement('div');
    const button = document.createElement('button');
    block.className = 'block';
    button.type = 'button';
    button.dataset.copy = code.textContent.trimEnd();
    button.textContent = zh ? '复制命令' : 'Copy';
    pre.replaceWith(block);
    block.append(pre, button);
  });
})();
