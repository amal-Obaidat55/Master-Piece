(() => {
  function citations(parent, numbers, sources, add) {
    [...new Set(numbers || [])].filter(n => Number.isInteger(n) && n > 0 && n <= sources.length).forEach(n => {
      const source = sources[n - 1];
      if (!URL.canParse(source.url) || new URL(source.url).protocol !== 'https:') return;
      const link = add('a', `[${n}] ↗`, parent);
      link.className = 'company-interview__citation'; link.href = source.url; link.title = source.title;
      link.target = '_blank'; link.rel = 'noopener noreferrer';
    });
  }
  function questionItem(question, list, research, t, add) {
    const item = add('li', '', list); item.className = 'company-interview__question';
    const numbers = [...new Set(question.sourceNumbers || [])].filter(n => Number.isInteger(n) && n > 0 && n <= research.sources.length);
    const kind = question.evidence === 'recurring' && numbers.length > 1 ? 'recurring'
      : ['reported', 'recurring'].includes(question.evidence) && numbers.length ? 'reported' : 'predicted';
    const label = kind === 'recurring' ? t(`Reported in ${numbers.length} sources`, `مذكور في ${numbers.length} مصادر`)
      : kind === 'reported' ? t('Reported question', 'سؤال مذكور في تجربة منشورة') : t('Suggested practice', 'مقترح للتدريب');
    const badge = add('span', label, item); badge.className = 'company-interview__badge'; badge.dataset.evidence = kind;
    add('strong', question.question, item).dir = 'auto'; add('p', question.rationale, item).dir = 'auto';
    if (kind !== 'predicted') citations(item, numbers, research.sources, add);
  }
  function searchLink(link, list, add) {
    if (!URL.canParse(link.url) || new URL(link.url).protocol !== 'https:') return;
    const anchor = add('a', link.title + ' ↗', add('li', '', list));
    anchor.href = link.url; anchor.target = '_blank'; anchor.rel = 'noopener noreferrer';
  }
  function renderCvBrief(template, result, data, t, add) {
    const brief = template.content.cloneNode(true);
    const setText = (key, value) => {
      const node = brief.querySelector(`[data-company-${key}]`);
      if (value?.trim()) {
        node.textContent = value;
        node.hidden = false;
      }
    };
    const fill = (key, items, render) => {
      const section = brief.querySelector(`[data-company-${key}]`);
      const list = section.querySelector('[data-company-list]');
      items.forEach(item => render(item, list));
      section.hidden = list.children.length === 0;
    };

    setText('name', data.research.companyName);
    setText('overview', data.research.overview);
    setText('limitations', data.research.limitations);
    const seenKeywords = new Set();
    const keywords = data.keywords.filter(({ keyword }) => {
      const key = keyword.toLowerCase();
      if (seenKeywords.has(key)) return false;
      seenKeywords.add(key);
      return true;
    });
    fill('keywords', keywords, ({ keyword, found }, list) => {
      const chip = add('li', '', list);
      chip.className = 'cv-company__keyword';
      add('span', keyword, chip).dir = 'auto';
      if (data.cvChecked) {
        chip.dataset.match = found ? 'found' : 'missing';
        add('small', found ? t('Found', 'موجودة') : t('Not found', 'لم تظهر'), chip);
      }
    });
    if (keywords.length && data.cvChecked) {
      const found = keywords.filter(item => item.found).length;
      setText('match-count', t(`${found} of ${keywords.length} keywords found in your CV`,
        `ظهر ${found} من أصل ${keywords.length} كلمات في سيرتك`));
    }
    brief.querySelector('[data-company-cv-hint]').hidden = data.cvChecked || !keywords.length;
    fill('tips', data.research.preparationTips, (tip, list) => { add('li', tip, list).dir = 'auto'; });
    fill('topics', data.research.topics || [], (topic, list) => {
      const item = add('li', '', list); item.dir = 'auto';
      add('strong', topic.title, item); add('p', topic.focus, item);
      citations(item, topic.sourceNumbers, data.research.sources, add);
    });
    fill('questions', data.research.questions, (question, list) => {
      questionItem(question, list, data.research, t, add);
    });
    brief.querySelector('[data-company-questions-empty]').hidden = data.research.questions.length > 0;
    brief.querySelector('[data-company-questions]').hidden = false;
    fill('search-links', data.research.searchLinks || [], (link, list) => searchLink(link, list, add));
    fill('sources', data.research.sources, (source, list) => {
      if (!URL.canParse(source.url) || new URL(source.url).protocol !== 'https:') return;
      const link = add('a', source.title, add('li', '', list));
      link.href = source.url;
      link.dir = 'auto';
      link.target = '_blank';
      link.rel = 'noopener noreferrer';
      add('span', ' ↗', link).setAttribute('aria-hidden', 'true');
    });
    const actions = brief.querySelector('[data-company-actions]');
    result.append(brief);
    return actions;
  }

  document.querySelectorAll('[data-employer-research]').forEach(panel => {
    const form = panel.closest('form');
    const button = panel.querySelector('[data-research-button]');
    const status = panel.querySelector('[data-research-status]');
    const result = panel.querySelector('[data-research-result]');
    const cvTemplate = panel.dataset.purpose === 'cv' ? document.getElementById('cv-company-template') : null;
    const ar = panel.lang === 'ar';
    const t = (en, arabic) => ar ? arabic : en;
    let requestVersion = 0;
    const invalidate = () => {
      requestVersion++; result.hidden = true; status.textContent = '';
      if (cvTemplate) delete status.dataset.state;
      panel.querySelectorAll('[aria-invalid="true"]').forEach(input => input.removeAttribute('aria-invalid'));
    };
    ['companyName', 'companyWebsite', 'jobPostingUrl', 'jobTitle', 'cvId', 'savedCv'].forEach(name =>
      form.querySelectorAll(`[name="${name}"]`).forEach(input => input.addEventListener('input', invalidate)));
    button.addEventListener('click', async () => {
      const version = ++requestVersion;
      button.disabled = true;
      result.hidden = true;
      status.textContent = t('Researching the company, public interview experiences and preparation topics…', 'جارٍ البحث عن الشركة وتجارب المقابلات المنشورة ومواضيع التحضير…');
      if (cvTemplate) status.dataset.state = 'loading';
      try {
        const body = new FormData();
        body.set('purpose', panel.dataset.purpose || 'interview');
        for (const name of ['companyName', 'companyWebsite', 'jobPostingUrl', 'jobTitle', 'language'])
          body.set(name, form.querySelector(`[name="${name}"]`)?.value ?? '');
        body.set('__RequestVerificationToken', form.querySelector('[name="__RequestVerificationToken"]').value);
        const cv = form.querySelector('[name="cvId"]')?.value || form.querySelector('[name="savedCv"]:checked')?.value;
        if (cv) body.set('cvId', cv);
        const response = await fetch(panel.dataset.url, { method: 'POST', body });
        const data = await response.json();
        if (version !== requestVersion) return;
        if (!response.ok) {
          const input = Array.from(panel.querySelectorAll('input')).find(input => input.name.toLowerCase() === data.field?.toLowerCase());
          if (input) { input.setAttribute('aria-invalid', 'true'); input.focus(); }
          throw new Error(data.message || t('Research failed.', 'تعذر إكمال البحث.'));
        }
        const research = data.research;
        result.replaceChildren();
        const add = (tag, text, parent = result) => {
          const node = document.createElement(tag); node.textContent = text; parent.append(node); return node;
        };
        let actions = result;
        if (cvTemplate) actions = renderCvBrief(cvTemplate, result, data, t, add);
        else {
          add('h4', research.companyName);
          add('p', research.overview).style.whiteSpace = 'pre-line';
          add('h4', t('Role keywords', 'الكلمات المرتبطة بالدور'));
          const keywords = add('ul', ''); keywords.className = 'bullets';
          for (const item of data.keywords) add('li', item.keyword + (data.cvChecked
            ? item.found ? t(' · Found in your CV', ' · موجودة في سيرتك') : t(' · Not found in your CV', ' · لم تظهر في سيرتك') : ''), keywords);
          if (!data.cvChecked) add('p', t('Choose a saved CV to compare these keywords. Uploaded CVs are compared after analysis.', 'اختر سيرة محفوظة لمقارنة الكلمات. الملفات المرفوعة تُقارن بعد التحليل.'));
          add('h4', t('Application & interview preparation', 'التحضير للتقديم والمقابلة'));
          const tips = add('ul', ''); tips.className = 'bullets';
          research.preparationTips.forEach(tip => add('li', tip, tips));
          if (research.topics?.length) {
            add('h4', t('Interview topics to prepare', 'مواضيع للتحضير للمقابلة'));
            const topics = add('ul', ''); topics.className = 'company-interview__topics';
            research.topics.forEach(topic => {
              const li = add('li', '', topics); add('strong', topic.title, li); add('p', topic.focus, li);
              citations(li, topic.sourceNumbers, research.sources, add);
            });
          }
          add('h4', t('Interview questions & candidate experiences', 'أسئلة المقابلات وتجارب المتقدمين'));
          add('p', t('Reported questions link to published sources. Suggested practice questions are not confirmed company questions.',
            'الأسئلة الموثقة مرتبطة بمصادر منشورة. أسئلة التدريب المقترحة ليست أسئلة مؤكدة من الشركة.')).className = 'company-interview__hint';
          const questions = add('ol', ''); questions.className = 'cv-company__questions';
          research.questions.forEach(q => questionItem(q, questions, research, t, add));
          if (research.searchLinks?.length) {
            add('h4', t('Explore more interview experiences', 'ابحث عن تجارب مقابلات إضافية'));
            const links = add('ul', ''); links.className = 'company-interview__search';
            research.searchLinks.forEach(link => searchLink(link, links, add));
          }
          add('h4', t('Sources', 'المصادر'));
          const sources = add('ol', '');
          research.sources.forEach(source => {
            const url = new URL(source.url);
            if (url.protocol !== 'https:') return;
            const li = add('li', '', sources); const link = add('a', source.title, li);
            link.href = url.href; link.target = '_blank'; link.rel = 'noopener noreferrer'; link.className = 'link';
          });
          if (research.limitations) add('p', research.limitations).className = 'small muted';
        }
        let message = t('Research ready. Review the sources before applying.', 'البحث جاهز. راجع المصادر قبل التقديم.');
        const description = form.querySelector('[name="jobDescription"]');
        if (research.postingAccessible && research.jobDescription) {
          if (!description.value.trim()) {
            description.value = research.jobDescription.slice(0, Math.min(8000, description.maxLength));
            description.dispatchEvent(new Event('input', { bubbles: true }));
            message += t(' Job description imported.', ' تم استيراد نص الإعلان.');
          } else {
            const importButton = add('button', t('Replace description with this posting', 'استبدل الوصف بنص الإعلان'), actions);
            actions.hidden = false;
            importButton.type = 'button'; importButton.className = 'btn btnOutline';
            importButton.onclick = () => {
              description.value = research.jobDescription.slice(0, Math.min(8000, description.maxLength));
              description.dispatchEvent(new Event('input', { bubbles: true })); importButton.remove();
              if (cvTemplate) {
                actions.hidden = true;
                status.textContent = t('Job description imported.', 'تم استيراد نص الإعلان.');
              }
            };
          }
        } else if (body.get('jobPostingUrl')) message += t(' This post could not be read; paste its text to continue.', ' تعذر قراءة البوست؛ الصق نصه للمتابعة.');
        status.textContent = message;
        if (cvTemplate) status.dataset.state = 'ready';
        result.hidden = false;
      } catch (error) {
        if (version === requestVersion) {
          status.textContent = error.message || t('Could not research. Try again.', 'تعذر البحث. حاول مجددًا.');
          if (cvTemplate) status.dataset.state = 'error';
        }
      } finally { button.disabled = false; }
    });
  });
})();
