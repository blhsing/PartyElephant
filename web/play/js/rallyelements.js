// Party Elephant phone page: Jingle Rally track elements (no DOM, runs under node for the tests).
// A JavaScript port of RallyElements.cs (src/PartyElephant.Core/Minigames/Rally): the element kinds of docs/RALLY_TRACK.md "Elements"
// baked onto a road piece, with the deterministic motion of every moving thing as a pure function of the clock t (seconds = tick / 60).
// The phone kart sim (rallykart.js) and the renderer (rally3d.js) both read these; the numbers are copies of the C# ones: change both.
// The speed strips (boostStrip, slowStrip) port Minigames/Common/SpeedStrips.cs too; the critters (reindeerCrossing ... yeti) are in rallycritters.js.
import { isCritter, initCritter } from './rallycritters.js';

export const EL = {
  launchPad: 'launchPad', boostRing: 'boostRing', conveyor: 'conveyor', rotatingDisc: 'rotatingDisc', movingPlatform: 'movingPlatform',
  drawbridge: 'drawbridge', trapdoor: 'trapdoor', spinBlade: 'spinBlade', swingArm: 'swingArm', snowballCannon: 'snowballCannon', icicle: 'icicle', giftBox: 'giftBox',
  boostStrip: 'boostStrip', slowStrip: 'slowStrip',
  reindeerCrossing: 'reindeerCrossing', snowmanRoller: 'snowmanRoller', penguinParade: 'penguinParade', pendulumGate: 'pendulumGate',
  toySoldiers: 'toySoldiers', elfThrower: 'elfThrower', yeti: 'yeti',
};
const ZONE = new Set(['launchPad', 'conveyor', 'movingPlatform', 'drawbridge', 'trapdoor', 'boostStrip', 'slowStrip', 'yeti']);
export const isStrip = (kind) => kind === 'boostStrip' || kind === 'slowStrip';
export const isTimedGround = (kind) => kind === 'movingPlatform' || kind === 'drawbridge' || kind === 'trapdoor';
export const isHazard = (kind) => kind === 'spinBlade' || kind === 'swingArm' || kind === 'snowballCannon' || kind === 'icicle' || isCritter(kind);
export const KART_R = 0.85;
const TAU = Math.PI * 2;

export const cycle = (t, period, phase) => { const x = t / Math.max(period, 0.05) + phase; return x - Math.floor(x); };

/** Builds the runtime record of element `e` (index = its place in the track's `elements`) on road piece `m`. */
export function buildElement(m, e, index) {
  const kind = e.kind, zone = ZONE.has(kind), v = (k, d) => (e.values && typeof e.values[k] === 'number' ? e.values[k] : d);
  const rt = { data: e, kind, index, isZone: zone, id: e.id || '' };
  const u1 = zone ? e.u1 : e.u0;
  rt.s0 = m.sAtU(e.u0); rt.s1 = zone ? m.sAtU(u1) : rt.s0; rt.smid = (rt.s0 + rt.s1) * 0.5;
  rt.latMin = e.latMin ?? -1; rt.latMax = e.latMax ?? 1; rt.latMid = (rt.latMin + rt.latMax) * 0.5;
  const pl = m.positionAt(rt.smid, 0);
  rt.half = pl.half; rt.tx = pl.tx; rt.tz = pl.tz; rt.heading = Math.atan2(pl.tx, -pl.tz);
  const pc = m.positionAt(rt.smid, rt.latMid * pl.half);
  rt.cx = pc.x; rt.cy = pc.y; rt.cz = pc.z;
  rt.period = v('period', 3); rt.phase = v('phase', 0);
  rt.radius = v('radius', kind === 'giftBox' ? 1.3 : kind === 'icicle' ? 2.2 : kind === 'rotatingDisc' ? 7 : kind === 'boostRing' ? 3 : kind === 'snowballCannon' ? 0.9 : 3);
  rt.length = v('length', kind === 'movingPlatform' ? 10 : 5);
  rt.omega = v('omega', kind === 'rotatingDisc' ? 0.5 : 2.2);
  rt.amp = v('amp', 1);
  rt.speed = v('speed', kind === 'snowballCannon' ? 16 : 6);
  rt.cross = v('cross', 0);
  rt.down = v('down', 0.6); rt.open = v('open', 0.35); rt.warn = v('warn', kind === 'icicle' ? 1.2 : 1);
  rt.life = v('life', 1.6); rt.respawn = v('respawn', 1);   // gift box: JingleRally.GiftRespawnSeconds
  rt.strength = v('boost', kind === 'launchPad' ? 0.5 : 0.9);
  rt.seconds = v('boostSec', kind === 'boostRing' ? 1.2 : 0.8);
  rt.vy = v('vy', 18); rt.height = v('height', 3); rt.clear = v('clear', 1.6);
  rt.baseAngle = v('baseAngle', kind === 'swingArm' ? Math.PI / 2 : 0);
  rt.side = v('side', 1) >= 0 ? 1 : -1;
  rt.thick = v('thick', kind === 'swingArm' ? 1.1 : 0.6);
  rt.mult = v('mult', kind === 'boostStrip' ? STRIP.defaultBoost : STRIP.defaultSlow); rt.dir = v('dir', 1);
  rt.arms = Math.round(v('arms', 2));
  if (kind === 'swingArm') rt.arms = 1;
  rt.reach = kind === 'spinBlade' || kind === 'swingArm' ? rt.length + 4
    : kind === 'snowballCannon' ? rt.half * 2 + 10
    : kind === 'rotatingDisc' ? rt.radius + 4
    : (rt.s1 - rt.s0) * 0.5 + rt.radius + 6;
  rt.critter = null;
  if (isCritter(kind)) initCritter(m, rt);               // RallyCritters.Init: rt.critter, and the critter's own reach
  return rt;
}

// ----- timed ground -----
export const deckDown = (e, t) => cycle(t, e.period, e.phase) < e.down;
/** Seconds until the drawbridge lifts (0 when it is up or lifting). */
export const deckLiftsIn = (e, t) => { const c = cycle(t, e.period, e.phase); return c < e.down ? (e.down - c) * e.period : 0; };
export const trapOpen = (e, t) => cycle(t, e.period, e.phase) < e.open;
export const platformCentre = (e, t) => e.smid + (e.s1 - e.s0 - e.length) * 0.5 * Math.sin(TAU * (t / Math.max(e.period, 0.05) + e.phase));
export const platformVelocity = (e, t) => (e.s1 - e.s0 - e.length) * 0.5 * TAU / Math.max(e.period, 0.05) * Math.cos(TAU * (t / Math.max(e.period, 0.05) + e.phase));

// ----- blades and arms -----
export const armAngle = (e, t) => (e.kind === 'swingArm'
  ? e.baseAngle + e.amp * Math.sin(TAU * (t / Math.max(e.period, 0.05) + e.phase))
  : e.baseAngle + e.omega * t + TAU * e.phase);
export function armEnd(e, t, arm) {
  const a = e.heading + armAngle(e, t) + arm * TAU / Math.max(1, e.arms);
  return [e.cx + Math.sin(a) * e.length, e.cz - Math.cos(a) * e.length];
}
export function distPointSegment(px, pz, ax, az, bx, bz) {
  const dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
  const t = l2 > 1e-9 ? Math.min(1, Math.max(0, ((px - ax) * dx + (pz - az) * dz) / l2)) : 0;
  const qx = ax + dx * t - px, qz = az + dz * t - pz;
  return Math.sqrt(qx * qx + qz * qz);
}
/** RallyElementRt.ArmRadius / ArmLength / ArmRate: the solid capsule of an arm (its drawn size) and its turn rate (rad/s). */
export const armRadius = (e) => (e.kind === 'swingArm' ? e.thick * 0.85 : e.thick * 0.6);
export const armLength = (e) => (e.kind === 'swingArm' ? e.length + 0.25 : e.length + e.thick * 1.2);
export const armRate = (e, t) => (e.kind === 'swingArm'
  ? e.amp * TAU / Math.max(e.period, 0.05) * Math.cos(TAU * (t / Math.max(e.period, 0.05) + e.phase))
  : e.omega);
export function armHits(e, t, x, z) {
  const reach = e.thick + KART_R;
  for (let a = 0; a < e.arms; a++) { const [ex, ez] = armEnd(e, t, a); if (distPointSegment(x, z, e.cx, e.cz, ex, ez) < reach) return true; }
  return false;
}

// ----- cannon, icicle -----
export function muzzle(e) {
  const nx = -e.tz, nz = e.tx, off = e.half + 1.6;
  return [e.cx + nx * e.side * off, e.cz + nz * e.side * off, -nx * e.side, -nz * e.side];
}
/** The snowball in flight at time t: {x, z, age} or null. */
export function ball(e, t) {
  const p = Math.max(e.period, 0.2), rel = t - e.phase * p;
  if (rel < 0) return null;
  const n = Math.floor(rel / p), age = rel - n * p;
  if (age > e.life) return null;
  const [mx, mz, dx, dz] = muzzle(e);
  return { x: mx + dx * e.speed * age, z: mz + dz * e.speed * age, age };
}
/** 0 idle, 1 warning (f 0..1), 2 falling (hits). */
export function icicleState(e, t) {
  const ts = cycle(t, e.period, e.phase) * e.period;
  if (ts < e.warn) return [1, ts / Math.max(e.warn, 0.05)];
  if (ts < e.warn + 0.3) return [2, (ts - e.warn) / 0.3];
  return [0, 0];
}
export const inCircle = (e, x, z, radius) => { const dx = x - e.cx, dz = z - e.cz; return dx * dx + dz * dz <= radius * radius; };
/** Surface velocity of a rotating disc at (x,z), m/s world. */
export const discVelocity = (e, x, z) => [-(z - e.cz) * e.omega, (x - e.cx) * e.omega];
// ----- speed strips (SpeedStrips.cs in Minigames/Common, shared with Jingle Pop) -----
/** Constants of SpeedStrips.cs: afterglow ticks, boost acceleration (at mult 1.3), slow-strip bleed rate, event cooldown, wire codes. */
export const STRIP = { defaultBoost: 1.3, defaultSlow: 0.65, boostGlow: 30, slowGlow: 18, boostAccel: 26, slowDecay: 5.5, eventCd: 60, none: 0, boost: 1, slow: 2 };
/** SpeedStrips.DirectionMatches: dir 0 always; +1 velocity along (dx,dz); -1 against; a kart slower than 1 m/s always matches. */
export function stripDirMatches(dir, vx, vz, dx, dz) {
  if (dir === 0) return true;
  if (vx * vx + vz * vz < 1) return true;
  const dot = vx * dx + vz * dz;
  return dir > 0 ? dot >= 0 : dot <= 0;
}
/** SpeedStrips.StepSpeed on a kart's flat strip state {stripMult, stripTicks}: the new forward speed. `top` is the cap before the strip. */
export function stripStepSpeed(k, vf, top, dt) {
  if (k.stripTicks <= 0 || vf <= 0) return vf;
  const mult = k.stripMult, cap = top * mult;
  if (mult > 1) { if (vf < cap) vf = Math.min(cap, vf + STRIP.boostAccel * ((mult - 1) / 0.3) * (1 - 0.35 * Math.min(1, Math.max(0, vf / cap))) * dt); }
  else if (vf > cap) vf -= (vf - cap) * Math.min(1, STRIP.slowDecay * dt);
  return vf;
}
/** SpeedStrips.Effect.Touch: the kart is on a strip this tick. Returns true for a new effect when the event cooldown allows (the `strip` event). */
export function stripTouch(k, mult, speedScale = 1) {
  const glow = Math.trunc((mult > 1 ? STRIP.boostGlow : STRIP.slowGlow) / speedScale);     // SpeedStrips.Touch: the same stretch of road at rally speed
  const fresh = k.stripTicks <= 0 || (k.stripMult > 1) !== (mult > 1);
  if (k.stripTicks > 0 && k.stripMult < 1 && mult > 1) return false;          // slow beats boost while it lasts
  if (fresh || (mult > 1 ? mult > k.stripMult : mult < k.stripMult)) k.stripMult = mult;
  k.stripTicks = glow + 1;                                                     // +1: the tick countdown runs once before the next read
  return fresh && k.stripCd <= 0;
}
/** SpeedStrips.Effect.Code: 0 none, 1 boost strip, 2 slow strip. */
export const stripCode = (k) => (k.stripTicks <= 0 ? 0 : k.stripMult > 1 ? 1 : 2);

/** True when road coordinates (s local, d metres right, half width) lie in the zone of a zone kind. */
export function inZone(e, s, d, half) {
  if (s < e.s0 || s > e.s1) return false;
  const lat = d / Math.max(half, 0.01);
  return lat >= e.latMin - 0.001 && lat <= e.latMax + 0.001;
}
