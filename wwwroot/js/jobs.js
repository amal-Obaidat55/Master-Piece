(() => {
  const jobs = {
    northstar: { title: 'Product Designer', company: 'Northstar Labs', location: 'New York, NY · Remote friendly', facts: 'Full-time · $95k–$125k · Posted 2 days ago', match: '82%', about: 'We’re looking for a curious Product Designer to make complex workflows feel simple. Partner with product and engineering from exploration to polished, accessible experiences.', duties: ['Lead discovery and translate insights into clear journeys.', 'Create prototypes, wireframes, and high quality designs.', 'Partner with engineers through implementation and QA.'], requirements: ['3+ years designing digital products.', 'A portfolio showing thoughtful problem solving.', 'Strong communication and Figma skills.'] },
    brightside: { title: 'UX Researcher', company: 'Brightside', location: 'Remote · US', facts: 'Full-time · $88k–$112k · Posted 4 days ago', match: '76%', about: 'Help us understand the needs of people navigating important life decisions. You’ll plan research, synthesize findings, and bring customer evidence into product choices.', duties: ['Plan and conduct interviews and usability studies.', 'Turn observations into clear product recommendations.', 'Partner with design and product teams throughout delivery.'], requirements: ['3+ years in UX or product research.', 'Experience with qualitative and quantitative methods.', 'Clear communication and synthesis skills.'] },
    linear: { title: 'Product Designer', company: 'Linear', location: 'Remote · North America', facts: 'Full-time · $110k–$145k · Posted 1 week ago', match: '74%', about: 'Design crisp, intuitive workflows for teams building software. Work across the product lifecycle with a small, focused team.', duties: ['Explore product opportunities with the team.', 'Design and refine end-to-end product experiences.', 'Maintain a high bar for interaction and visual quality.'], requirements: ['4+ years designing software products.', 'Strong interaction and visual design portfolio.', 'Comfort working in a fast-moving remote team.'] }
  };
  const read = key => {
    try {
      return JSON.parse(localStorage.getItem(key) || '[]');
    }
    catch { return []; }
  };
  const write = (key, value) => {
    try {
      localStorage.setItem(key, JSON.stringify(value));
    } catch { }
  };
  const toast = msg => {
    const t = document.querySelector('[data-toast]');
    if (t) {
      t.textContent = msg;
      t.hidden = false;
      clearTimeout(window._toast);
      window._toast = setTimeout(() => t.hidden = true, 2200);
    }
  };
  const sqlJobs = document.body.dataset.sqlJobs === "yes";
  const detailId = new URLSearchParams(location.search).get('job') || 'northstar';
  const job = jobs[detailId] || jobs.northstar;
  const formatDate = date => new Intl.DateTimeFormat(document.documentElement.lang === 'ar' ? 'ar-JO' : 'en-US',
    { month: 'short', day: 'numeric', year: 'numeric' }).format(date);

  document.querySelectorAll('button[data-session-start][data-session-end]').forEach(button => {
    const startsAt = Number(button.dataset.sessionStart);
    const endsAt = Number(button.dataset.sessionEnd);
    function updateJoinButton() {
      const now = Date.now();
      button.disabled = !(startsAt <= now && now < endsAt);
      const nextChange = now < startsAt ? startsAt : endsAt;
      if (nextChange > now) setTimeout(updateJoinButton, Math.min(nextChange - now, 2_147_483_647));
    }
    updateJoinButton();
  });

  if (!sqlJobs && document.querySelector('.detail-layout .detail-main') && location.pathname.endsWith('/JobSeeker/JobDetails')) {
    const main = document.querySelector('.detail-main');
    const history = read('hr_job_history').filter(x => x.id !== detailId);
    history.unshift({ id: detailId, viewed: new Date().toISOString() });
    write('hr_job_history', history.slice(0, 20));
    document.querySelector('.detail-main .h1')?.replaceChildren(document.createTextNode(job.title));
    const h1 = document.querySelector('.page-head h1');
    if (h1) h1.textContent = job.title;
    const company = main.querySelector('.company-line strong');
    if (company) company.textContent = job.company;
    const locationEl = main.querySelector('.company-line .muted');
    if (locationEl) locationEl.textContent = job.location;
    const facts = main.querySelector('.job-facts');
    if (facts) facts.textContent = job.facts;
    const headings = [...main.querySelectorAll('h2')];
    if (headings[0]?.nextElementSibling) headings[0].nextElementSibling.textContent = job.about;
    const renderList = (heading, items) => {
      const localized = window.speakUpLocale?.translate(heading) ?? heading;
      const h = headings.find(x => [heading, localized].includes(x.textContent.trim()));
      const ul = h?.nextElementSibling;
      if (ul?.tagName === 'UL') ul.innerHTML = items.map(x => `<li>${x}</li>`).join('');
    };
    renderList('What you’ll do', job.duties);
    renderList('Requirements', job.requirements);
    const matchText = document.querySelector('.apply-card p');
    if (matchText) matchText.textContent = `Your profile matches ${job.match} of this role.`;
    const save = document.querySelector('[data-job-save]');
    if (save) {
      save.dataset.save = detailId;
      setSavedStyle(save, read('hr_saved_jobs').includes(detailId));
    }
  }
  function setSavedStyle(button, saved) {
    button.classList.toggle('is-saved', saved);
    button.setAttribute('aria-pressed', String(saved));
    button.textContent = button.closest('.apply-card') ? (saved ? '★ Saved' : '☆ Save job') : (saved ? '★' : '☆');
  }

  document.querySelectorAll('[data-job-id]').forEach(card => {
    const b = card.querySelector('[data-job-save]');
    if (b) setSavedStyle(b, read('hr_saved_jobs').includes(card.dataset.jobId));
  });
  const jobCard = (id, action) => {
    const j = jobs[id];
    if (!j) return '';
    return `<article class="job-card">
       <div class="company-logo">${j.company[0]}</div>
       <div class="job-card-main">
       <a href="/JobSeeker/JobDetails?job=${id}">
       <h3>${j.title}</h3>
       </a>
       <p class="muted">${j.company} · ${j.location}</p>
       <span class="badge">${j.match} match</span>
       </div>
       <div class="job-card-side">
       <a class="btn btnOutline" href="/JobSeeker/JobDetails?job=${id}">View job</a>
       ${action === 'save' ? `<button class="iconBtn is-saved" data-job-save="${id}" aria-label="Remove saved job">★</button>` : `<small class="muted">Viewed ${action}</small>`}
       </div>
       </article>`;
  };
  const savedList = !sqlJobs && document.querySelector('[data-saved-list]');
  if (savedList) { const ids = read('hr_saved_jobs'); savedList.innerHTML = ids.length ? ids.map(id => jobCard(id, 'save')).join('') : '<div class="panel empty-state"><span class="empty-state__icon"><svg class="icon"><use href="#i-file" /></svg></span><h2>No saved jobs yet</h2><p>Save a role from Find Jobs to keep it here.</p><a class="btn btnAccent" href="/JobSeeker/FindJobs">Find jobs</a></div>'; }
  const historyList = document.querySelector('[data-job-history]');
  if (historyList) { const entries = read('hr_job_history'); historyList.innerHTML = entries.length ? entries.map(x => jobCard(x.id, formatDate(new Date(x.viewed)))).join('') : '<div class="panel empty-state"><span class="empty-state__icon"><svg class="icon"><use href="#i-clock" /></svg></span><h2>No viewed jobs yet</h2><p>Open a role from Find Jobs and it’ll be saved here.</p><a class="btn btnAccent" href="/JobSeeker/FindJobs">Browse jobs</a></div>'; }

  const applicationHistory = !sqlJobs && document.querySelector('[data-application-history]');
  if (applicationHistory) {
    const applications = read('hr_applications');
    if (applications.length) {
      applicationHistory.innerHTML = applications.map(app => {
        const role = jobs[app.id] || { title: app.title || 'Job application', company: app.company || 'Company' };
        const status = app.status || 'In review';
        const state = status === 'Interview' || /accepted|approved|invited/i.test(status) ? 'accepted' : /reject|declin|not selected/i.test(status) ? 'rejected' : 'review';
        const label = state === 'accepted' ? 'Interview invitation' : state === 'rejected' ? 'Not selected' : 'Under review';
        const next = state === 'accepted' ? 'The employer would like to meet you.' : state === 'rejected' ? 'This application is closed.' : 'Waiting for an update from the employer.';
        const applied = app.applied ? formatDate(new Date(app.applied)) : 'Date not available';
        return `<article class="application-history-card"><div class="company-logo">${role.company[0]}</div><div class="application-history-card__main"><div class="application-history-card__top"><div><h3>${role.title}</h3><p class="muted">${role.company}</p></div><span class="application-state application-state--${state}">${label}</span></div><div class="application-history-card__foot"><span>Applied ${applied}</span><span>${next}</span></div></div><a class="btn btnOutline btn--sm" href="/JobSeeker/JobDetails?job=${encodeURIComponent(app.id || '')}">View role</a></article>`;
      }).join('');
    }
  }

  const applicationTable = !sqlJobs && document.querySelector('.data-table tbody');
  if (applicationTable) read('hr_applications').forEach(app => {
    const j = jobs[app.id]; if (!j || applicationTable.querySelector(`[data-app-id="${app.id}"]`) || [...applicationTable.rows].some(r => r.innerText.includes(j.company))) return;
    const row = document.createElement('tr'); row.dataset.status = app.status; row.dataset.appId = app.id;
    row.innerHTML = `<td><strong>${j.title}</strong><small>${j.company}</small></td><td>${formatDate(new Date(app.applied))}</td><td><span class="badge">${app.status}</span></td><td>Recruiter review</td>`;
    applicationTable.prepend(row);
  });
  document.addEventListener('input', e => {
    if (!e.target.matches('[data-search]')) return;
    const q = e.target.value.toLowerCase(); document.querySelectorAll('[data-search-text]').forEach(x => x.hidden = !x.dataset.searchText.toLowerCase().includes(q));
  });
  document.addEventListener('click', e => {
    const b = e.target.closest('button'); if (!b) return;
    if (b.hasAttribute('data-job-save')) {
      const id = b.dataset.save || detailId; const ids = read('hr_saved_jobs'); const saved = !ids.includes(id);
      write('hr_saved_jobs', saved ? [id, ...ids] : ids.filter(x => x !== id)); setSavedStyle(b, saved); toast(saved ? 'Job saved' : 'Job removed from saved jobs');
      if (savedList) b.closest('.job-card')?.remove(); return;
    }
    if (b.hasAttribute('data-apply')) {
      const applications = read('hr_applications');
      if (!applications.some(x => x.id === detailId)) applications.unshift({ id: detailId, applied: new Date().toISOString(), status: 'In review' });
      write('hr_applications', applications); toast('Application submitted'); setTimeout(() => location.href = '/JobSeeker/MyApplications', 500); return;
    }
    if (b.hasAttribute('data-clear-history')) { write('hr_job_history', []); if (historyList) historyList.innerHTML = '<div class="panel empty-state"><h2>No viewed jobs yet</h2><p>Open a role from Find Jobs and it’ll be saved here.</p><a class="btn btnAccent" href="/JobSeeker/FindJobs">Browse jobs</a></div>'; }
    if (b.hasAttribute('data-dismiss')) b.closest('[data-notification]')?.remove();
    if (b.hasAttribute('data-mark-read')) {
      document.querySelectorAll('[data-notification]').forEach(n => {
        n.dataset.read = 'yes'; n.classList.remove('is-unread');

      });
      toast('All notifications marked as read');
    }
    if (b.closest('[data-tabs]')) {
      const g = b.closest('[data-tabs]');
      g.querySelectorAll('button').forEach(x => x.classList.toggle('is-on', x === b));
      const s = b.dataset.status;
      if (g.classList.contains('application-tabs'))
        document.querySelectorAll('.data-table tbody tr').forEach(x =>
          x.hidden = s !== 'all' && x.dataset.status !== s);
      if (g.classList.contains('session-tabs')) document.querySelectorAll('[data-session]')
        .forEach(x => x.hidden = x.dataset.session !== s);
      if (g.closest('.section-head') && document.querySelector('.notification-list'))
        document.querySelectorAll('[data-notification]')
          .forEach(x => x.hidden = s === 'unread' && x.dataset.read !== 'no');
    }
  });
})();
