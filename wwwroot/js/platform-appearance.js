(() => {
  try {
    if (localStorage.getItem('hr_theme')) return;
  } catch {}
  const theme = document.currentScript.dataset.defaultTheme;
  document.documentElement.dataset.theme = theme === 'device'
    ? (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light')
    : theme;
})();
