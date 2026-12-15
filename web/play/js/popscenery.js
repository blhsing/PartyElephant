// Party Elephant phone page: Jingle Pop's textured scenery on the High / Standard / Low graphics levels (pop3d.js keeps its light meshes on
// Basic and while this loads). Two halves:
//   * the props: astra's phone kit (assets-src/pop_phone/build_kit.py -> /models/pop/phone/pop_phone_<name>.glb, one shared atlas set) placed
//     exactly where the TV places its glbs (PopLandmarks.BuildDressing / BuildSolids / BuildLandmarks, PopArenaScene.Glb: the dressing the sim
//     places (model.decor), rock rows along the rock solids, gift-wall modules along the maze walls, the gift-mound bank, the Christmas tree,
//     tunnel portals and the elf workshop), merged per texture set into 40 m chunks (glb.js bakeStatic); far firs and pines are the TV's own
//     impostor LODs (wk_fir_*_lod) beyond NEAR_TREES;
//   * the ground: pop3d's static floors, ramps, skirts, railway and ice patches drawn with tiling CC0 maps in world-space UVs (GROUND below:
//     the material code rides in the vertex colour's alpha, so the toon program reads the same geometry unchanged).
// The placements are plain data (sceneryInstances, tested by web/test/pop-scenery-test.mjs); this file never decides how anything looks.
import { mIdent, mMul, mTRS, qAxis, compile } from './gl3d.js';
import { loadGlb, bakeStatic, glbStats } from './glb.js';

// ---------------------------------------------------------------- .NET System.Random (seeded: the legacy subtractive generator)
/** C#'s `new Random(seed)` (Net5CompatSeedImpl), so a TV layout drawn from it comes out the same here: next(max), nextDouble(). */
export class DotNetRandom {
  constructor(seed) {
    const MBIG = 2147483647, MSEED = 161803398, a = new Int32Array(56);
    const sub = seed === -2147483648 ? MBIG : Math.abs(seed);
    let mj = MSEED - sub; a[55] = mj; let mk = 1;
    for (let i = 1; i < 55; i++) { const ii = (21 * i) % 55; a[ii] = mk; mk = mj - mk; if (mk < 0) mk += MBIG; mj = a[ii]; }
    for (let k = 1; k < 5; k++) for (let i = 1; i < 56; i++) { let n = i + 30; if (n >= 55) n -= 55; a[i] -= a[1 + n]; if (a[i] < 0) a[i] += MBIG; }
    this.a = a; this.inext = 0; this.inextp = 21;
  }
  sample() {
    const MBIG = 2147483647, a = this.a;
    let i = this.inext + 1; if (i >= 56) i = 1;
    let j = this.inextp + 1; if (j >= 56) j = 1;
    let r = a[i] - a[j];
    if (r === MBIG) r--;
    if (r < 0) r += MBIG;
    a[i] = r; this.inext = i; this.inextp = j;
    return r * (1 / MBIG);
  }
  nextDouble() { return this.sample(); }
  next(max) { return Math.floor(this.sample() * max); }
}

// ---------------------------------------------------------------- a shattered ice plate's cracks (PopIceShapes.Cracks)
/** The crack origin on a plate (unit radius, plate space): PopIceShapes.CrackOrigin. */
export const CRACK_ORIGIN = [0.22, 0.12];
/**
 * PopIceShapes.Cracks ported: the crack network of a unit plate relative to CRACK_ORIGIN (x, z = plate x, y), clipped to the outline: dark
 * fissures with pale frosted lips (flat quads, the fissure 4 mm above its lip). `outline(seed, a)` = popOutline. Same Random(31) sequence.
 */
export function plateCracksGeo(geo, outline, seed = 7.3, rngSeed = 31) {
  const rnd = new DotNetRandom(rngSeed), TAU = Math.PI * 2;
  const DARK = [0.0069, 0.0212, 0.0395, 1], PALE = [0.686, 0.833, 0.939, 1];       // #142838, #D8ECF8 in linear
  const [ox, oy] = CRACK_ORIGIN;
  const inside = (p) => Math.hypot(p[0], p[1]) < 0.95 * outline(seed, Math.atan2(p[0], -p[1]));
  const quad = (pts, y, c) => {
    const b = geo.count;
    for (const p of pts) { geo.pos.push(p[0] - ox, y, p[1] - oy); geo.nrm.push(0, 1, 0); geo.col.push(...c); }
    geo.idx.push(b, b + 1, b + 2, b, b + 2, b + 3);
  };
  const seg = (a, b, w0, w1) => {
    let dx = b[0] - a[0], dy = b[1] - a[1]; const l = Math.hypot(dx, dy) || 1; dx /= l; dy /= l;
    const sx = -dy, sy = dx;
    const at = (p, k) => [p[0] + sx * k, p[1] + sy * k];
    quad([at(a, -w0 * 2), at(a, w0 * 2), at(b, w1 * 2), at(b, -w1 * 2)], 0, PALE);
    quad([at(a, -w0), at(a, w0), at(b, w1), at(b, -w1)], 0.004, DARK);
  };
  const walk = (p, h, len, w, wander, depth) => {
    const pts = [p];
    let done = 0;
    const step = 0.07;
    while (done < len) {
      const r1 = rnd.nextDouble(), kink = rnd.nextDouble() < 0.08 ? (rnd.nextDouble() - 0.5) * 1.1 : 0;
      h += (r1 - 0.5) * wander + kink;
      const q = [p[0] + Math.sin(h) * step, p[1] - Math.cos(h) * step];
      if (!inside(q)) break;
      const t0 = done / len, t1 = (done + step) / len;
      seg(p, q, w * (1 - 0.75 * t0), w * (1 - 0.75 * t1));
      p = q; done += step; pts.push(p);
      if (depth < 2 && rnd.nextDouble() < (depth === 0 ? 0.16 : 0.08)) {
        const side = rnd.nextDouble() < 0.5 ? -1 : 1;
        const hh = h + side * (0.45 + 0.5 * rnd.nextDouble()), ll = (0.12 + 0.3 * rnd.nextDouble()) * (depth === 0 ? 1 : 0.6);
        walk(p, hh, ll, w * 0.55 * (1 - 0.75 * t1), wander * 1.2, depth + 1);
      }
    }
    return pts;
  };
  const n = 6, prim = [], h0 = rnd.nextDouble() * TAU;
  for (let i = 0; i < n; i++) {
    const h = h0 + TAU * i / n + (rnd.nextDouble() - 0.5) * 0.8, len = 0.8 + 0.9 * rnd.nextDouble(), w = 0.02 + 0.008 * rnd.nextDouble();
    prim.push({ pts: walk(CRACK_ORIGIN.slice(), h, len, w, 0.3, 0), h });
  }
  for (let k = 0; k < 5; k++) {
    const { pts, h } = prim[rnd.next(n)];
    if (pts.length < 4) continue;
    const p0 = pts[2 + rnd.next(Math.min(pts.length - 2, 8))];
    const side = rnd.nextDouble() < 0.5 ? -1 : 1, hh = h + side * (1.3 + 0.4 * rnd.nextDouble()), len = 0.12 + 0.22 * rnd.nextDouble();
    walk(p0, hh, len, 0.011, 0.6, 2);
  }
  for (let k = 0; k < 2; k++) {
    const a = rnd.nextDouble() * TAU, sc = 0.85 * outline(seed, a), start = [Math.sin(a) * sc, -Math.cos(a) * sc];
    const h = a + Math.PI + (rnd.nextDouble() - 0.5), len = 0.5 + 0.4 * rnd.nextDouble();
    walk(start, h, len, 0.016, 0.7, 1);
  }
  return geo;
}

// ---------------------------------------------------------------- the TV's aliases (ModelRegistry.Aliases) and where each lands
/** Pop names -> the fit of the TV (height: uniform scale to it; fit: [x, y, z] box, footprint centred; neither: the model's own size). */
export const ALIAS_FIT = {
  firTree: { height: 8.4 }, pine: { height: 5.4 }, smallFir: { height: 2.6 }, christmasTree: { height: 24.5 }, snowman: { height: 3.4 },
  giftStack: { height: 2.5 }, present: { height: 2.4 }, candyCane: { height: 3.4 }, boulder: { fit: [2.1, 1.45, 2.0] }, cottage: {}, bakery: {},
  giftBoxA: {}, giftBoxB: {}, giftBoxC: {}, giftWall: {}, cardboardWall: {}, trainTunnel: {}, workshop: { height: 6.6 }, lantern: {},
  firTreeFar: { height: 8.4 }, pineFar: { height: 5.4 },
};
/** The placement of an alias's model inside the scene model (ModelRegistry.AliasXf): scale, footprint centre (fit only), ground line on the origin. */
export function aliasMatrix(alias, bounds) {
  const a = ALIAS_FIT[alias] || {};
  let s = [1, 1, 1];
  if (a.fit) s = [a.fit[0] / Math.max(0.01, bounds.size[0]), a.fit[1] / Math.max(0.01, bounds.size[1]), a.fit[2] / Math.max(0.01, bounds.size[2])];
  else if (a.height) { const k = a.height / Math.max(0.01, bounds.size[1]); s = [k, k, k]; }
  const off = [a.fit ? -bounds.center[0] : 0, -bounds.min[1], a.fit ? -bounds.center[2] : 0];
  const S = mTRS(new Float32Array(16), [0, 0, 0], [0, 0, 0, 1], s), T = mTRS(new Float32Array(16), off, [0, 0, 0, 1], 1);
  return mMul(new Float32Array(16), S, T);
}
/** T(p) * R_y(yaw) (Godot's Basis(Vector3.Up, yaw)) * S(scale). */
export const place = (p, yaw = 0, s = 1) => mTRS(new Float32Array(16), p, qAxis(0, 1, 0, yaw), s);

const BOULDER_FIT = [2.1, 1.45, 2.0], BOULDER_STRETCH = [1.6, 1.1, 1.4];        // PopDecor.BoulderFit / BoulderStretch
const TUNNEL_SCALE = 1.55, BANK_MARGIN = 2.6, TRAIN_ENVELOPE = 3.3;          // PopArenaScene.TunnelScale, PopScenery.BankMargin / TrainEnvelopeHalf
const hash2 = (x, z) => { const s = Math.sin(x * 127.1 + z * 311.7) * 43758.5453; return s - Math.floor(s); };

/** PopArenaModels.GiftMoundLayout: the presents banked against a mound block (local to its centre): bottom-centre position, size, yaw (degrees). */
export function giftMoundLayout() {
  const list = [], rnd = new DotNetRandom(5), PAPERS = 7, RIBS = 4;
  const half = 6, top = 4.5;
  for (let side = 0; side < 4; side++) {
    for (let layer = 0; layer < 3; layer++) {
      const run = half * 2 + 3;
      for (let t = -run / 2 + 1.2; t < run / 2; t += 2.4 + rnd.nextDouble() * 0.5) {
        const w = 2.2 + rnd.nextDouble() * 1.2, depth = 2.4 + rnd.nextDouble();
        const off = half + 0.2 + layer * 1.6 + depth * 0.45, topAt = top - 0.2 - layer * 1.5;
        const hh = Math.min(2.2 + layer * 0.4 + rnd.nextDouble(), topAt + 0.8);
        // Basis.FromEuler((0, side * 90 deg, 0)) * (t, 0, off)
        const a = side * Math.PI / 2, px = t * Math.cos(a) + off * Math.sin(a), pz = -t * Math.sin(a) + off * Math.cos(a);
        if (side === 0 && Math.abs(px) < 5.5) continue;                     // the ramp side (+Z)
        rnd.next(PAPERS);
        list.push({ pos: [px, topAt - hh, pz], size: [w, hh, depth], ribbon: rnd.next(RIBS), yawDeg: side * 90 + (rnd.nextDouble() - 0.5) * 14 });
      }
    }
  }
  return list;
}

/**
 * Every prop the TV draws from glbs, as { alias, M (the scene placement, before the alias fit), tint?, kind: 'tree' | 'prop', far?: alias of
 * the far model, box?: [x, y, z] (stretch the model's bounds to this box: the gift mound, walls) }. `ground(x, z)` -> the ground height (the TV
 * uses its terrain; the phone the sim's floors). The gift-mound boxes and walls carry their final scale (`stretch`): see resolveMatrix.
 */
export function sceneryInstances(model, ground = (x, z, y) => y ?? 0) {
  const out = [];
  const data = model.data || {};
  // ---- the dressing the sim places (PopLandmarks.BuildDressing, BuildRimHouses)
  for (const d of model.decor || []) {
    const y = (d.y ?? ground(d.x, d.z)) - 0.1, p = [d.x, y, d.z];
    switch (d.kind) {
      case 'fir':
        out.push({ alias: 'firTree', far: 'firTreeFar', kind: 'tree', M: place(p, d.yaw, d.s), tint: d.shade ? [d.shade, d.shade, d.shade] : null });
        if (d.lantern) { const l = Math.hypot(d.x, d.z) || 1; out.push({ alias: 'lantern', kind: 'prop', M: place([d.x - d.x / l * 1.5 * d.s, y + 3.6 * d.s, d.z - d.z / l * 1.5 * d.s]) }); }
        break;
      case 'pine': out.push({ alias: 'pine', far: 'pineFar', kind: 'tree', M: place([d.x, y - 0.1, d.z], d.yaw, d.s) }); break;
      case 'candyCane': out.push({ alias: 'candyCane', kind: 'prop', M: place([d.x, y - 0.05, d.z], d.yaw, d.s) }); break;
      case 'boulder': out.push({ alias: 'boulder', kind: 'prop', M: place(p, d.yaw, BOULDER_STRETCH.map((k) => k * d.s)) }); break;
      case 'giftStack': out.push({ alias: 'giftStack', kind: 'prop', M: place(p, d.yaw, d.s) }); break;
      case 'snowman': out.push({ alias: 'snowman', kind: 'prop', M: place(p, d.yaw, d.s) }); break;
      case 'cottage': out.push({ alias: 'cottage', kind: 'prop', M: place([d.x, (d.y ?? 0) - 0.12, d.z], d.yaw) }); break;
      case 'bakery': out.push({ alias: 'bakery', kind: 'prop', M: place([d.x, (d.y ?? 0) - 0.12, d.z], d.yaw, 0.5) }); break;
      default: break;
    }
  }
  // ---- the solids (PopLandmarks.BuildSolids): rock rows, gift-wall modules (the breakable cardboard and the gates move: pop3d draws them)
  (model.solids || []).forEach((s, i) => {
    if (s.spin !== 0 || s.id === 'tree' || s.breakable || s._gi >= 0) return;
    const h = s.y1 - s.y0;
    if (/^(browBoulder|ridge|rock)/i.test(s.id)) {
      const along = Math.max(s.hx, s.hz), across = Math.min(s.hx, s.hz), xl = s.hx >= s.hz;
      const n = Math.max(1, Math.floor(along / 3.2)), fm = Math.max(BOULDER_FIT[0], BOULDER_FIT[2]);
      for (let k = 0; k < n; k++) {
        const sx = Math.max(1.2, along / n * 1.15), sz = Math.min(Math.max(across * 1.8 + 0.7, 1.0), (across + 0.8) * 2 / fm);
        const turn = (hash2(k, 1.3) - 0.5) * 2 * 0.12, hl = sx * fm * 0.5, hd = sz * fm * 0.5;
        const reach = hl * Math.cos(turn) + hd * Math.abs(Math.sin(turn)), lim = Math.max(0, along + 0.3 - reach);
        const t = n === 1 ? 0 : Math.max(-lim, Math.min(lim, ((k + 0.5) / n * 2 - 1) * along));
        const lx = xl ? t : 0, lz = xl ? 0 : t, c = Math.cos(-s.heading), sn = Math.sin(-s.heading);
        // Basis(Up, -heading) * local
        const wx = s.x + lx * c + lz * sn, wz = s.z - lx * sn + lz * c;
        out.push({ alias: 'boulder', kind: 'prop', M: place([wx, s.y0 - 0.2, wz], -s.heading + turn, [xl ? sx : sz, Math.max(1.1, h * 0.9), xl ? sz : sx]) });
      }
      return;
    }
    if (s.shape !== 'rect') return;
    // a row of gift-wall modules stretched to the wall (cells of ~4 m), alternately flipped
    const xl = s.hx >= s.hz, len = 2 * Math.max(s.hx, s.hz), thick = 2 * Math.min(s.hx, s.hz);
    const cells = Math.max(1, Math.round(len / 4)), cl = len / cells;
    for (let k = 0; k < cells; k++) {
      const t = (k + 0.5) * cl - len / 2, lx = xl ? t : 0, lz = xl ? 0 : t, c = Math.cos(-s.heading), sn = Math.sin(-s.heading);
      const wx = s.x + lx * c + lz * sn, wz = s.z - lx * sn + lz * c;
      const yaw = -s.heading + (xl ? 0 : Math.PI / 2) + ((k + i) % 2 === 0 ? 0 : Math.PI);
      const v = 0.9 + 0.1 * hash2(k, i);
      out.push({ alias: 'giftWall', kind: 'prop', M: place([wx, s.y0 - 0.02, wz], yaw), box: [cl * 1.01, h, Math.max(1, thick * 1.4)], tint: [v, v, v] });
    }
  });
  // ---- the gift-mound bank (PopArenaScene.BuildGlbMound): presents stretched to the layout's boxes (height exact, footprint within -25 / +30 %)
  const train = (model.elements || []).find((e) => (e.data?.kind ?? e.kind) === 'train');
  const trainR = train ? (train.data?.values?.radius ?? 58) : 0;
  const lay = giftMoundLayout();
  for (const f of model.floors || []) {
    if (f.support !== 'stack') continue;
    const bx = f.hx + BANK_MARGIN, bz = f.hz + BANK_MARGIN, kinds = ['giftBoxA', 'giftBoxB', 'giftBoxC'];
    lay.forEach((g, i) => {
      const alias = g.size[1] > 2.6 ? 'present' : kinds[(i * 7 + 3) % 3];
      const pos = [f.x + g.pos[0], g.pos[1], f.z + g.pos[2]];
      if (trainR > 0) {
        const r = Math.hypot(pos[0], pos[2]), reach = Math.hypot(g.size[0], g.size[2]) / 2;
        const inBand = Math.abs(r - trainR) < TRAIN_ENVELOPE + reach;
        const onBank = Math.abs(pos[0] - f.x) - reach < bx && Math.abs(pos[2] - f.z) - reach < bz;
        if (inBand && !onBank) return;
      }
      out.push({ alias, kind: 'prop', M: place(pos, g.yawDeg * Math.PI / 180), box: g.size, keepRatio: true });
    });
  }
  // ---- the landmarks (PopLandmarks.BuildLandmarks)
  const R = model.radius ?? model.rimRadius ?? 34;
  for (const l of data.landmarks || []) {
    if ((l.minPlayers ?? 1) > (model.players ?? 99)) continue;
    const x = l.x ?? 0, z = l.z ?? 0;
    switch (l.kind) {
      case 'christmasTree': out.push({ alias: 'christmasTree', kind: 'landmark', M: place([0, 0.38, 0]), fade: true }); break;
      case 'trainTunnel': if (train) out.push({ alias: 'trainTunnel', kind: 'landmark', M: place([x, ground(x, z, 0) - 0.05, z], 0, TUNNEL_SCALE) }); break;
      case 'elfWorkshop': if (R >= 80) out.push({ alias: 'workshop', kind: 'landmark', M: place([x - 0.4, ground(x, z, 0) - 0.1, z + 1], Math.PI / 2) }); break;
      default: break;
    }
  }
  return out;
}

/**
 * The final world matrix of an instance for a loaded model's bounds: the placement times the alias fit; a `box` stretches the fitted model to
 * that size (walls: exactly; the mound's presents: the height exact, the footprint within -25 / +30 % of it so bows stay square).
 */
export function resolveMatrix(inst, bounds) {
  if (!inst.box) return mMul(new Float32Array(16), inst.M, aliasMatrix(inst.alias, bounds));
  const raw = [inst.box[0] / Math.max(0.01, bounds.size[0]), inst.box[1] / Math.max(0.01, bounds.size[1]), inst.box[2] / Math.max(0.01, bounds.size[2])];
  const s = inst.keepRatio ? [Math.min(Math.max(raw[0], raw[1] * 0.75), raw[1] * 1.3), raw[1], Math.min(Math.max(raw[2], raw[1] * 0.75), raw[1] * 1.3)] : raw;
  // footprint centred, bottom on the origin, then scaled
  const T = mTRS(new Float32Array(16), [-bounds.center[0], -bounds.min[1], -bounds.center[2]], [0, 0, 0, 1], 1);
  const S = mTRS(new Float32Array(16), [0, 0, 0], [0, 0, 0, 1], s);
  return mMul(new Float32Array(16), inst.M, mMul(new Float32Array(16), S, T));
}
void mIdent;

// ---------------------------------------------------------------- the textured ground (astra's ground set: build_ground.py -> /models/pop/phone/ground/)
/**
 * Ground material codes. pop3d.js writes the code and a 0..1 parameter into the vertex colour's alpha as 1 - (code + 0.9 param) * MAT_STEP (the
 * colours are float attributes, so both survive; always above the toon shader's 0.85 "own colour" threshold, so the light look and its rgb are
 * unchanged); code 0 keeps the flat vertex colour (paint, strips, special surfaces). The parameter: ice = frost (0 clear .. 1 frosted rim),
 * asphalt = extra snow cover (1: banked snow), rust = the rail crown (1: bright rubbed steel).
 */
export const MAT = { flat: 0, asphalt: 1, snow: 2, powder: 3, ice: 4, rock: 5, wood: 6, gravel: 7, rust: 8, cardboard: 9 };
export const MAT_NAMES = ['', 'asphalt', 'snow', 'powder', 'ice', 'rock', 'wood', 'gravel', 'rust', 'cardboard'];
export const MAT_STEP = 0.008;
/** A colour (rgb kept for the toon look) carrying a ground material code and parameter in its alpha. */
export const matCol = (c, code, param = 0) => [c[0], c[1], c[2], 1 - (code + 0.9 * Math.max(0, Math.min(1, param))) * MAT_STEP];
/** The code and parameter of an alpha (the shader's decode, for tests). */
export const matOf = (a) => { const x = (1 - a) / MAT_STEP, code = Math.floor(x + 1e-4); return { code, param: Math.min(1, Math.max(0, (x - code) / 0.9)) }; };
const GROUND_DIR = new URL('../models/pop/phone/ground/', import.meta.url).href;

const GVS = `#version 300 es
layout(location=0) in vec3 aPos; layout(location=1) in vec3 aNrm; layout(location=2) in vec4 aCol;
uniform mat4 uVP; uniform mat4 uModel;
out vec3 vW; out vec3 vN; out vec4 vC; flat out int vMat; out float vPrm;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vW = w.xyz; vN = mat3(uModel) * aNrm; vC = aCol;
  float x = (1.0 - aCol.a) / ${MAT_STEP.toFixed(3)};
  vMat = int(floor(x + 1e-4)); vPrm = clamp((x - float(vMat)) / 0.9, 0.0, 1.0);
  if (vMat > 9) vMat = 0;
  gl_Position = uVP * w;
}`;
const GFS = `#version 300 es
precision highp float; precision highp sampler2DArray;
uniform sampler2DArray tD; uniform sampler2DArray tP;
uniform float uTile[10]; uniform vec3 uTintM[10]; uniform vec2 uRough[10];
uniform vec3 uCam; uniform vec3 uSun; uniform vec3 uSunCol; uniform vec3 uSky; uniform vec3 uGround; uniform float uAmb;
uniform vec3 uFog; uniform vec2 uFogR; uniform vec2 uFade; uniform float uRim;
in vec3 vW; in vec3 vN; in vec4 vC; flat in int vMat; in float vPrm;
out vec4 frag;
float bayer() { vec2 q = mod(floor(gl_FragCoord.xy), 4.0); return (mod(q.x * 5.0 + q.y * 3.0 + floor(q.y * 0.5) * 7.0, 16.0) + 0.5) / 16.0; }
float hash(vec2 p) { p = fract(p * vec2(233.34, 851.73)); p += dot(p, p + 23.45); return fract(p.x * p.y); }
float vnoise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
  return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
struct S { vec3 a; vec3 n; float r; };
S layer(int m, vec2 uvm) {
  float k = 1.0 / uTile[m];
  vec3 a = texture(tD, vec3(uvm * k, float(m))).rgb * uTintM[m];
  vec3 p = texture(tP, vec3(uvm * k, float(m))).rgb;
  vec2 xy = p.rg * 2.0 - 1.0;
  return S(a, vec3(xy, sqrt(max(0.0, 1.0 - dot(xy, xy)))), p.b);
}
void main() {
  float dist = distance(vW, uCam);
  if (uFade.y > uFade.x && clamp((dist - uFade.x) / (uFade.y - uFade.x), 0.3, 1.0) < bayer()) discard;
  vec3 n0 = normalize(vN);
  if (!gl_FrontFacing) n0 = -n0;
  vec3 albedo; vec3 nt = vec3(0, 0, 1); float rough = 0.9, metal = 0.0, spec = 1.0;
  // world-space UVs: floors (x, -z), walls by their dominant axis; T / B are the world directions of +u / +v (written inline: a function
  // with out parameters here lost the WebGL context on an AMD D3D11 driver)
  vec3 an = abs(n0);
  float wall = step(an.y, max(an.x, an.z) * 0.9), alongX = step(an.z, an.x), sx = n0.x < 0.0 ? -1.0 : 1.0, sz = n0.z < 0.0 ? -1.0 : 1.0;
  vec2 uvWx = vec2(-vW.z * sx, vW.y), uvWz = vec2(vW.x * sz, vW.y);
  vec2 uv = mix(vec2(vW.x, -vW.z), mix(uvWz, uvWx, alongX), wall);
  vec3 T = mix(vec3(1, 0, 0), mix(vec3(sz, 0, 0), vec3(0, 0, -sx), alongX), wall);
  vec3 B = mix(vec3(0, 0, -1), vec3(0, 1, 0), wall);
  if (vMat == 0) { albedo = vC.rgb; }
  else {
    S s = layer(vMat, uv);
    albedo = s.a; nt = s.n; rough = s.r;
    float prm = vPrm;
    if (vMat == ${MAT.asphalt}) {
      // damp patches (a slow second sample of the asphalt's roughness), then the snow banked at the glass and on the edges
      float slow = texture(tP, vec3(uv * (0.23 / uTile[1]), 1.0)).b;
      float w = 1.0 - smoothstep(0.26, 0.57, clamp((slow - uRough[1].x) / max(0.01, uRough[1].y - uRough[1].x), 0.0, 1.0));
      albedo *= 1.0 - 0.19 * w; rough = mix(rough, 0.23, w);
      float d = uRim - length(vW.xz);
      float pw = texture(tD, vec3(uv / uTile[3], 3.0)).r;
      float dd = d + 0.42 * (pw - 0.5) + 0.25 * (vnoise(vW.xz * 0.35) - 0.5) * 2.0 - prm * 3.0;
      float packedW = 1.0 - smoothstep(0.45, 2.5, dd), powderW = 1.0 - smoothstep(0.05, 1.1, dd);
      if (packedW > 0.001) { S sn = layer(2, uv); albedo = mix(albedo, sn.a, packedW); nt = normalize(mix(nt, sn.n, packedW)); rough = mix(rough, sn.r, packedW); }
      if (powderW > 0.001) { S pw2 = layer(3, uv); albedo = mix(albedo, pw2.a, powderW); nt = normalize(mix(nt, pw2.n, powderW)); rough = mix(rough, pw2.r, powderW); }
    } else if (vMat == ${MAT.ice}) {
      // clear ice over deep blue, a frosted rim (prm: 0 centre .. 1 edge), glossy
      albedo = mix(vec3(0.024, 0.083, 0.128), albedo, 0.57);
      float pw = texture(tD, vec3(uv / uTile[3], 3.0)).r;
      float f = clamp(prm + 0.14 * (pw - 0.5), 0.0, 1.0);
      S fr = layer(3, uv);
      albedo = mix(albedo, fr.a, f * 0.88); rough = mix(rough, 0.76, f); nt = normalize(mix(nt, fr.n, f));
    } else if (vMat == ${MAT.rust}) {
      albedo = mix(albedo, vec3(0.49, 0.51, 0.54), prm); metal = 0.91 * prm; rough = mix(rough, 0.24, prm);
    }
  }
  vec3 n = n0;
#ifndef LITE
  if (vMat != 0) { vec3 bt = normalize(B - n0 * dot(n0, B)), tt = normalize(cross(bt, n0)) * sign(dot(cross(bt, n0), T)); n = normalize(tt * nt.x + bt * nt.y + n0 * nt.z); }
#endif
  vec3 v = normalize(uCam - vW), h = normalize(uSun + v);
  float nl = max(dot(n, uSun), 0.0), nh = max(dot(n, h), 0.0), nv = max(dot(n, v), 1e-3);
  vec3 hemi = mix(uGround, uSky, n.y * 0.5 + 0.5);
  vec3 diff = albedo * (1.0 - metal);
  vec3 c = diff * (hemi * uAmb + uSunCol * nl * (1.0 - uAmb + 0.15));
#ifndef LITE
  float a2 = max(rough * rough, 0.02); a2 *= a2;
  float dd2 = nh * nh * (a2 - 1.0) + 1.0;
  vec3 f0 = mix(vec3(0.04), albedo, metal);
  vec3 F = f0 + (1.0 - f0) * pow(1.0 - nv, 5.0);
  c += F * uSunCol * nl * a2 / (3.14159 * dd2 * dd2) * 0.25 * (1.0 - uAmb + 0.15);
  vec3 env = mix(uGround, uSky, smoothstep(-0.25, 0.45, reflect(-v, n).y));
  c += env * F * (1.0 - rough) * 0.6;
#endif
  float f = clamp((dist - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = c / (1.0 + max(c - 0.8, 0.0) * 0.6);
  c = mix(c, uFog, f * f);
  frag = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), 1.0);
}`;

/** Loads one image and returns an ImageBitmap at size x size. */
async function bitmapOf(url, size) {
  const r = await fetch(url, { cache: 'default' });
  if (!r.ok) throw new Error(`${r.status} ${url}`);
  const blob = await r.blob();
  groundStats.bytes += blob.size;
  return createImageBitmap(blob, { resizeWidth: size, resizeHeight: size, resizeQuality: 'high', premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
}
export const groundStats = { bytes: 0 };

/**
 * The ground pass: astra's tiling maps as two texture arrays (albedo sRGB, packed normal + roughness linear; layer = material code), one
 * program (LITE on the Low level: albedo and lambert only). Null on WebGL1. ready: false until every layer is on the GPU (pop3d draws its toon
 * ground meanwhile). Per frame: g.begin(frame) ... draw the chunk meshes with pop3d's bind/draw ... (the caller restores its own program).
 */
export function createGroundPass(gl, { size = 512, lite = false, rimRadius = 34, log = () => {} } = {}) {
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (!gl2) return null;
  let prog;
  try { prog = compile(gl, GVS, lite ? GFS.replace('#version 300 es\n', '#version 300 es\n#define LITE\n') : GFS); } catch (e) { log('ground program: ' + e.message); return null; }
  const U = prog.u;
  const st = { ready: false, failed: false, kb: 0, spec: null };
  let texD = null, texP = null;
  const n = MAT_NAMES.length;
  (async () => {
    const spec = await (await fetch(GROUND_DIR + 'ground.json')).json();
    st.spec = spec;
    const files = MAT_NAMES.map((m) => m && spec.materials[m] ? spec.materials[m].files[String(size)] || spec.materials[m].files[String(Object.keys(spec.materials[m].files)[0])] : null);
    const bmps = await Promise.all(files.map((f) => (f ? Promise.all([bitmapOf(GROUND_DIR + f.d, size), bitmapOf(GROUND_DIR + f.p, size)]) : null)));
    if (gl.isContextLost()) return;
    const mk = (srgb, k) => {
      const t = gl.createTexture();
      gl.bindTexture(gl.TEXTURE_2D_ARRAY, t);
      gl.texImage3D(gl.TEXTURE_2D_ARRAY, 0, srgb ? gl.SRGB8_ALPHA8 : gl.RGBA8, size, size, n, 0, gl.RGBA, gl.UNSIGNED_BYTE, null);
      gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false);
      bmps.forEach((b, i) => { if (b) gl.texSubImage3D(gl.TEXTURE_2D_ARRAY, 0, 0, 0, i, size, size, 1, gl.RGBA, gl.UNSIGNED_BYTE, b[k]); });
      gl.generateMipmap(gl.TEXTURE_2D_ARRAY);
      gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
      gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
      gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_S, gl.REPEAT); gl.texParameteri(gl.TEXTURE_2D_ARRAY, gl.TEXTURE_WRAP_T, gl.REPEAT);
      const an = gl.getExtension('EXT_texture_filter_anisotropic');
      if (an) gl.texParameterf(gl.TEXTURE_2D_ARRAY, an.TEXTURE_MAX_ANISOTROPY_EXT, Math.min(4, gl.getParameter(an.MAX_TEXTURE_MAX_ANISOTROPY_EXT)));
      gl.bindTexture(gl.TEXTURE_2D_ARRAY, null);
      return t;
    };
    texD = mk(true, 0); texP = mk(false, 1);
    for (const b of bmps) if (b) { b[0].close(); b[1].close(); }
    const tile = new Float32Array(n).fill(3), tint = new Float32Array(n * 3).fill(1), rough = new Float32Array(n * 2).fill(0.5);
    MAT_NAMES.forEach((m, i) => { const e = m && spec.materials[m]; if (!e) return; tile[i] = e.tile_m; tint.set(e.tint, i * 3); rough.set(e.roughness, i * 2); });
    gl.useProgram(prog.p);
    gl.uniform1fv(U.uTile, tile); gl.uniform3fv(U.uTintM, tint); gl.uniform2fv(U.uRough, rough);
    st.kb = Math.round(groundStats.bytes / 1024);
    st.ready = true;
    log(`ground: ${n - 1} materials at ${size} px, ${st.kb} KB`);
  })().catch((e) => { st.failed = true; log('ground failed: ' + (e && e.message)); });
  return {
    get ready() { return st.ready; },
    get failed() { return st.failed; },
    stats: st,
    /** f: { VP, cam, sun, sunCol, sky, ground, amb, fog, fogR }; binds the program, the arrays (units 6 and 7) and the identity model matrix. */
    begin(f, fade = [0, 0]) {
      gl.useProgram(prog.p);
      gl.uniformMatrix4fv(U.uVP, false, f.VP); gl.uniformMatrix4fv(U.uModel, false, IDENT);
      const v3u = (u, v) => gl.uniform3f(u, v[0], v[1], v[2]);
      v3u(U.uCam, f.cam); v3u(U.uSun, f.sun); v3u(U.uSunCol, f.sunCol); v3u(U.uSky, f.sky); v3u(U.uGround, f.ground); v3u(U.uFog, f.fog);
      gl.uniform1f(U.uAmb, f.amb); gl.uniform2fv(U.uFogR, f.fogR); gl.uniform2fv(U.uFade, fade); gl.uniform1f(U.uRim, rimRadius);
      gl.activeTexture(gl.TEXTURE6); gl.bindTexture(gl.TEXTURE_2D_ARRAY, texD); gl.uniform1i(U.tD, 6);
      gl.activeTexture(gl.TEXTURE7); gl.bindTexture(gl.TEXTURE_2D_ARRAY, texP); gl.uniform1i(U.tP, 7);
      gl.activeTexture(gl.TEXTURE0);
    },
    fade(fd) { gl.uniform2fv(U.uFade, fd); },
    /** The model matrix of the next draws (begin sets the identity). */
    model(M) { gl.uniformMatrix4fv(U.uModel, false, M); },
    destroy() { if (texD) gl.deleteTexture(texD); if (texP) gl.deleteTexture(texP); gl.deleteProgram(prog.p); },
  };
}
const IDENT = mIdent();

// ---------------------------------------------------------------- the props (astra's kit) and the train
const KIT_DIR = new URL('../models/pop/phone/', import.meta.url).href;
const RALLY_DIR = new URL('../models/rally/', import.meta.url).href;
/** The TV's own far models of the firs (6-triangle impostor crosses, PopLandmarks: the LODs beyond the near range). */
const FAR_FILES = { firTreeFar: 'wk_fir_large_lod.glb', pineFar: 'wk_fir_medium_lod.glb' };
/** Trees nearer than this (m, the chunk centre) are the kit's models, farther the impostors (astra's spec: 42 / 32 / 22 m plus a cell). */
export const NEAR_TREES = { high: 52, standard: 42, low: 32 };
/** PopTrain.TrainStem: loco, tender, then gifts / coach alternating. */
export const trainCarAlias = (c) => (c === 0 ? 'trainLoco' : c === 1 ? 'trainTender' : c % 2 === 0 ? 'trainGifts' : 'trainCoach');
const TRAIN_RAIL_TOP = 0.44;

/**
 * The textured props of an arena. level: 'high' | 'standard' | 'low' (models3d's level). Loads lazily: kit.json, then the glbs the arena
 * needs (one at a time), then bakes them; `ready` turns true when everything is on the GPU (pop3d draws its light props until then; a
 * failure leaves them for good). draw(r, o) inside the caller's glbRenderer frame; train(r, cars) draws the train cars.
 */
export function createPopScenery(gl, model, { level = 'standard', ground, log = () => {} } = {}) {
  const st = { ready: false, failed: false, loads: 0, kb: 0, ms: 0, tris: 0, draws: 0, instances: 0 };
  const small = level !== 'high';
  const texUri = small ? (u) => (/_512\.webp$/.test(u) || !/\.webp$/.test(u) ? u : u.replace(/\.webp$/, '_512.webp')) : undefined;
  const models = new Map();          // alias -> [{ id, model }]
  let near = null, far = null, props = null, off = false;
  const t0 = performance.now(), b0 = glbStats.bytes;
  (async () => {
    const kit = await (await fetch(KIT_DIR + 'kit.json')).json();
    const byAlias = new Map();
    for (const [id, p] of Object.entries(kit.props || {})) { if (!byAlias.has(p.alias)) byAlias.set(p.alias, []); byAlias.get(p.alias).push({ id, file: p.file }); }
    const insts = sceneryInstances(model, ground);
    const need = new Set(insts.map((i) => i.alias));
    for (const i of insts) if (i.far) need.add(i.far);
    if ((model.elements || []).some((e) => (e.data?.kind ?? e.kind) === 'train')) for (let c = 0; c < 4; c++) need.add(trainCarAlias(c));
    for (const alias of need) {
      if (off) return;
      const list = [];
      if (FAR_FILES[alias]) list.push({ id: alias, url: RALLY_DIR + FAR_FILES[alias], far: true });
      else for (const v of byAlias.get(alias) || []) list.push({ id: v.id, url: KIT_DIR + v.file });
      const loaded = [];
      for (const v of list) {
        try { loaded.push({ id: v.id, model: await loadGlb(gl, v.url, { cpu: true, texUri: v.far ? undefined : texUri, texSize: small ? 512 : 1024 }) }); st.loads++; }
        catch (e) { log(`scenery ${v.id}: ${e && e.message}`); }
      }
      if (loaded.length) models.set(alias, loaded);
    }
    if (off || gl.isContextLost()) return;
    const pick = (alias, x, z) => { const l = models.get(alias); return l ? l[Math.floor(hash2(x * 0.37, z * 0.53) * l.length) % l.length].model : null; };
    const nearL = [], farL = [], propL = [];
    for (const i of insts) {
      const x = i.M[12], z = i.M[14], m = pick(i.alias, x, z);
      if (!m) continue;
      const inst = { model: m, M: resolveMatrix(i, m.bounds), tint: i.tint || null };
      if (i.kind === 'tree') {
        nearL.push(inst);
        const fm = pick(i.far, x, z);
        if (fm) farL.push({ model: fm, M: mMul(new Float32Array(16), i.M, aliasMatrix(i.far, fm.bounds)), tint: i.tint || null });
      } else propL.push(inst);
    }
    near = bakeStatic(gl, nearL, { cell: 20 });
    far = bakeStatic(gl, farL, { cell: 20 });
    props = bakeStatic(gl, propL, { cell: 40 });
    // the source geometry stays only for the train (drawn per frame); the textures are shared with the bakes, so no model is destroyed
    for (const [alias, l] of models) if (!alias.startsWith('train')) for (const v of l) for (const b of v.model.batches) b.cpu = null;
    st.instances = nearL.length + propL.length;
    st.tris = near.stats.tris + props.stats.tris; st.draws = near.stats.draws + far.stats.draws + props.stats.draws;
    st.kb = Math.round((glbStats.bytes - b0) / 1024); st.ms = Math.round(performance.now() - t0);
    st.ready = true;
    log(`scenery (${level}): ${st.instances} props, ${st.loads} glbs, ${st.tris} tris in ${st.draws} batches, ${st.kb} KB, ${st.ms} ms`);
  })().catch((e) => { st.failed = true; log('scenery failed: ' + (e && e.message)); });

  const M1 = new Float32Array(16), ART = mTRS(new Float32Array(16), [0, 0, 0], qAxis(0, 1, 0, Math.PI), 1);
  return {
    get ready() { return st.ready; },
    get failed() { return st.failed; },
    stats: st,
    /** o: { planes, cam, maxDist (fog), fade }: the props, the near trees and the far impostors. Returns { draws, tris }. */
    draw(r, o) {
      if (!st.ready) return { draws: 0, tris: 0 };
      const nearD = NEAR_TREES[level] ?? 42, base = { planes: o.planes, cam: o.cam, maxDist: o.maxDist };
      const a = props.draw(r, { ...base, fade: o.fade });
      const b = near.draw(r, { ...base, range: [0, nearD], fade: o.fade });
      const c = far.draw(r, { ...base, range: [nearD, 1e9] });
      return { draws: a.draws + b.draws + c.draws, tris: a.tris + b.tris + c.tris };
    },
    /** A train car at (angle a on the ring of radius R, heading `dir`): false when its model is not loaded (pop3d draws its box). */
    trainCar(r, c, a, R, dir, o = {}) {
      const l = st.ready && models.get(trainCarAlias(c));
      if (!l) return false;
      const yaw = Math.atan2(-Math.cos(a), -Math.sin(a)) + (dir < 0 ? Math.PI : 0);
      mMul(M1, place([Math.sin(a) * R, TRAIN_RAIL_TOP, -Math.cos(a) * R], yaw), ART);
      r.draw(l[0].model, M1, o);
      return true;
    },
    destroy() { off = true; for (const b of [near, far, props]) if (b) b.destroy(); for (const l of models.values()) for (const v of l) v.model.destroy(); models.clear(); },
  };
}

// ---------------------------------------------------------------- the backdrop band (build_backdrop.py: a 360 degree panorama of the TV's mountains)
const BVS = `#version 300 es
layout(location=0) in vec3 aPos;
uniform mat4 uVP; uniform vec3 uCam; uniform float uR;
out vec3 vD;
void main() { vD = aPos; gl_Position = uVP * vec4(uCam + aPos * uR, 1.0); }`;
const BFS = `#version 300 es
precision highp float;
uniform sampler2D tB; uniform vec2 uEl; uniform vec3 uHaze; uniform float uHazeK;
in vec3 vD; out vec4 frag;
void main() {
  vec3 d = normalize(vD);
  float u = fract(atan(d.x, -d.z) / 6.28318530718), el = degrees(asin(clamp(d.y, -1.0, 1.0)));
  float v = (uEl.y - el) / (uEl.y - uEl.x);
  if (v < 0.0 || v > 1.0) discard;
  vec4 c = texture(tB, vec2(u, v));
  if (c.a < 0.01) discard;
  // the arena's haze in front of it (the TV's distant fog), a little stronger at the foot
  vec3 lin = pow(c.rgb, vec3(2.2));
  lin = mix(lin, uHaze, uHazeK * (0.6 + 0.4 * v));
  frag = vec4(pow(lin, vec3(1.0 / 2.2)), c.a);
}`;
/**
 * The panorama band as a cylinder round the camera (drawn after the sky dome, before the world; alpha blended, no depth). High: the 4096 px
 * band, else 2048. `sky`: the dome palette astra picked (backdrop.json) once loaded, for pop3d's sky.
 */
export function createBackdrop(gl, { level = 'standard', log = () => {} } = {}) {
  const gl2 = typeof WebGL2RenderingContext !== 'undefined' && gl instanceof WebGL2RenderingContext;
  if (!gl2) return null;
  let prog;
  try { prog = compile(gl, BVS, BFS); } catch (e) { log('backdrop program: ' + e.message); return null; }
  const st = { ready: false, sky: null, el: [-2, 14], kb: 0 };
  let tex = null;
  // a cylinder from -4 to +16 degrees (the shader cuts the band), 96 sides
  const pos = [], idx = [], n = 96, lo = Math.tan(-4 * Math.PI / 180), hi = Math.tan(16 * Math.PI / 180);
  for (let i = 0; i <= n; i++) { const a = (i / n) * Math.PI * 2; pos.push(Math.sin(a), lo, -Math.cos(a), Math.sin(a), hi, -Math.cos(a)); if (i < n) idx.push(i * 2, i * 2 + 1, i * 2 + 3, i * 2, i * 2 + 3, i * 2 + 2); }
  const vao = gl.createVertexArray(); gl.bindVertexArray(vao);
  const vb = gl.createBuffer(); gl.bindBuffer(gl.ARRAY_BUFFER, vb); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(pos), gl.STATIC_DRAW);
  gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 12, 0);
  const ib = gl.createBuffer(); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, ib); gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(idx), gl.STATIC_DRAW);
  gl.bindVertexArray(null);
  (async () => {
    const spec = await (await fetch(KIT_DIR + 'backdrop/backdrop.json')).json();
    const f = spec.files[level === 'high' ? 'High' : 'Standard'] || spec.files.High;
    const r = await fetch(KIT_DIR + 'backdrop/' + f.file);
    if (!r.ok) throw new Error(r.status + ' ' + f.file);
    const blob = await r.blob();
    const bmp = await createImageBitmap(blob, { premultiplyAlpha: 'none', colorSpaceConversion: 'none' });
    if (gl.isContextLost()) return;
    tex = gl.createTexture();
    gl.bindTexture(gl.TEXTURE_2D, tex);
    gl.pixelStorei(gl.UNPACK_FLIP_Y_WEBGL, false); gl.pixelStorei(gl.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
    gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, bmp);
    gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MAG_FILTER, gl.LINEAR);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.REPEAT); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    gl.bindTexture(gl.TEXTURE_2D, null);
    bmp.close();
    st.el = spec.elevationDeg || st.el; st.sky = spec.sky || null; st.kb = Math.round(blob.size / 1024); st.ready = true;
    log(`backdrop: ${f.file}, ${st.kb} KB`);
  })().catch((e) => log('backdrop failed: ' + (e && e.message)));
  return {
    get ready() { return st.ready; },
    stats: st,
    /** VP, cam, radius (inside the far plane), haze (linear rgb) and how much of it to lay over the band. Leaves blending off and depth on. */
    draw(VP, cam, radius, haze, hazeK = 0.25) {
      if (!st.ready) return;
      gl.useProgram(prog.p);
      gl.uniformMatrix4fv(prog.u.uVP, false, VP); gl.uniform3f(prog.u.uCam, cam[0], cam[1], cam[2]); gl.uniform1f(prog.u.uR, radius);
      gl.uniform2f(prog.u.uEl, st.el[0], st.el[1]); gl.uniform3f(prog.u.uHaze, haze[0], haze[1], haze[2]); gl.uniform1f(prog.u.uHazeK, hazeK);
      gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, tex); gl.uniform1i(prog.u.tB, 0);
      gl.disable(gl.DEPTH_TEST); gl.depthMask(false); gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
      gl.bindVertexArray(vao); gl.drawElements(gl.TRIANGLES, idx.length, gl.UNSIGNED_SHORT, 0); gl.bindVertexArray(null);
      gl.disable(gl.BLEND); gl.depthMask(true); gl.enable(gl.DEPTH_TEST);
      gl.bindTexture(gl.TEXTURE_2D, null);
    },
    destroy() { if (tex) gl.deleteTexture(tex); gl.deleteBuffer(vb); gl.deleteBuffer(ib); gl.deleteVertexArray(vao); },
  };
}
