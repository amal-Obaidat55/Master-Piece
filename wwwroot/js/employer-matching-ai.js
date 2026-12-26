(() => {
  document.querySelectorAll('[data-match-analysis]').forEach(section => {
    const trigger = section.querySelector('[data-analyze-match]');
    const box = section.querySelector('[data-match-result]');
    trigger.addEventListener('click', async () => {
      const controller = new AbortController();
      const timer = setTimeout(() => controller.abort(), 280000);
      trigger.disabled = true;
      trigger.textContent = 'Analyzing…';
      section.setAttribute('aria-busy', 'true');
      box.textContent = 'Reading the supplied CV and profile against this job’s requirements…';
      try {
        const body = new URLSearchParams({ application: section.dataset.application,
          __RequestVerificationToken: document.querySelector('input[name="__RequestVerificationToken"]').value });
        const response = await fetch(section.dataset.url, { method: 'POST', body,
          credentials: 'same-origin', signal: controller.signal });
        if (response.redirected || response.status === 401) throw new Error('Your session expired. Sign in and try again.');
        const data = await response.json().catch(() => null);
        if (!response.ok) throw new Error(data?.error || 'Analysis could not be completed. Please try again.');
        if (!data?.result?.summary) throw new Error('AI returned no usable analysis. Please try again.');
        box.replaceChildren();
        const add = (tag, text, parent, className) => {
          const element = document.createElement(tag);
          if (className) element.className = className;
          element.textContent = text;
          parent.append(element);
          return element;
        };
        const groups = [
          { key: 'strengths', title: 'Relevant evidence', label: ['evidence point', 'evidence points'] },
          { key: 'gaps', title: 'Not documented - verify with the candidate', label: ['item to verify', 'items to verify'] },
          { key: 'evidence', title: 'Supporting excerpts', label: ['supporting excerpt', 'supporting excerpts'] }
        ].map(group => ({ ...group, items: Array.isArray(data.result[group.key]) ? data.result[group.key] : [] }))
          .filter(group => group.items.length);
        const report = add('div', '', box, 'match-review__report');
        const summary = add('div', '', report, 'match-review__summary');
        add('span', 'AI ANALYSIS', summary, 'match-review__tag');
        add('h3', 'At a glance', summary);
        add('p', data.result.summary, summary);
        if (groups.length) {
          const counts = add('ul', '', summary, 'match-review__counts');
          const timeline = add('div', '', report, 'match-review__timeline');
          for (const { key, title, label, items } of groups) {
            add('li', items.length + ' ' + label[items.length === 1 ? 0 : 1], counts);
            const row = add('div', '', timeline, 'match-review__step');
            const heading = add('div', '', row, 'match-review__heading');
            add('h3', title, heading);
            const count = add('span', String(items.length), heading, 'match-review__count');
            count.setAttribute('aria-hidden', 'true');
            let listParent = row;
            if (key === 'evidence') {
              listParent = add('details', '', row, 'match-review__excerpts');
              add('summary', 'Show excerpts', listParent);
            }
            const list = add('ul', '', listParent, 'match-review__items');
            items.forEach(item => add('li', item, list));
          }
        }
        add('p', 'Review against the original CV; this does not change application status or the skills percentage.', box, 'match-review__note small muted');
      } catch (error) {
        box.textContent = error.name === 'AbortError' ? 'Analysis took too long. Please try again.' : error.message;
      } finally {
        clearTimeout(timer);
        trigger.disabled = false;
        trigger.textContent = 'Analyze again with AI';
        section.removeAttribute('aria-busy');
      }
    });
  });
})();


(() => {
  const form = document.querySelector('[data-role-compare]');
  if (!form) return;
  const boxes = Array.from(form.querySelectorAll('input[name="compare"]'));
  const count = form.querySelector('[data-role-selection]');
  const submit = form.querySelector('[data-role-submit]');
  const update = () => {
    let selected = 0;
    boxes.forEach(box => {
      if (box.checked && selected >= 3) box.checked = false;
      if (box.checked) selected++;
    });
    boxes.forEach(box => { box.disabled = !box.checked && selected >= 3; });
    count.textContent = selected + ' selected';
    submit.disabled = selected < 2;
    return selected;
  };
  boxes.forEach(box => box.addEventListener('change', update));
  form.addEventListener('submit', event => { if (update() < 2) event.preventDefault(); });
  window.addEventListener('pageshow', update);
  update();
})();
