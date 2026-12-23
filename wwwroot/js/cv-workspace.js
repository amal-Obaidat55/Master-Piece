/* CV Analyzer: presentation and navigation for the workspace. */
(function () {
  function openEditorialPanel(main, pane, tabId) {
    if (!pane || location.hash !== '#' + pane.id) return;
    const open = () => {
      const tab = main.querySelector(tabId);
      if (tab && tab.getAttribute('aria-selected') !== 'true') tab.click();
      if (!pane.hidden) requestAnimationFrame(() => pane.scrollIntoView({block:'start'}));
    };
    if (document.readyState === 'complete') open();
    else window.addEventListener('load', open, {once:true});
  }
  function applyFixCards(main) {
    const pane = main.querySelector('#pane-fixes');
    openEditorialPanel(main, pane, '#tab-fixes');
    const list = pane?.querySelector('.panel__body > :is(.cv-result-list, .bullets)');
    if (!list || !list.children.length || pane.dataset.fixCards) return;
    const ar = document.documentElement.lang.toLowerCase().startsWith('ar');
    list.classList.add('cv-fix-list');
    list.setAttribute('role','list');
    [...list.children].forEach((item, index) => {
      const number = document.createElement('span');
      number.className = 'cv-fix-number';
      number.setAttribute('aria-hidden','true');
      number.textContent = String(index + 1).padStart(2,'0');
      const content = document.createElement('div');
      content.className = 'cv-fix-content';
      const step = item.querySelector(':scope > p.small.muted');
      content.append(...item.childNodes);
      if (step && step.textContent.trim()) {
        item.dataset.hasFixTip = 'true';
        const label = document.createElement('span');
        label.className = 'cv-fix-tip-label';
        label.textContent = ar ? 'تعديل مقترح' : 'Suggested edit';
        step.prepend(label);
      }
      item.append(number,content);
    });
    const count = document.createElement('span');
    count.className = 'cv-fix-count';
    count.textContent = ar ? 'عدد النقاط: ' + list.children.length : list.children.length + (list.children.length === 1 ? ' item' : ' items');
    pane.querySelector('.panel__head')?.append(count);
    pane.dataset.fixCards = 'true';
  }
  function applyGapGrid(main) {
    const pane = main.querySelector('#pane-gaps');
    const list = pane?.querySelector('.cv-result-list');
    openEditorialPanel(main, pane, '#tab-gaps');
    if (!list || !list.children.length || pane.dataset.gapGrid) return;
    const rows = [...list.children].map(card => {
      const meta = card.querySelector(':scope > p.small.muted');
      const parts = meta?.textContent.trim().split(' · ');
      return { card, meta, parts };
    });
    if (rows.some(({card, parts}) => !card.matches('li') || parts?.length !== 2)) return;
    const ar = document.documentElement.lang.toLowerCase().startsWith('ar');
    const keys = [
      ['all', ar ? 'كل الفجوات' : 'All gaps'],
      ['missing', ar ? 'لا يوجد دليل' : 'No evidence found'],
      ['partial', ar ? 'تطابق جزئي' : 'Partial match'],
      ['listed', ar ? 'مذكور فقط' : 'Mentioned only']
    ];
    const create = (tag, cls, str) => {
      const el = document.createElement(tag);
      el.className = cls;
      if (str !== undefined) el.textContent = str;
      return el;
    };
    const statusKey = new Map([['No evidence found','missing'],['Partial match','partial'],['Mentioned only','listed']]);
    rows.forEach(row => {
      const [priority, status] = row.parts;
      row.key = statusKey.get(status.trim()) || 'other';
      row.card.classList.add('cv-gap-card');
      row.card.dataset.gapPriority = priority.trim().toLowerCase() === 'must-have' ? 'core' : 'other';
      const labels = create('div', 'cv-gap-card__labels');
      const badge = create('span', 'cv-gap-status', status);
      badge.dataset.gapStatus = row.key;
      labels.append(create('span', 'cv-gap-priority', priority), badge);
      row.meta.remove();
      row.card.prepend(labels);
    });
    const title = pane.querySelector('.panel__title');
    const intro = create('p','cv-gap-intro',ar ? 'راجعي المتطلبات التي تحتاج إلى دليل أوضح في السيرة الذاتية.' : 'See which role requirements need stronger evidence in your CV.');
    title?.after(intro);
    const filters = create('div','cv-gap-filters');
    filters.setAttribute('role','group');
    filters.setAttribute('aria-label',ar ? 'تصفية حسب حالة الدليل' : 'Filter gaps by evidence status');
    const heading = [];
    const controls = create('div','cv-gap-pagination');
    const range = create('span','cv-gap-range');
    range.setAttribute('role','status');
    const nav = create('div','cv-gap-pagination__actions');
    const prev = create('button','btn btnOutline btn--sm',ar ? 'السابق' : 'Previous');
    const next = create('button','btn btnOutline btn--sm',ar ? 'التالي' : 'Next');
    prev.type = next.type = 'button';
    const empty = create('p','cv-gap-empty',ar ? 'لا توجد نتائج لهذه الحالة.' : 'No gaps with this status.');
    nav.append(prev,next);
    controls.append(range,nav);
    const size = 6;
    let selected = 'all', page = 0;
    function render() {
      const matched = rows.filter(row => selected === 'all' || row.key === selected);
      const first = page * size;
      const shown = new Set(matched.slice(first, first + size));
      rows.forEach(row => {
        row.card.hidden = !shown.has(row);
        if (row.card.hidden) row.card.querySelectorAll('details[open]').forEach(el => { el.open = false; });
      });
      heading.forEach(([key, button]) => button.setAttribute('aria-pressed', String(key === selected)));
      prev.disabled = page === 0;
      next.disabled = first + size >= matched.length;
      empty.hidden = matched.length !== 0;
      range.textContent = matched.length ? (first + 1) + '–' + Math.min(first + size, matched.length) + (ar ? ' من ' : ' of ') + matched.length : (ar ? '٠ نتائج' : '0 results');
    }
    keys.forEach(([key,label]) => {
      const button = create('button','btn btnOutline btn--sm cv-gap-filter',label);
      button.type = 'button';
      button.addEventListener('click',() => { selected = key; page = 0; render(); });
      heading.push([key,button]);
      filters.append(button);
    });
    prev.addEventListener('click',() => {
      if (!prev.disabled) { page--; render(); if (prev.disabled) next.focus(); }
    });
    next.addEventListener('click',() => {
      if (!next.disabled) { page++; render(); if (next.disabled) prev.focus(); }
      if (pane.getBoundingClientRect().top < 140) pane.scrollIntoView({block:'start'});
    });
    pane.dataset.gapGrid = 'true';
    list.setAttribute('role','list');
    list.id = 'cv-gap-cards';
    list.before(filters);
    list.after(empty,controls);
    render();
  }
  function unifyEditorialScore(main) {
    const pane = main.querySelector('#pane-score');
    const guide = pane?.querySelector(':scope > .cv-score-guide');
    const breakdown = pane?.querySelector('#cv-score-breakdown');
    const match = guide?.querySelector('.cv-score-guide__match');
    const credit = guide?.querySelector('.cv-score-guide__credit');
    const tokens = [...(guide?.querySelectorAll('.cv-score-guide__factor') || [])];
    const meters = [...(breakdown?.querySelectorAll('.meter-list > .meter') || [])];
    const title = breakdown?.querySelector('.panel__title');
    const original = pane?.querySelector('.match__score');
    if (!match || !credit || !title || !original || tokens.length !== meters.length || meters.length !== 3) return;
    const ar = document.documentElement.lang.toLowerCase().startsWith('ar');
    const overall = document.createElement('div');
    overall.className = 'cv-unified-overall';
    const label = match.querySelector('.cv-score-guide__tag');
    if (label) label.textContent = ar ? 'التطابق العام' : 'Overall match';
    title.textContent = ar ? 'درجة التطابق' : 'Match score';
    overall.append(match, credit);
    meters.forEach((meter, i) => {
      const weight = document.createElement('span');
      weight.className = 'cv-unified-weight';
      weight.textContent = (ar ? 'الوزن ' : 'Weight ') + tokens[i].textContent.trim();
      meter.append(weight);
    });
    breakdown.querySelector('.panel__body').prepend(overall);
    breakdown.classList.add('cv-unified-score');
    pane.dataset.cvUnifiedScore = 'true';
    guide.hidden = true;
    // Keep the existing anchor and original score ring for existing links and rechecks.
    breakdown.querySelector('.panel__head').id = 'cv-score-guide';
    guide.removeAttribute('id');
    if (['#cv-score-breakdown','#cv-score-guide'].includes(location.hash)) {
      requestAnimationFrame(() => breakdown.scrollIntoView({block:'start'}));
    }
  }
  function applyEditorial(main) {
    applyGapGrid(main);
    applyFixCards(main);
    const breakdown = main.querySelector('#pane-score > .match__score + .panel');
    const note = breakdown?.querySelector(':scope > .panel__body > p');
    const meters = breakdown?.querySelector('.meter-list:has(> .meter)');
    if (note && meters) {
      const details = document.createElement('details');
      details.className = 'cv-breakdown-help';
      const summary = document.createElement('summary');
      summary.textContent = document.documentElement.lang.toLowerCase().startsWith('ar')
        ? 'كيف تنحسب العلامة؟' : 'How is this scored?';
      details.append(summary, note);
      const head = breakdown.querySelector(':scope > .panel__head');
      if (head) head.append(details);
      else meters.after(details);
      breakdown.id = 'cv-score-breakdown';
      if (location.hash === '#cv-score-breakdown') {
        const scroll = () => requestAnimationFrame(() => breakdown.scrollIntoView({block:'start'}));
        if (document.readyState === 'complete') scroll();
        else window.addEventListener('load', scroll, {once:true});
      }
    }
    const ar = document.documentElement.lang.toLowerCase().startsWith('ar');
    for (const [selector, en, arabic] of [
      ['.page-head:has(.cv-page-action) .h1', 'SpeakUp / CV workspace', 'SpeakUp / مساحة السيرة الذاتية'],
      ['#t-results', 'Analysis report', 'تقرير التحليل']
    ]) {
      const title = main.querySelector(selector);
      if (!title) continue;
      const kicker = document.createElement('span');
      kicker.className = 'cv-editorial-kicker';
      kicker.textContent = ar ? arabic : en;
      title.before(kicker);
    }
    const report = main.querySelector('#results > .results__head');
    const meta = report?.querySelector(':scope > .stack > p.muted');
    const actions = report?.querySelector(':scope > .row');
    if (meta && actions) {
      const context = document.createElement('div');
      context.className = 'cv-report-context';
      const strip = document.createElement('div');
      strip.className = 'cv-report-strip';
      const values = meta.textContent.trim().split(' \u00b7 ').map(value => value.trim());
      if (values.length === 3 && values.every(Boolean)) {
        values.forEach(value => {
          const chip = document.createElement('span');
          chip.className = 'cv-report-chip';
          chip.textContent = value;
          context.append(chip);
        });
        meta.hidden = true;
      } else {
        context.append(meta);
      }
      report.append(strip);
      strip.append(context, actions);
      const start = actions.querySelector('a.btn--primary');
      start?.classList.replace('btn--primary', 'btnAccent');
      report.classList.add('cv-report-header-b');
    }
    const list = main.querySelector('#results-tabs');
    if (!list) return;
    const tabs = Array.from(list.querySelectorAll('[role="tab"]'));
    tabs.forEach((tab, i) => {
      const number = document.createElement('span');
      number.className = 'cv-editorial-tab-index';
      number.setAttribute('aria-hidden', 'true');
      number.textContent = String(i + 1).padStart(2, '0');
      tab.prepend(number);
    });
    const desktop = matchMedia('(min-width:1040px)');
    function orient() { list.setAttribute('aria-orientation', desktop.matches ? 'vertical' : 'horizontal'); }
    orient();
    desktop.addEventListener('change', orient);
    list.addEventListener('keydown', event => {
      const index = tabs.indexOf(event.target);
      if (!desktop.matches || index < 0 || !['ArrowDown', 'ArrowUp'].includes(event.key)) return;
      event.preventDefault();
      const position = (index + tabs.length + (event.key === 'ArrowDown' ? 1 : -1)) % tabs.length;
      tabs[position].click();
      tabs[position].focus();
    });
  }
  function showEvidenceCards(main) {
    const table = main.querySelector('#results .cv-score-explanation table');
    const rows = Array.from(table?.tBodies[0]?.rows || []);
    if (!rows.length || rows.some(row => row.cells.length !== 3)) return;
    const ar = document.documentElement.lang.toLowerCase().startsWith('ar');
    const labels = ar ? {
      title: 'تفاصيل مطابقة المتطلبات',
      intro: 'كل بطاقة توضح المتطلب، والدليل من سيرتك، ونقاطه قبل تطبيق الوزن.',
      evidence: 'الدليل في سيرتك', points: 'نقاط المطابقة', weight: 'الوزن',
      empty: 'لا يوجد مثال محدد في السيرة لهذا المتطلب.'
    } : {
      title: 'Requirement breakdown',
      intro: 'Each card shows what the role asks for, the evidence in your CV, and the points before weighting.',
      evidence: 'Evidence in your CV', points: 'Match points', weight: 'Weight',
      empty: 'There is no specific example for this requirement in your CV.'
    };
    function create(tag, css, text) {
      const el = document.createElement(tag);
      el.className = css;
      if (text !== undefined) el.textContent = text;
      return el;
    }
    const region = create('section', 'cv-evidence-cards');
    region.id = 'cv-evidence-details';
    const title = create('h4', 'cv-evidence-title', labels.title);
    title.id = 'cv-evidence-heading';
    region.setAttribute('aria-labelledby', title.id);
    const list = create('ul', 'cv-evidence-list');
    list.setAttribute('role', 'list');
    const coverage = new Map([
      ['Demonstrated','shown'], ['Partial or transferable','partial'],
      ['Listed without context','listed'], ['Evidence not found','missing']
    ]);
    for (const row of rows) {
      const [requirement, evidence, credit] = row.cells;
      const card = create('li', 'cv-evidence-card');
      const head = create('div', 'cv-evidence-card__head');
      const body = create('div', 'cv-evidence-card__body');
      const footer = create('div', 'cv-evidence-card__footer');
      const requirementName = requirement.querySelector('strong');
      if (requirementName) {
        const name = create('h5','cv-evidence-card__name',requirementName.textContent);
        name.dir = 'auto';
        head.append(name);
        requirementName.remove();
      }
      const priority = requirement.querySelector('.small.muted');
      priority?.classList.add('cv-credit-priority');
      head.append(...requirement.childNodes);
      const status = evidence.querySelector('span');
      if (status) {
        status.classList.add('cv-credit-status');
        status.dataset.coverage = coverage.get(status.textContent.trim()) || 'unknown';
        footer.append(status);
      }
      body.append(create('p','cv-evidence-card__label',labels.evidence));
      if (evidence.textContent.trim()) body.append(...evidence.childNodes);
      else body.append(create('p','small muted',labels.empty));
      const amount = credit.textContent.trim();
      const parts = amount.match(/^(\d+)\s*\/\s*(100)\s*[x×]\s*(\d+)$/u);
      const score = create('div','cv-evidence-card__score');
      if (parts) {
        const value = create('strong','cv-credit-value',parts[1]+' / '+parts[2]);
        value.dir = 'ltr';
        score.append(create('span','cv-evidence-card__points-label',labels.points),value,
          create('span','cv-credit-weight',labels.weight+' ×'+parts[3]));
      } else {
        score.append(create('span','cv-evidence-card__points-label',labels.points),create('strong','cv-credit-value',amount));
      }
      footer.append(score);
      const disclosure = create('details','cv-evidence-disclosure');
      const summary = create('summary','cv-evidence-summary');
      const top = create('span','cv-evidence-summary__top');
      const name = head.querySelector('.cv-evidence-card__name');
      const caption = create('span','cv-evidence-card__name',name?.textContent || '');
      caption.dir='auto';
      top.append(caption,create('span','cv-evidence-summary__toggle',ar ? 'التفاصيل' : 'Details'));
      name?.remove();
      const meta = create('span','cv-evidence-summary__meta');
      if(priority) {
        const category=create('span','cv-credit-priority',priority.textContent);
        priority.remove();
        meta.append(category);
      }
      if(status) meta.append(status);
      const scoreMeta=create('span','cv-evidence-card__score');
      scoreMeta.append(...score.childNodes);
      meta.append(scoreMeta);
      summary.append(top,meta);
      body.append(...head.childNodes);
      disclosure.append(summary,body);
      card.append(disclosure);
      list.append(card);
    }
    const cards = Array.from(list.children);
    const strings = ar ? {
      groups: ['المتطلبات الأساسية','مسؤوليات الوظيفة','المؤهلات المفضّلة','متطلبات أخرى'],
      weight:'الوزن', count:'عدد المتطلبات', review:'تحتاج مراجعة', prev:'السابق', next:'التالي', from:'من',
      intro:'افتح مجموعة واحدة لمراجعة الأدلة والنقاط حسب أولوية المتطلب.'
    } : {
      groups: ['Must-have requirements','Role responsibilities','Preferred qualifications','Other requirements'],
      weight:'Weight', count:'Requirements', review:'Needs review', prev:'Previous', next:'Next', from:'of',
      intro:'Open a group to review the evidence and points for that priority.'
    };
    const ordered = ['3','2','1','other'];
    const groups = new Map(ordered.map(key => [key,[]]));
    for (const card of cards) {
      const weight = card.querySelector('.cv-credit-weight')?.textContent.match(/×\s*([123])$/u)?.[1];
      groups.get(weight || 'other').push(card);
    }
    const stack = create('div','cv-priority-groups');
    ordered.forEach((key,i)=>{
      const groupCards=groups.get(key);
      if(!groupCards.length)return;
      const group=create('details','cv-priority-group');
      group.name='cv-report-priority';
      group.addEventListener('toggle',()=>{
        if(group.open) for(const peer of stack.children) if(peer!==group) peer.open=false;
      });
      const summary=create('summary','cv-priority-group__summary');
      const header=create('span','cv-priority-group__title');
      header.append(create('strong','',strings.groups[i]));
      if(key!=='other') header.append(create('span','cv-priority-group__weight',strings.weight+' ×'+key));
      const stats=create('span','cv-priority-group__stats');
      const reviewCount=groupCards.filter(card=>{
        const state=card.querySelector('[data-coverage]')?.dataset.coverage;
        return state==='partial'||state==='listed'||state==='missing';
      }).length;
      stats.append(create('span','',strings.count+': '+groupCards.length));
      if(reviewCount)stats.append(create('span','',strings.review+': '+reviewCount));
      summary.append(header,stats,create('span','cv-priority-group__icon'));
      const groupList=create('ul','cv-priority-group__list');
      groupList.setAttribute('role','list');
      groupList.append(...groupCards);
      group.append(summary,groupList);
      const count=groupCards.length;
      const pageSize=4;
      if(count>pageSize){
        const pager=create('div','row cv-priority-group__pager');
        const prev=create('button','btn btnOutline btn--sm',strings.prev);
        const next=create('button','btn btnOutline btn--sm',strings.next);
        prev.type=next.type='button';
        const range=create('span','cv-evidence-range');
        range.setAttribute('role','status');
        pager.append(prev,range,next);
        group.append(pager);
        let page=0;
        function render(){
          const first=page*pageSize;
          const last=Math.min(first+pageSize,count);
          groupCards.forEach((card,j)=>{
            card.hidden=j<first||j>=last;
            if(card.hidden)card.querySelector('.cv-evidence-disclosure').open=false;
          });
          prev.disabled=first===0;
          next.disabled=last===count;
          range.textContent=(first+1)+'–'+last+' '+strings.from+' '+count;
        }
        prev.addEventListener('click',()=>{if(page>0){page--;render();if(prev.disabled)next.focus()}});
        next.addEventListener('click',()=>{if(!next.disabled){page++;render();if(next.disabled)prev.focus()}});
        render();
      }
      stack.append(group);
    });
    region.append(title,create('p','cv-evidence-intro',strings.intro),stack);
    (table.closest('.table-wrap') || table).replaceWith(region);
    const panel = region.closest('.cv-score-explanation');
    if (panel) {
      panel.id = 'cv-score-guide';
      const scoreText = panel.querySelector('.panel__body > p:first-child');
      const rawScore = scoreText?.textContent || '';
      const points = rawScore.match(/(\d+)\s+of\s+(\d+)\s+points\b/i);
      const weights = [...rawScore.matchAll(/[×x]\s*(\d+)/gu)];
      if (points && weights.length === 3) {
        const guide = create('div','cv-score-guide');
        const credit = create('div','cv-score-guide__credit');
        credit.append(create('strong','cv-score-guide__total',points[1]+' / '+points[2]),
          create('span','cv-score-guide__caption',ar ? 'النقاط بعد احتساب الأوزان' : 'Weighted points earned'));
        const group = create('div','cv-score-guide__weights');
        const weightLabels = ar ? ['المتطلبات الأساسية','مسؤوليات الوظيفة','المؤهلات المفضلة']
          : ['Must-have requirements','Role responsibilities','Preferred qualifications'];
        const tokens = create('ul','cv-score-guide__tokens');
        weightLabels.forEach((label,i)=>{
          const li=create('li','cv-score-guide__token');
          const weight=create('strong','cv-score-guide__factor','×'+weights[i][1]);
          weight.dir='ltr';
          li.append(weight,create('span','',label));
          tokens.append(li);
        });
        group.append(create('strong','cv-score-guide__label',ar ? 'أهمية كل نوع من المتطلبات' : 'How much each requirement counts'),tokens);
        const match = main.querySelector('#pane-score .ring__label--percentage')?.textContent.trim();
        if (match && /[%٪]/u.test(match)) {
          const score = create('div','cv-score-guide__match');
          const flag = create('span','cv-score-guide__tag',ar ? 'نسبة المطابقة' : 'MATCH SCORE');
          const number = create('strong','cv-score-guide__percent',match);
          number.dir='ltr';
          score.append(flag,number);
          guide.append(score);
        }
        guide.append(credit,group);
        const pane = panel.closest('#pane-score');
        if (pane && guide.querySelector('.cv-score-guide__match')) {
          panel.removeAttribute('id');
          guide.id = 'cv-score-guide';
          pane.prepend(guide);
          pane.dataset.cvScoreBanner = 'true';
          scoreText.remove();
        } else {
          scoreText.replaceWith(guide);
        }
      }
      const edits = panel.querySelector('.panel__body > ol.cv-result-list');
      const heading = edits?.previousElementSibling;
      if (edits && heading?.tagName === 'H4') {
        const note=edits.nextElementSibling;
        const actions=create('section','cv-score-edits');
        heading.id='cv-score-edit-title';
        actions.setAttribute('aria-labelledby',heading.id);
        heading.before(actions);
        edits.setAttribute('role','list');
        [...edits.children].forEach((li,i)=>{
          const n=create('span','cv-score-edit-index',String(i+1).padStart(2,'0'));
          n.setAttribute('aria-hidden','true');
          li.prepend(n);
        });
        actions.append(heading,edits);
        if (note?.matches('p.small.muted')) actions.append(note);
      }
    }
    region.dataset.cvEvidenceMode = 'compact';
    [...stack.children].forEach((group, index) => {
      const summary = group.querySelector('.cv-priority-group__summary');
      const number = create('span','cv-priority-number',String(index + 1).padStart(2,'0'));
      number.setAttribute('aria-hidden','true');
      summary.prepend(number);
      group.querySelectorAll('.cv-evidence-disclosure').forEach(detail => {
        const score = detail.querySelector('summary .cv-evidence-card__score');
        const body = detail.querySelector('.cv-evidence-card__body');
        if (score && body) {
          detail.classList.add('cv-evidence-reference');
          const top = detail.querySelector(':scope > summary .cv-evidence-summary__top');
          if (top) top.prepend(create('span','cv-evidence-reference-eyebrow',ar ? 'تفاصيل المتطلبات' : 'Requirement breakdown'));
          const textPanel = create('div','cv-evidence-copy');
          const excerpt = body.querySelector(':scope > details');
          const value = score.querySelector('.cv-credit-value');
          if (excerpt) excerpt.open = true;
          textPanel.append(...body.childNodes);
          score.classList.add('cv-evidence-score-detail');
          if (value && score.querySelector('.cv-credit-weight')) {
            value.after(create('span','cv-evidence-score-caption',ar ? 'النقاط قبل الترجيح' : 'Points before weighting'));
          }
          body.classList.add('cv-evidence-score-aside');
          body.append(textPanel,score);
        }
      });
    });
    const actions = main.querySelector('.cv-score-edits');
    const actionHeading = actions?.querySelector('#cv-score-edit-title');
    const actionList = actions?.querySelector('ol');
    if (actions && actionHeading && actionList) {
      const fold = create('details','cv-edits-fold');
      const summary = create('summary','cv-edits-fold__summary');
      const number = create('span','cv-edits-fold__count',String(actionList.children.length));
      actionHeading.classList.add('cv-edits-fold__title');
      summary.append(actionHeading,number);
      fold.append(summary,...actions.childNodes);
      actions.append(fold);
    }
    const spot = location.hash === '#cv-evidence-details' ? region : location.hash === '#cv-score-guide' ? main.querySelector('#cv-score-guide') : null;
    if (spot) requestAnimationFrame(() => spot.scrollIntoView({block:'start'}));
  }
  const main = document.querySelector('#main[data-cv-workspace="true"]');
  if (!main?.querySelector('#cv-form')) return;
  applyEditorial(main);
  showEvidenceCards(main);
  unifyEditorialScore(main);
})();
