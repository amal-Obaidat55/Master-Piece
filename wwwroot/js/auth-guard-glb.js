import * as THREE from 'three';

const smooth = n => THREE.MathUtils.smoothstep(n, 0, 1);
const damp = THREE.MathUtils.damp;

// In v2 each digit is a separate contiguous island, with a matching nail
// in the second mesh. Keep the knuckles anchored and the source GLB intact.
function fitFingers(rig) {
  const hands = rig.getObjectByName('Hands').geometry;
  const nails = rig.getObjectByName('Nails').geometry;
  if (hands.attributes.position.count !== 10296 || nails.attributes.position.count !== 2520) return;
  for (let side = 0; side < 2; side++) {
    for (let finger = 0; finger < 5; finger++) {
      const thumb = finger === 4;
      const start = (side * 6 + finger + 1) * 858;
      const centre = new THREE.Vector3(), point = new THREE.Vector3();
      for (let i = start; i < start + 858; i++) centre.add(point.fromBufferAttribute(hands.attributes.position, i));
      centre.divideScalar(858);
      const base = thumb ? .89 : .856;
      const width = thumb ? .78 : .71;
      function resize(geometry, first, count) {
        const position = geometry.attributes.position;
        for (let i = first; i < first + count; i++) {
          point.fromBufferAttribute(position, i);
          const length = base - point.y;
          const taper = 1 - (1 - width) * smooth((length + .016) / .032);
          const straighten = side === 1 && !thumb ? smooth(length / .095) : 0;
          const x = centre.x + (point.x - centre.x) * taper - .019 * straighten - (side === 1 && thumb ? .017 * taper : 0);
          const z = centre.z + (point.z - centre.z) * taper + (thumb ? .023 * smooth(length / .073) : .010 * straighten);
          position.setXYZ(i, x, base - length * (thumb ? .68 : .74), z);
        }
      }
      resize(hands, start, 858);
      resize(nails, (side * 5 + finger) * 252, 252);
    }
  }
  for (const geometry of [hands, nails]) {
    geometry.attributes.position.needsUpdate = true;
    geometry.computeVertexNormals();
    geometry.computeBoundingBox();
    geometry.computeBoundingSphere();
  }
}

// The supplied Blender rig uses bone-local axes. Apply gestures in the model's
// rest space, pivoting inside the sleeve rather than at the offset bone origin.
function joint(bone, pivot) {
  const basis = bone.parent.getWorldQuaternion(new THREE.Quaternion());
  const inverse = basis.clone().invert();
  const centre = new THREE.Vector3(...pivot).sub(bone.getWorldPosition(new THREE.Vector3())).applyQuaternion(inverse);
  const rotation = new THREE.Quaternion(), euler = new THREE.Euler(), offset = new THREE.Vector3();
  const position = bone.position.clone(), orientation = bone.quaternion.clone();
  return {
    reset() { bone.position.copy(position); bone.quaternion.copy(orientation); },
    turn(x, y, z) {
      rotation.setFromEuler(euler.set(x, y, z, 'ZXY')).premultiply(inverse).multiply(basis);
      bone.position.add(centre).sub(offset.copy(centre).applyQuaternion(rotation));
      bone.quaternion.premultiply(rotation);
    }
  };
}

export function createGuard({ scene, url, contact, reduced }) {
  let model, loading, resolveWave;
  let clock = 0, post = 0, raise = 0, wave = 0, greeting = 0, aside = 0, from = 3.4, gaze = 0;
  const lamp = new THREE.PointLight(0xffeee1, 0, 5.5, 1.3);
  lamp.position.set(-1.25, 2.45, 3.9);
  scene.add(lamp);

  async function load() {
    const { GLTFLoader } = await import('../lib/three/loaders/GLTFLoader.js');
    const gltf = await new GLTFLoader().loadAsync(url.href);
    const rig = gltf.scene;
    fitFingers(rig);
    rig.updateMatrixWorld(true);
    const mixer = new THREE.AnimationMixer(rig);
    const action = name => mixer.clipAction(THREE.AnimationClip.findByName(gltf.animations, name)).play();
    const idle = action('Idle - breathing'), walk = action('Walk - loop');
    const upper = joint(rig.getObjectByName('UpperArmR'), [-.195, 1.433, 0]);
    const fore = joint(rig.getObjectByName('ForearmR'), [-.242, 1.183, 0]);
    const hand = joint(rig.getObjectByName('HandR'), [-.261, .949, .026]);
    const head = joint(rig.getObjectByName('Head'), [0, 1.56, 0]);
    const root = new THREE.Group();
    root.visible = false;
    root.scale.setScalar(1.12);
    root.add(rig);
    contact(.7, .52, 0, .012, .03, .9, root);
    scene.add(root);
    model = { root, mixer, idle, walk, upper, fore, hand, head };
    return true;
  }

  return {
    get root() { return model?.root; },
    load() {
      return loading ??= load().catch(error => {
        console.warn('The gate guard could not be loaded.', error);
        loading = null;
        return false;
      });
    },
    waved() { greeting = 0; return new Promise(done => { resolveWave = done; }); },
    update(dt, duty, pointer, edge) {
      if (!model) return;
      const { root, mixer, idle, walk, upper, fore, hand, head } = model;
      const on = !!duty;
      if (!post) from = Math.min(4.2, edge + .5);
      post = reduced ? +on : THREE.MathUtils.clamp(post + dt * (on ? 1.95 : -2.925) / from, 0, 1);
      const stop = duty === 'stop' && post > .91;
      raise = reduced ? +stop : THREE.MathUtils.clamp(raise + dt * (stop ? 1.65 : -2.5), 0, 1);
      wave = damp(wave, duty === 'greet' && post > .9 ? 1 : 0, 6, dt);
      if (duty === 'greet' && wave > .8 && resolveWave && (greeting += dt) > 1) {
        resolveWave(); resolveWave = null;
      }
      aside = THREE.MathUtils.clamp(aside + (duty === 'aside' ? dt / .95 : on ? 0 : -dt / .7), 0, 1);
      root.visible = post > 0;
      lamp.intensity = 5.4 * post * (1 - aside * .5);
      if (!root.visible) return;

      clock += dt;
      const invite = smooth(aside), leaving = Math.sin(aside * Math.PI);
      const gait = smooth((1 - post) * from / .5), stride = Math.max(gait, leaving);
      root.position.set(from * (1 - post) + 1.5 * invite * post, 0, 1.3);
      root.rotation.y = (on ? -1.35 : 1.35) * gait + leaving * 1.05 - invite * .42;
      // Clear the previous gesture before the mixer samples even constant tracks.
      upper.reset(); fore.reset(); hand.reset(); head.reset();
      idle.setEffectiveWeight(1 - stride);
      walk.setEffectiveWeight(stride).setEffectiveTimeScale(1.45 * stride);
      mixer.update(reduced ? 0 : dt);

      const palm = smooth(raise), elbow = smooth(raise * 1.13), wrist = smooth((raise - .23) / .77);
      const shake = reduced ? 0 : Math.sin(clock * 8) * .24 * wave;
      gaze = damp(gaze, reduced ? 0 : pointer.x * .23, 5, dt);
      head.turn(.05 * wave + .07 * Math.sin(raise * Math.PI) + .08 * invite, gaze * Math.max(palm, wave), -.045 * wave);
      upper.turn(-1.04 * palm - .2 * wave, -.32 * palm, -.14 * palm - 1.12 * wave - .72 * invite);
      fore.turn(-1.70 * elbow, 1.19 * elbow - 1.3 * wave, -1.48 * wave + shake - .22 * invite);
      hand.turn(-.34 * wrist, .19 * wrist - .27 * wave, -.39 * wrist + shake * .4);
    }
  };
}
