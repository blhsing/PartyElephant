// Party Elephant phone page: Jingle Rally track model (no DOM, runs under node for the tests).
// A JavaScript port of the query half of RallyTrackModel.cs (src/PartyElephant.Core/Minigames/Rally): the track JSON
// (docs/RALLY_TRACK.md) is baked into the same ~2 m sample table, so project / surface / wall / ground-height answers
// match the server's. The racing line and bot code are not ported (the phone does not need them).
// Conventions as in the docs: X right, Z down on the map (north = -Z), Y up; heading 0 = north, clockwise positive.

export const SURF = { road: 0, snow: 1, deepSnow: 2, ice: 3, icing: 4, boost: 5, verge: 6 };
/** Constants of RallyVerge (RallyTrack.cs): the soft ground beside the road, no wall. */
export const VERGE = { grip: 0.55, speedCap: 0.62, drag: 0.6, minWidth: 6, defaultMaxDistance: 18 };
const SURF_IDX = (s) => (typeof s === 'number' ? s : SURF[s] ?? 0);
export const surfaceGrip = (s) => [1, 0.72, 0.62, 0.28, 0.4, 1, VERGE.grip][s] ?? 1;
export const surfaceCap = (s) => [1, 0.8, 0.5, 1, 0.95, 1, VERGE.speedCap][s] ?? 1;

const TAU = Math.PI * 2;
export function wrapAngle(a) {
  a %= TAU;
  if (a > Math.PI) a -= TAU; else if (a < -Math.PI) a += TAU;
  return a;
}

/** RallyTrack.Mirrored(): x negated, left and right swap everywhere. */
export function mirrorTrack(t) {
  return {
    ...t, id: t.id + '-mirror',
    points: t.points.map((p) => ({ ...p, x: -p.x, bank: -(p.bank || 0) })),
    sections: t.sections.map((s) => ({ ...s, leftEdge: s.rightEdge || 'verge', rightEdge: s.leftEdge || 'verge' })),
    surfaceZones: (t.surfaceZones || []).map((z) => ({ ...z, latMin: -(z.latMax ?? 1), latMax: -(z.latMin ?? -1) })),
    respawns: (t.respawns || []).map((r) => ({ ...r, lateral: -r.lateral })),
    itemBoxes: (t.itemBoxes || []).map((b) => ({ ...b, lateral: -b.lateral })),
  };
}

const FINE = 24;
const SAMPLE = 2;

export class TrackModel {
  constructor(track) {
    const D = this.data = {
      ...track,
      points: track.points.map((p) => ({ x: p.x || 0, y: p.y || 0, z: p.z || 0, w: p.w ?? 12, bank: p.bank || 0 })),
      // edges default to the verge as in RallyTrack.cs; vergeLimit null = the track's vergeMaxDistance
      sections: track.sections.map((s) => ({ surface: 'road', leftEdge: 'verge', rightEdge: 'verge', shoulderWidth: 6, vergeLimit: null, vergeGround: 'snow', ...s })),
      vergeMaxDistance: track.vergeMaxDistance ?? VERGE.defaultMaxDistance,
      surfaceZones: (track.surfaceZones || []).map((z) => ({ latMin: -1, latMax: 1, surface: 'road', ...z })),
      ramps: track.ramps || [], gaps: track.gaps || [], itemBoxes: track.itemBoxes || [],
      checkpoints: track.checkpoints || [], respawns: track.respawns || [],
      grid: { columns: 3, rowSpacing: 7.5, columnSpacing: 5.5, firstRowGap: 6, ...(track.grid || {}) },
      startU: track.startU || 0,
    };
    this.maxVerge = Math.max(D.vergeMaxDistance, ...D.sections.map((s) => s.vergeLimit ?? D.vergeMaxDistance));
    const pts = D.points, n = pts.length;
    const gapSeg = new Array(n).fill(false);
    for (const g of D.gaps) for (let i = Math.round(g.u0); i < Math.round(g.u1); i++) gapSeg[i % n] = true;
    const F = n * FINE;
    const fx = new Float64Array(F + 1), fz = new Float64Array(F + 1), fy = new Float64Array(F + 1);
    const fw = new Float64Array(F + 1), fb = new Float64Array(F + 1), fu = new Float64Array(F + 1), fs = new Float64Array(F + 1);
    const dir = (a, b) => { const dx = b.x - a.x, dz = b.z - a.z, l = Math.hypot(dx, dz); return l < 1e-6 ? [0, 0] : [dx / l, dz / l]; };
    for (let i = 0; i < n; i++) {
      const p0 = pts[(i - 1 + n) % n], p1 = pts[i], p2 = pts[(i + 1) % n], p3 = pts[(i + 2) % n];
      const c = Math.hypot(p1.x - p2.x, p1.z - p2.z);
      const d1 = dir(p0, p2), d2 = dir(p1, p3);
      const i0 = (i - 1 + n) % n, i2 = (i + 1) % n;
      const m1 = gapSeg[i] ? 0 : gapSeg[i0] ? p2.y - p1.y : (p2.y - p0.y) * 0.5;
      const m2 = gapSeg[i] ? 0 : gapSeg[i2] ? p2.y - p1.y : (p3.y - p1.y) * 0.5;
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
    fx[F] = fx[0]; fz[F] = fz[0]; fy[F] = fy[0]; fw[F] = fw[0]; fb[F] = fb[0]; fu[F] = n;
    for (let q = 1; q <= F; q++) fs[q] = fs[q - 1] + Math.hypot(fx[q] - fx[q - 1], fz[q] - fz[q - 1]);
    const L = fs[F];
    const M = Math.max(8, Math.round(L / SAMPLE)), ds = L / M;
    this.count = M; this.length = L;
    const mk = () => new Float64Array(M);
    this.X = mk(); this.Y = mk(); this.Z = mk(); this.Tx = mk(); this.Tz = mk(); this.Half = mk(); this.Bank = mk(); this.S = mk(); this.U = mk();
    let fi = 0;
    for (let k = 0; k < M; k++) {
      const s = k * ds;
      while (fi < F - 1 && fs[fi + 1] < s) fi++;
      const span = fs[fi + 1] - fs[fi];
      const t = span > 1e-6 ? (s - fs[fi]) / span : 0;
      this.X[k] = fx[fi] + (fx[fi + 1] - fx[fi]) * t; this.Z[k] = fz[fi] + (fz[fi + 1] - fz[fi]) * t;
      this.Y[k] = fy[fi] + (fy[fi + 1] - fy[fi]) * t;
      this.Half[k] = (fw[fi] + (fw[fi + 1] - fw[fi]) * t) * 0.5;
      this.Bank[k] = Math.tan(fb[fi] + (fb[fi + 1] - fb[fi]) * t);
      this.U[k] = fu[fi] + (fu[fi + 1] - fu[fi]) * t;
      this.S[k] = s;
    }
    for (let k = 0; k < M; k++) {
      const a = (k - 1 + M) % M, b = (k + 1) % M;
      const dx = this.X[b] - this.X[a], dz = this.Z[b] - this.Z[a], l = Math.hypot(dx, dz);
      this.Tx[k] = dx / l; this.Tz[k] = dz / l;
    }
    this.section = new Int32Array(M);
    for (let k = 0; k < M; k++) {
      let si = D.sections.length - 1;
      for (let j = 0; j < D.sections.length; j++) if (this.U[k] < D.sections[j].u1) { si = j; break; }
      this.section[k] = si;
    }
    this.rampS0 = D.ramps.map((r) => this.sAtU(r.u0));
    this.rampTan = D.ramps.map((r) => Math.tan(r.pitch));
    this.startS = this.sAtU(D.startU);
    const rows = Math.ceil(36 / D.grid.columns);
    this.gridLength = D.grid.firstRowGap + rows * D.grid.rowSpacing;
    this.checkpointRel = D.checkpoints.map((c) => this.relToStart(this.sAtU(c.u))).sort((a, b) => a - b);
    const rs = D.respawns.map((r) => ({ rel: this.relToStart(this.sAtU(r.u)), lat: r.lateral, s: this.sAtU(r.u) })).sort((a, b) => a.rel - b.rel);
    this.respawns = rs;
  }

  wrapS(s) { s %= this.length; return s < 0 ? s + this.length : s; }
  relToStart(s) { return this.wrapS(s - this.startS); }

  sAtU(u) {
    const n = this.data.points.length;
    u = Math.min(Math.max(u, 0), n);
    const last = this.count - 1;
    if (u >= this.U[last]) {
      const span = n - this.U[last];
      return span <= 1e-6 ? this.S[last] : this.S[last] + (this.length - this.S[last]) * ((u - this.U[last]) / span);
    }
    let lo = 0, hi = last;
    while (hi - lo > 1) { const mid = (lo + hi) >> 1; if (this.U[mid] <= u) lo = mid; else hi = mid; }
    const t = (u - this.U[lo]) / Math.max(1e-6, this.U[lo + 1] - this.U[lo]);
    return this.S[lo] + (this.S[lo + 1] - this.S[lo]) * t;
  }

  /** Nearest point on the centreline. `hint` = previous seg (fast local search) or -1. */
  project(x, z, hint = -1) {
    if (hint >= 0) {
      const b = this._search(x, z, hint - 3, 14);
      if (b.dist <= Math.max(b.half + 14, this.maxVerge + 2)) return b;
    }
    let bestK = 0, bd = Infinity;
    for (let k = 0; k < this.count; k += 3) {
      const dx = this.X[k] - x, dz = this.Z[k] - z, d = dx * dx + dz * dz;
      if (d < bd) { bd = d; bestK = k; }
    }
    return this._search(x, z, bestK - 6, 14);
  }

  _search(x, z, from, count) {
    const M = this.count, X = this.X, Z = this.Z;
    let bd = Infinity, bk = 0, bt = 0;
    for (let c = 0; c < count; c++) {
      const k = (((from + c) % M) + M) % M, k2 = (k + 1) % M;
      const ax = X[k], az = Z[k], bx = X[k2] - ax, bz = Z[k2] - az;
      const l2 = bx * bx + bz * bz;
      const t = l2 > 1e-9 ? Math.min(1, Math.max(0, ((x - ax) * bx + (z - az) * bz) / l2)) : 0;
      const px = ax + bx * t - x, pz = az + bz * t - z, d = px * px + pz * pz;
      if (d < bd) { bd = d; bk = k; bt = t; }
    }
    const k1 = (bk + 1) % M;
    let sx = X[k1] - X[bk], sz = Z[k1] - Z[bk];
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
    if (Math.abs(p.d) > p.half) return this.edgeAt(p, p.d > 0) === 'verge' ? SURF.verge : SURF.deepSnow;
    const lat = p.d / p.half, zs = this.data.surfaceZones;
    for (let i = zs.length - 1; i >= 0; i--) {
      const z = zs[i];
      if (p.u >= z.u0 && p.u <= z.u1 && lat >= z.latMin && lat <= z.latMax) return SURF_IDX(z.surface);
    }
    return SURF_IDX(this.data.sections[p.section].surface);
  }

  edgeAt(p, right) { const s = this.data.sections[p.section]; return right ? s.rightEdge : s.leftEdge; }

  /** Distance from the centreline (m) where the verge of a section ends (RallyTrackModel.VergeLimit). */
  vergeLimit(section, half) { return Math.max(this.data.sections[section].vergeLimit ?? this.data.vergeMaxDistance, half + VERGE.minWidth); }

  /** Lateral extent of the drivable ground [left (negative), right]: wall at the road edge, the verge limit, +-Infinity for an open edge.
   *  For the renderer. */
  groundExtent(p) {
    const s = this.data.sections[p.section];
    const v = (e, sign) => (e === 'verge' ? sign * this.vergeLimit(p.section, p.half) : e === 'wall' ? sign * p.half : e === 'shoulder' ? sign * (p.half + s.shoulderWidth) : sign * Infinity);
    return [v(s.leftEdge, -1), v(s.rightEdge, 1)];
  }

  /** Lateral limits of what a kart centre may reach (negative left, positive right); infinite where the side is open. */
  wallLimits(p) {
    const s = this.data.sections[p.section];
    const l = s.leftEdge === 'wall' ? -p.half : s.leftEdge === 'shoulder' ? -(p.half + s.shoulderWidth) : -Infinity;
    const r = s.rightEdge === 'wall' ? p.half : s.rightEdge === 'shoulder' ? p.half + s.shoulderWidth : Infinity;
    return [l, r];
  }

  hasGround(p) {
    for (const g of this.data.gaps) if (p.u > g.u0 && p.u < g.u1) return false;
    const s = this.data.sections[p.section];
    if (p.d > p.half + 0.8 && s.rightEdge === 'open') return false;
    if (p.d < -(p.half + 0.8) && s.leftEdge === 'open') return false;
    if (p.d > p.half && s.rightEdge === 'verge' && p.d > this.vergeLimit(p.section, p.half)) return false;      // past the end of the verge: the kart falls and is carried back
    if (p.d < -p.half && s.leftEdge === 'verge' && -p.d > this.vergeLimit(p.section, p.half)) return false;
    return true;
  }

  _ramp(u, s) {
    const rs = this.data.ramps;
    for (let i = 0; i < rs.length; i++) if (u >= rs[i].u0 && u <= rs[i].u1) return [this.rampTan[i] * (s - this.rampS0[i]), this.rampTan[i]];
    return [0, 0];
  }

  groundHeight(p) {
    const a = p.seg, b = (a + 1) % this.count;
    const y = this.Y[a] + (this.Y[b] - this.Y[a]) * p.t;
    const bank = this.Bank[a] + (this.Bank[b] - this.Bank[a]) * p.t;
    const d = Math.min(Math.max(p.d, -p.half - 8), p.half + 8);
    return y + bank * d + this._ramp(p.u, p.s)[0];
  }

  baseHeight(p) { const a = p.seg, b = (a + 1) % this.count; return this.Y[a] + (this.Y[b] - this.Y[a]) * p.t; }

  slope(p) {
    const a = p.seg, b = (a + 1) % this.count;
    return (this.Y[b] - this.Y[a]) / (this.length / this.count) + this._ramp(p.u, p.s)[1];
  }

  /** Centre position, tangent, half width at arc length s plus lateral offset d. */
  positionAt(s, d) {
    s = this.wrapS(s);
    const M = this.count;
    const a = Math.min(M - 1, Math.floor(s / (this.length / M))), b = (a + 1) % M;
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
