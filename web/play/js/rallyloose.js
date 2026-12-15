// Party Elephant phone page: Jingle Rally's loose props (no DOM, runs under node for the tests). The server moves them (JingleRally.Props.cs);
// the phone draws them where the server has them, interpolated between views, as the TV does (RallyLooseLayer.cs), and its kart predictor
// treats the heavy ones as solid where they lie (rallykart.js _loose).
//
// Track JSON `loose` rows (RallyLooseProps, plain track; mirrorLooseRow for the mirrored one):
//   [kind 0 log / 1 stones / 2 present, variant, x, y, z (the collider centre), yaw (the art's Godot yaw: its long axis points along (cos yaw, -sin yaw)),
//    scale (a present: its height), halfLength, halfWidth, radius (the collider: a rounded box, a log a capsule), height, mass (kart units), axisOffset
//    (the art's origin lies axisOffset behind the centre along the axis)]
// View `lp` (RallyFrame.Lp / RallyView.Lp): the props away from their spots, six integers each: [index, dx cm, dz cm, dy cm, yaw change mrad, log roll
// crad]; null = all on their spots. A prop that leaves the list is back on its spot.

export const LOOSE_KINDS = ['log', 'stones', 'present'];

const wrap = (a) => { a = (a + Math.PI) % (2 * Math.PI); if (a < 0) a += 2 * Math.PI; return a - Math.PI; };

/** RallyTrailProps.MirrorYaw / RallyObstacles: a mirrored track's prop has x negated and its axis turned to (-cos yaw, -sin yaw). */
export function mirrorLooseRow(r) { return [r[0], r[1], -r[2], r[3], r[4], wrap(Math.PI - r[5]), ...r.slice(6)]; }

export function parseLooseRows(rows) {
  return (rows || []).map((a, i) => ({
    i, kind: a[0] | 0, variant: a[1] | 0, x: a[2], y: a[3], z: a[4], yaw: a[5], scale: a[6], hl: a[7], hw: a[8], r: a[9], height: a[10], mass: a[11], off: a[12] || 0,
    psi: wrap(Math.PI / 2 - a[5]), bound: Math.hypot(a[7], a[8]) + a[9],
  }));
}

/** The view's `lp` as numbers (null when absent or malformed). */
export function parseLp(lp) {
  if (!Array.isArray(lp) || lp.length % 6 !== 0) return null;
  return lp.map((v) => (typeof v === 'number' && Number.isFinite(v) ? v | 0 : 0));
}

const HOME = Object.freeze({ dx: 0, dz: 0, dy: 0, dyaw: 0, roll: 0 });

export class LooseProps {
  constructor(rows) {
    this.items = parseLooseRows(rows);
    this.cur = new Map(); this.prev = new Map();
    this.tCur = 0; this.tPrev = 0;
  }

  /** A server view's `lp` arrived at `nowMs`: the poses before it become the previous ones (interpolation runs over one view interval). */
  apply(lp, nowMs) {
    const next = new Map();
    if (lp) for (let n = 0; n + 5 < lp.length; n += 6) {
      const i = lp[n];
      if (i < 0 || i >= this.items.length) continue;
      next.set(i, { dx: lp[n + 1] / 100, dz: lp[n + 2] / 100, dy: lp[n + 3] / 100, dyaw: lp[n + 4] / 1000, roll: lp[n + 5] / 100 });
    }
    this.prev = this.cur; this.cur = next;
    this.tPrev = this.tCur; this.tCur = nowMs;
  }

  /** The offsets of prop i at `nowMs`, eased from the previous view's to the latest one's (a put-back or a jump over 3 m snaps). */
  offsets(i, nowMs) {
    const b = this.cur.get(i) || HOME;
    const a = this.prev.get(i) || HOME;
    if (b === HOME) return HOME;
    if ((b.dx - a.dx) ** 2 + (b.dz - a.dz) ** 2 > 9) return b;
    const span = this.tCur - this.tPrev;
    const t = span > 0 ? Math.min(1, Math.max(0, (nowMs - this.tCur) / span)) : 1;
    return { dx: a.dx + (b.dx - a.dx) * t, dz: a.dz + (b.dz - a.dz) * t, dy: a.dy + (b.dy - a.dy) * t,
      dyaw: a.dyaw + wrap(b.dyaw - a.dyaw) * t, roll: a.roll + wrap(b.roll - a.roll) * t };
  }

  /** Where to draw prop i: the art's origin (x, y, z), its Godot yaw and a log's roll about its axis. */
  drawPose(i, nowMs) {
    const it = this.items[i], o = this.offsets(i, nowMs);
    const yaw = it.yaw + o.dyaw, ax = Math.cos(yaw), az = -Math.sin(yaw);
    const cx = it.x + o.dx, cz = it.z + o.dz;
    return { x: cx - ax * it.off, y: it.y + o.dy, z: cz - az * it.off, yaw, roll: o.roll, cx, cz };
  }

  /** The colliders where the server last had them (the kart predictor's solids): centre, sim heading, size, mass. */
  solid(i) {
    const it = this.items[i], o = this.cur.get(i) || HOME;
    return { x: it.x + o.dx, y: it.y + o.dy, z: it.z + o.dz, psi: wrap(it.psi - o.dyaw), hl: it.hl, hw: it.hw, r: it.r, height: it.height, mass: it.mass, bound: it.bound };
  }
}
