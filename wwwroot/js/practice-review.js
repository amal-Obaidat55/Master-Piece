(() => {
  const dialog = document.getElementById('practice-review');
  if (!dialog) return;
  dialog.showModal();
  dialog.addEventListener('cancel', event => {
    event.preventDefault();
    window.location.assign('/Job%20seeker/history.html');
  });
})();
