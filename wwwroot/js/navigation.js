/* Shared navigation for all app pages. Detail and booking pages stay reachable
   through their parent flows, but are intentionally not sidebar destinations. */
(function () {
  const menus = {
    candidate: [
      ['/JobSeeker/Dashboard', 'Dashboard', 'i-dashboard'], ['/JobSeeker/InterviewSetup', 'New interview', 'i-mic'],
      ['/JobSeeker/CvAnalyzer', 'CV analyzer', 'i-file'], ['/JobSeeker/History', 'History', 'i-clock'],
      ['/JobSeeker/FindJobs', 'Find Jobs', 'i-target'], ['/JobSeeker/SavedJobs', 'Saved Jobs', 'i-file'],
      ['/JobSeeker/JobHistory', 'Job History', 'i-clock'], ['/JobSeeker/MyApplications', 'My Applications', 'i-check-circle'],
      ['/JobSeeker/AiTrainingPlan', 'AI Training Plan', 'i-bolt'], ['/Expert/FindExperts', 'Find Experts', 'i-user'],
      ['/Coaching/Sessions', 'My Sessions', 'i-calendar'], ['/JobSeeker/Notifications', 'Notifications', 'i-bell'],
      ['/JobSeeker/Profile', 'Profile', 'i-user']
    ],
    employer: [
      ['/Employer/Dashboard', 'Dashboard', 'i-dashboard'], ['/Employer/CompanyProfile', 'Company Profile', 'i-user'],
      ['/Employer/ManageJobs', 'Manage Jobs', 'i-file'], ['/Employer/CreateEditJob', 'Create / Edit Job', 'i-plus'],
      ['/Employer/Applicants', 'Applicants', 'i-user'], ['/Employer/AiCandidateMatching', 'AI Candidate Matching', 'i-bolt'],
      ['/Employer/RecruitmentPipeline', 'Recruitment Pipeline', 'i-target'],
      ['/Employer/InterviewManagement', 'Interview Management', 'i-calendar'], ['/Employer/InterviewCalendar', 'Interview Calendar', 'i-calendar'],
      ['/Employer/HiringInsights', 'Hiring Insights', 'i-dashboard'], ['/Employer/Messages', 'Candidate Messages', 'i-bell'],
      ['/Employer/Notifications', 'Notifications', 'i-bell'],
      ['/Employer/Settings', 'Settings', 'i-shield'], ['/Employer/Subscriptions', 'Plans', 'i-bolt']
    ],
    expert: [
      ['/Expert/Dashboard', 'Overview', 'i-dashboard'], ['/Expert/Sessions', 'My sessions', 'i-calendar'],
      ['/Expert/ManageSessions', 'Manage sessions', 'i-plus'],
      ['/Expert/Availability', 'Availability', 'i-clock'], ['/Expert/Account', 'My profile', 'i-user'],
      ['/Expert/Reviews', 'Reviews & earnings', 'i-check-circle'], ['/Expert/Subscriptions', 'Plans', 'i-bolt']
    ]
  };
  const employerIcons = {
    '/Employer/Dashboard': '<rect x="3.5" y="3.5" width="7" height="7" rx="1.5"/><rect x="13.5" y="3.5" width="7" height="7" rx="1.5"/><rect x="3.5" y="13.5" width="7" height="7" rx="1.5"/><rect x="13.5" y="13.5" width="7" height="7" rx="1.5"/>',
    '/Employer/CompanyProfile': '<path d="M4 21h16M6 21V5l9-2v18M15 10h3v11M9 8h3m-3 4h3m-3 4h3"/>',
    '/Employer/ManageJobs': '<rect x="3" y="7" width="18" height="13" rx="2"/><path d="M8 7V5a1 1 0 0 1 1-1h6a1 1 0 0 1 1 1v2M3 12a17 17 0 0 0 18 0m-9 1v2"/>',
    '/Employer/CreateEditJob': '<path d="M11 5H6a2 2 0 0 0-2 2v11a2 2 0 0 0 2 2h11a2 2 0 0 0 2-2v-5m-9 2 1-4 7.5-7.5a1.4 1.4 0 0 1 2 2L13 13z"/>',
    '/Employer/Applicants': '<circle cx="9" cy="8" r="3"/><path d="M3 19v-1a5 5 0 0 1 5-5h2a5 5 0 0 1 5 5v1m1-14a3 3 0 0 1 0 6m1 2a5 5 0 0 1 4 5v1"/>',
    '/Employer/AiCandidateMatching': '<path d="M13 3 5 13h6l-1 8 9-11h-6z"/>',
    '/Employer/RecruitmentPipeline': '<path d="M3 5h7m-7 7h13M3 19h18"/><circle cx="12" cy="5" r="2"/><circle cx="18" cy="12" r="2"/>',
    '/Employer/InterviewManagement': '<path d="M9 5H6a2 2 0 0 0-2 2v12a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7a2 2 0 0 0-2-2h-3m-6 9 2 2 4-5"/><rect x="9" y="3" width="6" height="4" rx="1"/>',
    '/Employer/InterviewCalendar': '<rect x="3.5" y="5" width="17" height="15.5" rx="2.5"/><path d="M3.5 10h17M8 3v4M16 3v4m-7 8h.01m3 0h.01m3 0h.01"/>',
    '/Employer/HiringInsights': '<path d="M4 4v16h16M8 16v-4m4 4V8m4 8V5m4 11v-7"/>',
    '/Employer/Messages': '<path d="M20 11a7 7 0 0 1-7 7H8l-4 3v-5a7 7 0 0 1 4-12h5a7 7 0 0 1 7 7ZM8 10h8m-8 3h5"/>',
    '/Employer/Notifications': '<path d="M6 16v-5a6 6 0 1 1 12 0v5l1.5 2h-15zM10 21a2 2 0 0 0 4 0"/>',
    '/Employer/Settings': '<path d="M4 6h6m4 0h6M4 12h2m4 0h10m-16 6h10m4 0h2"/><circle cx="12" cy="6" r="2"/><circle cx="8" cy="12" r="2"/><circle cx="16" cy="18" r="2"/>',
    '/Employer/Subscriptions': '<rect x="3" y="5" width="18" height="14" rx="2"/><path d="M3 10h18m-13 5h4"/>'
  };
  const audience = document.body.dataset.shell === 'admin' ? 'admin' : ['candidate', 'employer', 'expert'].includes(document.body.dataset.audience) ? document.body.dataset.audience : 'candidate';
  const nav = document.querySelector('.sidebar .side-nav');
  if (!nav) return;
  const page = location.pathname.replace(/\/$/, '').toLowerCase();
  if (audience !== 'admin') nav.setAttribute('aria-label', audience === 'employer' ? 'Employer navigation' : audience === 'expert' ? 'Expert navigation' : 'Main navigation');
  if (audience !== 'admin' && !(audience === 'expert' && nav.dataset.expertNavigation === 'true')) nav.innerHTML = menus[audience].map(([href, label, icon]) => {
    const active = page === href.toLowerCase() || (audience === 'expert' && page === '/expert/sessiondetails' && href === '/Expert/Sessions');
    return `<a class="side-link${active ? ' is-active' : ''}" href="${href}" title="${label}"${active ? ' aria-current="page"' : ''}><svg class="icon" viewBox="0 0 24 24" aria-hidden="true">${audience === 'employer' ? employerIcons[href] : `<use href="#${icon}" />`}</svg><span class="side-label">${label}</span></a>`;
  }).join('');
  if (audience === 'expert') {
    const cta = document.querySelector('.side-cta');
    if (cta) { cta.href = '/Expert/ManageSessions'; cta.setAttribute('aria-label', 'Add a session'); cta.innerHTML = '<svg class="icon" aria-hidden="true"><use href="#i-plus" /></svg><span class="side-label">Add a session</span>'; }
    const profileLink = document.querySelector('.topbar .user-menu a[href$="/JobSeeker/Profile"]');
    if (profileLink) profileLink.href = '/Expert/Account';
  }

  const sidebar = document.querySelector('.sidebar');
  if (['employer', 'expert', 'admin'].includes(audience) && sidebar) {
    const app = sidebar.closest('.app');
    const top = sidebar.querySelector('.sidebar__top');
    const desktop = window.matchMedia('(min-width: 769px)');
    if (app && top && !top.querySelector('.sidebar-dock-toggle')) {
      const key = `speakup.${audience}.sidebar`;
      let expanded = false;
      try { expanded = localStorage.getItem(key) === 'expanded'; } catch {}
      const toggle = document.createElement('button');
      toggle.type = 'button';
      toggle.className = 'sidebar-dock-toggle';
      toggle.setAttribute('aria-controls', 'sidebar-navigation');
      toggle.innerHTML = '<svg viewBox="0 0 24 24" width="16" height="16" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="m8 7 5 5-5 5m6-10 5 5-5 5"/></svg>';
      top.appendChild(toggle);
      nav.id = 'sidebar-navigation';
      const arabic = () => document.documentElement.lang.toLowerCase().startsWith('ar');
      const links = Array.from(nav.querySelectorAll('a.side-link'));
      const groups = {
        employer: [[0, 'Workspace', 'مساحة العمل'], [4, 'Hiring', 'التوظيف'], [10, 'Updates', 'التحديثات']],
        expert: [[0, 'Workspace', 'مساحة العمل'], [4, 'Profile & reviews', 'الملف والتقييمات']],
        admin: [[0, 'Workspace', 'مساحة العمل'], [2, 'Interviews', 'المقابلات'], [7, 'Content & settings', 'المحتوى والإعدادات']]
      };
      groups[audience].forEach(([index, en, ar]) => {
        if (!links[index]) return;
        const label = document.createElement('div');
        label.className = 'sidebar-dock-group';
        label.setAttribute('aria-hidden', 'true');
        label.textContent = arabic() ? ar : en;
        nav.insertBefore(label, links[index]);
      });
      const dockLinks = [...links, ...sidebar.querySelectorAll('.side-foot a')];
      dockLinks.forEach(link => {
        if (!link.querySelector('.side-label')) {
          const nodes = Array.from(link.childNodes).filter(node => node.nodeType === 3 && node.textContent.trim());
          if (nodes.length) {
            const label = document.createElement('span');
            label.className = 'side-label';
            label.textContent = nodes.map(node => node.textContent.trim()).join(' ');
            nodes[0].replaceWith(label);
            nodes.slice(1).forEach(node => node.remove());
          }
        }
      });
      const tip = document.createElement('span');
      tip.className = 'sidebar-dock-tip';
      tip.setAttribute('aria-hidden', 'true');
      tip.hidden = true;
      app.appendChild(tip);
      const hideTip = () => { tip.hidden = true; };
      const showTip = link => {
        const label = link.querySelector('.side-label')?.textContent.trim() || link.getAttribute('aria-label');
        if (!desktop.matches || expanded || !label) return;
        const bounds = link.getBoundingClientRect();
        const rtl = getComputedStyle(document.documentElement).direction === 'rtl';
        tip.textContent = label;
        tip.style.top = `${Math.round(bounds.top + bounds.height / 2)}px`;
        tip.style.left = rtl ? '' : `${Math.round(bounds.right + 16)}px`;
        tip.style.right = rtl ? `${Math.round(window.innerWidth - bounds.left + 16)}px` : '';
        tip.hidden = false;
      };
      dockLinks.forEach(link => {
        if (link.title) link.removeAttribute('title');
        link.addEventListener('pointerenter', () => showTip(link));
        link.addEventListener('pointerleave', hideTip);
        link.addEventListener('focus', () => showTip(link));
        link.addEventListener('blur', hideTip);
      });
      nav.addEventListener('scroll', hideTip, { passive: true });
      const sync = () => {
        const isExpanded = !desktop.matches || expanded;
        app.dataset.sidebarDock = isExpanded ? 'expanded' : 'compact';
        toggle.setAttribute('aria-expanded', String(isExpanded));
        toggle.setAttribute('aria-label', arabic()
          ? (isExpanded ? 'طي القائمة الجانبية' : 'توسيع القائمة الجانبية')
          : (isExpanded ? 'Collapse sidebar' : 'Expand sidebar'));
        toggle.title = toggle.getAttribute('aria-label');
        hideTip();
        nav.dispatchEvent(new Event('sidebar-dock-change'));
      };
      toggle.addEventListener('click', () => {
        if (!desktop.matches) return;
        expanded = !expanded;
        try { localStorage.setItem(key, expanded ? 'expanded' : 'compact'); } catch {}
        sync();
      });
      desktop.addEventListener('change', sync);
      window.addEventListener('resize', hideTip, { passive: true });
      sidebar.addEventListener('keydown', event => { if (event.key === 'Escape') hideTip(); });
      sync();
      requestAnimationFrame(() => requestAnimationFrame(() => {
        app.classList.add('sidebar-dock-ready');
        const current = nav.querySelector('[aria-current="page"]') || nav.querySelector('.is-active');
        if (desktop.matches && current) {
          const viewport = nav.getBoundingClientRect();
          const item = current.getBoundingClientRect();
          if (item.bottom > viewport.bottom) nav.scrollTop += item.bottom - viewport.bottom + 4;
        }
      }));
    }
  }
  if (sidebar && !sidebar.querySelector('.sidebar-scroll-track')) {
    const track = document.createElement('div');
    track.className = 'sidebar-scroll-track';
    track.setAttribute('role', 'scrollbar');
    track.setAttribute('aria-label', 'Scroll sidebar navigation');
    track.setAttribute('aria-controls', 'sidebar-navigation');
    track.setAttribute('aria-orientation', 'vertical');
    track.tabIndex = 0;
    track.innerHTML = '<span class="sidebar-scroll-thumb"><svg class="icon" aria-hidden="true"><use href="#i-mic" /></svg></span>';
    nav.id = 'sidebar-navigation';
    sidebar.appendChild(track);
    const thumb = track.firstElementChild;
    const update = () => {
      const max = nav.scrollHeight - nav.clientHeight;
      const h = 30;
      const top = max > 0 ? (nav.scrollTop / max) * (track.clientHeight - h) : 0;
      thumb.style.height = `${h}px`; thumb.style.top = `${top}px`;
      track.hidden = max <= 0;
      track.setAttribute('aria-valuemin', '0'); track.setAttribute('aria-valuemax', `${Math.max(0, max)}`);
      track.setAttribute('aria-valuenow', `${Math.round(nav.scrollTop)}`);
    };
    nav.addEventListener('scroll', update, { passive: true });
    nav.addEventListener('sidebar-dock-change', () => requestAnimationFrame(update));
    if (typeof ResizeObserver !== 'undefined') new ResizeObserver(update).observe(nav);
    window.addEventListener('resize', update);
    requestAnimationFrame(update);
    let startY = 0, startScroll = 0;
    track.addEventListener('pointerdown', e => {
      if (e.button !== 0) return;
      track.setPointerCapture(e.pointerId); startY = e.clientY; startScroll = nav.scrollTop;
      if (e.target === track) {
        const max = nav.scrollHeight - nav.clientHeight;
        nav.scrollTop = max * Math.max(0, Math.min(1, (e.clientY - track.getBoundingClientRect().top) / track.clientHeight));
        startY = e.clientY; startScroll = nav.scrollTop;
      }
      e.preventDefault();
    });
    track.addEventListener('pointermove', e => {
      if (!track.hasPointerCapture(e.pointerId)) return;
      const travel = track.clientHeight - thumb.offsetHeight;
      nav.scrollTop = startScroll + (e.clientY - startY) / Math.max(1, travel) * (nav.scrollHeight - nav.clientHeight);
    });
    track.addEventListener('keydown', e => {
      const step = e.key === 'PageDown' || e.key === 'PageUp' ? nav.clientHeight : 60;
      if (['ArrowDown', 'ArrowUp', 'PageDown', 'PageUp', 'Home', 'End'].includes(e.key)) {
        e.preventDefault(); nav.scrollTop = e.key === 'Home' ? 0 : e.key === 'End' ? nav.scrollHeight : nav.scrollTop + (e.key === 'ArrowUp' || e.key === 'PageUp' ? -step : step);
      }
    });
  }
})();
