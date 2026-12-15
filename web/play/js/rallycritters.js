// Party Elephant phone page: Jingle Rally critters (no DOM, runs under node for the tests).
// A verbatim JavaScript port of RallyCritters.cs (src/PartyElephant.Core/Minigames/Rally): the living obstacles (reindeer, penguins, toy
// soldiers, the snowman's snowball, the pendulum gate's bauble, the elf's presents, the yeti's snow slide), all pure functions of the element
// clock t (seconds = tick / 60), so the phone draws every being where the TV does and its own kart (rallykart.js) is hit where the sim hits it.
// The numbers are copies of the C# ones: change both. Harm codes as CritterHarm: 0 none, 1 spin, 2 slow, 3 snow.

const TAU = Math.PI * 2;
export const HARM = { none: 0, spin: 1, slow: 2, snow: 3 };
export const CRITTER_KINDS = ['reindeerCrossing', 'snowmanRoller', 'penguinParade', 'pendulumGate', 'toySoldiers', 'elfThrower', 'yeti'];
const KIND_SET = new Set(CRITTER_KINDS);
export const isCritter = (kind) => KIND_SET.has(kind);
/** Herds that cross the road (reindeer, penguins, toy soldiers). */
export const isHerd = (kind) => kind === 'reindeerCrossing' || kind === 'penguinParade' || kind === 'toySoldiers';
export const harmOf = (kind) => (kind === 'penguinParade' || kind === 'toySoldiers' ? HARM.slow : kind === 'yeti' ? HARM.snow : HARM.spin);

export const beingRadius = (k) => (k === 'reindeerCrossing' ? 1.25 : k === 'penguinParade' ? 0.7 : k === 'toySoldiers' ? 0.75 : 1);
export const beingTop = (k) => (k === 'reindeerCrossing' ? 2.7 : k === 'penguinParade' ? 1.7 : k === 'toySoldiers' ? 2.5 : 2);
const waitMargin = (k) => (k === 'reindeerCrossing' ? 5.5 : k === 'penguinParade' ? 3.2 : 3.4);

/** RallyCritters constants. */
export const CR = {
  snowmanOut: 3.5, ballStartOut: 2, ballEndOut: 4,
  elfOut: 3.2, elfLane: 0.7, elfImpact: 0.35, elfHand: 1.6,
  yetiOut: 5.5, yetiSlide: 0.6, yetiMelt: 0.8,
  gatePostOut: 1.8, kartTop: 1.45,
};
/** JingleRally.Critters.cs constants: the yeti's snow strip, the knock cap, the kart's height against a body. */
export const CRIT_HIT = { yetiSnowMult: 0.55, maxKnock: 7.2, kartHeight: 1.3 };
/** JingleRally.StandsSolid / PhysOf / BeingTopOf: the standing critters that are solid bodies to the kart itself (mass against a 1.0 kart, radius,
 *  height). The kart is moved out of them by the masses and takes its side of a 1.3 restitution impulse (JingleRally.PushSlot). */
export const STANDING = { snowmanRoller: { mass: 6, r: 1.05, top: 3.1 }, elfThrower: { mass: 0.4, r: 0.45, top: 1.8 }, yeti: { mass: 8, r: 1.2, top: 3.3 } };

export const defaultPeriod = (k) => ({ reindeerCrossing: 11, penguinParade: 17, toySoldiers: 16, snowmanRoller: 5.5, pendulumGate: 3.6, elfThrower: 3.4, yeti: 13 }[k] ?? 8);
export const defaultWarn = (k) => ({ snowmanRoller: 1.3, elfThrower: 1.25, yeti: 1.7, penguinParade: 1.5 }[k] ?? 1.6);

/** RallyCritters.Init: the baked numbers of critter element `rt` (rallyelements.js buildElement record) on road piece `m`; sets rt.critter and rt.reach. */
export function initCritter(m, rt) {
  const e = rt.data, k = rt.kind, v = (key, d) => (e.values && typeof e.values[key] === 'number' ? e.values[key] : d);
  const c0 = m.positionAt(rt.smid, 0);
  const c = {
    kind: k, index: rt.index, ox: c0.x, oy: c0.y, oz: c0.z, tx: c0.tx, tz: c0.tz, nx: -c0.tz, nz: c0.tx, half: c0.half,
    period: v('period', defaultPeriod(k)), phase: v('phase', 0), warn: v('warn', defaultWarn(k)),
    count: Math.round(v('count', k === 'penguinParade' ? 5 : k === 'toySoldiers' ? 6 : 3)),
    speed: v('speed', k === 'reindeerCrossing' ? 5.5 : k === 'penguinParade' ? 2.4 : k === 'toySoldiers' ? 2.8 : 10),
    radius: v('radius', k === 'pendulumGate' || k === 'elfThrower' ? 1.3 : 1.1),
    slant: v('slant', 0.25), hold: v('hold', 3.2), cover: v('cover', 0.55), amp: v('amp', 0.95),
    length: v('length', 7.6), beamHeight: v('height', 9.2), side: v('side', 1) >= 0 ? 1 : -1,
    spacing: k === 'reindeerCrossing' ? 3.5 : k === 'penguinParade' ? 1.9 : 2.1,
    s0: rt.s0, s1: rt.s1, wait: 0,
  };
  c.wait = c.half + waitMargin(k);
  rt.critter = c;
  rt.reach = k === 'yeti' ? (rt.s1 - rt.s0) * 0.5 + 6
    : k === 'snowmanRoller' ? Math.abs(c.slant) * (2 * c.half + 6) + c.radius + 6
    : k === 'elfThrower' ? 12 : 8;
  return c;
}

/** World point of (lateral offset, metres along the road) from the element. */
export const critterWorld = (c, lat, along) => [c.ox + c.nx * lat + c.tx * along, c.oz + c.nz * lat + c.tz * along];

// ---------------------------------------------------------------- timeline
/** [cycle number, seconds into it] at clock t. */
export function cycleAt(c, t) {
  const p = Math.max(c.period, 0.2), x = t / p + c.phase, n = Math.floor(x);
  return [n, (x - n) * p];
}
export const crossTime = (c) => (2 * c.wait + (Math.max(1, c.count) - 1) * c.spacing) / Math.max(c.speed, 0.3);
export const rollTime = (c) => (2 * c.half + CR.ballStartOut + CR.ballEndOut) / Math.max(c.speed, 0.3);

/** RallyCritters.Phase: [phase (0 idle, 1 telegraph, 2 active), seconds into it]. */
export function critterPhase(c, t) {
  const tc = cycleAt(c, t)[1];
  if (c.kind === 'pendulumGate') return [2, tc];
  if (tc < c.warn) return [1, tc];
  const into = tc - c.warn;
  const active = c.kind === 'snowmanRoller' ? rollTime(c) : c.kind === 'elfThrower' ? CR.elfImpact + 0.3 : c.kind === 'yeti' ? CR.yetiSlide + c.hold + CR.yetiMelt : crossTime(c);
  return [into < active ? 2 : 0, into];
}

export const beingCount = (c) => (isHerd(c.kind) ? Math.max(1, c.count) : 1);
const stagger = (k, j) => (k === 'reindeerCrossing' ? (j % 3 === 0 ? 0 : j % 3 === 1 ? 1.3 : -1.2) : 0);

/** RallyCritters.Beings: every being at clock t as {x, z, heading, state, gait, lat, along, height}. `out` (an array) is reused when given. */
export function critterBeings(c, t, out = []) {
  out.length = 0;
  const [n, tc] = cycleAt(c, t);
  const B = (x, z, heading, state, gait, lat, along, height = 0) => out.push({ x, z, heading, state, gait, lat, along, height });
  switch (c.kind) {
    case 'reindeerCrossing': case 'penguinParade': case 'toySoldiers': {
      const cnt = Math.max(1, c.count), dir = (n & 1) === 0 ? 1 : -1, start = -dir * c.wait, total = 2 * c.wait + (cnt - 1) * c.spacing;
      const run = tc < c.warn ? 0 : Math.min((tc - c.warn) * c.speed, total);
      const st = tc < c.warn ? 1 : run < total ? 2 : 0;
      const across = Math.atan2(c.nx * dir, -c.nz * dir);
      for (let b = 0; b < cnt; b++) {
        const j = dir > 0 ? b : cnt - 1 - b, lat = start + dir * (run - j * c.spacing), along = stagger(c.kind, b);
        const h = st === 0 ? across + Math.PI + (b % 2 === 0 ? 0.35 : -0.3) : across;
        const [x, z] = critterWorld(c, lat, along);
        B(x, z, h, st, run, lat, along);
      }
      break;
    }
    case 'snowmanRoller': case 'elfThrower': case 'yeti': {
      const out_ = c.kind === 'snowmanRoller' ? CR.snowmanOut : c.kind === 'elfThrower' ? CR.elfOut : CR.yetiOut;
      const lat = c.side * (c.half + out_), [x, z] = critterWorld(c, lat, 0);
      const face = Math.atan2(-c.nx * c.side, c.nz * c.side);
      const [st, into] = critterPhase(c, t);
      B(x, z, face, st, into, lat, 0, c.kind === 'elfThrower' ? 1.2 : c.kind === 'yeti' ? 0.6 : 0);
      break;
    }
    case 'pendulumGate': {
      const [lat, hgt] = bauble(c, t), [x, z] = critterWorld(c, lat, 0);
      B(x, z, Math.atan2(c.tx, -c.tz), 2, pendulumAngle(c, t), lat, 0, hgt);
      break;
    }
    default: break;
  }
  return out;
}

// ---------------------------------------------------------------- the pendulum
export const pendulumAngle = (c, t) => c.amp * Math.sin(TAU * (t / Math.max(c.period, 0.2) + c.phase));
/** [lateral offset, height of the bauble's centre over the road, lateral speed]. */
export function bauble(c, t) {
  const th = pendulumAngle(c, t), w = TAU / Math.max(c.period, 0.2);
  const thDot = c.amp * w * Math.cos(TAU * (t / Math.max(c.period, 0.2) + c.phase));
  return [c.length * Math.sin(th), c.beamHeight - c.length * Math.cos(th), c.length * Math.cos(th) * thDot];
}

// ---------------------------------------------------------------- snowball, present, snow slide
/** The rolling snowball: {lat, along, rolled} or null. */
export function snowball(c, t) {
  const tau = cycleAt(c, t)[1] - c.warn;
  if (tau < 0 || tau > rollTime(c)) return null;
  const rolled = tau * c.speed;
  return { lat: c.side * (c.half + CR.ballStartOut) - c.side * rolled, along: c.slant * rolled, rolled };
}

/** RallyCritters.ElfTarget: where the present of cycle n lands, [lat, along] (the same uint hash as C#). */
export function elfTarget(c, n) {
  let h = (Math.imul(c.index | 0, 2654435761 | 0) ^ Math.imul((n + 7) | 0, 40503)) >>> 0;
  h ^= h >>> 15; h = Math.imul(h, 0x2c1b3c6d) >>> 0; h ^= h >>> 12; h = Math.imul(h, 0x297a2d39) >>> 0; h ^= h >>> 15; h >>>= 0;
  const a = (h & 0xffff) / 65535, b = ((h >>> 16) & 0xffff) / 65535;
  return [(a * 2 - 1) * CR.elfLane * c.half, (b * 2 - 1) * 3.5 + 1];
}

/** RallyCritters.Present: {state (0 none, 1 flying, 2 landed: hits, 3 bursting), lat, along, f}. */
export function present(c, t) {
  const [n, tc] = cycleAt(c, t), [lat, along] = elfTarget(c, n), fly = Math.min(c.warn, 0.95);
  let state = 0, f = 0;
  if (tc < c.warn - fly) state = 0;
  else if (tc < c.warn) { state = 1; f = 1 - (c.warn - tc) / fly; }
  else if (tc < c.warn + CR.elfImpact) { state = 2; f = (tc - c.warn) / CR.elfImpact; }
  else if (tc < c.warn + CR.elfImpact + 0.3) { state = 3; f = (tc - c.warn - CR.elfImpact) / 0.3; }
  return { state, lat, along, f };
}

/** The yeti's snow slide: share of the road width it covers now (0..cover), from the yeti's edge. */
export function snowCover(c, t) {
  const tau = cycleAt(c, t)[1] - c.warn;
  if (tau < 0) return 0;
  if (tau < CR.yetiSlide) return c.cover * tau / CR.yetiSlide;
  if (tau < CR.yetiSlide + c.hold) return c.cover;
  if (tau < CR.yetiSlide + c.hold + CR.yetiMelt) return c.cover * (1 - (tau - CR.yetiSlide - c.hold) / CR.yetiMelt);
  return 0;
}
/** Whether a road point (local s, d metres right, half width) lies under the snow slide now. */
export function inSnow(c, t, s, d, half) {
  if (s < c.s0 || s > c.s1) return false;
  const cov = snowCover(c, t);
  if (cov <= 0) return false;
  const inner = c.side * half * (1 - 2 * cov);
  return c.side > 0 ? d >= inner : d <= inner;
}

// ---------------------------------------------------------------- bodies (what hits)
const _beings = [];
/** RallyCritters.Bodies: the parts that hit at clock t as {x, z, r, bottom, top, harm, vx, vz}. `out` is reused when given. */
export function critterBodies(c, t, out = []) {
  out.length = 0;
  const harm = harmOf(c.kind);
  switch (c.kind) {
    case 'reindeerCrossing': case 'penguinParade': case 'toySoldiers': {
      const b = critterBeings(c, t, _beings), r = beingRadius(c.kind), top = beingTop(c.kind);
      const dir = (cycleAt(c, t)[0] & 1) === 0 ? 1 : -1;
      for (const o of b) {
        if (Math.abs(o.lat) > c.half + 3) continue;
        const v = o.state === 2 ? c.speed * dir : 0;
        out.push({ x: o.x, z: o.z, r, bottom: 0, top, harm, vx: c.nx * v, vz: c.nz * v });
      }
      break;
    }
    case 'snowmanRoller': {
      const s = snowball(c, t);
      if (s) {
        const [x, z] = critterWorld(c, s.lat, s.along), vl = -c.side * c.speed, va = c.slant * c.speed;
        out.push({ x, z, r: c.radius, bottom: 0, top: 2 * c.radius, harm, vx: c.nx * vl + c.tx * va, vz: c.nz * vl + c.tz * va });
      }
      break;
    }
    case 'pendulumGate': {
      const [lat, h, vl] = bauble(c, t);
      if (h - c.radius < CR.kartTop) { const [x, z] = critterWorld(c, lat, 0); out.push({ x, z, r: c.radius, bottom: h - c.radius, top: h + c.radius, harm, vx: c.nx * vl, vz: c.nz * vl }); }
      break;
    }
    case 'elfThrower': {
      const p = present(c, t);
      if (p.state === 2) { const [x, z] = critterWorld(c, p.lat, p.along); out.push({ x, z, r: c.radius, bottom: 0, top: 2.5, harm, vx: 0, vz: 0 }); }
      break;
    }
    default: break;
  }
  return out;
}
