// Coordinates are landmarks in one 887px square of the two-pose portrait.
function createInterviewerFace(portrait) {
  const canvas = portrait.querySelector('canvas');
  const image = portrait.querySelector('img');
  const context = canvas?.getContext('2d', { alpha: false });
  if (!context) return { speak() {}, stopSpeech() {} };

  const size = 887;
  const motion = matchMedia('(prefers-reduced-motion: reduce)');
  const clamp = value => Math.max(0, Math.min(1, value));
  const ease = value => value * value * (3 - 2 * value);
  let visible = false, frame = 0, lastFrame = 0, layers, speech;
  let opening = 0, rounding = 0, gazeX = 0, gazeY = 0;
  let targetX = 0, targetY = 0, nextGaze = 0, blinkAt = 0;

  // The feathered patches retain the portrait's skin texture at the seams.
  function patch(x, y, width, height, pose = 0, softness = .78) {
    const tile = document.createElement('canvas');
    tile.width = width;
    tile.height = height;
    const ctx = tile.getContext('2d');
    ctx.drawImage(image, pose * size + x, y, width, height, 0, 0, width, height);
    ctx.scale(width / 2, height / 2);
    const mask = ctx.createRadialGradient(1, 1, softness, 1, 1, 1);
    mask.addColorStop(0, '#000');
    mask.addColorStop(1, 'transparent');
    ctx.globalCompositeOperation = 'destination-in';
    ctx.fillStyle = mask;
    ctx.fillRect(0, 0, 2, 2);
    return { tile, x, y };
  }

  function makeEye(x, y, tilt) {
    const width = 86, height = 54;
    const left = x - width / 2, top = y - height / 2;
    const eye = patch(left, top, width, height);
    const pixels = eye.tile.getContext('2d').getImageData(0, 0, width, height).data;
    const blinks = [];
    // Move the photographed lids towards the lash line along the curve of each eye.
    // Preparing these small poses once avoids reading pixels during the interview.
    for (let step = 1; step <= 12; step++) {
      const tile = document.createElement('canvas');
      tile.width = width;
      tile.height = height;
      const ctx = tile.getContext('2d');
      const output = ctx.createImageData(width, height);
      for (let col = 0; col < width; col++) {
        const offset = (col - width / 2) / 32;
        const curve = Math.max(0, 1 - offset * offset);
        const center = height / 2 + tilt * offset;
        const upper = center - 11 * curve, lower = center + 10 * curve;
        const closure = (lower - upper) * step / 12;
        const lid = upper + .78 * closure, lash = lower - .20 * closure;
        for (let row = 0; row < height; row++) {
          let src;
          if (row <= lid) src = row * upper / lid;
          else if (row < lash) src = upper + (row - lid) * (lower - upper) / (lash - lid);
          else src = lower + (row - lash) * (height - lower) / (height - lash);
          const a = Math.floor(Math.min(height - 1, src));
          const b = Math.min(height - 1, a + 1);
          for (let c = 0; c < 4; c++) {
            const first = pixels[(a * width + col) * 4 + c];
            output.data[(row * width + col) * 4 + c] =
              first + (pixels[(b * width + col) * 4 + c] - first) * (src - a);
          }
        }
      }
      ctx.putImageData(output, 0, 0);
      blinks.push(tile);
    }
    return { x: left, y: top, blinks, iris: patch(x - 18, y - 12, 36, 23) };
  }

  function prepare() {
    layers = {
      head: patch(155, 0, 580, 655),
      shoulders: patch(0, 500, 887, 385),
      eyes: [makeEye(379, 271, 2), makeEye(508, 266, -2)],
      brows: [patch(319, 207, 112, 53), patch(451, 194, 116, 59)],
      mouth: patch(356, 360, 192, 156, 1)
    };
  }

  function drawPatch(part, dx = 0, dy = 0) {
    context.drawImage(part.tile, part.x + dx, part.y + dy);
  }

  function drawMouth() {
    if (opening < .012) return;
    // Align the upper lip, lip opening and chin between the two photographed poses.
    const part = layers.mouth;
    const openRows = [0, 35, 49, 69, 95, 156];
    const closedRows = [0, 32, 45, 46, 74, 150];
    const width = part.tile.width * (1 - rounding * .065);
    const x = part.x + (part.tile.width - width) / 2;
    context.globalAlpha = ease(clamp(opening / .38));
    let previous = 0;
    for (let i = 1; i < openRows.length; i++) {
      const row = closedRows[i] + (openRows[i] - closedRows[i]) * opening;
      context.drawImage(part.tile, 0, openRows[i - 1], part.tile.width, openRows[i] - openRows[i - 1],
        x, part.y + previous, width, row - previous + .3);
      previous = row;
    }
    context.globalAlpha = 1;
  }

  function updateSpeech(dt) {
    let amplitude = 0, round = 0;
    if (speech && speech.clock.state === 'running') {
      const { samples, rate, start, clock } = speech;
      const first = Math.max(0, Math.floor((clock.currentTime - start) * rate));
      const end = Math.min(samples.length, first + Math.ceil(rate * .024));
      let energy = 0, crossings = 0;
      for (let i = first; i < end; i++) {
        energy += samples[i] * samples[i];
        if (i > first && (samples[i] < 0) !== (samples[i - 1] < 0)) crossings++;
      }
      if (end > first) {
        amplitude = clamp((Math.sqrt(energy / (end - first)) - .009) * 6.4);
        round = amplitude * clamp(1 - crossings * rate / ((end - first) * 3200));
      }
    }
    opening += (amplitude - opening) * (1 - Math.exp(-dt / (amplitude > opening ? 38 : 72)));
    rounding += (round - rounding) * (1 - Math.exp(-dt / 85));
  }

  function draw(now) {
    frame = requestAnimationFrame(draw);
    const dt = now - lastFrame;
    if (dt < 1000 / 32) return;
    lastFrame = now;
    updateSpeech(dt);
    if (now >= nextGaze) {
      targetX = Math.random() * 4 - 2;
      targetY = Math.random() * 2.2 - 1.1;
      nextGaze = now + 850 + Math.random() * 2300;
    }
    gazeX += (targetX - gazeX) * (1 - Math.exp(-dt / 80));
    gazeY += (targetY - gazeY) * (1 - Math.exp(-dt / 80));
    const elapsed = now - blinkAt;
    const blink = ease(clamp(elapsed < 90 ? elapsed / 90 : 1 - (elapsed - 90) / 128));
    if (elapsed > 218) blinkAt = now + 2300 + Math.random() * 3800;

    const t = now / 1000;
    const breath = Math.sin(t * 1.29);
    const resolution = Math.min(440, Math.round(portrait.clientWidth * Math.min(devicePixelRatio, 2)));
    if (!resolution) return;
    if (canvas.width !== resolution) canvas.width = canvas.height = resolution;
    context.setTransform(resolution / size, 0, 0, resolution / size, 0, 0);
    context.drawImage(image, 0, 0, size, size, 0, 0, size, size);
    drawPatch(layers.shoulders, 0, breath * 2.1);
    context.save();
    context.translate(444 + 2.6 * Math.sin(t * .77), 546 + breath * 1.4 + opening * 1.4);
    context.rotate(.008 * Math.sin(t * .64) + opening * .004);
    context.translate(-444, -546);
    drawPatch(layers.head);
    for (const eye of layers.eyes) {
      const pose = Math.round(blink * eye.blinks.length);
      if (pose) context.drawImage(eye.blinks[pose - 1], eye.x, eye.y);
      else drawPatch(eye.iris, gazeX, gazeY);
    }
    const lift = opening * 3.6 + Math.sin(t * 1.07) * .75 - blink * 1.1;
    drawPatch(layers.brows[0], 0, -lift);
    drawPatch(layers.brows[1], 0, -lift * .85);
    drawMouth();
    context.restore();
    canvas.hidden = false;
  }

  function refresh() {
    cancelAnimationFrame(frame);
    canvas.hidden = true;
    if (!visible || document.hidden || motion.matches || !image.naturalWidth) return;
    if (!layers) prepare();
    lastFrame = performance.now();
    blinkAt = lastFrame + 1400 + Math.random() * 2000;
    frame = requestAnimationFrame(draw);
  }
  new IntersectionObserver(([entry]) => { visible = entry.isIntersecting; refresh(); }).observe(portrait);
  motion.addEventListener('change', refresh);
  image.addEventListener('load', refresh);
  document.addEventListener('visibilitychange', refresh);
  window.addEventListener('pagehide', () => cancelAnimationFrame(frame));
  window.addEventListener('pageshow', refresh);

  return {
    speak(audio, clock, start) {
      speech = { samples: audio.getChannelData(0), rate: audio.sampleRate, clock, start };
    },
    stopSpeech() { speech = null; }
  };
}
