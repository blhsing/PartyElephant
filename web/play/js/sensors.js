// Party Elephant phone page: motion sensors — permission, calibrated tilt, flick detection, Move (hand velocity).
import { env, clamp, savePrefs, prefs } from './base.js';

const FULL_TILT_DEG = 45;      // tilt of 45° from the calibrated pose = 1.0
const FLICK_START_G = 0.45;    // upward acceleration (g above rest) that starts a flick
const FLICK_REFRACT_MS = 450;  // ignore the catch/bounce after a flick
const G = 9.80665;

export const motion = {
  /** 'unknown' (not asked) | 'granted' | 'denied' | 'unavailable' (no sensor events on this device/browser) */
  status: 'unknown',
  tilt: { x: 0, y: 0 },        // calibrated, −1..1: x = roll right, y = pitch nose-up (top edge raised)
  raw: { beta: 0, gamma: 0 },
  calibrated: false,
  lastFlick: 0,
  onFlick: null,               // (g) => void
  onChange: null,              // status changed
};

let listening = false, gotOrientation = false, gotMotion = false;
let zero = { beta: 0, gamma: 0 };
let grav = null, rising = false, peak = 0, riseAt = 0, refractUntil = 0, pendingFlick = 0;

const wrap = (d) => ((d + 540) % 360) - 180;
function screenAngle() {
  const a = (screen.orientation && typeof screen.orientation.angle === 'number') ? screen.orientation.angle : (typeof window.orientation === 'number' ? window.orientation : 0);
  return ((a % 360) + 360) % 360;
}

function onOrientation(e) {
  if (e.beta == null || e.gamma == null) return;
  gotOrientation = true;
  motion.raw.beta = e.beta; motion.raw.gamma = e.gamma;
  if (!motion.calibrated) { zero = { beta: e.beta, gamma: e.gamma }; motion.calibrated = true; }
  let dx = wrap(e.gamma - zero.gamma), dy = wrap(e.beta - zero.beta);
  // gamma flips sign when the phone passes vertical; near-flat poses (pan, steering) stay well inside ±90°.
  const a = screenAngle();
  if (a === 90) [dx, dy] = [dy, -dx];
  else if (a === 270) [dx, dy] = [-dy, dx];
  else if (a === 180) [dx, dy] = [-dx, -dy];
  const k = 0.4; // light smoothing
  motion.tilt.x += (clamp(dx / FULL_TILT_DEG, -1, 1) - motion.tilt.x) * k;
  motion.tilt.y += (clamp(dy / FULL_TILT_DEG, -1, 1) - motion.tilt.y) * k;
}

function onMotion(e) {
  stepMove(e);
  const a = e.accelerationIncludingGravity;
  if (!a || a.x == null) return;
  gotMotion = true;
  // Gravity estimate = slow low-pass of the raw reading. Its direction is "up" for the phone whatever the sign
  // convention (Android reports +g at rest, iOS −g): accelerating upward always grows the reading along it.
  if (!grav) grav = [a.x, a.y, a.z];
  const k = rising ? 0.005 : 0.05;
  grav[0] += (a.x - grav[0]) * k; grav[1] += (a.y - grav[1]) * k; grav[2] += (a.z - grav[2]) * k;
  const gm = Math.hypot(grav[0], grav[1], grav[2]) || G;
  const up = ((a.x - grav[0]) * grav[0] + (a.y - grav[1]) * grav[1] + (a.z - grav[2]) * grav[2]) / gm / G;
  const now = performance.now();
  if (now < refractUntil) return;
  if (!rising) {
    if (up > FLICK_START_G) { rising = true; peak = up; riseAt = now; }
  } else {
    if (up > peak) peak = up;
    if (up < peak * 0.5 || now - riseAt > 180) {
      rising = false; refractUntil = now + FLICK_REFRACT_MS;
      emitFlick(peak);
    }
  }
}
function emitFlick(g) {
  g = Math.round(clamp(g, 0, 6) * 100) / 100;
  pendingFlick = Math.max(pendingFlick, g);
  motion.lastFlick = g;
  try { motion.onFlick && motion.onFlick(g); } catch (err) { console.error(err); }
}
/** A flick from the touch fallback (swipe up) goes through the same path. */
export function injectFlick(g) { emitFlick(g); }
/** Strongest flick since the previous call (g above rest), then reset. */
export function takeFlick() { const f = pendingFlick; pendingFlick = 0; return f; }

function listen() {
  if (listening) return;
  listening = true;
  addEventListener('deviceorientation', onOrientation);
  addEventListener('devicemotion', onMotion);
}
function setStatus(s) {
  if (motion.status === s) return;
  motion.status = s;
  if (s === 'granted') savePrefs({ motionOk: true });
  try { motion.onChange && motion.onChange(s); } catch (err) { console.error(err); }
}

/**
 * Ask for motion access. On iOS this MUST run inside a tap handler (DeviceMotionEvent.requestPermission).
 * Resolves to the new status. Safe to call again.
 */
export async function requestMotion() {
  if (!env.hasOrientation && !env.hasMotion) { setStatus('unavailable'); return motion.status; }
  if (env.needsMotionTap) {
    try {
      const asks = [DeviceMotionEvent.requestPermission()];
      if (typeof DeviceOrientationEvent !== 'undefined' && typeof DeviceOrientationEvent.requestPermission === 'function') asks.push(DeviceOrientationEvent.requestPermission());
      const res = await Promise.all(asks);
      if (res.some((r) => r !== 'granted')) { setStatus('denied'); return motion.status; }
    } catch { setStatus('denied'); return motion.status; }
  }
  listen();
  if (gotOrientation || gotMotion) { setStatus('granted'); return motion.status; }
  // Android and desktop: no prompt; sensors either deliver events or they do not exist.
  await new Promise((r) => setTimeout(r, 900));
  setStatus(gotOrientation || gotMotion ? 'granted' : 'unavailable');
  return motion.status;
}
/** Without a tap: start listening where no permission prompt exists (Android), to learn whether sensors work. */
export async function probeMotion() {
  if (motion.status !== 'unknown') return motion.status;
  if (env.needsMotionTap) return motion.status; // iOS: needs the tap
  return requestMotion();
}
/** The current pose becomes 0,0 ("hold the phone like a pan" / "hold flat"). */
export function calibrate() {
  zero = { beta: motion.raw.beta, gamma: motion.raw.gamma };
  motion.calibrated = true;
  motion.tilt.x = 0; motion.tilt.y = 0;
  grav = null;
}
export const sensorsUsable = () => motion.status === 'granted' && gotOrientation;
export const flickUsable = () => motion.status === 'granted' && gotMotion;

// ---------------------------------------------------------------- Move (Glide Academy): hand velocity in the screen plane
// The phone's linear acceleration (gravity removed by the browser, or by a slow low-pass of the raw reading) is
// rotated into the screen frame (screen orientation) and integrated into a velocity that leaks back to 0 within
// ~0.3 s, so it never drifts: hold still and the glider holds its line. Braking at the end of a move would swing
// the velocity past 0 (the glider would bounce back), so a velocity that the braking itself pushes through 0 is
// clamped at 0 and the rest of that braking is ignored for a moment. Optionally the gyroscope joins in: a wrist
// that turns while the hand moves reads as the same direction (its sign and scale are learned in calibration).
const MOVE_TAU = 0.3;          // s: velocity leak while coasting
const MOVE_BRAKE_TAU = 0.12;   // s: faster leak while braking
const MOVE_LOCK_MS = 220;      // ignore the braking tail after a stop
const MOVE_OUT_DEAD = 0.04;    // output dead-zone (tx/ty)
const GYRO_DEAD = 4;           // deg/s
export const move = {
  v: { x: 0, y: 0 },           // integrated velocity, m/s, screen frame (x right, y up), before the learned signs
  rot: { x: 0, y: 0 },         // rotation rate seen as movement, deg/s, screen frame
  source: '',                  // 'linear' (acceleration) | 'gravity' (accelerationIncludingGravity − low-pass) | ''
  events: 0,
  noise: 0,
};
const DEFAULT_CAL = { sx: 1, sy: 1, gain: 3, dead: 0.15, kx: 0, ky: 0, angle: null };
export const moveCal = () => ({ ...DEFAULT_CAL, ...(prefs.moveCal || {}) });
let mLast = 0, gLP = null;
const lock = { x: 0, y: 0 }, lockSign = { x: 0, y: 0 }, bias = { x: 0, y: 0 };
const BIAS_TAU = 2;           // s: a steady offset (sensor bias, a phone held tilted) is learned and removed
const recorders = new Set();

/** Device-plane vector → screen frame for the current screen orientation (x right, y up). */
function toScreen(x, y) {
  const a = screenAngle();
  if (a === 90) return [-y, x];
  if (a === 180) return [-x, -y];
  if (a === 270) return [y, -x];
  return [x, y];
}
function axisStep(k, a, dt, now, dead) {
  // slow bias tracker: only while the reading is near the bias (not during a deliberate move)
  if (Math.abs(a - bias[k]) < 0.6) bias[k] += (a - bias[k]) * (1 - Math.exp(-dt / BIAS_TAU));
  a -= bias[k];
  a = Math.abs(a) <= dead ? 0 : a - Math.sign(a) * dead; // soft dead-zone: sensor noise never moves the glider
  if (now < lock[k] && Math.sign(a) === -lockSign[k]) a = 0;
  const v = move.v[k];
  const nv = v + a * dt;
  if (v !== 0 && a !== 0 && Math.sign(a) !== Math.sign(v) && Math.sign(nv) !== Math.sign(v)) {
    move.v[k] = 0; lock[k] = now + MOVE_LOCK_MS; lockSign[k] = Math.sign(v);
    return;
  }
  const braking = a !== 0 && Math.sign(a) !== Math.sign(nv);
  move.v[k] = nv * Math.exp(-dt / (braking ? MOVE_BRAKE_TAU : MOVE_TAU));
  if (Math.abs(move.v[k]) < 1e-4) move.v[k] = 0;
}
function stepMove(e) {
  const now = typeof e.timeStamp === 'number' && e.timeStamp > 0 ? e.timeStamp : performance.now();
  // e.interval is in ms (spec; old iOS reported seconds)
  const iv = e.interval > 0 ? (e.interval < 1 ? e.interval : e.interval / 1000) : 1 / 60;
  const dt = mLast ? clamp((now - mLast) / 1000, 0.001, 0.05) : clamp(iv, 0.001, 0.05);
  mLast = now;
  let ax = null, ay = null;
  const lin = e.acceleration, aig = e.accelerationIncludingGravity;
  if (lin && lin.x != null && lin.y != null) { ax = lin.x; ay = lin.y; move.source = 'linear'; }
  else if (aig && aig.x != null && aig.y != null) {
    const z = aig.z || 0;
    if (!gLP) gLP = [aig.x, aig.y, z];
    const k = 1 - Math.exp(-dt / 0.5);
    gLP[0] += (aig.x - gLP[0]) * k; gLP[1] += (aig.y - gLP[1]) * k; gLP[2] += (z - gLP[2]) * k;
    ax = aig.x - gLP[0]; ay = aig.y - gLP[1]; move.source = 'gravity';
  }
  if (ax == null) return;
  move.events++;
  const cal = moveCal();
  const [sx, sy] = toScreen(ax, ay);
  axisStep('x', sx, dt, now, cal.dead);
  axisStep('y', sy, dt, now, cal.dead);
  const rr = e.rotationRate;
  if (rr && rr.beta != null && rr.gamma != null) {
    // moving right swings the phone about its long (y) axis, moving up about its short (x) axis
    const [rx, ry] = toScreen(rr.gamma, rr.beta);
    move.rot.x = Math.abs(rx) < GYRO_DEAD ? 0 : rx; move.rot.y = Math.abs(ry) < GYRO_DEAD ? 0 : ry;
  }
  recorders.forEach((r) => r(sx, sy, dt));
}
/** Steering from Move, −1..1 per axis (the game reads 0.6 as full steering). */
export function readMove() {
  const c = moveCal();
  const gyroOk = c.angle === screenAngle();
  const vx = c.sx * move.v.x + (gyroOk ? c.kx * move.rot.x : 0);
  const vy = c.sy * move.v.y + (gyroOk ? c.ky * move.rot.y : 0);
  const out = (v) => { const o = clamp(v * c.gain, -1, 1); return Math.abs(o) < MOVE_OUT_DEAD ? 0 : o; };
  return { x: out(vx), y: out(vy) };
}
export const moveUsable = () => motion.status === 'granted' && gotMotion && move.events > 0;
export function resetMove() { move.v.x = move.v.y = 0; move.rot.x = move.rot.y = 0; lock.x = lock.y = 0; }

/**
 * Calibration (practice): "hold still" measures the sensor noise, then each direction move measures the hand's
 * speed and the sign the sensor reports for it, and how the gyroscope follows.
 */
export function moveCalibration() {
  const cal = { ...DEFAULT_CAL };
  const peaks = {};
  const pairs = { x: [], y: [] };
  const record = (ms, onSample) => new Promise((resolve) => {
    recorders.add(onSample);
    setTimeout(() => { recorders.delete(onSample); resolve(); }, ms);
  });
  return {
    /** Hold still: noise → dead-zone; false when no motion events arrive. */
    async still(ms = 1200) {
      const xs = [], ys = [];
      const before = move.events;
      await record(ms, (sx, sy) => { xs.push(sx); ys.push(sy); });
      if (move.events - before < 5 || !xs.length) return false;
      const stat = (v) => { const m = v.reduce((a, b) => a + b, 0) / v.length; return [m, Math.sqrt(v.reduce((a, b) => a + (b - m) ** 2, 0) / v.length)]; };
      const [mx, sdx] = stat(xs), [my, sdy] = stat(ys);
      bias.x = mx; bias.y = my;                 // a steady offset while still is sensor bias
      move.noise = Math.max(sdx, sdy);
      cal.dead = clamp(3 * move.noise, 0.08, 0.6);
      resetMove();
      return true;
    },
    /** One direction ('up' | 'down' | 'left' | 'right'): resolves with the peak speed in m/s (> 0: the sensor
     * agrees with the direction, < 0: it reports the opposite sign), or 0 when no clear move was seen. */
    async direction(dir, ms = 3500) {
      const axis = dir === 'up' || dir === 'down' ? 'y' : 'x';
      const want = dir === 'up' || dir === 'right' ? 1 : -1;
      const saved = prefs.moveCal;
      prefs.moveCal = { ...cal, sx: 1, sy: 1, kx: 0, ky: 0 }; // raw velocity while measuring
      resetMove();
      let peak = 0, done = false;
      await new Promise((resolve) => {
        let timer = 0;
        const r = () => {
          const v = move.v[axis];
          if (Math.abs(v) > Math.abs(peak)) peak = v;
          if (Math.abs(v) > 0.03) pairs[axis].push([v * want, move.rot[axis] * want]);
          if (!done && Math.abs(peak) > 0.12 && Math.abs(v) < Math.abs(peak) * 0.15) { done = true; finish(); } // peak, then stop
        };
        const finish = () => { recorders.delete(r); clearTimeout(timer); resolve(); };
        timer = setTimeout(finish, ms);
        recorders.add(r);
      });
      prefs.moveCal = saved;
      peaks[dir] = Math.abs(peak) > 0.12 ? peak * want : 0;
      return peaks[dir];
    },
    /** Learned signs, gain and gyroscope blend; saved to prefs. */
    finish() {
      const sgn = (a, b) => ((a || 0) + (b || 0) >= 0 ? 1 : -1);
      cal.sy = sgn(peaks.up, peaks.down);
      cal.sx = sgn(peaks.right, peaks.left);
      const speeds = Object.values(peaks).map(Math.abs).filter((v) => v > 0);
      const mean = speeds.length ? speeds.reduce((a, b) => a + b, 0) / speeds.length : 0.5;
      // full steering (0.6) at ~40 % of a comfortable move's peak speed, so the glider follows the whole move
      cal.gain = clamp(1.5 / mean, 1.5, 10);
      for (const k of ['x', 'y']) {
        let vr = 0, rr = 0, vv = 0;
        for (const [v, r] of pairs[k]) { vr += v * r; rr += r * r; vv += v * v; }
        const corr = rr > 0 && vv > 0 ? vr / Math.sqrt(rr * vv) : 0;
        // the gyroscope only joins in when it clearly turns with the hand (half weight)
        cal['k' + k] = Math.abs(corr) > 0.6 && pairs[k].length >= 6 ? 0.5 * (vr / rr) * (k === 'x' ? cal.sx : cal.sy) : 0;
      }
      cal.angle = screenAngle();
      savePrefs({ moveCal: cal });
      resetMove();
      return { ...cal, peaks: { ...peaks } };
    },
  };
}
