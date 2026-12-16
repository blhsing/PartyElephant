// Party Elephant Online, browser TV view: Jingle Rally from the broadcast camera. The phone's renderer (rally3d.js) draws the race; instead of
// the own-kart chase it gets the director's pose (tv/director.js) and the followed kart as its "me" (drawn like any other: no prediction,
// every kart interpolated from the spectator feed). The standings (place, lap, gap), the minimap and the events come from the same feed.
//   const v = createRallyTv({ stage, gfx, avatarOf, slotOf, paintOf, onEvent });  v.frame(feedFrame); v.render(now, dt); v.destroy()
import { TrackModel, mirrorTrack } from '../rallytrack.js';
import { OthersStream, parseCr, KnockStream } from '../rallydrive.js';
import { parsePj } from '../rallyitems.js';
import { parseLp } from '../rallyloose.js';
import { SantaState, parseSanta } from '../santa.js';
import { Director } from './director.js';
import { tvPixelRatio } from './gfx.js';

const DATA = (id) => new URL('../../data/rally/' + id + '.json', import.meta.url).href;
const HZ = 60;
const n = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);

/**
 * One spectator frame in a common shape: the phone view for everyone ({k, near, trk, ...}) or the display's RallyFrame ({t, k: [karts], ...}).
 * Returns { k, karts: [{id,x,y,z,h,sp,s,car,gh,pt,fx,pl,lp,ft,pa,dt,bo}], full?, dk, ev, ib, pj, cr, lp(loose), sa, w, cel, fc } or null.
 */
export function parseRallySpectator(d) {
  if (!d || typeof d !== 'object') return null;
  const frame = Array.isArray(d.k);
  const tick = frame ? n(d.t, -1) : n(d.k, -1);
  if (tick < 0) return null;
  const list = frame ? d.k : Array.isArray(d.near) ? d.near : [];
  const karts = list.filter((o) => o && typeof o.id === 'number').map((o) => ({
    id: o.id, x: n(o.x), y: n(o.y), z: n(o.z), h: n(o.h), sp: n(o.sp), s: n(o.s), car: n(o.car), gh: n(o.gh), pt: n(o.pt), rl: n(o.rl),
    fx: n(o.fx, n(o.ix)) | 0, pl: n(o.pl), lp: n(frame ? o.lp : o.lp ?? o.lap, 1), ft: n(o.ft), pa: typeof o.pa === 'number' ? o.pa : null, dt: n(o.dt), bo: n(o.bo),
  }));
  const trk = d.trk != null ? String(d.trk) : null;
  return {
    k: tick, karts,
    full: trk ? { trk, laps: n(d.laps, 3) | 0, night: !!d.night, mir: !!d.mir, sunset: typeof d.dk === 'number' } : null,
    dk: typeof d.dk === 'number' ? Math.max(0, Math.min(255, d.dk)) / 255 : null,
    ev: Array.isArray(d.ev) ? d.ev : [],
    ib: Array.isArray(d.ib) ? d.ib : null, pj: parsePj(d.pj), cr: parseCr(d.cr),
    loose: Array.isArray(d.lp) || d.lp === null ? parseLp(d.lp) : undefined, sa: parseSanta(d.sa),
    w: n(d.w, -1), cel: n(d.cel, -1), fc: n(d.fc, -1),
  };
}

export function createRallyTv(opts) {
  const st = {
    model: null, modelKey: '', loading: null, renderer: null, full: null, laps: 3, dk: null,
    others: new OthersStream(), latest: new Map(), knocks: new KnockStream(), santa: new SantaState(),
    seen: new Set(), seenFloor: -1, newEvents: [], ib: null, pj: null, lastK: -1, w: -1, cel: -1, fc: -1,
    director: null, pose: null, hint: null, destroyed: false, hints: new Map(), progress: new Map(), centre: null,
  };
  let gfx = opts.gfx;
  const trackKey = (f) => [String(f.trk).replace(/[-_]mirror$/, '').replace(/_/g, '-'), f.mir ? 1 : 0, f.night ? 1 : 0, f.sunset ? 1 : 0].join('|');

  function loadTrack(full) {
    const key = trackKey(full);
    if (key === st.modelKey || (st.loading && st.loading.key === key)) return;
    const id = String(full.trk).replace(/[-_]mirror$/, '').replace(/_/g, '-');
    const job = { key };
    st.loading = job;
    fetch(DATA(id)).then((r) => { if (!r.ok) throw new Error('track ' + r.status); return r.json(); }).then((json) => {
      if (st.destroyed || st.loading !== job) return;
      st.loading = null;
      dropRenderer();
      st.model = new TrackModel(full.mir ? mirrorTrack(json) : json);
      st.modelKey = key; st.full = full;
      st.centre = centreline(st.model);
      st.director = new Director({ game: 'rally', groundAt: (x, z, y) => (st.renderer && st.renderer.groundAt ? st.renderer.groundAt(x, z, y, st.eclock || 0) : null) });
      makeRenderer();
    }).catch((e) => { if (st.loading === job) st.loading = null; console.warn('[tv rally] track', e); });
  }
  function dropRenderer() { if (st.renderer) { try { st.renderer.destroy(); } catch { /* */ } st.renderer = null; } }
  async function makeRenderer() {
    const model = st.model; if (!model) return;
    const m = await import('../rally3d.js');
    if (st.destroyed || st.model !== model) return;
    const o = gfx.opts;
    let r = null;
    try {
      r = m.createRally3D({ model, night: st.full.night, sunset: st.full.sunset, models: o.models, decision: o.decision, detail: o.detail, dprCap: o.dprCap,
        fogFar: o.fogScale !== 1 ? Math.round([150, 190, 240][o.detail] * o.fogScale) : undefined, maxOthers: o.maxOthers, adaptive: gfx.res === 'auto',
        pixelRatio: (cap, adaptive) => tvPixelRatio(gfx.res, cap, adaptive), targetMs: 1000 / 50,
        avatarOf: (id) => opts.avatarOf(id < 0 ? st.focus : id), onLost: () => { if (st.renderer === r && opts.onLost) opts.onLost(); } });     // (destroy() loses its own context: not a loss)
    } catch (e) { console.warn('[tv rally] renderer', e); if (opts.onLost) opts.onLost(e); return; }
    st.renderer = r;
    opts.stage.replaceChildren(r.el);
  }

  function frame(p) {
    const v = parseRallySpectator(p.data);
    if (!v) return;
    const now = performance.now();
    if (v.full) loadTrack(v.full);
    if (v.full) st.laps = v.full.laps || st.laps;
    if (v.dk != null) st.dk = v.dk;
    if (v.k < st.lastK - 30) { st.others = new OthersStream(); st.seen.clear(); st.seenFloor = -1; st.knocks = new KnockStream(); st.santa = new SantaState(); }   // practice -> race
    st.lastK = v.k;
    st.others.feed({ k: v.k, near: v.karts, far: null }, now);
    for (const k of v.karts) st.latest.set(k.id, k);
    for (const id of [...st.latest.keys()]) if (!v.karts.some((k) => k.id === id)) st.latest.delete(id);
    if (v.ib) st.ib = v.ib;                           // the TV frame has no boxes and items: those come with the phone views (views())
    if (v.pj) st.pj = v.pj;
    if (v.cr) st.knocks.feed(v.cr, v.k, now);
    if (st.model && v.loose !== undefined) st.model.loose.apply(v.loose, now);
    st.santa.feed(v.sa, v.k);
    st.w = v.w; st.cel = v.cel; st.fc = v.fc;
    if (p.cam && typeof p.cam.f === 'number') st.hint = p.cam;
    // events: each once (they stay in the frames for 20 ticks)
    for (const e of v.ev) {
      if (!e || typeof e.k !== 'string' || e.t <= st.seenFloor) continue;
      const key = e.t + ':' + e.k + ':' + e.p;
      if (st.seen.has(key)) continue;
      st.seen.add(key);
      st.newEvents.push(e);
      if (opts.onEvent) opts.onEvent(e);
    }
    if (st.seen.size > 300) { st.seenFloor = v.k - 40; for (const key of st.seen) if (+key.split(':')[0] <= st.seenFloor) st.seen.delete(key); }
  }

  /** The service's phone views of every participant (~10/s): the camera hint, and what the TV frame lacks (item boxes down, the items in play
   *  near anyone, the knocked critters near the followed kart, the loose props). */
  function views(p) {
    if (typeof p.focus === 'number') st.hint = { f: p.focus };
    const list = (p.views || []).filter((x) => x && typeof x.id === 'number');
    if (!list.length) return;
    const fv = list.find((x) => x.id === st.focus) || list[0];
    if (Array.isArray(fv.ib)) st.ib = fv.ib;
    const seen = new Set(), pj = [];
    for (const x of list) for (const it of parsePj(x.pj) || []) { const key = it.ty + ':' + it.o + ':' + Math.round(it.x) + ':' + Math.round(it.z); if (!seen.has(key)) { seen.add(key); pj.push(it); } }
    st.pj = pj.length ? pj : null;
    const cr = parseCr(fv.cr); st.knocks.feed(cr, p.tick, performance.now());
    if (st.model && fv.lp !== undefined) st.model.loose.apply(parseLp(fv.lp), performance.now());
  }

  function render(now, dt) {
    const r = st.renderer;
    if (!r || !st.model) return false;
    const om = st.others.sample(now, 120);
    if (!om.size) return false;
    const rk = st.others.clockTick(now);
    st.eclock = rk == null ? now / 1000 : Math.max(0, rk - 120 * HZ / 1000) / HZ;
    const karts = [];
    for (const [id, o] of om) { const l = st.latest.get(id) || {}; karts.push({ id, x: o.x, y: o.y, z: o.z, h: o.h, sp: o.sp, s: o.s, car: o.car || l.car || 0, fx: o.fx | 0, pl: l.pl || 0, lp: l.lp || 1, ft: l.ft || 0, out: o.s === 6, dt: l.dt || 0, bo: l.bo || 0 }); }
    // the victory lap: the camera rides with the winner, as on the phones
    const hint = st.cel >= 0 && st.w >= 0 ? { f: st.w } : st.hint;
    const pose = st.director.update(now / 1000, dt, karts, st.newEvents, hint);
    st.newEvents.length = 0;
    if (!pose) return false;
    st.pose = pose; st.focus = pose.focus;
    const subj = karts.find((k) => k.id === pose.focus) || karts[0];
    const eye = pose.eye;
    const others = karts.filter((k) => k !== subj).map((k) => ({ ...k, slot: opts.slotOf(k.id), paint: opts.paintOf(k.id), d: (k.x - eye[0]) ** 2 + (k.z - eye[2]) ** 2 })).sort((a, b) => a.d - b.d);
    const me = { x: subj.x, y: subj.y, z: subj.z, psi: subj.h, pitch: 0, vx: Math.sin(subj.h) * subj.sp, vz: -Math.cos(subj.h) * subj.sp, car: subj.car, tier: Math.abs(subj.dt) | 0, boost: subj.bo ? 1 : 0, s: subj.s, surf: 0, ce: 0, fx: subj.fx | 0, tg: null, bsrc: 0, bfire: null };
    const stick = st.eclock * HZ;
    r.render({ me, others, myslot: opts.slotOf(subj.id), mypaint: opts.paintOf(subj.id), roll: 0, horizon: false, t: now / 1000, eclock: st.eclock, steer: 0, dusk: st.dk, ib: st.ib, pj: st.pj, cr: st.knocks.at(now),
      santa: { sleigh: st.santa.sleigh(stick), gifts: st.santa.giftsAt(stick) }, cam: pose }, dt);
    st.karts = karts;
    return true;
  }

  /** Standings rows: place, lap, finish time and the gap to the leader (seconds, from the progress along the road and the leader's speed). */
  function standings() {
    const list = [...st.latest.values()];
    if (!list.length) return [];
    const L = st.model ? st.model.length : 0;
    for (const k of list) {
      if (!st.model) break;
      const hint = st.hints.get(k.id) ?? -1;
      try { const p = st.model.project(k.x, k.z, hint, k.y); st.hints.set(k.id, p.seg ?? -1); st.progress.set(k.id, (Math.max(1, k.lp) - 1) * L + st.model.relToStart(p.s)); } catch { /* off the road */ }
    }
    const sorted = list.slice().sort((a, b) => (a.pl || 99) - (b.pl || 99) || a.id - b.id);
    const lead = sorted[0], lp = st.progress.get(lead.id) ?? 0, lsp = Math.max(12, lead.sp || 0);
    return sorted.map((k, i) => ({ id: k.id, pl: k.pl || i + 1, lp: Math.min(k.lp, st.laps), ft: k.ft, out: k.s === 6, fin: k.s === 5 || k.ft > 0,
      gap: i === 0 || !st.model ? 0 : Math.max(0, (lp - (st.progress.get(k.id) ?? lp)) / lsp) }));
  }

  return {
    game: 'rally',
    frame, views, render, standings,
    get laps() { return st.laps; },
    get focus() { return st.focus; },
    get pose() { return st.pose; },
    get ready() { return !!st.renderer; },
    get finishCountdown() { return st.fc; },
    get winner() { return st.w; },
    /** Name tags: the renderer's projected tags with the followed kart's id (rally3d tags it -1). */
    tags() { return st.renderer ? st.renderer.tags.map((t) => (t.id === -1 ? { ...t, id: st.focus } : t)) : []; },
    /** The minimap: the road's centreline (x, z) and every kart. */
    map() { return st.centre ? { line: st.centre, karts: st.karts || [], focus: st.focus } : null; },
    setGfx(g) { gfx = g; if (st.model) { dropRenderer(); makeRenderer(); } },
    stats() { return st.renderer ? { ...st.renderer.stats(), karts: st.latest.size, pose: st.pose && { kind: st.pose.kind, focus: st.pose.focus } } : { karts: st.latest.size, loading: !!st.loading }; },
    destroy() { st.destroyed = true; dropRenderer(); },
  };
}

/** The road's centreline for the minimap: about 400 points round the main loop. */
function centreline(model) {
  const L = model.length, N = 400, pts = [];
  for (let i = 0; i <= N; i++) { try { const p = model.positionAt(model.startS + (L * i) / N, 0); pts.push(p.x, p.z); } catch { /* */ } }
  return pts;
}
