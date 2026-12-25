const forms = { login: $('#form-login'), signup: $('#form-signup'), forgot: $('#form-forgot') };
const forgotDone = $('#forgot-done');
const tabs = $$('.auth__seg [role="tab"]');
const titles = { login: 'Log in', signup: 'Create an account', forgot: 'Reset your password' };

function setMode(mode) {
  if (!forms[mode]) mode = 'login';

  Object.keys(forms).forEach(function (name) { forms[name].hidden = (name !== mode); });
  forgotDone.hidden = true;
  tabs.forEach(function (tab) { tab.setAttribute('aria-selected', tab.dataset.mode === mode); });
  $('.auth__seg').hidden = (mode === 'forgot');       
  clearErrors(forms[mode]);
  document.title = titles[mode] + ' — SpeakUp ';
}


document.addEventListener('click', function (e) {
  const btn = e.target.closest('[data-mode]');
  if (btn) setMode(btn.dataset.mode);
});

setMode(new URLSearchParams(location.search).get('mode') || 'login');

/* Log in: choose the account type, then enter the email and password.
   The choice only picks the room; the account itself decides where the login leads. */
function showLogin(role, focus) {
  forms.login.dataset.role = role;
  $$('[data-login-step]', forms.login).forEach(function (part) { part.hidden = (part.dataset.loginStep === '2') !== !!role; });
  const card = role && $('.who[data-role="' + role + '"] strong', forms.login);
  if (card) $('#l-role').textContent = card.textContent;
  document.dispatchEvent(new Event('login-step'));
  if (!focus) return;
  const title = $$('h1', forms.login).find(function (one) { return !one.closest('[hidden]'); });
  title.focus({ preventScroll: true });
}

$$('.who', forms.login).forEach(function (card) {
  card.addEventListener('click', function () {
    sessionStorage.setItem('speakup-login-role', card.dataset.role);
    showLogin(card.dataset.role, true);
  });
});
$('[data-login-back]', forms.login).addEventListener('click', function () { clearErrors(forms.login); showLogin('', true); });
/* After a rejected plain form post the page reloads: go straight back to the fields. */
const lastRole = sessionStorage.getItem('speakup-login-role');
showLogin($('#auth-error') && $('.who[data-role="' + lastRole + '"]', forms.login) ? lastRole : '', false);

/* Sign up in three short steps: account type, details for that type, then the login itself.
   auth-motion.js listens to "signup-step" to prepare the room behind the door. */
const signup = { step: 1, role: '' };

function showStep(step, focus) {
  signup.step = step;
  $$('.signup-step', forms.signup).forEach(function (part) { part.hidden = Number(part.dataset.step) !== step; });
  $$('.signup-panel', forms.signup).forEach(function (panel) {
    panel.hidden = panel.dataset.for !== signup.role;
    $$('input, select', panel).forEach(function (el) { el.disabled = panel.hidden; });
  });
  updateJoining();
  $$('#signup-steps i').forEach(function (dot, index) { dot.classList.toggle('is-on', index < step); });
  $('#s-account-lead').textContent = signup.role === 'employer'
    ? 'This is you, not the company. You will log in with this email.' : 'You will log in with this email.';
  document.dispatchEvent(new CustomEvent('signup-step', { detail: { step: step, role: signup.role } }));
  if (!focus) return;
  const part = $('.signup-step[data-step="' + step + '"]', forms.signup);
  const target = $$('h1', part).find(function (title) { return !title.closest('[hidden]'); });
  if (target) target.focus({ preventScroll: true });
  $('#signup-status').textContent = 'Step ' + step + ' of 3';
}

/* An invited team member joins an existing company instead of creating a second one. */
function updateJoining() {
  const joining = $('#s-joining');
  const off = joining.disabled || joining.checked;
  $('#company-fields').hidden = joining.checked;
  $$('input, select', $('#company-fields')).forEach(function (el) { el.disabled = off; });
}

$$('.who', forms.signup).forEach(function (card) {
  card.addEventListener('click', function () {
    signup.role = card.dataset.role;
    forms.signup.elements.role.value = signup.role;
    $$('.who', forms.signup).forEach(function (one) { one.classList.toggle('is-on', one === card); });
    showStep(2, true);
  });
});
$$('[data-step-back]', forms.signup).forEach(function (back) {
  back.addEventListener('click', function () { clearErrors(forms.signup); showStep(signup.step - 1, true); });
});
$('#s-joining').addEventListener('change', updateJoining);

signup.role = forms.signup.dataset.role || '';
forms.signup.elements.role.value = signup.role;
showStep(signup.role ? 2 : 1, false);

$('#s-pass').addEventListener('input', function (e) {
  const pass = e.target.value;
  let level = 0;
  if (pass.length >= 8) level++;
  if (/[a-z]/.test(pass) && /[A-Z]/.test(pass)) level++;
  if (/\d/.test(pass)) level++;
  if (/[^A-Za-z0-9]/.test(pass) || pass.length >= 14) level++;
  if (!pass) level = 0;

  $('#strength').dataset.level = level;
  const messages = [
    'Use 8+ characters with letters and numbers.',
    'Weak. Add numbers or capital letters.',
    'Okay. A symbol or more length makes it stronger.',
    'Strong.',
    'Very strong.'
  ];
  $('#strength-label').textContent = pass ? messages[level] : messages[0];
});


forms.login.addEventListener('submit', function (e) {
  if (!forms.login.dataset.role || !validateForm(forms.login)) e.preventDefault();
});

forms.signup.addEventListener('submit', function (e) {
  if (!validateForm(forms.signup)) return e.preventDefault(); // checks the open step only
  if (signup.step === 3) return;
  e.preventDefault();
  showStep(signup.step + 1, true);
});

forms.forgot.addEventListener('submit', function (e) {
  if (!validateForm(forms.forgot)) e.preventDefault();
});

const authError = $('#auth-error');
if (authError) showToast(authError.dataset.message, 'info');
