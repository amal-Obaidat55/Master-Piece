/* Candidate dashboard presentation. Uses existing server data and links. */
(function () {
  'use strict';
  const dashboard = document.querySelector('#main.candidate-dashboard');
  if (!dashboard || dashboard.dataset.dashboardLayout) return;
  const dash = dashboard.querySelector(':scope > .dash');
  const comparison = dashboard.querySelector(':scope > #practice-comparison');
  const trend = dash?.querySelector('.dash__trend');
  if (!trend || !comparison) return;
  const arabic = dashboard.dataset.uiLanguage === 'ar';
  const make = (tag, name, content) => {
    const node = document.createElement(tag);
    node.className = name;
    if (content) node.textContent = content;
    return node;
  };
  const add = (target, ...nodes) => nodes.filter(Boolean).forEach(node => target.append(node));
  const label = (number, en, ar) => make('h2', 'studio-grid__eyebrow', number + ' / ' + (arabic ? ar : en));
  const shell = make('div', 'studio-grid');
  const main = make('div', 'studio-grid__main');
  const analysis = make('div', 'studio-grid__pair');
  const review = make('div', 'studio-grid__pair studio-grid__review');
  const rail = make('div', 'studio-grid__rail');
  const journey = dashboard.querySelector(':scope > .journey-card');
  const today = dashboard.querySelector(':scope > .today-card');
  const next = comparison.querySelector(':scope > .comparison__next');
  const compareTitle = comparison.querySelector(':scope > .comparison__title');
  if (compareTitle) {
    const titleText = Array.from(compareTitle.childNodes).find(node => node.nodeType === 3 && node.textContent.trim());
    if (titleText) titleText.textContent = arabic ? '\u0645\u0642\u0627\u0631\u0646\u0629 \u0627\u0644\u0645\u0642\u0627\u0628\u0644\u0627\u062a' : 'Interview comparison';
  }
  const skills = dash.querySelector('.dash__skills');
  const recent = dash.querySelector('.dash__recent');
  const upcoming = dash.querySelector('[aria-labelledby="t-up"]');
  const cv = dash.querySelector('[aria-labelledby="t-cv"]');
  add(analysis, skills, journey);
  add(review, comparison, recent);
  add(main, label('01', 'Progress', '\u0627\u0644\u062a\u0642\u062f\u0645'), trend, analysis,
    label('03', 'Interview review', '\u0645\u0631\u0627\u062c\u0639\u0629 \u0627\u0644\u0645\u0642\u0627\u0628\u0644\u0627\u062a'), review);
  const dayCards = make('div', 'studio-grid__day-cards');
  add(dayCards, today, next, upcoming, cv);
  add(rail, label('02', 'Your day', '\u0645\u0647\u0627\u0645 \u0627\u0644\u064a\u0648\u0645'), dayCards);
  const todayTitle = today?.querySelector('.panel__title');
  if (todayTitle && !arabic) todayTitle.textContent = "Today's actions";
  const practiceTitle = next?.querySelector('.panel__title');
  const tip = next?.querySelector('.comparison__tips > li');
  if (practiceTitle) {
    practiceTitle.before(make('span', 'studio-grid__next-kicker',
      arabic ? '\u0627\u0644\u062a\u062f\u0631\u064a\u0628 \u0627\u0644\u0642\u0627\u062f\u0645' : 'Next practice'));
    const sentence = tip?.textContent.trim().match(/^([^.!?\u061f]+[.!?\u061f])\s+(\S[\s\S]*)$/);
    if (sentence && !tip.children.length && sentence[1].length <= 64) {
      practiceTitle.textContent = sentence[1].replace(/[.!?\u061f]$/, '');
      practiceTitle.setAttribute('dir', 'auto');
      tip.textContent = sentence[2];
    }
  }
  add(shell, main, rail);
  dashboard.append(shell);
  if (!dash.querySelector('.panel')) dash.remove();
  const headers = [
    [trend, '#i-bolt'], [skills, '#i-target'], [journey, '#i-check-circle'], [recent, '#i-mic'],
    [today, '#i-dashboard'], [upcoming, '#i-calendar'], [cv, '#i-file']
  ];
  headers.forEach(([card, glyph]) => {
    const title = card?.querySelector('.panel__head .panel__title');
    if (!title || !document.getElementById(glyph.slice(1))) return;
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    const use = document.createElementNS('http://www.w3.org/2000/svg', 'use');
    svg.setAttribute('class', 'icon');
    svg.setAttribute('aria-hidden', 'true');
    use.setAttribute('href', glyph);
    svg.append(use);
    const badge = make('span', 'studio-grid__glyph');
    badge.setAttribute('aria-hidden', 'true');
    badge.append(svg);
    title.prepend(badge);
  });
  const title = dashboard.querySelector(':scope > .page-head .page-head__title');
  const h1 = title?.querySelector('h1');
  const welcome = title?.querySelector('.lead');
  if (h1 && welcome) {
    const heading = arabic ? '\u0644\u0648\u062d\u0629 \u0627\u0644\u062a\u062f\u0631\u064a\u0628' : 'Your practice dashboard';
    const subtitle = arabic
      ? '\u0634\u0648\u0641 \u062a\u0642\u062f\u0645\u0643 \u0648\u0627\u0644\u0645\u0647\u0627\u0645 \u0627\u0644\u0642\u0627\u062f\u0645\u0629 \u0648\u0645\u0646 \u0648\u064a\u0646 \u062a\u0643\u0645\u0644.'
      : 'See what changed, what needs attention, and where to pick up.';
    h1.textContent = heading;
    welcome.textContent = subtitle;
  }
  function disclosure(parent, text, nodes) {
    const children = Array.from(nodes).filter(Boolean);
    if (!parent || !children.length) return;
    const details = make('details', 'studio-grid__details');
    details.append(make('summary', 'studio-grid__detail-label', text), ...children);
    parent.append(details);
  }
  if (skills) {
    const paragraphs = Array.from(skills.querySelectorAll('.meter__description')).map(p => {
      const name = p.closest('.meter')?.querySelector('.meter__top > :first-child')?.textContent?.trim();
      if (!name) return p;
      p.prepend(make('strong', 'studio-grid__skill-legend', name + ': '));
      return p;
    });
    disclosure(skills.querySelector('.panel__body'),
      arabic ? '\u0639\u0646 \u0627\u0644\u0645\u0647\u0627\u0631\u0627\u062a' : 'About these skills', paragraphs);
  }
  if (journey) {
    const choice = journey.querySelector('.preparation-choices');
    const nextStep = journey.querySelector('.journey-card__next');
    disclosure(journey.querySelector('.panel__body'),
      arabic ? '\u062a\u0641\u0627\u0635\u064a\u0644 \u0627\u0644\u062e\u0637\u0648\u0629 \u0627\u0644\u062c\u0627\u064a\u0629' : 'Next step details', [nextStep, choice]);
    journey.querySelectorAll('.journey-card__step').forEach((step, index) => {
      step.dataset.studioStep = String(index + 1).padStart(2, '0');
    });
  }
  recent?.querySelectorAll('.list__item.item').forEach(row => {
    const caption = row.querySelector('.item__title')?.textContent?.trim();
    const badge = row.querySelector('.item__badge');
    if (caption && badge) {
      badge.textContent = caption.split(/\s+/).slice(0, 2).map(word => Array.from(word)[0]).join('').toUpperCase();
      badge.setAttribute('aria-hidden', 'true');
    }
    const ring = row.querySelector('.item__end .ring');
    const value = ring?.querySelector('.ring__label')?.textContent?.trim();
    if (value) {
      const score = make('span', 'pill studio-grid__score', (arabic ? '\u0627\u0644\u0646\u062a\u064a\u062c\u0629 ' : 'Score ') + value);
      ring.replaceWith(score);
    }
  });
  const compare = comparison.querySelector('.comparison__summary');
  compare?.querySelectorAll('.comparison__report').forEach(report => {
    const original = report.textContent.trim();
    report.setAttribute('aria-label', report.closest('.comparison__interview')?.textContent.trim()
      + ' - ' + (arabic ? '\u0627\u0641\u062a\u062d \u0627\u0644\u062a\u0642\u0631\u064a\u0631' : 'Open report'));
    if (original) report.title = original;
    report.textContent = arabic ? '\u0627\u0641\u062a\u062d \u0627\u0644\u062a\u0642\u0631\u064a\u0631' : 'Open report';
  });
  today?.querySelectorAll('.today-card__copy').forEach(copy => {
    const lead = copy.querySelector('strong');
    const subject = copy.querySelector('.small');
    if (!lead || !subject?.textContent.trim()) return;
    // The task title is more useful than repeating the same "Complete a training task" above each row.
    if (lead.textContent.trim() !== 'Complete a training task') return;
    const action = make('span', 'studio-grid__sr', lead.textContent.trim() + ': ');
    lead.setAttribute('dir', subject.getAttribute('dir') || 'auto');
    lead.setAttribute('translate', 'no');
    lead.textContent = subject.textContent.trim();
    subject.remove();
    copy.prepend(action);
  });
  compare?.querySelectorAll('.comparison__interview').forEach(card => {
    const date = card.querySelector('time');
    const report = card.querySelector('.comparison__report');
    if (!date || !report) return;
    const meta = make('div', 'studio-grid__report-meta');
    meta.append(date, report);
    card.append(meta);
  });
  const planLink = next?.querySelector('.comparison__plan');
  if (planLink && !arabic) planLink.textContent = 'Open training plan';
  const cvLink = cv?.querySelector('.panel__body .stack a.link');
  const cvTitle = cv?.querySelector('.panel__body .stack strong');
  if (cvLink && cvTitle) {
    const filename = cvTitle.textContent.trim();
    const analysisLabel = arabic ? '\u062a\u062d\u0644\u064a\u0644 \u0627\u0644\u0633\u064a\u0631\u0629' : 'CV analysis';
    cvLink.title = filename;
    cvLink.setAttribute('aria-label', analysisLabel + ' - ' + filename);
    cvLink.textContent = analysisLabel;
    cvLink.classList.add('studio-grid__cv-link');
    cvTitle.replaceWith(cvLink);
  }
  const overall = compare?.querySelector('.studio-compare-overall');
  const method = compare?.querySelector('.studio-compare-method');
  // Keep the full score row accessible under the existing disclosure; its values still appear in the date cards.
  if (overall && method && compare.querySelectorAll('.studio-compare-score').length === 2) {
    const details = make('div', 'studio-grid__overall');
    Array.from(overall.cells).forEach(cell => {
      const copy = make('span', '', cell.textContent.trim());
      if (!copy.textContent || copy.textContent === '-') return;
      details.append(copy);
    });
    if (details.childNodes.length) {
      method.append(details);
      overall.hidden = true;
    }
  }
  compare?.querySelectorAll('.comparison__table tbody tr').forEach(row => {
    if (row.hidden || row.cells.length !== 4) return;
    const last = row.cells[3];
    const change = last.querySelector('.pill');
    if (change && !change.querySelector('span')) row.classList.add('studio-grid__unchanged');
  });
  dashboard.dataset.dashboardLayout = 'studio';
  const chart = trend.querySelector('[data-chart]');
  if (chart && typeof drawChart === 'function') {
    chart.dataset.height = '176';
    requestAnimationFrame(() => drawChart(chart));
  }
})();
