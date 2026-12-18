// Party Elephant phone page: Jingle Pop chase-camera renderer on the shared plain-WebGL module (gl3d.js), for the layered terrain arena
// (the Snow Globe: the core disc and the middle and outer rings of plowed asphalt with painted markings and a few clear ice patches, hills with
// ramps and a spiral path, bridges, ledges, lifts, surface patches). The static world is built from the PopModel (popmodel.js: the same floors, ramps, spirals and zones the physics uses),
// uploaded in 40 m chunks that are frustum and distance culled (gl3d.chunkGeo); the moving parts (blades, arms, cannons, icicles, presses,
// belts, the train, lifts, ice plates, item boxes, spinning poles, gates, smashed blocks) are unit meshes drawn at the pose of the server clock
// (`eclock`: the element clock of the shown kart). Karts (low poly, wheels and snow spray from kartfx.js), their balloons, shields, projectiles
// and the closing cocoa flood are drawn on top. No minimap or radar on the phone: name tags mark the karts.
// The camera never gets blocked: it sits behind the kart, is lifted above whatever ground is under it (model.groundAt), and every prop
// near it dissolves (screen-door dither, uFade as in rally3d.js). `?nocull` draws everything (comparisons).
//
//   const v = createPop3D({ model, dyn, onLost });   // throws when WebGL or a shader fails (the caller falls back to pop2d.js)
//   host.append(v.el); v.render(state, dtSec); v.tags; v.stats()
import { DEG, hex, mIdent, mMul, mTRS, mPersp, mLookAt, qAxis, qMul, v3, Geo, compile, geoMesh, slotColors, frustumPlanes, sphereVisible, chunkGeo } from './gl3d.js';
import { wrapAngle, SURF } from './rallytrack.js';
import { WheelTracker, SnowSpray, SoftShadows } from './kartfx.js';
import { buildKartGeo, CAR_LOOK, buildWheelGeo } from './rally3d.js';
import { popOutline, popOutlineSeed, zoneContains, OUTLINE_ZONE_K, contains, bounds, armAngleOf, armRadius, armCount, pressStamping, trainCarAngles } from './popmodel.js';
import { icicleState } from './rallyelements.js';
import { TY, FX, fxOrbit } from './popdrive.js';
import { robinGeo, robinWingGeo, bowGeo, giftGeo, jackGeo, jackHeadGeo, eggnogGeo, eggnogBottleGeo, starGeo, mistletoeGeo } from './itemgeo.js';
import { buildSleighGeo, buildDeerPairGeo, buildRudolphGeo, buildStrapGeo, buildGiftGeo, buildChuteGeo, drawSanta } from './santa3d.js';
import { createFullModels, buildDriverGeo, LOW_DPR, partMatrix, qX, qY, qZ } from './models3d.js';
import { PopDebris, PopDecals, DECAL_RING } from './popart.js';
import { renderDpr, onResolutionChange, isIOSDevice } from './gpucaps.js';
import { createPopBalloons } from './popballoons.js';
import { MAT, matCol, createPopScenery, createGroundPass, createBackdrop, plateCracksGeo, CRACK_ORIGIN } from './popscenery.js';

// a surprise gift a kart drives through is gone in a blink and pops back when it respawns (the TV does the same)
let kartsNow = [];
const taken = new Map();
const smooth01 = (x) => { x = Math.max(0, Math.min(1, x)); return x * x * (3 - 2 * x); };
function takeScale(key, x, y, z, r, now, respawn) {
  let g = taken.get(key);
  if (g === undefined || now - g >= respawn || now < g) {
    if (kartsNow.some((k) => k && Math.abs((k.y ?? y) - y) < 2.5 && (k.x - x) ** 2 + (k.z - z) ** 2 < r * r)) { g = now; taken.set(key, g); }
  }
  if (g === undefined) return 1;
  const since = now - g;
  if (since < respawn) return 1 - smooth01(since / 0.1);
  const q = Math.min(1, (since - respawn) / 0.45);
  return q >= 1 ? 1 : smooth01(q) * (1 + 0.25 * Math.sin(Math.PI * q));
}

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
uniform vec3 uLight; uniform vec3 uTint; uniform vec3 uTint2; uniform vec3 uFog; uniform vec2 uFogR; uniform float uAmb; uniform float uEmit; uniform float uAlpha;
varying vec3 vN; varying vec4 vC; varying float vD;
void main() {
  if (uFade.y > uFade.x) {
    float th = clamp((vD - uFade.x) / (uFade.y - uFade.x), 0.3, 1.0);   // semi-transparent, never gone
    vec2 q = mod(floor(gl_FragCoord.xy), 4.0);
    float b = (mod(q.x * 5.0 + q.y * 3.0 + floor(q.y * 0.5) * 7.0, 16.0) + 0.5) / 16.0;
    if (th < b) discard;
  }
  vec3 base = vC.a < 0.55 ? uTint : (vC.a < 0.85 ? uTint2 : vC.rgb);
  float l = max(dot(normalize(vN), uLight), 0.0);
  l = mix(l, floor(l * 3.0 + 0.5) / 3.0, 0.5);
  vec3 c = base * (uAmb + (1.0 - uAmb) * l);
  c = mix(c, base, uEmit);
  float f = clamp((vD - uFogR.x) / (uFogR.y - uFogR.x), 0.0, 1.0);
  c = mix(c, uFog, f * f);
  gl_FragColor = vec4(pow(clamp(c, 0.0, 1.0), vec3(1.0 / 2.2)), uAlpha);
}`;

const T1 = 0.4, T2 = 0.7;
const P = {
  snow: hex('F4F9FF'), deepSnow: hex('CFE3F4'), ice: hex('8FD8FF'), icing: hex('FF9FC4'), boost: hex('FFC93C'), road: hex('3E4149'), paint: hex('E4E6E2'), lineY: hex('E8B53A'), frost: hex('D8E6F0'), red: hex('F2364B'), white: hex('FFF6E5'),
  cliff: hex('4A4468'), pine: hex('1F9A5A'), pine2: hex('2BB36B'), trunk: hex('7A4B2B'), gold: hex('FFC93C'), dark: hex('2A2433'), steel: hex('B7C2D6'), ballast: hex('7C7873'), ballastSnow: hex('C9CDD2'), sleeper: hex('4A3628'), railTop: hex('D9DEE4'), rock: hex('8E8AA3'),
  wood: hex('8B5A34'), ginger: hex('C98A5A'), pink: hex('FF7BAC'), blue: hex('38B6FF'), purple: hex('8A5CF6'), cocoa: hex('5A3A28'), rail: hex('5B5470'), skin: hex('F2C9A0'), ground: hex('232A52'),
};
// road, snow, deepSnow, ice, icing, boost, verge, mud, slush, oil, jelly (the SURF order of rallytrack.js)
const SURF_COL = [P.road, P.snow, P.deepSnow, P.ice, P.icing, P.boost, P.snow, hex('7A5A3E'), hex('B9C7CF'), hex('2B2733'), hex('FF7BAC')];
const col = (c, a = 1) => [c[0], c[1], c[2], a];
const shade = (c, k) => [c[0] * k, c[1] * k, c[2] * k, 1];
const SUPPORT_COL = { terrain: P.deepSnow, bridge: P.wood, stack: P.red, cable: P.steel, ice: P.ice, rock: P.rock };
// the textured ground's material of each surface (SURF order) and support (popscenery.js MAT; 0 keeps the flat colour)
const SURF_MAT = [MAT.asphalt, MAT.snow, MAT.powder, MAT.ice, 0, 0, MAT.snow, 0, MAT.snow, 0, 0];
const SUPPORT_MAT = { terrain: MAT.powder, bridge: MAT.wood, stack: 0, cable: 0, ice: MAT.ice, rock: MAT.rock, '': MAT.rock };
const scol = (s, k = 1) => matCol(shade(SURF_COL[s], k), SURF_MAT[s] ?? 0);
export const POP_CELL = 40;
const surf = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);

// ---------------------------------------------------------------- static world
const quad = (g, a, b, c, d, n, color) => {
  const base = g.count;
  for (const p of [a, b, c, d]) { g.pos.push(p[0], p[1], p[2]); g.nrm.push(n[0], n[1], n[2]); g.col.push(color[0], color[1], color[2], color[3] ?? 1); }
  g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
};
const faceN = (a, b, c) => { const n = v3.cross(v3.sub(b, a), v3.sub(c, a)); return v3.norm(n); };
const wquad = (g, a, b, c, d, color) => quad(g, a, b, c, d, faceN(a, b, c), color);   // a side quad: normal from its corners (double sided shader)
const rectPt = (a, u, v, y) => { const s = Math.sin(a.heading), c = Math.cos(a.heading); return [a.x + u * c + v * s, y, a.z + u * s - v * c]; };

/** Surface of the ground patch at (x, z, y): the zones that lie over it win (PopArenaModel.SurfaceAt). */
function surfaceOf(model, name, x, z, y) {
  let s = surf(name);
  for (const z0 of model.zones) if (y >= z0.yMin && y <= z0.yMax && zoneContains(z0, x, z)) s = surf(z0.surface);
  return s;
}

/** The top of a floor as a checker of ~4 m cells, coloured by the surface (zones included). */
function floorTop(g, model, f, y) {
  // the ice patches are drawn as smooth discs on top (iceAndMarkings); under them the cell keeps the floor's own surface
  const cellCol = (x, z, i) => { let s = surfaceOf(model, f.surface, x, z, y); if (s === SURF.ice) s = surf(f.surface); return scol(s, 1 + 0.05 * (i % 2 ? 1 : -1)); };
  const lay = (x0, z0, x1, z1, x2, z2, x3, z3, i) => { const c = cellCol((x0 + x2) / 2, (z0 + z2) / 2, i); quad(g, [x0, y, z0], [x1, y, z1], [x2, y, z2], [x3, y, z3], [0, 1, 0], c); };
  if (f.shape === 'rect') {
    const nu = Math.max(1, Math.round(f.hx * 2 / 4)), nv = Math.max(1, Math.round(f.hz * 2 / 4));
    for (let i = 0; i < nu; i++) for (let j = 0; j < nv; j++) {
      const u0 = -f.hx + (2 * f.hx * i) / nu, u1 = -f.hx + (2 * f.hx * (i + 1)) / nu, v0 = -f.hz + (2 * f.hz * j) / nv, v1 = -f.hz + (2 * f.hz * (j + 1)) / nv;
      const a = rectPt(f, u0, v0, y), b = rectPt(f, u1, v0, y), c = rectPt(f, u1, v1, y), d = rectPt(f, u0, v1, y);
      lay(a[0], a[2], b[0], b[2], c[0], c[2], d[0], d[2], i + j);
    }
    return;
  }
  const r0 = f.shape === 'ring' ? f.r0 : 0, r1 = f.shape === 'ring' ? f.r1 : f.r, nr = Math.max(1, Math.round((r1 - r0) / 4));
  for (let i = 0; i < nr; i++) {
    const ra = r0 + ((r1 - r0) * i) / nr, rb = r0 + ((r1 - r0) * (i + 1)) / nr, nseg = Math.max(8, Math.round((Math.PI * 2 * (ra + rb) / 2) / 4));
    for (let j = 0; j < nseg; j++) {
      const a0 = (j / nseg) * Math.PI * 2, a1 = ((j + 1) / nseg) * Math.PI * 2;
      const pt = (r, a) => [f.x + Math.sin(a) * r, f.z - Math.cos(a) * r];
      const A = pt(ra, a0), B = pt(ra, a1), C = pt(rb, a1), D = pt(rb, a0);
      lay(A[0], A[1], B[0], B[1], C[0], C[1], D[0], D[1], i + j);
    }
  }
}
/** A flat annulus (r0..r1) round (cx, cz) at height y; `dash` > 0 leaves gaps (dash length in m). */
function annulus(g, cx, cz, r0, r1, y, color, dash = 0) {
  const n = Math.max(16, Math.round(Math.PI * 2 * r1 / (dash > 0 ? dash : 2.5)));
  for (let j = 0; j < n; j++) {
    if (dash > 0 && j % 2) continue;
    const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2, p = (r, a) => [cx + Math.sin(a) * r, y, cz - Math.cos(a) * r];
    quad(g, p(r0, a0), p(r0, a1), p(r1, a1), p(r1, a0), [0, 1, 0], color);
  }
}
export { popOutline, popOutlineSeed };
/** A flat patch with the natural outline round (cx, cz): `inner` colour inside, a frost band feathered in to `rim` x r at the edge.
 * `wob` is the wobble (popOutline: 0.085 for the plates / rink, OUTLINE_ZONE_K for the ice zones). */
function outlinePatch(g, cx, cz, r, seed, y, inner, rimCol, rim = 0.86, n = 72, wob = 0.085) {
  const b = g.count, ring = (k, c, jag) => {
    for (let j = 0; j < n; j++) {
      const a = (j / n) * Math.PI * 2, f = k * (jag ? 1 + 0.035 * Math.sin(11 * a + seed * 7) + 0.025 * Math.sin(19 * a + seed * 3) + 0.015 * Math.sin(37 * a + seed) : 1), rr = r * popOutline(seed, a, wob) * f;
      g.pos.push(cx + Math.sin(a) * rr, y, cz - Math.cos(a) * rr); g.nrm.push(0, 1, 0); g.col.push(...c);
    }
  };
  g.pos.push(cx, y, cz); g.nrm.push(0, 1, 0); g.col.push(...inner);
  ring(rim, inner, true); ring(rim, rimCol, true); ring(1, rimCol, false);
  for (let j = 0; j < n; j++) {
    const j1 = (j + 1) % n;
    g.idx.push(b, b + 1 + j, b + 1 + j1);
    for (const ri of [1]) { const o = b + 1 + ri * n; g.idx.push(o + j, o + n + j, o + j1, o + j1, o + n + j, o + n + j1); }
  }
}
/** The clear ice patches (a natural lobed outline with a feathered frost rim) and the painted arena markings on the asphalt (as the TV's pop_terrain shader:
 * a ring round the carousel, a dashed lane at 30 m (and 46 m in the bigger arena), a double yellow edge line inside the glass). */
function iceAndMarkings(g, model) {
  for (const z of model.zones) {
    if (surf(z.surface) !== SURF.ice || z.shape !== 'disc') continue;
    outlinePatch(g, z.x, z.z, z.r, popOutlineSeed(z.x, z.z), 0.03, matCol(P.ice, MAT.ice, 0), matCol(P.frost, MAT.ice, 1), 0.86, 96, OUTLINE_ZONE_K);
  }
  if (!model.floors.some((f) => f.y === 0 && !f.liftPeriod)) return;
  const R = model.rimRadius;
  annulus(g, 0, 0, 11.45, 11.75, 0.04, col(P.paint));
  annulus(g, 0, 0, 29.88, 30.12, 0.04, col(P.paint), 1.6);
  if (R > 40) annulus(g, 0, 0, 45.88, 46.12, 0.04, col(P.paint), 1.6);
  annulus(g, 0, 0, R - 2.52, R - 2.28, 0.04, col(P.lineY));
  annulus(g, 0, 0, R - 2.87, R - 2.63, 0.04, col(P.lineY));
}
/** Vertical sides of a floor slab from y down to `base`. */
function floorSkirt(g, f, y, base, color0, code = 0) {
  if (y - base < 0.05) return;
  const color = matCol(color0, code);
  const shade = (c, k) => matCol([c[0] * k, c[1] * k, c[2] * k], code);
  const ring = (r, inward) => {
    const n = Math.max(12, Math.round(Math.PI * 2 * r / 5));
    for (let j = 0; j < n; j++) {
      const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2, A = [f.x + Math.sin(a0) * r, f.z - Math.cos(a0) * r], B = [f.x + Math.sin(a1) * r, f.z - Math.cos(a1) * r];
      const nn = inward ? [-Math.sin((a0 + a1) / 2), 0, Math.cos((a0 + a1) / 2)] : [Math.sin((a0 + a1) / 2), 0, -Math.cos((a0 + a1) / 2)];
      quad(g, [A[0], y, A[1]], [B[0], y, B[1]], [B[0], base, B[1]], [A[0], base, A[1]], nn, shade(color, 0.92 + 0.08 * (j % 2)));
    }
  };
  if (f.shape === 'rect') {
    const cs = [[-1, -1], [1, -1], [1, 1], [-1, 1]];
    for (let i = 0; i < 4; i++) {
      const [u0, v0] = cs[i], [u1, v1] = cs[(i + 1) % 4];
      const A = rectPt(f, u0 * f.hx, v0 * f.hz, y), B = rectPt(f, u1 * f.hx, v1 * f.hz, y);
      wquad(g, A, B, [B[0], base, B[2]], [A[0], base, A[2]], color);
    }
  } else if (f.shape === 'ring') { ring(f.r1, false); if (f.r0 > 0) ring(f.r0, true); } else ring(f.r, false);
}

function addRamp(g, r) {
  const s = Math.sin(r.heading), c = Math.cos(r.heading), hw = r.width / 2, n = Math.max(2, Math.round(r.length / 4));
  const pt = (v, u, y) => [r.x + v * s + u * c, y, r.z - v * c + u * s];
  const yv = (v) => r.y0 + (r.y1 - r.y0) * (v / r.length);
  for (let i = 0; i < n; i++) {
    const v0 = (r.length * i) / n, v1 = (r.length * (i + 1)) / n, cc = scol(surf(r.surface), 1 + 0.035 * (i % 2 ? 1 : -1));
    const A = pt(v0, -hw, yv(v0) + 0.02), B = pt(v0, hw, yv(v0) + 0.02), C = pt(v1, hw, yv(v1) + 0.02), D = pt(v1, -hw, yv(v1) + 0.02);
    quad(g, A, B, C, D, v3.norm(v3.cross(v3.sub(B, A), v3.sub(D, A))).map((q, k) => (k === 1 ? Math.abs(q) : q)), cc);
    for (const sg of [-1, 1]) wquad(g, pt(v0, sg * hw, yv(v0)), pt(v1, sg * hw, yv(v1)), pt(v1, sg * hw, Math.min(0, yv(v1)) - 0.5), pt(v0, sg * hw, Math.min(0, yv(v0)) - 0.5), matCol(P.deepSnow, MAT.powder));
  }
}
function addSpiral(g, sp) {
  const n = Math.max(8, Math.round(Math.abs(sp.sweep) * sp.radius / 2.5)), hw = sp.width / 2, dir = sp.sweep >= 0 ? 1 : -1;
  const pt = (f, rr, y) => { const a = sp.a0 + dir * Math.abs(sp.sweep) * f; return [sp.cx + Math.sin(a) * rr, y, sp.cz - Math.cos(a) * rr]; };
  for (let i = 0; i < n; i++) {
    const f0 = i / n, f1 = (i + 1) / n, y0 = sp.y0 + (sp.y1 - sp.y0) * f0, y1 = sp.y0 + (sp.y1 - sp.y0) * f1, cc = scol(surf(sp.surface), 1 + 0.035 * (i % 2 ? 1 : -1));
    quad(g, pt(f0, sp.radius - hw, y0 + 0.02), pt(f0, sp.radius + hw, y0 + 0.02), pt(f1, sp.radius + hw, y1 + 0.02), pt(f1, sp.radius - hw, y1 + 0.02), [0, 1, 0], cc);
    for (const sg of [-1, 1]) wquad(g, pt(f0, sp.radius + sg * hw, y0), pt(f1, sp.radius + sg * hw, y1), pt(f1, sp.radius + sg * hw, 0), pt(f0, sp.radius + sg * hw, 0), matCol(P.deepSnow, MAT.powder));
  }
}

/** A decal on the ground: rect (x z hx hz heading) at height y. */
function rectDecal(g, a, y, color) {
  const A = rectPt(a, -a.hx, -a.hz, y), B = rectPt(a, a.hx, -a.hz, y), C = rectPt(a, a.hx, a.hz, y), D = rectPt(a, -a.hx, a.hz, y);
  quad(g, A, B, C, D, [0, 1, 0], color);
}
/** Chevrons across a strip pointing along the heading (dir -1 reverses them). */
function chevrons(g, a, y, color, dir = 1) {
  const n = Math.max(2, Math.round(a.hz * 2 / 2.2));
  for (let i = 0; i < n; i++) {
    const v = -a.hz + (a.hz * 2 * (i + 0.5)) / n, tip = dir >= 0 ? 0.6 : -0.6;
    const L = rectPt(a, -a.hx * 0.8, v - tip, y), M = rectPt(a, 0, v + tip, y), R = rectPt(a, a.hx * 0.8, v - tip, y);
    const L2 = rectPt(a, -a.hx * 0.8, v - tip - 0.45 * Math.sign(tip), y), M2 = rectPt(a, 0, v + tip - 0.45 * Math.sign(tip), y), R2 = rectPt(a, a.hx * 0.8, v - tip - 0.45 * Math.sign(tip), y);
    quad(g, L, M, M2, L2, [0, 1, 0], color); quad(g, M, R, R2, M2, [0, 1, 0], color);
  }
}

/** The static world of the arena: `main` (ground, ramps, decals, rim posts) and `props` (trees, rocks, landmarks: they dissolve near the camera). */
export function buildArenaGeo(model, detail = 1) {
  const g = new Geo(), pg = new Geo(), kg = new Geo();
  const data = model.data;
  // floors (moving lifts are drawn with the elements)
  for (const f of model.floors) {
    if (f.liftPeriod > 0) continue;
    floorTop(g, model, f, f.y);
    const base = f.y > 0.6 ? 0 : f.y - 2.5;
    floorSkirt(g, f, f.y, f.support === 'bridge' ? f.y - 0.7 : base, SUPPORT_COL[f.support] || P.cliff, SUPPORT_MAT[f.support] ?? MAT.rock);
    if (f.support === 'bridge') for (const [u, v] of [[-1, -1], [1, -1], [1, 1], [-1, 1]]) { const p = rectPt(f, u * (f.hx - 0.4), v * (f.hz - 1), 0); g.box([0.8, f.y, 0.8], [p[0], f.y / 2, p[2]], matCol(P.wood, MAT.wood)); }
  }
  iceAndMarkings(g, model);
  for (const r of model.ramps) addRamp(g, r);
  for (const sp of model.spirals) addSpiral(g, sp);
  // elements that are paint or fixed furniture
  for (const rt of model.elements) {
    const e = rt.data, y = rt.y + 0.04;
    switch (e.kind) {
      case 'boostStrip': rectDecal(g, e, y, col(hex('34403A'))); chevrons(g, e, y + 0.02, col(hex('3CF06E')), e.values.dir ?? 1); break;      // green chevrons on dark asphalt
      case 'slowStrip': rectDecal(g, e, y, col(hex('9A6A3C'))); rectDecal(g, { ...e, hx: e.hx * 0.7, hz: e.hz * 0.7 }, y + 0.02, col(hex('C98A5A'))); break;
      case 'launchPad': rectDecal(g, e, y + 0.02, col(hex('FF8A1F'))); chevrons(g, { ...e, hx: e.hx * 0.7 }, y + 0.05, col(P.white), 1); break;
      case 'conveyor': rectDecal(g, e, y + 0.02, col(P.rail)); break;
      case 'trapdoor': rectDecal(g, e, y + 0.04, col(P.wood)); rectDecal(g, { ...e, hx: e.hx * 0.92, hz: 0.12 }, y + 0.06, col(P.dark)); break;
      case 'switchPlate': g.cyl(e.r, e.r, 0.2, [e.x, y + 0.1, e.z], col(P.gold), 16); g.cyl(e.r * 0.7, e.r * 0.7, 0.26, [e.x, y + 0.1, e.z], col(P.red), 16); break;
      case 'press': rectDecal(g, e, y + 0.02, col(P.rail)); break;
      case 'drum': g.cyl(e.r, e.r, 1.1, [e.x, y + 0.55, e.z], col(P.red), 16); g.cyl(e.r * 0.92, e.r * 0.92, 0.1, [e.x, y + 1.12, e.z], col(P.white), 16); break;
      case 'train': {
        // the railway, light (PopRailway.cs): a grey gravel bed with snowy shoulders, dark timber sleepers, two rails (R +- 1.55) with bright tops
        // on the ground round the ring (the element's own y is the ground at the ring's centre, the carousel deck)
        const R = rt.data.values.radius ?? 50, n = Math.round(Math.PI * 2 * R / 2.4), ns = n * 2, p = (r, a, h) => [Math.sin(a) * r, 0.04 + h, -Math.cos(a) * r];
        const crown = 2.65, foot = 3.6, top = 0.15;
        for (let j = 0; j < n; j++) {
          const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2;
          quad(g, p(R - crown, a0, top), p(R - crown, a1, top), p(R + crown, a1, top), p(R + crown, a0, top), [0, 1, 0], matCol(shade(P.ballast, j % 3 ? 1 : 0.94), MAT.gravel));
          quad(g, p(R - foot, a0, 0), p(R - foot, a1, 0), p(R - crown, a1, top), p(R - crown, a0, top), [0, 1, 0], matCol(P.ballastSnow, MAT.powder));
          quad(g, p(R + crown, a0, top), p(R + crown, a1, top), p(R + foot, a1, 0), p(R + foot, a0, 0), [0, 1, 0], matCol(P.ballastSnow, MAT.powder));
          for (const sg of [-1, 1]) quad(g, p(R + sg * 1.55 - 0.06, a0, 0.44), p(R + sg * 1.55 - 0.06, a1, 0.44), p(R + sg * 1.55 + 0.06, a1, 0.44), p(R + sg * 1.55 + 0.06, a0, 0.44), [0, 1, 0], matCol(P.railTop, MAT.rust, 1));
        }
        for (let j = 0; j < ns; j++) {
          const a = (j / ns) * Math.PI * 2, da = 0.15 / R;
          quad(g, p(R - 2.3, a - da, 0.2), p(R - 2.3, a + da, 0.2), p(R + 2.3, a + da, 0.2), p(R + 2.3, a - da, 0.2), [0, 1, 0], matCol(shade(P.sleeper, j % 5 === 2 ? 1.25 : 1), MAT.wood));
        }
        break;
      }
      default: break;
    }
  }
  // solids that stand still (the ones that move, break or open are drawn with the elements)
  for (const s of model.solids) {
    if (s.spin !== 0 || s.breakable || s._gi >= 0) continue;
    addSolid(kg, model, s, false);
  }
  // the rim: open snow fields beyond it (the plain and the sky are drawn round the camera), a low frosted curb drawn translucent
  const hg = new Geo();
  addLandmarks(kg, model, data, hg);
  addDressing(pg, model, data, detail);
  addDecor(kg, model);
  // props: what stays procedural on every level (knolls, drifts); kit: what the textured scenery (popscenery.js) replaces; house: the hill-top
  // gingerbread house (its own glb, MODEL_SPECS hillHouse, where full models are drawn)
  return { main: g, props: pg, kit: kg, house: hg };
}

function addSolid(g, model, s, withCol) {
  const y0 = s.y0, h = Math.max(0.2, s.y1 - s.y0), c = withCol ?? 0;
  void c;
  const color = s.breakable ? col(hex('FF9F43')) : s.id === 'tree' ? col(P.trunk) : s.id.startsWith('browBoulder') || s.id.startsWith('ridge') ? col(P.rock) : s.id.startsWith('mz') ? col(P.ginger) : col(P.red);
  if (s.shape === 'rect') g.box([s.hx * 2, h, s.hz * 2], [s.x, y0 + h / 2, s.z], color, [0, -s.heading / DEG, 0]);
  else g.cyl(s.r, s.r, h, [s.x, y0 + h / 2, s.z], color, 12);
  if (s.id.startsWith('mz') && s.shape === 'rect') g.box([s.hx * 2 + 0.1, 0.4, s.hz * 2 + 0.1], [s.x, y0 + h + 0.2, s.z], col(P.white), [0, -s.heading / DEG, 0]);
}

function tree(g, x, y, z, s, snow = true) {
  g.cyl(0.25 * s, 0.3 * s, 1.4 * s, [x, y + 0.7 * s, z], col(P.trunk), 6);
  g.cyl(0.05, 1.7 * s, 2.6 * s, [x, y + 2.6 * s, z], col(P.pine), 8);
  g.cyl(0.05, 1.2 * s, 1.8 * s, [x, y + 4.0 * s, z], col(P.pine2), 8);
  if (snow) g.cyl(0.04, 0.6 * s, 0.9 * s, [x, y + 5.0 * s, z], col(P.white), 8);
}
function addLandmarks(kitG, model, data, hg = kitG) {
  for (const l of data.landmarks || []) {
    if ((l.minPlayers ?? 1) > model.players) continue;
    const g = kitG;
    switch (l.kind) {
      case 'christmasTree': {                    // the big tree at the middle: tiers over the trunk solid, a star on top
        const h = l.height || 24, top = h;
        for (let i = 0; i < 5; i++) { const y = 6 + i * ((top - 8) / 5), r = 8.5 - i * 1.5; g.cyl(0.1, r, 4.2, [l.x ?? 0, y + 2, l.z ?? 0], col(i % 2 ? P.pine2 : P.pine), 14); g.cyl(0.1, r * 0.7, 0.8, [l.x ?? 0, y + 0.4, l.z ?? 0], col(P.white), 14); }
        g.sphere(1.1, [l.x ?? 0, top + 0.6, l.z ?? 0], col(P.gold), [1, 1, 1], 8);
        for (let i = 0; i < 14; i++) { const a = i * 2.4, y = 7 + (i % 7) * 2.2, r = 7 - (i % 7) * 0.9; g.sphere(0.42, [Math.sin(a) * r, y, -Math.cos(a) * r], col(i % 2 ? P.red : P.gold), [1, 1, 1], 6); }
        break;
      }
      case 'gingerbreadHouse': {
        // the house built into the hill crest (the TV's pop_hill_house): its roof is the drivable summit disc, its walls stand round it in
        // the summit block (r 5.8..6.5) down to the plateau. Its own mesh (hg): the view draws the glb (MODEL_SPECS hillHouse) in its place.
        const sum = model.floors.find((f) => f.id === 'hillSummit');
        if (!sum) break;
        const x = l.x ?? 0, z = l.z ?? 0, y0 = l.y ?? 0, top = sum.y, h = top - y0;
        hg.cyl(6.35, 6.35, h + 0.6, [x, y0 + (h - 0.6) / 2, z], col(P.ginger), 12);
        hg.cyl(6.42, 6.42, 0.05, [x, top + 0.02, z], col(P.ginger), 24);
        hg.cyl(6.5, 6.5, 0.28, [x, top - 0.1, z], col(P.white), 24);
        hg.box([1.5, 2.3, 0.3], [x, y0 + 1.6 + 1.15, z + 6.3], col(P.wood));
        for (let i = 0; i < 10; i++) { const a = (i + 0.5) / 10 * Math.PI * 2; hg.box([1.0, 0.9, 0.2], [x + Math.sin(a) * 6.4, top - 1.1, z - Math.cos(a) * 6.4], col(hex('FFB45A')), [0, -a / DEG, 0]); }
        break;
      }
      case 'trainTunnel': {
        // a stone portal over the track: a jamb either side of the bed, a lintel well above the train (the bore stays open)
        const x = l.x ?? 0, z = l.z ?? 0, d = Math.hypot(x, z) || 1, ox = x / d, oz = z / d, tx = -oz, tz = ox, jh = 6.6;
        for (const sd of [-1, 1]) for (const al of [-0.9, 0.9]) g.box([1.8, jh, 1.8], [x + ox * sd * 4.7 + tx * al, jh / 2, z + oz * sd * 4.7 + tz * al], col(P.rock));
        for (let k = -2; k <= 2; k++) for (const al of [-0.9, 0.9]) g.box([2.3, 1.6, 1.8], [x + ox * k * 2.25 + tx * al, jh + 0.8, z + oz * k * 2.25 + tz * al], col(shade(P.rock, 0.92)));
        g.box([11.4, 0.4, 3.8], [x, jh + 1.8, z], col(P.white), [0, Math.atan2(-oz, ox) / DEG, 0]);
        break;
      }
      case 'elfWorkshop': {
        const x = l.x ?? 0, z = l.z ?? 0, hh = l.height || 12;
        g.box([12, hh, 16], [x, hh / 2, z], col(P.red), [0, -(l.heading ?? 0) / DEG, 0]); g.box([13, 1.2, 17], [x, hh + 0.6, z], col(P.white), [0, -(l.heading ?? 0) / DEG, 0]);
        g.cyl(1, 1.4, 6, [x + 3, hh + 3.6, z - 3], col(P.rock), 8);
        break;
      }
      default: break;
    }
  }
}

function addDressing(g, model, data, detail) {
  let seed = 11;
  const rnd = () => (seed = (seed * 1664525 + 1013904223) >>> 0) / 4294967296;
  const find = (id) => model.floors.find((f) => f.id === id) || model.zones.find((z) => z.id === id);
  const yAt = (x, z) => { const q = model.groundAt(x, z, 60, null); return q.has ? q.y : null; };
  // the toy train's loop (radius, width) stays clear: 3 m each side of the bed plus the prop's own reach
  const train = model.elements.find((e) => e.kind === 'train'), trainR = train ? (train.data.values?.radius ?? 58) : 0, trainHw = train ? (train.data.values?.width ?? 5) / 2 + 0.4 : 0;
  const nearTrack = (x, z, pad) => !!train && Math.abs(Math.hypot(x, z) - trainR) < trainHw + 3 + pad;
  const scatter = (area, count, fn, reach = 1.6) => {
    const [x0, z0, x1, z1] = bounds(area);
    for (let n = 0, tries = 0; n < count && tries < count * 8; tries++) {
      const x = x0 + rnd() * (x1 - x0), z = z0 + rnd() * (z1 - z0);
      if (!contains(area, x, z, -1.5) || Math.hypot(x, z) < 6) continue;
      const y = yAt(x, z); if (y == null) continue;
      if (model.solids.some((s) => contains(s, x, z, 2.5)) || model.elements.some((e) => e.kind !== 'icePlate' && Math.hypot(e.x - x, e.z - z) < 6)) continue;
      if (nearTrack(x, z, reach)) continue;
      fn(x, y, z); n++;
    }
  };
  const areaOf = (a) => { const [x0, z0, x1, z1] = bounds(a); return a.shape === 'ring' ? Math.PI * (a.r1 * a.r1 - a.r0 * a.r0) : a.shape === 'rect' ? a.hx * a.hz * 4 : Math.min((x1 - x0) * (z1 - z0), Math.PI * a.r * a.r); };
  const dens = detail === 0 ? 0.6 : 1;
  for (const d of data.dressing || []) {
    if (d.on === 'rim') {
      if (d.kind === 'snowDrifts') { const R = model.rimRadius, n = Math.round(Math.PI * 2 * R / 6 * d.density * dens); for (let i = 0; i < n; i++) { const a = (i / n) * Math.PI * 2 + rnd() * 0.05, r = R - 1.6 + rnd() * 0.8; if (nearTrack(Math.sin(a) * r, -Math.cos(a) * r, 4.5)) continue; g.sphere(1.5 + rnd() * 1.2, [Math.sin(a) * r, 0.2, -Math.cos(a) * r], matCol(P.white, MAT.powder), [1.6, 0.55, 1], 6); } }
      continue;
    }
    const area = find(d.on); if (!area || (area.minPlayers ?? 1) > model.players) continue;
    const n = Math.min(70, Math.round(areaOf(area) * d.density / 260 * dens)), hmin = d.heightMin || 2, hmax = d.heightMax || 5;
    switch (d.kind) {
      case 'snowKnolls': scatter(area, Math.round(n * 0.7), (x, y, z) => g.sphere(2 + rnd() * 3, [x, y - 0.3, z], matCol(P.white, MAT.powder), [1.5, (hmin + rnd() * (hmax - hmin)) / 3.5, 1.2], 7), 7.5); break;
      case 'frozenWaterfall': { const a = area, hh = 4.5; g.box([a.hx * 1.4, hh + 1, 0.9], [a.x, a.y ?? 4.5, a.z - a.hz - 0.6], matCol(P.ice, MAT.ice, 0.35)); void hh; break; }
      default: break;
    }
  }
}

/** The dressing the sim places and collides with (model.decor, PopDecor.cs; the TV draws the same list): firs, pines and the decorated pond trees
 *  (trunk over the collider), boulders, gift stacks, snowmen and the rim houses. */
function addDecor(g, model) {
  for (const d of model.decor) {
    const { x, y, z } = d, rot = [0, d.yaw / DEG, 0], h = d.top - d.y;
    switch (d.kind) {
      case 'fir': case 'pine': case 'candyCane': {
        const tall = d.kind === 'fir' ? 8.4 * d.s : d.kind === 'pine' ? 5.4 * d.s : 3.4 * d.s;
        tree(g, x, y, z, tall / 5.45);
        if (d.kind === 'candyCane') for (let i = 0; i < 4; i++) { const a = d.yaw + i * 1.6; g.sphere(0.16, [x + Math.sin(a) * 0.7, y + 1.6 + i * 0.4, z - Math.cos(a) * 0.7], col(i % 2 ? P.red : P.white), [1, 1, 1], 5); }
        break;
      }
      case 'boulder': { const rr = (d.hx + d.hz) * 0.5 / 0.8; g.sphere(1, [x, y + h * 0.35, z], col(P.rock), [rr, h * 0.65, rr], 7); break; }
      case 'giftStack': g.box([d.hx * 2, h * 0.6, d.hz * 2], [x, y + h * 0.3, z], col(P.red), rot); g.box([d.hx * 1.3, h * 0.4, d.hz * 1.3], [x, y + h * 0.8, z], col(P.gold), [0, d.yaw / DEG + 30, 0]); break;
      case 'snowman': { const s = d.s; g.sphere(0.84 * s, [x, y + 0.78 * s, z], col(P.white), [1, 1, 1], 8); g.sphere(0.6 * s, [x, y + 1.86 * s, z], col(P.white), [1, 1, 1], 8); g.sphere(0.43 * s, [x, y + 2.62 * s, z], col(P.white), [1, 1, 1], 8); break; }
      case 'cottage': case 'bakery': {
        const wall = h * 0.6;
        g.box([d.hx * 2, wall, d.hz * 2], [x, y + wall / 2, z], col(d.kind === 'bakery' ? P.ginger : P.wood), rot);
        g.box([d.hx * 2.1, 0.5, d.hz * 2.1], [x, y + wall + 0.25, z], col(P.white), rot);
        g.cyl(0.05, Math.max(d.hx, d.hz) * 1.05, h - wall - 0.5, [x, y + wall + 0.5 + (h - wall - 0.5) / 2, z], col(P.red), 4, [0, d.yaw / DEG + 45, 0]);
        break;
      }
      default: break;
    }
  }
}

// ---------------------------------------------------------------- unit meshes and kart pieces
function unitMeshes(gl) {
  const mk = (g) => { const m = geoMesh(gl, g); m.vc = g.count; return m; };
  const u = {};
  u.box = mk(new Geo().box([1, 1, 1], [0, 0, 0], [1, 1, 1, T1]));
  u.cyl = mk(new Geo().cyl(1, 1, 1, [0, 0, 0], [1, 1, 1, T1], 16));
  u.cone = mk(new Geo().cyl(0.0, 1, 1, [0, 0, 0], [1, 1, 1, T1], 12));
  u.sphere = mk(new Geo().sphere(1, [0, 0, 0], [1, 1, 1, T1], [1, 1, 1], 12));
  // the carousel: a disc with spokes and bauble studs (radius 1, drawn scaled)
  const d = new Geo();
  d.cyl(1, 1, 0.1, [0, 0.05, 0], [1, 1, 1, T1], 20);
  for (let i = 0; i < 6; i++) { const a = (i * Math.PI) / 3; d.box([0.12, 0.08, 0.98], [Math.sin(a) * 0.5, 0.14, -Math.cos(a) * 0.5], i % 2 ? col(P.red) : col(P.white), [0, -a / DEG, 0]); }
  d.cyl(0.14, 0.14, 0.2, [0, 0.15, 0], col(P.gold), 10);
  u.disc = mk(d);
  // a press plunger (unit footprint 1 x 1, 1 tall) with warning stripes
  const pl = new Geo(); pl.box([1, 1, 1], [0, 0, 0], col(P.steel)); pl.box([1.02, 0.18, 1.02], [0, -0.38, 0], col(P.red)); u.plunger = mk(pl);
  // a gift
  u.gift = mk(giftGeo());
  // an item box (as Rally's) a bit smaller
  const ib = new Geo(); ib.box([1.3, 1.3, 1.3], [0, 0, 0], col(P.pink)); ib.box([0.28, 1.34, 1.34], [0, 0, 0], col(P.gold)); ib.box([1.34, 1.34, 0.28], [0, 0, 0], col(P.gold)); u.itemBox = mk(ib);
  // a candy pole: red and white stripes (unit radius 1, height 1)
  const pole = new Geo(); for (let i = 0; i < 6; i++) pole.cyl(1, 1, 1 / 6, [0, -0.5 + (i + 0.5) / 6, 0], i % 2 ? col(P.white) : col(P.red), 10); u.pole = mk(pole);
  // balloons: n = 1..5 on strings above the kart (the colour alternates between the slot's two colours)
  const SPOTS = [[0, 3.0, 0.2], [-0.62, 2.7, 0.3], [0.62, 2.7, 0.3], [0, 2.5, -0.55], [0, 3.55, 0.85]];
  u.balloons = [null];
  for (let n = 1; n <= 5; n++) {
    const bg = new Geo();
    for (let i = 0; i < n; i++) {
      const [bx, by, bz] = SPOTS[i];
      bg.sphere(0.46, [bx, by, bz], [1, 1, 1, i % 2 ? T2 : T1], [1, 1.22, 1], 8);
      bg.box([0.035, by - 0.35 - 1.0, 0.035], [bx * 0.5, (by - 0.35 + 1.0) / 2, bz * 0.5 + 0.1], col(P.white));
      bg.box([0.12, 0.1, 0.12], [bx, by - 0.5, bz], [1, 1, 1, i % 2 ? T2 : T1]);
    }
    u.balloons.push(mk(bg));
  }
  // a gremlin: a small green imp (drawn instead of the kart)
  const gr = new Geo(); gr.sphere(0.55, [0, 0.7, 0], col(hex('6BCB3A')), [1, 0.9, 1], 8); gr.sphere(0.3, [0, 1.35, -0.2], col(hex('7FE04A')), [1, 1, 1], 8);
  gr.cyl(0.0, 0.16, 0.5, [-0.34, 1.65, -0.2], col(hex('6BCB3A')), 5, [0, 0, 25]); gr.cyl(0.0, 0.16, 0.5, [0.34, 1.65, -0.2], col(hex('6BCB3A')), 5, [0, 0, -25]);
  gr.sphere(0.07, [-0.12, 1.4, -0.45], col(P.red), [1, 1, 1], 4); gr.sphere(0.07, [0.12, 1.4, -0.45], col(P.red), [1, 1, 1], 4);
  u.gremlin = mk(gr);
  const sh = new Geo(); sh.pos.push(-1, 0, -1.8, 1, 0, -1.8, 1, 0, 1.8, -1, 0, 1.8); sh.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0); sh.col.push(...Array(16).fill(0)); sh.idx.push(0, 2, 1, 0, 3, 2);
  u.shadow = mk(sh);
  u.flame = mk(new Geo().cyl(0.02, 0.35, 1.6, [0, 0, 0], [1, 1, 1, T1], 8, [90, 0, 0]));
  u.spark = mk(new Geo().box([0.14, 0.14, 0.14], [0, 0, 0], [1, 1, 1, T1]));
  // status pieces (as the TV's PopKartRig): the mirror star, a heart (group hug), a mistletoe sprig (magnet)
  u.star = mk(starGeo());
  const heart = new Geo(); heart.sphere(0.3, [-0.2, 0.08, 0], [1, 1, 1, T1], [1, 1, 0.6], 8); heart.sphere(0.3, [0.2, 0.08, 0], [1, 1, 1, T1], [1, 1, 0.6], 8);
  heart.box([0.42, 0.42, 0.3], [0, -0.16, 0], [1, 1, 1, T1], [0, 0, 45]); u.heart = mk(heart);
  u.mistletoe = mk(mistletoeGeo());
  // items in play, shaped and coloured as the TV's PopProjectiles (facing -z; itemgeo.js, shared with Jingle Rally's phone view)
  u.robin = mk(robinGeo());
  u.wing = mk(robinWingGeo());
  const cake = new Geo();  // a fruitcake wheel (axis along x so it rolls by pitch): dark crumb, cream icing on the faces, cherries
  cake.cyl(0.8, 0.8, 0.7, [0, 0, 0], col(hex('6A3A22')), 16, [0, 0, 90]);
  cake.cyl(0.7, 0.7, 0.74, [0, 0, 0], col(hex('F3E6C8')), 16, [0, 0, 90]);
  for (let i = 0; i < 6; i++) { const a = (i * Math.PI) / 3; cake.sphere(0.09, [0.38, Math.sin(a) * 0.45, Math.cos(a) * 0.45], col(P.red), [1, 1, 1], 5); cake.sphere(0.09, [-0.38, Math.sin(a + 0.5) * 0.45, Math.cos(a + 0.5) * 0.45], col(hex('3E8E3A')), [1, 1, 1], 5); }
  u.fruitcake = mk(cake);
  u.bow = mk(bowGeo());
  u.jack = mk(jackGeo());               // a jack-in-the-box: blue box with gold trim, a crank on the side
  u.jackHead = mk(jackHeadGeo());
  u.eggnog = mk(eggnogGeo());
  u.eggnogPuddle = mk(eggnogGeo(false)); u.eggnogBottle = mk(eggnogBottleGeo());
  // an ice plate (unit radius, as the TV's PopElementsScene plate: the natural outline of seed PLATE_SEED, 0.24 thick, a glossy top) and the rink item
  const ip = ipGeo();
  u.icePlate = mk(ip);
  const rk = new Geo(); outlinePatch(rk, 0, 0, 1, RINK_SEED, 0, col(hex('A9DDF6')), col(hex('EAF4FB')), 0.9); u.rink = mk(rk);
  return u;
}

function ipGeo() {
  const ip = new Geo(), ipn = 48;
  for (let j = 0; j < ipn; j++) {
    const a0 = (j / ipn) * Math.PI * 2, a1 = ((j + 1) / ipn) * Math.PI * 2, r0 = popOutline(PLATE_SEED, a0), r1 = popOutline(PLATE_SEED, a1);
    const P0 = [Math.sin(a0) * r0, -Math.cos(a0) * r0], P1 = [Math.sin(a1) * r1, -Math.cos(a1) * r1], top = [1, 1, 1, T1], side = col(hex('B9E6F7'));
    ip.pos.push(0, 0.12, 0, P0[0], 0.12, P0[1], P1[0], 0.12, P1[1]); ip.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0); ip.col.push(...top, ...top, ...top);
    let b = ip.count - 3; ip.idx.push(b, b + 1, b + 2);
    const nx = Math.sin((a0 + a1) / 2), nz = -Math.cos((a0 + a1) / 2);
    ip.pos.push(P0[0], 0.12, P0[1], P1[0], 0.12, P1[1], P1[0] * 0.97, -0.12, P1[1] * 0.97, P0[0] * 0.97, -0.12, P0[1] * 0.97);
    for (let k = 0; k < 4; k++) { ip.nrm.push(nx, 0.3, nz); ip.col.push(...side); }
    b = ip.count - 4; ip.idx.push(b, b + 1, b + 2, b, b + 2, b + 3);
  }
  return ip;
}
// the ice plate's and the rink's outline seeds and a plate's heading (PopElementsScene.PlateSeed / PlateYaw, PopProjectiles.RinkSeed)
const PLATE_SEED = 7.3, RINK_SEED = 3.1;
const plateYaw = (x, z) => { const s = popOutlineSeed(x, z); return (s - Math.floor(s)) * Math.PI * 2; };
/** A flat ring (radius a..b, y 0) with n segments: the cocoa flood and its edge. */
function ringGeo(a, b, n = 72) {
  const g = new Geo();
  for (let j = 0; j < n; j++) {
    const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2, p = (r, an) => [Math.sin(an) * r, 0, -Math.cos(an) * r];
    quad(g, p(a, a0), p(a, a1), p(b, a1), p(b, a0), [0, 1, 0], [1, 1, 1, T1]);
  }
  return g;
}
function wallGeo(r, h, n = 72) {
  const g = new Geo();
  for (let j = 0; j < n; j++) {
    const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2, p = (an, y) => [Math.sin(an) * r, y, -Math.cos(an) * r];
    quad(g, p(a0, 0), p(a1, 0), p(a1, h), p(a0, h), [Math.sin((a0 + a1) / 2), 0, -Math.cos((a0 + a1) / 2)], [1, 1, 1, T1]);
  }
  return g;
}

// ---------------------------------------------------------------- the sky and the far landscape (as the TV's pop_winter_sky and PopBackdrop)
// Late afternoon: the low sun in the west-north-west (azimuth from -Z toward +X), the village on a rise north-west of the hill.
const SUN_AZ = Math.atan2(-0.83, 0.49), VILLAGE_AZ = -0.62;
const SKY0 = { zenith: hex('6F90C9'), upper: hex('A9BEE0'), horizon: hex('F0E4E0'), glow: hex('FFD2A6'), haze: hex('DCE4F0'),
  peaks: hex('B4C2DC'), peakSnow: hex('E4EAF4'), foot: hex('8C9DB8'), firs: hex('6E8197'), roof: hex('7A6A72'), window: hex('FFC46B') };
const mix3 = (a, b, k) => [a[0] + (b[0] - a[0]) * k, a[1] + (b[1] - a[1]) * k, a[2] + (b[2] - a[2]) * k, 1];
const hash1 = (n) => { const x = Math.sin(n * 127.1 + 311.7) * 43758.5453; return x - Math.floor(x); };
const vnoise1 = (x) => { const i = Math.floor(x), f = x - i, u = f * f * (3 - 2 * f); return hash1(i) * (1 - u) + hash1(i + 1) * u; };
/**
 * A sky dome of radius `rs` round the camera (drawn first, unlit and unfogged): the gradient from the warm horizon to the blue zenith with
 * the sun's glow low in the west, a hazy far range of snowy peaks, a darker forested ridge in front and the village's roofs with lit windows.
 */
function skyGeo(rs, pal = null) {
  const SKY = pal ? { ...SKY0, ...pal } : SKY0, bands = !pal;
  const g = new Geo(), n = 96;
  const elev = [-0.35, -0.02, 0.03, 0.09, 0.2, 0.42, 0.8, 1.45];
  const at = (a, e, r = rs) => [Math.sin(a) * Math.cos(e) * r, Math.sin(e) * r, -Math.cos(a) * Math.cos(e) * r];
  const skyCol = (a, e) => {
    let c = e <= 0 ? SKY.haze : e < 0.2 ? mix3(SKY.horizon, SKY.upper, e / 0.2) : mix3(SKY.upper, SKY.zenith, Math.min(1, (e - 0.2) / 0.9));
    const toward = Math.max(0, Math.cos(a - SUN_AZ)) ** 3, low = Math.max(0, 1 - Math.max(0, e) / 0.3);
    return mix3(c, SKY.glow, toward * low * 0.7);
  };
  for (let j = 0; j < n; j++) {
    const a0 = (j / n) * Math.PI * 2, a1 = ((j + 1) / n) * Math.PI * 2;
    for (let i = 0; i + 1 < elev.length; i++) {
      const e0 = elev[i], e1 = elev[i + 1], c0 = skyCol((a0 + a1) / 2, e0), c1 = skyCol((a0 + a1) / 2, e1);
      const base = g.count;
      for (const [p, c] of [[at(a0, e0), c0], [at(a1, e0), c0], [at(a1, e1), c1], [at(a0, e1), c1]]) { g.pos.push(...p); g.nrm.push(0, 1, 0); g.col.push(c[0], c[1], c[2], 1); }
      g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
    }
  }
  // silhouettes: (radius, base colour, top colour, height in radians at azimuth a)
  const band = (r, cLo, cHi, h, m = 192) => {
    for (let j = 0; j < m; j++) {
      const a0 = (j / m) * Math.PI * 2, a1 = ((j + 1) / m) * Math.PI * 2, h0 = h(a0), h1 = h(a1), base = g.count;
      for (const [p, c] of [[at(a0, -0.04, r), cLo], [at(a1, -0.04, r), cLo], [at(a1, h1, r), cHi], [at(a0, h0, r), cHi]]) { g.pos.push(...p); g.nrm.push(0, 1, 0); g.col.push(c[0], c[1], c[2], 1); }
      g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
    }
  };
  if (!bands) return g;          // the textured levels: the panorama band (popscenery.js createBackdrop) stands in for the silhouettes
  const ridge = (a) => { const v = vnoise1(a * 5 + 3) * 0.6 + vnoise1(a * 13 + 7) * 0.3 + vnoise1(a * 31) * 0.1; return 1 - Math.abs(v * 2 - 1); };
  // high peaks, taller in the north (behind the hill), snow-capped, fading into the haze
  band(rs * 0.97, mix3(SKY.peaks, SKY.haze, 0.4), SKY.peakSnow, (a) => (0.035 + 0.11 * ridge(a) ** 2 * (0.65 + 0.35 * Math.cos(a - 0.35))), 288);
  // forested foothills: rounded, darker, a fir-tooth edge
  band(rs * 0.94, SKY.foot, SKY.firs, (a) => 0.018 + 0.03 * vnoise1(a * 8 + 1) + 0.006 * Math.abs(Math.sin(a * 140)), 288);
  // the village: a handful of roofs on the rise, a lit window in each
  for (let k = 0; k < 9; k++) {
    const a = VILLAGE_AZ + (k - 4) * 0.022 + 0.006 * hash1(k), w = 0.008 + 0.004 * hash1(k + 9), h = 0.03 + 0.008 * hash1(k + 3), r = rs * 0.9;
    const base = g.count, c = SKY.roof;
    for (const p of [at(a - w, 0.0, r), at(a + w, 0.0, r), at(a + w, h, r), at(a, h + w * 0.9, r), at(a - w, h, r)]) { g.pos.push(...p); g.nrm.push(0, 1, 0); g.col.push(c[0], c[1], c[2], 1); }
    g.idx.push(base, base + 1, base + 2, base, base + 2, base + 4, base + 4, base + 2, base + 3);
    const wb = g.count, ww = w * 0.3, wc = SKY.window;
    for (const p of [at(a - ww, h * 0.3, r * 0.995), at(a + ww, h * 0.3, r * 0.995), at(a + ww, h * 0.65, r * 0.995), at(a - ww, h * 0.65, r * 0.995)]) { g.pos.push(...p); g.nrm.push(0, 1, 0); g.col.push(wc[0], wc[1], wc[2], 1); }
    g.idx.push(wb, wb + 1, wb + 2, wb, wb + 2, wb + 3);
  }
  return g;
}

// ---------------------------------------------------------------- the view
const SLOT_FIRST = 1;
export function createPop3D(opts) {
  const { model, dyn } = opts;
  const canvas = document.createElement('canvas');
  canvas.className = 'ra3d';
  const ctxOpts = { antialias: !isIOSDevice(), alpha: false, depth: true, stencil: false, powerPreference: 'low-power', preserveDrawingBuffer: !!globalThis.__peShots };
  const gl = canvas.getContext('webgl2', ctxOpts) || canvas.getContext('webgl', ctxOpts);
  if (!gl) throw new Error('no WebGL');
  const prog = compile(gl, VS, FS);
  const U = prog.u;
  let detail = opts.detail ?? 1;
  const mk = (g) => { const m = geoMesh(gl, g); m.vc = g.count; return m; };
  const built = buildArenaGeo(model, detail);
  const meshes = { track: chunkGeo(gl, built.main, POP_CELL), props: chunkGeo(gl, built.props, POP_CELL), u: unitMeshes(gl), kart: [], wheel: mk(buildWheelGeo()), rimWall: mk(wallGeo(model.rimRadius, model.rim.height || 14)), flood: new Map(),
    sleigh: mk(buildSleighGeo()), pair: mk(buildDeerPairGeo()), rudolph: mk(buildRudolphGeo()), strap: mk(buildStrapGeo()), gift: mk(buildGiftGeo()), chute: mk(buildChuteGeo()) };
  for (let i = 0; i < CAR_LOOK.length; i++) meshes.kart.push(mk(buildKartGeo(i)));
  // the gingerbread house in the hill crest: the TV's glb (MODEL_SPECS hillHouse) where full models are drawn, else its light mesh
  const houseLm = built.house.count > 0 ? (model.data.landmarks || []).find((l) => l.kind === 'gingerbreadHouse') : null;
  const houseAt = houseLm ? [houseLm.x ?? 0, houseLm.y ?? 0, houseLm.z ?? 0] : null;
  if (houseAt) meshes.house = mk(built.house);
  const groundG = new Geo(); groundG.box([4000, 1, 4000], [0, -0.5, 0], col(P.ground)); meshes.ground = mk(groundG);
  // the snow fields beyond the rim (out past the fog) and the low frosted curb that marks the rim
  const plainG = new Geo(); annulus(plainG, 0, 0, model.rimRadius, model.rimRadius + 260, -0.03, matCol(P.deepSnow, MAT.powder)); meshes.plain = mk(plainG);
  meshes.rimCurb = mk(wallGeo(model.rimRadius, 1.2));
  const wheels = new WheelTracker(), spray = new SnowSpray(gl, opts.sprayMax ?? 160), shadows = new SoftShadows(gl);
  // the latex balloons (popballoons.js) where the full models are drawn (WebGL2), Standard and High; Low and Basic keep the light faceted bunch
  let latex = null;
  // the TV's textured glb models on capable phones (models3d.js / gpucaps.js); null: the light meshes above only
  const full = opts.models === 'light' ? null : createFullModels(gl, { game: 'pop', mode: opts.models, decision: opts.decision, onDemote: () => { lowerDpr(); if (opts.onDemote) opts.onDemote(); }, onSlow: opts.onSlow });
  if (full) { try { latex = createPopBalloons(gl); } catch (e) { console.warn('pop balloons', e); } }
  // the TV's textured Pop item / guard models (models3d MODEL_SPECS pop*) where this phone draws full models; false: draw the light mesh
  const fit = (key, pos, yaw, pitch, scale, o) => !!full && full.fit(key, pos, yaw, pitch, scale, o);
  const JACK_HIDE = new Set(['Head']);
  const POP_JACK_TRAVEL = 0.85;                  // PopProjectiles.JackHeadTravel: how far the clown sinks into the box when hidden
  const popPhase = (p) => ((((p.o | 0) * 2.399) % 6.283) + 6.283) % 6.283;     // a steady phase per item (the TV's random one per slot)
  // astra's effect art (popart.js) on every level that draws the full models: debris sprites for the hits and uses, textured ground decals
  // (talent marks, pull ring, item-box glow, the ice rink); Basic keeps the light shapes
  const debris = full ? new PopDebris(gl, opts.weak || full.lite ? 140 : 220) : null;
  const decals = full ? new PopDecals(gl) : null;
  const art = () => !!debris && debris.ready;
  /** After a popart.js draw: our program back, and every attribute it may have left on is re-checked by the next bind. */
  const ourProg = () => { gl.useProgram(prog.p); enabled = new Set([0, 1, 2, 3, 4, 5, 6]); };
  const decal = (key, x, y, z, half, spin, alpha, mode = 0) => { if (!decals || !decals.draw(key, x, y, z, half, spin, alpha, mode)) return false; ourProg(); return true; };
  const avatarOf = opts.avatarOf || (() => null);          // player id (-1: this phone's player) -> avatar id
  const santaTeam = full && { ready: () => full.has('sleigh'), scale: full.scaleOf('sleigh'), draw: (team) => full.fitTeam('sleigh', team) };
  if (full) { meshes.driver = mk(buildDriverGeo()); full.prefetch(['itemBox']); }
  // the textured scenery on every level that draws the full models (popscenery.js: astra's phone kit, the CC0 ground maps, the panorama band);
  // Basic and the first seconds keep the light meshes. The level is the one the view starts on (a later demotion keeps the scenery).
  const level = full ? (full.lite ? 'low' : full.decision.tex === 1024 ? 'high' : 'standard') : null;
  const slog = opts.log || ((m) => console.info('[pop scenery]', m));
  const textured = !!full && opts.scenery !== false;
  // ?nosc=ground,band,kit leaves a part out (comparisons and debugging)
  const nosc = typeof location !== 'undefined' ? (new URLSearchParams(location.search).get('nosc') || '') : '';
  const scenery = textured && !nosc.includes('kit') ? createPopScenery(gl, model, { level, log: slog, ground: (x, z, y) => { const g = model.groundAt(x, z, (y ?? 0) + 30, null); return g.has ? g.y : 0; } }) : null;
  const groundPass = textured && !nosc.includes('ground') ? createGroundPass(gl, { size: level === 'high' ? 512 : 256, lite: level === 'low', rimRadius: model.rimRadius, log: slog }) : null;
  const backdrop = textured && !nosc.includes('band') ? createBackdrop(gl, { level, log: slog }) : null;
  meshes.kitProps = chunkGeo(gl, built.kit, POP_CELL);
  // a shattered plate's crack network (PopIceShapes.Cracks), on every level
  meshes.cracks = mk(plateCracksGeo(new Geo(), popOutline, PLATE_SEED));
  if (textured) {
    // the ice plates in the ground materials: a clear top with a frosted lip, and once shattered frosted all over
    const plate = (topPrm, rimPrm) => { const g = ipGeo(); for (let v = 0; v < g.count; v++) { const top = g.nrm[v * 3 + 1] > 0.99, centre = Math.hypot(g.pos[v * 3], g.pos[v * 3 + 2]) < 0.01; const c = matCol(top ? P.ice : hex('B9E6F7'), MAT.ice, top ? (centre ? topPrm : rimPrm) : 1); g.col.splice(v * 4, 4, ...c); } return mk(g); };
    meshes.icePlateTex = plate(0, 0.55); meshes.icePlateBroken = plate(0.8, 1);
  }
  if (gl.isContextLost()) throw new Error('context lost');

  let enabled = new Set();
  const seen = { draws: 0, verts: 0, tris: 0, chunks: 0, dyn: 0 };
  function bind(m) {
    const now = new Set();
    for (const a of m.attrs) { gl.bindBuffer(gl.ARRAY_BUFFER, a.buf); gl.enableVertexAttribArray(a.loc); gl.vertexAttribPointer(a.loc, a.size, a.type, !!a.norm, a.stride || 0, a.off || 0); now.add(a.loc); }
    for (const l of enabled) if (!now.has(l)) gl.disableVertexAttribArray(l);
    enabled = now;
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, m.ib);
  }
  const draw = (m) => { bind(m); gl.drawElements(gl.TRIANGLES, m.count, m.type, 0); seen.draws++; };
  const drawDyn = (m) => { draw(m); seen.dyn++; seen.verts += m.vc || 0; seen.tris += m.count / 3; };

  const FOG = hex('DCE4F0');
  const LIGHT = v3.norm([0.45, 0.85, 0.35]);
  const fogFar = opts.fogFar || ([120, 150, 190][detail] ?? 150);         // opts.fogFar: the TV view's far levels (tv/gfx.js)
  const noCull = opts.noCull ?? (typeof location !== 'undefined' && /[?&]nocull\b/.test(location.search));
  const planes = new Float32Array(24);
  const ident = mIdent(), VP = new Float32Array(16), view = new Float32Array(16), proj = new Float32Array(16), model4 = new Float32Array(16);
  const camPos = [0, 5, 10];
  let gframe = null;            // this frame's lighting for the glb renderer and the textured ground
  const cam = { yaw: 0, y: 0, init: false, fov: 64 * DEG, dist: 6.6 };
  const tags = [];
  const inflateT = new Map();             // a rival's spare balloon: when it started to blow up (the wire has only the bit)
  let W = 0, H = 0, dprCap = opts.dprCap || (opts.weak || (full && full.lite) ? LOW_DPR : 2), res = 1, destroyed = false, lost = false, sweepT = 0;
  const perf = { frames: 0, slow: 0, fast: 0, last: 0, avgInterval: 16.7, drawMs: 0, jsMs: 0 };
  // a view's own destroy() loses its context on purpose: the event comes after it, when the screen may already run a new view (another
  // road / arena, another graphics level), which must not be taken for lost
  canvas.addEventListener('webglcontextlost', (e) => { e.preventDefault(); lost = true; if (!destroyed && opts.onLost) opts.onLost(); });
  function resize() {
    // layout size (before the drive screen's CSS rotation of its landscape UI; a bounding rect would be turned)
    const r = { width: canvas.clientWidth, height: canvas.clientHeight };
    if (!r.width || !r.height) return;
    const dpr = opts.pixelRatio ? opts.pixelRatio(dprCap, res) : renderDpr(dprCap, res);     // opts.pixelRatio: the TV view's own resolution choice
    const w = Math.max(2, Math.round(r.width * dpr)), h = Math.max(2, Math.round(r.height * dpr));
    if (w !== W || h !== H) { W = w; H = h; canvas.width = w; canvas.height = h; }
  }
  /** The models switched to Low while playing (FrameWatch): the Low pixel-ratio cap from now on. */
  function lowerDpr() { if (dprCap > LOW_DPR) { dprCap = LOW_DPR; resize(); } }
  const ro = typeof ResizeObserver === 'function' ? new ResizeObserver(() => resize()) : null;
  if (ro) ro.observe(canvas);
  const offRes = onResolutionChange(() => resize());

  const slotCache = new Map();
  const slotCol = (n) => { let v = slotCache.get(n); if (!v) { const c = slotColors(n || SLOT_FIRST); v = { a: c.c, b: c.c2, tone: c.tone }; slotCache.set(n, v); } return v; };
  const tint = (a, b) => { gl.uniform3f(U.uTint, a[0], a[1], a[2]); gl.uniform3f(U.uTint2, b[0], b[1], b[2]); };
  const tc = (c) => ({ a: c, b: c });
  function drawAt(mesh, t, yaw, pitch, scale, tn, emit = 0, alpha = 1, roll = 0, count = true) {
    let q = qAxis(0, 1, 0, -yaw);
    if (pitch) q = qMul(q, qAxis(1, 0, 0, pitch));
    if (roll) q = qMul(q, qAxis(0, 0, 1, roll));
    mTRS(model4, t, q, scale);
    gl.uniformMatrix4fv(U.uModel, false, model4);
    tint(tn.a, tn.b);
    gl.uniform1f(U.uEmit, emit); gl.uniform1f(U.uAlpha, alpha);
    if (count) drawDyn(mesh); else draw(mesh);
  }
  const blendOn = () => { gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); };
  const blendOff = () => { gl.depthMask(true); gl.disable(gl.BLEND); };
  const floodMesh = (r) => { const key = Math.round(r); let m = meshes.flood.get(key); if (!m) { m = mk(ringGeo(Math.max(0.5, r), model.rimRadius + 2)); meshes.flood.set(key, m); } return m; };

  const NEUTRAL = tc([1, 1, 1]);
  const C = { ice: tc(P.ice), wood: tc(P.wood), steel: tc(P.steel), red: tc(P.red), white: tc(P.white), gold: tc(P.gold), dark: tc(P.dark), ginger: tc(P.ginger), orange: tc(hex('FF9F43')), rock: tc(P.rock), pit: tc(hex('15122E')), cracked: tc(hex('DCEBF5')), warn: tc(hex('FF5A36')), cocoa: tc(P.cocoa), rail: tc(P.rail), pink: tc(P.pink), snow: tc(P.white) };
  const TRAIN = tc(hex('D8483A')), TRAIN2 = tc(hex('2F8F5B'));
  // which way a robin or a fruitcake travels (the view has no heading for items): from the last position of the same type and owner
  const projLast = new Map();
  const projYaw = (p) => {
    const key = p.ty * 1000 + p.o, l = projLast.get(key);
    let yaw = l ? l.yaw : 0;
    if (l) { const dx = p.x - l.x, dz = p.z - l.z; if (dx * dx + dz * dz > 0.0025 && dx * dx + dz * dz < 64) yaw = Math.atan2(dx, -dz); }
    projLast.set(key, { x: p.x, z: p.z, yaw });
    if (projLast.size > 200) projLast.clear();
    return yaw;
  };

  // moving parts of the elements and solids, at the element clock `t` (s) of the shown kart; `vis(x, y, z, r)` tests the frustum and the fog distance
  function drawWorld(t, me, vis) {
    const els = model.elements;
    for (let i = 0; i < els.length; i++) {
      const p = els[i], e = p.data;
      switch (e.kind) {
        case 'rotatingDisc': { if (!vis(p.cx, p.y, p.cz, p.radius + 1)) break; drawAt(meshes.u.disc, [p.cx, p.y + 0.0, p.cz], p.omega * t, 0, [p.radius, 1, p.radius], NEUTRAL); break; }
        case 'icePlate': {
          const r = e.r > 0 ? e.r : 4;
          if (!vis(p.cx, p.y, p.cz, r + 1)) break;
          // the natural outline turned per plate as on the TV (plateYaw); shattered: frosted ice on solid ground, never a hole
          const yaw = plateYaw(p.cx, p.cz), rr = r + 0.3;
          if (dyn.plateBroken[i]) {
            // the cracks from their off-centre origin, turned with the plate (TV: PopElementsScene, fully spread)
            const c = Math.cos(yaw), s = Math.sin(yaw), ox = CRACK_ORIGIN[0] * rr, oz = CRACK_ORIGIN[1] * rr;
            drawAt(meshes.cracks, [p.cx + ox * c - oz * s, p.y + 0.075, p.cz + ox * s + oz * c], yaw, 0, [rr, 1, rr], NEUTRAL);
          }
          if (groundPass && groundPass.ready) {
            const br = dyn.plateBroken[i];
            mTRS(model4, [p.cx, p.y + (br ? 0.02 : 0.12), p.cz], qAxis(0, 1, 0, -yaw), [rr, br ? 0.4 : 1, rr]);
            groundPass.begin(gframe); groundPass.model(model4); drawDyn(br ? meshes.icePlateBroken : meshes.icePlateTex); gl.useProgram(prog.p);
            break;
          }
          if (dyn.plateBroken[i]) drawAt(meshes.u.icePlate, [p.cx, p.y + 0.02, p.cz], yaw, 0, [rr, 0.4, rr], C.cracked);
          else drawAt(meshes.u.icePlate, [p.cx, p.y + 0.12, p.cz], yaw, 0, [rr, 1, rr], C.ice, 0.1);
          break;
        }
        case 'trapdoor': {
          const hx = e.hx > 0 ? e.hx : 2, hz = e.hz > 0 ? e.hz : 2;
          if (!vis(p.cx, p.y, p.cz, Math.hypot(hx, hz) + 1)) break;
          const f = (((t / Math.max(p.period, 0.05) + p.phase) % 1) + 1) % 1;
          if (f < p.open) {
            // open: a dark shaft with the two leaves hanging from the side hinges
            const rx = Math.cos(p.heading), rz = Math.sin(p.heading), leaf = hx * 0.5;
            drawAt(meshes.u.box, [p.cx, p.y - 0.6, p.cz], p.heading, 0, [hx * 2, 1.2, hz * 2], C.pit);
            for (const sd of [-1, 1]) {
              const ex = p.cx + rx * sd * (hx - 0.06), ez = p.cz + rz * sd * (hx - 0.06);
              drawAt(meshes.u.box, [ex, p.y - leaf, ez], p.heading, 0, [0.12, leaf * 2, hz * 2 * 0.96], C.wood, 0, 1, 0);
            }
          } else if (f > 1 - 0.6 / Math.max(p.period, 0.05)) {
            // about to drop: the seam glows
            drawAt(meshes.u.box, [p.cx, p.y + 0.07, p.cz], p.heading, 0, [hx * 1.84, 0.04, 0.3], C.warn, 0.8 + 0.2 * Math.sin(t * 30));
          }
          break;
        }
        case 'spinBlade': case 'swingArm': {
          if (!vis(p.cx, p.y, p.cz, p.length + 2)) break;
          const sw = e.kind === 'swingArm';
          drawAt(meshes.u.cyl, [p.cx, p.y + 0.5, p.cz], 0, 0, [0.7, 1.0, 0.7], C.dark);
          // as wide as the arm's capsule in the sim (JinglePop.ArmRadius: the TV's arm), with the round end past the tip
          const n = armCount(p), wd = armRadius(p.thick) * 2, ht = Math.min(wd, 1.2), ay = p.y + 1.0;
          for (let a = 0; a < n; a++) {
            const ang = p.heading + armAngleOf(p, t) + (a * Math.PI * 2) / n, s = Math.sin(ang), c = Math.cos(ang), L = p.length;
            drawAt(meshes.u.box, [p.cx + s * L / 2, ay, p.cz - c * L / 2], ang, 0, [wd, ht, L], sw ? C.red : C.steel);
            drawAt(meshes.u.box, [p.cx + s * L / 2, ay, p.cz - c * L / 2], ang, 0, [wd + 0.04, ht * 0.3, L * 0.9], sw ? C.white : C.red);
            drawAt(meshes.u.cyl, [p.cx + s * L, ay, p.cz - c * L], 0, 0, [wd / 2, ht, wd / 2], sw ? C.white : C.red);
          }
          break;
        }
        case 'snowballCannon': {
          const nx = -p.tz, nz = p.tx, off = p.half + 1.6, mx = p.cx + nx * p.side * off, mz = p.cz + nz * p.side * off;
          if (!vis(mx, p.y, mz, 3)) break;
          drawAt(meshes.u.cyl, [mx, p.y + 0.5, mz], 0, 0, [1.4, 1.0, 1.4], C.red);
          drawAt(meshes.u.cyl, [mx + p.tx * 1.1, p.y + 1.15, mz + p.tz * 1.1], p.heading, Math.PI / 2 - 0.3, [0.55, 2.4, 0.55], C.dark);
          break;
        }
        case 'icicle': {
          if (!vis(p.cx, p.y + 4, p.cz, p.radius + 6)) break;
          const [st, f] = icicleState(p, t);
          if (st === 0) break;
          const wob = st === 1 ? 0.7 + 0.3 * Math.sin(t * 25) : 1;
          drawAt(meshes.u.cyl, [p.cx, p.y + 0.05, p.cz], 0, 0, [p.radius * (st === 1 ? 0.35 + 0.65 * f : 1), 0.06, p.radius * (st === 1 ? 0.35 + 0.65 * f : 1)], C.warn, 0.5);
          const hy = st === 1 ? 7 + Math.sin(t * 40) * 0.1 : 7 * (1 - f);
          drawAt(meshes.u.cone, [p.cx, p.y + 1.2 + hy, p.cz], 0, Math.PI, [1.0 * wob, 2.6, 1.0 * wob], C.ice, 0, 1);
          break;
        }
        case 'press': {
          if (!vis(p.cx, p.y, p.cz, p.half + 4)) break;
          const ps = pressStamping(p, t), warn = !ps.on && ps.phase < p.warn;
          const hx = e.hx > 0 ? e.hx : 3, hz = e.hz > 0 ? e.hz : 3;
          if (warn) drawAt(meshes.u.box, [p.cx, p.y + 0.08, p.cz], p.heading, 0, [hx * 2, 0.06, hz * 2], C.warn, 0.4 + 0.4 * Math.sin(t * 20));
          const hgt = ps.on ? 0.6 : warn ? 3.6 - (ps.phase / Math.max(0.1, p.warn)) * 1.4 : 5;
          drawAt(meshes.u.plunger, [p.cx, p.y + hgt + 0.5, p.cz], p.heading, 0, [hx * 2 - 0.2, 1.0, hz * 2 - 0.2], NEUTRAL);
          break;
        }
        case 'conveyor': {
          if (!vis(p.cx, p.y, p.cz, p.half + 8)) break;
          const L = e.hz * 2, sp = p.speed, n = Math.max(2, Math.round(L / 2.4)), step = L / n, off = (((t * sp) % step) + step) % step;
          for (let k = 0; k < n; k++) {
            const v = -e.hz + k * step + off, s = Math.sin(e.heading), c = Math.cos(e.heading);
            drawAt(meshes.u.box, [e.x + v * s, p.y + 0.09, e.z - v * c], e.heading, 0, [e.hx * 1.7, 0.05, 0.5], C.gold);
          }
          break;
        }
        case 'train': {
          const R = p.data.values.radius ?? 50, len = p.data.values.carLength ?? 7, w = (p.data.values.width ?? 5) - 0.8, dir = (p.data.values.omega ?? 0.16) >= 0 ? 1 : -1;
          const ang = trainCarAngles(p.data, t);
          for (let c = 0; c < ang.length; c++) {
            const a = ang[c], x = Math.sin(a) * R, z = -Math.cos(a) * R;
            const ty = 0;     // the cars run on the rails round the ring, not at the ring centre's ground (the carousel deck)
            if (!vis(x, ty + 1.6, z, len)) continue;
            const yaw = a + (dir > 0 ? Math.PI / 2 : -Math.PI / 2);
            if (scenery && scenery.ready) { const r = full.renderer; r.begin(); const ok = scenery.trainCar(r, c, a, R, dir); r.end(prog.p); if (ok) { seen.draws++; continue; } }
            if (full && full.fit(c === 0 ? 'trainLoco' : 'trainWagon', [x, ty + 0.3, z], yaw, 0, 1)) continue;     // the TV's locomotive (a wagon glb plugs in via MODEL_SPECS)
            drawAt(meshes.u.box, [x, ty + 1.7, z], yaw, 0, [w, 2.6, len], c === 0 ? TRAIN : c % 2 ? TRAIN2 : TRAIN);
            drawAt(meshes.u.box, [x, ty + 3.2, z], yaw, 0, [w * 0.9, 0.35, len * 0.95], C.white);
            if (c === 0) drawAt(meshes.u.cyl, [x + Math.sin(yaw) * -1.5, ty + 3.7, z + Math.cos(yaw) * 1.5], 0, 0, [0.45, 1.2, 0.45], C.dark);
          }
          break;
        }
        case 'giftBox': { if (!vis(e.x, p.y + 1, e.z, 2)) break; const ts = takeScale('g' + i, e.x, p.y, e.z, (e.r ?? 1.4) + 1.0, t, p.data?.values?.respawn ?? 12); if (ts < 0.01) break; if (full && full.fit('gift' + (i % 3), [e.x, p.y + 0.7 + (0.5 + 0.5 * Math.sin(t * 2 + i)) * 0.06, e.z], t * 1.2 + i, 0.05, 1.2 * ts)) break; drawAt(meshes.u.gift, [e.x, p.y + 0.7 + (0.5 + 0.5 * Math.sin(t * 2 + i)) * 0.06, e.z], t * 1.2 + i, 0.05, [1.2 * ts, 1.2 * ts, 1.2 * ts], i % 2 ? C.red : tc(P.blue)); break; }
        default: break;
      }
    }
    // lifts (floors that move)
    for (let i = 0; i < model.floors.length; i++) {
      const f = model.floors[i];
      if (f.liftPeriod <= 0 || !vis(f.x, f.y, f.z, (f.r || f.hx) + 2)) continue;
      const y = model.floorY(i, t), r = f.shape === 'rect' ? 0 : f.r;
      if (r > 0) drawAt(meshes.u.cyl, [f.x, y - 0.3, f.z], 0, 0, [r, 0.6, r], C.steel);
      else drawAt(meshes.u.box, [f.x, y - 0.3, f.z], f.heading, 0, [f.hx * 2, 0.6, f.hz * 2], C.steel);
      drawAt(meshes.u.cyl, [f.x, y + 0.02, f.z], 0, 0, [Math.max(r, f.hx) * 0.93, 0.05, Math.max(r, f.hx) * 0.93], C.gold, 0.2);
      for (const a of [0.7, 2.3, 3.9, 5.5]) drawAt(meshes.u.cyl, [f.x + Math.sin(a) * r * 0.9, (y + f.y) / 2 + (y - f.y) / 2 + 3, f.z - Math.cos(a) * r * 0.9], 0, 0, [0.06, 6, 0.06], C.dark);
    }
    // solids that move, break or open
    gl.uniform2f(U.uFade, 3, 8);
    for (let i = 0; i < model.solids.length; i++) {
      const s = model.solids[i];
      if (s.spin === 0 && !s.breakable && s._gi < 0) continue;
      if (dyn.solidGone[i]) continue;
      let y0 = s.y0, h = Math.max(0.2, s.y1 - s.y0);
      if (s._gi >= 0) { const shut = dyn.gateShut[s._gi]; if (!shut) { h = 0.35; } }       // an open gate sinks into the floor
      const [px, pz, ph] = model.solidPose(s, t);
      if (!vis(px, y0 + h / 2, pz, s._br + 1)) continue;
      if (s.shape === 'rect') drawAt(meshes.u.box, [px, y0 + h / 2, pz], ph, 0, [s.hx * 2, h, s.hz * 2], s.breakable ? C.orange : s._gi >= 0 ? C.gold : C.ginger);
      else drawAt(meshes.u.pole, [px, y0 + h / 2, pz], 0, 0, [s.r, h, s.r], NEUTRAL);
    }
    gl.uniform2f(U.uFade, 0, 0);
    // item boxes
    const boxes = model.boxes;
    for (let i = 0; i < boxes.length; i++) {
      if (me.bd && (me.bd[(i / 30) | 0] & (1 << i % 30))) continue;
      const b = boxes[i], [bx, bz] = model.boxPos(b, t);
      if (!vis(bx, b.y + 1.3, bz, 1.4)) continue;
      const a = t * 1.6 + i;
      const bp = [bx, b.y + 0.75 + (0.5 + 0.5 * Math.sin(a * 1.5)) * 0.07, bz];
      if (!(full && full.fit('itemBox', bp, a, 0.05, 1.3))) drawAt(meshes.u.itemBox, bp, a, 0.05, [1, 1, 1], NEUTRAL);   // just clear of the floor
      if (Math.hypot(bx - camPos[0], bz - camPos[2]) < 45) decal('box', bx, b.y + 0.06, bz, 1.8 * (1 + 0.08 * Math.sin(t * 3 + i)), t * 0.4 + i, 0.9, 1);   // the gold glow ring (TV: pop_box_glow)
    }
  }

  // projectiles (the view's pj: type, owner, position, age 0..1, and x2/z2 for the firecracker string)
  function drawProj(list, t, vis) {
    for (const p of list) {
      if (!vis(p.x, p.y, p.z, 2)) continue;
      switch (p.ty) {
        case TY.snowball: if (!fit('popSnowball', [p.x, p.y, p.z], t * 7, 0, 0.85)) drawAt(meshes.u.sphere, [p.x, p.y, p.z], 0, 0, [0.42, 0.42, 0.42], C.white); break;
        case TY.robin: {
          const yaw = projYaw(p), fl = Math.sin(t * 28) * 0.7;
          // the TV's robin (PopProjectiles.Animate): quick wing beats about its shoulders (the glb's Wing_L / Wing_R nodes), a little bob
          const ph = popPhase(p), flap = Math.sin(t * 26 + ph) * 0.9, bob = Math.sin(t * 13 + ph) * 0.06;
          if (fit('popRobin', [p.x, p.y + bob, p.z], yaw, 0, 1.3, { pose: (nm) => partMatrix(qZ(nm === 'Wing_L' ? flap : -flap)) })) break;
          drawAt(meshes.u.robin, [p.x, p.y, p.z], yaw, 0, [1.5, 1.5, 1.5], NEUTRAL);
          drawAt(meshes.u.wing, [p.x, p.y + 0.12, p.z], yaw, 0, [1.5, 1.5, 1.5], NEUTRAL, 0, 1, fl);
          drawAt(meshes.u.wing, [p.x, p.y + 0.12, p.z], yaw + Math.PI, 0, [1.5, 1.5, 1.5], NEUTRAL, 0, 1, -fl);
          break;
        }
        case TY.bomb: {
          // a wrapped present with a burning fuse; it blinks red-hot in its last second (2 s fuse)
          const hot = p.a > 0.55 && ((t * 8) | 0) % 2;
          if (fit('popBomb', [p.x, p.y, p.z], 0.4, 0, 1.15 * (hot ? 1.06 : 1))) { drawAt(meshes.u.spark, [p.x, p.y + 1.15 + 0.05 * Math.sin(t * 40), p.z], t * 20, 0, [1.3, 1.3, 1.3], C.gold, 1); break; }
          drawAt(meshes.u.gift, [p.x, p.y + 0.45, p.z], 0.4, 0, [0.9, 0.9, 0.9], hot ? C.warn : C.red, hot ? 0.5 : 0);
          drawAt(meshes.u.bow, [p.x, p.y + 0.96, p.z], 0.4, 0, [1.3, 1.3, 1.3], NEUTRAL);
          drawAt(meshes.u.spark, [p.x + 0.3, p.y + 1.15 + 0.05 * Math.sin(t * 40), p.z], t * 20, 0, [1.3, 1.3, 1.3], C.gold, 1);
          break;
        }
        case TY.slick: {
          const f = Math.min(1, 0.25 + p.a * 20) * (p.a > 0.85 ? 0.85 + 0.15 * (1 - p.a) / 0.15 : 1);
          if (p.bx == null) { drawAt(meshes.u.eggnog, [p.x, p.y + 0.01, p.z], (p.o * 2.4) % 6.283, 0, [f, 1, f], NEUTRAL, 0.3); break; }
          // the bottle is a body on the server (JinglePop.Loose.cs): the spill stays put, the bottle lies where the server has it (its art
          // origin 0.29 m ahead of the collider centre along its axis, which lies 0.29 m up), rolled about its axis
          drawAt(meshes.u.eggnogPuddle, [p.x, p.y + 0.01, p.z], (p.o * 2.4) % 6.283, 0, [f, 1, f], NEUTRAL, 0.3);
          const ax = Math.cos(p.ba), az = -Math.sin(p.ba), off = -0.21 * 1.4;
          drawAt(meshes.u.eggnogBottle, [p.bx - ax * off, p.by + 0.294, p.bz - az * off], -p.ba, p.br, Math.min(1, f * 1.5), NEUTRAL, 0.3);
          break;
        }
        case TY.fruitcake: if (fit('popFruitcake', [p.x, p.y + 0.8, p.z], projYaw(p), -t * 9, 1)) break; drawAt(meshes.u.fruitcake, [p.x, p.y + 0.8, p.z], projYaw(p), -t * 9, [1, 1, 1], NEUTRAL); break;
        case TY.firecrackers: {
          // the sim's string goes off at 30 of its 50 ticks (a = 0.6): the fuse spark runs along it before, the crackers flash after
          const n = 8, bang = p.a >= 0.6, flash = bang && p.a < 0.8, burn = Math.min(1, p.a / 0.6);
          for (let k = 0; k <= n; k++) {
            const f = k / n, jump = flash ? 0.25 * Math.abs(Math.sin(t * 40 + k * 1.7)) : 0;
            const cp = [p.x + (p.x2 - p.x) * f, p.y + 0.3 + jump, p.z + (p.z2 - p.z) * f];
            if (!(bang && !flash) && fit('popCracker', cp, Math.atan2(p.x2 - p.x, -(p.z2 - p.z)) + Math.PI / 2 + (k % 2 ? 0.35 : -0.35), 0, 1.6)) continue;
            drawAt(meshes.u.box, cp, t * 3 + k, 0, [0.35, 0.35, 0.35], k % 2 ? C.red : C.gold, flash ? 1 : bang ? 0 : 0.1, bang && !flash ? 0.7 : 1);
          }
          if (!bang) drawAt(meshes.u.spark, [p.x + (p.x2 - p.x) * burn, p.y + 0.55, p.z + (p.z2 - p.z) * burn], t * 20, 0, [2.2, 2.2, 2.2], C.gold, 1);
          if (flash) {
            blendOn();
            for (let k = 0; k <= 4; k++) { const f = k / 4, r = 0.6 + ((p.a - 0.6) / 0.2) * 1.4; drawAt(meshes.u.sphere, [p.x + (p.x2 - p.x) * f, p.y + 0.5, p.z + (p.z2 - p.z) * f], 0, 0, [r, r * 0.8, r], k % 2 ? C.white : C.gold, 1, 0.45 * (1 - (p.a - 0.6) / 0.2)); }
            blendOff();
          }
          break;
        }
        case TY.cannon: if (fit('popCannon', [p.x, p.y, p.z], t * 5, 0, 1)) break; drawAt(meshes.u.sphere, [p.x, p.y, p.z], 0, 0, [0.9, 0.9, 0.9], C.dark); break;
        case TY.rink: { const f = Math.min(1, p.a * 14); if (decal('rink', p.x, p.y + 0.06, p.z, 8 * f, -((p.o * 2.4) % 6.283), Math.min(1, (1 - p.a) / 0.15), 2)) break; drawAt(meshes.u.rink, [p.x, p.y + 0.06, p.z], (p.o * 2.4) % 6.283, 0, [7.5 * f, 1, 7.5 * f], NEUTRAL, 0.15, 0.8); break; }
        case TY.jack: {
          // a blue box with a crank; when it springs (end of its life) the clown head pops out
          const pop = p.a > 0.97 ? 1 : 0;
          {
            // the TV's tin box (PopProjectiles.Animate): once armed the clown peeks out every couple of seconds (the lid lifts, the head rises
            // on its spring, turning), all the way out when it springs at the end of its life
            const ph = popPhase(p), peek = p.a > 0.1 ? Math.pow(Math.max(0, Math.sin(t * 2.2 + ph)), 6) * 0.55 : 0, k = pop ? 1 : peek;
            const jackPose = (nm) => nm === 'Lid' ? partMatrix(qX(-Math.min(1, k * 2.5) * 1.9)) : nm === 'Head' ? partMatrix(qY(Math.sin(t * 3) * 0.3 * k), [0, -(1 - k) * POP_JACK_TRAVEL, 0]) : null;
            if (fit('popJack', [p.x, p.y, p.z], -ph, 0, 1.35, { pose: jackPose, hide: k > 0.02 ? undefined : JACK_HIDE })) break;
          }
          drawAt(meshes.u.jack, [p.x, p.y + 0.5, p.z], t * 0.5, 0, [1, 1, 1], NEUTRAL);
          drawAt(meshes.u.jackHead, [p.x, p.y + 1.1 + pop * 0.9 + 0.04 * Math.sin(t * 5), p.z], t * 0.5, 0, [1, 1, 1], NEUTRAL);
          break;
        }
        default: break;
      }
    }
  }

  // name tags sit just over the driver's head (about 1.2 to 1.3 m), in front of the balloon strings: above the balloons (3.2 m) a tag
  // in a crowd was too far from its own kart to tell whose it was
  const TAG_ANCHOR = 1.45;
  const project = (x, y, z, id, dist, own, b) => {
    const m = VP;
    const cx = m[0] * x + m[4] * y + m[8] * z + m[12], cy = m[1] * x + m[5] * y + m[9] * z + m[13], cw = m[3] * x + m[7] * y + m[11] * z + m[15];
    if (cw <= 0.1) return;
    const nx = cx / cw, ny = cy / cw;
    if (nx < -1.2 || nx > 1.2 || ny < -1.3 || ny > 1.3) return;
    tags.push({ id, sx: nx * 0.5 + 0.5, sy: 0.5 - ny * 0.5, dist, own, b, scale: Math.max(0.55, Math.min(1.1, 14 / Math.max(8, dist + 4))) });
  };

  /**
   * state: { me: {x,y,z,psi,pitch,vx,vz,car,tier,boost,s,surf,b,iv,gh,sh,mi,ho,bd}, others: [{id,x,y,z,h,s,car,slot,b,iv,sh,ho,gh}], pj: [...], myslot,
   *          roll, horizon, t (s, wall), eclock (s, server element clock), zr (open radius, 0 = none), steer }
   */
  // ---- one-shot effects the phone sees for itself: a rival's balloon popping (or one coming back), a present bomb going off, a snowball,
  // cannon ball or fruitcake breaking up, a robin's feathers, a jack-in-the-box springing; and the talents and guards landing on a kart (as the
  // TV): a burst of hearts (Group Hug), a cloud of soot, the gold snap of a Tow Hook biting, a Bauble Shield shattering. Detected from what
  // changed between two views.
  const bursts = [], lastB = new Map(), lastFx = new Map();
  let lastPj = null;
  const BURST_LIFE = { pop: 0.55, gain: 0.6, boom: 0.7, puff: 0.45, feather: 0.7, boing: 0.5, heart: 0.9, soot: 0.8, hook: 0.5, shard: 0.6, cannon: 0.45, cake: 0.45, nog: 0.3, crack: 0.3, key: 0.3 };
  function addBurst(k, x, y, z, c, t) { if (bursts.length < 40) bursts.push({ k, x, y, z, c, t0: t, art: art() }); if (art()) debrisFor(k, x, y, z); }
  // the burst's debris from astra's sprite sheet (as the TV's PopView.ItemFx): about a dozen pieces each, the phone budget caps the rest
  function debrisFor(k, x, y, z) {
    const d = debris;
    switch (k) {
      case 'boom': d.burst('paper', x, y + 0.3, z, 12, 7, 0.5, 1.6, 4, 4, 1.4); d.burst('confetti', x, y + 0.3, z, 8, 6, 0.3, 1.6, 4, 3, 1.8); d.burst('spark', x, y, z, 8, 7, 0.4, 0.5, 2, 6, 1); break;
      case 'puff': d.burst('snow', x, y, z, 8, 4.5, 0.3, 0.7, 2, 10, 0.6); break;
      case 'cannon': d.burst('ice', x, y, z, 10, 6, 0.32, 0.8, 2.5, 12, 0.5); break;
      case 'cake': d.burst('crumb', x, y, z, 9, 5, 0.26, 0.8, 2.5, 9, 0.5); d.burst('fruit', x, y, z, 5, 4, 0.22, 0.8, 2.5, 9, 0.5); break;
      case 'feather': d.burst('feather', x, y, z, 10, 4, 0.42, 1.6, 1.5, 2, 2.2); break;
      case 'boing': d.burst('toyStar', x, y, z, 6, 3, 0.42, 1.0, 5, 9, 1); d.burst('spring', x, y, z, 2, 3, 0.36, 1.0, 4, 9, 1); d.burst('confetti', x, y, z, 8, 4, 0.3, 1.4, 4, 3, 2); break;
      case 'heart': d.burst('heart', x, y, z, 8, 4, 0.45, 1.1, 2.5, 3, 1.6); break;
      case 'soot': d.burst('soot', x, y, z, 12, 5, 0.28, 0.9, 2, 6, 0.6); break;
      case 'hook': d.burst('glint', x, y, z, 8, 4, 0.45, 0.6, 1.5, 2, 1.5); break;
      case 'shard': d.burst('glass', x, y, z, 14, 6, 0.36, 1.0, 2, 8, 0.8); break;
      case 'nog': d.burst('eggnog', x, y, z, 10, 3, 0.26, 0.7, 3, 9, 0.5); break;
      case 'crack': d.burst('crackerPaper', x, y, z, 6, 5, 0.36, 1.2, 3, 5, 1.4); d.burst('spark', x, y, z, 6, 6, 0.35, 0.45, 2, 6, 1); break;
      case 'key': d.burst('glint', x, y, z, 10, 3.5, 0.5, 0.9, 2, 2, 1.2); break;
      default: break;
    }
  }
  function detectBursts(state) {
    const t = state.t, me = state.me;
    const check = (id, b, s, x, y, z, slot) => {
      const was = lastB.get(id);
      lastB.set(id, b);
      if (was == null || s >= 5) return;
      if (b < was) addBurst('pop', x, y + 3.0, z, slotCol(slot), t);
      else if (b > was) addBurst('gain', x, y + 3.0, z, C.gold, t);
    };
    check(-1, me.b, me.s, me.x, me.y, me.z, state.myslot);
    for (const o of state.others) check(o.id, o.b, o.s, o.x, o.y, o.z, o.slot);
    // status bits rising (hug, soot, towed) and a shield going away (the own one only when it had time left: it broke on a hit)
    const status = (id, fx, sh, s, x, y, z, own) => {
      const was = lastFx.get(id);
      lastFx.set(id, { fx, sh });
      if (!was || s >= 3) return;
      const rise = (bit) => (fx & bit) !== 0 && (was.fx & bit) === 0;
      if (rise(FX.love)) addBurst('heart', x, y + 2.0, z, C.pink, t);
      if (rise(FX.soot)) addBurst('soot', x, y + 1.3, z, C.dark, t);
      if (rise(FX.towed)) addBurst('hook', x, y + 1.0, z, C.gold, t);
      if (!(sh > 0) && (own ? was.sh > 0.3 : was.sh > 0)) addBurst('shard', x, y + 1.0, z, C.ice, t);
    };
    status(-1, me.fx | 0, me.sh || 0, me.s, me.x, me.y, me.z, true);
    for (const o of state.others) status(o.id, o.fx | 0, o.sh || 0, o.s, o.x, o.y, o.z, false);
    const pj = state.pj || [];
    if (pj === lastPj) return;
    if (lastPj) {
      for (const p of lastPj) {
        if (Math.hypot(p.x - me.x, p.z - me.z) > 45) continue;
        const still = pj.some((q) => q.ty === p.ty && q.o === p.o && Math.hypot(q.x - p.x, q.z - p.z) < (p.ty === TY.robin || p.ty === TY.snowball || p.ty === TY.cannon ? 4 : 1.5));
        if (still) continue;
        if (p.ty === TY.bomb) addBurst('boom', p.x, p.y + 0.6, p.z, C.orange, t);
        else if (p.ty === TY.snowball) addBurst('puff', p.x, p.y, p.z, C.white, t);
        else if (p.ty === TY.cannon) addBurst(art() ? 'cannon' : 'puff', p.x, p.y, p.z, C.white, t);
        else if (p.ty === TY.fruitcake) addBurst(art() ? 'cake' : 'puff', p.x, p.y + 0.4, p.z, C.cocoa, t);
        else if (p.ty === TY.robin) addBurst('feather', p.x, p.y, p.z, tc(hex('6B4A3A')), t);
        else if (p.ty === TY.jack && p.a < 0.98) addBurst('boing', p.x, p.y + 1, p.z, C.gold, t);
      }
    }
    // new on this view: an eggnog spill splashing down, a firecracker string going off (its age passes 0.6), a gremlin wound down
    if (art()) {
      for (const p of pj) {
        if (Math.hypot(p.x - me.x, p.z - me.z) > 45) continue;
        const before = lastPj && lastPj.find((q) => q.ty === p.ty && q.o === p.o && Math.hypot(q.x - p.x, q.z - p.z) < 3);
        if (p.ty === TY.slick && !before) addBurst('nog', p.x, p.y + 0.3, p.z, C.white, t);
        if (p.ty === TY.firecrackers && p.a >= 0.6 && before && before.a < 0.6) for (let k = 0; k <= 4; k++) addBurst('crack', p.x + (p.x2 - p.x) * k / 4, p.y + 0.5, p.z + (p.z2 - p.z) * k / 4, C.gold, t);
      }
      for (const o of state.others) { const w = wound.get(o.id); if (o.s === 9 && w !== 9 && Math.hypot(o.x - me.x, o.z - me.z) < 45) addBurst('key', o.x, o.y + 1.2, o.z, C.gold, t); wound.set(o.id, o.s); }
    }
    lastPj = pj;
  }
  const wound = new Map();
  function drawBursts(t, vis) {
    const u = meshes.u;
    for (let i = bursts.length - 1; i >= 0; i--) {
      const b = bursts[i], f = (t - b.t0) / BURST_LIFE[b.k];
      if (f >= 1 || f < 0) { bursts.splice(i, 1); continue; }
      if (!vis(b.x, b.y, b.z, 6)) continue;
      const fade = 1 - f;
      switch (b.k) {
        case 'pop': case 'gain': case 'boing': {
          if (b.art && b.k === 'boing') break;   // the debris sheet's toy stars and springs (debrisFor)
          const n = b.k === 'pop' ? 12 : 8, r = (b.k === 'pop' ? 0.4 : 0.2) + f * (b.k === 'pop' ? 2.6 : 1.6);
          for (let j = 0; j < n; j++) { const a = (j / n) * Math.PI * 2 + b.t0; drawAt(u.spark, [b.x + Math.sin(a) * r, b.y + Math.cos(a * 3) * r * 0.5 - f * f * 1.5, b.z + Math.cos(a) * r], a * 3 + t * 9, 0, [2 * fade + 0.5, 2 * fade + 0.5, 2 * fade + 0.5], j % 3 === 0 ? C.white : b.c, 0.8); }
          if (b.k === 'pop' && f < 0.35) { blendOn(); drawAt(u.sphere, [b.x, b.y, b.z], 0, 0, [0.5 + f * 3, 0.5 + f * 3, 0.5 + f * 3], C.white, 1, 0.5 * (1 - f / 0.35)); blendOff(); }
          if (b.k === 'pop') { blendOn(); const gr = 1 + 3.5 * Math.sqrt(f); drawAt(u.cyl, [b.x, b.y - 2.92, b.z], 0, 0, [gr, 0.02, gr], b.c, 1, 0.4 * fade); blendOff(); }   // a shock ring on the ground under the kart
          break;
        }
        case 'heart': {
          // hearts burst up and out of the kart, a pink ring on the ground
          if (!b.art) for (let j = 0; j < 6; j++) { const a = (j / 6) * Math.PI * 2 + b.t0, d = 0.4 + f * 1.6, sc = 0.75 * (1 - f * 0.4); drawAt(u.heart, [b.x + Math.sin(a) * d, b.y + f * 1.8 - f * f * 0.6, b.z + Math.cos(a) * d], a + t * 3, 0, [sc, sc, sc], b.c, 0.6, 1); }
          blendOn(); const gr = 0.8 + 3 * Math.sqrt(f); drawAt(u.cyl, [b.x, b.y - 1.93, b.z], 0, 0, [gr, 0.02, gr], b.c, 1, 0.45 * fade); blendOff();
          break;
        }
        case 'soot': {
          blendOn();
          for (let j = 0; j < 6; j++) { const a = (j / 6) * Math.PI * 2 + b.t0, d = 0.3 + f * 1.4, r = 0.6 + 0.9 * f; drawAt(u.sphere, [b.x + Math.sin(a) * d, b.y + f * 0.8 + (j % 2) * 0.3, b.z + Math.cos(a) * d], 0, 0, [r, r * 0.8, r], b.c, 0, 0.55 * fade); }
          blendOff();
          if (!b.art) for (let j = 0; j < 8; j++) { const a = (j / 8) * Math.PI * 2 + b.t0 * 3; drawAt(u.spark, [b.x + Math.sin(a) * f * 2.4, b.y + 1.2 * f - 2.4 * f * f, b.z + Math.cos(a) * f * 2.4], t * 5 + j, 0, [1.2, 1.2, 1.2], C.dark, 0); }
          break;
        }
        case 'hook': {
          if (!b.art) for (let j = 0; j < 10; j++) { const a = (j / 10) * Math.PI * 2 + b.t0, r = 0.3 + f * 1.8; drawAt(u.spark, [b.x + Math.sin(a) * r, b.y + Math.cos(a * 2) * 0.3, b.z + Math.cos(a) * r], a + t * 9, 0, [1.8 * fade + 0.4, 1.8 * fade + 0.4, 1.8 * fade + 0.4], j % 2 ? C.gold : C.white, 1); }
          blendOn(); const gr = 0.8 + 2.4 * Math.sqrt(f); drawAt(u.cyl, [b.x, b.y - 0.93, b.z], 0, 0, [gr, 0.02, gr], b.c, 1, 0.5 * fade); blendOff();
          break;
        }
        case 'shard': {
          // the bauble shatters: a white flash and pale glass shards flying out and falling
          if (f < 0.25) { blendOn(); drawAt(u.sphere, [b.x, b.y, b.z], 0, 0, [1.8 + f * 3, 1.5 + f * 3, 1.8 + f * 3], C.white, 1, 0.45 * (1 - f / 0.25)); blendOff(); }
          if (!b.art) for (let j = 0; j < 12; j++) { const a = (j / 12) * Math.PI * 2 + b.t0, d = 1.6 + f * 2.6; drawAt(u.box, [b.x + Math.sin(a) * d, b.y + (j % 3) * 0.4 + 1.5 * f - 3 * f * f, b.z + Math.cos(a) * d], a + t * 8, t * 6 + j, [0.28, 0.05, 0.2], j % 3 ? b.c : C.white, 0.6); }
          break;
        }
        case 'boom': {
          blendOn();
          const r = 1 + 4.5 * Math.sqrt(f);
          drawAt(u.sphere, [b.x, b.y, b.z], 0, 0, [r, r * 0.7, r], b.c, 1, 0.45 * fade);
          if (f < 0.3) drawAt(u.sphere, [b.x, b.y, b.z], 0, 0, [r * 0.5, r * 0.45, r * 0.5], C.white, 1, 0.7 * (1 - f / 0.3));
          drawAt(u.cyl, [b.x, b.y - 0.5, b.z], 0, 0, [r * 1.15, 0.03, r * 1.15], tc(hex('3A3440')), 0, 0.3 * fade);
          blendOff();
          if (!b.art) for (let j = 0; j < 10; j++) { const a = (j / 10) * Math.PI * 2; drawAt(u.spark, [b.x + Math.sin(a) * r * 1.1, b.y + 1.5 * f - 2 * f * f + (j % 2) * 0.6, b.z + Math.cos(a) * r * 1.1], t * 7 + j, 0, [1.6 * fade + 0.4, 1.6 * fade + 0.4, 1.6 * fade + 0.4], j % 2 ? C.gold : C.red, 1); }
          break;
        }
        case 'puff': { blendOn(); const r = 0.5 + 1.3 * f; drawAt(u.sphere, [b.x, b.y + f * 0.6, b.z], 0, 0, [r, r * 0.8, r], b.c, 0.3, 0.5 * fade); blendOff(); break; }
        case 'cannon': case 'cake': { blendOn(); const r = 0.5 + 1.3 * f; drawAt(u.sphere, [b.x, b.y + f * 0.6, b.z], 0, 0, [r, r * 0.8, r], b.c, 0.3, 0.4 * fade); blendOff(); break; }
        case 'feather': if (!b.art) for (let j = 0; j < 7; j++) { const a = (j / 7) * Math.PI * 2; drawAt(u.box, [b.x + Math.sin(a) * f * 1.4, b.y + 0.3 - f * 1.6 + 0.2 * Math.sin(t * 9 + j), b.z + Math.cos(a) * f * 1.4], a + t * 4, 0.4 * Math.sin(t * 6 + j), [0.12, 0.03, 0.34], b.c, 0.1); } break;
        default: break;
      }
    }
  }

  // The Tow Hook on the phone (the view has no tow pair, only the bits: towing 16 on the tower, towed 4096 on the rival): each tower is joined
  // to the nearest towed kart ahead of it within the hook's 45 m, by a sagging rope of short segments in the rope's laid hemp colours and
  // astra's iron hook (pop_tow_hook) biting the towed kart (TV: PopTether)
  const ROPE_A = tc(hex('B89466')), ROPE_B = tc(hex('8C6A43'));
  function drawTowRopes(state, vis) {
    const me = state.me, all = [{ ...me, h: me.psi, id: -1 }, ...state.others];
    for (const a of all) {
      if (!((a.fx | 0) & FX.tow) || a.s > 2) continue;
      let best = null, bd = 45;
      for (const b of all) {
        if (b === a || !((b.fx | 0) & FX.towed)) continue;
        const d = Math.hypot(b.x - a.x, b.z - a.z);
        if (d < bd) { bd = d; best = b; }
      }
      if (!best || !vis((a.x + best.x) / 2, a.y + 1, (a.z + best.z) / 2, bd / 2 + 2)) continue;
      const fx = -Math.sin(a.h || 0), fz = Math.cos(a.h || 0);   // the kart's nose (heading 0 = -z)
      const A = [a.x - fx * 1.2, a.y + 0.65, a.z - fz * 1.2], B = [best.x, best.y + 0.75, best.z];
      const n = 10, sag = 0.12 * Math.min(bd, 30) * 0.1 + 0.05;
      let prev = A;
      for (let i = 1; i <= n; i++) {
        const u2 = i / n, bell = 4 * u2 * (1 - u2);
        const q = [A[0] + (B[0] - A[0]) * u2, A[1] + (B[1] - A[1]) * u2 - sag * bell, A[2] + (B[2] - A[2]) * u2];
        const dx = q[0] - prev[0], dy = q[1] - prev[1], dz = q[2] - prev[2], l = Math.hypot(dx, dy, dz) || 0.01;
        drawAt(meshes.u.box, [(q[0] + prev[0]) / 2, (q[1] + prev[1]) / 2, (q[2] + prev[2]) / 2], Math.atan2(dx, -dz), Math.asin(dy / l), [0.11, 0.11, l * 1.04], i % 2 ? ROPE_A : ROPE_B, 0.1);
        prev = q;
      }
      fit('popHook', B, Math.atan2(B[0] - A[0], -(B[2] - A[2])), Math.PI / 2, 1.6);
    }
  }

  function render(state, dt) {
    if (destroyed || lost) return;
    const t0 = performance.now();
    resize();
    if (!W) return;
    const me = state.me, eclock = state.eclock ?? state.t, speed = Math.hypot(me.vx, me.vz);
    seen.draws = 0; seen.verts = 0; seen.tris = 0; seen.dyn = 0;
    // ---- camera: behind the kart, lifted above the ground under it, always clear of what stands near it (props dissolve)
    if (!cam.init) { cam.yaw = me.psi; cam.y = me.y; cam.init = true; }
    const velA = speed > 4 ? Math.atan2(me.vx, -me.vz) : me.psi;
    const target = me.psi + (speed > 4 ? wrapAngle(velA - me.psi) * 0.4 : 0);
    cam.yaw += wrapAngle(target - cam.yaw) * (1 - Math.exp(-dt * 6));
    cam.y += (me.y - cam.y) * (1 - Math.exp(-dt * (me.s === 2 || me.s === 3 ? 2.5 : 9)));
    const boost = me.boost > 0 ? 1 : 0;
    cam.fov += ((64 + Math.min(10, speed * 0.25) + boost * 6) * DEG - cam.fov) * (1 - Math.exp(-dt * 4));
    cam.dist += ((6.6 + Math.min(1.2, speed * 0.04) + boost * 0.8) - cam.dist) * (1 - Math.exp(-dt * 4));
    const fx = Math.sin(cam.yaw), fz = -Math.cos(cam.yaw);
    camPos[0] = me.x - fx * cam.dist; camPos[1] = cam.y + 3.0; camPos[2] = me.z - fz * cam.dist;
    {
      const g = model.groundAt(camPos[0], camPos[2], camPos[1] + 0.8, dyn);
      if (g.has && camPos[1] < g.y + 1.2) camPos[1] = g.y + 1.2;
      const g2 = model.groundAt(me.x - fx * cam.dist * 0.5, me.z - fz * cam.dist * 0.5, camPos[1] + 0.8, dyn);
      if (g2.has && camPos[1] < g2.y + 0.9) camPos[1] = g2.y + 0.9;
    }
    const at = [me.x + fx * 5, cam.y + 1.3 + (me.pitch || 0) * 3, me.z + fz * 5];
    // a camera the caller places (state.cam {eye, at, fov}: the browser TV view's broadcast director) instead of the own-kart chase
    if (state.cam) { for (let i = 0; i < 3; i++) { camPos[i] = state.cam.eye[i]; at[i] = state.cam.at[i]; } cam.fov = state.cam.fov; }
    // stable horizon: roll the camera by the phone's wheel angle (clockwise positive), so the picture turns back by exactly that
    // angle about the screen centre and its horizon stays level with the real one (the HUD is not part of this canvas)
    const roll = state.horizon === false ? 0 : Math.max(-Math.PI, Math.min(Math.PI, state.roll || 0));
    const fwd = v3.norm(v3.sub(at, camPos)), right0 = v3.norm(v3.cross(fwd, [0, 1, 0]));
    const up = v3.norm(v3.add(v3.scale(v3.cross(right0, fwd), Math.cos(roll)), v3.scale(right0, Math.sin(roll))));
    mLookAt(view, camPos, at, up);
    mPersp(proj, cam.fov, W / H, 0.4, fogFar + 60);
    mMul(VP, proj, view);
    if (decals) decals.frame(VP);
    frustumPlanes(VP, planes);
    const cull = noCull ? null : planes;
    const vis = (x, y, z, r) => noCull || (Math.hypot(x - camPos[0], z - camPos[2]) - r < fogFar && sphereVisible(planes, x, y, z, r));

    gl.viewport(0, 0, W, H);
    gl.clearColor(...FOG.slice(0, 3).map((c) => Math.pow(c, 1 / 2.2)), 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.enable(gl.DEPTH_TEST); gl.disable(gl.CULL_FACE); gl.disable(gl.BLEND);
    gl.useProgram(prog.p);
    gl.uniformMatrix4fv(U.uVP, false, VP);
    gl.uniform3f(U.uCam, camPos[0], camPos[1], camPos[2]);
    gl.uniform3f(U.uLight, LIGHT[0], LIGHT[1], LIGHT[2]);
    gl.uniform3f(U.uFog, FOG[0], FOG[1], FOG[2]);
    gl.uniform2f(U.uFogR, fogFar * 0.35, fogFar);
    gl.uniform1f(U.uAmb, 0.6);
    gl.uniform2f(U.uFade, 0, 0);
    gframe = { VP, cam: camPos, sun: LIGHT, sunCol: [1, 0.97, 0.92], sky: FOG.slice(0, 3), ground: P.snow.slice(0, 3).map((v) => v * 0.8), amb: 0.6, fog: FOG.slice(0, 3), fogR: [fogFar * 0.35, fogFar] };
    if (full) { full.resetStats(); full.frame(gframe, dt, state.t); }

    // ---- sky and far landscape round the camera: unlit, unfogged, behind everything
    {
      if (!meshes.sky) meshes.sky = mk(skyGeo(fogFar + 40));
      const band = backdrop && backdrop.ready;
      if (band && !meshes.skyTex) { const k = backdrop.stats.sky || {}, h = (c, d) => (c ? hex(c) : d); meshes.skyTex = mk(skyGeo(fogFar + 40, { zenith: h(k.zenith, SKY0.zenith), upper: h(k.upper, SKY0.upper), horizon: h(k.horizon, SKY0.horizon), glow: h(k.sunGlow, SKY0.glow), haze: h(k.haze, SKY0.haze) })); }
      gl.depthMask(false); gl.disable(gl.DEPTH_TEST);
      gl.uniform2f(U.uFogR, 1e6, 2e6);
      drawAt(band ? meshes.skyTex : meshes.sky, [camPos[0], camPos[1] - 1.5, camPos[2]], 0, 0, [1, 1, 1], NEUTRAL, 1, 1, 0, false);
      if (band) { backdrop.draw(VP, [camPos[0], camPos[1] - 1.5, camPos[2]], fogFar + 30, FOG, 0.5); ourProg(); gl.depthMask(false); gl.disable(gl.DEPTH_TEST); }
      gl.uniform2f(U.uFogR, fogFar * 0.35, fogFar);
      gl.depthMask(true); gl.enable(gl.DEPTH_TEST);
    }
    // ---- world
    drawAt(meshes.ground, [0, model.minY - 9, 0], 0, 0, [1, 1, 1], NEUTRAL, 0, 1, 0, false);
    const maxD = noCull ? Infinity : fogFar;
    let tr, tp, tk = { drawn: 0, verts: 0, tris: 0 }, sc = { draws: 0, tris: 0 };
    if (groundPass && groundPass.ready) {
      // the textured ground: floors, ramps, skirts, railway, ice patches, the snow plain and the kept props in astra's CC0 ground maps
      groundPass.begin(gframe);
      draw(meshes.plain);
      tr = meshes.track.draw(draw, cull, camPos[0], camPos[1], camPos[2], maxD);
      groundPass.fade([4, 10]);
      tp = meshes.props.draw(draw, cull, camPos[0], camPos[1], camPos[2], maxD);
      gl.useProgram(prog.p);
      gl.uniformMatrix4fv(U.uModel, false, ident); tint(NEUTRAL.a, NEUTRAL.b); gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1);
    } else {
      drawAt(meshes.plain, [0, 0, 0], 0, 0, [1, 1, 1], NEUTRAL, 0, 1, 0, false);
      gl.uniformMatrix4fv(U.uModel, false, ident); tint(NEUTRAL.a, NEUTRAL.b); gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1);
      tr = meshes.track.draw(draw, cull, camPos[0], camPos[1], camPos[2], maxD);
      gl.uniform2f(U.uFade, 4, 10);
      tp = meshes.props.draw(draw, cull, camPos[0], camPos[1], camPos[2], maxD);
      gl.uniform2f(U.uFade, 0, 0);
    }
    if (scenery && scenery.ready) {
      // astra's phone kit, baked per texture set into chunks (the props dissolve near the camera, as the light ones)
      const r = full.renderer;
      r.begin(); sc = scenery.draw(r, { planes: cull, cam: camPos, maxDist: maxD, fade: [4, 10] }); r.end(prog.p);
      ourProg();
    } else {
      gl.uniform2f(U.uFade, 4, 10);
      tk = meshes.kitProps.draw(draw, cull, camPos[0], camPos[1], camPos[2], maxD);
      gl.uniform2f(U.uFade, 0, 0);
    }
    seen.chunks = tr.drawn + tp.drawn + tk.drawn; seen.verts += tr.verts + tp.verts + tk.verts; seen.tris += tr.tris + tp.tris + tk.tris + sc.tris; seen.staticDraws = tr.drawn + tp.drawn + tk.drawn + sc.draws; seen.draws += sc.draws;
    if (houseAt && vis(houseAt[0], houseAt[1] + 3, houseAt[2], 12) && !fit('hillHouse', houseAt, 0, 0, 1)) drawAt(meshes.house, [0, 0, 0], 0, 0, [1, 1, 1], NEUTRAL);
    const meBd = { bd: state.bd || null };
    kartsNow = [me, ...state.others];
    drawWorld(eclock, meBd, vis);
    gl.uniform1f(U.uAlpha, 1);
    drawProj(state.pj || [], eclock, vis);
    detectBursts(state);
    drawSanta(state.santa, meshes, full ? santaDraw : drawAt, NEUTRAL, state.t, vis, santaTeam);      // Santa's sleigh and the presents he drops

    // ---- karts
    tags.length = 0;
    const wdt = Math.min(dt, 0.1);
    // the tyres of a kart on the ground stand on the arena under each wheel (models3d kart(): wheelLift); null in the air
    const groundFor = (kt) => (kt.s === 0 || kt.s === 1) ? (x, z) => { const g = model.groundAt(x, z, kt.y + 0.6, dyn); return g.has ? g.y : null; } : null;
    const drawWheels = (kt, L, pitch, own) => {
      const ground = groundFor(kt);
      const w = wheels.step(own ? -1 : kt.id, kt.x, kt.z, kt.h, wdt, L.wheel);
      const [bw, , bl] = L.body, sy = Math.sin(pitch), cy = Math.cos(pitch), rx = Math.cos(kt.h), rz = Math.sin(kt.h), bx = -Math.sin(kt.h), bz = Math.cos(kt.h);
      gl.uniform1f(U.uEmit, 0); gl.uniform1f(U.uAlpha, 1); tint(NEUTRAL.a, NEUTRAL.b);
      const qk = qMul(qAxis(0, 1, 0, -kt.h), qAxis(1, 0, 0, pitch));
      for (const sx of [-1, 1]) for (const sz of [-1, 1]) {
        const lx = sx * (bw / 2 + 0.02), lz = sz * bl * 0.33;
        const py = L.wheel * cy - lz * sy, pz = lz * cy + L.wheel * sy;
        const tt = [kt.x + rx * lx + bx * pz, kt.y + py, kt.z + rz * lx + bz * pz];
        const g = ground && ground(tt[0], tt[2]);
        if (g != null) tt[1] = g + L.wheel;
        let q = sz < 0 ? qMul(qk, qAxis(0, 1, 0, -w.steer)) : qk;
        q = qMul(q, qAxis(1, 0, 0, w.spin));
        mTRS(model4, tt, q, [0.34, L.wheel, L.wheel]);
        gl.uniformMatrix4fv(U.uModel, false, model4);
        drawDyn(meshes.wheel);
      }
    };
    // what a kart carries besides shield and holly (as the TV's rig): the mirror star over the balloons, orbiting snowballs, the mistletoe of
    // the magnet, a spare balloon blowing up, hearts (group hug), a soot smudge, a rival's boost flame (light and see-through)

    function statusPieces(kt, own, fx, mirror, t) {
      const u = meshes.u, x = kt.x, y = kt.y, z = kt.z;
      if (mirror && fit('popStar', [x, y + 4.15 + 0.1 * Math.sin(t * 3), z], t * 2.2, 0, 1.1)) { /* astra's mirror star */ }
      else if (mirror) drawAt(u.star, [x, y + 4.15 + 0.1 * Math.sin(t * 3), z], t * 2.2, 0, [0.85, 0.85, 0.85], tc(hex('FFE9A0')), 0.6);   // pale gold: the TV's silver vanished against the phone's light sky
      const orb = own ? Math.min(3, kt.or | 0) : fxOrbit(fx);
      for (let i = 0; i < orb; i++) { const a = t * 2.6 + (i * Math.PI * 2) / orb, op = [x + Math.sin(a) * 1.7, y + 0.95 + 0.1 * Math.sin(a * 2), z + Math.cos(a) * 1.7]; if (fit('popSnowball', op, a * 2, 0, 0.6)) continue; drawAt(u.sphere, [x + Math.sin(a) * 1.7, y + 0.95 + 0.1 * Math.sin(a * 2), z + Math.cos(a) * 1.7], 0, 0, [0.3, 0.3, 0.3], C.white, 0.15); }
      if (fx & FX.magnet) {
        const mp = [x, y + (mirror ? 4.9 : 4.2) + 0.08 * Math.sin(t * 4), z];
        if (!fit('popMistletoe', mp, t * 1.5, 0, 1.15)) drawAt(u.mistletoe, mp, t * 1.5, 0, [1.3, 1.3, 1.3], NEUTRAL, 0.2);
        const ph = (t * 0.8) % 1;   // a ring every 1.25 s, growing from 1.5 to 5 m and fading (as the TV's)
        if (!decal('pull', x, y + 0.08, z, (1.5 + 3.5 * ph) / DECAL_RING, t * 0.3, 1 - ph)) { blendOn(); drawAt(u.cyl, [x, y + 0.08, z], 0, 0, [2.6 + 0.3 * Math.sin(t * 5), 0.03, 2.6 + 0.3 * Math.sin(t * 5)], tc(P.pine2), 0.6, 0.22); blendOff(); }
      }
      const id = own ? -1 : kt.id;
      if (fx & FX.inflate) {
        if (!inflateT.has(id)) inflateT.set(id, t);
        const p = own && kt.inf > 0 ? kt.inf : Math.min(1, (t - inflateT.get(id)) / 3);
        const sx = Math.cos(kt.h || kt.psi || 0), sz = Math.sin(kt.h || kt.psi || 0);   // beside the driver, below the bunch (which hid it from the chase camera)
        drawAt(u.sphere, [x + sx * 0.85, y + 1.35 + p * 0.6, z + sz * 0.85], 0, 0, [0.2 + p * 0.34, 0.24 + p * 0.42, 0.2 + p * 0.34], slotCol(kt.paint || kt.slot), 0.15);
      } else inflateT.delete(id);
      if (fx & FX.love) for (let i = 0; i < 3; i++) { const a = t * 2 + (i * Math.PI * 2) / 3, hp = [x + Math.sin(a) * 0.8, y + 2.3 + 0.15 * Math.sin(t * 5 + i), z + Math.cos(a) * 0.8]; if (fit('popHeart', hp, a, 0, 1.1)) continue; drawAt(u.heart, [x + Math.sin(a) * 0.8, y + 2.3 + 0.15 * Math.sin(t * 5 + i), z + Math.cos(a) * 0.8], a, 0, [0.6, 0.6, 0.6], tc(P.pink), 0.45); }
      if (fx & FX.soot) {
        blendOn();
        for (let i = 0; i < 4; i++) { const a = t * 0.8 + i * 1.6; drawAt(u.sphere, [x + Math.sin(a) * 0.6, y + 1.5 + 0.2 * Math.sin(t * 2 + i), z + Math.cos(a) * 0.6], 0, 0, [0.55, 0.45, 0.55], tc(hex('3A3440')), 0, 0.32); }
        blendOff();
      }
      // the target marks of the talents that caught this kart (as the TV's): a pulsing disc on the ground, pink for a hug, soot grey, gold on a tow line
      const mark = (c, a, key) => {
        const rr = 2.0 + 0.18 * Math.sin(t * 7);
        if (key && decal(key, x, y + 0.07, z, (rr + 0.3) / DECAL_RING, t * 0.6, 1)) return;   // astra's rendered marks (TV: pop_mark_*)
        blendOn(); drawAt(u.cyl, [x, y + 0.07, z], 0, 0, [rr, 0.02, rr], c, 0.8, a); blendOff();
      };
      if (!own) {
        if (fx & FX.love) mark(tc(P.pink), 0.3 + 0.12 * Math.sin(t * 8), 'hug');
        if (fx & FX.soot) mark(tc(hex('2A2630')), 0.4, 'soot');
        if (fx & FX.towed) mark(C.gold, 0.35 + 0.15 * Math.sin(t * 12), 'tow');
      }
      if (!own && (fx & FX.boost) && kt.s < 3) {
        const bx = -Math.sin(kt.h), bz = Math.cos(kt.h);
        blendOn(); drawAt(u.flame, [x + bx * 1.8, y + 0.6, z + bz * 1.8], kt.h, 0, [0.7, 0.7, 0.6 + 0.25 * Math.sin(t * 50 + kt.id)], { a: hex('FF8A1F'), b: hex('FFC93C') }, 1, 0.6); blendOff();
      }
    }
    const drawKart = (kt, own, far = false) => {
      if (kt.s >= 5 && kt.s !== 7 && kt.s !== 9) return;           // knocked out, gone, a wound-down gremlin: nothing to see
      if (kt.iv > 0 && ((state.t * 12) | 0) % 2 === 0) return;      // invulnerable: blinks
      const c = slotCol(kt.paint || kt.slot), L = CAR_LOOK[kt.car] || CAR_LOOK[0], pitch = kt.pitch || 0;
      const camD = Math.hypot(kt.x - camPos[0], kt.z - camPos[2]);
      if (kt.s === 7) {                                             // a gremlin: a small imp, the owner's colour as a bobble
        drawAt(meshes.u.gremlin, [kt.x, kt.y, kt.z], kt.h, pitch, [1, 1, 1], c, 0, kt.gh ? 0.6 : 1);
      } else if (far) {
        // a kart past the detailed ones (the nearest few): its light body, one draw, so its balloons still sit on a kart
        drawAt(meshes.kart[kt.car] || meshes.kart[0], [kt.x, kt.y, kt.z], kt.h, pitch, [1, 1, 1], c, 0, kt.gh ? 0.55 : 1);
      } else {
        const roll2 = own ? Math.max(-0.12, Math.min(0.12, (state.steer || 0) * -0.06)) : 0;
        const seat = full && full.kart(kt, c, pitch, roll2, wheels, own, wdt, own ? 0 : Math.hypot(kt.x - camPos[0], kt.z - camPos[2]), { alpha: kt.gh ? 0.55 : 1, fade: own ? [0, 0] : [3.5, 8], ground: groundFor(kt) });
        if (seat) {                                                 // the car glb and its driver: the player's avatar (the simple one only while it loads)
          if (!full.avatar(avatarOf(own ? -1 : kt.id), seat, kt.h, pitch, roll2, { alpha: kt.gh ? 0.55 : 1, fade: own ? [0, 0] : [3.5, 8] }))
            drawAt(meshes.driver, [seat.x, seat.y, seat.z], kt.h, pitch, [1, 1, 1], c, 0, kt.gh ? 0.55 : 1, roll2);
        }
        else {
          drawAt(meshes.kart[kt.car] || meshes.kart[0], [kt.x, kt.y, kt.z], kt.h, pitch, [1, 1, 1], c, 0, kt.gh ? 0.55 : 1, roll2);
          if (L.wheel > 0) drawWheels(kt, L, pitch, own);
        }
      }
      // the balloons, on every kart drawn at any distance (they are its score): the latex ones on Standard and High (popballoons.js, a near and a
      // far mesh, strings near), the light faceted bunch on Low and Basic
      const nb = Math.max(0, Math.min(5, kt.b | 0));
      if (nb > 0 && kt.s !== 3 && kt.s !== 7) {
        const blink = nb === 1 && ((state.t * 6) | 0) % 2 === 0;
        if (latex && !full.lite) {
          const sp = kt.sp || 0;
          latex.kart(own ? -1 : kt.id, { x: kt.x, y: kt.y, z: kt.z, h: kt.h, vx: own ? me.vx : sp * Math.sin(kt.h), vz: own ? me.vz : -sp * Math.cos(kt.h) }, c.a, nb, state.t, wdt, camD, blink ? 0.3 : 0);
        } else {
          const sway = Math.sin(state.t * 3 + (kt.id | 0)) * 0.05 + Math.max(-0.2, Math.min(0.2, (own ? me.vx * Math.cos(kt.h) + me.vz * Math.sin(kt.h) : 0) * 0.004));
          drawAt(meshes.u.balloons[nb], [kt.x, kt.y, kt.z], kt.h, pitch, [1, 1, 1], c, blink ? 0.5 : 0, 1, sway);
        }
      }
      if (kt.s !== 7 && !far) {
        const fx =kt.fx | 0, mirror = kt.mi > 0 || (fx & FX.mirror) !== 0, t = state.t;
        if (kt.sh > 0 || kt.ho > 0) {
          blendOn();
          if (kt.sh > 0) drawAt(meshes.u.sphere, [kt.x, kt.y + 1.0, kt.z], 0, 0, [2.0, 1.5, 2.0], tc(P.blue), 0.5, 0.28);
          if (kt.sh > 0) { blendOff(); fit('popCap', [kt.x, kt.y + 2.48, kt.z], 0, 0, 1); blendOn(); }   // the bauble's gold crown on the glass
          if (kt.ho > 0 && fit('popHolly', [kt.x, kt.y + 0.35, kt.z], t * 1.6, 0, 1)) { /* astra's holly wreath */ }
          else if (kt.ho > 0) drawAt(meshes.u.cyl, [kt.x, kt.y + 0.5, kt.z], t * 3, 0, [1.9, 0.18, 1.9], tc(P.pine2), 0.5, 0.55);
          blendOff();
        }
        statusPieces(kt, own, fx, mirror, t);
      }
      const gy = kt.s === 2 ? (() => { const g = model.groundAt(kt.x, kt.z, kt.y + 0.6, dyn); return g.has ? g.y : null; })() : kt.y;
      // a soft oval contact shadow a little larger than the footprint (kartfx.js SoftShadows, one draw after the karts); fainter and wider in the air
      if (gy != null && kt.s !== 3) {
        const L = CAR_LOOK[kt.car] || CAR_LOOK[0], small = kt.s === 9 ? 0.6 : 1;
        shadows.add(kt.x, gy + 0.04, kt.z, kt.h, (L.body[0] / 2 + 0.4) * small, (L.body[2] / 2 + 0.5) * small, kt.y - gy, 0.55);
      }
    };
    // before the start (state.preload: the practice and the countdown) every racer's car and avatar loads, seen or not, so the race's first
    // frame draws the whole grid in full models (models3d.js preloadKart; a no-op once loaded)
    if (full && state.preload) { full.preloadKart(me.car, avatarOf(-1), true); for (const o of state.others) full.preloadKart(o.car, avatarOf(o.id)); }
    shadows.begin();
    if (latex) latex.begin();
    const maxOthers = opts.maxOthers || ([6, 10, 14][detail] ?? 10);
    let n = 0;
    for (const o of state.others) {
      const d = Math.hypot(o.x - me.x, o.z - me.z);
      if (d > fogFar * 0.95 || !vis(o.x, o.y + 1.5, o.z, 3.5)) continue;
      // past the nearest few: a light body and its balloons (never hidden: they are the score), no tag or status pieces
      if (n >= maxOthers) { drawKart(o, false, true); continue; }
      n++;
      gl.uniform2f(U.uFade, 3.5, 8);                 // a rival right next to the camera dissolves instead of filling the screen
      drawKart(o, false);
      gl.uniform2f(U.uFade, 0, 0);
      project(o.x, o.y + TAG_ANCHOR, o.z, o.id, d, false, o.b);
    }
    drawKart({ ...me, h: me.psi, id: -1, slot: state.myslot, paint: state.mypaint }, true);
    project(me.x, me.y + TAG_ANCHOR, me.z, -1, 0, true, me.b);
    shadows.draw(VP);
    if (latex) latex.draw({ VP, view, cam: camPos, light: LIGHT, sunCol: [1, 0.97, 0.92], amb: 0.6, fog: FOG, fogR: [fogFar * 0.35, fogFar], now: state.t, dt: wdt });
    gl.useProgram(prog.p);

    // snow thrown up by the wheels: own kart and the nearest rivals
    {
      const SURF_SPRAY = [0.05, 1, 1.4, 0.3, 0.1, 0.05, 1, 0.5, 0.8, 0, 0];   // the plowed asphalt (road) throws next to nothing
      const grounded = me.s === 0 || me.s === 1, wm = wheels.m.get(-1);
      if (grounded && wm) spray.emit(-1, wdt, me.x, me.y, me.z, me.psi, wm.v, me.s === 1 ? 0.7 : Math.min(0.5, Math.abs(state.steer || 0) * 0.3), SURF_SPRAY[me.surf ?? 1] ?? 0.5, 0.8, 1.1);
      let nn = 0;
      for (const o of state.others) {
        if (nn >= 4) break;
        const ow = wheels.m.get(o.id);
        if (!ow || o.s === 2 || o.s >= 3 || Math.hypot(o.x - me.x, o.z - me.z) > 60) continue;
        nn++;
        spray.emit(o.id, wdt, o.x, o.y, o.z, o.h, ow.v, Math.min(0.5, Math.abs(ow.steer) * 1.2), SURF_SPRAY[model.surfaceAt(o.x, o.z, o.y, model.groundAt(o.x, o.z, o.y + 0.9, null))] ?? 0.5, 0.8, 1.1);
      }
      spray.update(wdt);
      spray.draw(VP, H, [0.97, 0.99, 1]);
      gl.useProgram(prog.p);                     // the spray has its own program: the flame, sparks, effects and the rim below need ours back
      sweepT += wdt; if (sweepT > 1) { sweepT = 0; wheels.sweep(); }
    }
    // boost flame and drift sparks on the own kart
    const back = [-Math.sin(me.psi), Math.cos(me.psi)], side = [Math.cos(me.psi), Math.sin(me.psi)];
    if (me.boost > 0 && me.s < 3) { blendOn(); drawAt(meshes.u.flame, [me.x + back[0] * 1.9, me.y + 0.7, me.z + back[1] * 1.9], me.psi, me.pitch || 0, [0.85, 0.85, 0.75 + 0.3 * Math.sin(state.t * 60)], { a: hex('FF8A1F'), b: hex('FFC93C') }, 1, 0.7); blendOff(); }
    if (me.tier > 0 && me.s < 3) {
      const tcol = [null, hex('38B6FF'), hex('FFC93C'), hex('F2364B')][me.tier];
      for (let i = 0; i < 8; i++) {
        const ph = (state.t * 9 + i * 0.37) % 1, sd = i % 2 ? 1 : -1;
        drawAt(meshes.u.spark, [me.x + back[0] * (1.1 + ph * 0.9) + side[0] * sd * (0.9 + ph * 0.5), me.y + 0.25 + ph * 0.6, me.z + back[1] * (1.1 + ph * 0.9) + side[1] * sd * (0.9 + ph * 0.5)], 0, 0, [1.4 - ph, 1.4 - ph, 1.4 - ph], tc(tcol), 1);
      }
    }

    drawBursts(state.t, vis);
    // wound-down gremlins carry astra's brass wind-up key, turning slowly (TV: PopKartRig.UpdateKey)
    for (const o of state.others) if (o.s === 9 && vis(o.x, o.y + 1, o.z, 2)) fit('popKey', [o.x, o.y + 1.2, o.z], state.t * 1.2, Math.PI / 2, 0.8);
    drawTowRopes(state, vis);
    if (debris) { debris.update(wdt); debris.draw(VP, H, [1, 1, 1]); if (debris.drawn) ourProg(); }

    // translucent last: the frosted curb at the rim (only the stretch near the camera matters, but one ring is one draw) and the cocoa flood outside the open zone
    blendOn();
    if (state.zr > 0 && state.zr < model.rimRadius - 0.5) {
      const fm = floodMesh(state.zr);
      mTRS(model4, [0, 0.12, 0], [0, 0, 0, 1], [1, 1, 1]); gl.uniformMatrix4fv(U.uModel, false, model4);
      tint(C.cocoa.a, C.cocoa.b); gl.uniform1f(U.uEmit, 0.2); gl.uniform1f(U.uAlpha, 0.66); drawDyn(fm);
      // a pulsing wall at the edge
      const pulse = 0.55 + 0.25 * Math.sin(state.t * 6);
      for (let k = 0; k < 1; k++) { mTRS(model4, [0, 0, 0], [0, 0, 0, 1], [state.zr / model.rimRadius, 0.55, state.zr / model.rimRadius]); gl.uniformMatrix4fv(U.uModel, false, model4); tint(P.red, P.red); gl.uniform1f(U.uEmit, 0.9); gl.uniform1f(U.uAlpha, 0.18 * pulse); drawDyn(meshes.rimWall); }
    }
    mTRS(model4, [0, 0, 0], [0, 0, 0, 1], [1, 1, 1]); gl.uniformMatrix4fv(U.uModel, false, model4);
    tint(P.ice, P.ice); gl.uniform1f(U.uEmit, 0.4); gl.uniform1f(U.uAlpha, 0.22); drawDyn(meshes.rimCurb);
    blendOff();
    perf.drawMs = performance.now() - t0; perf.jsMs = perf.drawMs;
    framePacing(dt);
  }

  // Santa through the full models: the sleigh glb (fly_loop) and the gift box present in place of the light meshes (and the gift chute)
  function santaDraw(mesh, t, yaw, pitch, scale, tn, emit = 0, alpha = 1, roll = 0) {
    if (mesh === meshes.sleigh && full.fit('sleigh', t, yaw, pitch, scale)) return;
    if (mesh === meshes.gift && full.fit('present', t, yaw, pitch, scale, { alpha })) return;
    if (mesh === meshes.chute && full.fit('chute', t, yaw, pitch, scale)) return;
    drawAt(mesh, t, yaw, pitch, scale, tn, emit, alpha, roll);
  }

  function framePacing(dt) {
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
    /** The ground (terrain or a solid's top) under (x, z) below y: { has, y } (the TV view's lens floor). */
    groundAt: (x, z, y) => model.groundAt(x, z, y, dyn),
    /** draws / verts / tris of the last frame (static chunks drawn + the dynamic meshes), the JS time of the last render call. */
    stats: () => ({ w: W, h: H, res: +res.toFixed(2), dprCap, detail, drawMs: +perf.drawMs.toFixed(2), jsMs: +perf.jsMs.toFixed(2), draws: seen.draws, staticDraws: seen.staticDraws, dynDraws: seen.dyn, verts: seen.verts, tris: seen.tris,
      chunks: seen.chunks, chunksTotal: meshes.track.total + meshes.props.total, vertsTotal: meshes.track.verts + meshes.props.verts, trisTotal: meshes.track.tris + meshes.props.tris, spray: spray.drawn, cull: !noCull, frames: perf.frames, avgIntervalMs: +perf.avgInterval.toFixed(1),
      models: full ? full.stats() : { mode: 'light' }, balloons: latex && !full.lite ? latex.stats() : null,
      scenery: scenery ? { level, ready: scenery.ready, ground: !!(groundPass && groundPass.ready), band: !!(backdrop && backdrop.ready), ...scenery.stats, groundKb: groundPass ? groundPass.stats.kb : 0, bandKb: backdrop ? backdrop.stats.kb : 0 } : null }),
    setDetail(d) { detail = Math.max(0, Math.min(2, d | 0)); },
    destroy() { destroyed = true; if (ro) ro.disconnect(); offRes(); if (scenery) scenery.destroy(); if (groundPass) groundPass.destroy(); if (backdrop) backdrop.destroy(); if (full) full.destroy(); const x = gl.getExtension('WEBGL_lose_context'); if (x) x.loseContext(); },
  };
}
