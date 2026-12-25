import * as THREE from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { damp, timeline, painted, planks, grain, timber, contact, halo, mesh, wait } from './kit.js';

const W = 3.1, H = 3.5; // door opening

export function createRoom() {
  const scene = new THREE.Scene();
  scene.background = new THREE.Color(0x0e0518);
  const camera = new THREE.PerspectiveCamera(40, 1, .05, 60);
  const time = timeline();
  const mat = (color, roughness = .8, metalness = 0, more = {}) => new THREE.MeshStandardMaterial({ color, roughness, metalness, envMapIntensity: .35, ...more });
  const box = (w, h, d, material, x, y, z, parent = scene, r = 0) => mesh(r ? new RoundedBoxGeometry(w, h, d, 4, r) : new THREE.BoxGeometry(w, h, d), material, x, y, z, parent);

  /* Corridor side. */
  const plaster = grain(512, 90, [3, 3]);
  const wall = mat(0x332c39, .94, 0, { bumpMap: plaster, bumpScale: .8 }), walnut = timber('#6b4632', '#1c0f0a'), wood1 = mat(0xffffff, .55, 0, { map: walnut, bumpMap: walnut, bumpScale: .6 }), trim = mat(0x1d1724, .6), metal = mat(0x1a1222, .38, .8), brass = mat(0xd9b26a, .28, 1, { envMapIntensity: .9 });
  box(7, 6, .3, wall, -(W / 2 + 3.5), 3, 0); box(7, 6, .3, wall, W / 2 + 3.5, 3, 0); box(W, 6 - H, .3, wall, 0, H + (6 - H) / 2, 0);
  for (const side of [-1, 1]) {
    /* Walnut slats on both sides of the door. */
    box(2.6, 6, .02, trim, side * (W / 2 + 1.72), 3, .16);
    for (let i = 0; i < 19; i++) box(.085, 6, .075, wood1, side * (W / 2 + .47 + i * .139), 3, .2);
    box(7, .14, .1, metal, side * (W / 2 + 3.5), .07, .21);
    contact(9, 1.1, side * (W / 2 + 3.4), .012, .3, .75, scene);
  }
  const floor = mesh(new THREE.PlaneGeometry(16, 12), mat(0x4a434f, .34, .05, { bumpMap: grain(512, 26, [6, 5]), bumpScale: .5, envMapIntensity: .3 }), 0, 0, 6, scene); floor.rotation.x = -Math.PI / 2;

  /* Light strip around the door: it is the door's voice. */
  const strip = new THREE.MeshBasicMaterial({ color: 0xffb648 });
  box(.18, H + .16, .1, metal, -W / 2 - .08, H / 2 + .08, .17); box(.18, H + .16, .1, metal, W / 2 + .08, H / 2 + .08, .17); box(W + .3, .18, .1, metal, 0, H + .08, .17);
  box(.022, H + .08, .02, strip, -W / 2 - .06, H / 2, .225); box(.022, H + .08, .02, strip, W / 2 + .06, H / 2, .225); box(W + .142, .022, .02, strip, 0, H + .04, .225);
  const stripLight = new THREE.PointLight(0xffb648, 5, 6, 1.6); stripLight.position.set(0, H + .1, .7); scene.add(stripLight);

  const sign = painted(1024, 256, (c, w, h) => {
    
    c.textAlign = 'center'; c.fillStyle = '#e9e1ee'; c.font = '600 88px Readex, Tahoma'; c.fillText('غرفة المقابلة', w / 2, 132);
    c.fillStyle = '#b9a6c4'; c.font = '400 34px Readex, Tahoma'; c.fillText('Interview Room', w / 2, 200);
  });
  mesh(new THREE.PlaneGeometry(1.9, .475), new THREE.MeshBasicMaterial({ map: sign, transparent: true }), 0, H + .56, .2, scene).castShadow = false;

  /* Double glass door. */
  const glass = new THREE.MeshPhysicalMaterial({ color: 0xc9d2d8, transparent: true, opacity: .07, roughness: .04, metalness: 0, envMapIntensity: .5, depthWrite: false, side: THREE.DoubleSide });
  const frost = new THREE.MeshStandardMaterial({ color: 0xcfcbd6, transparent: true, opacity: .2, roughness: 1, envMapIntensity: 0, depthWrite: false, side: THREE.DoubleSide });
  const leaves = [-1, 1].map(side => {
    const hinge = new THREE.Group(); hinge.position.set(side * W / 2, 0, 0); scene.add(hinge);
    const w = W / 2 - .012, mid = -side * w / 2, bar = .075;
    box(bar, H, .07, metal, -side * bar / 2, H / 2, 0, hinge); box(bar, H, .07, metal, -side * (w - bar / 2), H / 2, 0, hinge);
    box(w, bar, .07, metal, mid, H - bar / 2, 0, hinge); box(w, .16, .07, metal, mid, .08, 0, hinge);
    mesh(new THREE.PlaneGeometry(w - .14, H - .2), glass, mid, H / 2, 0, hinge).castShadow = false;
    const band = mesh(new THREE.PlaneGeometry(w - .14, .62), frost, mid, 1.32, .012, hinge); band.castShadow = false;
    for (let i = 0; i < 3; i++) mesh(new THREE.PlaneGeometry(w - .14, .035), frost, mid, 1.74 + i * .1, .012, hinge).castShadow = false;
    const pull = mesh(new THREE.CylinderGeometry(.026, .026, 1.15, 20), brass, -side * (w - .2), 1.55, .11, hinge); pull.castShadow = false;
    for (const y of [1.08, 2.02]) { const pin = mesh(new THREE.CylinderGeometry(.018, .018, .11, 12), brass, -side * (w - .2), y, .055, hinge); pin.rotation.x = Math.PI / 2; }
    return hinge;
  });

  /* The interview room. */
  const inner = mat(0x58505c, .95, 0, { bumpMap: plaster, bumpScale: .8 }), depth = 8.4, half = 4.1;
  const oakFloor = planks('#7d5b43', '#1d120d', [3, 3]);
  const wood = mesh(new THREE.PlaneGeometry(half * 2, depth), mat(0xffffff, .42, 0, { map: oakFloor, bumpMap: oakFloor, bumpScale: 1, envMapIntensity: .35 }), 0, .004, -depth / 2, scene); wood.rotation.x = -Math.PI / 2;
  box(.1, 4, depth, inner, -half, 2, -depth / 2); box(.1, 4, depth, inner, half, 2, -depth / 2);
  box(half * 2, .1, depth, mat(0x4b4452, 1), 0, 4, -depth / 2);
  for (const side of [-1, 1]) {
    for (let i = 0; i < 40; i++) box(.07, 3.9, .1, wood1, side * (half - .1), 1.95, -.6 - i * .19);
    contact(1.5, depth * 1.2, side * half, .012, -depth / 2, .8, scene);
  }
  contact(half * 2.4, 1.6, 0, .012, -depth, .8, scene);

  /* The city outside is out of focus, the way a camera focused on the table would see it. */
  const sharp = document.createElement('canvas'); sharp.width = 1600; sharp.height = 800;
  { const c = sharp.getContext('2d'), w = 1600, h = 800, sky = c.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, '#0b1024'); sky.addColorStop(.55, '#2b2547'); sky.addColorStop(.85, '#8a5a68'); sky.addColorStop(1, '#c98a6c'); c.fillStyle = sky; c.fillRect(0, 0, w, h);
    for (const [tone, low, wide] of [['#332d4c', .52, 110], ['#1d1a30', .68, 90], ['#100e1c', .86, 130]])
      for (let x = -20; x < w;) {
        const bw = wide * (.6 + Math.random() * .8), top = h * low - Math.random() * h * .3; c.fillStyle = tone; c.fillRect(x, top, bw, h);
        for (let yy = top + 12; yy < h; yy += 17) for (let xx = x + 8; xx < x + bw - 10; xx += 14) if (Math.random() > .74) { c.fillStyle = `hsla(${Math.random() > .82 ? 215 : 34},${70 + Math.random() * 25}%,${62 + Math.random() * 22}%,${.4 + Math.random() * .6})`; c.fillRect(xx, yy, 8, 8); }
        x += bw + 3;
      } }
  const city = painted(1600, 800, c => { c.filter = 'blur(7px)'; c.drawImage(sharp, -16, -16, 1632, 832); c.globalCompositeOperation = 'lighter';
    c.filter = 'blur(1.5px)'; for (let i = 0; i < 150; i++) { c.fillStyle = `hsla(${Math.random() > .75 ? 205 : 30},90%,68%,${.1 + Math.random() * .22})`; c.beginPath(); c.arc(Math.random() * 1600, 380 + Math.random() * 400, 6 + Math.random() * 13, 0, 7); c.fill(); } });
  const view = new THREE.MeshBasicMaterial({ map: city });
  box(half * 2, 4, .1, inner, 0, 2, -depth);
  mesh(new THREE.PlaneGeometry(6, 2.5), view, 0, 2.2, -depth + .07, scene).castShadow = false;
  for (const x of [-3, 0, 3]) box(.05, 2.6, .1, metal, x, 2.2, -depth + .1);
  for (const y of [.95, 3.45]) box(6.07, .07, .1, metal, 0, y, -depth + .1);

  const oak = mat(0xffffff, .32, 0, { map: timber('#5a3a29', '#160b07'), envMapIntensity: .5 }), hide = grain(256, 70, [3, 3]);
  const cream = mat(0x3c3740, .5, 0, { bumpMap: hide, bumpScale: .5 }), plum = mat(0x33203f, .5, 0, { bumpMap: hide, bumpScale: .5 });
  const tableZ = -5;
  box(3, .08, 1.25, oak, 0, .8, tableZ, scene, .035);
  for (const x of [-1.25, 1.25]) box(.09, .78, .95, metal, x, .39, tableZ);
  const chair = (x, z, turn, material) => {
    const seat = new THREE.Group(); seat.position.set(x, 0, z); seat.rotation.y = turn; scene.add(seat);
    box(.6, .11, .56, material, 0, .5, .02, seat, .05);
    /* The back is one bent, padded panel. */
    const bent = new RoundedBoxGeometry(.6, .72, .085, 10, .04), at = bent.attributes.position;
    for (let i = 0; i < at.count; i++) at.setZ(i, at.getZ(i) + at.getX(i) ** 2 * .75 + Math.sin((at.getY(i) + .36) * 4) * .025);
    bent.computeVertexNormals();
    const rest = mesh(bent, material, 0, .95, -.28, seat); rest.rotation.x = -.14;
    for (const side of [-1, 1]) { box(.055, .035, .36, trim, side * .33, .72, 0, seat, .015); box(.03, .24, .035, metal, side * .33, .6, .05, seat); }
    mesh(new THREE.CylinderGeometry(.03, .03, .38, 16), metal, 0, .27, 0, seat);
    for (let i = 0; i < 5; i++) { const foot = box(.05, .03, .32, metal, 0, .07, 0, seat, .01); foot.rotation.y = i * Math.PI * .4; foot.translateZ(.16); const roll = mesh(new THREE.SphereGeometry(.032, 14, 10), trim, 0, .034, 0, seat); roll.rotation.y = i * Math.PI * .4; roll.translateZ(.31); }
    contact(1.05, 1.05, x, .014, z, .75, scene);
  };
  contact(3.5, 1.9, 0, .013, tableZ, .5, scene);
  chair(-.72, tableZ - 1, .1, cream); chair(.72, tableZ - 1, -.1, cream); chair(0, tableZ + 1.15, Math.PI, plum);

  /* On the table: laptop, papers, water. */
  const laptop = new THREE.Group(); laptop.position.set(-.72, .845, tableZ - .2); laptop.rotation.y = Math.PI + .12; scene.add(laptop);
  box(.5, .02, .34, mat(0xb9b2c6, .3, .8), 0, .01, 0, laptop); const lid = box(.5, .33, .015, mat(0xb9b2c6, .3, .8), 0, .17, -.2, laptop); lid.rotation.x = -.25;
  for (const [x, turn] of [[.62, .1], [.7, -.06]]) { const page = box(.27, .006, .37, mat(0xb9b3b8, .95), x, .846, tableZ - .15); page.rotation.y = turn; }
  mesh(new THREE.CylinderGeometry(.045, .038, .15, 24), new THREE.MeshPhysicalMaterial({ color: 0xd9ecff, transparent: true, opacity: .4, roughness: .05 }), .15, .915, tableZ + .2, scene).castShadow = false;

  /* Plants in the corners. */
  const leaf = mat(0x2f4f38, .6, 0, { side: THREE.DoubleSide }), leafShape = new THREE.SphereGeometry(.5, 12, 8); leafShape.scale(.2, 1, .05); leafShape.translate(0, .5, 0);
  for (const x of [-3.2, 3.2]) {
    mesh(new THREE.CylinderGeometry(.27, .2, .5, 32), trim, x, .25, -7.3, scene);
    for (let i = 0; i < 13; i++) { const one = mesh(leafShape, leaf, x, .45, -7.3, scene); one.rotation.set(0, i * 2.4, 0); one.rotateX(.15 + (i % 5) * .16); one.scale.setScalar(.95 + (i % 3) * .18); }
  }

  /* Lights: the lamp answers the email, the cove lights and the city answer the password. */
  const shade = mat(0x15121a, .42, .6, { side: THREE.DoubleSide });
  const bulbs = new THREE.MeshBasicMaterial({ color: 0x000000 });
  for (const x of [-.75, .75]) {
    mesh(new THREE.CylinderGeometry(.008, .008, 1.35, 8), metal, x, 3.3, tableZ, scene).castShadow = false;
    mesh(new THREE.SphereGeometry(.25, 40, 20, 0, Math.PI * 2, 0, Math.PI / 2), shade, x, 2.58, tableZ, scene).castShadow = false;
    mesh(new THREE.SphereGeometry(.062, 28, 20), bulbs, x, 2.6, tableZ, scene).castShadow = false;
  }
  const glows = [-.75, .75].map(x => halo(1.5, 0xffc98a, x, 2.57, tableZ + .1, scene));
  const lamp = new THREE.SpotLight(0xffd7a0, 0, 12, 1.15, .7, 1.2); lamp.position.set(0, 3.6, tableZ + .1); lamp.target.position.set(0, 0, tableZ); lamp.castShadow = true; lamp.shadow.mapSize.set(2048, 2048); lamp.shadow.radius = 4; lamp.shadow.bias = -.0005; scene.add(lamp, lamp.target);
  const lampFill = new THREE.PointLight(0xffcf98, 0, 9, 1.4); lampFill.position.set(0, 2.3, tableZ + .5); scene.add(lampFill);
  const cove = new THREE.MeshBasicMaterial({ color: 0x000000 });
  for (const side of [-1, 1]) box(.05, .05, depth - .4, cove, side * (half - .2), 3.86, -depth / 2);
  box(half * 2 - .4, .05, .05, cove, 0, 3.86, -depth + .2);
  const coves = [-1, 1].map(side => { const light = new THREE.PointLight(0xe2d2ff, 0, 11, 1.3); light.position.set(side * 3.3, 3.3, -4); scene.add(light); return light; });

  scene.add(new THREE.HemisphereLight(0xcfc4e6, 0x2a2024, .34));
  const hall = new THREE.SpotLight(0xffe6cf, 75, 16, .7, 1, 1.2); hall.position.set(0, 6.4, 5); hall.target.position.set(0, 2, 0); scene.add(hall, hall.target);

  const tones = { idle: new THREE.Color(0xffb648), bad: new THREE.Color(0xff1a2c), good: new THREE.Color(0x3df0a0), check: new THREE.Color(0xc58bff) }, tone = tones.idle.clone();
  let mood = 'idle', filled = [false, false], levels = [0, 0], open = 0, walk = 0, rattle = 0, clock = 0, pulse = 0;

  return {
    scene, camera,
    setFocus() {},
    setFilled(email, pass) { filled = [email, pass]; },
    key() { pulse = 1; },
    async check() { mood = 'check'; await wait(1400); },
    async fail() { mood = 'bad'; rattle = 1; await wait(1500); mood = 'idle'; },
    async succeed() {
      mood = 'good'; filled = [true, true]; await wait(500);
      time.run(1.9, t => { open = t; });
      await wait(450);
      await time.run(3.3, t => { walk = t; });
    },
    reset() { time.clear(); mood = 'idle'; filled = [false, false]; open = walk = rattle = 0; },
    update(dt, pointer) {
      clock += dt; time.tick(dt); pulse = damp(pulse, 0, 6, dt); rattle = damp(rattle, 0, 3, dt);
      const dim = mood === 'bad' ? .25 : 1;
      levels = levels.map((now, i) => damp(now, (filled[i] ? 1 : 0) * dim, 3.2, dt));
      const warm = levels[0] + pulse * .07;
      lamp.intensity = warm * 46; lampFill.intensity = warm * 3.2;
      bulbs.color.setRGB(1, .84, .6).multiplyScalar(.05 + warm);
      glows.forEach(glow => { glow.material.opacity = warm * .62; });
      coves.forEach(light => { light.intensity = levels[1] * 5; });
      cove.color.setRGB(.86, .74, 1).multiplyScalar(.04 + levels[1] * .95);
      view.color.setScalar(.2 + levels[1] * .8);
      tone.lerp(tones[mood], 1 - Math.exp(-9 * dt));
      const beat = mood === 'check' ? .55 + .45 * Math.sin(clock * 9) : mood === 'idle' ? .82 + .12 * Math.sin(clock * 1.6) : 1;
      strip.color.copy(tone).multiplyScalar(beat); stripLight.color.copy(tone); stripLight.intensity = 3 * beat;
      const shake = Math.sin(clock * 48) * .022 * rattle;
      leaves[0].rotation.y = open * 1.72 + Math.max(0, shake); leaves[1].rotation.y = -open * 1.72 - Math.max(0, -shake);
      const tall = camera.aspect < .8, z = (tall ? 10.4 : 7.9), free = 1 - walk;
      camera.position.set(pointer.x * .35 * (free * .8 + .2), 1.95 - pointer.y * .12 * free - walk * .2 + Math.sin(walk * Math.PI * 5) * .018 * Math.sin(walk * Math.PI), z + (-1.55 - z) * walk);
      camera.lookAt(0, 2.12 - walk * .78, z - 8 + (-1.55 - z) * walk);
      return rattle > .02 || (open > 0 && open < 1);
    }
  };
}
