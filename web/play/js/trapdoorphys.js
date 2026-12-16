// Party Elephant phone page: Trapdoor Twirl's own-player movement, a port of TrapdoorTwirl.OnTick's walking, shove lunge, knock-back
// decay and ring walls (no DOM; parity-tested against the C# sim by web/test/predict-test.mjs with web/test/predict-trapdoor.json). Used by
// the own-avatar predictor (ownpredict.js). The server decides the pushing between players, shove hits, the flaps (sliding, falling,
// flings) and respawns. State (sim axes, m, m/s): { x, z, vx, vz, yaw, kbx, kbz, lunge, ldx, ldz, cd, stagger, pb }.
export const HZ = 60, DT = 1 / HZ;
export const PILLAR_RADIUS = 2.2, PLAYER_RADIUS = 0.45, MOVE_SPEED = 4.5, MOVE_RESPONSE = 12;
export const FLAP_CONTROL = 0.35, LUNGE_SPEED = 3, LUNGE_TICKS = 12, SHOVE_COOLDOWN = 120, STAGGER_CONTROL = 0.2, KNOCK_FRICTION = 3.2;
const K = 1 - Math.exp(-MOVE_RESPONSE * DT), KB_DECAY = Math.exp(-KNOCK_FRICTION * DT);
const clampIn = (v) => (Number.isFinite(v) ? Math.max(-1, Math.min(1, v)) : 0);
const wrap = (a) => { a %= Math.PI * 2; if (a > Math.PI) a -= Math.PI * 2; else if (a < -Math.PI) a += Math.PI * 2; return a; };

/** Whether a floor point lies over an open quarter (TrapdoorTwirl.OverFlap's test): sectors k evenly spaced from angle a, each w wide. */
export function overFlap(x, z, a, k, w) {
  if (Math.hypot(x, z) < 1e-4) return false;
  const p = Math.atan2(z, x);
  for (let s = 0; s < k; s++) if (Math.abs(wrap(p - a - s * Math.PI * 2 / k)) <= w / 2) return true;
  return false;
}

/**
 * One tick of a player standing on the floor on packet `inp` ({ sx, sy, b }). env: { ro (outer floor radius), fa (flaps open: > 0),
 * a, k, w (the sectors, for the slope test) }. Mutates and returns `s`.
 */
export function trapStep(s, inp, env) {
  let sx = clampIn(inp.sx), sy = clampIn(inp.sy);
  const l = Math.hypot(sx, sy);
  if (l > 1) { sx /= l; sy /= l; }
  const onSlope = env.fa > 0 && overFlap(s.x, s.z, env.a, env.k, env.w);
  if (s.cd > 0) s.cd--;
  s.kbx *= KB_DECAY; s.kbz *= KB_DECAY;
  const b = inp.b | 0;
  if ((b & 1) && !(s.pb & 1) && s.cd === 0 && !onSlope) {
    if (sx * sx + sy * sy > 0.04) { const n = Math.hypot(sx, sy); s.ldx = sx / n; s.ldz = sy / n; }
    else { s.ldx = Math.cos(s.yaw); s.ldz = Math.sin(s.yaw); }
    s.lunge = LUNGE_TICKS; s.cd = SHOVE_COOLDOWN;
  }
  const grip = (onSlope ? FLAP_CONTROL : 1) * (s.stagger > 0 ? STAGGER_CONTROL : 1);
  if (s.stagger > 0) s.stagger--;
  s.vx += (sx * MOVE_SPEED - s.vx) * K * grip;
  s.vz += (sy * MOVE_SPEED - s.vz) * K * grip;
  s.x += (s.vx + s.kbx) * DT; s.z += (s.vz + s.kbz) * DT;
  if (s.lunge > 0) { s.lunge--; s.x += s.ldx * LUNGE_SPEED * DT; s.z += s.ldz * LUNGE_SPEED * DT; }
  if (s.vx * s.vx + s.vz * s.vz > 0.25) s.yaw = Math.atan2(s.vz, s.vx);
  // the pillar is solid, the outer wall holds
  const r = Math.hypot(s.x, s.z), rMin = PILLAR_RADIUS + PLAYER_RADIUS, rMax = env.ro - PLAYER_RADIUS;
  if (r < rMin) { if (r > 1e-4) { s.x *= rMin / r; s.z *= rMin / r; } else { s.x = rMin; s.z = 0; } }
  else if (r > rMax) { s.x *= rMax / r; s.z *= rMax / r; }
  s.pb = b;
  return s;
}
