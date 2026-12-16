// Party Elephant Online, browser TV view: Sizzle Cube for everyone. The phone's pan view (sizzle3d.js) is one stall per WebGL context, so the
// TV view shows the most interesting stalls live (up to 8 cells by graphics level: the leaders, a pan about to flip, a cube just lost) and
// everyone on a compact board (faces done, the finishing place). Cells stay with their player while they stay interesting (a cell is
// handed to someone else only after 6 s out of the top set), so the picture does not jump.
//   const v = createSizzleTv({ host, gfx, avatarOf, slotOf, makeCell(id) -> { el, update(pan) } (the stall canvas goes in as its first child), onEvent });  v.frame(p); v.render(now, dt)

const n = (v, d = 0) => (typeof v === 'number' && Number.isFinite(v) ? v : d);

/** One spectator frame: the display's SizzleFrame ({t, pn: [...], ev, geo, tm, cap}) or {k, pn} -> { k, pans: Map id -> pan, ev, geo, tm, cap }. */
export function parseSizzleSpectator(d) {
  if (!d || typeof d !== 'object' || !Array.isArray(d.pn)) return null;
  const k = n(d.t, n(d.k, -1));
  if (k < 0) return null;
  const pans = new Map();
  for (const p of d.pn) {
    if (!p || typeof p.id !== 'number') continue;
    const oi = n(p.oi);
    pans.set(p.id, { id: p.id, sl: n(p.sl), s: n(p.s), f: n(p.f, 3), q: p.q, p: p.p, pa: p.pa, c: Array.isArray(p.c) ? p.c : [0, 0, 0, 0, 0, 0], nd: n(p.nd), oi: oi <= 1 ? Math.round(oi * 100) : oi, fp: n(p.fp), ft: n(p.ft) });
  }
  return { k, pans, ev: Array.isArray(d.ev) ? d.ev : [], geo: Array.isArray(d.geo) ? d.geo : null, tm: n(d.tm), cap: n(d.cap) };
}

/** How interesting a pan is to watch now (higher first): a fresh finish, the flip cue, a cube in the air, the most faces done. */
export function interest(p, recent = 0) {
  if (!p) return -1;
  if (p.s === 5) return -1;                                   // quit
  let v = p.nd * 10;
  if (p.s === 4) v += p.fp > 0 ? 40 - Math.min(20, p.fp * 3) : 30;
  if (p.s === 1) v += 18;                                     // flip now
  if (p.s === 2) v += 12;                                     // in the air
  if (p.s === 3) v += 8;                                      // lost
  return v + recent;
}

export function createSizzleTv(opts) {
  const st = { lastK: -1, pans: new Map(), geo: null, tm: 0, cap: 0, cells: new Map(), outSince: new Map(), recent: new Map(), seen: new Set(), destroyed: false, sent: new Map() };
  let gfx = opts.gfx;
  const maxCells = () => gfx.opts.sizzleCells;

  function frame(p) {
    const v = parseSizzleSpectator(p.data);
    if (!v) return;
    if (v.k < st.lastK - 30) { for (const c of st.cells.values()) c.view && c.view.resetStream(); st.seen.clear(); }
    st.lastK = v.k; st.pans = v.pans; st.tm = v.tm; st.cap = v.cap;
    if (v.geo) st.geo = v.geo;
    const now = performance.now();
    const evBy = new Map();
    for (const e of v.ev) {
      if (!e || typeof e.p !== 'number') continue;
      if (!evBy.has(e.p)) evBy.set(e.p, []);
      evBy.get(e.p).push({ t: e.t, k: e.k, v: e.v });
      const key = e.t + ':' + e.k + ':' + e.p;
      if (!st.seen.has(key)) { st.seen.add(key); if (e.k === 'done' || e.k === 'lost' || e.k === 'cooked') st.recent.set(e.p, now); if (opts.onEvent) opts.onEvent(e); }
    }
    if (st.seen.size > 400) st.seen.clear();
    pickCells(now);
    // each live cell gets its pan as the phone's `sz` message (the first one with the geometry)
    for (const [id, c] of st.cells) {
      const pan = v.pans.get(id); if (!pan || !c.view) continue;
      const msg = { k: v.k, s: pan.s, f: pan.f, q: pan.q, p: pan.p, pa: pan.pa, c: pan.c, nd: pan.nd, oi: pan.oi, ev: evBy.get(id) || null };
      if (!st.sent.get(id) && st.geo) msg.geo = st.geo;
      st.sent.set(id, true);
      c.view.feed(msg);
    }
    for (const [id, c] of st.cells) c.update(v.pans.get(id) || null);
  }

  /** The live cells: the top pans by interest, keeping a cell's player until it was out of the top set for 6 s. */
  function pickCells(now) {
    const want = maxCells();
    const bonus = (id) => (now - (st.recent.get(id) || -1e9) < 4000 ? 15 : 0);
    const ranked = [...st.pans.values()].filter((p) => p.s !== 5).sort((a, b) => interest(b, bonus(b.id)) - interest(a, bonus(a.id)) || a.id - b.id);
    const top = new Set(ranked.slice(0, want).map((p) => p.id));
    for (const id of st.cells.keys()) {
      if (top.has(id) && st.pans.has(id)) { st.outSince.delete(id); continue; }
      if (!st.outSince.has(id)) st.outSince.set(id, now);
      if (!st.pans.has(id) || now - st.outSince.get(id) > 6000 || st.cells.size > want) dropCell(id);
    }
    for (const p of ranked) {
      if (st.cells.size >= want) break;
      if (!st.cells.has(p.id) && top.has(p.id)) addCell(p.id);
    }
  }
  function addCell(id) {
    const cell = opts.makeCell(id);
    const c = { ...cell, view: null, id };
    st.cells.set(id, c); st.sent.set(id, false);
    opts.host.append(c.el);
    import('../sizzle3d.js').then((m) => m.createSizzle3D({ avatarId: opts.avatarOf(id), slot: opts.slotOf(id), quality: gfx.opts.sizzle, adaptive: gfx.res === 'auto',
      pixelRatio: (cap) => (gfx.res === 'auto' ? Math.min(globalThis.devicePixelRatio || 1, cap) : (globalThis.devicePixelRatio || 1) * (+gfx.res / 100)), avatar: gfx.level !== 'basic', layout: 'a' }))
      .then((view) => {
        if (st.destroyed || st.cells.get(id) !== c) { view.destroy(); return; }
        c.view = view; view.setLink('relay');
        c.el.prepend(view.el);
      }).catch((e) => console.warn('[tv sizzle] cell', e));
    layout();
  }
  function dropCell(id) {
    const c = st.cells.get(id); if (!c) return;
    st.cells.delete(id); st.outSince.delete(id); st.sent.delete(id);
    if (c.view) c.view.destroy();
    c.el.remove();
    layout();
  }
  function layout() { opts.host.dataset.cells = String(st.cells.size); }

  return {
    game: 'sizzle',
    frame,
    render() { return true; },             // every cell draws on its own clock (sizzle3d.js, 30 fps)
    /** Standings: finished first by place, then by faces done; quitters last. */
    standings() {
      const list = [...st.pans.values()];
      return list.sort((a, b) => (a.s === 5) - (b.s === 5) || (a.fp > 0 ? a.fp : 99) - (b.fp > 0 ? b.fp : 99) || b.nd - a.nd || a.id - b.id)
        .map((p, i) => ({ id: p.id, pl: i + 1, nd: p.nd, fp: p.fp, s: p.s, out: p.s === 5, live: st.cells.has(p.id) }));
    },
    get timeLeft() { return st.cap > 0 ? Math.max(0, st.cap - st.tm) : -1; },
    get cellIds() { return [...st.cells.keys()]; },
    get ready() { return true; },
    tags() { return []; },
    map() { return null; },
    setGfx(g) { gfx = g; for (const id of [...st.cells.keys()]) dropCell(id); pickCells(performance.now()); },
    stats() { return { cells: st.cells.size, pans: st.pans.size, views: [...st.cells.values()].map((c) => (c.view ? c.view.stats() : null)) }; },
    destroy() { st.destroyed = true; for (const id of [...st.cells.keys()]) dropCell(id); },
  };
}
