// Party Elephant Online, browser TV view: Glide, Trapdoor Twirl and Bumper Bash. Their 3D views are built by other helpers
// (`web/play/js/glide3d.js`, `trapdoor3d.js`, `bumper3d.js`, docs/ONLINE_CONTRACT.md), each with a spectator mode. When the module is there
// and exposes one, it draws the game; until then (or when it fails) the view shows the placeholder scoreboard from the same frames.
// The spectator entry looked for, in this order: createSpectator(opts) | createSpectatorView(opts) | create<Game>3D({ ...opts, spectator: true })
// with opts { spectator: true, avatarOf(id), slotOf(id), paintOf(id), nameOf(id), quality: { level, dprCap, detail, models, decision }, pixelRatio(cap) }
// and returning { el, feed(viewMessage), destroy(), stats?() } (async allowed; glide3d.js and bumper3d.js on their branches have this shape).
// It is fed a phone view from the service's `views` (the camera hint's player, else the first: { t:'view', k, ...view }), as phones get them;
// the TV frames only feed the scoreboard. Level: { level: 'light'|'low'|'standard'|'high' } (Basic = light, Ultra = high) and models.

const n = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);
export const OTHER_GAMES = ['glide', 'trapdoor', 'bumper'];
const MODULE = { glide: '../glide3d.js', trapdoor: '../trapdoor3d.js', bumper: '../bumper3d.js' };

/** The scoreboard rows from a frame: { id, alive, lives (glide 0..3), state, outAt (tick when out) }. */
export function parseOtherSpectator(game, d) {
  if (!d || typeof d !== 'object') return null;
  const list = game === 'glide' ? d.g : game === 'trapdoor' ? d.pl : game === 'bumper' ? d.b : null;
  if (!Array.isArray(list)) return null;
  const rows = list.filter((o) => o && typeof o.id === 'number').map((o) => {
    const s = n(o.s);
    const out = s === 3;
    return { id: o.id, s, out, lives: game === 'glide' ? n(o.l, out ? 0 : 3) : null, falling: game === 'glide' ? s === 2 : s === 2 };
  });
  const extra = game === 'trapdoor' ? { go: n(d.w), goes: n(d.wn, 6), phase: String(d.ph || ''), cd: n(d.cd) } : game === 'bumper' ? { r: n(d.r), tm: n(d.tm) } : { tm: n(d.tm), v: n(d.v) };
  return { k: n(d.t, -1), rows, ev: Array.isArray(d.ev) ? d.ev : [], ...extra };
}

/** Looks for the game's spectator view; resolves null when there is none (yet). */
export async function loadSpectator(game, opts, importer = (p) => import(p)) {
  const path = MODULE[game]; if (!path) return null;
  let m;
  try { m = await importer(new URL(path, import.meta.url).href); } catch { return null; }
  const cap = game.charAt(0).toUpperCase() + game.slice(1);
  const make = m.createSpectator || m.createSpectatorView || (m['create' + cap + '3D'] && ((o) => m['create' + cap + '3D']({ ...o, spectator: true })));
  if (typeof make !== 'function') return null;
  try { const v = await make({ ...opts, spectator: true }); return v && v.el && typeof v.feed === 'function' ? v : null; } catch (e) { console.warn('[tv ' + game + '] spectator view', e); return null; }
}

export function createOtherTv(opts) {
  const game = opts.game;
  const st = { rows: [], order: [], outOrder: [], extra: {}, view: null, trying: false, destroyed: false, seen: new Set(), lastK: -1 };
  let gfx = opts.gfx;
  async function tryView() {
    if (st.trying || st.view) return;
    st.trying = true;
    const lv = gfx.level === 'basic' ? 'light' : gfx.level === 'ultra' ? 'high' : gfx.level;
    const v = await loadSpectator(game, { avatarOf: opts.avatarOf, slotOf: opts.slotOf, paintOf: opts.paintOf, nameOf: opts.nameOf, level: lv, models: gfx.level === 'basic' ? 'light' : lv === 'low' ? 'low' : undefined,
      quality: { level: gfx.level, ...gfx.opts }, pixelRatio: (cap) => Math.min(globalThis.devicePixelRatio || 1, cap), onLost: () => console.warn('[tv ' + game + '] WebGL lost') });
    st.trying = false;
    if (st.destroyed) { if (v) v.destroy(); return; }
    st.view = v;
    if (v) { opts.stage.replaceChildren(v.el); if (opts.onView) opts.onView(true); }
  }
  tryView();
  return {
    game,
    frame(p) {
      const v = parseOtherSpectator(game, p.data);
      if (!v) return;
      if (v.k < st.lastK - 30) { st.outOrder = []; st.seen.clear(); }
      st.lastK = v.k;
      for (const r of v.rows) if (r.out && !st.outOrder.includes(r.id)) st.outOrder.push(r.id);
      st.rows = v.rows; st.extra = v;
      for (const e of v.ev) { const key = e.t + ':' + e.k + ':' + e.p; if (st.seen.has(key)) continue; st.seen.add(key); if (opts.onEvent) opts.onEvent(e); }
      if (st.seen.size > 400) st.seen.clear();
    },
    /** The service's phone views: one of them (the camera hint's player, else the first) drives the 3D spectator view. */
    views(p) {
      if (!st.view || !Array.isArray(p.views) || !p.views.length) return;
      const v = p.views.find((x) => x && x.id === p.focus) || p.views[0];
      try { st.view.feed({ ...v, t: 'view', k: v.k ?? p.tick }); } catch (e) { console.warn('[tv ' + game + ']', e); }
    },
    render() { return true; },
    /** Still in first (glide: by lives), then the order out, last out first. */
    standings() {
      const alive = st.rows.filter((r) => !r.out).sort((a, b) => (b.lives ?? 0) - (a.lives ?? 0) || a.id - b.id);
      const out = st.outOrder.slice().reverse().map((id) => st.rows.find((r) => r.id === id)).filter(Boolean);
      return [...alive, ...out].map((r, i) => ({ id: r.id, pl: i + 1, out: r.out, lives: r.lives, falling: r.falling }));
    },
    get extra() { return st.extra; },
    get hasView() { return !!st.view; },
    get ready() { return true; },
    tags() { return st.view && st.view.tags ? st.view.tags() : []; },
    map() { return null; },
    setGfx(g) { gfx = g; if (st.view) { st.view.destroy(); st.view = null; opts.stage.replaceChildren(); if (opts.onView) opts.onView(false); } tryView(); },
    stats() { return { view: !!st.view, rows: st.rows.length, ...(st.view && st.view.stats ? st.view.stats() : {}) }; },
    destroy() { st.destroyed = true; if (st.view) st.view.destroy(); },
  };
}
