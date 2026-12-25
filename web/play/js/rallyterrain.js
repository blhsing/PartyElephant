// Party Elephant phone page: Jingle Rally's ground beyond the roads, a JS port of the TV's height field (game/src/Minigames/Rally/Logic/
// RallyTerrainField.cs: rolling snow hills pushed down around every road with a cornice drop past the verge, embankments under raised roads,
// ravines under the gaps, flat frozen lakes and a wall of mountains at the rim) and of its tint (RallyTerrain.Tint), so the phone's textured
// levels stand the track in the same landscape as the TV instead of above a flat plane. Same noise, same seed (the track id), same numbers
// (float64 here, float32 on the TV: centimetres apart at most).
//   const tf = new TerrainField(model);  tf.height(x, z) -> { h, kind, lake };  tf.tint(x, z, h, kind, lake) -> [r, g, b] (sRGB 0..1)
//   buildTerrainGeo(tf, { cell, farCell, near, surf }) -> { near: Geo, far: Geo }   (gl3d Geo; colour alpha = 2 + texture layer, see rally3d.js)
import { Geo } from './gl3d.js';

export const CELL = 4, CORNICE = 1.3, RIM = 260;
export const K_SNOW = 0, K_GRASS = 1, K_FROZEN = 2, K_ROCK = 3;
const GRID = 24;
const smooth = (t) => { t = Math.min(1, Math.max(0, t)); return t * t * (3 - 2 * t); };
const lerp = (a, b, t) => a + (b - a) * t;
const key = (ix, iz) => ix * 65536 + iz;

function h2(x, y, seed) {
  let h = (Math.imul(x, 374761393) + Math.imul(y, 668265263) + Math.imul(seed, 1274126177)) >>> 0;
  h = Math.imul(h ^ (h >>> 13), 1274126177) >>> 0;
  return ((h ^ (h >>> 16)) & 0xffffff) / 0x1000000;
}
function noise(x, z, seed) {
  const ix = Math.floor(x), iz = Math.floor(z);
  let fx = x - ix, fz = z - iz;
  fx = fx * fx * (3 - 2 * fx); fz = fz * fz * (3 - 2 * fz);
  const a = h2(ix, iz, seed), b = h2(ix + 1, iz, seed), c = h2(ix, iz + 1, seed), d = h2(ix + 1, iz + 1, seed);
  return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
}

/** The TV's seed: the track id's characters folded as in RallyTrackScene (a * 31 + c, int32), positive. */
export function trackSeed(id) {
  let a = 17;
  for (const ch of String(id || '')) a = (Math.imul(a, 31) + ch.charCodeAt(0)) | 0;
  return a & 0x7fffffff;
}

/** RallyTerrainField.PitHalf: the ravine under a gap is as wide as the ground on both sides of it (the land too). */
function pitHalf(p, sa, sb, half) {
  let w = half + 7.5;
  for (let i = 0; i < p.count; i++) {
    if (Math.min(Math.abs(p.S[i] - sa), Math.abs(p.S[i] - sb)) > 4 || p.data.gaps.some((g) => p.U[i] > g.u0 && p.U[i] < g.u1)) continue;
    w = Math.max(w, Math.max(p.groundLimitAt(i, -1), p.groundLimitAt(i, 1)) + 1);
  }
  return w;
}

const KIND = { grass: K_GRASS, frozen: K_FROZEN, rock: K_ROCK };

export class TerrainField {
  constructor(main, seed = trackSeed(main.data.id), rim = RIM) {
    this.seed = seed; this.rim = rim;
    const s = this.s = [];
    let x0 = Infinity, x1 = -Infinity, z0 = Infinity, z1 = -Infinity;
    this.pits = [];
    for (const p of main.pieces) {
      const D = p.data, inGap = (u) => D.gaps.some((g) => u > g.u0 && u < g.u1);
      for (let i = 0; i < p.count; i++) {
        // the drivable ground beside a verge ends at the land's end (RallyLand): the cornice drops there, on each side its own; the box stays the verge's
        const sec = p.section[i], lim = p.vergeLimit(sec, p.Half[i]), limL = p.groundLimitAt(i, -1), limR = p.groundLimitAt(i, 1);
        const smp = { x: p.X[i], y: p.Y[i], z: p.Z[i], lim: Math.max(limL, limR), limL, limR, half: p.Half[i], tx: p.Tx[i], tz: p.Tz[i], bank: p.Bank[i], kind: KIND[D.sections[sec].vergeGround] ?? K_SNOW, ground: !inGap(p.U[i]) };
        s.push(smp);
        x0 = Math.min(x0, smp.x - lim); x1 = Math.max(x1, smp.x + lim); z0 = Math.min(z0, smp.z - lim); z1 = Math.max(z1, smp.z + lim);
      }
      for (const g of D.gaps) {
        const pa = p.positionAt(p.sAtU(g.u0), 0), pb = p.positionAt(p.sAtU(g.u1), 0);
        const len = Math.hypot(pb.x - pa.x, pb.z - pa.z);
        if (len < 0.5) continue;
        this.pits.push({ cx: (pa.x + pb.x) / 2, cz: (pa.z + pb.z) / 2, tx: (pb.x - pa.x) / len, tz: (pb.z - pa.z) / len, hl: len / 2, hw: pitHalf(p, p.sAtU(g.u0), p.sAtU(g.u1), Math.max(pa.half, pb.half)), floor: Math.min(pa.y, pb.y) - 24 });
      }
    }
    this.minX = x0; this.maxX = x1; this.minZ = z0; this.maxZ = z1;
    this.grid = new Map();
    s.forEach((m, i) => { const k = key(Math.floor(m.x / GRID), Math.floor(m.z / GRID)); let l = this.grid.get(k); if (!l) this.grid.set(k, l = []); l.push(i); });
    this.cx = (x0 + x1) / 2; this.cz = (z0 + z1) / 2; this.rx = (x1 - x0) / 2 + rim; this.rz = (z1 - z0) / 2 + rim;
  }

  fbm(x, z, scale, oct) {
    let s = 0, amp = 0.5, f = scale, tot = 0;
    for (let o = 0; o < oct; o++) { s += noise(x * f, z * f, this.seed + o * 17) * amp; tot += amp; amp *= 0.5; f *= 2.05; }
    return s / tot;
  }
  refY(m, x, z) {
    const lat = -(x - m.x) * m.tz + (z - m.z) * m.tx;
    return m.y + m.bank * Math.min(Math.max(lat, -m.half - 8), m.half + 8);
  }
  rimDist(x, z) {
    const dx = Math.max(0, Math.abs(x - this.cx) - (this.rx - this.rim)), dz = Math.max(0, Math.abs(z - this.cz) - (this.rz - this.rim));
    return Math.hypot(dx, dz);
  }

  /** Terrain height at (x, z) with the ground kind of the nearest road and the frozen-lake weight: { h, kind, lake }. */
  height(x, z) {
    const rimT = Math.min(1, Math.max(0, this.rimDist(x, z) / this.rim));
    let hills = 1.5 + 7.5 * (this.fbm(x, z, 0.012, 4) - 0.4);
    const ridge = 1 - Math.abs(2 * this.fbm(x + 300, z - 200, 0.006, 3) - 1);
    hills += smooth((rimT - 0.35) / 0.65) * (30 + 70 * ridge);
    let h = hills, kind = K_SNOW, lakeW = 0, best = Infinity, bestE = Infinity, capped = false, drive = Infinity, lake = 0, lakeY = 0;
    const cx = Math.floor(x / GRID), cz = Math.floor(z / GRID), emb = [];
    for (let gx = -3; gx <= 3; gx++) for (let gz = -3; gz <= 3; gz++) {
      const list = this.grid.get(key(cx + gx, cz + gz)); if (!list) continue;
      for (const i of list) {
        const m = this.s[i], d = Math.hypot(x - m.x, z - m.z);
        if (d > m.lim + 40) continue;
        const sLim = -(x - m.x) * m.tz + (z - m.z) * m.tx < 0 ? m.limL : m.limR;      // the side the point is on: its verge and land
        const e = Math.max(0, d - sLim), ry = this.refY(m, x, z);
        const cap = ry - CORNICE + 0.38 * e;
        if (cap < h) { h = cap; capped = true; }
        if (m.ground && d <= sLim + 6) drive = Math.min(drive, ry - 0.35 + 0.2 * e);
        if (m.ground && d <= sLim + 60) {
          const ey = ry - CORNICE - 0.62 * e - 0.0035 * e * e;
          if (ey > h - 0.02) emb.push([ey, i]);
        }
        if (e < bestE) bestE = e;
        if (d < best) { best = d; kind = m.kind; }
        if (m.kind === K_FROZEN) { const w = 1 - smooth((d - 6) / 40); if (w > lake) { lake = w; lakeY = m.y - CORNICE - 0.2; } }
      }
    }
    if (emb.length) {
      let best2 = -Infinity;
      for (const [ey, i] of emb) {
        if (ey <= best2) continue;
        const m = this.s[i]; let under = false;
        for (let gx = -2; gx <= 2 && !under; gx++) for (let gz = -2; gz <= 2 && !under; gz++) {
          const l2 = this.grid.get(key(cx + gx, cz + gz)); if (!l2) continue;
          for (const j of l2) { const o = this.s[j]; if (o.y > m.y - 2.5 || !o.ground) continue; if ((x - o.x) ** 2 + (z - o.z) ** 2 < (o.lim + 2) ** 2) { under = true; break; } }
        }
        if (!under) best2 = ey;
      }
      if (best2 > h) { h = Math.min(best2, Math.max(h, drive)); capped = true; }
    }
    if (lake > 0) { h = lerp(h, lakeY, lake); lakeW = lake; }
    h += this.relief(x, z, bestE, capped, lake);
    if (drive < Infinity) h = Math.min(h, drive);
    for (const p of this.pits) {
      const dx = x - p.cx, dz = z - p.cz, al = Math.abs(dx * p.tx + dz * p.tz) - p.hl, ac = Math.abs(-dx * p.tz + dz * p.tx) - p.hw;
      const f = 1 - smooth(Math.hypot(Math.max(al, 0), Math.max(ac, 0)) / 11);
      if (f > 0) h = lerp(h, Math.min(h, p.floor + 6 * noise(x * 0.3, z * 0.3, this.seed)), f);
    }
    return { h, kind, lake: lakeW };
  }

  relief(x, z, eRoad, capped, lake) {
    const u = x * 0.8 + z * 0.6, v = -x * 0.6 + z * 0.8;
    const big = (this.fbm(x + 71, z - 33, 0.018, 3) - 0.5) * 2.6;
    const rn = noise(u * 0.035, v * 0.16, this.seed + 91);
    let ridge = 1 - Math.abs(2 * rn - 1); ridge *= ridge;
    const drift = (ridge - 0.35) * 1.5 * (0.4 + 0.6 * noise(u * 0.01, v * 0.02, this.seed + 5));
    const lump = (this.fbm(x - 12, z + 47, 0.13, 2) - 0.5) * 0.9;
    const w = smooth(eRoad / 7) * (1 - lake * 0.85);
    let r = (big + drift + lump) * w;
    if (capped) { const t = (eRoad - 3.2) / 2.4; r += 0.85 * Math.exp(-t * t) * (0.7 + 0.6 * noise(u * 0.08, v * 0.08, this.seed + 9)) * (1 - lake); }
    return r;
  }

  pitShade(x, z) {
    let b = 0;
    for (const p of this.pits) {
      const dx = x - p.cx, dz = z - p.cz, al = Math.abs(dx * p.tx + dz * p.tz) - p.hl, ac = Math.abs(-dx * p.tz + dz * p.tx) - p.hw;
      b = Math.max(b, 1 - smooth(Math.hypot(Math.max(al, 0), Math.max(ac, 0)) / 12));
    }
    return b;
  }
  /** True inside (or at the lip of) a ravine under a gap: nothing is planted there. */
  inPit(x, z, margin = 3) {
    return this.pits.some((p) => { const dx = x - p.cx, dz = z - p.cz; return Math.abs(dx * p.tx + dz * p.tz) < p.hl + margin + 5 && Math.abs(-dx * p.tz + dz * p.tx) < p.hw + margin + 5; });
  }

  /** RallyTerrain.Tint: the snow's colour factor here (sRGB 0..1): grass, rock, lake blue, grey rock above the snow line, ravine shade. */
  tint(x, z, h, kind, lake) {
    let c = kind === K_GRASS ? [0.8, 0.9, 0.78] : kind === K_ROCK ? [0.74, 0.76, 0.84] : [1, 1, 1];
    const mix = (a, b, t) => [lerp(a[0], b[0], t), lerp(a[1], b[1], t), lerp(a[2], b[2], t)];
    if (lake > 0.01) c = mix(c, [0.7, 0.88, 1], Math.min(1, lake * 1.3));
    c = mix(c, [0.62, 0.65, 0.78], smooth((h - 24) / 40) * 0.7);
    const f = this.pitShade(x, z);
    if (f > 0) c = mix(c, [0.34, 0.38, 0.66], f * 0.9);
    return c;
  }
}

/**
 * The drawn ground as two Geos: `near` (cell m grid over the roads' box plus `near` m) and `far` (farCell m grid out to the rim, with a hole
 * where the near grid lies). surf(kind, lake, rockiness) -> [r, g, b, a] linear colour with the layer code in alpha (rally3d.js); the tint
 * multiplies it. Heights are sampled once per grid corner.
 */
export function buildTerrainGeo(tf, { cell = 6, farCell = 24, near = 70, surf }) {
  const lin = (c) => (c <= 0.04045 ? c / 12.92 : Math.pow((c + 0.055) / 1.055, 2.4));
  const grid = (x0, z0, nx, nz, step, skip) => {
    const g = new Geo(), H = new Float32Array(nx * nz), idx = new Int32Array(nx * nz).fill(-1);
    const info = [];
    for (let j = 0; j < nz; j++) for (let i = 0; i < nx; i++) { const r = tf.height(x0 + i * step, z0 + j * step); H[j * nx + i] = r.h; info.push(r); }
    const vert = (i, j) => {
      const n = j * nx + i;
      if (idx[n] >= 0) return idx[n];
      const x = x0 + i * step, z = z0 + j * step, h = H[n], r = info[n];
      const hl = H[j * nx + Math.max(0, i - 1)], hr = H[j * nx + Math.min(nx - 1, i + 1)], hd = H[Math.max(0, j - 1) * nx + i], hu = H[Math.min(nz - 1, j + 1) * nx + i];
      const nn = [hl - hr, 2 * step, hd - hu], l = Math.hypot(nn[0], nn[1], nn[2]);
      const t = tf.tint(x, z, h, r.kind, r.lake), base = surf(r.kind, r.lake, smooth((h - 24) / 40), nn[1] / l);
      const concave = (hl + hr + hd + hu) * 0.25 - h, ao = 1 - Math.min(0.4, Math.max(0, concave * 0.3));
      g.pos.push(x, h - (skip ? 0.4 : 0), z); g.nrm.push(nn[0] / l, nn[1] / l, nn[2] / l);
      g.col.push(base[0] * lin(t[0]) * ao, base[1] * lin(t[1]) * ao, base[2] * lin(t[2]) * ao, base[3]);
      return (idx[n] = g.count - 1);
    };
    for (let j = 0; j < nz - 1; j++) for (let i = 0; i < nx - 1; i++) {
      if (skip && skip(x0 + (i + 0.5) * step, z0 + (j + 0.5) * step)) continue;
      const p = vert(i, j), q = vert(i + 1, j), r = vert(i, j + 1), t = vert(i + 1, j + 1);
      g.idx.push(p, q, r, q, t, r);
    }
    return g;
  };
  // near: the roads' box plus `near` m, snapped to the cell
  const nx0 = Math.floor((tf.minX - near) / cell) * cell, nz0 = Math.floor((tf.minZ - near) / cell) * cell;
  const nnx = Math.ceil((tf.maxX + near - nx0) / cell) + 1, nnz = Math.ceil((tf.maxZ + near - nz0) / cell) + 1;
  const nearG = grid(nx0, nz0, nnx, nnz, cell, null);
  const nx1 = nx0 + (nnx - 1) * cell, nz1 = nz0 + (nnz - 1) * cell;
  // far: out to the rim, the near box left out (its border cells overlap the near grid by up to one far cell, under it)
  const fx0 = Math.floor((tf.minX - tf.rim) / farCell) * farCell, fz0 = Math.floor((tf.minZ - tf.rim) / farCell) * farCell;
  const fnx = Math.ceil((tf.maxX + tf.rim - fx0) / farCell) + 1, fnz = Math.ceil((tf.maxZ + tf.rim - fz0) / farCell) + 1;
  const inside = (x, z) => x - farCell / 2 > nx0 && x + farCell / 2 < nx1 && z - farCell / 2 > nz0 && z + farCell / 2 < nz1;
  const farG = grid(fx0, fz0, fnx, fnz, farCell, inside);
  return { near: nearG, far: farG };
}
