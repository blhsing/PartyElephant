// Party Elephant phone page: the data side of the Trapdoor Twirl landscape view (trapdoor3d.js draws it): the server's `view` stream
// (TrapdoorView, docs/PROTOCOL.md "trapdoor"), played back a little late and interpolated, and the stage layout that depends on the player
// count. No DOM and no GL here (web/test/trapdoor-test.mjs runs it in node).
//
//   const s = new TrapdoorStream();  s.feed(msg);  per frame: const v = s.sample(performance.now());  // null until the first full view
//   v = { ok, n, w, wn, ph ('sweep'|'count'|'drop'|'rest'), cd (s), ang, av (rad/s), sk, sw, fa (rad), open, pl: [{ id, slot, x, y, z, yaw, s, jump }],
//         win, pr, ri, ro, events: [...newly passed events] }
// Axes: the view's world is the TV's (Godot): sim (x, y, z) -> (x, y, -z); a sim angle t points along (cos t, 0, -sin t).

import { PlaybackClock } from './playclock.js';

export const TICK = 60;
export const PHASES = ['sweep', 'count', 'drop', 'rest'];
const TAU = Math.PI * 2;
export const wrap = (a) => { a = (a + Math.PI) % TAU; if (a < 0) a += TAU; return a - Math.PI; };   // -> [-pi, pi)
export const angleDiff = (from, to) => wrap(to - from);
export const lerpAngle = (a, b, k) => a + angleDiff(a, b) * k;
const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);

/** TrapdoorTwirl.OuterRadius: the floor's outer radius for n players. */
export const outerRadius = (n) => 2.2 + 3 + 0.9 * Math.sqrt(Math.max(1, n));
/** TrapdoorView: the avatars' size for n players (as the TV). */
export const runnerSize = (n) => (n <= 8 ? 1.7 : n <= 16 ? 1.5 : 1.3);
/** TrapdoorView.BuildTree: the tree's height scale (low on a small ring so the camera sees the players behind it). */
export const treeScale = (ro) => clamp(0.8 + 0.06 * (ro - 7), 0.8, 1.0);
const hash = (n) => { const x = Math.sin(n * 91.345) * 47453.5453; return x - Math.floor(x); };   // Mg.Hash

/**
 * The ring's decoration for a floor radius: the rim posts (every ~2.4 m, as the TV's candy posts), the bulb string between them and the
 * seven floating islands (the TV's gift islands: 5-10 m beyond the rim, 2.5-5.5 m down, a/b/c in turn with a yaw and a scale).
 * Positions in the view's world (Y up).
 */
export function stageLayout(ro) {
  const posts = Math.max(8, Math.min(28, Math.floor(TAU * ro / 2.4)));
  const postR = ro + 0.24;
  const postList = [];
  for (let k = 0; k < posts; k++) { const a = TAU * k / posts; postList.push({ a, x: Math.cos(a) * postR, z: Math.sin(a) * postR }); }
  const bulbs = [];
  const per = 6;
  for (let k = 0; k < posts; k++) {
    const a0 = TAU * k / posts, a1 = TAU * (k + 1) / posts;
    for (let j = 1; j <= per; j++) {
      const u = j / (per + 1), a = a0 + (a1 - a0) * u;
      bulbs.push({ x: Math.cos(a) * postR, y: -0.16 * 4 * u * (1 - u), z: Math.sin(a) * postR, c: (k * per + j) % 5 });
    }
  }
  const islands = [];
  for (let k = 0; k < 7; k++) {
    const a = TAU * k / 7 + 0.4, r = ro + 5 + hash(k * 7) * 5;
    islands.push({ kind: 'abc'[k % 3], x: Math.cos(a) * r, y: -2.5 - hash(k * 3) * 3, z: Math.sin(a) * r, yaw: hash(k * 11) * TAU, s: 0.8 + hash(k * 5) * 0.5 });
  }
  return { posts: postList, postR, bulbs, islands };
}

/**
 * The trapdoor flaps of a sector set (TrapdoorView.BuildFlaps / the sim's OverFlap): every open quarter is two doors hinged on the
 * quarter's radial side edges, meeting at its centre line. For each: `sector` (0..k-1), `off` (the hinge angle relative to the sector's
 * centre, rad) and `dir` (+1: the door reaches from the hinge toward larger angles), `span` (its angular width).
 */
export function flapLayout(k, sw) {
  const q = Math.max(1, Math.round(sw / (Math.PI / 2)));
  const sub = sw / q, out = [];
  for (let s = 0; s < k; s++)
    for (let j = 0; j < q; j++)
      for (const sign of [-1, 1]) out.push({ sector: s, off: (j - (q - 1) / 2) * sub + sign * sub / 2, dir: -sign, span: sub / 2 });
  return out;
}

/** True when the sim angle `a` lies in one of the k sectors of width sw centred at `ang` + m 2pi/k. */
export function inSector(a, ang, k, sw) {
  const seg = TAU / Math.max(1, k);
  const d = Math.abs((((a - ang + seg / 2) % seg) + seg) % seg - seg / 2);
  return d <= sw / 2;
}

/**
 * The roulette angle between two samples (TrapdoorView.Draw): integrated from the earlier sample with its velocity and the deceleration
 * between the two (a plain lerp would take the short way round at 9 rad/s), never past the stop while braking, and pulled onto the later
 * sample's angle as the interval completes. `tt` seconds after sample a (may run past b when the stream starves: then no correction).
 */
export function wheelAngle(a, b, tt) {
  if (!b || b === a) {
    // starved: keep the wheel turning on the newest sample's motion for a moment
    if (!a.av) return { ang: a.a, av: 0 };
    let t = Math.min(tt, 0.5);
    if (a.aa && a.aa * a.av < 0) t = Math.min(t, Math.abs(a.av / a.aa));
    return { ang: a.a + a.av * t + 0.5 * (a.aa || 0) * t * t, av: a.av + (a.aa || 0) * t };
  }
  const span = Math.max(1, b.n - a.n) / TICK;
  const alpha = clamp(tt / span, 0, 1);
  if (a.ph === b.ph && (a.av || b.av)) {
    const accel = a.aa ? a.aa : (b.av - a.av) / span;
    const stopT = accel * a.av < 0 ? Math.abs(a.av / accel) : Infinity;
    const at = (x) => { const u = Math.min(x, span, stopT); return a.a + a.av * u + 0.5 * accel * u * u; };
    // the integrated path, pulled onto the later sample's angle as the interval completes (rounding, a missed tick)
    let ang = at(tt) + angleDiff(at(span), b.a) * alpha;
    return { ang, av: a.av + accel * Math.min(tt, span) };
  }
  return { ang: a.ph === b.ph ? lerpAngle(a.a, b.a, alpha) : (alpha >= 1 ? b.a : a.a), av: 0 };
}

/**
 * The `view` stream of one round: samples by their sim tick `n`, played back a little late (at least `delayMs`, more under jitter) on a
 * clock that never goes back (playclock.js: late samples, a slower path and the burst after a stall do not move the players back and
 * forth), so ~10-15 samples a second still move smoothly. A new round or practice -> match (n goes back)
 * starts over; the constants (ids, slots, radii) come with the first ("full") message of each connection and game.
 */
export class TrapdoorStream {
  constructor() { this.delayMs = 170; this.reset(); this.meta = null; }
  reset() {
    this.clock = new PlaybackClock({ minDelayMs: this.delayMs });
    this.lastAt = null;
    this.buf = []; this.lastN = -1; this.seen = new Set(); this.evFloor = -1; this.renderN = 0;
  }
  /** Playback delay: about two send intervals plus jitter (direct 33 ms polls: 4 ticks; relay 50 ms: 6). */
  setLink(kind) { this.delayMs = kind === 'direct' ? 170 : 240; this.clock.minDelayMs = this.delayMs; }
  get ready() { return !!this.meta && this.buf.length > 0; }
  feed(m, now) {
    if (!m || typeof m !== 'object') return false;
    const n = typeof m.n === 'number' ? m.n : typeof m.k === 'number' ? m.k : null;
    if (n == null || !Array.isArray(m.p)) return false;
    if (Array.isArray(m.ids)) {
      const meta = { ids: m.ids.slice(), sl: Array.isArray(m.sl) ? m.sl.slice() : m.ids.map((_, i) => i), ri: m.ri ?? 2.2, ro: m.ro ?? outerRadius(m.ids.length), wn: m.wn ?? 6, pr: !!m.pr };
      const same = this.meta && this.meta.ids.join() === meta.ids.join() && this.meta.ro === meta.ro && this.meta.pr === meta.pr;
      if (!same) { this.meta = meta; this.reset(); this.gen = (this.gen || 0) + 1; }
    }
    if (!this.meta) return false;
    if (n < this.lastN - 30) this.reset();                  // the sim restarted (practice -> the round)
    if (n <= this.lastN) return false;                       // duplicate or late
    const t = now ?? (typeof performance !== 'undefined' ? performance.now() : Date.now());
    this.clock.arrive(n, t);
    this.lastAt = t;
    const prev = this.buf[this.buf.length - 1];
    // an unchanged stage is resent only every 0.5 s: hold the last state until just before this one
    if (prev && n - prev.n > 14) this.buf.push({ ...prev, n: n - 3, ev: null, held: true });
    this.buf.push({
      n, w: m.w | 0, ph: PHASES[m.ph | 0] || 'sweep', cd: (m.cd || 0) / 100, a: (m.a || 0) / 1000, av: (m.av || 0) / 1000, aa: (m.aa || 0) / 1000,
      sk: Math.max(1, m.sk | 0), sw: (m.sw || 1571) / 1000, fa: (m.fa || 0) / 1000, p: m.p, ev: Array.isArray(m.ev) ? m.ev : null, win: Array.isArray(m.win) ? m.win : null,
    });
    this.lastN = n;
    while (this.buf.length > 100) this.buf.shift();         // ~6.5 s: a stall's burst is played through, not skipped
    return true;
  }
  /** The state at playback time; events passed since the previous call are in `events` (each once). */
  sample(now) {
    if (!this.ready) return null;
    const buf = this.buf, meta = this.meta;
    let renderN = this.clock.tick(now);
    if (renderN < buf[0].n) renderN = buf[0].n;
    this.renderN = renderN;
    let i = 0;
    while (i + 1 < buf.length && buf[i + 1].n <= renderN) i++;
    const a = buf[i], b = i + 1 < buf.length ? buf[i + 1] : null;
    const tt = Math.max(0, (renderN - a.n) / TICK);
    const span = b ? Math.max(1, b.n - a.n) / TICK : 1;
    const k = b ? clamp(tt / span, 0, 1) : 0;
    const wh = wheelAngle(a, b, tt);
    const fa = b && (b.ph === a.ph || b.fa > 0) ? a.fa + (b.fa - a.fa) * k : a.fa;
    const pl = [];
    for (let j = 0; j < meta.ids.length; j++) {
      const o = j * 5;
      const ax = a.p[o] / 100, az = a.p[o + 1] / 100, ay = a.p[o + 2] / 100, ayaw = a.p[o + 3] / 1000, as = a.p[o + 4];
      if (!b) { pl.push({ id: meta.ids[j], slot: meta.sl[j], x: ax, y: ay, z: -az, yaw: ayaw, s: as, jump: false }); continue; }
      const bx = b.p[o] / 100, bz = b.p[o + 1] / 100, by = b.p[o + 2] / 100, byaw = b.p[o + 3] / 1000, bs = b.p[o + 4];
      const jump = as === 3 || (bx - ax) ** 2 + (bz - az) ** 2 > 9;     // respawned or reappeared: no sliding across the ring
      const kk = jump ? (k >= 1 ? 1 : 0) : k;
      pl.push({
        id: meta.ids[j], slot: meta.sl[j], x: ax + (bx - ax) * kk, y: ay + (by - ay) * kk, z: -(az + (bz - az) * kk), yaw: lerpAngle(ayaw, byaw, kk),
        s: k >= 1 || (bs >= 2 && as < 2 && k > 0.5) ? bs : as, jump,
      });
    }
    const events = [];
    for (let j = 0; j <= Math.min(i + 1, buf.length - 1); j++) {
      for (const e of buf[j].ev || []) {
        if (e.t > renderN + 0.5 || e.t <= this.evFloor) continue;
        const key = e.t + ':' + e.k + ':' + e.p;
        if (this.seen.has(key)) continue;
        this.seen.add(key);
        events.push(e);
      }
    }
    if (this.seen.size > 300) { this.evFloor = renderN - 30; for (const key of this.seen) if (+key.split(':')[0] <= this.evFloor) this.seen.delete(key); }
    while (buf.length > 2 && buf[1].n < renderN - 40) buf.shift();
    const last = buf[buf.length - 1];
    return {
      ok: true, n: renderN, w: a.w, wn: meta.wn, ph: a.ph, cd: b && b.ph === a.ph ? a.cd + (b.cd - a.cd) * k : Math.max(0, a.cd - tt),
      ang: wh.ang, av: wh.av, sk: a.sk, sw: a.sw, fa, open: fa > 0.0005, pl, win: last.win && renderN >= last.n - 1 ? last.win : null,
      pr: meta.pr, ri: meta.ri, ro: meta.ro, starved: !b && now - this.lastAt > 333, events,
    };
  }
}
