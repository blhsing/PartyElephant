// Party Elephant phone page: Sizzle Cube in 3D on the player's own phone (plain WebGL, no library). Draws the same
// stall as the player's TV cell (game/src/Minigames/Sizzle/SizzleView.cs): the steel pan with the simulation's exact
// profile (sizzle_pan.gdshader, with the oil film of sizzle_oil.gdshader composited in the same pass), the steak cube
// searing per face (sizzle_cube.gdshader), the hob with its six-segment gauge, the counter in the slot colours, oil
// spits and steam, and the player's own avatar beside the stove (chibi_toon + ink outline) with Sizzle's moods and
// gestures. Fed by the server's `sz` messages (PROTOCOL "Phone views"): a small buffer plays them back ~80–130 ms
// late, interpolated, so motion stays smooth through network jitter; a big gap snaps.
//
//   const v = await createSizzle3D({ avatarId, slot });   // throws when WebGL or the assets fail (caller falls back)
//   host.append(v.el); v.feed(szMessage); v.destroy();
//
// Battery: ≤ 30 fps, nothing drawn while the page is hidden, pixel ratio ≤ 2 (lower on weak phones, and lowered
// further when frames run slow).
import { inflate } from './inflate.js';

const ASSET = (p) => new URL('../sizzle3d/' + p, import.meta.url).href;
const TICK = 60;
const FPS_CAP = 30;
const DEG = Math.PI / 180;

// ---- scene constants (SizzleView) ----
const STOVE_TOP = 0.64, PAN_BASE = 0.035, PAN_Y = STOVE_TOP + PAN_BASE + 0.004, OIL_LEVEL = 0.012, ROUND = 0.02;
const GEO_DEFAULT = [0.30, 0.44, 0.10, 65, 0.6158, 0.24];

// ---- palette (sRGB hex → linear) ----
const lin1 = (c) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
function hex(h, a = 1) {
  const n = parseInt(h.replace('#', ''), 16);
  return [lin1(((n >> 16) & 255) / 255), lin1(((n >> 8) & 255) / 255), lin1((n & 255) / 255), a];
}
const C = {
  wood: hex('C98A5A'), woodDark: hex('8E5A3C'), red: hex('F2364B'), gold: hex('FFC93C'), snow: hex('FFFFFF'), ice: hex('38B6FF'),
  pine: hex('27B36A'), pink: hex('FF6FA3'), grape: hex('8A5CF6'), frost: hex('EAF4FF'), cream: hex('FFF6E5'), tangerine: hex('FF8A1F'),
  cooktop: hex('2E2833'), burner: hex('1C1820'), floor: hex('7A5A8C'),
};
const PARTY = [C.red, C.gold, C.pine, C.ice, C.pink, C.grape, C.tangerine];

// ================================================================ math (column-major 4x4, quaternions [x, y, z, w])
const tmpM = new Float32Array(16);
function mIdent(o = new Float32Array(16)) { o.fill(0); o[0] = o[5] = o[10] = o[15] = 1; return o; }
function mMul(o, a, b) {
  for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++)
    tmpM[c * 4 + r] = a[r] * b[c * 4] + a[4 + r] * b[c * 4 + 1] + a[8 + r] * b[c * 4 + 2] + a[12 + r] * b[c * 4 + 3];
  o.set(tmpM);
  return o;
}
function mTRS(o, t, q, s) {
  const [x, y, z, w] = q;
  const sx = typeof s === 'number' ? s : s[0], sy = typeof s === 'number' ? s : s[1], sz = typeof s === 'number' ? s : s[2];
  const x2 = x + x, y2 = y + y, z2 = z + z, xx = x * x2, xy = x * y2, xz = x * z2, yy = y * y2, yz = y * z2, zz = z * z2;
  const wx = w * x2, wy = w * y2, wz = w * z2;
  o[0] = (1 - (yy + zz)) * sx; o[1] = (xy + wz) * sx; o[2] = (xz - wy) * sx; o[3] = 0;
  o[4] = (xy - wz) * sy; o[5] = (1 - (xx + zz)) * sy; o[6] = (yz + wx) * sy; o[7] = 0;
  o[8] = (xz + wy) * sz; o[9] = (yz - wx) * sz; o[10] = (1 - (xx + yy)) * sz; o[11] = 0;
  o[12] = t[0]; o[13] = t[1]; o[14] = t[2]; o[15] = 1;
  return o;
}
function mPersp(o, fovy, aspect, near, far) {
  const f = 1 / Math.tan(fovy / 2), nf = 1 / (near - far);
  o.fill(0); o[0] = f / aspect; o[5] = f; o[10] = (far + near) * nf; o[11] = -1; o[14] = 2 * far * near * nf;
  return o;
}
const v3 = {
  sub: (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]],
  add: (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]],
  scale: (a, k) => [a[0] * k, a[1] * k, a[2] * k],
  dot: (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2],
  cross: (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]],
  norm: (a) => { const l = Math.hypot(a[0], a[1], a[2]) || 1; return [a[0] / l, a[1] / l, a[2] / l]; },
  lerp: (a, b, k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k],
};
function mLookAt(o, eye, at, up) {
  const z = v3.norm(v3.sub(eye, at)), x = v3.norm(v3.cross(up, z)), y = v3.cross(z, x);
  o[0] = x[0]; o[1] = y[0]; o[2] = z[0]; o[3] = 0;
  o[4] = x[1]; o[5] = y[1]; o[6] = z[1]; o[7] = 0;
  o[8] = x[2]; o[9] = y[2]; o[10] = z[2]; o[11] = 0;
  o[12] = -v3.dot(x, eye); o[13] = -v3.dot(y, eye); o[14] = -v3.dot(z, eye); o[15] = 1;
  return o;
}
/** Rotates vector v by quaternion q. */
function qRot(q, v) {
  const [x, y, z, w] = q;
  const tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
  return [v[0] + w * tx + y * tz - z * ty, v[1] + w * ty + z * tx - x * tz, v[2] + w * tz + x * ty - y * tx];
}
const qConj = (q) => [-q[0], -q[1], -q[2], q[3]];
function qAxis(ax, ay, az, ang) { const s = Math.sin(ang / 2); return [ax * s, ay * s, az * s, Math.cos(ang / 2)]; }
function qNorm(q) { const l = Math.hypot(q[0], q[1], q[2], q[3]) || 1; return [q[0] / l, q[1] / l, q[2] / l, q[3] / l]; }
function qSlerp(a, b, t) {
  let d = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
  let bb = b;
  if (d < 0) { d = -d; bb = [-b[0], -b[1], -b[2], -b[3]]; }
  if (d > 0.9995) return qNorm([a[0] + (bb[0] - a[0]) * t, a[1] + (bb[1] - a[1]) * t, a[2] + (bb[2] - a[2]) * t, a[3] + (bb[3] - a[3]) * t]);
  const th = Math.acos(d), s = Math.sin(th), ka = Math.sin((1 - t) * th) / s, kb = Math.sin(t * th) / s;
  return [a[0] * ka + bb[0] * kb, a[1] * ka + bb[1] * kb, a[2] * ka + bb[2] * kb, a[3] * ka + bb[3] * kb];
}
/** Godot Basis.FromEuler (order YXZ), degrees → quaternion. */
function qEuler(dx, dy, dz) {
  const qx = qAxis(1, 0, 0, dx * DEG), qy = qAxis(0, 1, 0, dy * DEG), qz = qAxis(0, 0, 1, dz * DEG);
  return qMul(qMul(qy, qx), qz);
}
function qMul(a, b) {
  return [a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1], a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
    a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3], a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2]];
}
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);
const lerp = (a, b, k) => a + (b - a) * k;
const rand = (a, b) => a + Math.random() * (b - a);

// ================================================================ mesh building (like MgMesh)
class Geo {
  constructor() { this.pos = []; this.nrm = []; this.col = []; this.idx = []; this.extra = null; }
  get count() { return this.pos.length / 3; }
  /** Appends local vertices (positions, normals) transformed by t/q/s with one colour. */
  add(p, n, idx, t = [0, 0, 0], q = [0, 0, 0, 1], s = [1, 1, 1], col = [1, 1, 1, 1]) {
    const base = this.count;
    for (let i = 0; i < p.length; i += 3) {
      const v = qRot(q, [p[i] * s[0], p[i + 1] * s[1], p[i + 2] * s[2]]);
      this.pos.push(v[0] + t[0], v[1] + t[1], v[2] + t[2]);
      const nn = v3.norm(qRot(q, [n[i] / s[0], n[i + 1] / s[1], n[i + 2] / s[2]]));
      this.nrm.push(nn[0], nn[1], nn[2]);
      this.col.push(col[0], col[1], col[2], col[3]);
    }
    for (const i of idx) this.idx.push(base + i);
    return this;
  }
  box(size, at, col, rot) {
    const [hx, hy, hz] = [size[0] / 2, size[1] / 2, size[2] / 2];
    const p = [], n = [], idx = [];
    const faces = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
    for (const f of faces) {
      const u = Math.abs(f[1]) > 0.5 ? [1, 0, 0] : [0, 1, 0];
      const w = v3.cross(f, u);
      const b = p.length / 3;
      for (const [a, c] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) {
        const v = [f[0] + u[0] * a + w[0] * c, f[1] + u[1] * a + w[1] * c, f[2] + u[2] * a + w[2] * c];
        p.push(v[0] * hx, v[1] * hy, v[2] * hz); n.push(...f);
      }
      idx.push(b, b + 1, b + 2, b, b + 2, b + 3);
    }
    return this.add(p, n, idx, at, rot ? qEuler(...rot) : undefined, undefined, col);
  }
  cyl(rTop, rBot, h, at, col, segs = 20, rot, caps = true) {
    const p = [], n = [], idx = [];
    const slope = (rBot - rTop) / h;
    for (let i = 0; i <= segs; i++) {
      const a = (i / segs) * Math.PI * 2, c = Math.cos(a), s = Math.sin(a);
      const nn = v3.norm([c, slope, s]);
      p.push(c * rTop, h / 2, s * rTop, c * rBot, -h / 2, s * rBot); n.push(...nn, ...nn);
      if (i < segs) { const b = i * 2; idx.push(b, b + 1, b + 3, b, b + 3, b + 2); }
    }
    if (caps) for (const [y, r, ny] of [[h / 2, rTop, 1], [-h / 2, rBot, -1]]) {
      const b = p.length / 3;
      p.push(0, y, 0); n.push(0, ny, 0);
      for (let i = 0; i <= segs; i++) { const a = (i / segs) * Math.PI * 2; p.push(Math.cos(a) * r, y, Math.sin(a) * r); n.push(0, ny, 0); }
      for (let i = 0; i < segs; i++) idx.push(b, b + 1 + i, b + 2 + i);
    }
    return this.add(p, n, idx, at, rot ? qEuler(...rot) : undefined, undefined, col);
  }
  sphere(r, at, col, scale = [1, 1, 1], segs = 16) {
    const p = [], n = [], idx = [], rings = Math.max(4, segs >> 1);
    for (let j = 0; j <= rings; j++) {
      const th = (j / rings) * Math.PI;
      for (let i = 0; i <= segs; i++) {
        const ph = (i / segs) * Math.PI * 2;
        const v = [Math.sin(th) * Math.cos(ph), Math.cos(th), Math.sin(th) * Math.sin(ph)];
        p.push(v[0] * r, v[1] * r, v[2] * r); n.push(...v);
        if (j < rings && i < segs) { const a = j * (segs + 1) + i, b = a + segs + 1; idx.push(a, b, a + 1, a + 1, b, b + 1); }
      }
    }
    return this.add(p, n, idx, at, undefined, scale, col);
  }
  capsule(r, h, at, col, rot) {
    const q = rot ? qEuler(...rot) : [0, 0, 0, 1];
    const mid = Math.max(0, h - 2 * r);
    this.cyl(r, r, mid, at, col, 12, rot, false);
    for (const sgn of [1, -1]) this.sphere(r, v3.add(at, qRot(q, [0, sgn * mid / 2, 0])), col, [1, 1, 1], 12);
    return this;
  }
  /** Surface of revolution about Y; profile [[r, y], …] with per-point colours; smooth normals (outward = left of travel). */
  lathe(prof, cols, segs) {
    const base = this.count, m = prof.length;
    for (let i = 0; i <= segs; i++) {
      const a = (i / segs) * Math.PI * 2, c = Math.cos(a), s = Math.sin(a);
      for (let k = 0; k < m; k++) {
        const pa = prof[Math.max(0, k - 1)], pb = prof[Math.min(m - 1, k + 1)];
        const tr = pb[0] - pa[0], ty = pb[1] - pa[1], l = Math.hypot(tr, ty) || 1;
        const nr = -ty / l, ny = tr / l;
        this.pos.push(c * prof[k][0], prof[k][1], s * prof[k][0]);
        this.nrm.push(c * nr, ny, s * nr);
        this.col.push(...cols[k]);
        if (i < segs && k < m - 1) { const v = base + i * m + k, w = v + m; this.idx.push(v, w, v + 1, v + 1, w, w + 1); }
      }
    }
    return this;
  }
}

// ================================================================ GL
const ATTR = { aPos: 0, aNrm: 1, aCol: 2, aUv: 3, aJ: 4, aW: 5, aFace: 6 };

const GLSL_HEAD = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
vec3 toSrgb(vec3 c) { return pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)); }
vec3 toLin(vec3 c) { return pow(c, vec3(2.2)); }
mat3 m3(mat4 m) { return mat3(m[0].xyz, m[1].xyz, m[2].xyz); }
`;
const NOISE = `
float hash(vec2 p) { return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); }
float noise(vec2 p) {
  vec2 i = floor(p), f = fract(p);
  f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x), mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}
`;
const ENV = `
vec3 env(vec3 r) {
  float up = r.y;
  float a = atan(r.x, r.z);
  vec3 c = mix(vec3(0.05, 0.045, 0.05), vec3(0.24, 0.23, 0.25), smoothstep(-0.4, 0.3, up));
  c = mix(c, vec3(0.42, 0.40, 0.40), smoothstep(0.65, 0.98, up));
  c += vec3(0.8, 0.77, 0.72) * smoothstep(0.5, 0.15, abs(a + 1.0)) * smoothstep(0.05, 0.35, up) * smoothstep(0.95, 0.65, up);
  c += vec3(0.5, 0.46, 0.40) * smoothstep(0.22, 0.12, abs(a - 2.75)) * smoothstep(0.55, 0.68, up) * smoothstep(0.93, 0.82, up);
  c += vec3(0.20, 0.11, 0.06) * smoothstep(0.0, -0.4, up);
  return c;
}
`;

// ---- props: flat two-tone toy shading (mg_toon) ----
const VS_HEAD = `
mat3 m3(mat4 m) { return mat3(m[0].xyz, m[1].xyz, m[2].xyz); }
`;
const VS_BASIC = VS_HEAD + `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol;
uniform mat4 uVP, uModel;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vW = w.xyz; vLp = aPos;
  vN = m3(uModel) * aNrm; vCol = aCol;
  gl_Position = uVP * w;
}`;
const FS_TOON = GLSL_HEAD + `
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW;
void main() {
  vec3 base = vCol.rgb;
  vec3 n = normalize(vN);
  float ndl = dot(n, normalize(vec3(-0.42, 0.66, 0.62)));
  float lit = smoothstep(-0.03, 0.03, ndl + 0.08);
  float grey = dot(base, vec3(0.299, 0.587, 0.114));
  vec3 sh = mix(vec3(grey), base, 1.15) * 0.74 * vec3(0.787, 0.604, 0.888);
  vec3 col = mix(sh, base, lit);
  col += base * 0.10 * smoothstep(0.75, 0.95, ndl);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// ---- the cloth and the pan grip in the player's slot colour (mg_slot) ----
const FS_SLOT = GLSL_HEAD + `
uniform vec3 uColor, uColor2; uniform float uPattern, uPatternScale;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW;
void main() {
  vec3 base = uColor;
  float pat = 0.0;
  vec2 pc = vLp.xz + vLp.y * vec2(0.37, 0.93);
  if (uPattern > 1.5) pat = step(0.5, fract((pc.x + pc.y) * uPatternScale * 0.8));
  else if (uPattern > 0.5) { vec2 q = fract(pc * uPatternScale + 0.5) - 0.5; pat = 1.0 - smoothstep(0.2, 0.24, length(q)); }
  base = mix(base, uColor2, pat);
  base = mix(vCol.rgb, base * vCol.rgb, step(0.5, vCol.a));
  vec3 n = normalize(vN);
  float lit = smoothstep(-0.03, 0.03, dot(n, normalize(vec3(-0.42, 0.66, 0.62))) + 0.1);
  vec3 col = mix(base * 0.76 * vec3(0.787, 0.604, 0.888), base, lit);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// ---- the pan (sizzle_pan) with the oil film (sizzle_oil) composited on the cooking surface ----
const FS_PAN = GLSL_HEAD + NOISE + ENV + `
uniform vec3 uCam; uniform mat4 uModel; uniform float uTime, uDetail, uFloorR, uOilR;
uniform vec4 uShadow; uniform vec4 uCube; uniform float uSizzle, uAgit; uniform vec2 uPool;
varying vec3 vN; varying vec4 vCol; varying vec3 vLp; varying vec3 vW;
float fbm(vec2 p) { return 0.5 * noise(p) + 0.25 * noise(p * 2.03 + 1.7) + 0.125 * noise(p * 4.1 + 3.1); }
vec2 hash2(vec2 p) { return vec2(hash(p), hash(p + 19.19)); }
vec2 bubbles(vec2 p, float scale, float density, float speed) {
  vec2 g = p * scale;
  vec2 id = floor(g);
  vec2 res = vec2(0.0);
  for (int y = -1; y <= 1; y++)
  for (int x = -1; x <= 1; x++) {
    vec2 c = id + vec2(float(x), float(y));
    vec2 h = hash2(c);
    if (h.x > density) continue;
    float life = fract(uTime * speed * (0.6 + h.y) + h.x * 7.0);
    float rad = 0.18 + 0.22 * h.y;
    rad *= smoothstep(0.0, 0.25, life) * (1.0 - smoothstep(0.85, 1.0, life));
    vec2 o = c + 0.2 + 0.6 * hash2(c + 3.3);
    float d = length(g - o);
    float ring = smoothstep(rad, rad - 0.08, d) * smoothstep(rad - 0.2, rad - 0.06, d);
    res.x = max(res.x, ring);
    res.y = max(res.y, smoothstep(rad - 0.05, rad - 0.15, d) * step(0.01, rad));
  }
  return res;
}
void main() {
  float floor_r = uFloorR;
  vec3 n = normalize(vN);
  vec3 v = normalize(uCam - vW);
  if (dot(n, v) < 0.0) n = -n;
  vec3 l = normalize(vec3(-0.5, 0.8, 0.15));
  vec2 c0 = vLp.xz;
  vec3 tl = length(c0) > 1e-4 ? normalize(vec3(-c0.y, 0.0, c0.x)) : vec3(1.0, 0.0, 0.0);
  vec3 wt = normalize(m3(uModel) * tl);
  vec3 t = normalize(wt - n * dot(wt, n));
  vec3 b = cross(n, t);
  float r = length(vLp.xz);
  float ang = atan(vLp.z, vLp.x);
  bool inside = vCol.r < 0.1;
  bool outside = vCol.r > 0.6;
  float brush = 0.5;
  if (uDetail > 0.5) brush = noise(vec2(r * 700.0, ang * 3.0)) * 0.6 + noise(vec2(r * 190.0, ang * 1.5)) * 0.4;
  vec3 steel = vec3(0.60, 0.61, 0.63) * (0.9 + 0.2 * brush);
  if (inside) {
    float pat = fbm(vLp.xz * 9.0) * smoothstep(floor_r + 0.02, 0.05, r);
    steel = mix(steel, vec3(0.26, 0.21, 0.17), (0.35 + 0.5 * pat) * smoothstep(floor_r + 0.02, floor_r - 0.1, r));
    float ring = smoothstep(floor_r - 0.12, floor_r - 0.02, r) * smoothstep(floor_r + 0.12, floor_r + 0.03, r);
    vec3 tint = mix(vec3(0.66, 0.56, 0.42), vec3(0.46, 0.45, 0.58), smoothstep(floor_r - 0.04, floor_r + 0.08, r));
    steel = mix(steel, tint * (0.85 + 0.2 * brush), 0.18 * ring);
    steel *= 0.82;
  }
  if (outside) {
    float soot = smoothstep(0.08, -0.03, vLp.y);
    steel = mix(steel, vec3(0.20, 0.19, 0.19), soot * 0.8);
  }
  float nv = max(dot(n, v), 0.0);
  float fres = 0.08 + 0.92 * pow(1.0 - nv, 5.0);
  vec3 rf = reflect(-v, n);
  vec3 e = env(rf);
  float diff = max(dot(n, l), 0.0);
  vec3 hv = normalize(l + v);
  float ht = dot(hv, t) / 0.06, hb = dot(hv, b) / 0.55, hn = max(dot(hv, n), 0.05);
  float aniso = exp(-(ht * ht + hb * hb) / (hn * hn)) * step(0.0, dot(n, l));
  vec3 bd = normalize(vec3(0.1, 0.75, -0.65));
  vec3 hb2 = normalize(bd + v);
  float bt = dot(hb2, t) / 0.04, bb = dot(hb2, b) / 0.25, bn2 = max(dot(hb2, n), 0.05);
  float aniso2 = exp(-(bt * bt + bb * bb) / (bn2 * bn2)) * step(0.0, dot(n, bd));
  float mirror = inside ? mix(0.16, 0.55, smoothstep(floor_r - 0.05, floor_r + 0.06, r)) : 0.55;
  vec3 col = steel * (0.16 + 0.32 * diff) + e * steel * mix(mirror, 1.0, fres)
    + vec3(1.0, 0.97, 0.92) * (aniso * 0.5 + aniso2 * 0.3) * (inside ? mix(0.3, 1.0, smoothstep(floor_r - 0.05, floor_r + 0.06, r)) : 1.0);
  col += e * fres * 0.35;
  if (inside && uShadow.w > 0.0) {
    vec2 sc = uShadow.xy - l.xz / max(l.y, 0.3) * uShadow.z * 0.6;
    float d = length(max(abs(vLp.xz - sc) - vec2(uShadow.w * 0.42), 0.0));
    float sh = smoothstep(0.05 + uShadow.z * 0.5, 0.0, d) * mix(0.7, 0.25, clamp(uShadow.z * 2.0, 0.0, 1.0));
    col *= 1.0 - sh;
  }
  col = min(col, vec3(1.15));
  // ---- the oil film over the cooking surface (premultiplied over the steel, in linear light like the TV) ----
  if (inside && r < uOilR) {
    vec2 p = vLp.xz;
    float radius = uOilR;
    vec2 cp = uCube.xy;
    float half_s = uCube.w * 0.5;
    vec2 dq = abs(p - cp) - vec2(half_s * 0.92);
    float dbox = length(max(dq, 0.0)) + min(max(dq.x, dq.y), 0.0);
    float near = uCube.z < 0.05 ? smoothstep(0.16, 0.0, dbox) : 0.0;
    float tt = uTime;
    float amp = 0.12 + 0.45 * uAgit;
    vec2 grad = vec2(0.0);
    grad += amp * 0.6 * vec2(cos(p.x * 23.0 + tt * 1.7), cos(p.y * 19.0 - tt * 1.3));
    grad += amp * 0.4 * vec2(cos((p.x + p.y) * 41.0 - tt * 4.1), cos((p.x - p.y) * 37.0 + tt * 3.3));
    float dc = length(p - cp);
    grad += (p - cp) / max(dc, 1e-3) * sin(dc * 90.0 - tt * 18.0) * near * (0.6 + 1.4 * uSizzle);
    vec3 on = normalize(m3(uModel) * normalize(vec3(-grad.x * 0.03, 1.0, -grad.y * 0.03)));
    float onv = max(dot(on, v), 0.0);
    float ofres = 0.04 + 0.96 * pow(1.0 - onv, 5.0);
    vec3 refl = env(reflect(-v, on));
    float sp = max(dot(reflect(-l, on), v), 0.0);
    float spec = pow(sp, 220.0), spec2 = pow(sp, 30.0);
    float gb = max(dot(reflect(-bd, on), v), 0.0);
    float glint = pow(gb, 400.0) * 3.0 + pow(gb, 40.0) * 0.12;
    vec2 bz = vec2(0.0);
    if (uDetail > 0.5) bz = bubbles(p, 40.0, 0.02 + 0.2 * uAgit, 0.9) * 0.6;
    float ring_zone = smoothstep(0.06, 0.01, dbox) * step(0.005, dbox) * (0.25 + 0.75 * uSizzle) * (uCube.z < 0.03 ? 1.0 : 0.0);
    vec2 bn = ring_zone > 0.001 ? bubbles(p + vec2(3.7, 1.3), 85.0, 0.8, 1.6 + 2.0 * uSizzle) : vec2(0.0);
    float bub = max(bz.x, bn.x * ring_zone);
    float bubDark = max(bz.y * 0.5, bn.y * ring_zone);
    vec2 sc2 = cp - l.xz / max(l.y, 0.3) * uCube.z * 0.6;
    vec2 sq = abs(p - sc2) - vec2(half_s * 0.85);
    float sd = length(max(sq, 0.0));
    float sh2 = smoothstep(0.05 + uCube.z * 0.5, 0.0, sd) * mix(0.55, 0.2, clamp(uCube.z * 2.0, 0.0, 1.0));
    float edge = smoothstep(radius, radius - 0.05, r);
    float pooled = clamp(0.5 + dot(p, uPool) * 3.0, 0.0, 1.0);
    float film = (0.2 + 0.12 * pooled + 0.2 * near * uSizzle) * edge;
    vec3 oc = vec3(0.95, 0.66, 0.18) * film * 0.3 * (1.0 - sh2);
    float men = smoothstep(radius - 0.035, radius - 0.012, r) * smoothstep(radius, radius - 0.012, r);
    oc += vec3(1.0, 0.9, 0.62) * men * 0.35;
    oc += refl * ofres * 0.45 * edge;
    oc += vec3(1.0, 0.97, 0.9) * (spec * 3.0 + spec2 * 0.12 + glint) * edge * (1.0 - sh2 * 0.7);
    oc += vec3(1.0, 0.93, 0.75) * bub * 0.3 * edge;
    oc *= 1.0 - bubDark * 0.3;
    float oa = clamp(film + bubDark * 0.15 * edge + sh2 * 0.5 * edge + men * 0.2, 0.0, 1.0);
    col = oc + col * (1.0 - oa);
  }
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// ---- the steak cube (sizzle_cube) ----
const VS_CUBE = VS_HEAD + `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec2 aUv; attribute float aFace;
uniform mat4 uVP, uModel;
varying vec3 vN; varying vec3 vW; varying vec3 vU; varying vec3 vV; varying vec2 vUv; varying float vFace;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vW = w.xyz;
  vN = normalize(m3(uModel) * aNrm);
  vFace = aFace; vUv = aUv;
  int fi = int(aFace + 0.5);
  vec3 fn = fi == 0 ? vec3(1.0, 0.0, 0.0) : fi == 1 ? vec3(-1.0, 0.0, 0.0) : fi == 2 ? vec3(0.0, 1.0, 0.0) : fi == 3 ? vec3(0.0, -1.0, 0.0) : fi == 4 ? vec3(0.0, 0.0, 1.0) : vec3(0.0, 0.0, -1.0);
  vec3 u = abs(fn.y) > 0.5 ? vec3(1.0, 0.0, 0.0) : normalize(cross(vec3(0.0, 1.0, 0.0), fn));
  vec3 ww = cross(fn, u);
  vU = normalize(m3(uModel) * u); vV = normalize(m3(uModel) * ww);
  gl_Position = uVP * w;
}`;
const FS_CUBE = GLSL_HEAD + `
uniform vec3 uCam; uniform vec3 uCookA, uCookB; uniform float uFlash, uDetail;
varying vec3 vN; varying vec3 vW; varying vec3 vU; varying vec3 vV; varying vec2 vUv; varying float vFace;
vec2 grad2(vec2 p) { float a = 6.2831853 * fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453); return vec2(cos(a), sin(a)); }
float noise(vec2 p) {
  vec2 i = floor(p), f = fract(p);
  vec2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
  float a = dot(grad2(i), f), b = dot(grad2(i + vec2(1.0, 0.0)), f - vec2(1.0, 0.0));
  float c = dot(grad2(i + vec2(0.0, 1.0)), f - vec2(0.0, 1.0)), d = dot(grad2(i + vec2(1.0, 1.0)), f - vec2(1.0, 1.0));
  return 0.5 + 0.75 * mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}
float fbm(vec2 p) { return 0.5 * noise(p) + 0.25 * noise(p * 2.07 + 5.2) + 0.125 * noise(p * 4.3 + 1.3) + 0.0625 * noise(p * 8.9 + 7.7); }
float crust_h(vec2 uv, vec2 fo, float k) {
  float lumpy = fbm(uv * 7.0 + fo) - 0.5;
  float pits = smoothstep(0.72, 0.86, noise(uv * 18.0 + fo * 2.0));
  return mix(0.25 * lumpy, lumpy - 0.35 * pits, smoothstep(0.2, 0.9, k));
}
void main() {
  int fi = int(vFace + 0.5);
  float cook = fi == 0 ? uCookA.x : fi == 1 ? uCookA.y : fi == 2 ? uCookA.z : fi == 3 ? uCookB.x : fi == 4 ? uCookB.y : uCookB.z;
  vec2 uv = vUv;
  vec2 fo = vec2(float(fi) * 3.7, float(fi) * 1.3);
  bool endGrain = fi == 2 || fi == 3;
  vec2 g = endGrain ? uv * 7.0 : vec2(uv.x * 3.0 + noise(uv * 4.0 + fo) * 1.2, uv.y * 8.0 + noise(uv * 3.0 + fo + 5.0) * 2.0);
  float fib = noise(g + fo) * 0.6 + noise(g * 2.1 + fo) * 0.4;
  vec3 raw = mix(vec3(0.30, 0.025, 0.04), vec3(0.47, 0.06, 0.075), fib);
  float m = abs(fbm(uv * vec2(3.0, 4.5) + fo * 0.7) - 0.5);
  float vein = smoothstep(0.025, 0.002, m) * smoothstep(0.5, 0.72, noise(uv * 3.0 + fo + 9.0)) * 0.45;
  float fleck = smoothstep(0.7, 0.82, noise(uv * 17.0 + fo * 3.0)) * 0.12;
  raw = mix(raw, vec3(0.78, 0.52, 0.48), clamp(vein + fleck, 0.0, 1.0));
  vec2 e = abs(uv - 0.5) * 2.0;
  float edge = max(e.x, e.y);
  float local = cook + (fbm(uv * 6.0 + fo) - 0.5) * 0.35 + edge * 0.12;
  vec3 grey = vec3(0.30, 0.15, 0.12);
  vec3 golden = mix(vec3(0.45, 0.17, 0.035), vec3(0.60, 0.27, 0.065), noise(uv * 6.0 + fo));
  vec3 crust = mix(vec3(0.33, 0.12, 0.028), vec3(0.18, 0.06, 0.014), smoothstep(0.3, 0.7, fbm(uv * 5.0 + fo)));
  float speck = smoothstep(0.72, 0.84, noise(uv * 38.0 + fo * 5.0)) * 0.5;
  crust = mix(crust, vec3(0.07, 0.03, 0.012), speck * 0.6);
  vec3 col = raw;
  col = mix(col, grey, smoothstep(0.05, 0.35, local));
  col = mix(col, golden, smoothstep(0.3, 0.7, local));
  col = mix(col, crust, smoothstep(0.65, 1.05, local));
  col *= 1.0 - 0.25 * smoothstep(0.75, 1.0, edge) * smoothstep(0.6, 1.0, local);
  col = mix(col, vec3(0.62, 0.36, 0.12), vein * smoothstep(0.5, 1.0, local) * 0.5);
  float burn = smoothstep(1.2, 1.9, local);
  vec3 charc = mix(vec3(0.05, 0.028, 0.02), vec3(0.015, 0.012, 0.012), smoothstep(0.4, 0.7, fbm(uv * 9.0 + fo)));
  col = mix(col, charc, burn);
  vec3 n = normalize(vN);
  if (uDetail > 0.5 && edge < 0.9) {
    float h0 = crust_h(uv, fo, local), eps = 0.01;
    float hx = crust_h(uv + vec2(eps, 0.0), fo, local), hy = crust_h(uv + vec2(0.0, eps), fo, local);
    float bump = mix(0.25, 0.9, smoothstep(0.2, 1.0, local));
    n = normalize(n - (vU * (hx - h0) - vV * (hy - h0)) / eps * 0.03 * bump);
  }
  vec3 l = normalize(vec3(-0.5, 0.8, 0.15));
  vec3 v = normalize(uCam - vW);
  float ndl = dot(n, l);
  float wrap = clamp((ndl + 0.15) / 1.15, 0.0, 1.0);
  vec3 lit = col * (0.16 + 0.95 * wrap + 0.22 * max(dot(n, v), 0.0));
  lit += col * vec3(0.30, 0.17, 0.08) * clamp(-n.y, 0.0, 1.0);
  lit += col * vec3(0.06, 0.06, 0.09) * clamp(n.y, 0.0, 1.0);
  vec3 hv = normalize(l + v);
  float gloss = mix(60.0, 90.0, smoothstep(0.4, 1.0, local));
  float sheen = mix(0.3, 0.9 * smoothstep(0.45, 0.8, noise(uv * 16.0 + fo)), smoothstep(0.3, 0.9, local)) * (1.0 - burn * 0.8);
  lit += vec3(1.0, 0.96, 0.9) * pow(max(dot(n, hv), 0.0), gloss) * sheen * 1.6;
  float rim = pow(1.0 - max(dot(n, v), 0.0), 3.0);
  lit += col * rim * 0.25;
  gl_FragColor = vec4(toSrgb(mix(lit, vec3(1.0, 0.92, 0.7), uFlash)), 1.0);
}`;
// ---- the ring gauge on the hob (sizzle_gauge) ----
const VS_QUAD = `
attribute vec3 aPos; attribute vec2 aUv;
uniform mat4 uVP, uModel;
varying vec2 vUv;
void main() { vUv = aUv; gl_Position = uVP * uModel * vec4(aPos, 1.0); }`;
const FS_GAUGE = GLSL_HEAD + `
uniform float uDone, uProgress, uCue, uHeat, uTime;
varying vec2 vUv;
void main() {
  vec2 q = (vUv - vec2(0.5)) * 2.0;
  float r = length(q);
  float an = atan(q.x, -q.y);
  float t = fract(an / 6.2831853 + 0.5);
  float s = t * 6.0;
  float id = floor(s);
  float f = fract(s);
  float inner = 0.74, outer = 0.97;
  float band = smoothstep(inner - 0.01, inner + 0.01, r) * (1.0 - smoothstep(outer - 0.01, outer + 0.01, r));
  float gap = smoothstep(0.0, 0.05, f) * (1.0 - smoothstep(0.95, 1.0, f));
  vec3 empty = vec3(0.30, 0.22, 0.38);
  vec3 gold = vec3(1.0, 0.79, 0.24);
  vec3 hot = mix(vec3(1.0, 0.54, 0.12), vec3(0.95, 0.21, 0.29), 0.5 + 0.5 * sin(uTime * 14.0));
  vec3 col = empty;
  float filled = step(id + 0.5, uDone);
  col = mix(col, gold, filled);
  float cur = step(abs(id - uDone), 0.25) * (1.0 - filled);
  col = mix(col, mix(vec3(1.0, 0.54, 0.12), hot, uCue), cur * step(f, max(uProgress, uCue)));
  float ink = 1.0 - smoothstep(0.0, 0.025, min(abs(r - inner), abs(r - outer)));
  col = mix(col, vec3(0.227, 0.137, 0.282), max(ink, 1.0 - gap));
  float glow = (1.0 - smoothstep(0.35, 0.74, r)) * uHeat;
  vec3 gl = mix(vec3(1.0, 0.45, 0.10), vec3(1.0, 0.85, 0.35), 0.5 + 0.5 * sin(uTime * 9.0 + r * 20.0));
  float a = max(band, glow * 0.85);
  gl_FragColor = vec4(toSrgb(mix(gl, col, band)), a);
}`;
// ---- the avatar: skinned, cel-shaded (chibi_toon), face = a pre-composed expression cell ----
const VS_SKIN = VS_HEAD + `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec2 aUv; attribute vec2 aJ; attribute float aW;
uniform mat4 uVP, uModel; uniform mat4 uBones[17]; uniform vec3 uPosMin, uPosScale;
uniform float uOutline, uOutlinePx; uniform vec2 uViewport;
varying vec3 vN; varying vec2 vUv;
void main() {
  mat4 sk = uBones[int(aJ.x)] * aW + uBones[int(aJ.y)] * (1.0 - aW);
  vec3 p = uPosMin + aPos * uPosScale;
  vec3 n = normalize(aNrm);
  mat4 m = uModel * sk;
  vN = normalize(m3(m) * n); vUv = aUv;
  if (uOutline > 0.0) {
    vec4 clip = uVP * m * vec4(p + n * uOutline, 1.0);
    vec3 nc = m3(uVP) * vN;
    clip.xy += normalize(nc.xy + vec2(1e-6)) / uViewport * 2.0 * uOutlinePx * clip.w;
    gl_Position = clip;
  } else gl_Position = uVP * m * vec4(p, 1.0);
}`;
const FS_SKIN = GLSL_HEAD + `
uniform sampler2D uTex; uniform vec2 uFace; uniform float uOutline; uniform vec4 uTint;
varying vec3 vN; varying vec2 vUv;
void main() {
  if (uOutline > 0.0) { gl_FragColor = vec4(0.17, 0.10, 0.19, 1.0); return; }
  float isFace = step(vUv.y, 0.748);
  vec2 tc;
  if (isFace > 0.5) tc = (uFace + clamp(vUv * 256.0, vec2(1.0), vec2(255.0, 191.0))) / 1024.0;
  else tc = vec2(vUv.x * 512.0, vUv.y * 512.0 + 512.0) / 1024.0;
  vec3 base = toLin(texture2D(uTex, tc).rgb);
  vec3 n = normalize(vN);
  if (!gl_FrontFacing) n = -n;
  float ndl = dot(n, normalize(vec3(-0.42, 0.66, 0.62)));
  float lit = smoothstep(-0.12, -0.08, ndl);
  lit = max(lit, isFace);
  float grey = dot(base, vec3(0.299, 0.587, 0.114));
  vec3 shade = mix(vec3(grey), base, 1.18) * 0.80 * vec3(0.787, 0.604, 0.888);
  vec3 col = mix(shade, base, lit);
  col = mix(col, uTint.rgb, uTint.a);
  gl_FragColor = vec4(toSrgb(col), 1.0);
}`;
// ---- particles (point sprites: puff, dot, sparkle, confetti) and the emote sticker ----
const VS_PART = `
attribute vec3 aPos; attribute vec4 aCol; attribute vec3 aNrm;
uniform mat4 uVP; uniform float uPx;
varying vec4 vCol; varying float vShape; varying float vRot;
void main() {
  vec4 c = uVP * vec4(aPos, 1.0);
  gl_Position = c;
  gl_PointSize = clamp(aNrm.x * uPx / max(c.w, 0.05), 1.0, 256.0);
  vCol = aCol; vShape = aNrm.y; vRot = aNrm.z;
}`;
const FS_PART = GLSL_HEAD + `
uniform sampler2D uTex; uniform float uSprite;
varying vec4 vCol; varying float vShape; varying float vRot;
void main() {
  vec2 q = gl_PointCoord * 2.0 - 1.0;
  if (uSprite > 0.5) {   // emote sticker: vCol.rg = cell x offset (0..1 of the sheet), vCol.a = alpha
    vec4 t = texture2D(uTex, vec2(vCol.r + gl_PointCoord.x * vCol.g, gl_PointCoord.y));
    gl_FragColor = vec4(t.rgb * t.a * vCol.a, t.a * vCol.a);
    return;
  }
  vec2 r = vec2(q.x * cos(vRot) - q.y * sin(vRot), q.x * sin(vRot) + q.y * cos(vRot));
  float d = length(q), m;
  if (vShape < 0.5) m = smoothstep(1.0, 0.3, d) * (0.75 + 0.25 * sin(r.x * 5.0 + r.y * 3.0));   // puff
  else if (vShape < 1.5) m = 1.0 - smoothstep(0.75, 1.0, d);                                    // dot
  else if (vShape < 2.5) { vec2 a = abs(r); m = max(1.0 - smoothstep(0.0, 0.18, min(a.x, a.y) + max(a.x, a.y) * 0.1), 0.0) * (1.0 - smoothstep(0.7, 1.0, d)); }   // sparkle
  else { vec2 a = abs(r); m = step(a.x, 0.9) * step(a.y, 0.5); }                               // confetti
  float al = m * vCol.a;
  gl_FragColor = vec4(toSrgb(vCol.rgb) * al, al);
}`;

function compile(gl, vs, fs) {
  const mk = (type, src) => {
    const s = gl.createShader(type);
    gl.shaderSource(s, src);
    gl.compileShader(s);
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error('shader: ' + gl.getShaderInfoLog(s));
    return s;
  };
  const p = gl.createProgram();
  gl.attachShader(p, mk(gl.VERTEX_SHADER, vs));
  gl.attachShader(p, mk(gl.FRAGMENT_SHADER, fs));
  for (const [n, i] of Object.entries(ATTR)) gl.bindAttribLocation(p, i, n);
  gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error('link: ' + gl.getProgramInfoLog(p));
  const u = {};
  const n = gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS);
  for (let i = 0; i < n; i++) {
    const info = gl.getActiveUniform(p, i);
    const name = info.name.replace(/\[0\]$/, '');
    u[name] = gl.getUniformLocation(p, info.name);
  }
  return { p, u };
}

/** A static mesh from a Geo (float attributes) or from typed arrays (avatar). */
function upload(gl, attrs, idx) {
  const list = [], sharedBufs = {};
  for (const a of attrs) {
    let buf = a.shared ? sharedBufs[a.shared] : null;
    if (!buf) {
      buf = gl.createBuffer();
      gl.bindBuffer(gl.ARRAY_BUFFER, buf);
      gl.bufferData(gl.ARRAY_BUFFER, a.data, gl.STATIC_DRAW);
      if (a.shared) sharedBufs[a.shared] = buf;
    }
    list.push({ ...a, buf, data: null });
  }
  const ib = gl.createBuffer();
  gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib);
  gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, idx, gl.STATIC_DRAW);
  return { attrs: list, ib, count: idx.length, type: idx instanceof Uint32Array ? gl.UNSIGNED_INT : gl.UNSIGNED_SHORT };
}
function geoMesh(gl, g, extra = []) {
  const n = g.count;
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (n > 65535 && !gl2 && !gl.getExtension('OES_element_index_uint')) throw new Error('mesh too big');
  const attrs = [
    { loc: ATTR.aPos, data: new Float32Array(g.pos), size: 3, type: gl.FLOAT },
    { loc: ATTR.aNrm, data: new Float32Array(g.nrm), size: 3, type: gl.FLOAT },
    { loc: ATTR.aCol, data: new Float32Array(g.col), size: 4, type: gl.FLOAT },
    ...extra.map((e) => ({ ...e, type: gl.FLOAT })),
  ];
  return upload(gl, attrs, n > 65535 ? new Uint32Array(g.idx) : new Uint16Array(g.idx));
}

// ================================================================ assets
async function fetchBin(url) {
  const r = await fetch(url);
  if (!r.ok) throw new Error(url + ': ' + r.status);
  const bytes = await inflate(await r.arrayBuffer());
  const dv = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  const magic = String.fromCharCode(bytes[0], bytes[1], bytes[2], bytes[3]);
  const jl = dv.getUint32(4, true);
  const meta = JSON.parse(new TextDecoder().decode(bytes.subarray(8, 8 + jl)));
  const blob = bytes.slice(8 + jl);   // own buffer: aligned typed-array views
  return { magic, meta, blob: blob.buffer };
}
function loadImage(url) {
  return new Promise((res, rej) => {
    const im = new Image();
    im.onload = () => res(im);
    im.onerror = () => rej(new Error('image ' + url));
    im.src = url;
  });
}
let shared = null;   // index, clips, emotes: loaded once per page
function loadShared() {
  if (!shared) shared = Promise.all([fetch(ASSET('index.json')).then((r) => { if (!r.ok) throw new Error('index'); return r.json(); }), fetchBin(ASSET('anims.bin')), loadImage(ASSET('emotes.webp'))])
    .then(([index, anims, emotes]) => ({ index, anims: parseClips(anims), emotes }))
    .catch((e) => { shared = null; throw e; });
  return shared;
}
const avatarCache = new Map();
function loadAvatar(id) {
  if (!avatarCache.has(id)) avatarCache.set(id, Promise.all([fetchBin(ASSET('av/' + id + '.bin')), loadImage(ASSET('av/' + id + '.webp'))])
    .then(([mesh, tex]) => ({ mesh, tex })).catch((e) => { avatarCache.delete(id); throw e; }));
  return avatarCache.get(id);
}
/** Starts downloading the Sizzle 3D assets (e.g. while the rules sheet is open). */
export function prefetchSizzle3D(avatarId) {
  loadShared().catch(() => { });
  if (avatarId) loadAvatar(resolveAvatar(avatarId)).catch(() => { });
}
const AVATAR_IDS = [];
for (const s of ['f', 'm']) for (const st of ['cute', 'cool', 'evil']) for (let i = 1; i <= 12; i++) AVATAR_IDS.push(`${s}-${st}-${String(i).padStart(2, '0')}`);
/** AvatarFaces.Resolve: known ids pass, anything else maps to a stable real avatar. */
export function resolveAvatar(id) {
  if (AVATAR_IDS.includes(id)) return id;
  let h = 2166136261 >>> 0;
  for (const ch of String(id || '')) { h ^= ch.charCodeAt(0); h = Math.imul(h, 16777619) >>> 0; }
  const m = /:(\d+)$/.exec(String(id || ''));
  if (m) h = (Number(m[1]) * 29 + 5) >>> 0;
  return AVATAR_IDS[h % AVATAR_IDS.length];
}
function parseClips(a) {
  const clips = {};
  for (const c of a.meta.clips) {
    const tracks = c.tracks.map((t) => ({
      j: t.j,
      r: t.r != null ? new Int16Array(a.blob, t.r, c.frames * 4) : null,
      t: t.t != null ? new Float32Array(a.blob, t.t, c.frames * 3) : null,
      s: t.s != null ? new Float32Array(a.blob, t.s, c.frames * 3) : null,
    }));
    clips[c.name] = { name: c.name, loop: c.loop, frames: c.frames, len: Math.max(c.len, 1 / a.meta.fps), fps: a.meta.fps, tracks };
  }
  return { joints: a.meta.joints, clips };
}

// ================================================================ avatar (skeleton, clips, moods: MgChibi + AvatarActor)
// Per-style personality (MgChibi + AvatarPersonality, docs/DESIGN.md §7): cheer, sad and victory differ between cute,
// cool and evil avatars; the gameplay signals (effort, nervous, shock) are the same for every style. `v` = this
// avatar's variant (0/1), picked once so it matches the TV's "a crowd does not move in sync".
const MOOD_FACE = { neutral: 'neutral', effort: 'effort', nervous: 'nervous', cheer: 'happy', shock: 'surprised', sad: 'disappointed', victory: 'cheering', cry: 'crying' };
const STYLE_FACE = {
  cute: { cheer: 'happy', sad: 'crying', victory: 'cheering' },
  cool: { cheer: 'smug', sad: 'disappointed', victory: 'smug' },
  evil: { cheer: 'laughing', sad: 'pouty', victory: 'laughing' },
};
const MOOD_LOOP = { effort: ['effort', 1], nervous: ['fidget', 1.2], sad: ['slump', 1], victory: ['dance', 1], neutral: ['idle', 1], wave: ['wave', 1] };
const STYLE_LOOP = {
  cute: { sad: () => 'cry', victory: (v) => (v ? 'cheer' : 'dance') },
  cool: { sad: () => 'slump', victory: () => 'win' },
  evil: { sad: () => 'pout', victory: (v) => (v ? 'dance' : 'taunt') },
};
const STYLE_REACT = {
  cute: { cheer: (v) => (v ? 'clap' : 'cheer'), victory: () => 'cheer', sad: () => 'cry' },
  cool: { cheer: (v) => (v ? 'point' : 'fist_pump'), victory: () => 'fist_pump', sad: () => 'slump' },
  evil: { cheer: (v) => (v ? 'taunt' : 'rub_hands'), victory: () => 'taunt', sad: () => 'pout' },
};
/** The style part of an avatar id (f-cool-01 → cool); unknown = cute (AvatarFaces.StyleOf). */
export function styleOf(id) { const st = String(id || '').split('-')[1]; return st === 'cool' || st === 'evil' ? st : 'cute'; }

class Avatar {
  constructor(gl, data, sh, seed, style = 'cute') {
    const { meta, blob } = data.mesh;
    this.meta = meta;
    const n = meta.verts;
    this.mesh = upload(gl, [
      { loc: ATTR.aPos, data: new Uint16Array(blob, meta.off.pos, n * 3), size: 3, type: gl.UNSIGNED_SHORT, norm: true },
      { loc: ATTR.aNrm, data: new Int8Array(blob, meta.off.nrm, n * 3), size: 3, type: gl.BYTE, norm: true },
      { loc: ATTR.aUv, data: new Uint16Array(blob, meta.off.uv, n * 2), size: 2, type: gl.UNSIGNED_SHORT, norm: true },
      { loc: ATTR.aJ, data: new Uint8Array(blob, meta.off.skin, n * 3), size: 2, type: gl.UNSIGNED_BYTE, stride: 3, off: 0, shared: 'skin' },
      { loc: ATTR.aW, data: null, size: 1, type: gl.UNSIGNED_BYTE, norm: true, stride: 3, off: 2, shared: 'skin' },
    ], new Uint16Array(blob, meta.off.idx, meta.indices));
    this.ibm = new Float32Array(blob, meta.off.ibm, meta.joints.length * 16);
    this.joints = meta.joints;
    this.tex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, this.tex);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB, gl.RGB, gl.UNSIGNED_BYTE, data.tex);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    this.sh = sh;
    this.clips = sh.anims.clips;
    // the clip library's joints by name → this mesh's joint index
    this.jmap = sh.anims.joints.map((name) => this.joints.findIndex((j) => j.name === name));
    this.local = this.joints.map((j) => ({ t: [...j.t], r: [...j.r], s: [...j.s] }));
    this.world = this.joints.map(() => new Float32Array(16));
    this.bones = new Float32Array(this.joints.length * 16);
    this.rng = seed;
    this.jitter = 0.94 + this.rand() * 0.12;
    this.style = STYLE_FACE[style] ? style : 'cute';
    this.variant = this.rand() < 0.5 ? 0 : 1;
    // animation state: current clip (+ time) blending in over the previous one
    this.cur = null; this.prev = null; this.blend = 1; this.blendDur = 0.15;
    this.ambient = 'idle'; this.ambientSpeed = 1; this.oneShotLeft = 0;
    this.mood = 'effort'; this.react = null; this.reactLeft = 0; this.busy = 0;
    this.face = 'effort'; this.baseFace = 'effort'; this.faceHold = 0; this.blink = false; this.blinkIn = 0.6 + this.rand() * 4; this.blinkLeft = 0;
    this.emote = null; this.emoteT = 0;
    this.t = 0;
    this.play(MOOD_LOOP.effort[0], 0, true);
    this.cur.time = this.rand() * this.clips[this.cur.name].len;
  }
  rand() { this.rng = (Math.imul(this.rng, 1664525) + 1013904223) >>> 0; return this.rng / 4294967296; }
  play(name, blend, loop, speed = 1) {
    if (!this.clips[name]) name = 'idle';
    if (this.cur && this.cur.name === name && loop) { this.cur.speed = speed; return; }
    this.prev = this.cur; this.blend = blend > 0 && this.prev ? 0 : 1; this.blendDur = blend || 0.15;
    this.cur = { name, time: 0, speed, loop };
  }
  /** The face of a mood in this avatar's style (MgChibi.Face). */
  moodFace(m) { return STYLE_FACE[this.style][m] || MOOD_FACE[m] || 'neutral'; }
  /** The looping clip of a mood in this avatar's style (MgChibi.VictoryLoop / SadLoop). */
  moodLoop(m) {
    const [c, sp] = MOOD_LOOP[m] || MOOD_LOOP.neutral;
    const own = STYLE_LOOP[this.style][m];
    return [own ? own(this.variant) : c, sp];
  }
  /** Lasting mood (MgChibi.SetMood): face + looping body clip. */
  setMood(m) {
    if (m === this.mood) return;
    this.mood = m;
    this.setFace(this.moodFace(m), 0);
    if (m === 'sad' && this.style === 'evil') this.pop('steam');
    if (this.busy <= 0) { const [c, sp] = this.moodLoop(m); this.play(c, 0.18, true, sp); }
  }
  /** Short reaction (MgChibi.React): face for `sec`, plus a one-shot gesture. */
  reactTo(m, sec) {
    this.react = m; this.reactLeft = sec;
    this.setFace(this.moodFace(m), Math.max(0.3, sec));
    const own = STYLE_REACT[this.style][m];
    const g = own ? own(this.variant) : { shock: 'shock', effort: 'effort', nervous: 'fidget' }[m];
    if (m === 'sad' && this.style === 'evil') this.pop('anger');
    if (!g || !this.clips[g]) return;
    const c = this.clips[g];
    const total = c.loop ? c.len * Math.ceil(1.6 / c.len) : c.len;
    this.play(g, 0.12, false);
    this.cur.time = 0;
    this.busy = Math.max(0.3, total / this.jitter - 0.12);   // AvatarActor: the one-shot, then back to the lasting clip
  }
  /** Pops an emote sticker (one the bake included) instead of the expression's own. */
  pop(name) {
    const k = this.sh.index.emotes.indexOf(name);
    if (k >= 0) { this.emote = k; this.emoteT = 0; }
  }
  setFace(f, hold) {
    if (hold > 0) { this.faceHold = hold; } else { this.baseFace = f; this.faceHold = 0; }
    if (f !== this.face) {
      this.face = f;
      const em = this.sh.index.emoteOf[f];
      if (em) { this.emote = this.sh.index.emotes.indexOf(em); this.emoteT = 0; }
    }
  }
  faceCell() {
    const f = this.sh.index.faces[this.face] || this.sh.index.faces.neutral;
    return this.blink && f.blink ? f.blink : f.open;
  }
  update(dt) {
    this.t += dt;
    if (this.faceHold > 0 && (this.faceHold -= dt) <= 0) this.face = this.baseFace || this.moodFace(this.mood);
    if (this.reactLeft > 0) this.reactLeft -= dt;
    if (this.busy > 0 && (this.busy -= dt) <= 0) { const [c, sp] = this.moodLoop(this.mood); this.play(c, 0.2, true, sp); }
    // blinking (AvatarActor): every 2.2–5.8 s, now and then a double blink
    if (this.blinkLeft > 0) { if ((this.blinkLeft -= dt) <= 0) this.blink = false; }
    else if ((this.blinkIn -= dt) <= 0) { this.blinkIn = this.rand() < 0.18 ? 0.22 : 2.2 + this.rand() * 3.6; this.blink = true; this.blinkLeft = 0.11; }
    if (this.emote != null && (this.emoteT += dt) > 1.6) this.emote = null;
    const adv = (s) => { if (!s) return; const c = this.clips[s.name]; s.time += dt * s.speed * this.jitter; if (s.loop) s.time %= c.len; else s.time = Math.min(s.time, c.len); };
    adv(this.cur); adv(this.prev);
    if (this.blend < 1) this.blend = Math.min(1, this.blend + dt / this.blendDur);
    // pose: rest, then the previous clip, then the current one blended over it
    for (let i = 0; i < this.joints.length; i++) { const j = this.joints[i], l = this.local[i]; l.t = [...j.t]; l.r = [...j.r]; l.s = [...j.s]; }
    if (this.prev && this.blend < 1) this.sample(this.prev, 1);
    this.sample(this.cur, this.prev && this.blend < 1 ? this.blend : 1);
    for (let i = 0; i < this.joints.length; i++) {
      const j = this.joints[i], l = this.local[i];
      mTRS(this.world[i], l.t, l.r, l.s);
      if (j.parent >= 0) mMul(this.world[i], this.world[j.parent], this.world[i]);
      const out = this.bones.subarray(i * 16, i * 16 + 16);
      mMul(out, this.world[i], this.ibm.subarray(i * 16, i * 16 + 16));
    }
  }
  sample(s, w) {
    const c = this.clips[s.name];
    const f = Math.min(c.frames - 1, s.time * c.fps), f0 = Math.floor(f), f1 = Math.min(c.frames - 1, f0 + 1), k = f - f0;
    for (const tr of c.tracks) {
      const i = this.jmap[tr.j];
      if (i < 0) continue;
      const l = this.local[i];
      if (tr.r) {
        const a = [tr.r[f0 * 4] / 32767, tr.r[f0 * 4 + 1] / 32767, tr.r[f0 * 4 + 2] / 32767, tr.r[f0 * 4 + 3] / 32767];
        const b = [tr.r[f1 * 4] / 32767, tr.r[f1 * 4 + 1] / 32767, tr.r[f1 * 4 + 2] / 32767, tr.r[f1 * 4 + 3] / 32767];
        const q = qSlerp(qNorm(a), qNorm(b), k);
        l.r = w >= 1 ? q : qSlerp(l.r, q, w);
      }
      if (tr.t) { const v = v3.lerp([tr.t[f0 * 3], tr.t[f0 * 3 + 1], tr.t[f0 * 3 + 2]], [tr.t[f1 * 3], tr.t[f1 * 3 + 1], tr.t[f1 * 3 + 2]], k); l.t = w >= 1 ? v : v3.lerp(l.t, v, w); }
      if (tr.s) { const v = v3.lerp([tr.s[f0 * 3], tr.s[f0 * 3 + 1], tr.s[f0 * 3 + 2]], [tr.s[f1 * 3], tr.s[f1 * 3 + 1], tr.s[f1 * 3 + 2]], k); l.s = w >= 1 ? v : v3.lerp(l.s, v, w); }
    }
  }
  /** Model-space position of the head joint (for the emote sticker). */
  head() { const i = this.joints.findIndex((j) => j.name === 'head'); if (i < 0) return [0, 0.76, 0]; const m = this.world[i]; return [m[12], m[13], m[14]]; }
}

// ================================================================ the view
const SLOT_HUES = [['F2364B', 'FF9AA5', 'A3182B'], ['38B6FF', 'A5DDFF', '1378B8'], ['FFC93C', 'FFE59A', 'B38600'], ['27B36A', '8FE0B4', '12754A'],
  ['8A5CF6', 'C6B0FB', '5330B0'], ['FF8A1F', 'FFC48A', 'B85A00'], ['FF6FA3', 'FFB9D2', 'C2356E'], ['14C8B8', '8BE6DC', '0B7F78'],
  ['3D6BFF', 'A3B8FF', '1F3BB3'], ['9BD53A', 'CDEB98', '5E8F12'], ['E24BD6', 'F2A8EC', '9A2191'], ['B5733C', 'DDB892', '6E4322']];
/** Mg.SlotColor / SlotColor2 / SlotTone for a 1-based slot number. */
function slotColors(n) {
  const s = (((n | 0) - 1) % 36 + 36) % 36, hue = s % 12, tone = Math.floor(s / 12);
  const c = hex(SLOT_HUES[hue][tone]);
  const srgb = SLOT_HUES[hue][tone];
  let c2 = c;
  if (tone === 1) c2 = hex('FFFFFF');
  else if (tone === 2) { const v = parseInt(srgb, 16); const ch = [(v >> 16) & 255, (v >> 8) & 255, v & 255].map((x) => x / 255 + (1 - x / 255) * 0.35); c2 = [lin1(ch[0]), lin1(ch[1]), lin1(ch[2]), 1]; }
  return { c, c2, tone };
}

/** Camera and avatar placement. The TV cell (landscape) looks down at 56° with the avatar just left of the hob
 * (x ≈ −1.0, off the hob's ±1.0, so it is never cut by it). On the phone's portrait pad: a little wider so the
 * avatar fits beside the pan, the extra height shows the counter behind. */
const LAYOUT = {
  a: { pitch: 56, fovy: 38, halfW: 1.12, minDist: 2.5, look: [-0.17, 0.02, 0.16], av: [-1.0, 0.625, 0.45], avScale: 0.68, avYaw: 0 },
  b: { pitch: 56, fovy: 40, halfW: 1.05, minDist: 2.6, look: [-0.1, 0.12, -0.12], av: [-0.6, 0.5, -1.12], avScale: 0.72, avYaw: 0.3 },
};

export function webglAvailable() {
  try { const c = document.createElement('canvas'); return !!(c.getContext('webgl2') || c.getContext('webgl')); } catch { return false; }
}

/**
 * Creates the 3D view. opts: { avatarId, slot (1-based), avatar: true }. Resolves to
 * { el, feed(sz), resetStream(), setPaused(bool), destroy(), stats() }; rejects when WebGL or the scene fails.
 */
export async function createSizzle3D(opts = {}) {
  const canvas = document.createElement('canvas');
  canvas.className = 'sz3d';
  const ctxOpts = { antialias: true, alpha: false, depth: true, stencil: false, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  const sh = await loadShared();
  let avatarData = null;
  const avatarId = resolveAvatar(opts.avatarId);
  if (opts.avatar !== false) {
    try { avatarData = await loadAvatar(avatarId); }
    catch (e) { console.warn('sizzle3d: avatar unavailable, drawing without it', e); }
  }
  if (gl.isContextLost()) throw new Error('context lost');

  // ---- programs ----
  const P = {
    toon: compile(gl, VS_BASIC, FS_TOON),
    slot: compile(gl, VS_BASIC, FS_SLOT),
    pan: compile(gl, VS_BASIC, FS_PAN),
    cube: compile(gl, VS_CUBE, FS_CUBE),
    gauge: compile(gl, VS_QUAD, FS_GAUGE),
    skin: compile(gl, VS_SKIN, FS_SKIN),
    part: compile(gl, VS_PART, FS_PART),
  };

  // ---- geometry ----
  let geo = GEO_DEFAULT.slice();
  let meshes = null;
  const build = () => {
    const [cube, floorR, arcR, wallDeg, rimR, depth] = geo;
    const wall = wallDeg * DEG, slope = Math.tan(wall);
    const arcEndR = floorR + arcR * Math.sin(wall), arcEndY = arcR * (1 - Math.cos(wall));
    const prof = [], cols = [];
    const INNER = [0, 0, 0, 1], RIM = [0.2, 0, 0, 1], OUTER = [1, 0, 0, 1];
    const Pt = (r, y, c) => { prof.push([r, y]); cols.push(c); };
    for (const r of [0.001, 0.12, 0.24, 0.34, 0.40, floorR]) Pt(r, 0, INNER);
    for (let k = 1; k <= 6; k++) { const a = wall * k / 6; Pt(floorR + arcR * Math.sin(a), arcR * (1 - Math.cos(a)), INNER); }
    Pt(rimR - (depth - 0.16) / slope, 0.16, INNER);
    Pt(rimR - 0.006 / slope, depth - 0.006, INNER);
    const lip = 0.013, cx = rimR + lip * 0.6, cy = depth - 0.002;
    for (let k = 0; k <= 6; k++) { const a = Math.PI * (0.85 - 1.25 * k / 6); Pt(cx + lip * Math.cos(a), cy + lip * Math.sin(a), RIM); }
    const th = 0.016;
    Pt(rimR + th, depth - 0.03, OUTER);
    Pt(arcEndR + th * 1.1, arcEndY - 0.006, OUTER);
    Pt(floorR + 0.07, -0.012, OUTER);
    Pt(floorR + 0.02, -PAN_BASE + 0.004, OUTER);
    Pt(floorR - 0.01, -PAN_BASE, OUTER);
    Pt(0.25, -PAN_BASE, OUTER);
    Pt(0.001, -PAN_BASE, OUTER);
    const pan = new Geo().lathe(prof, cols, 72);
    const zr = rimR + 0.03;
    pan.box([0.14, 0.09, 0.03], [0, depth - 0.06, zr - 0.012], OUTER, [-20, 0, 0]);
    pan.sphere(0.016, [-0.045, depth - 0.05, zr - 0.03], OUTER, [1, 1, 0.5], 8);
    pan.sphere(0.016, [0.045, depth - 0.05, zr - 0.03], OUTER, [1, 1, 0.5], 8);
    pan.cyl(0.034, 0.046, 0.5, [0, depth - 0.01, zr + 0.24], OUTER, 14, [78, 0, 0]);
    pan.cyl(0.03, 0.036, 0.07, [0, depth + 0.045, zr + 0.5], OUTER, 14, [78, 0, 0]);
    const grip = new Geo().capsule(0.052, 0.5, [0, 0.335, 1.31], [1, 1, 1, 1], [78, 0, 0])
      .cyl(0.06, 0.06, 0.03, [0, 0.29, 1.07], [C.cream[0], C.cream[1], C.cream[2], 0.4], 14, [78, 0, 0]);
    // the cube (SizzleView.CubeMesh): rounded corners, per-face index and uv
    const h = cube / 2, cc = (h - ROUND) / h;
    const ts = [-1, -(1 + cc) / 2, -cc, -cc * 0.6, -cc * 0.2, cc * 0.2, cc * 0.6, cc, (1 + cc) / 2, 1];
    const cg = new Geo(); const uvs = [], faces = [];
    const FN = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
    for (let f = 0; f < 6; f++) {
      const fn = FN[f], u = Math.abs(fn[1]) > 0.5 ? [1, 0, 0] : v3.norm(v3.cross([0, 1, 0], fn)), w = v3.cross(fn, u);
      const start = cg.count, m = ts.length, lim = h - ROUND;
      for (let b = 0; b < m; b++) for (let a = 0; a < m; a++) {
        const p = [0, 1, 2].map((k) => (fn[k] + u[k] * ts[a] + w[k] * ts[b]) * h);
        const q = p.map((x) => clamp(x, -lim, lim));
        const d = v3.norm(v3.sub(p, q));
        const v = v3.add(q, v3.scale(d, ROUND));
        cg.pos.push(...v); cg.nrm.push(...d); cg.col.push(1, 1, 1, 1);
        uvs.push((ts[a] + 1) / 2, (1 - ts[b]) / 2); faces.push(f);
      }
      for (let b = 0; b < m - 1; b++) for (let a = 0; a < m - 1; a++) {
        const i0 = start + b * m + a, i1 = i0 + 1, i2 = i0 + m, i3 = i2 + 1;
        cg.idx.push(i0, i1, i2, i1, i3, i2);
      }
    }
    // the stove, counter, floor and backdrop (SizzleView.StoveMesh / BackdropMesh), toon-shaded
    const st = new Geo()
      .box([3.9, 0.5, 3.0], [0, 0.25, -0.1], C.wood)
      .box([3.94, 0.12, 0.06], [0, 0.44, 1.41], C.woodDark)
      .box([2.0, 0.12, 1.86], [0, 0.56, 0], C.red)
      .box([1.86, 0.03, 1.72], [0, 0.625, 0], C.cooktop)
      .cyl(0.3, 0.32, 0.02, [0, 0.63, 0], C.burner, 24);
    for (let k = -1; k <= 1; k++) st.cyl(0.06, 0.06, 0.05, [k * 0.3, 0.56, 0.95], C.gold, 10, [90, 0, 0]);
    st.cyl(0.09, 0.1, 0.24, [1.55, 0.62, -1.05], C.snow, 10).sphere(0.09, [1.55, 0.75, -1.05], C.ice, [1, 1, 1], 8)
      .cyl(0.09, 0.1, 0.24, [1.27, 0.62, -1.15], C.snow, 10).sphere(0.09, [1.27, 0.75, -1.15], C.pine, [1, 1, 1], 8)
      .sphere(0.16, [1.5, 0.58, -0.55], C.gold, [1, 0.5, 1], 10).sphere(0.13, [1.35, 0.56, -0.3], C.pink, [1, 0.45, 1], 10)
      .box([9, 0.1, 8], [0, -0.05, -1.2], C.floor);
    for (let k = 0; k < 4; k++) st.cyl(0.16, 0.16, 8, [0, 0.16 + k * 0.3, -2.5], k % 2 === 0 ? C.wood : C.woodDark, 8, [0, 0, 90]);
    st.sphere(1.0, [-2.6, 0, -2.0], C.frost, [1.6, 0.35, 0.8], 12).sphere(1.0, [2.8, 0, -2.1], C.frost, [1.4, 0.3, 0.7], 12);
    const gift = (at, size, box, ribbon, yaw) => {
      st.box(size, [at[0], at[1] + size[1] / 2, at[2]], box, [0, yaw, 0]);
      st.box([size[0] * 1.02, size[1] * 1.02, size[2] * 0.22], [at[0], at[1] + size[1] / 2, at[2]], ribbon, [0, yaw, 0]);
      st.box([size[0] * 0.22, size[1] * 1.02, size[2] * 1.02], [at[0], at[1] + size[1] / 2, at[2]], ribbon, [0, yaw, 0]);
    };
    gift([-1.9, 0, -1.9], [0.6, 0.5, 0.6], C.pine, C.gold, 15);
    gift([-2.5, 0.1, -1.6], [0.42, 0.36, 0.42], C.ice, C.snow, -20);
    gift([2.1, 0, -1.9], [0.55, 0.6, 0.55], C.grape, C.gold, 30);
    for (let k = 0; k < 13; k++) st.sphere(0.07, [-3 + k * 0.5, 0.62 - 0.12 * Math.abs(Math.sin(k * Math.PI / 4)), -2.25], PARTY[k % 7], [1, 1, 1], 8);
    const cloth = new Geo().box([3.9, 0.002, 3.0], [0, 0, 0], [1, 1, 1, 1]);   // drawn at (0, 0.503, −0.1)
    const quad = new Geo();
    quad.pos.push(-0.93, 0, -0.93, 0.93, 0, -0.93, 0.93, 0, 0.93, -0.93, 0, 0.93); quad.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0);
    quad.col.push(...Array(16).fill(1)); quad.idx.push(0, 2, 1, 0, 3, 2);
    meshes = {
      pan: geoMesh(gl, pan), grip: geoMesh(gl, grip), stove: geoMesh(gl, st), cloth: geoMesh(gl, cloth),
      cube: geoMesh(gl, cg, [{ loc: ATTR.aUv, data: new Float32Array(uvs), size: 2 }, { loc: ATTR.aFace, data: new Float32Array(faces), size: 1 }]),
      gauge: geoMesh(gl, quad, [{ loc: ATTR.aUv, data: new Float32Array([0, 0, 1, 0, 1, 1, 0, 1]), size: 2 }]),
    };
    oilR = floorR + Math.sqrt(arcR * arcR - (arcR - OIL_LEVEL) ** 2);
  };
  let oilR = 0.49;
  build();

  const avatar = avatarData ? new Avatar(gl, avatarData, sh, (Math.random() * 4294967296) >>> 0, styleOf(avatarId)) : null;
  const emoteTex = gl.createTexture();
  gl.bindTexture(gl.TEXTURE_2D, emoteTex);
  gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
  gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, sh.emotes);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE);
  gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
  const partBuf = gl.createBuffer();
  const slot = slotColors(opts.slot || 1);

  // ---- drawing helpers ----
  let enabled = new Set();
  function bindMesh(m) {
    const now = new Set();
    for (const a of m.attrs) {
      gl.bindBuffer(gl.ARRAY_BUFFER, a.buf);
      gl.enableVertexAttribArray(a.loc);
      gl.vertexAttribPointer(a.loc, a.size, a.type, !!a.norm, a.stride || 0, a.off || 0);
      now.add(a.loc);
    }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }
  const draw = (m) => { bindMesh(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); };
  const ident = mIdent();
  const VP = new Float32Array(16), view = new Float32Array(16), proj = new Float32Array(16), model = new Float32Array(16);
  let camPos = [0, 2, 3];

  // ---- state from the stream ----
  const buf = [];               // samples {k, at (ms), s, f, q, p, pa, c, nd, oi, ev}
  let base = null;              // ms of tick 0 on our clock (fastest recent arrival)
  const recentAt = [];
  let lastK = -1;
  const seenEv = new Set();
  let evFloor = -1;
  const view3 = {
    s: 0, f: 3, q: [0, 0, 0, 1], p: [0, geo[0] / 2, 0], pa: [0, 0, 0, 0, 0], c: [0, 0, 0, 0, 0, 0], nd: 0, oi: 0, have: false,
  };
  const fx = { pop: 1, flash: 0, oi: 0, spit: 0, steam: 0, punch: 0, tilt: 0, winner: false, winT: -1 };
  const parts = [];
  let prevState = -1;
  const MAX_PARTS = 160;
  let delayMs = 90;
  const dbg = { renderK: 0, px: 0 };
  let layout = opts.layout || 'a';

  function feed(m) {
    if (!m || typeof m.k !== 'number') return;
    const now = performance.now();
    if (Array.isArray(m.geo) && m.geo.length >= 6 && m.geo.some((x, i) => Math.abs(x - geo[i]) > 1e-4)) { geo = m.geo.slice(0, 6); build(); }
    if (m.k < lastK - 30) resetStream();             // a new minigame (practice → round): start over
    if (m.k <= lastK) return;                         // late or duplicate packet (unordered channel)
    // our clock's time of tick 0: the earliest arrival (least delayed) of the recent samples. A jump far later
    // (the game was paused, the phone slept, the path switched) re-syncs at once; otherwise the window minimum lets
    // it settle a little later when the network got slower.
    const at = now - (m.k * 1000) / TICK;
    recentAt.push(at);
    if (recentAt.length > 12) recentAt.shift();
    if (base == null || at < base) base = at;
    else if (at > base + 300) { base = at; recentAt.length = 0; recentAt.push(at); }
    else if (recentAt.length >= 12) { const lo = Math.min(...recentAt); if (lo > base + 25) base = lo; }
    const prev = buf[buf.length - 1];
    // the server skips unchanged views (≥ 0.5 s apart): hold the last state until just before this one
    if (prev && m.k - prev.k > 8) buf.push({ ...prev, k: m.k - 2, ev: null });
    buf.push({ k: m.k, s: m.s | 0, f: m.f | 0, q: m.q, p: m.p, pa: m.pa, c: m.c, nd: m.nd | 0, oi: (m.oi || 0) / 100, ev: m.ev });
    lastK = m.k;
    while (buf.length > 40) buf.shift();
  }
  function resetStream() {
    buf.length = 0; base = null; recentAt.length = 0; lastK = -1; seenEv.clear(); evFloor = -1; view3.have = false; fx.winner = false; fx.winT = -1; prevState = -1;
  }
  const M = (a, i) => (a && a[i] != null ? a[i] / 1000 : 0);
  const Q = (a) => (Array.isArray(a) && a.length === 4 && (a[0] || a[1] || a[2] || a[3]) ? qNorm([a[0], a[1], a[2], a[3]]) : [0, 0, 0, 1]);

  /** Plays the buffer back `delayMs` behind the newest data, interpolated; events fire as playback passes them. */
  function sampleStream(now) {
    if (!buf.length) return;
    const renderK = ((now - base - delayMs) * TICK) / 1000;
    dbg.renderK = renderK;
    let i = 0;
    while (i + 1 < buf.length && buf[i + 1].k <= renderK) i++;
    const a = buf[i], b = buf[Math.min(i + 1, buf.length - 1)];
    let k = b.k > a.k ? clamp((renderK - a.k) / (b.k - a.k), 0, 1) : 0;
    if (renderK > buf[buf.length - 1].k + 20) { k = 1; }            // starved: hold the newest
    if (b.k - a.k > 30 || (a.s === 3 && b.s !== 3)) k = renderK >= b.k ? 1 : 0;   // big gap or a new cube: snap
    const L = (x, y, j) => lerp(M(x, j), M(y, j), k);
    view3.q = qSlerp(Q(a.q), Q(b.q), k);
    view3.p = [L(a.p, b.p, 0), L(a.p, b.p, 1), L(a.p, b.p, 2)];
    view3.pa = [0, 1, 2, 3, 4].map((j) => L(a.pa, b.pa, j));
    const src = k < 0.5 ? a : b;
    view3.s = src.s; view3.f = src.f; view3.nd = src.nd;
    view3.c = (src.c || [0, 0, 0, 0, 0, 0]).slice();
    view3.oi = lerp(a.oi, b.oi, k);
    view3.have = true;
    dbg.px = view3.p[0];
    // events up to the playback point, each once
    for (let j = 0; j <= Math.min(i + 1, buf.length - 1); j++) {
      for (const e of buf[j].ev || []) {
        if (e.t > renderK + 1 || e.t <= evFloor) continue;
        const key = e.t + ':' + e.k;
        if (seenEv.has(key)) continue;
        seenEv.add(key);
        onEvent(e);
      }
    }
    if (seenEv.size > 200) { evFloor = renderK - 30; for (const key of seenEv) if (+key.split(':')[0] <= evFloor) seenEv.delete(key); }
    while (buf.length > 2 && buf[1].k < renderK - 30) buf.shift();
  }

  // ---- events → effects and avatar reactions (SizzleView.OnEvent) ----
  function onEvent(e) {
    switch (e.k) {
      case 'cooked': fx.flash = 1; sparks(); break;
      case 'flip': fx.punch = 1; spits(8, 1.2); break;
      case 'hop': avatar && avatar.reactTo('shock', 0.5); break;
      case 'hit': { const v = e.v ?? 1.5; spits(Math.round(clamp(v * 4, 2, 18)), 1 + Math.min(0.8, v * 0.12)); break; }
      case 'land': wisps(6, 0.25, 0.7); if (avatar && !fx.winner) avatar.reactTo('cheer', 0.8); break;
      case 'lost': fx.tilt = 1; if (avatar) avatar.reactTo('sad', 1.7); break;
      case 'newcube': fx.pop = 0; wisps(5, 0.22, 0.5); break;
      case 'done': crown(); break;
      case 'quit': avatar && avatar.setMood('sad'); break;
    }
  }
  function crown() {
    if (fx.winner) return;
    fx.winner = true; fx.winT = 0;
    if (avatar) avatar.setMood('victory');
    confetti([0, PAN_Y + 0.3, 0], 50);
  }

  // ---- particles (MgParticles) ----
  function emit(shape, pos, vel, col, life, size0, size1, gravity = 0, drag = 0, rotVel = 0, alpha = 1) {
    if (parts.length >= MAX_PARTS) return;
    parts.push({ shape, pos: pos.slice(), vel: vel.slice(), col, life: 0, max: life, size0, size1, gravity, drag, rot: Math.random() * 6.28, rotVel, alpha });
  }
  let panQ = [0, 0, 0, 1], panPos = [0, PAN_Y, 0], cubeLocal = [0, 0, 0], cubeWorld = [0, PAN_Y + 0.15, 0];
  const SPIT_A = hex('FFF6D8'), SPIT_B = hex('FFD27A'), STEAM = hex('FFFFFF'), STEAM_CUE = hex('FFE9CC'), SMOKE = hex('B9B2AC'), WISP = hex('FFF4E6');
  function spits(n, speed) {
    const at = v3.add(panPos, qRot(panQ, [cubeLocal[0], OIL_LEVEL + 0.005, cubeLocal[2]]));
    for (let i = 0; i < n; i++) {
      const a = rand(0, 6.283), dir = [Math.cos(a), 0, Math.sin(a)];
      emit(1, v3.add(at, v3.scale(dir, geo[0] * rand(0.52, 0.7))), [dir[0] * rand(0.2, 0.7) * speed, rand(0.8, 1.7) * speed, dir[2] * rand(0.2, 0.7) * speed],
        Math.random() < 0.5 ? SPIT_A : SPIT_B, rand(0.25, 0.42), rand(0.018, 0.03), 0.01, 9);
    }
  }
  function wisps(n, alpha, speed) {
    const c = [cubeWorld[0], PAN_Y + 0.03, cubeWorld[2]];
    for (let i = 0; i < n; i++) {
      const a = 6.283 * (i + rand(0, 0.6)) / Math.max(1, n), dir = [Math.cos(a), 0, Math.sin(a)];
      emit(0, v3.add(c, v3.scale(dir, geo[0] * 0.62)), v3.add(v3.scale(dir, speed * rand(0.8, 1.3)), [0, 0.15, 0]), WISP, rand(0.35, 0.5), 0.08, 0.22, 0, 2.5, 0, alpha);
    }
  }
  function sparks() {
    const at = [0, PAN_Y + 0.38, 0];
    for (let i = 0; i < 8; i++) {
      const d = v3.norm([rand(-1, 1), Math.abs(rand(-1, 1)), rand(-1, 1)]);
      emit(2, at, v3.scale(d, rand(0.5, 1) * 2.2), C.gold, rand(0.6, 1) * 0.5, 0.16, 0.03, 7, 1, rand(-6, 6));
    }
  }
  function confetti(at, n) {
    for (let i = 0; i < n; i++) {
      const d = v3.norm(v3.add([0, 1, 0], v3.scale(v3.norm([rand(-1, 1), rand(-1, 1), rand(-1, 1)]), 0.5)));
      emit(3, at, v3.scale(d, rand(0.5, 1) * 4.2), PARTY[(Math.random() * 6) | 0], rand(1.4, 2.6), rand(0.12, 0.2) * 0.7, rand(0.1, 0.16) * 0.7, 5.5, 1.6, rand(-12, 12));
    }
  }

  // ---- sizing, frame pacing, visibility ----
  const weak = (navigator.deviceMemory && navigator.deviceMemory <= 3) || (navigator.hardwareConcurrency && navigator.hardwareConcurrency <= 4);
  let dprCap = weak ? 1.5 : 2, detail = 1;
  let W = 0, H = 0;
  function resize() {
    const r = canvas.getBoundingClientRect();
    const dpr = Math.min(window.devicePixelRatio || 1, dprCap);
    const w = Math.max(1, Math.round(r.width * dpr)), h = Math.max(1, Math.round(r.height * dpr));
    if (w !== canvas.width || h !== canvas.height) { canvas.width = w; canvas.height = h; }
    W = w; H = h;
  }
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  let raf = 0, lastDraw = 0, destroyed = false, slowFrames = 0, frames = 0, drawMs = 0, lost = false;
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (opts.onLost) opts.onLost(); });

  function loop(now) {
    raf = requestAnimationFrame(loop);
    if (document.hidden || lost || destroyed) return;
    if (now - lastDraw < 1000 / FPS_CAP - 2) return;
    const dt = Math.min(0.1, lastDraw ? (now - lastDraw) / 1000 : 0.033);
    lastDraw = now;
    const t0 = performance.now();
    try { frame(now, dt); } catch (e) { console.error(e); }
    // weak GPU: frames taking long → lower the pixel ratio, then the fine shader detail
    const ms = performance.now() - t0;
    drawMs = drawMs * 0.9 + ms * 0.1;
    frames++;
    if (dt > 0.05) slowFrames++; else slowFrames = Math.max(0, slowFrames - 1);
    if (slowFrames > 45) {
      slowFrames = 0;
      if (dprCap > 1) { dprCap = Math.max(1, dprCap - 0.5); resize(); }
      else if (detail > 0) detail = 0;
    }
  }

  function frame(now, dt) {
    if (!W) resize();
    sampleStream(now);
    const s = view3;
    // pan pose: rotation vector (ax, 0, az) about the floor centre, then the floor centre's offset
    const ax = s.pa[0], az = s.pa[1], ang = Math.hypot(ax, az);
    panQ = ang > 1e-5 ? qAxis(ax / ang, 0, az / ang, ang) : [0, 0, 0, 1];
    panPos = [s.pa[2], PAN_Y + s.pa[3], s.pa[4]];
    cubeWorld = [s.p[0], PAN_Y + s.p[1], s.p[2]];
    cubeLocal = qRot(qConj(panQ), v3.sub(cubeWorld, panPos));
    const panUp = qRot(panQ, [0, 1, 0]);
    const cubeHalf = geo[0] / 2;
    const halfH = cubeHalf * (Math.abs(v3.dot(qRot(s.q, [1, 0, 0]), panUp)) + Math.abs(v3.dot(qRot(s.q, [0, 1, 0]), panUp)) + Math.abs(v3.dot(qRot(s.q, [0, 0, 1]), panUp)));
    const baseH = Math.max(0, cubeLocal[1] - halfH);
    const inPan = s.s !== 3 && Math.hypot(cubeLocal[0], cubeLocal[2]) < geo[4];
    const down = clamp(s.f, 0, 5);
    const cookDown = (s.c[down] || 0) / 100;
    const searing = (s.s === 0 || s.s === 1) && !fx.winner;
    const sizzle = searing ? (cookDown > 1.1 ? 0.85 : 0.45 + 0.55 * (1 - Math.min(1, cookDown))) : 0;
    fx.oi = Math.max(fx.oi - dt * 2, s.oi);
    fx.pop = Math.min(1, fx.pop + dt * 5);
    fx.flash = Math.max(0, fx.flash - dt * 4);
    fx.punch = Math.max(0, fx.punch - dt * 3.2);
    fx.tilt = Math.max(0, fx.tilt - dt * 1.3);
    if (s.s === 4 && view3.have && !fx.winner && prevState >= 0 && prevState !== 4) crown();
    if (fx.winner && prevState === 4 && s.s !== 4 && s.s !== 5) { fx.winner = false; fx.winT = -1; if (avatar) avatar.setMood('effort'); }   // practice: next cube
    // lasting mood: trying hard while a face cooks, on edge when it is time to flip, dancing when all six are done
    if (avatar && s.s !== prevState && view3.have) {
      if (s.s === 4) avatar.setMood('victory');
      else if (s.s === 5) avatar.setMood('sad');
      // only cooking ⇄ flip-now switch it (SizzleView: "moving" blips while the cube slides in the oil keep the mood)
      else if (!fx.winner && (s.s === 0 || s.s === 1)) avatar.setMood(s.s === 1 ? 'nervous' : 'effort');
    }
    prevState = view3.have ? s.s : prevState;
    // spits and steam while a face sears
    if (searing && view3.have) {
      const burning = cookDown > 1.1;
      fx.spit += dt * 7 * sizzle;
      while (fx.spit >= 1) { fx.spit -= 1; spits(1, 0.8 + 0.4 * sizzle); }
      const cue = s.s === 1 || burning;
      fx.steam += dt * 4 * (cue ? 1.5 : 1);
      const c = [cubeWorld[0], PAN_Y + 0.03, cubeWorld[2]];
      while (fx.steam >= 1) {
        fx.steam -= 1;
        const a = rand(0, 6.283), dir = [Math.cos(a), 0, Math.sin(a)];
        emit(0, v3.add(c, v3.scale(dir, rand(geo[0] * 0.6, geo[0] * 0.75))), v3.add(v3.scale(dir, rand(0.25, 0.45)), [0, rand(0.3, 0.5), 0]),
          burning ? SMOKE : s.s === 1 ? STEAM_CUE : STEAM, rand(0.55, 0.85), 0.07, 0.24, 0, 0.8, 0, burning ? 0.3 : cue ? 0.2 : 0.13);
      }
    }
    if (fx.winner && fx.winT >= 0) {
      fx.winT += dt;
      if (fx.winT < 4 && Math.random() < dt * 6) emit(2, v3.add(cubeWorld, v3.scale(v3.norm([rand(-1, 1), rand(-1, 1), rand(-1, 1)]), 0.4)), [0, 0.6, 0], C.gold, 0.6, 0.22, 0.02);
    }
    if (avatar) avatar.update(dt);

    // ---- camera: looking down at the pan from the player's side (SizzleView.PlaceCamera), framed for a portrait screen
    const aspect = W / Math.max(1, H);
    const L = LAYOUT[layout] || LAYOUT.a;
    const pitch = L.pitch * DEG;
    const fovy = L.fovy * DEG;
    // keep the pan and the avatar beside it inside the width (the TV cell shows ±1.4 around the pan)
    let dist = Math.max(L.halfW / (Math.tan(fovy / 2) * Math.min(aspect, 1.6)), L.minDist);
    dist *= 1 - 0.03 * Math.sin(fx.punch * Math.PI);
    const look = [L.look[0], PAN_Y + L.look[1], L.look[2]];
    const dir = [0, Math.sin(pitch), Math.cos(pitch)];
    camPos = v3.add(look, v3.scale(dir, dist));
    let up = [0, 1, 0];
    if (fx.tilt > 0) { const r = 0.06 * Math.sin(fx.tilt * Math.PI * 3) * fx.tilt; up = qRot(qAxis(...v3.norm(v3.sub(look, camPos)), -r), up); }
    mLookAt(view, camPos, look, up);
    mPersp(proj, fovy, aspect, 0.3, 30);
    mMul(VP, proj, view);
    const t = (now / 1000) % 600;

    gl.viewport(0, 0, W, H);
    gl.clearColor(0.231, 0.184, 0.42, 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST);
    gl.depthMask(true);
    gl.disable(gl.BLEND);
    gl.disable(gl.CULL_FACE);

    // props
    gl.useProgram(P.toon.p);
    gl.uniformMatrix4fv(P.toon.u.uVP, false, VP);
    gl.uniformMatrix4fv(P.toon.u.uModel, false, ident);
    draw(meshes.stove);
    gl.useProgram(P.slot.p);
    gl.uniformMatrix4fv(P.slot.u.uVP, false, VP);
    gl.uniform3fv(P.slot.u.uColor, slot.c.slice(0, 3));
    gl.uniform3fv(P.slot.u.uColor2, slot.c2.slice(0, 3));
    gl.uniform1f(P.slot.u.uPattern, slot.tone);
    gl.uniform1f(P.slot.u.uPatternScale, 2.2);
    gl.uniformMatrix4fv(P.slot.u.uModel, false, mTRS(model, [0, 0.503, -0.1], [0, 0, 0, 1], 1));
    draw(meshes.cloth);
    mTRS(model, panPos, panQ, 1);
    gl.uniform1f(P.slot.u.uPatternScale, 14);
    gl.uniformMatrix4fv(P.slot.u.uModel, false, model);
    draw(meshes.grip);

    // pan + oil
    gl.useProgram(P.pan.p);
    const u = P.pan.u;
    gl.uniformMatrix4fv(u.uVP, false, VP);
    gl.uniformMatrix4fv(u.uModel, false, model);
    gl.uniform3fv(u.uCam, camPos);
    gl.uniform1f(u.uTime, t);
    gl.uniform1f(u.uDetail, detail);
    gl.uniform1f(u.uFloorR, geo[1]);
    gl.uniform1f(u.uOilR, oilR);
    gl.uniform4fv(u.uShadow, inPan ? [cubeLocal[0], cubeLocal[2], baseH, geo[0]] : [0, 0, 0, 0]);
    gl.uniform4fv(u.uCube, inPan ? [cubeLocal[0], cubeLocal[2], baseH, geo[0]] : [9, 9, 1, geo[0]]);
    gl.uniform1f(u.uSizzle, sizzle);
    gl.uniform1f(u.uAgit, fx.oi);
    gl.uniform2fv(u.uPool, [-az * 2, ax * 2]);   // downhill direction × amount (SizzleView: (−rot.z, rot.x)·2)
    draw(meshes.pan);

    // cube
    if (view3.have && s.s !== 5) {
      gl.useProgram(P.cube.p);
      const pop = Math.max(0.01, easeOutBack(fx.pop));
      mTRS(model, cubeWorld, s.q, pop);
      gl.uniformMatrix4fv(P.cube.u.uVP, false, VP);
      gl.uniformMatrix4fv(P.cube.u.uModel, false, model);
      gl.uniform3fv(P.cube.u.uCam, camPos);
      const min = fx.winner ? 100 : 0;
      const cv = (i) => Math.max(min, s.c[i] || 0) / 100;
      gl.uniform3f(P.cube.u.uCookA, cv(0), cv(1), cv(2));
      gl.uniform3f(P.cube.u.uCookB, cv(3), cv(4), cv(5));
      gl.uniform1f(P.cube.u.uFlash, fx.flash * 0.45);
      gl.uniform1f(P.cube.u.uDetail, detail);
      draw(meshes.cube);
    }

    // avatar: beside the stove, leaning back by the camera pitch so it stands upright on screen and faces the player
    if (avatar) {
      const pos = L.av, sc = L.avScale;
      const jit = avatar.mood === 'nervous' && !(avatar.reactLeft > 0) ? Math.sin(avatar.t * 21) * 0.005 : 0;   // MgChibi's small nervous shiver
      const rq = qMul(qAxis(1, 0, 0, -pitch), qAxis(0, 1, 0, L.avYaw));
      mTRS(model, v3.add(pos, qRot(rq, [jit * sc, 0, 0])), rq, sc);
      gl.useProgram(P.skin.p);
      const su = P.skin.u;
      gl.uniformMatrix4fv(su.uVP, false, VP);
      gl.uniformMatrix4fv(su.uModel, false, model);
      gl.uniformMatrix4fv(su.uBones, false, avatar.bones);
      gl.uniform3fv(su.uPosMin, avatar.meta.posMin);
      gl.uniform3fv(su.uPosScale, avatar.meta.posScale);
      gl.uniform2f(su.uViewport, W, H);
      gl.uniform4f(su.uTint, 0, 0, 0, 0);
      gl.activeTexture(gl.TEXTURE0);
      gl.bindTexture(gl.TEXTURE_2D, avatar.tex);
      gl.uniform1i(su.uTex, 0);
      gl.uniform2fv(su.uFace, avatar.faceCell());
      gl.uniform1f(su.uOutline, 0);
      draw(avatar.mesh);
      gl.enable(gl.CULL_FACE); gl.cullFace(gl.FRONT);
      gl.uniform1f(su.uOutline, 0.0065);
      gl.uniform1f(su.uOutlinePx, 1.4 * Math.min(2, W / Math.max(1, canvas.clientWidth || W)));
      gl.drawElements(gl.TRIANGLES, avatar.mesh.count, avatar.mesh.type, 0);
      gl.disable(gl.CULL_FACE);
      if (avatar.emote != null) {
        const hd = avatar.head();
        const et = avatar.emoteT;
        const popE = et < 0.16 ? lerp(0.2, 1.18, et / 0.16) : et < 0.26 ? lerp(1.18, 1, (et - 0.16) / 0.1) : 1;
        const fade = clamp((1.6 - et) / 0.25, 0, 1);
        const local = [hd[0] + 0.22, hd[1] + 0.24 + 0.30 + 0.02 * Math.sin(et * 6), hd[2] + 0.12];
        avatar.sticker = { pos: v3.add(pos, qRot(rq, v3.scale(local, sc))), size: 0.28 * sc * popE, fade, cell: avatar.emote };
      } else avatar.sticker = null;
    }

    // gauge on the hob (blended)
    gl.enable(gl.BLEND);
    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
    gl.depthMask(false);
    gl.useProgram(P.gauge.p);
    mTRS(model, [0, STOVE_TOP + 0.002, 0], [0, 0, 0, 1], 1);
    gl.uniformMatrix4fv(P.gauge.u.uVP, false, VP);
    gl.uniformMatrix4fv(P.gauge.u.uModel, false, model);
    const prog = (s.s === 0 || s.s === 1) ? clamp(cookDown, 0, 1) : 0;
    gl.uniform1f(P.gauge.u.uDone, fx.winner ? 6 : s.s === 1 ? Math.max(0, s.nd - 1) : s.nd);
    gl.uniform1f(P.gauge.u.uProgress, fx.winner ? 0 : s.s === 1 ? 1 : prog >= 1 ? 0 : prog);
    gl.uniform1f(P.gauge.u.uCue, !fx.winner && s.s === 1 ? 1 : 0);
    gl.uniform1f(P.gauge.u.uHeat, 1);
    gl.uniform1f(P.gauge.u.uTime, t);
    draw(meshes.gauge);

    // particles + emote sticker (premultiplied)
    gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
    const live = [];
    for (const p of parts) {
      p.life += dt;
      if (p.life >= p.max) continue;
      p.vel[1] -= p.gravity * dt;
      if (p.drag > 0) { const k2 = Math.max(0, 1 - p.drag * dt); p.vel = v3.scale(p.vel, k2); }
      p.pos = v3.add(p.pos, v3.scale(p.vel, dt));
      p.rot += p.rotVel * dt;
      live.push(p);
    }
    parts.length = 0; parts.push(...live);
    const sticker = avatar && avatar.sticker;
    const n = parts.length + (sticker ? 1 : 0);
    if (n > 0) {
      const data = new Float32Array(n * 10);
      parts.forEach((p, i) => {
        const tt = p.life / p.max;
        const size = lerp(p.size0, p.size1, 1 - (1 - tt) * (1 - tt));
        const a = p.alpha * Math.min(1, (1 - tt) * 3.5);
        data.set([p.pos[0], p.pos[1], p.pos[2], size, p.shape, p.rot, p.col[0], p.col[1], p.col[2], a], i * 10);
      });
      gl.useProgram(P.part.p);
      gl.uniformMatrix4fv(P.part.u.uVP, false, VP);
      gl.uniform1f(P.part.u.uPx, (H / 2) / Math.tan(fovy / 2));
      gl.bindBuffer(gl.ARRAY_BUFFER, partBuf);
      gl.bufferData(gl.ARRAY_BUFFER, data, gl.DYNAMIC_DRAW);
      for (const l of enabled) gl.disableVertexAttribArray(l);
      enabled = new Set([ATTR.aPos, ATTR.aNrm, ATTR.aCol]);
      gl.enableVertexAttribArray(ATTR.aPos); gl.vertexAttribPointer(ATTR.aPos, 3, gl.FLOAT, false, 40, 0);
      gl.enableVertexAttribArray(ATTR.aNrm); gl.vertexAttribPointer(ATTR.aNrm, 3, gl.FLOAT, false, 40, 12);
      gl.enableVertexAttribArray(ATTR.aCol); gl.vertexAttribPointer(ATTR.aCol, 4, gl.FLOAT, false, 40, 24);
      gl.uniform1f(P.part.u.uSprite, 0);
      if (parts.length) gl.drawArrays(gl.POINTS, 0, parts.length);
      if (sticker) {
        const cells = sh.index.emotes.length;
        data.set([sticker.pos[0], sticker.pos[1], sticker.pos[2], sticker.size, 0, 0, sticker.cell / cells, 1 / cells, 0, sticker.fade], parts.length * 10);
        gl.bufferSubData(gl.ARRAY_BUFFER, parts.length * 40, data.subarray(parts.length * 10, parts.length * 10 + 10));
        gl.disable(gl.DEPTH_TEST);
        gl.activeTexture(gl.TEXTURE0);
        gl.bindTexture(gl.TEXTURE_2D, emoteTex);
        gl.uniform1i(P.part.u.uTex, 0);
        gl.uniform1f(P.part.u.uSprite, 1);
        gl.drawArrays(gl.POINTS, parts.length, 1);
        gl.enable(gl.DEPTH_TEST);
      }
    }
    gl.depthMask(true);
    gl.disable(gl.BLEND);
  }
  function easeOutBack(x) { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(x - 1, 3) + c1 * Math.pow(x - 1, 2); }

  // first frame at once (so a screenshot or the fallback check sees a picture), then the loop
  resize();
  raf = requestAnimationFrame(loop);

  return {
    el: canvas,
    feed,
    resetStream,
    hasAvatar: !!avatar,
    /** Playback delay behind the newest sample: ~3 send intervals (direct ≈ 90 ms, relay ≈ 130 ms). */
    setLink(kind) { delayMs = kind === 'direct' ? 90 : 130; },
    setLayout(l) { layout = l; },
    probe: () => dbg,
    stats: () => ({ w: W, h: H, dprCap, detail, drawMs: +drawMs.toFixed(2), frames, buffered: buf.length, parts: parts.length, have: view3.have, s: view3.s, mood: avatar && avatar.mood, face: avatar && avatar.face, clip: avatar && avatar.cur && avatar.cur.name }),
    destroy() {
      destroyed = true;
      cancelAnimationFrame(raf);
      if (ro) ro.disconnect();
      const ext = gl.getExtension('WEBGL_lose_context');
      if (ext) ext.loseContext();
      canvas.remove();
    },
  };
}
