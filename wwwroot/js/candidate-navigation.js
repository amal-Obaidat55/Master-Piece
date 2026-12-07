/* Candidate pages use a responsive website navigation in place of the dashboard sidebar. */
(function () {
  const body = document.body;
  if (body.dataset.audience !== 'candidate') return;

  const links = [
    ['dashboard.html', 'Dashboard', 'M3 3h7v7H3zM14 3h7v4h-7zM3 14h7v7H3zM14 11h7v10h-7z'],
    ['cv-analyzer.html', 'CV analyzer', 'M6 3h8l4 4v14H6zM14 3v5h4M9 12h6m-6 4h6'],
    ['interview-setup.html', 'New interview', 'M9 6a3 3 0 0 1 6 0v5a3 3 0 0 1-6 0zM5 11a7 7 0 0 0 14 0m-7 7v4m-3 0h6'],
    ['ai-training-plan.html', 'AI Training Plan', 'm13 2-9 12h7l-1 8 10-12h-7z'],
    ['find-jobs.html', 'Find Jobs'],
    ['my-applications.html', 'My Applications'],
    ['interview-management.html', 'Interview Management'],
    ['history.html', 'History'],
    ['saved-jobs.html', 'Saved Jobs'],
    ['job-history.html', 'Job History'],
    ['../Expert/find-experts.html', 'Find Experts'],
    ['my-sessions.html', 'My Sessions'],
    ['notifications.html', 'Notifications'],
    ['profile.html', 'Profile'],
  ];

  const appMain = document.querySelector('.app-main');
  if (!appMain || appMain.querySelector('.candidate-nav')) return;

  const inExpertArea = /\/Expert\//i.test(location.pathname);
  const current = location.pathname.split('/').pop() || 'dashboard.html';
  const nav = document.createElement('header');
  nav.className = 'candidate-nav';
  nav.innerHTML = `
    <a class="brand candidate-nav__brand" href="${inExpertArea ? '../Job seeker/index.html' : 'index.html'}" aria-label="SpeakUp home">
      <svg class="brandMark" viewBox="0 0 32 32" aria-hidden="true"><rect width="32" height="32" rx="9" fill="#FFD93D" /><path d="m9 16.5 4.5 4.5L23 11" fill="none" stroke="#0D1128" stroke-width="3.2" stroke-linecap="round" stroke-linejoin="round" /></svg><span class="brandName">SpeakUp</span>
    </a>
    <nav class="candidate-nav__links" aria-label="Job seeker navigation"></nav>
    <details class="candidate-nav__more">
      <summary class="candidate-nav__link" aria-label="More pages" title="More pages">
        <svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M4 6h16M4 12h16M4 18h16" /></svg>
      </summary>
      <nav class="candidate-nav__menu" aria-label="More pages"></nav>
    </details>`;

  const primary = nav.querySelector('.candidate-nav__links');
  const more = nav.querySelector('details');
  const menu = more.querySelector('nav');

  links.forEach(([href, label, glyph]) => {
    const a = document.createElement('a');
    a.className = 'candidate-nav__link';
    a.setAttribute('aria-label', label);
    a.title = label;
    a.href = inExpertArea
      ? (href.startsWith('../Expert/') ? href.slice('../Expert/'.length) : `../Job seeker/${href}`)
      : href;
    a.innerHTML = `${glyph ? `<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="${glyph}" /></svg>` : ''}<span>${label}</span>`;
    if (href.split('/').pop() === current || (current === 'application-details.html' && href === 'my-applications.html')) {
      a.classList.add('is-active');
      a.setAttribute('aria-current', current === 'application-details.html' ? 'location' : 'page');
      if (!glyph) more.querySelector('summary').classList.add('is-active');
    }
    (glyph ? primary : menu).appendChild(a);
  });
  appMain.insertBefore(nav, appMain.firstChild);
  document.addEventListener('click', event => {
    if (more.open && !more.contains(event.target)) more.open = false;
  });
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || !more.open) return;
    more.open = false;
    more.querySelector('summary').focus();
  });
})();
