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

const signupRole = $('#s-role');
const signupGoal = $('#s-goal');

function updateSignupGoal() {
  const isJobSeeker = signupRole.value === 'job_seeker';
  $('#s-goal-field').hidden = !isJobSeeker;
  signupGoal.disabled = !isJobSeeker;
}

signupRole.addEventListener('change', updateSignupGoal);
updateSignupGoal();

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
  if (!validateForm(forms.login)) e.preventDefault();
});

forms.signup.addEventListener('submit', function (e) {
  if (!validateForm(forms.signup)) e.preventDefault();
});

forms.forgot.addEventListener('submit', function (e) {
  e.preventDefault();
  if (!validateForm(forms.forgot)) return;
  showToast('Email password reset is unavailable here.', 'info');
});

const authError = $('#auth-error');
if (authError) showToast(authError.dataset.message, 'info');
