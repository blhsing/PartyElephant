// Party Elephant phone page: Santa's sleigh, reindeer and the gifts he drops, as box meshes for the WebGL views (rally3d.js, pop3d.js),
// plus the shared draw call. The flight and the gifts come from santa.js (SantaState.sleigh / giftsAt at the server tick of the shown kart).
import { Geo, hex } from './gl3d.js';

const C = (h, a = 1) => { const c = hex(h); return [c[0], c[1], c[2], a]; };
const RED = C('D7263D'), GOLD = C('FFC93C'), WHITE = C('FFF6E5'), BROWN = C('7A4B2B'), DARK = C('2A2433'), SKIN = C('F2C9A0'), NOSE = C('FF2E2E'), SACK = C('9B6B3F'), GREEN = C('1F9A5A');

/** The sleigh with Santa and his sack, pulled by four reindeer (Rudolph in front with the red nose). Forward is -Z (heading 0 = north). */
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
  // reins
  for (const sx of [-1, 1]) g.box([0.05, 0.05, 6.4], [sx * 0.45, 1.6, -4.0], GOLD);
  // reindeer: two pairs, then Rudolph
  const deer = (x, z, nose) => {
    g.box([0.55, 0.6, 1.5], [x, 1.5, z], BROWN);
    g.box([0.35, 0.5, 0.35], [x, 2.0, z - 0.8], BROWN, [-30, 0, 0]);
    g.box([0.4, 0.38, 0.55], [x, 2.25, z - 1.05], BROWN);
    g.box([0.18, 0.18, 0.18], [x, 2.2, z - 1.35], nose ? NOSE : DARK);
    for (const sx of [-1, 1]) { g.box([0.06, 0.45, 0.06], [x + sx * 0.15, 2.6, z - 0.95], SKIN, [0, 0, sx * 25]); g.box([0.06, 0.06, 0.3], [x + sx * 0.25, 2.8, z - 0.95], SKIN); }
    for (const lx of [-0.2, 0.2]) for (const lz of [-0.55, 0.55]) g.box([0.14, 0.8, 0.14], [x + lx, 0.95, z + lz], BROWN, [lz < 0 ? -35 : 35, 0, 0]);
    g.box([0.6, 0.12, 0.2], [x, 1.85, z - 0.3], RED);              // collar with a bell
    g.box([0.16, 0.16, 0.16], [x, 1.7, z - 0.42], GOLD);
  };
  deer(-0.55, -3.0, false); deer(0.55, -3.0, false); deer(-0.55, -5.4, false); deer(0.55, -5.4, false); deer(0, -7.8, true);
  return g;
}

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

/** Draws the sky for one frame. `drawAt(mesh, pos, yaw, pitch, scale, tint, emit, alpha)` is the renderer's own; `meshes` holds sleigh/gift/chute;
 *  `santa` is the render state's {sleigh, gifts}; `near(x, z)` says whether a point is worth drawing (distance and frustum). */
export function drawSanta(santa, meshes, drawAt, neutral, t, near) {
  if (!santa) return 0;
  let n = 0;
  const s = santa.sleigh;
  if (s && near(s.x, s.y, s.z, 10)) { drawAt(meshes.sleigh, [s.x, s.y + Math.sin(t * 2.6) * 0.5, s.z], s.h, Math.sin(t * 1.3) * 0.05, 1.5, neutral); n++; }
  for (const g of santa.gifts || []) {
    if (!near(g.x, g.y, g.z, 3)) continue;
    n++;
    if (g.landed) { drawAt(meshes.gift, [g.x, g.y + 0.05 + Math.abs(Math.sin(t * 2 + g.id)) * 0.12, g.z], t * 0.8 + g.id, 0, 1, neutral, 0, g.fade ?? 1); continue; }
    drawAt(meshes.gift, [g.x, g.y, g.z], g.spin, Math.sin(g.spin) * 0.3, 1, neutral);
    drawAt(meshes.chute, [g.x, g.y, g.z], g.spin * 0.3, 0, 1, neutral);
  }
  return n;
}
