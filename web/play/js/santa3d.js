// Party Elephant phone page: Santa's sleigh, reindeer and the gifts he drops, as box meshes for the WebGL views (rally3d.js, pop3d.js),
// plus the shared draw call. The flight and the gifts come from santa.js (SantaState.sleigh / giftsAt at the server tick of the shown kart).
// The team is a chain (as on the TV, SantaFlyover): the sleigh and every reindeer pair sit on the flown curve at their own distance along it,
// each turned to the curve there, so the lead turns first and the others follow it one by one; the straps are drawn between them per frame.
import { Geo, hex } from './gl3d.js';

const C = (h, a = 1) => { const c = hex(h); return [c[0], c[1], c[2], a]; };
const RED = C('D7263D'), GOLD = C('FFC93C'), WHITE = C('FFF6E5'), BROWN = C('7A4B2B'), DARK = C('2A2433'), SKIN = C('F2C9A0'), NOSE = C('FF2E2E'), SACK = C('9B6B3F'), GREEN = C('1F9A5A');
const LEATHER = C('5B3624');

/** The sleigh with Santa and his sack (the reindeer are their own meshes, buildDeerPairGeo / buildRudolphGeo). Forward is -Z (heading 0 = north). */
export function buildSleighGeo() {
  const g = new Geo();
  // sleigh: body, curled front, runners
  g.box([2.0, 0.9, 3.0], [0, 0.9, 0.6], RED);
  g.box([2.1, 0.25, 3.1], [0, 1.4, 0.6], GOLD);
  g.box([2.0, 1.2, 0.5], [0, 1.2, -0.95], RED, [-20, 0, 0]);
  for (const sx of [-1, 1]) { g.box([0.15, 0.15, 3.8], [sx * 0.8, 0.2, 0.4], GOLD); g.box([0.15, 0.7, 0.15], [sx * 0.8, 0.5, -1.4], GOLD); g.box([0.15, 0.6, 0.15], [sx * 0.8, 0.5, 1.8], GOLD); }
  // Santa: body, belt, head, beard, hat with its bobble
  g.box([1.1, 1.2, 0.9], [0, 1.95, 0.9], RED);
  g.box([1.15, 0.2, 0.95], [0, 1.7, 0.9], DARK);
  g.box([0.6, 0.55, 0.55], [0, 2.8, 0.85], SKIN);
  g.box([0.65, 0.45, 0.3], [0, 2.6, 0.55], WHITE);
  g.box([0.7, 0.2, 0.65], [0, 3.1, 0.85], WHITE);
  g.box([0.5, 0.45, 0.5], [0, 3.35, 0.9], RED, [12, 0, 0]);
  g.box([0.22, 0.22, 0.22], [0, 3.55, 1.15], WHITE);
  for (const sx of [-1, 1]) g.box([0.3, 0.9, 0.3], [sx * 0.65, 2.1, 0.5], RED, [50, 0, 0]);   // arms on the reins
  // the sack of presents behind him, with a few peeking out
  g.box([1.2, 1.1, 1.0], [0, 1.9, 1.75], SACK);
  g.box([0.45, 0.45, 0.45], [-0.25, 2.6, 1.7], GREEN, [0, 20, 0]);
  g.box([0.4, 0.4, 0.4], [0.3, 2.55, 1.85], GOLD, [0, -15, 0]);
  return g;
}

function deer(g, x, z, nose) {
  g.box([0.55, 0.6, 1.5], [x, 1.5, z], BROWN);
  g.box([0.35, 0.5, 0.35], [x, 2.0, z - 0.8], BROWN, [-30, 0, 0]);
  g.box([0.4, 0.38, 0.55], [x, 2.25, z - 1.05], BROWN);
  g.box([0.18, 0.18, 0.18], [x, 2.2, z - 1.35], nose ? NOSE : DARK);
  for (const sx of [-1, 1]) { g.box([0.06, 0.45, 0.06], [x + sx * 0.15, 2.6, z - 0.95], SKIN, [0, 0, sx * 25]); g.box([0.06, 0.06, 0.3], [x + sx * 0.25, 2.8, z - 0.95], SKIN); }
  for (const lx of [-0.2, 0.2]) for (const lz of [-0.55, 0.55]) g.box([0.14, 0.8, 0.14], [x + lx, 0.95, z + lz], BROWN, [lz < 0 ? -35 : 35, 0, 0]);
  g.box([0.6, 0.12, 0.2], [x, 1.85, z - 0.3], RED);              // collar with a bell
  g.box([0.16, 0.16, 0.16], [x, 1.7, z - 0.42], GOLD);
}

/** A harnessed pair of reindeer, centred on the gangline at the origin. */
export function buildDeerPairGeo() { const g = new Geo(); deer(g, -0.55, 0, false); deer(g, 0.55, 0, false); return g; }
/** Rudolph with the red nose, at the origin. */
export function buildRudolphGeo() { const g = new Geo(); deer(g, 0, 0, true); return g; }
/** A strap: a unit box (drawn stretched between two points). */
export function buildStrapGeo() { const g = new Geo(); g.box([1, 1, 1], [0, 0, 0], LEATHER); return g; }

/** A wrapped present with a ribbon cross and a bow; a small parachute ribbon above it while falling is drawn as a second mesh. */
export function buildGiftGeo() {
  const g = new Geo();
  g.box([1.1, 1.0, 1.1], [0, 0.5, 0], GREEN);
  g.box([0.22, 1.04, 1.14], [0, 0.5, 0], RED);
  g.box([1.14, 1.04, 0.22], [0, 0.5, 0], RED);
  g.box([0.5, 0.25, 0.25], [0, 1.1, 0], GOLD, [0, 45, 25]);
  g.box([0.5, 0.25, 0.25], [0, 1.1, 0], GOLD, [0, -45, -25]);
  return g;
}

/** The ribbon parachute (a flat canopy on four strings) above a falling gift. */
export function buildChuteGeo() {
  const g = new Geo();
  g.box([1.8, 0.12, 1.8], [0, 2.6, 0], C('FF9AA5'));
  g.box([1.2, 0.3, 1.2], [0, 2.75, 0], WHITE);
  for (const sx of [-1, 1]) for (const sz of [-1, 1]) g.box([0.04, 1.6, 0.04], [sx * 0.45, 1.85, sz * 0.45], WHITE, [sz * 18, 0, -sx * 18]);
  return g;
}

// ---------------------------------------------------------------- the team as a chain

/** The glb team (sky_santa_sleigh, rally_real_santa.team): groups (distance d ahead of the sleigh along the team axis, model metres; the glb nodes
 *  they move) and the straps between them, in sleigh-local scene coordinates (forward -Z, unscaled). A strap end is [group, point]; a fractional
 *  group blends the two frames (the reins between the sleigh and the first pair). Kept in step with SantaFlyover.GlbTeam. */
export const GLB_TEAM = (() => {
  const PAIRS = [-4.3, -6.8, -9.3, -11.8], LEAD = -14.3;
  const B = (x, y, z) => [-x, z, y];                                    // Blender -> scene (the glb +Z front turned to -Z)
  const zg = (y) => 0.62 + 0.33 * (-1.75 - y) / 12.35;                  // height of the straight gangline at Blender y
  const groups = [{ d: 0 }, ...PAIRS.map((y, k) => ({ d: -y, nodes: ['Deer' + (2 * k + 1), 'Deer' + (2 * k + 2)] })), { d: -LEAD, nodes: ['Rudolph'] }];
  const straps = [];
  let prev = [0, B(0, -1.75, 0.62)];
  PAIRS.forEach((y, k) => {
    const g = k + 1, R = [g, B(0, y + 0.8, zg(y + 0.8))], F = [g, B(0, y - 0.9, zg(y - 0.9))];
    straps.push({ a: prev, b: R, r: 0.026 }, { a: R, b: F, r: 0.026 });
    prev = F;
    for (const x of [-0.75, 0.75]) {
      const p0 = [g, B(0, y + 0.8, 0.78)], p1 = [g, B(x * 0.9, y + 0.15, 0.82)], p2 = [g, B(x, y - 0.45, 1.05)];
      straps.push({ a: p0, b: p1, r: 0.02 }, { a: p1, b: p2, r: 0.02 });
    }
  });
  straps.push({ a: prev, b: [PAIRS.length + 1, B(0, LEAD + 0.2, 0.95)], r: 0.026 });
  for (const x of [-0.75, 0.75]) {
    const a = [0, B(0.22, -0.2, 1.18)], m = [0.5, B(x * 0.5, -2.5, 1.2)], e = [1, B(x, PAIRS[0] - 0.9, 1.5)];
    straps.push({ a, b: m, r: 0.014 }, { a: m, b: e, r: 0.014 });
  }
  return { groups, straps };
})();

/** The light team (buildSleighGeo + pairs + Rudolph). */
export const LIGHT_TEAM = (() => {
  const D = [3.0, 5.4], LEAD = 7.8;
  const groups = [{ d: 0 }, ...D.map((d) => ({ d })), { d: LEAD }];
  const straps = [];
  let prev = [0, [0, 1.3, -1.6]];
  D.forEach((d, k) => {
    const g = k + 1, R = [g, [0, 1.45, -d + 0.9]], F = [g, [0, 1.5, -d - 0.7]];
    straps.push({ a: prev, b: R, r: 0.05 }, { a: R, b: F, r: 0.05 });
    prev = F;
    for (const x of [-0.55, 0.55]) straps.push({ a: R, b: [g, [x, 1.8, -d - 0.3]], r: 0.04 });
  });
  straps.push({ a: prev, b: [D.length + 1, [0, 1.6, -LEAD + 0.8]], r: 0.05 });
  for (const x of [-0.45, 0.45]) straps.push({ a: [0, [x, 2.0, 0.25]], b: [1, [x * 1.2, 1.85, -D[0] - 0.3]], r: 0.035 });
  return { groups, straps };
})();

/** v rotated by Ry(-yaw) * Rx(pitch) * Rz(roll) (the views' drawAt order). */
function rot(v, yaw, pitch, roll) {
  let [x, y, z] = v;
  if (roll) { const c = Math.cos(roll), s = Math.sin(roll); [x, y] = [x * c - y * s, x * s + y * c]; }
  if (pitch) { const c = Math.cos(pitch), s = Math.sin(pitch); [y, z] = [y * c - z * s, y * s + z * c]; }
  const c = Math.cos(-yaw), s = Math.sin(-yaw);
  return [x * c + z * s, y, -x * s + z * c];
}

/**
 * The frames of the team at the sleigh `s` (SantaState.sleigh: x y z h, and curve + s when flying a path) for a team spec at `scale`:
 * { groups: [{ pos (the group's point on the curve), origin (where the whole model would sit to put this group there), yaw, pitch, roll }],
 *   point(g, p) -> world position of sleigh-local point p riding with group g (fractional g blends) }.
 */
export function teamPose(s, spec, scale, t) {
  const groups = spec.groups.map((gr, i) => {
    const d = gr.d * scale, k = d;
    let pos, yaw, pitch = 0, roll = 0;
    if (s.curve) {
      const at = s.s + d, hd = s.curve.heading(at, 3);
      pos = s.curve.at(at); yaw = hd.yaw; pitch = Math.max(-0.35, Math.min(0.35, hd.pitch));
      // bank into the turn (the yaw rate along the curve), like the TV
      const a = s.curve.heading(at - 4, 3).yaw, b = s.curve.heading(at + 4, 3).yaw;
      let dy = b - a; dy = Math.atan2(Math.sin(dy), Math.cos(dy));
      roll = -Math.max(-0.3, Math.min(0.3, (dy / 8) * 5));
    } else {
      pos = [s.x + Math.sin(s.h) * d, s.y, s.z - Math.cos(s.h) * d]; yaw = s.h;
    }
    const bob = Math.sin(t * 2.6 - k * 0.12) * 0.5;
    pos = [pos[0], pos[1] + bob, pos[2]];
    if (i === 0) { pitch += Math.sin(t * 1.3) * 0.05; roll += Math.sin(t * 0.9) * 0.06; }
    const o = rot([0, 0, d], yaw, pitch, roll);
    return { pos, origin: [pos[0] + o[0], pos[1] + o[1], pos[2] + o[2]], yaw, pitch, roll };
  });
  const one = (g, p) => { const G = groups[g], v = rot([p[0] * scale, p[1] * scale, p[2] * scale], G.yaw, G.pitch, G.roll); return [G.origin[0] + v[0], G.origin[1] + v[1], G.origin[2] + v[2]]; };
  const point = (g, p) => {
    const lo = Math.floor(g), f = g - lo;
    if (f < 1e-6) return one(lo, p);
    const a = one(lo, p), b = one(lo + 1, p);
    return [a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f];
  };
  return { groups, point, scale, spec };
}

/** The straps of a posed team, drawn as stretched boxes with drawAt. */
function drawStraps(team, spec, meshes, drawAt, neutral) {
  if (!meshes.strap) return;
  for (const st of spec.straps) {
    const a = team.point(st.a[0], st.a[1]), b = team.point(st.b[0], st.b[1]);
    const dx = b[0] - a[0], dy = b[1] - a[1], dz = b[2] - a[2], len = Math.hypot(dx, dy, dz), hz = Math.hypot(dx, dz);
    if (len < 1e-3) continue;
    const w = st.r * 2 * team.scale;
    drawAt(meshes.strap, [(a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2], Math.atan2(dx, -dz), Math.atan2(dy, Math.max(1e-4, hz)), [w, w, len], neutral);
  }
}

/** Draws the sky for one frame. `drawAt(mesh, pos, yaw, pitch, scale, tint, emit, alpha)` is the renderer's own; `meshes` holds sleigh/pair/
 *  rudolph/strap/gift/chute; `santa` is the render state's {sleigh, gifts}; `near(x, y, z, r)` says whether a point is worth drawing (distance
 *  and frustum). `full` (optional, full models): { ready() -> bool, scale, draw(team) -> bool } draws the glb team from the posed frames. */
export function drawSanta(santa, meshes, drawAt, neutral, t, near, full = null) {
  if (!santa) return 0;
  let n = 0;
  const s = santa.sleigh;
  if (s && near(s.x, s.y, s.z, 22)) {
    const glb = !!(full && full.ready());
    const spec = glb ? GLB_TEAM : LIGHT_TEAM, team = teamPose(s, spec, glb ? full.scale : 1.5, t);
    if (!(glb && full.draw(team))) {
      const G = team.groups;
      drawAt(meshes.sleigh, G[0].pos, G[0].yaw, G[0].pitch, 1.5, neutral, 0, 1, G[0].roll);
      for (let i = 1; i < G.length; i++) {
        const m = i === G.length - 1 ? meshes.rudolph : meshes.pair;
        if (m) drawAt(m, G[i].pos, G[i].yaw, G[i].pitch, 1.5, neutral, 0, 1, G[i].roll);
      }
      drawStraps(team, LIGHT_TEAM, meshes, drawAt, neutral);
    } else drawStraps(team, GLB_TEAM, meshes, drawAt, neutral);
    n++;
  }
  for (const g of santa.gifts || []) {
    if (!near(g.x, g.y, g.z, 3)) continue;
    n++;
    if (g.landed) { drawAt(meshes.gift, [g.x, g.y + 0.05 + Math.abs(Math.sin(t * 2 + g.id)) * 0.12, g.z], t * 0.8 + g.id, 0, 1, neutral, 0, g.fade ?? 1); continue; }
    drawAt(meshes.gift, [g.x, g.y, g.z], g.spin, Math.sin(g.spin) * 0.3, 1, neutral);
    drawAt(meshes.chute, [g.x, g.y, g.z], g.spin * 0.3, 0, 1, neutral);
  }
  return n;
}
