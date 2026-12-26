/* What waits behind the glass door next to the login and sign-up forms: a live 3D scene.
   Log in shows the interview room. Sign up shows a place that fits the account type, and each
   answer brings in one piece of its furniture (a piece is keyed by the name of its form field).
   auth-motion.js tells it what the form is doing through window.SpeakUpRoom. */
import * as THREE from 'three';
import { RoundedBoxGeometry } from './../lib/three/RoundedBoxGeometry.js';
import { RoomEnvironment } from './../lib/three/RoomEnvironment.js';
import { createGuard } from './auth-guard-glb.js?v=1';

const arabic = document.documentElement.lang.startsWith('ar');
const face = "'Readex Pro Arabic', 'Readex Pro', Tahoma, sans-serif";


const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
const damp = (now, goal, speed, dt) => now + (goal - now) * (1 - Math.exp(-speed * dt));
const ease = t => t < .5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
const wait = ms => new Promise(done => setTimeout(done, ms));

/* Small timeline driven by the render loop, so motion never runs ahead of the picture. */
function timeline() {
  const jobs = new Set();
  return {
    run(seconds, step, curve = ease) {
      return new Promise(done => jobs.add({ t: 0, seconds: reduced ? .01 : seconds, step, curve, done }));
    },
    tick(dt) {
      for (const job of [...jobs]) {
        job.t = Math.min(1, job.t + dt / job.seconds);
        job.step(job.curve(job.t));
        if (job.t === 1) { jobs.delete(job); job.done(); }
      }
    },
    clear() { jobs.clear(); }
  };
}

function painted(width, height, draw, repeat) {
  const canvas = document.createElement('canvas');
  canvas.width = width; canvas.height = height;
  draw(canvas.getContext('2d'), width, height);
  const texture = new THREE.CanvasTexture(canvas);
  texture.colorSpace = THREE.SRGBColorSpace;
  texture.anisotropy = 8;
  if (repeat) { texture.wrapS = texture.wrapT = THREE.RepeatWrapping; texture.repeat.set(...repeat); }
  return texture;
}

/* Fine unevenness, so walls and cloth do not look like plastic. */
function grain(size, contrast, repeat) {
  const texture = painted(size, size, (c, w, h) => {
    const image = c.createImageData(w, h);
    for (let i = 0; i < w * h; i++) { const v = 128 + (Math.random() - .5) * contrast; image.data.set([v, v, v, 255], i * 4); }
    c.putImageData(image, 0, 0); c.globalAlpha = .5; c.drawImage(c.canvas, 0, 0, w / 5, h / 5, 0, 0, w, h);
  }, repeat);
  texture.colorSpace = THREE.NoColorSpace;
  return texture;
}

function planks(base, dark, repeat) {
  return painted(1024, 1024, (c, w, h) => {
    const rows = 8, tall = h / rows;
    for (let r = 0; r < rows; r++) {
      let x = -((r * 311) % 400);
      while (x < w) {
        const long = 420 + ((r * 97 + x * 3) % 160 + 160) % 160;
        c.fillStyle = base; c.fillRect(x, r * tall, long, tall);
        c.fillStyle = `rgba(0,0,0,${.05 + Math.random() * .2})`; c.fillRect(x, r * tall, long, tall);
        for (let i = 0; i < 26; i++) {
          c.strokeStyle = `rgba(${Math.random() > .5 ? '255,235,255' : '0,0,0'},${Math.random() * .06})`;
          const y = r * tall + Math.random() * tall;
          c.beginPath(); c.moveTo(x, y); c.bezierCurveTo(x + long * .3, y + 5, x + long * .6, y - 5, x + long, y); c.stroke();
        }
        c.fillStyle = dark; c.fillRect(x, r * tall, 2, tall);
        x += long;
      }
      c.fillStyle = dark; c.fillRect(0, r * tall, w, 2.5);
    }
  }, repeat);
}

/* Soft contact shadow, the darkening you see where things touch the floor or a corner. */
let smudge;
function contact(w, d, x, y, z, strength, parent, turn = [-Math.PI / 2, 0, 0]) {
  smudge ||= painted(128, 128, c => { const g = c.createRadialGradient(64, 64, 4, 64, 64, 64); g.addColorStop(0, '#000'); g.addColorStop(.45, '#000a'); g.addColorStop(1, '#0000'); c.fillStyle = g; c.fillRect(0, 0, 128, 128); });
  const patch = new THREE.Mesh(new THREE.PlaneGeometry(w, d), new THREE.MeshBasicMaterial({ map: smudge, transparent: true, opacity: strength, depthWrite: false }));
  patch.position.set(x, y, z); patch.rotation.set(...turn); patch.renderOrder = 1; parent.add(patch);
}

/* The bloom a camera sees around a lamp. */
let flare;
function halo(size, color, x, y, z, parent) {
  flare ||= painted(128, 128, c => { const g = c.createRadialGradient(64, 64, 0, 64, 64, 64); g.addColorStop(0, '#fff'); g.addColorStop(.18, '#fff6'); g.addColorStop(.5, '#fff1'); g.addColorStop(1, '#fff0'); c.fillStyle = g; c.fillRect(0, 0, 128, 128); });
  const glow = new THREE.Sprite(new THREE.SpriteMaterial({ map: flare, color, transparent: true, opacity: 0, depthWrite: false, blending: THREE.AdditiveBlending }));
  glow.scale.setScalar(size); glow.position.set(x, y, z); parent.add(glow);
  return glow;
}

function timber(light, dark) {
  return painted(256, 1024, (c, w, h) => {
    c.fillStyle = light; c.fillRect(0, 0, w, h);
    for (let i = 0; i < 230; i++) {
      const x = Math.random() * w; c.strokeStyle = dark; c.globalAlpha = Math.random() * .2; c.lineWidth = .5 + Math.random() * 2.4;
      c.beginPath(); c.moveTo(x, 0); c.bezierCurveTo(x + 12 * Math.random(), h * .3, x - 14 * Math.random(), h * .6, x + 6, h); c.stroke();
    }
  }, [1, 1]);
}

function mesh(geometry, material, x = 0, y = 0, z = 0, parent) {
  const item = new THREE.Mesh(geometry, material);
  item.position.set(x, y, z);
  item.castShadow = item.receiveShadow = true;
  parent?.add(item);
  return item;
}


/* One mesh per material, so a furnished room stays light on weak graphics cards. */
function fuse(group) {
  group.updateMatrixWorld(true);
  const back = group.matrixWorld.clone().invert(), parts = new Map();
  group.traverse(item => {
    if (!item.isMesh || item.material.transparent) return;
    const key = item.material.uuid + item.castShadow;
    if (!parts.has(key)) parts.set(key, []);
    parts.get(key).push(item);
  });
  for (const items of parts.values()) {
    if (items.length < 2) continue;
    const pieces = items.map(item => {
      const flat = item.geometry.index ? item.geometry.toNonIndexed() : item.geometry.clone();
      return flat.applyMatrix4(new THREE.Matrix4().multiplyMatrices(back, item.matrixWorld));
    });
    const whole = new THREE.BufferGeometry();
    for (const [name, size] of [['position', 3], ['normal', 3], ['uv', 2]]) {
      const data = new Float32Array(pieces.reduce((sum, one) => sum + one.attributes[name].array.length, 0));
      let at = 0;
      for (const one of pieces) { data.set(one.attributes[name].array, at); at += one.attributes[name].array.length; }
      whole.setAttribute(name, new THREE.BufferAttribute(data, size));
    }
    pieces.forEach(one => one.dispose());
    items.forEach(item => item.removeFromParent());
    mesh(whole, items[0].material, 0, 0, 0, group).castShadow = items[0].castShadow;
  }
  return group;
}

/* A sign whose words can change. */
function board(width, height, draw) {
  const texture = painted(width, height, () => {}), c = texture.image.getContext('2d');
  return { texture, write(...words) { c.clearRect(0, 0, width, height); c.textAlign = 'center'; draw(c, width, height, ...words); texture.needsUpdate = true; } };
}
function fitted(c, text, weight, size, width) {
  c.font = `${weight} ${size}px ${face}`;
  const wide = c.measureText(text).width;
  if (wide > width) c.font = `${weight} ${Math.max(30, size * width / wide)}px ${face}`;
}

const W = 3.1, H = 3.5; // door opening
const signs = {
  login: ['غرفة المقابلة', 'Interview Room'], pick: ['أهلاً بك', 'Welcome'],
  job_seeker: ['غرفة المقابلة', 'Interview Room'], employer: ['مقر الشركة', 'Company Office'], expert: ['مكتب الخبير', 'Expert Office']
};

function createRoom() {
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

  const sign = board(1024, 256, (c, w, h, big, small) => {
    c.fillStyle = '#e9e1ee'; fitted(c, big, 600, 88, w - 40); c.fillText(big, w / 2, 132);
    c.fillStyle = '#b9a6c4'; fitted(c, small, 400, 36, w - 40); c.fillText(small, w / 2, 200);
  });
  mesh(new THREE.PlaneGeometry(1.9, .475), new THREE.MeshBasicMaterial({ map: sign.texture, transparent: true }), 0, H + .56, .2, scene).castShadow = false;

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

  /* Privacy glass: it turns milky while the place behind the door changes. */
  const veil = new THREE.MeshStandardMaterial({ color: 0x575062, emissive: 0x2b2534, transparent: true, opacity: 0, roughness: 1, envMapIntensity: .2, depthWrite: false });
  const milk = mesh(new THREE.PlaneGeometry(W, H), veil, 0, H / 2, -.05, scene); milk.castShadow = false; milk.visible = false; milk.renderOrder = 3;

  /* The empty place behind the door: floor, walls, ceiling. */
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
  const windows = new THREE.Group(); scene.add(windows);
  mesh(new THREE.PlaneGeometry(6, 2.5), view, 0, 2.2, -depth + .07, windows).castShadow = false;
  for (const x of [-3, 0, 3]) box(.05, 2.6, .1, metal, x, 2.2, -depth + .1, windows);
  for (const y of [.95, 3.45]) box(6.07, .07, .1, metal, 0, y, -depth + .1, windows);

  const oak = mat(0xffffff, .32, 0, { map: timber('#5a3a29', '#160b07'), envMapIntensity: .5 }), hide = grain(256, 70, [3, 3]);
  const cream = mat(0x3c3740, .5, 0, { bumpMap: hide, bumpScale: .5 }), plum = mat(0x33203f, .5, 0, { bumpMap: hide, bumpScale: .5 });
  const tableZ = -5;
  const steel = mat(0xb9b2c6, .3, .8), paper = mat(0xb9b3b8, .95), bulbs = new THREE.MeshBasicMaterial({ color: 0x000000 }), shade = mat(0x15121a, .42, .6, { side: THREE.DoubleSide });
  const water = new THREE.MeshPhysicalMaterial({ color: 0xd9ecff, transparent: true, opacity: .4, roughness: .05 });
  const glows = [];

  const chairs = new Map();
  const chair = (parent, x, z, turn, material) => {
    if (!chairs.has(material)) chairs.set(material, fuse(makeChair(material)));
    const seat = chairs.get(material).clone(); seat.position.set(x, 0, z); seat.rotation.y = turn; parent.add(seat);
  };
  const makeChair = material => {
    const seat = new THREE.Group();
    box(.6, .11, .56, material, 0, .5, .02, seat, .05);
    /* The back is one bent, padded panel. */
    const bent = new RoundedBoxGeometry(.6, .72, .085, 10, .04), at = bent.attributes.position;
    for (let i = 0; i < at.count; i++) at.setZ(i, at.getZ(i) + at.getX(i) ** 2 * .75 + Math.sin((at.getY(i) + .36) * 4) * .025);
    bent.computeVertexNormals();
    const rest = mesh(bent, material, 0, .95, -.28, seat); rest.rotation.x = -.14;
    for (const side of [-1, 1]) { box(.055, .035, .36, trim, side * .33, .72, 0, seat, .015); box(.03, .24, .035, metal, side * .33, .6, .05, seat); }
    mesh(new THREE.CylinderGeometry(.03, .03, .38, 16), metal, 0, .27, 0, seat);
    for (let i = 0; i < 5; i++) { const foot = box(.05, .03, .32, metal, 0, .07, 0, seat, .01); foot.rotation.y = i * Math.PI * .4; foot.translateZ(.16); const roll = mesh(new THREE.SphereGeometry(.032, 14, 10), trim, 0, .034, 0, seat); roll.rotation.y = i * Math.PI * .4; roll.translateZ(.31); }
    contact(1.05, 1.05, 0, .014, 0, .75, seat);
    return seat;
  };
  const leaf = mat(0x2f4f38, .6, 0, { side: THREE.DoubleSide }), leafShape = new THREE.SphereGeometry(.5, 12, 8); leafShape.scale(.2, 1, .05); leafShape.translate(0, .5, 0);
  const plant = (parent, x, z) => {
    mesh(new THREE.CylinderGeometry(.27, .2, .5, 32), trim, x, .25, z, parent);
    for (let i = 0; i < 13; i++) { const one = mesh(leafShape, leaf, x, .45, z, parent); one.rotation.set(0, i * 2.4, 0); one.rotateX(.15 + (i % 5) * .16); one.scale.setScalar(.95 + (i % 3) * .18); }
    contact(.9, .9, x, .015, z, .6, parent);
  };
  const laptop = (parent, x, y, z, turn) => {
    const body = new THREE.Group(); body.position.set(x, y, z); body.rotation.y = turn; parent.add(body);
    box(.5, .02, .34, steel, 0, .01, 0, body); const lid = box(.5, .33, .015, steel, 0, .17, -.2, body); lid.rotation.x = -.25;
  };
  const pages = (parent, x, y, z) => { for (const [dx, turn] of [[0, .1], [.08, -.06]]) box(.27, .006, .37, paper, x + dx, y, z, parent).rotation.y = turn; };
  const pendant = (parent, x, z) => {
    mesh(new THREE.CylinderGeometry(.008, .008, 1.35, 8), metal, x, 3.3, z, parent).castShadow = false;
    mesh(new THREE.SphereGeometry(.25, 40, 20, 0, Math.PI * 2, 0, Math.PI / 2), shade, x, 2.58, z, parent).castShadow = false;
    mesh(new THREE.SphereGeometry(.062, 28, 20), bulbs, x, 2.6, z, parent).castShadow = false;
    glows.push(halo(1.5, 0xffc98a, x, 2.57, z + .1, parent));
  };

  /* A place is a group of pieces. Furniture rolls in from beside the door, lamps come down from the
     ceiling, small things and wall pieces fade in. "at" lets one number bring several pieces. */
  function place(...pieces) {
    const root = new THREE.Group(); root.visible = false; scene.add(root);
    const list = pieces.map(({ key, from, fade, at = 1, build }) => {
      const group = new THREE.Group(); build(group); fuse(group); root.add(group);
      const looks = [];
      if (fade) group.traverse(item => {
        if (!item.material) return;
        item.material = item.material.clone(); item.material.transparent = true;
        looks.push([item.material, item.material.opacity]);
      });
      return { key, at, group, from: from || [0, 0, 0], looks, now: 0 };
    });
    return { root, list };
  }

  /* Trainee and log in: the interview table. */
  const interview = () => place(
    { key: 'desiredRole', from: [-5, 0, 0], build(g) { box(3, .08, 1.25, oak, 0, .8, tableZ, g, .035); for (const x of [-1.25, 1.25]) box(.09, .78, .95, metal, x, .39, tableZ, g); contact(3.5, 1.9, 0, .013, tableZ, .5, g); } },
    { key: 'goal', from: [-5, 0, 0], build(g) { chair(g, -.72, tableZ - 1, .1, cream); } },
    { key: 'goal', from: [5, 0, 0], build(g) { chair(g, .72, tableZ - 1, -.1, cream); } },
    { key: 'name', from: [5, 0, .4], build(g) { chair(g, 0, tableZ + 1.15, Math.PI, plum); } },
    { key: 'email', from: [0, 2.4, 0], build(g) { for (const x of [-.75, .75]) pendant(g, x, tableZ); } },
    { key: 'password', fade: true, build(g) { laptop(g, -.72, .845, tableZ - .2, Math.PI + .12); pages(g, .62, .846, tableZ - .15); mesh(new THREE.CylinderGeometry(.045, .038, .15, 24), water, .15, .915, tableZ + .2, g).castShadow = false; } },
    { key: 'password', from: [-3, 0, 0], build(g) { plant(g, -3.2, -7.3); } },
    { key: 'password', from: [3, 0, 0], build(g) { plant(g, 3.2, -7.3); } }
  );

  /* Company: an open office. The name goes up on the wall, the size brings rows of desks. */
  let companyName;
  const plate = board(1024, 256, (c, w, h, name) => { c.fillStyle = '#fff4e2'; fitted(c, name, 700, 150, w - 60); c.textBaseline = 'middle'; c.fillText(name, w / 2, h / 2); });
  const screenOn = new THREE.MeshBasicMaterial({ color: 0x0b0a10, map: painted(256, 160, (c, w, h) => {
    c.fillStyle = '#2a2140'; c.fillRect(0, 0, w, h); c.fillStyle = '#8f6fd6'; c.fillRect(0, 0, w, 16); c.fillStyle = '#4a3b70'; c.fillRect(0, 16, 54, h);
    for (let i = 0; i < 6; i++) { c.fillStyle = i % 3 ? '#b9a9dd' : '#f0c987'; c.fillRect(70, 34 + i * 19, 60 + (i * 47) % 110, 8); }
  }) });
  const workRow = (g, side, z) => {
    const x = side * 2.02;
    box(.72, .05, 1.2, oak, x, .74, z, g, .02);
    for (const d of [-.54, .54]) box(.6, .72, .04, metal, x, .36, z + d, g);
    box(.03, .36, .58, trim, x + side * .2, 1.06, z, g, .01); box(.05, .16, .05, metal, x + side * .24, .84, z, g); box(.2, .015, .26, metal, x + side * .2, .772, z, g);
    const glow = mesh(new THREE.PlaneGeometry(.54, .32), screenOn, x + side * .2 - side * .017, 1.06, z, g); glow.rotation.y = -side * Math.PI / 2; glow.castShadow = false;
    box(.14, .015, .4, trim, x - side * .12, .773, z, g, .005);
    chair(g, side * 1.38, z, side * (Math.PI / 2 + .16), side > 0 ? plum : cream);
    contact(1.2, 1.7, x, .013, z, .5, g);
  };
  const rows = (key, at, z) => [-1, 1].map(side => ({ key, at, from: [side * 4.4, 0, 0], build(g) { workRow(g, side, z); } }));
  const office = () => place(
    { key: 'companyName', fade: true, build(g) {
      const name = mesh(new THREE.PlaneGeometry(3, .75), new THREE.MeshBasicMaterial({ map: plate.texture, transparent: true, toneMapped: false }), 0, 2.5, -8.05, g); name.castShadow = false; companyName = name;
      const back = halo(4.4, 0xffc890, 0, 2.5, -8.1, g); back.material.opacity = .3; back.scale.y = 1.8;
    } },
    { key: 'companyEmail', from: [-5, 0, 0], build(g) {
      box(2.2, 1.04, .1, wood1, 0, .52, -6.75, g); box(2.3, .06, .62, mat(0x8d8791, .3), 0, 1.07, -6.95, g, .02); box(.1, 1.04, .5, metal, -1.08, .52, -7, g); box(.1, 1.04, .5, metal, 1.08, .52, -7, g);
      box(.56, .36, .03, trim, .5, 1.36, -7.05, g, .01); contact(2.9, 1.4, 0, .013, -6.9, .6, g);
    } },
    ...rows('industry', 1, -5.5), ...rows('companySize', 1, -4.05), ...rows('companySize', 2, -2.6), ...rows('companySize', 3, -1.15),
    { key: 'name', from: [5, 0, 0], build(g) { chair(g, -.35, -7.55, 0, plum); } },
    { key: 'name', from: [0, 2.4, 0], build(g) { const high = new THREE.Group(); high.position.y = .5; g.add(high); for (const x of [-.8, .8]) pendant(high, x, -6.7); } },
    { key: 'email', from: [-4, 0, 0], build(g) { plant(g, -1.75, -7.3); } },
    { key: 'email', from: [4, 0, 0], build(g) { plant(g, 1.75, -7.3); } }
  );
  const wallPanel = new THREE.Group(); // the company's wall is there before its name is
  box(3.7, 3.3, .1, trim, 0, 1.66, -depth + .16, wallPanel); for (let i = 0; i < 27; i++) box(.09, 3.3, .06, wood1, -1.79 + i * .1377, 1.66, -depth + .23, wallPanel);
  fuse(wallPanel);

  /* Expert: a study with books, certificates for the years, and two armchairs for a session. */
  const shelfWall = new THREE.Group(), shelfZ = -depth + .28;
  box(6.6, 3.5, .06, trim, 0, 1.75, -depth + .1, shelfWall);
  for (const x of [-3.28, -2.1, -.98, .98, 2.1, 3.28]) box(.05, 3.5, .38, wood1, x, 1.75, shelfZ, shelfWall);
  for (const side of [-1, 1]) for (let i = 0; i < 7; i++) box(2.3, .045, .38, wood1, side * 2.13, .1 + i * .56, shelfZ, shelfWall);
  fuse(shelfWall);
  const certificate = painted(256, 180, (c, w, h) => {
    c.fillStyle = '#e9e2d3'; c.fillRect(0, 0, w, h); c.strokeStyle = '#a98a4e'; c.lineWidth = 4; c.strokeRect(12, 12, w - 24, h - 24);
    c.fillStyle = '#5a4a63'; c.fillRect(68, 38, 120, 11); c.fillStyle = '#9a8f9f'; for (let i = 0; i < 3; i++) c.fillRect(48 + i * 10, 68 + i * 16, 160 - i * 20, 5);
    c.fillStyle = '#8a2f3c'; c.beginPath(); c.arc(w / 2, 136, 14, 0, 7); c.fill();
  });
  const study = () => place(
    { key: 'title', from: [-5, 0, 0], build(g) { box(2.1, .07, .85, oak, 0, .78, -6.3, g, .03); box(1.8, .5, .04, wood1, 0, .5, -6.05, g); for (const x of [-.95, .95]) box(.08, .75, .75, metal, x, .375, -6.3, g); contact(2.7, 1.5, 0, .013, -6.3, .6, g); } },
    { key: 'title', from: [5, 0, 0], build(g) { chair(g, 0, -7.1, 0, plum); } },
    { key: 'organization', fade: true, build(g) {
      const covers = [0x4a2f3a, 0x2f3d4f, 0x5a4632, 0x38503f, 0x6b5a48, 0x3a2f52].map(color => mat(color, .8));
      for (const side of [-1, 1]) for (const [left, right] of [[1.02, 2.06], [2.14, 3.24]]) for (let i = 0; i < 6; i++) {
        let x = left; const stop = right - ((i * 7 + left * 10) % 4) * .1;
        while (x < stop - .06) { const w = .03 + Math.random() * .035, h = .28 + Math.random() * .16; box(w, h, .2 + Math.random() * .05, covers[Math.floor(Math.random() * 6)], side * (x + w / 2), .125 + i * .56 + h / 2, shelfZ + .04, g); x += w + .004; }
      }
    } },
    ...[0, 1, 2, 3, 4, 5].map(i => ({ key: 'experience', at: i + 1, fade: true, build(g) {
      const x = i % 2 ? .46 : -.46, y = 2.95 - Math.floor(i / 2) * .66;
      box(.76, .55, .03, brass, x, y, -depth + .16, g); mesh(new THREE.PlaneGeometry(.7, .49), mat(0xffffff, .7, 0, { map: certificate }), x, y, -depth + .18, g).castShadow = false;
    } })),
    ...[-1, 1].map(side => ({ key: 'name', from: [side * 4.5, 0, 0], build(g) {
      const seat = new THREE.Group(), cloth = side > 0 ? plum : cream; seat.position.set(side * 1.12, 0, -3.95); seat.rotation.y = -side * 1.05; g.add(seat);
      box(.74, .2, .7, cloth, 0, .36, .03, seat, .07); const rest = box(.78, .62, .17, cloth, 0, .66, -.34, seat, .07); rest.rotation.x = -.16;
      for (const s of [-1, 1]) { box(.13, .34, .74, cloth, s * .42, .45, 0, seat, .055); for (const d of [-.28, .28]) mesh(new THREE.CylinderGeometry(.018, .014, .26, 12), brass, s * .36, .13, d, seat); }
      contact(1.35, 1.35, 0, .016, 0, .7, seat);
    } })),
    { key: 'email', from: [0, 2.4, 0], build(g) { for (const x of [-.7, .7]) pendant(g, x, -6.2); } },
    { key: 'password', fade: true, build(g) {
      laptop(g, -.45, .82, -6.35, Math.PI + .1); pages(g, .4, .82, -6.3);
      const rug = mesh(new THREE.CircleGeometry(1.75, 64), mat(0x4a3350, 1, 0, { bumpMap: plaster, bumpScale: 1 }), 0, .011, -3.95, g); rug.rotation.x = -Math.PI / 2; rug.castShadow = false;
      mesh(new THREE.CylinderGeometry(.33, .33, .03, 40), oak, 0, .46, -4.15, g); mesh(new THREE.CylinderGeometry(.02, .02, .45, 12), brass, 0, .23, -4.15, g); mesh(new THREE.CylinderGeometry(.17, .17, .02, 32), brass, 0, .02, -4.15, g);
      mesh(new THREE.CylinderGeometry(.04, .034, .12, 24), water, .1, .535, -4.1, g).castShadow = false;
    } },
    { key: 'password', from: [-4, 0, 0], build(g) { plant(g, -1.75, -6.6); } }
  );

  const builders = { interview, office, study }, built = {}, fixed = { interview: [windows], office: [windows, wallPanel], study: [shelfWall] };
  scene.add(wallPanel, shelfWall);
  const kinds = { login: 'interview', pick: 'interview', job_seeker: 'interview', employer: 'office', expert: 'study' };
  const welcome = arabic ? 'أهلاً بك' : 'Welcome';
  let current = null, kind = 'login', shown = 'login', full = true, shownFull = true, plateText = '', answers = {}, all = true;
  function show(next) {
    const name = kinds[next];
    built[name] ||= builders[name]();
    if (current && current !== built[name]) current.root.visible = false;
    current = built[name]; current.root.visible = true; shown = next; shownFull = full;
    for (const item of [windows, wallPanel, shelfWall]) item.visible = fixed[name].includes(item);
    for (const piece of current.list) piece.now = full ? .999 : 0; // sign up starts empty, log in furnished
    if (full) plate.write(welcome);
  }
  /* Build the other places ahead of time, one at a time, so choosing an account type never stutters. */
  async function prepare(next, compile) {
    built[next] = builders[next]();
    built[next].root.visible = false;
    const all = fixed[next].concat(built[next].root), before = all.map(item => item.visible);
    all.forEach(item => { item.visible = true; });
    const done = compile();
    all.forEach((item, i) => { item.visible = before[i]; });
    await done;
  }
  let compile = async () => {};
  const waiting = {}, usable = { interview: true };
  const prepared = name => waiting[name] ||= (built[name] ? Promise.resolve() : prepare(name, compile)).then(() => { usable[name] = true; });
  /* One more place, or false when all are ready. */
  async function warm() {
    const next = Object.keys(builders).find(name => !usable[name]);
    if (next) await prepared(next);
    return !!next;
  }
  const title = name => sign.write(name || signs[kind][arabic ? 0 : 1], name ? 'SpeakUp' : signs[kind][arabic ? 1 : 0]);
  show('login'); current.list.forEach(piece => { piece.now = 1; }); title();

  /* Lights: the lamp answers the email, the cove lights and the city answer the password. */
  const lamp = new THREE.SpotLight(0xffd7a0, 0, 12, 1.15, .7, 1.2); lamp.position.set(0, 3.6, tableZ + .1); lamp.target.position.set(0, 0, tableZ); lamp.castShadow = true; lamp.shadow.mapSize.set(2048, 2048); lamp.shadow.radius = 4; lamp.shadow.bias = -.0005; scene.add(lamp, lamp.target);
  const lampFill = new THREE.PointLight(0xffcf98, 0, 9, 1.4); lampFill.position.set(0, 2.3, tableZ + .5); scene.add(lampFill);
  /* Working light: while the place is being furnished you can see what arrives. */
  const workLight = new THREE.PointLight(0xd9cfff, 0, 12, 1.1); workLight.position.set(0, 3.5, -3.2); scene.add(workLight);
  const cove = new THREE.MeshBasicMaterial({ color: 0x000000 });
  for (const side of [-1, 1]) box(.05, .05, depth - .4, cove, side * (half - .2), 3.86, -depth / 2);
  box(half * 2 - .4, .05, .05, cove, 0, 3.86, -depth + .2);
  const coves = [-1, 1].map(side => { const light = new THREE.PointLight(0xe2d2ff, 0, 11, 1.3); light.position.set(side * 3.3, 3.3, -4); scene.add(light); return light; });

  scene.add(new THREE.HemisphereLight(0xcfc4e6, 0x2a2024, .34));
  const hall = new THREE.SpotLight(0xffe6cf, 75, 16, .7, 1, 1.2); hall.position.set(0, 6.4, 5); hall.target.position.set(0, 2, 0); scene.add(hall, hall.target);

  const guard = createGuard({ scene, url: new URL('../models/Realistic_Security_Guard.web.glb?v=1', import.meta.url), contact, reduced });

  const tones = { idle: new THREE.Color(0xffb648), bad: new THREE.Color(0xff1a2c), good: new THREE.Color(0x3df0a0), check: new THREE.Color(0xc58bff), wait: new THREE.Color(0xffb648) }, tone = tones.idle.clone();
  let mood = 'idle', filled = [false, false], levels = [0, 0], open = 0, walk = 0, rattle = 0, clock = 0, pulse = 0, milky = 0, work = 0, near = 0, duty = '';

  return {
    scene, camera, warm, guard,
    set compile(job) { compile = job; },
    setFilled(email, pass) { filled = [email, pass]; },
    key() { pulse = 1; },
    /* Which place is behind the door: pick (nothing chosen yet), job_seeker, employer or expert.
       "furnished" is for log in; sign up starts with an empty place. */
    stage(next, furnished = false) {
      if (next === kind && furnished === full) return;
      kind = next; full = all = furnished; answers = {}; plateText = ''; filled = [false, false]; title();
    },
    /* The form's answers: field name to 0 or 1, or how many pieces that answer brings. */
    furnish(next, ready) { answers = next; filled = [ready, ready]; },
    name(text) { title(kind === 'employer' ? text : ''); plateText = text; if (text) plate.write(text); },
    check() { mood = 'check'; },
    async fail() { mood = 'bad'; rattle = 1; await wait(1500); if (mood === 'bad') mood = 'idle'; },
    /* "first": the first login after an admin's approval, so the guard greets before the door opens. */
    async succeed(role, first) {
      const greeted = first && await Promise.race([guard.load(), wait(1500).then(() => false)]);
      if (greeted) duty = 'greet';
      /* The chosen type was not this account's: change the place behind milky glass first. */
      if (kinds[role] && role !== kind) { this.stage(role, true); mood = 'good'; await Promise.all([wait(1000), prepared(kinds[role])]); }
      else if (!plateText) plate.write(welcome);
      mood = 'good'; filled = [true, true]; all = true; await wait(200);
      if (greeted) {
        sign.write(...(arabic ? ['أهلاً بك', 'Welcome'] : ['Welcome', 'أهلاً بك']));
        await guard.waved();
        duty = 'aside';
        await wait(350);
      }
      time.run(1.25, t => { open = t; });
      await wait(300);
      await time.run(2.1, t => { walk = t; });
    },
    /* The account waits for an admin: a few steps closer, but the door stays closed, its sign says why and a guard stands before it. */
    async hold(role) {
      if (kinds[role]) this.stage(role, true);
      guard.load();
      mood = 'wait'; duty = 'stop'; all = true; filled = [true, false];
      sign.write(...(arabic ? ['بانتظار الموافقة', 'Waiting for approval'] : ['Waiting for approval', 'بانتظار الموافقة']));
      await wait(1100);
    },
    reset() { title(); duty = ''; all = full; time.clear(); mood = 'idle'; filled = [false, false]; open = walk = rattle = 0; },
    update(dt, pointer) {
      clock += dt; time.tick(dt); pulse = damp(pulse, 0, 6, dt); rattle = damp(rattle, 0, 3, dt);
      near = reduced ? +(mood === 'wait') : damp(near, mood === 'wait' ? 1 : 0, 2.6, dt);
      /* Changing place: the glass turns milky, the furniture is swapped behind it, the glass clears. */
      milky = damp(milky, shown !== kind || shownFull !== full || (kind === 'pick' && !open) ? 1 : 0, 7, dt);
      if (shown !== kind || shownFull !== full) {
        if (!usable[kinds[kind]]) prepared(kinds[kind]); // the glass stays milky until the place can be drawn
        else if (milky > .97) show(kind);
      }
      milk.visible = milky > .01; veil.opacity = milky * .97 * (1 - Math.min(1, open * 3));
      let moving = false, here = 0;
      for (const piece of current.list) {
        const goal = shown === kind && shownFull === full && (all || (answers[piece.key] || 0) >= piece.at) ? 1 : 0;
        here += goal;
        if (piece.now !== goal) {
          moving = true;
          piece.now = reduced || Math.abs(goal - piece.now) < .002 ? goal : damp(piece.now, goal, all ? 5 : 2.8, dt);
        }
        const away = 1 - piece.now, [x, y, z] = piece.from;
        piece.group.visible = piece.now > .01;
        piece.group.position.set(x * away, y * away, z * away);
        for (const [look, full] of piece.looks) look.opacity = full * piece.now;
      }
      const depthTo = camera.position.z - 1.3; // how far he stands from the camera
      guard.update(dt, duty, pointer, depthTo * Math.tan(camera.fov * Math.PI / 360) * camera.aspect);
      const busy = full ? 0 : .35 + .65 * here / current.list.length;
      work = damp(work, busy * (1 - .6 * levels[0]), 3, dt); workLight.intensity = work * 6.5;
      const dim = mood === 'bad' ? .25 : 1;
      levels = levels.map((now, i) => damp(now, (filled[i] ? 1 : 0) * dim, 3.2, dt));
      const warm = levels[0] + pulse * .07;
      lamp.intensity = warm * 46; lampFill.intensity = warm * 3.2;
      bulbs.color.setRGB(1, .84, .6).multiplyScalar(.05 + warm);
      glows.forEach(glow => { glow.material.opacity = warm * .62; });
      screenOn.color.setScalar(kind === 'employer' ? .08 + .92 * Math.max(levels[1], (answers.password || mood === 'good' ? 1 : 0)) : .08);
      coves.forEach(light => { light.intensity = levels[1] * 5; });
      cove.color.setRGB(.86, .74, 1).multiplyScalar(.04 + levels[1] * .95);
      view.color.setScalar(.2 + levels[1] * .8);
      tone.lerp(tones[mood], 1 - Math.exp(-9 * dt));
      const beat = mood === 'check' ? .55 + .45 * Math.sin(clock * 9) : mood === 'wait' ? .7 + .3 * Math.sin(clock * 2.4) : mood === 'idle' ? .82 + .12 * Math.sin(clock * 1.6) : 1;
      strip.color.copy(tone).multiplyScalar(beat); stripLight.color.copy(tone); stripLight.intensity = 3 * beat;
      const shake = Math.sin(clock * 48) * .022 * rattle;
      leaves[0].rotation.y = open * 1.72 + Math.max(0, shake); leaves[1].rotation.y = -open * 1.72 - Math.max(0, -shake);
      const tall = camera.aspect < .8, z = (tall ? 10.4 : 7.9) - near * 1.1, free = 1 - walk;
      /* A phone stops a little earlier in the office, so the whole company name stays in view. */
      const end = tall && kind === 'employer' ? -.9 : -1.55;
      companyName?.scale.setScalar(tall ? .74 : 1);
      camera.position.set(pointer.x * .35 * (free * .8 + .2), 1.95 - pointer.y * .12 * free - walk * .2 + Math.sin(walk * Math.PI * 5) * .018 * Math.sin(walk * Math.PI), z + (end - z) * walk);
      camera.lookAt(0, 2.12 - walk * .78, z - 8 + (end - z) * walk);
      return moving || rattle > .02 || (open > 0 && open < 1);
    }
  };
}

async function start() {
  const side = document.querySelector('.auth__side'), canvas = document.querySelector('.auth__scene');
  if (!side || !canvas) return;
  await Promise.allSettled([document.fonts.load("600 60px 'Readex Pro Arabic'", 'غرفة'), document.fonts.load("600 60px 'Readex Pro'", 'Room')]);

  const renderer = new THREE.WebGLRenderer({ canvas, antialias: true, powerPreference: 'high-performance' });
  renderer.debug.checkShaderErrors = false; // asking for errors makes the page wait for the graphics card
  renderer.shadowMap.enabled = true;
  renderer.shadowMap.type = THREE.PCFSoftShadowMap;
  renderer.shadowMap.autoUpdate = false; // only the door casts a moving shadow
  renderer.toneMapping = THREE.ACESFilmicToneMapping;
  renderer.toneMappingExposure = 1.05;
  const room = createRoom();
  function reflect() {
    const surroundings = new THREE.PMREMGenerator(renderer);
    room.scene.environment = surroundings.fromScene(new RoomEnvironment(), .04).texture;
    surroundings.dispose();
  }
  reflect();

  let quality = Math.min(devicePixelRatio, 1.5), slow = 0, fresh = 5, inside = false, last = performance.now();
  const pointer = { x: 0, y: 0 }, soft = { x: 0, y: 0 }, size = { w: 0, h: 0 };
  addEventListener('pointermove', event => { pointer.x = event.clientX / innerWidth * 2 - 1; pointer.y = event.clientY / innerHeight * 2 - 1; }, { passive: true });

  /* The canvas is as large as the window but centred on its panel, which shows only its own part of it.
     When the door opens, the panel uncovers the rest and the canvas moves to the middle of the window. */
  function resize() {
    size.w = document.documentElement.clientWidth; size.h = innerHeight;
    renderer.setPixelRatio(quality); renderer.setSize(size.w, size.h);
    room.camera.aspect = size.w / size.h; room.camera.updateProjectionMatrix();
    fresh = 5;
  }
  addEventListener('resize', resize);
  resize();

  function frame(now) {
    const real = (now - last) / 1000, dt = Math.min(real, inside ? .12 : .05); last = now;
    const box = side.getBoundingClientRect();
    if (!inside && (box.bottom <= 0 || !box.width)) return; // scrolled away on a phone
    /* Weak graphics cards get a slightly lower resolution instead of dropped frames. */
    if (real < .3) slow = damp(slow, real > .03 ? 1 : 0, 1, dt);
    if (slow > .8 && quality > .9 && !inside) { quality = Math.max(.9, quality * .85); slow = 0; resize(); }
    soft.x = damp(soft.x, reduced ? 0 : pointer.x, 3, dt); soft.y = damp(soft.y, reduced ? 0 : pointer.y, 3, dt);
    renderer.shadowMap.needsUpdate = room.update(dt, soft) || fresh-- > 0;
    renderer.setScissorTest(!inside);
    if (!inside) renderer.setScissor((size.w - box.width) / 2 - 1, (size.h - box.height) / 2 - 1, box.width + 2, box.height + 2);
    renderer.render(room.scene, room.camera);
  }
  /* Preparing the materials takes the graphics card seconds on a first visit. It does so beside the page,
     which would otherwise freeze, and drawing starts when they are ready. */
  const compile = () => Promise.race([renderer.compileAsync(room.scene, room.camera), wait(8000)]).catch(() => {});
  room.compile = compile;
  let lost = false;
  canvas.addEventListener('webglcontextlost', () => { lost = true; }, { once: true });
  await compile();
  if (lost) return;
  last = performance.now();
  renderer.setAnimationLoop(frame);
  /* The graphics card can drop the scene at any time: the form carries on without it until it is back. */
  let dropped = () => {};
  canvas.addEventListener('webglcontextlost', () => {
    renderer.setAnimationLoop(null);
    window.SpeakUpRoom = null;
    document.documentElement.classList.remove('has-room');
    dropped();
  });
  canvas.addEventListener('webglcontextrestored', () => {
    if (inside) return;
    reflect(); fresh = 5; last = performance.now();
    renderer.setAnimationLoop(frame);
    window.SpeakUpRoom = controls;
    document.documentElement.classList.add('has-room');
    document.dispatchEvent(new Event('speakup-room-ready'));
  });

  async function widen(play) {
    scrollTo(0, 0);
    /* Hide the scroll bar before measuring, or the room ends beside the space it leaves. */
    document.documentElement.style.overflow = 'hidden';
    resize();
    const box = side.getBoundingClientRect();
    const page = document.documentElement;
    page.style.setProperty('--room-x', `${size.w / 2 - (box.left + box.width / 2)}px`);
    page.style.setProperty('--room-y', `${size.h / 2 - (box.top + box.height / 2)}px`);
    page.style.setProperty('--room-clip', `${-box.top}px ${box.right - size.w}px ${box.bottom - size.h}px ${-box.left}px`);
    inside = true;
    page.classList.add('is-in-room');
    await Promise.race([play(), new Promise(done => { dropped = done; })]);
  }

  let called = false;
  const controls = window.SpeakUpRoom = {
    fill: room.setFilled, key: room.key, stage(next, furnished) { room.stage(next, furnished); if (next === 'employer' || next === 'expert') ready(); }, furnish: room.furnish, name: room.name, check: room.check, fail: room.fail,
    enter: (role, first) => widen(() => room.succeed(role, first)),
    wait: role => widen(() => room.hold(role)),
    leave() { inside = false; document.documentElement.style.overflow = ''; resize(); document.documentElement.classList.remove('is-in-room'); room.reset(); }
  };
  const whenIdle = window.requestIdleCallback ?? (job => setTimeout(job, 200));
  (function warm() { setTimeout(() => whenIdle(async () => { if (!inside && await room.warm()) warm(); }), 1500); })();
  /* The guard is only for companies and experts, so he is fetched once one of them is chosen. */
  async function ready() {
    if (called) return;
    called = true;
    if (!await room.guard.load() || inside) return;
    room.guard.root.visible = true; compile(); room.guard.root.visible = false;
  }
  document.documentElement.classList.add('has-room');
  document.dispatchEvent(new Event('speakup-room-ready'));
}

start().catch(problem => console.warn('The interview room could not be drawn; the login form works without it.', problem));
