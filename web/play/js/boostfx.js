// Party Elephant phone page: Jingle Rally's boost effects in the 3D view, the TV's look (RallyBoostFx.cs / RallyView.Boost.cs) on a phone budget.
// The sprites come from the TV's Blender-rendered sheet (assets-src/fx/fx_boost.py -> boost_fx.png), exported for the web by
// web/play/_tools/export_boost_fx.mjs as img/rally_boost_fx.webp: 8 x 5 cells of 128 px, row 0-1 FLAME (16 life frames: 0-2 ignition, 3-10 the
// sustained loop, 11-15 the release; nozzle at the cell bottom), 2 BURST (8), 3 STREAK (cells 24-27) and CHEVRON (28-31), 4 STEAM (8). The glowing
// cells hold a temperature (grey) that runs through the source's colour ramp (core, mid, edge: astra's palettes, one per boost source), drawn
// premultiplied and partly additive; the steam is a white density.
//   - a turbo plume locked to the exhaust while a kart boosts (a ribbon along the kart's back axis turned to the camera; leaned into the picture
//     when it points at the chase camera, so it still streams behind), the ignition and release frames as it starts and ends
//   - the moment a boost fires: a flash and shock ring, glowing chevron sparks off a strip, pad or ring, cocoa steam
//   - while it lasts: wind streaks along the kart's sides, cocoa steam curling off the plume
// CPU-built quads, one draw call, at most MAX sprites; nothing is drawn (or loaded) before the first boost.
//   const bfx = createBoostFx(gl);  bfx.fire(key, src, kart, now)  bfx.kart(key, kart, now)  ...  bfx.draw(VP, view, camPos, dt)
//   kart: { on, x, y, z, fx, fz (forward), speed, car, pitch, seed }
import { compile } from './gl3d.js';

const URL_SHEET = new URL('../img/rally_boost_fx.webp', import.meta.url).href;
/** Boost sources (RallyBoostFx.Src). */
export const BSRC = { generic: 0, strip: 1, ring: 2, pad: 3, drift1: 4, drift2: 5, drift3: 6, cocoa: 7, sugar: 8, slingshot: 9 };
/** Colour ramps (core, mid, edge, strength) per source: RallyBoostFx.Palettes (astra's, fx_boost.py). */
export const BOOST_PALETTES = [
  ['FFFFFF', 'B3DEFF', '607FCA', 0.76], // generic: frost white
  ['F7FFDA', '91FF49', '00AD73', 0.88], // strip: electric lime, emerald fringe
  ['F1FFFF', '45F3FF', '4761FF', 0.89], // ring: icy cyan, blue-violet shock
  ['FFFAFF', 'C999FF', '7433FF', 0.94], // pad: lavender and violet
  ['E5F8FF', '49AAFF', '1645D9', 0.74], // drift 1: cold blue
  ['FFFFDE', 'FFD238', 'FF740E', 0.85], // drift 2: molten gold
  ['FFF2CB', 'FF5035', 'CD073F', 0.97], // drift 3: white-hot scarlet
  ['FFF5D6', 'FFAB56', 'B84423', 0.85], // cocoa: cream, caramel, toasted cocoa
  ['FFF4FC', 'FF79CE', 'AE24DD', 0.90], // sugar: candy pink, raspberry-violet
  ['F5FFFE', '63FFD3', '008CAB', 0.82], // slingshot (Tow Hook): mint, deep turquoise
];
/** Strength of a source's look (RallyView.BoostPower). */
export const boostPower = (s) => [0.85, 1.0, 1.15, 1.3, 0.75, 0.95, 1.2, 1.0, 1.0, 1.2][s] ?? 0.85;
const STRONG = (s) => s === BSRC.pad || s === BSRC.drift3 || s === BSRC.ring || s === BSRC.slingshot;
/** The Exhaust socket of each car glb (m behind the origin, m up; models3d CAR_FILES order) plus the cars' lift onto their tyres. */
const EXHAUST = [[1.205, 0.29], [1.194, 0.29], [1.257, 0.29], [1.253, 0.59], [1.201, 0.44], [1.237, 0.44]];
const LIFT = 0.32;
/** Where a kart's tailpipe is: { x, y, z } from its ground point, heading and pitch. */
export function exhaustOf(k) {
  const e = EXHAUST[k.car | 0] || EXHAUST[0], b = e[0] + 0.05, p = k.pitch || 0;
  return { x: k.x - k.fx * b * Math.cos(p), y: k.y + e[1] + LIFT - b * Math.sin(p), z: k.z - k.fz * b * Math.cos(p) };
}

const KIND = { flame: 0, burst: 1, streak: 2, chevron: 3, steam: 4 };
const MAX = 160, FLOATS = 18;
const lin = (h) => [0, 2, 4].map((i) => { const c = parseInt(h.slice(i, i + 2), 16) / 255; return c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4); });
const PAL = BOOST_PALETTES.map(([a, b, c, s]) => ({ core: lin(a), mid: lin(b), edge: lin(c), s }));

// every sprite of the one draw has its own palette: the core (aNrm), mid and edge colours ride in the vertex buffer
const VS2 = `
attribute vec3 aPos; attribute vec2 aUv; attribute vec4 aCol; attribute vec3 aNrm; attribute vec3 aMid; attribute vec3 aEdge;
uniform mat4 uVP;
varying vec2 vUv; varying vec4 vA; varying vec3 vCore; varying vec3 vMid; varying vec3 vEdge;
void main() { gl_Position = uVP * vec4(aPos, 1.0); vUv = aUv; vA = aCol; vCore = aNrm; vMid = aMid; vEdge = aEdge; }`;
const FS = `
precision mediump float;
uniform sampler2D uSheet;
varying vec2 vUv; varying vec4 vA; varying vec3 vCore; varying vec3 vMid; varying vec3 vEdge;
vec4 cell(float c) {
  float col = mod(c, 8.0), row = floor(c / 8.0 + 0.001);
  vec2 uv = clamp(vUv, vec2(0.01), vec2(0.99));
  return texture2D(uSheet, vec2((col + uv.x) / 8.0, (row + uv.y) / 5.0));
}
void main() {
  // vA: x cell A (+ 64 for white density sprites), y cell B, z mix, w alpha
  float white = step(63.5, vA.x);
  float ca = vA.x - white * 64.0;
  vec4 tx = mix(cell(ca), cell(vA.y), vA.z);
  float a = clamp(tx.a * vA.w, 0.0, 1.0);
  if (a < 0.003) discard;
  if (white > 0.5) { gl_FragColor = vec4(pow(vCore, vec3(1.0 / 2.2)) * a, a); return; }
  float t = tx.r;
  vec3 ramp = t < 0.5 ? mix(vEdge, vMid, t * 2.0) : mix(vMid, vCore, (t - 0.5) * 2.0);
  gl_FragColor = vec4(pow(min(ramp * 1.6, vec3(1.0)), vec3(1.0 / 2.2)) * a, a * 0.72);
}`;

export function createBoostFx(gl, opts = {}) {
  let prog = null, tex = null, loading = false, buf = null, ib = null;
  const verts = new Float32Array(MAX * 4 * FLOATS);
  const P = [];                // live sprites
  const karts = new Map();     // key -> boost state
  let n = 0, seed = 777, drawn = 0, lastNow = 0;
  const R = (a, b) => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return a + (seed / 4294967296) * (b - a); };

  function load() {
    if (loading) return;
    loading = true;
    try { prog = compile(gl, VS2, FS); } catch (e) { console.warn('boost fx program', e); return; }
    for (const [name, loc] of Object.entries({ aMid: 4, aEdge: 5 })) { gl.bindAttribLocation(prog.p, loc, name); }
    gl.linkProgram(prog.p);
    const u = {}; const nu = gl.getProgramParameter(prog.p, gl.ACTIVE_UNIFORMS);
    for (let i = 0; i < nu; i++) { const info = gl.getActiveUniform(prog.p, i); u[info.name] = gl.getUniformLocation(prog.p, info.name); }
    prog.u = u;
    buf = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferData(gl.ARRAY_BUFFER, verts.byteLength, gl.DYNAMIC_DRAW);
    const idx = new Uint16Array(MAX * 6);
    for (let i = 0; i < MAX; i++) idx.set([i * 4, i * 4 + 1, i * 4 + 2, i * 4, i * 4 + 2, i * 4 + 3], i * 6);
    ib = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, idx, gl.STATIC_DRAW);
    const img = new Image();
    img.onload = () => {
      if (gl.isContextLost()) return;
      const t = gl.createTexture();
      gl.bindTexture(gl.TEXTURE_2D, t);
      gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false); gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, img);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      gl.bindTexture(gl.TEXTURE_2D, null);
      tex = t;
    };
    img.src = opts.url || URL_SHEET;
  }

  /** One sprite (RallyBoostFx.Emit). axis: the flow direction of aligned kinds; col: a linear rgb tint of the steam. */
  function emit(kind, src, pos, vel, axis, w0, w1, l0, l1, life, alpha = 1, drag = 0, col = null) {
    if (P.length >= MAX) return;
    const al = Math.hypot(axis[0], axis[1], axis[2]) || 1;
    P.push({ kind, src, x: pos[0], y: pos[1], z: pos[2], vx: vel[0], vy: vel[1], vz: vel[2], ax: axis[0] / al, ay: axis[1] / al, az: axis[2] / al, w0, w1, l0, l1, life: 0, max: life, alpha, drag, col, frame: -1, variant: R(0, 1) });
  }
  /** The plume for this frame only (frame 0..15 of the flame rows). */
  function plume(src, at, back, width, length, frame, alpha) {
    if (P.length >= MAX) return;
    P.push({ kind: KIND.flame, src, x: at.x, y: at.y, z: at.z, vx: 0, vy: 0, vz: 0, ax: back[0], ay: back[1], az: back[2], w0: width, w1: width, l0: length, l1: length, life: 0, max: 0, alpha, drag: 0, col: null, frame: Math.max(0, Math.min(15, frame)), once: true, variant: 0 });
  }

  const st = (key) => { let s = karts.get(key); if (!s) { s = { src: 0, srcAt: -1e9, onAt: -1e9, offAt: -1e9, was: false, streakAt: 0, steamAt: 0, seen: 0 }; karts.set(key, s); } return s; };

  /** A boost fired on a kart (a strip, pad, ring, drift, item, talent): its colours from now on, the flash and shock ring, chevron sparks, steam. */
  function fire(key, src, k, now) {
    load();
    const s = st(key);
    s.src = src; s.srcAt = now;
    if (!s.was || now - s.onAt > 0.6) s.onAt = now;       // a chained boost keeps its plume (no new ignition)
    if (k.s === 3 || k.s === 4) return;
    const pw = boostPower(src), vel = [k.fx * k.speed, 0, k.fz * k.speed];
    emit(KIND.burst, src, [k.x - k.fx * 0.6, k.y + 0.8, k.z - k.fz * 0.6], vel.map((v) => v * 0.15), [0, 1, 0], 2.6 * pw, 2.8 * pw, 1, 1, R(0.18, 0.22));
    if (src === BSRC.strip || src === BSRC.pad || src === BSRC.ring) {
      const sx = -k.fz, sz = k.fx, cnt = src === BSRC.pad ? 14 : 9;
      for (let i = 0; i < cnt; i++) {
        const sd = R(-3, 3), bk = R(0, 2), f = R(0.2, 0.5), o = R(-1.4, 1.4);
        emit(KIND.chevron, src, [k.x + sx * o, k.y + 0.2, k.z + sz * o], [vel[0] * f + sx * sd - k.fx * bk, R(2.5, 5), vel[2] * f + sz * sd - k.fz * bk], [0, 1, 0], R(0.27, 0.45), 0.15, 1, 1, R(0.24, 0.36), 1, 1.5);
      }
    }
    if (src === BSRC.cocoa) { const e = exhaustOf(k); for (let i = 0; i < 2; i++) steam(src, [e.x, e.y + 0.3, e.z], vel, [-k.fx, 0, -k.fz]); }
  }
  function steam(src, at, vel, back) {
    emit(KIND.steam, src, at, [vel[0] * 0.6 + back[0] * R(1, 2), R(0.6, 1.2), vel[2] * 0.6 + back[2] * R(1, 2)], [back[0] * 0.5, 1, back[2] * 0.5], 0.7, 1.1, 1.3, 2.0, R(0.42, 0.55), 0.8, 1.4, [1, 0.92, 0.82]);
  }

  /** A kart this frame (RallyView.BoostDraw): the plume while it boosts (and its release), streaks, steam. `now` in seconds. */
  function kart(key, k, now) {
    const s = st(key);
    s.seen = now;
    const on = !!k.on;
    if (!on && !s.was && now - s.offAt > 0.2) return;
    load();
    if (on && !s.was) { if (now - s.srcAt > 0.4) s.src = k.src ?? BSRC.generic; if (now - s.onAt > 0.4) s.onAt = now; }
    if (!on && s.was) s.offAt = now;
    s.was = on;
    if (k.s === 3 || k.s === 4) return;
    const src = s.src, pw = boostPower(src), strong = STRONG(src);
    const e = exhaustOf(k), back = [-k.fx, 0, -k.fz];
    const pwW = strong ? 1.25 : 1.05, pwL = (strong ? 2.65 : 2.15) * (1 + 0.25 * Math.max(0, Math.min(1, (k.speed - 15) / 20)));
    if (!on) {
      const r = now - s.offAt;
      if (r < 0.16) plume(src, e, back, pwW, pwL, 11 + (r / 0.16) * 4, Math.min(1, (0.16 - r) / 0.06));
      return;
    }
    const t = now - s.onAt;
    const frame = t < 0.075 ? (t / 0.075) * 2 : 3 + ((((t - 0.075) * 28 + (k.seed || 0) * 2.3) % 8) + 8) % 8;
    plume(src, e, back, pwW, pwL, frame, 1);
    const vel = [k.fx * k.speed, 0, k.fz * k.speed];
    if (src === BSRC.cocoa && now - s.steamAt > 0.12) { s.steamAt = now; steam(src, [e.x, e.y + 0.2, e.z], vel, back); }
    if (k.streaks !== false && now - s.streakAt > 0.05) {
      s.streakAt = now;
      const fresh = 1 + 0.5 * Math.max(0, Math.min(1, 1 - t / 0.6)), p = pw * fresh, rx = -k.fz, rz = k.fx;
      for (const sd of [-1, 1]) {
        if (R(0, 1) >= 0.75) continue;
        const o = sd * R(0.9, 1.4), up = R(0.25, 1.3), f = R(-0.5, 1.5);
        emit(KIND.streak, src, [k.x + rx * o + k.fx * f, k.y + up, k.z + rz * o + k.fz * f], vel.map((v) => v * 0.9), back, R(0.55, 0.85), 0.45, 1.7 * p, 3.2 * p, R(0.12, 0.2), 0.85 * Math.min(1, p));
      }
    }
  }

  /** Moves the sprites, builds the quads and draws them (one call). view: the camera's view matrix (its right and up rows), cam: its position. */
  function draw(VP, view, cam, dt) {
    drawn = 0;
    if (!P.length || !tex || !prog) { P.length = 0; return; }        // (the sheet still loading: nothing piles up)
    const rx = view[0], ry = view[4], rz = view[8], ux = view[1], uy = view[5], uz = view[9];
    n = 0;
    let w = 0;
    for (let i = 0; i < P.length; i++) {
      const p = P[i];
      let t, frame;
      if (p.once) { t = 0.5; frame = p.frame; }
      else {
        p.life += dt; if (p.life >= p.max) continue;
        if (p.kind === KIND.chevron) p.vy -= 9 * dt;
        if (p.drag > 0) { const d = Math.max(0, 1 - p.drag * dt); p.vx *= d; p.vy *= d; p.vz *= d; }
        p.x += p.vx * dt; p.y += p.vy * dt; p.z += p.vz * dt;
        t = p.life / p.max;
      }
      if (!p.once) P[w++] = p;
      quad(p, t, frame, cam, rx, ry, rz, ux, uy, uz);
    }
    P.length = w;
    if (!n) return;
    gl.useProgram(prog.p);
    gl.uniformMatrix4fv(prog.u.uVP, false, VP);
    gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, tex); gl.uniform1i(prog.u.uSheet, 0);
    gl.bindBuffer(gl.ARRAY_BUFFER, buf); gl.bufferSubData(gl.ARRAY_BUFFER, 0, verts.subarray(0, n * 4 * FLOATS));
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib);
    const S = FLOATS * 4, at = [[0, 3, 0], [3, 2, 3], [2, 4, 5], [1, 3, 9], [4, 3, 12], [5, 3, 15]];   // aPos, aUv, aCol, aNrm (core), aMid, aEdge
    for (const [loc, size, off] of at) { gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, size, gl.FLOAT, false, S, off * 4); }
    gl.enable(gl.BLEND); gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
    gl.drawElements(gl.TRIANGLES, n * 6, gl.UNSIGNED_SHORT, 0);
    gl.depthMask(true); gl.disable(gl.BLEND);
    for (const [loc] of at) if (loc !== 0) gl.disableVertexAttribArray(loc);
    gl.bindTexture(gl.TEXTURE_2D, null);
    drawn = n;
    // forget karts not seen for a while
    if (++lastNow % 120 === 0) for (const [key, s] of karts) if (!s.was && cam && s.seen && karts.size > 8) karts.delete(key);
  }

  function put(o, x, y, z, u, v, ca, cb, mx, a, pal, col, cam, pull) {
    // pulled toward the camera a little, so a plume at the tailpipe is not cut by the kart's own body (the TV's shader does the same)
    const dx = x - cam[0], dy = y - cam[1], dz = z - cam[2], d = Math.hypot(dx, dy, dz);
    const k = d > 0.01 ? Math.max(d - pull, Math.min(d, 0.6)) / d : 1;
    verts[o] = cam[0] + dx * k; verts[o + 1] = cam[1] + dy * k; verts[o + 2] = cam[2] + dz * k;
    verts[o + 3] = u; verts[o + 4] = v; verts[o + 5] = ca; verts[o + 6] = cb; verts[o + 7] = mx; verts[o + 8] = a;
    const c = col || pal.core;
    verts[o + 9] = c[0]; verts[o + 10] = c[1]; verts[o + 11] = c[2];
    verts[o + 12] = pal.mid[0]; verts[o + 13] = pal.mid[1]; verts[o + 14] = pal.mid[2];
    verts[o + 15] = pal.edge[0]; verts[o + 16] = pal.edge[1]; verts[o + 17] = pal.edge[2];
  }
  function quad(p, t, frame, cam, rx, ry, rz, ux, uy, uz) {
    if (n >= MAX) return;
    const pal = PAL[p.src] || PAL[0];
    const wd = p.w0 + (p.w1 - p.w0) * t;
    let L = p.l0 + (p.l1 - p.l0) * t;
    const a = (p.once ? p.alpha : p.alpha * Math.min(1, (1 - t) * 4) * Math.min(1, t * 12 + 0.3)) * pal.s;
    // the cells: flame frames (blended), burst / steam life frames, a streak or chevron variant
    let ca, cb = 0, mx = 0, white = false;
    if (p.kind === KIND.flame) { const f = p.once ? frame : t * 15; ca = Math.floor(f); cb = Math.min(15, ca + 1); mx = f - ca; }
    else if (p.kind === KIND.burst) { const f = t * 7; ca = 16 + Math.floor(f); cb = 16 + Math.min(7, Math.floor(f) + 1); mx = f - Math.floor(f); }
    else if (p.kind === KIND.streak) { ca = cb = 24 + Math.min(3, (p.variant * 4) | 0); }
    else if (p.kind === KIND.chevron) { ca = cb = 28 + Math.min(3, (p.variant * 4) | 0); }
    else { const f = t * 7; ca = 32 + Math.floor(f); cb = 32 + Math.min(7, Math.floor(f) + 1); mx = f - Math.floor(f); white = true; }
    if (white) ca += 64;
    const o = n * 4 * FLOATS, pull = Math.min(wd, 0.8);
    const aligned = p.kind !== KIND.burst && p.kind !== KIND.chevron;
    if (aligned) {
      // a ribbon along its flow axis, turned about it to face the camera, the nozzle (cell bottom) at the anchor
      let ax = p.ax, ay = p.ay, az = p.az;
      let tx = cam[0] - p.x, ty = cam[1] - p.y, tz = cam[2] - p.z; const tl = Math.hypot(tx, ty, tz) || 1; tx /= tl; ty /= tl; tz /= tl;
      if (p.kind !== KIND.steam) {
        // pointing (nearly) at the chase camera: leaned into the picture plane and a little shorter, so the plume still streams behind
        const al = ax * tx + ay * ty + az * tz;
        let px = ax - tx * al, py = ay - ty * al, pz = az - tz * al; const pl = Math.hypot(px, py, pz);
        if (pl > 0.05) { px /= pl; py /= pl; pz /= pl; } else { px = -ux; py = -uy; pz = -uz; }
        const e = Math.max(0, Math.min(1, (Math.abs(al) - 0.45) / 0.5)), bend = e * e * (3 - 2 * e);
        ax += (px - ax) * bend; ay += (py - ay) * bend; az += (pz - az) * bend;
        const l = Math.hypot(ax, ay, az) || 1; ax /= l; ay /= l; az /= l;
        L *= 1 - 0.35 * bend;
      }
      let sx = ay * tz - az * ty, sy = az * tx - ax * tz, sz = ax * ty - ay * tx; const sl = Math.hypot(sx, sy, sz);
      if (sl < 1e-3) { sx = rx; sy = ry; sz = rz; } else { sx /= sl; sy /= sl; sz /= sl; }
      const h = wd / 2;
      // corners: (-0.5, -0.5) nozzle left, (0.5, -0.5), (0.5, 0.5) tip right, (-0.5, 0.5); uv v = 1 at the nozzle
      put(o, p.x - sx * h, p.y - sy * h, p.z - sz * h, 0, 1, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + FLOATS, p.x + sx * h, p.y + sy * h, p.z + sz * h, 1, 1, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + 2 * FLOATS, p.x + sx * h + ax * L, p.y + sy * h + ay * L, p.z + sz * h + az * L, 1, 0, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + 3 * FLOATS, p.x - sx * h + ax * L, p.y - sy * h + ay * L, p.z - sz * h + az * L, 0, 0, ca, cb, mx, a, pal, p.col, cam, pull);
    } else {
      const h = wd / 2;
      put(o, p.x - (rx + ux) * h, p.y - (ry + uy) * h, p.z - (rz + uz) * h, 0, 1, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + FLOATS, p.x + (rx - ux) * h, p.y + (ry - uy) * h, p.z + (rz - uz) * h, 1, 1, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + 2 * FLOATS, p.x + (rx + ux) * h, p.y + (ry + uy) * h, p.z + (rz + uz) * h, 1, 0, ca, cb, mx, a, pal, p.col, cam, pull);
      put(o + 3 * FLOATS, p.x - (rx - ux) * h, p.y - (ry - uy) * h, p.z - (rz - uz) * h, 0, 0, ca, cb, mx, a, pal, p.col, cam, pull);
    }
    n++;
  }

  return {
    fire, kart, draw,
    /** Whether a kart has a boost state (boosting, or its release still playing). */
    has: (key) => { const s = karts.get(key); return !!s && (s.was || s.offAt > s.onAt); },
    /** Whether a kart was boosting at its last kart() call. */
    was: (key) => !!(karts.get(key) && karts.get(key).was),
    get ready() { return !!tex; },
    stats: () => ({ sprites: P.length, drawn, karts: karts.size }),
  };
}

/**
 * Which source a boost of my own kart came from (the phone's prediction says when a strip, pad, ring, drift or landing fired one; the server's
 * own boosts, Cocoa Turbo, Sugar Rush and the Tow Hook's slingshot, arrive as a longer boost in the view): feed it every frame.
 *   events: the predictor's kart events this frame; tier: the drift tier the kart had before this frame; onStrip: on a boost strip now;
 *   on: boosting now. Returns { fired: src | null (a boost fired this frame), src: the current source }.
 */
export class BoostSource {
  constructor() { this.src = BSRC.generic; this.was = false; this.cocoaAt = -1e9; this.talentAt = -1e9; this.tal = -1; this.lastTier = 0; }
  /** An item was used (its id, rallyitems.js ITEM_IDS): Cocoa Turbo (6) and Triple Cocoa (7) boost. */
  item(id, now) { if (id === 6 || id === 7) this.cocoaAt = now; }
  /** The talent was used (TALENT_IDS: 0 Sugar Rush, 3 Tow Hook). */
  talent(id, now) { this.tal = id; this.talentAt = now; }
  frame(events, tier, onStrip, on, now) {
    let fired = null;
    for (const e of events || []) {
      if (e === 'pad') fired = BSRC.pad;
      else if (e === 'ring') fired = BSRC.ring;
      else if (e === 'boost' && fired == null) fired = this.lastTier >= 1 ? BSRC.drift1 + Math.min(2, this.lastTier - 1) : onStrip ? BSRC.strip : BSRC.generic;
    }
    if (fired == null && on && !this.was) {
      // a boost the server started: the cocoa just drunk, the talent just used
      // (the most recent of the two when both are fresh)
      const cocoa = now - this.cocoaAt < 1.5, tal = (this.tal === 0 && now - this.talentAt < 1.5) || (this.tal === 3 && now - this.talentAt < 8);
      if (cocoa && (!tal || this.cocoaAt >= this.talentAt)) fired = BSRC.cocoa;
      else if (tal) fired = this.tal === 0 ? BSRC.sugar : BSRC.slingshot;
      else fired = onStrip ? BSRC.strip : BSRC.generic;
    }
    if (fired != null) this.src = fired;
    this.was = on;
    this.lastTier = tier;
    return { fired, src: this.src };
  }
}
