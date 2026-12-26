(() => {
  const trigger = document.querySelector('[data-job-improve]');
  const form = document.getElementById('job-form');
  const box = document.querySelector('[data-job-ai-result]');
  if (!trigger || !form || !box) return;
  const status = box.querySelector('[data-job-ai-status]');
  const preview = box.querySelector('[data-job-ai-preview]');
  const field = name => form.elements.namedItem(name);
  let version = 0, request, applying = false;
  const actions = () => preview.querySelectorAll('button');
  function invalidate() {
    if (applying) return;
    version++;
    request?.abort();
    actions().forEach(button => { button.disabled = true; });
    if (!box.hidden) status.textContent = 'Your job details changed. Click Improve with AI to update the suggestion.';
  }
  form.addEventListener('input', invalidate);
  form.addEventListener('change', invalidate);
  function add(tag, text, parent = preview) {
    const node = document.createElement(tag); node.textContent = text; parent.append(node); return node;
  }
  function setDraft(description, requirements) {
    applying = true;
    try {
      field('description').value = description;
      field('requirements').value = requirements;
      for (const name of ['description', 'requirements']) field(name).dispatchEvent(new Event('input', { bubbles: true }));
    } finally { applying = false; }
  }
  trigger.addEventListener('click', async () => {
    box.hidden = false;
    preview.replaceChildren();
    if (!field('title').value.trim() || `${field('description').value} ${field('requirements').value}`.trim().length < 40) {
      status.textContent = 'Enter a job title and a few concrete responsibilities or requirements (at least 40 characters). AI improves your facts; start with a few notes.';
      (!field('title').value.trim() ? field('title') : field('description')).focus();
      box.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
      return;
    }
    const current = ++version;
    const controller = request = new AbortController();
    const timer = setTimeout(() => controller.abort(), 255000);
    const started = Date.now();
    const original = { description: field('description').value, requirements: field('requirements').value };
    trigger.disabled = true; trigger.textContent = 'Improving…'; trigger.setAttribute('aria-busy', 'true');
    const waiting = 'Improving the wording and checking it against your job details. Your fields stay unchanged until you apply the suggestion.';
    status.textContent = waiting;
    const progress = setInterval(() => {
      if (current !== version) return;
      const seconds = Math.floor((Date.now() - started) / 1000);
      status.textContent = `${waiting} ${seconds}s elapsed${seconds >= 25 ? ' · Local AI is taking longer than usual.' : ''}`;
    }, 1000);
    box.scrollIntoView({ block: 'start', behavior: 'smooth' });
    try {
      const response = await fetch(trigger.dataset.url, { method: 'POST', body: new FormData(form), credentials: 'same-origin', signal: controller.signal });
      if (response.redirected || response.status === 401) throw new Error('Your session expired. Sign in again before retrying. Your form has not been changed.');
      let data;
      try { data = await response.json(); } catch { throw new Error(response.status === 403 ? 'You do not have permission to manage jobs.' : 'The server could not complete the request. Your draft is unchanged. Please try again.'); }
      if (!response.ok) throw new Error(data.error || 'Could not improve this draft. Please try again.');
      if (current !== version) return;
      const result = data.result;
      if (!result?.description || !Array.isArray(result.required) || !Array.isArray(result.preferred) || !Array.isArray(result.responsibilities)) throw new Error('No usable suggestion was returned. Your draft is unchanged.');
      status.textContent = result.summary || 'Review the suggested draft below.';
      const selected = { description: false, responsibilities: false, requirements: false };
      const requirementText = [
        ...result.required.map(item => `- ${item}`),
        ...(result.preferred.length ? ['Preferred:', ...result.preferred.map(item => `- ${item}`)] : [])
      ].join('\n');
      const responsibilityBlock = result.responsibilities.length
        ? `\n\nResponsibilities:\n${result.responsibilities.map(item => `- ${item}`).join('\n')}` : '';
      const renderText = (parent, label, value) => {
        add('strong', label, parent);
        const content = add('p', value || 'Nothing specified.', parent);
        content.style.whiteSpace = 'pre-wrap'; content.dir = 'auto';
      };
      const applySelected = () => {
        const base = selected.description ? result.description : original.description;
        setDraft((base + (selected.responsibilities ? responsibilityBlock : '')).trim(), selected.requirements ? requirementText : original.requirements);
        status.textContent = 'Selected improvements were added to the form. Review before saving or publishing.';
      };
      const cards = [
        ['description', 'Job Description', original.description, result.description],
        ['responsibilities', 'Responsibilities', original.description, responsibilityBlock ? (original.description + responsibilityBlock).trim() : original.description],
        ['requirements', 'Requirements', original.requirements, requirementText]
      ];
      const available = Object.fromEntries(cards.map(([key, , before, after]) => [key, !!after && before.trim() !== after.trim()]));
      const sectionActions = [];
      for (const [key, title, before, after] of cards) {
        const card = add('section', ''); card.className = 'job-ai-section';
        add('h3', title, card);
        const comparison = add('div', ''); comparison.className = 'job-ai-comparison'; card.append(comparison);
        const oldText = add('div', '', comparison), newText = add('div', '', comparison);
        renderText(oldText, 'Before', before); renderText(newText, 'After', after);
        const action = add('button', `Apply ${title}`, card); action.type = 'button'; action.className = 'btn btnOutline';
        action.disabled = !available[key];
        sectionActions.push(action);
        action.addEventListener('click', () => { if (version !== current) return; selected[key] = true; applySelected(); action.disabled = true; });
      }
      const suggestions = add('section', ''); suggestions.className = 'job-ai-section';
      add('h3', 'Suggestions to review', suggestions);
      if (result.suggestions?.length) {
        const list = add('ul', '', suggestions);
        result.suggestions.forEach(item => add('li', item, list));
      } else add('p', 'No specific conflicts or missing details detected.', suggestions);
      add('p', 'Suggestions are questions for you; they never change the job automatically.', suggestions).className = 'small muted';
      const row = add('div', ''); row.className = 'form-actions';
      const all = add('button', 'Apply all improvements', row); all.type = 'button'; all.className = 'btn btnAccent';
      all.disabled = sectionActions.every(action => action.disabled);
      const undo = add('button', 'Undo AI changes', row); undo.type = 'button'; undo.className = 'btn btnOutline';
      all.addEventListener('click', () => { if (version !== current) return; Object.keys(selected).forEach(key => { selected[key] = available[key]; }); applySelected(); });
      undo.addEventListener('click', () => {
        if (version !== current) return;
        Object.keys(selected).forEach(key => { selected[key] = false; });
        setDraft(original.description, original.requirements);
        cards.forEach(([key], index) => { sectionActions[index].disabled = !available[key]; });
        status.textContent = 'Your original description and requirements have been restored.';
      });
    } catch (error) {
      if (current === version) status.textContent = error.name === 'AbortError' ? 'The request timed out. Your draft is unchanged. Please try again.' : error.message;
    } finally {
      clearInterval(progress);
      clearTimeout(timer); request = undefined;
      trigger.disabled = false; trigger.textContent = 'Improve with AI'; trigger.removeAttribute('aria-busy');
    }
  });
})();
