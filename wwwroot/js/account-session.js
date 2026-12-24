const logoutForm = document.querySelector('#session-logout');
document.querySelectorAll('a').forEach(link => {
  if (link.textContent.trim() !== 'Log out') return;
  link.addEventListener('click', event => {
    event.preventDefault();
    logoutForm.requestSubmit();
  });
});
document.querySelectorAll('.user-menu__who strong, .user-chip__name').forEach(name => name.textContent = logoutForm.dataset.name);
document.querySelectorAll('.user-menu__who .muted').forEach(email => email.textContent = logoutForm.dataset.email);
const initials = logoutForm.dataset.name.trim().split(/\s+/).slice(0,2).map(name => name.charAt(0)).join('');
document.querySelectorAll('.user-chip .avatar').forEach(avatar => avatar.textContent = initials);
if (logoutForm.dataset.planPlus === 'true') {
  document.querySelectorAll('.user-chip').forEach(chip => {
    chip.classList.add('user-chip--plus');
    const badge = document.createElement('span');
    badge.className = 'user-chip__plus-badge';
    badge.textContent = 'PLUS';
    chip.insertBefore(badge, chip.querySelector('svg'));
    chip.setAttribute('aria-label', 'Account menu, Plus plan active');
  });
}

const notices = document.querySelector('#workspace-notifications');
const noticeList = document.querySelector('#notif-panel .notif__list');
if (notices && noticeList) {
  noticeList.replaceChildren(notices.content.cloneNode(true));
  const dot = document.querySelector('.notif-dot');
  if (dot) dot.hidden = notices.dataset.unread !== 'yes';
  document.querySelector('#notif-read')?.addEventListener('click', () => {
    const form = document.querySelector('#workspace-read-notifications');
    form.elements.returnUrl.value += location.hash;
    form.requestSubmit();
  }, { once: true });
}
