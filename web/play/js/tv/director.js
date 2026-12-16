// Party Elephant Online, browser TV view: the broadcast camera for the kart games, a simplified copy of the TV's director and framing rules
// (docs/BROADCAST_HIGHLIGHTS.md): wide by default (the subject kart 13 to 14 m away through a 56 to 62 degree lens, an eighth of the frame
// with the road and the karts round it), a helicopter over the pack every so often, a short medium beat on a strong moment (a pop, a crash,
// a finish), never a near-top-down lens (at most 40 degrees above the subject), never closer than 5 m, never under the ground.
// Who it follows: the leader by default; the fight for the lead when the second kart is within reach; the subject of a strong event for a
// few seconds (an overtake for the lead, a pop, a knock-out, a finish), as the TV's highlight director does (preempting only after a minimum
// shot length unless it is much stronger). The server's camera hint (`cam.f`) wins over the leader when present.
//
//   const d = new Director({ game: 'rally'|'pop', groundAt(x, z, y) -> y|null });
//   const pose = d.update(nowSec, dt, karts, events, hint);   // -> { eye, at, fov, focus, second, kind }
//   karts: [{ id, x, y, z, h, sp, s, pl, b, out }] (h: heading, 0 = north (-z), clockwise; s: state; out: no longer in the game)
//   events: [{ k, p, q, v }] new events since the last call (Rally / Pop event kinds)

export const MAX_ELEV = 40 * Math.PI / 180;      // no lens more than 40 degrees above the subject
export const MIN_DIST = 5;                         // nor closer than 5 m
const DEG = Math.PI / 180;
const wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a));

// event kind -> [priority, shot seconds, framing] (Pop: the TV scales its highlight shots by 0.75)
const PRIO = {
  rally: { finish: [90, 4, 'medium'], lastCall: [85, 3.5, 'wide'], overtake: [70, 3.5, 'wide'], crash: [60, 3, 'medium'], bump: [45, 2.5, 'wide'], landHard: [50, 2.5, 'medium'], jump: [40, 2.5, 'wide'], fell: [55, 3, 'medium'], talent: [35, 2.5, 'wide'], santaGift: [40, 2.5, 'wide'] },
  pop: { win: [100, 5, 'medium'], elim: [92, 3.5, 'medium'], pop: [75, 2.6, 'medium'], steal: [78, 2.6, 'medium'], itemHit: [60, 2.4, 'wide'], snowHit: [62, 2.4, 'wide'], fall: [55, 2.6, 'medium'], talent: [35, 2.2, 'wide'], boost: [25, 2, 'wide'] },
};

export class Director {
  constructor(opts = {}) {
    this.game = opts.game || 'rally';
    this.groundAt = opts.groundAt || null;
    this.center = opts.center || [0, 0, 0];         // Pop: the arena centre (overview shots)
    this.arenaR = opts.arenaR || 60;
    this.shot = null;                                // { kind, focus, second, t0, len, prio, framing }
    this.eye = null; this.at = null; this.fov = 58 * DEG; this.yaw = 0;
    this.lastHeli = 0; this.cutAt = -1; this.t = 0;
  }

  /** Picks the shot: an event shot when strong enough, else the leader / battle, with the helicopter (Rally) or overview (Pop) every so often. */
  choose(now, karts, events, hint) {
    const by = new Map(karts.map((k) => [k.id, k]));
    const alive = karts.filter((k) => !k.out && k.s !== 6);
    const leader = (hint && by.get(hint.f) && !by.get(hint.f).out ? by.get(hint.f) : null) || leaderOf(alive, this.game) || karts[0] || null;
    const cur = this.shot;
    const age = cur ? now - cur.t0 : 1e9;
    // an event shot
    const table = PRIO[this.game] || PRIO.rally;
    let best = null;
    for (const e of events || []) {
      const p = table[e.k]; if (!p) continue;
      let prio = p[0];
      if (this.game === 'rally' && e.k === 'overtake' && e.v !== 1) prio -= 25;        // an overtake for the lead is the one that matters
      if (this.game === 'rally' && e.k === 'finish' && e.v > 3) prio -= 30;
      const subj = by.get(e.p); if (!subj) continue;
      if (!best || prio > best.prio) best = { kind: 'event', focus: e.p, second: typeof e.q === 'number' && e.q >= 0 ? e.q : null, prio, len: p[1], framing: p[2], ev: e.k };
    }
    if (best && best.prio >= 35) {
      const minHold = cur && cur.kind === 'event' ? (cur.prio >= 85 ? 1.5 : 0.8) : 1.5;
      const bar = cur && cur.kind === 'event' ? cur.prio : 0;
      if (!cur || age >= minHold && best.prio >= bar - 5 || best.prio >= bar + 12 || best.prio >= 90) return this.begin(now, best);
    }
    if (cur && cur.kind === 'event' && age < cur.len && by.has(cur.focus)) return cur;
    // the wide shots: the helicopter over the pack (Rally) or the arena overview (Pop) every 12 s (dwell 7 s) when nothing else happens
    const every = this.game === 'pop' ? 14 : 12, dwell = this.game === 'pop' ? 6 : 7;
    if (cur && (cur.kind === 'heli' || cur.kind === 'overview') && age < dwell) return cur;
    if (now - this.lastHeli > every && alive.length > 1 && (!cur || age > 4)) { this.lastHeli = now; return this.begin(now, { kind: this.game === 'pop' ? 'overview' : 'heli', focus: leader && leader.id, second: null, prio: 20, len: dwell }); }
    if (!leader) return cur;
    // the leader, or the fight for the lead (the second kart within 16 m): held at least 4 s unless the leader changed
    const second = rivalOf(leader, alive, this.game);
    const battle = second && dist(leader, second) < 16;
    const kind = battle ? 'battle' : 'leader';
    if (cur && (cur.kind === 'leader' || cur.kind === 'battle') && cur.focus === leader.id && (cur.kind === kind || age < 4)) { cur.second = battle ? second.id : cur.second; return cur; }
    if (cur && (cur.kind === 'leader' || cur.kind === 'battle') && age < 2.5 && by.has(cur.focus) && !by.get(cur.focus).out) return cur;
    return this.begin(now, { kind, focus: leader.id, second: battle ? second.id : null, prio: 10, len: 1e9 });
  }
  begin(now, shot) { this.shot = { ...shot, t0: now }; this.cutAt = now; return this.shot; }

  /** The camera pose for this frame. dt in seconds. */
  update(now, dt, karts, events = [], hint = null) {
    this.t = now;
    const shot = this.choose(now, karts, events, hint);
    const by = new Map(karts.map((k) => [k.id, k]));
    const subj = shot && by.get(shot.focus) || karts[0];
    if (!subj) return null;
    const other = shot && shot.second != null ? by.get(shot.second) : null;
    const want = this.frame(shot ? shot.kind : 'leader', subj, other, shot, now);
    // the limits on the wanted pose: lens floor, elevation, distance
    limit(want, subj, this.groundAt);
    const cut = !this.eye || this.cutAt === now && (dist3(this.eye, want.eye) > 25 || (shot && shot.kind !== this.lastKind));
    this.lastKind = shot && shot.kind;
    if (cut) { this.eye = want.eye.slice(); this.at = want.at.slice(); this.fov = want.fov; }
    else {
      const k = 1 - Math.exp(-dt * (shot && shot.kind === 'event' ? 4 : 2.6)), ka = 1 - Math.exp(-dt * 6);
      for (let i = 0; i < 3; i++) { this.eye[i] += (want.eye[i] - this.eye[i]) * k; this.at[i] += (want.at[i] - this.at[i]) * ka; }
      this.fov += (want.fov - this.fov) * (1 - Math.exp(-dt * 3));
    }
    // the eased pose keeps the limits too (a glide could pass under a hill crest or over the roof)
    const pose = { eye: this.eye, at: this.at, fov: this.fov };
    limit(pose, subj, this.groundAt);
    return { eye: pose.eye, at: pose.at, fov: pose.fov, focus: subj.id, second: other ? other.id : null, kind: shot ? shot.kind : 'leader', ev: shot && shot.ev, cut };
  }

  /** The framing of a shot kind (before the limits). */
  frame(kind, s, o, shot, now) {
    const fwd = (h) => [Math.sin(h), -Math.cos(h)];
    // the yaw behind the subject follows its heading, eased (a spinning kart does not whip the camera round)
    const target = s.sp > 3 || this.game === 'rally' ? s.h : this.yaw;
    if (this.cutAt === now) this.yaw = target; else this.yaw += wrap(target - this.yaw) * 0.04;
    const [fx, fz] = fwd(this.yaw);
    if (kind === 'heli' || kind === 'overview') {
      // a raised wide view round the pack (Rally) or the arena (Pop), turning slowly, 32 degrees down
      const c = kind === 'overview' ? [this.center[0] * 0.5 + s.x * 0.5, s.y, this.center[2] * 0.5 + s.z * 0.5] : [s.x + fx * 6, s.y, s.z + fz * 6];
      const a = this.yaw + Math.PI * 0.75 + (now - (shot ? shot.t0 : now)) * 0.06;
      const d = kind === 'overview' ? Math.min(48, this.arenaR * 0.7) : 30, el = 32 * DEG;
      return { eye: [c[0] + Math.sin(a) * d * Math.cos(el), c[1] + d * Math.sin(el), c[2] - Math.cos(a) * d * Math.cos(el)], at: [c[0], c[1] + 1, c[2]], fov: 60 * DEG };
    }
    if (kind === 'battle' && o) {
      // both karts: from behind the pair, far enough that both fit (13.5 m at least), the aim between them
      const mx = (s.x + o.x) / 2, my = (s.y + o.y) / 2, mz = (s.z + o.z) / 2, sep = dist(s, o);
      const d = Math.max(13.5, sep * 1.25 + 8);
      return { eye: [mx - fx * d, my + d * 0.36, mz - fz * d], at: [mx + fx * 3, my + 1.2, mz + fz * 3], fov: 60 * DEG };
    }
    const medium = kind === 'event' && shot && shot.framing === 'medium' && now - shot.t0 < 1.4;   // the beat on the moment, then wide again
    const d = medium ? 9 : this.game === 'pop' ? 14 : 13.5;
    const h = d * (medium ? 0.34 : 0.33) + 1.2;
    // Pop: a kart that just popped another is filmed from the side a little, so the victim is in the frame
    if (o && kind === 'event') {
      const mx = (s.x * 2 + o.x) / 3, mz = (s.z * 2 + o.z) / 3, dd = Math.max(d, dist(s, o) * 1.2 + 7);
      return { eye: [mx - fx * dd, s.y + dd * 0.36 + 1, mz - fz * dd], at: [mx, s.y + 1.2, mz], fov: (medium ? 56 : 62) * DEG };
    }
    return { eye: [s.x - fx * d, s.y + h, s.z - fz * d], at: [s.x + fx * 4, s.y + 1.2, s.z + fz * 4], fov: (medium ? 54 : 58) * DEG };
  }
}

/** The leader: Rally by place (`pl`, finished karts keep theirs), Pop by place too (alive with the most balloons when no place is known). */
export function leaderOf(karts, game) {
  let best = null;
  for (const k of karts) {
    if (k.out) continue;
    const key = k.pl > 0 ? k.pl : game === 'pop' ? 100 - (k.b ?? 0) : 100;
    if (!best || key < best.key) best = { k, key };
  }
  return best ? best.k : null;
}
function rivalOf(leader, karts, game) {
  if (game === 'pop') { let best = null, bd = 1e9; for (const k of karts) { if (k === leader || k.out) continue; const d = dist(k, leader); if (d < bd) { bd = d; best = k; } } return best; }
  return karts.find((k) => k.pl === (leader.pl || 1) + 1 && !k.out) || null;
}
const dist = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);
const dist3 = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);

/**
 * The TV's three limits on a pose, in place: the lens 1.2 m over the ground under it (groundAt), at most MAX_ELEV above the subject's middle
 * (a lens over it comes down onto the limit at the same distance), and at least MIN_DIST from it (steps back along the ground).
 */
export function limit(pose, s, groundAt) {
  const e = pose.eye, mid = [s.x, s.y + 0.6, s.z];
  let dx = e[0] - mid[0], dy = e[1] - mid[1], dz = e[2] - mid[2];
  let flat = Math.hypot(dx, dz), d = Math.hypot(flat, dy);
  if (d < MIN_DIST) {                                  // too near: back off along the same direction (or behind the kart's heading)
    const k = d > 0.01 ? MIN_DIST / d : 0;
    if (k) { dx *= k; dy *= k; dz *= k; } else { dx = -Math.sin(s.h || 0) * MIN_DIST; dz = Math.cos(s.h || 0) * MIN_DIST; dy = 1.5; }
    flat = Math.hypot(dx, dz); d = Math.hypot(flat, dy);
  }
  if (dy > 0 && Math.atan2(dy, flat) > MAX_ELEV) {      // too steep: down onto the limit, same distance
    const nf = d * Math.cos(MAX_ELEV), ny = d * Math.sin(MAX_ELEV), sc = flat > 0.01 ? nf / flat : 0;
    if (sc) { dx *= sc; dz *= sc; } else { dx = -Math.sin(s.h || 0) * nf; dz = Math.cos(s.h || 0) * nf; }
    dy = ny;
  }
  e[0] = mid[0] + dx; e[1] = mid[1] + dy; e[2] = mid[2] + dz;
  if (groundAt) {
    const g = groundAt(e[0], e[2], e[1] + 40);
    const gy = g == null ? null : typeof g === 'object' ? (g.has ? g.y : null) : g;
    if (gy != null && e[1] < gy + 1.2) e[1] = gy + 1.2;
  }
  return pose;
}
/** Elevation of the lens above the subject's middle (radians) and its distance: for the tests. */
export function poseAngles(pose, s) {
  const dx = pose.eye[0] - s.x, dy = pose.eye[1] - (s.y + 0.6), dz = pose.eye[2] - s.z;
  return { elev: Math.atan2(dy, Math.hypot(dx, dz)), dist: Math.hypot(dx, dy, dz) };
}
