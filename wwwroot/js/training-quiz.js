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
      title: 'Training quiz', intro: 'Answer both questions. You need at least 50% to complete this task.',
      cancel: 'Cancel', submit: 'Check answers', retry: 'Try again', continue: 'Continue',
      pass: score => `Score: ${score}%. Task completed.`,
      fail: score => `Score: ${score}%. Review the lesson and try again.`,
      error: 'Could not check your answers. Try again.'
    },
    ar: {
      title: 'اختبار التدريب', intro: 'جاوب عن السؤالين. لازم تجيب ٥٠٪ على الأقل حتى تكمل المهمة.',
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

  document.querySelectorAll('[data-training-status]').forEach(form => {
    const openQuiz = form.querySelector('[data-training-quiz-open]');
    openQuiz.hidden = form.dataset.trainingStatus === 'completed';
    form.elements.status.addEventListener('change', () => form.requestSubmit());
    openQuiz.addEventListener('click', () => {
      if (form.dataset.trainingStatus === 'completed' || dialog.open) return;

      const template = form.closest('.training-day').querySelector('[data-training-quiz]');
      const language = template.dataset.trainingQuiz;
      dialog.lang = language;
      dialog.dir = language === 'ar' ? 'rtl' : 'ltr';
      copy = labels[language];
      dialog.querySelector('h2').textContent = copy.title;
      dialog.querySelector('#training-quiz-intro').textContent = copy.intro;
      questions.replaceChildren(template.content.cloneNode(true));
      quizForm.elements.namedItem('item').value = form.elements.namedItem('item').value;
      result.textContent = '';
      result.hidden = true;
      close.textContent = copy.cancel;
      submit.textContent = copy.submit;
      submit.hidden = false;
      passed = false;
      activeTask = form;
      dialog.showModal();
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
      if (passed) {
        updateProgress(grade.progress);
        questions.querySelectorAll('input').forEach(input => { input.disabled = true; });
        submit.hidden = true;
        close.textContent = copy.continue;
      } else submit.textContent = copy.retry;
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
