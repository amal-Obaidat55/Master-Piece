/* Login page motion: the interview room answers the form, and the side panel changes place for sign up.
   The form keeps working when the room cannot be drawn (no WebGL, script blocked, slow connection). */
(function () {
  const page = document.querySelector('.auth');
  if (!page) return;

  const side = page.querySelector('.auth__side');
  const main = page.querySelector('.auth__main');
  const login = document.querySelector('#form-login');
  const signup = document.querySelector('#form-signup');
  const buttons = [...page.querySelectorAll('#form-login [type="submit"], #form-signup [type="submit"]')];
  let step = signupState();
  const reduced = matchMedia('(prefers-reduced-motion: reduce)');
  const narrow = matchMedia('(max-width: 768px)');
  const wait = ms => new Promise(done => setTimeout(done, ms));
  const room = () => window.SpeakUpRoom;
  let busy = false;

  function signupState() {
    const open = signup.querySelector('.signup-step:not([hidden])');
    return { step: Number(open?.dataset.step || 1), role: signup.elements.role.value };
  }

  /* Log in: the furnished place of the chosen account. A valid email lights the lamps, a password lights the rest of the room.
     Sign up: every answer brings in a piece of the place behind the door, and the lights come on last. */
  function progress() {
    if (!room()) return;
    if (signup.hidden) {
      room().stage(login.dataset.role || 'pick', true);
      const email = login.elements.email, password = login.elements.password;
      return room().fill(!!email.value && email.validity.valid, password.value.length >= 4);
    }
    room().stage(step.step === 1 ? 'pick' : step.role);
    if (step.step === 1) return;
    const answers = {}, value = name => signup.elements[name]?.value.trim() ?? '';
    let ready = true;
    for (const field of signup.querySelectorAll('.signup-step:not([data-step="1"]) :is(input, select)')) {
      if (field.disabled) continue;
      const given = field.type === 'checkbox' ? field.checked : !!field.value.trim() && field.validity.valid;
      if (field.required && !given) ready = false;
      answers[field.name] = given ? 1 : 0;
    }
    if (answers.companySize) answers.companySize = signup.elements.companySize.selectedIndex;
    if (answers.experience) answers.experience = Math.min(6, 1 + Math.floor(Number(value('experience')) / 2));
    /* What was skipped on step 2 still belongs to the finished place. */
    if (step.step === 3) for (const name of ['desiredRole', 'goal', 'companyName', 'companyEmail', 'industry', 'companySize', 'organization']) answers[name] ||= 1;
    const joining = signup.elements.joiningTeam.checked;
    if (joining) answers.companyName = 0;
    room().name(step.role === 'employer' && !joining ? value('companyName') : '');
    room().furnish(answers, ready);
  }
  document.addEventListener('login-step', progress);
  document.addEventListener('signup-step', event => { step = event.detail; progress(); });
  page.addEventListener('input', () => { room()?.key(); progress(); });
  page.addEventListener('change', progress); // browsers fill saved logins without typing
  document.addEventListener('speakup-room-ready', () => {
    progress();
    setTimeout(progress, 600);
    if (document.querySelector('#auth-error')) room().fail();
    if (busy) room().check();
  });

  /* Sign up: slide the two halves past each other. */
  function arrange(animate) {
    const swapped = !document.querySelector('#form-signup').hidden;
    if (page.classList.contains('auth--swapped') === swapped) return;
    const before = [side, main].map(part => part.getBoundingClientRect().left);
    page.classList.toggle('auth--swapped', swapped);
    if (!animate || narrow.matches || reduced.matches) return;
    [side, main].forEach((part, index) => {
      const shift = before[index] - part.getBoundingClientRect().left;
      part.animate([{ transform: `translateX(${shift}px)` }, { transform: 'translateX(0)' }],
        { duration: 650, easing: 'cubic-bezier(.7,0,.2,1)' });
    });
  }
  document.addEventListener('click', event => {
    if (!event.target.closest('[data-mode]')) return;
    arrange(true);
    progress();
  });
  arrange(false);

  /* Signing in: walk through the door, then open the page. A click or a key skips the walk. */
  const curtain = document.createElement('div');
  curtain.className = 'auth__curtain';
  document.body.append(curtain);

  async function enter(address, role, welcome) {
    if (room() && !reduced.matches && !document.hidden) {
      const skip = new Promise(done => ['pointerdown', 'keydown'].forEach(name => addEventListener(name, done, { once: true })));
      document.activeElement?.blur();
      await Promise.race([room().enter(role, welcome), skip, wait(welcome ? 9000 : 5000)]);
      curtain.classList.add('is-on');
      await wait(300);
    }
    location.assign(address);
  }

  /* A company or expert that no admin approved yet: stop at the closed door and say so. */
  async function hold(scene) {
    const place = room(), note = document.createElement('dialog');
    note.className = 'auth__wait';
    note.setAttribute('translate', 'no');
    note.setAttribute('aria-labelledby', 'auth-wait-title');
    note.setAttribute('aria-describedby', 'auth-wait-text');
    const title = document.createElement('h2'), text = document.createElement('p'), back = document.createElement('button');
    title.id = 'auth-wait-title'; title.textContent = scene.title;
    text.id = 'auth-wait-text'; text.textContent = scene.message;
    back.type = 'button'; back.className = 'btn btn--primary btn--block'; back.textContent = scene.close;
    back.addEventListener('click', () => note.close());
    note.append(title, text, back);
    document.body.append(note);
    document.activeElement?.blur();
    place.wait(scene.role);
    if (!reduced.matches) await wait(1900); // the guard takes his place first
    note.showModal();
    await new Promise(done => note.addEventListener('close', done, { once: true }));
    note.remove();
    return place;
  }

  function refuse(message) {
    busy = false;
    buttons.forEach(one => { one.disabled = false; });
    room()?.fail();
    showToast(message, 'info');
  }

  async function send(event) {
    const form = event.currentTarget;
    if (event.defaultPrevented || !window.fetch) return; // the form is incomplete, or sign up has another step
    event.preventDefault();
    if (busy) return;
    busy = true;
    buttons.forEach(one => { one.disabled = true; });
    room()?.check();
    try {
      const response = await fetch(form.action, {
        method: 'POST', body: new FormData(form), credentials: 'same-origin',
        headers: { 'X-Speakup-Login': '1' }
      });
      if (response.status === 429) return refuse('Too many attempts. Try again in a few minutes.');
      const answer = await response.json();
      if (answer.waiting && room()) {
        const place = await hold(answer.waiting);
        if (answer.redirect) return location.assign(answer.redirect);
        busy = false;
        buttons.forEach(one => { one.disabled = false; });
        place.leave();
        progress();
      }
      else if (answer.error) refuse(answer.error);
      else if (answer.plain) location.assign(answer.redirect);
      else if (answer.redirect) await enter(answer.redirect, answer.role, answer.welcome);
      else form.submit();
    } catch (problem) {
      form.submit(); // fall back to the normal form post
    }
  }
  login.addEventListener('submit', send);
  signup.addEventListener('submit', send);

  /* Coming back with the browser's Back button: the door is closed again. */
  addEventListener('pageshow', event => {
    if (!event.persisted) return;
    busy = false;
    buttons.forEach(one => { one.disabled = false; });
    curtain.classList.remove('is-on');
    room()?.leave();
    progress();
  });
})();
