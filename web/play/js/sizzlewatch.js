// Party Elephant phone page: Sizzle Cube's split-screen watch view. Once the player's own run is over (all six faces done, or out) the
// phone stops showing its own pan and shows the stalls of the players still cooking, like the TV's wall (tv/sizzletv.js): a grid of live
// pans (sizzle3d.js, one small WebGL view each, played back from the server's 10/s samples: no prediction for other players), each with
// the cook's name, colour tag (no seat number) and six-pip progress, under a banner with the player's own result.
// The server sends the pans (`sz.w`, PROTOCOL "Phone views") only to finished phones, at most SizzleCube.WatchMax, the leaders always
// among them, the rest taking turns; this view shows as many as the orientation and the graphics level allow (portrait 2..4, landscape
// 4..6), keeps each cell with its player while that player stays in the list, and prefers the leaders when it has to choose. Silent:
// no sizzle of other players' pans on this phone.
//   const w = createSizzleWatch({ host, mine: () => ({ fp, out }), info: (id) => ({ name, avatarId, slot }), make3D: (opts) => createSizzle3D(opts) });
//   w.feed(sz); w.destroy();
import { h, t } from './base.js';
import { graphicsPref, weakDevice } from './gpucaps.js';
import { pickCells, parseWatchEntry } from './sizzlepredict.js';

/** Cells by graphics level: [portrait, landscape]. */
export const WATCH_CELLS = { light: [2, 4], low: [3, 4], standard: [4, 5], high: [4, 6] };
export function watchCells(landscape, pref = graphicsPref(), weak = weakDevice()) {
  const lv = pref === 'auto' ? (weak ? 'low' : 'high') : WATCH_CELLS[pref] ? pref : 'standard';
  return WATCH_CELLS[lv][landscape ? 1 : 0];
}

export function createSizzleWatch(opts) {
  const { host } = opts;
  const banner = h('div.szw-banner');
  const grid = h('div.szw-grid');
  const el = h('div.szw', banner, grid);
  host.append(el);
  let order = [];                       // ids in cell order (null = an empty place)
  const cells = new Map();              // id -> { el, tag, pips, view, sent, last }
  let geo = null, lastK = -1, list = [], wn = 0, destroyed = false, bannerKey = '';
  const landscape = () => (typeof innerWidth === 'number' ? innerWidth > innerHeight * 1.1 : false);
  const maxCells = () => (opts.maxCells ? opts.maxCells(landscape()) : watchCells(landscape()));

  function paintBanner() {
    const m = opts.mine ? opts.mine() : {};
    const key = [m.fp, m.out, wn, t('play.done')].join('|');
    if (key === bannerKey) return;
    bannerKey = key;
    const head = m.out ? t('play.out') : m.fp ? t('szw.finishedPlace', { n: m.fp }) : t('play.done');
    banner.replaceChildren(h('b.szw-title', head), h('span.szw-sub', wn > 0 ? t('szw.watching', { n: wn }) : t('play.watchTv')));
    banner.classList.toggle('out', !!m.out);
  }

  function makeCell(id) {
    const info = (opts.info && opts.info(id)) || {};
    const pips = h('span.szw-pips', Array.from({ length: 6 }, () => h('i')));
    const tag = h('div.szw-tag', h('i.szw-chip', { style: { background: info.color || '#888' } }), h('b.szw-name', info.name || '…'), pips);
    const c = { id, el: h('div.szw-cell', tag), tag, pips, view: null, sent: false, nd: -1, dead: false };
    if (opts.make3D) {
      opts.make3D({ avatarId: info.avatarId, slot: info.slot || 1, predict: false, fps: 20, delayMs: 260, adaptive: true, layout: 'a',
        quality: { dprCap: 1, detail: 0 }, avatar: (graphicsPref() !== 'light') })
        .then((v) => {
          if (destroyed || c.dead) { v.destroy(); return; }
          c.view = v; c.el.prepend(v.el);
          if (c.last) { if (geo) c.last.geo = geo; v.feed(c.last); c.sent = true; }
        })
        .catch((e) => { console.warn('sizzle watch cell', e); c.el.classList.add('flat'); });
    }
    return c;
  }
  function dropCell(id) { const c = cells.get(id); if (!c) return; c.dead = true; if (c.view) c.view.destroy(); c.el.remove(); cells.delete(id); }

  function layout() {
    const n = maxCells();
    order = pickCells(order, list, n);
    for (const id of [...cells.keys()]) if (!order.includes(id)) dropCell(id);
    const els = [];
    for (const id of order) {
      if (id == null) { els.push(h('div.szw-cell.empty')); continue; }
      if (!cells.has(id)) cells.set(id, makeCell(id));
      els.push(cells.get(id).el);
    }
    grid.replaceChildren(...els);
    grid.dataset.n = String(order.length);
    el.dataset.n = String(order.length);
  }

  function feed(m) {
    if (!m || typeof m.k !== 'number' || !Array.isArray(m.w)) return false;
    if (m.k <= lastK) return true;
    lastK = m.k;
    if (Array.isArray(m.geo)) geo = m.geo;
    wn = typeof m.wn === 'number' ? m.wn : m.w.length;
    const parsed = m.w.map((e) => parseWatchEntry(e, m.k)).filter(Boolean);
    list = parsed.map((e) => ({ id: e.id, leader: e.leader }));
    const before = order.join(',');
    layout();
    if (order.join(',') !== before) el.dataset.changed = String((+el.dataset.changed || 0) + 1);
    for (const e of parsed) {
      const c = cells.get(e.id);
      if (!c) continue;
      c.last = e.msg;
      if (e.msg.nd !== c.nd) { c.nd = e.msg.nd; [...c.pips.children].forEach((p, i) => p.classList.toggle('on', i < e.msg.nd)); }
      c.el.dataset.s = String(e.msg.s);
      if (c.view) { if (!c.sent && geo) { c.view.feed({ ...e.msg, geo }); c.sent = true; } else c.view.feed(e.msg); }
    }
    paintBanner();
    return true;
  }

  const onResize = () => { if (!destroyed && list.length) layout(); };
  addEventListener('resize', onResize);
  paintBanner();
  return {
    el, feed,
    get cellIds() { return order.filter((x) => x != null); },
    stats: () => ({ cells: cells.size, order: order.slice(), max: maxCells(), views: [...cells.values()].map((c) => (c.view ? c.view.stats() : null)) }),
    destroy() { destroyed = true; removeEventListener('resize', onResize); for (const id of [...cells.keys()]) dropCell(id); el.remove(); },
  };
}
