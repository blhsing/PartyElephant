// Party Elephant phone page: Glide Academy's phone view stream (no DOM, no WebGL; node-tested by web/test/glide-view-test.mjs).
// Decodes the server's `view` messages (GlidePhoneView, docs/PROTOCOL.md "Phone views": centimetres, ~12/s), plays them back a little
// late on our own clock and interpolates, so glide3d.js draws a smooth scene at 30-60 fps:
//   - gliders: lerped between the two samples around the playback point (a big jump or a respawn snaps), roll / pitch too;
//   - swarms: each flies at its own constant speed, so its distance is exact at any time from the newest sample (and keeps going a
//     little after the server drops it, so a passed obstacle fades out instead of popping); moving swarms are evaluated from their
//     motion descriptors at the playback age (the formulas of GlideMotion.Apply / GlideView.EvalMotion), so a windmill turns smoothly
//     between 12 Hz samples; static ones take the newest sample;
//   - tunnel radius, speed and distance flown: lerped; events fire once each as playback passes them.
//   const st = new GlideStream();  st.feed(msg, performance.now());  const s = st.sample(performance.now());
// Units out: metres, seconds, radians; view space as the TV (GlideView): sim (x, y, z) -> (x, y, -z), the flock flies toward -Z.
import { PlaybackClock } from './playclock.js';
export const TICK = 60;
export const SPAWN_Z = 80;            // GlideAcademy.SpawnZ
export const FADE_SPAN = 1.6;         // m behind the flock over which a passed obstacle fades out (the TV: 4 m; the phone camera is closer: astra 7.1)

/** Triangle wave with the phase of sin (GlideMotion.Tri). */
export const tri = (th) => (2 / Math.PI) * Math.asin(Math.max(-1, Math.min(1, Math.sin(th))));
const smooth = (e) => { e = Math.max(0, Math.min(1, e)); return e * e * (3 - 2 * e); };
const rot = (x, y, a) => { const c = Math.cos(a), s = Math.sin(a); return [x * c - y * s, x * s + y * c]; };
const GIANT_ONLY = new Set(['weave', 'seek']);

/**
 * Position (x, y) and radius of element k of a swarm at swarm age tau (s), from its unmoved spot b0 = [x, y, r]: the motions applied in
 * order (PROTOCOL "Minigame frames", glide), then clamped into the tunnel of radius R (gaps: |p| <= R - 0.6 r; balls: |p| <= R).
 * s: { k (kind), ta (arrival age s), m: [{p, ph, w, a, b, d, cx, cy}] }.
 */
export function evalMotion(s, b0, k, tau, R) {
  let x = b0[0], y = b0[1], r = b0[2];
  const bx = b0[0], by = b0[1];
  const e = smooth(s.ta > 0 ? tau / s.ta : 1);
  const giantBall = s.k === 2 && k === 0;
  for (const m of s.m || []) {
    if (s.k === 2 && GIANT_ONLY.has(m.p) !== giantBall) continue;
    const th = (m.w || 0) * tau + (m.ph || 0), a = m.a || 0, b = m.b || 0, dx = Math.cos(m.d || 0), dy = Math.sin(m.d || 0), cx = m.cx || 0, cy = m.cy || 0;
    switch (m.p) {
      case 'slideH': x += a * Math.sin(th); break;
      case 'bobV': y += a * Math.sin(th); break;
      case 'diagonal': x += dx * a * Math.sin(th); y += dy * a * Math.sin(th); break;
      case 'zigzag': x += dx * a * tri(th); y += dy * a * tri(th); break;
      case 'pulse': r *= 1 + a * Math.sin(th); break;
      case 'orbit': x += a * Math.cos(th); y += a * Math.sin(th); break;
      case 'windmill': { const p = rot(x - cx, y - cy, th); x = cx + p[0]; y = cy + p[1]; break; }
      case 'pendulum': { const p = rot(x - cx, y - cy, a * Math.sin(th)); x = cx + p[0]; y = cy + p[1]; break; }
      case 'spiralIn': case 'spiralOut': { const p = rot(x - cx, y - cy, th), k2 = a + (b - a) * e; x = cx + p[0] * k2; y = cy + p[1] * k2; break; }
      case 'figure8': { const p = rot(Math.sin(th), 0.5 * Math.sin(2 * th), m.d || 0); x += p[0] * a; y += p[1] * a; break; }
      case 'swirl': x += a * Math.cos(th + 1.7 * k); y += a * Math.sin(th + 1.7 * k); break;
      case 'bounce': x += a * tri(th); y += b * tri(1.37 * th + 1); break;
      case 'pincers': x += (bx >= 0 ? 1 : -1) * a * (1 - e); break;
      case 'split': { const side = bx * dx + by * dy >= 0 ? 1 : -1, q = side * a * (0.5 - 0.5 * Math.cos(th)); x += dx * q; y += dy * q; break; }
      case 'weave': x += a * Math.sin(th); y += b * Math.sin(0.7 * th + 1); break;
      case 'seek': {
        const tx = cx - bx, ty = cy - by, len = Math.hypot(tx, ty), go = Math.min(len, (m.w || 0) * tau);
        if (len > 1e-4) { x += tx * go / len; y += ty * go / len; }
        break;
      }
      default: break;
    }
  }
  const lim = s.k === 0 ? Math.max(0, R - 0.6 * r) : R;
  const l = Math.hypot(x, y);
  if (l > lim && l > 0) { x *= lim / l; y *= lim / l; }
  return [x, y, r];
}

const C = (v) => (v || 0) / 100;
const flat = (a) => (Array.isArray(a) ? a.map(C) : []);

/** One `view` message in metres and seconds. */
export function decodeView(m) {
  const g = [];
  const G = Array.isArray(m.g) ? m.g : [];
  for (let i = 0; i + 7 < G.length; i += 8)
    g.push({ id: G[i], x: C(G[i + 1]), y: C(G[i + 2]), z: C(G[i + 3]), rl: C(G[i + 4]), pt: C(G[i + 5]), l: G[i + 6] | 0, s: G[i + 7] | 0 });
  const sw = (Array.isArray(m.sw) ? m.sw : []).map((s) => {
    const o = { id: s.id, k: s.k | 0, z: C(s.z), ag: C(s.ag), ta: C(s.ta), g: flat(s.g), b: flat(s.b), m: Array.isArray(s.m) && s.m.length ? s.m : null, g0: s.g0 ? flat(s.g0) : null, b0: s.b0 ? flat(s.b0) : null };
    // each swarm flies at the speed it spawned with: z = SpawnZ - age * speed
    o.spd = o.ag > 0.05 ? (SPAWN_Z - o.z) / o.ag : C(m.v);
    return o;
  });
  return {
    t: typeof m.tk === 'number' ? m.tk : m.k | 0, me: typeof m.me === 'number' ? m.me : -1,
    r: C(m.r), v: C(m.v), dz: C(m.dz), g, sw, cam: Array.isArray(m.cam) ? m.cam.map(C) : [0, 0, 1.6], al: m.al | 0,
    ev: Array.isArray(m.ev) ? m.ev : null, ro: Array.isArray(m.ro) ? m.ro : null, r0: m.r0 != null ? C(m.r0) : null,
  };
}

const lerp = (a, b, k) => a + (b - a) * k;
const lerpAngle = (a, b, k) => { let d = (b - a) % (Math.PI * 2); if (d > Math.PI) d -= Math.PI * 2; if (d < -Math.PI) d += Math.PI * 2; return a + d * k; };

/**
 * The playback buffer. opts: { delayMs (a fixed delay; default: adaptive, playclock.js: the sample interval plus the measured jitter,
 * at least 150 ms), onEvent(e, sample), onOwnEvent(e) (the own glider's 'hit' / 'out' as soon as a sample carrying it arrives) }.
 * The playback point never goes back (late samples, bursts after a stall: see playclock.js).
 * feed(msg, now) -> the decoded sample (or null when dropped: late / duplicate); sample(now) -> the scene now, or null before any data.
 */
export class GlideStream {
  constructor(opts = {}) {
    this.fixedDelay = opts.delayMs ?? null;
    this.onEvent = opts.onEvent || null;
    this.onOwnEvent = opts.onOwnEvent || null;
    this.reset();
  }
  reset() {
    this.clock = new PlaybackClock(this.fixedDelay != null ? { minDelayMs: this.fixedDelay, maxDelayMs: this.fixedDelay } : { minDelayMs: 150 });
    this.ownSeen = new Set();
    this.buf = []; this.lastT = -1; this.seen = new Set(); this.evFloor = -1;
    this.roster = null; this.r0 = null; this.me = -1; this.swarms = new Map(); this.interval = 5; this.renderT = 0;
  }
  get delayMs() { return this.clock.delayMs; }
  feed(m, now) {
    if (!m) return null;
    const s = decodeView(m);
    if (s.ro) this.roster = s.ro;
    if (s.r0 != null) this.r0 = s.r0;
    if (s.t < this.lastT - 30) {                            // a new round (practice -> game): start over
      this.reset();
      if (s.ro) this.roster = s.ro;
      if (s.r0 != null) this.r0 = s.r0;
    }
    if (s.t <= this.lastT) return null;                     // late or duplicate (unordered channel; the same body repeated)
    this.me = s.me;
    this.clock.arrive(s.t, now);
    // the own glider's hit / knock-out: at once, not a playback delay later (the swarm that hit it is already past on screen)
    if (this.onOwnEvent && s.ev && s.me >= 0) for (const ev of s.ev) {
      if (ev.p !== s.me || (ev.k !== 'hit' && ev.k !== 'out')) continue;
      const key = ev.t + ':' + ev.k;
      if (this.ownSeen.has(key)) continue;
      this.ownSeen.add(key);
      if (this.ownSeen.size > 50) this.ownSeen.delete(this.ownSeen.values().next().value);
      try { this.onOwnEvent(ev); } catch (err) { console.error(err); }
    }
    const prev = this.buf[this.buf.length - 1];
    if (prev) { const d = s.t - prev.t; if (d > 0 && d <= 30) this.interval = this.interval * 0.8 + d * 0.2; }
    // the server resends nothing while the view is unchanged (paused): hold the last state until just before this one
    if (prev && s.t - prev.t > 20) this.buf.push({ ...prev, t: s.t - 2, ev: null, hold: true });
    this.buf.push(s);
    this.lastT = s.t;
    while (this.buf.length > 80) this.buf.shift();          // ~6.5 s: a stall's burst is played through, not skipped
    for (const w of s.sw) this.swarms.set(w.id, { s: w, t: s.t, last: s.t });
    return s;
  }
  /** The scene at time `now` (ms, same clock as feed). `swarmT` (optional): the server tick to draw the swarms at instead of the
   *  playback point (own-avatar prediction: the swarms on the predicted glider's clock, so it meets them where the server will). */
  sample(now, swarmT = null) {
    const buf = this.buf;
    if (!buf.length) return null;
    let rt = this.clock.tick(now);                           // monotonic; holds a little past the newest sample when starved
    const newest = buf[buf.length - 1];
    if (rt < buf[0].t) rt = buf[0].t;
    this.renderT = rt;
    let i = 0;
    while (i + 1 < buf.length && buf[i + 1].t <= rt) i++;
    const a = buf[i], b = buf[Math.min(i + 1, buf.length - 1)];
    const k = b.t > a.t ? Math.max(0, Math.min(1, (rt - a.t) / (b.t - a.t))) : 0;
    const ka = rt < a.t ? 0 : k;
    // gliders
    const byId = new Map(a.g.map((x) => [x.id, x]));
    const gliders = b.g.map((gb) => {
      const ga = byId.get(gb.id) || gb;
      const jump = ga.s === 3 || Math.hypot(gb.x - ga.x, gb.y - ga.y, gb.z - ga.z) > 4;
      const kk = jump ? (ka >= 1 ? 1 : 0) : ka;
      const src = kk < 0.5 ? ga : gb;
      return { id: gb.id, x: lerp(ga.x, gb.x, kk), y: lerp(ga.y, gb.y, kk), z: lerp(ga.z, gb.z, kk), rl: lerpAngle(ga.rl, gb.rl, kk), pt: lerp(ga.pt, gb.pt, kk), l: src.l, s: src.s, me: gb.id === this.me };
    });
    const r = lerp(a.r, b.r, ka), v = lerp(a.v, b.v, ka);
    const dz = rt > newest.t ? newest.dz + newest.v * (rt - newest.t) / TICK : lerp(a.dz, b.dz, ka);
    const cam = [lerp(a.cam[0], b.cam[0], ka), lerp(a.cam[1], b.cam[1], ka), lerp(a.cam[2], b.cam[2], ka)];
    // swarms: every one known, at its exact distance now; dropped once it has faded behind the flock
    const swarms = [];
    // on the predicted glider's clock the swarms keep flying through a stall (their motion is exact; at most 4 s past the data)
    const st = swarmT == null ? rt : Math.min(swarmT, newest.t + 240);
    for (const [id, e] of this.swarms) {
      const w = e.s, dtS = (st - e.t) / TICK;
      const z = w.z - w.spd * dtS;
      if (z < -FADE_SPAN - 2 || rt - e.last > 6 * TICK) { this.swarms.delete(id); continue; }
      const age = w.ag + dtS;
      if (z > SPAWN_Z + 0.01 || age < -0.01) continue;         // not spawned yet at the playback point
      let g = w.g, bl = w.b;
      if (w.m) {
        const R = r;
        if (w.g0) { g = []; for (let j = 0; j + 2 < w.g0.length; j += 3) g.push(...evalMotion(w, [w.g0[j], w.g0[j + 1], w.g0[j + 2]], j / 3, Math.min(age, w.ta + 1), R)); }
        if (w.b0) { bl = []; for (let j = 0; j + 2 < w.b0.length; j += 3) bl.push(...evalMotion(w, [w.b0[j], w.b0[j + 1], w.b0[j + 2]], j / 3, Math.min(age, w.ta + 1), R)); }
      }
      const fade = z >= 0 ? 1 : Math.max(0, Math.min(1, 1 + z / FADE_SPAN));
      swarms.push({ id, k: w.k, z, ag: age, ta: w.ta, g, b: bl, m: w.m, g0: w.g0, b0: w.b0, fade: fade * fade * (3 - 2 * fade) });
    }
    swarms.sort((x, y) => y.z - x.z);
    // events up to the playback point, each once
    if (this.onEvent) {
      for (let j = 0; j <= Math.min(i + 1, buf.length - 1); j++) {
        for (const ev of buf[j].ev || []) {
          if (ev.t > rt + 1 || ev.t <= this.evFloor) continue;
          const key = ev.t + ':' + ev.k + ':' + ev.p;
          if (this.seen.has(key)) continue;
          this.seen.add(key);
          try { this.onEvent(ev); } catch (err) { console.error(err); }
        }
      }
      if (this.seen.size > 300) { this.evFloor = rt - 40; for (const key of this.seen) if (+key.split(':')[0] <= this.evFloor) this.seen.delete(key); }
    }
    while (buf.length > 2 && buf[1].t < rt - 40) buf.shift();
    return { t: rt, swarmT: st, r, v, dz, gliders, swarms, cam, al: (k < 0.5 ? a : b).al, me: this.me, roster: this.roster, r0: this.r0 };
  }
}

/**
 * The TV's camera (GlideView.UpdateCamera), stateful: follows the centre of the flying flock (x 0.75) at a distance that fits its
 * spread into the vertical field of view, which widens with speed (60 -> 75 degrees). opts: { aspect, bias: [x, y] (an extra pull
 * toward a point, e.g. the player's own glider, 0..1 weights), lift, minDist, fovAdd }.
 * Returns { pos: [x, y, z], target: [x, y, z], fov (rad, vertical) }.
 */
export class GlideCamera {
  constructor() { this.init = false; this.fov = 60; this.center = [0, 0]; this.dist = 12; }
  update(scene, dt, opts = {}) {
    let cx = 0, cy = 0, n = 0;
    for (const g of scene.gliders) if (g.s <= 1) { cx += g.x; cy += g.y; n++; }
    if (n) { cx /= n; cy /= n; } else { cx = scene.cam[0]; cy = scene.cam[1]; }
    let spread = 1.6;
    for (const g of scene.gliders) if (g.s <= 1) spread = Math.max(spread, Math.hypot(g.x - cx, g.y - cy) + 1.2);
    spread = Math.min(spread, scene.r + 0.6);
    if (opts.bias) { const w = opts.biasW ?? 0.35; cx = lerp(cx, opts.bias[0], w); cy = lerp(cy, opts.bias[1], w); }
    const targetFov = lerp(60, 75, Math.max(0, Math.min(1, (scene.v - 16) / 26))) + (opts.fovAdd || 0);
    const damp = (rate) => 1 - Math.exp(-rate * dt);
    this.fov = this.init ? lerp(this.fov, targetFov, damp(1.5)) : targetFov;
    const half = (this.fov * Math.PI / 180) / 2;
    // fit the spread vertically; a narrow (portrait-ish) screen also fits it horizontally
    const fit = Math.max(1, (opts.aspect ? 1.35 / Math.min(opts.aspect, 1.35) : 1));
    const dist = Math.max(opts.minDist ?? 5.5, (spread * 1.15 * fit) / Math.tan(half));
    const kc = this.init ? damp(3.3) : 1;
    this.center = [lerp(this.center[0], cx * 0.75, kc), lerp(this.center[1], cy * 0.75, kc)];
    this.dist = this.init ? lerp(this.dist, dist, kc) : dist;
    this.init = true;
    const lift = opts.lift ?? 0.14, d = this.dist;
    const f = [this.center[0], this.center[1] + (opts.lookUp || 0), 0];
    return { pos: [f[0], f[1] + lift * d, d], target: [f[0], f[1], -24], fov: this.fov * Math.PI / 180 };
  }
}
