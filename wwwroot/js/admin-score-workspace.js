(() => {
 const page = document.querySelector('.score-workspace');
 if (!page) return;
 const rows = [...page.querySelectorAll('.score-workspace__table tr[data-row]')];
 const summaries = [...page.querySelectorAll('[data-weight-summary]')];
 function refresh() {
  let cents = 0, invalid = false;
  for (const row of rows) {
   const weight = row.querySelector('input[name^="weight-"]');
   const active = row.querySelector('input[name^="active-"]');
   const raw = weight.value.trim(), value = Number(raw);
   if (!raw || !Number.isFinite(value) || value < 0 || value > 100 || !weight.validity.valid) {
    invalid = true; continue;
   }
   if (active.checked) cents += Math.round(value * 100);
  }
  const total = cents / 100;
  const valid = !invalid && rows.length > 0 && cents === 10000;
  const display = invalid ? 'Check weights' : String(total) + '%';
  for (const summary of summaries) {
   summary.dataset.valid = String(valid);
   summary.querySelector('[data-weight-total]').textContent = display;
   const progress = summary.querySelector('[data-weight-progress]');
   if (progress) progress.value = invalid ? 0 : Math.min(100, Math.max(0,total));
   const message = summary.querySelector('[data-weight-message]');
   if (message) message.textContent = invalid ? 'Enter valid weights between 0 and 100.' : valid ? 'Required total before publishing is met.' : 'Active weights must add up to 100% to publish.';
  }
 }
 page.addEventListener('input', event => { if (event.target.matches('input[name^="weight-"],input[name^="active-"]')) refresh(); });
 page.addEventListener('change', event => { if (event.target.matches('input[name^="weight-"],input[name^="active-"]')) refresh(); });
 refresh();
})();
