
(() => {
  const page = document.querySelector('.role-controls-directory');
  if (!page) return;
  const tabs = [...page.querySelectorAll('[data-role-tab]')];
  const panels = [...page.querySelectorAll('[data-role-panel]')];
  const nav = page.querySelector('.role-directory__nav');
  const keys = tabs.map(tab => tab.dataset.roleTab);
  let current;
  const keyForHash = () => location.hash.slice(1).startsWith('role-') ? location.hash.slice(6) : '';
  const total = page.querySelectorAll('.role-page-card').length;
  page.querySelector('[data-role-total]').textContent = total + ' pages across 3 roles';
  for (const panel of panels) {
    const key = panel.dataset.rolePanel;
    if (key !== 'copy') {
      const count = panel.querySelectorAll('.role-page-card').length;
      page.querySelector('[data-role-description="' + key + '"]').textContent = count + ' pages';
      panel.style.setProperty('--role-rows', Math.ceil(count / 2));
    }
    panel.setAttribute('role','tabpanel');
    panel.setAttribute('aria-labelledby','role-tab-' + key);
  }
  function activate(key, mode) {
    if (!keys.includes(key)) key = 'seeker';
    current = key;
    for (const tab of tabs) {
      const active = tab.dataset.roleTab === key;
      tab.setAttribute('aria-selected', String(active));
      tab.tabIndex = active ? 0 : -1;
    }
    for (const panel of panels) panel.hidden = panel.dataset.rolePanel !== key;
    if (mode && location.hash !== '#role-' + key) {
      const url = new URL(location.href); url.hash = 'role-' + key;
      if (mode === 'push') history.pushState(null, '', url);
      else history.replaceState(null, '', url);
    }
  }
  nav.setAttribute('role','tablist'); nav.setAttribute('aria-orientation','vertical');
  for (const [i,tab] of tabs.entries()) {
    tab.setAttribute('role','tab'); tab.setAttribute('aria-controls',tab.dataset.roleTab === 'copy' ? 'role-copy-form' : 'role-' + tab.dataset.roleTab);
    tab.addEventListener('click', event => {
      if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) return;
      event.preventDefault(); activate(tab.dataset.roleTab,'push');
    });
    tab.addEventListener('keydown', event => {
      const next = ['ArrowRight','ArrowDown'].includes(event.key) ? (i+1)%tabs.length :
           ['ArrowLeft','ArrowUp'].includes(event.key) ? (i+tabs.length-1)%tabs.length :
           event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length-1 : -1;
      if (next < 0) return; event.preventDefault(); activate(keys[next],'push'); tabs[next].focus();
    });
  }
  let initial = keyForHash();
  try {
    const remembered = sessionStorage.getItem('speakup.admin.roleControls.submitTab');
    sessionStorage.removeItem('speakup.admin.roleControls.submitTab');
    if (!keys.includes(initial) && keys.includes(remembered)) initial = remembered;
  } catch {}
  activate(initial,'replace');
  function onRoute() { activate(keyForHash()); }
  window.addEventListener('popstate',onRoute); window.addEventListener('hashchange',onRoute);
  for (const form of page.querySelectorAll('#role-access-form,#role-copy-form')) {
    form.addEventListener('submit', () => {
      try { sessionStorage.setItem('speakup.admin.roleControls.submitTab',current); } catch {}
    });
  }
})();
