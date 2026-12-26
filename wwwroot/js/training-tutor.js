(() => {
  const dialog = document.querySelector('#training-tutor');
  if (!dialog) return;
  const form = dialog.querySelector('form');
  const status = dialog.querySelector('[data-tutor-status]');
  const reviewStatus = dialog.querySelector('[data-tutor-review-status]');
  const content = dialog.querySelector('[data-tutor-lesson]');
  const practice = dialog.querySelector('[data-tutor-practice]');
  const question = dialog.querySelector('[data-tutor-question]');
  const feedback = dialog.querySelector('[data-tutor-feedback]');
  const check = dialog.querySelector('[data-tutor-check]');
  const next = dialog.querySelector('[data-tutor-next]');
  const retry = dialog.querySelector('[data-tutor-retry]');
  const quiz = dialog.querySelector('[data-tutor-quiz]');
  const preparation = dialog.querySelector('[data-tutor-progress]');
  const bar = dialog.querySelector('[data-tutor-bar]');
  const stage = dialog.querySelector('[data-tutor-stage]');
  const percent = dialog.querySelector('[data-tutor-percent]');
  const timing = dialog.querySelector('[data-tutor-time]');
  let progressTimer;
  let started;
  let estimatedTotal = 75;
  let reviewingAnswer = false;
  let request;
  let activeTask;
  let session;
  let activeFeedback;
  let copy;
  let completed = false;
  let busy = false;
  let quizPrefetch;
  const recorder = new window.SpeakUpTrainingRecorder(dialog.querySelector('[data-tutor-record]'),
    dialog.querySelector('[data-tutor-record-status]'), dialog.querySelector('[data-tutor-record-playback]'), () => dialog.lang,
    () => {
      form.elements.answer.required = !recorder.data;
      form.elements.answer.minLength = recorder.data ? 0 : 20;
      check.disabled = busy || recorder.busy;
    });
  const labels = {
    en: {
      title: 'Your AI training coach', preparing: 'Preparing a short lesson and practice for this topic…', assessing: 'Reviewing your answer against the skill criteria…',
      checking: 'Reviewing…', checkLabel: 'Review my answer', reviewEstimateNote: 'Time is approximate. Your recording stays available while we transcribe and check it.',
      reviewLonger: elapsed => `Elapsed: ${elapsed}s · Your answer is still being processed. This is taking longer than estimated.`,
      reviewFailures: { transcription: 'We could not recognise clear speech in this recording. Your recording is still here: play it back or record again.', 'recording-format': 'This recording could not be read. Please record again.', verification: 'The assessment did not pass its accuracy check. Your answer and recording are still here; try again.', 'model-unavailable': 'The AI review service did not respond. Your answer and recording are still here; try again.', timeout: 'The review reached its time limit. Your answer and recording are still here; try again.', busy: 'This answer is already being reviewed. Wait a moment and try again.', 'answer-length': 'The answer is too long. Keep the recording under two minutes and text under 6,000 characters.' },
      analysis: 'What we will improve', explanation: 'Learn the skill', steps: 'How to apply it', example: 'Worked example — hypothetical', scenario: 'Interview scenario',
      criteria: 'What your answer should demonstrate', references: 'Additional references', error: 'Could not prepare verified training. Try again.',
      assessed: score => `Practice score: ${score}%`, complete: 'Training completed after two successful practice answers.',
      keepPractising: 'Use the feedback, then practise the follow-up question. Two successful answers complete interview training.',
      technical: 'Apply the feedback, then take the skill quiz to complete the task.', improvements: 'What to improve next', improved: 'Suggested improved wording — adapt placeholders to your actual experience',
      expired: 'This training session changed or expired. Reopen the activity to continue.', answer: 'Write at least 20 characters in your own words.',
      verifiedError: 'Could not verify reliable feedback for this answer. Your progress has not been changed; try again.'
      , stages: { analysing: 'Analysing your training goals', sources: 'Reading relevant references', writing: 'Preparing the explanation and practice', reviewing: 'Checking accuracy and goal coverage', refining: 'Refining the lesson after review', ready: 'Your lesson is ready', 'checking-answer': 'Checking your answer', 'transcribing-answer': 'Transcribing your recording', 'assessing-answer': 'Assessing your answer against the criteria', 'verifying-answer': 'Checking the accuracy of the assessment', 'rechecking-answer': 'Rechecking the assessment', 'answer-ready': 'Your feedback is ready' },
      timing: (elapsed, remaining) => `Elapsed: ${elapsed}s · Estimated remaining: ${remaining}s`,
      longer: elapsed => `Elapsed: ${elapsed}s · Preparation is taking longer than estimated. We are still checking the lesson.`,
      stopped: elapsed => `Preparation stopped after ${elapsed}s. You can try again.`,
      estimateNote: 'The bar shows preparation stages. Time is approximate and can increase if the lesson needs revision.',
      failures: { 'source-unavailable': 'The relevant reference could not be loaded. Please try again shortly.', 'model-unavailable': 'The AI service did not finish preparing or checking the lesson. Please try again.', timeout: 'Lesson preparation exceeded its time limit. Please try again.', verification: 'The lesson did not pass the accuracy check after revision. Please try again; your progress has been kept.' }
      , voiceNeeded: 'A recording is needed to verify delivery. Practice target: at least 10 seconds, 75–210 words/minute and pauses no longer than 3 seconds between ideas.',
      voiceMetrics: voice => `Measured recording: ${voice.wordsPerMinute ?? '—'} words/minute; longest pause ${voice.longestPauseSeconds ?? '—'}s.`, transcript: 'Your recorded answer'
    },
    ar: {
      title: 'مدرّبك الذكي', preparing: 'جارٍ تجهيز شرح مختصر وتدريب عملي لهذا الموضوع…', assessing: 'جارٍ مراجعة إجابتك حسب معايير المهارة…',
      checking: 'جارٍ المراجعة…', checkLabel: 'راجع إجابتي', reviewEstimateNote: 'الوقت تقريبي. يبقى تسجيلك متاحًا أثناء تفريغه والتحقق من التقييم.',
      reviewLonger: elapsed => `الوقت المنقضي: ${elapsed} ثانية · ما زلنا نعالج إجابتك؛ تجاوز الوقت التقدير الأولي.`,
      reviewFailures: { transcription: 'تعذّر التعرّف على كلام واضح في التسجيل. تسجيلك ما زال هنا؛ استمع إليه أو سجّل مجددًا.', 'recording-format': 'تعذّرت قراءة التسجيل. سجّل إجابتك مجددًا.', verification: 'لم يجتز التقييم مراجعة الدقة. إجابتك وتسجيلك ما زالا هنا؛ حاول مجددًا.', 'model-unavailable': 'لم تستجب خدمة مراجعة الإجابة. إجابتك وتسجيلك ما زالا هنا؛ حاول مجددًا.', timeout: 'بلغت المراجعة الحد الزمني. إجابتك وتسجيلك ما زالا هنا؛ حاول مجددًا.', busy: 'هذه الإجابة قيد المراجعة حاليًا. انتظر قليلًا ثم حاول مجددًا.', 'answer-length': 'الإجابة طويلة جدًا. اجعل التسجيل أقل من دقيقتين والنص أقل من ٦٠٠٠ حرف.' },
      analysis: 'ما الذي سنحسّنه', explanation: 'تعلّم المهارة', steps: 'كيف تطبّقها', example: 'مثال توضيحي افتراضي', scenario: 'موقف في المقابلة',
      criteria: 'ما يجب أن تُظهره إجابتك', references: 'مراجع إضافية', error: 'تعذّر تجهيز تدريب متحقق منه. حاول مرة أخرى.',
      assessed: score => `نتيجة التدريب: ${score}٪`, complete: 'اكتمل التدريب بعد إجابتين ناجحتين بالتطبيق العملي.',
      keepPractising: 'استفد من الملاحظات وأجب عن سؤال المتابعة. تكتمل مهارة المقابلة بعد إجابتين ناجحتين.',
      technical: 'طبّق الملاحظات، ثم اجتز اختبار المهارة لإكمال المهمة.', improvements: 'ما تحسّنه في المحاولة القادمة', improved: 'صياغة مقترحة للتحسين — عدّل الفراغات حسب تجربتك الحقيقية',
      expired: 'تغيّرت جلسة التدريب أو انتهت. افتح النشاط مرة أخرى للمتابعة.', answer: 'اكتب إجابتك بكلامك، ٢٠ حرفًا على الأقل.',
      verifiedError: 'تعذّر التحقق من ملاحظات موثوقة لهذه الإجابة. لم يتغير تقدّمك؛ حاول مرة أخرى.'
      , stages: { analysing: 'تحليل أهداف التدريب', sources: 'قراءة المراجع المرتبطة بالمهارة', writing: 'إعداد الشرح والتدريب العملي', reviewing: 'التحقق من الدقة وتغطية الأهداف', refining: 'تحسين الدرس بناءً على المراجعة', ready: 'الدرس جاهز', 'checking-answer': 'التحقق من الإجابة', 'transcribing-answer': 'تفريغ تسجيلك الصوتي', 'assessing-answer': 'تقييم الإجابة حسب المعايير', 'verifying-answer': 'التحقق من دقة التقييم', 'rechecking-answer': 'إعادة التحقق من التقييم', 'answer-ready': 'الملاحظات جاهزة' },
      timing: (elapsed, remaining) => `الوقت المنقضي: ${elapsed} ثانية · المتبقي تقديريًا: ${remaining} ثانية`,
      longer: elapsed => `الوقت المنقضي: ${elapsed} ثانية · يستغرق التحضير أكثر من التقدير؛ ما زلنا نراجع الدرس.`,
      stopped: elapsed => `توقف التحضير بعد ${elapsed} ثانية. يمكنك المحاولة مجددًا.`,
      estimateNote: 'الشريط يوضح مراحل التحضير. الوقت تقريبي وقد يزيد إذا احتاج الدرس تعديلًا بعد المراجعة.',
      failures: { 'source-unavailable': 'تعذّر تحميل المرجع المرتبط بالمهارة. حاول مجددًا بعد قليل.', 'model-unavailable': 'لم تُكمل خدمة الذكاء الاصطناعي إعداد الدرس أو مراجعته. حاول مجددًا.', timeout: 'تجاوز تحضير الدرس الوقت المتاح. حاول مجددًا.', verification: 'لم يجتز الدرس مراجعة الدقة بعد تعديله. حاول مجددًا؛ تقدّمك محفوظ.' }
      , voiceNeeded: 'قياس الإلقاء يحتاج إلى تسجيل. هدف التمرين: ١٠ ثوانٍ على الأقل، وتيرة ٧٥–٢١٠ كلمة بالدقيقة، وألا تتجاوز الوقفة بين الأفكار ٣ ثوانٍ.',
      voiceMetrics: voice => `من التسجيل: ${voice.wordsPerMinute ?? '—'} كلمة بالدقيقة، وأطول وقفة ${voice.longestPauseSeconds ?? '—'} ثانية.`, transcript: 'نص إجابتك المسجّلة'
    }
  };

  function paragraph(text) {
    const p = document.createElement('p');
    p.textContent = text;
    return p;
  }
  function block(title, value) {
    const section = document.createElement('section');
    section.className = 'training-tutor__block';
    const heading = document.createElement('h3');
    heading.textContent = title;
    section.append(heading);
    if (Array.isArray(value)) {
      const list = document.createElement('ol');
      value.forEach(text => { const item = document.createElement('li'); item.textContent = text; list.append(item); });
      section.append(list);
    } else section.append(paragraph(value));
    return section;
  }
  function stopProgress() { clearInterval(progressTimer); progressTimer = undefined; }
  function updateTime() {
    const elapsed = Math.floor((performance.now() - started) / 1000);
    const remaining = Math.max(0, estimatedTotal - elapsed);
    timing.textContent = remaining > 0 ? copy.timing(elapsed, remaining) : reviewingAnswer ? copy.reviewLonger(elapsed) : copy.longer(elapsed);
  }
  function onProgress(value) {
    bar.value = Math.max(bar.value, Math.min(100, value.percent));
    percent.textContent = `${bar.value}%`;
    stage.textContent = copy.stages[value.stage] ?? copy.stages.analysing;
    bar.setAttribute('aria-label', stage.textContent);
    // Use elapsed wall time for this request, including transport and queue time.
    estimatedTotal = Math.max(10, value.estimatedTotalSeconds ?? 75);
    updateTime();
  }
  async function post(url, data, progress, timeoutMs = 330000) {
    const controller = request = new AbortController();
    let timedOut = false;
    const timeout = setTimeout(() => { timedOut = true; controller.abort(); }, timeoutMs);
    try {
    const response = await fetch(url, { method: 'POST', body: data, signal: request.signal,
      headers: progress ? { Accept: 'application/x-ndjson' } : {} });
    if (response.redirected) throw new Error('session-expired');
    if (progress && response.ok && response.headers.get('content-type')?.includes('application/x-ndjson')) {
      const reader = response.body.getReader();
      const decoder = new TextDecoder();
      let buffer = '';
      let ready;
      function consume(line) {
        if (!line.trim()) return;
        const value = JSON.parse(line);
        if (value.type === 'progress') progress(value.progress);
        else if (value.type === 'done') ready = value.lesson ?? value.result;
        else if (value.type === 'error') {
          const error = new Error(value.error ?? 'verification');
          error.transcript = value.transcript;
          throw error;
        }
      }
      try {
        for (;;) {
          const { value, done } = await reader.read();
          buffer += decoder.decode(value, { stream: !done });
          if (buffer.length > 100000) throw new Error('verification');
          let end;
          while ((end = buffer.indexOf('\n')) >= 0) { consume(buffer.slice(0, end)); buffer = buffer.slice(end + 1); }
          if (done) { consume(buffer); break; }
        }
      } finally { reader.releaseLock(); }
      if (!ready) throw new Error('model-unavailable');
      return ready;
    }
    let result;
    try { result = await response.json(); } catch { throw new Error('request-failed'); }
    if (!response.ok) {
      const error = new Error(result.error ?? 'verification');
      error.transcript = result.transcript;
      throw error;
    }
    return result;
    } catch (error) { if (timedOut) throw new Error('timeout'); throw error; }
    finally { clearTimeout(timeout); }
  }
  function stopQuizPrefetch() { quizPrefetch?.abort(); quizPrefetch = undefined; }
  function prefetchQuiz() {
    const quizForm = document.querySelector('#training-quiz form');
    if (!quizForm || quizPrefetch || session.interviewSkill) return;
    const data = new FormData(quizForm);
    data.set('item', form.elements.namedItem('item').value);
    const controller = quizPrefetch = new AbortController();
    fetch(quizForm.dataset.prepare, { method: 'POST', body: data, signal: controller.signal }).catch(() => {})
      .finally(() => { if (quizPrefetch === controller) quizPrefetch = undefined; });
  }
  function showReviewStatus(text, error = false) {
    reviewStatus.textContent = text;
    reviewStatus.hidden = !text;
    reviewStatus.dataset.state = error ? 'error' : 'working';
  }
  function renderFeedback(value) {
    activeFeedback = value;
    feedback.replaceChildren();
    next.textContent = dialog.lang === 'ar' ? 'تدرّب على سؤال المتابعة' : 'Practise the follow-up';
    if (value.needsClarification) {
      feedback.append(paragraph(value.summary), paragraph(value.followUp));
      feedback.hidden = false;
      completed = false;
      quiz.hidden = true;
      next.hidden = false;
      next.textContent = value.unverified ? (dialog.lang === 'ar' ? 'أرسل إجابتك مرة أخرى' : 'Send your answer again')
        : dialog.lang === 'ar' ? 'وضّح إجابتك' : 'Clarify your answer';
      return;
    }
    feedback.append(paragraph(copy.assessed(value.score)), paragraph(value.summary));
    if (value.voice) {
      if (value.voice.wordsPerMinute !== null) feedback.append(paragraph(copy.voiceMetrics(value.voice)));
      if (value.voice.required && !value.voice.ready) feedback.append(paragraph(copy.voiceNeeded));
      if (value.voice.durationSeconds !== null) feedback.append(block(copy.transcript, value.answer));
    }
    for (const item of value.criteria) {
      const row = document.createElement('div');
      row.className = `training-tutor__criterion ${item.met ? 'is-met' : 'is-missing'}`;
      const criterion = session.lesson.criteria[item.index];
      row.append(paragraph(`${item.met ? '✓' : '✕'} ${criterion}`), paragraph(item.feedback));
      if (item.quote) { const quote = document.createElement('blockquote'); quote.textContent = item.quote; row.append(quote); }
      feedback.append(row);
    }
    feedback.append(block(copy.improvements, value.improvements), block(copy.improved, value.improvedAnswer));
    feedback.append(paragraph(value.complete ? copy.complete : session.interviewSkill ? copy.keepPractising : copy.technical));
    feedback.hidden = false;
    completed = value.complete;
    quiz.hidden = !value.readyForQuiz;
    if (value.readyForQuiz) prefetchQuiz();
    next.hidden = value.complete;
  }
  async function prepare() {
    if (busy) return;
    busy = true;
    reviewingAnswer = false;
    stopQuizPrefetch();
    showReviewStatus('');
    status.after(preparation);
    content.replaceChildren();
    status.textContent = copy.preparing;
    preparation.hidden = false;
    started = performance.now();
    estimatedTotal = 75;
    bar.value = 0;
    dialog.querySelector('[data-tutor-estimate-note]').textContent = copy.estimateNote;
    onProgress({ stage: 'analysing', percent: 0 });
    stopProgress();
    progressTimer = setInterval(updateTime, 1000);
    practice.hidden = feedback.hidden = check.hidden = next.hidden = retry.hidden = quiz.hidden = true;
    try {
      session = await post(form.dataset.prepare, new FormData(form), onProgress);
      preparation.hidden = true;
      form.elements.sessionId.value = session.sessionId;
      form.elements.round.value = session.round;
      const lesson = session.lesson;
      content.append(block(copy.analysis, lesson.analysis), block(copy.explanation, lesson.explanation), block(copy.steps, lesson.steps),
        block(copy.example, lesson.example), block(copy.scenario, lesson.scenario), block(copy.criteria, lesson.criteria));
      if (session.sources.length) {
        const references = document.createElement('details');
        const summary = document.createElement('summary');
        summary.textContent = copy.references;
        references.append(summary);
        session.sources.forEach(source => {
          const p = document.createElement('p');
          const link = document.createElement('a');
          link.href = source.url;
          link.textContent = source.title;
          link.target = '_blank';
          link.rel = 'noopener noreferrer';
          p.append(link);
          references.append(p);
        });
        content.append(references);
      }
      question.textContent = session.question;
      status.textContent = '';
      completed = session.completed;
      dialog.querySelector('[data-tutor-voice-note]').hidden = !session.needsVoicePractice;
      if (session.lastFeedback) renderFeedback(session.lastFeedback);
      else { practice.hidden = false; check.hidden = false; }
      if (completed) { next.hidden = true; status.textContent = copy.complete; }
      const title = dialog.querySelector('#training-tutor-title');
      title.tabIndex = -1;
      title.focus({ preventScroll: true });
      dialog.scrollTop = 0;
    } catch (error) {
      if (error.name !== 'AbortError') {
        preparation.hidden = true;
        status.textContent = (copy.failures[error.message] ?? copy.error) + ' ' + copy.stopped(Math.floor((performance.now() - started) / 1000));
        retry.hidden = false;
        status.scrollIntoView({ block: 'nearest' });
      }
    } finally { stopProgress(); busy = false; }
  }
  document.querySelectorAll('[data-training-tutor-open]').forEach(button => button.addEventListener('click', () => {
    if (dialog.open || busy) return;
    activeTask = button.closest('[data-training-status]');
    const language = button.dataset.tutorLanguage;
    copy = labels[language] ?? labels.en;
    dialog.lang = language;
    dialog.dir = language === 'ar' ? 'rtl' : 'ltr';
    const card = button.closest('.training-day');
    dialog.querySelector('#training-tutor-title').textContent = card.querySelector('[data-training-title]').textContent;
    dialog.querySelector('[data-tutor-outline]').textContent = card.querySelector('[data-training-outline]').textContent;
    form.elements.namedItem('item').value = activeTask.elements.namedItem('item').value;
    form.elements.sessionId.value = '';
    form.elements.round.value = '';
    form.elements.answer.value = '';
    recorder.reset();
    completed = false;
    dialog.showModal();
    void prepare();
  }));
  form.addEventListener('submit', async event => {
    event.preventDefault();
    if (busy || completed || recorder.busy) return;
    if (!recorder.data && form.elements.answer.value.trim().length < 20) { showReviewStatus(copy.answer, true); reviewStatus.scrollIntoView({ block: 'nearest' }); return; }
    busy = true;
    stopQuizPrefetch();
    reviewingAnswer = true;
    check.disabled = true;
    check.textContent = copy.checking;
    check.setAttribute('aria-busy', 'true');
    dialog.querySelector('[data-tutor-record]').disabled = true;
    status.textContent = '';
    showReviewStatus(copy.assessing);
    practice.append(preparation);
    preparation.hidden = false;
    started = performance.now();
    estimatedTotal = recorder.data ? 120 : 75;
    bar.value = 0;
    dialog.querySelector('[data-tutor-estimate-note]').textContent = copy.reviewEstimateNote;
    onProgress({ stage: 'checking-answer', percent: 0, estimatedTotalSeconds: estimatedTotal });
    stopProgress();
    progressTimer = setInterval(updateTime, 1000);
    preparation.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    try {
      const data = new FormData(form);
      if (recorder.data) data.set('audio', recorder.data, 'practice.wav');
      const result = await post(form.action, data, onProgress, 250000);
      session.round = result.round;
      session.question = result.question;
      form.elements.round.value = result.round;
      practice.hidden = check.hidden = true;
      status.textContent = '';
      renderFeedback(result.feedback);
      feedback.scrollIntoView({ block: 'start', behavior: 'smooth' });
    } catch (error) {
      if (error.name !== 'AbortError') {
        if (typeof error.transcript === 'string' && error.transcript.trim()) form.elements.answer.value = error.transcript;
        showReviewStatus(['session-expired', 'stale-round'].includes(error.message) ? copy.expired : copy.reviewFailures[error.message] ?? copy.verifiedError, true);
        reviewStatus.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
      }
    } finally {
      stopProgress(); preparation.hidden = true; busy = false; check.disabled = false;
      check.textContent = copy.checkLabel; check.removeAttribute('aria-busy');
      dialog.querySelector('[data-tutor-record]').disabled = false;
    }
  });
  next.addEventListener('click', () => {
    stopQuizPrefetch(); showReviewStatus('');
    feedback.hidden = next.hidden = true;
    form.elements.answer.value = activeFeedback?.needsClarification ? activeFeedback.answer : '';
    recorder.reset();
    question.textContent = activeFeedback?.needsClarification ? activeFeedback.followUp : session.question;
    practice.hidden = check.hidden = false;
    form.elements.answer.focus();
  });
  retry.addEventListener('click', () => void prepare());
  quiz.addEventListener('click', () => { dialog.close(); activeTask.querySelector('[data-training-quiz-open]')?.click(); });
  dialog.querySelector('[data-tutor-close]').addEventListener('click', () => dialog.close());
  dialog.addEventListener('close', () => { request?.abort(); stopQuizPrefetch(); stopProgress(); recorder.reset(); if (completed) location.reload(); });
})();
