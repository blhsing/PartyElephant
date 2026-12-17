// Party Elephant phone page: the Jingle Rally item boxes (no DOM, runs under node for the tests). Mirrors the TV (RallyItemBoxes.cs):
// every box sits on the road at its spot, tilted to the road surface (slope and bank), turning slowly about the surface normal; the sim
// says which boxes are down (view `ib`: 30-bit words, box b is down when (ib[b / 30] >> (b % 30)) & 1; null = every box is up). A box
// that goes down bulges and shrinks away; one that comes back pops up with a little overshoot.
// Box index order (the same as RallyFrame.Ib): the main loop's boxes, then each shortcut piece's boxes (pieces[1..]) in file order.

/** Wrapping styles as on the TV (RallyTrackScene.BoxStyles order); the GLB keys of models3d.js are 'rallyBox<style>' and 'rallyBoxRisky'. */
export const BOX_STYLES = 7;
/** Seconds of the take (bulge, then shrink to nothing) and of the pop back in. */
export const BOX_TAKE = 0.2, BOX_POP = 0.5;
/** Slow turn about the road normal (rad/s). */
export const BOX_SPIN = 0.5;

/** Every item box of the track (main loop first, then the shortcut pieces), seated on its road: ground point, surface frame, style key. */
export function itemBoxSpots(model) {
  const out = [];
  const pieces = model.pieces || [model];
  for (let k = 0; k < pieces.length; k++) {
    const piece = pieces[k];
    for (const b of piece.data.itemBoxes || []) {
      const s = piece.sAtU(b.u), d = (b.lateral || 0) * piece.positionAt(s, 0).half;
      const p = piece.positionAt(s, d);
      const e = 0.6;
      const a = piece.positionAt(s + e, d), c = piece.positionAt(s - e, d), l = piece.positionAt(s, d - e), r = piece.positionAt(s, d + e);
      const T = [a.x - c.x, a.y - c.y, a.z - c.z], R = [r.x - l.x, r.y - l.y, r.z - l.z];
      // normal = R x T (up on a flat road)
      let N = [R[1] * T[2] - R[2] * T[1], R[2] * T[0] - R[0] * T[2], R[0] * T[1] - R[1] * T[0]];
      const nl = Math.hypot(...N) || 1; N = N.map((v) => v / nl);
      if (N[1] < 0) N = N.map((v) => -v);
      const i = out.length;
      const style = b.risky ? -1 : (i * 5 + Math.floor((b.u || 0) * 13)) % BOX_STYLES;
      out.push({ i, x: p.x, y: p.y, z: p.z, n: N, t: T, risky: !!b.risky, key: b.risky ? 'rallyBoxRisky' : 'rallyBox' + style, style });
    }
  }
  return out;
}

/** Whether box i is down in the view's `ib` words (null / missing = up). */
export function boxDown(ib, i) {
  if (!ib) return false;
  const w = ib[(i / 30) | 0];
  return typeof w === 'number' && ((w >> (i % 30)) & 1) === 1;
}

/** Scale of box i at time t (s) for its down flag; `anim` keeps the last flag and when it changed (a box first seen is drawn as it is). */
export function boxScale(anim, i, down, t) {
  let a = anim[i];
  if (!a) a = anim[i] = { down, at: -1e9 };
  else if (a.down !== down) { a.down = down; a.at = t; }
  const since = t - a.at;
  if (down) {
    const bulge = 0.07;
    return since < bulge ? 1 + 0.18 * Math.max(0, since) / bulge : Math.max(0, 1.18 * (1 - (since - bulge) / (BOX_TAKE - bulge)));
  }
  if (since >= BOX_POP) return 1;
  const q = Math.max(0, since) / BOX_POP, c1 = 1.9, c3 = c1 + 1, u = q - 1;
  return Math.max(0, 1 + c3 * u * u * u + c1 * u * u);           // ease-out-back: about 12 % over, then settles
}

/**
 * The view's drawAt / fit angles for a box turned by `spin` about its surface normal: the rotation A * Ry(spin) (A: Y -> normal, Z -> the
 * road direction) written as Ry(-yaw) * Rx(pitch) * Rz(roll). Returns { yaw, pitch, roll }.
 */
export function boxAngles(spot, spin) {
  const N = spot.n, T = spot.t;
  const tn = T[0] * N[0] + T[1] * N[1] + T[2] * N[2];
  let Z = [T[0] - N[0] * tn, T[1] - N[1] * tn, T[2] - N[2] * tn];
  const zl = Math.hypot(...Z) || 1; Z = Z.map((v) => v / zl);
  const X = [N[1] * Z[2] - N[2] * Z[1], N[2] * Z[0] - N[0] * Z[2], N[0] * Z[1] - N[1] * Z[0]];      // X = Y x Z
  const cs = Math.cos(spin), ss = Math.sin(spin);
  const c0 = [cs * X[0] - ss * Z[0], cs * X[1] - ss * Z[1], cs * X[2] - ss * Z[2]];
  const c2 = [ss * X[0] + cs * Z[0], ss * X[1] + cs * Z[1], ss * X[2] + cs * Z[2]];
  // R = Ry(a) Rx(b) Rz(c): R12 = -sin b, R02 = sin a cos b, R22 = cos a cos b, R10 = cos b sin c, R11 = cos b cos c
  const b = Math.asin(Math.max(-1, Math.min(1, -c2[1])));
  const a = Math.atan2(c2[0], c2[2]);
  const c = Math.atan2(c0[1], N[1]);
  return { yaw: -a, pitch: b, roll: c };
}

// ---------------------------------------------------------------- the own kart's take, predicted
/** The sim's touch (JingleRally.TouchBoxes, KartTouch.Footprint): the box's centre within this many metres of the kart's footprint rectangle,
 *  and within BOX_TOUCH_DY of the kart's height. */
export const BOX_TOUCH_R = 0.5, BOX_TOUCH_DY = 2.2;
/** A box the own kart took on the phone and the server never showed down within this long (ms: a round trip plus the longest stall of the
 *  online link, 200-860 ms seen on Azure) is put back: the server did not count the touch. */
export const BOX_CONFIRM_MS = 1600;

/** Whether a kart at x, y, z heading psi with footprint `shape` ({ hl, hw }: half length and width, kartbody.js) touches box spot `b`. */
export function kartTouchesBox(shape, x, y, z, psi, b) {
  if (Math.abs(y - b.y) > BOX_TOUCH_DY) return false;
  const fx = Math.sin(psi), fz = -Math.cos(psi), dx = b.x - x, dz = b.z - z;
  const along = dx * fx + dz * fz, side = -dx * fz + dz * fx;
  const ca = along - Math.max(-shape.hl, Math.min(shape.hl, along)), cs = side - Math.max(-shape.hw, Math.min(shape.hw, side));
  return ca * ca + cs * cs <= BOX_TOUCH_R * BOX_TOUCH_R;
}

/**
 * The boxes as the phone shows them: the server's `ib` plus the own kart's takes, predicted. The server's word comes a round trip after the
 * shown kart drove through a box (and the online link stalls for up to a second now and then), while a taken box is back after 1 s
 * (JingleRally.BoxRespawnTicks): on the phone a touched box often stayed in place, or vanished long after the kart had gone. Now the box
 * goes the moment the shown kart touches it and stays gone until the server has shown it down and then up again (its respawn); a take the
 * server never confirms (the kart missed it there) comes back after BOX_CONFIRM_MS.
 */
export class BoxPredict {
  constructor() { this.ib = null; this.taken = new Map(); this.words = null; }
  /** Every view's `ib` (null = every box up). */
  server(ib) {
    this.ib = ib;
    for (const [i, t] of this.taken) {
      if (boxDown(ib, i)) t.seen = true;
      else if (t.seen) this.taken.delete(i);           // the server's respawn
    }
    this.words = null;
  }
  /** The shown kart this frame (KartSim: x, y, z, psi, body.shape) against the boxes near it; `spots` from itemBoxSpots. */
  touch(spots, k, nowMs) {
    for (const [i, t] of this.taken) if (!t.seen && nowMs - t.at > BOX_CONFIRM_MS) { this.taken.delete(i); this.words = null; }
    const shape = k.body && k.body.shape;
    if (!shape) return;
    for (const b of spots) {
      if (Math.abs(b.x - k.x) > 4 || Math.abs(b.z - k.z) > 4) continue;
      if (this.down(b.i) || !kartTouchesBox(shape, k.x, k.y, k.z, k.psi, b)) continue;
      this.taken.set(b.i, { at: nowMs, seen: false });
      this.words = null;
    }
  }
  down(i) { return this.taken.has(i) || boxDown(this.ib, i); }
  /** The `ib` words to draw: the server's with the predicted takes set. */
  shown() {
    if (!this.taken.size) return this.ib;
    if (this.words) return this.words;
    const w = this.ib ? this.ib.slice() : [];
    for (const i of this.taken.keys()) { const n = (i / 30) | 0; while (w.length <= n) w.push(0); w[n] |= 1 << (i % 30); }
    return (this.words = w);
  }
  reset() { this.ib = null; this.taken.clear(); this.words = null; }
}
