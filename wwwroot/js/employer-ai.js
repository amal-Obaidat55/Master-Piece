(() => {
  let confirmation = document.querySelector('[data-candidate-message-confirmation]');
  // A running local build can still return the old banner until its views are rebuilt.
  // Convert only the exact delivery success; leave validation and other notices alone.
  if (document.getElementById('employer-message-form') || document.querySelector('.candidate-messages-workspace')) {
    const legacy = document.querySelector('#main > .toast[role="status"]');
    if (legacy?.textContent.trim() === "Message delivered to the candidate's SpeakUp notifications.") {
      if (confirmation) {
        legacy.remove();
      } else {
        const message = legacy.textContent.trim();
        legacy.removeAttribute('role');
        legacy.removeAttribute('style');
        legacy.className = 'candidate-message-confirmation';
        legacy.dataset.candidateMessageConfirmation = '';
        const icon = document.createElement('span');
        icon.className = 'candidate-message-confirmation__icon';
        icon.setAttribute('aria-hidden', 'true');
        icon.textContent = '✓';
        const content = document.createElement('span');
        content.setAttribute('role', 'status');
        content.textContent = message;
        const close = document.createElement('button');
        close.type = 'button';
        close.setAttribute('aria-label', 'Dismiss confirmation');
        close.dataset.dismissMessageConfirmation = '';
        close.textContent = '×';
        legacy.replaceChildren(icon, content, close);
        confirmation = legacy;
      }
    }
  }
  if (confirmation) {
    const close = confirmation.querySelector('[data-dismiss-message-confirmation]');
    let timer;
    const cancel = () => clearTimeout(timer);
    const dismiss = () => { cancel(); confirmation.remove(); };
    const schedule = () => {
      cancel();
      if (!confirmation.matches(':hover') && !confirmation.contains(document.activeElement)) {
        timer = setTimeout(dismiss, 5000);
      }
    };
    close.hidden = false;
    close.addEventListener('click', dismiss);
    confirmation.addEventListener('mouseenter', cancel);
    confirmation.addEventListener('mouseleave', schedule);
    confirmation.addEventListener('focusin', cancel);
    confirmation.addEventListener('focusout', schedule);
    schedule();
  }
  const endpoints = {
    job: '/Employer/AiJob', candidate: '/Employer/AiCandidate',
    interview: '/Employer/AiInterview', message: '/Employer/AiMessage', copilot: '/Employer/AiCopilot'
  };
  const values = (form) => Object.fromEntries(new FormData(form).entries());
  const button = (label, action) => { const b = document.createElement('button'); b.type = 'button'; b.className = 'btn btnOutline'; b.textContent = label; b.addEventListener('click', action); return b; };
  const make = (tag, className, text) => {
    const el = document.createElement(tag);
    if (className) el.className = className;
    if (text != null) el.textContent = text;
    return el;
  };
  const appendCopilotMetrics = (box, metrics) => {
    const fields = [
      ['totalApplicants', 'Applicants', ''],
      ['interviews', 'In interviews', ''],
      ['offers', 'Offer extended', ''],
      ['conversionRate', 'Hire conversion', '%']
    ];
    if (!metrics || !fields.every(([key]) => Number.isFinite(metrics[key]))) return;
    const list = make('dl', 'copilot-metrics');
    list.setAttribute('aria-label', 'Hiring metrics for this analysis');
    for (const [key, label, suffix] of fields) {
      const tile = make('div', 'copilot-metric');
      tile.append(make('dt', '', label), make('dd', '', metrics[key] + suffix));
      list.append(tile);
    }
    box.append(list);
  };
  const suggestionTopic = (text) => {
    if (/\b(?:sample size|data limitation)\b/i.test(text)) return ['Data note', 'data', 'M12 11v5m0-8h.01m9 4a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z'];
    if (/\boffers?\b/i.test(text)) return ['Offer', 'offer', 'M4 6h16v12H4zM4 7l8 6 8-6'];
    if (/\bscreening\b/i.test(text)) return ['Screening', 'screening', 'M4 4v16h16M8 16v-5m4 5V7m4 9v-3'];
    if (/\binterviews?\b/i.test(text)) return ['Interview', 'interview', 'M7 3v4m10-4v4M4 9h16M4 5h16v15H4z'];
    return ['Suggestion', 'general', 'M12 3l2.4 6.6L21 12l-6.6 2.4L12 21l-2.4-6.6L3 12l6.6-2.4z'];
  };
  const renderCopilotSuggestions = (items) => {
    const section = make('section', 'copilot-suggestions');
    const header = make('div', 'copilot-suggestions__head');
    header.append(make('h3', '', 'Suggestions'), make('span', 'copilot-suggestion-count', items.length + (items.length === 1 ? ' suggestion' : ' suggestions')));
    const list = make('ul', 'copilot-suggestion-list');
    for (const item of items) {
      const text = String(item);
      const [label, tone, pathData] = suggestionTopic(text);
      const row = make('li', 'copilot-suggestion copilot-tone--' + tone);
      const mark = make('span', 'copilot-suggestion__icon');
      mark.setAttribute('aria-hidden', 'true');
      const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
      svg.setAttribute('viewBox', '0 0 24 24');
      svg.setAttribute('focusable', 'false');
      const path = document.createElementNS('http://www.w3.org/2000/svg', 'path');
      path.setAttribute('d', pathData);
      svg.append(path);
      mark.append(svg);
      row.append(mark, make('p', 'copilot-suggestion__copy', text), make('span', 'copilot-suggestion__label', label));
      list.append(row);
    }
    section.append(header, list);
    return section;
  };
  const render = (box, data, form, kind) => {
    box.replaceChildren();
    const result = data.result || {};
    const isCopilot = kind === 'copilot' && !!box.closest('.insights-compact-ai');
    box.classList.toggle('copilot-result-ready', isCopilot);
    if (isCopilot) box.append(make('h3', 'copilot-overview-title', 'Results at a glance'));
    if (result.summary) { const p = document.createElement('p'); p.textContent = result.summary; box.append(p); }
    if (isCopilot) appendCopilotMetrics(box, data.metrics);
    for (const [key, title] of [['strengths','Evidence found'],['gaps','Not listed in supplied materials'],['evidence','Evidence'],['questions','Interview questions'],['recommendations','Suggestions']]) {
      const items = result[key]; if (!Array.isArray(items) || !items.length) continue;
      if (isCopilot && key === 'recommendations') { box.append(renderCopilotSuggestions(items)); continue; }
      const section = document.createElement('section'); const h = document.createElement('h3'); h.textContent = title; section.append(h);
      const list = document.createElement(key === 'questions' ? 'ol' : 'ul');
      for (const item of items) { const li=document.createElement('li'); li.textContent=item; list.append(li); }
      section.append(list); box.append(section);
    }
    if (result.revisedDescription) box.append(button('Use suggested description', () => { const f=form?.querySelector('[name="description"]'); if(f) f.value=result.revisedDescription; }));
    if (Array.isArray(result.requirements) && result.requirements.length) box.append(button('Use suggested requirements', () => { const f=form?.querySelector('[name="requirements"]'); if(f) f.value=result.requirements.join('\n'); }));
    if (result.subject || result.message) {
      if (form?.querySelector('[name="subject"]')) form.querySelector('[name="subject"]').value=result.subject || '';
      if (form?.querySelector('[name="body"]')) form.querySelector('[name="body"]').value=result.message || '';
      const p=document.createElement('p'); p.textContent='Draft inserted into the editable message fields. Review it before sending.'; box.append(p);
    }
    if (data.model && kind !== 'message' && !isCopilot) { const p=document.createElement('p'); p.className='small muted'; p.textContent=`Generated locally with ${data.model}. Review all suggestions before using them.`; box.append(p); }
  };
  document.addEventListener('click', async (event) => {
    const trigger=event.target.closest('[data-ai-action]'); if(!trigger) return;
    const kind=trigger.dataset.aiAction; const endpoint=endpoints[kind]; if(!endpoint) return;
    const form=trigger.dataset.form ? document.getElementById(trigger.dataset.form) : trigger.closest('[data-ai-form]') || trigger.closest('form');
    const box=trigger.closest('[data-ai-form]')?.querySelector('[data-ai-result]') || trigger.closest('.panel')?.querySelector('[data-ai-result]') || document.querySelector('[data-ai-result]');
    const payload=form instanceof HTMLFormElement?values(form):{};
    if(kind==='candidate') payload.application=trigger.closest('[data-ai-form]')?.dataset.application;
    if(kind==='message') payload.application=form?.elements.application?.value;
    { const token=document.querySelector('input[name="__RequestVerificationToken"]')?.value; if(token) payload.__RequestVerificationToken=token; }
    if(!box) return;
    trigger.disabled=true; box.classList.remove('copilot-result-ready'); const old=trigger.textContent; trigger.textContent='Working…'; box.textContent='Generating a draft…';
    const slow=setTimeout(()=>{ box.textContent='The AI is starting up. The first request can take a minute or two.'; },8000);
    try {
      const response=await fetch(endpoint,{method:'POST',headers:{'Content-Type':'application/x-www-form-urlencoded;charset=UTF-8'},body:new URLSearchParams(payload),credentials:'same-origin'});
      const data=await response.json(); if(!response.ok) throw new Error(data.error||'The AI request could not be completed.');
      clearTimeout(slow); render(box,data,form,kind);
    } catch(error) { box.textContent=error.message||'The AI request could not be completed.'; }
    finally { clearTimeout(slow); trigger.disabled=false; trigger.textContent=old; }
  });
  document.addEventListener('change', (event) => {
    if (!event.target.matches('[data-question-candidate]')) return;
    const option=event.target.selectedOptions[0]; const jobId=option?.dataset.job;
    const job=event.target.form?.querySelector('[data-question-job]'); if(jobId && job) job.value=jobId;
  });
})();
