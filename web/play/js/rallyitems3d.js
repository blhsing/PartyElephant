// Party Elephant phone page: Jingle Rally items in the phone's 3D view (rally3d.js calls this; the wire and the rules are rallyitems.js).
//   - items in play (`pj`): snowball, curling stone, homing robin, Snow Owl, candy cane boomerang, eggnog slick (its 2.3 m spin area shown),
//     prank present (a fake item box with a warning light), jack-in-the-box; each in its own colours with a strong shape, the thrown ones with
//     a fading trail. Positions are played back about as late as the rivals (OthersStream plays them 100 ms behind) from the velocity measured
//     between two views, so the 20-30 views a second move smoothly.
//   - kart effects from the `fx` bits (own kart and the rivals near): Bauble Shield bubble, Golden Bell glow and bell, Shooting Star aura,
//     star and sparkle trail, Blizzard ice shell, pudding on a rival's windscreen, Mistletoe sprig and tow line to the kart ahead, the hit blink
//     (rally3d skips the kart on alternate frames: hidden()), dizzy stars, orbiting snowballs (a rival's item boost plume: boostfx.js)
//   - the TV's textured models move as on the TV (RallyItemsLayer / RallyKartFx): the robin's and the Snow Owl's wings beat (the owl's sweep
//     back in its dive), the jack-in-the-box pops up, opens its lid, turns its crank and bobs its jester on the spring, the Golden Bell swings
//     with its clapper, the prank present hops and wiggles, the candy cane spins tilted; their parts are the glb nodes (models3d ITEM_PARTS)
//   - one-shot bursts: snow puffs where a snowball or stone breaks, feathers, the jack's and the prank's pop, candy shards, a shield shattering,
//     stars when a kart is spun out; a small camera shake when my kart is hit or launched (shake()).
// Budget: at most 24 items and 16 bursts drawn, trails only on the 10 nearest; everything is unit meshes built once.
//
//   const items = createRallyItems3D(gl, { drawAt, geoMesh, fit });   // fit(key, t, yaw, pitch, scale): the TV's model (models3d.js), false while it loads   // drawAt(mesh, t, yaw, pitch, scale, tint, emit, alpha, roll) of rally3d.js
//   items.shake(state, dt) -> [dx, dy, dz]; items.hidden(kart, t); items.draw(state, { vis, dt })
import { hex, Geo, qMul } from './gl3d.js';
import { partMatrix, qX, qY, qZ } from './models3d.js';
import { FX, PJ, fxOrbit, towTarget } from './rallyitems.js';
import { T1, robinGeo, robinWingGeo, jackGeo, jackHeadGeo, eggnogGeo, starGeo, mistletoeGeo, bowGeo } from './itemgeo.js';

const col = (c, a = 1) => [c[0], c[1], c[2], a];
const tc = (c) => ({ a: c, b: c });
const C = {
  white: hex('F4F9FF'), snow: hex('FFFFFF'), ice: hex('BFE9FF'), blue: hex('8FD8FF'), gold: hex('FFC93C'), red: hex('F2364B'), pink: hex('FF6FA3'),
  green: hex('27B36A'), lime: hex('9BD53A'), purple: hex('8A5CF6'), brown: hex('6A3A22'), cream: hex('F7E6B0'), dark: hex('2A2433'), granite: hex('8E8AA3'),
  orange: hex('FF8A1F'), magenta: hex('E24BD6'), feather: hex('6B4A3A'), owl: hex('ECEFF6'), shadow: [0.02, 0.02, 0.06],
};
const STAR_CYCLE = [C.gold, C.pink, C.blue, C.lime];
/** The jack's spring: its head's rest height above the spring's base (it_jack_box.glb Head 1.91 - Spring 0.10 m). */
const JACK_LEN = 1.81;
const easeOutBack = (x) => { const c1 = 1.70158, c3 = c1 + 1; return 1 + c3 * Math.pow(x - 1, 3) + c1 * Math.pow(x - 1, 2); };

// ---------------------------------------------------------------- the item meshes not shared with Jingle Pop (itemgeo.js has the rest)
/** A curling stone: grey granite with a dark striking band, a red top and a gold handle (bottom at y 0). */
function curlingGeo() {
  const g = new Geo();
  g.cyl(0.5, 0.56, 0.3, [0, 0.15, 0], col(C.granite), 18);
  g.cyl(0.565, 0.565, 0.07, [0, 0.12, 0], col(hex('5B5470')), 18);
  g.cyl(0.44, 0.44, 0.05, [0, 0.31, 0], col(C.red), 18);
  g.box([0.12, 0.16, 0.12], [0, 0.4, 0.12], col(C.gold));
  g.box([0.13, 0.1, 0.62], [0, 0.5, -0.1], col(C.gold));
  return g;
}
/** The Snow Owl's body (facing -z): white, grey speckles, big yellow eyes, an orange beak, ear tufts; the wings are apart (owlWingGeo). */
function owlGeo() {
  const g = new Geo(), w = col(C.owl), sp = col(hex('7C7890'));
  g.sphere(0.55, [0, 0, 0.1], w, [0.95, 0.85, 1.35], 10);
  g.sphere(0.42, [0, 0.38, -0.5], w, [1, 0.95, 0.95], 10);
  for (const s of [-1, 1]) {
    g.cyl(0.15, 0.15, 0.06, [s * 0.17, 0.44, -0.86], col(hex('FFC93C')), 10, [90, 0, 0]);
    g.cyl(0.07, 0.07, 0.04, [s * 0.17, 0.44, -0.9], col(C.dark), 8, [90, 0, 0]);
    g.cyl(0.0, 0.09, 0.22, [s * 0.26, 0.78, -0.48], w, 5, [0, 0, s * -20]);
  }
  g.cyl(0.0, 0.07, 0.2, [0, 0.3, -0.92], col(C.orange), 6, [-90, 0, 0]);
  for (let i = 0; i < 9; i++) { const a = i * 2.39; g.sphere(0.05, [Math.sin(a) * 0.32, 0.25 + (i % 3) * 0.08, 0.1 + Math.cos(a) * 0.45], sp, [1, 0.4, 1], 4); }
  g.box([0.5, 0.06, 0.5], [0, 0.05, 0.85], w, [-10, 0, 0]);
  for (const s of [-1, 1]) g.cyl(0.0, 0.05, 0.22, [s * 0.15, -0.5, -0.1], col(C.dark), 4, [180, 0, 0]);   // talons out for the dive
  return g;
}
/** One owl wing, hinged at x = 0, with grey tips. */
function owlWingGeo() {
  const g = new Geo();
  g.box([1.25, 0.07, 0.62], [0.62, 0, 0], col(C.owl));
  for (let i = 0; i < 4; i++) g.box([0.16, 0.08, 0.5], [0.85 + i * 0.12, 0, 0.12], col(hex('7C7890')));
  return g;
}
/** A candy cane (striped red and white): the shaft along y, the hook over the top toward +x. */
function caneGeo() {
  const g = new Geo(), r = 0.1;
  for (let i = 0; i < 7; i++) g.cyl(r, r, 0.17, [0, -0.65 + i * 0.17 + 0.085, 0], col(i % 2 ? C.white : C.red), 10);
  const cx = 0.26, cy = 0.54, R = 0.26, n = 8;
  for (let i = 0; i < n; i++) {
    const th = Math.PI - (i + 0.5) * Math.PI / n;      // from the shaft's top (left) over the arc to the right
    g.cyl(r, r, Math.PI * R / n + 0.02, [cx + Math.cos(th) * R, cy + Math.sin(th) * R, 0], col(i % 2 ? C.red : C.white), 10, [0, 0, th * 180 / Math.PI]);
  }
  return g;
}
/** The prank present: an item box's shape and ribbons in the wrong colours (purple paper, lime ribbons), with a bow. Centred, 1.1 m. */
function prankGeo() {
  const g = new Geo();
  g.box([1.1, 1.1, 1.1], [0, 0, 0], col(C.purple));
  g.box([0.26, 1.13, 1.13], [0, 0, 0], col(C.lime)); g.box([1.13, 1.13, 0.26], [0, 0, 0], col(C.lime));
  // a sly grin on two faces
  for (const s of [-1, 1]) { g.box([0.5, 0.08, 0.02], [0, -0.22, s * 0.565], col(C.dark)); g.box([0.08, 0.14, 0.02], [-0.22, -0.16, s * 0.565], col(C.dark)); g.box([0.08, 0.14, 0.02], [0.22, -0.16, s * 0.565], col(C.dark)); }
  return g;
}
/** The Golden Bell (hanging point at y 0): a flared gold bell, its lip, the clapper and a red bow. */
function bellGeo() {
  const g = new Geo(), gold = col(C.gold), deep = col(hex('E08A1E'));
  g.sphere(0.24, [0, -0.2, 0], gold, [1, 1, 1], 10);
  g.cyl(0.24, 0.5, 0.55, [0, -0.48, 0], gold, 14);
  g.cyl(0.55, 0.55, 0.08, [0, -0.78, 0], deep, 14);
  g.sphere(0.12, [0, -0.86, 0], deep, [1, 1, 1], 6);
  g.box([0.5, 0.12, 0.12], [0, -0.02, 0], col(C.red));
  return g;
}
/** A bauble ornament (unit radius about 0.3): a tinted ball with a gold cap. */
function baubleGeo() {
  const g = new Geo();
  g.sphere(0.3, [0, 0, 0], [1, 1, 1, T1], [1, 1, 1], 8);
  g.cyl(0.08, 0.08, 0.1, [0, 0.32, 0], col(C.gold), 6);
  return g;
}

// ---------------------------------------------------------------- the effects module
const BURST_LIFE = { puff: 0.5, feather: 0.75, boing: 0.55, candy: 0.5, shatter: 0.6, stars: 0.6, owl: 0.8 };
const MAX_PJ = 24, MAX_TRAILS = 10, MAX_BURSTS = 16;
/** How far (m) a flying item may move between two views and still be the same one. */
const MATCH = { [PJ.snowball]: 6, [PJ.curling]: 5, [PJ.robin]: 6, [PJ.owl]: 9, [PJ.cane]: 6, [PJ.slick]: 0.5, [PJ.prank]: 0.5, [PJ.jack]: 0.5 };
const FLYING = (ty) => ty === PJ.snowball || ty === PJ.curling || ty === PJ.robin || ty === PJ.owl || ty === PJ.cane;

export function createRallyItems3D(gl, { drawAt, geoMesh, fit = null }) {
  const F = (key, t, yaw, pitch, s = 1, o) => !!fit && fit(key, t, yaw, pitch, s, o);       // the textured model when this phone draws full models (o: roll, pose, hide)
  const mk = (g) => geoMesh(gl, g);
  const m = {
    sphere: mk(new Geo().sphere(1, [0, 0, 0], [1, 1, 1, T1], [1, 1, 1], 10)),
    cyl: mk(new Geo().cyl(1, 1, 1, [0, 0, 0], [1, 1, 1, T1], 20)),
    spark: mk(new Geo().box([0.14, 0.14, 0.14], [0, 0, 0], [1, 1, 1, T1])),
    line: mk(new Geo().box([1, 1, 1], [0, 0, -0.5], [1, 1, 1, T1])),        // a unit bar from the origin toward -z (stretched by its scale)
    curling: mk(curlingGeo()), owl: mk(owlGeo()), owlWing: mk(owlWingGeo()), cane: mk(caneGeo()), prank: mk(prankGeo()), bell: mk(bellGeo()), bauble: mk(baubleGeo()),
    robin: mk(robinGeo()), wing: mk(robinWingGeo()), jack: mk(jackGeo()), jackHead: mk(jackHeadGeo()), eggnog: mk(eggnogGeo()), star: mk(starGeo()), mistletoe: mk(mistletoeGeo()), bow: mk(bowGeo()),
  };
  const NEUTRAL = tc([1, 1, 1]);
  const blendOn = () => { gl.enable(gl.BLEND); gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.depthMask(false); };
  const blendOff = () => { gl.depthMask(true); gl.disable(gl.BLEND); };

  // ---- per item: a steady animation phase (from its owner, as the TV's random phase per slot) and, for the traps that sit still, when it first
  // showed up (the pop as it lands, the jack's lid flying open)
  const phaseOf = (p) => ((((p.o | 0) * 2.399) % 6.283) + 6.283) % 6.283;
  const born = new Map();
  let bornSweep = 0;
  function bornOf(p, t) {
    const key = p.ty + ':' + p.o + ':' + Math.round(p.x * 2) + ':' + Math.round(p.z * 2);
    let b = born.get(key);
    if (!b) { b = { t: p.a > 0.05 ? t - 1 : t, seen: t }; born.set(key, b); }      // one already lying there when it came into view: no pop
    b.seen = t;
    if (t - bornSweep > 5) { bornSweep = t; for (const [k, v] of born) if (t - v.seen > 3) born.delete(k); }
    return b.t;
  }

  // ---- the stream of items in play: velocity from the last view, bursts where one vanished
  let lastPj = null, lastAt = 0;
  const bursts = [];
  const addBurst = (k, x, y, z, c, t) => { if (bursts.length < MAX_BURSTS) bursts.push({ k, x, y, z, c, t0: t }); };
  function feedPj(pj, t, me) {
    if (pj === lastPj) return;
    const prev = lastPj, dtv = t - lastAt;
    for (const p of pj || []) {
      p.vx = p.vy = p.vz = 0;
      if (!prev || !FLYING(p.ty) || !(dtv > 0.005)) continue;
      let best = null, bd = MATCH[p.ty] || 4;
      for (const q of prev) { if (q.ty !== p.ty || q.o !== p.o) continue; const d = Math.hypot(q.x - p.x, q.z - p.z); if (d < bd) { bd = d; best = q; } }
      if (best) { const k = 1 / Math.max(dtv, 0.016); p.vx = (p.x - best.x) * k; p.vy = (p.y - best.y) * k; p.vz = (p.z - best.z) * k; const sp = Math.hypot(p.vx, p.vz); if (sp > 95) { p.vx *= 95 / sp; p.vz *= 95 / sp; } }
    }
    if (prev && pj !== null) {
      for (const p of prev) {
        if (Math.hypot(p.x - me.x, p.z - me.z) > 60) continue;
        const r = MATCH[p.ty] || 4;
        if ((pj || []).some((q) => q.ty === p.ty && q.o === p.o && Math.hypot(q.x - p.x, q.z - p.z) < r)) continue;
        const x = p.x + (p.vx || 0) * 0.05, z = p.z + (p.vz || 0) * 0.05;
        switch (p.ty) {
          case PJ.snowball: addBurst('puff', x, p.y, z, C.snow, t); break;
          case PJ.curling: addBurst('puff', x, p.y + 0.2, z, C.ice, t); break;
          case PJ.robin: addBurst('feather', x, p.y, z, C.feather, t); break;
          case PJ.owl: addBurst('owl', x, p.y, z, C.owl, t); break;
          case PJ.cane: addBurst('candy', x, p.y, z, C.red, t); break;
          case PJ.prank: if (p.a < 0.98) addBurst('boing', x, p.y + 0.6, z, C.purple, t); break;
          case PJ.jack: if (p.a < 0.98) addBurst('boing', x, p.y + 1, z, C.gold, t); break;
          default: break;
        }
      }
    } else if (prev && pj === null) {
      for (const p of prev) if (FLYING(p.ty) && Math.hypot(p.x - me.x, p.z - me.z) < 60) addBurst(p.ty === PJ.robin ? 'feather' : 'puff', p.x, p.y, p.z, p.ty === PJ.robin ? C.feather : C.snow, t);
    }
    lastPj = pj; lastAt = t;
  }

  // ---- karts: what changed (stars when spun out, a shattering shield), my camera shake
  const lastFx = new Map();
  const shakeSt = { amp: 0, t: 0 };
  function feedKart(id, fx, x, y, z, t, own) {
    const was = lastFx.get(id);
    lastFx.set(id, fx);
    if (was == null) return;
    const up = (b) => (fx & b) !== 0 && (was & b) === 0;
    if (up(FX.dizzy)) addBurst('stars', x, y + 1.6, z, C.gold, t);
    if ((was & FX.shield) && !(fx & FX.shield)) addBurst('shatter', x, y + 1, z, C.blue, t);
    if (up(FX.frost)) addBurst('puff', x, y + 0.8, z, C.ice, t);
    if (own) {
      if (up(FX.dizzy)) shakeSt.amp = Math.max(shakeSt.amp, 0.32);
      if (up(FX.launched)) shakeSt.amp = Math.max(shakeSt.amp, 0.45);
      if (up(FX.splat) || up(FX.frost)) shakeSt.amp = Math.max(shakeSt.amp, 0.14);
    }
  }

  /** The camera offset (m) of my kart's hit shake this frame (decays in about half a second). */
  function shake(state, dt) {
    const me = state.me;
    feedKart(-1, me.fx | 0, me.x, me.y, me.z, state.t, true);
    shakeSt.amp *= Math.exp(-dt * 7);
    if (shakeSt.amp < 0.004) { shakeSt.amp = 0; return null; }
    shakeSt.t += dt;
    const a = shakeSt.amp, q = shakeSt.t * 47;
    return [a * Math.sin(q), a * 0.6 * Math.sin(q * 1.37 + 1), a * Math.sin(q * 0.83 + 2)];
  }
  /** The blink after an item hit: the kart is not drawn on alternate frames (14 a second). */
  const hidden = (kt, t) => ((kt.fx | 0) & FX.invuln) !== 0 && ((t * 14) | 0) % 2 === 0;

  // ---- drawing
  function drawItem(p, t, since, trail) {
    // play the item back as late as the rivals: newest position + velocity x (time since the view - 0.08 s)
    const lag = Math.max(-0.12, Math.min(0.15, since - 0.08));
    const x = p.x + p.vx * lag, y = p.y + p.vy * lag, z = p.z + p.vz * lag;
    const fx = Math.sin(p.h), fz = -Math.cos(p.h);
    switch (p.ty) {
      case PJ.snowball: {
        if (!F('itSnowball', [x, y - 0.3, z], t * 6, 0)) drawAt(m.sphere, [x, y, z], 0, 0, [0.6, 0.6, 0.6], tc(C.white), 0.25);
        if (trail) { blendOn(); for (let i = 1; i <= 4; i++) { const s = 0.5 - i * 0.09; drawAt(m.sphere, [x - fx * i * 0.9, y + 0.04 * i, z - fz * i * 0.75], 0, 0, [s, s, s], tc(C.snow), 0.6, 0.5 - i * 0.1); } blendOff(); }
        break;
      }
      case PJ.curling: {
        if (!F('itCurling', [x, y - 0.3, z], p.h + t * 3, 0)) drawAt(m.curling, [x, y - 0.3, z], p.h + t * 3, 0, [1.6, 1.6, 1.6], NEUTRAL);
        if (trail) { blendOn(); drawAt(m.line, [x - fx * 0.6, y - 0.28, z - fz * 0.6], p.h + Math.PI, 0, [1.2, 0.02, 3.6], tc(C.ice), 0.6, 0.4); blendOff(); }
        break;
      }
      case PJ.robin: {
        // the TV's flight (RallyItemsLayer.Animate): quick wing beats about the shoulders, a little bob
        const ph = phaseOf(p), flap = Math.sin(t * 26 + ph) * 0.95, fl = Math.sin(t * 28) * 0.7, s = [2.1, 2.1, 2.1];
        const bob = Math.sin(t * 13 + ph) * 0.08;
        if (!F('itRobin', [x, y - 0.2 + bob, z], p.h, 0, 1, { pose: (nm) => partMatrix(qZ(nm === 'WingL' ? flap : -flap)) })) {
          drawAt(m.robin, [x, y, z], p.h, 0, s, NEUTRAL, 0.1);
          drawAt(m.wing, [x, y + 0.14, z], p.h, 0, s, NEUTRAL, 0, 1, fl);
          drawAt(m.wing, [x, y + 0.14, z], p.h + Math.PI, 0, s, NEUTRAL, 0, 1, -fl);
        }
        if (trail) for (let i = 1; i <= 3; i++) drawAt(m.spark, [x - fx * i * 0.6, y + 0.1 * Math.sin(t * 20 + i), z - fz * i * 0.6], t * 6 + i, 0, [1.3 - i * 0.25, 1.3 - i * 0.25, 1.3 - i * 0.25], tc(C.orange), 1);
        break;
      }
      case PJ.owl: {
        const sp = Math.hypot(p.vx, p.vz), pitch = Math.max(-0.6, Math.min(0.3, Math.atan2(p.vy, Math.max(sp, 1)))), fl = Math.sin(t * 9) * 0.55, s = [2.4, 2.4, 2.4];
        // slow deep beats while it glides; in the dive the wings sweep back and fold (RallyItemsLayer.Animate)
        const ph = phaseOf(p), diving = pitch < -0.25, beat = diving ? -0.7 : Math.sin(t * 6.5 + ph) * 0.55 + 0.1;
        const bob = diving ? 0 : Math.sin(t * 6.5 + ph - 1) * 0.12;
        const owlPose = (nm) => partMatrix(nm === 'WingL' ? qMul(qY(diving ? -0.5 : 0), qZ(beat)) : qMul(qY(diving ? 0.5 : 0), qZ(-beat)));
        if (!F('itOwl', [x, y - 0.3 + bob, z], p.h, pitch, 1, { roll: Math.sin(t * 1.3) * 0.12, pose: owlPose })) {
          drawAt(m.owl, [x, y, z], p.h, pitch, s, NEUTRAL, 0.15);
          drawAt(m.owlWing, [x, y + 0.2, z], p.h, pitch, s, NEUTRAL, 0.15, 1, fl);
          drawAt(m.owlWing, [x, y + 0.2, z], p.h + Math.PI, -pitch, s, NEUTRAL, 0.15, 1, -fl);
        }
        if (trail) { blendOn(); for (let i = 1; i <= 4; i++) drawAt(m.sphere, [x - fx * i * 1.1, y + 0.2, z - fz * i * 1.1], 0, 0, [0.7 - i * 0.12, 0.25, 0.7 - i * 0.12], tc(C.snow), 0.7, 0.45 - i * 0.09); blendOff(); }
        break;
      }
      case PJ.cane: {
        if (!F('itCane', [x, y - 0.1, z], t * 15 - phaseOf(p), 0.18)) drawAt(m.cane, [x, y, z], t * 14, Math.PI / 2, [2, 2, 2], NEUTRAL, 0.15);
        if (trail) for (let i = 1; i <= 4; i++) { const a = t * 14 + i * 1.3; drawAt(m.spark, [x - fx * i * 0.55 + Math.cos(a) * 0.4, y, z - fz * i * 0.55 + Math.sin(a) * 0.4], a, 0, [1.2 - i * 0.2, 1.2 - i * 0.2, 1.2 - i * 0.2], tc(i % 2 ? C.white : C.red), 0.8); }
        break;
      }
      case PJ.slick: {
        const grow = Math.min(1, 0.3 + p.a * 60);                   // 45 s of life: it spreads in its first half second
        const yaw = ((p.o * 2.4) + p.x * 0.7) % 6.283;
        drawAt(m.eggnog, [x, y + 0.02, z], yaw, 0, [grow, 1, grow], NEUTRAL, 0.3);
        blendOn(); drawAt(m.cyl, [x, y + 0.035, z], 0, 0, [2.35 * grow, 0.02, 2.35 * grow], tc(C.cream), 0.5, 0.22 + 0.06 * Math.sin(t * 4)); blendOff();
        break;
      }
      case PJ.prank: {
        // the TV's fake box (RallyItemsLayer): a real item box's wrapping with a sly face, turning slowly, it hops and wiggles now and then
        {
          const ph = phaseOf(p), cyc = (((t + ph) % 1.7) + 1.7) % 1.7, hop = cyc < 0.35 ? Math.sin((cyc / 0.35) * Math.PI) * 0.35 : 0;
          const wig = cyc < 0.5 ? Math.sin(cyc * 40) * 0.12 * (1 - cyc / 0.5) : 0, fade = Math.max(0, Math.min(1, (1 - p.a) / 0.12));
          const sc = easeOutBack(Math.min(1, (t - bornOf(p, t)) * 4)) * (0.4 + 0.6 * fade), yaw = -(t * 0.5 + ph), style = Math.abs(p.o) % 7;
          if (F('rallyBox' + style, [x, y + hop, z], yaw, 0, sc, { roll: wig })) { F('itPrankFace', [x, y + hop, z], yaw, 0, sc, { roll: wig }); break; }
        }
        const bob = 0.07 * Math.sin(t * 2.4 + p.x), yaw = t * 1.1 + p.z;
        drawAt(m.prank, [x, y + 0.72 + bob, z], yaw, 0.05, [1, 1, 1], NEUTRAL);
        drawAt(m.bow, [x, y + 1.33 + bob, z], yaw, 0, [1.6, 1.6, 1.6], NEUTRAL);
        const blink = ((t * 3) | 0) % 2 === 0;
        drawAt(m.sphere, [x, y + 1.52 + bob, z], 0, 0, [0.14, 0.14, 0.14], tc(blink ? C.red : C.dark), blink ? 1 : 0);
        break;
      }
      case PJ.jack: {
        const pop = p.a > 0.97 ? 1 : 0;
        {
          // the TV's jack (RallyItemsLayer.Animate): it pops up as it lands, the lid flies open, the jester rides the spring up and down
          // nodding, the crank keeps turning
          const ph = phaseOf(p), age = t - bornOf(p, t), fade = Math.max(0, Math.min(1, (1 - p.a) / 0.12));
          const sc = easeOutBack(Math.min(1, age * 4)) * (0.4 + 0.6 * fade), bob = 0.5 + 0.5 * Math.sin(t * 4 + ph), k = 0.3 + bob * 0.7, open = Math.min(1, age * 5);
          const jackPose = (nm) => nm === 'Lid' ? partMatrix(qX(-1.9 * open)) : nm === 'Crank' ? partMatrix(qX(t * 7)) : nm === 'Spring' ? partMatrix(undefined, undefined, [1, k, 1])
            : nm === 'Head' ? partMatrix(qMul(qY(Math.sin(t * 3) * 0.4), qZ(Math.sin(t * 5) * 0.12)), [0, JACK_LEN * (k - 1), 0]) : null;
          if (F('itJack', [x, y, z], p.h + ph, 0, sc, { pose: jackPose })) break;
        }
        drawAt(m.jack, [x, y + 0.6, z], p.h + t * 0.5, 0, [1.2, 1.2, 1.2], NEUTRAL);
        drawAt(m.jackHead, [x, y + 1.32 + pop * 1.1 + 0.05 * Math.sin(t * 5), z], p.h + t * 0.5, 0, [1.2, 1.2, 1.2], NEUTRAL);
        break;
      }
      default: break;
    }
  }

  /** Effects on one kart (fx bits); `own` is my kart. `others` for the tow line. */
  function drawKartFx(kt, own, t, others, me) {
    const fx = kt.fx | 0;
    if (!fx) return;
    const x = kt.x, y = kt.y, z = kt.z, h = kt.h;
    const fwd = [Math.sin(h), -Math.cos(h)];
    // orbiting snowballs (Snowball Trio held)
    const orb = fxOrbit(fx);
    for (let i = 0; i < orb; i++) {
      const a = t * 2.6 + (i * Math.PI * 2) / orb, ox = x + Math.sin(a) * 1.75, oy = y + 0.9 + 0.1 * Math.sin(a * 2), oz = z + Math.cos(a) * 1.75;
      if (!F('itSnowball', [ox, oy - 0.2, oz], a, 0, 0.62)) drawAt(m.sphere, [ox, oy, oz], 0, 0, [0.3, 0.3, 0.3], tc(C.white), 0.2);
    }
    if (fx & FX.dizzy) for (let i = 0; i < 3; i++) { const a = t * 5 + (i * Math.PI * 2) / 3; if (F('itStar', [x + Math.sin(a) * 0.75, y + 2.1 + 0.1 * Math.sin(t * 9 + i), z + Math.cos(a) * 0.75], a, 0, 0.36)) continue; drawAt(m.star, [x + Math.sin(a) * 0.75, y + 2.25 + 0.1 * Math.sin(t * 9 + i), z + Math.cos(a) * 0.75], a, 0, [0.32, 0.32, 0.32], tc(C.gold), 0.8); }
    if (fx & FX.splat && !own) { drawAt(m.sphere, [x + fwd[0] * 0.5, y + 1.15, z + fwd[1] * 0.5], h, 0, [0.55, 0.3, 0.2], tc(C.brown), 0.1); drawAt(m.sphere, [x + fwd[0] * 0.62, y + 1.3, z + fwd[1] * 0.62], h, 0, [0.3, 0.1, 0.12], tc(hex('FFF1C9')), 0.2); }
    if (fx & FX.bell) {
      const sw = Math.sin(t * 9) * 0.45;
      // the TV's bell (RallyKartFx): it hangs from a point over the kart, turning slowly and swinging, its clapper swinging a beat behind
      const bellPose = (nm) => (nm === 'Clapper' ? partMatrix(qZ(-0.7 * Math.sin(t * 7.5 - 0.6))) : null);
      if (!F('itBell', [x, y + 3.3, z], h - t * 1.2, 0.15 * Math.sin(t * 5.3), 1, { roll: 0.55 * Math.sin(t * 7.5), pose: bellPose })) drawAt(m.bell, [x, y + 3.1, z], h, 0, [1.2, 1.2, 1.2], NEUTRAL, 0.35, 1, sw);
    }
    if (fx & FX.star) {
      if (!F('itStar', [x, y + 2.3 + 0.1 * Math.sin(t * 6), z], t * 4, 0)) drawAt(m.star, [x, y + 2.7 + 0.1 * Math.sin(t * 6), z], t * 4, 0, [0.85, 0.85, 0.85], tc(STAR_CYCLE[((t * 8) | 0) % 4]), 1);
      for (let i = 0; i < 6; i++) { const ph = (t * 3 + i / 6) % 1, sd = i % 2 ? 1 : -1; drawAt(m.spark, [x - fwd[0] * (1.4 + ph * 3) + fwd[1] * sd * 0.6 * -1, y + 0.4 + ph * 1.2, z - fwd[1] * (1.4 + ph * 3) + fwd[0] * sd * 0.6], t * 9 + i, 0, [2 - ph * 1.6, 2 - ph * 1.6, 2 - ph * 1.6], tc(STAR_CYCLE[i % 4]), 1); }
    }
    if (fx & FX.tow) {
      if (!F('itMistletoe', [x, y + 2.0 + 0.08 * Math.sin(t * 4), z], t * 1.5, 0)) drawAt(m.mistletoe, [x, y + 2.5 + 0.08 * Math.sin(t * 4), z], t * 1.5, 0, [1.3, 1.3, 1.3], NEUTRAL, 0.25);
      const tid = typeof kt.tg === 'number' ? kt.tg : towTarget(kt, h, own ? others : [me, ...others]);     // the view names the target (tg); the guess is for older servers
      const tg = tid == null ? null : tid === -1 ? me : others.find((o) => o.id === tid) || (me && me.id === tid ? me : null);
      if (tg) {
        const ax = x, ay = y + 1.2, az = z, dx = tg.x - ax, dy = tg.y + 1.2 - ay, dz = tg.z - az, L = Math.hypot(dx, dy, dz);
        if (L > 1) {
          const yaw = Math.atan2(dx, -dz), pitch = Math.atan2(dy, Math.hypot(dx, dz)), wob = 0.06 * Math.sin(t * 20);
          blendOn(); drawAt(m.line, [ax, ay, az], yaw, pitch, [0.22 + wob, 0.22 + wob, L], tc(C.lime), 1, 0.85); blendOff();
          for (let i = 0; i < 4; i++) { const f = ((t * 1.6 + i / 4) % 1); drawAt(m.spark, [ax + dx * f, ay + dy * f, az + dz * f], t * 5, 0, [1.4, 1.4, 1.4], tc(i % 2 ? C.red : C.white), 1); }
        }
      }
    }
    // (a rival's item boost: its cocoa plume is drawn by rally3d.js with the boost effects, boostfx.js)
    // the see-through ones last (no depth writes)
    if (fx & (FX.shield | FX.bell | FX.star | FX.frost)) {
      blendOn();
      if (fx & FX.frost) drawAt(m.sphere, [x, y + 0.75, z], h, 0, [1.35, 0.95, 2.0], tc(C.ice), 0.55, 0.5);
      if (fx & FX.shield) {
        drawAt(m.sphere, [x, y + 0.95, z], 0, 0, [1.9, 1.55, 2.3], tc(C.blue), 0.65, 0.28 + 0.06 * Math.sin(t * 5));
      }
      if (fx & FX.bell) { const pu = 1 + 0.08 * Math.sin(t * 10); drawAt(m.sphere, [x, y + 0.9, z], 0, 0, [2.2 * pu, 1.7 * pu, 2.6 * pu], tc(C.gold), 1, 0.3); }
      if (fx & FX.star) { const pu = 1 + 0.12 * Math.sin(t * 16); drawAt(m.sphere, [x, y + 0.9, z], 0, 0, [2.2 * pu, 1.7 * pu, 2.7 * pu], tc(STAR_CYCLE[((t * 8) | 0) % 4]), 1, 0.33); }
      blendOff();
      if (fx & FX.shield) for (let i = 0; i < 3; i++) { const a = -t * 1.8 + (i * Math.PI * 2) / 3; drawAt(m.bauble, [x + Math.sin(a) * 1.5, y + 1.5 + 0.15 * Math.sin(t * 3 + i), z + Math.cos(a) * 1.5], 0, 0, [0.9, 0.9, 0.9], tc([C.red, C.gold, C.green][i]), 0.35); }
    }
  }

  function drawBursts(t, vis) {
    for (let i = bursts.length - 1; i >= 0; i--) {
      const b = bursts[i], f = (t - b.t0) / BURST_LIFE[b.k];
      if (f >= 1 || f < 0) { bursts.splice(i, 1); continue; }
      if (!vis(b.x, b.y, b.z, 5)) continue;
      const fade = 1 - f;
      switch (b.k) {
        case 'puff': case 'owl': {
          const big = b.k === 'owl' ? 2 : 1;
          blendOn(); const r = (0.7 + 1.8 * f) * big; drawAt(m.sphere, [b.x, b.y + 0.3 + f * 0.8, b.z], 0, 0, [r, r * 0.8, r], tc(b.c), 0.5, 0.55 * fade); blendOff();
          for (let j = 0; j < 7; j++) { const a = (j / 7) * Math.PI * 2 + b.t0, rr = (0.3 + 1.8 * f) * big; drawAt(m.spark, [b.x + Math.sin(a) * rr, b.y + 0.9 * f - 1.6 * f * f + (j % 2) * 0.3, b.z + Math.cos(a) * rr], a + t * 5, 0, [1.6 * fade + 0.4, 1.6 * fade + 0.4, 1.6 * fade + 0.4], tc(b.k === 'owl' && j % 2 ? hex('7C7890') : C.snow), 0.5); }
          break;
        }
        case 'feather': for (let j = 0; j < 7; j++) { const a = (j / 7) * Math.PI * 2; drawAt(m.spark, [b.x + Math.sin(a) * f * 1.5, b.y + 0.3 - f * 1.6 + 0.2 * Math.sin(t * 9 + j), b.z + Math.cos(a) * f * 1.5], a + t * 4, 0.4 * Math.sin(t * 6 + j), [0.9, 0.25, 2.4], tc(j % 3 ? b.c : C.orange), 0.1); } break;
        case 'boing': case 'candy': case 'stars': case 'shatter': {
          const n = b.k === 'shatter' ? 12 : 9, r = 0.3 + f * (b.k === 'shatter' ? 2.4 : 1.8);
          for (let j = 0; j < n; j++) {
            const a = (j / n) * Math.PI * 2 + b.t0, s = 1.8 * fade + 0.5;
            const c = b.k === 'candy' ? (j % 2 ? C.white : C.red) : b.k === 'stars' ? (j % 3 ? C.gold : C.white) : b.k === 'shatter' ? (j % 2 ? C.blue : C.white) : (j % 3 === 0 ? C.white : b.c);
            drawAt(b.k === 'stars' && j % 3 === 0 ? m.star : m.spark, [b.x + Math.sin(a) * r, b.y + Math.cos(a * 3) * r * 0.4 - f * f * 1.2, b.z + Math.cos(a) * r], a * 3 + t * 9, 0, b.k === 'stars' && j % 3 === 0 ? [0.3, 0.3, 0.3] : [s, s, s], tc(c), 0.8);
          }
          if (b.k === 'shatter' && f < 0.3) { blendOn(); drawAt(m.sphere, [b.x, b.y, b.z], 0, 0, [2 + f * 2, 1.6 + f * 2, 2.3 + f * 2], tc(C.blue), 1, 0.4 * (1 - f / 0.3)); blendOff(); }
          break;
        }
        default: break;
      }
    }
  }

  /**
   * Draws everything for this frame. state: the rally3d render state (me with fx, others with fx, pj, t); env.vis(x, y, z, r): inside the view
   * and the fog. Call with the renderer's program bound and depth on.
   */
  function draw(state, env) {
    const t = state.t, me = state.me, vis = env.vis;
    const pj = state.pj || null;
    feedPj(pj, t, me);
    const since = t - lastAt;
    if (pj && pj.length) {
      const list = pj.length > MAX_PJ || pj.length > MAX_TRAILS ? pj.map((p) => ({ p, d: (p.x - me.x) ** 2 + (p.z - me.z) ** 2 })).sort((a, b) => a.d - b.d) : pj.map((p) => ({ p }));
      for (let i = 0; i < list.length && i < MAX_PJ; i++) {
        const p = list[i].p;
        if (!vis(p.x, p.y, p.z, p.ty === PJ.slick ? 3 : 2)) continue;
        drawItem(p, t, since, i < MAX_TRAILS);
      }
    }
    const ownK = { x: me.x, y: me.y, z: me.z, h: me.psi, fx: me.fx | 0, tg: me.tg, id: -1 };
    for (const o of state.others) {
      feedKart(o.id, o.fx | 0, o.x, o.y, o.z, t, false);
      if (o.fx && vis(o.x, o.y + 1, o.z, 4)) drawKartFx(o, false, t, state.others, ownK);
    }
    drawKartFx(ownK, true, t, state.others, ownK);
    drawBursts(t, vis);
    gl.uniform1f(env.U.uEmit, 0); gl.uniform1f(env.U.uAlpha, 1);
  }

  return { draw, shake, hidden, stats: () => ({ pj: lastPj ? lastPj.length : 0, bursts: bursts.length }) };
}
