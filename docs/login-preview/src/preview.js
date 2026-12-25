import * as THREE from 'three';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { createStage } from './stage.js';
import { createRoom } from './room.js';
import { damp, reduced, wait } from './kit.js';

const $ = selector => document.querySelector(selector);
const words = {
  stage: { title: 'المسرح جاهز لك', lead: 'سجّل دخولك وخذ مكانك أمام الميكروفون.', button: 'اصعد إلى المسرح', busy: 'نجهّز الإضاءة…', bad: 'البريد الإلكتروني أو كلمة المرور غير صحيحة.', welcome: 'الأضواء عليك', welcomeSub: 'هنا تُفتح لوحة التحكم في الموقع' },
  room: { title: 'مقابلتك تبدأ من هنا', lead: 'سجّل دخولك لنفتح لك باب الغرفة.', button: 'افتح الباب', busy: 'نتحقق من بياناتك…', bad: 'البريد الإلكتروني أو كلمة المرور غير صحيحة.', welcome: 'تفضّل، مقعدك جاهز', welcomeSub: 'هنا تُفتح لوحة التحكم في الموقع' }
};
const form = $('#form'), email = $('#email'), pass = $('#pass'), status = $('.status'), go = $('.go');
const beam = $('#beam'), ink = beam.getContext('2d');
let idea = 'stage', act = null, run = 0, busy = false, outcome = 'ok';

try {
  await document.fonts.load('700 60px Readex', 'غرفة A').catch(() => {});
  const renderer = new THREE.WebGLRenderer({ canvas: $('#view'), antialias: true, powerPreference: 'high-performance' });
  renderer.shadowMap.enabled = true; renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  renderer.shadowMap.autoUpdate = false;
  renderer.toneMapping = THREE.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.05;
  const surroundings = new THREE.PMREMGenerator(renderer).fromScene(new RoomEnvironment(), .04).texture;
  const scenes = { stage: createStage(), room: createRoom() };
  Object.values(scenes).forEach(one => { one.scene.environment = surroundings; });

  const pointer = { x: 0, y: 0 }, soft = { x: 0, y: 0 };
  let aside = 1, quality = Math.min(devicePixelRatio, 1.5), slow = 0;
  addEventListener('pointermove', e => { pointer.x = e.clientX / innerWidth * 2 - 1; pointer.y = e.clientY / innerHeight * 2 - 1; });

  function resize() {
    renderer.setPixelRatio(quality); renderer.setSize(innerWidth, innerHeight, false);
    beam.width = innerWidth / 3; beam.height = innerHeight / 3;
  }
  addEventListener('resize', resize); resize();

  /* The spotlight that follows the field being typed in. */
  const spot = { x: 0, y: 0, w: 0, h: 0, power: 0 };
  function drawBeam(dt) {
    ink.clearRect(0, 0, beam.width, beam.height);
    const lit = $('.field.is-lit input'), box = lit?.getBoundingClientRect();
    if (box) {
      const fresh = spot.power < .03, speed = fresh ? 1000 : 9;
      spot.x = damp(spot.x, box.x + box.width / 2, speed, dt); spot.y = damp(spot.y, box.y + box.height / 2, speed, dt);
      spot.w = damp(spot.w, box.width * .56, speed, dt); spot.h = damp(spot.h, box.height * 1.05, speed, dt);
    }
    spot.power = damp(spot.power, box && idea === 'stage' && !busy ? 1 : 0, 7, dt);
    if (spot.power < .01) return;
    ink.save(); ink.filter = 'blur(4px)'; ink.scale(1 / 3, 1 / 3); ink.globalAlpha = spot.power * (innerWidth <= 800 ? .5 : 1);
    const from = { x: spot.x + innerWidth * .16, y: -40 };
    const light = ink.createLinearGradient(from.x, from.y, spot.x, spot.y);
    light.addColorStop(0, 'rgba(255,226,170,.62)'); light.addColorStop(1, 'rgba(255,214,150,.13)');
    ink.fillStyle = light; ink.beginPath(); ink.moveTo(from.x - 12, from.y); ink.lineTo(from.x + 12, from.y); ink.lineTo(spot.x + spot.w, spot.y); ink.lineTo(spot.x - spot.w, spot.y); ink.fill();
    ink.translate(spot.x, spot.y); ink.scale(spot.w * 1.12, spot.h);
    const pool = ink.createRadialGradient(0, 0, 0, 0, 0, 1); pool.addColorStop(0, 'rgba(255,214,150,.42)'); pool.addColorStop(.7, 'rgba(255,190,140,.2)'); pool.addColorStop(1, 'rgba(255,190,140,0)');
    ink.fillStyle = pool; ink.beginPath(); ink.arc(0, 0, 1, 0, 7); ink.fill(); ink.restore();
  }

  let last = performance.now(), fresh = 5;
  renderer.setAnimationLoop(now => {
    const real = (now - last) / 1000, dt = Math.min(real, .05); last = now;
    /* On a slow graphics card, lower the resolution instead of dropping frames. */
    if (real < .3) slow = damp(slow, real > .03 ? 1 : 0, 1, dt);
    if (slow > .8 && quality > .9) { quality = Math.max(.9, quality * .85); slow = 0; resize(); }
    soft.x = damp(soft.x, reduced ? 0 : pointer.x, 3, dt); soft.y = damp(soft.y, reduced ? 0 : pointer.y, 3, dt);
    aside = damp(aside, document.body.classList.contains('is-in') ? 0 : 1, 2.6, dt);
    const { camera, scene } = act, w = innerWidth, h = innerHeight, narrow = w <= 800;
    camera.aspect = w / h;
    camera.setViewOffset(w, h, narrow ? 0 : -w * .23 * aside, narrow ? h * .29 * aside : 0, w, h);
    renderer.shadowMap.needsUpdate = act.update(dt, soft) || fresh-- > 0; renderer.render(scene, camera); drawBeam(dt);
  });

  const filled = () => act.setFilled(/^\S+@\S+\.\S+$/.test(email.value), pass.value.length >= 4);
  function light(field) {
    document.querySelectorAll('.field').forEach(one => one.classList.toggle('is-lit', one === field));
    form.classList.toggle('has-focus', !!field); act.setFocus(field?.dataset.field || null);
  }
  form.addEventListener('focusin', e => light(e.target.closest('.field')));
  form.addEventListener('focusout', () => setTimeout(() => { if (!form.contains(document.activeElement)) light(null); }));
  form.addEventListener('input', () => { status.textContent = ''; act.key(); filled(); });

  function reset() {
    run++; busy = false; go.disabled = false; form.reset(); status.textContent = ''; light(null);
    document.activeElement?.blur?.(); document.body.classList.remove('is-in', 'is-welcome');
    $('[data-text=button]').textContent = words[idea].button; Object.values(scenes).forEach(one => one.reset());
  }
  function choose(name) {
    idea = name; act = scenes[name]; fresh = 5; document.body.dataset.idea = name; reset();
    document.querySelectorAll('[data-text]').forEach(one => { one.textContent = words[name][one.dataset.text]; });
    document.querySelectorAll('.tabs button').forEach(one => one.setAttribute('aria-pressed', one.dataset.idea === name));
  }

  async function submit() {
    if (busy) return;
    if (!email.value || !pass.value) { status.textContent = 'اكتب أي بريد وأي كلمة مرور للتجربة.'; return; }
    const mine = run; busy = true; go.disabled = true; status.textContent = ''; light(null); document.activeElement?.blur?.();
    $('[data-text=button]').textContent = words[idea].busy;
    await act.check(); if (mine !== run) return;
    if (outcome === 'bad') {
      status.textContent = words[idea].bad; $('[data-text=button]').textContent = words[idea].button;
      await act.fail(); if (mine !== run) return;
      busy = false; go.disabled = false; outcome = 'ok'; return;
    }
    document.body.classList.add('is-in');
    await act.succeed(); if (mine !== run) return;
    document.body.classList.add('is-welcome');
  }
  form.addEventListener('submit', e => { e.preventDefault(); submit(); });

  async function play(result) {
    reset(); outcome = result; const mine = run;
    await wait(900);
    for (const [input, text] of [[email, 'student@example.com'], [pass, 'practice']]) {
      if (mine !== run) return;
      light(input.closest('.field')); await wait(650);
      for (const letter of text) { if (mine !== run) return; input.value += letter; act.key(); filled(); await wait(62); }
      await wait(650);
    }
    if (mine === run) submit();
  }
  document.querySelector('.bar').addEventListener('click', e => {
    const button = e.target.closest('button'); if (!button) return;
    if (button.dataset.idea) { choose(button.dataset.idea); history.replaceState(null, '', '#' + button.dataset.idea); }
    else if (button.dataset.play === 'reset') { outcome = 'ok'; reset(); }
    else play(button.dataset.play);
  });
  choose(location.hash === '#room' ? 'room' : 'stage');
  document.documentElement.dataset.ready = '1';
} catch (problem) {
  console.error(problem); $('.notice').hidden = false;
}
