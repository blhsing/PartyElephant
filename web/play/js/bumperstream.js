// Party Elephant phone page: the plain-data half of the Bumper Bash landscape view (bumper3d.js draws it). No DOM, no GL: node tests import it
// (web/test/bumper3d-test.mjs).
//   parseBumperView(m)       the server's `view` for bumper (BumperView, docs/PROTOCOL.md "Phone views") -> { k, r, tm, al, balls: Map, ko, ev, r0, pr }
//   new BumperStream()       a playback buffer: push(view, nowMs) every sample (~15/s), at(nowMs) -> the rink interpolated ~120 ms behind the
//                            newest sample (positions lerped, a popped ball flies its parabola between samples, a big jump snaps)
//   EventQueue               each event once (the server repeats them for 20 ticks), released when the playback reaches its tick
//   shoreLayout(r0, n)       the TV's shore dressing (BumperView.BuildShore): trees, candy canes, string lights, gifts, snowmen
//   RimPosts                 the candy posts riding the rim (BumperView.UpdatePosts): even spacing, toppling one at a time as the ice shrinks
//   bumperCamera(...)        the TV's shared camera (BumperView.UpdateCamera) as a pure step
// Space: the TV's (sim x, y, z) -> (x, y, -z), Y up, the camera on +Z looking toward -Z: stick up rolls away from the camera.

export const BALL_R = 0.6;                 // BumperBash.BallRadius
export const WATER_Y = -0.75;              // BumperView.WaterY
export const ICE_Y = 0.04;
export const AIR_G = 9.0;                  // BumperBash.AirGravity
export const TICK_HZ = 60;
export const VIEW_EVERY = 4;               // BumperBash.ViewEveryTicks: the server samples at 15 Hz
export const POP_BIG = 0.5;
export const SHARD_STEP = 0.6;
/** BumperBash.StartRadius */
export const startRadius = (n) => 5 + 1.5 * Math.sqrt(Math.max(1, n));
/** The TV's lake: the snowy shore starts this far out (BumperView.LakeR). */
export const lakeRadius = (r0) => r0 + 2.4;

/** Mg.Hash: the TV's integer hash -> [0, 1). */
export function mgHash(n) {
  let x = (Math.imul(n | 0, 747796405) + 2891336453) >>> 0;
  x = (Math.imul(((x >>> ((x >>> 28) + 4)) ^ x) >>> 0, 277803737)) >>> 0;
  x = ((x >>> 22) ^ x) >>> 0;
  return (x & 0xffffff) / 0x1000000;
}

/** One `view` message -> plain data in view space (metres). Unknown or broken input gives null. */
export function parseBumperView(m) {
  if (!m || !Array.isArray(m.b)) return null;
  const balls = new Map();
  for (const a of m.b) {
    if (!Array.isArray(a) || a.length < 2) continue;
    const id = a[0] | 0, s = a[1] | 0;
    if (s === 3 || a.length < 9) { balls.set(id, { id, s: 3 }); continue; }
    balls.set(id, { id, s, x: a[2] / 100, y: a[3] / 100 + BALL_R, z: -a[4] / 100, vx: a[5] / 100, vz: -a[6] / 100, d: a[7] / 100, c: a[8] / 100 });
  }
  return {
    k: Number.isFinite(m.k) ? m.k : null, r: +m.r || 0, tm: +m.tm || 0, al: m.al | 0, balls,
    ko: Array.isArray(m.ko) ? m.ko.map((x) => x | 0) : [], ev: Array.isArray(m.ev) ? m.ev : [],
    r0: m.r0 != null ? +m.r0 : null, pr: m.pr != null ? !!m.pr : null,
  };
}

/**
 * Playback buffer of the 15 Hz samples. The stream clock maps a tick to the local time it is shown at: the earliest-arriving recent sample
 * sets the base (a late packet never drags the picture), plus `delayMs`. A tick that goes back (practice -> the real round, a restart)
 * clears the buffer.
 */
export class BumperStream {
  constructor({ delayMs = 125, keep = 12 } = {}) {
    this.delayMs = delayMs; this.keep = keep; this.samples = []; this.base = null; this.bases = []; this.last = null;
  }
  get newest() { return this.samples.length ? this.samples[this.samples.length - 1] : null; }
  /** Adds a parsed view (its k must be set). Returns false for a stale or duplicate sample. */
  push(v, nowMs) {
    if (!v || v.k == null) return false;
    const nw = this.newest;
    if (nw && v.k < nw.k - 120) this.reset();          // went back: a new round or a restarted sim
    else if (nw && v.k <= nw.k) return false;           // late or duplicate (an unreliable channel)
    this.samples.push(v);
    if (this.samples.length > this.keep) this.samples.shift();
    // base = arrival time minus the sample's own time; keep the earliest of the last ~2 s (the least delayed path)
    const b = nowMs - (v.k * 1000) / TICK_HZ;
    this.bases.push({ b, at: nowMs });
    while (this.bases.length && nowMs - this.bases[0].at > 2000) this.bases.shift();
    this.base = Math.min(...this.bases.map((x) => x.b));
    return true;
  }
  reset() { this.samples = []; this.bases = []; this.base = null; this.last = null; }
  /** The playback tick at local time nowMs (fractional), clamped to the buffer (at most 150 ms past the newest: then it holds). */
  tickAt(nowMs) {
    if (this.base == null || !this.samples.length) return null;
    let k = ((nowMs - this.base - this.delayMs) * TICK_HZ) / 1000;
    const lo = this.samples[0].k, hi = this.newest.k;
    if (k < lo) k = lo;
    if (k > hi + 0.15 * TICK_HZ) k = hi + 0.15 * TICK_HZ;
    return k;
  }
  /** The rink at local time nowMs: { k, r, tm, al, ko, balls: [{ id, s, x, y, z, vx, vz, d, c, alpha }] } or null before any sample. */
  at(nowMs) {
    const k = this.tickAt(nowMs);
    if (k == null) return null;
    const S = this.samples;
    let i = S.length - 1;
    while (i > 0 && S[i - 1].k > k) i--;
    const b = S[i], a = i > 0 ? S[i - 1] : b;
    const span = Math.max(1, b.k - a.k), t = a === b ? 0 : Math.min(1, Math.max(0, (k - a.k) / span));
    const over = Math.max(0, k - b.k) / TICK_HZ;            // past the newest sample: extrapolate (≤ 150 ms)
    const balls = [];
    for (const [id, cb] of b.balls) {
      const pb = a.balls.get(id) || cb;
      if (cb.s === 3) { balls.push({ id, s: 3 }); continue; }
      if (pb.s === 3) { balls.push({ ...cb, alpha: 1 }); continue; }
      const dx = cb.x - pb.x, dy = cb.y - pb.y, dz = cb.z - pb.z;
      const jump = dx * dx + dy * dy + dz * dz > 9;
      let x, y, z;
      if (jump || a === b) { x = cb.x + cb.vx * over; y = cb.y; z = cb.z + cb.vz * over; }
      else {
        x = pb.x + dx * t; y = pb.y + dy * t; z = pb.z + dz * t;
        // airborne between the samples: the straight lerp would cut the top off a hop (BumperView.DrawBall)
        if (cb.s === 4 || pb.s === 4) { const sp = span / TICK_HZ; y += 0.5 * AIR_G * t * (1 - t) * sp * sp; }
        if (over > 0) { x += cb.vx * over; z += cb.vz * over; }
      }
      if (cb.s !== 2 && y < BALL_R) y = BALL_R;
      balls.push({ id, s: t < 0.5 && pb.s !== 3 ? pb.s : cb.s, x, y, z, vx: cb.vx, vz: cb.vz, d: pb.d + (cb.d - pb.d) * t, c: cb.c, jump });
    }
    const r = a.r + (b.r - a.r) * t;
    this.last = { k, r, tm: a.tm + (b.tm - a.tm) * t, al: b.al, ko: b.ko, balls, rate: span > 0 ? Math.max(0, (a.r - b.r) / (span / TICK_HZ)) : 0 };
    return this.last;
  }
}

/** Each event once: the server keeps an event in every view for 20 ticks. take(k) releases those at or before playback tick k, in order. */
export class EventQueue {
  constructor() { this.seen = new Set(); this.q = []; }
  add(evs) {
    for (const e of evs || []) {
      if (!e || typeof e.k !== 'string') continue;
      const key = e.t + '|' + e.k + '|' + e.p;
      if (this.seen.has(key)) continue;
      this.seen.add(key);
      this.q.push(e);
    }
    if (this.seen.size > 600) { const keep = [...this.seen].slice(-300); this.seen = new Set(keep); }
    this.q.sort((x, y) => x.t - y.t);
  }
  take(k) {
    let n = 0;
    while (n < this.q.length && this.q[n].t <= k) n++;
    return n ? this.q.splice(0, n) : [];
  }
  reset() { this.seen.clear(); this.q = []; }
}

/** BumperView.BuildShore as data: the snowy bank's profile and every dressing piece (view space; yaw in radians, Godot's Y rotation). */
export function shoreLayout(r0, n) {
  const rs = lakeRadius(r0);
  const profile = [[rs, WATER_Y - 0.5], [rs + 0.5, 0.1], [rs + 2.2, 0.5], [rs + 7, 0.8], [rs + 16, 0.4], [rs + 30, -1.2]];
  const trees = [], bulbs = [], canes = [], gifts = [], snowmen = [];
  const PARTY = ['F2364B', 'FFC93C', '27B36A', '38B6FF', 'FF6FA3', '8A5CF6', 'FF8A1F', 'FFFFFF'];
  const nt = 18 + Math.floor(n / 2);
  for (let k = 0; k < nt; k++) {
    const a = (Math.PI * 2 * (k + mgHash(k * 3) * 0.6)) / nt;
    const rr = rs + 3.2 + mgHash(k * 5 + 2) * 6, h = 2.6 + mgHash(k * 11 + 1) * 2.4;
    const pos = [Math.cos(a) * rr, shoreHeight(r0, rr), Math.sin(a) * rr];
    trees.push({ pos, h, r: h * 0.36, deep: k % 3 === 0, yaw: mgHash(k * 7) * Math.PI * 2 });
    for (let j = 0; j < 4; j++) {
      const ba = mgHash(k * 31 + j) * Math.PI * 2, by = 0.25 + 0.18 * j, br = h * 0.36 * (1 - by) * 0.85;
      bulbs.push({ pos: [pos[0] + Math.cos(ba) * br, pos[1] + h * by + 0.2, pos[2] + Math.sin(ba) * br], col: PARTY[(k + j) % 7] });
    }
  }
  const nc = 12 + Math.floor(n / 3);
  for (let k = 0; k < nc; k++) {
    const a = (Math.PI * 2 * (k + 0.5)) / nc, rr = rs + 1.1;
    canes.push({ pos: [Math.cos(a) * rr, shoreHeight(r0, rr) - 0.05, Math.sin(a) * rr], h: 1.5, yaw: -a + Math.PI / 2 });
    for (let j = 1; j < 6; j++) {
      const aj = a + ((Math.PI * 2) / nc) * (j / 6), sag = Math.sin((j / 6) * Math.PI) * 0.35;
      bulbs.push({ pos: [Math.cos(aj) * rr, shoreHeight(r0, rr) + 1.5 - sag, Math.sin(aj) * rr], col: PARTY[(k * 5 + j) % 7], string: true });
    }
  }
  for (let k = 0; k < 10; k++) {
    const a = (Math.PI * 2 * (k + 0.3)) / 10 + 0.2, rr = rs + 2.0 + mgHash(k * 17) * 1.5, s = 0.6 + mgHash(k * 13 + 4) * 0.5;
    gifts.push({ pos: [Math.cos(a) * rr, shoreHeight(r0, rr), Math.sin(a) * rr], size: [s, s * 0.8, s], box: PARTY[k % 6], ribbon: k % 2 === 0 ? 'FFC93C' : 'FFFFFF', yaw: k * 37 * Math.PI / 180 });
  }
  for (let k = 0; k < 3; k++) {
    const a = (Math.PI * 2 * k) / 3 + 0.9, rr = rs + 2.6;
    // facing the rink (the TV's carrot points to the centre)
    snowmen.push({ pos: [Math.cos(a) * rr, shoreHeight(r0, rr), Math.sin(a) * rr], yaw: Math.atan2(-Math.cos(a), -Math.sin(a)) });
  }
  return { rs, profile, trees, bulbs, canes, gifts, snowmen };
}

/** BumperView.ShoreH: the shore's surface height at horizontal distance d from the centre. */
export function shoreHeight(r0, d) {
  const rs = lakeRadius(r0), L = (a, b, t) => a + (b - a) * Math.min(1, Math.max(0, t));
  if (d < rs + 0.5) return L(WATER_Y - 0.5, 0.1, (d - rs) / 0.5);
  if (d < rs + 2.2) return L(0.1, 0.5, (d - rs - 0.5) / 1.7);
  if (d < rs + 7) return L(0.5, 0.8, (d - rs - 2.2) / 4.8);
  return L(0.8, 0.4, (d - rs - 7) / 9);
}

// ---------------------------------------------------------------- rim posts (BumperView.UpdatePosts)
export const MAX_POSTS = 48, POST_SPACING = 1.9, TOPPLE_TIME = 0.75, POST_FLOAT = 4.5;
/**
 * The candy posts on the rim: standing ones ride the rim and glide to even spacing; when the rim gets too short for them, they topple outward
 * one at a time (bit-reversed order, so consecutive ones are far apart), released by the crumble steps, then float and sink.
 * step(r, rate, dt, crumbled) -> poses [{ a, x, y, z, tip (rad outward), sink (0..1 scale), state: 'stand'|'fall'|'float' }]
 */
export class RimPosts {
  constructor(r0) {
    this.count = Math.min(MAX_POSTS, Math.max(5, Math.floor((Math.PI * 2 * r0) / POST_SPACING)));
    this.a = []; this.t = []; this.r = [];
    for (let k = 0; k < this.count; k++) { this.a.push((Math.PI * 2 * k) / this.count); this.t.push(-1); this.r.push(r0); }
    this.standing = this.count; this.next = 0; this.released = 0; this.cool = 0; this.age = 0;
    let bits = 0; while ((1 << bits) < this.count) bits++;
    this.order = [];
    for (let i = 0; i < (1 << bits) && this.order.length < this.count; i++) {
      let rev = 0; for (let b = 0; b < bits; b++) if (i & (1 << b)) rev |= 1 << (bits - 1 - b);
      if (rev < this.count) this.order.push(rev);
    }
  }
  /** A band broke away (a crumble step): the surplus posts for the new rim may now go. */
  crumble(r) { this.released = Math.max(this.released, this.standing - this.target(r)); }
  target(r) { return Math.min(this.count, Math.max(3, Math.floor((Math.PI * 2 * r) / POST_SPACING))); }
  step(r, rate, dt) {
    this.age += dt;
    const out = [], topple = [];
    this.cool -= dt;
    if (this.standing > this.target(r) && this.cool <= 0 && (this.released > 0 || rate < 0.01)) {
      while (this.next < this.count && this.t[this.order[this.next]] >= 0) this.next++;
      if (this.next < this.count) {
        const k = this.order[this.next++];
        this.t[k] = 0; this.standing--; if (this.released > 0) this.released--; this.cool = 0.14; topple.push(k);
      }
    }
    let idx = 0;
    const stepA = (Math.PI * 2) / Math.max(1, this.standing), damp = 1 - Math.exp(-1.5 * dt);
    for (let k = 0; k < this.count; k++) {
      if (this.t[k] >= 0) continue;
      const goal = stepA * idx++;
      let d = goal - this.a[k]; d = Math.atan2(Math.sin(d), Math.cos(d));
      this.a[k] += d * damp;
    }
    for (let k = 0; k < this.count; k++) {
      let t = this.t[k];
      if (t >= 9) continue;
      const a = this.a[k], ox = Math.cos(a), oz = Math.sin(a);
      if (t < 0) {
        this.r[k] = r - 0.02;
        const wob = rate > 0.01 ? 0.06 * Math.sin(this.age * 14 + k * 1.7) : 0;
        out.push({ k, a, x: ox * this.r[k], y: 0, z: oz * this.r[k], tip: wob, sink: 1, state: 'stand' });
        continue;
      }
      t += dt; this.t[k] = t;
      if (t > TOPPLE_TIME) {
        const ft = t - TOPPLE_TIME, sink = Math.min(1, Math.max(0, (POST_FLOAT - ft) / 1.0));
        if (ft > POST_FLOAT) { this.t[k] = 9; continue; }
        const rr = this.r[k] + 0.95 + 0.3 * ft;
        out.push({ k, a, x: ox * rr, y: WATER_Y + 0.08 + 0.05 * Math.sin(ft * 2.6 + k), z: oz * rr, tip: Math.PI / 2, sink, state: 'float', splash: t - dt <= TOPPLE_TIME });
        continue;
      }
      const u = Math.min(1, t / TOPPLE_TIME), tip = Math.min(1, u * 1.6) * 1.75, drop = u * u * (0.4 - WATER_Y + 0.6);
      const rr = this.r[k] + 0.55 * Math.min(1, u * 1.6) + 0.4 * u;
      out.push({ k, a, x: ox * rr, y: -drop, z: oz * rr, tip, sink: 1, state: 'fall' });
    }
    return { posts: out, topple };
  }
}

// ---------------------------------------------------------------- the shared camera (BumperView.UpdateCamera, no intro swing)
/**
 * state { camR, cen: [x, z], lift, focus: [x, y, z] } (created by the first call with snap). balls: [{ s, x, y, z }] in view space.
 * zoom: distance factor (the phone sits a little closer than the TV). Returns { eye, at, dist } for this frame. winners: balls to frame at the end (zoom in, come down to their level), endAge s since then.
 */
export function bumperCamera(st, balls, radius, dt, snap, winners = null, endAge = 0, zoom = 1) {
  const damp = (rate) => 1 - Math.exp(-rate * dt);
  let cx = 0, cz = 0, alive = 0;
  for (const b of balls) if (b.s === 0 || b.s === 1 || b.s === 4) { cx += b.x; cz += b.z; alive++; }
  if (alive) { cx /= alive; cz /= alive; }
  cx *= 0.75; cz *= 0.75;
  let spread = 0;
  for (const b of balls) if (b.s === 0 || b.s === 1 || b.s === 4) spread = Math.max(spread, Math.hypot(b.x - cx, b.z - cz));
  const full = Math.max(radius, 2.6) + 0.9;
  let targetR = alive ? Math.min(full + Math.hypot(cx, cz), Math.max(3.2, spread + 1.9)) : full;
  if (snap) { targetR = full; cx = 0; cz = 0; }
  if (snap || !st.cen) { st.camR = targetR; st.cen = [cx, cz]; st.lift = 0; }
  st.camR += (targetR - st.camR) * damp(targetR > st.camR ? 3.5 : 1.2);
  st.cen[0] += (cx - st.cen[0]) * damp(1.8); st.cen[1] += (cz - st.cen[1]) * damp(1.8);
  let high = 0;
  for (const b of balls) if (b.s === 4) high = Math.max(high, b.y - BALL_R);
  st.lift += (Math.min(high, 3.5) - st.lift) * damp(high > st.lift ? 4 : 1.5);
  let pitch = 52 * Math.PI / 180, yaw = 0;
  let dist = (2.55 * st.camR + 2.5) * (1 + 0.07 * st.lift) * zoom;
  let focus = [st.cen[0], 0.4 * st.lift, st.cen[1] + st.camR * 0.04];
  if (winners && winners.length) {
    let wx = 0, wy = 0, wz = 0;
    for (const w of winners) { wx += w.x; wy += w.y; wz += w.z; }
    wx /= winners.length; wy /= winners.length; wz /= winners.length;
    let wsp = 1.3;
    for (const w of winners) wsp = Math.max(wsp, Math.hypot(w.x - wx, w.y - wy, w.z - wz) + 1.2);
    const e0 = Math.min(1, Math.max(0, endAge / 1.6)), e = e0 * e0 * (3 - 2 * e0);
    focus = [focus[0] + (wx - focus[0]) * e, focus[1] + (wy + 0.45 - focus[1]) * e, focus[2] + (wz - focus[2]) * e];
    dist += (2.2 * wsp + 1.8 - dist) * e;
    pitch += (14 * Math.PI / 180 - pitch) * e;
    yaw += e * 0.25 * Math.sin(endAge * 0.5);
  }
  if (snap || !st.focus) st.focus = focus.slice();
  else for (let i = 0; i < 3; i++) st.focus[i] += (focus[i] - st.focus[i]) * damp(4);
  const dir = [Math.sin(yaw) * Math.cos(pitch), Math.sin(pitch), Math.cos(yaw) * Math.cos(pitch)];
  return { eye: [st.focus[0] + dir[0] * dist, st.focus[1] + dir[1] * dist, st.focus[2] + dir[2] * dist], at: st.focus.slice(), dist };
}
