// Party Elephant phone page: Glide Academy's own-glider physics, a port of GlideAcademy.OnTick's steering and tunnel wall (no DOM;
// parity-tested against the C# sim by web/test/predict-test.mjs with web/test/predict-vectors.json). Used by the own-avatar predictor
// (ownpredict.js) so the phone flies its glider at once on the player's tilt; the server still decides bumps between gliders, hits,
// lives and falls. State { x, y, vx, vy } (m, m/s, sim axes: x right, y up).
export const HZ = 60, DT = 1 / HZ;
export const LAT_SPEED = 7, LAT_RESPONSE = 6, TILT_FULL = 0.6, BODY_RADIUS = 0.5;
export const TUNNEL_MIN = 2.2, TUNNEL_TAU = 90, PRACTICE_DIFFICULTY_S = 40;
const K = 1 - Math.exp(-LAT_RESPONSE * DT);

/** GlideAcademy.StartTunnelRadius(n). */
export const startRadius = (n) => 4 + 0.9 * Math.sqrt(Math.max(1, n));
/** GlideAcademy.RadiusAtTick: the tunnel radius (m) at a sim tick, from the start radius r0. */
export function radiusAt(r0, tick, practice = false) {
  const t = practice ? Math.min(tick * DT, PRACTICE_DIFFICULTY_S) : tick * DT;
  return TUNNEL_MIN + (r0 - TUNNEL_MIN) * Math.exp(-t / TUNNEL_TAU);
}

const clampIn = (v) => (Number.isFinite(v) ? Math.max(-1, Math.min(1, v)) : 0);   // the server clamps every `in` field to -1..1

/** One tick of a flying glider on the input packet `inp` ({ tx, ty }) in a tunnel of radius R. Mutates and returns `s`. */
export function glideStep(s, inp, R) {
  let tx = clampIn(inp.tx) / TILT_FULL, ty = clampIn(inp.ty) / TILT_FULL;
  const l = Math.hypot(tx, ty);
  if (l > 1) { tx /= l; ty /= l; }
  s.vx += (tx * LAT_SPEED - s.vx) * K;
  s.vy += (ty * LAT_SPEED - s.vy) * K;
  s.x += s.vx * DT; s.y += s.vy * DT;
  // tunnel wall (the soft bumps between gliders are the server's)
  const lim = Math.max(0.1, R - BODY_RADIUS), d = Math.hypot(s.x, s.y);
  if (d > lim) {
    s.x *= lim / d; s.y *= lim / d;
    const nx = s.x / lim, ny = s.y / lim, vn = s.vx * nx + s.vy * ny;
    if (vn > 0) { s.vx -= nx * vn; s.vy -= ny * vn; }
  }
  return s;
}

/** Bank and pitch (rad) the view draws for a glider velocity (GlideAcademy.Snapshot). */
export const rollOf = (vx) => Math.max(-1, Math.min(1, vx / LAT_SPEED)) * 0.7;
export const pitchOf = (vy) => Math.max(-1, Math.min(1, vy / LAT_SPEED)) * 0.5;
