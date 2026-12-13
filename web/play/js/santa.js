// Party Elephant phone page: Santa's flyover (Jingle Rally and Jingle Pop), shared by the drive screens and renderers (no DOM: runs under node).
// Port of SantaSky / SantaPath (src/PartyElephant.Core/Minigames/Common/SantaSky.cs). The view's `sa` (SantaWire) carries the sleigh's path
// and the gifts that have left the sleigh: [id, x, y, z, dropTick, landTick, expireTick] each. An absent `sa` means "unchanged"; an empty one
// (i 0, no path, no gifts) means the sky and the road are clear.

export const GIFT_WORDS = 7;
export const PICK_RADIUS = 1.9, PICK_HEIGHT = 1.8;
/** SantaSky.TakeCooldownTicks: after a take, no other gift for 3 s. */
export const TAKE_COOLDOWN = 180;

/** Normalises a view's `sa`: undefined when absent (keep what you have), else {i, t0, t1, p: number[] | null, g: [{id,x,y,z,dt,lt,et}]}. */
export function parseSanta(sa) {
  if (sa == null || typeof sa !== 'object') return undefined;
  const n = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : 0);
  const p = Array.isArray(sa.p) && sa.p.length >= 6 ? sa.p.map(n) : null;
  const g = [];
  const a = Array.isArray(sa.g) ? sa.g : [];
  for (let o = 0; o + GIFT_WORDS <= a.length; o += GIFT_WORDS)
    g.push({ id: n(a[o]), x: n(a[o + 1]), y: n(a[o + 2]), z: n(a[o + 3]), dt: n(a[o + 4]), lt: n(a[o + 5]), et: n(a[o + 6]) });
  return { i: n(sa.i), t0: n(sa.t0), t1: n(sa.t1), p, g };
}

const seg = (p, a, b) => Math.hypot(p[b] - p[a], p[b + 1] - p[a + 1], p[b + 2] - p[a + 2]);

/** SantaPath.Length. */
export function pathLength(p) { let l = 0; for (let i = 3; i + 2 < p.length; i += 3) l += seg(p, i - 3, i); return l; }

/** SantaPath.At: the point at fraction u (0..1) of the path's length, as [x, y, z]. */
export function pathAt(p, u) {
  if (!p || p.length < 3) return [0, 0, 0];
  if (p.length < 6) return [p[0], p[1], p[2]];
  const want = Math.min(1, Math.max(0, u)) * pathLength(p);
  let acc = 0;
  for (let i = 3; i + 2 < p.length; i += 3) {
    const l = seg(p, i - 3, i);
    if (acc + l >= want || i + 5 >= p.length) {
      const f = l > 1e-5 ? Math.min(1, Math.max(0, (want - acc) / l)) : 0;
      return [p[i - 3] + (p[i] - p[i - 3]) * f, p[i - 2] + (p[i + 1] - p[i - 2]) * f, p[i - 1] + (p[i + 2] - p[i - 1]) * f];
    }
    acc += l;
  }
  const k = p.length - 3;
  return [p[k], p[k + 1], p[k + 2]];
}

/** SantaSky.Touching: the first gift (in list order) that a kart at (x, y, z) picks up at `tick`, skipping ids in `taken`; null when none. */
export function touching(gifts, tick, x, y, z, taken) {
  if (!gifts) return null;
  for (const g of gifts) {
    if (taken && taken[g.id] != null) continue;
    if (tick < g.lt || tick >= g.et) continue;
    const dx = x - g.x, dz = z - g.z;
    if (dx * dx + dz * dz < PICK_RADIUS * PICK_RADIUS && Math.abs(y - g.y) < PICK_HEIGHT) return g;
  }
  return null;
}

/** The phone's copy of the sky: fed by every view, read by the renderers at the server tick they draw. */
export class SantaState {
  constructor() { this.reset(); }
  reset() { this.sa = null; this.pass = 0; this.newPassAt = -1; this.newPass = 0; this.taken = {}; }
  /** A parsed `sa` (or undefined) from the view of server tick `k`. Returns true when a new pass began (banner + "Ho ho ho!"). */
  feed(sa, k) {
    if (sa === undefined) return false;
    this.sa = sa;
    const ids = new Set(sa.g.map((g) => g.id));
    for (const id of Object.keys(this.taken)) if (!ids.has(Number(id))) delete this.taken[id];
    if (sa.i > 0 && sa.i !== this.pass) { this.pass = sa.i; this.newPass = sa.i; this.newPassAt = k; return true; }
    return false;
  }
  /** Gifts the kart port picks up (an array the kart sims share). */
  get gifts() { return this.sa ? this.sa.g : null; }
  /** The sleigh at server tick `tick`: {x, y, z, h (heading, 0 = north, clockwise), u (0..1 along the path)} or null. */
  sleigh(tick) {
    const s = this.sa;
    if (!s || !s.p || tick < s.t0 || tick > s.t1 + 30) return null;
    const u = (tick - s.t0) / Math.max(1, s.t1 - s.t0);
    const a = pathAt(s.p, u), b = pathAt(s.p, Math.min(1, u + 0.02)), c = u >= 0.98 ? pathAt(s.p, u - 0.02) : a;
    const dx = u >= 0.98 ? a[0] - c[0] : b[0] - a[0], dz = u >= 0.98 ? a[2] - c[2] : b[2] - a[2];
    return { x: a[0], y: a[1], z: a[2], h: Math.atan2(dx, -dz), u };
  }
  /** Where to draw each gift at `tick`: [{id, x, y, z, landed, spin}] (falling from the sleigh with a little drift, then on the ground until it vanishes). */
  giftsAt(tick) {
    const s = this.sa, out = [];
    if (!s) return out;
    for (const g of s.g) {
      if (tick < g.dt || tick >= g.et || this.taken[g.id] != null) continue;
      if (tick >= g.lt) { out.push({ id: g.id, x: g.x, y: g.y, z: g.z, landed: true, spin: 0, fade: Math.min(1, (g.et - tick) / 60) }); continue; }
      const f = (tick - g.dt) / Math.max(1, g.lt - g.dt);
      const from = s.p ? pathAt(s.p, (g.dt - s.t0) / Math.max(1, s.t1 - s.t0)) : [g.x, g.y + 20, g.z];
      const e = 1 - (1 - f) * (1 - f);                // fast out of the sleigh, the parachute ribbon slows it near the ground
      out.push({ id: g.id, x: from[0] + (g.x - from[0]) * e, y: from[1] + (g.y - from[1]) * f, z: from[2] + (g.z - from[2]) * e, landed: false, spin: f * 6.3, fade: 1 });
    }
    return out;
  }
}

/** The 2D views (rally2d.js, pop2d.js): presents as little wrapped squares, the sleigh as a red sled with its reindeer ahead.
 *  `toScr(x, z)` maps the world to canvas pixels; `px` is pixels per metre, `sc` the line scale. */
export function drawSanta2D(ctx, santa, toScr, px, sc) {
  if (!santa) return;
  for (const g of santa.gifts || []) {
    const [sx, sy] = toScr(g.x, g.z), r = Math.max(4 * sc, (g.landed ? 0.7 : 0.5 + (g.y - 0) * 0.02) * px);
    ctx.globalAlpha = g.landed ? (g.fade ?? 1) : 0.85;
    ctx.fillStyle = '#1F9A5A'; ctx.fillRect(sx - r, sy - r, 2 * r, 2 * r);
    ctx.fillStyle = '#D7263D'; ctx.fillRect(sx - r * 0.2, sy - r, r * 0.4, 2 * r); ctx.fillRect(sx - r, sy - r * 0.2, 2 * r, r * 0.4);
  }
  ctx.globalAlpha = 1;
  const s = santa.sleigh;
  if (!s) return;
  const [sx, sy] = toScr(s.x, s.z), r = Math.max(7 * sc, 1.4 * px);
  ctx.save(); ctx.translate(sx, sy); ctx.rotate(s.h);
  ctx.fillStyle = '#7A4B2B';
  for (let i = 1; i <= 3; i++) { ctx.beginPath(); ctx.arc(0, -r * 1.3 * i, r * 0.35, 0, Math.PI * 2); ctx.fill(); }
  ctx.fillStyle = '#FF2E2E'; ctx.beginPath(); ctx.arc(0, -r * 4.1, r * 0.15, 0, Math.PI * 2); ctx.fill();
  ctx.fillStyle = '#D7263D'; ctx.strokeStyle = '#FFC93C'; ctx.lineWidth = 2 * sc;
  ctx.beginPath(); ctx.rect(-r * 0.7, -r * 0.6, r * 1.4, r * 1.6); ctx.fill(); ctx.stroke();
  ctx.restore();
}
