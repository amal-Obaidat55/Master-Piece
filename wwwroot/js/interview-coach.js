(() => {
  const coach = document.querySelector('[data-coach]');
  if (!coach) return;

  const dialog = coach.closest('dialog');
  const launcher = document.querySelector('[data-coach-open]');
  const close = coach.querySelector('[data-coach-close]');
  const expand = coach.querySelector('[data-coach-expand]');
  const form = coach.querySelector('form');
  const input = form.elements.question;
  const send = form.querySelector('[type="submit"]');
  const log = coach.querySelector('[data-coach-log]');
  const status = coach.querySelector('[data-coach-status]');
  const history = [];
  const asked = [];
  let mock = null;
  let messages = [];
  const storageKey = 'interview-coach-chat:' + coach.dataset.coachUser;
  let language = coach.dataset.defaultLanguage;
  const copy = {
    en: {
      title: 'Interview Coach', intro: 'Ask about CVs, interviews, training, job searches, or preparing for an expert session.',
      question: 'Question for the coach', placeholder: 'Ask about an interview or paste part of your CV…',
      practice: 'Practice an interview question', mock: 'Start a short mock interview', reset: 'New chat', example: 'Give me an example', shorter: 'Make it shorter', askMe: 'Ask me a question', stop: 'End the interview', star: 'Explain the STAR method', video: 'Suggest a training video',
      send: 'Send', close: 'Close chat', expand: 'Expand chat', restore: 'Restore chat size',
      pending: 'Thinking…', error: 'Could not send the question. Try again.',
      unavailable: 'The coach couldn’t finish this reply. You can retry your question here.', retry: 'Retry question', refresh: 'Refresh this page to renew your session, then try again.', guide: 'Read the guide', search: 'Search for more videos on YouTube',
      signIn: 'Sign in to your job seeker account to use the coach.'
    },
    ar: {
      title: 'مدرّب المقابلات', intro: 'اسأل عن السيرة، المقابلات، التدريب، البحث عن عمل، أو التحضير لجلسة مع خبير.',
      question: 'سؤال للمدرّب', placeholder: 'اسأل عن مقابلة أو الصق جزء من سيرتك…',
      practice: 'درّبني على سؤال مقابلة', mock: 'ابدأ مقابلة قصيرة', reset: 'محادثة جديدة', example: 'أعطني مثالًا', shorter: 'اختصرها', askMe: 'اسألني سؤالًا', stop: 'أنهِ المقابلة', star: 'اشرح طريقة STAR', video: 'اقترح فيديو للتدريب',
      send: 'إرسال', close: 'إغلاق المحادثة', expand: 'تكبير المحادثة', restore: 'إعادة المحادثة إلى حجمها',
      pending: 'جارٍ التفكير…', error: 'تعذّر إرسال السؤال. حاول مرة أخرى.',
      unavailable: 'تعذّر على المدرّب إكمال الرد. يمكنك إعادة المحاولة من هنا.', retry: 'إعادة المحاولة', refresh: 'حدّث الصفحة لتجديد الجلسة، ثم حاول مرة أخرى.', guide: 'اقرأ الدليل', search: 'ابحث عن فيديوهات إضافية على يوتيوب',
      signIn: 'سجّل الدخول بحساب الباحث عن عمل حتى تستخدم المساعد.'
    }
  };
  const direction = language => language === 'ar' ? 'rtl' : 'ltr';

  const dock = launcher?.closest('.coach-dock');
  const portraits = document.querySelectorAll('.coach-robot');
  const reducedMotion = matchMedia('(prefers-reduced-motion: reduce)');
  const idleFaces = ['happy', 'listening', 'excited', 'happy', 'thinking', 'confident'];
  let arrived = Date.now();
  if (dock) {
    const key = 'interview-coach-arrival:' + dock.dataset.coachUser;
    try {
      const saved = Number(sessionStorage.getItem(key));
      if (dock.dataset.freshLogin !== 'true' && saved > 0 && saved <= arrived) arrived = saved;
      else sessionStorage.setItem(key, String(arrived));
    } catch { /* Keep timing within the current page when storage is unavailable. */ }
  }
  let replyUntil = 0;
  let poseTimer;
  function updatePose() {
    clearTimeout(poseTimer);
    if (document.hidden) return;
    const now = Date.now();
    const elapsed = Math.max(0, now - arrived);
    dock?.classList.toggle('is-seated', elapsed >= 60000);
    const idle = reducedMotion.matches ? 'happy' : idleFaces[Math.floor(elapsed / 6500) % idleFaces.length];
    const face = send.disabled ? 'thinking' : now < replyUntil ? 'talking' : document.activeElement === input ? 'listening' : idle;
    portraits.forEach(portrait => { portrait.dataset.face = face; });
    const changes = [];
    if (!reducedMotion.matches) changes.push(6500 - elapsed % 6500);
    if (elapsed < 60000 && dock) changes.push(60000 - elapsed);
    if (now < replyUntil) changes.push(replyUntil - now);
    if (changes.length) poseTimer = setTimeout(updatePose, Math.min(...changes));
  }
  reducedMotion.addEventListener('change', updatePose);
  document.addEventListener('visibilitychange', updatePose);
  input.addEventListener('focus', updatePose);
  input.addEventListener('focusout', () => queueMicrotask(updatePose));
  window.addEventListener('pageshow', updatePose);
  window.addEventListener('pagehide', () => clearTimeout(poseTimer));
  updatePose();
  if (dock) {
    const greeting = dock.querySelector('[data-coach-welcome]');
    const key = 'interview-coach-welcome:' + dock.dataset.coachUser;
    let dismissed = false;
    function dismissGreeting() {
      dismissed = true;
      dock.classList.remove('is-walking', 'is-waving');
      greeting.hidden = true;
    }
    launcher.addEventListener('click', dismissGreeting);
    dock.querySelector('[data-coach-dismiss]').addEventListener('click', () => {
      dismissGreeting();
      launcher.focus();
    });
    async function introduce() {
      if (document.hidden) return;
      document.removeEventListener('visibilitychange', introduce);
      try {
        if (dock.dataset.freshLogin !== 'true' && sessionStorage.getItem(key)) return;
        sessionStorage.setItem(key, '1');
      } catch { /* The coach also works when browser storage is unavailable. */ }
      if (reducedMotion.matches) {
        greeting.hidden = false;
        return;
      }
      const artwork = new Image();
      artwork.src = launcher.querySelector('image').getAttribute('href');
      try { await artwork.decode(); } catch { greeting.hidden = dismissed; return; }
      if (dismissed) return;
      dock.classList.add('is-walking');
      Promise.allSettled(launcher.getAnimations().map(animation => animation.finished)).then(() => {
        if (!dock.classList.contains('is-walking')) return;
        dock.classList.remove('is-walking');
        dock.classList.add('is-waving');
        dock.addEventListener('animationend', function finishWave(event) {
          if (event.animationName !== 'coach-wave') return;
          dock.classList.remove('is-waving');
          dock.removeEventListener('animationend', finishWave);
        });
        greeting.hidden = false;
      });
    }
    if (document.hidden) document.addEventListener('visibilitychange', introduce);
    else introduce();
    window.addEventListener('pagehide', dismissGreeting);
  }

  function updateExpandLabel() {
    if (!expand) return;
    const label = dialog.classList.contains('coach-window--expanded') ? copy[language].restore : copy[language].expand;
    expand.setAttribute('aria-label', label);
    expand.title = label;
  }

  function updateLanguage() {
    coach.lang = language;
    coach.dir = direction(language);
    coach.querySelectorAll('[data-coach-copy]').forEach(element => {
      element.textContent = copy[language][element.dataset.coachCopy];
    });
    input.placeholder = copy[language].placeholder;
    if (close) {
      close.setAttribute('aria-label', copy[language].close);
      close.title = copy[language].close;
    }
    updateExpandLabel();
  }

  if (typeof dialog?.showModal === 'function' && launcher && close) {
    launcher.setAttribute('aria-haspopup', 'dialog');
    launcher.setAttribute('aria-controls', dialog.id);
    launcher.setAttribute('aria-expanded', 'false');
    launcher.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      if (dialog.open) return;
      dialog.showModal();
      launcher.setAttribute('aria-expanded', 'true');
      log.scrollTop = log.scrollHeight;
    });
    close.addEventListener('click', () => dialog.close());
    expand?.addEventListener('click', () => {
      const trackLatest = log.scrollHeight - log.scrollTop - log.clientHeight < 3;
      const expanded = dialog.classList.toggle('coach-window--expanded');
      expand.setAttribute('aria-pressed', String(expanded));
      updateExpandLabel();
      if (trackLatest) log.scrollTop = log.scrollHeight;
    });
    dialog.addEventListener('close', () => {
      launcher.setAttribute('aria-expanded', 'false');
      launcher.focus();
    });
  }

  updateLanguage();
  restore();

  coach.querySelector('[data-coach-starters]').addEventListener('click', event => {
    const button = event.target.closest('button');
    if (!button || send.disabled) return;
    if (button.dataset.coachReset !== undefined) {
      history.length = asked.length = 0;
      messages = [];
      mock = null;
      failedTurn = null;
      log.replaceChildren();
      save();
      input.focus();
      return;
    }
    input.value = button.textContent;
    form.requestSubmit();
  });

  function appendBubble(text, fromUser, language, { resources = [], sections = [], videoSearchUrl, resourceLanguage } = {}) {
    const bubble = document.createElement('div');
    bubble.className = fromUser ? 'coach__bubble coach__bubble--user' : 'coach__bubble';
    bubble.dir = fromUser ? 'auto' : direction(language);
    if (!fromUser) bubble.lang = language;
    if (sections.length > 0) {
      for (const section of sections) appendSection(bubble, section);
    } else if (text) {
      const paragraph = document.createElement('p');
      paragraph.textContent = text;
      bubble.append(paragraph);
    }
    if (resources.length || videoSearchUrl) {
      const list = document.createElement('ul');
      list.className = 'coach__resources';
      list.lang = language;
      list.dir = direction(language);
      for (const resource of resources) {
        const item = document.createElement('li');
        if (resource.language || resourceLanguage) {
          item.lang = resource.language || resourceLanguage;
          item.dir = direction(item.lang);
        }
        for (const [url, label] of [[resource.url, resource.title], [resource.guide, copy[language].guide]]) {
          if (!url) continue;
          const link = document.createElement('a');
          link.className = 'link';
          link.href = url;
          link.target = '_blank';
          link.rel = 'noopener noreferrer';
          link.textContent = label;
          item.append(link);
        }
        if (resource.reason) {
          const reason = document.createElement('p');
          reason.textContent = resource.reason;
          reason.lang = language;
          reason.dir = direction(language);
          item.append(reason);
        }
        list.append(item);
      }
      if (videoSearchUrl) {
        const item = document.createElement('li');
        const link = document.createElement('a');
        link.className = 'link';
        link.href = videoSearchUrl;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        link.textContent = copy[language].search;
        item.append(link);
        list.append(item);
      }
      bubble.append(list);
    }
    log.append(bubble);
    log.scrollTop = log.scrollHeight;
    return bubble;
  }

  function appendSection(bubble, section) {
    const block = document.createElement('div');
    block.className = 'coach__answer';
    const heading = document.createElement('strong');
    heading.textContent = section.heading;
    const points = document.createElement('ul');
    for (const point of section.points) {
      const item = document.createElement('li');
      item.textContent = point;
      points.append(item);
    }
    block.append(heading, points);
    bubble.append(block);
  }

  function save() {
    try {
      sessionStorage.setItem(storageKey, JSON.stringify({ language, history, asked, mock, messages: messages.slice(-30) }));
    } catch { /* The chat still works without browser storage; it just will not survive a reload. */ }
  }

  function showChips() {
    log.querySelector('.coach__chips')?.remove();
    const row = document.createElement('div');
    row.className = 'coach__chips';
    row.dir = direction(language);
    for (const name of mock ? ['stop'] : ['example', 'shorter', 'askMe']) {
      const chip = document.createElement('button');
      chip.type = 'button';
      chip.className = 'btn btnOutline btn--sm';
      chip.textContent = copy[language][name];
      chip.addEventListener('click', () => {
        if (send.disabled) return;
        input.value = chip.textContent;
        form.requestSubmit();
      });
      row.append(chip);
    }
    log.append(row);
    log.scrollTop = log.scrollHeight;
  }

  function restore() {
    let saved;
    try { saved = JSON.parse(sessionStorage.getItem(storageKey)); } catch { return; }
    if (!saved || !Array.isArray(saved.messages) || !saved.messages.length) return;
    language = saved.language === 'ar' ? 'ar' : 'en';
    history.push(...saved.history ?? []);
    asked.push(...saved.asked ?? []);
    mock = saved.mock ?? null;
    messages = saved.messages;
    updateLanguage();
    for (const message of messages) appendBubble(message.text, message.fromUser, message.language, message.details);
    showChips();
  }

  input.addEventListener('keydown', event => {
    if (event.key !== 'Enter' || event.shiftKey || event.isComposing || event.keyCode === 229) return;
    event.preventDefault();
    if (!send.disabled && input.value.trim()) form.requestSubmit();
  });

  async function readReply(response, onSection) {
    if (!response.headers.get('content-type')?.includes('application/x-ndjson') || !response.body) return response.json();
    const reader = response.body.getReader();
    const decoder = new TextDecoder();
    let pending = '';
    try {
      while (true) {
        const { value, done } = await reader.read();
        pending += done ? decoder.decode() + '\n' : decoder.decode(value, { stream: true });
        let newline;
        while ((newline = pending.indexOf('\n')) !== -1) {
          const line = pending.slice(0, newline).trim();
          pending = pending.slice(newline + 1);
          if (!line) continue;
          const frame = JSON.parse(line);
          if (frame.type === 'section') onSection(frame.section, frame.language);
          if (frame.type === 'done') return frame.reply;
          if (frame.type === 'unavailable') return null;
        }
        if (done) return null;
      }
    } finally {
      await reader.cancel().catch(() => {});
    }
  }

  let failedTurn;
  form.addEventListener('submit', event => {
    event.preventDefault();
    const question = input.value.trim();
    if (!question || send.disabled) return;
    input.value = '';
    log.querySelector('.coach__chips')?.remove();
    appendBubble(question, true);
    messages.push({ text: question, fromUser: true });
    save();
    ask(question);
  });

  async function ask(question) {
    if (send.disabled) return;
    failedTurn?.remove();
    failedTurn = null;
    send.disabled = true;
    updatePose();
    send.setAttribute('aria-busy', 'true');
    status.textContent = copy[language].pending;
    let error = 'error';
    let streamingBubble;
    try {
      const response = await fetch(form.action, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', 'Accept': 'application/x-ndjson', 'RequestVerificationToken': form.elements.__RequestVerificationToken.value },
        body: JSON.stringify({ question, language, history: history.slice(-6), asked: asked.slice(-60), mock })
      });
      if (response.status === 503) error = 'unavailable';
      if (response.status === 400) error = 'refresh';
      if (response.redirected || response.status === 401 || response.status === 403) error = 'signIn';
      if (!response.ok || response.redirected) throw new Error('Coach request failed');
      const result = await readReply(response, (section, replyLanguage) => {
        if (!streamingBubble) {
          status.textContent = '';
          streamingBubble = appendBubble('', false, replyLanguage);
          streamingBubble.classList.add('coach__bubble--streaming');
        }
        appendSection(streamingBubble, section);
        log.scrollTop = log.scrollHeight;
      });
      if (!result) { error = 'unavailable'; throw new Error('Coach reply incomplete'); }
      language = result.language;
      updateLanguage();
      streamingBubble?.remove();
      appendBubble(result.answer, false, result.language, result);
      const { resources = [], sections = [], videoSearchUrl, resourceLanguage } = result;
      messages.push({ text: result.answer, fromUser: false, language: result.language, details: { resources, sections, videoSearchUrl, resourceLanguage } });
      if (result.practiceQuestion) asked.push(result.practiceQuestion);
      if (result.mock) {
        // Keep the answered question with its feedback so the summary can cover the whole interview.
        const turns = mock?.turns ?? [];
        if (mock && result.mock.step > turns.length + 1) turns.push({ question: mock.question, answer: question.slice(0, 1200), note: sections[0]?.points?.[0] ?? '' });
        mock = result.mock.done ? null : { language: result.language, question: result.mock.question, turns: result.mock.step === 1 ? [] : turns };
      }
      replyUntil = Date.now() + 3000;
      const videoUrls = result.videoSearchUrl ? [...result.resources.map(resource => resource.url), result.videoSearchUrl] : [];
      history.push({ question: question.slice(0, 1200), answer: result.answer.slice(0, 1600), videoUrls, videoTopic: result.videoTopic, resourceLanguage: result.resourceLanguage });
      if (history.length > 6) history.shift();
      status.textContent = '';
      save();
      showChips();
    } catch {
      streamingBubble?.remove();
      status.textContent = '';
      const notice = appendBubble(copy[language][error], false, language);
      if (error === 'error' || error === 'unavailable') {
        const retry = document.createElement('button');
        retry.type = 'button';
        retry.className = 'btn btnOutline btn--sm';
        retry.textContent = copy[language].retry;
        retry.addEventListener('click', () => {
          notice.remove();
          ask(question);
        });
        notice.append(retry);
        // Keep the failed message in the conversation. Only its newest retry stays actionable.
        failedTurn = retry;
      }
      log.scrollTop = log.scrollHeight;
    } finally {
      send.removeAttribute('aria-busy');
      send.disabled = false;
      updatePose();
      if (!dialog || dialog.open) input.focus();
    }
  }
})();
