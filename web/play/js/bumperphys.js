// Party Elephant phone page: Bumper Bash's own-ball movement, a port of BumperBash.OnTick's controls (roll, charge, dash, the A-held
// rule), rolling drag and ice friction (no DOM; parity-tested against the C# sim by web/test/predict-test.mjs with
// web/test/predict-bumper.json). Used by the own-avatar predictor (ownpredict.js). The server decides ball-ball collisions, pop-ups,
// landings, falling off the ice and respawns. State (sim axes x, z; m, m/s, rad/s):
// { x, z, vx, vz, wx, wy, wz, cd, cdLen, act, charge, held, since, seen }.
export const HZ = 60, DT = 1 / HZ;
export const BALL_RADIUS = 0.6, ACCEL = 11, DRAG = 1.4, CHARGE_TICKS = 60, DASH_MIN = 5, DASH_MAX = 13;
export const COOLDOWN_MIN = 1.0, COOLDOWN_MAX = 2.2, HEAVY_MIN = 0.2, HEAVY_MAX = 0.5, CHARGE_MOVE = 0.4, HOLD_TIMEOUT = 30;
export const ICE_FRICTION = 0.05, GRAVITY = 9.8;
const DAMP = Math.exp(-DRAG * DT), BLEED = Math.exp(-3 * DT);
const I1 = (2 / 3) * BALL_RADIUS * BALL_RADIUS;            // hollow sphere, unit mass
const clampIn = (v) => (Number.isFinite(v) ? Math.max(-1, Math.min(1, v)) : 0);

export const chargeLevel = (ticks) => { const h = Math.min(ticks, CHARGE_TICKS) / CHARGE_TICKS; return h * h; };
const dashSpeed = (c) => DASH_MIN + (DASH_MAX - DASH_MIN) * c;
const cooldownTicks = (c) => Math.round((COOLDOWN_MIN + (COOLDOWN_MAX - COOLDOWN_MIN) * c) * HZ);
const heavyTicks = (c) => Math.round((HEAVY_MIN + (HEAVY_MAX - HEAVY_MIN) * c) * HZ);

/** Kinetic friction at the bottom contact (BumperBash.SlipImpulse), at most maxJ per unit mass. */
function slip(s, maxJ) {
  const R = BALL_RADIUS;
  const ux = s.vx + s.wz * R, uz = s.vz - s.wx * R;      // v + w x (0, -R, 0), horizontal part
  const sl = Math.hypot(ux, uz);
  if (sl < 1e-4) return;
  const k = 1 + R * R / I1, j = Math.min(maxJ, sl / k);
  const ix = -ux / sl * j, iz = -uz / sl * j;
  s.vx += ix; s.vz += iz;
  s.wx += (-R * iz) / I1; s.wz += (R * ix) / I1;           // (0, -R, 0) x imp / I
}

/** One tick of a rolling ball (on the ice, not popped) on packet `inp` ({ sx, sy, b, seq }). Mutates and returns `s`. */
export function bumperStep(s, inp) {
  if (s.cd > 0) s.cd--;
  if (s.act > 0) s.act--;
  // A counts as held from a packet with A until a packet without it (BumperBash.UpdateHeld)
  const seq = inp.seq | 0, b = inp.b | 0;
  const unknown = seq === 0 && b === 0 && !inp.sx && !inp.sy;
  if (!unknown && seq !== s.seen) { s.seen = seq; s.since = 0; s.held = (b & 1) !== 0; }
  else { s.since++; if (s.held && s.since > HOLD_TIMEOUT) { s.held = false; s.charge = 0; } }
  let sx = clampIn(inp.sx), sy = clampIn(inp.sy);
  const l = Math.hypot(sx, sy);
  if (l > 1) { sx /= l; sy /= l; }
  const charging = s.charge > 0, f = ACCEL * (charging ? CHARGE_MOVE : 1) * DT;
  const dvx = sx * f, dvz = sy * f;
  s.vx += dvx; s.vz += dvz;
  s.wx += dvz / BALL_RADIUS; s.wz += -dvx / BALL_RADIUS;    // UnitY x (dv.x, 0, dv.z) / R
  if (charging) {
    const top = ACCEL / DRAG * CHARGE_MOVE, sp = Math.hypot(s.vx, s.vz);
    if (sp > top) { const k = Math.max(top / sp, BLEED); s.vx *= k; s.vz *= k; s.wx *= k; s.wy *= k; s.wz *= k; }
  }
  if (s.held && s.cd === 0) { if (s.charge < CHARGE_TICKS) s.charge++; }
  else if (!s.held && s.charge > 0) {
    const c = chargeLevel(s.charge);
    let dx, dz;
    if (sx * sx + sy * sy > 0.04) { const n = Math.hypot(sx, sy); dx = sx / n; dz = sy / n; }
    else if (s.vx * s.vx + s.vz * s.vz > 0.01) { const n = Math.hypot(s.vx, s.vz); dx = s.vx / n; dz = s.vz / n; }
    else { dx = 1; dz = 0; }
    const d = dashSpeed(c);
    s.vx += dx * d; s.vz += dz * d;
    s.cd = s.cdLen = cooldownTicks(c);
    s.act = heavyTicks(c);
    s.charge = 0;
  }
  // rolling resistance and ice friction, then move
  s.vx *= DAMP; s.vz *= DAMP; s.wx *= DAMP; s.wy *= DAMP; s.wz *= DAMP;
  slip(s, ICE_FRICTION * GRAVITY * DT);
  s.x += s.vx * DT; s.z += s.vz * DT;
  return s;
}
