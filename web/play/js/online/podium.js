// Party Elephant Online, phone: the rotation podium, the TV's own podium moment (js/tv/screens.js podiumScreen, css/tv.css) on the phone.
// The browser TV view's podium is mounted as is inside an embedded `.tv` root, fed from the phone's state (store.js) through the same
// context the TV view gives it. Phone layout: astra (thread podium-phone; css/tv.css "Phone podium", app.css for the header):
//   - staging: the TV's header, the three gift-box steps (an empty step stays when a place has nobody), the name pills with points, the
//     reveal 3rd → 2nd → 1st (PODIUM_REVEAL, counted from the start of the podium phase, so a language switch or a late join does not
//     replay it) and the confetti with the winner; portrait stacks stage / own place / Top 10, landscape keeps the TV's columns;
//   - the winners are their real 3D avatars (podium3d.js: Sizzle's avatars and clips, a jump and a cheer on the reveal) on Standard /
//     High / Low graphics; Basic (the 'light' level) keeps the TV's full-body pictures, no confetti and no idle bob (data-effects="low");
//   - the player's own place: a "You" badge on their winner pill or their Top-10 row, and a card "You came 5th · 9 pts" off the podium;
//   - the next rotation's countdown (the TV's footer chip, counted down on the phone: store.js phaseLeft);
//   - the hosts' captions float over the stage (voice.js caption slot); the online audio's podium cues play as before (gameaudio.js).
import { h, t, getLang } from '../base.js';
import { S, players, playerById, tagOf, phaseLeft } from '../store.js';
import { podiumScreen as tvPodium, fillConfetti } from '../tv/screens.js';
import { loadTvCss, ordinal, fitAll } from '../tv/ui.js';
import { modelsMode, levelOf, onGraphicsChange } from '../gpucaps.js';

// when the podium phase began on this phone (kept through a rebuild of the screen: a language switch)
let clock = null;
function podiumClock() {
  if (clock) return clock;
  const st = S.st || {}, total = st.perpetual && Number(st.perpetual.podiumSeconds), left = phaseLeft();
  // a phone that comes in late (a reload, a reconnect) starts with the places already shown
  const late = Number.isFinite(total) && total > 0 && left != null ? Math.max(0, total - left) : 0;
  clock = { at: performance.now() - (late > 2.5 ? late * 1000 : 0) };
  return clock;
}

/** The graphics level for the avatars: 'light' (Basic) → pictures; else 3D ('low' without the ink outline). */
function avatarLevel() { try { return levelOf(modelsMode()); } catch { return 'light'; } }

export function opodiumScreen() {
  const cssReady = loadTvCss();
  const at = podiumClock();
  const confettiEl = h('div.tv-confetti', { 'aria-hidden': 'true', hidden: true });
  const you = h('aside.ol-own-place', { hidden: true, 'aria-live': 'polite' });
  const capSlot = h('div.ol-cap-slot.ol-tvpod-cap');
  let level = avatarLevel();
  const root = h('div.tv.ol-tvpod-root', { lang: getLang() === 'zh-TW' ? 'zh-Hant' : 'en', 'data-compact': '1', 'data-effects': level === 'light' ? 'low' : 'normal', 'data-orient': 'portrait', 'data-loading': '1' });
  const el = h('div.screen.ol-tvpod', root);
  cssReady.then(() => { delete root.dataset.loading; layout(); fitAll(root); });

  // ---------------------------------------------------------------- the 3D avatars (Standard / High / Low)
  let v3d = null, v3dStarting = null, dead = false, winners = new Map(), confettiOn = false;
  const revealed = new Set(), revealLog = [];
  function syncAvatars() {
    if (!v3d) return;
    for (const r of [1, 2, 3]) {
      const w = winners.get(r);
      v3d.set(r, { avatarId: w ? w.dataset.avatar || null : null, box: w ? w.querySelector('.tv-winner-body') : null });
      if (w && w.dataset.revealed === '1') v3d.reveal(r, false);
    }
    paint3d();
  }
  /** A winner shows its picture until its 3D avatar has loaded (and always on Basic). */
  function paint3d() { for (const [r, w] of winners) w.dataset.av3d = v3d && v3d.ready(r) ? '1' : '0'; }
  function start3d() {
    if (level === 'light' || v3d || v3dStarting) return;
    v3dStarting = import('../podium3d.js').then((m) => m.createPodium3D({ host: root, level, onReady: () => paint3d() })).then((v) => {
      v3dStarting = null;
      if (dead) { v.destroy(); return; }
      v3d = v;
      syncAvatars();
    }).catch((e) => { v3dStarting = null; console.warn('[podium] 3D avatars off', e); });
  }
  const offGfx = onGraphicsChange(() => {
    const was = level;
    level = avatarLevel();
    if (level === was) return;
    root.dataset.effects = level === 'light' ? 'low' : 'normal';
    if (v3d) { v3d.destroy(); v3d = null; }
    paint3d();
    start3d();
    C.confetti(confettiOn);
  });

  // ---------------------------------------------------------------- the TV's podium, fed from the phone's state
  const C = {
    root,
    get lang() { return getLang(); },
    get meId() { return S.playerId; },
    slot: (id) => { const p = playerById(id); return p && Number.isInteger(p.slot) && p.slot >= 0 ? p.slot + 1 : 1; },
    tag: (id) => (playerById(id) ? tagOf(id) : null),
    /** The rotation's ranking: the service's standings (players who left included) when present, else the players (tv.js rankList). */
    rankList: () => {
      const rows = S.st && S.st.perpetual && Array.isArray(S.st.perpetual.standings) ? S.st.perpetual.standings : null;
      if (rows && rows.length) {
        return rows.slice().sort((a, b) => a.place - b.place).map((r, i) => {
          const p = r.playerId != null ? playerById(r.playerId) : null;
          return { id: r.playerId != null ? r.playerId : -1000 - i, name: r.name || (p && p.name) || '?', avatarId: r.avatarId || (p && p.avatarId), isBot: !!(r.isBot || (p && p.isBot)), points: r.points || 0, rank: r.place || i + 1, joinSeq: p ? p.joinSeq : 999 + i };
        });
      }
      return players().slice().sort((a, b) => (a.rank || 999) - (b.rank || 999) || (b.points || 0) - (a.points || 0) || a.joinSeq - b.joinSeq);
    },
    phaseAge: () => (performance.now() - at.at) / 1000,
    phaseLeft: () => phaseLeft(),
    confetti: (on) => { if (on && !confettiOn) revealLog.push({ confetti: true, age: +C.phaseAge().toFixed(2) }); confettiOn = on; fillConfetti(confettiEl, on, true, root.dataset.effects === 'low'); },
    onBuild: ({ winners: w, rail, list }) => {
      winners = w;
      for (const [r, a] of w) { const p = list[r - 1]; if (p && p.avatarId) a.dataset.avatar = p.avatarId; }
      // the player's own badge on their pill / row
      for (const [, a] of w) if (a.dataset.me === '1') a.querySelector('.tv-winner-label').append(h('span.ol-you-badge', t('online.podium.you')));
      for (const row of rail.querySelectorAll('.tv-top-row[data-me="1"]')) row.querySelector('.tv-name').after(h('span.ol-you-badge', t('online.podium.you')));
      // a place nobody holds keeps its (dimmed) gift box, as astra's layout wants three steps
      const stage = scr.el.querySelector('.tv-podium-stage');
      for (const r of [1, 2, 3]) if (!w.has(r)) stage.append(h('article.tv-winner.is-empty', { 'data-rank': String(r), 'data-revealed': '1', 'aria-hidden': 'true' }, h('div.tv-winner-body'), h('div.tv-podium-block', h('strong', String(r)))));
      syncAvatars();
      paintYou(list);
    },
    onReveal: (rank, w, fresh) => {
      revealed.add(rank);
      revealLog.push({ rank, age: +C.phaseAge().toFixed(2) });
      if (v3d) v3d.reveal(rank, fresh);
      if (fresh) { w.classList.remove('ol-tvpod-burst'); void w.offsetWidth; w.classList.add('ol-tvpod-burst'); }
    },
  };
  const scr = tvPodium(C);
  root.append(h('div.tv-screen', scr.el), capSlot, confettiEl);
  const mainEl = scr.el.querySelector('.tv-podium'), railEl = scr.el.querySelector('.tv-top-ten');
  mainEl.insertBefore(you, railEl);

  /** The player's own place when off the podium: "You came 5th · 9 pts" (on it, their pill carries the "You" badge). */
  function paintYou(list) {
    const row = list.find((p) => p.id === S.playerId);
    const rank = row ? row.rank : S.you && S.you.rank > 0 ? S.you.rank : 0;
    const pts = row ? row.points || 0 : (S.you && S.you.points) || 0;
    if (!rank || rank <= 3) { you.hidden = true; you.replaceChildren(); return; }
    you.hidden = false;
    you.dataset.rank = String(rank);
    you.replaceChildren(h('span.ol-own-place-kicker', t('online.podium.you')),
      h('span.ol-own-place-copy', h('b', t('online.podium.youPlace', { place: ordinal(rank) })), ' · ', h('strong', t('tv.points', { points: pts }))));
  }

  // ---------------------------------------------------------------- orientation and the unit
  // the TV's units at half a pixel on astra's reference phones (390 x 844 portrait, 844 x 390 landscape, under the 44 px header)
  function layout() {
    const r = root.getBoundingClientRect();
    const w = r.width || innerWidth, hh = r.height || innerHeight;
    const land = w > hh;
    root.dataset.orient = land ? 'landscape' : 'portrait';
    const u = land ? Math.min(w / 1688, hh / 692) : Math.min(w / 780, hh / 1600);
    root.style.setProperty('--u', u.toFixed(4) + 'px');
  }
  const ro = typeof ResizeObserver !== 'undefined' ? new ResizeObserver(() => { layout(); fitAll(root); }) : null;
  if (ro) ro.observe(el); else addEventListener('resize', layout);

  const tick = setInterval(() => { if (!dead) try { scr.update(); } catch (e) { console.error(e); } }, 100);
  start3d();
  requestAnimationFrame(layout);
  /** The stage's state (web/test/online-podium-test.mjs). */
  const stats = () => ({ level, orient: root.dataset.orient, revealed: [...revealed], revealLog: revealLog.slice(), age: C.phaseAge(), v3d: v3d ? v3d.stats() : null });
  globalThis.__pePodiumStats = stats;
  return {
    el,
    stats,
    update() { scr.update(); },
    destroy() {
      dead = true; clearInterval(tick); offGfx();
      if (globalThis.__pePodiumStats === stats) delete globalThis.__pePodiumStats;
      if (ro) ro.disconnect(); else removeEventListener('resize', layout);
      if (v3d) v3d.destroy();
      try { scr.destroy(); } catch { /* */ }
      if (S.phase !== 'podium') clock = null;
    },
  };
}
