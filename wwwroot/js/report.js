const schedForm = $('#sched-form');
function updateSchedule() {
  const later = schedForm.elements.when.value === 'schedule';
  $('#sched-fields').hidden = !later;
  schedForm.elements.scheduledAt.required = later;
  $('#sched-label').textContent = later ? 'Schedule interview' : 'Start a new interview';
}
schedForm.addEventListener('change', updateSchedule);
schedForm.addEventListener('submit', event => {
  if (schedForm.elements.when.value !== 'schedule') return;
  const date = new Date(schedForm.elements.scheduledAt.value);
  if (!Number.isFinite(date.valueOf()) || date < new Date(Date.now() + 240000)) {
    event.preventDefault();
    showError(schedForm.elements.scheduledAt, 'Choose a time at least 5 minutes from now.');
    return;
  }
  schedForm.elements.scheduledUtc.value = date.toISOString();
});
updateSchedule();
