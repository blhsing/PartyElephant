// Party Elephant phone page: Jingle Rally chase-camera renderer on the shared plain-WebGL module (gl3d.js, also used by
// sizzle3d.js). Draws the track from the model baked from the track JSON (rallytrack.js: the same samples the server's
// physics uses), the player's own kart and the nearest rivals as low-poly karts built in code (the Blender glb cars are
// not wired yet), item boxes, the race items in play and the item effects on the karts (rallyitems3d.js), a stable horizon (the camera rolls against the phone's wheel angle) and a few effects.
// Only the nearest rivals are drawn (no minimap on the phone; the TV broadcast has one). The static track is uploaded in 40 m chunks
// (gl3d.chunkGeo) and only the chunks inside the view frustum and nearer than the fog's end are drawn (beyond it everything is fog colour);
// element parts and item boxes are tested against the same frustum. `?nocull` (opts.noCull) draws everything, for comparisons;
// opts.cullMargin (m) moves the distance cut past the fog end.
//
//   const v = createRally3D({ model, night, sunset, onLost });   // throws when WebGL or a shader fails (caller falls back to 2D)
//   sunset: a sunset run, its light from state.dusk (0..1, the view's dk / 255; rallydusk.js)
//   host.append(v.el);  v.render(state, dtSec);  v.tags  // projected kart tags of the last frame
import { buildSleighGeo, buildDeerPairGeo, buildRudolphGeo, buildStrapGeo, buildGiftGeo, buildChuteGeo, drawSanta } from './santa3d.js';
import { DEG, hex, mIdent, mMul, mTRS, mPersp, mLookAt, qAxis, qMul, v3, Geo, ATTR, compile, geoMesh, slotColors, frustumPlanes, sphereVisible, chunkGeo } from './gl3d.js';
import { wrapAngle, SURF, BANK_HEIGHT } from './rallytrack.js';
/** The snow bank's profile (RallyTrackScene.SnowBank): metres before the ground's end, share of the height. */
const BANK_PROFILE = [[1.75, 0], [1.4, 0.5], [1.0, 0.86], [0.55, 1], [0.1, 0.88], [-0.4, -0.3]];
const SURF_IDX_OF = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);
import { WheelTracker, SnowSpray, SoftShadows } from './kartfx.js';
import { addTunnels, addElementsGeo, addLandmarks, elementDraws, ELEMENT_MESHES, critterCast } from './rallyworld.js';
import { createFullModels, buildDriverGeo, LOW_DPR } from './models3d.js';
import { itemBoxSpots, boxDown, boxScale, boxAngles, BOX_SPIN } from './rallyboxes.js';
import { renderDpr, onResolutionChange, isIOSDevice, sizeHolder } from './gpucaps.js';
import { createRallyItems3D } from './rallyitems3d.js';
import { FX } from './rallyitems.js';
import { createBoostFx, BSRC } from './boostfx.js';
import { duskLook, DuskEase, LampGlow } from './rallydusk.js';
import { createRallyScenery, skinCol, skinTunnels, SURF_NAMES, TRAIL_NAMES, VERGE_NAMES, FAR_DIST } from './rallyscenery.js';

const taken = new Map();       // item box / gift key -> time it was taken (s)
const smooth01 = (x) => { x = Math.max(0, Math.min(1, x)); return x * x * (3 - 2 * x); };

const VS = `
attribute vec3 aPos; attribute vec3 aNrm; attribute vec4 aCol;
uniform mat4 uVP; uniform mat4 uModel; uniform vec3 uCam;
varying vec3 vN; varying vec4 vC; varying float vD;
void main() {
  vec4 w = uModel * vec4(aPos, 1.0);
  vN = (uModel * vec4(aNrm, 0.0)).xyz; vC = aCol; vD = distance(w.xyz, uCam);
  gl_Position = uVP * w;
}`;
const FS = `
#ifdef GL_FRAGMENT_PRECISION_HIGH
precision highp float;
#else
precision mediump float;
#endif
uniform vec2 uFade;
uniform vec3 uLight; uniform vec3 uTint; uniform vec3 uTint2; uniform vec3 uFog; uniform vec2 uFogR; uniform float uAmb; uniform float uEmit; uniform float uAlpha; uniform vec3 uSunC;
varying vec3 vN; varying vec4 vC; varying float vD;
void main() {
  if (uFade.y > uFade.x) {                                           // close props dissolve (screen-door dither) so they never block the view
    float th = clamp((vD - uFade.x) / (uFade.y - uFade.x), 0.3, 1.0);   // semi-transparent, never gone
    vec2 q = mod(floor(gl_FragCoord.xy), 4.0);
    float b = (mod(q.x * 5.0 + q.y * 3.0 + floor(q.y * 0.5) * 7.0, 16.0) + 0.5) / 16.0;
    if (th < b) discard;
  }
  vec3 base = vC.a < 0.55 ? uTint : (vC.a < 0.85 ? uTint2 : vC.rgb);
  float l = max(dot(normalize(vN), uLight), 0.0);
  l = mix(l, floor(l * 3.0 + 0.5) / 3.0, 0.5);                       // soft toon bands
  vec3 c = base * (uAmb + (1.0 - uAmb) * l) * uSunC;                 // uSunC: the time of day's light colour (1 by day and night)
  c = mix(c, base, uEmit);
  float f = clamp((vD - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = mix(c, uFog, f * f);
  gl_FragColor = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), uAlpha);
}`;

const T1 = 0.4, T2 = 0.7;      // vertex alpha flags: slot colour, second slot colour
const PAL = {
  road: hex('6B6784'), snow: hex('EEF6FF'), deepSnow: hex('CFE3F4'), ice: hex('8FD8FF'), icing: hex('FF9FC4'), boost: hex('FFC93C'),
  line: hex('FFFFFF'), red: hex('F2364B'), white: hex('FFF6E5'), cliff: hex('3A3552'), ground: hex('DCEBFA'), groundN: hex('242B52'),
  pine: hex('1F9A5A'), trunk: hex('7A4B2B'), gold: hex('FFC93C'), skin: hex('F2C9A0'), dark: hex('2A2433'), steel: hex('B7C2D6'), ribbon: hex('FFC93C'),
};
// the soft verge beside the road (surface 6) by the section's vergeGround: snow (default), grass, frozen (lake shore), rock
const VERGE_COL = { snow: hex('F4F9FF'), grass: hex('9CCB7E'), frozen: hex('BFE6F5'), rock: hex('A59FB4') };
// road, snow, deepSnow, ice, icing, boost (a pad: asphalt under the chevrons), verge, mud, slush, oil, jelly, trail
const SURF_COL = [PAL.road, PAL.snow, PAL.deepSnow, PAL.ice, PAL.icing, PAL.road, PAL.snow, hex('7A5A3E'), hex('B9C7CF'), hex('2B2733'), hex('FF7BAC'), hex('7A6048')];
// the unpaved shortcuts (section.trail): ground, the second ground tone, ruts
const TRAIL_COL = {
  dirt: [hex('76604A'), hex('8E7458'), hex('4E3E31')], snowmobile: [hex('DCE6F1'), hex('C7D4E4'), hex('B5C5D9')],
  creek: [hex('8D877D'), hex('726C64'), hex('6F6A63')], gravel: [hex('A09A90'), hex('857F76'), hex('8C867D')],
};
const CREEK_ICE = hex('8CC7EA'), FRESH = hex('F3F7FD'), BOOST_GLOW = hex('3CF06E'), BOOST_CORE = hex('B8FFCC');      // boost pads: green chevrons and rim
// how far a surface zone's natural edge wanders (m), its noise scale along / across (m) and the wet ring where it melts onto asphalt (m)
const ZONE_LOOK = { 1: [2, 0.95, 3.2, 1], 2: [2, 0.95, 3.2, 1], 3: [1.7, 1.5, 1.3, 1.4], 4: [0.6, 0.9, 0.9, 0], 7: [1.3, 1.1, 1.2, 1.2], 8: [1.5, 1.3, 1.6, 1.6], 9: [0.9, 0.9, 0.9, 0], 10: [0.7, 0.8, 0.8, 0], 0: [1, 1.2, 1.2, 0], 11: [1.2, 1.2, 1.2, 0] };
const hash01 = (x, y, s) => { let h = (Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(s, 1442695041)) | 0; h = Math.imul(h ^ (h >>> 13), 1274126177); h ^= h >>> 16; return (h & 0xffffff) / 16777215; };
/** Smooth value noise, two octaves, about -1..1 (the look only; it need not match the TV). */
function fbm(x, y, s) {
  const vn = (x, y, s) => {
    const ix = Math.floor(x), iy = Math.floor(y); let fx = x - ix, fy = y - iy; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
    const a = hash01(ix, iy, s), b = hash01(ix + 1, iy, s), c = hash01(ix, iy + 1, s), d = hash01(ix + 1, iy + 1, s);
    return (a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy) * 2 - 1;
  };
  return 0.64 * vn(x, y, s) + 0.36 * vn(x * 2.17 + 17.3, y * 2.17 - 9.1, s + 101);
}
const mix3 = (a, b, t) => [a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t, 1];
const smoothR = (a, b, x) => { const t = Math.min(1, Math.max(0, (x - a) / (b - a))); return t * t * (3 - 2 * t); };
const col = (c, a = 1) => [c[0], c[1], c[2], a];
/** Chunk size (m) of the static track mesh: measured on both tracks (docs/RALLY.md "Phone side"), 40 m draws about a fifth of Santa's
 *  triangles in about 20 draws; 30 m saves a tenth more triangles for half again as many draws, 60 m draws a fifth more triangles. */
export const TRACK_CELL = 40;
const shade = (c, k) => [c[0] * k, c[1] * k, c[2] * k, 1];

// ---------------------------------------------------------------- static track mesh
/** The static world. With `props` (a Geo) the trees, presents and landmarks go there instead, so the renderer can fade them near the camera.
 *  With `skin` (the textured levels, rallyscenery.js) the ground takes the look's colours with a texture layer in each vertex colour's alpha, and
 *  the roadside trees and the obstacles' procedural shapes are left out (the prop pack stands there). */
export function buildTrackGeo(main, detail = 1, props = null, skin = false) {
  const g = new Geo(), pg = props || g;
  for (const piece of main.pieces) { addPiece(g, piece, piece === main, detail, pg, skin); const t0 = g.count; addTunnels(g, piece, detail); if (skin) skinTunnels(g, t0); }
  addElementsGeo(g, main, detail);
  addLandmarks(pg, main, detail);
  addObstacles(pg, main, detail, skin);
  return g;
}

/** The server's solid roadside props (rallytrack.js obstacles: the colliders the kart hits), drawn where they stand: a trunk the size of the
 *  collider under a fir's tiers, posts, a snowman of three balls, present piles. Cheaper shapes at low detail. */
function addObstacles(g, main, detail, skin = false) {
  const obs = main.obstacles;
  if (!obs) return;
  // textured levels: the prop pack draws these kinds (rallylook.js OBSTACLES); only the hub posts of the elements stay procedural
  if (skin) { for (const o of obs.items) if (o.kind === 10) { g.cyl(o.r - 0.15, o.r + 0.1, 1.5, [o.x, o.y + 0.75, o.z], col(PAL.dark), 10); g.cyl(o.r, o.r, 0.3, [o.x, o.y + 1.5, o.z], col(PAL.gold), 10); } return; }
  const seg = detail >= 2 ? 10 : detail === 1 ? 8 : 6;
  for (const o of obs.items) {
    const at = (y) => [o.x, o.y + y, o.z], h = o.height;
    switch (o.kind) {
      case 0: case 1: {                                   // fir / small fir: the trunk is the collider
        g.cyl(o.r * 0.85, o.r, Math.min(h * 0.3, 2.2), at(Math.min(h * 0.15, 1.1)), col(PAL.trunk), 6);
        g.cyl(0.05, h * 0.3, h * 0.45, at(h * 0.32), col(PAL.pine), seg);
        g.cyl(0.05, h * 0.22, h * 0.34, at(h * 0.58), col(PAL.pine), seg);
        g.cyl(0.04, h * 0.12, h * 0.2, at(h * 0.8), col(PAL.white), seg);
        break;
      }
      case 2:                                             // candy-cane tree: a striped cone round a trunk
        g.cyl(o.r * 0.85, o.r, h * 0.25, at(h * 0.125), col(PAL.trunk), 6);
        g.cyl(0.05, h * 0.3, h * 0.75, at(h * 0.55), col(PAL.red), seg);
        g.cyl(0.04, h * 0.12, h * 0.25, at(h * 0.85), col(PAL.white), seg);
        break;
      case 3: case 4: case 5:                             // lamp post, lantern, banner pole
        g.cyl(o.r * 0.5, o.r * 0.6, h, at(h / 2), col(PAL.dark), 6);
        if (o.kind === 5) g.box([1.4, h * 0.35, 0.06], at(h * 0.72), col(PAL.red), [0, -o.yaw / DEG, 0]);
        else g.sphere(o.kind === 3 ? 0.32 : 0.26, at(h * 0.95), col(PAL.gold), [1, 1, 1], 8);
        break;
      case 6:                                             // snowman: the bottom ball is the collider
        g.sphere(o.r, at(o.r * 0.9), col(PAL.snow), [1, 1, 1], seg);
        g.sphere(o.r * 0.7, at(o.r * 2.3), col(PAL.snow), [1, 1, 1], seg);
        g.sphere(o.r * 0.48, at(o.r * 3.25), col(PAL.snow), [1, 1, 1], seg);
        break;
      case 7: case 8: {                                   // a present pile / a present: a wrapped box of the collider's size
        const s = o.r * 1.35;
        g.box([s, h, s], at(h / 2), col(o.kind === 7 ? PAL.red : PAL.gold), [0, -o.yaw / DEG, 0]);
        g.box([0.25, h * 1.02, s * 1.02], at(h / 2), col(PAL.white), [0, -o.yaw / DEG, 0]);
        break;
      }
      case 11:                                            // a split-rail fence bay (five circles along it): a split post at each, the rails from the middle one
        g.cyl(0.07, 0.08, 1.2, at(0.6), col(PAL.trunk), 6);
        if (o.variant === 2) for (const y of [0.45, 0.88]) g.box([4.4, 0.11, 0.11], at(y), col(PAL.trunk), [0, o.yaw / DEG, 0]);
        break;
      case 12:                                            // a trail marker pole with its orange diamond
        g.cyl(0.05, 0.06, h, at(h / 2), col(PAL.trunk), 6);
        g.box([0.32, 0.32, 0.03], at(h * 0.76), col(PAL.gold), [0, o.yaw / DEG, 45]);
        break;
      case 10:                                            // the hub post of a blade or a swinging arm (the collider)
        g.cyl(o.r - 0.15, o.r + 0.1, 1.5, at(0.75), col(PAL.dark), seg);
        g.cyl(o.r, o.r, 0.3, at(1.5), col(PAL.gold), seg);
        break;
      default: break;                                     // a landmark's trunk: the landmark draws it
    }
  }
}

/** One road piece (the main loop, closed, or a shortcut, open): road cells, edges, verge, cliffs; the main loop adds the start line and trees. */
function addPiece(g, model, isMain, detail, pg = g, skin = false) {
  // the textured levels' colour of a look name ([r, g, b, 2 + layer]), else the flat colour
  const K = (name, flat) => (skin && skinCol(name)) || col(flat);
  const lay = (c, k) => [c[0], c[1], c[2], k[3]];
  const M = model.count, D = model.data;
  const traps = model.elements.filter((e) => e.kind === 'trapdoor');
  const inGap = (u) => D.gaps.some((q) => u > q.u0 && u < q.u1);
  const pos = (k, d) => { const x = model.X[k] - model.Tz[k] * d, z = model.Z[k] + model.Tx[k] * d; return [x, model.Y[k] + model.Bank[k] * d + rampAt(model, k), z]; };
  const quad = (a, b, c, d, n, color) => {
    const base = g.count;
    for (const p of [a, b, c, d]) { g.pos.push(p[0], p[1], p[2]); g.nrm.push(n[0], n[1], n[2]); g.col.push(color[0], color[1], color[2], color[3] ?? 1); }
    g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
  };
  // the ground out to the verge limit follows the road's bank only as far as the physics does (RallyTrackModel.GroundHeight clamps at half + 8 m)
  const posG = (k, d) => { const h = model.Half[k], dc = Math.min(Math.max(d, -h - 8), h + 8); return [model.X[k] - model.Tz[k] * d, model.Y[k] + model.Bank[k] * dc + rampAt(model, k), model.Z[k] + model.Tx[k] * d]; };
  const quadC = (a, b, c, d, n, ca, cb, cc, cd) => {
    const base = g.count;
    for (const [p, cl] of [[a, ca], [b, cb], [c, cc], [d, cd]]) { g.pos.push(p[0], p[1], p[2]); g.nrm.push(n[0], n[1], n[2]); g.col.push(cl[0], cl[1], cl[2], skin ? cl[3] ?? 1 : 1); }
    g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
  };
  const UP = [0, 1, 0];
  const CELLS = 8;
  // Paint on the road (centre dashes, kerbs, trail ruts) lies exactly on the road cells' own triangles: a cell between samples k and k2 is a
  // bilinear patch drawn as two triangles folded along its diagonal, and on a banking or climbing road the fold of a separate paint quad
  // (along its own diagonal) differs by centimetres, so the road covered half of every dash (a zig-zag) and of the ruts. The paint polygon,
  // given in the road's (t along k..k2, l = lateral / half) space, is clipped against each cell triangle and mapped through its corners.
  const clipHalf = (poly, a, b, sgn) => {
    const side = (p) => sgn * ((b[0] - a[0]) * (p[1] - a[1]) - (b[1] - a[1]) * (p[0] - a[0]));
    const out = [];
    for (let i = 0; i < poly.length; i++) {
      const p = poly[i], q = poly[(i + 1) % poly.length], sp = side(p), sq = side(q);
      if (sp >= 0) out.push(p);
      if ((sp >= 0) !== (sq >= 0)) { const t = sp / (sp - sq); out.push([p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t]); }
    }
    return out;
  };
  const paint = (k, k2, poly, color, lift) => {
    const h0 = model.Half[k], h1 = model.Half[k2];
    let lo = Infinity, hi = -Infinity; for (const p of poly) { lo = Math.min(lo, p[1]); hi = Math.max(hi, p[1]); }
    for (let c = Math.max(0, Math.floor((lo + 1) * CELLS / 2)); c < CELLS && -1 + (2 * c) / CELLS < hi; c++) {
      const l0 = -1 + (2 * c) / CELLS, l1 = -1 + (2 * (c + 1)) / CELLS;
      const W = [pos(k, l0 * h0), pos(k, l1 * h0), pos(k2, l1 * h1), pos(k2, l0 * h1)], P = [[0, l0], [0, l1], [1, l1], [1, l0]];
      for (const tri of [[0, 1, 2], [0, 2, 3]]) {                       // the cell's triangles, as quadC emits them
        const [i0, i1, i2] = tri, q0 = P[i0], q1 = P[i1], q2 = P[i2];
        const sgn = Math.sign((q1[0] - q0[0]) * (q2[1] - q0[1]) - (q1[1] - q0[1]) * (q2[0] - q0[0]));
        let pp = poly;
        for (const [a, b] of [[q0, q1], [q1, q2], [q2, q0]]) { if (pp.length < 3) break; pp = clipHalf(pp, a, b, sgn); }
        if (pp.length < 3) continue;
        const det = (q1[0] - q0[0]) * (q2[1] - q0[1]) - (q2[0] - q0[0]) * (q1[1] - q0[1]);
        const base = g.count;
        for (const p of pp) {
          const u = ((p[0] - q0[0]) * (q2[1] - q0[1]) - (q2[0] - q0[0]) * (p[1] - q0[1])) / det, v = ((q1[0] - q0[0]) * (p[1] - q0[1]) - (p[0] - q0[0]) * (q1[1] - q0[1])) / det;
          const A = W[i0], B = W[i1], C2 = W[i2];
          g.pos.push(A[0] + (B[0] - A[0]) * u + (C2[0] - A[0]) * v, A[1] + (B[1] - A[1]) * u + (C2[1] - A[1]) * v + lift, A[2] + (B[2] - A[2]) * u + (C2[2] - A[2]) * v);
          g.nrm.push(0, 1, 0); g.col.push(color[0], color[1], color[2], color[3] ?? 1);
        }
        for (let i = 1; i + 1 < pp.length; i++) g.idx.push(base, base + i, base + i + 1);
      }
    }
  };
  /** A paint strip from lateral d0a..d0b (m) at sample k to d1a..d1b at k2, on the road. */
  const strip = (k, k2, d0a, d0b, d1a, d1b, color, lift) => {
    const h0 = model.Half[k], h1 = model.Half[k2];
    paint(k, k2, [[0, Math.min(d0a, d0b) / h0], [1, Math.min(d1a, d1b) / h1], [1, Math.max(d1a, d1b) / h1], [0, Math.max(d0a, d0b) / h0]], color, lift);
  };
  const lastK = model.isOpen ? M - 1 : M, ds = model.length / M;
  const seed0 = (model.pieceIndex || 0) * 97 + 11;
  // surface zones with a natural edge: per vertex, a noisy distance to the zone's true outline (negative inside) picks the colour, so the
  // outline wanders and melts across the cells instead of a straight cut; a wet, darker ring where ice, snow or slush meets asphalt
  const zones = (D.surfaceZones || []).map((z, i) => ({ z, i, surf: typeof z.surface === 'number' ? z.surface : (SURF[z.surface] ?? 0), sA: model.sAtU(z.u0), sB: model.sAtU(z.u1) }));
  const zoneField = (zz, s, d, half) => {
    const L = ZONE_LOOK[zz.surf] || [1, 1, 1, 0];
    const q = d / half, dsOut = Math.max(zz.sA - s, s - zz.sB);
    let dl = -Infinity;
    if (zz.z.latMin > -0.999) dl = (zz.z.latMin - q) * half;
    if (zz.z.latMax < 0.999) dl = Math.max(dl, (q - zz.z.latMax) * half);
    const sd = dsOut > 0 && dl > 0 ? Math.hypot(dsOut, dl) : Math.max(dsOut, dl);
    return sd + L[0] * fbm(s / L[1], d / L[2], seed0 + zz.i * 13);
  };
  const trailCol = (style, s, d, half) => {
    let tc = TRAIL_COL[style] || TRAIL_COL.dirt;
    if (skin) { const k = K(TRAIL_NAMES[style] || 'trailDirt', tc[0]); tc = [shade(k, 0.92), shade(k, 1.07), shade(k, 0.7)]; }
    let c = mix3(tc[0], tc[1], 0.5 + 0.5 * fbm(s * 0.13, d * 0.35, seed0 + 31));
    const dust = smoothR(0.3, 0.75, fbm(s * 0.55 + 3, d * 0.8, seed0 + 37));
    c = mix3(c, FRESH, dust * (style === 'snowmobile' ? 0.5 : 0.6));
    if (style === 'creek') {
      const ice = Math.abs(d - 0.14 * half * Math.sin(s * 0.05 + 0.7)) - (0.6 * half + 0.9 * fbm(s * 0.16, 0.5, seed0 + 61));
      if (ice < 0) c = mix3(CREEK_ICE, c, smoothR(-0.9, 0, ice) * 0.6);
    }
    // ragged snowy edges
    const fr = (half - Math.abs(d)) - (0.8 + 0.65 * fbm(s / 1.5, d / 1.1, seed0 + 17));
    if (fr < 0.4) c = mix3(c, FRESH, smoothR(0.4, -0.3, fr));
    return c;
  };
  const look = (k, lat) => {
    const s = model.S[k], half = model.Half[k], d = lat * half, sec = D.sections[model.section[k]];
    const sSurf = SURF_IDX_OF(sec.surface);
    const sc = (i) => (skin ? K(SURF_NAMES[i] || 'road', SURF_COL[i]) : SURF_COL[i]);
    const baseK = sec.trail ? K(TRAIL_NAMES[sec.trail] || 'trailDirt', PAL.road) : sc(sSurf);
    let base = sec.trail ? trailCol(sec.trail, s, d, half) : shade(sc(sSurf), 1 + 0.03 * (k % 2));
    let c = base, layer = baseK;
    for (const zz of zones) {
      if (zz.surf === SURF.boost || s < zz.sA - 5 || s > zz.sB + 5) continue;
      const f = zoneField(zz, s, d, half), L = ZONE_LOOK[zz.surf] || [1, 1, 1, 0];
      if (f < 0) { c = mix3(sc(zz.surf), hex('FFFFFF'), (zz.surf === SURF.ice ? 0.35 : 0.12) * smoothR(-1.2, 0, f)); layer = sc(zz.surf); }
      else if (L[3] > 0 && f < L[3] && (sSurf === SURF.road || sec.trail)) c = mix3(shade(base, zz.surf === SURF.mud ? 0.8 : 0.6), c, smoothR(0, L[3], f));
    }
    return skin ? lay(c, layer) : c;
  };
  const bankDrawn = (k, sgn) => (model.landFlags(k, sgn) & 5) === 1;      // a snow bank, not another deck's side
  for (let k = 0; k < lastK; k++) {
    const k2 = (k + 1) % M;
    const sMid = model.S[k] + ds / 2, inTrap = (lat) => traps.some((e) => sMid >= e.s0 && sMid <= e.s1 && lat >= e.latMin - 0.01 && lat <= e.latMax + 0.01);
    if (inGap(model.U[k]) || inGap(model.U[k2] === 0 ? D.points.length : model.U[k2])) continue;
    const sec = D.sections[model.section[k]];
    const h0 = model.Half[k], h1 = model.Half[k2];
    const trail = !!sec.trail;
    for (let c = 0; c < CELLS; c++) {
      const l0 = -1 + (2 * c) / CELLS, l1 = -1 + (2 * (c + 1)) / CELLS;
      if (inTrap((l0 + l1) / 2)) continue;                            // a trapdoor: the plate is drawn with the moving parts
      quadC(pos(k, l0 * h0), pos(k, l1 * h0), pos(k2, l1 * h1), pos(k2, l0 * h1), UP, look(k, l0), look(k, l1), look(k2, l1), look(k2, l0));
    }
    if (trail) {
      // an unpaved trail: no paint, no kerbs; two darker ruts (sled tracks on packed snow), none on the creek ice
      if (sec.trail !== 'creek') {
        const rc = (TRAIL_COL[sec.trail] || TRAIL_COL.dirt)[2], lat = sec.trail === 'snowmobile' ? 0.24 : 0.33, w = 0.3;
        for (const sgn of [-1, 1]) {
          const c0 = sgn * lat * h0 + 0.35 * Math.sin(model.S[k] * 0.045 + sgn * 1.7), c1 = sgn * lat * h1 + 0.35 * Math.sin(model.S[k2] * 0.045 + sgn * 1.7);
          strip(k, k2, c0 - w, c0 + w, c1 - w, c1 + w, skin ? lay(rc, K(TRAIL_NAMES[sec.trail] || 'trailDirt', rc)) : col(rc), 0.012);
        }
      }
    } else if (k % 4 < 2 && !inTrap(0)) strip(k, k2, -0.22, 0.22, -0.22, 0.22, K('centreLine', PAL.line), 0.01);   // centre dashes
    const rum = k % 4 < 2 ? PAL.red : PAL.white, rumK = K(k % 4 < 2 ? 'kerbRed' : 'kerbWhite', rum);
    for (const sgn of [-1, 1]) {
      const e0 = sgn * h0, e1 = sgn * h1, w = 0.9 * sgn;
      const edge = sgn < 0 ? sec.leftEdge : sec.rightEdge;
      if (edge !== 'open' && !trail) strip(k, k2, e0, e0 - w, e1, e1 - w, rumK, 0.012);   // rumble strips
      if (edge === 'verge') {
        // no wall: soft ground out to the end of the land (past it the kart is out of bounds and put back), then a drop
        const vc = skin ? K(VERGE_NAMES[sec.vergeGround] || 'vergeSnow', VERGE_COL.snow) : VERGE_COL[sec.vergeGround] || VERGE_COL.snow;
        // drawn only as far as RallyVergeDraw allows (never over another road it would lie above: a shortcut's verge at its fork or rejoin)
        // out to the land's end (RallyLand: the verge and the land beyond it are the drivable ground)
        const lim0 = Math.min(model.vergeLimit(model.section[k], h0) + model.landAt(k, sgn), model.drawnVerge(k, sgn)), lim1 = Math.min(model.vergeLimit(model.section[k2], h1) + model.landAt(k2, sgn), model.drawnVerge(k2, sgn));
        const rim0 = Math.max(h0, lim0 - 1.6), rim1 = Math.max(h1, lim1 - 1.6);
        const q4 = (da0, da1, db0, db1, color) => {
          const A = posG(k, sgn * da0), B = posG(k, sgn * db0), C = posG(k2, sgn * db1), E = posG(k2, sgn * da1);
          quad(sgn < 0 ? B : A, sgn < 0 ? A : B, sgn < 0 ? E : C, sgn < 0 ? C : E, UP, color);
        };
        const shade2 = 1 + 0.03 * (k % 2);
        if (bankDrawn(k, sgn)) {
          // the snow bank at the end of the land (RallyLand; the TV's SnowBank): the kart is stopped at its face
          const lump = (s) => 1 + 0.13 * Math.sin(s * 0.55) + 0.09 * Math.sin(s * 1.31 + 1), bc = skin ? K('vergeSnow', VERGE_COL.snow) : VERGE_COL.snow;
          const b0 = bankDrawn(k - 1, sgn) ? BANK_HEIGHT * lump(model.S[k]) : 0.05, b1 = bankDrawn(k + 1, sgn) ? BANK_HEIGHT * lump(model.S[k2]) : 0.05;
          // where the ground really ends, also where the strip stops short for another road's own strip
          const g0 = model.vergeLimit(model.section[k], h0) + model.landAt(k, sgn), g1 = model.vergeLimit(model.section[k2], h1) + model.landAt(k2, sgn);
          for (let q = 0; q + 1 < BANK_PROFILE.length; q++) {
            const [d0, a0] = BANK_PROFILE[q], [d1, a1] = BANK_PROFILE[q + 1], sh = [0.86, 0.93, 1, 1, 0.92][q];
            const up = (p, y) => [p[0], p[1] + y, p[2]];
            const A = up(posG(k, sgn * (g0 - d0)), a0 * b0), B = up(posG(k, sgn * (g0 - d1)), a1 * b0), C = up(posG(k2, sgn * (g1 - d1)), a1 * b1), E = up(posG(k2, sgn * (g1 - d0)), a0 * b1);
            const slope = (a1 - a0) * BANK_HEIGHT / (d0 - d1), nl = Math.hypot(1, slope), nx = -slope * sgn * -model.Tz[k] / nl, nz = -slope * sgn * model.Tx[k] / nl;
            quad(sgn < 0 ? B : A, sgn < 0 ? A : B, sgn < 0 ? E : C, sgn < 0 ? C : E, [nx, 1 / nl, nz], skin ? lay(shade(bc, sh), bc) : shade(bc, sh));
          }
        }
        q4(h0, h1, rim0, rim1, skin ? lay(shade(vc, shade2), vc) : shade(vc, shade2));
        q4(rim0, rim1, lim0, lim1, skin ? lay(shade(vc, 0.9), vc) : shade(vc, 0.9));          // the last metres darken: the end of the ground
        const a = posG(k, sgn * lim0), b = posG(k2, sgn * lim1), dn = skin ? 3.2 : 2.2;     // textured: the cornice reaches down into the terrain's snow
        const [p, q, r, s2] = sgn < 0 ? [b, a, [a[0], a[1] - dn, a[2]], [b[0], b[1] - dn, b[2]]] : [a, b, [b[0], b[1] - dn, b[2]], [a[0], a[1] - dn, a[2]]];
        quad(p, q, r, s2, [sgn * -model.Tz[k], 0, sgn * model.Tx[k]], skin ? lay(shade(vc, 0.82), vc) : col(PAL.cliff));
        continue;
      }
      // wall (candy stripes) / shoulder + wall / open cliff
      let wallD0 = e0, wallD1 = e1;
      if (edge === 'shoulder') {
        const sw = sec.shoulderWidth;
        const a = pos(k, e0), b = pos(k, e0 + sgn * sw), c = pos(k2, e1 + sgn * sw), d = pos(k2, e1);
        quad(sgn < 0 ? b : a, sgn < 0 ? a : b, sgn < 0 ? d : c, sgn < 0 ? c : d, UP, K('shoulder', PAL.deepSnow));
        wallD0 = e0 + sgn * sw; wallD1 = e1 + sgn * sw;
      }
      if (edge === 'open') {
        const a = pos(k, e0), b = pos(k2, e1), dn = 1.6;
        const [p, q, r, s2] = sgn < 0 ? [b, a, [a[0], a[1] - dn, a[2]], [b[0], b[1] - dn, b[2]]] : [a, b, [b[0], b[1] - dn, b[2]], [a[0], a[1] - dn, a[2]]];
        quad(p, q, r, s2, [sgn * -model.Tz[k], 0, sgn * model.Tx[k]], K('cliff', PAL.cliff));
      } else {
        const a = pos(k, wallD0), b = pos(k2, wallD1), H = 1.3;
        const up = (p) => [p[0], p[1] + H, p[2]];
        const nx = -sgn * -model.Tz[k], nz = -sgn * model.Tx[k];
        const stripe = Math.floor(k / 2) % 2 ? PAL.red : PAL.white, stripeK = K(Math.floor(k / 2) % 2 ? 'wallStripeRed' : 'wallStripeWhite', stripe);
        const flip = sgn < 0;
        quad(flip ? b : a, flip ? a : b, flip ? up(a) : up(b), flip ? up(b) : up(a), [nx, 0, nz], stripeK);
        quad(up(a), up(b), [b[0] + nx * -0.5, b[1] + H, b[2] + nz * -0.5], [a[0] + nx * -0.5, a[1] + H, a[2] + nz * -0.5], UP, K('wallTop', PAL.white));
      }
    }
  }
  // boost pads: asphalt with bright chevrons pointing the way and a lit rim (no flat yellow paint)
  for (const zz of zones) {
    if (zz.surf !== SURF.boost) continue;
    const lift = (p) => [p.x, p.y + 0.03, p.z];
    const at = (s, d) => lift(model.positionAt(s, d));
    const sA = zz.sA, sB = zz.sB;
    for (let s = sA + 0.4; s < sB - 0.4; s += 2.2) {
      const half = model.positionAt(s, 0).half, la = zz.z.latMin * half, lb = zz.z.latMax * half, mid = (la + lb) / 2, w = (lb - la) * 0.36;
      const sT = Math.min(sB - 0.2, s + 1.1);
      // a chevron: two slanted bars meeting at the tip
      for (const sgn of [-1, 1]) {
        const tip = at(sT, mid), tipB = at(sT - 0.55, mid), outA = at(s, mid + sgn * w), outB = at(s + 0.55, mid + sgn * w);
        if (sgn < 0) quad(outA, tipB, tip, outB, UP, col(BOOST_GLOW)); else quad(tipB, outA, outB, tip, UP, col(BOOST_GLOW));
      }
    }
    for (const sgn of [-1, 1]) {
      for (let s = sA; s < sB - 0.01; s += 1) {
        const s2 = Math.min(sB, s + 1), hA = model.positionAt(s, 0).half, hB = model.positionAt(s2, 0).half;
        const dA = (sgn < 0 ? zz.z.latMin : zz.z.latMax) * hA, dB = (sgn < 0 ? zz.z.latMin : zz.z.latMax) * hB;
        quad(at(s, dA - 0.12), at(s, dA + 0.12), at(s2, dB + 0.12), at(s2, dB - 0.12), UP, col(BOOST_CORE));
      }
    }
  }
  // cliff faces where a ramp ends in a gap, and the far side of the landing
  for (const gp of D.gaps) {
    const kA = indexAtU(model, gp.u0) - 1, kB = indexAtU(model, gp.u1) + 1;
    for (const [k, dir] of [[kA, 1], [kB, -1]]) {
      const kk = (k + M) % M, h = model.Half[kk];
      const a = pos(kk, -h), b = pos(kk, h);
      quad([a[0], a[1] - 5, a[2]], [b[0], b[1] - 5, b[2]], b, a, [model.Tx[kk] * dir, 0, model.Tz[kk] * dir], K('cliff', PAL.cliff));
    }
  }
  // start / finish line and its gantry
  if (isMain) {
    const kS = Math.round(model.startS / (model.length / M)) % M, h = model.Half[kS];
    for (let i = 0; i < 12; i++) for (let j = 0; j < 2; j++) {
      const l0 = -1 + (2 * i) / 12, l1 = -1 + (2 * (i + 1)) / 12, k2 = (kS + 1) % M;
      const c = (i + j) % 2 ? col(PAL.white) : [0.02, 0.02, 0.03, 1];
      const kj = j ? k2 : kS, kj2 = j ? (k2 + 1) % M : k2;
      const y = 0.03;
      const A = pos(kj, l0 * h), B = pos(kj, l1 * h), C = pos(kj2, l1 * h), Dd = pos(kj2, l0 * h);
      quad([A[0], A[1] + y, A[2]], [B[0], B[1] + y, B[2]], [C[0], C[1] + y, C[2]], [Dd[0], Dd[1] + y, Dd[2]], UP, c);
    }
    const yaw = Math.atan2(model.Tx[kS], -model.Tz[kS]);
    const q = qAxis(0, 1, 0, -yaw);
    const p0 = pos(kS, 0);
    for (const sgn of [-1, 1]) {
      const pp = pos(kS, sgn * (h + 1.4));
      g.box([1.0, 7.5, 1.0], [pp[0], pp[1] + 3.75, pp[2]], col(PAL.red), [0, -yaw / DEG, 0]);
    }
    g.box([2 * h + 4.2, 1.4, 0.9], [p0[0], p0[1] + 7.6, p0[2]], col(PAL.white), [0, -yaw / DEG, 0]);
    g.box([2 * h + 4.4, 0.5, 1.0], [p0[0], p0[1] + 7.0, p0[2]], col(PAL.red), [0, -yaw / DEG, 0]);
    void q;
  }
  if (!isMain || skin) return;
  // trees and presents along the road (denser at higher detail)
  const step = detail >= 2 ? 10 : detail === 1 ? 14 : 24;
  let seed = 7;
  const rnd = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296;
  for (let k = 3; k < M; k += step) for (const sgn of [-1, 1]) {
    if (inGap(model.U[k]) || rnd() < 0.15) continue;
    const sec = D.sections[model.section[k]];
    const edge = sgn < 0 ? sec.leftEdge : sec.rightEdge;
    const out = (edge === 'verge' ? model.groundLimitAt(k, sgn) : model.Half[k] + (edge === 'shoulder' ? sec.shoulderWidth : 0)) + 3 + rnd() * 9;
    const p = pos(k, sgn * out);
    const s = 0.8 + rnd() * 0.9;
    if (rnd() < 0.78) {
      pg.cyl(0.25 * s, 0.3 * s, 1.4 * s, [p[0], p[1] + 0.7 * s, p[2]], col(PAL.trunk), 6);
      pg.cyl(0.05, 1.7 * s, 2.6 * s, [p[0], p[1] + 2.6 * s, p[2]], col(PAL.pine), 8);
      pg.cyl(0.05, 1.2 * s, 1.8 * s, [p[0], p[1] + 4.0 * s, p[2]], col(PAL.pine), 8);
      pg.cyl(0.04, 0.6 * s, 0.9 * s, [p[0], p[1] + 5.0 * s, p[2]], col(PAL.white), 8);
    } else {
      const c = rnd() < 0.5 ? PAL.red : PAL.gold;
      pg.box([1.6 * s, 1.4 * s, 1.6 * s], [p[0], p[1] + 0.7 * s, p[2]], col(c), [0, rnd() * 90, 0]);
      pg.box([0.3 * s, 1.45 * s, 1.65 * s], [p[0], p[1] + 0.72 * s, p[2]], col(PAL.white), [0, 0, 0]);
    }
  }
}
function rampAt(model, k) { const u = model.U[k], s = model.S[k]; return model._ramp(u, s)[0]; }
function indexAtU(model, u) { let lo = 0, hi = model.count - 1; while (hi - lo > 1) { const m = (lo + hi) >> 1; if (model.U[m] <= u) lo = m; else hi = m; } return lo; }

// ---------------------------------------------------------------- karts (low poly, built in code)
const CAR_LOOK = [
  { name: 'dasher', body: [1.5, 0.45, 2.8], y: 0.55, wheel: 0.38, track: 0.85, base: 1.05, nose: 'hood' },
  { name: 'gingersnap', body: [1.7, 0.36, 2.9], y: 0.5, wheel: 0.36, track: 0.9, base: 1.05, nose: 'round', fixed: hex('C98A5A') },
  { name: 'snowplow', body: [1.8, 0.6, 3.0], y: 0.7, wheel: 0.46, track: 0.95, base: 1.0, nose: 'plow' },
  { name: 'cometsled', body: [1.1, 0.4, 3.5], y: 0.5, wheel: 0, track: 0.6, base: 1.2, nose: 'cone' },
  { name: 'windup', body: [1.4, 0.5, 2.4], y: 0.58, wheel: 0.4, track: 0.8, base: 0.85, nose: 'hood', key: true },
  { name: 'bigstocking', body: [1.7, 0.5, 2.8], y: 0.95, wheel: 0.62, track: 1.0, base: 1.05, nose: 'hood' },
];
export function buildKartGeo(carIndex) {
  const L = CAR_LOOK[carIndex] || CAR_LOOK[0];
  const g = new Geo();
  const [bw, bh, bl] = L.body;
  const bodyCol = L.fixed ? col(L.fixed) : [1, 1, 1, T1];
  g.box([bw, bh, bl], [0, L.y, 0], bodyCol);
  g.box([bw * 0.9, 0.12, bl * 0.92], [0, L.y + bh / 2 + 0.05, 0], [1, 1, 1, T2]);                 // trim in the second slot colour
  if (L.nose === 'hood') g.box([bw * 0.78, bh * 0.7, 0.95], [0, L.y + 0.05, -bl / 2 - 0.4], bodyCol);
  if (L.nose === 'round') g.sphere(bw * 0.5, [0, L.y, -bl / 2 - 0.15], bodyCol, [1, 0.6, 0.9], 8);
  if (L.nose === 'cone') g.cyl(0.02, bw * 0.5, 1.4, [0, L.y, -bl / 2 - 0.7], bodyCol, 8, [90, 0, 0]);
  if (L.nose === 'plow') {
    g.box([bw * 1.25, 0.9, 0.3], [0, L.y + 0.1, -bl / 2 - 0.55], col(PAL.steel), [8, 0, 0]);
    g.box([bw * 1.2, 0.25, 0.4], [0, L.y + 0.62, -bl / 2 - 0.5], [1, 1, 1, T2]);
  }
  g.box([bw * 0.78, 0.7, 0.9], [0, L.y + bh / 2 + 0.3, bl * 0.28], col(PAL.dark));                       // seat back
  if (L.key) {                                                                                       // clockwork key
    g.cyl(0.07, 0.07, 0.6, [0, L.y + 0.9, bl / 2 + 0.2], col(PAL.gold), 6, [90, 0, 0]);
    g.box([0.75, 0.16, 0.12], [0, L.y + 0.9, bl / 2 + 0.55], col(PAL.gold));
  }
  if (L.wheel > 0) {
    // the wheels are separate draws (WHEEL mesh, spun and steered by the renderer)
  } else {
    for (const sx of [-1, 1]) g.box([0.14, 0.14, bl * 1.1], [sx * (bw / 2 + 0.05), 0.2, 0], col(PAL.steel));  // sled runners
    g.box([0.5, 0.9, 0.6], [0, L.y + 0.8, bl / 2 - 0.1], [1, 1, 1, T2]);                                      // rocket tail
  }
  // driver (simplified: torso, head, Santa hat; the avatar face texture is a later step)
  const dy = L.y + bh / 2 + 0.05;
  g.box([0.5, 0.55, 0.38], [0, dy + 0.5, bl * 0.22], [1, 1, 1, T2]);
  g.sphere(0.27, [0, dy + 1.0, bl * 0.2], col(PAL.skin), [1, 1, 1], 10);
  g.cyl(0.02, 0.27, 0.42, [0, dy + 1.38, bl * 0.2 + 0.03], col(PAL.red), 8, [-8, 0, 0]);
  g.sphere(0.08, [0, dy + 1.62, bl * 0.2 + 0.1], col(PAL.white), [1, 1, 1], 6);
  g.box([0.5, 0.1, 0.1], [0, dy + 1.2, bl * 0.2 - 0.2], [1, 1, 1, T1]);
  return g;
}

// ---------------------------------------------------------------- the view
/** A unit wheel on the X axis (radius 1, width 1): dark tyre, gold hub and a bar across it so the spin shows. Scaled [width, r, r]. */
function buildWheelGeo() {
  const g = new Geo();
  g.cyl(1, 1, 1, [0, 0, 0], col(PAL.dark), 12, [0, 0, 90]);
  g.cyl(0.5, 0.5, 1.08, [0, 0, 0], col(PAL.gold), 8, [0, 0, 90]);
  g.box([1.12, 0.22, 1.7], [0, 0, 0], col(PAL.gold));
  g.box([1.04, 0.3, 0.3], [0, 0.88, 0], col(PAL.white));
  return g;
}
const SLOT_FIRST = 1;
export function createRally3D(opts) {
  const { model } = opts;
  const canvas = document.createElement('canvas');
  canvas.className = 'ra3d';
  const ctxOpts = { antialias: !isIOSDevice(), alpha: false, depth: true, stencil: false, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  // time of day (rallydusk.js): day and night are fixed looks; a sunset run (opts.sunset) follows state.dusk (0 afternoon .. 1 night)
  const sunset = !!opts.sunset, night = !sunset && !!opts.night;
  const ease = new DuskEase();
  let look = duskLook(night ? 1 : 0);
  const prog = compile(gl, VS, FS);
  const U = prog.u;
  const meshes = { track: null, kart: [], box: null, quad: null, flame: null, spark: null, ground: null, shadow: null, el: {} };
  let detail = opts.detail ?? 1;
  // the TV's textured glb models on capable phones (models3d.js / gpucaps.js); null: the light meshes below only
  const full = opts.models === 'light' ? null : createFullModels(gl, { game: 'rally', mode: opts.models, decision: opts.decision, onDemote: () => { lowerDpr(); if (scen) scen.lite = true; if (opts.onDemote) opts.onDemote(); }, onSlow: opts.onSlow });
  // the textured scenery (rallyscenery.js) on Standard and High: ground textures, the TV's terrain, a sky dome and the roadside prop pack.
  // ?scenery=0 (opts.scenery: false) keeps the flat world for comparisons. A live demotion to Low keeps its meshes but drops the texturing and sky.
  const scenOff = opts.scenery === false || (typeof location !== 'undefined' && /[?&]scenery=0\b/.test(location.search));
  let scen = null;
  if (full && !full.lite && !scenOff) {
    try { scen = createRallyScenery(gl, { model, level: full.decision.tex === 1024 ? 'high' : 'standard', full }); } catch (e) { console.warn('[scenery] off:', e && e.message); scen = null; }
  }
  const buildStatic = () => {
    const pg = new Geo();
    meshes.track = chunkGeo(gl, buildTrackGeo(model, detail, pg, !!scen), TRACK_CELL);
    meshes.props = chunkGeo(gl, pg, TRACK_CELL);
    let minY = 0; for (const p of model.pieces) for (let k = 0; k < p.count; k++) minY = Math.min(minY, p.Y[k]);
    meshes.minY = minY;
    const ground = new Geo(); ground.box([4000, 1, 4000], [0, -0.5, 0], [1, 1, 1, T1]);     // tinted per frame by the time of day's ground colour
    meshes.ground = geoMesh(gl, ground);
  };
  buildStatic();
  for (const [name, fn] of Object.entries(ELEMENT_MESHES)) meshes.el[name] = geoMesh(gl, fn(new Geo()));
  for (let i = 0; i < CAR_LOOK.length; i++) meshes.kart.push(geoMesh(gl, buildKartGeo(i)));
  // the loose props (rallyloose.js; JingleRally.Props.cs): a fallen log along X about its trunk's axis (the art's axis is 0.3 m up), a cluster of
  // field stones, a wrapped present 1 m tall (scaled by its height)
  meshes.loose = [
    geoMesh(gl, new Geo().cyl(0.34, 0.34, 4.2, [0.1, 0, 0], col(PAL.trunk), 10, [0, 0, 90]).cyl(0.62, 0.62, 0.22, [-2.05, 0, 0], col(shade(PAL.trunk, 0.7)), 10, [0, 0, 90])
      .box([3.6, 0.09, 0.3], [0.2, 0.33, 0], col(PAL.snow))),
    geoMesh(gl, new Geo().sphere(0.5, [-0.42, 0.12, -0.08], col(hex('8A8C94')), [1, 0.75, 1], 8).sphere(0.38, [0.36, 0.1, -0.06], col(hex('6F7A6A')), [1, 0.8, 1], 8)
      .sphere(0.3, [0.05, 0.08, 0.42], col(hex('9A9AA2')), [1, 0.7, 1], 8)),
    geoMesh(gl, new Geo().box([1.2, 1, 1.2], [0, 0.5, 0], col(PAL.red)).box([0.2, 1.02, 1.22], [0, 0.5, 0], col(PAL.gold)).box([1.22, 1.02, 0.2], [0, 0.5, 0], col(PAL.gold))),
  ];
  meshes.box = geoMesh(gl, new Geo().box([1.3, 1.3, 1.3], [0, 0, 0], col(PAL.red)).box([0.28, 1.34, 1.34], [0, 0, 0], col(PAL.gold)).box([1.34, 1.34, 0.28], [0, 0, 0], col(PAL.gold)));
  meshes.wheel = geoMesh(gl, buildWheelGeo());
  meshes.sleigh = geoMesh(gl, buildSleighGeo()); meshes.pair = geoMesh(gl, buildDeerPairGeo()); meshes.rudolph = geoMesh(gl, buildRudolphGeo()); meshes.strap = geoMesh(gl, buildStrapGeo()); meshes.gift = geoMesh(gl, buildGiftGeo()); meshes.chute = geoMesh(gl, buildChuteGeo());
  const wheels = new WheelTracker(), spray = new SnowSpray(gl, opts.sprayMax ?? 160);
  let sweepT = 0;
  const shadows = new SoftShadows(gl), boostFx = createBoostFx(gl);
  meshes.spark = geoMesh(gl, new Geo().box([0.14, 0.14, 0.14], [0, 0, 0], [1, 1, 1, T1]));
  const sh = new Geo(); sh.pos.push(-1, 0, -1.8, 1, 0, -1.8, 1, 0, 1.8, -1, 0, 1.8); sh.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0); sh.col.push(...Array(16).fill(0)); sh.idx.push(0, 2, 1, 0, 3, 2);
  meshes.shadow = geoMesh(gl, sh);
  const avatarOf = opts.avatarOf || (() => null);          // player id (-1: this phone's player) -> avatar id
  const santaTeam = full && { ready: () => full.has('sleigh'), scale: full.scaleOf('sleigh'), draw: (team) => full.fitTeam('sleigh', team) };
  const boxSpots = itemBoxSpots(model), boxAnim = [];
  if (full) { meshes.driver = geoMesh(gl, buildDriverGeo()); full.prefetch([...new Set(boxSpots.map((b) => b.key))]); }
  if (gl.isContextLost()) throw new Error('context lost');

  let enabled = new Set();
  function bind(m) {
    const now = new Set();
    for (const a of m.attrs) { gl.bindBuffer(gl.ARRAY_BUFFER, a.buf); gl.enableVertexAttribArray(a.loc); gl.vertexAttribPointer(a.loc, a.size, a.type, !!a.norm, a.stride || 0, a.off || 0); now.add(a.loc); }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }
  const draw = (m) => { bind(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); };
  const items = createRallyItems3D(gl, { drawAt, geoMesh, fit: full ? (key, t, yaw, pitch, s, o) => full.fit(key, t, yaw, pitch, s, o) : null });     // the race items and the kart effects (rallyitems3d.js)

  const glow = new LampGlow(gl, model.obstacles);           // lamp posts, lanterns and headlights as glow sprites (night, and a sunset run's last quarter)
  const fogFar = opts.fogFar || ([150, 190, 240][detail] ?? 190);         // opts.fogFar: the TV view's far levels (tv/gfx.js)
  const noCull = opts.noCull ?? (typeof location !== 'undefined' && /[?&]nocull\b/.test(location.search));
  const planes = new Float32Array(24), seen = { chunks: 0, tris: 0, verts: 0, els: 0, boxes: 0 };
  const ident = mIdent(), VP = new Float32Array(16), view = new Float32Array(16), proj = new Float32Array(16), model4 = new Float32Array(16);
  const camPos = [0, 5, 10];
  const cam = { yaw: 0, y: 0, init: false, fov: 62 * DEG, dist: 6.3 };
  const tags = [];
  let W = 0, H = 0, dprCap = opts.dprCap || (opts.weak || (full && full.lite) ? LOW_DPR : 2), res = 1, destroyed = false, lost = false;
  const perf = { frames: 0, slow: 0, fast: 0, ms: 0, last: 0, avgInterval: 16.7, drawMs: 0 };
  // a view's own destroy() loses its context on purpose: the event comes after it, when the screen may already run a new view (another
  // road / arena, another graphics level), which must not be taken for lost
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (!destroyed && opts.onLost) opts.onLost(); });

  let boxAspect = 1;                      // width / height of the canvas on the page: the camera's, also while the buffer is held back
  const holder = sizeHolder(() => { if (!destroyed) resize(true); });
  function resize(settled = false) {
    // layout size (before the drive screen's CSS rotation of its landscape UI; a bounding rect would be turned)
    const r = { width: canvas.clientWidth, height: canvas.clientHeight };
    if (!r.width || !r.height) return;
    const dpr = opts.pixelRatio ? opts.pixelRatio(dprCap, res) : renderDpr(dprCap, res);     // opts.pixelRatio: the TV view's own resolution choice
    const w = Math.max(2, Math.round(r.width * dpr)), h = Math.max(2, Math.round(r.height * dpr));
    boxAspect = r.width / r.height;
    if (w === W && h === H) { holder.clear(); return; }
    // Safari toolbar show/hide changes only the height, repeatedly: reallocating the WebGL canvas each toggle churns
    // GPU memory until WebContent crashes ("a problem repeatedly occurred"). Keep the buffer through small height-only
    // changes and apply the exact size once it settles; width/orientation changes apply at once.
    if (!settled && holder.hold(W, H, w, h)) return;
    W = w; H = h; canvas.width = w; canvas.height = h;
  }
  /** The models switched to Low while playing (FrameWatch): the Low pixel-ratio cap from now on. */
  function lowerDpr() { if (dprCap > LOW_DPR) { dprCap = LOW_DPR; resize(); } }
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  const offRes = onResolutionChange(() => resize());

  const colors = (slot) => { const c = slotColors(slot || SLOT_FIRST); return { a: c.c, b: c.c2, tone: c.tone }; };
  const slotCache = new Map();
  const slotCol = (n) => { let v = slotCache.get(n); if (!v) { v = colors(n); slotCache.set(n, v); } return v; };

  function setTint(a, b) { gl.uniform3f(U.uTint, a[0], a[1], a[2]); gl.uniform3f(U.uTint2, b[0], b[1], b[2]); }
  // the rigged critters: their part meshes uploaded once the cast has loaded (sRGB swatch colours to linear), one pose sampler per being
  let critMeshes = null;
  const critWorld = new Float32Array(16);
  const lin = (v) => (v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4));
  function drawRig(d, tint) {
    const cast = critterCast();
    if (!cast) return;
    if (!critMeshes) {
      critMeshes = {};
      for (const [kind, parts] of Object.entries(cast.meshes)) {
        critMeshes[kind] = {};
        for (const [name, pm] of Object.entries(parts)) {
          const g = new Geo();
          g.pos = Array.from(pm.positions); g.nrm = Array.from(pm.normals); g.idx = Array.from(pm.indices);
          for (let i = 0; i < pm.colors.length; i += 3) g.col.push(lin(pm.colors[i]), lin(pm.colors[i + 1]), lin(pm.colors[i + 2]), 1);
          critMeshes[kind][name] = geoMesh(gl, g);
        }
      }
    }
    const r = d.rig, parts = critMeshes[r.kind]; if (!parts) return;
    let pose = cast.poses.get(r.key);
    if (!pose) { pose = cast.createPose(cast.rigs[r.kind]); cast.poses.set(r.key, pose); }
    // the knock's tumble about the axis (-sin th, 0, cos th), then the facing (the models look along +Z: a turn of pi - heading) and the size
    let q = qAxis(0, 1, 0, Math.PI - d.yaw);
    if (r.tumble) q = qMul(qAxis(-Math.sin(r.th), 0, Math.cos(r.th), r.tumble), q);
    mTRS(critWorld, [d.x, d.y, d.z], q, [d.sx, d.sy, d.sz]);
    const clip = cast.rigs[r.kind].clips[r.clip] ? r.clip : 'idle';
    const mats = pose(clip, r.t, critWorld);
    setTint(tint.a, tint.b); gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1);
    for (const [name, mesh] of Object.entries(parts)) {
      const mtx = mats[name]; if (!mtx) continue;
      gl.uniformMatrix4fv(U.uModel, false, mtx);
      draw(mesh);
    }
  }

  function drawAt(mesh, t, yaw, pitch, scale, tint, emit = 0, alpha = 1, roll = 0) {
    let q = qAxis(0, 1, 0, -yaw);
    if (pitch) q = qMul(q, qAxis(1, 0, 0, pitch));
    if (roll) q = qMul(q, qAxis(0, 0, 1, roll));
    mTRS(model4, t, q, scale);
    gl.uniformMatrix4fv(U.uModel, false, model4);
    setTint(tint.a, tint.b);
    gl.uniform1f(U.uEmit, emit); gl.uniform1f(U.uAlpha, alpha);
    draw(mesh);
  }

  // the ground under an airborne kart: the highest road below it on any piece (roads cross at different heights)
  function groundUnder(x, z, y, eclock) {
    let best = null;
    for (const p of model.pieces) {
      const tp = p.project(x, z, -1, y);
      if (tp.dist > p.maxVerge + 2 || !p.hasGroundAt(tp, eclock)) continue;
      const g = p.groundHeight(tp);
      if (g <= y + 0.6 && (best == null || g > best)) best = g;
    }
    return best;
  }

  /**
   * state: { me: {x,y,z,psi,pitch,vx,vz,car,tier(0..3),boost,s}, others: [{id,x,y,z,h,s,car,slot}], myslot, roll (rad),
   *          t (s), horizon, ib (boxes down), pj (items in play) }; me.fx / others[].fx: the item effect bits (rallyitems.js FX)
   */
  function render(state, dt) {
    if (destroyed || lost) return;
    const t0 = performance.now();
    resize();
    if (!W) return;
    const me = state.me;
    const eclock = state.eclock ?? state.t;
    const speed = Math.hypot(me.vx, me.vz);
    // ---- camera: the own-kart chase, or a camera the caller places (state.cam {eye, at, fov}: the browser TV view's broadcast director)
    const fixed = state.cam || null;
    if (!cam.init) { cam.yaw = me.psi; cam.y = me.y; cam.init = true; }
    const velA = speed > 4 ? Math.atan2(me.vx, -me.vz) : me.psi;
    const target = me.psi + (speed > 4 ? wrapAngle(velA - me.psi) * 0.4 : 0);
    const k = 1 - Math.exp(-dt * 6);
    cam.yaw += wrapAngle(target - cam.yaw) * k;
    cam.y += (me.y - cam.y) * (1 - Math.exp(-dt * (me.s === 2 ? 2.5 : 9)));
    const boost = me.boost > 0 ? 1 : 0;
    cam.fov += ((62 + Math.min(10, speed * 0.25) + boost * 6) * DEG - cam.fov) * (1 - Math.exp(-dt * 4));
    cam.dist += ((6.3 + Math.min(1.2, speed * 0.04) + boost * 0.8) - cam.dist) * (1 - Math.exp(-dt * 4));
    const fx = Math.sin(cam.yaw), fz = -Math.cos(cam.yaw);
    camPos[0] = me.x - fx * cam.dist; camPos[1] = cam.y + 2.9; camPos[2] = me.z - fz * cam.dist;
    if (me.ce > 0) camPos[1] = Math.min(camPos[1], cam.y + me.ce - 0.8);        // inside a tunnel: stay under the roof
    else {                                                                      // never dip into the road behind us (hills, ramps, crossings)
      const gu = groundUnder(camPos[0], camPos[2], me.y + 1.2, eclock);
      if (gu != null && camPos[1] < gu + 1.1) camPos[1] = gu + 1.1;
    }
    const at = [me.x + fx * 5, cam.y + 1.3 + (me.pitch || 0) * 3, me.z + fz * 5];
    if (fixed) { for (let i = 0; i < 3; i++) { camPos[i] = fixed.eye[i]; at[i] = fixed.at[i]; } cam.fov = fixed.fov; }
    const shk = fixed ? null : items.shake(state, Math.min(dt, 0.1));            // a small shake when an item hits my kart
    if (shk) for (let i = 0; i < 3; i++) { camPos[i] += shk[i]; at[i] += shk[i] * 0.4; }
    // stable horizon: roll the camera by the phone's wheel angle (clockwise positive), so the picture turns back by exactly that
    // angle about the screen centre and its horizon stays level with the real one (the HUD is not part of this canvas)
    const roll = state.horizon === false ? 0 : Math.max(-Math.PI, Math.min(Math.PI, state.roll || 0));
    const fwd = v3.norm(v3.sub(at, camPos));
    const right0 = v3.norm(v3.cross(fwd, [0, 1, 0]));
    const up = v3.norm(v3.add(v3.scale(v3.cross(right0, fwd), Math.cos(roll)), v3.scale(right0, Math.sin(roll))));
    mLookAt(view, camPos, at, up);
    mPersp(proj, cam.fov, boxAspect, 0.4, scen ? FAR_DIST + 50 : fogFar + 40);
    mMul(VP, proj, view);
    frustumPlanes(VP, planes);
    const cull = noCull ? null : planes;

    if (sunset) look = duskLook(ease.step(state.dusk, dt));
    const FOG = look.fog, LIGHT = look.light, groundT = { a: look.ground, b: look.ground };
    gl.viewport(0, 0, W, H);
    gl.clearColor(...FOG.slice(0, 3).map((c) => Math.pow(c, 1 / 2.2)), 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.CULL_FACE); gl.disable(gl.BLEND);   // meshes are double sided: no winding assumptions
    if (scen && !scen.lite) scen.drawSky({ VP, cam: camPos, sun: LIGHT, fog: FOG, d: look.d }, bind);
    gl.useProgram(prog.p);
    gl.uniformMatrix4fv(U.uVP, false, VP);
    gl.uniform3f(U.uCam, camPos[0], camPos[1], camPos[2]);
    gl.uniform3f(U.uLight, LIGHT[0], LIGHT[1], LIGHT[2]);
    gl.uniform3f(U.uFog, FOG[0], FOG[1], FOG[2]);
    gl.uniform2f(U.uFogR, fogFar * 0.35, fogFar);
    gl.uniform1f(U.uAmb, look.amb);
    gl.uniform3f(U.uSunC, look.tint[0], look.tint[1], look.tint[2]);
    const neutral = { a: [1, 1, 1], b: [1, 1, 1] };
    if (full) { full.resetStats(); full.frame({ VP, cam: camPos, sun: LIGHT, sunCol: look.sunCol, sky: FOG.slice(0, 3), ground: look.ground.slice(0, 3), amb: look.amb, fog: FOG.slice(0, 3), fogR: [fogFar * 0.35, fogFar] }, dt, state.t); }

    // ---- world
    let terr = null, pk = null;
    if (scen && !scen.lite) {
      // the textured world: terrain, road and verges with the ground textures (rallyscenery.js), same uniforms as ours
      const W2 = scen.useWorld({ VP, cam: camPos, light: LIGHT, fog: FOG, fogR: [fogFar * 0.35, fogFar], amb: look.amb, tint: look.tint, d: look.d });
      gl.uniformMatrix4fv(W2.uModel, false, ident);
      terr = scen.drawTerrain(draw, cull, camPos, fogFar);
      gl.useProgram(prog.p);
    } else if (scen) { gl.uniformMatrix4fv(U.uModel, false, ident); terr = scen.drawTerrain(draw, cull, camPos, fogFar, U); }
    else drawAt(meshes.ground, [0, (meshes.minY || 0) - 9, 0], 0, 0, 1, groundT);
    if (scen && !scen.lite) { const W2 = scen.useWorld({ VP, cam: camPos, light: LIGHT, fog: FOG, fogR: [fogFar * 0.35, fogFar], amb: look.amb, tint: look.tint, d: look.d }); gl.uniformMatrix4fv(W2.uModel, false, ident); }
    else { gl.uniformMatrix4fv(U.uModel, false, ident); setTint(neutral.a, neutral.b); gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1); }
    const WU = scen && !scen.lite ? scen.prog.u : U;
    const tr = meshes.track.draw(draw, cull, camPos[0], camPos[1], camPos[2], noCull ? Infinity : fogFar + (opts.cullMargin ?? 0));
    gl.uniform2f(WU.uFade, 2.5, 6.5);                                         // trees and landmarks dissolve when the camera is close to them
    const tp = meshes.props.draw(draw, cull, camPos[0], camPos[1], camPos[2], noCull ? Infinity : fogFar + (opts.cullMargin ?? 0));
    gl.uniform2f(WU.uFade, 0, 0);
    if (scen) { gl.useProgram(prog.p); pk = scen.drawProps(cull, camPos, fogFar); gl.useProgram(prog.p); }
    seen.chunks = tr.drawn + tp.drawn; seen.tris = tr.tris + tp.tris; seen.verts = tr.verts + tp.verts; seen.els = 0; seen.boxes = 0; seen.propChunks = tp.drawn;
    seen.scenery = scen ? { ...scen.stats, lite: !!scen.lite, terrainDrawn: terr, propsDrawn: pk } : null;

    // a box a kart drives through is taken: gone in a blink, back with a little pop (the TV does the same)
    const takeScale = (key, x, y, z, r, now, respawn) => {
      let g = taken.get(key);
      if (g === undefined || now - g >= respawn || now < g) {
        const hit = (k) => k && Math.abs(k.y - y) < 2.2 && (k.x - x) ** 2 + (k.z - z) ** 2 < r * r;
        if (hit(me) || state.others.some(hit)) { g = now; taken.set(key, g); }
      }
      if (g === undefined) return 1;
      const since = now - g;
      if (since < 0) return 1;
      if (since < respawn) return 1 - smooth01(since / 0.1);
      const q = Math.min(1, (since - respawn) / 0.45);
      return q >= 1 ? 1 : smooth01(q) * (1 + 0.25 * Math.sin(Math.PI * q));
    };

    // item boxes near the kart (rallyboxes.js): seated on the road and tilted to it, a slow turn about the road normal, a contact shadow;
    // the sim's `ib` says which are down (a quick bulge and shrink when taken, a pop with overshoot when back), as on the TV
    for (const b of boxSpots) {
      if (Math.abs(b.x - me.x) > 150 || Math.abs(b.z - me.z) > 150) continue;
      if (cull && !sphereVisible(cull, b.x, b.y + 0.6, b.z, 1)) continue;
      const sc = boxScale(boxAnim, b.i, boxDown(state.ib, b.i), state.t);
      if (sc < 0.01) continue;
      seen.boxes++;
      const n = b.n, g = [b.x + n[0] * 0.04, b.y + n[1] * 0.04, b.z + n[2] * 0.04];
      const flat = boxAngles(b, 0), ang = boxAngles(b, state.t * BOX_SPIN + b.i * 1.3);
      gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false);
      drawAt(meshes.shadow, g, flat.yaw, flat.pitch, [0.66 * sc, 1, 0.37 * sc], { a: [0.02, 0.02, 0.06], b: [0.02, 0.02, 0.06] }, 1, 0.3, flat.roll);
      gl.depthMask(true); gl.disable(gl.BLEND);
      const base = [b.x - n[0] * 0.01, b.y - n[1] * 0.01, b.z - n[2] * 0.01];
      if (!(full && full.fit(b.key, base, ang.yaw, ang.pitch, sc, { roll: ang.roll }))) {
        const h = 0.46 * sc;            // the light cube is 1.3 m, centred: scaled to the GLB's 0.92 m and lifted onto the road
        drawAt(meshes.box, [base[0] + n[0] * h, base[1] + n[1] * h, base[2] + n[2] * h], ang.yaw, ang.pitch, 0.7 * sc, neutral, 0, 1, ang.roll);
      }
    }

    // the loose props where the server has them (rallyloose.js, eased between views as the TV does)
    const loose = model.loose;
    if (loose) for (let i = 0; i < loose.items.length; i++) {
      const it = loose.items[i];
      if (Math.abs(it.x - me.x) > 150 || Math.abs(it.z - me.z) > 150) continue;
      const p = loose.drawPose(i, state.t * 1000);
      if (cull && !sphereVisible(cull, p.x, p.y + 0.5, p.z, it.bound + 0.5)) continue;
      if (it.kind === 0) drawAt(meshes.loose[0], [p.x, p.y + 0.3 * it.scale, p.z], -p.yaw, p.roll, it.scale, neutral);
      else drawAt(meshes.loose[it.kind === 1 ? 1 : 2], [p.x, p.y, p.z], -p.yaw, 0, it.scale, neutral);
    }

    // Santa's sleigh and the presents he drops (santa.js, at the server tick of the shown kart)
    seen.santa = drawSanta(state.santa, meshes, full ? santaDraw : drawAt, neutral, state.t, (x, y, z, r) => Math.hypot(x - me.x, z - me.z) - r < fogFar && (!cull || sphereVisible(cull, x, y, z, r)), santaTeam);

    // moving parts of the elements, at the clock of the shown kart
    const knocks = state.cr && state.cr.length ? new Map(state.cr.map((k) => [`${k.p}:${k.e}:${k.b}`, k])) : null;
    for (const d of elementDraws(model, eclock, me.x, me.z, fogFar, knocks)) {
      if (d.mesh === 'rig') {                                          // a rigged critter (rallycritters.mjs): every part at its posed matrix
        if (cull && !sphereVisible(cull, d.x, d.y + d.sy, d.z, 2.5 * d.sy + 0.5)) continue;
        seen.els++;
        drawRig(d, neutral);
        continue;
      }
      const mesh = meshes.el[d.mesh]; if (!mesh) continue;
      if (cull && !sphereVisible(cull, d.x, d.y, d.z, 1.5 * Math.max(d.sx, d.sy, d.sz) + 0.5)) continue;     // unit meshes reach 1.5 from their pivot (the deck)
      seen.els++;
      const blend = d.alpha != null && d.alpha < 1;
      if (d.mesh === 'gift') {
        const ts = takeScale('g' + Math.round(d.x * 10) + ',' + Math.round(d.z * 10), d.x, d.y - 1.2, d.z, 2.4, eclock, d.respawn ?? 1);
        if (ts < 0.01) continue;
        if (ts < 1) d.sx *= ts, d.sy *= ts, d.sz *= ts;
      }
      if (full && !blend && d.mesh === 'gift' && full.fit('gift' + (Math.abs(Math.round(d.x * 7 + d.z * 13)) % 3), [d.x, d.y, d.z], d.yaw, d.pitch, 1.3 * d.sx)) continue;   // the TV's gift boxes (by element)
      if (blend) { gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); }
      drawAt(mesh, [d.x, d.y, d.z], d.yaw, d.pitch, [d.sx, d.sy, d.sz], neutral, d.emit || 0, d.alpha ?? 1, d.roll || 0);
      if (blend) { gl.depthMask(true); gl.disable(gl.BLEND); }
    }

    // ---- karts
    tags.length = 0;
    // the tyres of a kart on the ground stand on the road under each wheel (models3d kart(): wheelLift); null in the air
    // (rivals beyond 40 m keep the modelled wheels: a centimetre there is not a pixel, and every sample projects onto each road piece)
    const groundFor = (kt) => (kt.s === 0 || kt.s === 1 || kt.s === 5) && Math.hypot(kt.x - camPos[0], kt.z - camPos[2]) < 40 ? (x, z) => groundUnder(x, z, kt.y + 0.5, eclock) : null;
    const drawWheels = (kt, L, pitch, own) => {
      const ground = groundFor(kt);
      const w = wheels.step(own ? -1 : kt.id, kt.x, kt.z, kt.h, wdt, L.wheel);
      const [bw, , bl] = L.body, sy = Math.sin(pitch), cy = Math.cos(pitch), rx = Math.cos(kt.h), rz = Math.sin(kt.h), bx = -Math.sin(kt.h), bz = Math.cos(kt.h);
      gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1); setTint(neutral.a, neutral.b);
      const qk = qMul(qAxis(0, 1, 0, -kt.h), qAxis(1, 0, 0, pitch));
      for (const sx of [-1, 1]) for (const sz of [-1, 1]) {
        const lx = sx * (bw / 2 + 0.02), lz = sz * bl * 0.33;
        const py = L.wheel * cy - lz * sy, pz = lz * cy + L.wheel * sy;       // the kart's pitch carries the wheel positions
        const t = [kt.x + rx * lx + bx * pz, kt.y + py, kt.z + rz * lx + bz * pz];
        const g = ground && ground(t[0], t[2]);
        if (g != null) t[1] = g + L.wheel;
        let q = sz < 0 ? qMul(qk, qAxis(0, 1, 0, -w.steer)) : qk;
        q = qMul(q, qAxis(1, 0, 0, w.spin));
        mTRS(model4, t, q, [0.34, L.wheel, L.wheel]);
        gl.uniformMatrix4fv(U.uModel, false, model4);
        draw(meshes.wheel);
      }
    };
    const wdt = Math.min(dt, 0.1);
    const lit = [];                               // karts drawn this frame (their headlights)
    const drawKart = (kt, own) => {
      if (kt.s !== 6) lit.push(kt);
      if (items.hidden(kt, state.t)) return;                         // blinking after an item hit
      const c = slotCol(kt.paint || kt.slot);                       // the body in the kart paint picked before the race (tags keep the slot colour)
      const L = CAR_LOOK[kt.car] || CAR_LOOK[0];
      const pitch = kt.pitch || 0;
      const roll2 = own ? Math.max(-0.12, Math.min(0.12, (state.steer || 0) * -0.06)) : 0;
      const seat = full && full.kart(kt, c, pitch, roll2, wheels, own, wdt, own ? 0 : Math.hypot(kt.x - camPos[0], kt.z - camPos[2]), { ground: groundFor(kt) });
      if (seat) {                                                    // the car glb and its driver: the player's avatar (the simple one only while it loads)
        if (!full.avatar(avatarOf(own ? -1 : kt.id), seat, kt.h, pitch, roll2)) drawAt(meshes.driver, [seat.x, seat.y, seat.z], kt.h, pitch, 1, c, 0, 1, roll2);
      }
      else {
        drawAt(meshes.kart[kt.car] || meshes.kart[0], [kt.x, kt.y, kt.z], kt.h, pitch, 1, c, 0, 1, roll2);
        if (L.wheel > 0) drawWheels(kt, L, pitch, own);
      }
      // a soft oval contact shadow a little larger than the footprint (kartfx.js SoftShadows, drawn with the others below); fainter and wider in the air
      const gy = kt.s === 2 ? groundUnder(kt.x, kt.z, kt.y, eclock) : kt.y;
      if (gy != null) shadows.add(kt.x, gy + 0.04, kt.z, kt.h, L.body[0] / 2 + 0.4, L.body[2] / 2 + 0.5, kt.y - gy, 0.55);
    };
    // before the start (state.preload: the practice and the countdown) every racer's car and avatar loads, seen or not, so the race's first
    // frame draws the whole grid in full models (models3d.js preloadKart; a no-op once loaded)
    if (full && state.preload) { full.preloadKart(me.car, avatarOf(-1), true); for (const o of state.others) full.preloadKart(o.car, avatarOf(o.id)); }
    shadows.begin();
    // others first (nearest 12 or fewer by detail), own last
    const maxOthers = opts.maxOthers || ([5, 8, 12][detail] ?? 12);
    let n = 0;
    for (const o of state.others) {
      if (n >= maxOthers) break;
      const d = Math.hypot(o.x - me.x, o.z - me.z);
      if (d > fogFar * 0.95) continue;
      n++;
      drawKart(o, false);
      project(o.x, o.y + 2.6, o.z, o.id, d, false);
    }
    drawKart({ ...me, h: me.psi, id: -1, slot: state.myslot, paint: state.mypaint }, true);
    project(me.x, me.y + 2.8, me.z, -1, 0, true);
    shadows.draw(VP);
    gl.useProgram(prog.p);
    items.draw(state, { U, vis: (x, y, z, r) => Math.hypot(x - me.x, z - me.z) - r < fogFar && (!cull || sphereVisible(cull, x, y, z, r)) });

    // snow thrown up by the wheels: own kart and the nearest rivals (one pooled point draw)
    {
      const SURF_SPRAY = [0.3, 1, 1.4, 0.3, 0.1, 0.2, 1, 0.5, 0.8, 0, 0];
      const grounded = me.s === 0 || me.s === 1;
      const wm = wheels.m.get(-1);
      if (grounded && wm) spray.emit(-1, wdt, me.x, me.y, me.z, me.psi, wm.v, me.s === 1 ? 0.7 : Math.min(0.5, Math.abs(state.steer || 0) * 0.3), SURF_SPRAY[me.surf ?? 1] ?? 0.5, 0.8, 1.1);
      let nn = 0;
      for (const o of state.others) {
        if (nn >= 4) break;
        const ow = wheels.m.get(o.id);
        if (!ow || o.s === 2 || o.s === 3 || Math.hypot(o.x - me.x, o.z - me.z) > 60) continue;
        nn++;
        spray.emit(o.id, wdt, o.x, o.y, o.z, o.h, ow.v, Math.min(0.5, Math.abs(ow.steer) * 1.2), 0.7, 0.8, 1.1);
      }
      spray.update(wdt);
      spray.draw(VP, H, look.spray);
      // lamps and headlights (the night variant, and a sunset run as its lights come on): one additive point draw
      glow.begin(me.x, me.z, fogFar, look.lamps);
      if (look.head > 0.005) for (const kt of lit) { const L = CAR_LOOK[kt.car] || CAR_LOOK[0]; glow.headlights(kt.x, kt.y, kt.z, kt.h, look.head, L.body[0] * 0.33, L.body[2] / 2 + 0.1); }
      glow.draw(VP, H, [fogFar * 0.35, fogFar]);
      gl.useProgram(prog.p);                     // the spray has its own program: the flame and sparks below need ours back
      sweepT += wdt; if (sweepT > 1) { sweepT = 0; wheels.sweep(); }
    }

    // effects on the own kart: boost flame, drift sparks
    const fxw = (x, y, z, s, colr) => {
      gl.uniform1f(U.uEmit, 1);
      drawAt(meshes.spark, [x, y, z], 0, 0, s, { a: colr, b: colr }, 1);
    };
    const back = [-Math.sin(me.psi), Math.cos(me.psi)], side = [Math.cos(me.psi), Math.sin(me.psi)];
    if (me.tier > 0 && me.s !== 3) {
      const tc = [null, hex('38B6FF'), hex('FFC93C'), hex('F2364B')][me.tier];
      for (let i = 0; i < 8; i++) {
        const ph = (state.t * 9 + i * 0.37) % 1, sd = i % 2 ? 1 : -1;
        fxw(me.x + back[0] * (1.1 + ph * 0.9) + side[0] * sd * (0.9 + ph * 0.5), me.y + 0.25 + ph * 0.6, me.z + back[1] * (1.1 + ph * 0.9) + side[1] * sd * (0.9 + ph * 0.5), 1.4 - ph, tc);
      }
    }
    // the turbo plume (boostfx.js, the TV's rendered flipbook in the source's colours): my kart from the prediction (its source from what fired it),
    // the rivals near from their item-boost bit (Cocoa Turbo); the flash, chevrons, streaks and steam with them. Last: it blends over everything.
    {
      const mk = { on: me.boost > 0, x: me.x, y: me.y, z: me.z, fx: -back[0], fz: -back[1], speed, car: me.car, pitch: me.pitch || 0, s: me.s, src: me.bsrc, seed: 0 };
      if (me.bfire != null) boostFx.fire(-1, me.bfire, mk, state.t);
      boostFx.kart(-1, mk, state.t);
      let nb = 0;
      for (const o of state.others) {
        if (nb >= 6) break;
        const on = ((o.fx | 0) & FX.boost) !== 0 && !((o.fx | 0) & (FX.star | FX.bell));
        if (!on && !boostFx.has(o.id)) continue;
        if (Math.hypot(o.x - me.x, o.z - me.z) > 70) continue;
        nb++;
        const ok = { on, x: o.x, y: o.y, z: o.z, fx: Math.sin(o.h), fz: -Math.cos(o.h), speed: o.sp ?? 20, car: o.car, pitch: o.pitch || 0, s: o.s, src: BSRC.cocoa, seed: o.id | 0, streaks: false };
        if (on && !boostFx.was(o.id)) boostFx.fire(o.id, BSRC.cocoa, ok, state.t);
        boostFx.kart(o.id, ok, state.t);
      }
      boostFx.draw(VP, view, camPos, wdt);
      gl.useProgram(prog.p);
    }
    perf.drawMs = performance.now() - t0;
    framePacing(t0, dt);
  }

  // Santa through the full models: the sleigh glb (fly_loop) and the gift box present in place of the light meshes (and the gift chute)
  function santaDraw(mesh, t, yaw, pitch, scale, tint, emit = 0, alpha = 1, roll = 0) {
    if (mesh === meshes.sleigh && full.fit('sleigh', t, yaw, pitch, scale)) return;
    if (mesh === meshes.gift && full.fit('present', t, yaw, pitch, scale, { alpha })) return;
    if (mesh === meshes.chute && full.fit('chute', t, yaw, pitch, scale)) return;
    drawAt(mesh, t, yaw, pitch, scale, tint, emit, alpha, roll);
  }

  function project(x, y, z, id, dist, own) {
    const m = VP;
    const cx = m[0] * x + m[4] * y + m[8] * z + m[12], cy = m[1] * x + m[5] * y + m[9] * z + m[13], cw = m[3] * x + m[7] * y + m[11] * z + m[15];
    if (cw <= 0.1) return;
    const nx = cx / cw, ny = cy / cw;
    if (nx < -1.2 || nx > 1.2 || ny < -1.3 || ny > 1.3) return;
    tags.push({ id, sx: (nx * 0.5 + 0.5), sy: (0.5 - ny * 0.5), dist, own, scale: Math.max(0.55, Math.min(1.1, 14 / Math.max(8, dist + 4))) });
  }

  // dynamic resolution: keep the frame interval near the target; shrink the canvas when frames run long, grow it back
  function framePacing(now, dt) {
    perf.frames++;
    perf.avgInterval += (dt * 1000 - perf.avgInterval) * 0.05;
    if (opts.adaptive === false) return;           // a fixed resolution (the TV view's own resolution and fps monitor, tv/gfx.js)
    const target = opts.targetMs || 33.3;
    if (perf.avgInterval > target * 1.4 && perf.frames > 45) { perf.slow++; perf.fast = 0; } else if (perf.avgInterval < target * 1.1) { perf.fast++; perf.slow = 0; } else { perf.slow = perf.fast = 0; }
    if (perf.slow > 30 && res > 0.55) { res = Math.max(0.55, res - 0.1); perf.slow = 0; perf.frames = 0; resize(); }
    else if (perf.slow > 30 && dprCap > 1) { dprCap = 1; perf.slow = 0; resize(); }
    else if (perf.fast > 240 && res < 1) { res = Math.min(1, res + 0.1); perf.fast = 0; resize(); }
  }

  return {
    el: canvas, tags, kind: 'webgl',
    render,
    resetCamera() { cam.init = false; },
    /** The highest road surface under (x, z) at or below y + 0.6 (null: none): the TV view's lens floor. */
    groundAt: (x, z, y, t = 0) => groundUnder(x, z, y, t),
    stats: () => ({ w: W, h: H, res: +res.toFixed(2), dprCap, detail, drawMs: +perf.drawMs.toFixed(2), frames: perf.frames, avgIntervalMs: +perf.avgInterval.toFixed(1),
      chunks: seen.chunks, chunksTotal: meshes.track.total + meshes.props.total, propChunks: seen.propChunks, tris: seen.tris, trisTotal: meshes.track.tris + meshes.props.tris, verts: seen.verts, vertsTotal: meshes.track.verts + meshes.props.verts, spray: spray.drawn, glow: glow.drawn, dusk: +look.d.toFixed(3), els: seen.els, boxes: seen.boxes, cull: !noCull,
      models: full ? full.stats() : { mode: 'light' }, items: items.stats(), boost: boostFx.stats(), shadows: shadows.drawn, scenery: seen.scenery || null }),
    setDetail(d) { detail = Math.max(0, Math.min(2, d | 0)); },
    destroy() {
      destroyed = true; holder.clear(); if (ro) ro.disconnect(); offRes();
      if (scen) scen.destroy();
      if (full) full.destroy();
      const x = gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext();
    },
  };
}

export { CAR_LOOK, buildWheelGeo };
