// Party Elephant phone page: Jingle Rally track model (no DOM, runs under node for the tests).
// A JavaScript port of the query half of RallyTrackModel.cs (src/PartyElephant.Core/Minigames/Rally): the track JSON
// (docs/RALLY_TRACK.md) is baked into the same ~2 m sample table, so project / surface / wall / ground-height answers
// match the server's. The racing line and bot code are not ported (the phone does not need them).
// The main loop is piece 0 (closed); every shortcut route of the track is a child piece (open spline, `pieces[1..]`) with a map of its
// arc length onto the main loop (masterS), as in RallyTrackModel.cs. Elements (rallyelements.js) are baked per piece.
// Conventions as in the docs: X right, Z down on the map (north = -Z), Y up; heading 0 = north, clockwise positive.

import { LooseProps, mirrorLooseRow } from './rallyloose.js';
import { buildElement, isTimedGround, deckDown, trapOpen, platformCentre, platformVelocity } from './rallyelements.js';

export const SURF = { road: 0, snow: 1, deepSnow: 2, ice: 3, icing: 4, boost: 5, verge: 6, mud: 7, slush: 8, oil: 9, jelly: 10, trail: 11 };
/** Constants of RallyVerge (RallyTrack.cs): the soft ground beside the road, no wall. */
export const VERGE = { grip: 0.55, speedCap: 0.62, drag: 0.6, minWidth: 6, defaultMaxDistance: 18 };
/** RallyLand: the most land (m) past the verge limit, and the snow bank at its end where something blocks it (inset of its face, height, thickness).
 *  The land itself comes with the track JSON (`land`, baked by the server). */
export const LAND_WIDTH = 14, BANK_INSET = 1.2, BANK_HEIGHT = 1.1, BANK_THICKNESS = 1.2;
const SURF_IDX = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);
export const surfaceGrip = (s) => [1, 0.72, 0.62, 0.28, 0.4, 1, VERGE.grip, 0.55, 0.5, 0.18, 0.45, 0.86][s] ?? 1;
export const surfaceCap = (s) => [1, 0.8, 0.5, 1, 0.95, 1, VERGE.speedCap, 0.58, 0.72, 1, 0.5, 0.95][s] ?? 1;
/** Extra drag (1/s) of the soft surfaces (the verge and deep snow keep their own in the kart sim). */
export const surfaceDrag = (s) => (s === SURF.mud ? 0.55 : s === SURF.slush ? 0.3 : s === SURF.jelly ? 0.9 : 0);

const TAU = Math.PI * 2;
export function wrapAngle(a) {
  a %= TAU;
  if (a > Math.PI) a -= TAU; else if (a < -Math.PI) a += TAU;
  return a;
}

const MIRRORED_VALUE_KEYS = ['side', 'baseAngle', 'omega', 'cross', 'swing0'];

/** RallyObstacles: the solid roadside props (trunks, posts, snowmen, present piles, a trail's fences and marker poles) the server places; the track
 *  JSON carries them as [kind, variant, x, y, z, r, top, height, yaw]. Kinds: 0 fir, 1 small fir, 2 candy-cane tree, 3 lamp post, 4 lantern, 5 banner
 *  pole, 6 snowman, 7 present pile, 8 present (now a loose prop: rallyloose.js), 9 a landmark's trunk, 10 an arm's hub post, 11 one circle of a
 *  split-rail fence bay (variant 0..4 along it, 2 the middle), 12 a trail marker pole. */
export const OBSTACLE_KINDS = ['fir', 'smallFir', 'candyCane', 'lampPost', 'lantern', 'bannerPole', 'snowman', 'giftPile', 'present', 'landmarkTrunk', 'elementPost', 'trailFence', 'trailMarker', 'critterFixture'];
export const OBSTACLE_CELL = 8, OBSTACLE_BELOW = 1;
export class Obstacles {
  constructor(list) {
    this.items = (list || []).map((a) => ({ kind: a[0], variant: a[1], x: a[2], y: a[3], z: a[4], r: a[5], top: a[6], height: a[7], yaw: a[8] }));
    this.cells = new Map();
    const cell = (v) => Math.floor(v / OBSTACLE_CELL);
    this.items.forEach((o, i) => {
      for (let cx = cell(o.x - o.r - 2); cx <= cell(o.x + o.r + 2); cx++)
        for (let cz = cell(o.z - o.r - 2); cz <= cell(o.z + o.r + 2); cz++) {
          const k = cx + ',' + cz;
          let l = this.cells.get(k);
          if (!l) this.cells.set(k, l = []);
          l.push(i);
        }
    });
  }
  /** Indices (ascending) of the obstacles a kart centred at (x, z) may touch. */
  near(x, z) { return this.cells.get(Math.floor(x / OBSTACLE_CELL) + ',' + Math.floor(z / OBSTACLE_CELL)) || []; }
}

/** RallyTunnelRock: the solid rock and masonry of the tunnel mouths and hills the server builds (change both); the track JSON carries the
 *  blocks as `rocks` [x, z, psi, halfLength, halfWidth, y0, top] (boxes, long axis along (sin psi, -cos psi), corners rounded by ROCK_CORNER)
 *  and the bores as `bores` [piece, s0, s1] (inside a bore the road edges are walls). */
export const ROCK_CELL = 8, ROCK_BELOW = 1, ROCK_CORNER = 0.02, ROCK_PASSES = 3, ROCK_BORE_REACH = 2;
export class TunnelRock {
  constructor(rocks, bores) {
    this.items = (rocks || []).map((a) => ({ x: a[0], z: a[1], psi: a[2], hl: a[3], hw: a[4], y0: a[5], top: a[6], bound: Math.hypot(a[3], a[4]) }));
    this.bores = (bores || []).map((b) => ({ piece: b[0], s0: b[1], s1: b[2] }));
    this.cells = new Map();
    const cell = (v) => Math.floor(v / ROCK_CELL);
    this.items.forEach((o, i) => {
      const b = o.bound + 2;
      for (let cx = cell(o.x - b); cx <= cell(o.x + b); cx++)
        for (let cz = cell(o.z - b); cz <= cell(o.z + b); cz++) {
          const k = cx + ',' + cz;
          let l = this.cells.get(k);
          if (!l) this.cells.set(k, l = []);
          l.push(i);
        }
    });
  }
  /** Indices (ascending) of the blocks a kart centred at (x, z) may touch. */
  near(x, z) { return this.cells.get(Math.floor(x / ROCK_CELL) + ',' + Math.floor(z / ROCK_CELL)) || []; }
  /** True when arc length s of the piece lies in a bore. */
  inBore(piece, s) { return this.bores.some((b) => b.piece === piece && s >= b.s0 && s <= b.s1); }
}

const mirrorYaw = (yaw) => { let a = (2 * Math.PI - yaw) % (2 * Math.PI); if (a < 0) a += 2 * Math.PI; return a - Math.PI; };   // wrap(pi - yaw)

/** RallyTrack.Mirrored(): x negated, left and right swap everywhere (routes, elements and landmarks too). */
export function mirrorTrack(t) {
  const pts = (a) => a.map((p) => ({ ...p, x: -p.x, bank: -(p.bank || 0) }));
  const secs = (a) => a.map((s) => ({ ...s, leftEdge: s.rightEdge || 'verge', rightEdge: s.leftEdge || 'verge' }));
  const zones = (a) => (a || []).map((z) => ({ ...z, latMin: -(z.latMax ?? 1), latMax: -(z.latMin ?? -1) }));
  const lat = (a) => (a || []).map((r) => ({ ...r, lateral: -r.lateral }));
  return {
    ...t, id: t.id + '-mirror',
    points: pts(t.points), sections: secs(t.sections), surfaceZones: zones(t.surfaceZones), respawns: lat(t.respawns), itemBoxes: lat(t.itemBoxes),
    routes: (t.routes || []).map((r) => ({ ...r, points: pts(r.points), sections: secs(r.sections), surfaceZones: zones(r.surfaceZones), respawns: lat(r.respawns), itemBoxes: lat(r.itemBoxes) })),
    elements: (t.elements || []).map((e) => {
      const values = {};
      for (const [k, v] of Object.entries(e.values || {})) values[k] = MIRRORED_VALUE_KEYS.includes(k) ? -v : v;
      return { ...e, latMin: -(e.latMax ?? 1), latMax: -(e.latMin ?? -1), values };
    }),
    landmarks: (t.landmarks || []).map((l) => ({ ...l, x: -l.x, heading: -(l.heading || 0) })),
    // a fence bay's yaw is its rail's direction (RallyTrailProps.MirrorYaw); the rest are turned the other way round
    obstacles: (t.obstacles || []).map((o) => [o[0], o[1], -o[2], o[3], o[4], o[5], o[6], o[7], o[0] === 11 ? mirrorYaw(o[8]) : -o[8]]),
    loose: (t.loose || []).map(mirrorLooseRow),
    rocks: (t.rocks || []).map((o) => [-o[0], o[1], -o[2], o[3], o[4], o[5], o[6]]),
    vergeDraw: (t.vergeDraw || []).map((v) => [v[0], v[1], -v[2], v[3]]),
    land: (t.land || []).map((v) => [v[0], v[1], -v[2], v[3], v[4]]),
  };
}

const FINE = 24;
const SAMPLE = 2;
/** Length (m) of the stretch after a fork and before a rejoin where a kart may change from one road to the other. */
export const MOUTH_LENGTH = 46;

/** One road piece: the main loop (`pieces[0]`, closed) or a shortcut route (open). `pieces` is shared by all of them. */
export class TrackModel {
  constructor(track, parent = null, route = null, pieceIndex = 0) {
    this.parent = parent; this.route = route; this.pieceIndex = pieceIndex; this.pieces = [this];
    if (!parent) {
      this.obstacles = new Obstacles(track.obstacles); this.rock = new TunnelRock(track.rocks, track.bores);
      this.loose = new LooseProps(track.loose);      // the loose props (logs, stones, presents) the server moves: their spots and the poses from the views
      // where the renderer stops a verge short (RallyVergeDraw): [piece, sample, side (-1 left, 1 right), metres from the centreline]
      this.vergeDraw = new Map((track.vergeDraw || []).map((v) => [`${v[0]}:${v[1]}:${v[2]}`, v[3]]));
      // the land beyond the verge (RallyLand): [piece, sample, side (-1 left, 1 right), metres past the verge limit, 1 snow bank + 2 ice]
      this.land = [];
      for (const v of track.land || []) {
        const l = this.land[v[0]] || (this.land[v[0]] = { m: [[], []], f: [[], []] }), i = v[2] < 0 ? 0 : 1;
        l.m[i][v[1]] = v[3]; l.f[i][v[1]] = v[4] | 0;
      }
    }
    this.routeId = route ? route.id : '';
    const open = this.isOpen = !!track.open;
    const D = this.data = {
      ...track,
      points: track.points.map((p) => ({ x: p.x || 0, y: p.y || 0, z: p.z || 0, w: p.w ?? 12, bank: p.bank || 0 })),
      // edges default to the verge as in RallyTrack.cs; vergeLimit null = the track's vergeMaxDistance
      sections: track.sections.map((s) => ({ surface: 'road', leftEdge: 'verge', rightEdge: 'verge', shoulderWidth: 6, vergeLimit: null, vergeGround: 'snow', ceiling: 0, trail: '', ...s })),
      vergeMaxDistance: track.vergeMaxDistance ?? VERGE.defaultMaxDistance,
      surfaceZones: (track.surfaceZones || []).map((z) => ({ latMin: -1, latMax: 1, surface: 'road', ...z })),
      ramps: track.ramps || [], gaps: track.gaps || [], itemBoxes: track.itemBoxes || [],
      checkpoints: track.checkpoints || [], respawns: track.respawns || [],
      elements: track.elements || [], routes: track.routes || [], landmarks: track.landmarks || [],
      grid: { columns: 3, rowSpacing: 7.5, columnSpacing: 5.5, firstRowGap: 6, ...(track.grid || {}) },
      startU: track.startU || 0,
    };
    this.maxVerge = Math.max(D.vergeMaxDistance, ...D.sections.map((s) => s.vergeLimit ?? D.vergeMaxDistance));
    const pts = D.points, n = pts.length, nseg = open ? n - 1 : n;
    const gapSeg = new Array(n).fill(false);
    for (const g of D.gaps) for (let i = Math.round(g.u0); i < Math.round(g.u1); i++) gapSeg[i % n] = true;
    const F = nseg * FINE;
    const fx = new Float64Array(F + 1), fz = new Float64Array(F + 1), fy = new Float64Array(F + 1);
    const fw = new Float64Array(F + 1), fb = new Float64Array(F + 1), fu = new Float64Array(F + 1), fs = new Float64Array(F + 1);
    const dir = (a, b) => { const dx = b.x - a.x, dz = b.z - a.z, l = Math.hypot(dx, dz); return l < 1e-6 ? [0, 0] : [dx / l, dz / l]; };
    for (let i = 0; i < nseg; i++) {
      const i0 = open ? Math.max(i - 1, 0) : (i - 1 + n) % n, i2 = open ? i + 1 : (i + 1) % n, i3 = open ? Math.min(i + 2, n - 1) : (i + 2) % n;
      const p0 = pts[i0], p1 = pts[i], p2 = pts[i2], p3 = pts[i3];
      const c = Math.hypot(p1.x - p2.x, p1.z - p2.z);
      const d1 = dir(p0, p2), d2 = dir(p1, p3);
      const m1 = gapSeg[i] ? 0 : (gapSeg[i0] || i0 === i) ? p2.y - p1.y : (p2.y - p0.y) * 0.5;
      const m2 = gapSeg[i] ? 0 : (gapSeg[i2] || i3 === i2) ? p2.y - p1.y : (p3.y - p1.y) * 0.5;
      for (let k = 0; k < FINE; k++) {
        const t = k / FINE;
        const h00 = 2 * t * t * t - 3 * t * t + 1, h10 = t * t * t - 2 * t * t + t, h01 = -2 * t * t * t + 3 * t * t, h11 = t * t * t - t * t;
        const q = i * FINE + k;
        fx[q] = h00 * p1.x + h10 * d1[0] * c + h01 * p2.x + h11 * d2[0] * c;
        fz[q] = h00 * p1.z + h10 * d1[1] * c + h01 * p2.z + h11 * d2[1] * c;
        fy[q] = h00 * p1.y + h10 * m1 + h01 * p2.y + h11 * m2;
        const sm = t * t * (3 - 2 * t);
        fw[q] = p1.w + (p2.w - p1.w) * sm;
        fb[q] = p1.bank + (p2.bank - p1.bank) * sm;
        fu[q] = i + t;
      }
    }
    if (open) { const pl = pts[n - 1]; fx[F] = pl.x; fz[F] = pl.z; fy[F] = pl.y; fw[F] = pl.w; fb[F] = pl.bank; fu[F] = n - 1; }
    else { fx[F] = fx[0]; fz[F] = fz[0]; fy[F] = fy[0]; fw[F] = fw[0]; fb[F] = fb[0]; fu[F] = n; }
    for (let q = 1; q <= F; q++) fs[q] = fs[q - 1] + Math.hypot(fx[q] - fx[q - 1], fz[q] - fz[q - 1]);
    const L = fs[F];
    const M = Math.max(8, Math.round(L / SAMPLE)), ds = L / M;
    const C = open ? M + 1 : M;
    this.count = C; this.length = L; this._ds = ds;
    const mk = () => new Float64Array(C);
    this.X = mk(); this.Y = mk(); this.Z = mk(); this.Tx = mk(); this.Tz = mk(); this.Half = mk(); this.Bank = mk(); this.S = mk(); this.U = mk();
    let fi = 0;
    for (let k = 0; k < C; k++) {
      const s = k * ds;
      while (fi < F - 1 && fs[fi + 1] < s) fi++;
      const span = fs[fi + 1] - fs[fi];
      const t = span > 1e-6 ? Math.min(1, Math.max(0, (s - fs[fi]) / span)) : 0;
      this.X[k] = fx[fi] + (fx[fi + 1] - fx[fi]) * t; this.Z[k] = fz[fi] + (fz[fi + 1] - fz[fi]) * t;
      this.Y[k] = fy[fi] + (fy[fi + 1] - fy[fi]) * t;
      this.Half[k] = (fw[fi] + (fw[fi + 1] - fw[fi]) * t) * 0.5;
      this.Bank[k] = Math.tan(fb[fi] + (fb[fi + 1] - fb[fi]) * t);
      this.U[k] = fu[fi] + (fu[fi + 1] - fu[fi]) * t;
      this.S[k] = s;
    }
    for (let k = 0; k < C; k++) {
      const a = this._pv(k), b = this._nx(k);
      const dx = this.X[b] - this.X[a], dz = this.Z[b] - this.Z[a], l = Math.hypot(dx, dz);
      this.Tx[k] = dx / l; this.Tz[k] = dz / l;
    }
    this.section = new Int32Array(C);
    for (let k = 0; k < C; k++) {
      let si = D.sections.length - 1;
      for (let j = 0; j < D.sections.length; j++) if (this.U[k] < D.sections[j].u1) { si = j; break; }
      this.section[k] = si;
    }
    this.rampS0 = D.ramps.map((r) => this.sAtU(r.u0));
    this.rampTan = D.ramps.map((r) => Math.tan(r.pitch));
    this.startS = this.sAtU(D.startU);
    const rows = Math.ceil(36 / D.grid.columns);
    this.gridLength = D.grid.firstRowGap + rows * D.grid.rowSpacing;
    if (!parent) {
      this.fromS = this.toS = this.fromRel = 0;
      this.checkpointRel = D.checkpoints.map((c) => this.relToStart(this.sAtU(c.u))).sort((a, b) => a - b);
      this.respawns = D.respawns.map((r) => ({ rel: this.relToStart(this.sAtU(r.u)), lat: r.lateral, s: this.sAtU(r.u) })).sort((a, b) => a.rel - b.rel);
    } else {
      this.fromS = parent.sAtU(route.fromU); this.toS = parent.sAtU(route.toU); this.fromRel = parent.relToStart(this.fromS);
      this.checkpointRel = []; this.respawns = [];
    }
    // elements of this piece
    this.elements = [];
    D.elements.forEach((e, i) => { if ((e.route || '') === this.routeId && e.kind) this.elements.push(buildElement(this, e, i)); });
    this._timed = this.elements.filter((e) => isTimedGround(e.kind));
    // shortcuts are children of the main model
    if (!parent && D.routes.length) {
      const list = [this];
      D.routes.forEach((r, i) => {
        const synth = {
          id: track.id + '/' + r.id, open: true, points: r.points, sections: r.sections, surfaceZones: r.surfaceZones, ramps: r.ramps, gaps: r.gaps,
          checkpoints: r.checkpoints, respawns: r.respawns, itemBoxes: r.itemBoxes, elements: D.elements, grid: D.grid, vergeMaxDistance: D.vergeMaxDistance,
        };
        list.push(new TrackModel(synth, this, r, i + 1));
      });
      for (const p of list) p.pieces = list;
    }
  }

  _nx(k) { return this.isOpen ? Math.min(k + 1, this.count - 1) : (k + 1) % this.count; }
  _pv(k) { return this.isOpen ? Math.max(k - 1, 0) : (k - 1 + this.count) % this.count; }

  wrapS(s) {
    if (this.isOpen) return Math.min(Math.max(s, 0), this.length);
    s %= this.length; return s < 0 ? s + this.length : s;
  }
  relToStart(s) { return this.wrapS(s - this.startS); }
  /** Shortcut: arc length on this road to the equivalent on the main loop (the span it replaces, stretched evenly). Main loop: identity. */
  masterS(s) { return this.parent ? this.fromS + Math.min(1, Math.max(0, s / this.length)) * (this.toS - this.fromS) : s; }
  masterRel(s) { return this.parent ? this.fromRel + Math.min(1, Math.max(0, s / this.length)) * (this.toS - this.fromS) : this.relToStart(s); }

  sAtU(u) {
    const n = this.data.points.length, uMax = this.isOpen ? n - 1 : n;
    u = Math.min(Math.max(u, 0), uMax);
    const last = this.count - 1;
    if (u >= this.U[last]) {
      const span = uMax - this.U[last];
      return span <= 1e-6 ? this.S[last] : this.S[last] + (this.length - this.S[last]) * ((u - this.U[last]) / span);
    }
    let lo = 0, hi = last;
    while (hi - lo > 1) { const mid = (lo + hi) >> 1; if (this.U[mid] <= u) lo = mid; else hi = mid; }
    const t = (u - this.U[lo]) / Math.max(1e-6, this.U[lo + 1] - this.U[lo]);
    return this.S[lo] + (this.S[lo + 1] - this.S[lo]) * t;
  }

  /** Nearest point on the centreline. `hint` = previous seg (fast local search) or -1. `y`: without a usable hint, stretches of road
   *  more than 3.5 m above or below it are avoided (roads that cross at different heights). */
  project(x, z, hint = -1, y = NaN) {
    if (hint >= 0) {
      const b = this._search(x, z, hint - 3, 14);
      if (b.dist <= Math.max(b.half + 14, this.maxVerge + LAND_WIDTH + 2)) return b;
    }
    const useY = Number.isFinite(y);
    let bestK = 0, bd = Infinity;
    for (let k = 0; k < this.count; k += 3) {
      const dx = this.X[k] - x, dz = this.Z[k] - z;
      let d = dx * dx + dz * dz;
      if (useY) { const dy = Math.abs(this.Y[k] - y); if (dy > 3.5) d += 4000 + dy * dy; }
      if (d < bd) { bd = d; bestK = k; }
    }
    return this._search(x, z, bestK - 6, 14);
  }

  _search(x, z, from, count) {
    const M = this.count, X = this.X, Z = this.Z, open = this.isOpen;
    let bd = Infinity, bk = 0, bt = 0;
    for (let c = 0; c < count; c++) {
      const k = open ? Math.min(Math.max(from + c, 0), M - 2) : (((from + c) % M) + M) % M, k2 = this._nx(k);
      const ax = X[k], az = Z[k], bx = X[k2] - ax, bz = Z[k2] - az;
      const l2 = bx * bx + bz * bz;
      const t = l2 > 1e-9 ? Math.min(1, Math.max(0, ((x - ax) * bx + (z - az) * bz) / l2)) : 0;
      const px = ax + bx * t - x, pz = az + bz * t - z, d = px * px + pz * pz;
      if (d < bd) { bd = d; bk = k; bt = t; }
    }
    // RallyTrackModel.Search: the inverse of positionAt (continuous S, T and D at any lateral offset); the segment owns the point when
    // (P - A).T_A >= 0 >= (P - B).T_B, and (P - C(t)).T(t) = 0 is solved on it
    const TX = this.Tx, TZ = this.Tz;
    let f0 = 0, b = -1, a2 = 0;
    for (let it = 0; it < 4; it++) {
      const kb = this._nx(bk);
      const ex = X[kb] - X[bk], ez = Z[kb] - Z[bk], wx = x - X[bk], wz = z - Z[bk], gx = TX[kb] - TX[bk], gz = TZ[kb] - TZ[bk];
      f0 = wx * TX[bk] + wz * TZ[bk];
      const f1 = (x - X[kb]) * TX[kb] + (z - Z[kb]) * TZ[kb];
      const canPrev = open ? bk > 0 : true, canNext = open ? bk < M - 2 : true;
      if (f0 < 0 && canPrev && it < 3) { bk = this._pv(bk); continue; }
      if (f1 > 0 && canNext && it < 3) { bk = this._nx(bk); continue; }
      b = wx * gx + wz * gz - (ex * TX[bk] + ez * TZ[bk]);
      a2 = -(ex * gx + ez * gz);
      break;
    }
    const den = -b + Math.sqrt(Math.max(0, b * b - 4 * a2 * f0));
    bt = den > 1e-9 ? Math.min(1, Math.max(0, 2 * f0 / den)) : (f0 > 0 ? 1 : 0);
    const k1 = this._nx(bk);
    let sx = TX[bk] + (TX[k1] - TX[bk]) * bt, sz = TZ[bk] + (TZ[k1] - TZ[bk]) * bt;
    const sl = Math.hypot(sx, sz); sx /= sl; sz /= sl;
    const cx = X[bk] + (X[k1] - X[bk]) * bt, cz = Z[bk] + (Z[k1] - Z[bk]) * bt;
    const s1 = k1 === 0 ? this.length : this.S[k1];
    const u1 = k1 === 0 ? this.data.points.length : this.U[k1];
    return {
      seg: bk, t: bt, tx: sx, tz: sz, nx: -sz, nz: sx,
      d: (x - cx) * -sz + (z - cz) * sx, dist: Math.sqrt(bd),
      s: this.S[bk] + (s1 - this.S[bk]) * bt, u: this.U[bk] + (u1 - this.U[bk]) * bt,
      half: this.Half[bk] + (this.Half[k1] - this.Half[bk]) * bt,
      bank: this.Bank[bk] + (this.Bank[k1] - this.Bank[bk]) * bt,
      section: this.section[bk],
    };
  }

  surfaceAt(p) {
    if (Math.abs(p.d) > p.half) {
      if (this.edgeAt(p, p.d > 0) !== 'verge') return SURF.deepSnow;
      return Math.abs(p.d) > this.vergeLimit(p.section, p.half) && (this.landFlags(p.seg, p.d > 0 ? 1 : -1) & 2) ? SURF.ice : SURF.verge;      // the ice past a frozen shore
    }
    const lat = p.d / p.half, zs = this.data.surfaceZones;
    for (let i = zs.length - 1; i >= 0; i--) {
      const z = zs[i];
      if (p.u >= z.u0 && p.u <= z.u1 && lat >= z.latMin && lat <= z.latMax) return SURF_IDX(z.surface);
    }
    const sf = SURF_IDX(this.data.sections[p.section].surface);
    // a shortcut's trail starts past its mouths (on top of the main road it is the road's asphalt): RallyTrackModel.SurfaceAt
    if (sf === SURF.trail && this.isOpen && (p.s < MOUTH_LENGTH || p.s > this.length - MOUTH_LENGTH)) return SURF.road;
    return sf;
  }

  edgeAt(p, right) { const s = this.data.sections[p.section]; return right ? s.rightEdge : s.leftEdge; }

  /** Distance from the centreline (m) where the verge of a section ends (RallyTrackModel.VergeLimit). */
  vergeLimit(section, half) { return Math.max(this.data.sections[section].vergeLimit ?? this.data.vergeMaxDistance, half + VERGE.minWidth); }
  /** Metres of land (RallyLand) past the verge limit at sample k on side sgn (-1 left, 1 right): RallyTrackModel.LandAt. */
  landAt(k, sgn) {
    const n = this.count; k = this.isOpen ? Math.min(Math.max(k, 0), n - 1) : ((k % n) + n) % n;
    return (this.parent || this).land?.[this.pieceIndex]?.m[sgn < 0 ? 0 : 1][k] ?? 0;
  }
  /** The land's flags at sample k on side sgn: 1 a snow bank ends it (BankAt), 2 ice past a frozen shore's verge (IceAt), 4 the bank is
   *  not drawn (another deck's side is the stop: BankDrawnAt). */
  landFlags(k, sgn) {
    const n = this.count; k = this.isOpen ? Math.min(Math.max(k, 0), n - 1) : ((k % n) + n) % n;
    return (this.parent || this).land?.[this.pieceIndex]?.f[sgn < 0 ? 0 : 1][k] ?? 0;
  }
  /** RallyTrackModel.BankFace: the face of the snow bank beside the position (m from the centreline), or Infinity. */
  bankFace(p, right) {
    const d = right ? p.d : -p.d;
    if (d <= p.half || !(this.landFlags(p.seg, right ? 1 : -1) & 1)) return Infinity;
    for (const g of this.data.gaps) if (p.u > g.u0 && p.u < g.u1) return Infinity;
    const face = this.groundLimit(p, right) - BANK_INSET;
    return d > face + BANK_THICKNESS ? Infinity : face;
  }
  /** RallyTrackModel.LandAtS: the land at arc length s (interpolated between the samples, as positionAt). */
  landAtS(s, sgn) {
    s = this.wrapS(s);
    const a = Math.min(this.isOpen ? this.count - 2 : this.count - 1, Math.floor(s / this._ds)), b = this._nx(a);
    const sb = b === 0 ? this.length : this.S[b], t = Math.min(1, Math.max(0, (s - this.S[a]) / (sb - this.S[a])));
    const la = this.landAt(a, sgn), lb = this.landAt(b, sgn);
    return la + (lb - la) * t;
  }
  /** Where the drivable ground beside a verge ends at sample k on side sgn: the verge limit plus the land (RallyTrackModel.GroundLimitAt). */
  groundLimitAt(k, sgn) {
    const n = this.count, i = this.isOpen ? Math.min(Math.max(k, 0), n - 1) : ((k % n) + n) % n;
    return this.vergeLimit(this.section[i], this.Half[i]) + this.landAt(i, sgn);
  }
  /** RallyTrackModel.GroundLimit: the end of the drivable ground at a projected position, on the right or the left, interpolated between the samples. */
  groundLimit(p, right) {
    const sgn = right ? 1 : -1, a = this.landAt(p.seg, sgn), b = this.landAt(this._nx(p.seg), sgn);
    return this.vergeLimit(p.section, p.half) + a + (b - a) * p.t;
  }
  /** RallyTrackModel.OutOfBounds: past the end of the verge and its land (a gap, an open edge or a trapdoor is a real drop, not this). */
  outOfBounds(p) {
    for (const g of this.data.gaps) if (p.u > g.u0 && p.u < g.u1) return false;
    if (Math.abs(p.d) <= p.half) return false;
    const right = p.d > 0;
    if (this.edgeAt(p, right) !== 'verge') return false;
    return Math.abs(p.d) > this.groundLimit(p, right);
  }
  /** How far the verge of sample k is drawn on side sgn (drawing only; the physics keeps vergeLimit). Infinity = to the verge limit. */
  drawnVerge(k, sgn) { return (this.parent || this).vergeDraw?.get(`${this.pieceIndex}:${k}:${sgn}`) ?? Infinity; }

  /** Lateral extent of the drivable ground [left (negative), right]: wall at the road edge, the verge limit, +-Infinity for an open edge.
   *  For the renderer. */
  groundExtent(p) {
    const s = this.data.sections[p.section];
    const v = (e, sign) => (e === 'verge' ? sign * this.groundLimit(p, sign > 0) : e === 'wall' ? sign * p.half : e === 'shoulder' ? sign * (p.half + s.shoulderWidth) : sign * Infinity);
    return [v(s.leftEdge, -1), v(s.rightEdge, 1)];
  }

  /** Lateral limits of what a kart centre may reach (negative left, positive right); infinite where the side is open. */
  wallLimits(p) {
    const s = this.data.sections[p.section];
    const l = s.leftEdge === 'wall' ? -p.half : s.leftEdge === 'shoulder' ? -(p.half + s.shoulderWidth) : s.leftEdge === 'verge' ? -this.bankFace(p, false) : -Infinity;
    const r = s.rightEdge === 'wall' ? p.half : s.rightEdge === 'shoulder' ? p.half + s.shoulderWidth : s.rightEdge === 'verge' ? this.bankFace(p, true) : Infinity;
    return [l, r];
  }

  /** Static ground (gaps, open edges, past the end of a verge). */
  hasGround(p) {
    for (const g of this.data.gaps) if (p.u > g.u0 && p.u < g.u1) return false;
    const s = this.data.sections[p.section];
    if (p.d > p.half + 0.8 && s.rightEdge === 'open') return false;
    if (p.d < -(p.half + 0.8) && s.leftEdge === 'open') return false;
    if (p.d > p.half && s.rightEdge === 'verge' && p.d > this.groundLimit(p, true)) return false;      // past the verge and its land: out of bounds, the kart is put back
    if (p.d < -p.half && s.leftEdge === 'verge' && -p.d > this.groundLimit(p, false)) return false;
    return true;
  }

  /** Ground at clock time t (seconds): the static ground plus a lowered drawbridge or a moving platform in its gap, minus an open trapdoor. */
  hasGroundAt(p, t) {
    let g = this.hasGround(p);
    if (!this._timed.length) return g;
    const lat = p.d / Math.max(p.half, 0.01);
    for (const e of this._timed) {
      if (p.s < e.s0 - 0.01 || p.s > e.s1 + 0.01) continue;
      if (e.kind === 'drawbridge') { if (!g && Math.abs(p.d) <= p.half && deckDown(e, t)) g = true; }
      else if (e.kind === 'movingPlatform') { if (!g && Math.abs(p.d) <= p.half && Math.abs(p.s - platformCentre(e, t)) <= e.length * 0.5) g = true; }
      else if (e.kind === 'trapdoor') { if (g && lat >= e.latMin && lat <= e.latMax && trapOpen(e, t)) g = false; }
    }
    return g;
  }

  /** Velocity (m/s along the road) of the moving platform under the position, 0 when there is none. */
  platformVelocityAt(p, t) {
    for (const e of this._timed) {
      if (e.kind === 'movingPlatform' && p.s >= e.s0 - 0.01 && p.s <= e.s1 + 0.01 && Math.abs(p.s - platformCentre(e, t)) <= e.length * 0.5) return platformVelocity(e, t);
    }
    return 0;
  }

  /** Height of the roof above the road (m), 0 = open sky. */
  ceilingAt(p) { return this.data.sections[p.section].ceiling || 0; }

  _ramp(u, s) {
    const rs = this.data.ramps;
    for (let i = 0; i < rs.length; i++) if (u >= rs[i].u0 && u <= rs[i].u1) return [this.rampTan[i] * (s - this.rampS0[i]), this.rampTan[i]];
    return [0, 0];
  }

  groundHeight(p) {
    const a = p.seg, b = this._nx(a);
    const y = this.Y[a] + (this.Y[b] - this.Y[a]) * p.t;
    const bank = this.Bank[a] + (this.Bank[b] - this.Bank[a]) * p.t;
    const d = Math.min(Math.max(p.d, -p.half - 8), p.half + 8);
    return y + bank * d + this._ramp(p.u, p.s)[0];
  }

  baseHeight(p) { const a = p.seg, b = this._nx(a); return this.Y[a] + (this.Y[b] - this.Y[a]) * p.t; }

  /** Slope along the direction of travel including the jump ramps. */
  slope(p) {
    const a = p.seg, b = this._nx(a);
    return (this.Y[b] - this.Y[a]) / this._ds + this._ramp(p.u, p.s)[1];
  }

  /** Slope of the road itself, without the jump ramps: the part that pulls on a kart. */
  roadSlope(p) { const a = p.seg, b = this._nx(a); return (this.Y[b] - this.Y[a]) / this._ds; }

  /** Centre position, tangent, half width, height at arc length s plus lateral offset d. */
  positionAt(s, d) {
    s = this.wrapS(s);
    const M = this.count;
    const a = Math.min(this.isOpen ? M - 2 : M - 1, Math.floor(s / this._ds)), b = this._nx(a);
    const sb = b === 0 ? this.length : this.S[b];
    const t = Math.min(1, Math.max(0, (s - this.S[a]) / (sb - this.S[a])));
    const cx = this.X[a] + (this.X[b] - this.X[a]) * t, cz = this.Z[a] + (this.Z[b] - this.Z[a]) * t;
    let tx = this.Tx[a] + (this.Tx[b] - this.Tx[a]) * t, tz = this.Tz[a] + (this.Tz[b] - this.Tz[a]) * t;
    const tl = Math.hypot(tx, tz); tx /= tl; tz /= tl;
    const bank = this.Bank[a] + (this.Bank[b] - this.Bank[a]) * t;
    const uu = this.U[a] + ((b === 0 ? this.data.points.length : this.U[b]) - this.U[a]) * t;
    return {
      x: cx - tz * d, z: cz + tx * d, tx, tz, half: this.Half[a] + (this.Half[b] - this.Half[a]) * t,
      y: this.Y[a] + (this.Y[b] - this.Y[a]) * t + bank * d + this._ramp(uu, s)[0],
      u: uu, section: this.section[a],
    };
  }

  gridSlot(slot) {
    const g = this.data.grid, row = Math.floor(slot / g.columns), col = slot % g.columns;
    const lat = (col - (g.columns - 1) / 2) * g.columnSpacing;
    const stagger = col % 2 === 1 ? g.rowSpacing * 0.5 : 0;
    return [this.wrapS(this.startS - (g.firstRowGap + row * g.rowSpacing + stagger)), lat];
  }
}
