// Party Elephant phone page: Jingle Pop view stream handling (no DOM: runs under node). The drive input (tilt, gas, brake,
// buttons) is the Rally one (rallydrive.js); this adds the Pop `view` parser, the interpolated rivals with their balloons, the radar list
// and the own-kart predictor on the Pop arena physics (popkart.js, the same Predictor class as Rally with another kart and another
// "the server owns this state" rule).
import { parseSanta } from './santa.js';
import { OthersStream, Predictor, talentDial } from './rallydrive.js';
import { PopKartSim } from './popkart.js';
import { PopModel, PopDyn } from './popmodel.js';

export const POP_STATE = { drive: 0, drift: 1, air: 2, falling: 3, carried: 4, knocked: 5, gone: 6, gremlin: 7, gremlinOut: 8, wound: 9 };
export const ITEM_IDS = ['cocoaTurbo', 'tripleCocoa', 'tripleSnowball', 'robin', 'presentBomb', 'eggnogSlick', 'fruitcake', 'baubleShield', 'mirrorStar', 'jackInBox', 'hollyWreath', 'spareBalloon', 'firecrackers', 'mistletoeMagnet', 'windUpKey', 'snowCannon', 'snowball'];
export const TALENT_IDS = ['sugarRush', 'groupHug', 'iceRink', 'towHook', 'sootCloud', 'switcheroo'];
export const TY = { snowball: 1, robin: 2, bomb: 3, slick: 4, fruitcake: 5, firecrackers: 6, cannon: 7, rink: 9, jack: 10 };

const n = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);

/** Normalises a Pop `view` message; returns null for anything that is not one. */
export function parsePopView(m) {
  if (!m || typeof m.k !== 'number' || !m.me || typeof m.me.x !== 'number') return null;
  const me = m.me, it = Array.isArray(me.it) ? me.it : [];
  return {
    k: m.k,
    me: {
      x: n(me.x), y: n(me.y), z: n(me.z), h: n(me.h), vx: n(me.vx), vy: n(me.vy), vz: n(me.vz), om: n(me.om), gr: n(me.gr), dr: n(me.dr), bo: n(me.bo), sf: n(me.sf),
      s: n(me.s), b: n(me.b, 3), iv: n(me.iv), gh: n(me.gh), it: [n(it[0], -1), n(it[1]), n(it[2]), n(it[3], -1), n(it[4]), n(it[5])],
      zr: n(me.zr), zt: n(me.zt, -1), zw: n(me.zw, -1), sk: n(me.sk), tg: n(me.tg, -1), tal: n(me.tal), tc: n(me.tc), sh: n(me.sh), mi: n(me.mi), ho: n(me.ho), lv: n(me.lv), so: n(me.so),
      wn: n(me.wn), inf: n(me.inf), pl: n(me.pl, 1), al: n(me.al, 1), left: n(me.left), or: n(me.or), st: n(me.st), gc: n(me.gc), car: n(me.car),
      pt: n(me.pt), rl: n(me.rl), pv: n(me.pv), rv: n(me.rv), yk: n(me.yk), tb: n(me.tb), fx: n(me.fx), ap: n(me.ap),       // ap: the victory cruise's autopilot drives (server-owned)
    },
    near: (Array.isArray(m.near) ? m.near : []).map((o) => ({ id: o.id, x: n(o.x), y: n(o.y), z: n(o.z), h: n(o.h), sp: n(o.sp), s: n(o.s), b: n(o.b, 3), car: n(o.car), gh: n(o.gh), iv: n(o.iv), sh: n(o.sh), ho: n(o.ho), pt: n(o.pt), rl: n(o.rl), fx: n(o.fx) })),
    far: Array.isArray(m.far) ? m.far.map((o) => ({ id: o.id, x: n(o.x), z: n(o.z), b: n(o.b, 3), s: n(o.s) })) : null,
    pj: (Array.isArray(m.pj) ? m.pj : []).map((p) => ({ ty: n(p.ty), o: n(p.o, -1), x: n(p.x), y: n(p.y), z: n(p.z), a: n(p.a), x2: n(p.x2), z2: n(p.z2),
      // its loose body (JinglePop.Loose.cs): a slick's bottle (bx, by, bz, ba yaw, br roll), an unarmed bomb's or jack's yaw (ba); null = none
      bx: typeof p.bx === 'number' ? p.bx : null, by: n(p.by), bz: n(p.bz), ba: typeof p.ba === 'number' ? p.ba : null, br: n(p.br) })),
    bd: Array.isArray(m.bd) ? m.bd : null, br: Array.isArray(m.br) ? m.br : null, sg: Array.isArray(m.sg) ? m.sg : null, gs: Array.isArray(m.gs) ? m.gs : null,
    full: m.arena != null ? { arena: String(m.arena), tl: n(m.tl, 210), sd: typeof m.sd === 'number' ? m.sd : null, pc: Math.max(1, n(m.pc, 1) | 0) } : null,
    sa: parseSanta(m.sa),          // Santa's flyover: undefined = unchanged (santa.js)
    w: typeof m.w === 'number' ? m.w : -1,                  // the winner's player id once the match is decided (-1 before)
    cel: typeof m.cel === 'number' ? m.cel : -1,            // seconds left of the victory cruise (-1 while playing): every phone follows the winner
  };
}

/** True when item box `i` (arena order for the player count) is down in the view's `bd` words. */
export const boxDown = (bd, i) => !!bd && !!(bd[(i / 30) | 0] & (1 << i % 30));

/** The Rally interpolated stream of the other karts, with the balloon counts and guards, plus every rival for the radar. */
export class PopOthers extends OthersStream {
  sample(nowMs, delayMs = 100) {
    const out = super.sample(nowMs, delayMs), last = this.buf[this.buf.length - 1];
    if (last) for (const [id, o] of out) { const l = last.near.get(id); if (l) { o.b = l.b; o.iv = l.iv; o.sh = l.sh; o.ho = l.ho; o.gh = l.gh; o.car = l.car; o.fx = l.fx; } }
    return out;
  }
  /** Every rival we know of: the 12 nearest of the newest message and the far list (older, positions only) for the rest. [{id,x,z,b,s}] */
  everyone() {
    const out = [], last = this.buf[this.buf.length - 1], seen = new Set();
    if (last) for (const [id, o] of last.near) { out.push({ id, x: o.x, z: o.z, b: o.b, s: o.s }); seen.add(id); }
    for (const [id, o] of this.far) if (!seen.has(id)) out.push({ id, x: o.x, z: o.z, b: o.b, s: o.s });
    return out;
  }
}

/** Rivals that are in the game and show on the radar: not knocked out, not gone, not wound-down gremlins. */
export const radarAlive = (s) => s < 5 || s === 7 || s === 9;

/** The own-kart predictor on the Pop arena physics. `dyn` is the shared PopDyn (broken plates, smashed solids, shut gates). */
export function makePopPredictor(model, dyn) {
  return new Predictor(model, (m, car) => new PopKartSim(m, dyn, car), (s) => s >= 3 && s !== POP_STATE.gremlin);
}

/** Applies the world state of a view to the model's dynamic state and the predictor's karts (ice rinks of others slow the grip). */
export function applyWorld(dyn, predictor, v, myId) {
  dyn.setLists(v.br, v.sg, v.gs);
  if (!predictor) return;
  const rinks = [];
  for (const p of v.pj) if (p.ty === TY.rink && p.o !== myId) rinks.push({ x: p.x, y: p.y, z: p.z, owner: p.o });
  for (const k of [predictor.kart, predictor.shadow, predictor.scratch, predictor.probe]) if (k) k.rinks = rinks;
}

/** Builds the arena model for a full view (the arena data object and the game's player count). */
export function makePopWorld(data, pc) {
  const model = new PopModel(data, pc);
  return { model, dyn: new PopDyn(model) };
}

/** Item name key for the i18n table (`pop.item.<id>`), and the talent's. */
/**
 * The item buttons of PROTOCOL `in` from the two slot taps (popscreen.js). Slot 1 sends C only while it holds a ready item (C alone
 * falls back to slot 2 on the server: kept for the bots and old phones), slot 2 sends E; a gremlin dashes with either slot (C).
 * `it` = the view's [item0, charges0, roulette0, item1, charges1, roulette1]. Returns { item (C), item2 (E) }.
 */
export function slotButtons(tap0, tap1, it, gremlin) {
  if (gremlin) return { item: !!(tap0 || tap1), item2: false };
  const ready0 = !!it && it[0] >= 0 && it[2] <= 0;
  return { item: !!tap0 && ready0, item2: !!tap1 };
}
/** Talent recharge in Jingle Pop (s; docs/POP.md "Talents"). */
export const POP_TALENT_CD = 40;
/** The talent button (rallydrive.js talentDial: null = hidden, else {id, ready, frac}); a knocked-out kart or gremlin has none. */
export const popTalent = (sm) => (sm && sm.s < 5 ? talentDial(sm, POP_TALENT_CD) : null);

export const itemKey = (id) => (id >= 0 && id < ITEM_IDS.length ? 'pop.item.' + ITEM_IDS[id] : '');
export const talentKey = (id) => (id >= 0 && id < TALENT_IDS.length ? 'pop.talent.' + TALENT_IDS[id] : '');

/** Status bits of a kart (`fx` of the view, PopNear.Fx / PopOwn.Fx): what the 3D view draws on it besides shield and holly. towed: held on a rival's Tow Hook. */
export const FX = { magnet: 1, inflate: 2, love: 4, soot: 8, tow: 16, mirror: 32, boost: 64, ram: 128, towed: 4096 };
/** Orbiting snowballs packed in the status bits. */
export const fxOrbit = (fx) => ((fx | 0) >> 8) & 3;

/** The guards and status of the own kart for the 3D view, from the server's own-kart message (shield, mirror, holly seconds, the status bits,
 * the orbit count and the inflate progress). */
export const meStatus = (sm) => (sm ? { b: sm.b, iv: sm.iv, gh: sm.gh, sh: sm.sh, mi: sm.mi, ho: sm.ho, fx: sm.fx | 0, or: sm.or | 0, inf: sm.inf, lv: sm.lv, so: sm.so } : { b: 3, iv: 0, gh: 0, sh: 0, mi: 0, ho: 0, fx: 0, or: 0, inf: 0, lv: 0, so: 0 });

/** One rival for the 3D view from an interpolated sample (PopOthers.sample). */
export const rivalState = (id, o, slot) => ({ id, x: o.x, y: o.y, z: o.z, h: o.h, s: o.s, car: o.car || 0, slot, b: o.b ?? 3, iv: o.iv || 0, sh: o.sh || 0, ho: o.ho || 0, gh: o.gh || 0, fx: o.fx || 0 });
