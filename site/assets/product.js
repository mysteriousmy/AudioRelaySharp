(() => {
  'use strict';
  // Suggest a platform, never a CPU type. Browser architecture reporting can be misleading.
  function platform() {
    const ua = navigator.userAgentData?.platform || navigator.userAgent;
    if (/android/i.test(ua)) return 'android';
    if (/iphone|ipad|ipod/i.test(ua) || (/mac/i.test(ua) && navigator.maxTouchPoints > 1)) return 'web';
    if (/windows/i.test(ua)) return 'windows';
    if (/mac/i.test(ua)) return 'macos';
    if (/linux/i.test(ua)) return 'linux';
    return '';
  }

  const suggested = platform();
  const links = [...document.querySelectorAll('.os-list a')];
  if (links.length) {
    const platforms = links.map(link => document.getElementById(link.hash.slice(1)));
    function select() {
      let id = location.hash.slice(1);
      if (!platforms.some(section => section.id === id)) {
        const desktop = id === 'desktop' && ['web', 'android'].includes(suggested);
        id = desktop ? 'windows' : suggested || 'windows';
      }
      platforms.forEach((section, i) => {
        section.hidden = section.id !== id;
        if (section.hidden) links[i].removeAttribute('aria-current');
        else links[i].setAttribute('aria-current', 'true');
      });
    }
    select();
    window.addEventListener('hashchange', select);
    return;
  }

  const tabs = [...document.querySelectorAll('[role=tab]')];
  function switchTab(selected) {
    tabs.forEach(tab => {
      const show = tab === selected;
      tab.tabIndex = show ? 0 : -1;
      tab.setAttribute('aria-selected', String(show));
      document.getElementById(tab.getAttribute('aria-controls')).hidden = !show;
    });
  }
  tabs.forEach((tab, i) => {
    tab.addEventListener('click', () => switchTab(tab));
    tab.addEventListener('keydown', event => {
      const target = { ArrowLeft: i - 1, ArrowRight: i + 1, Home: 0, End: tabs.length - 1 }[event.key];
      if (target === undefined) return;
      event.preventDefault();
      const next = tabs[(target + tabs.length) % tabs.length];
      switchTab(next);
      next.focus();
    });
  });
  switchTab(tabs[0]);

  const hero = document.querySelector('.hero');
  const mark = hero.querySelector('.object');
  const motion = matchMedia('(prefers-reduced-motion: no-preference) and (pointer: fine)');
  const visibility = new IntersectionObserver(entries => {
    hero.classList.toggle('visible', entries[0].isIntersecting);
  });
  visibility.observe(hero);
  hero.addEventListener('pointermove', event => {
    if (!motion.matches) return;
    mark.style.setProperty('--px', (event.clientX / innerWidth - .5) * 25 + 'px');
    mark.style.setProperty('--py', (event.clientY / innerHeight - .5) * 19 + 'px');
  }, { passive: true });
  hero.addEventListener('pointerleave', () => {
    mark.style.removeProperty('--px');
    mark.style.removeProperty('--py');
  });
})();
