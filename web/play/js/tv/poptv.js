// Party Elephant Online, browser TV view: Jingle Pop (balloon battle) from the broadcast camera, on the phone's renderer (pop3d.js) with the
// director's pose (tv/director.js) instead of the own-kart chase. Every kart is interpolated from the spectator feed; the world state (boxes
// down, broken plates, smashed solids, shut gates) is applied as on the phones.
import { PopOthers, makePopWorld, applyWorld, parsePopView } from '../popdrive.js';
import { SantaState, parseSanta } from '../santa.js';
import { Director } from './director.js';
import { tvPixelRatio } from './gfx.js';

const DATA = (id) => new URL('../../data/pop/' + id + '.json', import.meta.url).href;
const HZ = 60;
const n = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);

/** Box up/down list (PopFrame `bx`, 1 = up) to the phone view's 30-bit words of boxes that are down. */
function bxToBd(bx) {
  if (!Array.isArray(bx)) return null;
  const words = []; let any = false;
  bx.forEach((up, i) => { if (!up) { words[(i / 30) | 0] = (words[(i / 30) | 0] || 0) | (1 << (i % 30)); any = true; } });
  for (let i = 0; i < words.length; i++) words[i] = words[i] || 0;
  return any ? words : null;
}

/**
 * One spectator frame in a common shape: the phone view for everyone ({k, near, arena, ...}) or the display's PopFrame ({t, k: [karts], ...}).
 * Returns { k, karts: [{id,x,y,z,h,sp,s,b,car,gh,iv,sh,ho,fx,pl,pa}], full?, pj, bd, br, sg, gs, zr, left, al, ev, sa, w, cel } or null.
 */
export function parsePopSpectator(d) {
  if (!d || typeof d !== 'object') return null;
  const frame = Array.isArray(d.k);
  const tick = frame ? n(d.t, -1) : n(d.k, -1);
  if (tick < 0) return null;
  const list = frame ? d.k : Array.isArray(d.near) ? d.near : [];
  // the phone parser for the item and world lists (it needs a `me`: a stand-in)
  const pv = parsePopView({ ...d, k: tick, me: { x: 0 }, near: [] });
  const karts = list.filter((o) => o && typeof o.id === 'number').map((o) => ({
    id: o.id, x: n(o.x), y: n(o.y), z: n(o.z), h: n(o.h), sp: n(o.sp), s: n(o.s), b: n(o.b, 3), car: n(o.car), gh: n(o.gh), iv: n(o.iv), sh: n(o.sh), ho: n(o.ho),
    pt: n(o.pt), rl: n(o.rl), fx: n(o.fx) | 0, pl: n(o.pl), pa: typeof o.pa === 'number' ? o.pa : null,
  }));
  const arena = d.arena != null ? String(d.arena) : null;
  return {
    k: tick, karts,
    full: arena ? { arena, tl: n(d.tl, 210), pc: Math.max(1, n(d.pc, karts.length) | 0) } : null,
    pj: pv.pj, bd: frame ? bxToBd(d.bx) : pv.bd, br: Array.isArray(d.br) ? d.br : null, sg: Array.isArray(d.sg) ? d.sg : null, gs: Array.isArray(d.gs) ? d.gs : null,
    zr: n(d.zr), zn: n(d.zn), zt: n(d.zt, -1), left: n(d.left, -1), al: n(d.al, karts.filter((k) => k.s < 5).length),
    ev: Array.isArray(d.ev) ? d.ev : [], sa: parseSanta(d.sa), w: n(d.w, -1), cel: n(d.cel, -1),
  };
}

export function createPopTv(opts) {
  const st = {
    model: null, dyn: null, modelKey: '', loading: null, renderer: null, full: null,
    others: new PopOthers(), latest: new Map(), santa: new SantaState(), seen: new Set(), seenFloor: -1, newEvents: [],
    pj: [], bd: null, zr: 0, left: -1, al: 0, lastK: -1, w: -1, cel: -1, director: null, pose: null, hint: null, destroyed: false,
  };
  let gfx = opts.gfx;
  function loadArena(full) {
    const key = String(full.arena).replace(/_/g, '-') + '|' + full.pc;
    if (key === st.modelKey || (st.loading && st.loading.key === key)) return;
    const job = { key }; st.loading = job;
    fetch(DATA(String(full.arena).replace(/_/g, '-'))).then((r) => { if (!r.ok) throw new Error('arena ' + r.status); return r.json(); }).then((json) => {
      if (st.destroyed || st.loading !== job) return;
      st.loading = null;
      dropRenderer();
      const w = makePopWorld(json, full.pc);
      st.model = w.model; st.dyn = w.dyn; st.modelKey = key; st.full = full;
      st.director = new Director({ game: 'pop', center: [0, 0, 0], arenaR: st.model.radius || 60, groundAt: (x, z, y) => st.model.groundAt(x, z, y, st.dyn) });
      makeRenderer();
    }).catch((e) => { if (st.loading === job) st.loading = null; console.warn('[tv pop] arena', e); });
  }
  function dropRenderer() { if (st.renderer) { try { st.renderer.destroy(); } catch { /* */ } st.renderer = null; } }
  async function makeRenderer() {
    const model = st.model; if (!model) return;
    const m = await import('../pop3d.js');
    if (st.destroyed || st.model !== model) return;
    const o = gfx.opts;
    let r = null;
    try {
      r = m.createPop3D({ model, dyn: st.dyn, models: o.models, decision: o.decision, detail: o.detail, dprCap: o.dprCap,
        fogFar: o.fogScale !== 1 ? Math.round([120, 150, 190][o.detail] * o.fogScale) : undefined, maxOthers: o.maxOthers, adaptive: gfx.res === 'auto',
        pixelRatio: (cap, adaptive) => tvPixelRatio(gfx.res, cap, adaptive), targetMs: 1000 / 50,
        avatarOf: (id) => opts.avatarOf(id < 0 ? st.focus : id), onLost: () => { if (st.renderer === r && opts.onLost) opts.onLost(); } });     // (destroy() loses its own context: not a loss)
    } catch (e) { console.warn('[tv pop] renderer', e); if (opts.onLost) opts.onLost(e); return; }
    st.renderer = r;
    opts.stage.replaceChildren(r.el);
  }

  function frame(p) {
    const v = parsePopSpectator(p.data);
    if (!v) return;
    const now = performance.now();
    if (v.full) loadArena(v.full);
    if (v.k < st.lastK - 30) { st.others = new PopOthers(); st.seen.clear(); st.seenFloor = -1; st.santa = new SantaState(); }
    st.lastK = v.k;
    st.others.feed({ k: v.k, near: v.karts, far: null }, now);
    st.latest = new Map(v.karts.map((k) => [k.id, k]));
    st.pj = v.pj; st.bd = v.bd; st.zr = v.zr; st.left = v.left; st.al = v.al; st.w = v.w; st.cel = v.cel;
    if (st.dyn) applyWorld(st.dyn, null, v, -1);
    st.santa.feed(v.sa, v.k);
    if (p.cam && typeof p.cam.f === 'number') st.hint = p.cam;
    for (const e of v.ev) {
      if (!e || typeof e.k !== 'string' || e.t <= st.seenFloor) continue;
      const key = e.t + ':' + e.k + ':' + e.p + ':' + (e.q ?? '');
      if (st.seen.has(key)) continue;
      st.seen.add(key); st.newEvents.push(e);
      if (opts.onEvent) opts.onEvent(e);
    }
    if (st.seen.size > 300) { st.seenFloor = v.k - 40; for (const key of st.seen) if (+key.split(':')[0] <= st.seenFloor) st.seen.delete(key); }
  }

  function render(now, dt) {
    const r = st.renderer;
    if (!r || !st.model) return false;
    const om = st.others.sample(now, 120);
    if (!om.size) return false;
    const rk = st.others.clockTick(now);
    const eclock = rk == null ? now / 1000 : Math.max(0, rk - 120 * HZ / 1000) / HZ;
    const karts = [];
    for (const [id, o] of om) { const l = st.latest.get(id) || {}; karts.push({ id, x: o.x, y: o.y, z: o.z, h: o.h, sp: o.sp, s: o.s, car: o.car || 0, b: o.b ?? 3, iv: o.iv || 0, sh: o.sh || 0, ho: o.ho || 0, gh: o.gh || 0, fx: o.fx | 0, pl: l.pl || 0, out: o.s === 5 || o.s === 6 || o.s === 8 }); }
    const hint = st.cel >= 0 && st.w >= 0 ? { f: st.w } : st.hint;
    const pose = st.director.update(now / 1000, dt, karts, st.newEvents, hint);
    st.newEvents.length = 0;
    if (!pose) return false;
    st.pose = pose; st.focus = pose.focus;
    const subj = karts.find((k) => k.id === pose.focus) || karts[0];
    const eye = pose.eye;
    const others = karts.filter((k) => k !== subj).map((k) => ({ id: k.id, x: k.x, y: k.y, z: k.z, h: k.h, s: k.s, car: k.car, slot: opts.slotOf(k.id), paint: opts.paintOf(k.id), b: k.b, iv: k.iv, sh: k.sh, ho: k.ho, gh: k.gh, fx: k.fx, d: (k.x - eye[0]) ** 2 + (k.z - eye[2]) ** 2 })).sort((a, b) => a.d - b.d);
    const me = { x: subj.x, y: subj.y, z: subj.z, psi: subj.h, pitch: 0, vx: Math.sin(subj.h) * subj.sp, vz: -Math.cos(subj.h) * subj.sp, car: subj.car, tier: 0, boost: (subj.fx & 64) ? 1 : 0, s: subj.s, surf: 0,
      b: subj.b, iv: subj.iv, gh: subj.gh, sh: subj.sh, mi: 0, ho: subj.ho, fx: subj.fx, or: 0, inf: 0, lv: 0, so: 0, id: -1 };
    const stick = eclock * HZ;
    r.render({ me, others, pj: st.pj, bd: st.bd, santa: { sleigh: st.santa.sleigh(stick), gifts: st.santa.giftsAt(stick) }, myslot: opts.slotOf(subj.id), mypaint: opts.paintOf(subj.id),
      roll: 0, horizon: false, t: now / 1000, eclock, steer: 0, zr: st.zr > 0 ? st.zr : 0, cam: pose }, dt);
    st.karts = karts;
    return true;
  }

  /** Standings: by place (the sim's), else alive first by balloons; knocked-out karts keep their place. */
  function standings() {
    const list = [...st.latest.values()];
    const out = (k) => k.s === 5 || k.s === 6 || k.s === 8;
    const sorted = list.slice().sort((a, b) => (a.pl || 99) - (b.pl || 99) || (out(a) - out(b)) || (b.b - a.b) || a.id - b.id);
    return sorted.map((k, i) => ({ id: k.id, pl: k.pl || i + 1, b: out(k) ? 0 : k.b, out: out(k), gremlin: k.s >= 7 && k.s <= 9 }));
  }

  return {
    game: 'pop',
    frame, render, standings,
    /** The service's phone views (~10/s): only the camera hint is used (the TV frame has the rest). */
    views(p) { if (typeof p.focus === 'number') st.hint = { f: p.focus }; },
    get focus() { return st.focus; },
    get pose() { return st.pose; },
    get ready() { return !!st.renderer; },
    get timeLeft() { return st.left; },
    get alive() { return st.al; },
    get winner() { return st.w; },
    tags() { return st.renderer ? st.renderer.tags.map((t) => (t.id === -1 ? { ...t, id: st.focus } : t)) : []; },
    map() { return st.model ? { radius: st.model.radius || 60, zr: st.zr, karts: st.karts || [], focus: st.focus } : null; },
    setGfx(g) { gfx = g; if (st.model) { dropRenderer(); makeRenderer(); } },
    stats() { return st.renderer ? { ...st.renderer.stats(), karts: st.latest.size, pose: st.pose && { kind: st.pose.kind, focus: st.pose.focus } } : { karts: st.latest.size, loading: !!st.loading }; },
    destroy() { st.destroyed = true; dropRenderer(); },
  };
}
