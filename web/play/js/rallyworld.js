// Party Elephant phone page: Jingle Rally world dressing for the chase-camera renderer (rally3d.js). Cheap placeholders, built in code from
// the track data (rallytrack.js pieces, rallyelements.js elements, the `landmarks` list): tunnel roofs, the static parts of the elements
// (pads, belts, rings, cannons, hubs, trapdoor pits), the moving parts as a list of draws for the clock (blades, discs, platforms,
// bridges, trapdoor plates, snowballs, icicles, gift boxes), and the landmarks (fir, workshop frame, sleigh, lodge, Santa, village).
// No GL here: it fills a `Geo` (gl3d.js) and returns plain objects, so it also runs under node. The realistic art replaces it later.
import { DEG, hex, Geo } from './gl3d.js';
import { cycle, deckDown, trapOpen, platformCentre, armAngle, armLength, armRadius, ball, icicleState } from './rallyelements.js';

const C = {
  roof: hex('4A4466'), roofTop: hex('6C6590'), post: hex('8A84AE'), lampWarm: hex('FFD27A'), lampCool: hex('9FD8FF'),
  pad: hex('FFC93C'), padB: hex('FFF6E5'), belt: hex('4B4658'), beltB: hex('7A7490'), ring: hex('45D6FF'), steel: hex('B7C2D6'), dark: hex('2A2433'),
  red: hex('F2364B'), white: hex('FFF6E5'), pit: hex('15121F'), wood: hex('9A6A3C'), gold: hex('FFC93C'), green: hex('1F9A5A'), greenD: hex('176E43'),
  trunk: hex('7A4B2B'), skin: hex('F2C9A0'), brown: hex('B07A4A'), icing: hex('FFF6E5'), glass: hex('9FD8FF'), ice: hex('BFE9FF'), teal: hex('2EC4B6'), pink: hex('FF7BAC'),
  discA: hex('8E5CF2'), discB: hex('FFF6E5'), plat: hex('FF8A1F'), road: hex('6B6784'),
  boostA: hex('1E8FD0'), boostB: hex('2FA4E6'), boostC: hex('FFF6E5'), slowA: hex('B23E6A'), slowB: hex('C24C78'), slowC: hex('FF9EC0'),
};
const col = (c, a = 1) => [c[0], c[1], c[2], a];
const UP = [0, 1, 0];

function quad(g, a, b, c, d, n, color) {
  const base = g.count;
  for (const p of [a, b, c, d]) { g.pos.push(p[0], p[1], p[2]); g.nrm.push(n[0], n[1], n[2]); g.col.push(color[0], color[1], color[2], color[3] ?? 1); }
  g.idx.push(base, base + 1, base + 2, base, base + 2, base + 3);
}

// ---------------------------------------------------------------- tunnels
/** Roof ribbon, arch posts and lamps over every stretch of a piece whose section has a `ceiling` (RallySection.ceiling). */
export function addTunnels(g, m, detail = 1) {
  const D = m.data, M = m.count, last = m.isOpen ? M - 1 : M;
  const postEvery = detail >= 2 ? 4 : 6;
  for (let k = 0; k < last; k++) {
    const sec = D.sections[m.section[k]], c = sec.ceiling || 0;
    if (c <= 0) continue;
    const k2 = m._nx(k);
    const P = (kk, d, y) => [m.X[kk] - m.Tz[kk] * d, m.Y[kk] + m.Bank[kk] * d + y, m.Z[kk] + m.Tx[kk] * d];
    const h0 = m.Half[k] + 1.6, h1 = m.Half[k2] + 1.6;
    quad(g, P(k, -h0, c), P(k, h0, c), P(k2, h1, c), P(k2, -h1, c), [0, -1, 0], col(C.roof));                  // underside
    quad(g, P(k, -h0, c + 0.45), P(k, h0, c + 0.45), P(k2, h1, c + 0.45), P(k2, -h1, c + 0.45), UP, col(C.roofTop));   // top
    for (const sg of [-1, 1]) quad(g, P(k, sg * h0, c), P(k, sg * h0, c + 0.45), P(k2, sg * h1, c + 0.45), P(k2, sg * h1, c), [sg, 0, 0], col(C.roof));
    const yaw = Math.atan2(m.Tx[k], -m.Tz[k]);
    if (k % postEvery === 0) for (const sg of [-1, 1]) {
      const p = P(k, sg * (m.Half[k] + 1.3), c / 2);
      g.box([0.7, c, 0.7], p, col(C.post), [0, -yaw / DEG, 0]);
    }
    if (k % 4 === 2 && sec.lights !== 'none') {
      const p = P(k, 0, c - 0.25);
      g.box([1.4, 0.18, 1.4], p, col(sec.lights === 'cool' ? C.lampCool : C.lampWarm), [0, -yaw / DEG, 0]);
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
        default: break;
      }
    }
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
};

const _draws = [];
/**
 * The moving elements near (x,z) at clock t (seconds) as draws {mesh, x, y, z, yaw, pitch, sx, sy, sz, alpha?}.
 * `range` metres around the kart; the array is reused between calls.
 */
export function elementDraws(main, t, x, z, range = 170) {
  _draws.length = 0;
  const push = (mesh, px, py, pz, yaw, pitch, sx, sy, sz, alpha) => _draws.push({ mesh, x: px, y: py, z: pz, yaw, pitch, sx, sy, sz, alpha });
  for (const m of main.pieces) {
    for (const e of m.elements) {
      if (Math.abs(e.cx - x) > range + e.reach || Math.abs(e.cz - z) > range + e.reach) continue;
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
        case 'giftBox': push('gift', e.cx, e.cy + 1.5 + Math.sin(t * 2.4 + e.index) * 0.18, e.cz, t * 1.4 + e.index, 0.25, 1, 1, 1); break;
        default: break;
      }
    }
  }
  return _draws;
}

// ---------------------------------------------------------------- landmarks
/** Cheap boxes, cones and spheres for the landmarks of the track file; Santa is a little figure on the hill. */
export function addLandmarks(g, main, detail = 1) {
  for (const lm of main.data.landmarks || []) {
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
        const n = detail >= 1 ? 7 : 4;
        for (let i = 0; i < n; i++) {
          const a = i * 2.4 + 0.5, r = 6 + (i % 3) * 7 + i * 1.5, s = 1 + (i % 3) * 0.35, hx = x + Math.cos(a) * r, hz = z + Math.sin(a) * r;
          g.box([7 * s, 5 * s, 6 * s], [hx, y + 2.5 * s, hz], col(C.brown), [0, i * 37, 0]);
          g.cyl(0.05, 5.6 * s, 3 * s, [hx, y + 6.4 * s, hz], col(C.icing), 4, [0, 45 + i * 37, 0]);
          g.box([1.4 * s, 2.4 * s, 0.3], [hx, y + 1.2 * s, hz], col(C.red), [0, i * 37, 0]);
        }
        break;
      }
      default: g.box([4, h || 8, 4], [x, y + (h || 8) / 2, z], col(C.post)); break;
    }
  }
}
