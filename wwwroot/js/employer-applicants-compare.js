(() => {
  const form = document.querySelector('[data-applicants-compare]');
  if (!form) return;
  const boxes = Array.from(form.querySelectorAll('[data-applicant-job]'));
  const job = form.querySelector('[data-applicants-compare-job]');
  const count = form.querySelector('[data-applicants-selection]');
  const submit = form.querySelector('[data-applicants-submit]');
  const clear = form.querySelector('[data-applicants-clear]');
  const update = () => {
    const selected = boxes.filter(box => box.checked);
    const role = selected[0]?.dataset.applicantJob || '';
    let kept = 0;
    for (const box of selected) {
      if (box.dataset.applicantJob !== role || ++kept > 3) box.checked = false;
    }
    kept = boxes.filter(box => box.checked).length;
    job.value = role;
    for (const box of boxes) {
      box.disabled = !box.checked && Boolean(role) && (box.dataset.applicantJob !== role || kept >= 3);
    }
    count.textContent = kept + ' selected';
    clear.hidden = kept === 0;
    submit.disabled = kept < 2;
    return kept;
  };
  for (const box of boxes) box.addEventListener('change', update);
  clear.addEventListener('click', () => {
    for (const box of boxes) box.checked = false;
    update();
    boxes.find(box => !box.closest('tr').hidden)?.focus();
  });
  form.addEventListener('submit', event => { if (update() < 2) event.preventDefault(); });
  window.addEventListener('pageshow', update);
  update();
})();
