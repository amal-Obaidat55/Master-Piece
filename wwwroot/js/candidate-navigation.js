/* Candidate pages use a responsive website navigation in place of the dashboard sidebar. */
(function () {
  const body = document.body;
  if (body.dataset.audience !== 'candidate') return;

  const links = [
    ['/JobSeeker/Dashboard', 'Dashboard', 'M3 3h7v7H3zM14 3h7v4h-7zM3 14h7v7H3zM14 11h7v10h-7z'],
    ['/JobSeeker/CvAnalyzer', 'CV analyzer', 'M6 3h8l4 4v14H6zM14 3v5h4M9 12h6m-6 4h6'],
    ['/JobSeeker/InterviewSetup', 'New interview', 'M9 6a3 3 0 0 1 6 0v5a3 3 0 0 1-6 0zM5 11a7 7 0 0 0 14 0m-7 7v4m-3 0h6'],
    ['/JobSeeker/AiTrainingPlan', 'AI Training Plan', 'm13 2-9 12h7l-1 8 10-12h-7z'],
    ['/JobSeeker/FindJobs', 'Find Jobs'],
    ['/JobSeeker/MyApplications', 'My Applications'],
    ['/JobSeeker/InterviewManagement', 'Interview Management'],
    ['/JobSeeker/History', 'History'],
    ['/JobSeeker/SavedJobs', 'Saved Jobs'],
    ['/JobSeeker/JobHistory', 'Job History'],
    ['/Expert/FindExperts', 'Find Experts'],
    ['/Coaching/Sessions', 'My Sessions'],
    ['/JobSeeker/Notifications', 'Notifications'],
    ['/JobSeeker/Subscriptions', 'Plans & subscriptions'],
    ['/JobSeeker/Profile', 'Profile'],
  ];

  const appMain = document.querySelector('.app-main');
  if (!appMain || appMain.querySelector('.candidate-nav')) return;

  const current = location.pathname.replace(/\/$/, '').toLowerCase();
  const nav = document.createElement('header');
  nav.className = 'candidate-nav';
  nav.innerHTML = `
    <a class="brand candidate-nav__brand" href="/Home/Index" aria-label="SpeakUp home">
      <img class="brandMark" src="/images/speakup-mark-v2.webp" alt="" aria-hidden="true" width="32" height="32" /><span class="brandName">SpeakUp</span>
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
    a.href = href;
    a.innerHTML = `${glyph ? `<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="${glyph}" /></svg>` : ''}<span>${label}</span>`;
    if (href.toLowerCase() === current || (current === '/jobseeker/applicationdetails' && href === '/JobSeeker/MyApplications')) {
      a.classList.add('is-active');
      a.setAttribute('aria-current', current === '/jobseeker/applicationdetails' ? 'location' : 'page');
      if (!glyph) more.querySelector('summary').classList.add('is-active');
    }
    (glyph ? primary : menu).appendChild(a);
  });
  appMain.insertBefore(nav, appMain.firstChild);

  // Signing out posts the shared anti-forgery form that _AccountSession renders.
  const logoutForm = document.querySelector('#session-logout');
  if (logoutForm) {
    const logout = document.createElement('button');
    logout.type = 'button';
    logout.className = 'candidate-nav__link candidate-nav__logout';
    logout.innerHTML = '<svg class="icon" viewBox="0 0 24 24" aria-hidden="true"><path d="M10 4H6a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h4M15 8l4 4-4 4M19 12H9" /></svg><span>Log out</span>';
    logout.addEventListener('click', () => logoutForm.requestSubmit());
    menu.appendChild(logout);
  }
  document.addEventListener('click', event => {
    if (more.open && !more.contains(event.target)) more.open = false;
  });
  document.addEventListener('keydown', event => {
    if (event.key !== 'Escape' || !more.open) return;
    more.open = false;
    more.querySelector('summary').focus();
  });
})();
