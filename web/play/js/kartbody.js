// Party Elephant phone page: kart bodies shared by Jingle Rally and Jingle Pop, a JavaScript port of KartContact.cs (kart against kart
// and against the train: rounded boxes of the car footprints solved as rigid bodies in the ground plane) and of the pose part of
// KartBody.cs (suspension pitch and roll from the four wheels, step lips, two-wheel lift, the flying attitude, the landing check).
// A kart that rolls over (a tumble) is the server's: the port reports it ('flip') and the predictor follows the server until it is
// back on its wheels. No DOM: runs under node for the parity tests. Constants and the car table are copies of the C# ones: change both.

// ---------------------------------------------------------------- car bodies (KartShapes.Cars, order of RallyCars.All)
const shape = (hl, hw, h, cg, ht, af, ar) => ({
  hl, hw, h, cg, ht, af, ar,
  k2Yaw: ((2 * hl) ** 2 + (2 * hw) ** 2) / 12, k2Roll: ((2 * hw) ** 2 + h * h) / 12, k2Pitch: ((2 * hl) ** 2 + h * h) / 12, bound: Math.hypot(hl, hw),
});
export const SHAPES = [
  shape(1.21, 0.80, 0.80, 0.38, 0.62, 0.70, 0.76),
  shape(1.20, 0.78, 0.94, 0.40, 0.63, 0.68, 0.73),
  shape(1.26, 0.86, 1.10, 0.48, 0.64, 0.55, 0.79),
  shape(1.25, 0.77, 1.05, 0.42, 0.62, 0.72, 0.73),
  shape(1.20, 0.78, 1.05, 0.44, 0.62, 0.72, 0.73),
  shape(1.23, 0.78, 1.10, 0.46, 0.62, 0.72, 0.73),
];
export const shapeFor = (car) => SHAPES[Math.min(SHAPES.length - 1, Math.max(0, car | 0))];

// ---------------------------------------------------------------- contact (KartContact)
export const KC = { cornerRadius: 0.3, restitution: 0.38, restitutionThreshold: 1, friction: 0.45, spinMinClosing: 2.5, velocityIterations: 6, positionIterations: 8, slop: 0.002, positionTarget: 0.004, broadCell: 3.1 };

/** A kart body: heading psi, yaw rate w (d psi / dt). */
export function bodyKart(s, mass, x, z, psi, vx, vz, w) {
  const R = KC.cornerRadius;
  return { x, z, vx, vz, w, fx: Math.sin(psi), fz: -Math.cos(psi), invM: 1 / mass, invI: 1 / (mass * s.k2Yaw), il: s.hl - R, iw: s.hw - R, r: R, bound: s.bound, jx: 0, jz: 0 };
}
/** A body on its own path that is not pushed (a train car). */
export function bodyKinematic(hl, hw, x, z, psi, vx, vz, w) {
  const R = KC.cornerRadius;
  return { x, z, vx, vz, w, fx: Math.sin(psi), fz: -Math.cos(psi), invM: 0, invI: 0, il: Math.max(0, hl - R), iw: Math.max(0, hw - R), r: R, bound: Math.hypot(hl, hw), jx: 0, jz: 0 };
}
/** A capsule on its own path that is not pushed (an arm, JinglePop.ArmCapsules): inner segment of half length hl along psi, radius r. */
export function bodyCapsule(hl, r, x, z, psi, vx, vz, w) {
  return { x, z, vx, vz, w, fx: Math.sin(psi), fz: -Math.cos(psi), invM: 0, invI: 0, il: hl, iw: 0, r, bound: hl + r, jx: 0, jz: 0 };
}
/** A small round body (a gremlin). */
export function bodyCircle(r, mass, x, z, vx, vz) { return { x, z, vx, vz, w: 0, fx: 0, fz: -1, invM: 1 / mass, invI: 0, il: 0, iw: 0, r, bound: r, jx: 0, jz: 0 }; }
/** PopScenery.Body: a scenery item (popmodel.js scenery) at a pose: static, or turning about the arena centre at `spin` (a spinning solid). */
export function bodyStatic(it, x, z, psi, spin) {
  const vx = -spin * z, vz = spin * x;
  if (it.hl === 0 && it.hw === 0) return { x, z, vx, vz, w: spin, fx: 0, fz: -1, invM: 0, invI: 0, il: 0, iw: 0, r: it.r, bound: it.r, jx: 0, jz: 0 };
  const r = Math.min(KC.cornerRadius, Math.min(it.hl, it.hw));
  return { x, z, vx, vz, w: spin, fx: Math.sin(psi), fz: -Math.cos(psi), invM: 0, invI: 0, il: it.hl - r, iw: it.hw - r, r, bound: it.bound, jx: 0, jz: 0 };
}

function closestOnBox(q, x, z) {
  const rx = -q.fz, rz = q.fx, ex = x - q.x, ez = z - q.z;
  const u = Math.min(q.il, Math.max(-q.il, ex * q.fx + ez * q.fz)), v = Math.min(q.iw, Math.max(-q.iw, ex * rx + ez * rz));
  return [q.x + q.fx * u + rx * v, q.z + q.fz * u + rz * v];
}

function patchMid(a, b, nx, nz) {
  const tx = -nz, tz = nx, arx = -a.fz, arz = a.fx, brx = -b.fz, brz = b.fx;
  const raT = a.il * Math.abs(a.fx * tx + a.fz * tz) + a.iw * Math.abs(arx * tx + arz * tz);
  const rbT = b.il * Math.abs(b.fx * tx + b.fz * tz) + b.iw * Math.abs(brx * tx + brz * tz);
  const raN = a.il * Math.abs(a.fx * nx + a.fz * nz) + a.iw * Math.abs(arx * nx + arz * nz);
  const rbN = b.il * Math.abs(b.fx * nx + b.fz * nz) + b.iw * Math.abs(brx * nx + brz * nz);
  const caT = a.x * tx + a.z * tz, cbT = b.x * tx + b.z * tz;
  const mt = (Math.max(caT - raT, cbT - rbT) + Math.min(caT + raT, cbT + rbT)) * 0.5;
  const mn = (a.x * nx + a.z * nz - raN - a.r + b.x * nx + b.z * nz + rbN + b.r) * 0.5;
  return [tx * mt + nx * mn, tz * mt + nz * mn];
}

/** Overlap of two rounded boxes: null, or {nx, nz (from b to a), depth, px, pz}. */
export function manifold(a, b) {
  const dx = a.x - b.x, dz = a.z - b.z, br = a.bound + b.bound;
  if (dx * dx + dz * dz >= br * br) return null;
  const rsum = a.r + b.r, arx = -a.fz, arz = a.fx, brx = -b.fz, brz = b.fx;
  let minOv = Infinity, mAx = 1, mAz = 0, mDist = 0, separated = false;
  for (let ax = 0; ax < 4; ax++) {
    const ux = ax === 0 ? a.fx : ax === 1 ? arx : ax === 2 ? b.fx : brx, uz = ax === 0 ? a.fz : ax === 1 ? arz : ax === 2 ? b.fz : brz;
    const ra = a.il * Math.abs(a.fx * ux + a.fz * uz) + a.iw * Math.abs(arx * ux + arz * uz);
    const rb = b.il * Math.abs(b.fx * ux + b.fz * uz) + b.iw * Math.abs(brx * ux + brz * uz);
    const dist = dx * ux + dz * uz, ov = ra + rb - Math.abs(dist);
    if (ov <= 0) { separated = true; break; }
    if (ov < minOv) { minOv = ov; mAx = ux; mAz = uz; mDist = dist; }
  }
  if (!separated) {
    const s = mDist >= 0 ? 1 : -1, nx = mAx * s, nz = mAz * s;
    const [px, pz] = patchMid(a, b, nx, nz);
    return { nx, nz, depth: minOv + rsum, px, pz };
  }
  let best = Infinity, bp = null;
  const cand = [];
  for (let side = 0; side < 2; side++) {
    const p = side === 0 ? a : b, q = side === 0 ? b : a, prx = -p.fz, prz = p.fx;
    for (let v = 0; v < 4; v++) {
      const sl = (v & 1) === 0 ? p.il : -p.il, sw = (v & 2) === 0 ? p.iw : -p.iw;
      const vx = p.x + p.fx * sl + prx * sw, vz = p.z + p.fz * sl + prz * sw;
      const [cx, cz] = closestOnBox(q, vx, vz);
      const d = Math.hypot(vx - cx, vz - cz);
      const c = side === 0 ? [d, vx, vz, cx, cz] : [d, cx, cz, vx, vz];
      cand.push(c);
      if (d < best) { best = d; bp = c; }
    }
  }
  if (best >= rsum) return null;
  let nx = 1, nz = 0;
  const lx = bp[1] - bp[3], lz = bp[2] - bp[4], ll = Math.hypot(lx, lz);
  if (ll > 1e-6) { nx = lx / ll; nz = lz / ll; } else { const dd = Math.hypot(dx, dz); if (dd > 1e-6) { nx = dx / dd; nz = dz / dd; } }
  let sw0 = 0, sx = 0, sz = 0;
  for (const c of cand) {
    const w = 1 - (c[0] - best) / 0.03;
    if (w <= 0) continue;
    sw0 += w; sx += w * (c[1] + c[3]) * 0.5; sz += w * (c[2] + c[4]) * 0.5;
  }
  return { nx, nz, depth: rsum - best, px: sx / sw0 + nx * (b.r - a.r) * 0.5, pz: sz / sw0 + nz * (b.r - a.r) * 0.5 };
}

function relVel(a, b, c) {
  return [(a.vx - c.spin * a.w * c.raz) - (b.vx - c.spin * b.w * c.rbz), (a.vz + c.spin * a.w * c.rax) - (b.vz + c.spin * b.w * c.rbx)];
}
function applyJ(a, b, c, jx, jz) {
  a.vx += jx * a.invM; a.vz += jz * a.invM; a.w += c.spin * (-c.raz * jx + c.rax * jz) * a.invI;
  b.vx -= jx * b.invM; b.vz -= jz * b.invM; b.w -= c.spin * (-c.rbz * jx + c.rbx * jz) * b.invI;
}

/** KartContact.Solve: bodies (changed in place), pairs [[ia, ib]]; returns the contacts (closing speed, each body's speed into the other). */
export function solve(bodies, pairs) {
  const cs = [];
  for (const [ia, ib] of pairs) {
    const a = bodies[ia], b = bodies[ib];
    if (a.invM + b.invM <= 0) continue;
    const m = manifold(a, b); if (!m) continue;
    const { nx, nz } = m;
    const c = { a: ia, b: ib, nx, nz, depth: m.depth, rax: m.px - a.x, raz: m.pz - a.z, rbx: m.px - b.x, rbz: m.pz - b.z, spin: 1, jn: 0, jt: 0 };
    let [rvx, rvz] = relVel(a, b, c), vn = rvx * nx + rvz * nz;
    if (-vn < KC.spinMinClosing) { c.spin = 0; rvx = a.vx - b.vx; rvz = a.vz - b.vz; vn = rvx * nx + rvz * nz; }
    const raN = -c.raz * nx + c.rax * nz, rbN = -c.rbz * nx + c.rbx * nz;
    c.kn = a.invM + b.invM + c.spin * (raN * raN * a.invI + rbN * rbN * b.invI);
    const tx = -nz, tz = nx, raT = -c.raz * tx + c.rax * tz, rbT = -c.rbz * tx + c.rbx * tz;
    c.kt = a.invM + b.invM + c.spin * (raT * raT * a.invI + rbT * rbT * b.invI);
    c.closing = -vn; c.aInto = -(a.vx * nx + a.vz * nz); c.bInto = b.vx * nx + b.vz * nz;
    c.bias = vn < -KC.restitutionThreshold ? -KC.restitution * vn : 0;
    cs.push(c);
  }
  for (let it = 0; it < KC.velocityIterations && cs.length; it++) {
    for (const c of cs) {
      const a = bodies[c.a], b = bodies[c.b];
      let [rvx, rvz] = relVel(a, b, c);
      const vn = rvx * c.nx + rvz * c.nz;
      let dj = (c.bias - vn) / c.kn;
      const jn = Math.max(0, c.jn + dj); dj = jn - c.jn; c.jn = jn;
      applyJ(a, b, c, c.nx * dj, c.nz * dj);
      const tx = -c.nz, tz = c.nx;
      [rvx, rvz] = relVel(a, b, c);
      const vt = rvx * tx + rvz * tz, lim = KC.friction * c.jn;
      const jt = Math.min(lim, Math.max(-lim, c.jt - vt / c.kt)), dt = jt - c.jt; c.jt = jt;
      applyJ(a, b, c, tx * dt, tz * dt);
    }
  }
  for (const c of cs) {
    const jx = c.nx * c.jn - c.nz * c.jt, jz = c.nz * c.jn + c.nx * c.jt;
    bodies[c.a].jx += jx; bodies[c.a].jz += jz; bodies[c.b].jx -= jx; bodies[c.b].jz -= jz;
  }
  return cs;
}

/** One positional projection pass (translation, split by inverse mass); returns the largest overlap found. */
export function project(bodies, pairs) {
  let worst = 0;
  for (const [ia, ib] of pairs) {
    const a = bodies[ia], b = bodies[ib];
    if (a.invM + b.invM <= 0) continue;
    const m = manifold(a, b); if (!m) continue;
    if (m.depth > worst) worst = m.depth;
    if (m.depth <= KC.slop) continue;
    const corr = m.depth - KC.slop * 0.5, w = a.invM + b.invM, fa = a.invM / w, fb = b.invM / w;
    a.x += m.nx * corr * fa; a.z += m.nz * corr * fa; b.x -= m.nx * corr * fb; b.z -= m.nz * corr * fb;
  }
  return worst;
}

/** Solve, then project up to the pass limit: the whole KartContact step. Returns the contacts. */
export function solveAll(bodies, pairs) {
  const cs = solve(bodies, pairs);
  for (let it = 0; it < KC.positionIterations; it++) if (project(bodies, pairs) < KC.positionTarget) break;
  return cs;
}

// ---------------------------------------------------------------- pose (KartBody without the tumble)
export const KB = {
  gravity: 22, suspensionHz: 2.2, suspensionDamping: 0.7, leanLateral: 0.0035, leanLongitudinal: 0.003,
  tripLateral: 0.5, tripLongitudinal: 0.2, tripAir: 0.25, liftBounce: 0.3, yawGrip: 2,
  wheelRadius: 0.25, lipTravel: 0.08, lipSteep: 1, lipGain: 0.45, lipMax: 16, hopMin: 2, wheelDroop: 0.3, wheelTouch: 0.12,
  airControl: 9, airLevelHz: 1, airPitchMax: 0.5, landTumble: 0.9, landAngle: 0.03, rideUpSpeed: 18, rideUpGain: 0.3, rideUpMax: 4,
};

/** Pose of one kart. ground(x, z, yRef) -> height or null (no ground). */
export class KartBody {
  constructor(s = SHAPES[0]) { this.shape = s; this.reset(); }
  /** KartBody.GroundChanged: the wheels read another ground (another road piece), so the next ground step is not a lip. */
  groundChanged() { this.gValid = false; }
  reset() { this.yk = 0; this.sp = this.spv = this.sr = this.srv = this.lp = this.lpv = this.lr = this.lrv = 0; this.gValid = false; this.g = [0, 0, 0, 0]; this.w = [0, 0, 0, 0]; this.has = [false, false, false, false]; this.raw = [0, 0, 0, 0]; this.rest = 0; this.gRest = 0; }
  get pitch() { return this.sp + this.lp; }
  get roll() { return this.sr + this.lr; }
  copyFrom(o) { this.shape = o.shape; this.yk = o.yk; this.sp = o.sp; this.spv = o.spv; this.sr = o.sr; this.srv = o.srv; this.lp = o.lp; this.lpv = o.lpv; this.lr = o.lr; this.lrv = o.lrv; this.gValid = o.gValid; this.g = o.g.slice(); this.w = o.w.slice(); this.has = o.has.slice(); this.raw = o.raw.slice(); this.rest = o.rest; this.gRest = o.gRest; }
  /** The server's pose (view pt, rl, pv, rv, yk): the suspension takes it, the lift starts over. */
  load(pt, rl, pv, rv, yk) { this.sp = pt; this.sr = rl; this.spv = pv; this.srv = rv; this.lp = this.lpv = this.lr = this.lrv = 0; this.yk = yk; this.gValid = false; }

  get _k2RollPivot() { const s = this.shape; return s.k2Roll + s.ht * s.ht + s.cg * s.cg; }
  get _k2PitchRear() { const s = this.shape; return s.k2Pitch + s.ar * s.ar + s.cg * s.cg; }
  get _k2PitchFront() { const s = this.shape; return s.k2Pitch + s.af * s.af + s.cg * s.cg; }

  yawStep(dt, grip, grounded) {
    const d = this.yk * dt;
    if (grounded && this.yk !== 0) {
      const s = this.shape, dec = KB.yawGrip * grip * 0.5 * (s.af + s.ar) / s.k2Yaw * dt;
      this.yk = Math.abs(this.yk) <= dec ? 0 : this.yk - Math.sign(this.yk) * dec;
    }
    return d;
  }
  addContactYaw(om, dw) {
    if (om > 0 && dw < 0) { const d = Math.max(dw, -om); om += d; dw -= d; } else if (om < 0 && dw > 0) { const d = Math.min(dw, -om); om += d; dw -= d; }
    this.yk += dw;
    return om;
  }

  _wheels(ground, x, y, z, psi) {
    const s = this.shape, fx = Math.sin(psi), fz = -Math.cos(psi), rx = -fz, rz = fx, t = s.ht, lf = s.af, lr = s.ar;
    const pts = [[x + fx * lf - rx * t, z + fz * lf - rz * t], [x + fx * lf + rx * t, z + fz * lf + rz * t], [x - fx * lr - rx * t, z - fz * lr - rz * t], [x - fx * lr + rx * t, z - fz * lr + rz * t]];
    // a wheel over a drop or a gap hangs at most wheelDroop below the ground under the middle (the chassis rests on the edge)
    const low = y - KB.wheelDroop;
    this.rest = 0;
    for (let i = 0; i < 4; i++) {
      const g = ground(pts[i][0], pts[i][1], y); this.has[i] = g != null; this.raw[i] = g != null ? g : 0;
      if (g != null && g >= low) this.rest |= 1 << i;
      this.w[i] = g != null ? Math.max(g, low) : low;
    }
  }
  _plane() {
    const s = this.shape, w = this.w;
    return [Math.atan2((w[0] + w[1]) * 0.5 - (w[2] + w[3]) * 0.5, s.af + s.ar), Math.atan2((w[0] + w[2]) * 0.5 - (w[1] + w[3]) * 0.5, 2 * s.ht)];
  }

  /** One ground substep: 0, 1 a lip threw it up (this.hopVy), 2 it tipped over (a tumble: the server's). */
  groundStep(ground, x, y, z, psi, speed, aLat, aLong, dt) {
    this.hopVy = 0;
    this._wheels(ground, x, y, z, psi);
    let [tp, tr] = this._plane();
    tp += Math.min(0.05, Math.max(-0.07, aLong * KB.leanLongitudinal));
    tr += Math.min(0.08, Math.max(-0.08, -aLat * KB.leanLateral));
    tp = Math.min(0.7, Math.max(-0.7, tp)); tr = Math.min(0.7, Math.max(-0.7, tr));
    const w = 2 * Math.PI * KB.suspensionHz, z2 = 2 * KB.suspensionDamping * w;
    this.spv += (w * w * (tp - this.sp) - z2 * this.spv) * dt; this.sp += this.spv * dt;
    this.srv += (w * w * (tr - this.sr) - z2 * this.srv) * dt; this.sr += this.srv * dt;
    if (this.gValid) {
      const hm = Math.max(speed * dt, 1e-3);
      const on = this.rest & this.gRest;  // (a wheel that hung over a drop and comes down onto ground is not a lip)
      for (let i = 0; i < 4; i++) this._lip(i, (on & (1 << i)) !== 0 ? this.w[i] - this.g[i] : 0, hm, speed);
    }
    for (let i = 0; i < 4; i++) this.g[i] = this.w[i];
    this.gRest = this.rest; this.gValid = true;
    const s = this.shape, h = s.cg;
    let tipped = false;
    [this.lr, this.lrv, tipped] = liftAxis(this.lr, this.lrv, dt, s.ht, this._k2RollPivot, s.ht, this._k2RollPivot, h, tipped);
    [this.lp, this.lpv, tipped] = liftAxis(this.lp, this.lpv, dt, s.ar, this._k2PitchRear, s.af, this._k2PitchFront, h, tipped);
    if (tipped) return 2;
    return this.hopVy > KB.hopMin ? 1 : 0;
  }
  _lip(wheel, dy, hm, speed) {
    if (dy <= KB.lipTravel || dy <= KB.lipSteep * hm) return;
    const wUp = Math.min(KB.lipMax, KB.lipGain * speed * Math.min(1, (dy - KB.lipTravel) / KB.wheelRadius));
    if (wUp <= 0.05) return;
    const s = this.shape, sx = (wheel & 1) === 0 ? 1 : -1, sz = wheel < 2 ? 1 : -1;
    const lr = 2 * s.ht, lp = s.af + s.ar, k2r = this._k2RollPivot, k2p = sz > 0 ? this._k2PitchRear : this._k2PitchFront;
    const j = wUp / (lr * lr / k2r + lp * lp / k2p), dRoll = j * lr / k2r, dPitch = j * lp / k2p;
    this.lrv += sx * dRoll; this.lpv += sz * dPitch;
    const vy = dRoll * s.ht + dPitch * (sz > 0 ? s.ar : s.af);
    if (vy > this.hopVy) this.hopVy = vy;
  }

  kick(dvx, dvz, psi, grounded) {
    const s = this.shape, fx = Math.sin(psi), fz = -Math.cos(psi), rx = -fz, rz = fx, lat = dvx * rx + dvz * rz, lon = dvx * fx + dvz * fz, h = s.cg;
    if (grounded) { this.lrv += KB.tripLateral * lat * h / this._k2RollPivot; this.lpv -= KB.tripLongitudinal * lon * h / (lon > 0 ? this._k2PitchFront : this._k2PitchRear); }
    else { this.srv += KB.tripAir * lat * h / s.k2Roll; this.spv -= KB.tripAir * KB.tripLongitudinal * lon * h / s.k2Pitch; }
  }
  takeOff() { this.sp += this.lp; this.spv += this.lpv; this.sr += this.lr; this.srv += this.lrv; this.lp = this.lpv = this.lr = this.lrv = 0; this.gValid = false; }

  airStep(ground, x, y, z, psi, vh, vy, dt, control) {
    if (control) {
      this._wheels(ground, x, y, z, psi);
      const s = this.shape, t = s.ht, lf = s.af, lr = s.ar, sp = Math.sin(this.sp), sr = Math.sin(this.sr), w = this.raw, has = this.has;
      // (a wheel ground far above the wheel is the face of a step or a wall, not a support)
      const touch = (i, wheel) => has[i] && w[i] >= wheel - 0.02 && w[i] <= wheel + KB.wheelTouch;
      let ns = 0, sx = 0, sz = 0;
      if (touch(0, y + lf * sp + t * sr)) { ns++; sx -= t; sz += lf; }
      if (touch(1, y + lf * sp - t * sr)) { ns++; sx += t; sz += lf; }
      if (touch(2, y - lr * sp + t * sr)) { ns++; sx -= t; sz -= lr; }
      if (touch(3, y - lr * sp - t * sr)) { ns++; sx += t; sz -= lr; }
      if (ns > 0 && ns < 4) {
        sx /= ns; sz /= ns; const h = s.cg;
        this.srv += KB.gravity * -sx / (s.k2Roll + sx * sx + h * h) * dt;
        this.spv += KB.gravity * sz / (s.k2Pitch + sz * sz + h * h) * dt;
      }
      const target = Math.min(KB.airPitchMax, Math.max(-KB.airPitchMax, Math.atan2(vy, Math.max(vh, 1))));
      const wl = 2 * Math.PI * KB.airLevelHz, z2 = 2 * 0.8 * wl, ac = KB.airControl;
      this.spv += Math.min(ac, Math.max(-ac, wl * wl * (target - this.sp) - z2 * this.spv)) * dt;
      this.srv += Math.min(ac, Math.max(-ac, wl * wl * -this.sr - z2 * this.srv)) * dt;
    }
    this.sp += this.spv * dt; this.sr += this.srv * dt;
  }

  /** Touch-down: true = it lands too far off the ground plane (a tumble). */
  land(ground, x, y, z, psi, closing = 0) {
    this._wheels(ground, x, y, z, psi);
    const [tp, tr] = this._plane(), dp = this.sp - tp, dr = this.sr - tr;
    if (Math.abs(dp) > KB.landTumble || Math.abs(dr) > KB.landTumble) return true;
    this.lp = dp; this.lpv = this.spv; this.lr = dr; this.lrv = this.srv;
    if (closing > 0) {
      // the wheels that touch first stop: the fall turns into rotation about them (KartBody.Land)
      const s = this.shape, h = s.cg;
      if (Math.abs(dp) > KB.landAngle) {
        const nose = dp < 0, arm = Math.max(0, (nose ? s.af : s.ar) * Math.cos(dp) - h * Math.sin(Math.abs(dp)));
        this.lpv = (s.k2Pitch * this.spv + (nose ? 1 : -1) * arm * closing) / (nose ? this._k2PitchFront : this._k2PitchRear);
      }
      if (Math.abs(dr) > KB.landAngle) {
        const arm = Math.max(0, s.ht * Math.cos(dr) - h * Math.sin(Math.abs(dr)));
        this.lrv = (s.k2Roll * this.srv - Math.sign(dr) * arm * closing) / this._k2RollPivot;
      }
    }
    this.sp = tp; this.sr = tr; this.spv = this.srv = 0; this.gValid = false;
    return false;
  }
  settle(f) { this.sp *= 1 - f; this.sr *= 1 - f; this.spv = this.srv = 0; this.lp = this.lpv = this.lr = this.lrv = 0; this.yk = 0; this.gValid = false; }
}

function liftAxis(a, v, dt, leverPos, k2Pos, leverNeg, k2Neg, h, tipped) {
  if (a === 0 && v === 0) return [a, v, tipped];
  const s = a > 0 || (a === 0 && v > 0) ? 1 : -1, lever = s > 0 ? leverPos : leverNeg, k2 = s > 0 ? k2Pos : k2Neg, m = Math.abs(a);
  v += -s * KB.gravity * (lever * Math.cos(m) - h * Math.sin(m)) / k2 * dt;
  let na = a + v * dt;
  if (na * s <= 0) { na = 0; v = Math.abs(v) > 0.8 ? -KB.liftBounce * v : 0; }
  if (Math.abs(na) > Math.atan2(lever, h)) tipped = true;
  return [na, v, tipped];
}

/**
 * The own kart against the others (index 0 in the solve) with the rival copies of this substep: the rivals move in the solve but the
 * results for them are thrown away (the server moves them and the next sample shows it). rivals: [{x, z, h, w, vx, vz, car, mass}],
 * extra: kinematic bodies (train cars, arms tagged `arm`) and scenery (tagged `scenery`). Pairs closing slower than minClosing or overlapping less than margin are left to the server.
 * Returns the contacts of the own kart (closing speeds) and changes `self` ({x, z, vx, vz, w}).
 */
export function collideOwn(self, selfShape, selfMass, rivals, extra = [], minClosing = 0, margin = 0) {
  const bodies = [bodyKart(selfShape, selfMass, self.x, self.z, self.psi, self.vx, self.vz, self.w)], pairs = [], src = [null];
  for (const o of rivals) {
    const b = bodyKart(shapeFor(o.car), o.mass, o.x, o.z, o.h, o.vx, o.vz, o.w || 0);
    const m = manifold(bodies[0], b);
    if (!m || m.depth <= margin) continue;
    if (minClosing > 0 && -((self.vx - o.vx) * m.nx + (self.vz - o.vz) * m.nz) < minClosing) continue;
    pairs.push([0, bodies.length]); bodies.push(b); src.push(o);
  }
  for (const b of extra) { pairs.push([0, bodies.length]); bodies.push(b); src.push(b.scenery || b.arm >= 0 || b.trainLead ? b : null); }
  if (!pairs.length) return [];
  const cs = solveAll(bodies, pairs), me = bodies[0];
  self.bodies = bodies; self.pairs = pairs;
  for (const c of cs) c.o = src[c.b];
  self.x = me.x; self.z = me.z; self.vx = me.vx; self.vz = me.vz; self.w = me.w; self.jx = me.jx; self.jz = me.jz;
  return cs;
}
