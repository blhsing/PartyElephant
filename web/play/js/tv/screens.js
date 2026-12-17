// Party Elephant Online, browser TV view: the full-screen TV screens (astra's markup spec, css/tv.css): connecting, lobby, kart pick,
// round results + overall ranking (two beats, FLIP between them) and the rotation podium. Each builder returns { el, update(), destroy() }
// and reads the session through the context C (tv.js): C.s (SessionView), C.players(), C.byId(id), C.slot(id), C.tag(id), C.paint(id),
// C.phaseLeft(), C.phaseAge(), C.gameName(id), C.cars.
import { h, t } from '../base.js';
import { icon, avatarUrl, slotInfo } from '../widgets.js';
import { colors, badge, botMark, readyMark, nameEl, emblem, title, setTitle, tab, chip, ordinal, fitAll, reorder, pulse, rng } from './ui.js';

const grid = (n) => (n <= 4 ? [2, 2] : n <= 8 ? [4, 2] : n <= 12 ? [4, 3] : n <= 16 ? [4, 4] : n <= 20 ? [5, 4] : n <= 25 ? [5, 5] : n <= 30 ? [6, 5] : [6, 6]);
const setVars = (el, o) => { for (const [k, v] of Object.entries(o)) el.style.setProperty(k, String(v)); };
const num = (v) => h('span.tv-num', String(v));
const plural = (n, one, many, args = {}) => t(n === 1 && one ? one : many, { count: n, ...args });

function page({ head, mainCls, main, footL, footR, mainTag = 'main' }) {
  const m = h(mainTag + '.tv-main' + (mainCls ? '.' + mainCls : ''), main);
  return h('section.tv-page', h('header.tv-head', head), m, h('footer.tv-foot', h('div.tv-foot-left', footL), h('div.tv-foot-right', footR)));
}
function heading(emb, text, sub, tone) { return h('div.tv-heading', emb, h('div.tv-heading-copy', title(text), sub != null ? tab(sub, tone) : null)); }

// ------------------------------------------------------------------ connecting
export function connectingScreen(C) {
  const p = h('p'), ic = h('span');
  const el = h('section.tv-connecting', h('div.tv-connecting-card.tv-paper.tv-enter', ic, h('h1', t('tv.brand')), p));
  return { el, update() { const off = C.link === 'offline'; ic.replaceChildren(icon(off ? 'offline' : 'cloud')); p.textContent = t(off ? 'tv.connectionLost' : C.link === 'reconnecting' ? 'tv.reconnecting' : 'tv.connecting'); }, destroy() {} };
}

// ------------------------------------------------------------------ lobby
export function lobbyScreen(C) {
  const metric = h('div.tv-metric'), status = h('div.tv-lobby-status'), roster = h('section.tv-roster.tv-board', { 'aria-label': t('tv.players') });
  const nextTitle = h('h2.tv-title'), heroEmblem = h('span');
  const footL = h('div'), footR = h('div');
  const el = page({
    head: [heading(h('span.tv-emblem', icon('gift')), t('tv.lobbyTitle'), t('tv.playersOnline'), 'green'), metric],
    mainCls: 'tv-lobby',
    main: [h('section.tv-lobby-hero.tv-paper', tab(t('tv.upNext')), heroEmblem, nextTitle, status, h('div.tv-join', h('span', t('tv.joinPhone')), h('strong.tv-fit', t('tv.joinAddress')))), roster],
    footL, footR,
  });
  const seats = new Map();
  let sig = '';
  function update() {
    const s = C.s, list = C.players().filter((p) => !p.left);
    const humans = list.filter((p) => !p.isBot).length, bots = list.length - humans;
    const next = (s.minigameOrder && s.minigameOrder[Math.max(0, (s.roundsPlayed || 0))]) || (s.minigame && s.minigame.id) || (s.settings && s.settings.minigames && s.settings.minigames[0]) || 'rally';
    const left = C.phaseLeft();
    const key = [list.map((p) => p.id + ':' + p.name + ':' + p.avatarId + ':' + p.slot).join(','), next, humans, bots, left != null ? 'L' : '', C.lang].join('|');
    if (key !== sig) {
      sig = key;
      metric.replaceChildren(h('strong', String(humans)), h('span.tv-divider'), h('small', plural(bots, 'tv.botCountOne', 'tv.botCount')));
      heroEmblem.replaceChildren(emblem(next)); setTitle(nextTitle, C.gameName(next));
      const [cols, rows] = grid(list.length);
      setVars(roster, { '--cols': cols, '--rows': rows });
      const nodes = list.map((p) => {
        let n = seats.get(p.id);
        const k = p.name + '|' + p.avatarId + '|' + p.slot + '|' + C.tag(p.id) + '|' + !!p.isBot;
        if (!n || n.dataset.k !== k) {
          const fresh = !n;
          n = h('article.tv-seat', { 'data-player': p.id, style: colors(C.slot(p.id)) }, h('div.tv-seat-face', h('img', { src: avatarUrl(p.avatarId), alt: '' })), badge(C.slot(p.id), C.tag(p.id)), botMark(p), nameEl(p.name));
          n.dataset.k = k;
          if (fresh && seats.size) { n.classList.add('is-new'); n.addEventListener('animationend', () => n.classList.remove('is-new'), { once: true }); }
          seats.set(p.id, n);
        }
        return n;
      });
      if (!nodes.length) roster.replaceChildren(h('div.tv-empty', icon('gift'), h('span', t('tv.waiting'))));
      else { if (roster.querySelector('.tv-empty')) roster.replaceChildren(); reorder(roster, nodes); }
      const games = (s.minigameOrder && s.minigameOrder.length) || (s.settings && s.settings.minigames && s.settings.minigames.length) || 6;
      footL.replaceChildren(chip('star', h('strong', plural(games, 'tv.rotationGamesOne', 'tv.rotationGames'))));
      fitAll(el);
    }
    const starting = humans > 0 && (left != null || s.phase !== 'lobby');
    status.dataset.starting = starting ? '1' : '0';
    status.replaceChildren(icon(starting ? 'check' : 'hourglass'), h('span', t(starting ? 'tv.starting' : 'tv.waiting')));
    footR.replaceChildren(...(left != null ? [chip('hourglass', h('strong', t('tv.startsIn')), num(Math.ceil(left)))] : []));
  }
  return { el, update, destroy() {} };
}

// ------------------------------------------------------------------ kart pick
export function pickScreen(C) {
  const metric = h('div.tv-metric', { 'data-urgent': '0' }), gridEl = h('main.tv-main.tv-pick-grid');
  const footL = h('div'), footR = h('div');
  const game = (C.s.minigame && C.s.minigame.id) || 'rally';
  const el = h('section.tv-page', h('header.tv-head', heading(emblem(game), C.gameName(game), t('tv.pick'), 'gold'), metric), gridEl, h('footer.tv-foot', h('div.tv-foot-left', footL), h('div.tv-foot-right', footR)));
  const cards = new Map();
  let sig = '';
  function update() {
    const s = C.s, list = C.players().filter((p) => p.playing !== false && !p.left && !p.late);
    const left = C.phaseLeft();
    metric.dataset.urgent = left != null && left <= 5 ? '1' : '0';
    metric.replaceChildren(icon('hourglass'), h('strong', left != null ? String(Math.ceil(left)) : '–'));
    const n = list.length, [cols0, rows0] = grid(n), cols = n >= 9 && n <= 12 ? 4 : cols0, rows = n >= 9 && n <= 12 ? 3 : rows0;
    setVars(gridEl, { '--cols': cols, '--rows': rows }); gridEl.dataset.size = n <= 12 ? 'small' : 'large';
    const key = list.map((p) => [p.id, p.name, p.slot, p.paint, p.talent, p.car, p.ready].join(':')).join(',') + C.lang + !!C.cars;
    if (key !== sig) {
      sig = key;
      const nodes = list.map((p) => {
        const unpicked = p.paint == null && !p.talent;
        const k = [p.name, p.slot, p.paint, p.talent, p.car, C.tag(p.id), C.lang, !!C.cars].join('|');
        let c = cards.get(p.id);
        if (!c || c.dataset.k !== k) {
          const car = C.cars && C.cars.find((x) => x.id === p.car);
          const paint = slotInfo((p.paint ?? p.slot ?? 0) + 1).color;
          const loadout = unpicked ? h('div.tv-loadout', h('span.tv-fit', t('tv.choosing')))
            : h('div.tv-loadout', h('span.tv-paint', { 'aria-label': t('tv.paint'), title: t('tv.paint') }),
              p.talent ? h('span.tv-talent', { title: t('pop.talent.' + p.talent) }, h('img', { src: new URL('../../img/icons3d/talent/' + p.talent + '.webp', import.meta.url).href, alt: '' })) : null,
              h('span.tv-fit', car ? (C.lang === 'zh-TW' ? car.zh : car.en) : t('tv.kart')));
          const nc = h('article.tv-pick-card', { 'data-player': p.id, 'data-unpicked': unpicked ? '1' : '0', style: { ...colors(C.slot(p.id)), '--paint': paint } },
            h('div.tv-pick-person', badge(C.slot(p.id), C.tag(p.id)), nameEl(p.name), botMark(p)), loadout, readyMark(!!p.ready));
          nc.dataset.k = k;
          if (c) c.replaceWith(nc);
          c = nc; cards.set(p.id, c);
        }
        const was = c.dataset.ready === '1';
        c.dataset.ready = p.ready ? '1' : '0';
        const rm = c.querySelector('.tv-ready'); if (rm && rm.dataset.ready !== c.dataset.ready) rm.replaceWith(readyMark(!!p.ready));
        if (p.ready && !was && c.dataset.seen) pulse(c, 'is-ready', 700);
        c.dataset.seen = '1';
        return c;
      });
      reorder(gridEl, nodes);
      fitAll(el);
    }
    const ready = list.filter((p) => p.ready).length;
    footL.replaceChildren(chip('check', h('strong', t('tv.readyCount', { ready, total: list.length }))));
    footR.replaceChildren(chip('star', h('strong', t('tv.round', { round: s.round || 1, total: s.rounds || 1 }))));
  }
  return { el, update, destroy() {} };
}

// ------------------------------------------------------------------ round results, then the overall ranking (two beats of one phase)
export function resultsScreen(C) {
  const s0 = C.s, res = s0.lastResults || { placements: [] }, game = res.minigameId || (s0.minigame && s0.minigame.id) || 'rally';
  const metric = h('div.tv-metric'), heads = h('h1.tv-title'), sub = tab('', 'violet');
  const board = h('ol.tv-main.tv-ranking');
  const footL = h('div'), footR = h('div');
  const el = h('section.tv-page', h('header.tv-head', h('div.tv-heading', emblem(game), h('div.tv-heading-copy', heads, sub)), metric), board, h('footer.tv-foot', h('div.tv-foot-left', footL), h('div.tv-foot-right', footR)));
  const rows = new Map();
  let beat = '', built = false;
  const last = (s0.round || 1) >= (s0.rounds || 1);

  function rowOf(p, info) {
    let r = rows.get(p.id);
    if (!r) {
      r = h('li.tv-rank-row', { 'data-player': p.id, style: colors(C.slot(p.id)) },
        h('span.tv-rank-medal'), badge(C.slot(p.id), C.tag(p.id)), h('img.tv-rank-avatar', { src: avatarUrl(p.avatarId), alt: '' }), botMark(p), nameEl(p.name),
        h('span.tv-gain'), h('strong.tv-total'), h('span.tv-delta'));
      rows.set(p.id, r);
    }
    const gain = info.gain || 0;
    r.querySelector('.tv-gain').textContent = '+' + gain; r.querySelector('.tv-gain').dataset.zero = gain ? '0' : '1';
    r.querySelector('.tv-total').textContent = String(info.total);
    const d = r.querySelector('.tv-delta');
    if (info.prev == null) { d.dataset.dir = 'same'; d.textContent = ''; d.setAttribute('aria-label', t('tv.noPreviousRank')); }
    else { const mv = info.prev - info.rank; d.dataset.dir = mv > 0 ? 'up' : mv < 0 ? 'down' : 'same'; d.textContent = mv ? String(Math.abs(mv)) : ''; d.setAttribute('aria-label', mv > 0 ? t('tv.rankUp', { count: mv }) : mv < 0 ? t('tv.rankDown', { count: -mv }) : t('tv.rankSame')); }
    return r;
  }
  function data() {
    const s = C.s, list = C.players().filter((p) => !p.left || p.points > 0);
    const placeOf = new Map((res.placements || []).map((x) => [x.playerId, x]));
    const ri = (res.round || s.round || 1) - 1;
    const gainOf = (p) => (placeOf.get(p.id) ? placeOf.get(p.id).points || 0 : Array.isArray(p.roundPoints) ? p.roundPoints[ri] || 0 : 0);
    const prevTotals = list.map((p) => ({ p, prev: (p.points || 0) - gainOf(p) }));
    const anyPrev = ri > 0;
    const prevRank = new Map(prevTotals.slice().sort((a, b) => b.prev - a.prev || a.p.joinSeq - b.p.joinSeq).map((x, i) => [x.p.id, i + 1]));
    const ranked = C.rankList(), byId = new Map(list.map((p) => [p.id, p]));
    const overall = ranked.filter((r) => byId.has(r.id)).map((r) => byId.get(r.id));
    for (const p of list) if (!overall.includes(p)) overall.push(p);
    const rankOf = new Map(ranked.filter((r) => byId.has(r.id)).map((r) => [r.id, r.rank]));
    overall.forEach((p, i) => { if (!rankOf.has(p.id)) rankOf.set(p.id, p.rank || i + 1); });
    const round = list.filter((p) => placeOf.has(p.id)).sort((a, b) => placeOf.get(a.id).place - placeOf.get(b.id).place).concat(list.filter((p) => !placeOf.has(p.id)));
    const info = new Map(list.map((p) => [p.id, { gain: gainOf(p), total: p.points || 0, rank: rankOf.get(p.id), prev: anyPrev ? prevRank.get(p.id) : null, place: placeOf.get(p.id) ? placeOf.get(p.id).place : null }]));
    return { list, round, overall, info };
  }
  function show(which) {
    const d = data();
    const order = which === 'results' ? d.round : d.overall;
    const n = order.length, cols = n <= 6 ? 1 : n <= 24 ? 2 : 3, rowsN = Math.max(1, Math.ceil(n / cols));
    setVars(board, { '--cols': cols, '--rows': rowsN }); board.dataset.size = n <= 12 ? 'small' : 'large';
    if (cols === 1) { board.style.width = 'min(72%, calc(950 * var(--u)))'; board.style.justifySelf = 'center'; } else { board.style.width = ''; board.style.justifySelf = ''; }
    const nodes = order.map((p, i) => {
      const inf = d.info.get(p.id), r = rowOf(p, inf);
      const shown = which === 'results' ? (inf.place ?? i + 1) : inf.rank ?? i + 1;
      r.dataset.rank = String(shown); r.querySelector('.tv-rank-medal').textContent = String(shown);
      return r;
    });
    C.root.dataset.screen = which;
    reorder(board, nodes, which === 'ranking' ? 460 : 0);
    const finalRank = last && which === 'ranking';
    setTitle(heads, t(which === 'results' ? 'tv.resultsTitle' : finalRank ? 'tv.finalRanking' : 'tv.rankingTitle'));
    sub.textContent = t('tv.gameRound', { game: C.gameName(game), round: res.round || C.s.round || 1, total: C.s.rounds || 1 });
    metric.replaceChildren(h('small', t(which === 'results' ? 'tv.pointsEarned' : 'tv.totalPoints')));
    fitAll(el);
  }
  function update() {
    const s = C.s;
    const left = C.phaseLeft(), age = C.phaseAge(), total = Math.max(4, (left ?? 6) + age);
    const want = age >= total * 0.43 ? 'ranking' : 'results';
    if (want !== beat || !built) { beat = want; built = true; show(want); }
    const nextId = s.minigameOrder && s.minigameOrder[s.round || 0];
    footL.replaceChildren(last || !nextId ? chip('crown', h('strong', t('tv.toPodium'))) : h('div.tv-foot-chip', icon('star'), h('div.tv-grow', h('small', t('tv.next')), h('strong.tv-fit', C.gameName(nextId)))));
    footR.replaceChildren(...(left != null ? [chip('hourglass', h('strong', t('tv.continuesIn')), num(Math.ceil(left)))] : []));
  }
  return { el, update, destroy() {}, get beat() { return beat; } };
}

// ------------------------------------------------------------------ rotation podium
/** When each place shows, in seconds after the podium phase starts (3rd, 2nd, then the winner with the confetti). */
export const PODIUM_REVEAL = { 3: 0.7, 2: 2.4, 1: 4.3 };
/**
 * The rotation podium. Shared with the phone's online podium (online/podium.js), which passes three optional hooks in C:
 * C.meId (the phone's own player: data-me="1" on their winner and their Top-10 row), C.onBuild({ winners, rail }) after a rebuild,
 * C.onReveal(rank, winnerEl) when a place shows. The TV view passes none of them.
 */
export function podiumScreen(C) {
  const stage = h('div.tv-podium-stage'), rail = h('aside.tv-top-ten.tv-board'), main = h('main.tv-main.tv-podium', stage, rail);
  const footR = h('div');
  const el = h('section.tv-page', h('header.tv-head', heading(h('span.tv-emblem', icon('crown')), t('tv.winners'), t('tv.rotationComplete'), 'gold'), h('div.tv-metric', icon('star'), h('small', t('tv.finalRanking')))),
    main, h('footer.tv-foot', h('div.tv-foot-left', chip('gift', h('strong', t('tv.newRotation')))), h('div.tv-foot-right', footR)));
  const REVEAL = PODIUM_REVEAL;
  const winners = new Map();
  const me = (p) => (C.meId != null && p.id === C.meId ? { 'data-me': '1' } : null);
  let sig = '', confettiOn = false;
  function update() {
    const list = C.rankList();
    const key = list.slice(0, 10).map((p) => p.id + ':' + p.points + ':' + p.name + ':' + p.avatarId).join(',') + C.lang + ':' + (C.meId ?? '');
    if (key !== sig) {
      sig = key;
      const was = new Map([...winners].map(([r, w]) => [r, w.dataset.revealed]));
      winners.clear();
      stage.replaceChildren(...list.slice(0, 3).map((p, i) => {
        const w = h('article.tv-winner', { 'data-rank': String(i + 1), 'data-player': p.id, 'data-revealed': was.get(i + 1) || '0', style: colors(C.slot(p.id)), ...me(p) },
          h('div.tv-winner-label', badge(C.slot(p.id), C.tag(p.id)), nameEl(p.name), botMark(p), h('strong.tv-winner-points', t('tv.points', { points: p.points || 0 }))),
          h('div.tv-winner-body', h('img', { src: avatarUrl(p.avatarId, true), alt: '' })), h('div.tv-podium-block', h('strong', String(i + 1))));
        winners.set(i + 1, w);
        return w;
      }));
      const rest = list.slice(3, 10);
      main.dataset.rest = rest.length ? '1' : '0'; rail.hidden = !rest.length;
      rail.replaceChildren(h('h3', t('tv.topTen')), ...rest.map((p, i) => h('div.tv-top-row', { 'data-player': p.id, style: colors(C.slot(p.id)), ...me(p) }, h('span.tv-num', String(p.rank || i + 4)), badge(C.slot(p.id), C.tag(p.id)), nameEl(p.name), botMark(p), h('strong', String(p.points || 0)))));
      fitAll(el);
      if (C.onBuild) C.onBuild({ winners, rail, list });
    }
    const age = C.phaseAge();
    for (const rank of [3, 2, 1]) {   // in reveal order, also when a stalled page catches up on two places at once
      const w = winners.get(rank);
      if (w && w.dataset.revealed === '0' && age >= REVEAL[rank]) {
        w.dataset.revealed = '1';
        if (age - REVEAL[rank] < 1) pulse(w, 'is-revealing');
        if (rank === 1 && !confettiOn) { confettiOn = true; C.confetti(true); }
        if (C.onReveal) C.onReveal(rank, w, age - REVEAL[rank] < 1);
      }
    }
    const left = C.phaseLeft();
    footR.replaceChildren(...(left != null ? [chip('hourglass', h('strong', t('tv.newRotationIn', { seconds: Math.ceil(left) })))] : []));
  }
  return { el, update, destroy() { C.confetti(false); } };
}

/** The root's confetti: about 70 pieces (35 compact, none with low effects), deterministic. */
export function fillConfetti(host, on, compact, low) {
  if (!on || low) { host.hidden = true; host.replaceChildren(); return; }
  const r = rng(7), cols = ['var(--gold)', 'var(--red)', 'var(--pine)', 'var(--ice)', 'var(--pink)', 'var(--grape)', '#fff'];
  const n = compact ? 35 : 70;
  host.replaceChildren(...Array.from({ length: n }, (_, i) => h('i', { style: { '--left': (r() * 100).toFixed(1) + '%', '--size': String(8 + Math.round(r() * 8)), '--duration': (3.6 + r() * 2.4).toFixed(2) + 's', '--delay': (-r() * 1.2).toFixed(2) + 's', '--drift': `calc(${Math.round(r() * 180 - 90)} * var(--u))`, '--confetti': cols[i % cols.length] } })));
  host.hidden = false;
}
void ordinal;
