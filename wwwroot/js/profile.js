$('#avatar-file').addEventListener('change', function () {
  const file = this.files[0];
  if (!file) return;
  if (file.size > 2000000) { showToast('Choose a photo up to 2 MB.', 'bad'); this.value = ''; return; }
  this.form.requestSubmit();
});

$$('input[name="theme"]').forEach(radio => {
  radio.addEventListener('change', () => setTheme(radio.value));
});
$('#preferences-form').addEventListener('submit', event => setTheme(event.target.elements.theme.value));

$('#form-pass').addEventListener('submit', event => {
  const form = event.target;
  if (form.newPassword.value === form.confirm.value) return;
  event.preventDefault();
  showError(form.confirm, 'The passwords don’t match.');
  form.confirm.focus();
});
