(() => {
  const dialog = document.querySelector('#training-quiz');
  if (!dialog) return;

  const quizForm = dialog.querySelector('form');
  const questions = dialog.querySelector('[data-quiz-questions]');
  const result = dialog.querySelector('[data-quiz-result]');
  const close = dialog.querySelector('[data-quiz-close]');
  const submit = quizForm.querySelector('button[type="submit"]');
  const labels = {
    en: {
      title: 'Training quiz', intro: count => `Answer ${count} questions about your training skill. You need at least 50% to complete this task.`,
      preparing: 'Reading the lesson and preparing a quiz for all task goals…', source: 'Read the lesson (English)',
      prepareError: 'Could not verify a quiz against the lesson. Review the source and try again.',
      failures: { 'source-unavailable': 'The lesson could not be loaded. Try again shortly.', 'insufficient-source': 'The lesson did not provide enough material for a reliable quiz.',
        'unsupported-topic': 'A matching lesson is not available for this skill yet.', 'model-unavailable': 'The question generator is unavailable. Try again shortly.',
        timeout: 'Preparing the quiz took too long. Try again.' },
      cancel: 'Cancel', submit: 'Check answers', retry: 'Try again', continue: 'Continue',
      pass: score => `Score: ${score}%. Task completed.`,
      fail: score => `Score: ${score}%. Review the lesson and try again.`,
      error: 'Could not check your answers. Try again.'
    },
    ar: {
      title: 'اختبار التدريب', intro: count => `جاوب عن ${count} أسئلة مرتبطة بمهارة التدريب. لازم تجيب ٥٠٪ على الأقل حتى تكمل المهمة.`,
      preparing: 'جاري قراءة الدرس وتجهيز اختبار يغطي نقاط المهمة…', source: 'اقرأ الدرس (بالإنجليزية)',
      prepareError: 'ما قدرنا نتحقق من أسئلة مطابقة للمصدر. راجع المصدر وجرّب مرة ثانية.',
      failures: { 'source-unavailable': 'تعذّر تحميل الدرس. جرّب بعد شوي.', 'insufficient-source': 'محتوى الدرس غير كافي لتجهيز اختبار موثوق.',
        'unsupported-topic': 'لسه ما فيه درس مطابق لهذه المهارة.', 'model-unavailable': 'مولّد الأسئلة غير متاح حاليًا. جرّب بعد شوي.',
        timeout: 'تجهيز الاختبار أخذ وقت أطول من المتوقع. جرّب مرة ثانية.' },
      cancel: 'إلغاء', submit: 'تحقّق من الإجابات', retry: 'حاول مرة ثانية', continue: 'متابعة',
      pass: score => `النتيجة: ${score}٪. اكتملت المهمة.`,
      fail: score => `النتيجة: ${score}٪. راجع المصدر وجرّب مرة ثانية.`,
      error: 'تعذّر التحقّق من الإجابات. جرّب مرة ثانية.'
    }
  };
  let copy;
  let busy = false;
  let passed = false;
  let activeTask;
  let needsQuiz = true;

  async function prepareQuiz() {
    busy = close.disabled = submit.disabled = true;
    submit.hidden = true;
    questions.replaceChildren();
    result.hidden = false;
    result.textContent = copy.preparing;
    dialog.querySelector('#training-quiz-intro').textContent = '';
    try {
      const data = new FormData(quizForm);
      const response = await fetch(quizForm.dataset.prepare, { method: 'POST', body: data });
      const quiz = await response.json();
      if (!response.ok) throw new Error(quiz.error ?? 'verification');
      quizForm.elements.attemptId.value = quiz.attemptId;
      dialog.querySelector('#training-quiz-intro').textContent = copy.intro(quiz.questions.length);
      for (const resource of [quiz.source, ...(quiz.additionalSources ?? [])]) {
        const paragraph = document.createElement('p');
        const source = document.createElement('a');
        source.className = 'link';
        source.href = resource.url;
        source.textContent = resource.title;
        source.target = '_blank';
        source.rel = 'noopener noreferrer';
        paragraph.append(source);
        questions.append(paragraph);
      }
      quiz.questions.forEach((question, index) => {
        const field = document.createElement('fieldset');
        field.className = 'training-quiz__question';
        const legend = document.createElement('legend');
        legend.textContent = `${index + 1}. ${question.text}`;
        field.append(legend);
        question.choices.forEach((choice, value) => {
          const label = document.createElement('label');
          label.className = 'training-quiz__choice';
          const input = document.createElement('input');
          input.type = 'radio';
          input.name = `answers[${index}]`;
          input.value = value;
          input.required = true;
          const text = document.createElement('span');
          text.textContent = choice;
          label.append(input, text);
          field.append(label);
        });
        questions.append(field);
      });
      needsQuiz = false;
      result.hidden = true;
      submit.textContent = copy.submit;
    } catch (error) {
      needsQuiz = true;
      result.textContent = copy.failures[error.message] ?? copy.prepareError;
      submit.textContent = copy.retry;
    } finally {
      busy = close.disabled = submit.disabled = false;
      submit.hidden = false;
    }
  }

  document.querySelectorAll('[data-training-status]').forEach(form => {
    const openQuiz = form.querySelector('[data-training-quiz-open]');
    openQuiz.hidden = form.dataset.trainingStatus === 'completed';
    form.elements.status.addEventListener('change', () => form.requestSubmit());
    form.closest('.training-day').querySelector('[data-training-resource]')?.addEventListener('click', () => {
      if (form.dataset.trainingStatus === 'completed' || openQuiz.disabled) return;
      const data = new FormData(quizForm);
      data.set('item', form.elements.namedItem('item').value);
      data.delete('attemptId');
      fetch(quizForm.dataset.prepare, { method: 'POST', body: data }).catch(() => {});
    }, { once: true });
    openQuiz.addEventListener('click', () => {
      if (form.dataset.trainingStatus === 'completed' || dialog.open) return;

      const language = openQuiz.dataset.quizLanguage;
      dialog.lang = language;
      dialog.dir = language === 'ar' ? 'rtl' : 'ltr';
      copy = labels[language];
      dialog.querySelector('h2').textContent = copy.title;
      quizForm.elements.namedItem('item').value = form.elements.namedItem('item').value;
      result.textContent = '';
      result.hidden = true;
      close.textContent = copy.cancel;
      submit.textContent = copy.submit;
      submit.hidden = false;
      passed = false;
      activeTask = form;
      dialog.showModal();
      void prepareQuiz();
    });
  });

  function updateProgress(progress) {
    activeTask.dataset.trainingStatus = 'completed';
    activeTask.elements.status.value = 'completed';
    activeTask.querySelector('[data-training-quiz-open]').hidden = true;
    if (!progress) return;

    const { completed, tasks, completionPercent } = progress;
    const arabic = document.documentElement.lang === 'ar';
    document.querySelector('[data-training-summary-count]').textContent = arabic
      ? `أكملت ${completed} من أصل ${tasks} مهام` : `${completed} of ${tasks} tasks completed`;
    const ring = document.querySelector('[data-training-ring]');
    ring.style.setProperty('--v', completionPercent);
    ring.querySelector('strong').textContent = `${completionPercent}%`;

    const row = document.querySelector('[data-training-plan-current="true"]');
    const bar = row?.querySelector('progress');
    if (!bar) return;
    bar.max = 100;
    bar.value = completionPercent;
    row.querySelector('[data-training-history-count]').textContent = arabic
      ? `${completed}/${tasks} أنشطة مكتملة` : `${completed}/${tasks} activities complete`;
    row.querySelector('[data-training-history-percent]').textContent = `${completionPercent}%`;
  }

  close.addEventListener('click', () => dialog.close());
  dialog.addEventListener('cancel', event => {
    if (busy) event.preventDefault();
  });
  dialog.addEventListener('close', () => {
    if (!passed) return;
    window.speakUpLoading?.begin();
    location.reload();
  });

  quizForm.addEventListener('submit', async event => {
    event.preventDefault();
    if (busy || passed) return;
    if (needsQuiz) { await prepareQuiz(); return; }
    busy = close.disabled = submit.disabled = true;
    result.hidden = true;
    const done = window.speakUpLoading?.begin();
    try {
      const response = await fetch(quizForm.action, { method: 'POST', body: new FormData(quizForm) });
      if (!response.ok || !response.headers.get('content-type')?.includes('application/json'))
        throw new Error('Could not grade quiz');
      const grade = await response.json();
      passed = grade.passed;
      result.textContent = (passed ? copy.pass : copy.fail)(grade.score);
      const feedback = document.createElement('div');
      for (const answer of grade.feedback ?? []) {
        const paragraph = document.createElement('p');
        paragraph.textContent = `${answer.correct ? '✓' : '✕'} ${answer.text} — ${answer.explanation}`;
        const quote = document.createElement('blockquote');
        quote.lang = 'en';
        quote.dir = 'ltr';
        quote.textContent = answer.sourceQuote;
        paragraph.append(quote);
        if (answer.sourceUrl) {
          const source = document.createElement('a');
          source.href = answer.sourceUrl;
          source.target = '_blank';
          source.rel = 'noopener noreferrer';
          source.textContent = copy.source;
          paragraph.append(source);
        }
        feedback.append(paragraph);
      }
      questions.append(feedback);
      questions.querySelectorAll('input').forEach(input => { input.disabled = true; });
      if (passed) {
        updateProgress(grade.progress);
        submit.hidden = true;
        close.textContent = copy.continue;
      } else {
        needsQuiz = true;
        submit.textContent = copy.retry;
      }
    } catch {
      result.textContent = copy.error;
    } finally {
      busy = close.disabled = submit.disabled = false;
      result.hidden = false;
      done?.();
      if (passed) close.focus();
    }
  });
})();
