
(() => {
  const page = document.querySelector('.platform-tabs-page');
  if (!page) return;
  const tabs = [...page.querySelectorAll('[data-settings-tab]')];
  const panes = [...page.querySelectorAll('[data-settings-pane]')];
  const form = page.querySelector('#platform-settings-form');
  const email = page.querySelector('.settings-platform__email');
  const review = page.querySelector('.settings-platform__review');
  const description = page.querySelector('[data-settings-description]');
  const descriptions = {
    'general': 'Limits, defaults and access rules for the whole platform.',
    'platform-access': 'Choose which features each workspace can access.',
    'platform-interviews': 'Manage interview defaults and the appearance of SpeakUp.',
    'admin-email': 'Configure the connection used for confirmation links and email delivery.',
    'admin-email-compose': 'Write a message to selected active users.',
    'admin-email-history': 'Review delivery attempts and retry failed messages when available.'
  };
  let current;
  const isPlatform = key => key === 'platform-access' || key === 'platform-interviews';
  const known = key => tabs.some(tab => tab.dataset.settingsTab === key);
  function activate(key, mode = 'none') {
    if (!known(key)) key = 'platform-access';
    current = key;
    tabs.forEach(tab => {
      const active = tab.dataset.settingsTab === key;
      tab.setAttribute('aria-selected', String(active));
      tab.tabIndex = active ? 0 : -1;
    });
    if (form) form.hidden = !isPlatform(key);
    if (email) email.hidden = !key.startsWith('admin-email');
    if (review) review.hidden = !isPlatform(key);
    panes.forEach(pane => {
      const show = pane.dataset.settingsPane === key;
      pane.hidden = !show;
      pane.classList.remove('settings-enter');
      if (show) requestAnimationFrame(() => pane.classList.add('settings-enter'));
    });
    if (description) description.textContent = descriptions[key];
    if (mode !== 'none' && location.hash !== '#' + key) {
      const url = new URL(location.href);
      url.hash = key;
      if (mode === 'push') history.pushState(null, '', url);
      else history.replaceState(null, '', url);
    }
  }
  page.querySelector('.platform-tabs__nav').setAttribute('role','tablist');
  for (const tab of tabs) {
    const key = tab.dataset.settingsTab;
    tab.setAttribute('role','tab');
    tab.setAttribute('aria-controls', key);
    tab.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey || event.button !== 0) return;
      event.preventDefault();
      activate(key, 'push');
    });
    tab.addEventListener('keydown', event => {
      const i = tabs.indexOf(tab);
      const dest = event.key === 'ArrowRight' ? (i+1)%tabs.length :
        event.key === 'ArrowLeft' ? (i+tabs.length-1)%tabs.length :
        event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length-1 : -1;
      if (dest < 0) return;
      event.preventDefault();
      activate(tabs[dest].dataset.settingsTab,'push');
      tabs[dest].focus();
    });
  }
  panes.forEach(pane => {
    pane.setAttribute('role','tabpanel');
    pane.setAttribute('aria-labelledby','settings-tab-' + pane.dataset.settingsPane);
  });
  const hash = () => location.hash.slice(1);
  function chooseInitial() {
    if (page.querySelector('[data-email-result]')) return 'admin-email-compose';
    if (known(hash())) return hash();
    if (new URLSearchParams(location.search).has('recipient')) return 'admin-email-compose';
    if (new URLSearchParams(location.search).has('emailPage') || new URLSearchParams(location.search).has('emailOutcome')) return 'admin-email-history';
    return 'platform-access';
  }
  let initial = chooseInitial();
  try {
    const previous = sessionStorage.getItem('speakup.platformSettings.submitTab');
    sessionStorage.removeItem('speakup.platformSettings.submitTab');
    if (initial === 'platform-access' && hash() === 'platform-access' && previous === 'platform-interviews') initial = previous;
  } catch {}
  activate(initial,'replace');
  window.addEventListener('popstate', () => activate(known(hash()) ? hash() : 'platform-access'));
  window.addEventListener('hashchange', () => activate(known(hash()) ? hash() : 'platform-access'));
  // Both sets of platform fields remain in the same form. Hide visually, never
  // disable or detach fields, so the existing SaveSettings scope is unchanged.
  form?.addEventListener('submit', event => {
    if (!event.defaultPrevented) {
      try { sessionStorage.setItem('speakup.platformSettings.submitTab', current); } catch {}
    }
  });
  let invalidBatch = false;
  form?.addEventListener('invalid', event => {
    if (invalidBatch) return;
    invalidBatch = true;
    const key = event.target.closest('[data-settings-pane]')?.dataset.settingsPane;
    if (key && current !== key) activate(key,'replace');
    setTimeout(() => { invalidBatch = false; }, 0);
  }, true);
})();
