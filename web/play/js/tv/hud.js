// Party Elephant Online, browser TV view: the in-game broadcast HUD (astra's markup spec, css/tv.css).
//   kartHud(C, game, view)    Rally / Pop over the 3D picture: game card, lap / time metric, practice panel, countdown, standings tower (top 10
//                             plus the followed kart), minimap, camera chip, event bug, ticker, final-lap / finish calls
//   sizzleWall(C, view)       Sizzle: the live stall cells (the view's makeCell) and the field board
//   scoreStage(C, game, view) Glide / Trapdoor / Bumper: the live scoreboard (until their 3D views land, then a slim HUD over them)
// Each returns { el, update() (4 Hz and on every session), frame(now) (every animation frame), onEvent(e), destroy() }.
import { h, t } from '../base.js';
import { icon, slotMarker } from '../widgets.js';
import { colors, setColors, badge, botMark, readyMark, nameEl, emblem, title, setTitle, tab, chip, ordinal, mmss, fitAll, fitText, reorder, pulse, leave, img } from './ui.js';

const setVars = (el, o) => { for (const [k, v] of Object.entries(o)) el.style.setProperty(k, String(v)); };

// ------------------------------------------------------------------ shared pieces
function gameCard(C, game) {
  const tb = tab('', 'violet');
  const name = h('strong.tv-fit');
  const el = h('div.tv-game-card', emblem(game), h('div.tv-game-copy', name, tb));
  return {
    el, update() {
      const s = C.s, last = (s.round || 1) >= (s.rounds || 1) && (s.rounds || 1) > 1;
      name.textContent = C.gameName(game);
      if (last) { tb.removeAttribute('data-tone'); tb.textContent = t('tv.finalRound'); } else { tb.dataset.tone = 'violet'; tb.textContent = t('tv.round', { round: s.round || 1, total: s.rounds || 1 }); }
    },
  };
}
const OBJECTIVE = (g) => t('tv.objective.' + g);
function practicePanel(C, game) {
  const count = h('strong'), gridEl = h('div.tv-ready-grid');
  const el = h('section.tv-practice.tv-plate', h('div.tv-practice-title', tab(t('tv.ready'), 'green'), count), h('p.tv-practice-rule', OBJECTIVE(game)), gridEl);
  let sig = '';
  return {
    el, update() {
      const list = C.participants();
      count.textContent = list.filter((p) => p.ready).length + ' / ' + list.length;
      const key = list.map((p) => p.id + ':' + (p.ready ? 1 : 0) + ':' + C.tag(p.id)).join(',');
      if (key === sig) return; sig = key;
      gridEl.replaceChildren(...list.map((p) => h('div.tv-ready-seat', { 'data-ready': p.ready ? '1' : '0', 'data-player': p.id, style: colors(C.slot(p.id)), title: p.name, 'aria-label': p.name + ', ' + t(p.ready ? 'tv.ready' : 'tv.notReady') },
        badge(C.slot(p.id), C.tag(p.id)), botMark(p), readyMark(!!p.ready))));
    },
  };
}
/** 3, 2, 1 from the session's whole seconds, GO when the phase turns to playing. */
function countdown(C, host) {
  let shown = null, goAt = 0;
  return {
    update() {
      const ph = C.s.phase;
      let beat = null;
      if (ph === 'countdown') { const n = C.phaseLeft(); beat = n == null ? '3' : String(Math.max(1, Math.min(3, Math.ceil(n)))); }
      else if (ph === 'playing' && shown && shown !== 'go' && shown !== 'done') { beat = 'go'; goAt = performance.now(); }
      else if (shown === 'go' && performance.now() - goAt < 1100) beat = 'go';
      if (beat === shown) return;
      shown = beat || (shown === 'go' ? 'done' : null);
      let box = host.querySelector('.tv-count');
      if (!beat) { if (box) box.remove(); return; }
      if (!box) { box = h('div.tv-count', { 'aria-live': 'off' }); host.append(box); }
      box.replaceChildren(h('div.tv-digit', { 'data-beat': beat }, beat === 'go' ? t('tv.go') : beat));
    },
  };
}

// event -> [bug key, icon, tone] / ticker text and colour
function rallyEvent(C, e, laps) {
  const name = C.nameOf(e.p);
  switch (e.k) {
    case 'overtake': return e.v === 1 ? { bug: ['tv.event.leadChange', 'leadChange', 'gold'], feed: [t('tv.feed.lead', { name }), 'leadChange', 'var(--gold)'], lead: true } : null;
    case 'lastLap': return { feed: [t('tv.feed.lastLap', { name }), 'lastLap', 'var(--gold)'] };
    case 'finish': return { bug: e.v === 1 ? ['tv.event.finish', 'finish', 'gold'] : null, feed: [t('tv.feed.finish', { name, place: ordinal(e.v), rank: e.v }), 'finish', 'var(--gold)'], finish: e.v === 1 };
    case 'crash': return { bug: ['tv.event.bigHit', 'crash', 'red'] };
    case 'jump': return e.v >= 1.3 ? { feed: [t('tv.feed.jump', { name }), 'jump', 'var(--ice)'] } : null;
    case 'respawn': return { feed: [t('tv.feed.respawn', { name }), 'respawn', 'var(--ice)'] };
    case 'fell': return { feed: [t('tv.feed.fall', { name }), 'fall', 'var(--red)'] };
    case 'santaGift': return { feed: [t('tv.feed.boost', { name }), 'santa', 'var(--grape)'] };
    default: return null;
  }
}
function popEvent(C, e, view) {
  const name = C.nameOf(e.p), target = e.q >= 0 ? C.nameOf(e.q) : '';
  switch (e.k) {
    case 'pop': {
      const k = view.standings().find((r) => r.id === e.p), last = k && k.b === 1;
      return { bug: last ? ['tv.event.lastBalloon', 'pop', 'gold'] : ['tv.event.pop', 'pop', 'red'], feed: [e.q >= 0 && target ? t('tv.feed.hit', { name: target, target: name }) : last ? t('tv.feed.lastBalloon', { name }) : t('tv.feed.pop', { name }), 'pop', 'var(--red)'] };
    }
    case 'elim': return { feed: [t('tv.feed.out', { name }), 'crash', 'var(--red)'] };
    case 'steal': return { bug: ['tv.event.steal', 'steal', 'red'], feed: [t('tv.feed.steal', { name, target }), 'steal', 'var(--grape)'] };
    case 'fall': return { feed: [t('tv.feed.fall', { name }), 'fall', 'var(--red)'] };
    case 'zoneWarn': return { bug: ['tv.event.zoneWarn', 'zoneWarn', 'red'], feed: [t('tv.feed.zone'), 'zoneWarn', 'var(--red)'] };
    case 'respawn': return { feed: [t('tv.feed.respawn', { name }), 'respawn', 'var(--ice)'] };
    case 'win': return { bug: ['tv.event.lastKart', 'finish', 'gold'], finish: true };
    default: return null;
  }
}

// ------------------------------------------------------------------ Rally / Pop over the picture
export function kartHud(C, game, view) {
  const card = gameCard(C, game);
  const metric = h('div.tv-metric', { 'data-final': '0', 'data-urgent': '0' });
  const tower = h('ol.tv-tower.tv-plate', { 'aria-label': t('tv.standings') });
  const canvas = h('canvas', { 'aria-label': t(game === 'pop' ? 'tv.arenaMap' : 'tv.minimap') });
  const camera = h('div.tv-camera', { 'aria-label': t('tv.camera', { name: '' }) });
  const bugs = h('div.tv-bugs');
  const scope = h('div.tv-scope', h('div.tv-map.tv-plate', canvas), camera, bugs);
  const feed = h('ol.tv-feed');
  const practice = practicePanel(C, game);
  const el = h('div.tv-hudset', card.el, metric, practice.el, tower, scope, feed);
  el.style.display = 'contents';
  const count = countdown(C, el);
  const rows = new Map();
  let leaderId = null, finalLap = false, callEl = null, lastReorder = 0, camKey = '';

  function row(id) {
    let r = rows.get(id);
    const p = C.byId(id) || { name: '?', isBot: false };
    const k = p.name + '|' + C.slot(id) + '|' + C.tag(id) + '|' + !!p.isBot;
    if (!r || r.dataset.k !== k) {
      const nr = h('li.tv-standing', { 'data-player': id, style: colors(C.slot(id)) }, h('span.tv-place'), badge(C.slot(id), C.tag(id)), nameEl(p.name), botMark(p), h('span.tv-right'));
      nr.dataset.k = k;
      if (r) r.replaceWith(nr);
      r = nr; rows.set(id, r);
      requestAnimationFrame(() => fitText(r.querySelector('.tv-name'), 0.72));
    }
    return r;
  }
  function setRight(r, html, cls) {
    let x = r.querySelector('.tv-right, .tv-gap, .tv-balloons, .tv-out-label, .tv-finish-flag');
    const want = cls + '|' + html;
    if (x && x.dataset.w === want) return;
    let n;
    if (cls === 'gap') n = h('span.tv-gap', html);
    else if (cls === 'flag') n = h('span.tv-finish-flag', { title: html }, html);
    else if (cls === 'out') n = h('span.tv-out-label', t('tv.out'));
    else { const b = +html; n = h('span.tv-balloons', { 'aria-label': t(b === 1 ? 'tv.balloonCountOne' : 'tv.balloonCount', { count: b }) }, ...[0, 1, 2].map((i) => h('i', i >= b ? { 'data-empty': '1' } : null))); }
    n.dataset.w = want;
    if (x) x.replaceWith(n); else r.append(n);
  }
  function updateTower(now) {
    const st = view.standings();
    if (!st.length) return;
    const focus = view.focus;
    const compact = C.root.dataset.compact === '1';
    const top = st.slice(0, compact ? 8 : 10);
    const fRow = focus != null && !top.some((r) => r.id === focus) ? st.find((r) => r.id === focus) : null;
    const shown = fRow ? [...top, fRow] : top;
    setVars(tower, { '--lines': shown.length });
    const nodes = shown.map((s, i) => {
      const r = row(s.id);
      r.dataset.rank = String(s.pl); r.dataset.follow = s.id === focus ? '1' : '0'; r.dataset.out = s.out ? '1' : '0'; r.dataset.separated = s === fRow ? '1' : '0';
      r.querySelector('.tv-place').textContent = String(s.pl);
      if (game === 'rally') {
        if (s.fin) setRight(r, ordinal(s.pl, true), 'flag');
        else setRight(r, i === 0 && !fRow || s.pl === 1 ? '' : s.gap > 0 ? '+' + s.gap.toFixed(1) : '—', 'gap');
      } else if (s.out) setRight(r, '', 'out');
      else setRight(r, String(s.b), 'balloons');
      return r;
    });
    if (now - lastReorder > 240 || nodes.length !== tower.children.length) { lastReorder = now; reorder(tower, nodes, 280); }
    const lead = st[0] && st[0].id;
    if (leaderId != null && lead !== leaderId && rows.get(lead) && C.s.phase === 'playing') pulse(rows.get(lead), 'is-leader-change', 850);
    leaderId = lead;
  }
  function updateMetric() {
    const ph = C.s.phase;
    if (ph === 'practice') {
      const left = C.phaseLeft();
      metric.replaceChildren(h('small', t('tv.practice')), h('span.tv-divider'), h('strong', left != null ? mmss(left) : '–'));
      return;
    }
    if (game === 'rally') {
      const st = view.standings(), laps = view.laps || 3, lap = st[0] ? Math.min(laps, st[0].lp || 1) : 1;
      metric.dataset.final = lap >= laps && laps > 1 ? '1' : '0';
      metric.replaceChildren(h('strong', t('tv.lap', { lap, total: laps })));
    } else {
      const left = view.timeLeft, alive = view.alive;
      metric.dataset.urgent = left >= 0 && left <= 10 ? '1' : '0';
      metric.replaceChildren(h('strong', left >= 0 ? mmss(left) : '–'), h('span.tv-divider'), h('small', t('tv.alive', { count: alive || 0 })));
    }
  }
  function updateCamera() {
    const f = view.focus, p = f != null ? C.byId(f) : null, kind = view.pose && view.pose.kind;
    const key = p && kind !== 'heli' && kind !== 'overview' ? f + '|' + p.name + '|' + C.tag(f) : '';
    if (key === camKey) return; camKey = key;
    camera.hidden = !key;
    if (!key) return;
    setColors(camera, C.slot(f));
    camera.setAttribute('aria-label', t('tv.camera', { name: p.name }));
    camera.replaceChildren(...[icon('camera'), badge(C.slot(f), C.tag(f)), nameEl(p.name), botMark(p)].filter(Boolean));
    requestAnimationFrame(() => fitText(camera.querySelector('.tv-name')));
  }
  function bug(key, ic, tone) {
    const b = h('div.tv-event', { 'data-tone': tone }, img('icons3d/event/' + ic + '.webp'), h('strong.tv-fit', t(key)));
    for (const old of [...bugs.children]) leave(old, 200);
    bugs.append(b);
    setTimeout(() => leave(b, 260), 1800);
  }
  function ticker(text, ic, color) {
    const it = h('li.tv-feed-item', { style: { '--event-color': color } }, img('icons3d/event/' + ic + '.webp'), h('span.tv-fit', text));
    feed.append(it);
    const max = C.root.dataset.compact === '1' ? 2 : 3;
    const live = [...feed.children].filter((x) => !x.dataset.leaving);
    while (live.length > max) leave(live.shift(), 240);
    setTimeout(() => leave(it, 240), 4500);
    requestAnimationFrame(() => fitText(it.querySelector('.tv-fit'), 0.68));
  }
  function call(kind, text, ic, ms) {
    if (callEl) leave(callEl, 240);
    callEl = h('div.tv-call', { 'data-kind': kind }, img('icons3d/event/' + ic + '.webp'), h('strong.tv-fit', text));
    el.append(callEl);
    const me = callEl; setTimeout(() => { leave(me, 260); if (callEl === me) callEl = null; }, ms);
  }
  // the minimap: the road (Rally) or the arena with its closing ring (Pop), every kart's badge, a halo round the followed one
  const markers = new Map();
  function marker(id) {
    const slot = C.slot(id), tag = C.tag(id), key = slot + '|' + tag;
    let m = markers.get(id);
    if (m && m.key === key) return m.img;
    const svg = slotMarker(slot, 64, tag).querySelector('svg');
    svg.setAttribute('xmlns', 'http://www.w3.org/2000/svg'); svg.setAttribute('width', '64'); svg.setAttribute('height', '64');
    const im = new Image(); im.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg.outerHTML.replace(/font-family="Fredoka,sans-serif"/g, 'font-family="Fredoka,sans-serif"'));
    markers.set(id, { key, img: im });
    return im;
  }
  let mapBounds = null, mapLine = null;
  function drawMap() {
    const m = view.map(); if (!m) return;
    const r = { width: canvas.clientWidth, height: canvas.clientHeight }; if (!r.width) return;     // its own axes (the view may be turned, tv.js)
    const dpr = Math.min(2, globalThis.devicePixelRatio || 1), W = Math.round(r.width * dpr), H = Math.round(r.height * dpr);
    if (canvas.width !== W || canvas.height !== H) { canvas.width = W; canvas.height = H; }
    const c = canvas.getContext('2d'); c.setTransform(1, 0, 0, 1, 0, 0); c.clearRect(0, 0, W, H);
    const pad = 14 * dpr * (W / 360);
    let toX, toY, sc;
    if (game === 'rally') {
      if (m.line !== mapLine) { mapLine = m.line; let a = 1e9, b = 1e9, cc = -1e9, d = -1e9; for (let i = 0; i < m.line.length; i += 2) { a = Math.min(a, m.line[i]); cc = Math.max(cc, m.line[i]); b = Math.min(b, m.line[i + 1]); d = Math.max(d, m.line[i + 1]); } mapBounds = [a, b, cc, d]; }
      const [x0, z0, x1, z1] = mapBounds; sc = Math.min((W - 2 * pad) / Math.max(1, x1 - x0), (H - 2 * pad) / Math.max(1, z1 - z0));
      const ox = (W - (x1 - x0) * sc) / 2, oz = (H - (z1 - z0) * sc) / 2;
      toX = (x) => ox + (x - x0) * sc; toY = (z) => oz + (z - z0) * sc;
      c.lineJoin = 'round'; c.lineCap = 'round';
      const path = () => { c.beginPath(); for (let i = 0; i < m.line.length; i += 2) { const X = toX(m.line[i]), Y = toY(m.line[i + 1]); if (i) c.lineTo(X, Y); else c.moveTo(X, Y); } };
      path(); c.strokeStyle = 'rgba(30,18,52,.9)'; c.lineWidth = 11 * dpr; c.stroke();
      path(); c.strokeStyle = '#D9CFF5'; c.lineWidth = 6 * dpr; c.stroke();
      // the finish line
      if (m.line.length > 4) { const X = toX(m.line[0]), Y = toY(m.line[1]); c.fillStyle = '#fff'; c.strokeStyle = '#3A2348'; c.lineWidth = 2 * dpr; c.beginPath(); c.arc(X, Y, 5 * dpr, 0, Math.PI * 2); c.fill(); c.stroke(); }
    } else {
      const R = m.radius || 60; sc = (Math.min(W, H) - 2 * pad) / (2 * R);
      toX = (x) => W / 2 + x * sc; toY = (z) => H / 2 + z * sc;
      c.fillStyle = 'rgba(255,246,229,.10)'; c.beginPath(); c.arc(W / 2, H / 2, R * sc, 0, Math.PI * 2); c.fill();
      c.strokeStyle = '#FFC93C'; c.lineWidth = 4 * dpr; c.stroke();
      if (m.zr > 0 && m.zr < R) {
        c.fillStyle = 'rgba(242,54,75,.22)'; c.beginPath(); c.arc(W / 2, H / 2, R * sc, 0, Math.PI * 2); c.arc(W / 2, H / 2, m.zr * sc, 0, Math.PI * 2, true); c.fill();
        c.setLineDash([7 * dpr, 6 * dpr]); c.strokeStyle = '#fff'; c.lineWidth = 2.5 * dpr; c.beginPath(); c.arc(W / 2, H / 2, m.zr * sc, 0, Math.PI * 2); c.stroke(); c.setLineDash([]);
      }
    }
    const size = 26 * dpr * Math.max(0.8, W / (360 * dpr));
    const karts = m.karts.filter((k) => !k.out).sort((a, b) => (a.id === m.focus) - (b.id === m.focus) || (b.pl || 0) - (a.pl || 0));
    for (const k of karts) {
      const X = toX(k.x), Y = toY(k.z);
      if (k.id === m.focus) { c.fillStyle = 'rgba(255,201,60,.55)'; c.beginPath(); c.arc(X, Y, size * 0.78, 0, Math.PI * 2); c.fill(); c.strokeStyle = '#fff'; c.lineWidth = 2 * dpr; c.stroke(); }
      const im = marker(k.id);
      if (im.complete && im.naturalWidth) c.drawImage(im, X - size / 2, Y - size / 2, size, size);
    }
  }
  function onEvent(e) {
    if (C.s.phase !== 'playing') return;
    const x = game === 'rally' ? rallyEvent(C, e) : popEvent(C, e, view);
    if (!x) return;
    if (x.bug) bug(...x.bug);
    if (x.feed) ticker(...x.feed);
    if (game === 'rally' && e.k === 'lastLap' && !finalLap) {
      const st = view.standings();
      if (st[0] && st[0].id === e.p) { finalLap = true; call('lastLap', t('tv.lastLap'), 'lastLap', 2200); }
    }
    if (x.finish) call('finish', t('tv.wins', { name: C.nameOf(e.p) }), 'finish', 2800);
  }
  let lastTower = 0;
  return {
    el,
    update() {
      const ph = C.s.phase;
      card.update(); updateMetric(); count.update();
      practice.el.hidden = ph !== 'practice';
      tower.hidden = ph === 'practice';               // the practice panel takes the tower's place
      if (ph === 'practice') practice.update();
      updateCamera();
    },
    frame(now) {
      if (now - lastTower > 120) { lastTower = now; updateTower(now); updateCamera(); }
      drawMap();
      count.update();
    },
    onEvent,
    destroy() {},
  };
}

// ------------------------------------------------------------------ Sizzle: the stall wall and the field board
export function sizzleWall(C) {
  const metric = h('div.tv-metric');
  const stalls = h('div.tv-stalls'), list = h('ol.tv-mini-list'), board = h('aside.tv-mini-board.tv-board', h('div.tv-mini-title', h('span', t('tv.field')), h('span', t('tv.faces'))), list);
  const main = h('main.tv-main.tv-sizzle', stalls, board);
  const footR = h('div');
  const titleEl = title(C.gameName('sizzle')), sub = tab('', 'violet');
  const el = h('section.tv-page', h('header.tv-head', h('div.tv-heading', emblem('sizzle'), h('div.tv-heading-copy', titleEl, sub)), metric), main,
    h('footer.tv-foot', h('div.tv-foot-left', chip('flame', h('strong', t('tv.sizzleObjective')))), h('div.tv-foot-right', footR)));
  const cells = new Map(), mini = new Map();
  let view = null;
  /** A stall cell for the view (sizzletv.js makeCell): the frame, the faces pips, the name tag; update(pan) keeps its state. */
  function makeCell(id) {
    const p = C.byId(id) || { name: '?' };
    const pips = [0, 1, 2, 3, 4, 5].map(() => h('i', { 'data-done': '0' })), frac = h('strong', '0/6');
    const el2 = h('article.tv-stall', { 'data-player': id, 'data-state': 'playing', 'data-featured': '0', 'data-leader': '0', style: colors(C.slot(id)) },
      h('div.tv-faces', { 'aria-label': t('tv.facesCount', { count: 0 }) }, ...pips, frac), h('div.tv-stall-name', badge(C.slot(id), C.tag(id)), nameEl(p.name), botMark(p)));
    let last = '';
    const cell = {
      el: el2,
      update(pan) {
        if (!pan) return;
        const state = pan.s === 4 ? 'done' : pan.s === 3 ? 'lost' : pan.s === 5 ? 'out' : 'playing';
        const key = state + pan.nd + ':' + pan.fp + ':' + C.s.phase;
        if (key === last) return; last = key;
        el2.dataset.state = state;
        pips.forEach((pp, i) => { pp.dataset.done = i < pan.nd ? '1' : '0'; });
        frac.textContent = pan.nd + '/6';
        el2.querySelector('.tv-faces').setAttribute('aria-label', t('tv.facesCount', { count: pan.nd }));
        const stamp = el2.querySelector('.tv-stamp');
        const want = state === 'done' ? t('tv.donePlace', { place: ordinal(pan.fp || 1), rank: pan.fp || 1 }) : state === 'lost' ? t('tv.lost') : state === 'out' ? t('tv.out') : '';
        if (want && (!stamp || stamp.textContent !== want)) { if (stamp) stamp.remove(); el2.append(h('div.tv-stamp', want)); }
        else if (!want && stamp) stamp.remove();
        const rm = el2.querySelector(':scope > .tv-ready');
        if (C.s.phase === 'practice') { const pl = C.byId(id); if (!rm) el2.append(readyMark(!!(pl && pl.ready))); } else if (rm) rm.remove();
      },
    };
    cells.set(id, cell);
    requestAnimationFrame(() => fitAll(el2));
    return cell;
  }
  function update() {
    const s = C.s;
    if (s.phase === 'practice') { const left = C.phaseLeft(); metric.replaceChildren(h('small', t('tv.practice')), h('span.tv-divider'), h('strong', left != null ? mmss(left) : '–')); }
    else { const left = view ? view.timeLeft : -1; metric.replaceChildren(icon('hourglass'), h('strong', left >= 0 ? mmss(left) : '–')); }
    const last = (s.round || 1) >= (s.rounds || 1) && (s.rounds || 1) > 1;
    sub.textContent = last ? t('tv.finalRound') : t('tv.round', { round: s.round || 1, total: s.rounds || 1 });
    if (!view) return;
    const st = view.standings(), live = new Set(view.cellIds);
    const n = Math.max(1, live.size), [cols, rows] = n <= 1 ? [1, 1] : n === 2 ? [2, 1] : n <= 4 ? [2, 2] : n <= 6 ? [3, 2] : [4, 2];
    setVars(stalls, { '--cols': cols, '--rows': rows });
    const leader = st.find((r) => !r.out);
    for (const [id, c] of cells) { if (!c.el.isConnected) { cells.delete(id); continue; } c.el.dataset.leader = leader && leader.id === id ? '1' : '0'; const cr = c.el.querySelector('.tv-stall-crown'); if (leader && leader.id === id && s.phase !== 'practice') { if (!cr) c.el.append(h('span.tv-stall-crown', icon('crown'))); } else if (cr) cr.remove(); }
    const others = st.filter((r) => !live.has(r.id));
    main.dataset.board = st.length > 8 ? '1' : '0';
    board.hidden = st.length <= 8;
    const mc = others.length > 12 ? 2 : 1;
    setVars(list, { '--cols': mc, '--rows': Math.max(1, Math.ceil(others.length / mc)) });
    const nodes = others.map((r) => {
      let m = mini.get(r.id);
      const p = C.byId(r.id) || { name: '?' };
      if (!m) { m = h('li.tv-mini-row', { 'data-player': r.id, style: colors(C.slot(r.id)) }, badge(C.slot(r.id), C.tag(r.id)), nameEl(p.name), botMark(p), h('strong.tv-mini-score')); mini.set(r.id, m); requestAnimationFrame(() => fitText(m.querySelector('.tv-name'))); }
      const state = r.s === 4 ? 'done' : r.s === 3 ? 'lost' : r.out ? 'out' : 'playing';
      m.dataset.state = state;
      const sc = m.querySelector('.tv-mini-score');
      if (s.phase === 'practice') { if (!m.querySelector('.tv-ready')) sc.replaceChildren(readyMark(!!p.ready)); }
      else sc.textContent = state === 'done' ? ordinal(r.fp || 1, true) : state === 'lost' ? t('tv.lost') : state === 'out' ? t('tv.out') : r.nd + '/6';
      return m;
    });
    reorder(list, nodes, 280);
    const done = st.filter((r) => r.fp > 0).length;
    footR.replaceChildren(chip('check', h('strong', t('tv.finishedCount', { finished: done, total: st.length }))));
  }
  return { el, host: stalls, makeCell, setView(v) { view = v; }, update, frame() {}, onEvent() {}, destroy() {} };
}

// ------------------------------------------------------------------ Glide / Trapdoor / Bumper: the live scoreboard
export function scoreStage(C, game) {
  const metric = h('div.tv-metric'), summary = h('div.tv-score-summary'), gridEl = h('ol.tv-score-grid');
  const footL = h('div'), footR = h('div');
  const sub = tab('', 'violet');
  const el = h('section.tv-page', h('header.tv-head', h('div.tv-heading', emblem(game), h('div.tv-heading-copy', title(C.gameName(game)), sub)), metric),
    h('main.tv-main.tv-score-stage.tv-board', summary, gridEl), h('footer.tv-foot', h('div.tv-foot-left', footL), h('div.tv-foot-right', footR)));
  const rows = new Map();
  let view = null;
  function update() {
    const s = C.s;
    const last = (s.round || 1) >= (s.rounds || 1) && (s.rounds || 1) > 1;
    sub.textContent = last ? t('tv.finalRound') : t('tv.round', { round: s.round || 1, total: s.rounds || 1 });
    el.dataset.view3d = view && view.hasView ? '1' : '0';
    C.root.dataset.view3d = el.dataset.view3d;
    const st = view ? view.standings() : [];
    const list = st.length ? st : C.participants().map((p, i) => ({ id: p.id, pl: i + 1, out: false, lives: game === 'glide' ? 3 : null }));
    const alive = list.filter((r) => !r.out).length, out = list.length - alive;
    if (s.phase === 'practice') { const left = C.phaseLeft(); metric.replaceChildren(h('small', t('tv.practice')), h('span.tv-divider'), h('strong', left != null ? mmss(left) : '–')); }
    else metric.replaceChildren(h('strong', t('tv.alive', { count: alive })));
    const ex = view && view.extra || {};
    const stat = game === 'trapdoor' && ex.goes ? t('tv.round', { round: Math.min(ex.go || 1, ex.goes), total: ex.goes }) : game === 'glide' ? t('tv.lives') : t('tv.liveBoard');
    summary.replaceChildren(tab(t('tv.stillIn', { count: alive }), 'green'), tab(stat, 'gold'));
    const n = list.length, cols = n <= 6 ? 1 : n <= 24 ? 2 : 3;
    setVars(gridEl, { '--cols': cols, '--rows': Math.max(1, Math.ceil(n / cols)) });
    let order = 0;
    const nodes = list.map((r) => {
      let row = rows.get(r.id);
      const p = C.byId(r.id) || { name: '?' };
      if (!row) { row = h('li.tv-score-row', { 'data-player': r.id, style: colors(C.slot(r.id)) }, badge(C.slot(r.id), C.tag(r.id)), nameEl(p.name), botMark(p), h('strong.tv-score-value')); rows.set(r.id, row); requestAnimationFrame(() => fitText(row.querySelector('.tv-name'))); }
      row.dataset.out = r.out ? '1' : '0';
      const v = row.querySelector('.tv-score-value');
      if (s.phase === 'practice') { if (!v.querySelector('.tv-ready')) v.replaceChildren(readyMark(!!p.ready)); }
      else if (r.out) { order++; v.replaceChildren(t('tv.outOrder', { order: out - order + 1 })); }
      else if (game === 'glide') v.replaceChildren(icon('heart'), String(r.lives ?? 3));
      else v.replaceChildren(icon('check'), t('tv.safe'));
      return row;
    });
    reorder(gridEl, nodes, 280);
    footL.replaceChildren(view && view.hasView ? chip(game === 'glide' ? 'glider' : game, h('strong', t('tv.objective.' + game))) : chip('tv', h('strong', t('tv.viewComing'))));
    footR.replaceChildren(chip('star', h('strong', t('tv.outCount', { count: out }))));
  }
  return { el, setView(v) { view = v; }, update, frame() {}, onEvent() {}, destroy() { delete C.root.dataset.view3d; } };
}
