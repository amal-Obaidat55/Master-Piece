import * as THREE from 'three';
import { damp, timeline, painted, planks, grain, halo, mesh, wait } from './kit.js';

const MIC = new THREE.Vector3(0, 2.75, 0);

function curtain(width, height) {
  const shape = new THREE.PlaneGeometry(width, height, 220, 10);
  const at = shape.attributes.position;
  for (let i = 0; i < at.count; i++) {
    const x = at.getX(i), low = .5 - at.getY(i) / height;
    at.setZ(i, Math.sin(x * 7.2) * (.13 + low * .1) + Math.sin(x * 17 + 1) * .035 + Math.sin(x * 2.3) * .1);
  }
  shape.computeVertexNormals();
  return shape;
}

const beamMaterial = color => new THREE.ShaderMaterial({
  uniforms: { color: { value: new THREE.Color(color) }, power: { value: 0 } },
  vertexShader: `varying float along; varying vec3 n; varying vec3 v;
    void main(){ along = position.z; vec4 p = modelViewMatrix * vec4(position,1.); n = normalize(normalMatrix*normal); v = normalize(-p.xyz); gl_Position = projectionMatrix*p; }`,
  fragmentShader: `uniform vec3 color; uniform float power; varying float along; varying vec3 n; varying vec3 v;
    void main(){ float rim = pow(clamp(abs(dot(normalize(n),normalize(v))),0.,1.),3.); float fall = pow(clamp(1.-along,0.,1.),1.5)*smoothstep(0.,.03,along); gl_FragColor = vec4(color, rim*fall*power);
    #include <colorspace_fragment>
    }`,
  transparent: true, depthWrite: false, side: THREE.DoubleSide, blending: THREE.AdditiveBlending
});

export function createStage() {
  const scene = new THREE.Scene();
  scene.background = new THREE.Color(0x0a0212);
  scene.fog = new THREE.Fog(0x0a0212, 12, 30);
  const camera = new THREE.PerspectiveCamera(34, 1, .1, 60);
  const time = timeline();

  const boards = planks('#5b483d', '#1c1411', [9, 6]);
  mesh(new THREE.PlaneGeometry(40, 26), new THREE.MeshStandardMaterial({ map: boards, bumpMap: boards, bumpScale: 1.4, roughness: .38, metalness: .05, envMapIntensity: .12 }), 0, 0, 3, scene).rotation.x = -Math.PI / 2;
  mesh(new THREE.BoxGeometry(40, 1, .1), new THREE.MeshStandardMaterial({ color: 0x1a0a28 }), 0, -.5, 7, scene);

  /* Velvet curtains, each one gathering towards its own side. */
  const velvet = new THREE.MeshStandardMaterial({ color: 0x4a1f6b, roughness: .82, side: THREE.DoubleSide, envMapIntensity: .1, bumpMap: grain(256, 120, [24, 24]), bumpScale: .5 });
  const halves = [-1, 1].map(side => {
    const pivot = new THREE.Group();
    pivot.position.set(side * 9, 0, -3.4);
    mesh(curtain(9.2, 9), velvet, -side * 4.55, 4.5, 0, pivot);
    scene.add(pivot);
    return pivot;
  });
  const top = mesh(curtain(20, 1.9), velvet, 0, 7.75, -2.7, scene);
  top.castShadow = false;

  /* What the curtains hide: a lit screen. */
  const screen = mesh(new THREE.PlaneGeometry(17, 9.5), new THREE.MeshBasicMaterial({ map: painted(1600, 900, (c, w, h) => {
    const glow = c.createRadialGradient(w / 2, h * .5, 20, w / 2, h * .5, w * .55);
    glow.addColorStop(0, '#d9a066'); glow.addColorStop(.3, '#8a4f5e'); glow.addColorStop(.62, '#3a1c44'); glow.addColorStop(1, '#0b0512');
    c.fillStyle = glow; c.fillRect(0, 0, w, h);
    c.globalAlpha = .2; c.fillStyle = '#ffe3bd'; c.filter = 'blur(2px)';
    for (let i = 0; i < 90; i++) { const tall = 30 + Math.abs(Math.sin(i * .37) * Math.sin(i * .11)) * 330; c.beginPath(); c.roundRect(i * w / 90 + 4, h / 2 - tall / 2, 8, tall, 4); c.fill(); }
  }), toneMapped: false, fog: false }), 0, 4.4, -5.4, scene);
  screen.castShadow = false;
  screen.material.color.setScalar(0);

  /* Classic chrome microphone. */
  const chrome = new THREE.MeshStandardMaterial({ color: 0xe9e4f2, metalness: 1, roughness: .2, envMapIntensity: 1.1 });
  const mesh2 = painted(256, 256, c => { c.fillStyle = '#15121a'; c.fillRect(0, 0, 256, 256); c.fillStyle = '#6f6878'; for (let y = 0; y < 256; y += 16) for (let x = 0; x < 256; x += 16) { c.fillRect(x, y, 16, 4); c.fillRect(x, y, 4, 16); } }, [9, 6]);
  const grille = new THREE.MeshStandardMaterial({ map: mesh2, bumpMap: mesh2, bumpScale: 1, metalness: .7, roughness: .45, envMapIntensity: .7 });
  const black = new THREE.MeshStandardMaterial({ color: 0x120b1a, metalness: .5, roughness: .6, envMapIntensity: .4 });
  const accent = new THREE.MeshStandardMaterial({ color: 0x9a4dff, emissive: 0x7a2cff, emissiveIntensity: .25, roughness: .4 });
  const mic = new THREE.Group();
  mic.position.copy(MIC); mic.rotation.x = -.16;
  const head = new THREE.Group(); head.scale.set(1, 1, .82); mic.add(head);
  mesh(new THREE.CapsuleGeometry(.37, .46, 12, 48), grille, 0, 0, 0, head);
  for (let k = 0; k < 20; k++) {
    const turn = k / 20 * Math.PI * 2, points = [];
    for (let i = 0; i <= 28; i++) {
      const a = -Math.PI / 2 + i / 28 * Math.PI, r = Math.cos(a) * .4, y = Math.sin(a) * .4 + (i < 14 ? -.23 : i > 14 ? .23 : 0);
      points.push(new THREE.Vector3(Math.sin(turn) * r, y, Math.cos(turn) * r));
    }
    mesh(new THREE.TubeGeometry(new THREE.CatmullRomCurve3(points), 40, .019, 8), chrome, 0, 0, 0, head);
  }
  mesh(new THREE.CylinderGeometry(.43, .43, .15, 48), chrome, 0, -.02, 0, head);
  mesh(new THREE.CylinderGeometry(.436, .436, .045, 48), accent, 0, -.02, 0, head);
  mesh(new THREE.CylinderGeometry(.13, .17, .28, 32), chrome, 0, -.72, 0, mic);
  scene.add(mic);
  mesh(new THREE.CylinderGeometry(.045, .045, 1.95, 24), chrome, 0, 1.05, .1, scene);
  mesh(new THREE.CylinderGeometry(.075, .075, .3, 24), black, 0, 1.25, .1, scene);
  mesh(new THREE.CylinderGeometry(.5, .56, .08, 48), chrome, 0, .04, .1, scene);

  /* Lamps: index 0 is the one on the microphone. */
  const bar = mesh(new THREE.CylinderGeometry(.07, .07, 18, 12), black, 0, 7.15, .6, scene); bar.rotation.z = Math.PI / 2;
  const lamps = [[0, 0xffe3b8, 0, 1.9], [-3, 0xe3ccff, -1.1, .3], [3, 0xffd0e4, 1.1, .3], [-5.6, 0xffd6a0, -2.6, .1], [5.6, 0xffd6a0, 2.6, .1]].map(([x, color, aimX, aimY], index) => {
    const from = new THREE.Vector3(x, 6.95, .6), aim = new THREE.Vector3(aimX, aimY, index ? -.6 : 0);
    const light = new THREE.SpotLight(color, 0, 24, index ? .3 : .2, .65, 1.1);
    light.position.copy(from); light.target.position.copy(aim);
    if (!index) { light.castShadow = true; light.shadow.mapSize.set(2048, 2048); light.shadow.radius = 5; light.shadow.bias = -.0004; }
    if (index < 3) scene.add(light, light.target); // the outer two are only seen as beams
    const holder = new THREE.Group(); holder.position.copy(from); scene.add(holder);
    const can = mesh(new THREE.CylinderGeometry(.24, .17, .52, 24, 1, true), black, 0, 0, 0, holder); can.rotation.x = Math.PI / 2; can.material.side = THREE.DoubleSide; can.castShadow = false;
    const bulb = mesh(new THREE.CircleGeometry(.2, 24), new THREE.MeshBasicMaterial({ color, side: THREE.DoubleSide }), 0, 0, .2, holder); bulb.castShadow = false;
    const reach = from.distanceTo(aim) * 1.25;
    const cone = new THREE.ConeGeometry(1, 1, 64, 24, true); cone.translate(0, -.5, 0); cone.rotateX(-Math.PI / 2);
    const beam = new THREE.Mesh(cone, beamMaterial(color));
    beam.scale.set(reach * Math.tan(index ? .24 : .16), reach * Math.tan(index ? .24 : .16), reach);
    holder.add(beam); holder.lookAt(aim);
    const glow = halo(index ? 1.7 : 1.3, color, 0, 0, .35, holder);
    return { light, beam, bulb, glow, holder, aim, tint: new THREE.Color(color), now: 0, goal: 0, full: index ? 80 : 120 };
  });

  const house = new THREE.HemisphereLight(0xe2d2ea, 0x2a1a18, .2); scene.add(house);
  const wash = new THREE.PointLight(0xffe2d2, 0, 9, 1.5); wash.position.set(0, 3.6, -1.2); scene.add(wash);
  const back = new THREE.PointLight(0xffc08a, 0, 18, 1.2); back.position.set(0, 4, -2.4); scene.add(back);

  const count = 420, spots = new Float32Array(count * 3);
  for (let i = 0; i < count; i++) spots.set([(Math.random() - .5) * 12, Math.random() * 7, (Math.random() - .5) * 5], i * 3);
  const dustShape = new THREE.BufferGeometry(); dustShape.setAttribute('position', new THREE.BufferAttribute(spots, 3));
  const dust = new THREE.Points(dustShape, new THREE.PointsMaterial({ size: .035, color: 0xffe9d0, transparent: true, opacity: .34, depthWrite: false, blending: THREE.AdditiveBlending,
    map: painted(32, 32, c => { const g = c.createRadialGradient(16, 16, 0, 16, 16, 16); g.addColorStop(0, '#fff'); g.addColorStop(1, '#fff0'); c.fillStyle = g; c.fillRect(0, 0, 32, 32); }) }));
  scene.add(dust);

  const red = new THREE.Color(0xff3d5e);
  let open = 0, push = 0, mood = 'idle', focus = null, filled = [false, false], alarm = 0, clock = 0, pulse = 0;

  function goals() {
    if (mood === 'check' || mood === 'dark') return;
    const all = mood === 'done';
    lamps[0].goal = all ? 1 : focus ? .5 : .85;
    lamps[1].goal = all || filled[0] ? .85 : 0;
    lamps[2].goal = all || filled[1] ? .85 : 0;
    lamps[3].goal = lamps[4].goal = all ? 1 : 0;
  }
  goals();

  return {
    scene, camera,
    setFocus(name) { focus = name; goals(); },
    setFilled(email, pass) { filled = [email, pass]; goals(); },
    key() { pulse = 1; },
    async check() { mood = 'check'; await wait(1500); },
    async fail() {
      mood = 'dark'; alarm = 1;
      for (const level of [0, .6, 0, .35, 0]) { lamps.forEach((lamp, i) => { lamp.goal = i ? 0 : level; lamp.now = lamp.goal; }); await wait(85); }
      lamps[0].goal = .8; await wait(1300);
      alarm = 0; mood = 'idle'; goals();
    },
    async succeed() {
      mood = 'dark'; lamps.forEach(lamp => { lamp.goal = 0; }); await wait(420);
      for (const index of [3, 4, 1, 2, 0]) { lamps[index].goal = 1; lamps[index].now = .75; await wait(130); }
      mood = 'done'; goals();
      time.run(3.4, t => { push = t; });
      await time.run(2.5, t => { open = t; });
    },
    reset() { time.clear(); open = push = alarm = 0; mood = 'idle'; focus = null; filled = [false, false]; goals(); },
    update(dt, pointer) {
      clock += dt; time.tick(dt); pulse = damp(pulse, 0, 7, dt);
      lamps.forEach((lamp, i) => {
        let goal = lamp.goal;
        if (mood === 'check') goal = .25 + .75 * Math.max(0, Math.sin(clock * 7 - i * 1.25));
        lamp.now = damp(lamp.now, goal, mood === 'check' ? 14 : 6, dt);
        const level = lamp.now + (i ? 0 : pulse * .16);
        lamp.light.intensity = level * lamp.full;
        lamp.beam.material.uniforms.power.value = level * (i ? .1 : .17);
        lamp.light.color.copy(lamp.tint).lerp(red, alarm); lamp.beam.material.uniforms.color.value.copy(lamp.light.color);
        lamp.glow.material.opacity = level * .8; lamp.bulb.material.color.copy(lamp.light.color).multiplyScalar(.12 + level);
        if (i) {
          const sway = mood === 'done' ? Math.sin(clock * .9 + i * 1.7) * 1.1 : 0;
          lamp.light.target.position.set(lamp.aim.x + sway, lamp.aim.y, lamp.aim.z);
          lamp.holder.lookAt(lamp.light.target.position);
        }
      });
      halves.forEach(half => { half.scale.x = 1 - open * .7; half.rotation.y = Math.sin(clock * .5) * .004; });
      screen.material.color.setScalar(open * .8);
      back.intensity = open * 18;
      house.intensity = .2 + open * .25; wash.intensity = 16 * lamps[0].now + open * 20;
      const p = dustShape.attributes.position;
      for (let i = 0; i < count; i++) { p.setY(i, (p.getY(i) + dt * .05) % 7); p.setX(i, p.getX(i) + Math.sin(clock * .3 + i) * dt * .04); }
      p.needsUpdate = true;
      const tall = camera.aspect < .8;
      camera.position.set(pointer.x * .5 * (1 - push), 2.5 - pointer.y * .16 - push * .1, (tall ? 14.5 : 12.2) - push * 5.2);
      camera.lookAt(0, 2.85 - push * .05, -.5);
    }
  };
}
