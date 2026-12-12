// Party Elephant phone page: Jingle Rally kart physics, a JavaScript port of the driving model in JingleRally.cs
// (ReadInput drift decisions, StepDriving, DriftStep, WallCollide, Land) and RallyCars.cs, so the phone can run its own
// kart ahead of the 20 to 30 Hz server view (KART_BROADCAST_PLAN 1.6). No DOM: runs under node for the parity test
// (web/test/rally-test.mjs compares it with the C# sim's own-kart view, vectors from tools/rally-phone).
// Not predicted (the server decides, the phone snaps or blends to it): kart-to-kart bumps, hits, spins, falls,
// the elf's carry, items. Constants below are copies of the C# ones: change both.
import { surfaceGrip, surfaceCap, wrapAngle, SURF, VERGE } from './rallytrack.js';

export const HZ = 60;
export const DT = 1 / HZ;
export const K = {
  gravity: 22, tyreGrip: 18, kartRadius: 0.85, brakeDecel: 24, reverseAccel: 10, reverseMax: 9, yawResponse: 14,
  driftMinSpeed: 10, driftEndSpeed: 7, driftTierSeconds: [0.8, 1.6, 2.6], driftBoostSeconds: [0.55, 1.0, 1.6],
  driftBoostStrength: [0.7, 0.85, 1.0], boostTopFactor: 0.3, boostAccel: 22,
};

// RallyCar stat tables (1..5 -> physics)
const TOP = [22, 24, 26, 28, 30], ACC = [9.5, 11.5, 13.5, 16, 18.5], YAW = [1.9, 2.1, 2.3, 2.5, 2.7], GRIP = [0.84, 0.92, 1, 1.09, 1.18];
const DRIFT = [0.6, 0.8, 1, 1.4, 2.2], IGN = [0, 0.15, 0.3, 0.55, 1], MASS = [0.7, 0.85, 1, 1.25, 1.6];
export const BUMP_RESTITUTION = 0.35;
const at = (t, s) => t[Math.min(5, Math.max(1, s)) - 1];
const mk = (id, sp, ac, ha, we, dr, off, ice = 1, lift = 1) => ({
  id, top: at(TOP, sp), acc: at(ACC, ac), yaw: at(YAW, ha), grip: at(GRIP, ha), driftRate: at(DRIFT, dr), ignore: at(IGN, off), mass: at(MASS, we), iceGrip: ice, jumpLift: lift, stats: [sp, ac, ha, we, dr, off],
});
/** Index = the `car` field of the phone view. */
export const CARS = [
  mk('dasher', 3, 3, 3, 3, 3, 3), mk('gingersnap', 3, 5, 4, 1, 3, 2), mk('snowplow', 2, 2, 2, 5, 2, 5),
  mk('cometsled', 5, 2, 2, 2, 2, 1, 0.7), mk('windup', 2, 4, 5, 2, 5, 2), mk('bigstocking', 3, 3, 2, 4, 3, 4, 1, 1.15),
];

const ticksOf = (s) => Math.floor(s * HZ + 1e-6);

export class KartSim {
  constructor(model, car = 0) {
    this.m = model; this.car = CARS[car] || CARS[0]; this.carIndex = car;
    this.x = this.y = this.z = this.vx = this.vy = this.vz = this.psi = this.om = 0;
    this.seg = -1; this.tp = null; this.grounded = true; this.vyG = 0; this.airTicks = 0;
    this.state = 'racing';                     // 'racing' | 'lost' (fell: the server owns it until it is back)
    this.drifting = false; this.driftDir = 0; this.driftCharge = 0; this.driftTier = 0;
    this.boostTicks = 0; this.boostStr = 0;
    this.steer = 0; this.accel = false; this.brake = false;
    this.surface = 0; this.events = [];        // local cues: 'land','boost','fell','bump'
    this.rivals = null;                        // () => [{x,y,z,vx,vz,mass}] the other karts this substep (kart-to-kart contact); null = none
    this.contactMinClosing = 0;                // m/s: slower contacts are left to the server (estimated rivals make them noise)
    this.contactMargin = 0;                    // metres the rivals must overlap before it counts (their positions are estimates)
    this.ghost = false;                        // ghost karts (start, just respawned) pass through the others
  }

  /** Replaces the whole state with the server's own-kart view (`me`), e.g. the first sample or after a big miss. */
  load(me) {
    this.x = me.x; this.y = me.y; this.z = me.z; this.psi = me.h; this.vx = me.vx; this.vy = me.vy; this.vz = me.vz; this.om = me.om;
    this.grounded = me.gr !== 0; this.vyG = this.grounded ? 0 : this.vyG; this.surface = me.sf;
    this.carIndex = me.car; this.car = CARS[me.car] || CARS[0];
    // the view's drift tier is 0 until the first spark tier: state code 1 (drifting) says whether a drift is on
    const tier = Math.abs(me.dr || 0), isDrift = tier > 0 || me.s === 1;
    if (isDrift) {
      if (!this.drifting) { this.drifting = true; this.driftDir = me.dr > 0 ? 1 : me.dr < 0 ? -1 : (this.steer < 0 ? -1 : 1); this.driftCharge = [0, 0.8, 1.6, 2.6][tier]; this.driftTier = tier; }
      else { if (tier > this.driftTier) { this.driftTier = tier; this.driftCharge = Math.max(this.driftCharge, [0, 0.8, 1.6, 2.6][tier]); } if (me.dr) this.driftDir = me.dr > 0 ? 1 : -1; }
    } else { this.drifting = false; this.driftCharge = 0; this.driftTier = 0; }
    this.boostTicks = ticksOf(me.bo || 0); if (this.boostTicks > 0 && this.boostStr === 0) this.boostStr = 0.85; if (this.boostTicks === 0) this.boostStr = 0;
    this.state = me.s >= 3 && me.s <= 6 ? 'lost' : 'racing';
    this.seg = -1; this.tp = this.m.project(this.x, this.z, this.seg); this.seg = this.tp.seg;
  }

  /** Copies the whole state of another kart (same track model). */
  copyFrom(o) { const ev = this.events; Object.assign(this, o); this.events = ev; ev.length = 0; }

  /** One 60 Hz tick (two 1/120 s substeps) with the pad: steer -1..1, accel, brake. */
  tick(steer, accel, brake) {
    let s = Number.isFinite(steer) ? Math.min(1, Math.max(-1, steer)) : 0;
    if (Math.abs(s) < 0.02) s = 0;
    this.steer = s; this.accel = !!accel; this.brake = !!brake;
    if (this.state !== 'racing') return;
    if (this.boostTicks > 0) { this.boostTicks--; if (this.boostTicks === 0) this.boostStr = 0; }
    const speed = Math.hypot(this.vx, this.vz);
    if (!this.drifting) {
      if (this.accel && this.brake && Math.abs(this.steer) > 0.25 && this.grounded && speed >= K.driftMinSpeed) {
        this.drifting = true; this.driftDir = this.steer > 0 ? 1 : -1; this.driftCharge = 0; this.driftTier = 0;
      }
    } else if (!this.accel || !this.brake) this._endDrift(true);
    else if (speed < K.driftEndSpeed || !this.grounded) this._endDrift(false);
    else {
      const sIn = this.steer * this.driftDir;
      this.driftCharge += DT * this.car.driftRate * (0.6 + 0.4 * (0.5 + 0.5 * sIn));
      const c = this.driftCharge, T = K.driftTierSeconds;
      const tier = c >= T[2] ? 3 : c >= T[1] ? 2 : c >= T[0] ? 1 : 0;
      if (tier > this.driftTier) this.driftTier = tier;
    }
    const dt = DT / 2;
    for (let i = 0; i < 2 && this.state === 'racing'; i++) { this._step(dt); if (this.rivals && !this.ghost && this.state === 'racing') this._collide(this.rivals(i)); }
  }

  /** CollideKarts of JingleRally.cs for this kart against the others (a rival is not changed here: the server moves it and
   *  the next sample shows it). Rivals: {x,y,z,vx,vz,mass}. */
  _collide(list) {
    const rr = 2 * K.kartRadius - this.contactMargin, ma = this.car.mass;
    for (const o of list) {
      if (Math.abs(this.y - o.y) > 1.5) continue;
      const dx = this.x - o.x, dz = this.z - o.z, d2 = dx * dx + dz * dz;
      if (d2 >= rr * rr) continue;
      let d = Math.sqrt(d2), nx, nz;
      if (d < 1e-4) { nx = 1; nz = 0; d = 0; } else { nx = dx / d; nz = dz / d; }
      if (this.contactMinClosing > 0 && -((this.vx - o.vx) * nx + (this.vz - o.vz) * nz) < this.contactMinClosing) continue;   // resting contact: the server's samples handle it
      const mb = o.mass, inv = 1 / (ma + mb), pen = rr - d;
      this.x += nx * pen * (mb * inv); this.z += nz * pen * (mb * inv);
      const vn = (this.vx - o.vx) * nx + (this.vz - o.vz) * nz;
      if (vn >= 0) continue;
      const j = -(1 + BUMP_RESTITUTION) * vn / (1 / ma + 1 / mb);
      this.vx += nx * j / ma; this.vz += nz * j / ma;
      const closing = -vn;
      if (closing > 3.5) { this.events.push('bump'); if (this.drifting && closing > 8) this._endDrift(false); }
    }
  }

  _boost(seconds, strength) {
    const t = ticksOf(seconds);
    if (t >= this.boostTicks) { this.boostTicks = t; this.boostStr = strength; } else if (strength > this.boostStr) this.boostStr = strength;
  }

  _endDrift(boost) {
    if (!this.drifting) return;
    const tier = this.driftTier;
    this.drifting = false; this.driftCharge = 0; this.driftTier = 0;
    const sp = Math.hypot(this.vx, this.vz);
    if (this.grounded) { this.vx = Math.sin(this.psi) * sp * 0.985; this.vz = -Math.cos(this.psi) * sp * 0.985; }
    if (boost && tier > 0) { this._boost(K.driftBoostSeconds[tier - 1], K.driftBoostStrength[tier - 1]); this.events.push('boost'); }
  }

  _step(dt) {
    const m = this.m, car = this.car;
    let tp = m.project(this.x, this.z, this.seg);
    this.seg = tp.seg; this.tp = tp;
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi), rx = -fz, rz = fx;
    let vf = this.vx * fx + this.vz * fz;
    const vl = this.vx * rx + this.vz * rz;

    const surf = this.grounded ? m.surfaceAt(tp) : this.surface;
    this.surface = surf;
    let capMul = surfaceCap(surf), gripS = surfaceGrip(surf);
    if (surf === SURF.snow || surf === SURF.deepSnow) { capMul = 1 - (1 - capMul) * (1 - car.ignore); gripS = 1 - (1 - gripS) * (1 - 0.5 * car.ignore); }
    if (surf === SURF.verge) { capMul = 1 - (1 - capMul) * (1 - 0.5 * car.ignore); gripS = 1 - (1 - gripS) * (1 - 0.25 * car.ignore); }
    if (surf === SURF.ice || surf === SURF.icing) gripS *= car.iceGrip;
    if (surf === SURF.boost && this.grounded && this.boostTicks < 20) {
      if (this.boostTicks === 0) this.events.push('boost');
      this._boost(0.9, 0.8);
    }
    const boosting = this.boostTicks > 0;
    const topNow = car.top * capMul * (boosting ? 1 + K.boostTopFactor * this.boostStr : 1);
    const acc = this.accel, br = this.brake;

    if (this.grounded) {
      if (this.drifting) this._driftStep(car, dt, gripS, topNow, acc, boosting);
      else {
        if (acc || boosting) {
          const r = Math.min(1, Math.max(0, vf / topNow));
          const a = vf < 0 ? car.acc * 1.2 : (car.acc + (boosting ? K.boostAccel * this.boostStr : 0)) * (1 - r * r);
          vf += Math.max(0, a) * dt;
        } else if (br) {
          if (vf > 0.5) vf = Math.max(0, vf - K.brakeDecel * dt);
          else vf = Math.max(vf - K.reverseAccel * dt, -K.reverseMax);
        } else if (vf !== 0) {
          const c = (1.8 + 0.0025 * vf * vf) * dt;
          vf = Math.abs(vf) <= c ? 0 : vf - Math.sign(vf) * c;
        }
        if (vf > topNow) vf -= (vf - topNow) * Math.min(1, 2.4 * dt);

        const ramp = Math.min(1, Math.max(0, Math.abs(vf) / 5));
        const aGrip = gripS * K.tyreGrip * car.grip;
        let yawMax = Math.min(car.yaw * ramp, 1.3 * aGrip / Math.max(Math.abs(vf), 5));
        yawMax = Math.max(yawMax, 0.3 * car.yaw * ramp);
        const target = this.steer * yawMax * (vf < -0.5 ? -1 : 1);
        this.om += (target - this.om) * Math.min(1, K.yawResponse * dt);
        this.psi += this.om * dt;

        const nfx = Math.sin(this.psi), nfz = -Math.cos(this.psi), nrx = -nfz, nrz = nfx;
        const wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;
        let nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
        const maxD = aGrip * dt;
        const dl = Math.min(maxD, Math.max(-maxD, -nvl));
        nvl += dl;
        if (Math.abs(dl) >= maxD * 0.999) nvf -= Math.sign(nvf) * Math.min(Math.abs(nvf), 0.12 * maxD);
        this.vx = nfx * nvf + nrx * nvl; this.vz = nfz * nvf + nrz * nvl;
      }
      if (surf === SURF.deepSnow) { const dr = 1 - 0.4 * dt; this.vx *= dr; this.vz *= dr; }
      else if (surf === SURF.verge) { const dr = 1 - VERGE.drag * (1 - 0.5 * car.ignore) * dt; this.vx *= dr; this.vz *= dr; }
    } else {
      const target = this.steer * 0.55 * car.yaw;
      this.om += (target - this.om) * Math.min(1, 3 * dt);
      this.psi += this.om * dt;
      const ad = 1 - 0.08 * dt; this.vx *= ad; this.vz *= ad;
    }

    this.x += this.vx * dt; this.z += this.vz * dt;

    let tp2 = m.project(this.x, this.z, this.seg);
    this.seg = tp2.seg;
    if (this.grounded || this.y < m.groundHeight(tp2) + 1.5) this._wall(tp2);

    const hasG = m.hasGround(tp2);
    const gy = hasG ? m.groundHeight(tp2) : -Infinity;
    if (this.grounded) {
      if (hasG) {
        const predicted = this.y + this.vyG * dt - 0.5 * K.gravity * dt * dt;
        if (gy < predicted - 0.04 && gy < this.y - 0.02) {
          this.grounded = false; this.vy = this.vyG * car.jumpLift; this.y = predicted; this.airTicks = 0;
          if (this.drifting) this._endDrift(false);
        } else { this.vyG = (gy - this.y) / dt; this.y = gy; }
      } else {
        this.grounded = false; this.vy = this.vyG * car.jumpLift; this.airTicks = 0;
        if (this.drifting) this._endDrift(false);
      }
    }
    if (!this.grounded) {
      this.vy -= K.gravity * dt; this.y += this.vy * dt; this.airTicks++;
      if (hasG && this.y <= gy && this.vy <= 0.5) {
        if (this.y >= gy - 1.2) this._land(tp2, gy);
        else { this._fall(); return; }
      } else if (this.y < m.baseHeight(tp2) - 5 || this.airTicks > 6 * HZ) { this._fall(); return; }
    }
    this.tp = tp2;
  }

  _land(tp, gy) {
    const impact = -this.vy, airS = this.airTicks * DT / 2;
    this.y = gy; this.grounded = true;
    const slope = this.m.slope(tp), v = Math.hypot(this.vx, this.vz);
    this.vyG = slope * v; this.vy = 0;
    if (airS > 0.3) {
      const flightAngle = Math.atan2(-impact, Math.max(v, 1));
      const flat = Math.abs(Math.atan(slope) - flightAngle) < 0.3 && impact < 12;
      if (flat && airS > 0.45) { this._boost(0.7, 0.5); this.events.push('boost'); }
      this.events.push('land');
      if (impact > 18) { const lose = Math.min(0.3, Math.max(0, (impact - 18) * 0.02)); this.vx *= 1 - lose; this.vz *= 1 - lose; }
    }
    this.airTicks = 0;
  }

  _fall() { this.state = 'lost'; this.drifting = false; this.boostTicks = 0; this.events.push('fell'); }

  _driftStep(car, dt, gripS, topNow, acc, boosting) {
    let v = Math.hypot(this.vx, this.vz);
    let psiV = v > 1 ? Math.atan2(this.vx, -this.vz) : this.psi;
    const dir = this.driftDir, sIn = this.steer * dir;
    const kf = 0.75 + 0.45 * sIn;
    const aDrift = (0.5 + 0.5 * gripS) * K.tyreGrip * car.grip;
    const wv = dir * kf * Math.min(1.35 * aDrift / Math.max(v, 6), car.yaw * 1.1);
    psiV += wv * dt;
    const beta = dir * (0.28 + 0.26 * (0.5 + 0.5 * sIn));
    const oldPsi = this.psi;
    this.psi += wrapAngle(psiV + beta - this.psi) * Math.min(1, 9 * dt);
    this.om = wrapAngle(this.psi - oldPsi) / dt;
    const topD = topNow * 0.97;
    if (acc || boosting) {
      const r = Math.min(1, Math.max(0, v / topD));
      v += Math.max(0, (car.acc + (boosting ? K.boostAccel * this.boostStr : 0)) * 0.8 * (1 - r * r)) * dt;
    }
    v -= 1.2 * dt;
    if (v > topD) v -= (v - topD) * Math.min(1, 2.4 * dt);
    v = Math.max(v, 0);
    this.vx = Math.sin(psiV) * v; this.vz = -Math.cos(psiV) * v;
  }

  _wall(tp) {
    const [lo, hi] = this.m.wallLimits(tp), r = K.kartRadius;
    let pen = 0, nx = 0, nz = 0;
    if (tp.d > hi - r) { pen = tp.d - (hi - r); nx = -tp.nx; nz = -tp.nz; }
    else if (tp.d < lo + r) { pen = lo + r - tp.d; nx = tp.nx; nz = tp.nz; }
    if (pen <= 0) return;
    this.x += nx * pen; this.z += nz * pen;
    tp.d += (nx * tp.nx + nz * tp.nz) * pen;
    const vn = this.vx * nx + this.vz * nz;
    if (vn >= 0) return;
    const into = -vn;
    this.vx -= nx * vn * 1.2; this.vz -= nz * vn * 1.2;
    const tx = -nz, tz = nx, vt = this.vx * tx + this.vz * tz;
    const loss = Math.min(0.4, 0.02 * into + 0.004);
    this.vx -= tx * vt * loss; this.vz -= tz * vt * loss;
    const heading = Math.atan2(this.vx, -this.vz);
    if (into > 1.5 && !this.drifting) this.psi += wrapAngle(heading - this.psi) * 0.25;
    if (into > 5 && this.drifting) this._endDrift(false);
    if (into >= 9) this.events.push('crash');
  }

  /** Own-kart view fields (as the server's `me`), for comparing and for the HUD. */
  view() {
    return { x: this.x, y: this.y, z: this.z, h: this.psi, vx: this.vx, vy: this.vy, vz: this.vz, om: this.om, gr: this.grounded ? 1 : 0,
      dr: this.drifting ? this.driftTier * this.driftDir : 0, bo: this.boostTicks * DT, sf: this.surface, s: this.state !== 'racing' ? 3 : !this.grounded ? 2 : this.drifting ? 1 : 0 };
  }
}
