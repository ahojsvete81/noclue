// NoCLUE Bot - interactive three.js version of the Blender mascot.
// The model (noclue-bot.glb) is exported by assets/mascot/noclue_mascot.py; pose() mirrors the Blender one.
// Blender is Z-up, glTF/three is Y-up: blender (x, y, z) -> three (x, z, -y).
import * as THREE from 'three';
import { GLTFLoader } from 'three/addons/loaders/GLTFLoader.js';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';

const params = new URLSearchParams(location.search);
const EMBED = params.has('embed');           // compact mode for <iframe> embeds
const T = 120, FPS = 24, TAU = Math.PI * 2, S = 0.001;

const LINES_IDEA = [
  'Got it! Six steps: 2 human, 2 agents, 2 deterministic.',
  'Elementary, my dear pipeline.',
  'Eureka! Let’s wire it into a report.',
  'Ship it! 🚀',
  'The clue was in the data all along.',
  'Plot twist: the agent did it.',
];
const LINES_TALK = [
  'I have no clue… yet.',
  'It works on my machine.',
  'Coffee → code → clue.',
  'Have you tried turning the pipeline off and on again?',
  'Hackathon rule #1: demo beats perfect.',
  'Deterministic steps never lie. Agents… sometimes improvise.',
  'Read, think, write. Repeat.',
  'git commit -m "found a clue"',
];
const pick = (a) => a[Math.floor(Math.random() * a.length)];

// ------------------------------------------------------------------ math helpers (same as Blender)
const clamp = (x, a = 0, b = 1) => Math.max(a, Math.min(b, x));
const seg = (f, a, b) => clamp((f - a) / (b - a));
const sstep = (t) => t * t * (3 - 2 * t);
const outBack = (t, s = 2) => { t -= 1; return 1 + (s + 1) * t ** 3 + s * t ** 2; };
const inBack = (t, s = 2) => (s + 1) * t ** 3 - s * t ** 2;
const bump = (f, a, b) => (f >= a && f <= b ? Math.sin(Math.PI * seg(f, a, b)) : 0);
const lerp = (a, b, t) => a + (b - a) * t;
function keys(f, kf) {
  for (let i = 0; i < kf.length - 1; i++) {
    const [f0, v0] = kf[i], [f1, v1] = kf[i + 1];
    if (f >= f0 && f <= f1) {
      const t = sstep(seg(f, f0, f1));
      return Array.isArray(v0) ? v0.map((a, k) => lerp(a, v1[k], t)) : lerp(v0, v1, t);
    }
  }
  return kf[kf.length - 1][1];
}
function pop(f, aIn, bIn, aOut, bOut) {
  if (f < aIn || f >= bOut) return 0;
  if (f < bIn) return outBack(seg(f, aIn, bIn));
  if (f < aOut) return 1;
  return 1 - inBack(seg(f, aOut, bOut));
}

const LENS_L = [-0.42, -0.98, 0.97], LENS_R = [0.36, -0.98, 0.97];
const REST_R = [-0.88, -0.35, 0.45], UP_R = [-0.98, -0.3, 0.95];
const IDLE_L = [0.85, -0.3, 0.42], SCRATCH_L = [0.74, -0.3, 2.12], PUMP_L = [0.78, -0.2, 2.55];
const EYE_X = 0.28, EYE_Z = 1.68;

// ctl.lens / ctl.lensW: pointer-driven magnifier override (blender rig space)
function pose(f, ctl) {
  const p = {};
  const c = keys(f, [[0, 0], [44, 0], [50, 1], [62, 1], [66, 0], [120, 0]]);
  const h = keys(f, [[0, 0], [63, 0], [67, 1], [96, 1], [104, 0], [120, 0]]);
  p.c = c; p.h = h;

  let hr = keys(f, [[0, LENS_L], [11, LENS_R], [22, LENS_L], [33, LENS_R], [46, REST_R], [66, REST_R],
    [72, UP_R], [90, UP_R], [102, REST_R], [114, LENS_L], [120, LENS_L]]);
  if (ctl.lensW > 0) hr = hr.map((v, i) => lerp(v, ctl.lens[i], ctl.lensW));
  const hl = keys(f, [[0, IDLE_L], [46, IDLE_L], [52, SCRATCH_L], [62, SCRATCH_L], [70, PUMP_L],
    [90, PUMP_L], [102, IDLE_L], [120, IDLE_L]]);
  const scratch = 0.07 * Math.sin(TAU * f / 5) * bump(f, 50, 64);
  const pump = 0.12 * Math.sin(TAU * f / 10) * bump(f, 70, 92);
  p.handR = hr;
  p.handL = [hl[0] + scratch * 0.5, hl[1], hl[2] + scratch + pump];

  let search = clamp(1 - seg(f, 40, 48) + seg(f, 104, 116));
  search = Math.max(search, ctl.lensW);
  const lensX = hr[0], lensZ = hr[2] + 0.7;

  const hop = 0.6 * bump(f, 66, 82);
  const squash = 0.1 * bump(f, 59, 66) - 0.07 * bump(f, 66, 74) + 0.06 * bump(f, 82, 88);
  p.rigZ = 0.95 + 0.07 * Math.sin(TAU * f / 40) + hop;
  p.rigScale = [1 + squash * 0.6, 1 + squash * 0.6, 1 - squash];
  p.rigSpin = TAU * sstep(seg(f, 66, 86));
  p.rigTilt = 0.05 * Math.sin(TAU * f / 60) * (1 - h);

  p.headTurn = 0.4 * lensX * search;
  p.headTilt = -0.2 * c + 0.06 * h * Math.sin(TAU * f / 12);
  p.headNod = 0.06 * c - 0.25 * (lensZ - EYE_Z) * search;

  const blink = Math.max(bump(f, 24, 29), bump(f, 106, 111), ctl.blink || 0);
  const lookX = 0.06 * (lensX / 0.4) * search;
  const lookZ = 0.05 * c + 0.08 * clamp(lensZ - EYE_Z, -0.6, 0.6) * search;
  p.eyes = [-1, 1].map((side) => {
    const d2 = (lensX - side * EYE_X) ** 2 + (lensZ - EYE_Z) ** 2;
    const mag = 1 + 0.5 * Math.exp(-d2 / 0.02) * search;
    const [sx, sz, rot] = side < 0 ? [1, 1 - 0.6 * c, 0.35 * c] : [1 + 0.15 * c, 1 + 0.25 * c, -0.1 * c];
    const vis = 1 - h;
    return { x: side * EYE_X + lookX, z: 0.68 + lookZ, sx: Math.max(mag * sx * vis, S),
      sz: Math.max(mag * sz * vis * (1 - 0.92 * blink), S), rot };
  });
  p.happy = Math.max(h, S);
  p.mouth = { s: Math.max(1 - h, S), rot: 0.4 * c + 0.08 * Math.sin(TAU * f / 8) * c, x: 0.05 * c };
  p.smile = Math.max(h, S);
  p.blush = Math.max(Math.max(h, ctl.blush || 0), S);
  p.chest = [Math.max((1 - c) * (1 - h), S), Math.max(c * (1 - h), S), Math.max(h, S)];
  p.antenna = Math.floor(f / 10) % 2 === 0 ? 1 : 0.15;

  p.q = Math.max(pop(f, 48, 56, 60, 65), S);
  p.qZ = 3.55 + 0.1 * Math.sin(TAU * f / 24) + (p.rigZ - 0.95);
  p.qWobble = [0.25 * Math.sin(TAU * f / 30), 0.5 * Math.sin(TAU * f / 40)];
  p.bulb = Math.max(pop(f, 62, 70, 94, 100), S);
  p.bulbZ = 3.72 + 0.06 * Math.sin(TAU * f / 12) + (p.rigZ - 0.95) * 0.7;
  p.rays = [1 + 0.25 * Math.sin(TAU * f / 8), TAU * f / 60];
  p.flame = 1 + 0.18 * Math.sin(TAU * f / 3) + 0.1 * Math.sin(TAU * f / 5) + 0.8 * bump(f, 64, 80);

  const t = seg(f, 66, 90);
  p.sparks = [];
  for (let i = 0; i < 9; i++) {
    const a = (i / 9) * TAU + 0.3, r = 0.4 + 1.25 * sstep(t);
    const k = bump(f, 66, 90) * (0.07 + 0.03 * (i % 3));
    p.sparks.push([r * Math.cos(a), r * Math.sin(a) * 0.8, Math.max(k, S)]);
  }
  p.propL = [2.0 + 0.12 * Math.sin(TAU * f / 60), 0.35 * Math.sin(TAU * f / 120)];
  p.propR = [2.3 + 0.12 * Math.sin(TAU * f / 60 + 2), -0.35 * Math.sin(TAU * f / 120)];
  return p;
}

// ------------------------------------------------------------------ renderer / scene
const stage = document.getElementById('stage');
const renderer = new THREE.WebGLRenderer({ antialias: true });
renderer.setPixelRatio(Math.min(devicePixelRatio, 2));
renderer.toneMapping = THREE.AgXToneMapping;
renderer.toneMappingExposure = 0.95;
renderer.shadowMap.enabled = true;
renderer.shadowMap.type = THREE.PCFSoftShadowMap;
stage.appendChild(renderer.domElement);

const scene = new THREE.Scene();
scene.background = (() => {
  const c = document.createElement('canvas');
  c.width = c.height = 512;
  const g = c.getContext('2d');
  const grd = g.createRadialGradient(256, 210, 20, 256, 256, 380);
  grd.addColorStop(0, '#2a2560');
  grd.addColorStop(0.55, '#141432');
  grd.addColorStop(1, '#0b0e1f');
  g.fillStyle = grd;
  g.fillRect(0, 0, 512, 512);
  const tex = new THREE.CanvasTexture(c);
  tex.colorSpace = THREE.SRGBColorSpace;
  return tex;
})();
const pmrem = new THREE.PMREMGenerator(renderer);
scene.environment = pmrem.fromScene(new RoomEnvironment(), 0.04).texture;
scene.environmentIntensity = 0.45;

const camera = new THREE.PerspectiveCamera(32, 1, 0.1, 100);
const target = new THREE.Vector3(0, 1.75, 0);
camera.position.set(0, 3.0, 12);
const controls = new OrbitControls(camera, renderer.domElement);
controls.target.copy(target);
controls.enablePan = false;
controls.enableDamping = true;
controls.minDistance = 7;
controls.maxDistance = 18;
controls.minPolarAngle = 0.5;
controls.maxPolarAngle = Math.PI / 2 - 0.04;
controls.enableZoom = !EMBED;

// lights
const key = new THREE.DirectionalLight(0xfff2e0, 2.1);
key.position.set(-1.5, 9, 2.5);
key.castShadow = true;
key.shadow.mapSize.set(2048, 2048);
Object.assign(key.shadow.camera, { left: -4, right: 4, top: 4, bottom: -4, near: 1, far: 20 });
key.shadow.radius = 6;
key.shadow.bias = -0.0005;
scene.add(key);
const fill = new THREE.DirectionalLight(0xbfd6ff, 0.6);
fill.position.set(4, 1.8, 6);
scene.add(fill);
const rimPink = new THREE.PointLight(0xff73cc, 40, 20, 1.6);
rimPink.position.set(4.5, 4.5, -4.5);
scene.add(rimPink);
const rimCyan = new THREE.PointLight(0x66e6ff, 32, 20, 1.6);
rimCyan.position.set(-4.5, 3.5, -4);
scene.add(rimCyan);
const flameLight = new THREE.PointLight(0x5cf6ff, 3, 3, 2);
scene.add(flameLight);

// floor: shadow + soft stage glow + ring
const floor = new THREE.Mesh(new THREE.CircleGeometry(12, 64), new THREE.ShadowMaterial({ opacity: 0.35 }));
floor.rotation.x = -Math.PI / 2;
floor.receiveShadow = true;
scene.add(floor);
const glowTex = (() => {
  const c = document.createElement('canvas');
  c.width = c.height = 256;
  const g = c.getContext('2d');
  const grd = g.createRadialGradient(128, 128, 0, 128, 128, 128);
  grd.addColorStop(0, 'rgba(124,77,255,0.55)');
  grd.addColorStop(0.5, 'rgba(92,246,255,0.12)');
  grd.addColorStop(1, 'rgba(0,0,0,0)');
  g.fillStyle = grd;
  g.fillRect(0, 0, 256, 256);
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  return t;
})();
const glow = new THREE.Mesh(new THREE.PlaneGeometry(7, 7),
  new THREE.MeshBasicMaterial({ map: glowTex, transparent: true, depthWrite: false, blending: THREE.AdditiveBlending }));
glow.rotation.x = -Math.PI / 2;
glow.position.y = 0.005;
scene.add(glow);
const ring = new THREE.Mesh(new THREE.RingGeometry(2.6, 2.63, 128),
  new THREE.MeshBasicMaterial({ color: 0x5cf6ff, transparent: true, opacity: 0.35 }));
ring.rotation.x = -Math.PI / 2;
ring.position.y = 0.01;
scene.add(ring);

// floating "clue" particles
const dust = (() => {
  const n = 260, pos = new Float32Array(n * 3), col = new Float32Array(n * 3);
  const palette = [new THREE.Color('#5cf6ff'), new THREE.Color('#ff4f9a'), new THREE.Color('#ffc93c'), new THREE.Color('#ffffff')];
  for (let i = 0; i < n; i++) {
    pos.set([(Math.random() - 0.5) * 16, Math.random() * 8, (Math.random() - 0.5) * 12 - 2], i * 3);
    palette[i % 4].toArray(col, i * 3);
  }
  const g = new THREE.BufferGeometry();
  g.setAttribute('position', new THREE.BufferAttribute(pos, 3));
  g.setAttribute('color', new THREE.BufferAttribute(col, 3));
  const m = new THREE.PointsMaterial({ size: 0.045, vertexColors: true, transparent: true, opacity: 0.7, depthWrite: false });
  const pts = new THREE.Points(g, m);
  scene.add(pts);
  return pts;
})();

// post-processing (bloom makes the eyes, flame and idea bulb glow)
const composer = new EffectComposer(renderer);
composer.addPass(new RenderPass(scene, camera));
const bloom = new UnrealBloomPass(new THREE.Vector2(1, 1), 0.4, 0.3, 1.4);
composer.addPass(bloom);
composer.addPass(new OutputPass());

function resize() {
  const w = innerWidth, h = innerHeight;
  renderer.setSize(w, h);
  composer.setSize(w, h);
  camera.aspect = w / h;
  // keep the whole bot in frame on portrait screens
  camera.fov = w / h < 1 ? 32 / Math.max(w / h, 0.55) : 32;
  camera.updateProjectionMatrix();
}
addEventListener('resize', resize);
resize();

// ------------------------------------------------------------------ tartan texture for the deerstalker
function tartanTexture() {
  const c = document.createElement('canvas');
  c.width = c.height = 256;
  const g = c.getContext('2d');
  g.fillStyle = '#d9bc8c';
  g.fillRect(0, 0, 256, 256);
  g.fillStyle = 'rgba(122,82,48,0.55)';
  for (let i = 0; i < 256; i += 64) { g.fillRect(i, 0, 26, 256); g.fillRect(0, i, 256, 26); }
  g.fillStyle = 'rgba(179,38,46,0.9)';
  for (let i = 44; i < 256; i += 64) { g.fillRect(i, 0, 4, 256); g.fillRect(0, i, 256, 4); }
  const t = new THREE.CanvasTexture(c);
  t.colorSpace = THREE.SRGBColorSpace;
  t.wrapS = t.wrapT = THREE.RepeatWrapping;
  t.repeat.set(5, 3);
  t.anisotropy = 8;
  return t;
}

// ------------------------------------------------------------------ load the bot
const N = {};               // nodes by name
let armR, armL;
const hoseMat = new THREE.MeshStandardMaterial({ color: 0x2e3150, roughness: 0.45 });
const clickable = { hat: [], bot: [], q: [] };

new GLTFLoader().load('noclue-bot.glb', (gltf) => {
  const root = gltf.scene;
  const tartan = tartanTexture();
  root.traverse((o) => {
    N[o.name] = o;
    if (!o.isMesh) return;
    o.castShadow = true;
    o.receiveShadow = true;
    const m = o.material;
    if (m.name === 'tartan') { m.map = tartan; m.color.set(0xffffff); m.roughness = 0.85; }
    if (m.name === 'glass') { m.transparent = true; m.opacity = 0.35; m.roughness = 0; m.metalness = 0; m.envMapIntensity = 2; o.castShadow = false; }
    // Blender emission strengths are tuned for Cycles; tame them for realtime bloom
    if (m.emissiveIntensity > 1 && !m.userData.tamed) { m.emissiveIntensity *= 0.32; m.userData.tamed = true; }
    if (m.name === 'red') m.userData.base = m.emissiveIntensity;
  });
  for (const n of ['bulbGlass', 'flameCone', 'lens']) N[n] && (N[n].castShadow = false);
  scene.add(root);

  N.hat.traverse((o) => o.isMesh && clickable.hat.push(o));
  N.rig.traverse((o) => o.isMesh && !clickable.hat.includes(o) && clickable.bot.push(o));
  clickable.q.push(N.qmark);

  const tube = () => new THREE.Mesh(new THREE.BufferGeometry(), hoseMat);
  armR = tube(); armL = tube();
  armR.castShadow = armL.castShadow = true;
  N.rig.add(armR, armL);
  document.getElementById('loading').remove();
  requestAnimationFrame(loop);
}, undefined, (err) => {
  const el = document.getElementById('loading');
  el.classList.add('err');
  el.textContent = 'Could not load the bot (' + (err.message || err) + '). Serve this folder over http(s).';
});

// blender -> three conversions
const pos3 = (o, [x, y, z]) => o.position.set(x, z, -y);
const v3 = ([x, y, z]) => new THREE.Vector3(x, z, -y);

function updateArm(mesh, sx, hand) {
  const sh = [sx * 0.6, 0, 0.62];
  const mid = sh.map((a, i) => (a + hand[i]) / 2);
  const elbow = [mid[0] + sx * 0.18, mid[1] + 0.05, mid[2] - 0.12];
  const curve = new THREE.CatmullRomCurve3([v3(sh), v3(elbow), v3(hand)]);
  mesh.geometry.dispose();
  mesh.geometry = new THREE.TubeGeometry(curve, 28, 0.065, 12, false);
}

function applyPose(p, extra) {
  const { rig, head, hat } = N;
  rig.position.y = p.rigZ;
  rig.scale.set(p.rigScale[0], p.rigScale[2], p.rigScale[1]);
  rig.rotation.set(0, p.rigSpin + extra.spin, -p.rigTilt, 'YZX');
  pos3(N.handR, p.handR);
  pos3(N.handL, p.handL);
  head.rotation.set(p.headNod, p.headTurn, -p.headTilt, 'YZX');
  [N.eyeL, N.eyeR].forEach((e, i) => {
    const d = p.eyes[i];
    e.position.x = d.x; e.position.y = d.z;
    e.scale.set(d.sx, d.sz, 1);
    e.rotation.set(0, 0, -d.rot);
  });
  N.happyL.scale.setScalar(p.happy); N.happyR.scale.setScalar(p.happy);
  N.mouth.scale.set(0.12 * p.mouth.s, 0.03 * p.mouth.s, 0.025);
  N.mouth.rotation.set(0, 0, -p.mouth.rot);
  N.mouth.position.x = p.mouth.x;
  N.smile.scale.setScalar(p.smile);
  for (const b of [N.blushL, N.blushR]) b.scale.set(0.09 * p.blush, 0.05 * p.blush, 0.02);
  [N.chestCode, N.chestQ, N.chestX].forEach((o, i) => o.scale.setScalar(p.chest[i]));
  N.antennaTip.material.emissiveIntensity = (N.antennaTip.material.userData.base || 2) * p.antenna;

  N.qmark.scale.setScalar(p.q);
  N.qmark.position.y = p.qZ;
  N.qmark.rotation.set(Math.PI / 2, p.qWobble[1], -p.qWobble[0], 'YZX');
  N.bulb.scale.setScalar(p.bulb);
  N.bulb.position.y = p.bulbZ;
  N.rays.scale.setScalar(p.rays[0]);
  N.rays.rotation.z = -p.rays[1];
  N.flame.scale.set(1, p.flame, 1);
  p.sparks.forEach(([x, z, k], i) => {
    const s = N['spark' + i];
    s.position.set(x, p.bulbZ + z, 0.2);
    s.scale.setScalar(k);
  });
  N.propCode.position.y = p.propL[0];
  N.propCode.rotation.set(Math.PI / 2, p.propL[1], 0, 'YZX');
  N.propBraces.position.y = p.propR[0];
  N.propBraces.rotation.set(Math.PI / 2, p.propR[1], 0, 'YZX');

  hat.position.y = 1.12 + extra.hatY;
  hat.rotation.set(extra.hatTilt, extra.hatSpin, 0, 'YZX');

  updateArm(armR, -1, p.handR);
  updateArm(armL, 1, p.handL);
  flameLight.position.set(0, p.rigZ - 0.45, -0.2);
  flameLight.intensity = 2 + 1.5 * p.flame;
}

// ------------------------------------------------------------------ interaction
const bubble = document.getElementById('bubble');
const hint = document.getElementById('hint');
let bubbleUntil = 0, typer = 0;
function say(text, ms = 3200) {
  clearInterval(typer);
  bubble.textContent = '';
  bubble.classList.add('show');
  let i = 0;
  typer = setInterval(() => { bubble.textContent = text.slice(0, ++i); if (i >= text.length) clearInterval(typer); }, 22);
  bubbleUntil = performance.now() + ms + text.length * 22;
}
const headWorld = new THREE.Vector3();
function placeBubble(now) {
  if (bubble.classList.contains('show') && now > bubbleUntil) bubble.classList.remove('show');
  N.head.getWorldPosition(headWorld);
  headWorld.add(new THREE.Vector3(0.5, 2.0, 0)).project(camera);
  const x = (headWorld.x * 0.5 + 0.5) * innerWidth, y = (-headWorld.y * 0.5 + 0.5) * innerHeight;
  bubble.style.left = Math.min(Math.max(x, 12), innerWidth - 240) + 'px';
  bubble.style.top = Math.max(y, 90) + 'px';
}

let f = Number(params.get('f')) || 0, lensW = 0, lastMove = -1e9, dragging = false, interacted = false;
const pointer = new THREE.Vector2(), lensTarget = [0, -0.98, 0.97];
const extra = { spin: 0, hatY: 0, hatSpin: 0, hatTilt: 0 };
let hatT = -1, blushUntil = 0;

function onMove(e) {
  const r = renderer.domElement.getBoundingClientRect();
  pointer.set(((e.clientX - r.left) / r.width) * 2 - 1, -((e.clientY - r.top) / r.height) * 2 + 1);
  lastMove = performance.now();
  if (!interacted) { interacted = true; setTimeout(() => (hint.style.opacity = 0), 4000); }
}
renderer.domElement.addEventListener('pointermove', onMove);
controls.addEventListener('start', () => (dragging = true));
controls.addEventListener('end', () => (dragging = false));

let downAt = null;
renderer.domElement.addEventListener('pointerdown', (e) => (downAt = [e.clientX, e.clientY]));
renderer.domElement.addEventListener('pointerup', (e) => {
  if (!downAt || Math.hypot(e.clientX - downAt[0], e.clientY - downAt[1]) > 6) return;
  onMove(e);
  const ray = new THREE.Raycaster();
  ray.setFromCamera(pointer, camera);
  if (ray.intersectObjects(clickable.hat, false).length) return tipHat();
  if (ray.intersectObjects(clickable.q, false).length) return say('No clue! 🤷');
  if (ray.intersectObjects(clickable.bot, false).length) {
    if (Math.random() < 0.35) { blushUntil = performance.now() + 2200; say(pick(['Hey, that tickles!', 'Beep boop 😳', 'Careful, I’m running in prod.'])); return; }
    return idea();
  }
});
renderer.domElement.addEventListener('pointermove', (e) => {
  if (!N.rig) return;
  const ray = new THREE.Raycaster();
  ray.setFromCamera(pointer, camera);
  renderer.domElement.style.cursor = ray.intersectObjects([...clickable.bot, ...clickable.hat, ...clickable.q], false).length ? 'pointer' : 'grab';
});

function idea() {
  if (f > 56 && f < 100) { say(pick(LINES_IDEA)); return; }
  f = 56;
  lastMove = -1e9;
  setTimeout(() => say(pick(LINES_IDEA)), 450);
}
function tipHat() { hatT = performance.now(); say(pick(['Elementary!', '*tips hat*', 'Detective mode: ON'])); }
document.getElementById('btnIdea').onclick = idea;
document.getElementById('btnHat').onclick = tipHat;
document.getElementById('btnTalk').onclick = () => say(pick(LINES_TALK));
addEventListener('keydown', (e) => {
  if (e.code === 'Space') { e.preventDefault(); idea(); }
  if (e.key === 'h') tipHat();
});
if (EMBED) {
  for (const id of ['controls', 'hint']) document.getElementById(id).style.display = 'none';
  document.querySelector('header').style.display = 'none';
}

// ------------------------------------------------------------------ main loop
let prev = performance.now();
function loop(now) {
  const dt = Math.min((now - prev) / 1000, 0.1);
  prev = now;
  controls.update();

  const active = !dragging && now - lastMove < 2500;
  const inSearch = f < 44;
  lensW += ((active && inSearch ? 1 : 0) - lensW) * Math.min(1, dt * 6);
  // magnifier follows the pointer while the bot is searching
  lensTarget[0] = clamp(pointer.x * 1.1, -0.75, 0.75);
  lensTarget[2] = clamp(0.97 + pointer.y * 0.75, 0.45, 1.5);

  const prevF = f;
  if (!params.has('freeze')) f += dt * FPS;
  if (active && inSearch && f >= 40) f -= 40;   // keep searching while the user plays
  if (f >= T) f -= T;

  // occasional comments from the bot itself
  if (prevF < 51 && f >= 51 && now > bubbleUntil && Math.random() < 0.5) say(pick(['Hmm… no clue. 🤔', 'Where did that clue go?', 'Zero clues found.']), 1800);
  if (prevF < 67 && f >= 67 && now > bubbleUntil && Math.random() < 0.5) say(pick(LINES_IDEA), 2200);

  // hat hop (0.9 s)
  if (hatT > 0) {
    const t = (now - hatT) / 900;
    if (t >= 1) { hatT = -1; extra.hatY = extra.hatSpin = extra.hatTilt = 0; }
    else { extra.hatY = 1.1 * Math.sin(Math.PI * t); extra.hatSpin = TAU * sstep(t); extra.hatTilt = 0.4 * Math.sin(TAU * t); }
  }

  const p = pose(f, { lens: lensTarget, lensW, blush: now < blushUntil ? 1 : 0 });
  applyPose(p, extra);

  dust.rotation.y += dt * 0.02;
  dust.position.y = Math.sin(now / 4000) * 0.2;
  ring.material.opacity = 0.25 + 0.15 * Math.sin(now / 600);
  placeBubble(now);
  composer.render();
  requestAnimationFrame(loop);
}
