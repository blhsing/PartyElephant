// Party Elephant phone page: motion sensors — permission, calibrated tilt, flick detection.
import { env, clamp, savePrefs } from './base.js';

const FULL_TILT_DEG = 45;      // tilt of 45° from the calibrated pose = 1.0
const FLICK_START_G = 0.45;    // upward acceleration (g above rest) that starts a flick
const FLICK_REFRACT_MS = 450;  // ignore the catch/bounce after a flick
const G = 9.80665;

export const motion = {
  /** 'unknown' (not asked) | 'granted' | 'denied' | 'unavailable' (no sensor events on this device/browser) */
  status: 'unknown',
  tilt: { x: 0, y: 0 },        // calibrated, −1..1: x = roll right, y = pitch nose-up (top edge raised)
  raw: { beta: 0, gamma: 0 },
  acc: null,                   // last accelerationIncludingGravity [x, y, z] in m/s² (device axes), or null
  accAt: 0,                    // performance.now() of that sample
  rawAt: 0,                    // performance.now() of the last deviceorientation sample
  calibrated: false,
  lastFlick: 0,
  onFlick: null,               // (g) => void
  onChange: null,              // status changed
  onCalibrate: null,           // calibrate() was called (a drive screen re-zeroes its steering)
  uiTurn: 0,                   // the controller UI turned in a portrait browser held sideways (orientation lock): 90 | -90 (controlleroverlay.js orientUi)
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
  if (!Number.isFinite(e.beta) || !Number.isFinite(e.gamma)) return;   // a NaN sample would poison tilt/steering for good
  gotOrientation = true;
  motion.raw.beta = e.beta; motion.raw.gamma = e.gamma; motion.rawAt = performance.now();
  if (!motion.calibrated) { zero = { beta: e.beta, gamma: e.gamma }; motion.calibrated = true; }
  let dx = wrap(e.gamma - zero.gamma), dy = wrap(e.beta - zero.beta);
  // gamma flips sign when the phone passes vertical; near-flat poses (pan, steering) stay well inside ±90°.
  // The axes the player sees: the browser's own turn plus the UI's (a phone held sideways in a locked portrait browser, controlleroverlay.js).
  const a = (screenAngle() + (motion.uiTurn || 0) + 720) % 360;
  if (a === 90) [dx, dy] = [dy, -dx];
  else if (a === 270) [dx, dy] = [-dy, dx];
  else if (a === 180) [dx, dy] = [-dx, -dy];
  const k = 0.4; // light smoothing
  motion.tilt.x += (clamp(dx / FULL_TILT_DEG, -1, 1) - motion.tilt.x) * k;
  motion.tilt.y += (clamp(dy / FULL_TILT_DEG, -1, 1) - motion.tilt.y) * k;
}

function onMotion(e) {
  const a = e.accelerationIncludingGravity;
  if (!a || !Number.isFinite(a.x) || !Number.isFinite(a.y) || !Number.isFinite(a.z)) return;
  gotMotion = true;
  motion.acc = [a.x, a.y, a.z]; motion.accAt = performance.now();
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
let asking = null;   // the in-flight requestMotion(), so stacked enable buttons share one permission ask
export function requestMotion() {
  if (motion.status === 'granted') return Promise.resolve(motion.status);
  if (!asking) asking = askMotion().finally(() => { asking = null; });
  return asking;
}
async function askMotion() {
  if (!env.hasOrientation && !env.hasMotion) { setStatus('unavailable'); return motion.status; }
  if (env.needsMotionTap) {
    // iOS: motion and orientation share one permission. Asking for both at once can stack a second
    // native prompt (or reject the second ask), so ask once: motion where it exists, else orientation.
    const ask = typeof DeviceMotionEvent !== 'undefined' && typeof DeviceMotionEvent.requestPermission === 'function'
      ? DeviceMotionEvent.requestPermission()
      : DeviceOrientationEvent.requestPermission();
    try {
      if (await ask !== 'granted') { setStatus('denied'); return motion.status; }
    } catch { setStatus('denied'); return motion.status; }
    listen();
    setStatus('granted');   // the player just granted it; sensor events may still be a moment away
    return motion.status;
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
  try { motion.onCalibrate && motion.onCalibrate(); } catch (err) { console.error(err); }   // Jingle Rally re-zeroes its own wheel angle
  zero = { beta: motion.raw.beta, gamma: motion.raw.gamma };
  motion.calibrated = true;
  motion.tilt.x = 0; motion.tilt.y = 0;
  grav = null;
}
export const sensorsUsable = () => motion.status === 'granted' && gotOrientation;
export const flickUsable = () => motion.status === 'granted' && gotMotion;
