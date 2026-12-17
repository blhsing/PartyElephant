// Party Elephant phone page: Sizzle Cube's own-pan prediction (no DOM: runs under node).
//   - SizzlePhysics: a port of src/PartyElephant.Core/Minigames/SizzlePhysics.cs (the steak cube in the moving pan), line for line, in
//     doubles (the C# runs in float: web/test/sizzle-test.mjs checks the parity against web/test/sizzle-vectors.json from tools/sizzle-phone).
//   - PanSim: one pan as SizzleCube.OnTick runs it (tilt from the input, a toss on a new packet's flick, the step, the rest bookkeeping and
//     the pan's cosmetic events: flip / hop / hit / land). Cooking, burning, finishing and new cubes stay with the server.
//   - SzStream: the interpolated playback of the server's `sz` samples (what the phone drew before prediction, and still draws for the
//     server-owned parts: cook levels, state, events; and the watched pans of the split-screen view).
//   - SizzlePredictor: the player's own pan, simulated on the phone from its own inputs at once, reconciled with the server: every `sz`
//     carries the physics state (`ph`) at its tick, the input `ak` that tick ran on and for how many ticks in a row (`an`: PROTOCOL
//     "Own-avatar prediction", SimBase.AppliedSeq / AppliedRun); the predictor loads it, replays the inputs it sent after that and blends the small difference out over ~150 ms (a snap on discrete events: lost / new cube / another face down).
// PROTOCOL "Phone views" (`sz`), docs/PROTOCOL.md.

export const HZ = 60, DT = 1 / HZ;

// ---- geometry (SizzlePhysics) ----
export const CUBE = 0.30, ROUND = 0.02, FLOOR_R = 0.44, ARC_R = 0.10, WALL_DEG = 65, DEPTH = 0.24, BASE_R = 0.46;
const WALL_A = WALL_DEG * Math.PI / 180;
export const ARC_END_R = FLOOR_R + ARC_R * Math.sin(WALL_A), ARC_END_Y = ARC_R * (1 - Math.cos(WALL_A)), WALL_SLOPE = Math.tan(WALL_A);
export const RIM_R = ARC_END_R + (DEPTH - ARC_END_Y) / WALL_SLOPE;
// ---- physics tuning ----
export const GRAVITY = 32, MU = 0.12, MU_WALL = 0.05, RESTITUTION = 0.2, BOUNCE_MIN_SPEED = 0.7, OIL_DRAG = 2.5, OIL_SPIN_DRAG = 2.0;
export const SUB_STEPS = 4, ITERATIONS = 8;
const BETA = 0.25, SLOP = 0.002, INV_M = 1, INV_I = 6 / (CUBE * CUBE);
// ---- pan control ----
export const TILT_MAX = 0.32, TILT_LAG = 0.06, TILT_RATE = 3.5, FLICK_MAX = 4.5, LIFT_PER_G = 1.95, SNAP_PER_G = 2.9;
export const RISE_T = 0.05, BRAKE_T = 0.03, RETURN_RATE = 9, FAR_BIAS = 0.08, PULL_PER_G = 0.6, CATCH_PER_G = 0.08;
export const CATCH_RATE = 9, CATCH_SECONDS = 0.4, CENTER_RATE = 2.2, TOSS_SECONDS = RISE_T + BRAKE_T + 0.3;
export const COUNTER_Y = -0.04;
const RIM_SAMPLES = 5;
// ---- SizzleCube ----
export const NOISE_FLICK = 0.6, FLIP_MIN = 1.2, FLAT_DOT = 0.94, REST_SPEED = 0.35, REST_SPIN = 2.5, HIT_SPEED = 1.2;
export const HOLD_FLICK_TICKS = 30;
export const STATE_SCALE = 10000, STATE_HEAD = 13, STATE_FULL = STATE_HEAD + 25;

const clamp = (v, a, b) => (v < a ? a : v > b ? b : v);

// ---- small vector / quaternion helpers (System.Numerics conventions: q = [x, y, z, w], q1 * q2 = Hamilton product) ----
const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
const scale = (a, k) => [a[0] * k, a[1] * k, a[2] * k];
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const len = (a) => Math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2]);
const norm = (a) => { const l = len(a); return [a[0] / l, a[1] / l, a[2] / l]; };
/** Vector3.Transform(v, q). */
export function rot(q, v) {
  const x = q[0], y = q[1], z = q[2], w = q[3];
  const tx = 2 * (y * v[2] - z * v[1]), ty = 2 * (z * v[0] - x * v[2]), tz = 2 * (x * v[1] - y * v[0]);
  return [v[0] + w * tx + (y * tz - z * ty), v[1] + w * ty + (z * tx - x * tz), v[2] + w * tz + (x * ty - y * tx)];
}
export const qmul = (a, b) => [
  a[3] * b[0] + a[0] * b[3] + a[1] * b[2] - a[2] * b[1],
  a[3] * b[1] - a[0] * b[2] + a[1] * b[3] + a[2] * b[0],
  a[3] * b[2] + a[0] * b[1] - a[1] * b[0] + a[2] * b[3],
  a[3] * b[3] - a[0] * b[0] - a[1] * b[1] - a[2] * b[2],
];
export const qconj = (q) => [-q[0], -q[1], -q[2], q[3]];
export const qnorm = (q) => { const l = Math.hypot(q[0], q[1], q[2], q[3]) || 1; return [q[0] / l, q[1] / l, q[2] / l, q[3] / l]; };
const qaxis = (ax, ang) => { const s = Math.sin(ang / 2); return [ax[0] * s, ax[1] * s, ax[2] * s, Math.cos(ang / 2)]; };
/** Angle (rad) between two orientations. */
export function qangle(a, b) { const d = Math.abs(a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3]); return 2 * Math.acos(Math.min(1, d)); }
export function qslerp(a, b, t) {
  let d = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
  let bb = b;
  if (d < 0) { d = -d; bb = [-b[0], -b[1], -b[2], -b[3]]; }
  if (d > 0.9995) return qnorm([a[0] + (bb[0] - a[0]) * t, a[1] + (bb[1] - a[1]) * t, a[2] + (bb[2] - a[2]) * t, a[3] + (bb[3] - a[3]) * t]);
  const th = Math.acos(d), s = Math.sin(th), wa = Math.sin((1 - t) * th) / s, wb = Math.sin(t * th) / s;
  return [a[0] * wa + bb[0] * wb, a[1] * wa + bb[1] * wb, a[2] * wa + bb[2] * wb, a[3] * wa + bb[3] * wb];
}

/** Height of the pan's inner surface at radius r (pan-local) and its slope dh/dr: [h, slope]. */
export function surface(r) {
  if (r <= FLOOR_R) return [0, 0];
  if (r <= ARC_END_R) {
    const d = r - FLOOR_R, s = Math.sqrt(Math.max(1e-8, ARC_R * ARC_R - d * d));
    return [ARC_R - s, d / s];
  }
  return [ARC_END_Y + (r - ARC_END_R) * WALL_SLOPE, WALL_SLOPE];
}

/** Pan orientation for a rotation vector (about X, about Z). */
export function panRotation(ax, az) {
  const ang = Math.hypot(ax, az);
  return ang < 1e-7 ? [0, 0, 0, 1] : qaxis([ax / ang, 0, az / ang], ang);
}

/** Lifted-edge direction (x, z) for a phone tilt (SizzlePhysics.LiftedEdge). */
export function liftedEdge(tx, ty) {
  const kx = clamp(tx, -1, 1), ky = clamp(ty, -1, 1) - FAR_BIAS;
  const l2 = kx * kx + ky * ky;
  if (l2 < 1e-8) return [0, -1];
  const l = Math.sqrt(l2);
  return [kx / l, ky / l];
}

const C0 = CUBE / 2 - ROUND;
const CORNERS = Array.from({ length: 8 }, (_, i) => [(i & 1) === 0 ? -C0 : C0, (i & 2) === 0 ? -C0 : C0, (i & 4) === 0 ? -C0 : C0]);
const UP = [0, 1, 0];

export class SizzlePhysics {
  constructor() {
    this.X = [0, CUBE / 2 + 0.0005, 0]; this.V = [0, 0, 0]; this.W = [0, 0, 0]; this.Q = [0, 0, 0, 1]; this.Lost = false;
    this.Tilt = [0, 0]; this.TiltTarget = [0, 0]; this.Snap = [0, 0]; this.Lift = 0; this.Shift = [0, 0]; this.TossT = -1;
    this.tossV = 0; this.tossW = [0, 0]; this.tossShift = [0, 0]; this.tossPull = [0, 0];
    this.PanPos = [0, 0, 0]; this.PanQ = [0, 0, 0, 1]; this.PanVel = [0, 0, 0]; this.PanOmega = [0, 0, 0];
    this.Touching = 4; this.Impact = 0; this.AirSubSteps = 0;
  }
  static restPos() { return [0, CUBE / 2 + 0.0005, 0]; }
  reset() { this.X = SizzlePhysics.restPos(); this.V = [0, 0, 0]; this.W = [0, 0, 0]; this.Q = [0, 0, 0, 1]; this.Lost = false; this.Touching = 4; this.AirSubSteps = 0; this.Impact = 0; }
  get tossing() { return this.TossT >= 0; }
  copyFrom(o) {
    this.X = o.X.slice(); this.V = o.V.slice(); this.W = o.W.slice(); this.Q = o.Q.slice(); this.Lost = o.Lost;
    this.Tilt = o.Tilt.slice(); this.TiltTarget = o.TiltTarget.slice(); this.Snap = o.Snap.slice(); this.Lift = o.Lift; this.Shift = o.Shift.slice(); this.TossT = o.TossT;
    this.tossV = o.tossV; this.tossW = o.tossW.slice(); this.tossShift = o.tossShift.slice(); this.tossPull = o.tossPull.slice();
    this.PanPos = o.PanPos.slice(); this.PanQ = o.PanQ.slice(); this.PanVel = o.PanVel.slice(); this.PanOmega = o.PanOmega.slice();
    this.Touching = o.Touching; this.Impact = o.Impact; this.AirSubSteps = o.AirSubSteps;
    return this;
  }
  clone() { return new SizzlePhysics().copyFrom(this); }

  /** Loads SizzlePhysics.ExportState (`sz.ph`); returns the passed-through extra (ph[12]). */
  importState(s) {
    const D = (v) => v / STATE_SCALE;
    this.X = [D(s[0]), D(s[1]), D(s[2])];
    this.Q = qnorm([D(s[3]), D(s[4]), D(s[5]), D(s[6])]);
    this.Tilt = [D(s[7]), D(s[8])];
    this.Touching = s[9] | 0; this.AirSubSteps = s[10] | 0; this.Lost = !!s[11];
    const mv = s.length >= STATE_FULL, o = STATE_HEAD;
    const g = (i) => (mv ? D(s[o + i]) : 0);
    this.V = [g(0), g(1), g(2)]; this.W = [g(3), g(4), g(5)];
    this.Snap = [g(6), g(7)]; this.Lift = g(8); this.Shift = [g(9), g(10)];
    this.TossT = mv && s[o + 11] >= 0 ? s[o + 11] / (SUB_STEPS * HZ) : -1;
    this.tossV = g(12); this.tossW = [g(13), g(14)]; this.tossShift = [g(15), g(16)]; this.tossPull = [g(17), g(18)];
    this.PanVel = [g(19), g(20), g(21)]; this.PanOmega = [g(22), g(23), g(24)];
    this.PanPos = [this.Shift[0], this.Lift + BASE_R * Math.sin(Math.hypot(this.Tilt[0], this.Tilt[1])), this.Shift[1]];
    this.PanQ = panRotation(this.Tilt[0] + this.Snap[0], this.Tilt[1] + this.Snap[1]);
    this.TiltTarget = this.Tilt.slice();
    return s[12] | 0;
  }

  /** SizzlePhysics.ExportState (the simulated server of the tests). */
  exportState(extra = 0) {
    const E = (v) => Math.round(clamp(v, -200000, 200000) * STATE_SCALE);
    const head = [E(this.X[0]), E(this.X[1]), E(this.X[2]), E(this.Q[0]), E(this.Q[1]), E(this.Q[2]), E(this.Q[3]), E(this.Tilt[0]), E(this.Tilt[1]), this.Touching, Math.min(this.AirSubSteps, 9999), this.Lost ? 1 : 0, extra];
    const toss = this.TossT < 0 ? -1 : Math.round(this.TossT * SUB_STEPS * HZ);
    const mv = [...this.V, ...this.W, ...this.Snap, this.Lift, ...this.Shift].map(E).concat([toss], [this.tossV, ...this.tossW, ...this.tossShift, ...this.tossPull, ...this.PanVel, ...this.PanOmega].map(E));
    return toss >= 0 || mv.some((v, i) => i !== 11 && Math.abs(v) > 200) ? head.concat(mv) : head;   // SizzlePhysics.MoveEps
  }

  /** Phone tilt (−1..1) → target pan tilt. */
  setTilt(tx, ty) { tx = clamp(tx, -1, 1); ty = clamp(ty, -1, 1); this.TiltTarget = [ty * TILT_MAX, -tx * TILT_MAX]; }

  /** Starts a toss for a flick of g (above rest) with the phone at tilt (tx, ty). */
  toss(g, tx, ty) {
    if (this.tossing || this.Lost) return false;
    g = clamp(g, 0, FLICK_MAX);
    const k = liftedEdge(tx, ty);
    this.tossW = [-k[1] * SNAP_PER_G * g, k[0] * SNAP_PER_G * g];
    this.tossV = LIFT_PER_G * g;
    this.tossShift = [-k[0] * CATCH_PER_G * g, -k[1] * CATCH_PER_G * g];
    this.tossPull = [-k[0] * PULL_PER_G * g, -k[1] * PULL_PER_G * g];
    this.TossT = 0;
    return true;
  }

  updatePan(h) {
    let dx = (this.TiltTarget[0] - this.Tilt[0]) * Math.min(1, h / TILT_LAG), dz = (this.TiltTarget[1] - this.Tilt[1]) * Math.min(1, h / TILT_LAG);
    const dl = Math.hypot(dx, dz), max = TILT_RATE * h;
    if (dl > max) { dx *= max / dl; dz *= max / dl; }
    this.Tilt = [this.Tilt[0] + dx, this.Tilt[1] + dz];
    if (this.TossT >= 0) {
      this.TossT += h;
      let u = -1;
      if (this.TossT <= RISE_T) u = Math.sin(Math.PI / 2 * this.TossT / RISE_T);
      else if (this.TossT <= RISE_T + BRAKE_T) u = 1 - (this.TossT - RISE_T) / BRAKE_T;
      if (u >= 0) {
        this.Lift += this.tossV * u * h;
        this.Snap = [this.Snap[0] + this.tossW[0] * u * h, this.Snap[1] + this.tossW[1] * u * h];
        this.Shift = [this.Shift[0] + this.tossPull[0] * u * h, this.Shift[1] + this.tossPull[1] * u * h];
      } else {
        const k = Math.min(1, RETURN_RATE * h);
        this.Lift -= this.Lift * k; this.Snap = [this.Snap[0] - this.Snap[0] * k, this.Snap[1] - this.Snap[1] * k];
        if (this.TossT >= TOSS_SECONDS) this.TossT = -1;
      }
    } else if (this.Lift !== 0 || this.Snap[0] !== 0 || this.Snap[1] !== 0) {
      const k = Math.min(1, RETURN_RATE * h);
      this.Lift -= this.Lift * k; this.Snap = [this.Snap[0] - this.Snap[0] * k, this.Snap[1] - this.Snap[1] * k];
      if (Math.abs(this.Lift) < 1e-4 && this.Snap[0] * this.Snap[0] + this.Snap[1] * this.Snap[1] < 1e-8) { this.Lift = 0; this.Snap = [0, 0]; }
    }
    const oldPos = this.PanPos, oldQ = this.PanQ;
    if (this.TossT > RISE_T + BRAKE_T && this.TossT < CATCH_SECONDS) {
      const k = Math.min(1, CATCH_RATE * h);
      this.Shift = [this.Shift[0] + (this.tossShift[0] - this.Shift[0]) * k, this.Shift[1] + (this.tossShift[1] - this.Shift[1]) * k];
    } else if (this.Shift[0] !== 0 || this.Shift[1] !== 0) {
      const k = Math.min(1, CENTER_RATE * h);
      this.Shift = [this.Shift[0] - this.Shift[0] * k, this.Shift[1] - this.Shift[1] * k];
      if (this.Shift[0] * this.Shift[0] + this.Shift[1] * this.Shift[1] < 1e-8) this.Shift = [0, 0];
    }
    const tiltAng = Math.hypot(this.Tilt[0], this.Tilt[1]);
    this.PanPos = [this.Shift[0], this.Lift + BASE_R * Math.sin(tiltAng), this.Shift[1]];
    this.PanQ = panRotation(this.Tilt[0] + this.Snap[0], this.Tilt[1] + this.Snap[1]);
    this.PanVel = scale(sub(this.PanPos, oldPos), 1 / h);
    let dq = qmul(this.PanQ, qconj(oldQ));
    if (dq[3] < 0) dq = [-dq[0], -dq[1], -dq[2], -dq[3]];
    this.PanOmega = [dq[0] * (2 / h), dq[1] * (2 / h), dq[2] * (2 / h)];
  }

  _addContact(cs, rc, nw, vp, depth, mu) {
    const vn0 = dot(sub(add(this.V, cross(this.W, rc)), vp), nw);
    if (-vn0 > this.Impact) this.Impact = -vn0;
    cs.push({ R: rc, N: nw, Vp: vp, Depth: depth, Mu: mu, Bounce: vn0 < -BOUNCE_MIN_SPEED ? -RESTITUTION * vn0 : 0, Jn: 0, Jt: [0, 0, 0] });
  }

  /** Advance one 60 Hz tick. */
  step(dt = DT) { const h = dt / SUB_STEPS; for (let s = 0; s < SUB_STEPS; s++) this._subStep(h); }

  _subStep(h) {
    this.updatePan(h);
    this.V = [this.V[0], this.V[1] - GRAVITY * h, this.V[2]];
    const cs = [];
    const invPan = qconj(this.PanQ);
    const cl = rot(invPan, sub(this.X, this.PanPos));
    const cr = Math.sqrt(cl[0] * cl[0] + cl[2] * cl[2]);
    for (let i = 0; i < 8; i++) {
      const r = rot(this.Q, CORNERS[i]);
      const p = add(this.X, r);
      let nw, vp, d, mu = MU;
      if (this.Lost) {
        d = p[1] - COUNTER_Y - ROUND;
        if (d >= 0) continue;
        nw = UP; vp = [0, 0, 0];
      } else {
        const pl = rot(invPan, sub(p, this.PanPos));
        const rr = Math.sqrt(pl[0] * pl[0] + pl[2] * pl[2]);
        if (rr > RIM_R) continue;
        const [hgt, slope] = surface(rr);
        const nl = rr > 1e-6 ? norm([-slope * pl[0] / rr, 1, -slope * pl[2] / rr]) : UP;
        d = (pl[1] - hgt) * nl[1] - ROUND;
        if (d >= 0) continue;
        nw = rot(this.PanQ, nl);
        vp = add(this.PanVel, cross(this.PanOmega, sub(sub(p, scale(nw, ROUND)), this.PanPos)));
        if (slope > 0.05) mu = MU_WALL;
      }
      this._addContact(cs, sub(r, scale(nw, ROUND)), nw, vp, -d, mu);
    }
    if (!this.Lost && cr > RIM_R - CUBE * 0.9) {
      const invQ = qconj(this.Q);
      const baseA = Math.atan2(cl[2], cl[0]), hh = CUBE / 2;
      for (let s = 0; s < RIM_SAMPLES; s++) {
        const a = baseA + (s - (RIM_SAMPLES - 1) / 2) * 0.2;
        const rimW = add(this.PanPos, rot(this.PanQ, [RIM_R * Math.cos(a), DEPTH, RIM_R * Math.sin(a)]));
        const lp = rot(invQ, sub(rimW, this.X));
        const ax = Math.abs(lp[0]), ay = Math.abs(lp[1]), az = Math.abs(lp[2]);
        if (ax >= hh || ay >= hh || az >= hh) continue;
        let ln, pen;
        if (hh - ax <= hh - ay && hh - ax <= hh - az) { pen = hh - ax; ln = [Math.sign(lp[0]), 0, 0]; }
        else if (hh - ay <= hh - az) { pen = hh - ay; ln = [0, Math.sign(lp[1]), 0]; }
        else { pen = hh - az; ln = [0, 0, Math.sign(lp[2])]; }
        const nw = scale(rot(this.Q, ln), -1);
        const vp = add(this.PanVel, cross(this.PanOmega, sub(rimW, this.PanPos)));
        this._addContact(cs, sub(rimW, this.X), nw, vp, pen, MU_WALL);
      }
    }
    const n = cs.length;
    this.Touching = n;
    if (n > 0) {
      this.AirSubSteps = 0;
      let V = this.V, W = this.W;
      for (let it = 0; it < ITERATIONS; it++) {
        for (let k = 0; k < n; k++) {
          const c = cs[k];
          let vr = sub(add(V, cross(W, c.R)), c.Vp);
          const vn = dot(vr, c.N);
          const rn = cross(c.R, c.N);
          const kn = INV_M + INV_I * dot(rn, rn);
          const target = Math.max(c.Bounce, BETA * Math.max(0, c.Depth - SLOP) / h);
          let dj = (target - vn) / kn;
          const old = c.Jn;
          c.Jn = Math.max(0, old + dj);
          dj = c.Jn - old;
          V = add(V, scale(c.N, dj * INV_M));
          W = add(W, scale(rn, dj * INV_I));
          vr = sub(add(V, cross(W, c.R)), c.Vp);
          const vt = sub(vr, scale(c.N, dot(vr, c.N)));
          const vtl = len(vt);
          if (vtl < 1e-7) continue;
          const t = scale(vt, 1 / vtl);
          const rt = cross(c.R, t);
          const kt = INV_M + INV_I * dot(rt, rt);
          let jt = sub(c.Jt, scale(t, vtl / kt));
          const lim = c.Mu * c.Jn, jl = len(jt);
          if (jl > lim) jt = scale(jt, lim / jl);
          const dJ = sub(jt, c.Jt);
          c.Jt = jt;
          V = add(V, scale(dJ, INV_M));
          W = add(W, scale(cross(c.R, dJ), INV_I));
        }
      }
      let nAvg = [0, 0, 0];
      for (let k = 0; k < n; k++) nAvg = add(nAvg, cs[k].N);
      nAvg = norm(nAvg);
      const vpC = this.Lost ? [0, 0, 0] : add(this.PanVel, cross(this.PanOmega, sub(this.X, this.PanPos)));
      const rel = sub(V, vpC);
      const relT = sub(rel, scale(nAvg, dot(rel, nAvg)));
      V = sub(V, scale(relT, Math.min(1, OIL_DRAG * h)));
      const om = this.Lost ? [0, 0, 0] : this.PanOmega;
      W = sub(W, scale(sub(W, om), Math.min(1, OIL_SPIN_DRAG * h)));
      this.V = V; this.W = W;
    } else this.AirSubSteps++;
    this.X = add(this.X, scale(this.V, h));
    const wl = len(this.W);
    if (wl > 1e-7) this.Q = qnorm(qmul(qaxis(scale(this.W, 1 / wl), wl * h), this.Q));
    if (!this.Lost && this._leftThePan()) this.Lost = true;
  }

  _leftThePan() {
    const inv = qconj(this.PanQ);
    const pl = rot(inv, sub(this.X, this.PanPos));
    const r = Math.sqrt(pl[0] * pl[0] + pl[2] * pl[2]);
    if (pl[1] < -0.4) return true;
    if (r <= RIM_R + 0.01) return false;
    const vl = rot(inv, sub(this.V, this.PanVel));
    const vr = (pl[0] * vl[0] + pl[2] * vl[2]) / r;
    return pl[1] < DEPTH + CUBE * 0.5 || vr > 0;
  }

  get panUp() { return rot(this.PanQ, UP); }
  get localPos() { return rot(qconj(this.PanQ), sub(this.X, this.PanPos)); }
  get relSpeed() { return len(sub(this.V, add(this.PanVel, cross(this.PanOmega, sub(this.X, this.PanPos))))); }
  get relSpin() { return len(sub(this.W, this.PanOmega)); }
  /** The pan pose as the view's `pa` (unscaled): [ax, az, x, y, z]. */
  pa() { return [this.Tilt[0] + this.Snap[0], this.Tilt[1] + this.Snap[1], this.PanPos[0], this.PanPos[1], this.PanPos[2]]; }
}

const FACE_NORMALS = [[1, 0, 0], [-1, 0, 0], [0, 1, 0], [0, -1, 0], [0, 0, 1], [0, 0, -1]];
/** The local face whose normal points most along dir, and that dot product (SizzleCube.FaceToward). */
export function faceToward(q, dir) {
  let best = 0, bd = -Infinity;
  for (let f = 0; f < 6; f++) { const d = dot(rot(q, FACE_NORMALS[f]), dir); if (d > bd) { bd = d; best = f; } }
  return [best, bd];
}

// ---------------------------------------------------------------- one pan as SizzleCube runs it
/** Pan state codes as in the view's `s`: 0 cooking, 1 flip now, 2 moving, 3 lost, 4 done, 5 quit. PanSim keeps the sim's own St. */
export const ST_PLAY = 0, ST_LOST = 1, ST_DONE = 2, ST_QUIT = 3;
export class PanSim {
  constructor() {
    this.ph = new SizzlePhysics();
    this.st = ST_PLAY; this.restTicks = 0; this.resting = true; this.airborne = false; this.dropping = false;
    this.landImpact = 0; this.hitTick = -1000; this.tick = 0; this.down = 3; this.flickSerial = 0; this.heldF = 0; this.heldTicks = 0;
  }
  copyFrom(o) {
    this.ph.copyFrom(o.ph);
    this.st = o.st; this.restTicks = o.restTicks; this.resting = o.resting; this.airborne = o.airborne; this.dropping = o.dropping;
    this.landImpact = o.landImpact; this.hitTick = o.hitTick; this.tick = o.tick; this.down = o.down; this.flickSerial = o.flickSerial; this.heldF = o.heldF; this.heldTicks = o.heldTicks;
    return this;
  }
  /** Loads the server's `ph` (and the view's state code `s`). */
  load(ph, s, hf = null) {
    this.heldF = Array.isArray(hf) ? hf[0] / 100 : 0; this.heldTicks = Array.isArray(hf) ? hf[1] | 0 : 0;
    const x = this.ph.importState(ph);
    this.flickSerial = (x >> 16) & 255;
    this.restTicks = x & 255; this.resting = !!(x & 256); this.airborne = !!(x & 512); this.dropping = !!(x & 1024);
    this.st = s === 5 ? ST_QUIT : (x & 4096) || s === 4 ? ST_DONE : (x & 2048) || s === 3 ? ST_LOST : ST_PLAY;
    this.landImpact = 0;
    this.down = faceToward(this.ph.Q, scale(this.ph.panUp, -1))[0];
  }
  /** SizzleCube.RestBits of this pan (`ph[12]`). */
  restBits() { return Math.min(3, this.restTicks) | (this.resting ? 256 : 0) | (this.airborne ? 512 : 0) | (this.dropping ? 1024 : 0) | (this.st === ST_LOST ? 2048 : 0) | (this.st === ST_DONE ? 4096 : 0) | (this.flickSerial << 16); }
  /** The view's state code `s` (SizzleCube.PanSnapshot, without the cook levels: 0 for cooking or flip now). */
  code() { return this.st === ST_QUIT ? 5 : this.st === ST_DONE ? 4 : this.st === ST_LOST ? 3 : this.resting ? 0 : 2; }
  /**
   * One tick (SizzleCube.OnTick for this pan): `inp` = {tx, ty, f, seq}, `prevSeq` = the seq applied on the tick before. Returns the
   * cosmetic events of the tick ([] or [{k, v}]): flip / hop (a toss started), hit (an impact), land (rested after a toss), lost.
   */
  step(inp, prevSeq, events = null) {
    if (this.st === ST_QUIT) return;
    this.tick++;
    const tx = clamp(Number.isFinite(inp.tx) ? inp.tx : 0, -1, 1), ty = clamp(Number.isFinite(inp.ty) ? inp.ty : 0, -1, 1);
    const ph = this.ph;
    ph.setTilt(tx, ty);
    const f = inp.f;
    // a numbered flick (`b` 1..255, repeated until acknowledged) counts once per number; an unnumbered one on its own packet (SizzleCube)
    const serial = (inp.b | 0) & 255;
    const fresh = serial ? serial !== this.flickSerial : inp.seq !== prevSeq;
    if (serial) this.flickSerial = serial;
    // a numbered flick that comes while a toss runs waits for it to end (SizzleCube.HoldFlickTicks)
    let g = 0;
    if (this.st === ST_PLAY && fresh && Number.isFinite(f) && f >= NOISE_FLICK) {
      if (serial && ph.tossing) { this.heldF = f; this.heldTicks = HOLD_FLICK_TICKS; } else g = f;
    } else if (this.heldTicks > 0 && this.st === ST_PLAY && !ph.tossing) { g = this.heldF; this.heldTicks = 0; }
    else if (this.heldTicks > 0 && --this.heldTicks === 0) this.heldF = 0;
    if (g > 0 && ph.toss(g, tx, ty)) {
      if (events) events.push({ k: g < FLIP_MIN ? 'hop' : 'flip', v: Math.min(g, FLICK_MAX) });
    }
    ph.Impact = 0;
    ph.step(DT);
    if (this.st !== ST_LOST && ph.Impact > HIT_SPEED) {
      this.landImpact = Math.max(this.landImpact, ph.Impact);
      if (this.tick - this.hitTick >= 10) { this.hitTick = this.tick; if (events) events.push({ k: 'hit', v: ph.Impact }); }
    }
    if (this.st === ST_PLAY) {
      if (ph.Lost) { this.st = ST_LOST; this.resting = false; if (events) events.push({ k: 'lost' }); return; }
      this._rest(events);
    }
  }
  _rest(events) {
    const ph = this.ph;
    const [down, d] = faceToward(ph.Q, scale(ph.panUp, -1));
    this.down = down;
    if (ph.AirSubSteps >= 8) this.airborne = true;
    const rest = d >= FLAT_DOT && ph.AirSubSteps < 8 && ph.Touching >= 2 && ph.relSpeed < REST_SPEED && ph.relSpin < REST_SPIN;
    this.restTicks = rest ? this.restTicks + 1 : 0;
    const was = this.resting;
    this.resting = rest && (was || this.restTicks >= 3);
    if (this.resting && !was && this.airborne) {
      this.airborne = false;
      if (this.dropping) this.dropping = false;
      else if (events) events.push({ k: 'land', v: this.landImpact });
      this.landImpact = 0;
    }
    if (this.resting && this.dropping) this.dropping = false;
  }
}

// ---------------------------------------------------------------- the stream of server samples, played back interpolated
const M = (a, i) => (a && a[i] != null ? a[i] / 1000 : 0);
const Qv = (a) => (Array.isArray(a) && a.length === 4 && (a[0] || a[1] || a[2] || a[3]) ? qnorm([a[0], a[1], a[2], a[3]]) : [0, 0, 0, 1]);
const lerp = (a, b, k) => a + (b - a) * k;
/**
 * Plays `sz`-shaped samples ({k, s, f, q, p, pa, c, nd, oi, ev}) back `delayMs` behind the newest data, interpolated (the clock of tick 0
 * is the least delayed recent arrival); a big gap or a new cube snaps. sample(now) → the pose {s, f, q, p, pa, c, nd, oi} (q a unit
 * quaternion, p / pa in units) and calls onEvent for every event playback passes (once each).
 */
export class SzStream {
  constructor(delayMs = 90) { this.delayMs = delayMs; this.onEvent = null; this.reset(); }
  reset() { this.buf = []; this.base = null; this.recentAt = []; this.lastK = -1; this.seen = new Set(); this.evFloor = -1; this.renderK = 0; }
  /** Returns false for a late or duplicate sample. */
  feed(m, now) {
    if (!m || typeof m.k !== 'number') return false;
    if (m.k < this.lastK - 30) this.reset();
    if (m.k <= this.lastK) return false;
    const at = now - (m.k * 1000) / HZ;
    const r = this.recentAt;
    r.push(at);
    if (r.length > 12) r.shift();
    if (this.base == null || at < this.base) this.base = at;
    else if (at > this.base + 300) { this.base = at; r.length = 0; r.push(at); }
    else if (r.length >= 12) { const lo = Math.min(...r); if (lo > this.base + 25) this.base = lo; }
    const prev = this.buf[this.buf.length - 1];
    if (prev && m.k - prev.k > 8) this.buf.push({ ...prev, k: m.k - 2, ev: null });
    this.buf.push({ k: m.k, s: m.s | 0, f: m.f | 0, q: m.q, p: m.p, pa: m.pa, c: m.c, nd: m.nd | 0, oi: (m.oi || 0) / 100, ev: m.ev });
    this.lastK = m.k;
    while (this.buf.length > 40) this.buf.shift();
    return true;
  }
  get empty() { return !this.buf.length; }
  sample(now) {
    const buf = this.buf;
    if (!buf.length) return null;
    const renderK = ((now - this.base - this.delayMs) * HZ) / 1000;
    this.renderK = renderK;
    let i = 0;
    while (i + 1 < buf.length && buf[i + 1].k <= renderK) i++;
    const a = buf[i], b = buf[Math.min(i + 1, buf.length - 1)];
    let k = b.k > a.k ? clamp((renderK - a.k) / (b.k - a.k), 0, 1) : 0;
    if (renderK > buf[buf.length - 1].k + 20) k = 1;
    if (b.k - a.k > 30 || (a.s === 3 && b.s !== 3)) k = renderK >= b.k ? 1 : 0;
    const L = (x, y, j) => lerp(M(x, j), M(y, j), k);
    const src = k < 0.5 ? a : b;
    const out = {
      s: src.s, f: src.f, nd: src.nd, c: (src.c || [0, 0, 0, 0, 0, 0]).slice(), oi: lerp(a.oi, b.oi, k),
      q: qslerp(Qv(a.q), Qv(b.q), k), p: [L(a.p, b.p, 0), L(a.p, b.p, 1), L(a.p, b.p, 2)], pa: [0, 1, 2, 3, 4].map((j) => L(a.pa, b.pa, j)),
    };
    for (let j = 0; j <= Math.min(i + 1, buf.length - 1); j++) {
      for (const e of buf[j].ev || []) {
        if (e.t > renderK + 1 || e.t <= this.evFloor) continue;
        const key = e.t + ':' + e.k;
        if (this.seen.has(key)) continue;
        this.seen.add(key);
        if (this.onEvent) this.onEvent(e);
      }
    }
    if (this.seen.size > 200) { this.evFloor = renderK - 30; for (const key of this.seen) if (+key.split(':')[0] <= this.evFloor) this.seen.delete(key); }
    while (buf.length > 2 && buf[1].k < renderK - 30) buf.shift();
    return out;
  }
}

// ---------------------------------------------------------------- the own-pan predictor
/** Cosmetic events the predictor shows at once; the stream's copies of these are dropped while it runs. */
export const PREDICTED_EVENTS = new Set(['flip', 'hop', 'hit', 'land']);
const AN_CAP = 30;              // SizzleCube.AnCap
const HISTORY = 240;            // ticks of sent input kept (4 s: more than any round trip worth predicting over)
const BLEND_TAU_MS = 55;        // visual error decays as exp(-t / tau): ~90 % gone after 130 ms
// Corrections blend (a cube the server tossed later, or landed on another face, rolls there in ~150 ms); only a miss beyond any toss
// (a reload, a long pause: 30 cm) snaps, besides the discrete events (lost, a new cube, all done)
const SNAP_POS = 1.0, SNAP_ROT = Infinity, SNAP_PAN = 0.6;

/**
 * The player's own pan, run on the phone. Feed it the packets the phone sends (`sent({seq, tx, ty, f}, nowMs)`), let it run up to now
 * (`advance(nowMs)`), give it every server sample (`onServer(sz, nowMs)`), and draw `display(nowMs)`.
 */
export class SizzlePredictor {
  constructor() {
    this.sim = new PanSim(); this.scratch = new PanSim();
    this.hist = [];                  // per local tick: {seq, tx, ty, f}
    this.pending = [];               // packets sent, not yet consumed by a tick: {at, seq, tx, ty, f}
    this.cur = { seq: -1, tx: 0, ty: 0, f: 0 };
    this.prevSeq = -1;
    this.have = false; this.frozen = false; this.lastNow = 0; this.acc = 0;
    this.events = [];                // predicted cosmetic events since the last takeEvents()
    this.off = { p: [0, 0, 0], q: [0, 0, 0, 1], pa: [0, 0, 0, 0, 0] };   // visual error being blended out
    this.offAt = 0;
    this.stats = { n: 0, sum: 0, max: 0, snaps: 0, unaligned: 0, errs: [], replay: 0 };
    this.serverS = 0;
  }
  reset() { this.lastK = null; this.have = false; this.hist.length = 0; this.pending.length = 0; this.acc = 0; this.off = { p: [0, 0, 0], q: [0, 0, 0, 1], pa: [0, 0, 0, 0, 0] }; this.events.length = 0; }
  /** A packet the phone sent (PROTOCOL `in`): ticks from now on run on it, as the server's ticks will once it arrives. */
  sent(pkt, nowMs) { this.pending.push({ at: nowMs, seq: pkt.seq, tx: +pkt.tx || 0, ty: +pkt.ty || 0, f: +pkt.f || 0, b: pkt.b | 0 }); if (this.pending.length > 64) this.pending.shift(); }
  /** Paused (the server does not tick): no ticks run; on resume the next sample re-aligns. */
  setFrozen(f, nowMs = 0) { f = !!f; if (f === this.frozen) return; this.frozen = f; this.lastNow = nowMs; this.acc = 0; }

  /** Runs the 60 Hz ticks due at nowMs (each on the newest packet sent by then). Returns how many ran. */
  advance(nowMs) {
    if (this.frozen) { this.lastNow = nowMs; this.acc = 0; while (this.pending.length && this.pending[0].at <= nowMs) this.cur = this.pending.shift(); return 0; }
    let dt = nowMs - this.lastNow;
    this.lastNow = nowMs;
    if (dt > 250) dt = 250; if (dt < 0) dt = 0;
    this.acc += dt;
    const step = 1000 / HZ;
    let n = 0;
    while (this.acc >= step - 1e-6 && n < 16) {
      this.acc -= step; n++;
      const tickAt = nowMs - this.acc;
      while (this.pending.length && this.pending[0].at <= tickAt) this.cur = this.pending.shift();
      const inp = this.cur;
      this.hist.push({ seq: inp.seq, tx: inp.tx, ty: inp.ty, f: inp.f, b: inp.b | 0 });
      if (this.hist.length > HISTORY) this.hist.shift();
      if (!this.have) continue;                 // remembered before the first sample too: its `ak` is a packet sent a round trip ago
      const ev = [];
      this.sim.step(inp, this.prevSeq, ev);
      this.prevSeq = inp.seq;
      if (ev.some((e) => e.k === 'flip' || e.k === 'hop')) this.hist[this.hist.length - 1].toss = this.sim.flickSerial || -1;   // our toss began on this tick
      for (const e of ev) this.events.push(e);
    }
    return n;
  }
  takeEvents() { const e = this.events.slice(); this.events.length = 0; return e; }

  /** A server sample `sz` (with ph / ak / an) arrived at nowMs. Returns {err, snap} or null when it carried no prediction data. */
  onServer(m, nowMs = 0) {
    if (!m || !Array.isArray(m.ph) || m.ph.length < STATE_HEAD || typeof m.ak !== 'number') { this.serverS = m && typeof m.s === 'number' ? m.s : this.serverS; return null; }
    // a sample older than one already used (a late packet of a burst) never overrides the prediction; a big step back is a new game
    if (typeof m.k === 'number') {
      if (this.lastK != null && m.k <= this.lastK && m.k > this.lastK - 30) { this.stats.stale = (this.stats.stale || 0) + 1; return null; }
      this.lastK = m.k;
    }
    const prevS = this.serverS;
    this.serverS = m.s | 0;
    const s = this.scratch;
    s.load(m.ph, m.s | 0, m.hf);
    s.tick = this.sim.tick;
    // the ticks the phone ran after the server's state: the first local tick on packet `ak`, plus the ticks the server already ran it for
    const ranFor = Math.max(1, m.an | 0);
    const saturated = ranFor >= AN_CAP;          // the server stopped counting: replay only what is newer than packet `ak`
    let first = -1;
    for (let i = 0; i < this.hist.length; i++) if (this.hist[i].seq === m.ak) { first = i; break; }
    let start;
    if (first < 0 || saturated) {
      // not in the history (the first sample, a reload, a long pause): the newer packets are what we have after `ak`
      start = this.hist.findIndex((h) => h.seq > m.ak);
      if (start < 0) start = this.hist.length;
      if (first < 0) this.stats.unaligned++;
    } else start = Math.min(this.hist.length, first + ranFor);
    // A toss the server runs for a numbered flick we tossed too: anchor on the toss instead. After a server stall the burst of packets
    // runs on the catch-up ticks with the newest one, so by `ak` / `an` the server's toss would look as if it had begun up to a stall
    // later than ours, and the replay would pull the cube back down its arc (or back onto the pan it had already landed in).
    if (s.ph.tossing && s.flickSerial) {
      const ti = this.hist.findIndex((h) => h.toss === s.flickSerial);
      if (ti >= 0) { start = Math.min(this.hist.length, ti + Math.round(s.ph.TossT * HZ)); this.stats.anchored = (this.stats.anchored || 0) + 1; }
    }
    let prev = m.ak;
    for (let i = start; i < this.hist.length; i++) { const h = this.hist[i]; s.step(h, prev, null); prev = h.seq; }
    this.stats.replay = this.hist.length - start;
    if (!this.have) {
      this.sim.copyFrom(s); this.have = true; this.prevSeq = prev; this.lastNow = nowMs; this.acc = 0;
      return { err: 0, snap: true };
    }
    // compare with what we showed, decide blend or snap
    const a = this.sim.ph, b = s.ph;
    const dp = sub(a.X, b.X), err = len(dp), rerr = qangle(a.Q, b.Q);
    const pa0 = a.pa(), pa1 = b.pa();
    const perr = Math.max(...pa0.map((v, i) => Math.abs(v - pa1[i])));
    const st = this.stats;
    st.n++; st.sum += err; if (err > st.max) st.max = err; st.errs.push(err); if (st.errs.length > 600) st.errs.shift();
    const discrete = a.Lost !== b.Lost || this.sim.st !== s.st || (prevS === 3) !== (this.serverS === 3);
    const snap = discrete || err > SNAP_POS || rerr > SNAP_ROT || perr > SNAP_PAN;
    if (snap) { this.off = { p: [0, 0, 0], q: [0, 0, 0, 1], pa: [0, 0, 0, 0, 0] }; st.snaps++; const why = discrete ? (a.Lost !== b.Lost ? 'lost' : this.sim.st !== s.st ? 'state' : (prevS === 3) !== (this.serverS === 3) ? 'newcube' : 'face') : err > SNAP_POS ? 'pos' : rerr > SNAP_ROT ? 'rot' : 'pan'; st.why = st.why || {}; st.why[why] = (st.why[why] || 0) + 1; }
    else {
      // what was on screen stays on screen: the difference becomes a visual offset that fades
      const o = this._offNow(nowMs);
      this.off = { p: add(o.p, dp), q: qnorm(qmul(qmul(o.q, a.Q), qconj(b.Q))), pa: o.pa.map((v, i) => v + pa0[i] - pa1[i]) };
    }
    this.offAt = nowMs;
    // keep the bookkeeping of our own timeline (the hit cool-down, the tick counter) but take the server's physics and state
    const tick = this.sim.tick, hitTick = this.sim.hitTick;
    this.sim.copyFrom(s); this.sim.tick = tick; this.sim.hitTick = hitTick;
    this.prevSeq = prev;
    return { err, rerr, snap };
  }
  _offNow(nowMs) {
    const k = Math.exp(-Math.max(0, nowMs - this.offAt) / BLEND_TAU_MS);
    const o = this.off;
    return { p: scale(o.p, k), q: qslerp([0, 0, 0, 1], o.q, k), pa: o.pa.map((v) => v * k) };
  }
  /** The pose to draw now: {q, p, pa, moving} (units; pa = [ax, az, x, y, z]); null before the first sample. */
  display(nowMs) {
    if (!this.have) return null;
    const ph = this.sim.ph, o = this._offNow(nowMs);
    const pa = ph.pa().map((v, i) => v + o.pa[i]);
    return { q: qnorm(qmul(o.q, ph.Q)), p: add(ph.X, o.p), pa, moving: !this.sim.resting || ph.tossing, lost: ph.Lost, down: this.sim.down };
  }
  /** Mean / 95th percentile / max miss (units) of the cube between the shown pan and the server's replayed sample, and the snaps. */
  errorStats() {
    const e = this.stats.errs.slice().sort((x, y) => x - y);
    return { n: this.stats.n, mean: this.stats.n ? this.stats.sum / this.stats.n : 0, p95: e.length ? e[Math.floor(e.length * 0.95)] : 0, max: this.stats.max, snaps: this.stats.snaps };
  }
}

// ---------------------------------------------------------------- the split-screen watch view (sizzlewatch.js): no DOM parts
/** One entry of `sz.w` → a `sz`-shaped sample for that pan: [id, s, f, nd, oi, leader, q×4, p×3, pa×5, c×6]. */
export function parseWatchEntry(e, k) {
  if (!Array.isArray(e) || e.length < 24) return null;
  return { id: e[0], leader: !!e[5], msg: { k, s: e[1], f: e[2], nd: e[3], oi: e[4], q: e.slice(6, 10), p: e.slice(10, 13), pa: e.slice(13, 18), c: e.slice(18, 24) } };
}

/**
 * Which players get a cell: the current cells stay while their player is still in `list` (an entry {id, leader}); a gone one frees its
 * cell; with too many cells the non-leaders go first; free cells go to the leaders first, then in list order. Returns the ids in cell order
 * (a kept cell keeps its place; a new one takes the first free place).
 */
export function pickCells(prev, list, n) {
  const ids = new Set(list.map((e) => e.id));
  const lead = new Set(list.filter((e) => e.leader).map((e) => e.id));
  const cells = prev.map((id) => (id != null && ids.has(id) ? id : null));
  // too many: free non-leaders from the end, then anyone from the end
  let used = cells.filter((x) => x != null).length;
  for (const pass of [0, 1]) for (let i = cells.length - 1; i >= 0 && used > n; i--) if (cells[i] != null && (pass === 1 || !lead.has(cells[i]))) { cells[i] = null; used--; }
  while (cells.length > n) { const i = cells.lastIndexOf(null); if (i < 0) break; cells.splice(i, 1); }
  const shown = new Set(cells.filter((x) => x != null));
  const want = [...list.filter((e) => e.leader), ...list.filter((e) => !e.leader)].map((e) => e.id).filter((id) => !shown.has(id));
  for (const id of want) {
    if (shown.size >= n) break;
    const i = cells.indexOf(null);
    if (i >= 0) cells[i] = id; else cells.push(id);
    shown.add(id);
  }
  return cells.filter((x) => x != null);   // a place no one fills closes (the grid shrinks: fewer cooks left than cells)
}

// ---------------------------------------------------------------- which pose the own pan shows
/**
 * The pose drawn for the own pan: the predicted one, except while the cube is lost (the stream says so, or only the prediction does):
 * losing the cube is the server's call, and the lost cube and the new one belong to the stream, whose cook levels (`c`) the cube is
 * painted with. So a cube the prediction flung out but the server kept comes back the way the server has it, a new cube never shows
 * the old cube's seared faces, and the new cube appears in the same frame as its raw faces. A switch between the two sources is
 * blended (~150 ms); the switch back at a new cube (the stream goes from lost to not lost) is a cut, like the stream's own.
 *   const sel = new ShownPose(); each frame: const { q, p, pa, owner } = sel.pick(streamSample, predictedDisplay, now);
 */
export class ShownPose {
  constructor(tauMs = 55) { this.tau = tauMs; this.owner = null; this.off = null; this.at = 0; this.last = null; this.prevS = -1; }
  reset() { this.owner = null; this.off = null; this.last = null; this.prevS = -1; }
  _off(now) {
    if (!this.off) return null;
    const k = Math.exp(-Math.max(0, now - this.at) / this.tau);
    if (k < 0.01) { this.off = null; return null; }
    return { p: scale(this.off.p, k), q: qslerp([0, 0, 0, 1], this.off.q, k), pa: this.off.pa.map((v) => v * k) };
  }
  /** o: the stream's sample ({s, q, p, pa}); d: SizzlePredictor.display() or null. */
  pick(o, d, now) {
    const serverOwned = !d || o.s === 3 || o.s === 5 || d.lost;
    const owner = serverOwned ? 'server' : 'pred';
    const src = serverOwned ? o : d;
    const newCube = this.prevS === 3 && o.s !== 3;
    this.prevS = o.s;
    if (newCube) this.off = null;                                   // the new cube drops in: a cut, as the stream's
    else if (this.owner && owner !== this.owner && this.last) {     // keep what is on screen, fade the difference out
      this.off = { p: sub(this.last.p, src.p), q: qnorm(qmul(this.last.q, qconj(src.q))), pa: this.last.pa.map((v, i) => v - src.pa[i]) };
      this.at = now;
    }
    this.owner = owner;
    const f = this._off(now);
    const shown = f ? { q: qnorm(qmul(f.q, src.q)), p: add(src.p, f.p), pa: src.pa.map((v, i) => v + f.pa[i]) } : { q: src.q, p: src.p, pa: src.pa };
    this.last = shown;
    return { ...shown, owner };
  }
}
