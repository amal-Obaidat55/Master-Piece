
(() => {
  const form = document.querySelector('.site-broadcast-form');
  if (!form) return;
  const message = form.querySelector('#bc-msg');
  const audience = form.querySelector('#bc-aud');
  const count = form.querySelector('[data-broadcast-count]');
  const preview = form.querySelector('[data-broadcast-preview]');
  const title = form.querySelector('[data-broadcast-audience]');
  const hint = form.querySelector('[data-broadcast-audience-hint]');
  function update() {
    count.textContent = String(message.value.length) + ' / 240 characters';
    preview.textContent = message.value.trim() || 'Your message will appear here.';
    const admins = audience.value === 'admins';
    title.textContent = 'Audience: ' + (admins ? 'Admins only' : 'Everyone');
    hint.textContent = 'This notification will be visible to ' + (admins ? 'admins only' : 'all users') + ' after sending.';
  }
  message.addEventListener('input',update); audience.addEventListener('change',update); update();
})();
