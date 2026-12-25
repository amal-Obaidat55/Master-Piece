import * as THREE from 'three';

export const reduced = matchMedia('(prefers-reduced-motion: reduce)').matches;
export const damp = (now, goal, speed, dt) => now + (goal - now) * (1 - Math.exp(-speed * dt));
export const ease = t => t < .5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
export const wait = ms => new Promise(done => setTimeout(done, ms));

/* Small timeline driven by the render loop, so motion never runs ahead of the picture. */
export function timeline() {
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

export function painted(width, height, draw, repeat) {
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
export function grain(size, contrast, repeat) {
  const texture = painted(size, size, (c, w, h) => {
    const image = c.createImageData(w, h);
    for (let i = 0; i < w * h; i++) { const v = 128 + (Math.random() - .5) * contrast; image.data.set([v, v, v, 255], i * 4); }
    c.putImageData(image, 0, 0); c.globalAlpha = .5; c.drawImage(c.canvas, 0, 0, w / 5, h / 5, 0, 0, w, h);
  }, repeat);
  texture.colorSpace = THREE.NoColorSpace;
  return texture;
}

export function planks(base, dark, repeat) {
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
export function contact(w, d, x, y, z, strength, parent, turn = [-Math.PI / 2, 0, 0]) {
  smudge ||= painted(128, 128, c => { const g = c.createRadialGradient(64, 64, 4, 64, 64, 64); g.addColorStop(0, '#000'); g.addColorStop(.45, '#000a'); g.addColorStop(1, '#0000'); c.fillStyle = g; c.fillRect(0, 0, 128, 128); });
  const patch = new THREE.Mesh(new THREE.PlaneGeometry(w, d), new THREE.MeshBasicMaterial({ map: smudge, transparent: true, opacity: strength, depthWrite: false }));
  patch.position.set(x, y, z); patch.rotation.set(...turn); patch.renderOrder = 1; parent.add(patch);
}

/* The bloom a camera sees around a lamp. */
let flare;
export function halo(size, color, x, y, z, parent) {
  flare ||= painted(128, 128, c => { const g = c.createRadialGradient(64, 64, 0, 64, 64, 64); g.addColorStop(0, '#fff'); g.addColorStop(.18, '#fff6'); g.addColorStop(.5, '#fff1'); g.addColorStop(1, '#fff0'); c.fillStyle = g; c.fillRect(0, 0, 128, 128); });
  const glow = new THREE.Sprite(new THREE.SpriteMaterial({ map: flare, color, transparent: true, opacity: 0, depthWrite: false, blending: THREE.AdditiveBlending }));
  glow.scale.setScalar(size); glow.position.set(x, y, z); parent.add(glow);
  return glow;
}

export function timber(light, dark) {
  return painted(256, 1024, (c, w, h) => {
    c.fillStyle = light; c.fillRect(0, 0, w, h);
    for (let i = 0; i < 230; i++) {
      const x = Math.random() * w; c.strokeStyle = dark; c.globalAlpha = Math.random() * .2; c.lineWidth = .5 + Math.random() * 2.4;
      c.beginPath(); c.moveTo(x, 0); c.bezierCurveTo(x + 12 * Math.random(), h * .3, x - 14 * Math.random(), h * .6, x + 6, h); c.stroke();
    }
  }, [1, 1]);
}

export function mesh(geometry, material, x = 0, y = 0, z = 0, parent) {
  const item = new THREE.Mesh(geometry, material);
  item.position.set(x, y, z);
  item.castShadow = item.receiveShadow = true;
  parent?.add(item);
  return item;
}
