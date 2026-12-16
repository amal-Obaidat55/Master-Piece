(() => {
  const endpoints = {
    job: '/Employer/ai-job', candidate: '/Employer/ai-candidate',
    interview: '/Employer/ai-interview', message: '/Employer/ai-message', copilot: '/Employer/ai-copilot'
  };
  const values = (form) => Object.fromEntries(new FormData(form).entries());
  const button = (label, action) => { const b = document.createElement('button'); b.type = 'button'; b.className = 'btn btnOutline'; b.textContent = label; b.addEventListener('click', action); return b; };
  const render = (box, data, form) => {
    box.replaceChildren();
    const result = data.result || {};
    if (result.summary) { const p = document.createElement('p'); p.textContent = result.summary; box.append(p); }
    for (const [key, title] of [['strengths','Evidence found'],['gaps','Not listed in supplied materials'],['evidence','Evidence'],['questions','Interview questions'],['recommendations','Suggestions']]) {
      const items = result[key]; if (!Array.isArray(items) || !items.length) continue;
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
    if (data.model) { const p=document.createElement('p'); p.className='small muted'; p.textContent=`Generated locally with ${data.model}. Review all suggestions before using them.`; box.append(p); }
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
    trigger.disabled=true; const old=trigger.textContent; trigger.textContent='Working…'; box.textContent='Generating a draft…';
    try {
      const response=await fetch(endpoint,{method:'POST',headers:{'Content-Type':'application/x-www-form-urlencoded;charset=UTF-8'},body:new URLSearchParams(payload),credentials:'same-origin'});
      const data=await response.json(); if(!response.ok) throw new Error(data.error||'The AI request could not be completed.');
      render(box,data,form);
    } catch(error) { box.textContent=error.message||'The AI request could not be completed.'; }
    finally { trigger.disabled=false; trigger.textContent=old; }
  });
  document.addEventListener('change', (event) => {
    if (!event.target.matches('[data-question-candidate]')) return;
    const option=event.target.selectedOptions[0]; const jobId=option?.dataset.job;
    const job=event.target.form?.querySelector('[data-question-job]'); if(jobId && job) job.value=jobId;
  });
})();
