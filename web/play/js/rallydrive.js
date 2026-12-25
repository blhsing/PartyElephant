// Party Elephant phone page: Jingle Rally drive input logic and view stream handling (no DOM: runs under node).
//   - Steering wheel from the gravity vector in the plane of the landscape UI (KART_BROADCAST_PLAN 1.1): works at any pitch,
//     level = straight ahead (no calibration; the world view turns back by the same angle), dead zone 2 deg, full lock 35 deg
//     (3 sensitivity steps); which way up the landscape UI is drawn (UiPose) and the sensor source (GravitySource).
//   - Touch steering fallback (no motion sensors), auto-accelerate, the packed button bits of PROTOCOL `in`, the talent dial.
//   - Parsing of the server's `view` message and the interpolated stream of the other karts.
//   - The own-kart predictor: runs the JS kart port (rallykart.js) on the player's own inputs and reconciles with the
//     server's own-kart view by replaying the inputs sent since (KART_BROADCAST_PLAN 1.6).
import { KartSim, HZ, CARS, K } from './rallykart.js';
import { wrapAngle } from './rallytrack.js';
import { parseSanta } from './santa.js';
import { parseItemsMe, parsePj, FX_SERVER_OWNED } from './rallyitems.js';
import { parseLp } from './rallyloose.js';

const DEG = Math.PI / 180;

// ---------------------------------------------------------------- steering from gravity
export const STEER_DEAD_DEG = 2;
/** Full lock angle (degrees) for the three sensitivity steps 0 (relaxed) .. 2 (twitchy). Until 2026-12-16 45 / 35 / 28: at the original Rally pace a
 *  20 degree tilt (half lock then) took 1.6 s to turn a Dasher 45 degrees at top speed, and a phone test found the kart slow to answer the wheel;
 *  now 1.2 s. Relaxed is the old normal. */
export const STEER_FULL_DEG = [35, 25, 20];
/** Below this much gravity in the screen plane (units of g) the phone lies flat: the angle means nothing, keep the last. */
export const FLAT_G = 0.2;
export const G = 9.80665;

/**
 * Up vector in the device's x/y (screen plane) from deviceorientation beta/gamma degrees: (-cos b sin g, sin b).
 * Android sign convention (the reaction to gravity points up); differences of angles do not care about the sign.
 */
export function planeFromOrientation(beta, gamma) {
  const b = beta * DEG, g = gamma * DEG;
  return [-Math.cos(b) * Math.sin(g), Math.sin(b)];
}

/** Maps an angle difference in degrees to -1..1: dead zone, then linear up to full lock. */
export function steerFromDegrees(deg, sens = 1) {
  const full = STEER_FULL_DEG[Math.min(2, Math.max(0, sens | 0))];
  const a = Math.abs(deg);
  if (a <= STEER_DEAD_DEG) return 0;
  return Math.sign(deg) * Math.min(1, (a - STEER_DEAD_DEG) / (full - STEER_DEAD_DEG));
}

/**
 * Steering wheel from the up vector in the plane of the (landscape) UI: x = UI right, y = UI up (screenGravity() below).
 * Straight ahead is the UI held level with the real world (`ref` = +90 degrees: up is straight up the screen), so the wheel
 * angle is also the angle the scene turns by to keep the horizon level; no calibration tap. `calibrate()` (tests, tools)
 * can still make another pose straight ahead.
 */
export class Steering {
  constructor() { this.ref = Math.PI / 2; this.angle = null; this.mag = 0; this.sens = 1; this.out = 0; this.deg = 0; this.have = false; this.smoothMs = 28; this._last = 0; }
  /** A gravity (up) sample in the UI plane (units of g). */
  feed(gx, gy) {
    const mag = Math.hypot(gx, gy);
    this.mag = mag; this.have = true;
    if (mag < FLAT_G) return;                       // flat: hold the last angle
    this.angle = Math.atan2(gy, gx);
  }
  /** The current pose is straight ahead (not used by the drive screens: level is straight ahead). */
  calibrate() { if (this.angle != null) this.ref = this.angle; this.out = 0; this.deg = 0; }
  get calibrated() { return this.ref != null; }
  /** Degrees the phone is turned clockwise from level (-180..180); the scene turns back by the same angle (stable horizon). */
  degrees() { return this.angle == null || this.ref == null ? 0 : wrapAngle(this.angle - this.ref) / DEG; }
  /** Steer -1..1 (right positive), lightly smoothed; `nowMs` for the smoothing clock. */
  read(nowMs) {
    const dt = this._last ? Math.min(100, nowMs - this._last) : 16;
    this._last = nowMs;
    this.deg = this.degrees();
    const target = steerFromDegrees(this.deg, this.sens);
    const k = 1 - Math.exp(-dt / this.smoothMs);
    this.out += (target - this.out) * k;
    if (Math.abs(this.out) < 0.004) this.out = 0;
    return this.out;
  }
}

// ---------------------------------------------------------------- landscape on any phone, held either way
// Vectors in "math" axes (x right, y up). Device axes: x to the right edge, y to the top edge of the phone in its natural
// (portrait) orientation. The browser turns its viewport by the screen orientation angle (the phone turned that many degrees
// counter-clockwise); the drive screens then turn their landscape UI by a CSS rotation of 0, 90 (clockwise), -90 or 180.
/** Rotates (x, y) counter-clockwise by `deg` degrees. */
export function rotVec(x, y, deg) {
  const a = deg * DEG, c = Math.cos(a), s = Math.sin(a);
  return [x * c - y * s, x * s + y * c];
}
/**
 * The up vector in UI axes from the up vector in device axes: into the viewport by the screen angle (`screen.orientation.angle`,
 * counter-clockwise turn of the phone), then into the UI by its CSS rotation (`uiRot`, clockwise on the screen: UI up is
 * viewport right for 90). Both are the same turn: x' = R(screenAngle + uiRot) x.
 */
export function deviceToUi(dx, dy, screenAngleDeg, uiRotDeg) { return rotVec(dx, dy, (screenAngleDeg || 0) + (uiRotDeg || 0)); }

/**
 * Which way up the landscape UI is drawn. A portrait viewport (rotation lock, or a browser that does not turn) is turned 90 degrees
 * either way, a landscape viewport 0 or 180, always so that the UI's top edge is the phone's upper long edge (from gravity). The
 * choice flips only past 107 degrees of tilt held for 250 ms, so steering never flips it. Without sensors: 90 / 0.
 */
export class UiPose {
  constructor() { this.rot = null; this._wrongSince = 0; }
  /** @param portrait the viewport is taller than wide; @param up up vector in viewport axes (or null); returns the CSS rotation. */
  pick(portrait, up, nowMs = 0) {
    const cands = portrait ? [90, -90] : [0, 180];
    const ok = up && Math.hypot(up[0], up[1]) >= FLAT_G * 1.5;
    const dotUp = (r) => { const u = rotVec(up[0], up[1], r); return u[1] / Math.hypot(u[0], u[1]); };
    if (this.rot == null || !cands.includes(this.rot)) {
      this.rot = ok ? (dotUp(cands[0]) >= dotUp(cands[1]) ? cands[0] : cands[1]) : cands[0];
      this._wrongSince = 0;
      return this.rot;
    }
    if (ok && dotUp(this.rot) < -0.3) {
      if (!this._wrongSince) this._wrongSince = nowMs || 1;
      else if (nowMs - this._wrongSince >= 250) { this.rot = cands[0] === this.rot ? cands[1] : cands[0]; this._wrongSince = 0; }
    } else this._wrongSince = 0;
    return this.rot;
  }
}
/** CSS for the UI root turned by `rot` inside a viewport of w x h: { width, height, transform } (transform-origin 0 0). */
export function uiTransform(rot, w, h) {
  if (rot === 90) return { width: h, height: w, transform: `translateX(${w}px) rotate(90deg)` };
  if (rot === -90) return { width: h, height: w, transform: `translateY(${h}px) rotate(-90deg)` };
  if (rot === 180) return { width: w, height: h, transform: `translate(${w}px, ${h}px) rotate(180deg)` };
  return { width: w, height: h, transform: '' };
}
/** A pointer position (client px) along the UI's x axis, for the touch-steer fallback (only differences matter). */
export function uiXOf(rot, clientX, clientY) { return rot === 90 ? clientY : rot === -90 ? -clientY : rot === 180 ? -clientX : clientX; }

/**
 * Up vector in device axes from the motion sensors. `deviceorientation` (beta, gamma) has one sign convention everywhere and is
 * preferred; `accelerationIncludingGravity` alone has two (Android reports the reaction to gravity, up; iOS reports gravity, down),
 * so its sign is learnt from deviceorientation while both arrive and guessed from the platform otherwise.
 */
export class GravitySource {
  constructor(isIOS = false) { this.accSign = isIOS ? -1 : 1; this.src = ''; }
  /** @param ori [beta, gamma] or null (stale); @param acc [x, y, z] m/s2 or null (stale); returns [x, y] in g or null. */
  read(ori, acc) {
    let o = null, a = null;
    if (ori) o = planeFromOrientation(ori[0], ori[1]);
    if (acc) a = [acc[0] / G, acc[1] / G];
    if (o && a && Math.hypot(...o) > 0.4 && Math.hypot(...a) > 0.4) {
      const d = o[0] * a[0] + o[1] * a[1];
      if (Math.abs(d) > 0.2) this.accSign = d > 0 ? 1 : -1;
    }
    if (o) { this.src = 'ori'; return o; }
    if (a) { this.src = 'acc'; return [a[0] * this.accSign, a[1] * this.accSign]; }
    this.src = '';
    return null;
  }
}

/** Touch steering fallback (phones without motion sensors): slide the thumb left/right of where it went down. */
export class TouchSteer {
  constructor(range = 72) { this.range = range; this.x0 = null; this.out = 0; }
  down(x) { this.x0 = x; this.out = 0; }
  move(x) { if (this.x0 == null) return; const d = x - this.x0; this.out = Math.abs(d) < 5 ? 0 : Math.max(-1, Math.min(1, (d - Math.sign(d) * 5) / (this.range - 5))); }
  up() { this.x0 = null; this.out = 0; }
}

export const BTN = { A: 1, B: 2, C: 4, D: 8, E: 16 };
/** Buttons bits of PROTOCOL `in`: A accelerate (also automatic), B brake, C item slot 1, E item slot 2, D talent. */
export function packButtons({ accel, brake, item, item2, talent, auto }) {
  // auto-accelerate (small children): the brake simply brakes, so A is dropped while it is held (no drift in this mode)
  const a = auto ? !brake : accel;
  return (a ? BTN.A : 0) | (brake ? BTN.B : 0) | (item ? BTN.C : 0) | (talent ? BTN.D : 0) | (item2 ? BTN.E : 0);
}

/**
 * The talent button from a view's own record, for any drive game (Jingle Pop now; Jingle Rally once its view carries `tal` / `tc`):
 * null = no talent (the button is hidden, no gap); else { id, ready, frac } with `frac` the recharge done 0..1 (1 = ready), from
 * `tc` (seconds left) over `full` seconds of recharge. `usable` false (the kart is falling, carried back or rolling over: the server
 * cannot use it this moment) keeps a charged talent dimmed and its taps ignored, with its ring full (`ready` false, `frac` 1).
 */
export function talentDial(me, full = 40, usable = true) {
  if (!me || typeof me.tal !== 'number' || me.tal < 0) return null;
  const tc = Math.max(0, +me.tc || 0), charged = tc <= 0.05;
  return { id: me.tal, ready: charged && !!usable, frac: charged ? 1 : Math.max(0, Math.min(1, 1 - tc / full)) };
}
/** Jingle Rally: the own kart can use its talent now (racing on its wheels: not falling `s` 3, carried 4, finished 5, gone 6, or tumbling). */
export const rallyTalentUsable = (me) => !!me && (me.s | 0) <= 2 && !me.tb;

// ---------------------------------------------------------------- the view message
/** Normalises a `view` message; returns null for anything that is not one. */
export function parseView(m) {
  if (!m || typeof m.k !== 'number' || !m.me || typeof m.me.x !== 'number') return null;
  const n = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : 0);
  const me = m.me, items = parseItemsMe(me);
  return {
    k: m.k,
    me: { x: n(me.x), y: n(me.y), z: n(me.z), h: n(me.h), vx: n(me.vx), vy: n(me.vy), vz: n(me.vz), om: n(me.om), gr: n(me.gr), dr: n(me.dr), bo: n(me.bo), sf: n(me.sf),
      s: n(me.s), st: n(me.st), gc: n(me.gc), lp: n(me.lp) || 1, pl: n(me.pl) || 1, s_: n(me.s_), d: n(me.d), hf: n(me.hf) || 6, car: n(me.car), wr: n(me.wr), gh: n(me.gh), rt: n(me.rt), ce: n(me.ce),
      pt: n(me.pt), rl: n(me.rl), pv: n(me.pv), rv: n(me.rv), yk: n(me.yk), tb: n(me.tb),
      tal: typeof me.tal === 'number' ? me.tal : -1, tc: n(me.tc),     // talent id (-1: none; Rally's view has none yet) and recharge s left
      // items (rallyitems.js): the two slots [item, charges, roulette ticks] x 2, effect bits, pudding seconds, warning bits; ap: the server
      // steers or throws the kart (Shooting Star autopilot, spun out or launched by an item), so the phone shows the server's kart
      it: items.it, fx: items.fx, sx: items.sx, wn: items.wn, tg: typeof me.tg === 'number' ? me.tg : null, ap: (items.fx & FX_SERVER_OWNED) ? 1 : 0 },
    near: (Array.isArray(m.near) ? m.near : []).map((o) => ({ id: o.id, x: n(o.x), y: n(o.y), z: n(o.z), h: n(o.h), sp: n(o.sp), s: n(o.s), car: n(o.car), gh: n(o.gh), pt: n(o.pt), rl: n(o.rl), fx: n(o.ix) | 0, tg: typeof o.tg === 'number' ? o.tg : null })),
    far: Array.isArray(m.far) ? m.far.map((o) => ({ id: o.id, x: n(o.x), z: n(o.z) })) : null,
    full: m.trk != null ? { trk: String(m.trk), laps: m.laps | 0, night: !!m.night, mir: !!m.mir, sd: typeof m.sd === 'number' ? m.sd : null, sunset: typeof m.dk === 'number' } : null,
    dk: typeof m.dk === 'number' && Number.isFinite(m.dk) ? Math.max(0, Math.min(255, m.dk)) / 255 : null,   // a sunset run's light 0..1 (null = unchanged)
    sa: parseSanta(m.sa),          // Santa's flyover: undefined = unchanged (santa.js)
    w: typeof m.w === 'number' ? m.w : -1,                  // the winner's player id once someone finished first (-1 before)
    cel: typeof m.cel === 'number' ? m.cel : -1,            // seconds left of the victory lap (-1 while racing): every phone follows the winner
    ib: Array.isArray(m.ib) ? m.ib.map(n) : null,           // item boxes that are down (30-bit words, rallyboxes.js boxDown); null = all up
    pj: parsePj(m.pj),                                      // items in play within 90 m (rallyitems.js parsePj); null = none
    loose: parseLp(m.lp),                                   // loose props away from their spots (rallyloose.js: six ints each); null = all home
    cr: parseCr(m.cr),                                      // knocked critter beings within 160 m (RallyCritKnock); null = all on their routes
  };
}

/**
 * The view's knocked critter beings (C# RallyCritKnock, JingleRally.CritterPhysics.cs): road piece p, element index e, slot b, displacement
 * dx/dz and lift dy (m), tumble ta (rad) about the axis of heading th, s seconds since the hit, bk 1 while walking back, v the hit variant 0..2.
 * Returns the sanitised records (rallyworld.js critterDraws keys them by `p:e:b`) or null when there are none.
 */
export function parseCr(cr) {
  if (!Array.isArray(cr) || !cr.length) return null;
  const n = (v) => (typeof v === 'number' && Number.isFinite(v) ? v : 0);
  const out = [];
  for (const k of cr) {
    if (!k || typeof k !== 'object' || typeof k.e !== 'number' || typeof k.b !== 'number') continue;
    out.push({ p: n(k.p) | 0, e: k.e | 0, b: k.b | 0, dx: n(k.dx), dz: n(k.dz), dy: n(k.dy), ta: n(k.ta), th: n(k.th), s: Math.max(0, n(k.s)), bk: n(k.bk) ? 1 : 0, v: n(k.v) | 0 });
  }
  return out.length ? out : null;
}

/**
 * The knocked critter beings between views: the view's `cr` arrives 20 to 30 times a second while the phone draws at up to 60, so a thrown
 * penguin would jump a few decimetres per view and its hit clip would step. This plays them one view interval behind, eased from the
 * previous view's record of the same being (p:e:b) to the newest one: displacement, lift and tumble interpolated, the clip time `s` running
 * on continuously (a fresh knock eases out of its route position; a new hit restarts the clip). feed() with every view, at() each frame.
 */
export class KnockStream {
  constructor() { this.prev = new Map(); this.cur = new Map(); this.list = null; this.at0 = 0; this.span = 50; this.lastK = -1; this.out = []; }
  /** @param cr parseView(m).cr (null = nobody knocked) @param k the view's server tick @param nowMs its arrival (performance.now()) */
  feed(cr, k, nowMs) {
    if (typeof k === 'number' && this.lastK >= 0 && k > this.lastK) this.span = Math.max(16, Math.min(120, ((k - this.lastK) * 1000) / HZ));
    if (typeof k === 'number') this.lastK = k;
    // where each being is drawn now becomes the start of the next ease (no jump when a view comes early or late)
    const shown = new Map(); for (const r of this.at(nowMs) || []) shown.set(`${r.p}:${r.e}:${r.b}`, r);
    this.prev = shown;
    this.cur = new Map(); this.list = cr;
    if (cr) for (const r of cr) this.cur.set(`${r.p}:${r.e}:${r.b}`, r);
    this.at0 = nowMs;
  }
  /** The knocks to draw at `nowMs` (the same record shape as parseView's cr; the array is reused), or null when nobody is knocked. */
  at(nowMs) {
    if (!this.list || !this.cur.size) return null;
    const el = nowMs - this.at0, f = Math.max(0, Math.min(1, el / this.span)), out = this.out;
    out.length = 0;
    for (const [key, c] of this.cur) {
      const a = this.prev.get(key) || { dx: 0, dz: 0, dy: 0, ta: 0, th: c.th };   // a fresh knock eases out of its route position
      // the clip runs on at real time, one view interval behind (a new hit's record restarts it), at most 0.15 s past the newest record
      const s = Math.max(0, Math.min(c.s + 0.15, c.s + (el - this.span) / 1000));
      out.push({ p: c.p, e: c.e, b: c.b, dx: a.dx + (c.dx - a.dx) * f, dz: a.dz + (c.dz - a.dz) * f, dy: a.dy + (c.dy - a.dy) * f, ta: a.ta + (c.ta - a.ta) * f,
        th: a.th + wrapAngle(c.th - a.th) * f, s, bk: c.bk, v: c.v });
    }
    return out;
  }
}

/** The other karts, played back `delayMs` behind the newest data, interpolated (the stream clock as in sizzle3d.js). */
export class OthersStream {
  constructor() { this.reset(); }
  reset() { this.buf = []; this.base = null; this.recent = []; this.lastK = -1; this.far = new Map(); this.farAt = 0; }
  feed(v, nowMs) {
    if (v.k < this.lastK - 30) this.reset();
    if (v.k <= this.lastK) return false;
    const at = nowMs - (v.k * 1000) / HZ;
    this.recent.push(at); if (this.recent.length > 12) this.recent.shift();
    if (this.base == null || at < this.base) this.base = at;
    else if (at > this.base + 300) { this.base = at; this.recent = [at]; }
    else if (this.recent.length >= 12) { const lo = Math.min(...this.recent); if (lo > this.base + 25) this.base = lo; }
    const near = new Map(); for (const o of v.near) near.set(o.id, o);
    this.buf.push({ k: v.k, near });
    while (this.buf.length > 30) this.buf.shift();
    this.lastK = v.k;
    if (v.far) { for (const o of v.far) this.far.set(o.id, o); this.farAt = nowMs; }
    return true;
  }
  /** The server tick whose packet reaches us now at the least delay (the stream clock): the newest state we could have. */
  clockTick(nowMs) { return this.base == null ? null : ((nowMs - this.base) * HZ) / 1000; }

  /**
   * The rivals' kart-contact state at server tick `tick` (may be past the newest sample): interpolated between samples,
   * extrapolated with the last measured velocity beyond it (at most 30 ticks). The velocity is the one measured over the
   * interval before: contact changes a kart's velocity only after the contact, as in the sim's own order.
   * Returns [{id,x,y,z,h,w,vx,vz,car,mass}] (w: yaw rate from the heading change; ghosts, falling and finished karts left out).
   */
  contactAt(tick) {
    const b = this.buf, out = [];
    if (b.length < 1 || tick == null) return out;
    let i = b.length - 1; while (i > 0 && b[i].k > tick) i--;
    const a = b[i], n = b[Math.min(i + 1, b.length - 1)], p = i > 0 ? b[i - 1] : a;
    for (const [id, o] of a.near) {
      if (o.gh || o.s > 2) continue;
      const q = p.near.get(id), dk = q ? a.k - p.k : 0;
      let vx, vz, w = 0;
      if (q && dk > 0 && dk < 12) { vx = (o.x - q.x) * HZ / dk; vz = (o.z - q.z) * HZ / dk; w = wrapAngle(o.h - q.h) * HZ / dk; }
      else { vx = Math.sin(o.h) * o.sp; vz = -Math.cos(o.h) * o.sp; }
      const nx = n !== a ? n.near.get(id) : null;
      let x, y, z;
      if (nx && n.k > a.k && tick < n.k) { const f = Math.max(0, (tick - a.k) / (n.k - a.k)); x = o.x + (nx.x - o.x) * f; y = o.y + (nx.y - o.y) * f; z = o.z + (nx.z - o.z) * f; }
      else { const dt = Math.min(30, Math.max(0, tick - a.k)) / HZ; x = o.x + vx * dt; y = o.y; z = o.z + vz * dt; }
      let h = o.h;
      if (nx && n.k > a.k && tick < n.k) h += wrapAngle(nx.h - o.h) * Math.max(0, (tick - a.k) / (n.k - a.k)); else h += w * Math.min(30, Math.max(0, tick - a.k)) / HZ;
      out.push({ id, x, y, z, h, w, vx, vz, car: o.car | 0, mass: (CARS[o.car] || CARS[0]).mass });
    }
    return out;
  }

  /** Karts at playback time: Map id -> {x,y,z,h,sp,s,car,fx}. */
  sample(nowMs, delayMs = 100) {
    const out = new Map();
    if (!this.buf.length) return out;
    const rk = ((nowMs - this.base - delayMs) * HZ) / 1000;
    let i = 0;
    while (i + 1 < this.buf.length && this.buf[i + 1].k <= rk) i++;
    const a = this.buf[i], b = this.buf[Math.min(i + 1, this.buf.length - 1)];
    let f = b.k > a.k ? Math.min(1, Math.max(0, (rk - a.k) / (b.k - a.k))) : 0;
    if (rk > this.buf[this.buf.length - 1].k + 20) f = 1;
    if (b.k - a.k > 30) f = rk >= b.k ? 1 : 0;
    for (const [id, p] of b.near) {
      const q = a.near.get(id);
      if (!q || f >= 1) { out.set(id, p); continue; }
      out.set(id, { x: q.x + (p.x - q.x) * f, y: q.y + (p.y - q.y) * f, z: q.z + (p.z - q.z) * f, h: q.h + wrapAngle(p.h - q.h) * f, sp: q.sp + (p.sp - q.sp) * f, s: f < 0.5 ? q.s : p.s, car: p.car, fx: p.fx | 0, tg: p.tg });
    }
    return out;
  }
}

// ---------------------------------------------------------------- prediction
// The server's own-kart sample is old by the trip down and was made from inputs that were old by the trip up. So the
// phone runs a second, "shadow" kart on the same inputs delayed by the up trip: what the server should report if
// nothing but our own driving happened. The sample is compared with the shadow's state at its own time (now minus the
// down trip); that difference is the real disagreement (a bump, a wall, a hit, a model slip) and only that is blended
// into the shown kart, so steering changes are never pulled back by the server's lag.
const INPUT_HISTORY = 90;
const RING = 90;
/** A view later than the stream clock expects by more than this (ms) is not used to correct the kart (Predictor.onServer). */
const STALE_MS = 300;
/** The longest round trip the prediction believes (ms): a bad relay is about 250. */
export const MAX_RTT_MS = 600;
/** After a resume, the server views arriving within this long (ms) are taken as they are (the burst that piled up while the page was away). */
const RESYNC_MS = 120;
/** A view arriving this long (ms) after the last frame ran the prediction means the page was frozen (screen off) and is waking up: the views
 *  that piled up meanwhile come now, before the page's own resume (visibilitychange) runs, so the predictor resumes by itself. */
const AWAY_MS = 1000;
/** The drawn kart eases a correction out with this time constant (ms); a jump longer than DRAW_CUT metres is a cut (a respawn), not eased. */
const DRAW_EASE_MS = 110, DRAW_CUT = 6;
/** Whether a frame at `now` is drawn. At the full rate every display frame is (60 and 90 Hz phones), on 120 Hz every second one; a slow phone
 *  (`fps` 30, or ?fps=) keeps its cap. Skipping by "1000 / 60 - 3" drew every second frame of a 90 Hz phone: 45 a second, unevenly. */
export const frameDue = (now, last, fps, forced = false) => now - last >= (fps >= 50 && !forced ? 9.5 : 1000 / fps - 3);
const snapOf = (k, tick) => ({ tick, x: k.x, y: k.y, z: k.z, psi: k.psi, vx: k.vx, vy: k.vy, vz: k.vz, om: k.om, gr: k.grounded ? 1 : 0, dr: k.drifting ? k.driftTier * k.driftDir : 0, df: k.drifting ? 1 : 0, bo: k.boostTicks > 0 ? 1 : 0 });
export class Predictor {
  /** @param model TrackModel */
  constructor(model, make = (m, car) => new KartSim(m, car), owned = (s) => s >= 3) {   // make: builds a kart sim for the model (Jingle Pop passes its own); owned: server state codes the server decides (not predicted)
    this.make = make; this.owned = owned;
    this.m = model; this.kart = make(model, 0); this.shadow = make(model, 0); this.scratch = make(model, 0);
    this.have = false; this.acc = 0; this.lastNow = 0; this.hist = []; this.ring = []; this.ticks = 0;
    this.drawOff = { x: 0, y: 0, z: 0, psi: 0 };      // what is left of the last corrections in the drawn kart (pose)
    this.rttMs = 40;                      // round trip phone -> laptop -> phone; set from the link
    this.snapDist = 4;                    // a miss larger than this (m) snaps instead of blending
    this.followUntil = 0; this.followMin = 0; this.snapTicks = [];  // pinned in a pile of karts: follow the server for a second instead of fighting it
    this.serverOwned = false;             // the server decides this kart now (fell, elf carry, finished, gone)
    this.stats = { n: 0, sum: 0, max: 0, snaps: 0, errs: [] };
    this.events = [];
    this.clockOff = 0;                    // server tick = local tick + clockOff (the track elements move with the server clock)
    this.model = model; this.probe = null; this.contactMargin = 0.1; this.minClosing = 8; this.resyncDist = 0.35;
    this.rivals = null;                   // OthersStream: kart-to-kart contact is predicted against the interpolated rivals
  }
  /** The match seed (full view `sd`) and our player id: the gift box surprise of the kart port is Trait(seed, id, salt). */
  /** Santa's gifts on the road (santa.js SantaState.gifts): the kart ports pick them up as the server does. */
  setSanta(gifts) { this.santaGifts = gifts || null; for (const k of [this.kart, this.shadow, this.scratch, this.probe]) if (k) k.santa = this.santaGifts; }
  /** The loose props (rallyloose.js LooseProps, fed with the views' `lp`): the kart ports meet the heavy ones where the server has them. */
  setLoose(loose) { this.loose = loose || null; for (const k of [this.kart, this.shadow, this.scratch, this.probe]) if (k) k.loose = this.loose; }
  identity(seed, playerId) { for (const k of [this.kart, this.shadow, this.scratch, this.probe]) if (k) { k.seed = seed | 0; k.playerId = playerId | 0; } this.seed = seed | 0; this.playerId = playerId | 0; }
  reset() { this.lostAt = null; this.followUntil = 0; this.snapTicks = []; this.have = false; this.hist.length = 0; this.ring.length = 0; this.serverOwned = false; this.acc = 0; this.lastNow = 0; }
  /** Seconds on the server's element clock of the shown kart (the clock its inputs are applied at): for drawing the moving parts of the track. */
  elementClock() { return Math.max(0, this.ticks + (this.frozen ? 0 : this.acc * HZ / 1000) + this.clockOff + this.oneWayTicks) / HZ; }

  /**
   * Where to draw the own kart this frame. The sim runs in 60 Hz ticks and the server's corrections move it at once; drawn as it is, the
   * kart (and with it the camera and the whole world) advanced by 0, 1 or 2 ticks a frame on any display not locked to 60 Hz, and twitched
   * with every view. So: carried on by the part of a tick that has passed (no added delay), plus what is left of the last corrections, which
   * fades out. Only the picture: the sim, its contacts and what is sent are untouched.
   */
  pose() {
    const k = this.kart, a = this.frozen || this.serverOwned ? 0 : Math.min(this.acc, 1000 / HZ) / 1000, e = this.drawOff;
    const vy = k.grounded ? k.vyG : k.vy;
    return { x: k.x + k.vx * a + e.x, y: k.y + (Number.isFinite(vy) ? vy : 0) * a + e.y, z: k.z + k.vz * a + e.z, psi: k.psi + k.om * a + e.psi };
  }
  /** The kart was last drawn at `from` (x, y, z, psi): ease from there to where it is now. */
  easeFrom(from) {
    const e = this.drawOff; e.x = e.y = e.z = e.psi = 0;
    const p = this.pose(), dx = from.x - p.x, dy = from.y - p.y, dz = from.z - p.z;
    if (Math.hypot(dx, dy, dz) > DRAW_CUT) return;
    e.x = dx; e.y = dy; e.z = dz; e.psi = wrapAngle(from.psi - p.psi);
  }
  /** The trip one way in ticks. The round trip is capped at MAX_RTT_MS: a measurement that spans a page freeze (screen off) is seconds long, and
   *  a shadow kart that many ticks behind (with only INPUT_HISTORY inputs kept) made every server view a miss: snap, replay, snap back. */
  get oneWayTicks() { return Math.max(0, Math.round(Math.min(MAX_RTT_MS, this.rttMs || 0) * 0.5 / (1000 / HZ))); }

  /**
   * The page was away (screen off, another app, the tab frozen): no ticks ran, the server's views may have piled up in the socket and come
   * now in a burst, and the inputs, the time alignment and the stream clock are all from before. Start over like a new game: the shown kart
   * is the server's newest kart (every view in the next RESYNC_MS is taken as it is, so the last of a burst wins), then predicted from there.
   */
  resume(nowMs = 0) {
    this.reset();
    this._recent = null; this._base = null; this._offs = null; this._mis = null;
    this.lastNow = nowMs; this.acc = 0;
    this._lastK = null; this._lateSince = null;
    this._resyncUntil = nowMs + RESYNC_MS;
    this.stats.resumes = (this.stats.resumes || 0) + 1;
  }

  /**
   * The game is paused or counting down to resume (state `paused` / `resumeIn`): the server does not tick, so neither does the
   * prediction (no ticks run, server views are only remembered). On resume the kart starts over from the newest server state, so
   * both clocks run on from the same tick.
   */
  setFrozen(frozen, nowMs = 0) {
    frozen = !!frozen;
    if (frozen === !!this.frozen) return;
    this.frozen = frozen;
    this.lastNow = nowMs; this.acc = 0;
    if (frozen) return;
    const last = this._frozenView;
    this._frozenView = null;
    this.reset();
    this._recent = null; this._base = null; this._offs = null;   // the stream clock and alignment start over too
    if (last) this.onServer(last.me, last.tick, nowMs);
    this.lastNow = nowMs; this.acc = 0;                           // no catch-up burst for the paused time
  }

  /** Runs the 60 Hz ticks that are due at `nowMs`; `pad()` returns {steer, accel, brake} for each tick. */
  advance(nowMs, pad) {
    if (this.frozen) { this.lastNow = nowMs; this.acc = 0; return 0; }
    if (!this.have) { this.lastNow = nowMs; return 0; }
    let dt = nowMs - this.lastNow; this.lastNow = nowMs;
    if (dt > 250) dt = 250; if (dt < 0) dt = 0;
    this.acc += dt;
    { const f = Math.exp(-dt / DRAW_EASE_MS), e = this.drawOff; e.x *= f; e.y *= f; e.z *= f; e.psi *= f; }
    const step = 1000 / HZ;
    let n = 0;
    while (this.acc >= step - 1e-6 && n < 15) {
      this.acc -= step; n++;
      const p = pad();
      this.hist.push([p.steer, p.accel ? 1 : 0, p.brake ? 1 : 0, p.item ? 1 : 0]);
      if (this.hist.length > INPUT_HISTORY) this.hist.shift();
      this.ticks++;
      this._contact(nowMs);
      if (this.serverOwned && this.ownS === 3 && this.kart.lostDrop !== undefined && this.kart.y > this.ownY - 12) {      // Rally only (Jingle Pop's state codes differ)
        // the server's fall (state 3) goes on between its views: a late or frozen view must not leave the kart hanging in the air
        const k = this.kart, dt = 1 / HZ; k.vy -= K.gravity * dt; k.y += k.vy * dt;      // straight down: across, a wall may stop it
      }
      if (this.serverOwned || this.ticks < this.followUntil) continue;
      this.shadow.clock = this.ticks - 1 + this.clockOff; this.kart.clock = this.shadow.clock + this.oneWayTicks;
      this.kart.tick(p.steer, p.accel, p.brake, p.item);
      if (this.kart.events.length) { this.events.push(...this.kart.events); this.kart.events.length = 0; }
      if (this.kart.state !== 'racing' && this.kart.lostDrop !== undefined) {
        // the port fell before the server's fall arrived (a round trip, longer through a frozen relay): it drops on (it never hangs in the
        // air at the lip), and remembers when, so a server that says it is still racing well after that takes the kart back (onServer)
        if (this.lostAt == null) { this.lostAt = this.ticks; this.lostY = this.kart.y; }
        const k = this.kart;
        if (k.lostDrop && k.y > this.lostY - 12) { const dt = 1 / HZ; k.vy = Math.min(k.vy, 0) - K.gravity * dt; k.y += k.vy * dt; }      // straight down: across, a wall may stop it
      }
      const d = this.hist[Math.max(0, this.hist.length - 1 - this.oneWayTicks)];
      this.shadow.tick(d[0], d[1], d[2], d[3]); this.shadow.events.length = 0;
      this.ring.push(snapOf(this.shadow, this.ticks)); if (this.ring.length > RING) this.ring.shift();
    }
    return n;
  }

  /** Sets what the two karts bump into this tick. The shadow kart is the server's state at (newest sample + down trip); the shown
   *  kart is the server's state one up trip later. Rivals are looked up at those server ticks. */
  _contact(nowMs) {
    const rv = this.rivals, rk = rv && rv.clockTick(nowMs);
    if (rk == null) { this.kart.rivals = this.shadow.rivals = null; return; }
    const down = this.oneWayTicks + Math.round(this.excessMs / (1000 / HZ));
    const t0 = rk + down, t1 = t0 + this.oneWayTicks;
    this.kart.contactMargin = this.shadow.contactMargin = this.contactMargin; this.kart.contactMinClosing = this.shadow.contactMinClosing = this.minClosing; if (this.probe) this.probe.contactMargin = this.contactMargin;
    this.shadow.rivals = (sub) => rv.contactAt(t0 + (sub + 1) / 2);
    this.kartRivals = (sub) => rv.contactAt(t1 + (sub + 1) / 2);
    if (this.bumpShown) this.kart.rivals = this.kartRivals;
  }

  /**
   * Stream clock as in OthersStream: the least delayed recent arrival sets the base; the excess is this packet's jitter. A packet more than
   * 400 ms behind the base moves the base only when such packets keep coming for a second of wall clock (the path really got slower): the
   * online tunnel holds everything for 1-4 s now and then and lets it go in one burst, and rebasing on the burst's first (oldest) view made
   * it look fresh, so the kart snapped back to where the server had it seconds ago.
   */
  _sync(k, nowMs) {
    this.excessMs = 0;
    if (k == null) return;
    const at = nowMs - (k * 1000) / HZ;
    const r = this._recent || (this._recent = []);
    if (k < (this._lastK ?? -1) - 30) { r.length = 0; this._base = null; this._lateSince = null; }
    this._lastK = Math.max(this._lastK ?? -1, k);
    if (this._base == null || at < this._base) { this._base = at; this._lateSince = null; r.push(at); }
    else if (at > this._base + 400) {
      // held up: kept out of the recent arrivals too (a burst of them would lift the base by the window rule below)
      if (this._lateSince == null) this._lateSince = nowMs;
      else if (nowMs - this._lateSince >= 1000) { this._base = at; r.length = 0; r.push(at); this._lateSince = null; }
    } else {
      this._lateSince = null;
      r.push(at); if (r.length > 30) r.shift();
      if (r.length >= 30) { const lo = Math.min(...r); if (lo > this._base + 25) this._base = lo; }
    }
    if (r.length > 30) r.shift();
    this.excessMs = Math.max(0, at - this._base);
  }

  _own(me, tick = null) { const k = this.kart; k.load(me, tick); this.ownS = me.s; this.ownY = me.y; if (tick != null) this.clockOff = tick - this.ticks; this.serverOwned = true; this.have = true; this.lostAt = null; this.hist.length = 0; this.ring.length = 0; }

  /** The server's own-kart view `me` (tick `serverTick` of the server) arrived at `nowMs`. */
  onServer(me, serverTick = null, nowMs = 0) {
    const was = this.have && !this.serverOwned ? this.pose() : null;
    this._onServer(me, serverTick, nowMs);
    if (was && this.have && !this.serverOwned) this.easeFrom(was);
  }
  _onServer(me, serverTick, nowMs) {
    if (this.frozen && this.have) { this._frozenView = { me, tick: serverTick }; return; }
    // waking up from a frozen page (no frame for a second, then the socket's backlog): the backlog is not compared with the prediction from
    // before the freeze (its last views are fresh enough to pass the stale check and snapped the kart to an old place); start over from it.
    // A stalled tunnel (rally-steer-lag) keeps the frames running: that is the stale check's case, not this one
    if (this.have && this.lastNow > 0 && nowMs - this.lastNow > AWAY_MS && nowMs > (this._resyncUntil ?? -1)) this.resume(nowMs);
    this._sync(serverTick, nowMs);
    const k = this.kart;
    if (this.owned(me.s) || me.tb || me.ap) { this._own(me, serverTick); return; }          // falling, carried, finished, gone, rolling over, on the victory autopilot: the server owns the kart
    // the port fell but the server, a good while after that (both trips and some), still has the kart racing: the port was wrong (it came down
    // on the lip a hair away from the server's kart). Take the server's kart instead of holding a fallen one (it could not move until it was 4 m off)
    const lostSrv = this.lostAt == null ? Infinity : this.lostAt + this.clockOff + this.oneWayTicks;      // the server tick the shown kart fell at
    const portLostLong = k.state !== 'racing' && k.lostDrop !== undefined && this.lostAt != null && (serverTick != null ? serverTick > lostSrv + 8 : this.ticks - this.lostAt > 2 * this.oneWayTicks + 8);
    if (!this.have || this.serverOwned || portLostLong || nowMs <= (this._resyncUntil ?? -1)) {
      this.lostAt = null;
      k.load(me, serverTick); this.shadow.load(me, serverTick); if (serverTick != null) this.clockOff = serverTick - this.ticks; this.have = true; this.serverOwned = false; this.hist.length = 0; this.ring.length = 0; this.acc = 0; return;
    }
    if (this.ticks < this.followUntil) { if (this.ticks >= this.followMin && Math.hypot(me.vx, me.vz) > 3) this.followUntil = 0; k.load(me, serverTick); this.shadow.load(me, serverTick); if (serverTick != null) this.clockOff = serverTick - this.ticks; this.ring.length = 0; this.stats.follow = (this.stats.follow || 0) + 1; return; }
    // a view held up on the way (a stalled tunnel letting a burst go) tells where the server's kart was long ago: the fresh ones right
    // behind it correct the kart, this one would only pull it back
    if (this.excessMs > STALE_MS) { this.stats.stale = (this.stats.stale || 0) + 1; return; }
    const down = this.oneWayTicks + Math.round(this.excessMs / (1000 / HZ));
    const want = this.ticks - down;
    // The trip times are only estimates and one tick is 0.4 m at 25 m/s: look a few ticks either side of the estimate for
    // the shadow state that matches the sample best (position and velocity), and keep the median of those offsets.
    const at = (tick) => { for (let i = this.ring.length - 1; i >= 0; i--) if (this.ring[i].tick <= tick) return this.ring[i]; return null; };
    let best = null, bestE = Infinity, bestD = 0;
    for (let d = -3; d <= 3; d++) {
      const r = at(want + d); if (!r) continue;
      const e = Math.hypot(me.x - r.x, me.z - r.z) + 0.3 * Math.hypot(me.vx - r.vx, me.vz - r.vz);
      if (e < bestE - 1e-9 || (Math.abs(e - bestE) < 1e-9 && Math.abs(d) < Math.abs(bestD))) { bestE = e; best = r; bestD = d; }
    }
    const offs = this._offs || (this._offs = []);
    if (best) { offs.push(bestD); if (offs.length > 15) offs.shift(); }
    const med = offs.length ? offs.slice().sort((x, y) => x - y)[offs.length >> 1] : 0;
    let s0 = at(want + med) || best;
    if (!s0) { if (!this.ring.length) return; s0 = this.ring[0]; }
    if (serverTick != null) this.clockOff = serverTick - s0.tick;
    const dx = me.x - s0.x, dz = me.z - s0.z, dy = me.y - s0.y;
    const err = Math.hypot(dx, dz) + Math.abs(dy) * 0.5;
    const st = this.stats; st.n++; st.sum += err; if (err > st.max) st.max = err;
    st.errs.push(err); if (st.errs.length > 600) st.errs.shift();
    if (err > this.snapDist) {                          // lost it: take the server's kart and replay what was sent since
      k.load(me, serverTick);
      for (let i = this.hist.length - down; i < this.hist.length; i++) if (i >= 0) { const h = this.hist[i]; k.tick(h[0], h[1], h[2], h[3]); }
      k.events.length = 0; this.shadow.load(me, serverTick); if (serverTick != null) this.clockOff = serverTick - this.ticks; this.ring.length = 0; st.snaps++;
      const sn = this.snapTicks; sn.push(this.ticks); while (sn.length && sn[0] < this.ticks - 90) sn.shift();
      if (sn.length >= 3) { this.followMin = this.ticks + 30; this.followUntil = this.ticks + 60 * 20; sn.length = 0; }   // until the server's kart is moving freely again
      return;
    }
    const a = offs.length < 8 ? 0 : 0.3;      // learn the time alignment first, correct after
    const dpsi = wrapAngle(me.h - s0.psi), dvx = me.vx - s0.vx, dvz = me.vz - s0.vz, dvy = me.vy - s0.vy, dom = me.om - s0.om;
    const apply = (t, f) => { t.x += dx * f; t.z += dz * f; t.psi += dpsi * f; t.vx += dvx * f; t.vz += dvz * f; t.om += dom * f; if (me.gr === 0 && !t.grounded) { t.y += dy * f; t.vy += dvy * f; } else if (t.grounded) t.y += dy * f * 0.5; };
    k.ghost = this.shadow.ghost = !!me.gh;
    apply(k, a); apply(this.shadow, a);
    for (const r of this.ring) { r.x += dx * a; r.z += dz * a; r.psi += dpsi * a; r.vx += dvx * a; r.vz += dvz * a; }
    // discrete state the server decides (drift, boost, air): follow it when it disagrees with the shadow twice in a row
    // (one sample can differ by a tick of timing; a lasting difference is a bump, a wall or a landing the shadow missed)
    const mis = this._mis || (this._mis = { dr: 0, bo: 0, gr: 0 });
    const meDr = me.dr, meBo = me.bo > 0 ? 1 : 0, meGr = me.gr ? 1 : 0;
    const srvDrift = meDr !== 0 || me.s === 1;
    mis.dr = (s0.df === 1) !== srvDrift || (s0.df === 1 && meDr !== 0 && s0.dr !== 0 && Math.sign(s0.dr) !== Math.sign(meDr)) ? mis.dr + 1 : 0;
    mis.bo = s0.bo !== meBo ? mis.bo + 1 : 0;
    mis.gr = s0.gr !== meGr ? mis.gr + 1 : 0;
    for (const t of [k, this.shadow]) {
      if (mis.dr >= 2) {
        if (srvDrift) { t.drifting = true; t.driftDir = meDr > 0 ? 1 : meDr < 0 ? -1 : (t.steer < 0 ? -1 : 1); t.driftTier = Math.abs(meDr); t.driftCharge = [0, 0.8, 1.6, 2.6][t.driftTier]; }
        else { t.drifting = false; t.driftCharge = 0; t.driftTier = 0; }
      } else if (meDr !== 0 && t.drifting && Math.abs(meDr) > t.driftTier) { t.driftTier = Math.abs(meDr); t.driftCharge = Math.max(t.driftCharge, [0, 0.8, 1.6, 2.6][t.driftTier]); }
      if (mis.bo >= 2) { t.boostTicks = Math.max(0, Math.floor((me.bo - down / HZ) * HZ)); if (t.boostTicks > 0 && t.boostStr === 0) t.boostStr = 0.85; if (!t.boostTicks) t.boostStr = 0; }
      if (mis.gr >= 2 && t.grounded !== !!meGr) { t.grounded = !!meGr; t.y = me.y; t.vy = me.vy; if (meGr) t.vyG = 0; t.airTicks = 0; }
    }
    if (mis.dr >= 2) mis.dr = 0; if (mis.bo >= 2) mis.bo = 0; if (mis.gr >= 2) mis.gr = 0;
    k.surface = me.sf;
    if (k.syncGuards) { k.syncGuards(me); this.shadow.syncGuards(me); }
    // The shown kart runs on the newest inputs, the shadow on the delayed ones. The shadow is aligned with what the server did, so
    // the shown kart should be the shadow carried forward by the up trip's inputs. It drifts from that by a metre or two over a
    // minute (different timing of the same inputs, contacts the server resolved another way): pull it back, gently.
    const pr = this.probe || (this.probe = this.make(this.m, k.carIndex)); pr.seed = this.seed | 0; pr.playerId = this.playerId | 0;
    pr.copyFrom(this.shadow); pr.santa = this.santaGifts || null; pr.contactMargin = this.contactMargin; pr.contactMinClosing = this.minClosing; pr.rivals = this.kartRivals || null; pr.ghost = k.ghost;
    for (let i = Math.max(0, this.hist.length - this.oneWayTicks); i < this.hist.length; i++) { const h = this.hist[i]; pr.tick(h[0], h[1], h[2], h[3]); }
    pr.events.length = 0;
    const ex = pr.x - k.x, ez = pr.z - k.z;
    if (Math.hypot(ex, ez) > this.resyncDist && err < 1.5) {
      const f = Math.hypot(ex, ez) > 6 ? 1 : 0.4;
      k.x += ex * f; k.z += ez * f; k.psi += wrapAngle(pr.psi - k.psi) * f; k.vx += (pr.vx - k.vx) * f; k.vz += (pr.vz - k.vz) * f; k.om += (pr.om - k.om) * f;
      this.stats.resync = (this.stats.resync || 0) + 1;
    }
  }

  /** Mean / 95th percentile / max / snaps of the miss (m) between the shadow kart and the server's sample. */
  errorStats() {
    const e = this.stats.errs.slice().sort((a, b) => a - b);
    return { n: this.stats.n, mean: this.stats.n ? this.stats.sum / this.stats.n : 0, p95: e.length ? e[Math.floor(e.length * 0.95)] : 0, max: this.stats.max, snaps: this.stats.snaps };
  }
}
