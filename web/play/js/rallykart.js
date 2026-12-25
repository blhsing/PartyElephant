// Party Elephant phone page: Jingle Rally kart physics, a JavaScript port of the driving model in JingleRally.cs
// (ReadInput drift decisions, StepDriving, DriftStep, WallCollide, Land) and RallyCars.cs, so the phone can run its own
// kart ahead of the 20 to 30 Hz server view (KART_BROADCAST_PLAN 1.6). No DOM: runs under node for the parity test
// (web/test/rally-test.mjs compares it with the C# sim's own-kart view, vectors from tools/rally-phone).
// Pieces (main loop, shortcut roads), height-aware projection, slopes, banks, tricks, ceilings, the timed ground and the elements
// (pads, rings, belts, discs, platforms, blades, arms, cannons, icicles, speed strips, critters) are ported; they read the clock (`clock`, server ticks).
// Not predicted (the server decides, the phone snaps or blends to it): gift box surprises, falls, the elf's carry, items. Constants below are copies of the C# ones: change both.
import { touching, TAKE_COOLDOWN } from './santa.js';
import { surfaceGrip, surfaceCap, surfaceDrag, wrapAngle, SURF, VERGE, MOUTH_LENGTH, OBSTACLE_BELOW, ROCK_BELOW, ROCK_CORNER, ROCK_PASSES, ROCK_BORE_REACH } from './rallytrack.js';
import { KartBody, shapeFor, collideOwn, KB, bodyKart, bodyCircle, bodyKinematic, manifold } from './kartbody.js';
import { inZone, inCircle, discVelocity, platformCentre, platformVelocity, armAngle, armRadius, armLength, armRate, ball, icicleState, stripDirMatches, stripStepSpeed, stripTouch, stripCode, STRIP } from './rallyelements.js';
import { critterBodies, critterBeings, inSnow, HARM, CRIT_HIT, STANDING } from './rallycritters.js';
/** RallyLooseProps.Bounce of a log or stones, and the mass under which the predictor lets a loose prop fly off (JingleRally.Props.cs). */
const LOOSE_BOUNCE = 0.12, LOOSE_LIGHT = 0.6;

export const HZ = 60;
export const DT = 1 / HZ;
/** JingleRally.StepUp (change both): the tallest step a kart takes when it changes road piece (a mouth, landing on another piece). */
export const STEP_UP = 0.42;
/** JingleRally.ArmRestitution: a kart leaves an arm at the arm's speed plus this share of its speed into it. */
const ARM_RESTITUTION = 0;

/** JingleRally.BankTurnStep: how fast (rad per contact) a snow bank turns the nose of a kart driven into it. */
const BANK_TURN_STEP = 0.016;
/** JingleRally.TrunkTurnStep, TrunkTurnSpeed: how fast (rad per contact) a trunk turns the nose of a kart pressed against it, and below what speed. */
const TRUNK_TURN_STEP = 0.03, TRUNK_TURN_SPEED = 4, PIN_TICKS = 30;
export const K = {
  gravity: 22, tyreGrip: 18, kartRadius: 0.85, brakeDecel: 24, reverseAccel: 10, reverseMax: 9, yawResponse: 14,
  driftMinSpeed: 10, driftEndSpeed: 7, driftTierSeconds: [0.8, 1.6, 2.6], driftBoostSeconds: [0.55, 1.0, 1.6],
  driftBoostStrength: [0.7, 0.85, 1.0], boostTopFactor: 0.3, boostAccel: 22, slopePull: 0.6, bankGrip: 1.1, trickMin: 0.35, hazardCooldown: 75, giftKartCooldown: 120,
};

// RallyCar stat tables (1..5 -> physics)
const TOP = [22, 24, 26, 28, 30], ACC = [9.5, 11.5, 13.5, 16, 18.5], YAW = [1.9, 2.1, 2.3, 2.5, 2.7], GRIP = [0.84, 0.92, 1, 1.09, 1.18];
const DRIFT = [0.6, 0.8, 1, 1.4, 2.2], IGN = [0, 0.15, 0.3, 0.55, 1], MASS = [0.7, 0.85, 1, 1.25, 1.6];
export const BUMP_RESTITUTION = 0.38;     // KartContact.Restitution (kartbody.js KC)
const at = (t, s) => t[Math.min(5, Math.max(1, s)) - 1];
// accScale, iceScale, topScale, gripScale: RallyCar.RallyAccScale / RallyIceScale / RallyTopScale / RallyGripScale (Rally only)
const mk = (id, sp, ac, ha, we, dr, off, ice = 1, lift = 1, accScale = 1, iceScale = 1, topScale = 1, gripScale = 1) => ({
  id, top: Math.fround(at(TOP, sp) * Math.fround(topScale)), acc: Math.fround(at(ACC, ac) * Math.fround(accScale)), yaw: at(YAW, ha), grip: Math.fround(at(GRIP, ha) * Math.fround(gripScale)), driftRate: at(DRIFT, dr), ignore: at(IGN, off), mass: at(MASS, we), iceGrip: Math.fround(Math.fround(ice) * Math.fround(iceScale)), jumpLift: lift, stats: [sp, ac, ha, we, dr, off], iceBase: ice,
});
/** Index = the `car` field of the phone view. */
export const CARS = [
  mk('dasher', 3, 3, 3, 3, 3, 3), mk('gingersnap', 3, 5, 4, 1, 3, 2, 1, 1, 0.88, 1, 0.98), mk('snowplow', 2, 2, 2, 5, 2, 5, 1, 1, 1.25, 1.3, 1.05, 1.08),
  mk('cometsled', 5, 2, 2, 2, 2, 1, 0.7, 1, 0.85), mk('windup', 2, 4, 5, 2, 5, 2, 1, 1, 1.06, 1, 1.03), mk('bigstocking', 3, 3, 2, 4, 3, 4, 1, 1.15, 1, 1, 1, 1.04),
];
/** The same cars on the plain stat tables (RallyCar.Top, Acc, Grip, IceGrip): what Jingle Pop drives with (popkart.js). The Rally-only
 *  scales above are Jingle Rally's; Pop's server (JinglePop.cs) uses the plain values, so its phone must too. */
export const PLAIN_CARS = CARS.map((c) => ({ ...c, top: at(TOP, c.stats[0]), acc: at(ACC, c.stats[1]), grip: at(GRIP, c.stats[2]), iceGrip: c.iceBase }));

/** SimBase.Trait: a deterministic 0..1 value per (match seed, player id, salt); gift boxes use it for their surprise. */
export function trait(seed, playerId, salt) {
  let h = (Math.imul(seed >>> 0, 0x9E3779B1) ^ Math.imul(playerId >>> 0, 0x85EBCA77) ^ Math.imul(salt >>> 0, 0xC2B2AE3D)) >>> 0;
  h ^= h >>> 16; h = Math.imul(h, 0x7FEB352D) >>> 0; h ^= h >>> 15; h = Math.imul(h, 0x846CA68B) >>> 0; h ^= h >>> 16;
  return Math.fround(((h >>> 0) % 10000) / 10000);
}

const ticksOf = (s) => Math.floor(s * HZ + 1e-6);
const _critBodies = [];                       // scratch for the critter bodies of one element
const _critBeings = [];                       // scratch for the beings of one critter (the standing ones' bodies)

/** JingleRally.CornerGrip / CornerScrub: the tyres follow the nose in a steered turn on ordinary ground (Pop too). */
export const TURN_GRIP = 1.3;
export function cornerGrip(aGrip, gripS, need) { const s = Math.min(1, gripS / 0.55); return Math.min(aGrip * (1 + (TURN_GRIP - 1) * s * s), Math.max(aGrip, Math.abs(need) * 1.05)); }
export const cornerScrub = (lateral, plain) => (plain <= 0 ? 0 : 0.12 * plain * Math.min(1, Math.max(0, (lateral / plain - 0.95) / 0.05)));

export class KartSim {
  constructor(model, car = 0) {
    this.main = model; this.m = model; this.clock = 0;           // clock: server tick of the state (the elements are functions of it)
    this.spinTicks = 0; this.spinRate = 0; this.hazardCd = 0; this.padCd = 0; this.ringCd = 0; this.trickCharge = 0; this.roofBumped = false;
    this.car = CARS[car] || CARS[0]; this.carIndex = car;
    this.body = new KartBody(shapeFor(car));   // pitch, roll and contact yaw (KartBody); a roll-over is the server's
    this._ground = (x, z) => { const tp = this.m.project(x, z, this.seg); return this.m.hasGroundAt(tp, this.clock * DT) ? this.m.groundHeight(tp) : null; };
    this.x = this.y = this.z = this.vx = this.vy = this.vz = this.psi = this.om = 0;
    this.seg = -1; this.tp = null; this.grounded = true; this.vyG = 0; this.airTicks = 0;
    this.state = 'racing';                     // 'racing' | 'lost' (fell: the server owns it until it is back)
    this.drifting = false; this.driftDir = 0; this.driftCharge = 0; this.driftTier = 0;
    this.boostTicks = 0; this.boostStr = 0;
    this.stripMult = 1; this.stripTicks = 0; this.stripCd = 0;   // SpeedStrips.Effect (flat fields: copyFrom must not share an object)
    this.steer = 0; this.accel = false; this.brake = false;
    this.onBank = 0; this.onTrunk = 0;         // substeps left since the last touch of the snow bank / of a trunk (JingleRally.PinTicks)
    this.surface = 0; this.events = [];        // local cues: 'land','boost','fell','bump'
    this.rivals = null;                        // () => [{x,y,z,h,w,vx,vz,car,mass}] the other karts this substep (kart-to-kart contact); null = none
    this.contactMinClosing = 0;                // m/s: slower contacts are left to the server (estimated rivals make them noise)
    this.contactMargin = 0;                    // metres the rivals must overlap before it counts (their positions are estimates)
    this.ghost = false;                        // ghost karts (start, just respawned) pass through the others
    this.loose = null;                         // rallyloose.js LooseProps: the heavy loose props are solid where the server last had them (null = off)
    this.seed = 0; this.playerId = 0;          // the match seed (full view `sd`) and our player id: the gift box surprise is Trait(seed, id, salt)
    this.giftCount = 0; this.giftCd = 0; this.giftReady = {}; this.stickyTicks = 0;   // gifts opened (view `gc`), per-box respawn clock (own opens only), slow-down after a sticky gift
    this.santa = null; this.santaTaken = {}; this.santaNext = 0;   // Santa's gifts on the road (santa.js parseSanta().g, shared), the ids this kart took (clock of the take), no take before this clock
  }

  /** Replaces the whole state with the server's own-kart view (`me`), e.g. the first sample or after a big miss. */
  load(me, tick = null) {
    if (tick != null) this.clock = tick;
    this.m = this.main.pieces[me.rt || 0] || this.main;
    this.x = me.x; this.y = me.y; this.z = me.z; this.psi = me.h; this.vx = me.vx; this.vy = me.vy; this.vz = me.vz; this.om = me.om;
    this.grounded = me.gr !== 0; this.vyG = this.grounded ? 0 : this.vyG; this.surface = me.sf;
    this.carIndex = me.car; this.car = CARS[me.car] || CARS[0];
    this.body.shape = shapeFor(me.car); this.body.load(me.pt || 0, me.rl || 0, me.pv || 0, me.rv || 0, me.yk || 0);
    // the view's drift tier is 0 until the first spark tier: state code 1 (drifting) says whether a drift is on
    const tier = Math.abs(me.dr || 0), isDrift = tier > 0 || me.s === 1;
    if (isDrift) {
      if (!this.drifting) { this.drifting = true; this.driftDir = me.dr > 0 ? 1 : me.dr < 0 ? -1 : (this.steer < 0 ? -1 : 1); this.driftCharge = [0, 0.8, 1.6, 2.6][tier]; this.driftTier = tier; }
      else { if (tier > this.driftTier) { this.driftTier = tier; this.driftCharge = Math.max(this.driftCharge, [0, 0.8, 1.6, 2.6][tier]); } if (me.dr) this.driftDir = me.dr > 0 ? 1 : -1; }
    } else { this.drifting = false; this.driftCharge = 0; this.driftTier = 0; }
    this.boostTicks = ticksOf(me.bo || 0); if (this.boostTicks > 0 && this.boostStr === 0) this.boostStr = 0.85; if (this.boostTicks === 0) this.boostStr = 0;
    if (me.gc != null) this.giftCount = me.gc;
    this.state = (me.s >= 3 && me.s <= 6) || me.tb ? 'lost' : 'racing'; this.lostDrop = false;
    if (this.state !== 'racing') { this.stripMult = 1; this.stripTicks = 0; }
    this.seg = -1; this.tp = this.m.project(this.x, this.z, -1, this.y); this.seg = this.tp.seg;
    if (me.st != null && this.state === 'racing') this.syncStrip(me.st);
  }

  /** Copies the whole state of another kart (same track model). */
  copyFrom(o) {
    const ev = this.events, gr = this.giftReady, st = this.santaTaken, bd = this.body, gf = this._ground;
    Object.assign(this, o); this.body = bd; bd.copyFrom(o.body); this._ground = gf; this.events = ev; ev.length = 0;
    this.giftReady = Object.assign(gr, o.giftReady); for (const k of Object.keys(gr)) if (!(k in o.giftReady)) delete gr[k];
    this.santaTaken = Object.assign(st, o.santaTaken); for (const k of Object.keys(st)) if (!(k in o.santaTaken)) delete st[k];
  }

  /** One 60 Hz tick (two 1/120 s substeps) with the pad: steer -1..1, accel, brake. */
  tick(steer, accel, brake) {
    let s = Number.isFinite(steer) ? Math.min(1, Math.max(-1, steer)) : 0;
    if (Math.abs(s) < 0.02) s = 0;
    this.steer = s; this.accel = !!accel; this.brake = !!brake;
    this.clock++;
    if (this.state !== 'racing') return;
    if (this.boostTicks > 0) { this.boostTicks--; if (this.boostTicks === 0) this.boostStr = 0; }
    if (this.spinTicks > 0) this.spinTicks--;
    if (this.hazardCd > 0) this.hazardCd--;
    if (this.giftCd > 0) this.giftCd--;
    if (this.padCd > 0) this.padCd--;
    if (this.ringCd > 0) this.ringCd--;
    if (this.stickyTicks > 0) this.stickyTicks--;
    if (this.stripTicks > 0) { this.stripTicks--; if (this.stripTicks === 0) this.stripMult = 1; }     // SpeedStrips.Effect.Tick, before the strips are tested
    if (this.stripCd > 0) this.stripCd--;
    if (this.spinTicks > 0) { this.steer = 0; this.accel = false; this.brake = false; }
    const speed = Math.hypot(this.vx, this.vz);
    if (!this.drifting) {
      if (this.accel && this.brake && Math.abs(this.steer) > 0.25 && this.grounded && speed >= K.driftMinSpeed && this.spinTicks === 0) {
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
    if (this.state === 'racing') this._updatePiece();
    if (this.state === 'racing' && this.santa && this.santa.length && this.clock >= this.santaNext) this._santaPickup();
  }

  /** JingleRally.SantaPickups for this kart: a landed gift it drives through gives the gift box boost (after the substeps, as on the server). */
  _santaPickup() {
    const g = touching(this.santa, this.clock, this.x, this.y, this.z, this.santaTaken);
    if (!g) return;
    this.santaTaken[g.id] = this.clock; this.santaNext = this.clock + TAKE_COOLDOWN;
    this._boost(1.4, 0.9);
    this.events.push('santaGift');
  }

  /** Collide of JingleRally.cs for this kart against the others (KartContact through kartbody.js; a rival moves only in the solve's
   *  copy: the server moves it and the next sample shows it). Rivals: {x,y,z,h,w,vx,vz,car,mass}. */
  _collide(list) {
    const near = list.filter((o) => Math.abs(this.y - o.y) <= 1.5);
    if (!near.length) return;
    const b = this.body, w0 = this.om + b.yk;
    const self = { x: this.x, z: this.z, psi: this.psi, vx: this.vx, vz: this.vz, w: w0 };
    const cs = collideOwn(self, b.shape, this.car.mass, near, [], this.contactMinClosing, this.contactMargin);
    if (!cs.length) return;
    const dvx = self.vx - this.vx, dvz = self.vz - this.vz, moved = self.x !== this.x || self.z !== this.z;
    this.x = self.x; this.z = self.z; this.vx = self.vx; this.vz = self.vz;
    this.om = b.addContactYaw(this.om, self.w - w0);
    if (self.jx !== 0 || self.jz !== 0) b.kick(dvx, dvz, this.psi, this.grounded);
    if (moved) { const tp = this.m.project(this.x, this.z, this.seg); this.seg = tp.seg; if (this.grounded || this.y < this.m.groundHeight(tp) + 1.5) this._wall(tp); this._trunks(tp); this._rocks(tp); this._arms(tp, this.clock * DT); this.tp = tp; }
    for (const c of cs) {
      const closing = c.closing;
      if (Math.round(closing * 100) / 100 <= 3.5) continue;
      this.events.push('bump');
      if (this.drifting && closing > 8) this._endDrift(false);
      const o = c.o;
      if (o && closing > KB.rideUpSpeed && this.car.mass <= o.mass && this.grounded) {
        this.grounded = false; this.vy = Math.min(KB.rideUpMax, KB.rideUpGain * (closing - KB.rideUpSpeed)); this.airTicks = 0; this.trickCharge = 0; b.takeOff();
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
    if (boost && tier > 0) { this._boost(K.driftBoostSeconds[tier - 1], K.driftBoostStrength[tier - 1]); this.events.push('boost'); }
  }

  _step(dt) {
    let m = this.m;
    const car = this.car, t = this.clock * DT;
    let tp = m.project(this.x, this.z, this.seg);
    this.seg = tp.seg; this.tp = tp;
    const vx0 = this.vx, vz0 = this.vz, vyG0 = this.vyG, wasGrounded = this.grounded;
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi), rx = -fz, rz = fx;
    let vf = this.vx * fx + this.vz * fz;
    const vl = this.vx * rx + this.vz * rz;

    const surf = this.grounded ? m.surfaceAt(tp) : this.surface;
    this.surface = surf;
    let capMul = surfaceCap(surf), gripS = surfaceGrip(surf);
    if (surf === SURF.snow || surf === SURF.deepSnow) { capMul = 1 - (1 - capMul) * (1 - car.ignore); gripS = 1 - (1 - gripS) * (1 - 0.5 * car.ignore); }
    if (surf === SURF.verge) { capMul = 1 - (1 - capMul) * (1 - 0.5 * car.ignore); gripS = 1 - (1 - gripS) * (1 - 0.25 * car.ignore); }
    if (surf === SURF.mud || surf === SURF.slush || surf === SURF.jelly || surf === SURF.trail) { capMul = 1 - (1 - capMul) * (1 - 0.5 * car.ignore); gripS = 1 - (1 - gripS) * (1 - 0.25 * car.ignore); }
    if (surf === SURF.ice || surf === SURF.icing || surf === SURF.oil) gripS *= car.iceGrip;
    if (surf === SURF.boost && this.grounded && this.boostTicks < 20) {
      if (this.boostTicks === 0) this.events.push('boost');
      this._boost(0.9, 0.8);
    }
    if (this.stickyTicks > 0) capMul *= 0.55;
    const boosting = this.boostTicks > 0;
    const topBase = car.top * capMul * (boosting ? 1 + K.boostTopFactor * this.boostStr : 1);
    const topNow = topBase * (this.stripTicks > 0 ? this.stripMult : 1);
    const stripBoost = this.stripTicks > 0 && this.stripMult > 1 && !this.brake;      // a boost strip pushes without the throttle (not against the brake)
    const acc = this.accel, br = this.brake;
    const slope = this.grounded ? m.roadSlope(tp) : 0;
    const pull = K.gravity * K.slopePull * slope;

    if (this.grounded) {
      if (this.drifting) this._driftStep(car, dt, gripS, topNow, acc, boosting || stripBoost, pull, topBase);
      else {
        if ((acc || boosting || stripBoost) && !(br && !acc)) {     // braking (without the throttle) holds a boost back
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
        // gravity along the road: uphill slows, downhill speeds up (a kart at rest does not roll away)
        if (pull !== 0) vf -= pull * dt * Math.min(1, Math.max(0, Math.abs(vf) / 2 + (acc ? 1 : 0)));
        vf = stripStepSpeed(this, vf, topBase, dt);
        if (vf > topNow) vf -= (vf - topNow) * Math.min(1, (slope < -0.03 ? 1.3 : 2.4) * dt);

        const ramp = Math.min(1, Math.max(0, Math.abs(vf) / 5));
        const aGrip = gripS * K.tyreGrip * car.grip * this._bankFactor(tp);
        let yawMax = Math.min(car.yaw * ramp, TURN_GRIP * aGrip / Math.max(Math.abs(vf), 5));
        yawMax = Math.max(yawMax, 0.3 * car.yaw * ramp);
        const target = this.spinTicks > 0 ? this.spinRate : this.steer * yawMax * (vf < -0.5 ? -1 : 1);
        this.om += (target - this.om) * Math.min(1, K.yawResponse * dt);
        this.psi += this.om * dt;

        const nfx = Math.sin(this.psi), nfz = -Math.cos(this.psi), nrx = -nfz, nrz = nfx;
        const wx = vf * fx + vl * rx, wz = vf * fz + vl * rz;
        let nvf = wx * nfx + wz * nfz, nvl = wx * nrx + wz * nrz;
        const maxD = cornerGrip(aGrip, gripS, this.spinTicks > 0 ? 0 : this.om * vf) * dt;
        const dl = Math.min(maxD, Math.max(-maxD, -nvl));
        nvl += dl;
        nvf -= Math.sign(nvf) * Math.min(Math.abs(nvf), cornerScrub(Math.abs(dl), aGrip * dt));
        this.vx = nfx * nvf + nrx * nvl; this.vz = nfz * nvf + nrz * nvl;
      }
      if (surf === SURF.deepSnow) { const dr = 1 - 0.4 * dt; this.vx *= dr; this.vz *= dr; }
      else if (surf === SURF.verge) { const dr = 1 - VERGE.drag * (1 - 0.5 * car.ignore) * dt; this.vx *= dr; this.vz *= dr; }
      else { const sd = surfaceDrag(surf); if (sd > 0) { const dr = 1 - sd * (1 - 0.5 * car.ignore) * dt; this.vx *= dr; this.vz *= dr; } }
    } else {
      // in the air: a little steering, no grip; holding the brake is a trick
      const target = this.steer * 0.55 * car.yaw;
      this.om += (target - this.om) * Math.min(1, 3 * dt);
      this.psi += this.om * dt;
      const ad = 1 - 0.08 * dt; this.vx *= ad; this.vz *= ad;
      if (br && this.airTicks > 6) this.trickCharge = Math.min(1.5, this.trickCharge + dt);
    }
    // yaw from kart contacts (the tyres take it out)
    this.psi += this.body.yawStep(dt, gripS * K.tyreGrip * car.grip, this.grounded);

    this.x += this.vx * dt; this.z += this.vz * dt;

    let tp2 = m.project(this.x, this.z, this.seg);
    this.seg = tp2.seg;
    if (this.grounded || this.y < m.groundHeight(tp2) + 1.5) this._wall(tp2);
    this._trunks(tp2);
    this._rocks(tp2);
    this._loose(tp2);
    this._arms(tp2, t);

    let hasG = m.hasGroundAt(tp2, t);
    let gy = hasG ? m.groundHeight(tp2) : -Infinity;
    if (this.grounded) {
      if (hasG) {
        const predicted = this.y + this.vyG * dt - 0.5 * K.gravity * dt * dt;
        if (gy < predicted - 0.04 && gy < this.y - 0.02) {
          this.grounded = false; this.vy = this.vyG * car.jumpLift; this.y = predicted; this.airTicks = 0; this.trickCharge = 0;
          if (this.drifting) this._endDrift(false);
        } else { this.vyG = (gy - this.y) / dt; this.y = gy; }
      } else {
        // driven past the land beside the verge: out of bounds, the server picks the kart up and puts it back (JingleRally.OutOfBoundsReset)
        if (m.outOfBounds(tp2) && !this._otherGroundNear(m, t) && !this._anotherPieceBelow(m, t)) { this._fall(true); return; }
        this.grounded = false; this.vy = this.vyG * car.jumpLift; this.airTicks = 0; this.trickCharge = 0;
        if (this.drifting) this._endDrift(false);
      }
    }
    if (!this.grounded) {
      this.vy -= K.gravity * dt; this.y += this.vy * dt; this.airTicks++;
      let landed = false, groundBelow = false;
      if (hasG && this.y <= gy && this.vy <= 0.5) {
        if (this.y >= gy - 1.2) { this._land(m, tp2, gy); landed = true; }
        else if (!(groundBelow = this._anotherPieceBelow(m, t))) { this._fall(); return; }
      }
      if (!landed && this.vy <= 0.5) {
        const o = this._tryLandOther(m, t);
        if (o) { m = o.p; tp2 = o.tp; this._land(m, tp2, o.gy); gy = o.gy; hasG = true; landed = true; }
        else groundBelow = groundBelow || this._lastBelow;
      }
      if (!landed) {
        // came down beyond the land beside the verge: out of bounds
        if (!hasG && this.vy <= 0 && !groundBelow && m.outOfBounds(tp2) && this.y <= m.groundHeight(tp2) && !this._anotherPieceBelow(m, t)) { this._fall(true); return; }
        if ((this.y < m.baseHeight(tp2) - 5 && !groundBelow && !this._anotherPieceBelow(m, t)) || this.airTicks > 6 * HZ) { this._fall(); return; }
      }
      // tunnel roof: a jump under a ceiling bumps the roof
      const roof = m.ceilingAt(tp2);
      if (roof > 0 && !landed) {
        const baseY = hasG ? gy : m.baseHeight(tp2), lim = baseY + roof - 1.3;
        if (this.y > lim) {
          this.y = lim;
          if (this.vy > 0) { this.vy = -0.25 * this.vy; if (!this.roofBumped) { this.roofBumped = true; this.events.push('roof'); } }
        }
      }
    }
    this.tp = tp2;
    if (this.state !== 'racing') return;      // landed badly (a roll-over: the server's)
    const ex = this.x, ez = this.z;
    this._applyElements(m, tp2, dt, t);
    // a conveyor (or a disc, a platform) carries the kart after the collisions: it may not carry it into the tunnel rock
    const rock = this.m.pieces[0].rock;
    if ((this.x !== ex || this.z !== ez) && rock && rock.near(this.x, this.z).length) {
      const tp3 = m.project(this.x, this.z, this.seg), cx = this.x, cz = this.z;
      this._rocks(tp3);
      if (this.x !== cx || this.z !== cz) { this.seg = tp3.seg; this.tp = tp3; }
    }
    this._bodyStep(wasGrounded, vx0, vz0, vyG0, dt);
  }

  /** BodyStep of JingleRally.cs: the suspension pose, lips, lift and tipping on the ground; the flying attitude in the air. */
  _bodyStep(wasGrounded, vx0, vz0, vyG0, dt) {
    const b = this.body, sp = Math.hypot(this.vx, this.vz);
    if (this.grounded) {
      const ax = (this.vx - vx0) / dt, az = (this.vz - vz0) / dt, fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
      const r = b.groundStep(this._ground, this.x, this.y, this.z, this.psi, sp, ax * -fz + az * fx, ax * fx + az * fz, dt);
      if (r === 2) this._tumble();
      else if (r === 1) {
        this.grounded = false; this.vy = Math.min(this.vyG, vyG0) + b.hopVy; this.airTicks = 0; this.trickCharge = 0; b.takeOff();
        if (this.drifting) this._endDrift(false);
      }
    } else {
      if (wasGrounded) b.takeOff();
      b.airStep(this._ground, this.x, this.y, this.z, this.psi, sp, this.vy, dt, true);
    }
  }

  /** The kart rolls over: the server owns it until it is back on its wheels (view `tb`). */
  _tumble() { this.state = 'lost'; this.lostDrop = false; this.drifting = false; this.driftCharge = 0; this.driftTier = 0; this.events.push('flip'); }

  /** Banked bends matter a little: turning into a road that rises on the outside gives more lateral grip. */
  _bankFactor(tp) {
    if (Math.abs(this.steer) < 0.1 && Math.abs(this.om) < 0.2) return 1;
    const turn = Math.abs(this.steer) >= 0.1 ? Math.sign(this.steer) : Math.sign(this.om);
    return 1 + Math.min(0.25, Math.max(-0.2, -turn * tp.bank * K.bankGrip));
  }

  // ---- road pieces ----
  _anotherPieceBelow(cur, t) {
    const pcs = this.main.pieces;
    if (pcs.length < 2) return false;
    for (const p of pcs) {
      if (p === cur) continue;
      const tp = p.project(this.x, this.z, -1, this.y);
      if (tp.dist > p.maxVerge + 2 || !p.hasGroundAt(tp, t)) continue;
      if (p.groundHeight(tp) < this.y) return true;
    }
    return false;
  }

  /** JingleRally.OtherGroundNear: another road piece has ground under the kart at about its height (leaving one piece's ground beside another's drives on). */
  _otherGroundNear(cur, t) {
    const pcs = this.main.pieces;
    if (pcs.length < 2) return false;
    for (const p of pcs) {
      if (p === cur) continue;
      const tp = p.project(this.x, this.z, -1, this.y);
      if (tp.dist > p.maxVerge + 2 || !p.hasGroundAt(tp, t)) continue;
      if (Math.abs(p.groundHeight(tp) - this.y) <= STEP_UP + 0.3) return true;
    }
    return false;
  }

  /** A kart in the air may come down on another piece of the road: a shortcut, the main road, the road below. */
  _tryLandOther(cur, t) {
    this._lastBelow = false;
    const pcs = this.main.pieces;
    if (pcs.length < 2) return null;
    for (const p of pcs) {
      if (p === cur) continue;
      const tpo = p.project(this.x, this.z, -1, this.y);
      if (tpo.dist > p.maxVerge + 2 || !p.hasGroundAt(tpo, t)) continue;
      const g = p.groundHeight(tpo);
      if (g < this.y) this._lastBelow = true;
      if (this.y <= g && this.y >= g - STEP_UP && this.vy <= 0.5) { this._switchPiece(p, tpo); return { p, tp: tpo, gy: g }; }
    }
    return null;
  }

  _switchPiece(to, tp) { this.m = to; this.seg = tp.seg; this.tp = tp; this.body.groundChanged(); this.events.push('route'); }

  /** UpdatePiece of JingleRally: a kart changes road only in the mouths of a fork or rejoin. */
  _updatePiece() {
    const pcs = this.main.pieces;
    if (pcs.length < 2 || !this.grounded) return;
    const cur = this.m, tpc = cur.project(this.x, this.z, this.seg), sMaster = cur.masterS(tpc.s);
    if (Math.abs(tpc.d) > tpc.half && this._ontoHigherPiece(cur, tpc)) return;
    if (cur === this.main) {
      for (let r = 1; r < pcs.length; r++) {
        const p = pcs[r];
        if (sMaster < p.fromS - 8 || sMaster > p.fromS + MOUTH_LENGTH) continue;
        if (this._consider(tpc, p)) return;
      }
    } else {
      if (tpc.s >= cur.length - 1.2) { this._switchPiece(this.main, this.main.project(this.x, this.z, -1, this.y)); return; }
      if (tpc.s <= MOUTH_LENGTH || tpc.s >= cur.length - MOUTH_LENGTH) this._consider(tpc, this.main);
    }
  }

  /** JingleRally.OntoHigherPiece: a kart on the verge of its piece that is on another piece's road lying a little higher (within a step)
   *  drives on that road (it switches piece instead of sinking under the other road's deck). */
  _ontoHigherPiece(cur, tpc) {
    const t = this.clock * DT;
    if (!cur.hasGroundAt(tpc, t)) return false;
    const gc = cur.groundHeight(tpc);
    for (const p of this.main.pieces) {
      if (p === cur) continue;
      const tpo = p.project(this.x, this.z, -1, this.y);
      if (Math.abs(tpo.d) > tpo.half || tpo.dist > p.maxVerge || !p.hasGroundAt(tpo, t)) continue;
      const g = p.groundHeight(tpo);
      if (g <= gc + 0.03 || g > this.y + STEP_UP) continue;
      this._switchPiece(p, tpo);
      return true;
    }
    return false;
  }

  _consider(tpc, other) {
    const t = this.clock * DT, tpo = other.project(this.x, this.z, -1, this.y);
    if (Math.abs(tpo.d) > tpo.half || !other.hasGroundAt(tpo, t)) return false;
    if (Math.abs(other.groundHeight(tpo) - this.y) > STEP_UP) return false;     // a step too tall to drive onto: stay on this road
    const nCur = Math.abs(tpc.d) / Math.max(tpc.half, 0.1), nOther = Math.abs(tpo.d) / Math.max(tpo.half, 0.1);
    if (!(nCur > 1 || nOther + 0.25 < nCur)) return false;
    // in a shortcut's entry mouth with level decks side by side, a kart still heading along the shortcut stays on it until it leaves its road
    if (this.m !== this.main && other === this.main && tpc.s <= MOUTH_LENGTH && nCur <= 1) {
      const fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
      if (fx * tpc.tx + fz * tpc.tz > fx * tpo.tx + fz * tpo.tz) return false;
    }
    this._switchPiece(other, tpo);
    return true;
  }

  // ---- elements ----
  _applyElements(m, tp, dt, t) {
    const els = m.elements;
    if (!els.length || this.state !== 'racing') return;
    const hasG = m.hasGroundAt(tp, t), gy = hasG ? m.groundHeight(tp) : this.y, above = this.y - gy;
    for (let n = 0; n < els.length; n++) {
      const e = els[n];
      if (Math.abs(tp.s - e.smid) > e.reach) continue;
      switch (e.kind) {
        case 'launchPad':
          if (this.grounded && this.padCd === 0 && inZone(e, tp.s, tp.d, tp.half)) {
            this.grounded = false; this.vy = e.vy; this.y += 0.05; this.airTicks = 0; this.trickCharge = 0; this.padCd = 40;
            if (this.drifting) this._endDrift(false);
            this._boost(e.seconds, e.strength); this.events.push('pad');
          }
          break;
        case 'boostRing':
          if (this.ringCd === 0 && Math.abs(tp.s - e.s0) < 2.6) {
            const dl = tp.d - e.latMid * tp.half, dh = above - e.height;
            if (dl * dl + dh * dh <= e.radius * e.radius) { this.ringCd = 40; this._boost(e.seconds, e.strength); this.events.push('ring'); }
          }
          break;
        case 'conveyor':
          if (this.grounded && inZone(e, tp.s, tp.d, tp.half)) { this.x += (tp.tx * e.speed + tp.nx * e.cross) * dt; this.z += (tp.tz * e.speed + tp.nz * e.cross) * dt; }
          break;
        case 'rotatingDisc':
          if (this.grounded && inCircle(e, this.x, this.z, e.radius)) { const [dvx, dvz] = discVelocity(e, this.x, this.z); this.x += dvx * dt; this.z += dvz * dt; }
          break;
        case 'movingPlatform':
          if (this.grounded && hasG && tp.s >= e.s0 && tp.s <= e.s1 && Math.abs(tp.s - platformCentre(e, t)) <= e.length * 0.5) {
            const v = platformVelocity(e, t); this.x += tp.tx * v * dt; this.z += tp.tz * v * dt;
          }
          break;
        case 'snowballCannon': {
          const b = this.hazardCd === 0 ? ball(e, t) : null;
          if (b) { const dx = this.x - b.x, dz = this.z - b.z, r = e.radius + K.kartRadius; if (dx * dx + dz * dz < r * r && above < 1.8) this._hit(e); }
          break;
        }
        case 'icicle':
          if (this.hazardCd === 0 && icicleState(e, t)[0] === 2 && above < 3 && inCircle(e, this.x, this.z, e.radius + 0.4)) this._hit(e);
          break;
        case 'boostStrip':
        case 'slowStrip':
          if (this.grounded && inZone(e, tp.s, tp.d, tp.half) && stripDirMatches(e.dir, this.vx, this.vz, tp.tx, tp.tz) && stripTouch(this, e.mult)) {
            this.stripCd = STRIP.eventCd; this.events.push('strip');
          }
          break;
        case 'giftBox':
          if ((this.giftReady[e.index] || 0) <= this.clock && this.giftCd === 0 && above < 1.8 && inCircle(e, this.x, this.z, e.radius + K.kartRadius * 0.6)) this._gift(e);
          break;
        default:
          if (e.critter) this._critterTouch(e, tp, t, above);
          break;
      }
    }
  }

  /** OpenGift: the surprise is seeded by (match seed, our id, box, how many gifts we opened): 40 % boost, 30 % spin out, 30 % sticky tape. */
  _gift(e) {
    this.giftReady[e.index] = this.clock + ticksOf(e.respawn);
    this.giftCd = K.giftKartCooldown;                       // JingleRally.GiftKartCooldownTicks: no other gift for 2 s
    const r = trait(this.seed, this.playerId, (0xA11CE + e.index * 31 + this.giftCount * 7) >>> 0);
    this.giftCount++;
    const outcome = r < Math.fround(0.4) ? 1 : r < Math.fround(0.7) ? 2 : 3;
    if (outcome === 1) this._boost(1.4, 0.9);
    else if (outcome === 2) { this.spinTicks = ticksOf(0.8); this.spinRate = this.om >= 0 ? 9 : -9; this.vx *= 0.7; this.vz *= 0.7; if (this.drifting) this._endDrift(false); }
    else this.stickyTicks = ticksOf(2.2);
    this.events.push('gift');
  }

  _hit() {
    this.hazardCd = K.hazardCooldown;
    this.spinTicks = ticksOf(0.9); this.spinRate = this.om >= 0 ? 9 : -9;
    this.vx *= 0.55; this.vz *= 0.55; this.boostTicks = 0; this.boostStr = 0;
    if (this.drifting) this._endDrift(false);
    this.events.push('hit');
  }

  /** JingleRally.CritterTouch (JingleRally.Critters.cs): the yeti's snow slide is a slow strip while the kart is in it; any other critter's
   *  bodies (rallycritters.js) spin out or slow a kart that touches them (the dodge and telegraph events are the server's). */
  _critterTouch(e, tp, t, above) {
    const c = e.critter;
    const vx0 = this.vx, vz0 = this.vz;
    if (c.kind === 'yeti') {
      if (this.grounded && inSnow(c, t, tp.s, tp.d, tp.half) && stripTouch(this, CRIT_HIT.yetiSnowMult)) this.stripCd = STRIP.eventCd;
      this._standingContact(c, t, above, vx0, vz0, false);
      return;
    }
    const bodies = critterBodies(c, t, _critBodies);
    let hitNow = false;
    for (const b of bodies) {
      if (above >= b.top || above + CRIT_HIT.kartHeight <= b.bottom) continue;
      const dx = this.x - b.x, dz = this.z - b.z, r = b.r + K.kartRadius;
      if (dx * dx + dz * dz < r * r) { if (this.hazardCd === 0 && this.state === 'racing') { this._critterHit(b, dx, dz); hitNow = true; } break; }
    }
    this._standingContact(c, t, above, vx0, vz0, hitNow);
  }

  /** JingleRally.PushByKart for the standing critters (StandsSolid: the snowman, the elf, the yeti): out of the being by the masses, and the kart's
   *  side of the impulse while it closes on it (the server's knock of the being itself comes in the frames). */
  _standingContact(c, t, above, vx, vz, hitNow) {
    const sp = STANDING[c.kind];
    if (!sp || above > sp.top || above + 1.3 < 0) return;
    const b = critterBeings(c, t, _critBeings)[0];
    if (!b) return;
    const dx = b.x - this.x, dz = b.z - this.z, rr = K.kartRadius + sp.r, d2 = dx * dx + dz * dz;
    if (d2 >= rr * rr) return;
    const d = Math.sqrt(d2);
    let nx, nz;
    if (d < 1e-3) { const l = Math.hypot(vx, vz); if (l < 1e-3) { nx = c.nx; nz = c.nz; } else { nx = vx / l; nz = vz / l; } }
    else { nx = dx / d; nz = dz / d; }
    const mk = Math.max(this.car.mass, 0.05), mb = sp.mass, sep = rr - d, shareK = mb / (mk + mb);
    this.x -= nx * sep * shareK; this.z -= nz * sep * shareK;
    const vrel = vx * nx + vz * nz;
    if (vrel <= 0 || hitNow) return;
    const j = 1.3 * vrel / (1 / mk + 1 / mb);
    this.vx -= nx * j / mk; this.vz -= nz * j / mk;
    if (j * j > 64 && this.drifting) this._endDrift(false);
  }

  /** JingleRally.CritterHit: spin (reindeer, snowball, bauble, present: 0.9 s, x0.55, knocked along by the being and away from it, capped at
   *  4 m/s) or slow (penguins, toy soldiers: a 0.3 s wobble, x0.68, a small push away). */
  _critterHit(b, dx, dz) {
    this.hazardCd = K.hazardCooldown;
    const d = Math.max(Math.sqrt(dx * dx + dz * dz), 0.01);
    if (b.harm === HARM.spin) {
      this.spinTicks = ticksOf(0.9); this.spinRate = this.om >= 0 ? 9 : -9;
      this.vx *= 0.55; this.vz *= 0.55; this.boostTicks = 0; this.boostStr = 0;
      let kx = b.vx * 0.45 + dx / d * 2.5, kz = b.vz * 0.45 + dz / d * 2.5;
      const kl = Math.sqrt(kx * kx + kz * kz);
      if (kl > CRIT_HIT.maxKnock) { kx *= CRIT_HIT.maxKnock / kl; kz *= CRIT_HIT.maxKnock / kl; }
      this.vx += kx; this.vz += kz;
    } else {
      this.spinTicks = ticksOf(0.3); this.spinRate = this.om >= 0 ? 4.5 : -4.5;
      this.vx *= 0.68; this.vz *= 0.68;
      this.vx += dx / d * 1.2; this.vz += dz / d * 1.2;
    }
    if (this.drifting) this._endDrift(false);
    this.events.push('hit');
  }

  _land(m, tp, gy) {
    // airS in float32 as the C# (AirTicks * Dt / 2f): 27 ticks of air is 0.45000002 there, just over the landing boost's 0.45
    const impact = -this.vy, airS = Math.fround(Math.fround(this.airTicks * Math.fround(DT)) / 2);
    this.y = gy; this.grounded = true;
    const slope = m.slope(tp), v = Math.hypot(this.vx, this.vz);
    this.vyG = slope * v; this.vy = 0;
    if (airS > Math.fround(0.3)) {
      const flightAngle = Math.atan2(-impact, Math.max(v, 1));
      const flat = Math.abs(Math.atan(slope) - flightAngle) < 0.3 && impact < 12;
      if (flat && airS > Math.fround(0.45) && this.trickCharge >= K.trickMin) { this._boost(1.1, 0.85); this.events.push('trick'); this.events.push('boost'); }
      else if (flat && airS > Math.fround(0.45)) { this._boost(0.7, 0.5); this.events.push('boost'); }
      this.events.push('land');
      if (impact > 18) { const lose = Math.min(0.3, Math.max(0, (impact - 18) * 0.02)); this.vx *= 1 - lose; this.vz *= 1 - lose; }
    }
    this.airTicks = 0; this.trickCharge = 0; this.roofBumped = false;
    if (this.body.land(this._ground, this.x, this.y, this.z, this.psi, Math.max(0, impact + this.vyG))) this._tumble();
  }

  /** Fell (the server owns the kart until it is back). `oob`: out of bounds, the elf picks it up where it is (no fall to show); otherwise it drops
   *  (Predictor shows the drop until the server's fall arrives). */
  _fall(oob = false) { this.state = 'lost'; this.lostDrop = !oob; this.drifting = false; this.boostTicks = 0; this.trickCharge = 0; this.stripMult = 1; this.stripTicks = 0; this.events.push('fell'); }

  /** The strip effect code (0 none, 1 boost strip, 2 slow strip; afterglow included), as the view's `st`. */
  stripCode() { return stripCode(this); }

  /** Follows the server's strip code `st` when it disagrees (the view carries only the code: the multiplier comes from the strip under
   *  the kart, else the default of the kind; the afterglow starts full). */
  syncStrip(st) {
    if (stripCode(this) === st) return;
    if (!st) { this.stripMult = 1; this.stripTicks = 0; return; }
    const want = st === 1 ? 'boostStrip' : 'slowStrip', tp = this.tp || this.m.project(this.x, this.z, this.seg, this.y);
    const e = this.m.elements.find((x) => x.kind === want && inZone(x, tp.s, tp.d, tp.half));
    this.stripMult = e ? e.mult : st === 1 ? STRIP.defaultBoost : STRIP.defaultSlow;
    this.stripTicks = (st === 1 ? STRIP.boostGlow : STRIP.slowGlow) + 1;
  }

  _driftStep(car, dt, gripS, topNow, acc, boosting, pull = 0, topBase = topNow) {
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
    v -= 1.2 * dt + pull * dt;
    v = stripStepSpeed(this, v, topBase * 0.97, dt);
    if (v > topD) v -= (v - topD) * Math.min(1, 2.4 * dt);
    v = Math.max(v, 0);
    this.vx = Math.sin(psiV) * v; this.vz = -Math.cos(psiV) * v;
  }

  _wall(tp) {
    if (this.onBank > 0) this.onBank--;
    if (this.onTrunk > 0) this.onTrunk--;
    let [lo, hi] = this.m.wallLimits(tp);
    const r = K.kartRadius;
    // a tunnel (JingleRally.WallCollide): the bore's lining stands at the road edge, a wall from both sides (a kart that was outside it, beside a
    // mouth or on a shortcut that leaves through the side of one, is kept out)
    const rock = this.m.pieces[0].rock, prev = this.tp;
    if (rock && rock.bores.length && Math.abs(tp.d) < tp.half + ROCK_BORE_REACH && rock.inBore(this.m.pieceIndex, tp.s)) {
      if (!prev || Math.abs(prev.d) <= prev.half) { lo = Math.max(lo, -tp.half); hi = Math.min(hi, tp.half); }
      else if (Math.abs(tp.d) < tp.half + r) {
        const sg = Math.sign(prev.d), want = sg * (tp.half + r), push = want - tp.d;
        if (push * sg > 0) {
          this.x += tp.nx * push; this.z += tp.nz * push; tp.d = want;
          this._wallResponse(tp.nx * sg, tp.nz * sg);
        }
        return;
      }
    }
    let pen = 0, nx = 0, nz = 0;
    if (tp.d > hi - r) { pen = tp.d - (hi - r); nx = -tp.nx; nz = -tp.nz; }
    else if (tp.d < lo + r) { pen = lo + r - tp.d; nx = tp.nx; nz = tp.nz; }
    if (pen <= 0) return;
    this.x += nx * pen; this.z += nz * pen;
    tp.d += (nx * tp.nx + nz * tp.nz) * pen;
    this._wallResponse(nx, nz);
    const bank = Math.abs(tp.d) > tp.half && this.m.edgeAt(tp, tp.d > 0) === 'verge' && (this.m.landFlags(tp.seg, tp.d > 0 ? 1 : -1) & 1) !== 0;
    if (bank) this.onBank = PIN_TICKS;
    if (this.grounded && this.accel && !this.brake && (bank || this._pressed()) && !(this.onTrunk > 0 && this._pressed())) this._leadAlong(tp, nx, nz, false);
  }

  /** JingleRally.LeadAlong: the snow bank at the end of the land leads a kart that drives into it along itself (it would grind to a stop there); the
   *  rock beside a tunnel's mouth leads it toward the road. */
  _leadAlong(tp, nx, nz, rock) {
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
    if (fx * nx + fz * nz > -0.03) return;
    const sg = fx * tp.tx + fz * tp.tz < -0.1 ? -1 : 1;
    let wx = tp.tx * sg, wz = tp.tz * sg;
    if (rock) {
      const ax = -nz, az = nx, inward = -(ax * tp.nx + az * tp.nz) * Math.sign(tp.d), side = Math.abs(tp.d) > tp.half && Math.abs(inward) > 0.3 ? inward : ax * wx + az * wz;
      wx = side < 0 ? -ax : ax; wz = side < 0 ? -az : az;
    }
    const da = wrapAngle(Math.atan2(wx, -wz) - this.psi);
    this.psi += Math.min(BANK_TURN_STEP, Math.max(-BANK_TURN_STEP, da));
  }

  /** JingleRally.TrunkCollide: the kart's footprint against the roadside trunks and posts (rallytrack.js obstacles), pushed out and bounced like off a wall. */
  _trunks(tp) {
    const obs = this.m.pieces[0].obstacles;
    if (!obs || this.noObstacles) return;
    const near = obs.near(this.x, this.z);
    if (!near.length) return;
    const shape = this.body.shape;
    for (const n of near) {
      const o = obs.items[n];
      if (this.y < o.y - OBSTACLE_BELOW || this.y > o.top) continue;
      const dx = this.x - o.x, dz = this.z - o.z, br = o.r + shape.bound;
      if (dx * dx + dz * dz >= br * br) continue;
      const mf = manifold(bodyKart(shape, 1, this.x, this.z, this.psi, 0, 0, 0), bodyCircle(o.r, 1, o.x, o.z, 0, 0));
      if (!mf) continue;
      this.x += mf.nx * mf.depth; this.z += mf.nz * mf.depth;
      tp.d += (mf.nx * tp.nx + mf.nz * tp.nz) * mf.depth;
      this._wallResponse(mf.nx, mf.nz);
      this._leadAround(tp, mf.nx, mf.nz);
    }
  }

  /** JingleRally.Pressed: slow enough that a kart in contact is held there, not glancing off. */
  _pressed() { return this.vx * this.vx + this.vz * this.vz < TRUNK_TURN_SPEED * TRUNK_TURN_SPEED; }

  /** JingleRally.LeadAround: a kart pressed against a trunk on the gas turns its nose around it (it could not steer out at no speed); on the road's
   *  side where the tree stands against the snow bank. */
  _leadAround(tp, nx, nz) {
    if (!this.grounded || !this.accel || this.brake || !this._pressed()) return;
    const fx = Math.sin(this.psi), fz = -Math.cos(this.psi);
    if (fx * nx + fz * nz > 0.3) return;       // the trunk is behind it
    this.onTrunk = PIN_TICKS;
    if (this.onBank === 0 && fx * nx + fz * nz > -0.03) return;      // already past it (in the corner with the bank: along it may still be into the bank)
    const ax = nz, az = -nx, side = fx * ax + fz * az;
    const sg = this.onBank > 0 ? ((ax * tp.nx + az * tp.nz) * tp.d > 0 ? -1 : 1) : Math.abs(this.steer) > 0.15 ? Math.sign(this.steer) : Math.abs(side) > 0.05 ? Math.sign(side) : (ax * tp.nx + az * tp.nz) * tp.d > 0 ? -1 : 1;
    let da = wrapAngle(Math.atan2(ax * sg, -az * sg) - this.psi);
    if (Math.abs(da) > 2.4) da = fx * nz - fz * nx > 0 ? 1 : -1;    // the nose points the wrong way: round by the free side, never a toss-up at 180 degrees
    this.psi += Math.min(TRUNK_TURN_STEP, Math.max(-TRUNK_TURN_STEP, da));
  }

  /** JingleRally.Props.cs, as far as a predictor can: the logs and stones where the server last had them (rallyloose.js) are solid, and a kart
   *  driven into one loses the speed into it by the mass ratio (the server also moves the prop; its next views show where). Presents and other
   *  light props (under 0.6 kart units) fly off: the kart drives on, as it does on the server. */
  _loose(tp) {
    const lp = this.loose;
    if (!lp || !lp.items.length) return;
    const shape = this.body.shape;
    for (let i = 0; i < lp.items.length; i++) {
      const it = lp.items[i];
      if (it.mass < LOOSE_LIGHT) continue;
      const o = lp.solid(i);
      if (this.y < o.y - 1 || this.y > o.y + o.height) continue;
      const dx = this.x - o.x, dz = this.z - o.z, br = o.bound + shape.bound;
      if (dx * dx + dz * dz >= br * br) continue;
      const ob = bodyKinematic(o.hl + o.r, o.hw + o.r, o.x, o.z, o.psi, 0, 0, 0);
      ob.r = o.r; ob.il = o.hl; ob.iw = o.hw; ob.bound = o.bound;
      const mf = manifold(bodyKart(shape, 1, this.x, this.z, this.psi, 0, 0, 0), ob);
      if (!mf) continue;
      this.x += mf.nx * mf.depth; this.z += mf.nz * mf.depth;
      tp.d += (mf.nx * tp.nx + mf.nz * tp.nz) * mf.depth;
      const vn = this.vx * mf.nx + this.vz * mf.nz;
      if (vn >= 0) continue;
      const k = (1 + LOOSE_BOUNCE) * o.mass / (this.car.mass + o.mass);
      this.vx -= mf.nx * vn * k; this.vz -= mf.nz * vn * k;
      if (-vn > 2.5) this.events.push('bump');
    }
  }

  /** JingleRally.RockCollide: the kart's footprint against the tunnel rock (rallytrack.js TunnelRock: headwalls, wing walls, rock faces,
   *  hill flanks), pushed out and bounced like off a wall; a few passes (a corner between two blocks). */
  _rocks(tp) {
    const rock = this.m.pieces[0].rock;
    if (!rock) return;
    const near = rock.near(this.x, this.z);
    if (!near.length) return;
    const shape = this.body.shape;
    for (let pass = 0; pass < ROCK_PASSES; pass++) {
      let any = false;
      for (const n of near) {
        const o = rock.items[n];
        if (this.y < o.y0 - ROCK_BELOW || this.y > o.top) continue;
        const dx = this.x - o.x, dz = this.z - o.z, br = o.bound + shape.bound;
        if (dx * dx + dz * dz >= br * br) continue;
        const ob = bodyKinematic(o.hl, o.hw, o.x, o.z, o.psi, 0, 0, 0);
        ob.r = ROCK_CORNER; ob.il = Math.max(0, o.hl - ROCK_CORNER); ob.iw = Math.max(0, o.hw - ROCK_CORNER);
        const mf = manifold(bodyKart(shape, 1, this.x, this.z, this.psi, 0, 0, 0), ob);
        if (!mf) continue;
        this.x += mf.nx * mf.depth; this.z += mf.nz * mf.depth;
        tp.d += (mf.nx * tp.nx + mf.nz * tp.nz) * mf.depth;
        this._wallResponse(mf.nx, mf.nz);
        if (this.grounded && this.accel && !this.brake && (Math.abs(tp.d) > tp.half || this._pressed())) this._leadAlong(tp, mf.nx, mf.nz, true);
        any = true;
      }
      if (!any) break;
    }
  }

  /** JingleRally.ArmCollide: the kart's footprint against the arms (spinBlade, swingArm) of its piece, solid capsules turning at armRate;
   *  pushed out every tick, takes the arm's velocity at the contact (and a little spin); the hazard penalty once per cooldown. */
  _arms(tp, t) {
    const els = this.m.elements;
    if (!els.length) return;
    const shape = this.body.shape;
    for (const e of els) {
      if (e.kind !== 'spinBlade' && e.kind !== 'swingArm') continue;
      if (Math.abs(tp.s - e.smid) > e.reach) continue;
      const rel = this.y - e.cy;
      if (rel >= e.clear || rel < -1.5) continue;
      const r = armRadius(e), half = armLength(e) * 0.5, w = armRate(e, t), a0 = e.heading + armAngle(e, t);
      for (let a = 0; a < e.arms; a++) {
        const ang = a0 + a * Math.PI * 2 / Math.max(1, e.arms), ux = Math.sin(ang), uz = -Math.cos(ang);
        const mx = e.cx + ux * half, mz = e.cz + uz * half;
        const dx = this.x - mx, dz = this.z - mz, br = half + r + shape.bound;
        if (dx * dx + dz * dz >= br * br) continue;
        const cap = bodyKinematic(half + r, r, mx, mz, ang, 0, 0, 0);
        cap.r = r; cap.il = half; cap.iw = 0; cap.bound = half + r;
        const mf = manifold(bodyKart(shape, 1, this.x, this.z, this.psi, 0, 0, 0), cap);
        if (!mf) continue;
        const { nx, nz, depth, px, pz } = mf;
        this.x += nx * depth; this.z += nz * depth;
        tp.d += (nx * tp.nx + nz * tp.nz) * depth;
        if (this.hazardCd === 0 && this.state === 'racing') this._hit(e);
        const avx = -(pz - e.cz) * w, avz = (px - e.cx) * w;
        const vn = (this.vx - avx) * nx + (this.vz - avz) * nz;
        if (vn >= 0) continue;
        const dv = -vn * (1 + ARM_RESTITUTION), dvx = nx * dv, dvz = nz * dv;
        this.vx += dvx; this.vz += dvz;
        const dw = Math.min(2.5, Math.max(-2.5, ((px - this.x) * dvz - (pz - this.z) * dvx) / shape.k2Yaw * 0.5));
        this.om = this.body.addContactYaw(this.om, dw);
      }
    }
  }

  /** JingleRally.WallResponse: bounce off a wall or trunk with normal (nx, nz), scrub the speed along it, swing the nose; a crash from 9 m/s. */
  _wallResponse(nx, nz) {
    const vn = this.vx * nx + this.vz * nz;
    if (vn >= 0) return;
    const into = -vn;
    this.vx -= nx * vn * 1.2; this.vz -= nz * vn * 1.2;
    const tx = -nz, tz = nx, vt = this.vx * tx + this.vz * tz;
    const loss = Math.min(0.4, 0.02 * into + 0.004);
    this.vx -= tx * vt * loss; this.vz -= tz * vt * loss;
    const heading = Math.atan2(this.vx, -this.vz);
    if (into > 1.5 && !this.drifting) this.psi += 0.125 * Math.sin(2 * wrapAngle(heading - this.psi));
    if (into > 5 && this.drifting) this._endDrift(false);
    if (into >= 9) this.events.push('crash');
  }

  /** Own-kart view fields (as the server's `me`), for comparing and for the HUD. */
  view() {
    return { x: this.x, y: this.y, z: this.z, h: this.psi, vx: this.vx, vy: this.vy, vz: this.vz, om: this.om, gr: this.grounded ? 1 : 0,
      dr: this.drifting ? this.driftTier * this.driftDir : 0, bo: this.boostTicks * DT, sf: this.surface === SURF.verge ? SURF.deepSnow : this.surface, rt: this.m.pieceIndex, st: stripCode(this), pt: this.body.pitch, rl: this.body.roll, yk: this.body.yk, s: this.state !== 'racing' ? 3 : !this.grounded ? 2 : this.drifting ? 1 : 0 };
  }
}
