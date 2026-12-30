// Apply the shared preference before either stylesheet paints.
(() => {
  const root = document.documentElement;
  root.classList.add('js');
  const dark = matchMedia('(prefers-color-scheme: dark)');
  const apply = () => {
    let theme;
    try { theme = localStorage.getItem('audiorelaysharp:theme'); } catch {}
    root.dataset.theme = theme || (dark.matches ? 'dark' : 'light');
  };
  apply();
  dark.addEventListener?.('change', apply);
})();
