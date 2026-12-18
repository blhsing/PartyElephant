// Party Elephant phone page: the player's own kart on the kart pick screen (pickscreen.js), as on the TV (game/src/Screens/PickKarts.cs): the real
// Rally Dasher glb (car 0, the kart every human drives in Rally and Pop) in the picked paint and pattern, a studio miniature turning slowly
// (art direction: astra, stage 3 job A). Orthographic camera 22° above, the nose towards screen right at the 54° hero angle, a 38°..70° sweep
// over 12 s, a 220 ms hop on a paint change, settled at 54° and still once the player is ready; a soft contact shadow under it.
// Light: one WebGL2 canvas drawn through models3d.js / glb.js (loaded on demand, so the pick screen stays light), 30 fps at most, nothing while the
// page is hidden or the kart stands still. Fallback (no WebGL2, the Basic graphics level, a model that does not load, a lost context): the same
// pose pre-rendered in Blender (assets-src/ui/build_pick_kart.py): three 4 x 3 WebP sheets (plain, dots, stripes; the 12 hues of each tone).
//
//   const k = pickKart();  el.append(k.el);  k.set(paint, ready);  ...  k.destroy();
import { mMul, mLookAt, mTRS, qAxis, slotColors } from './gl3d.js';
import { isIOSDevice, IOS_DPR_CAP } from './gpucaps.js';

export const HERO = 54, SWEEP = 16, PERIOD = 12, ELEV = 22;
const DEG = Math.PI / 180;
/**
 * The Dasher's projected bounds over its whole sweep (u: screen right, v: screen up, metres; the tyres on y = 0), its footprint and wheel hubs:
 * measured by PickKarts.Measure on the TV (the log line "pick karts: ... sweep bounds") — change both with the model.
 */
export const DASHER = { u: [-1.3038, 1.2659], v: [-0.3677, 1.0333], foot: [1.605, 2.412], wheels: [[-0.61, -0.69], [0.61, -0.70], [-0.63, 0.76], [0.63, 0.76]] };
/** RallyCars.All order (PlayerView.car ids, models3d.js CAR_FILES): the car a player races, shown by the pick. */
export const CAR_IDS = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking'];
/** The same measures for every car (PickKarts.Measure, log lines "pick karts: car N ..."; index = CAR_IDS). */
const W2 = [[-0.62, -0.72], [0.62, -0.72], [-0.61, 0.73], [0.61, 0.73]];
export const CAR_FIT = [DASHER,
  { u: [-1.3130, 1.3180], v: [-0.3739, 1.3166], foot: [1.551, 2.402], wheels: [[-0.63, -0.68], [0.63, -0.68], [-0.63, 0.73], [0.63, 0.73]] },
  { u: [-1.3392, 1.4050], v: [-0.4440, 1.4812], foot: [1.720, 2.516], wheels: [[-0.63, -0.55], [0.63, -0.55], [-0.64, 0.79], [0.64, 0.79]] },
  { u: [-1.2577, 1.2927], v: [-0.3724, 1.4869], foot: [1.541, 2.493], wheels: W2 },
  { u: [-1.2157, 1.2664], v: [-0.3793, 1.4963], foot: [1.554, 2.395], wheels: W2 },
  { u: [-1.2768, 1.2663], v: [-0.3793, 1.3378], foot: [1.554, 2.460], wheels: W2 }];
export const carIndex = (id) => Math.max(0, CAR_IDS.indexOf(id));
/** The roster thumbnails (build_icons.py pickmini set): per car one 12 x 3 sheet of 96 x 54 tiles, column = hue, row = tone, at one common scale. */
export const MINI = { w: 96, h: 54, cols: 12, url: (car) => new URL(`../img/pick/mini_${CAR_IDS[car] || CAR_IDS[0]}.webp`, import.meta.url).href };
/** A kart thumbnail (car index or id, paint 0..35) as a CSS sprite of its car's sheet: a span the caller sizes (16:9). */
export function miniKart(car, paint, cls = '') {
  const c = typeof car === 'number' ? car : carIndex(car), p = ((paint | 0) % 36 + 36) % 36, hue = p % 12, tone = (p / 12) | 0;
  const el = document.createElement('span');
  el.className = 'pk-mini' + (cls ? ' ' + cls : '');
  el.setAttribute('aria-hidden', 'true');
  el.style.backgroundImage = `url(${MINI.url(c)})`;
  el.style.backgroundSize = '1200% 300%';
  el.style.backgroundPosition = `${(hue / 11) * 100}% ${tone * 50}%`;
  return el;
}
/** The fallback sheets: 4 columns x 3 rows of 288 x 162 tiles, hue h of a tone at column h % 4, row h / 4. */
export const SHEET = { w: 288, h: 162, cols: 4, url: (tone) => new URL(`../img/pick/dasher_pick_${['plain', 'dots', 'stripes'][tone]}.webp`, import.meta.url).href };
const FRAME_MS = 1000 / 30;
const BACKING_MAX = [384, 216];

/** The camera fit (KartFit for the pick: 90 % of the width, 86 % of the height): orthographic height and target in world space. */
export function pickFit(aspect, b = DASHER) {
  const su = b.u[1] - b.u[0], sv = b.v[1] - b.v[0];
  const size = Math.max(sv / 0.86, su / (0.9 * aspect));
  const cu = (b.u[0] + b.u[1]) / 2, cv = (b.v[0] + b.v[1]) / 2 - 0.02 * size;
  const ce = Math.cos(ELEV * DEG), se = Math.sin(ELEV * DEG);
  // right = (-1, 0, 0), up = (0, cos, sin)
  return { size, target: [-cu, cv * ce, cv * se] };
}

/** Yaw (degrees, Godot's: counter-clockwise from above) at time t (s) of the shared sweep. */
export const sweepYaw = (t) => HERO + SWEEP * Math.sin((2 * Math.PI * t) / PERIOD);

/** A tile of the fallback sheets for a paint (0..35): { tone, x, y } in sheet pixels. */
export function sheetTile(paint) {
  const p = ((paint | 0) % 36 + 36) % 36, hue = p % 12, tone = (p / 12) | 0;
  return { tone, x: (hue % SHEET.cols) * SHEET.w, y: ((hue / SHEET.cols) | 0) * SHEET.h };
}

const SHADOW_VS = `#version 300 es
layout(location=0) in vec2 aP;
uniform mat4 uVP; uniform mat4 uM; uniform vec2 uSize;
out vec2 vP; out vec2 vUv;
void main() { vUv = aP * 0.5 + 0.5; vP = aP * 0.5 * uSize; gl_Position = uVP * uM * vec4(vP.x, 0.006, vP.y, 1.0); }`;
const SHADOW_FS = `#version 300 es
precision mediump float;
in vec2 vP; in vec2 vUv; out vec4 o;
uniform vec4 uWa; uniform vec4 uWb; uniform float uFade;
float contact(vec2 p, vec2 c) { vec2 q = (p - c) / vec2(0.135, 0.21); return exp(-2.2 * dot(q, q)); }
void main() {
  vec2 q = (vUv - 0.5) * 2.0; float r2 = dot(q, q);
  float a = 0.205 * exp(-2.7 * r2) * (1.0 - smoothstep(0.6, 1.0, r2));
  float w = contact(vP, uWa.xy) + contact(vP, uWa.zw) + contact(vP, uWb.xy) + contact(vP, uWb.zw);
  a = min(0.29, a + 0.12 * min(1.0, w)) * uFade;
  o = vec4(vec3(0.286, 0.2, 0.2) * a, a);
}`;

/** The pick screen's kart. opts: { mode: 'full'|'light' (test hook, else the phone's own choice), now: () => ms }. */
export function pickKart(opts = {}) {
  const el = document.createElement('div');
  el.className = 'pk-kart';
  el.setAttribute('aria-hidden', 'true');
  const canvas = document.createElement('canvas');
  el.append(canvas);
  const now = opts.now || (() => performance.now());
  const reduced = typeof matchMedia === 'function' && matchMedia('(prefers-reduced-motion: reduce)').matches;
  let paint = null, car = 0, ready = false, dead = false, raf = 0, last = 0, t0 = now();
  let yaw = HERO, yawFrom = HERO, readyAt = -1e9, unreadyAt = -1e9, changedAt = -1e9;
  let gl = null, fm = null, shadow = null, mode = 'pending';
  const sheets = new Map();
  let ctx2d = null;

  function size() {
    const r = canvas.getBoundingClientRect();
    const dpr = Math.min(globalThis.devicePixelRatio || 1, isIOSDevice() ? IOS_DPR_CAP : 2);
    const w = Math.max(1, Math.min(BACKING_MAX[0], Math.round(r.width * dpr))), h = Math.max(1, Math.min(BACKING_MAX[1], Math.round(r.height * dpr)));
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
    return r.width > 0 && r.height > 0;
  }

  // ---------------------------------------------------------------- fallback: the pre-rendered sheets
  function useFallback(why) {
    if (mode === 'image' || dead) return;
    mode = 'image';
    el.dataset.mode = 'image';
    el.dataset.why = why;
    if (fm) { try { fm.destroy(); } catch { /* */ } fm = null; }
    const c2 = document.createElement('canvas');
    canvas.replaceWith(c2);
    ctx2d = c2.getContext('2d');
    el.__canvas = c2;
    drawImage();
  }
  function sheet(tone, url = SHEET.url(tone)) {
    let s = sheets.get(tone);
    if (!s) {
      s = new Image();
      s.decoding = 'async';
      s.onload = () => drawImage();
      s.src = url;
      sheets.set(tone, s);
    }
    return s;
  }
  function drawImage() {
    if (!ctx2d || paint == null) return;
    const c = el.__canvas, r = c.getBoundingClientRect(), dpr = Math.min(globalThis.devicePixelRatio || 1, isIOSDevice() ? IOS_DPR_CAP : 2);
    c.width = Math.max(1, Math.min(BACKING_MAX[0], Math.round(r.width * dpr))); c.height = Math.max(1, Math.min(BACKING_MAX[1], Math.round(r.height * dpr)));
    ctx2d.clearRect(0, 0, c.width, c.height);
    if (car !== 0) {
      // another car than the Dasher (the garage): its roster thumbnail sheet (smaller, same pose)
      const mini = sheet('mini' + car, MINI.url(car)), p = ((paint | 0) % 36 + 36) % 36;
      if (mini.complete && mini.naturalWidth) ctx2d.drawImage(mini, (p % 12) * MINI.w, ((p / 12) | 0) * MINI.h, MINI.w, MINI.h, 0, 0, c.width, c.height);
      return;
    }
    const tile = sheetTile(paint), img = sheet(tile.tone);
    for (const t of [0, 1, 2]) if (t !== tile.tone) setTimeout(() => !dead && sheet(t), 400);
    if (img.complete && img.naturalWidth) ctx2d.drawImage(img, tile.x, tile.y, SHEET.w, SHEET.h, 0, 0, c.width, c.height);
  }

  // ---------------------------------------------------------------- live: the glb through models3d.js
  async function start() {
    if (opts.mode === 'light') return useFallback('option');
    gl = canvas.getContext('webgl2', { alpha: true, antialias: !isIOSDevice(), premultipliedAlpha: true, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots });
    if (!gl) return useFallback('no webgl2');
    canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); useFallback('context lost'); });
    let mod;
    try { mod = await import('./models3d.js'); } catch (e) { return useFallback('import'); }
    if (dead || mode === 'image') return;
    fm = mod.createFullModels(gl, { game: 'rally', avatars: false, mode: opts.mode === 'full' ? 'full' : undefined, log: () => {} });
    if (!fm) return useFallback('light models');
    mode = 'gl';
    el.dataset.mode = 'gl';
    fm.prefetch(['car0']);
    try { shadow = makeShadow(gl); } catch { shadow = null; }
    loop();
  }

  function makeShadow(g) {
    const compileProgram = (vs, fs) => {
      const mk = (type, src) => { const s = g.createShader(type); g.shaderSource(s, src); g.compileShader(s); if (!g.getShaderParameter(s, g.COMPILE_STATUS)) throw new Error(g.getShaderInfoLog(s)); return s; };
      const p = g.createProgram(); g.attachShader(p, mk(g.VERTEX_SHADER, vs)); g.attachShader(p, mk(g.FRAGMENT_SHADER, fs)); g.linkProgram(p);
      if (!g.getProgramParameter(p, g.LINK_STATUS)) throw new Error(g.getProgramInfoLog(p));
      return p;
    };
    const p = compileProgram(SHADOW_VS, SHADOW_FS);
    const vao = g.createVertexArray(); g.bindVertexArray(vao);
    const b = g.createBuffer(); g.bindBuffer(g.ARRAY_BUFFER, b);
    g.bufferData(g.ARRAY_BUFFER, new Float32Array([-1, -1, 1, -1, -1, 1, 1, 1]), g.STATIC_DRAW);
    g.enableVertexAttribArray(0); g.vertexAttribPointer(0, 2, g.FLOAT, false, 0, 0);
    g.bindVertexArray(null);
    const U = (n) => g.getUniformLocation(p, n);
    return { p, vao, uVP: U('uVP'), uM: U('uM'), uSize: U('uSize'), uWa: U('uWa'), uWb: U('uWb'), uFade: U('uFade') };
  }

  const VP = new Float32Array(16), P = new Float32Array(16), V = new Float32Array(16), M = new Float32Array(16);
  const wheelsStub = { step: () => ({ steer: 0, spin: 0 }) };

  /** Yaw and hop at time t (s): the shared sweep, ready eases to the hero angle (380 ms) and stays, unready blends back (450 ms). */
  function pose(t) {
    let moving = false, y;
    if (reduced) y = HERO;
    else if (ready) {
      const u = Math.min(1, Math.max(0, (t - readyAt) / 0.38)), e = 1 - (1 - u) ** 3;
      y = yawFrom + (HERO - yawFrom) * e; moving = u < 1;
    } else {
      const u = Math.min(1, Math.max(0, (t - unreadyAt) / 0.45)), e = u * u * (3 - 2 * u);
      y = yawFrom + (sweepYaw(t) - yawFrom) * e; moving = true;
    }
    const since = t - changedAt;
    const bump = !reduced && since >= 0 && since < 0.22 ? Math.sin(Math.PI * since / 0.22) : 0;
    if (bump) moving = true;
    return { yaw: y, bump, moving };
  }

  function draw() {
    if (!fm || !gl || !size()) return false;
    const t = (now() - t0) / 1000;
    const p = pose(t);
    yaw = p.yaw;
    const w = canvas.width, h = canvas.height, cf = CAR_FIT[car] || DASHER, fit = pickFit(w / h, cf);
    const hh = fit.size / 2, hw = hh * w / h, n = 0.05, f = 40;
    P.fill(0); P[0] = 1 / hw; P[5] = 1 / hh; P[10] = -2 / (f - n); P[14] = -(f + n) / (f - n); P[15] = 1;
    const ce = Math.cos(ELEV * DEG), se = Math.sin(ELEV * DEG);
    const eye = [fit.target[0], fit.target[1] + se * 12, fit.target[2] - ce * 12];
    mLookAt(V, eye, fit.target, [0, 1, 0]);
    mMul(VP, P, V);
    gl.viewport(0, 0, w, h);
    gl.clearColor(0, 0, 0, 0);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    // the studio light (astra): a warm sun near the camera line, a cool sky / warm ground fill; folded into glb.js's model (hemi x amb + sun x (1.15 - amb))
    fm.frame({ VP, cam: eye, sun: [0, 0.75, -0.66144], sunCol: [1.108, 1.011, 0.877], sky: [0.93, 0.99, 1.09], ground: [0.83, 0.77, 0.73], amb: 0.5, fog: [0, 0, 0], fogR: [1000, 1001] }, 0, t);
    const rad = -p.yaw * DEG;           // models3d: Ry(-h); the TV's yaw is counter-clockwise from above
    if (shadow) {
      gl.useProgram(shadow.p);
      gl.uniformMatrix4fv(shadow.uVP, false, VP);
      gl.uniformMatrix4fv(shadow.uM, false, mTRS(M, [0, 0, 0], qAxis(0, 1, 0, p.yaw * DEG), 1));
      gl.uniform2f(shadow.uSize, cf.foot[0] * 1.15, cf.foot[1] * 1.1);
      const wh = cf.wheels;
      gl.uniform4f(shadow.uWa, wh[0][0], wh[0][1], wh[1][0], wh[1][1]); gl.uniform4f(shadow.uWb, wh[2][0], wh[2][1], wh[3][0], wh[3][1]);
      gl.uniform1f(shadow.uFade, 1 - 0.15 * p.bump);
      gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); gl.disable(gl.CULL_FACE);
      gl.bindVertexArray(shadow.vao); gl.drawArrays(gl.TRIANGLE_STRIP, 0, 4); gl.bindVertexArray(null);
      gl.disable(gl.BLEND); gl.depthMask(true);
    }
    const c = slotColors((paint | 0) + 1);
    const drawn = fm.kart({ x: 0, y: 0.05 + 0.045 * p.bump, z: 0, h: rad, car, id: -1 }, { a: c.c, b: c.c2, tone: c.tone }, p.bump ? -1.8 * DEG * p.bump : 0, 0, wheelsStub, true, 0, 0);
    el.dataset.drawn = drawn ? '1' : '0';
    if (!drawn && t > 12) { useFallback('load'); return false; }
    return p.moving || !drawn;
  }

  function loop() {
    raf = 0;
    if (dead || mode !== 'gl') return;
    const n = now();
    let again = true;
    if (n - last >= FRAME_MS - 2) { last = n; again = draw(); }
    if (again && !document.hidden) raf = requestAnimationFrame(loop);
  }
  const wake = () => { if (!raf && mode === 'gl' && !dead && !document.hidden) raf = requestAnimationFrame(loop); };
  const onVis = () => wake();
  document.addEventListener('visibilitychange', onVis);
  start();

  return {
    el,
    get mode() { return mode; },
    /** The paint (0..35), whether the player is ready and the car (CAR_IDS id or index; PlayerView.car); cheap to call every update. */
    set(p, r, c = car) {
      const t = (now() - t0) / 1000;
      const ci = typeof c === 'number' ? c : carIndex(c);
      if (ci !== car) { car = ci; if (mode === 'image') { drawImage(); } }
      if (p != null && p !== paint) { if (paint != null) changedAt = t; paint = p; }
      if (!!r !== ready) { yawFrom = yaw; ready = !!r; if (ready) readyAt = t; else unreadyAt = t; }
      if (mode === 'image') drawImage(); else wake();
    },
    destroy() {
      dead = true;
      if (raf) cancelAnimationFrame(raf);
      document.removeEventListener('visibilitychange', onVis);
      if (fm) { try { fm.destroy(); } catch { /* */ } fm = null; }
      const ext = gl && gl.getExtension('WEBGL_lose_context');
      if (ext) ext.loseContext();
    },
  };
}
