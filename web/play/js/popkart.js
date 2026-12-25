// Party Elephant phone page: Jingle Pop kart physics, a JavaScript port of the own-kart part of JinglePop.cs (ReadInput's drift
// decisions, StepKart / StepDriving / DriftStep, Rim, Land, ApplyElements and the gremlin) on the arena model of popmodel.js, so
// the phone can run its own kart ahead of the 20 to 30 Hz server view (docs/RALLY.md "Prediction", the same predictor as Rally).
// No DOM: runs under node for the parity test (web/test/pop-test.mjs against vectors from tools/pop-phone).
// Predicted: driving, drift, quick reverse, the ground (floors, ramps, spirals, lifts, plates), solids (smashing included), the glass rim, the surfaces,
// the Shake, strips, pads, drums, conveyors, discs, hazards (blades, arms, cannons, icicles, trains, presses), gift boxes and the gremlin run.
// Not predicted (the server decides, the phone snaps or blends to it): hits from other karts and items, falls and carries, the ice plate counter, gates.
// Constants below are copies of the C# ones: change both.
import { surfaceGrip, surfaceCap, surfaceDrag, wrapAngle, SURF } from './rallytrack.js';
import { PLAIN_CARS as CARS, K, HZ, DT, BUMP_RESTITUTION, trait, TURN_GRIP, cornerGrip, cornerScrub } from './rallykart.js';      // the plain stat tables (Pop has no Rally scales)
import { inCircle, discVelocity, ball, icicleState, stripDirMatches, stripStepSpeed, stripTouch, stripCode, STRIP } from './rallyelements.js';
import { PE, contains, pressStamping, trainCarAngles, armHitsOf, armAngleOf, armRateOf, armRadius, armCount, STEP_UP, DROP_OFF, LAND_REACH } from './popmodel.js';

import { KartBody, shapeFor, collideOwn, bodyKart, bodyKinematic, bodyCapsule, bodyStatic, bodyCircle, manifold, solveAll, project, KB, KC } from './kartbody.js';

/** JinglePop.SceneryMargin, TrainPairMargin, ArmPairMargin, GremlinMass and the CarryPinched numbers (change both). */
export const SCENERY_MARGIN = 0.3, TRAIN_PAIR_MARGIN = 8, ARM_PAIR_MARGIN = 2, GREMLIN_MASS = 0.4;
/** JinglePop.WallProbe, WallProbes, WallBounce and JingleRally.SlopePull (change both). */
export const WALL = { probe: 0.6, probes: 8, bounce: 0.2 }, SLOPE_PULL = 0.6;
/** JinglePop.LeadStep, LeadSpeed, LeadTicks: how fast (rad per contact) something solid turns the nose of a kart pressed against it, below what speed
 *  (m/s), and for how many substeps the chosen side is kept. */
export const LEAD = { step: 0.03, speed: 4, ticks: 30 };
export const CARRY = { step: 0.25, tolerance: 0.02, steps: 40 };
/** JinglePop.EmbedDepth, EmbedStep, EmbedRings, EmbedDirs (the safety net, _freeEmbedded) and GremlinStallSpeed, GremlinStallClear, GremlinStallTicks (change both). */
export const EMBED = { depth: 0.15, step: 0.25, rings: 48, dirs: 16 }, GREMLIN_STALL = { speed: 1.5, clear: 5, ticks: 30 };
export const P = {
  gravity: 22, shakeGravity: 0.35, shakeGrip: 0.5, shakePull: 2.5, kartRadius: 0.85, gremlinRadius: 0.5, gremlinTop: 27,
  brakeDecel: 24, reverseAccel: 10, reverseMax: 9, yawResponse: 14, driftMinSpeed: 10, driftEndSpeed: 7, invulnTicks: 90, popSpinTicks: 30,
};
const mk = (id, sp, ac, ha, we, dr, off) => ({ id, top: [22, 24, 26, 28, 30][sp - 1], acc: [9.5, 11.5, 13.5, 16, 18.5][ac - 1], yaw: [1.9, 2.1, 2.3, 2.5, 2.7][ha - 1], grip: [0.84, 0.92, 1, 1.09, 1.18][ha - 1],
  driftRate: [0.6, 0.8, 1, 1.4, 2.2][dr - 1], ignore: [0, 0.15, 0.3, 0.55, 1][off - 1], mass: [0.7, 0.85, 1, 1.25, 1.6][we - 1], iceGrip: 1 });
const GREMLIN = mk('gremlin', 5, 5, 4, 1, 3, 3);
const ticksOf = (s) => Math.floor(s * HZ + 1e-6);
const TIERS = [0, 0.8, 1.6, 2.6];
export const RINK_RADIUS = 7.5;
/** JinglePop.TrainClear: a kart this far above the track clears the train's roof. */
export const TRAIN_CLEAR = 2.9;
/** JinglePop.PlowAngle and PlowBounce: the locomotive's cowcatcher. */
export const PLOW_ANGLE = 0.7, PLOW_BOUNCE = 0.3, PLOW_LIFT = 0.75, PLOW_LIFT_MAX = 7.5, PLOW_LIFT_MIN = 2;

/** JinglePop.Cowcatcher: a kart at the front of the locomotive body `t` is thrown aside along the plough's normal. Returns [vx, vz, lift] or null. */
export function cowcatcher(t, kx, kz, pvx, pvz) {
  const tv = t.vx * t.fx + t.vz * t.fz;
  if (Math.abs(tv) < 0.5) return null;
  const dir = tv > 0 ? 1 : -1, fx = t.fx * dir, fz = t.fz * dir, rx = -fz, rz = fx;
  const ox = kx - t.x, oz = kz - t.z, along = ox * fx + oz * fz, lat = ox * rx + oz * rz;
  if (along < t.il - 0.5) return null;
  const side = lat < 0 ? -1 : 1;
  const c = Math.cos(PLOW_ANGLE), s = Math.sin(PLOW_ANGLE);
  const nx = fx * c + rx * side * s, nz = fz * c + rz * side * s, tx = -fx * s + rx * side * c, tz = -fz * s + rz * side * c;
  const target = t.vx * nx + t.vz * nz, vn0 = pvx * nx + pvz * nz;
  if (vn0 >= target) return null;
  const vn = target + PLOW_BOUNCE * (target - vn0), vt = pvx * tx + pvz * tz;
  return [nx * vn + tx * vt, nz * vn + tz * vt, Math.min(PLOW_LIFT_MAX, PLOW_LIFT * (vn - vn0))];
}

export class PopKartSim {
  /** @param model PopModel, @param dyn PopDyn (shared: the phone's copy of the broken plates, smashed solids, shut gates and the element clock) */
  constructor(model, dyn, car = 0) {
    this.m = model; this.dyn = dyn; this.clock = 0;
    this.car = CARS[car] || CARS[0]; this.carIndex = car;
    this.body = new KartBody(shapeFor(car));   // pitch, roll and contact yaw (KartBody); a roll-over is the server's
    this._ground = (x, z, yRef) => { const g = this.m.groundAt(x, z, yRef + STEP_UP, this.dyn); return g.has ? g.y : null; };
    this.x = this.y = this.z = this.vx = this.vy = this.vz = this.psi = this.om = 0;
    this.grounded = true; this.vyG = 0; this.airTicks = 0; this.airStartY = 0;
    this.state = 'alive';                       // 'alive' | 'gremlin' | 'lost' (the server owns the kart: fell, carried, knocked out, gone, wound)
    this.drifting = false; this.driftDir = 0; this.driftCharge = 0; this.driftTier = 0;
    this.boostTicks = 0; this.boostStr = 0; this.ramTicks = 0;
    this.spinTicks = 0; this.spinRate = 0; this.noSteerTicks = 0; this.stickyTicks = 0; this.ghostTicks = 0; this.invuln = 0; this.turnTicks = 0;
    this.stripMult = 1; this.stripTicks = 0; this.stripCd = 0;
    this.hazardCd = 0; this.padCd = 0; this.giftCount = 0; this.giftReady = {}; this.pressHit = {};
    this.balloons = 3; this.shieldTicks = 0; this.shakeTicks = 0;
    this.dashTicks = 0; this.dashCd = 0; this.stallTicks = 0; this.leadTicks = 0; this.leadSide = 0;
    this.steer = 0; this.accel = false; this.brake = false; this._prevBrake = false; this._prevAny = false;
    this.surface = 0; this.events = [];
    this.rinks = [];                            // [{x, y, z, owner}] ice rinks of the others (grip x0.25 inside 7.5 m)
    this.rivals = null; this.contactMinClosing = 0; this.contactMargin = 0; this.ghost = false;
    this.seed = 0; this.playerId = 0;
    this._sp = [];                              // poses of the spinning solids at this tick
  }

  get isGremlin() { return this.state === 'gremlin'; }

  /** Replaces the whole state with the server's own-kart view (`me`). */
  load(me, tick = null) {
    if (tick != null) this.clock = tick;
    this.x = me.x; this.y = me.y; this.z = me.z; this.psi = me.h; this.vx = me.vx; this.vy = me.vy; this.vz = me.vz; this.om = me.om;
    this.grounded = me.gr !== 0; this.vyG = this.grounded ? 0 : this.vyG; this.surface = me.sf;
    this.carIndex = me.car ?? this.carIndex; this.car = CARS[this.carIndex] || CARS[0];
    this.body.shape = shapeFor(this.carIndex); this.body.load(me.pt || 0, me.rl || 0, me.pv || 0, me.rv || 0, me.yk || 0);
    const tier = Math.abs(me.dr || 0), isDrift = tier > 0 || me.s === 1;
    if (isDrift) {
      if (!this.drifting) { this.drifting = true; this.driftDir = me.dr > 0 ? 1 : me.dr < 0 ? -1 : (this.steer < 0 ? -1 : 1); this.driftCharge = TIERS[tier]; this.driftTier = tier; }
      else { if (tier > this.driftTier) { this.driftTier = tier; this.driftCharge = Math.max(this.driftCharge, TIERS[tier]); } if (me.dr) this.driftDir = me.dr > 0 ? 1 : -1; }
    } else { this.drifting = false; this.driftCharge = 0; this.driftTier = 0; }
    this.boostTicks = ticksOf(me.bo || 0); if (this.boostTicks > 0 && this.boostStr === 0) this.boostStr = 0.85; if (this.boostTicks === 0) this.boostStr = 0;
    if (me.gc != null) this.giftCount = me.gc;
    const was = this.state;
    this.state = me.s === 7 ? 'gremlin' : me.s <= 2 && !me.tb ? 'alive' : 'lost';
    if (this.state !== 'gremlin' || was !== 'gremlin') this.stallTicks = 0;      // (the server's count is not sent: a running gremlin keeps its own)
    if (this.state === 'lost') { this.stripMult = 1; this.stripTicks = 0; }
    this.syncGuards(me);
    if (me.st != null && this.state !== 'lost') this.syncStrip(me.st);
  }
  /** The server's discrete numbers that decide hits and contacts: invulnerability, ghost, shield, balloons, the Shake. */
  syncGuards(me) {
    this.invuln = ticksOf(me.iv || 0); this.ghostTicks = me.gh ? Math.max(this.ghostTicks, 12) : 0; this.shieldTicks = ticksOf(me.sh || 0);
    if (me.b != null) this.balloons = me.b;
    this.shakeTicks = ticksOf(me.sk || 0);
  }
  copyFrom(o) { const ev = this.events, gr = this.giftReady, ph = this.pressHit, ri = this.rinks, sp = this._sp, bd = this.body, gf = this._ground; Object.assign(this, o); this.body = bd; bd.copyFrom(o.body); this._ground = gf; this.events = ev; ev.length = 0; this.rinks = ri; this._sp = sp; this.giftReady = Object.assign(gr, o.giftReady); for (const k of Object.keys(gr)) if (!(k in o.giftReady)) delete gr[k]; this.pressHit = Object.assign(ph, o.pressHit); for (const k of Object.keys(ph)) if (!(k in o.pressHit)) delete ph[k]; }

  /** One 60 Hz tick (two 1/120 s substeps) with the pad: steer -1..1, accel (A), brake (B), item (C: the gremlin's dash). */
  tick(steer, accel, brake, item = false) {
    let s = Number.isFinite(steer) ? Math.min(1, Math.max(-1, steer)) : 0;
    if (Math.abs(s) < 0.02) s = 0;
    this.steer = s; this.accel = !!accel; this.brake = !!brake;
    this.clock++;
    const t = this.clock * DT;
    this.dyn.t = t;
    const bPressed = !!brake && !this._prevBrake; this._prevBrake = !!brake;
    const anyPressed = (accel || brake || item) && !this._prevAny; this._prevAny = !!(accel || brake || item);
    if (this.state === 'lost') return;
    const grem = this.state === 'gremlin';
    if (this.ghostTicks > 0) this.ghostTicks--;
    if (this.invuln > 0) this.invuln--;
    if (this.spinTicks > 0) this.spinTicks--;
    if (this.noSteerTicks > 0) this.noSteerTicks--;
    if (this.stickyTicks > 0) this.stickyTicks--;
    if (this.hazardCd > 0) this.hazardCd--;
    if (this.padCd > 0) this.padCd--;
    if (this.boostTicks > 0) { this.boostTicks--; if (this.boostTicks === 0) this.boostStr = 0; }
    if (this.ramTicks > 0) this.ramTicks--;
    if (this.shieldTicks > 0) this.shieldTicks--;
    if (this.stripTicks > 0) { this.stripTicks--; if (this.stripTicks === 0) this.stripMult = 1; }
    if (this.stripCd > 0) this.stripCd--;
    // spinning solids at this tick's clock
    const sol = this.m.solids;
    for (let n = 0; n < sol.length; n++) if (sol[n].spin !== 0) this._sp[n] = this.m.solidPose(sol[n], t);
    if (grem) {
      this.accel = true; this.brake = false;
      if (this.dashCd > 0) this.dashCd--;
      if (this.dashTicks > 0) this.dashTicks--;
      if (this.dashCd === 0 && anyPressed) { this.dashTicks = 30; this.dashCd = 3 * HZ; }
    } else {
      if (this.spinTicks > 0) { this.steer = 0; this.accel = false; this.brake = false; }
      else if (this.noSteerTicks > 0) this.steer = 0;
      const speed = Math.hypot(this.vx, this.vz);
      if (this.turnTicks > 0) this.turnTicks--;
      else if (bPressed && !this.accel && speed < 1.2 && this.grounded && this.spinTicks === 0) this.turnTicks = 24;
      if (!this.drifting) {
        if (this.accel && this.brake && Math.abs(this.steer) > 0.25 && this.grounded && speed >= P.driftMinSpeed && this.spinTicks === 0) {
          this.drifting = true; this.driftDir = this.steer > 0 ? 1 : -1; this.driftCharge = 0; this.driftTier = 0;
        }
      } else if (!this.accel || !this.brake) this._endDrift(true);
      else if (speed < P.driftEndSpeed || !this.grounded) this._endDrift(false);
      else {
        const sIn = this.steer * this.driftDir;
        this.driftCharge += DT * this.car.driftRate * (0.6 + 0.4 * (0.5 + 0.5 * sIn));
        const c = this.driftCharge;
        const tier = c >= K.driftTierSeconds[2] ? 3 : c >= K.driftTierSeconds[1] ? 2 : c >= K.driftTierSeconds[0] ? 1 : 0;
        if (tier > this.driftTier) this.driftTier = tier;
      }
    }
    if (this.shakeTicks > 0) this.shakeTicks--;
    const dt = DT / 2;
    for (let i = 0; i < 2 && this.state !== 'lost'; i++) {
      this._step(dt);
      if (this.state === 'gremlin') {
        const mv = [...this._trains(), ...this._arms()], sc = this._scenery();
        if (mv.length || sc.length) this._gremlinScenery(mv, sc);
        continue;
      }
      if (this.state !== 'alive') continue;     // the gremlin's kart contacts are the server's
      const rv = this.rivals && !this.ghost && this.ghostTicks === 0 ? this.rivals(i) : [], tr = this._trains(), ar = this._arms(), sc = this._scenery();
      if (rv.length || tr.length || ar.length || sc.length) this._collide(rv, tr, sc, ar);
    }
    if (this.state === 'alive' || this.state === 'gremlin') this._freeEmbedded();
    if (this.state === 'gremlin') this._gremlinStall();
  }

  /** JinglePop.SolidDepth: how deep the body `b` is inside the deepest solid collider (solids at their pose, props, landmarks; not raised
   *  ground) that stops it at its height, and that collider's centre: [depth, cx, cz]. */
  _solidDepth(b) {
    const m = this.m, dyn = this.dyn;
    let worst = 0, cx = 0, cz = 0;
    for (const it of m.scenery) {
      if (it.ground) continue;
      let x = it.x, z = it.z, psi = it.psi;
      if (it.solid >= 0) {
        const so = m.solids[it.solid];
        if (dyn.solidGone[it.solid] || (so._gi >= 0 && !dyn.gateShut[so._gi])) continue;
        if (so.spin !== 0) { const p = this._sp[it.solid] || m.solidPose(so, this.clock * DT); x = p[0]; z = p[1]; psi = p[2]; }
      }
      const dx = b.x - x, dz = b.z - z, br = it.bound + b.bound;
      if (dx * dx + dz * dz >= br * br) continue;
      const mf = manifold(b, bodyStatic(it, x, z, psi, 0));
      if (!mf || mf.depth <= worst || !m.sceneryStops(it, this.y, mf.px, mf.pz, b.x, b.z)) continue;
      worst = mf.depth; cx = x; cz = z;
    }
    return [worst, cx, cz];
  }
  _restBody(x, z) { return this.state === 'gremlin' ? bodyCircle(P.gremlinRadius, GREMLIN_MASS, x, z, 0, 0) : bodyKart(this.body.shape, this.car.mass, x, z, this.psi, 0, 0, 0); }
  /** JinglePop.FreeEmbedded: the safety net after the contact solve; a kart or gremlin more than EMBED.depth inside a solid collider goes to the
   *  nearest spot free of them (out from the collider's centre first, then 22.5 degree steps to either side, rings of EMBED.step m). */
  _freeEmbedded() {
    const [d0, cx, cz] = this._solidDepth(this._restBody(this.x, this.z));
    if (d0 < EMBED.depth) return;
    let sx = this.x - cx, sz = this.z - cz, sl = Math.hypot(sx, sz);
    if (sl < 1e-4) { sx = -this.x; sz = -this.z; sl = Math.hypot(sx, sz); if (sl < 1e-4) { sx = 0; sz = 1; sl = 1; } }
    sx /= sl; sz /= sl;
    const m = this.m, rim = m.rimRadius - (this.state === 'gremlin' ? P.gremlinRadius : P.kartRadius), walled = m.rim.kind === 'wall' && this.y < 3.5;
    for (let s = 1; s <= EMBED.rings; s++)
      for (let d = 0; d < EMBED.dirs; d++) {
        const ang = Math.floor((d + 1) / 2) * ((Math.PI * 2) / EMBED.dirs) * (d % 2 === 1 ? 1 : -1), c = Math.cos(ang), sn = Math.sin(ang);
        const x = this.x + (sx * c - sz * sn) * EMBED.step * s, z = this.z + (sx * sn + sz * c) * EMBED.step * s;
        if (walled && x * x + z * z > rim * rim) continue;
        if (this.grounded) { const g = m.groundAt(x, z, this.y + STEP_UP, this.dyn); if (!g.has || Math.abs(g.y - this.y) > 0.7) continue; }
        if (this._solidDepth(this._restBody(x, z))[0] < CARRY.tolerance) { this.x = x; this.z = z; return; }
      }
  }
  /** JinglePop.GremlinStall: a gremlin (always on the gas, no reverse, no turning at a standstill) stalled against something for
   *  GREMLIN_STALL.ticks under GREMLIN_STALL.speed (not back up to GREMLIN_STALL.clear in between) turns round, like a wind-up toy. */
  _gremlinStall() {
    const vf = this.vx * Math.sin(this.psi) - this.vz * Math.cos(this.psi);
    if (!this.accel || !this.grounded || vf >= GREMLIN_STALL.clear) { this.stallTicks = 0; return; }
    if (vf >= GREMLIN_STALL.speed || ++this.stallTicks < GREMLIN_STALL.ticks) return;
    this.stallTicks = 0;
    this.psi += Math.PI; this.om = 0;
  }

  /** This kart's own bound: the car's, or the gremlin's circle. */
  _bound() { return this.state === 'gremlin' ? P.gremlinRadius : this.body.shape.bound; }

  /** The train's cars near the kart as kinematic bodies (JinglePop.TrainCars, at the tick's clock), when the kart is low enough to meet them. */
  _trains() {
    const out = [], t = this.clock * DT, own = this._bound();
    for (const e of this.m.elements) {
      if (e.code !== PE.train) continue;
      const above = this.y - e.y;
      if (above >= TRAIN_CLEAR || above <= -1.6) continue;
      const d = e.data, v = d.values || {}, R = v.radius ?? 50, omega = v.omega ?? 0.16, len = v.carLength ?? 7, hw = ((v.width ?? 5) - 0.8) * 0.5;
      const angs = trainCarAngles(d, t);
      for (let n = 0; n < angs.length; n++) {
        const a = angs[n], s = Math.sin(a), c = Math.cos(a), b = bodyKinematic(len * 0.5, hw, s * R, -c * R, a + Math.PI * 0.5, omega * R * c, omega * R * s, omega);
        if (n === 0) b.trainLead = true;     // car 0 is the locomotive (its cowcatcher)
        const dx = this.x - b.x, dz = this.z - b.z, br = b.bound + own + TRAIN_PAIR_MARGIN;
        if (dx * dx + dz * dz < br * br) out.push(b);
      }
    }
    return out;
  }

  /** JinglePop.ArmBodies for this kart: the arms of the blades and the nutcrackers near it as kinematic capsules (JinglePop.ArmCapsules, at the
   *  tick's clock), tagged `arm` with the element's index, when the kart is within the arm's height range. */
  _arms() {
    const out = [], t = this.clock * DT, own = this._bound(), els = this.m.elements;
    for (let n = 0; n < els.length; n++) {
      const e = els[n];
      if (e.code !== PE.blade && e.code !== PE.arm) continue;
      const above = this.y - e.y;
      if (above >= e.clear || above <= -1.5) continue;
      const arms = armCount(e), half = e.length * 0.5, r = armRadius(e.thick), w = armRateOf(e, t), a0 = e.heading + armAngleOf(e, t);
      for (let a = 0; a < arms; a++) {
        const ang = a0 + (a * Math.PI * 2) / arms, s = Math.sin(ang), c = Math.cos(ang);
        const b = bodyCapsule(half, r, e.cx + s * half, e.cz - c * half, ang, half * w * c, half * w * s, w);
        const dx = this.x - b.x, dz = this.z - b.z, br = b.bound + own + ARM_PAIR_MARGIN;
        if (dx * dx + dz * dz < br * br) { b.arm = n; out.push(b); }
      }
    }
    return out;
  }

  /** JinglePop.SceneryBodies for this kart: the scenery items (popmodel.js scenery) it would touch (with SCENERY_MARGIN) and that stop it there, as
   *  bodies tagged `scenery`; a ramming or boosting kart smashes a breakable solid instead. */
  _scenery() {
    const m = this.m, dyn = this.dyn, out = [], grem = this.state === 'gremlin';
    const probe = grem ? bodyCircle(P.gremlinRadius, 1, this.x, this.z, 0, 0) : bodyKart(this.body.shape, 1, this.x, this.z, this.psi, 0, 0, 0);
    probe.r += SCENERY_MARGIN; probe.bound += SCENERY_MARGIN;
    // on a ramp or the spiral, raised ground is met where the kart's own slope has carried its nose higher (the top of a ramp onto a hill)
    let sgx = 0, sgz = 0;
    if (this.grounded) { const kg = m.groundAt(this.x, this.z, this.y + 0.05, dyn); if (kg.has && kg.kind !== 0) [sgx, sgz] = m.gradeAt(kg, this.x, this.z); }
    for (const it of m.scenery) {
      let x = it.x, z = it.z, psi = it.psi, spin = 0;
      if (it.solid >= 0) {
        const so = m.solids[it.solid];
        if (dyn.solidGone[it.solid] || (so._gi >= 0 && !dyn.gateShut[so._gi])) continue;
        if (so.spin !== 0) { const p = this._sp[it.solid] || m.solidPose(so, this.clock * DT); x = p[0]; z = p[1]; psi = p[2]; spin = so.spin; }
      }
      const dx = this.x - x, dz = this.z - z, br = it.bound + probe.bound;
      if (dx * dx + dz * dz >= br * br) continue;
      const b = bodyStatic(it, x, z, psi, spin), mf = manifold(probe, b);
      if (!mf || !m.sceneryStops(it, it.ground ? this.y + Math.max(0, sgx * (mf.px - this.x) + sgz * (mf.pz - this.z)) : this.y, mf.px, mf.pz, this.x, this.z)) continue;
      if (it.solid >= 0 && m.solids[it.solid].breakable && !grem && (this.ramTicks > 0 || this.boostTicks > 0) && mf.depth > SCENERY_MARGIN) { dyn.solidGone[it.solid] = true; this.events.push('smash'); continue; }
      b.scenery = true; out.push(b);
    }
    return out;
  }
  /** The gremlin (a small circle) against the train, the arms and the scenery (as Collide: the movers are projected last and carry a pinched gremlin). */
  _gremlinScenery(mv, sc) {
    const bodies = [bodyCircle(P.gremlinRadius, GREMLIN_MASS, this.x, this.z, this.vx, this.vz), ...mv, ...sc];
    const mp = mv.map((_, i) => [0, i + 1]), sp = sc.map((_, i) => [0, mv.length + i + 1]), pairs = [...mp, ...sp];
    solveAll(bodies, pairs);
    const me = bodies[0], moved = me.x !== this.x || me.z !== this.z;
    this.x = me.x; this.z = me.z; this.vx = me.vx; this.vz = me.vz;
    if (!moved) return;
    this._solidsAndRim();
    bodies[0].x = this.x; bodies[0].z = this.z;
    for (let it = 0; it < KC.positionIterations; it++) if (project(bodies, pairs) < KC.positionTarget) break;
    for (let it = 0; it < 4 && mp.length; it++) if (project(bodies, mp) < KC.positionTarget) break;
    if (mp.length) this._carryPinched(bodies, mp, sp);
    if (sp.length) this._unwedge(bodies, sp, mp);
    this.x = bodies[0].x; this.z = bodies[0].z;
  }
  /** JinglePop.CarryPinched for this kart: pinched between the train or an arm and the scenery, or between two cars, the first mover carries it to
   *  the nearest free spot (at a car's speed, or the arm's where the kart is). */
  _carryPinched(bodies, moverPairs, scenePairs) {
    const depth = (pairs) => { let d = 0; for (const [, b] of pairs) { const mf = manifold(bodies[0], bodies[b]); if (mf && mf.depth > d) d = mf.depth; } return d; };
    if (depth(scenePairs) < CARRY.tolerance && depth(moverPairs) < CARRY.tolerance) return;
    const car = bodies[moverPairs[0][1]], me = bodies[0];
    let vx = car.vx, vz = car.vz;
    if (car.arm >= 0) { vx -= car.w * (me.z - car.z); vz += car.w * (me.x - car.x); }
    const sp = Math.hypot(vx, vz);
    if (sp < 0.1) return;
    const ux = vx / sp, uz = vz / sp, x0 = me.x, z0 = me.z;
    for (let st = 1; st <= CARRY.steps; st++)
      for (let d = 0; d < 4; d++) {
        const dx = d === 0 ? ux : d === 1 ? -ux : d === 2 ? -uz : uz, dz = d === 0 ? uz : d === 1 ? -uz : d === 2 ? ux : -ux;
        me.x = x0 + dx * CARRY.step * st; me.z = z0 + dz * CARRY.step * st;
        if (depth(scenePairs) < CARRY.tolerance && depth(moverPairs) < CARRY.tolerance) { this.vx = vx; this.vz = vz; return; }
      }
    me.x = x0; me.z = z0;
  }
  /** JinglePop.Unwedge for this kart: wedged between two pieces of scenery, it goes to the nearest spot clear of them and the movers, inside the
   *  rim (out along the summed contact normals first, then turned by 45 degree steps to either side). */
  _unwedge(bodies, scenePairs, moverPairs) {
    const depth = (pairs) => { let d = 0; for (const [, b] of pairs) { const mf = manifold(bodies[0], bodies[b]); if (mf && mf.depth > d) d = mf.depth; } return d; };
    if (depth(scenePairs) < CARRY.tolerance) return;
    const me = bodies[0];
    let sx = 0, sz = 0;
    for (const [, b] of scenePairs) { const mf = manifold(me, bodies[b]); if (mf) { sx += mf.nx * mf.depth; sz += mf.nz * mf.depth; } }
    let sl = Math.hypot(sx, sz);
    if (sl < 1e-4) { sl = Math.hypot(me.x, me.z); sx = -me.x; sz = -me.z; if (sl < 1e-4) { sx = 0; sz = 1; sl = 1; } }
    sx /= sl; sz /= sl;
    const x0 = me.x, z0 = me.z, rim = this.m.rimRadius - (this.state === 'gremlin' ? P.gremlinRadius : P.kartRadius), walled = this.m.rim.kind === 'wall' && this.y < 3.5;
    for (let st = 1; st <= CARRY.steps; st++)
      for (let d = 0; d < 8; d++) {
        const ang = Math.floor((d + 1) / 2) * (Math.PI / 4) * (d % 2 === 1 ? 1 : -1), c = Math.cos(ang), s = Math.sin(ang);
        const x = x0 + (sx * c - sz * s) * CARRY.step * st, z = z0 + (sx * s + sz * c) * CARRY.step * st;
        if (walled && x * x + z * z > rim * rim) continue;
        me.x = x; me.z = z;
        if (depth(scenePairs) < CARRY.tolerance && depth(moverPairs) < CARRY.tolerance) return;
      }
    me.x = x0; me.z = z0;
  }

  /** Collide of JinglePop.cs for this kart against the others, the train and the scenery (KartContact through kartbody.js; a rival moves only
   *  in the solve's copy). Rivals: {x,y,z,h,w,vx,vz,car,mass}; trains: kinematic bodies; scenery: tagged static bodies; arms: capsules tagged `arm`. */
  _collide(list, trains, scen = [], arms = []) {
    const near = list.filter((o) => Math.abs(this.y - o.y) <= 1.5);
    const b = this.body, w0 = this.om + b.yk, pvx = this.vx, pvz = this.vz;
    const self = { x: this.x, z: this.z, psi: this.psi, vx: this.vx, vz: this.vz, w: w0 };
    const movers = arms.length ? [...trains, ...arms] : trains;
    const cs = collideOwn(self, b.shape, this.car.mass, near, [...movers, ...scen], this.contactMinClosing, this.contactMargin);
    if (!cs.length) return;
    const dvx = self.vx - this.vx, dvz = self.vz - this.vz, moved = self.x !== this.x || self.z !== this.z;
    this.x = self.x; this.z = self.z; this.vx = self.vx; this.vz = self.vz;
    this.om = b.addContactYaw(this.om, self.w - w0);
    if (self.jx !== 0 || self.jz !== 0) b.kick(dvx, dvz, this.psi, this.grounded);
    if (moved) {
      this._solidsAndRim();
      if (movers.length || scen.length) {
        // the rim may have pushed the kart back onto the scenery, the train or an arm: all together, then the train and the arms alone (they
        // go where they go), then a kart pinched between one and the scenery goes to the nearest free spot
        const bodies = [bodyKart(b.shape, this.car.mass, this.x, this.z, this.psi, 0, 0, 0), ...movers, ...scen];
        const mp = movers.map((_, i) => [0, i + 1]), spr = scen.map((_, i) => [0, movers.length + i + 1]), all = [...mp, ...spr];
        for (let it = 0; it < KC.positionIterations; it++) if (project(bodies, all) < KC.positionTarget) break;
        for (let it = 0; it < 4 && mp.length; it++) if (project(bodies, mp) < KC.positionTarget) break;
        if (mp.length) this._carryPinched(bodies, mp, spr);
        if (spr.length) this._unwedge(bodies, spr, mp);
        this.x = bodies[0].x; this.z = bodies[0].z;
      }
    }
    for (const c of cs) {
      const closing = c.closing;
      if (c.o && c.o.arm >= 0) {
        // an arm: a shove (and a bump) every tick it touches, the hazard penalty once per cooldown (JinglePop.Collide)
        if (this.drifting && closing > 8) this._endDrift(false);
        if (closing > 0.5) this.events.push('bump');
        if (this.hazardCd === 0) this._hazardHit();
        continue;
      }
      if (c.o && c.o.scenery) { if (this.drifting && c.aInto > 5) this._endDrift(false); if (c.aInto > 2.5) this.events.push('bump'); this._leadAround(c.nx, c.nz); continue; }
      if (!c.o || c.o.trainLead) {
        if (c.o && (this.state === 'alive' || this.state === 'gremlin')) {
          const v = cowcatcher(c.o, this.x, this.z, pvx, pvz);
          if (v) {
            const dvx = v[0] - this.vx, dvz = v[1] - this.vz; this.vx = v[0]; this.vz = v[1];
            if (!b.tumbling && this.state === 'alive') {
              b.kick(dvx, dvz, this.psi, this.grounded);
              if (v[2] > PLOW_LIFT_MIN && this.grounded) { this.grounded = false; this.vy = v[2]; this.airTicks = 0; this.airStartY = this.y; b.takeOff(); if (this.drifting) this._endDrift(false); }
            }
          }
        }
        if (this.drifting && closing > 8) this._endDrift(false); continue; }
      if (closing <= 0) continue;
      if (closing > 3.5) this.events.push('bump');
      if (this.drifting && closing > 8) this._endDrift(false);
      if (closing > KB.rideUpSpeed && this.car.mass <= c.o.mass && this.grounded) {
        this.grounded = false; this.vy = Math.min(KB.rideUpMax, KB.rideUpGain * (closing - KB.rideUpSpeed)); this.airTicks = 0; this.airStartY = this.y; b.takeOff();
      }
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
    if (boost && tier > 0) {
      this._boost(K.driftBoostSeconds[tier - 1], K.driftBoostStrength[tier - 1]);
      if (tier === 3) this.ramTicks = Math.max(this.ramTicks, ticksOf(K.driftBoostSeconds[2]));
      this.events.push('boost');
    }
  }

  _zoneGrip() {
    let f = 1;
    if (this.grounded) for (const r of this.rinks) if (Math.abs(this.y - r.y) < 1) { const dx = this.x - r.x, dz = this.z - r.z; if (dx * dx + dz * dz < RINK_RADIUS * RINK_RADIUS) f = Math.min(f, 0.25); }
    return f;
  }

  _step(dt) {
    if (this.leadTicks > 0) this.leadTicks--;
    const m = this.m, grem = this.state === 'gremlin', car = grem ? GREMLIN : this.car;
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi), rx = -fz, rz = fx;
    let vf = this.vx * fx + this.vz * fz;
    const vl = this.vx * rx + this.vz * rz;
    const yRef = this.grounded ? this.y + STEP_UP : this.y + 0.3;
    const vx0 = this.vx, vz0 = this.vz, vyG0 = this.vyG, wasGrounded = this.grounded;
    const g = m.groundAt(this.x, this.z, yRef, this.dyn);
    const surf = this.grounded && g.has ? m.surfaceAt(this.x, this.z, g.y, g) : this.surface;
    this.surface = surf;
    const ign = car.ignore;
    let capMul = surfaceCap(surf), gripS = surfaceGrip(surf);
    if (surf === SURF.snow || surf === SURF.deepSnow) { capMul = 1 - (1 - capMul) * (1 - ign); gripS = 1 - (1 - gripS) * (1 - 0.5 * ign); }
    if (surf === SURF.mud || surf === SURF.slush || surf === SURF.jelly || surf === SURF.trail) { capMul = 1 - (1 - capMul) * (1 - 0.5 * ign); gripS = 1 - (1 - gripS) * (1 - 0.25 * ign); }
    if (surf === SURF.ice || surf === SURF.icing || surf === SURF.oil) gripS *= car.iceGrip ?? 1;
    gripS *= this._zoneGrip();
    if (this.shakeTicks > 0) gripS *= P.shakeGrip;
    if (this.stickyTicks > 0) capMul *= 0.55;
    if (surf === SURF.boost && this.grounded && this.boostTicks < 20) this._boost(0.9, 0.8);
    const boosting = this.boostTicks > 0 || this.dashTicks > 0;
    const boostStr = this.dashTicks > 0 ? Math.max(this.boostStr, 0.9) : this.boostStr;
    const topBase = (grem ? P.gremlinTop : car.top) * capMul * (boosting ? 1 + K.boostTopFactor * boostStr : 1);
    const topNow = topBase * (this.stripTicks > 0 ? this.stripMult : 1);
    const acc = this.accel, br = this.brake;
    const gt = this.shakeTicks > 0 ? P.gravity * P.shakeGravity : P.gravity;
    // gravity along a ramp or the spiral (as Jingle Rally's road slope): uphill slows, downhill speeds up
    let pull = 0;
    if (this.grounded && g.has && g.kind !== 0) { const [gx, gz] = m.gradeAt(g, this.x, this.z); pull = gt * SLOPE_PULL * (gx * fx + gz * fz); }

    if (this.grounded) {
      if (this.drifting) this._driftStep(car, dt, gripS, topNow, topBase, acc, boosting, boostStr, pull);
      else {
        if (acc || boosting) {
          const r = Math.min(1, Math.max(0, vf / topNow));
          const a = vf < 0 ? car.acc * 1.2 : (car.acc + (boosting ? K.boostAccel * boostStr : 0)) * (1 - r * r);
          vf += Math.max(0, a) * dt;
        } else if (br) {
          if (vf > 0.5) vf = Math.max(0, vf - P.brakeDecel * dt);
          else vf = Math.max(vf - P.reverseAccel * dt, -P.reverseMax);
        } else if (vf !== 0) {
          const c = (1.8 + 0.0025 * vf * vf) * dt;
          vf = Math.abs(vf) <= c ? 0 : vf - Math.sign(vf) * c;
        }
        // (a kart at rest does not roll away)
        if (pull !== 0) vf -= pull * dt * Math.min(1, Math.max(0, Math.abs(vf) / 2 + (acc ? 1 : 0)));
        if (vf > topNow) vf -= (vf - topNow) * Math.min(1, 2.4 * dt);
        vf = stripStepSpeed(this, vf, topBase, dt);
        const ramp = Math.min(1, Math.max(0, Math.abs(vf) / 5));
        const aGrip = gripS * K.tyreGrip * car.grip;
        let yawMax = Math.min(car.yaw * ramp, TURN_GRIP * aGrip / Math.max(Math.abs(vf), 5));
        yawMax = Math.max(yawMax, 0.3 * car.yaw * ramp);
        const target = this.turnTicks > 0 ? Math.PI / 0.4 : this.spinTicks > 0 ? this.spinRate : this.steer * yawMax * (vf < -0.5 ? -1 : 1);
        this.om += (target - this.om) * Math.min(1, P.yawResponse * dt);
        this.psi += this.om * dt;
        const nfx = Math.sin(this.psi), nfz = -Math.cos(this.psi), nrx = -nfz, nrz = nfx;
        const wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;
        let nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
        const maxD = cornerGrip(aGrip, gripS, this.spinTicks > 0 || this.turnTicks > 0 ? 0 : this.om * vf) * dt;
        const dl = Math.min(maxD, Math.max(-maxD, -nvl));
        nvl += dl;
        nvf -= Math.sign(nvf) * Math.min(Math.abs(nvf), cornerScrub(Math.abs(dl), aGrip * dt));
        this.vx = nfx * nvf + nrx * nvl; this.vz = nfz * nvf + nrz * nvl;
      }
      if (surf === SURF.deepSnow) { const dr = 1 - 0.4 * dt; this.vx *= dr; this.vz *= dr; }
      else { const sd = surfaceDrag(surf); if (sd > 0) { const dr = 1 - sd * (1 - 0.5 * ign) * dt; this.vx *= dr; this.vz *= dr; } }
      if (this.shakeTicks > 0) this._pull(dt);
    } else {
      const target = this.steer * 0.55 * car.yaw;
      this.om += (target - this.om) * Math.min(1, 3 * dt);
      this.psi += this.om * dt;
      const ad = 1 - 0.08 * dt; this.vx *= ad; this.vz *= ad;
      if (this.shakeTicks > 0) this._pull(dt * 0.5);
    }
    // yaw from kart contacts (the tyres take it out)
    if (!grem) this.psi += this.body.yawStep(dt, gripS * K.tyreGrip * car.grip, this.grounded);

    // move: a step or a slope too steep to drive up is a wall (never lifted onto it), then the glass rim (the solids, the raised ground and the
    // landmarks are scenery bodies in _collide)
    const ox = this.x, oz = this.z;
    this.x += this.vx * dt; this.z += this.vz * dt;
    if (m.blocks(ox, oz, this.y, this.x, this.z, this.grounded, this.dyn)) this._wallStop(ox, oz);
    this._solidsAndRim();

    // ground, take-off, landing
    const g2 = m.groundAt(this.x, this.z, this.grounded ? this.y + STEP_UP : this.y + LAND_REACH, this.dyn);
    if (this.grounded) {
      if (g2.has) {
        const predicted = this.y + this.vyG * dt - 0.5 * gt * dt * dt;
        if (g2.y < predicted - 0.04 && g2.y < this.y - DROP_OFF) {
          this.grounded = false; this.vy = this.vyG; this.y = predicted; this.airTicks = 0; this.airStartY = this.y;
          if (this.drifting) this._endDrift(false);
        } else { this.vyG = (g2.y - this.y) / dt; this.y = g2.y; }
      } else { this.grounded = false; this.vy = this.vyG; this.airTicks = 0; this.airStartY = this.y; if (this.drifting) this._endDrift(false); }
    }
    if (!this.grounded) {
      this.vy -= gt * dt; this.y += this.vy * dt; this.airTicks++;
      if (g2.has && this.y <= g2.y && this.vy <= 0.5) this._land(g2.y);
      else if (this.y < m.minY - 7) { this.state = 'lost'; this.drifting = false; this.boostTicks = 0; this.stripMult = 1; this.stripTicks = 0; this.events.push('fell'); return; }
    }
    if (this.state === 'lost') return;      // landed badly (a roll-over: the server's)
    this._applyElements(dt);
    if (!grem) this._bodyStep(wasGrounded, vx0, vz0, vyG0, dt);
  }

  /** JinglePop.LeadAround: a kart pressed against something solid (normal nx, nz) on the gas turns its nose along it, to the side it is steered to,
   *  else the side the nose already points to; at no speed it could not steer out. */
  _leadAround(nx, nz) {
    if (this.state !== 'alive' || !this.grounded || !this.accel || this.brake || this.spinTicks > 0 || this.turnTicks > 0 || this.vx * this.vx + this.vz * this.vz > LEAD.speed * LEAD.speed) return;
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
    if (fx * nx + fz * nz > -0.03) return;
    const ax = nz, az = -nx, side = fx * ax + fz * az;       // (ax, az): to the kart's right when it faces the wall
    if (Math.abs(this.steer) > 0.15) this.leadSide = Math.sign(this.steer);
    else if (this.leadTicks === 0) this.leadSide = side < -0.05 ? -1 : 1;
    this.leadTicks = LEAD.ticks;
    const da = wrapAngle(Math.atan2(ax * this.leadSide, -az * this.leadSide) - this.psi);
    this.psi += Math.min(LEAD.step, Math.max(-LEAD.step, da));
  }

  /** JinglePop.WallStop: the move from (ox, oz) ran into a step or a slope too steep to drive up; the kart stays below it, slides along it if it can,
   *  the speed into it bounces back a little and the speed along it is scrubbed. */
  _wallStop(ox, oz) {
    const m = this.m, mx = this.x - ox, mz = this.z - oz;
    let nx = 0, nz = 0;
    for (let d = 0; d < WALL.probes; d++) {
      const a = Math.PI * 2 * d / WALL.probes, sx = Math.sin(a), sz = -Math.cos(a);
      if (m.blocks(ox, oz, this.y, ox + sx * WALL.probe, oz + sz * WALL.probe, this.grounded, this.dyn)) { nx -= sx; nz -= sz; }
    }
    let l = Math.sqrt(nx * nx + nz * nz);
    if (l < 1e-3) { nx = -mx; nz = -mz; l = Math.sqrt(nx * nx + nz * nz); }
    if (l < 1e-6) { this.x = ox; this.z = oz; return; }
    nx /= l; nz /= l;
    this._leadAround(nx, nz);
    this.x = ox; this.z = oz;
    const mn = mx * nx + mz * nz;
    if (mn < 0) {
      const sx = ox + mx - nx * mn, sz = oz + mz - nz * mn;
      if (!m.blocks(ox, oz, this.y, sx, sz, this.grounded, this.dyn)) { this.x = sx; this.z = sz; }
    }
    const vn = this.vx * nx + this.vz * nz;
    if (vn >= 0) return;
    this.vx -= nx * vn * (1 + WALL.bounce); this.vz -= nz * vn * (1 + WALL.bounce);
    const tx = -nz, tz = nx, vt = this.vx * tx + this.vz * tz, loss = Math.min(0.4, 0.02 * -vn + 0.004);
    this.vx -= tx * vt * loss; this.vz -= tz * vt * loss;
    if (this.drifting && -vn > 5) this._endDrift(false);
    if (-vn > 2.5 && this.state === 'alive') this.events.push('bump');
  }

  /** BodyStep of JinglePop.cs: the suspension pose, lips, lift and tipping on the ground; the flying attitude in the air. */
  _bodyStep(wasGrounded, vx0, vz0, vyG0, dt) {
    const b = this.body, sp = Math.hypot(this.vx, this.vz);
    if (this.grounded) {
      const ax = (this.vx - vx0) / dt, az = (this.vz - vz0) / dt, fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
      const r = b.groundStep(this._ground, this.x, this.y, this.z, this.psi, sp, ax * -fz + az * fx, ax * fx + az * fz, dt);
      if (r === 2) this._tumble();
      else if (r === 1) {
        this.grounded = false; this.vy = Math.min(this.vyG, vyG0) + b.hopVy; this.airTicks = 0; this.airStartY = this.y; b.takeOff();
        if (this.drifting) this._endDrift(false);
      }
    } else {
      if (wasGrounded) b.takeOff();
      b.airStep(this._ground, this.x, this.y, this.z, this.psi, sp, this.vy, dt, true);
    }
  }

  /** The kart rolls over: the server owns it until it is back on its wheels (view `tb`). */
  _tumble() { this.state = 'lost'; this.drifting = false; this.driftCharge = 0; this.driftTier = 0; this.events.push('flip'); }

  _pull(dt) {
    const l = Math.hypot(this.x, this.z);
    if (l < 4) return;
    this.vx -= this.x / l * P.shakePull * dt; this.vz -= this.z / l * P.shakePull * dt;
  }

  _driftStep(car, dt, gripS, topNow, topBase, acc, boosting, boostStr, pull = 0) {
    let v = Math.hypot(this.vx, this.vz);
    let psiV = v > 1 ? Math.atan2(this.vx, -this.vz) : this.psi;
    const dir = this.driftDir, sIn = this.steer * dir, kf = 0.75 + 0.45 * sIn;
    const aDrift = (0.5 + 0.5 * gripS) * K.tyreGrip * car.grip;
    const wv = dir * kf * Math.min(1.35 * aDrift / Math.max(v, 6), car.yaw * 1.1);
    psiV += wv * dt;
    const beta = dir * (0.28 + 0.26 * (0.5 + 0.5 * sIn)), oldPsi = this.psi;
    this.psi += wrapAngle(psiV + beta - this.psi) * Math.min(1, 9 * dt);
    this.om = wrapAngle(this.psi - oldPsi) / dt;
    const topD = topNow * 0.97;
    if (acc || boosting) { const r = Math.min(1, Math.max(0, v / topD)); v += Math.max(0, (car.acc + (boosting ? K.boostAccel * boostStr : 0)) * 0.8 * (1 - r * r)) * dt; }
    v -= 1.2 * dt + pull * dt;
    if (v > topD) v -= (v - topD) * Math.min(1, 2.4 * dt);
    v = stripStepSpeed(this, v, topBase, dt);
    v = Math.max(v, 0);
    this.vx = Math.sin(psiV) * v; this.vz = -Math.cos(psiV) * v;
  }

  _land(gy) {
    const impact = -this.vy, airS = this.airTicks * DT / 2;
    this.y = gy; this.grounded = true; this.vy = 0; this.vyG = 0;
    if (airS > 0.3) {
      this.events.push('jump');
      if (impact > 18) { this.events.push('landHard'); const lose = Math.min(0.3, Math.max(0, (impact - 18) * 0.02)); this.vx *= 1 - lose; this.vz *= 1 - lose; }
      else if (airS > 0.45 && this.brake) { this._boost(0.7, 0.5); this.events.push('boost'); }
      this.events.push('land');
    }
    this.airTicks = 0;
    if (this.state === 'alive' && this.body.land(this._ground, this.x, this.y, this.z, this.psi, Math.max(0, impact))) this._tumble();
  }

  // ---------------- walls: solids and the glass rim ----------------
  /** JinglePop.Rim: the glass rim (the solids are scenery bodies in _collide). */
  _solidsAndRim() {
    const m = this.m, r = this.state === 'gremlin' ? P.gremlinRadius : P.kartRadius;
    if (m.rim.kind === 'wall' && this.y < 3.5) {
      const rim = m.rimRadius - r, l2 = this.x * this.x + this.z * this.z;
      if (l2 > rim * rim) {
        const l = Math.sqrt(l2), nx = -this.x / l, nz = -this.z / l;
        this.x = -nx * rim; this.z = -nz * rim;
        this._leadAround(nx, nz);
        const vn = this.vx * nx + this.vz * nz;
        if (vn < 0) {
          this.vx -= nx * vn * 1.15; this.vz -= nz * vn * 1.15;
          const tx = -nz, tz = nx, vt = this.vx * tx + this.vz * tz, loss = Math.min(0.4, 0.02 * -vn + 0.004);
          this.vx -= tx * vt * loss; this.vz -= tz * vt * loss;
          if (-vn > 5 && this.drifting) this._endDrift(false);
        }
      }
    }
  }

  // ---------------- hits (the part the phone can decide alone: hazards) ----------------
  _hit() {
    if (this.state !== 'alive' || this.balloons <= 0) return false;
    if (this.ghostTicks > 0 || this.invuln > 0) return false;
    if (this.shieldTicks > 0) { this.shieldTicks = 0; this.invuln = Math.max(this.invuln, 20); return false; }
    this.balloons--; this.invuln = P.invulnTicks;
    this.spinTicks = Math.max(this.spinTicks, P.popSpinTicks); this.spinRate = this.om >= 0 ? 9 : -9;
    if (this.drifting) this._endDrift(false);
    if (this.balloons <= 0) { this.state = 'lost'; }
    return true;
  }
  _hazardHit() {
    if (!this._hit()) { this.hazardCd = 20; return false; }
    this.hazardCd = 75; this.vx *= 0.55; this.vz *= 0.55; this.boostTicks = 0; this.boostStr = 0;
    this.events.push('hazard');
    return true;
  }

  // ---------------- elements ----------------
  _applyElements(dt) {
    const els = this.m.elements, t = this.clock * DT, alive = this.state === 'alive';
    if (this.state !== 'alive' && this.state !== 'gremlin') return;
    for (let n = 0; n < els.length; n++) {
      const e = els[n], d = e.data;
      if (e.reach > 0) { const rx = this.x - e.x, rz = this.z - e.z; if (rx * rx + rz * rz > e.reach * e.reach) continue; }
      switch (e.code) {
        case PE.conveyor:
          if (this.grounded && Math.abs(this.y - e.y) < 1 && contains(d, this.x, this.z)) {
            const fx = Math.sin(d.heading), fz = -Math.cos(d.heading), sp = e.speed, cr = e.cross;
            this.x += (fx * sp + Math.cos(d.heading) * cr) * dt; this.z += (fz * sp + Math.sin(d.heading) * cr) * dt;
          }
          break;
        case PE.disc:
          if (this.grounded && Math.abs(this.y - e.y) < 1.2 && inCircle(e, this.x, this.z, e.radius)) {
            const [dvx, dvz] = discVelocity(e, this.x, this.z);
            this.x += dvx * dt; this.z += dvz * dt; this.psi += e.omega * dt;
          }
          break;
        case PE.pad:
          if (this.grounded && this.padCd === 0 && Math.abs(this.y - e.y) < 1 && contains(d, this.x, this.z)) {
            const push = d.values.push ?? 0;
            this.grounded = false; this.vy = e.vy; this.y += 0.05; this.airTicks = 0; this.airStartY = this.y; this.padCd = 40;
            if (push > 0) { this.vx = Math.sin(d.heading) * push; this.vz = -Math.cos(d.heading) * push; this.psi = d.heading; }
            if (this.drifting) this._endDrift(false);
            const bs = d.values.boost ?? 0; if (bs > 0) this._boost(d.values.boostSec ?? 0.6, bs);
            this.events.push('pad');
          }
          break;
        case PE.drum:
          if (this.grounded && this.padCd === 0 && Math.abs(this.y - e.y) < 1 && inCircle(e, this.x, this.z, d.r)) {
            this.grounded = false; this.vy = d.values.vy ?? 14; this.y += 0.05; this.airTicks = 0; this.airStartY = this.y; this.padCd = 30;
            if (this.drifting) this._endDrift(false);
            this.events.push('drum');
          }
          break;
        case PE.boost:
        case PE.slow:
          if (this.grounded && Math.abs(this.y - e.y) < 1.2 && contains(d, this.x, this.z)) {
            if (stripDirMatches(e.dir, this.vx, this.vz, Math.sin(d.heading), -Math.cos(d.heading)) && stripTouch(this, e.mult)) { this.stripCd = STRIP.eventCd; this.events.push('strip'); }
          }
          break;
        default: break;
      }
      if (!alive) continue;
      const above = this.y - e.y;
      switch (e.code) {
        case PE.blade: case PE.arm:
          if (this.hazardCd === 0 && above < e.clear && above > -1.5 && Math.abs(this.x - e.x) < e.length + 2 && Math.abs(this.z - e.z) < e.length + 2 && armHitsOf(e, t, this.x, this.z)) this._hazardHit();
          break;
        case PE.cannon:
          if (this.hazardCd === 0) { const b = ball(e, t); if (b) { const dx = this.x - b.x, dz = this.z - b.z, r = e.radius + P.kartRadius; if (dx * dx + dz * dz < r * r && above < 1.8 && above > -1.5) this._hazardHit(); } }
          break;
        case PE.icicle:
          if (this.hazardCd === 0 && icicleState(e, t)[0] === 2 && above < 3 && above > -3 && inCircle(e, this.x, this.z, e.radius + 0.4)) this._hazardHit();
          break;
        case PE.press:
          if (this.grounded && above < 1 && above > -1 && contains(d, this.x, this.z)) {
            const ps = pressStamping(e, t);
            if (ps.on && this.pressHit[n] !== ps.cycle + 1 && Math.hypot(this.vx, this.vz) < 9) { this.pressHit[n] = ps.cycle + 1; this._hazardHit(); this.vx *= 0.2; this.vz *= 0.2; }
          }
          break;
        case PE.gift:
          if ((this.giftReady[n] || 0) <= this.clock && above < 1.8 && above > -1.5 && inCircle(e, this.x, this.z, d.r + P.kartRadius * 0.6)) this._gift(e, n);
          break;
        default: break;
      }
    }
  }
  _gift(e, n) {
    this.giftReady[n] = this.clock + ticksOf(e.data.values.respawn ?? 12);
    const r = trait(this.seed, this.playerId, (0xA11CE + n * 31 + this.giftCount * 7) >>> 0);
    this.giftCount++;
    const outcome = r < Math.fround(0.4) ? 1 : r < Math.fround(0.7) ? 2 : 3;
    if (outcome === 1) this._boost(1.4, 0.9);
    else if (outcome === 2) { this.spinTicks = ticksOf(0.8); this.spinRate = this.om >= 0 ? 9 : -9; this.vx *= 0.7; this.vz *= 0.7; if (this.drifting) this._endDrift(false); }
    else this.stickyTicks = ticksOf(2.2);
    this.events.push('gift');
  }

  stripCode() { return stripCode(this); }
  syncStrip(st) {
    if (stripCode(this) === st) return;
    if (!st) { this.stripMult = 1; this.stripTicks = 0; return; }
    const want = st === 1 ? 'boostStrip' : 'slowStrip';
    const e = this.m.elements.find((x) => x.kind === want && contains(x.data, this.x, this.z));
    this.stripMult = e ? e.mult : st === 1 ? STRIP.defaultBoost : STRIP.defaultSlow;
    this.stripTicks = (st === 1 ? STRIP.boostGlow : STRIP.slowGlow) + 1;
  }

  /** Own-kart view fields (as the server's `me`), for comparing and for the HUD. */
  view() {
    return { x: this.x, y: this.y, z: this.z, h: this.psi, vx: this.vx, vy: this.vy, vz: this.vz, om: this.om, gr: this.grounded ? 1 : 0,
      dr: this.drifting ? this.driftTier * this.driftDir : 0, bo: this.boostTicks * DT, sf: this.surface, st: stripCode(this), pt: this.body.pitch, rl: this.body.roll, yk: this.body.yk,
      s: this.state === 'lost' ? 3 : this.state === 'gremlin' ? 7 : !this.grounded ? 2 : this.drifting ? 1 : 0 };
  }
}
