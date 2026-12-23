(() => {
  const dialog = document.createElement('dialog');
  dialog.className = 'page-loading';
  dialog.setAttribute('aria-labelledby', 'page-loading-label');
  dialog.innerHTML = `<div class="page-loading__glass">
    <div class="page-loading__art" aria-hidden="true"><span></span><span></span><span></span><span></span></div>
    <p class="page-loading__label" id="page-loading-label" role="status"></p>
  </div>`;
  const label = dialog.querySelector('p');
  label.textContent = document.documentElement.lang === 'ar' ? 'جاري التحميل…' : 'Loading…';
  dialog.setAttribute('translate', 'no');
  dialog.addEventListener('cancel', event => event.preventDefault());
  document.body.append(dialog);

  const pending = new Set();
  let timer;
  let endNavigation;
  function begin() {
    const task = Symbol();
    pending.add(task);
    if (pending.size === 1) {
      timer = setTimeout(() => {
        if (pending.size > 0 && !dialog.open) dialog.showModal();
      }, 180);
    }
    return () => {
      if (!pending.delete(task) || pending.size > 0) return;
      clearTimeout(timer);
      if (dialog.open) dialog.close();
    };
  }
  function navigate() {
    endNavigation ??= begin();
  }
  function reset() {
    pending.clear();
    clearTimeout(timer);
    endNavigation = undefined;
    if (dialog.open) dialog.close();
  }
  window.speakUpLoading = { begin, navigate };
  window.addEventListener('pageshow', event => { if (event.persisted) reset(); });
  window.addEventListener('pagehide', reset);

  function currentWindow(target) {
    return !target || target.toLowerCase() === '_self';
  }

  // The window listener runs after handlers that intercept submissions or links.
  window.addEventListener('submit', event => {
    const form = event.target;
    if (event.defaultPrevented || !(form instanceof HTMLFormElement) || form.hasAttribute('data-no-loading')) return;
    const method = event.submitter?.getAttribute('formmethod') ?? form.method;
    const target = event.submitter?.getAttribute('formtarget') ?? form.target;
    const url = new URL(event.submitter?.getAttribute('formaction') ?? form.action, document.baseURI);
    if (method !== 'dialog' && currentWindow(target) && url.origin === location.origin) navigate();
  });

  window.addEventListener('click', event => {
    if (event.defaultPrevented || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
    const link = event.target.closest('a[href]');
    if (!link || link.download || link.hasAttribute('download') || !currentWindow(link.target)) return;
    const url = new URL(link.href);
    if (url.origin !== location.origin || (url.pathname === location.pathname && url.search === location.search && url.hash)) return;
    if (url.pathname === '/' || /^\/(?:Home|Account|Language|Admin|JobSeeker|Expert|Employer|Coaching)\/\w+\/?$/i.test(url.pathname)
        && !/\/(?:Export\w+|Download\w+|Resume|ApplicationResume|OptimizedCv|PracticeRecording|InterviewRecording)\/?$/i.test(url.pathname)) navigate();
  });
})();
