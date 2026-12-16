// Party Elephant phone page: Jingle Rally world dressing for the chase-camera renderer (rally3d.js). Cheap placeholders, built in code from
// the track data (rallytrack.js pieces, rallyelements.js elements, the `landmarks` list): tunnels (bore, hill and masonry portals), the static parts of the elements
// (pads, belts, rings, cannons, hubs, trapdoor pits), the moving parts as a list of draws for the clock (blades, discs, platforms,
// bridges, trapdoor plates, snowballs, icicles, gift boxes), and the landmarks (fir, workshop frame, sleigh, lodge, Santa, village).
// No GL here: it fills a `Geo` (gl3d.js) and returns plain objects, so it also runs under node. The realistic art replaces it later.
import { DEG, hex, Geo } from './gl3d.js';
import { cycle, deckDown, trapOpen, platformCentre, armAngle, armLength, armRadius, ball, icicleState } from './rallyelements.js';
import { critterPhase, critterBeings, critterWorld, snowball, present, snowCover, CR } from './rallycritters.js';

const C = {
  roof: hex('4A4466'), roofTop: hex('6C6590'), post: hex('8A84AE'), lampWarm: hex('FFD27A'), lampCool: hex('9FD8FF'),
  pad: hex('FFC93C'), padB: hex('FFF6E5'), belt: hex('4B4658'), beltB: hex('7A7490'), ring: hex('45D6FF'), steel: hex('B7C2D6'), dark: hex('2A2433'),
  red: hex('F2364B'), white: hex('FFF6E5'), pit: hex('15121F'), wood: hex('9A6A3C'), gold: hex('FFC93C'), green: hex('1F9A5A'), greenD: hex('176E43'),
  trunk: hex('7A4B2B'), skin: hex('F2C9A0'), brown: hex('B07A4A'), icing: hex('FFF6E5'), glass: hex('9FD8FF'), ice: hex('BFE9FF'), teal: hex('2EC4B6'), pink: hex('FF7BAC'),
  discA: hex('8E5CF2'), discB: hex('FFF6E5'), plat: hex('FF8A1F'), road: hex('6B6784'),
  // speed strips: dark asphalt bands (a green or a syrup-red tint) under bright chevrons, green on a boost strip, red on a slow strip
  boostA: hex('34403A'), boostB: hex('3C4A42'), boostC: hex('3CF06E'), slowA: hex('4E2A26'), slowB: hex('5A302B'), slowC: hex('FF3A2E'),
};
const col = (c, a = 1) => [c[0], c[1], c[2], a];
const UP = [0, 1, 0];

function quad(g, a, b, c, d, n, color) {
  const base = g.count;
  for (const p of [a, b, c, d]) { g.pos.push(p[0], p[1], p[2]); g.nrm.push(n[0], n[1], n[2]); g.col.push(color[0], color[1], color[2], color[3] ?? 1); }
  g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
}

// ---------------------------------------------------------------- tunnels
// The light version of RallyTunnels.cs: every run of a piece under a `ceiling` gets a stone-lined bore (walls, a three-facet vault, dressed
// ribs every 10 m, a dark gutter), a snowy hill over it (plateau level with the headwall, shoulders, rock slopes down to the ground; merged over
// a neighbouring tunnel, cut back where another road runs), and at each mouth a 3 m deep masonry headwall (piers, a ring of voussoirs with
// a keystone, the face above the arch, coping with snow and icicles) with two wing walls flaring 35 degrees into the hill.
const TC = {
  dressed: hex('DCD5C7'), dressedB: hex('C9C1B2'), key: hex('E6D3AC'), face: hex('8F939C'), faceB: hex('7F8591'), brick: hex('8E3B2B'), brickB: hex('7A3328'),
  lining: hex('A5A9B6'), liningB: hex('979BAA'), liningW: hex('6F6A64'), rock: hex('A9ADBA'), rockB: hex('9498A7'), snow: hex('F2F6FF'), snowB: hex('E4ECF8'),
  gutter: hex('2E3138'), ice: hex('BFE9FF'), coping: hex('C9C2B4'), lamp: hex('FFC46A'),
  // natural bores of the unpaved shortcuts: an ice cave (creek) and a raw rock adit with timber sets (dirt, gravel, snowmobile track)
  iceA: hex('A9D8F2'), iceB: hex('BFE4F8'), adit: hex('9C9488'), aditB: hex('8D867C'), timber: hex('6E5038'), timberB: hex('7C5B40'),
};
// the frozen fall around an ice-cave mouth (RallyTunnels.IceTop): top of the ice at lateral d on side sd, negative past its foot
const iceBase = (h) => h + 3.2;
function iceTop(d, sd, seed, h, c) {
  const w0 = h + 1.8, wb = iceBase(h);
  if (d >= wb) return -1;
  const ph = sd * 1.7 * Math.min(1, d / 2);
  const jag = 0.45 * Math.sin(d * 2.1 + seed * 0.37 + ph) + 0.3 * Math.sin(d * 5.3 + seed * 0.91 + ph * 0.6) + 0.15 * Math.sin(d * 11.7 + seed + ph);
  const y = d <= w0 ? c * 0.5 + (c * 0.5 + 1.6) * Math.sqrt(Math.max(0, 1 - (d * d) / (w0 * w0))) + jag : (c * 0.5 + jag) * Math.pow(1 - (d - w0) / (wb - w0), 0.7);
  const inner = d < h ? c * 0.5 + c * 0.5 * Math.sqrt(Math.max(0, 1 - (d * d) / (h * h))) : 0;
  return Math.max(y, d < h ? inner + 0.7 : 0.05);
}
const boreKind = (trail) => trail === 'creek' ? 'ice' : trail === 'dirt' || trail === 'gravel' || trail === 'snowmobile' ? 'adit' : '';

function tunnelRuns(m) {
  const D = m.data, M = m.count, last = m.isOpen ? M - 1 : M, runs = [];
  let k0 = -1, c = 0, lights = '', kind = '';
  for (let k = 0; k <= last; k++) {
    const sec = k < last ? D.sections[m.section[k]] : null;
    if (sec && (sec.ceiling || 0) > 0) { if (k0 < 0) { k0 = k; c = sec.ceiling; lights = sec.lights || ''; kind = boreKind(sec.trail || ''); } c = Math.max(c, sec.ceiling); continue; }
    if (k0 < 0) continue;
    const sb = k < M ? m.S[k] : m.length;
    runs.push({ sa: m.S[k0], sb, c, warm: lights === 'warm', kind, portalA: true, portalB: !(!m.isOpen && k >= last) });
    k0 = -1;
  }
  return runs;
}

/** Road samples of every piece near a point (for the room checks of the hills and the wing walls). */
function roadsNear(m, cx, cz, reach) {
  const out = [];
  for (const p of m.pieces || [m]) {
    for (let k = 0; k < p.count; k++) {
      if (Math.hypot(p.X[k] - cx, p.Z[k] - cz) > reach) continue;
      out.push({ x: p.X[k], y: p.Y[k], z: p.Z[k], half: p.Half[k], piece: p.pieceIndex, s: p.S[k], bore: (p.data.sections[p.section[k]].ceiling || 0) > 0 });
    }
  }
  return out;
}

function quadF(g, a, b, c, d, color, hint) {
  // flat quad facing the hint direction
  const u = [b[0] - a[0], b[1] - a[1], b[2] - a[2]], v = [d[0] - a[0], d[1] - a[1], d[2] - a[2]];
  let n = [u[1] * v[2] - u[2] * v[1], u[2] * v[0] - u[0] * v[2], u[0] * v[1] - u[1] * v[0]];
  const l = Math.hypot(n[0], n[1], n[2]) || 1; n = [n[0] / l, n[1] / l, n[2] / l];
  if (hint && n[0] * hint[0] + n[1] * hint[1] + n[2] * hint[2] < 0) { n = [-n[0], -n[1], -n[2]]; quad(g, a, d, c, b, n, color); }
  else quad(g, a, b, c, d, n, color);
}

const wob = (s, k) => 0.5 * Math.sin(s * 0.17 + k * 2.3) + 0.3 * Math.sin(s * 0.41 + k * 1.1) + 0.2 * Math.sin(s * 1.13 + k * 0.7);

/** Bore profile (lateral fraction, height): walls to half the ceiling, then a three-facet vault. */
const boreProf = (c) => [[-1, 0], [-1, c * 0.5], [-0.78, c * 0.82], [-0.38, c], [0.38, c], [0.78, c * 0.82], [1, c * 0.5], [1, 0]];

export function addTunnels(g, m, detail = 1) {
  for (const r of tunnelRuns(m)) {
    tunnelBore(g, m, r, detail);
    tunnelHill(g, m, r, detail);
    if (r.portalA) tunnelPortal(g, m, r, r.sa, true);
    if (r.portalB) tunnelPortal(g, m, r, r.sb, false);
  }
}

function tunnelBore(g, m, r, detail) {
  const prof = boreProf(r.c), step = detail >= 2 ? 2 : 4;
  const P = (s, d, y) => { const p = m.positionAt(s, d); return [p.x, p.y + y, p.z]; };
  for (let s = r.sa; s < r.sb - 0.05; s += step) {
    const s2 = Math.min(r.sb, s + step), h0 = m.positionAt(s, 0).half, h1 = m.positionAt(s2, 0).half;
    const rib = !r.kind && ((s - r.sa) % 10) < step && s - r.sa > 3 && r.sb - s > 3;
    const axis = P((s + s2) / 2, 0, r.c * 0.45);
    for (let k = 0; k + 1 < prof.length; k++) {
      const [la, ya] = prof[k], [lb, yb] = prof[k + 1];
      const color = r.kind === 'ice' ? (k % 2 ? TC.iceA : TC.iceB) : r.kind ? ((k + Math.round(s)) % 2 ? TC.adit : TC.aditB) : rib ? (k % 2 ? TC.dressed : TC.dressedB) : (Math.max(ya, yb) <= r.c * 0.5 && Math.min(ya, yb) === 0 ? TC.liningW : (k % 2 ? TC.lining : TC.liningB));
      const a = P(s, la * h0, ya), b = P(s, lb * h0, yb), c = P(s2, lb * h1, yb), d = P(s2, la * h1, ya);
      const mid = [(a[0] + c[0]) / 2, (a[1] + c[1]) / 2, (a[2] + c[2]) / 2];
      quadF(g, a, b, c, d, col(color), [axis[0] - mid[0], axis[1] - mid[1], axis[2] - mid[2]]);
    }
    if (!r.kind) for (const sg of [-1, 1]) quadF(g, P(s, sg * (h0 - 0.5), 0.04), P(s, sg * (h0 - 0.05), 0.04), P(s2, sg * (h1 - 0.05), 0.04), P(s2, sg * (h1 - 0.5), 0.04), col(TC.gutter), UP);
    if (rib && detail >= 1) {
      const p = P(s, 0, r.c - 0.25), yaw = Math.atan2(m.positionAt(s, 0).tx, -m.positionAt(s, 0).tz);
      g.box([1.2, 0.16, 1.2], p, col(r.warm ? TC.lamp : C.lampCool), [0, -yaw / DEG, 0]);
    }
  }
  if (r.kind !== 'adit') return;
  // timber sets every 3.6 m: two props and a cap beam
  for (let s = r.sa + 2.4, i = 0; s < r.sb - 1.6; s += 3.6, i++) {
    const p = m.positionAt(s, 0), h = p.half, ph = r.c * 0.82, yaw = Math.atan2(-p.tx, -p.tz) / DEG, tc = col(i % 3 ? TC.timberB : TC.timber);
    for (const sg of [-1, 1]) g.box([0.34, ph, 0.34], P(s, sg * (h - 0.35), ph / 2), tc, [0, yaw, 0]);
    g.box([2 * h + 0.1, 0.36, 0.4], P(s, 0, ph + 0.17), tc, [0, yaw, 0]);
  }
}

function tunnelHill(g, m, r, detail) {
  const inset = r.kind ? 0.02 : 1.2, sA = r.sa + inset, sB = r.sb - inset;
  if (sB - sA < 1) return;
  const n = Math.max(2, Math.ceil((sB - sA) / (detail >= 2 ? 3 : 5))), top = r.c * 1.36;
  const mid = m.positionAt((sA + sB) / 2, 0), near = roadsNear(m, mid.x, mid.z, (sB - sA) / 2 + 90);
  const st = [];
  for (let j = 0; j <= n; j++) {
    const s = sA + (sB - sA) * j / n, p = m.positionAt(s, 0), h = p.half, rx = -p.tz, rz = p.tx, cy = p.y;
    const sides = {};
    for (const sd of [-1, 1]) {
      let covered = 0, clip = 999;
      for (let d = h + 0.5; d < h + 46 && clip > 900; d += 1.5) {
        const qx = p.x + rx * sd * d, qz = p.z + rz * sd * d;
        for (const o of near) {
          if (o.piece === m.pieceIndex && Math.abs(o.s - s) < 34) continue;
          if (Math.abs(o.y - cy) > top + 2) continue;
          const dist = Math.hypot(qx - o.x, qz - o.z);
          if (o.bore) { if (dist < o.half + 1.5) covered = Math.max(covered, d); } else if (dist < o.half + 3.2) clip = Math.min(clip, d - 1.2);
        }
      }
      let plat = Math.max(h + 4.5, h * 12 / 7 + 0.6);
      if (covered > 0) plat = Math.max(plat, covered + 4);
      // the hill humps up over the headwalls (level with the parapet at the mouths), a rock cliff under the rim, then a snowy apron
      let mo = Math.min(1, Math.min(s - sA, sB - s) / 11); mo = mo * mo * (3 - 2 * mo) * r.c * 0.85;
      const tp = top + mo, w0 = wob(s, sd * 3) * 0.25;
      const prof = [[0, tp + 0.5 + w0], [h, tp + 0.25 + w0 - mo * 0.06], [plat - 1.4, tp + 0.05 - mo * 0.2], [plat, tp - 0.45 - mo * 0.3]];
      const yS = prof[3][1] - 1, yC = yS * (0.55 + 0.1 * wob(s * 0.5, sd * 6)), dC = plat + 1 + (yS - yC) / 1.5, dF = dC + (yC + 0.6) / 0.5;
      prof.push([plat + 1, yS], [dC + wob(s, sd * 13) * 0.6, yC], [(dC + dF) / 2 + wob(s * 0.9, sd * 7) * 0.8, (yC - 0.6) / 2 + wob(s * 1.3, sd * 11) * 0.3], [dF, -0.6], [dF + 1.5, -9]);
      for (const q of prof) if (q[0] > clip) q[0] = Math.max(clip, h + 0.6);
      if (clip < 900) prof[prof.length - 1] = [Math.max(clip, h + 0.6), -9];
      sides[sd] = prof;
    }
    st.push({ p, rx, rz, sides });
  }
  const Pt = (o, sd, k) => { const [d, y] = o.sides[sd][k]; return [o.p.x + o.rx * sd * d, o.p.y + y, o.p.z + o.rz * sd * d]; };
  for (let j = 0; j + 1 < st.length; j++) {
    const a = st[j], b = st[j + 1];
    for (const sd of [-1, 1]) {
      const cnt = a.sides[sd].length;
      for (let k = 0; k + 1 < cnt; k++) {
        const p0 = Pt(a, sd, k), p1 = Pt(a, sd, k + 1), p2 = Pt(b, sd, k + 1), p3 = Pt(b, sd, k);
        const steep = Math.abs(p1[1] - p0[1]) > 0.75 * Math.hypot(p1[0] - p0[0], p1[2] - p0[2]);
        const color = !steep || k < 2 ? ((j + k) % 2 ? TC.snow : TC.snowB) : ((j + k) % 2 ? TC.rock : TC.rockB);
        quadF(g, p0, p1, p2, p3, col(color), [a.rx * sd, 0.9, a.rz * sd]);
      }
    }
  }
  // rock-cut end faces beside and above the headwalls
  for (const [o, dirS, portal, sEnd] of [[st[0], -1, r.portalA, r.sa], [st[st.length - 1], 1, r.portalB, r.sb]]) {
    const out = [o.p.tx * dirS, 0, o.p.tz * dirS], wh = o.p.half * 12 / 7, wallTop = r.c * 11.45 / 8;
    const nat = portal && r.kind, hh = o.p.half, arch = (d) => d >= hh ? -9 : r.c * 0.5 + r.c * 0.5 * Math.sqrt(Math.max(0, 1 - (d * d) / (hh * hh)));
    for (const sd of [-1, 1]) {
      const prof = o.sides[sd];
      for (let k = 0; k + 1 < prof.length; k++) {
        const ice = r.kind === 'ice';
        if (nat && prof[k][0] < (ice ? iceBase(hh) : hh) + 0.5) {
          // a natural mouth: the hill's face comes down to the arch of the bore, or to the jagged outline of the frozen fall over the creek
          const low = (d) => { if (ice) { const t = iceTop(d, sd, sEnd, hh, r.c); return t >= 0 ? t : -9; } return arch(d); };
          const nsub = ice ? 6 : 4;
          for (let u = 0; u < nsub; u++) {
            const q = [u / nsub, (u + 1) / nsub].map((f) => { const d = prof[k][0] + (prof[k + 1][0] - prof[k][0]) * f, y = prof[k][1] + (prof[k + 1][1] - prof[k][1]) * f; return [d, y, Math.min(low(d), y)]; });
            if (q[0][1] <= q[0][2] && q[1][1] <= q[1][2]) continue;
            const P3 = (d, y, f = 0) => [o.p.x + o.rx * sd * d + out[0] * f, o.p.y + y, o.p.z + o.rz * sd * d + out[2] * f];
            // the face bellies out irregularly between its top and its foot
            const bump = (d) => (0.35 + 0.4 * (0.5 + 0.5 * Math.sin(d * 1.3 + sEnd * 0.7 + sd))) * Math.min(1, Math.max(0, ((ice ? iceBase(hh) : hh) + 0.5 - d) / 2.5));
            const cc = col(ice ? (u % 2 ? TC.rock : TC.rockB) : (u % 2 ? TC.adit : TC.aditB));
            const m0 = P3(q[0][0], (q[0][1] + q[0][2]) / 2, bump(q[0][0])), m1 = P3(q[1][0], (q[1][1] + q[1][2]) / 2, bump(q[1][0]));
            quadF(g, P3(q[0][0], q[0][1]), P3(q[1][0], q[1][1]), m1, m0, cc, [out[0], 0.3, out[2]]);
            quadF(g, m0, m1, P3(q[1][0], q[1][2]), P3(q[0][0], q[0][2]), cc, [out[0], -0.2, out[2]]);
          }
          continue;
        }
        const low = !nat && portal && prof[k + 1][0] <= wh ? wallTop - 0.3 : -9;
        if (prof[k][1] < low && prof[k + 1][1] < low) continue;
        const p0 = Pt(o, sd, k), p1 = Pt(o, sd, k + 1);
        quadF(g, p0, p1, [p1[0], o.p.y + Math.min(low, prof[k + 1][1]), p1[2]], [p0[0], o.p.y + Math.min(low, prof[k][1]), p0[2]], col(k % 2 ? TC.rock : TC.rockB), out);
      }
    }
  }
}

function tunnelPortal(g, m, r, s, entry) {
  const p = m.positionAt(s, 0), h = p.half, c = r.c, sx = h / 7, sy = c / 8;
  const o = [p.tx * (entry ? -1 : 1), 0, p.tz * (entry ? -1 : 1)], lat = [-o[2], 0, o[0]];
  const yawDeg = Math.atan2(-lat[2], lat[0]) / DEG;            // box X along the face
  const at = (l, f, y) => [p.x + lat[0] * l + o[0] * f, p.y + y, p.z + lat[2] * l + o[2] * f];
  if (r.kind === 'adit') {
    // the timber portal of an adit: two log posts, a cap log with a snow load
    for (const sd of [-1, 1]) g.box([0.8, c + 0.6, 0.8], at(sd * (h + 0.5), 0.3, (c + 0.6) / 2), col(TC.timber), [0, yawDeg, 0]);
    g.box([2 * h + 2.4, 0.8, 0.8], at(0, 0.3, c + 0.45), col(TC.timberB), [0, yawDeg, 0]);
    g.box([2 * h + 2.2, 0.45, 1.1], at(0, 0.3, c + 1.05), col(TC.snow), [0, yawDeg, 0]);
    return;
  }
  if (r.kind === 'ice') {
    // the frozen fall: a thick ring of ice bulging out of the rock around the arch, spreading at its foot, snow along its top, icicles
    const rt = [-p.tz, 0, p.tx], wb = iceBase(h), w0 = h + 1.8;
    const Q = (sd, d, y, f) => [p.x + rt[0] * sd * d + o[0] * f, p.y + y, p.z + rt[2] * sd * d + o[2] * f];
    const inner = (d) => d < h ? c * 0.5 + c * 0.5 * Math.sqrt(Math.max(0, 1 - (d * d) / (h * h))) : -0.3;
    const bulge = (d, sd) => (0.5 + 1.2 * (1 - d / wb)) * (0.85 + 0.3 * (0.5 + 0.5 * Math.sin(d * 3.7 + s * 0.53 + sd * Math.min(1, d / 2))));
    for (const sd of [-1, 1]) {
      for (let da = 0, i = 0; da < wb - 0.02; da += 0.9, i++) {
        const db = Math.min(wb - 0.01, da + 0.9), ta = iceTop(da, sd, s, h, c), tb = iceTop(db, sd, s, h, c);
        const ia = inner(da), ib = inner(db), ba = bulge(da, sd), bb = bulge(db, sd);
        const oA = Q(sd, da, ta, 0), oB = Q(sd, db, tb, 0), mA = Q(sd, da, ia + (ta - ia) * 0.45 + 0.1, ba), mB = Q(sd, db, ib + (tb - ib) * 0.45 + 0.1, bb);
        const nA = Q(sd, da, ia, ba * 0.75), nB = Q(sd, db, ib, bb * 0.75);
        quadF(g, oA, oB, mB, mA, col(i % 2 ? TC.iceA : TC.iceB), [o[0], 0.6, o[2]]);
        quadF(g, mA, mB, nB, nA, col(i % 2 ? TC.iceB : TC.iceA), [o[0], -0.3, o[2]]);
        if (da < h) quadF(g, nA, nB, Q(sd, db, ib, -0.05), Q(sd, da, ia, -0.05), col(TC.iceA), [-rt[0] * sd, -1, -rt[2] * sd]);
        if (da < w0 * 0.85) {
          const up3 = (v, dy, f = 0) => [v[0] + o[0] * f, v[1] + dy, v[2] + o[2] * f];
          quadF(g, up3(oA, 0.05, -0.4), up3(oB, 0.05, -0.4), up3(mB, 0.3), up3(mA, 0.3), col(TC.snow), [o[0] * 0.4, 1, o[2] * 0.4]);
        }
        if (da < h * 0.92) { const len = 0.5 + 0.8 * Math.abs(Math.sin(da * 2.3 + sd)); g.box([0.16, len, 0.16], [nA[0], nA[1] - len / 2, nA[2]], col(TC.ice), [0, yawDeg, 0]); }
      }
    }
    return;
  }
  const W = 12 * sx, top = 10.75 * sy, face = r.warm ? TC.brick : TC.face, faceB = r.warm ? TC.brickB : TC.faceB;
  // piers either side of the opening (3 m deep), the face above the arch, the arch ring of voussoirs with a keystone
  for (const sd of [-1, 1]) {
    g.box([W - h, top, 3], at(sd * (h + W) / 2, -1, top / 2), col(sd > 0 ? face : faceB), [0, yawDeg, 0]);
    g.box([1.1 * sx, 3.6 * sy, 0.7], at(sd * (h + 0.55 * sx), 0.36, 1.8 * sy), col(TC.dressed), [0, yawDeg, 0]);         // quoins
    g.box([1.2 * sx, top + 0.4, 3.6], at(sd * (W + 0.3 * sx), -0.8, (top + 0.4) / 2), col(TC.dressedB), [0, yawDeg, 0]);     // end pilasters
  }
  const N = 9;
  for (let i = 0; i < N; i++) {
    const t0 = Math.PI * i / N, t1 = Math.PI * (i + 1) / N;
    const ring = [[t0, 0], [t1, 0], [t1, 1.1 + (i === 4 ? 0.5 : 0)], [t0, 1.1 + (i === 4 ? 0.5 : 0)]].map(([t, gr]) => [(7 + gr) * Math.cos(t) * sx, (4 + 4 * Math.sin(t) + gr * Math.sin(t)) * sy]);
    for (const [f0, f1] of [[0.75, 0]]) {
      const pts = ring.map(([l, y]) => at(l, f0, y)), back = ring.map(([l, y]) => at(l, f1, y));
      const cc = col(i === 4 ? TC.key : i % 2 ? TC.dressed : TC.dressedB);
      quadF(g, pts[0], pts[1], pts[2], pts[3], cc, o);                 // the face of the stone
      quadF(g, pts[0], pts[1], back[1], back[0], cc, [-o[0], -1, -o[2]]);  // its soffit
    }
    // the spandrel face behind the ring, up to the top of the wall
    const e0 = ring[3], e1 = ring[2];
    quadF(g, at(e0[0], 0.5, e0[1]), at(e1[0], 0.5, e1[1]), at(e1[0], 0.5, top), at(e0[0], 0.5, top), col(i % 2 ? face : faceB), o);
  }
  // string course, parapet and coping with snow; icicles under the arch
  g.box([2 * W + 1.4, 0.26 * sy, 0.7], at(0, 0.72, top - 0.12), col(TC.coping), [0, yawDeg, 0]);
  g.box([2 * W + 0.9, 0.5 * sy, 0.75], at(0, 0.2, top + 0.25 * sy), col(face), [0, yawDeg, 0]);
  g.box([2 * W + 1.5, 0.2, 1.05], at(0, 0.2, top + 0.6 * sy), col(TC.coping), [0, yawDeg, 0]);
  g.box([2 * W + 1.6, 0.35, 1.15], at(0, 0.2, top + 0.6 * sy + 0.25), col(TC.snow), [0, yawDeg, 0]);
  for (let i = 0; i < 9; i++) {
    const t = Math.PI * (0.2 + 0.6 * i / 8), len = 0.3 + 0.5 * Math.abs(Math.sin(i * 2.3));
    g.box([0.12, len, 0.12], at(7 * Math.cos(t) * sx, 0.7, (4 + 4 * Math.sin(t)) * sy - len / 2), col(TC.ice), [0, yawDeg, 0]);
  }
  // wing walls, out and forward, sloping down (only where no road needs the room)
  const near = roadsNear(m, p.x, p.z, 40);
  for (const sd of [-1, 1]) {
    const a = 35 * DEG, dir = [lat[0] * sd * Math.cos(a) + o[0] * Math.sin(a), 0, lat[2] * sd * Math.cos(a) + o[2] * Math.sin(a)];
    const ox = p.x + lat[0] * sd * (W + 0.35 * sx), oz = p.z + lat[2] * sd * (W + 0.35 * sx);
    let ok = true;
    for (let t = 0; t <= 9 && ok; t += 1) for (const q of near) {
      if (q.piece === m.pieceIndex && Math.abs(q.s - s) < 4) continue;
      if (Math.abs(q.y - p.y) > c * 1.5) continue;
      if (Math.hypot(ox + dir[0] * t - q.x, oz + dir[2] * t - q.z) < q.half + 1.6) { ok = false; break; }
    }
    if (!ok) continue;
    const wy = Math.atan2(-dir[2], dir[0]) / DEG;
    for (let i = 0; i < 4; i++) {
      const t = 1 + i * 2, hgt = (10 - 8.2 * (t / 8)) * sy;
      g.box([2.05, hgt, 1.1], [ox + dir[0] * t, p.y + hgt / 2, oz + dir[2] * t], col(i % 2 ? face : faceB), [0, wy, 0]);
      g.box([2.1, 0.3, 1.4], [ox + dir[0] * t, p.y + hgt + 0.15, oz + dir[2] * t], col(TC.snow), [0, wy, 0]);
    }
  }
}

// ---------------------------------------------------------------- static parts of the elements
function zoneStrips(g, m, e, step, colA, colB, lift) {
  const P = (s, lat) => { const c = m.positionAt(s, 0), pl = m.positionAt(s, lat * c.half); return [pl.x, pl.y + lift, pl.z]; };
  let i = 0;
  for (let s = e.s0; s < e.s1 - 1e-3; s += step, i++) {
    const s1 = Math.min(e.s1, s + step);
    quad(g, P(s, e.latMin), P(s, e.latMax), P(s1, e.latMax), P(s1, e.latMin), UP, col(i % 2 ? colB : colA));
  }
}

/** A speed strip: a flat band with chevrons every 3 m. Boost strips point the way they push (dir -1: against the road; dir 0: both ways),
 *  slow strips point back at the kart (syrup colours). */
function speedStrip(g, m, e) {
  const boost = e.kind === 'boostStrip', len = e.s1 - e.s0;
  zoneStrips(g, m, e, 3, boost ? C.boostA : C.slowA, boost ? C.boostB : C.slowB, 0.04);
  const P = (s, lat) => { const c = m.positionAt(s, 0), pl = m.positionAt(s, lat * c.half); return [pl.x, pl.y + 0.07, pl.z]; };
  const w = e.latMax - e.latMin, lm = e.latMid, edge = w * 0.36, k = boost ? (e.dir < 0 ? -1 : 1) : (e.dir < 0 ? 1 : -1), cc = col(boost ? C.boostC : C.slowC);
  const both = e.dir === 0 && boost, n = Math.max(1, Math.floor(len / 3));
  for (let i = 0; i < n; i++) {
    const sc = e.s0 + (i + 0.5) * len / n, sg = both ? (i % 2 ? -1 : 1) : k;
    for (const side of [-1, 1]) quad(g, P(sc + sg * 0.7, lm), P(sc + sg * 0.15, lm), P(sc - sg * 0.75, lm + side * edge), P(sc - sg * 0.2, lm + side * edge), UP, cc);
  }
}

/** Pads, belts, rings, trapdoor pits, cannon and blade hubs, speed strips: the parts that never move. */
export function addElementsGeo(g, main, detail = 1) {
  for (const m of main.pieces) {
    for (const e of m.elements) {
      const yawDeg = -e.heading / DEG;
      switch (e.kind) {
        case 'launchPad': zoneStrips(g, m, e, 1.3, C.pad, C.padB, 0.06); break;
        case 'conveyor': zoneStrips(g, m, e, 1.4, C.belt, C.beltB, 0.05); break;
        case 'boostStrip': case 'slowStrip': speedStrip(g, m, e); break;
        case 'boostRing': {
          const R = e.radius, n = detail >= 1 ? 14 : 8, nx = -e.tz, nz = e.tx;
          const lat = e.latMid * e.half;
          for (let i = 0; i < n; i++) {
            const a = (i / n) * Math.PI * 2, r = Math.cos(a) * R, h = Math.sin(a) * R;
            const px = e.cx + 0 + nx * 0, pz = e.cz;      // the element centre is already at lateral latMid
            g.box([0.55, 0.55, 0.55], [px + nx * r, e.cy + e.height + h, pz + nz * r], col(i % 2 ? C.ring : C.white), [0, yawDeg, 0]);
          }
          void lat;
          break;
        }
        case 'trapdoor': {
          const P = (s, l) => { const c = m.positionAt(s, 0), pl = m.positionAt(s, l * c.half); return [pl.x, pl.y - 2.6, pl.z]; };
          quad(g, P(e.s0, e.latMin), P(e.s0, e.latMax), P(e.s1, e.latMax), P(e.s1, e.latMin), UP, col(C.pit));
          break;
        }
        case 'snowballCannon': {
          const sx = e.side, nx = -e.tz, nz = e.tx, off = e.half + 1.6;
          const mx = e.cx + nx * sx * off, mz = e.cz + nz * sx * off, dx = -nx * sx, dz = -nz * sx;
          const hd = Math.atan2(dx, -dz);
          g.box([1.7, 1.0, 1.7], [mx, e.cy + 0.5, mz], col(C.dark));
          g.box([0.95, 0.95, 2.6], [mx + dx * 0.9, e.cy + 1.3, mz + dz * 0.9], col(C.steel), [0, -hd / DEG, 0]);
          g.sphere(0.6, [mx, e.cy + 1.3, mz], col(C.red), [1, 1, 1], 8);
          break;
        }
        case 'spinBlade': g.cyl(0.55, 0.7, 1.2, [e.cx, e.cy + 0.6, e.cz], col(C.steel), 10); break;
        case 'swingArm': g.cyl(0.5, 0.65, 3.4, [e.cx, e.cy + 1.7, e.cz], col(C.steel), 8); break;
        case 'icicle': g.cyl(0.4, 0.4, 0.3, [e.cx, e.cy + 8.4, e.cz], col(C.ice), 6); break;
        case 'pendulumGate': {
          // two candy-striped posts outside the road edges and a gold beam over it, the bauble's pivot in the middle (the rope and bauble move)
          const c = e.critter, H = c.beamHeight + 0.5, P = (lat) => { const [x, z] = critterWorld(c, lat, 0); return [x, m.positionAt(e.smid, lat).y, z]; };
          for (const sd of [-1, 1]) {
            const [x, y, z] = P(sd * (c.half + CR.gatePostOut));
            for (let i = 0, n = 6; i < n; i++) g.box([0.6, H / n, 0.6], [x, y + (i + 0.5) * H / n, z], col(i % 2 ? C.white : C.red), [0, yawDeg, 0]);
            g.sphere(0.45, [x, y + H + 0.3, z], col(C.gold), [1, 1, 1], 6);
          }
          const [bx, , bz] = P(0);
          g.box([2 * (c.half + CR.gatePostOut) + 0.6, 0.5, 0.5], [bx, c.oy + H - 0.1, bz], col(C.gold), [0, yawDeg + 90, 0]);
          break;
        }
        case 'elfThrower': {
          // the elf's perch: a pile of presents as tall as it stands (CritterBeing.Height 1.2)
          const c = e.critter, lat = c.side * (c.half + CR.elfOut), [x, z] = critterWorld(c, lat, 0), y = m.positionAt(e.smid, lat).y;
          g.box([1.5, 0.7, 1.5], [x, y + 0.35, z], col(C.red), [0, yawDeg + 20, 0]);
          g.box([1.1, 0.5, 1.1], [x, y + 0.95, z], col(C.teal), [0, yawDeg - 15, 0]);
          g.box([1.12, 0.52, 0.2], [x, y + 0.95, z], col(C.gold), [0, yawDeg - 15, 0]);
          break;
        }
        case 'yeti': {
          // the yeti's rock (it stands 0.6 m up, CritterBeing.Height)
          const c = e.critter, lat = c.side * (c.half + CR.yetiOut), [x, z] = critterWorld(c, lat, 0), y = m.positionAt(e.smid, lat).y;
          g.sphere(1.6, [x, y + 0.1, z], col(C.post), [1.3, 0.45, 1.1], 7);
          break;
        }
        default: break;
      }
    }
  }
}

// ---------------------------------------------------------------- critters (rallycritters.js): stylised beings in metres, feet at the origin,
// facing -Z (heading 0 = north, as the karts)
const CC = {
  deer: hex('8A5A36'), deerD: hex('5E3B22'), antler: hex('D9C29A'), nose: hex('E2283C'), black: hex('1E1E26'), belly: hex('F7F7F2'), beak: hex('FF9A1F'),
  coat: hex('D7262E'), navy: hex('1F2B5C'), hat: hex('15151C'), skin: hex('F2C9A0'), gold: hex('FFC93C'), elf: hex('2E9E4F'), elfD: hex('1F6E37'),
  fur: hex('F4F7FB'), furB: hex('DCE5EF'), face: hex('7F93B4'), snow: hex('F3F8FF'), carrot: hex('FF7A1A'), coal: hex('2A2433'), stick: hex('6B4A2E'),
  bauble: hex('E0243A'), sign: hex('FFC93C'), signR: hex('F2364B'), rope: hex('B89A55'), present: hex('2EC4B6'), ribbon: hex('FF7BAC'),
};
const CRITTER_MESHES = {
  reindeer: (g) => {
    g.box([0.7, 0.72, 1.6], [0, 1.15, 0], col(CC.deer));
    g.box([0.36, 0.6, 0.38], [0, 1.6, -0.72], col(CC.deer), [-30, 0, 0]);
    g.box([0.34, 0.34, 0.58], [0, 1.95, -1.02], col(CC.deer));
    g.sphere(0.1, [0, 1.92, -1.33], col(CC.nose), [1, 1, 1], 6);
    for (const sx of [-1, 1]) {
      for (const sz of [-1, 1]) g.box([0.15, 0.82, 0.15], [sx * 0.24, 0.41, sz * 0.6], col(CC.deerD));
      g.box([0.07, 0.6, 0.07], [sx * 0.2, 2.35, -0.92], col(CC.antler), [0, 0, -sx * 28]);
      g.box([0.06, 0.32, 0.06], [sx * 0.33, 2.5, -1.05], col(CC.antler), [35, 0, -sx * 10]);
      g.box([0.12, 0.18, 0.05], [sx * 0.22, 2.08, -0.86], col(CC.deerD), [0, 0, -sx * 40]);      // ears
    }
    g.box([0.2, 0.2, 0.14], [0, 1.4, 0.82], col(CC.belly));                                       // tail
    return g;
  },
  penguin: (g) => {
    g.sphere(0.38, [0, 0.56, 0], col(CC.black), [1, 1.35, 0.9], 10);
    g.sphere(0.31, [0, 0.52, -0.12], col(CC.belly), [0.95, 1.3, 0.6], 10);
    g.sphere(0.24, [0, 1.06, 0], col(CC.black), [1, 1, 1], 8);
    g.sphere(0.08, [0, 1.08, -0.2], col(CC.belly), [1.6, 1, 0.5], 6);
    g.box([0.1, 0.07, 0.2], [0, 1.03, -0.29], col(CC.beak));
    for (const sx of [-1, 1]) {
      g.box([0.07, 0.44, 0.2], [sx * 0.39, 0.62, 0], col(CC.black), [0, 0, sx * 18]);
      g.box([0.14, 0.05, 0.22], [sx * 0.12, 0.03, -0.06], col(CC.beak));
    }
    return g;
  },
  soldier: (g) => {
    for (const sx of [-1, 1]) { g.box([0.16, 0.66, 0.18], [sx * 0.11, 0.33, 0], col(CC.navy)); g.box([0.13, 0.5, 0.13], [sx * 0.33, 1.0, 0], col(CC.coat), [0, 0, sx * 6]); }
    g.box([0.48, 0.62, 0.3], [0, 0.98, 0], col(CC.coat));
    g.box([0.5, 0.08, 0.32], [0, 0.72, 0], col(CC.belly));
    g.box([0.08, 0.62, 0.32], [0, 0.98, 0], col(CC.belly), [0, 0, 35]);                           // cross belt
    g.sphere(0.17, [0, 1.42, 0], col(CC.skin), [1, 1, 1], 8);
    g.cyl(0.18, 0.18, 0.46, [0, 1.76, 0], col(CC.hat), 8);                                        // tall black hat
    g.box([0.06, 0.22, 0.06], [0.12, 2.0, -0.08], col(CC.gold));
    g.box([0.05, 1.2, 0.05], [0.38, 1.1, -0.1], col(CC.coal));                                    // rifle
    return g;
  },
  snowman: (g) => {
    g.sphere(0.85, [0, 0.8, 0], col(CC.snow), [1, 0.95, 1], 12);
    g.sphere(0.6, [0, 1.95, 0], col(CC.snow), [1, 1, 1], 10);
    g.sphere(0.42, [0, 2.78, 0], col(CC.snow), [1, 1, 1], 10);
    g.cyl(0.01, 0.08, 0.42, [0, 2.78, -0.58], col(CC.carrot), 6, [90, 0, 0]);
    for (const sx of [-1, 1]) { g.sphere(0.05, [sx * 0.14, 2.9, -0.37], col(CC.coal), [1, 1, 1], 4); g.box([0.06, 0.06, 1.0], [sx * 0.85, 2.05, 0], col(CC.stick), [0, 90, sx * 30]); }
    g.cyl(0.46, 0.46, 0.14, [0, 2.38, 0], col(CC.coat), 10);                                       // scarf
    g.cyl(0.3, 0.3, 0.5, [0, 3.3, 0], col(CC.hat), 10); g.cyl(0.45, 0.45, 0.05, [0, 3.07, 0], col(CC.hat), 10);
    return g;
  },
  snowball: (g) => { g.sphere(1, [0, 0, 0], col(CC.snow), [1, 1, 1], 10); g.cyl(1.01, 1.01, 0.18, [0, 0, 0], col(CC.furB), 12, [90, 0, 0]); return g; },          // the band shows the roll
  elf: (g) => {
    g.cyl(0.12, 0.34, 0.66, [0, 0.55, 0], col(CC.elf), 8);
    g.box([0.42, 0.07, 0.42], [0, 0.45, 0], col(CC.hat));
    for (const sx of [-1, 1]) { g.box([0.1, 0.24, 0.1], [sx * 0.1, 0.12, 0], col(CC.elfD)); g.box([0.08, 0.36, 0.08], [sx * 0.24, 0.78, 0], col(CC.elf), [0, 0, sx * 30]); g.box([0.05, 0.16, 0.08], [sx * 0.2, 1.1, 0], col(CC.skin), [0, 0, -sx * 50]); }
    g.sphere(0.19, [0, 1.06, 0], col(CC.skin), [1, 1, 1], 8);
    g.cyl(0.02, 0.2, 0.5, [0, 1.42, 0.04], col(CC.coat), 8, [-12, 0, 0]);
    g.sphere(0.06, [0, 1.66, 0.1], col(CC.belly), [1, 1, 1], 4);
    return g;
  },
  present: (g) => { g.box([1, 1, 1], [0, 0, 0], col(CC.present)); g.box([0.22, 1.03, 1.03], [0, 0, 0], col(CC.ribbon)); g.box([1.03, 1.03, 0.22], [0, 0, 0], col(CC.ribbon)); return g; },
  yeti: (g) => {
    g.sphere(1.0, [0, 1.55, 0], col(CC.fur), [1.1, 1.3, 0.9], 10);
    g.sphere(0.55, [0, 2.75, -0.05], col(CC.fur), [1, 1, 1], 8);
    g.box([0.6, 0.45, 0.2], [0, 2.7, -0.5], col(CC.face));
    for (const sx of [-1, 1]) {
      g.sphere(0.07, [sx * 0.14, 2.8, -0.61], col(CC.coal), [1, 1, 1], 4);
      g.cyl(0.3, 0.24, 1.5, [sx * 1.15, 1.6, 0], col(CC.furB), 8, [0, 0, sx * 12]);               // arms
      g.cyl(0.32, 0.36, 0.7, [sx * 0.45, 0.35, 0], col(CC.furB), 8);
      g.box([0.12, 0.22, 0.12], [sx * 0.3, 3.2, -0.05], col(CC.antler), [0, 0, sx * 25]);          // horns
    }
    return g;
  },
  bauble: (g) => { g.sphere(1, [0, 0, 0], col(CC.bauble), [1, 1, 1], 12); g.cyl(0.28, 0.28, 0.3, [0, 1.05, 0], col(CC.gold), 8); g.sphere(0.35, [0.4, 0.4, -0.6], col(CC.belly), [1, 1, 1], 5); return g; },
  bead: (g) => g.sphere(0.14, [0, 0, 0], col(CC.rope), [1, 1, 1], 5),
  sign: (g) => {
    g.box([0.12, 1.7, 0.12], [0, 0.85, 0], col(CC.coal));
    g.box([1.05, 1.05, 0.08], [0, 2.0, 0], col(CC.signR), [0, 0, 45]);
    g.box([0.8, 0.8, 0.1], [0, 2.0, 0], col(CC.sign), [0, 0, 45]);
    g.box([0.1, 0.36, 0.12], [0, 2.06, 0], col(CC.coal)); g.box([0.1, 0.1, 0.12], [0, 1.78, 0], col(CC.coal));
    return g;
  },
  snowband: (g) => { g.pos.push(-0.5, 0, -0.5, 0.5, 0, -0.5, 0.5, 0, 0.5, -0.5, 0, 0.5); g.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0); for (let i = 0; i < 4; i++) g.col.push(...col(CC.snow)); g.idx.push(0, 2, 1, 0, 3, 2); return g; },
};

// The rebuilt critter cast (rallycritters.mjs, the same rigs and clips as the TV: critter_anims.json): rigid parts with pivots, posed per being.
// Until it has loaded (or where it cannot), the stylised one-piece meshes above stand in.
let CAST = null;
Object.defineProperty(CRITTER_MESHES, 'partsReady', {
  value: import('./rallycritters.mjs')
    .then(module => module.loadCritterCast())
    .then(cast => {
      // the rest height of each model (its tallest part's top over the ground): the drawn size below is a height, as on the TV
      cast.height = {};
      for (const [kind, parts] of Object.entries(cast.meshes)) {
        let top = 0.2;
        for (const [name, m] of Object.entries(parts)) { const pv = cast.rigs[kind].parts[name]; for (let i = 1; i < m.positions.length; i += 3) top = Math.max(top, m.positions[i] + pv[1]); }
        cast.height[kind] = top;
      }
      cast.poses = new Map();
      Object.defineProperty(CRITTER_MESHES, 'parts', { value: cast.meshes });
      CAST = cast;
      return cast;
    })
    .catch(error => {
      console.warn('Jingle Rally critter meshes unavailable', error);
      return null;
    })
});
/** The rebuilt critter cast once loaded (rallycritters.mjs loadCritterCast, plus the rest height of each model and a pose sampler per being), else null. */
export function critterCast() { return CAST; }
const HERD_MESH = { reindeerCrossing: 'reindeer', penguinParade: 'penguin', toySoldiers: 'soldier' };
/** Drawn height (m) of each rig (RallyCritterViews.CritterHeight on the TV). */
const RIG_HEIGHT = { reindeer: 2.86, penguin: 1.84, soldier: 2.52, snowman: 3.3, elf: 1.75, yeti: 3.32 };
const _cBeings = [];
/** Only the critters this near the kart are drawn (m); their beings are cheap, but there are up to eight per critter. */
export const CRITTER_RANGE = 110;

/** A rigged being: the clip for its state and knock (hit reaction, recovery, the walk back, else the calm clip), its place, facing, tumble and size. */
function rigDraw(push, m, e, b, kind, x, z, heading, calm, calmT, knock, opts = {}) {
  const c = e.critter, rig = CAST.rigs[kind];
  const hitLen = rig.clips.hit?.length ?? 1.5, recLen = rig.clips.recover?.length ?? 0.5;
  let clip = calm, ct = calmT, tumble = 0, th = 0, lift = 0;
  if (knock) {
    x += knock.dx; z += knock.dz; lift = knock.dy; th = knock.th;
    const fade = opts.fade > 0 ? Math.max(0, Math.min(1, 1 - (knock.s - opts.fade) / 0.3)) : 1;
    tumble = Math.max(-(opts.cap ?? 99), Math.min(opts.cap ?? 99, knock.ta)) * fade;
    if (knock.s < hitLen && !knock.bk) { clip = 'hit'; ct = knock.s; }
    else if (knock.s < hitLen + recLen) { clip = 'recover'; ct = knock.s - hitLen; }
    else if (knock.bk && knock.dx * knock.dx + knock.dz * knock.dz > 0.01) { heading = Math.atan2(-knock.dx, knock.dz); clip = 'walk'; ct = walkTime(kind, knock.s * 3, opts.scale); }
  }
  const dx = x - c.ox, dz = z - c.oz, lat = dx * c.nx + dz * c.nz, along = dx * c.tx + dz * c.tz;
  const y = m.positionAt(e.smid + along, lat).y + lift + (opts.lift || 0);
  const s = opts.scale ?? (RIG_HEIGHT[kind] || 1) / CAST.height[kind];
  push('rig', x, y, z, heading, 0, s, s, s, undefined, 0, 0, { kind, clip, t: ct, th, tumble, key: `${m.pieceIndex}:${e.index}:${b}` });
}
function walkTime(kind, dist, scale) {
  const w = CAST.rigs[kind].clips.walk, s = scale ?? (RIG_HEIGHT[kind] || 1) / CAST.height[kind];
  return w && w.stride > 0.01 ? dist / (w.stride * s) * w.length : dist;
}

/** The draws of one critter at clock t (rallycritters.js, the TV's timing): the beings by state (idle, walking, the wind-ups), each moved and posed by
 *  its knock from the server (`knocks`, RallyCritKnock: a kart or an item threw it), the snowball, the bauble on its rope, the present. No warnings:
 *  the critters simply cross. */
function critterDraws(m, e, t, push, knocks) {
  const c = e.critter, yAt = (lat, along) => m.positionAt(e.smid + along, lat).y;
  const kn = (b) => knocks && knocks.get(`${m.pieceIndex}:${e.index}:${b}`);
  const [ph, into] = critterPhase(c, t);
  const be = critterBeings(c, t, _cBeings);
  switch (c.kind) {
    case 'reindeerCrossing': case 'penguinParade': case 'toySoldiers': {
      const mesh = HERD_MESH[c.kind];
      for (let i = 0; i < be.length; i++) {
        const b = be[i], ph2 = i * 1.7;
        if (CAST) {
          const walk = b.state === 2;
          rigDraw(push, m, e, i, mesh, b.x, b.z, b.heading, walk ? 'walk' : 'idle', walk ? walkTime(mesh, b.gait) + i * 0.13 : t + i * 0.77, kn(i),
            { cap: mesh === 'reindeer' ? 0.61 : 99, fade: mesh === 'penguin' ? 0.4 : -1 });
          continue;
        }
        let y = yAt(b.lat, b.along), pitch = 0, roll = 0;
        if (b.state === 2) {                                           // walking: a trot, a waddle, a march
          const g = b.gait + ph2;
          if (mesh === 'reindeer') { y += 0.12 * Math.abs(Math.sin(g * 2.2)); pitch = 0.06 * Math.sin(g * 2.2); }
          else if (mesh === 'penguin') { roll = 0.22 * Math.sin(g * 5); y += 0.03 * Math.abs(Math.sin(g * 5)); }
          else { y += 0.05 * Math.abs(Math.sin(g * 4)); roll = 0.05 * Math.sin(g * 4); }
        }
        push(mesh, b.x, y, b.z, b.heading, pitch, 1, 1, 1, undefined, roll);
      }
      break;
    }
    case 'snowmanRoller': {
      const b = be[0], y = yAt(b.lat, 0);
      const warn = CAST?.rigs.snowman.clips.warn;
      if (CAST) rigDraw(push, m, e, 0, 'snowman', b.x, b.z, b.heading, ph === 1 && warn ? 'warn' : 'idle', ph === 1 && warn ? Math.min(1, into / c.warn) * warn.length : t, kn(0), { cap: 0.35 });
      else push('snowman', b.x, y, b.z, b.heading, ph === 1 ? 0.25 * Math.min(1, into / c.warn) : 0, 1, 1, 1);      // winds up: leans back
      if (ph === 1) {                                                  // the wind-up: the next ball grows on the bank
        const f = Math.min(1, into / Math.max(c.warn, 0.05)), r = c.radius * (0.35 + 0.65 * f), lat = c.side * (c.half + CR.ballStartOut), [x, z] = critterWorld(c, lat, 0);
        push('snowball', x, yAt(lat, 0) + r, z, b.heading, 0, r, r, r);
      }
      const s = snowball(c, t);
      if (s) { const [x, z] = critterWorld(c, s.lat, s.along); push('snowball', x, yAt(s.lat, s.along) + c.radius, z, b.heading, -s.rolled / c.radius, c.radius, c.radius, c.radius); }
      break;
    }
    case 'elfThrower': {
      const b = be[0], y = yAt(b.lat, 0) + b.height;
      const p = present(c, t), hop = p.state === 1 ? 0.15 * Math.abs(Math.sin(t * 10)) : 0;
      const warn = CAST?.rigs.elf.clips.warn;
      if (CAST) rigDraw(push, m, e, 0, 'elf', b.x, b.z, b.heading, ph === 1 && warn ? 'warn' : 'idle', ph === 1 && warn ? Math.min(1, into / c.warn) * warn.length : t, kn(0), { lift: b.height + hop });
      else push('elf', b.x, y + hop, b.z, b.heading, p.state === 1 ? -0.2 : 0, 1, 1, 1);
      const pk = kn(1);
      if (p.state || pk) {
        const [tx, tz] = critterWorld(c, p.lat, p.along), ty = yAt(p.lat, p.along), s = c.radius * 0.75;
        if (p.state === 1) {                                           // in flight from the elf's hand
          const hx = b.x, hy = y + CR.elfHand, hz = b.z, f = p.f;
          push('present', hx + (tx - hx) * f, hy + (ty + s / 2 - hy) * f + 4 * f * (1 - f), hz + (tz - hz) * f, t * 6, t * 4, s, s, s);
        } else if (CAST && pk) rigDraw(push, m, e, 1, 'present', tx, tz, e.heading + 0.4, 'idle', t, pk, { scale: 1.5 / 0.76, lift: 0.34 * 1.5 / 0.76 });
        else if (p.state === 2) push('present', tx, ty + s / 2, tz, e.heading + 0.4, 0, s, s, s);
        else if (p.state === 3) { const k = 1 + 0.6 * p.f; push('present', tx, ty + s / 2 * k, tz, e.heading + 0.4, 0, s * k, s * k, s * k, 1 - p.f); }
      }
      break;
    }
    case 'yeti': {
      const b = be[0], y = yAt(b.lat, 0) + b.height;
      const warn = CAST?.rigs.yeti.clips.warn;
      if (CAST) rigDraw(push, m, e, 0, 'yeti', b.x, b.z, b.heading, ph === 1 && warn ? 'warn' : 'idle', ph === 1 && warn ? Math.min(1, into / c.warn) * warn.length : t, kn(0), { lift: b.height, cap: 0.31 });
      else {
        const roar = ph === 1 ? Math.min(1, into / 0.4) : ph === 2 && into < CR.yetiSlide ? 1 - into / CR.yetiSlide : 0;   // rears up, then slams the snow down
        push('yeti', b.x, y + 0.2 * roar, b.z, b.heading, 0.3 * roar, 1, 1 + 0.12 * roar, 1);
      }
      const cov = snowCover(c, t);
      if (cov > 0) {                                                   // the snow slide: from the yeti's edge across `cov` of the road, s0..s1
        const w = 2 * c.half * cov, lat = c.side * (c.half - w / 2), len = c.s1 - c.s0, along = (c.s0 + c.s1) / 2 - e.smid, [x, z] = critterWorld(c, lat, along);
        push('snowband', x, yAt(lat, along) + 0.045, z, e.heading, 0, w, 1, len);
      }
      break;
    }
    case 'pendulumGate': {
      const b = be[0], [px, pz] = critterWorld(c, 0, 0), pivotY = c.oy + c.beamHeight;
      let bx = b.x, bz = b.z, by = c.oy + b.height;
      const k = kn(0);
      if (k) { bx += k.dx; bz += k.dz; }                              // knocked off its swing (the rope keeps its length near enough)
      for (let i = 1; i <= 5; i++) { const f = i / 6; push('bead', px + (bx - px) * f, pivotY + (by - pivotY) * f, pz + (bz - pz) * f, 0, 0, 1, 1, 1); }
      if (CAST) push('rig', bx, by, bz, e.heading, 0, c.radius / 0.99, c.radius / 0.99, c.radius / 0.99, undefined, 0, 0,
        { kind: 'bauble', clip: k && k.s < (CAST.rigs.bauble.clips.hit?.length ?? 2) ? 'hit' : 'idle', t: k ? k.s : t, th: 0, tumble: 0, key: `${m.pieceIndex}:${e.index}:0` });
      else push('bauble', bx, by, bz, e.heading, 0, c.radius, c.radius, c.radius, undefined, -b.gait);
      break;
    }
    default: break;
  }
}

// ---------------------------------------------------------------- moving parts: a list of draws for the clock
/** Names of the unit meshes `elementDraws` refers to; rally3d.js builds one each (see ELEMENT_MESHES). */
export const ELEMENT_MESHES = {
  arm: (g) => g.box([1, 1, 1], [0, 0, 0], col(C.red)),
  disc: (g) => { g.cyl(1, 1, 0.5, [0, 0.25, 0], col(C.discA), 24); g.box([2, 0.12, 0.35], [0, 0.56, 0], col(C.discB)); g.box([0.35, 0.12, 2], [0, 0.56, 0], col(C.discB)); return g; },
  plat: (g) => g.box([1, 1, 1], [0, -0.5, 0], col(C.plat)),
  deck: (g) => g.box([1, 1, 1], [0, -0.5, -0.5], col(C.wood)),
  plate: (g) => g.box([1, 1, 1], [0, -0.5, 0], col(C.road)),
  ball: (g) => g.sphere(1, [0, 0, 0], col(C.white), [1, 1, 1], 8),
  cone: (g) => g.cyl(0.02, 1, 1, [0, 0, 0], col(C.ice), 8),
  gift: (g) => { g.box([1.3, 1.3, 1.3], [0, 0, 0], col(C.teal)); g.box([0.28, 1.34, 1.34], [0, 0, 0], col(C.pink)); g.box([1.34, 1.34, 0.28], [0, 0, 0], col(C.pink)); return g; },
  warn: (g) => { g.pos.push(-1, 0, -1, 1, 0, -1, 1, 0, 1, -1, 0, 1); g.nrm.push(0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0); for (let i = 0; i < 4; i++) g.col.push(...col(C.red)); g.idx.push(0, 2, 1, 0, 3, 2); return g; },
  ...CRITTER_MESHES,
};

const _draws = [];
/**
 * The moving elements near (x,z) at clock t (seconds) as draws {mesh, x, y, z, yaw, pitch, sx, sy, sz, alpha?, roll, emit}; the critters
 * (rallycritters.js) only within CRITTER_RANGE.
 * `range` metres around the kart; the array is reused between calls.
 */
export function elementDraws(main, t, x, z, range = 170, knocks = null) {
  _draws.length = 0;
  const push = (mesh, px, py, pz, yaw, pitch, sx, sy, sz, alpha, roll = 0, emit = 0, rig = null) => _draws.push({ mesh, x: px, y: py, z: pz, yaw, pitch, sx, sy, sz, alpha, roll, emit, rig });
  for (const m of main.pieces) {
    for (const e of m.elements) {
      if (Math.abs(e.cx - x) > range + e.reach || Math.abs(e.cz - z) > range + e.reach) continue;
      if (e.critter) { if (Math.hypot(e.cx - x, e.cz - z) < Math.min(range, CRITTER_RANGE) + e.reach) critterDraws(m, e, t, push, knocks); continue; }
      switch (e.kind) {
        case 'rotatingDisc': push('disc', e.cx, e.cy, e.cz, e.omega * t, 0, e.radius, 1, e.radius); break;
        case 'spinBlade':
        case 'swingArm':
          for (let a = 0; a < e.arms; a++) {
            const ang = e.heading + armAngle(e, t) + a * Math.PI * 2 / Math.max(1, e.arms), L = armLength(e), r = armRadius(e);
            push('arm', e.cx + Math.sin(ang) * L / 2, e.cy + 1.1, e.cz - Math.cos(ang) * L / 2, ang, 0, r * 2, r * 2, L);   // the sim's capsule
          }
          break;
        case 'movingPlatform': {
          const c = platformCentre(e, t), pl = m.positionAt(c, 0);
          push('plat', pl.x, pl.y, pl.z, e.heading, 0, pl.half * 2, 0.5, e.length);
          break;
        }
        case 'drawbridge': {
          const f = cycle(t, e.period, e.phase);
          // down for `down` of the cycle; lifts over the next 10 %, stays up, lowers over the last 10 %
          let lift = 0;
          if (f >= e.down) lift = Math.min(1, (f - e.down) / 0.1);
          if (f > 0.9 && f >= e.down) lift = Math.min(lift, (1 - f) / 0.1);
          const p0 = m.positionAt(e.s0, 0);
          push('deck', p0.x, p0.y, p0.z, e.heading, lift * 75 * DEG, p0.half * 2, 0.5, e.s1 - e.s0);
          break;
        }
        case 'trapdoor':
          if (!trapOpen(e, t)) {
            const c = m.positionAt(e.smid, 0), len = e.s1 - e.s0, lw = (e.latMax - e.latMin) * c.half;
            const pl = m.positionAt(e.smid, e.latMid * c.half);
            push('plate', pl.x, pl.y + 0.02, pl.z, e.heading, 0, lw, 0.2, len);
          }
          break;
        case 'snowballCannon': {
          const b = ball(e, t);
          if (b) push('ball', b.x, e.cy + 0.9, b.z, 0, 0, e.radius, e.radius, e.radius);
          break;
        }
        case 'icicle': {
          const [st, f] = icicleState(e, t);
          if (st === 1) {
            push('warn', e.cx, e.cy + 0.06, e.cz, 0, 0, e.radius * (0.3 + 0.7 * f), 1, e.radius * (0.3 + 0.7 * f), 0.5);
            push('cone', e.cx, e.cy + 8.2, e.cz, 0, Math.PI, e.radius * 0.8, 3.6, e.radius * 0.8);
          } else if (st === 2) push('cone', e.cx, e.cy + 8.2 - 8.0 * f * f, e.cz, 0, Math.PI, e.radius * 0.8, 3.6, e.radius * 0.8);
          break;
        }
        case 'giftBox': push('gift', e.cx, e.cy + 1.5 + Math.sin(t * 2.4 + e.index) * 0.18, e.cz, t * 1.4 + e.index, 0.25, 1, 1, 1); _draws[_draws.length - 1].respawn = e.respawn; break;
        default: break;
      }
    }
  }
  return _draws;
}

// ---------------------------------------------------------------- landmarks
/** How far (m from the centreline) a kart can reach beside sample k of a piece: the verge and its land (RallyLand), a shoulder, or just past the road. */
function reachAt(p, k) {
  const sec = p.data.sections[p.section[k]];
  const r = (e, sgn) => (e === 'verge' ? p.groundLimitAt(k, sgn) : e === 'shoulder' ? p.Half[k] + sec.shoulderWidth : p.Half[k] + 0.8);
  return Math.max(r(sec.leftEdge, -1), r(sec.rightEdge, 1));
}
/** LANDMARK_CLEAR m: the free band the phone keeps between a landmark stand-in and the ground a kart can reach. */
export const LANDMARK_CLEAR = 2;
/** True when a disc of radius r at (x, z) keeps LANDMARK_CLEAR off every road, verge and land (any piece, any height: a stand-in is a solid-looking lump). */
export function clearOfDrivable(main, x, z, r) {
  for (const p of main.pieces) {
    for (let k = 0; k < p.count; k++) {
      const dx = p.X[k] - x, dz = p.Z[k] - z, need = r + reachAt(p, k) + LANDMARK_CLEAR;
      if (dx * dx + dz * dz < need * need) return false;
    }
  }
  return true;
}
/** Plan radius (m) of a landmark's stand-in as addLandmarks draws it (the solid part near the ground; a fir's crown is high above the karts). */
export function standInRadius(lm) {
  const h = lm.height || 20;
  switch (lm.kind) {
    case 'christmasTree': return 0.07 * h;
    case 'santa': return 4.1 * (h / 12);
    case 'rocketSleigh': return 0.75 * Math.max(12, h * 1.1);
    case 'lakeLodge': return 0.62 * Math.max(14, h * 1.2);
    case 'gingerbreadWindmill': return 0.3 * h;
    case 'workshop': case 'gingerbreadVillage': return 0;        // checked part by part
    default: return 2.9;
  }
}
/**
 * Where the phone stands a landmark's stand-in: its own spot when that is clear of the drivable ground, otherwise the nearest clear spot around
 * it (rings 4 m apart), facing the road. The TV's Santa arches over the road (legs either side, the sack a tunnel, the belt the jump ramp); the
 * phone's stand-in is a solid figure, and stood on its spot it blocked the road on the approach to Santa's Buckle Leap: the user drove through it.
 * Returns { x, z, heading, moved }.
 */
export function landmarkSpot(main, lm) {
  const r = standInRadius(lm), x0 = lm.x, z0 = lm.z;
  if (lm.kind === 'christmasTree' || r <= 0 || clearOfDrivable(main, x0, z0, r)) return { x: x0, z: z0, heading: lm.heading || 0, moved: false };
  for (let ring = 4; ring <= 200; ring += 4) {
    const n = Math.max(8, Math.round((ring * 2 * Math.PI) / 6));
    for (let i = 0; i < n; i++) {
      const a = (i / n) * 2 * Math.PI, x = x0 + Math.sin(a) * ring, z = z0 - Math.cos(a) * ring;
      if (!clearOfDrivable(main, x, z, r)) continue;
      // face the nearest road
      let best = Infinity, bx = x0, bz = z0;
      for (const p of main.pieces) for (let k = 0; k < p.count; k += 2) { const d = (p.X[k] - x) ** 2 + (p.Z[k] - z) ** 2; if (d < best) { best = d; bx = p.X[k]; bz = p.Z[k]; } }
      return { x, z, heading: Math.atan2(bx - x, -(bz - z)), moved: true };
    }
  }
  return { x: x0, z: z0, heading: lm.heading || 0, moved: false };
}
/** The houses of a gingerbread village stand-in: [x, z, radius, scale, yaw index]; a house that would stand on drivable ground is left out. */
export function villageHouses(main, lm, detail = 1) {
  const n = detail >= 1 ? 7 : 4, out = [];
  for (let i = 0; i < n; i++) {
    const a = i * 2.4 + 0.5, r = 6 + (i % 3) * 7 + i * 1.5, s = 1 + (i % 3) * 0.35, hx = lm.x + Math.cos(a) * r, hz = lm.z + Math.sin(a) * r, hr = Math.hypot(3.5 * s, 3 * s);
    if (clearOfDrivable(main, hx, hz, hr)) out.push([hx, hz, hr, s, i]);
  }
  return out;
}
/** Every solid-looking footprint the phone's landmark stand-ins put on the ground: { id, kind, x, z, r } (the node test checks them against the roads). */
export function landmarkFootprints(main, detail = 1) {
  const out = [];
  for (const lm of main.data.landmarks || []) {
    if (lm.kind === 'gingerbreadVillage') { for (const [x, z, r] of villageHouses(main, lm, detail)) out.push({ id: lm.id, kind: lm.kind, x, z, r }); continue; }
    if (lm.kind === 'workshop') continue;      // a glass cutaway over the road (four corner towers): no such landmark on the built-in tracks
    const sp = landmarkSpot(main, lm);
    out.push({ id: lm.id, kind: lm.kind, x: sp.x, z: sp.z, r: standInRadius(lm), moved: sp.moved });
  }
  return out;
}

/** Cheap boxes, cones and spheres for the landmarks of the track file; Santa is a big figure beside the road (landmarkSpot). */
export function addLandmarks(g, main, detail = 1) {
  for (const lm0 of main.data.landmarks || []) {
    const sp = landmarkSpot(main, lm0), lm = { ...lm0, x: sp.x, z: sp.z, heading: sp.heading };
    const h = lm.height || 20, x = lm.x, y = lm.y || 0, z = lm.z, yawDeg = -(lm.heading || 0) / DEG;
    switch (lm.kind) {
      case 'christmasTree': {
        const R = h * 0.3;
        g.cyl(0.04 * h, 0.07 * h, 0.16 * h, [x, y + 0.08 * h, z], col(C.trunk), 10);
        const tiers = detail >= 1 ? 5 : 3;
        for (let i = 0; i < tiers; i++) {
          const f = i / tiers, r = R * (1 - f * 0.78), th = (h * 0.86) / tiers * 1.5;
          g.cyl(0.03, r, th, [x, y + h * 0.16 + f * h * 0.66 + th / 2, z], col(i % 2 ? C.green : C.greenD), 14);
        }
        g.box([h * 0.07, h * 0.07, h * 0.07], [x, y + h * 0.99, z], col(C.gold), [0, 45, 45]);
        if (detail >= 1) for (let i = 0; i < 12; i++) {
          const a = i * 2.4, f = 0.15 + (i % 6) * 0.11, r = R * (1 - f * 0.78) * 0.85;
          g.sphere(h * 0.018, [x + Math.cos(a) * r, y + h * (0.12 + f * 0.7), z + Math.sin(a) * r], col(i % 2 ? C.red : C.gold), [1, 1, 1], 5);
        }
        break;
      }
      case 'workshop': {
        // a glass cutaway: only the frame (four towers, a roof slab, a sign), so the road stays visible through it
        const w = h * 1.5;
        for (const sx of [-1, 1]) for (const sz of [-1, 1]) g.box([1.6, h, 1.6], [x + sx * w / 2, y + h / 2, z + sz * w / 2], col(C.post));
        g.box([w + 3, 1.2, w + 3], [x, y + h + 0.6, z], col(C.red));
        g.box([w * 0.4, 3.2, 1], [x, y + h + 2.8, z - w / 2 - 0.5], col(C.white), [0, yawDeg, 0]);
        for (const sx of [-1, 1]) g.cyl(0.05, 2.4, 4.2, [x + sx * w * 0.28, y + h + 3.3, z], col(C.green), 8);
        break;
      }
      case 'rocketSleigh': {
        const L = Math.max(12, h * 1.1), r = Math.max(2, h * 0.14);
        g.box([r * 2.2, r, L * 0.7], [x, y + r, z], col(C.red), [0, yawDeg, 0]);
        g.box([r * 2.4, r * 0.35, L * 0.75], [x, y + r * 1.6, z], col(C.gold), [0, yawDeg, 0]);
        const fx = Math.sin(lm.heading || 0), fz = -Math.cos(lm.heading || 0);
        g.cyl(0.05, r * 0.9, L * 0.42, [x - fx * L * 0.5, y + r, z - fz * L * 0.5], col(C.steel), 10, [90, yawDeg, 0]);
        g.sphere(r * 0.8, [x + fx * L * 0.42, y + r * 1.6, z + fz * L * 0.42], col(C.white), [1, 0.8, 1], 8);
        for (const sx of [-1, 1]) g.box([0.4, 0.4, L * 0.85], [x - fz * sx * r * 1.0, y + 0.3, z + fx * sx * r * 1.0], col(C.steel), [0, yawDeg, 0]);
        break;
      }
      case 'lakeLodge': {
        const w = Math.max(14, h * 1.2);
        g.box([w, h * 0.55, w * 0.7], [x, y + h * 0.275, z], col(C.brown), [0, yawDeg, 0]);
        g.cyl(0.05, w * 0.78, h * 0.5, [x, y + h * 0.55 + h * 0.25, z], col(C.icing), 4, [0, 45 + yawDeg, 0]);
        g.box([2.2, 3.4, 0.4], [x, y + 1.7, z + w * 0.35 + 0.1], col(C.dark), [0, yawDeg, 0]);
        g.box([2.4, 7, 2.4], [x + w * 0.28, y + h * 0.6 + 3, z], col(C.post));
        break;
      }
      case 'santa': {
        const s = h / 12;                   // a standing figure `h` metres tall
        g.cyl(2.2 * s, 3.4 * s, 6 * s, [x, y + 3 * s, z], col(C.red), 14);                              // coat
        g.box([6.9 * s, 0.9 * s, 6.9 * s], [x, y + 3.4 * s, z], col(C.dark), [0, yawDeg, 0]);          // belt
        g.box([1.4 * s, 1.0 * s, 0.4 * s], [x, y + 3.4 * s, z - 3.4 * s], col(C.gold), [0, yawDeg, 0]);
        g.sphere(1.9 * s, [x, y + 7.4 * s, z], col(C.skin), [1, 1, 1], 12);                            // head
        g.sphere(1.7 * s, [x, y + 6.5 * s, z - 0.9 * s], col(C.white), [1.1, 1.0, 0.9], 10);            // beard
        g.cyl(0.05, 2.0 * s, 3.4 * s, [x, y + 10 * s, z], col(C.red), 12);                             // hat
        g.sphere(0.55 * s, [x + 0.4 * s, y + 11.7 * s, z], col(C.white), [1, 1, 1], 6);
        g.cyl(2.1 * s, 2.1 * s, 0.7 * s, [x, y + 8.7 * s, z], col(C.white), 12);                       // hat brim
        for (const sx of [-1, 1]) g.cyl(0.8 * s, 0.9 * s, 4.6 * s, [x + sx * 3.1 * s, y + 4 * s, z], col(C.red), 8, [0, 0, sx * 14]);
        g.cyl(1.2 * s, 1.2 * s, 1.0 * s, [x - 2.2 * s, y + 0.5 * s, z - 0.4 * s], col(C.dark), 8);
        g.cyl(1.2 * s, 1.2 * s, 1.0 * s, [x + 2.2 * s, y + 0.5 * s, z - 0.4 * s], col(C.dark), 8);
        break;
      }
      case 'gingerbreadVillage': {
        for (const [hx, hz, , s, i] of villageHouses(main, lm0, detail)) {
          g.box([7 * s, 5 * s, 6 * s], [hx, y + 2.5 * s, hz], col(C.brown), [0, i * 37, 0]);
          g.cyl(0.05, 5.6 * s, 3 * s, [hx, y + 6.4 * s, hz], col(C.icing), 4, [0, 45 + i * 37, 0]);
          g.box([1.4 * s, 2.4 * s, 0.3], [hx, y + 1.2 * s, hz], col(C.red), [0, i * 37, 0]);
        }
        break;
      }
      case 'gingerbreadWindmill': {
        // a gingerbread tower with an icing cap and four wafer sails (still: a static stand-in, the TV turns them)
        const fx = Math.sin(lm.heading || 0), fz = -Math.cos(lm.heading || 0), hub = [x + fx * h * 0.2, y + h * 0.78, z + fz * h * 0.2];
        g.cyl(h * 0.16, h * 0.24, h * 0.75, [x, y + h * 0.375, z], col(C.brown), 8);
        g.cyl(0.05, h * 0.22, h * 0.25, [x, y + h * 0.87, z], col(C.icing), 8);
        g.box([h * 0.1, h * 0.16, 0.4], [x + fx * h * 0.24, y + h * 0.08, z + fz * h * 0.24], col(C.red), [0, yawDeg, 0]);
        for (let i = 0; i < 4; i++) g.box([h * 0.09, h * 0.5, 0.25], [hub[0] - fz * Math.cos(i * Math.PI / 2) * h * 0.26, hub[1] + Math.sin(i * Math.PI / 2) * h * 0.26, hub[2] + fx * Math.cos(i * Math.PI / 2) * h * 0.26], col(i % 2 ? C.icing : C.gold), [0, yawDeg, 90 * (i + 1)]);
        g.sphere(h * 0.05, hub, col(C.red), [1, 1, 1], 6);
        break;
      }
      default: g.box([4, h || 8, 4], [x, y + (h || 8) / 2, z], col(C.post)); break;
    }
  }
}
