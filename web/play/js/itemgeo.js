// Party Elephant phone page: geometry of the race items shared by the two kart games' phone views (pop3d.js for Jingle Pop,
// rallyitems3d.js for Jingle Rally), shaped and coloured as the TV's item models (facing -z, built at the origin). Each builder returns a
// gl3d.js Geo; the caller uploads it once (geoMesh). Vertex alpha T1 (0.4) marks the parts the renderer tints (the shaders' uTint).
import { hex, Geo } from './gl3d.js';

export const T1 = 0.4;
const col = (c, a = 1) => [c[0], c[1], c[2], a];
const C = { dark: hex('2A2433'), gold: hex('FFC93C'), red: hex('F2364B'), white: hex('FFF6E5'), brown: hex('6B4A3A'), breast: hex('E8622C'), beak: hex('F2B33D') };

/** A robin: brown back, orange-red breast, round head, yellow beak, fanned tail (the wings are drawn apart, flapping: robinWingGeo). */
export function robinGeo() {
  const rb = new Geo();
  rb.sphere(0.34, [0, 0, 0.05], col(C.brown), [0.85, 0.8, 1.2], 8);
  rb.sphere(0.27, [0, -0.05, -0.2], col(C.breast), [0.9, 0.9, 0.8], 8);
  rb.sphere(0.2, [0, 0.2, -0.36], col(C.brown), [1, 1, 1], 8);
  rb.sphere(0.045, [-0.1, 0.25, -0.5], col(C.dark), [1, 1, 1], 4); rb.sphere(0.045, [0.1, 0.25, -0.5], col(C.dark), [1, 1, 1], 4);
  rb.cyl(0.0, 0.07, 0.18, [0, 0.18, -0.6], col(C.beak), 6, [-90, 0, 0]);
  rb.box([0.3, 0.05, 0.36], [0, 0.08, 0.45], col(hex('4E3528')), [-15, 0, 0]);
  return rb;
}
/** One robin wing, hinged at x = 0 (drawn twice, the second turned half round, rolled for the flap). */
export const robinWingGeo = () => new Geo().box([0.62, 0.05, 0.34], [0.31, 0, 0], col(hex('5A3C2E')));

/** A bow of gold ribbon (on top of a present). */
export function bowGeo() {
  const bow = new Geo();
  bow.sphere(0.16, [-0.14, 0, 0], col(C.gold), [1, 0.7, 0.6], 6); bow.sphere(0.16, [0.14, 0, 0], col(C.gold), [1, 0.7, 0.6], 6); bow.sphere(0.07, [0, 0, 0], col(C.gold), [1, 1, 1], 5);
  return bow;
}
/** A unit present (1 m cube, centred) with gold ribbons; the paper is tinted (T1). */
export function giftGeo() {
  const gb = new Geo(); gb.box([1, 1, 1], [0, 0, 0], [1, 1, 1, T1]); gb.box([0.22, 1.02, 1.02], [0, 0, 0], col(C.gold)); gb.box([1.02, 1.02, 0.22], [0, 0, 0], col(C.gold));
  return gb;
}
/** A jack-in-the-box: blue box (1 m, centred) with gold trim and a crank on the side. */
export function jackGeo() {
  const jk = new Geo();
  jk.box([1, 1, 1], [0, 0, 0], col(hex('2F6FD8'))); jk.box([1.04, 0.12, 1.04], [0, 0.46, 0], col(C.gold)); jk.box([1.04, 0.12, 1.04], [0, -0.46, 0], col(C.gold));
  jk.cyl(0.05, 0.05, 0.3, [0.62, 0.1, 0], col(C.gold), 6, [0, 0, 90]); jk.box([0.08, 0.3, 0.08], [0.78, 0.2, 0], col(C.gold));
  return jk;
}
/** The jack's clown head on its spring (pops out of the box). */
export function jackHeadGeo() {
  const jh = new Geo(); jh.sphere(0.32, [0, 0, 0], col(hex('F6D2B0')), [1, 1, 1], 8); jh.sphere(0.09, [0, 0, -0.32], col(C.red), [1, 1, 1], 5); jh.cyl(0.0, 0.26, 0.42, [0, 0.42, 0], col(C.red), 8);
  jh.cyl(0.12, 0.12, 0.6, [0, -0.5, 0], col(C.gold), 6);
  return jh;
}

// The Eggnog Slick's spill, as the TV's PopEggnog: an irregular cream puddle (same outline: lobes and splash fingers, mean radius 2.4 m, fingers
// to 2.95 m), a warmer raised meniscus at the edge, a few droplets, wet highlights, and the tipped glass bottle it poured from (mouth toward -x,
// the pour landing near the centre).
const EGG_BLOBS = [0, 0, 1.45, 1.15, 0.55, 1.05, -0.75, 1.05, 1, -1.25, -0.55, 1.1, 0.55, -1.2, 1.05, 0.35, 1.45, 0.75, 1.6, -0.45, 0.8, -1.85, 0.45, 0.62, -0.45, -1.75, 0.62, 1.25, 1.45, 0.5];
const EGG_FINGERS = [[0.42, 2.25, 0.3, 2.55, 0.2, 2.78, 0.17], [1.95, 2.15, 0.26, 2.45, 0.16, 2.68, 0.14], [3.35, 2.2, 0.28, 2.55, 0.18, 2.8, 0.16],
  [4.25, 2.2, 0.24, 2.5, 0.15, 2.7, 0.12], [5.45, 2.15, 0.3, 2.5, 0.2, 2.77, 0.15], [2.75, 2, 0.2, 2.25, 0.13], [6.05, 2.2, 0.18, 2.42, 0.12]];
function eggnogEdges(n) {
  // the shape is a smooth union of discs (lobes and finger chains, as PopEggnog.cs); the edge on each ray is the farthest point inside it
  const d = EGG_BLOBS.slice();
  for (const f of EGG_FINGERS) for (let i = 1; i + 1 < f.length; i += 2) d.push(Math.cos(f[0]) * f[i], Math.sin(f[0]) * f[i], f[i + 1]);
  const sdf = (x, z) => {
    let r = Infinity;
    for (let i = 0; i < d.length; i += 3) {
      const v = Math.hypot(x - d[i], z - d[i + 1]) - d[i + 2];
      if (r === Infinity) { r = v; continue; }
      const h = Math.max(0.3 - Math.abs(r - v), 0) / 0.3;
      r = Math.min(r, v) - h * h * 0.3 * 0.25;
    }
    return r;
  };
  const out = [];
  for (let j = 0; j < n; j++) {
    const a = (j / n) * Math.PI * 2, c = Math.cos(a), s = Math.sin(a);
    let t = 3.4;
    while (t > 0 && sdf(c * t, s * t) > 0) t -= 0.02;
    out.push(t + 0.01);
  }
  return out;
}
/** The eggnog spill and its bottle (puddle mean radius 2.4 m, lying on y = 0); `bottle` false: the puddle alone (the bottle is a body of its
 *  own on the server, JinglePop.Loose.cs, drawn with eggnogBottleGeo at its pose). */
export function eggnogGeo(bottle = true) {
  const g = new Geo(), cream = col(hex('F7E6B0')), warm = col(hex('EBC27E')), n = 96;   // the TV shader's cream and meniscus colours
  // puddle: centre, film rings, meniscus; per-vertex colours (the TV's puddle space: angle from +x toward +z)
  const rings = [[0, 0.03, cream], [0.6, 0.03, cream], [0.9, 0.035, cream], [0.96, 0.05, warm], [1, 0.012, warm]];
  const b0 = g.count, edge = eggnogEdges(n), edgeAt = (a) => edge[Math.round((((a / (Math.PI * 2)) % 1 + 1) % 1) * n) % n];
  for (const [k, h, c] of rings) for (let j = 0; j < n; j++) {
    const a = (j / n) * Math.PI * 2, r = edge[j] * k;
    g.pos.push(Math.cos(a) * r, h, Math.sin(a) * r); g.nrm.push(0, 1, 0); g.col.push(...c);
  }
  for (let ri = 0; ri < rings.length - 1; ri++) for (let j = 0; j < n; j++) {
    const a0 = b0 + ri * n + j, a1 = b0 + ri * n + ((j + 1) % n);
    g.idx.push(a0, a1, a1 + n, a0, a1 + n, a0 + n);
  }
  // droplets past the finger tips
  for (const f of EGG_FINGERS) {
    const fa = f[0], d = edgeAt(fa) + 0.18;
    g.cyl(0.08, 0.08, 0.04, [Math.cos(fa) * d, 0.03, Math.sin(fa) * d], warm, 8);
    if (f[2] > 0.25) g.cyl(0.05, 0.05, 0.04, [Math.cos(fa) * (d + 0.25), 0.03, Math.sin(fa) * (d + 0.25)], warm, 6);
  }
  // wet highlights: thin white streaks lying on the film
  for (const [x, z, sx, sz] of [[-1.0, 0.6, 0.55, 0.1], [0.7, 1.1, 0.4, 0.08], [-0.3, -1.2, 0.6, 0.09], [1.4, -0.5, 0.3, 0.07]]) g.sphere(1, [x, 0.04, z], col(hex('FFFFFF')), [sx, 0.008, sz], 8);
  if (!bottle) return g;
  // the bottle (bottle space: mouth at x -0.62, base at x 0.78, lying on its body), moved to the TV's offset
  const v0 = g.count;
  addBottle(g);
  for (let i = v0 * 3; i < g.pos.length; i += 3) { g.pos[i] = 0.8 + g.pos[i] * 1.4; g.pos[i + 1] *= 1.4; g.pos[i + 2] = -0.35 + g.pos[i + 2] * 1.4; }   // the TV's offset and 1.4x scale
  return g;
}

/** The knocked-over bottle alone at the TV's 1.4x scale, lying along x with its axis on y = 0 (it rolls about it): the server's body
 *  (JinglePop.BottleShape) is drawn with it at the view's bx, by + 0.29, bz, turned by ba and rolled by br. */
export function eggnogBottleGeo() {
  const g = new Geo();
  addBottle(g);
  for (let i = 0; i < g.pos.length; i += 3) { g.pos[i] *= 1.4; g.pos[i + 1] = (g.pos[i + 1] - 0.21) * 1.4; g.pos[i + 2] *= 1.4; }
  return g;
}

/** The bottle in bottle space (mouth at x -0.62, base at x 0.78, its axis 0.21 m up), the pour and the cap beside it. */
function addBottle(g) {
  const at = (x, y, z) => [x, y, z], cream = col(hex('F7E6B0'));
  const glass = col(hex('F3EFE6')), red = col(hex('B3162C')), gold = col(hex('E8B53A'));
  g.cyl(0.21, 0.21, 0.78, at(0.39, 0.21, 0), glass, 16, [0, 0, 90]);
  g.cyl(0.085, 0.2, 0.36, at(-0.22, 0.21, 0), glass, 16, [0, 0, 90]);
  g.cyl(0.085, 0.085, 0.24, at(-0.52, 0.21, 0), glass, 12, [0, 0, 90]);
  g.cyl(0.215, 0.215, 0.42, at(0.37, 0.21, 0), red, 16, [0, 0, 90]);
  g.cyl(0.22, 0.22, 0.02, at(0.18, 0.21, 0), gold, 16, [0, 0, 90]); g.cyl(0.22, 0.22, 0.02, at(0.56, 0.21, 0), gold, 16, [0, 0, 90]);
  g.sphere(1, at(0.37, 0.425, 0), col(hex('FFF3DA')), [0.12, 0.01, 0.1], 10);
  g.cyl(0.1, 0.1, 0.03, at(-0.48, 0.21, 0), red, 10, [0, 0, 90]);
  g.sphere(1, at(-0.7, 0.08, 0), cream, [0.1, 0.09, 0.09], 8);   // the pour curling out of the mouth onto the ground
  g.sphere(1, at(-0.85, 0.02, 0), cream, [0.25, 0.03, 0.22], 10);
  g.cyl(0.075, 0.075, 0.06, at(-0.92, 0.075, 0.5), gold, 10, [90, 0, 0]);   // the cap, rolled away
}

/** A five-pointed star (radius about 0.7, in the x/y plane, facing z), tinted (T1). */
export function starGeo() {
  const star = new Geo();
  for (let i = 0; i < 5; i++) { const a = (i * Math.PI * 2) / 5; star.cyl(0.0, 0.26, 0.62, [Math.sin(a) * 0.42, Math.cos(a) * 0.42, 0], [1, 1, 1, T1], 4, [0, 0, -a * 180 / Math.PI]); }
  star.sphere(0.3, [0, 0, 0], [1, 1, 1, T1], [1, 1, 0.55], 8);
  return star;
}
/** A mistletoe sprig: six leaves, white berries, a red ribbon and its hanging string. */
export function mistletoeGeo() {
  const mist = new Geo(), pine2 = hex('2BB36B');
  for (let i = 0; i < 6; i++) { const a = (i * Math.PI * 2) / 6; mist.sphere(0.24, [Math.sin(a) * 0.26, -0.1, Math.cos(a) * 0.26], col(pine2), [0.5, 0.18, 1.2], 6); }
  for (let i = 0; i < 4; i++) { const a = (i * Math.PI * 2) / 4 + 0.4; mist.sphere(0.08, [Math.sin(a) * 0.12, -0.02, Math.cos(a) * 0.12], col(C.white), [1, 1, 1], 5); }
  mist.box([0.5, 0.1, 0.12], [0, 0.12, 0], col(C.red)); mist.cyl(0.02, 0.02, 0.4, [0, 0.35, 0], col(C.white), 4);
  return mist;
}
