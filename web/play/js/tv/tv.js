// Party Elephant Online: the browser TV broadcast view (docs/ONLINE_SERVICE_PLAN.md item 4, docs/ONLINE_CONTRACT.md). A spectator page that
// looks like the party laptop's TV: lobby, kart pick, practice, countdown, the minigame from a broadcast camera (Rally and Pop on the phone's
// renderers with the TV's director rules, Sizzle as a wall of live stalls, Glide / Trapdoor / Bumper through their spectator views or a live
// scoreboard), round results and the overall ranking, the rotation podium; the hosts' captions and voice; its own graphics settings.
// Visual design by astra (css/tv.css). Rendered with WebGL on the watcher's GPU; a watcher never pauses the game.
//
//   import { enterTvView, tvWanted } from './tv/tv.js';
//   const tv = await enterTvView({ url?, feed?: false (tests: frames come through tv.ingest) });   tv.exit()
//   await tvWanted()  -> true when this page should open the TV view by itself (?tv=1, or a desktop in online mode)
import { h, t, getLang, loadI18n, env } from '../base.js';
import { icon, loadAvatars } from '../widgets.js';
import { tagsForPlayers } from '../maptags.js';
import { slotInfo, drawNameLabel, slotMarker } from '../widgets.js';
import { TvFeed, tvApiUrl } from './feed.js';
import { createVoice } from './voice.js';
import { enableGameAudio } from '../online/gameaudio.js';
import { tvGfx, detectTvGfx, levelOptions, onTvGfxChange, setTvPref, setTvRes, stepDownTv, FpsMonitor, isDesktop, TV_LEVELS, TV_RES } from './gfx.js';
import { GAMES, KART_GAMES, colors, setColors, nameEl, gameName, wipe, leave, rng, fitAll, fitText } from './ui.js';
import { connectingScreen, lobbyScreen, pickScreen, resultsScreen, podiumScreen, fillConfetti } from './screens.js';
import { kartHud, sizzleWall, scoreStage } from './hud.js';
import { tvWanted as tvWantedAt } from './entry.js';
import { turnPrompt, promptable } from '../turnprompt.js';
import { uiTransform } from '../rallydrive.js';

const CSS = new URL('../../css/tv.css', import.meta.url);
const HOSTS = { pbp: 2, col: 4 };            // the hosts' chip colours: slot 2 (ice) and 4 (pine)

/** Should this page open the TV view by itself? (entry.js: ?tv=1, or a desktop browser in online mode; never in a laptop room.) */
export const tvWanted = (loc = globalThis.location) => tvWantedAt(loc, { dev: env.dev });

function loadCss() {
  if (document.querySelector('link[data-tv-css]')) return Promise.resolve();
  const v = (document.querySelector('script[type="importmap"]') || {}).dataset?.v;
  const l = h('link', { rel: 'stylesheet', href: CSS.href + (v ? '?v=' + v : ''), 'data-tv-css': '1' });
  const p = new Promise((res) => { l.onload = res; l.onerror = res; });
  document.head.append(l);
  return p;
}

let active = null;
/** Opens the TV view over the page (the phone's own UI is hidden underneath and comes back on exit()). */
export async function enterTvView(opts = {}) {
  if (active) return active;
  await Promise.all([loadI18n(), loadAvatars(), loadCss()]);
  document.documentElement.classList.add('tv-on');
  const boot = document.getElementById('boot'); if (boot) boot.remove();
  active = mount(opts);
  return active;
}

function mount(opts) {
  // ---------------------------------------------------------------- the root and its permanent layers
  const stage = h('div.tv-stage'), tagCanvas = h('canvas.tv-tags', { 'aria-hidden': 'true' });
  const hud = h('div.tv-hud'), screenEl = h('div.tv-screen'), confetti = h('div.tv-confetti', { 'aria-hidden': 'true', hidden: true });
  const caption = h('div.tv-caption', { role: 'status', 'aria-live': 'polite', 'aria-atomic': 'true' });
  const shell = h('div.tv-shell', { 'data-link': 'connecting' }), toast = h('div.tv-toast', { role: 'status' });
  const wipeEl = h('div.tv-wipe', { 'data-step': 'idle', 'aria-hidden': 'true' }, h('div.tv-wipe-sheet', h('div.tv-wipe-medal', icon('snowflake'))));
  const panel = h('section.tv-panel', { id: 'tv-graphics', role: 'dialog', 'aria-labelledby': 'tv-graphics-title', hidden: true });
  const r = rng(11);
  const festoon = h('div.tv-festoon', { 'aria-hidden': 'true' }, h('div.tv-garland', ...Array.from({ length: 14 }, (_, i) => h('i.tv-sprig', icon(i % 2 ? 'bauble' : 'mistletoe')))),
    ...Array.from({ length: 24 }, () => h('i.tv-snow', { style: { '--left': (r() * 100).toFixed(1) + '%', '--top': (r() * 100).toFixed(1) + '%', '--size': String(5 + Math.round(r() * 8)), '--delay': (-r() * 6).toFixed(1) + 's' } })));
  const root = h('div.tv', { lang: getLang() === 'zh-TW' ? 'zh-Hant' : 'en', 'data-screen': 'connecting', 'data-compact': '0', 'data-effects': 'normal', 'data-toast': '0' },
    stage, festoon, tagCanvas, hud, screenEl, confetti, caption, shell, toast, wipeEl, panel);
  document.body.append(root);
  // a phone held sideways with the rotation lock on (a portrait viewport, gravity sideways: turnprompt.js): the broadcast turns to the phone,
  // as the drive screens do (90: the phone's right edge is up)
  let turnRot = 0;
  const resize = () => {
    let w = innerWidth, hh = innerHeight;
    const tr = turnRot ? uiTransform(turnRot, w, hh) : null;
    Object.assign(root.style, tr ? { right: 'auto', bottom: 'auto', width: tr.width + 'px', height: tr.height + 'px', transformOrigin: '0 0', transform: tr.transform }
      : { right: '', bottom: '', width: '', height: '', transformOrigin: '', transform: '' });
    root.dataset.turned = turnRot ? String(turnRot) : '';
    if (tr) { w = tr.width; hh = tr.height; }
    root.style.setProperty('--u', Math.min(w / 1920, hh / 1080) + 'px');
    root.dataset.compact = hh <= 540 || w <= 1000 ? '1' : '0';
  };
  resize(); addEventListener('resize', resize);

  // ---------------------------------------------------------------- the roster (the session's players) and the context the screens read
  const T = { s: null, sAt: 0, phase: '', phaseAt: performance.now(), screenAt: performance.now(), link: 'connecting', screenKey: '', screen: null, game: null, gameKey: '', fullFrames: new Map(), standings: null, tagSig: '', tags: new Map(), destroyed: false };
  const C = {
    root,
    get s() { return T.s || { phase: 'lobby', players: [] }; },
    get link() { return T.link; },
    get lang() { return getLang(); },
    cars: null,
    players: () => ((T.s && T.s.players) || []).filter((p) => p.name && p.avatarId).sort((a, b) => (a.joinSeq ?? 0) - (b.joinSeq ?? 0)),
    byId: (id) => ((T.s && T.s.players) || []).find((p) => p.id === id) || null,
    nameOf: (id) => { const p = C.byId(id); return p ? p.name : '?'; },
    slot: (id) => { const p = C.byId(id); return p && Number.isInteger(p.slot) && p.slot >= 0 ? p.slot + 1 : 1; },
    paint: (id) => { const p = C.byId(id); return p && Number.isInteger(p.paint) && p.paint >= 0 && p.paint < 36 ? p.paint + 1 : C.slot(id); },
    tag: (id) => { refreshTags(); const p = C.byId(id); return p && Number.isInteger(p.slot) ? T.tags.get(p.slot) ?? null : null; },
    participants: () => { const all = C.players().filter((p) => !p.left); return all.some((p) => p.playing === true) ? all.filter((p) => p.playing) : all.filter((p) => !p.late); },
    phaseLeft: () => (T.s && typeof T.s.phaseEndsIn === 'number' ? Math.max(0, T.s.phaseEndsIn - (performance.now() - T.sAt) / 1000) : null),
    phaseAge: () => (performance.now() - T.phaseAt) / 1000,
    gameName: (id) => gameName(id, T.s && T.s.minigame),
    /** The rotation's ranking: the service's perpetual standings (players who left included) when present, else the session's players. */
    rankList: () => {
      const rows = T.rotation || (T.s && T.s.perpetual && T.s.perpetual.standings) || null;
      if (rows && rows.length) return rows.slice().sort((a, b) => a.place - b.place).map((r2, i) => { const p = r2.playerId != null ? C.byId(r2.playerId) : null; return { id: r2.playerId != null ? r2.playerId : -1000 - i, name: r2.name || (p && p.name) || '?', avatarId: r2.avatarId || (p && p.avatarId), isBot: !!r2.isBot, points: r2.points || 0, rank: r2.place || i + 1, joinSeq: p ? p.joinSeq : 999 + i }; });
      return C.players().slice().sort((a, b) => (a.rank || 999) - (b.rank || 999) || (b.points || 0) - (a.points || 0) || a.joinSeq - b.joinSeq);
    },
    confetti: (on) => fillConfetti(confetti, on, root.dataset.compact === '1', root.dataset.effects === 'low'),
  };
  function refreshTags() {
    const list = C.players();
    let sig = ''; for (const p of list) sig += p.id + ':' + p.slot + ':' + p.joinSeq + ':' + p.name + '\u0001';
    if (sig !== T.tagSig) { T.tagSig = sig; T.tags = tagsForPlayers(list); }
  }
  fetch(new URL('../../data/cars.json', import.meta.url)).then((r2) => r2.json()).then((j) => { C.cars = j.rally || null; }).catch(() => {});

  // ---------------------------------------------------------------- graphics: the level, its options, the fps monitor
  let gfx = gfxNow();
  function gfxNow() { const g = tvGfx(); return { level: g.level, res: g.res, pref: g.pref, opts: levelOptions(g.level, (g.detected && g.detected.gpu) || '') }; }
  root.dataset.effects = gfx.level === 'basic' || gfx.level === 'low' ? 'low' : 'normal';
  const fps = new FpsMonitor();
  const offGfx = onTvGfxChange((g, why) => {
    const before = gfx.level + '|' + gfx.res;
    gfx = gfxNow();
    root.dataset.effects = gfx.level === 'basic' || gfx.level === 'low' ? 'low' : 'normal';
    paintPanel();
    if (gfx.level + '|' + gfx.res !== before && T.game && T.game.view) T.game.view.setGfx(gfx);
    fps.reset();
    if (why === 'step') showToast(t('tv.qualityReduced', { level: t('tv.level.' + gfx.level) }));
  });

  // ---------------------------------------------------------------- shell: LIVE, brand, mute, graphics
  // the TV's music, crowd and effects (online/gameaudio.js): music downloads wait until the screen's own assets had a head start
  const audio = opts.audio === false ? null : enableGameAudio({ role: 'tv', ready: () => performance.now() - T.screenAt > 2500 && (!T.game || !!T.game.view) });
  const voice = createVoice({ clipUrl: (c) => tvApiUrl('api/online/speech/' + encodeURIComponent(c) + '.ogg'), onCaption: showCaption, onSpeaking: (on) => { if (audio) audio.speaking(on); } });
  if (audio) audio.setMuted(voice.muted);
  const muteBtn = h('button.tv-tool', { type: 'button', 'data-action': 'mute' });
  // browsers keep sound off until the first click or tap: a small chip says so, and any click or key starts the sound
  const soundChip = h('button.tv-sound-chip', { type: 'button', hidden: true }, icon('volume'), h('span', t('tv.tapForSound')));
  const soundLocked = () => !voice.muted && ((audio && audio.locked) || voice.blocked);
  const paintChip = () => { soundChip.hidden = !soundLocked(); };
  const unlockSound = () => { if (audio) audio.unlock(); voice.unblock(); setTimeout(paintChip, 150); };
  for (const k of ['pointerdown', 'keydown', 'touchend']) addEventListener(k, unlockSound, { capture: true, passive: true });
  if (audio) audio.onUnlock = paintChip;
  const gearBtn = h('button.tv-tool', { type: 'button', 'data-action': 'graphics', 'aria-controls': 'tv-graphics', 'aria-expanded': 'false', 'aria-label': t('tv.graphics'), title: t('tv.graphics') }, icon('gear'));
  const live = h('span.tv-live');
  shell.append(h('div.tv-brand', live, h('span.tv-brand-name.tv-fit', t('tv.brand'))), muteBtn, gearBtn);
  function paintShell() {
    shell.dataset.link = T.link === 'live' ? 'online' : T.link;
    live.textContent = t(T.link === 'live' ? 'tv.live' : T.link === 'offline' ? 'tv.offline' : T.link === 'reconnecting' ? 'tv.reconnecting' : 'tv.connecting');
    const m = voice.muted;
    muteBtn.dataset.muted = m ? '1' : '0'; muteBtn.setAttribute('aria-pressed', m ? 'true' : 'false');
    muteBtn.setAttribute('aria-label', t(m ? 'tv.unmute' : 'tv.mute')); muteBtn.title = t(m ? 'tv.unmute' : 'tv.mute');
    muteBtn.replaceChildren(icon(m ? 'mute' : 'volume'));
  }
  muteBtn.addEventListener('click', () => { voice.setMuted(!voice.muted); voice.unblock(); if (audio) audio.setMuted(voice.muted); paintShell(); paintChip(); });
  soundChip.addEventListener('click', () => { unlockSound(); paintChip(); });
  shell.append(soundChip);
  // the Admin button (online/adminlink.js): only for a signed-in admin (api/online/auth/me admin: true); a spectator who is not signed in
  // sees nothing and is never asked to sign in. It sits in the corner cluster beside the gear, never over the picture.
  import('../online/adminlink.js').then((m) => m.adminButton({ className: 'tv-tool', icon: icon('lock'), label: t('tv.admin'), fetch: opts.adminFetch }))
    .then((a) => { if (a && !T.destroyed) shell.insertBefore(a, gearBtn); }).catch(() => {});
  // a phone held upright: "Turn your phone sideways" over the broadcast (turnprompt.js), with the ways out that are in the shell (online/screens.js
  // "Back to playing", the Admin link when it shows). The feed and the renderers keep running under it: turning the phone shows the live picture
  const turnUp = promptable() ? turnPrompt({
    kind: 'tv',
    exits: () => ({ back: shell.querySelector('.ol-tv-back'), admin: (shell.querySelector('a[data-action="admin"]') || {}).href || null }),
    onChange: ({ rot }) => { if (rot !== turnRot) { turnRot = rot; resize(); } },
  }) : null;

  // ---------------------------------------------------------------- captions
  let capEl = null;
  function showCaption(line) {
    const old = capEl;
    if (old) leave(old, line ? 90 : 180);
    capEl = null;
    if (!line) return;
    const seat = line.seat === 'col' ? 'col' : 'pbp';
    const copy = h('p.tv-caption-copy'); copy.textContent = line.text;
    // the host's display name (the online service sends its voice's label from voices.json), else the seat
    const who = nameEl(line.name || t('tv.host.' + seat));
    capEl = h('div.tv-caption-line', { 'data-host': seat, style: colors(HOSTS[seat]) }, h('span.tv-speaker', who), copy);
    caption.append(capEl);
    requestAnimationFrame(() => {
      // the name on one line or two (tv.css .tv-speaker .tv-name), a size smaller until no word sticks out of the chip
      for (const sc of [1, 0.92, 0.84, 0.76, 0.68, 0.6]) { who.style.setProperty('--fit', String(sc)); const lh = parseFloat(getComputedStyle(who).lineHeight) || 20; if (who.scrollWidth <= who.clientWidth + 1 && who.scrollHeight <= lh * 2 + 2) break; }
      for (const sc of [1, 0.94, 0.88, 0.82]) { copy.style.setProperty('--fit', String(sc)); const lh = parseFloat(getComputedStyle(copy).lineHeight) || 30; if (copy.scrollHeight <= lh * 2 + 2) break; }
    });
  }

  // ---------------------------------------------------------------- toast
  let toastTimer = 0;
  function showToast(text) {
    clearTimeout(toastTimer);
    root.dataset.toast = '1';
    const body = h('div.tv-toast-body', icon('gfx'), h('span', text));
    toast.replaceChildren(body);
    toastTimer = setTimeout(() => { body.classList.add('is-leaving'); toastTimer = setTimeout(() => { toast.replaceChildren(); root.dataset.toast = '0'; }, 200); }, 2500);
  }

  // ---------------------------------------------------------------- graphics panel
  const fpsEl = h('span.tv-fps', { 'data-slow': '0' }, t('tv.fpsWaiting'));
  const gpuEl = h('p.tv-gpu');
  const lvlBtns = ['auto', ...TV_LEVELS].map((l) => h('button.tv-option', { type: 'button', 'data-level': l, 'aria-pressed': 'false', onclick: () => { setTvPref(l); } }));
  const resBtns = TV_RES.map((r2) => h('button.tv-option', { type: 'button', 'data-scale': r2 === 'auto' ? 'auto' : String(+r2 / 100), 'aria-pressed': 'false', onclick: () => setTvRes(r2) }, r2 === 'auto' ? t('tv.scale.auto') : r2 + '%'));
  const ultraNote = h('p.tv-setting-note', { id: 'tv-ultra-note' });
  panel.append(h('header.tv-panel-head', h('h2', { id: 'tv-graphics-title' }, t('tv.graphics')), fpsEl), gpuEl,
    h('section.tv-setting', h('h3', { id: 'tv-quality-label' }, t('tv.quality')), h('div.tv-options', { 'data-kind': 'quality', role: 'group', 'aria-labelledby': 'tv-quality-label' }, lvlBtns), ultraNote),
    h('section.tv-setting', h('h3', { id: 'tv-scale-label' }, t('tv.resolution')), h('div.tv-options', { 'data-kind': 'scale', role: 'group', 'aria-labelledby': 'tv-scale-label' }, resBtns)),
    h('p.tv-panel-note', t('tv.graphicsNote')));
  function paintPanel() {
    const g = tvGfx(), desk = isDesktop(), det = g.detected;
    const weak = det && (det.level === 'low' || det.level === 'basic');
    for (const b of lvlBtns) {
      const l = b.dataset.level;
      b.setAttribute('aria-pressed', String(g.pref === l));
      if (l === 'auto') b.replaceChildren(h('span', t('tv.level.auto')), h('small', t('tv.detected', { level: t('tv.level.' + g.level) })));
      else b.textContent = t('tv.level.' + l);
      if (l === 'ultra') { b.disabled = !desk || !!weak; b.setAttribute('aria-describedby', 'tv-ultra-note'); }
    }
    ultraNote.hidden = desk && !weak;
    ultraNote.textContent = !desk ? t('tv.ultraPhone') : weak ? t('tv.ultraWeakGpu') : t('tv.ultraRestricted');
    for (const b of resBtns) b.setAttribute('aria-pressed', String((b.dataset.scale === 'auto' ? 'auto' : String(Math.round(+b.dataset.scale * 100))) === g.res));
    gpuEl.textContent = det && det.gpu ? t('tv.gpu', { gpu: det.gpu }) : t('tv.gpuUnknown');
  }
  function openPanel(on) {
    if (on === !panel.hidden) return;
    gearBtn.setAttribute('aria-expanded', on ? 'true' : 'false');
    if (on) { paintPanel(); panel.classList.remove('is-leaving'); panel.hidden = false; }
    else { panel.classList.add('is-leaving'); setTimeout(() => { panel.hidden = true; panel.classList.remove('is-leaving'); }, 160); }
  }
  gearBtn.addEventListener('click', (e) => { e.stopPropagation(); openPanel(panel.hidden); });
  const onKey = (e) => { if (e.key === 'Escape' && !panel.hidden) { openPanel(false); gearBtn.focus(); } };
  const onDown = (e) => { if (!panel.hidden && !panel.contains(e.target) && !gearBtn.contains(e.target)) openPanel(false); };
  addEventListener('keydown', onKey); addEventListener('pointerdown', onDown, true);

  // ---------------------------------------------------------------- screens
  function screenKeyOf(s) {
    if (!s) return 'connecting';
    const mg = s.minigame && s.minigame.id;
    switch (s.phase) {
      case 'lobby': return 'lobby';
      case 'pick': return 'pick:' + s.round;
      case 'practice': case 'countdown': case 'playing': return mg ? 'game:' + mg + ':' + s.round : 'lobby';
      case 'roundResults': return s.lastResults ? 'results:' + s.round : 'lobby';
      case 'podium': case 'finished': case 'whiteElephant': return 'podium';
      default: return 'lobby';
    }
  }
  function build(key) {
    const kind = key.split(':')[0];
    if (kind === 'game') return buildGame(key.split(':')[1]);
    const scr = kind === 'connecting' ? connectingScreen(C) : kind === 'lobby' ? lobbyScreen(C) : kind === 'pick' ? pickScreen(C) : kind === 'results' ? resultsScreen(C) : podiumScreen(C);
    return { kind, el: scr.el, scr, update: () => scr.update(), frame() {}, destroy: () => scr.destroy() };
  }
  function buildGame(game) {
    const g = { kind: 'game', game, view: null, hud: null, el: null };
    const common = { stage, get gfx() { return gfx; }, avatarOf: (id) => { const p = C.byId(id); return p ? p.avatarId : null; }, slotOf: C.slot, paintOf: C.paint, nameOf: C.nameOf, onEvent: (e) => { if (g.hud) g.hud.onEvent(e); }, onLost: () => { console.warn('[tv] WebGL lost: rebuilding the view'); setTimeout(() => { if (g.view && !g.dead) g.view.setGfx(gfx); }, 1500); } };
    if (KART_GAMES.includes(game)) {
      g.hud = kartHud(C, game, { standings: () => (g.view ? g.view.standings() : []), get focus() { return g.view && g.view.focus; }, get pose() { return g.view && g.view.pose; }, get laps() { return g.view && g.view.laps; },
        get timeLeft() { return g.view ? g.view.timeLeft : -1; }, get alive() { return g.view ? g.view.alive : 0; }, map: () => (g.view ? g.view.map() : null) });
      g.el = g.hud.el;
      g.start = () => import(game === 'rally' ? './rallytv.js' : './poptv.js').then((m) => { if (T.destroyed || T.game !== g || g.dead) return; g.view = (game === 'rally' ? m.createRallyTv : m.createPopTv)(common); replay(g); });
    } else if (game === 'sizzle') {
      g.hud = sizzleWall(C);
      g.el = g.hud.el;
      g.start = () => import('./sizzletv.js').then((m) => { if (T.destroyed || T.game !== g || g.dead) return; g.view = m.createSizzleTv({ ...common, host: g.hud.host, makeCell: g.hud.makeCell }); g.hud.setView(g.view); replay(g); });
    } else {
      g.hud = scoreStage(C, game);
      g.el = g.hud.el;
      g.start = () => import('./othertv.js').then((m) => { if (T.destroyed || T.game !== g || g.dead) return; g.view = m.createOtherTv({ ...common, game, onView: () => g.hud.update() }); g.hud.setView(g.view); replay(g); });
    }
    g.update = () => g.hud.update();
    g.frame = (now) => g.hud.frame(now);
    g.destroy = () => { g.dead = true; if (g.view) g.view.destroy(); g.hud.destroy(); stage.replaceChildren(); };
    return g;
  }
  function replay(g) { const f = T.fullFrames.get(g.game); if (f) g.view.frame(f); }
  function render() {
    const key = screenKeyOf(T.s);
    const kind = key.split(':')[0];
    root.lang = getLang() === 'zh-TW' ? 'zh-Hant' : 'en';
    root.dataset.game = (T.s && T.s.minigame && T.s.minigame.id) || (T.s && T.s.lastResults && T.s.lastResults.minigameId) || root.dataset.game || 'rally';
    if (T.s && ['practice', 'countdown', 'playing'].includes(T.s.phase)) root.dataset.phase = T.s.phase; else delete root.dataset.phase;
    if (key !== T.screenKey) {
      const prevKind = T.screenKey.split(':')[0];
      T.screenKey = key;
      const next = build(key);
      const swap = () => {
        if (T.screen) { try { T.screen.destroy(); } catch (e) { console.error(e); } }
        T.screen = next; T.game = next.kind === 'game' ? next : null; T.screenAt = performance.now();
        root.dataset.screen = next.kind === 'results' ? 'results' : next.kind;
        if (next.kind === 'game') { hud.replaceChildren(next.el); screenEl.replaceChildren(); } else { screenEl.replaceChildren(next.el); hud.replaceChildren(); stage.replaceChildren(); }
        if (next.start) next.start().catch((e) => console.warn('[tv] game view', e));
        try { next.update(); } catch (e) { console.error(e); }
        fitAll(next.el);
        fps.reset();
      };
      const big = prevKind && prevKind !== 'connecting';
      if (big && !opts.noWipe) wipe(root, swap); else swap();
      return;
    }
    if (T.screen) { try { T.screen.update(); } catch (e) { console.error(e); } }
    paintShell();
  }

  // ---------------------------------------------------------------- the feed
  const feed = new TvFeed({
    url: opts.url, lang: getLang(),
    onLink: (s) => { T.link = s; paintShell(); if (!T.s) render(); },
    onSession: (s) => {
      if (!T.s || s.phase !== T.s.phase || s.round !== T.s.round) { T.phase = s.phase; T.phaseAt = performance.now(); }
      T.s = s; T.sAt = performance.now();
      render();
      if (audio) audio.state({ phase: s.phase, game: (s.minigame && s.minigame.id) || '', round: s.round, endsIn: typeof s.phaseEndsIn === 'number' ? s.phaseEndsIn : null });
    },
    onFrame: (p) => {
      const d = p.data;
      if (d && (d.trk != null || d.arena != null || Array.isArray(d.geo))) T.fullFrames.set(p.game, p);
      if (T.game && T.game.game === p.game && T.game.view) T.game.view.frame(p);
      if (audio && !p.practice && d && Array.isArray(d.ev)) audio.events(p.game, d.ev);
    },
    onStandings: (rows) => { T.standings = rows; },
    onRotation: (p) => { T.rotation = p.rows; },
    onViews: (p) => { if (T.game && T.game.game === p.game && T.game.view && T.game.view.views) T.game.view.views(p); },
    onEvent: (name) => { if (name === 'newGame' || name === 'roundStarting') T.fullFrames.clear(); },
    onSay: (line) => voice.say(line),
  });
  if (opts.feed === false) T.link = 'live';      // tests and recordings: frames come through ingest()
  else {
    // a session to start from while the socket opens (api/online/tv/state), then the socket
    fetch(tvApiUrl('api/online/tv/state'), { cache: 'no-store' }).then((r2) => (r2.ok ? r2.json() : null)).then((j) => { if (j && !T.s) feed.ingest(j.t ? j : { t: 'tv', s: j.session || j }); }).catch(() => {});
    feed.start();
  }

  // ---------------------------------------------------------------- the frame loop: the 3D picture, name tags, HUD, the fps monitor
  let raf = 0, last = 0, hudAt = 0, fpsAt = 0, frames = 0, fpsShown = 0;
  const tagCtx = tagCanvas.getContext('2d');
  const markerImgs = new Map();
  function markerImg(id) {
    const slot = C.slot(id), tag = C.tag(id), key = slot + '|' + tag;
    let m = markerImgs.get(id);
    if (m && m.key === key) return m.img;
    const svg = slotMarker(slot, 64, tag).querySelector('svg');
    svg.setAttribute('xmlns', 'http://www.w3.org/2000/svg'); svg.setAttribute('width', '64'); svg.setAttribute('height', '64');
    const im = new Image(); im.src = 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(svg.outerHTML);
    markerImgs.set(id, { key, img: im });
    return im;
  }
  function drawTags(view) {
    const W0 = tagCanvas.clientWidth, H0 = tagCanvas.clientHeight;
    const dpr = Math.min(2, devicePixelRatio || 1), W = Math.round(W0 * dpr), H = Math.round(H0 * dpr);
    if (tagCanvas.width !== W || tagCanvas.height !== H) { tagCanvas.width = W; tagCanvas.height = H; }
    tagCtx.setTransform(1, 0, 0, 1, 0, 0); tagCtx.clearRect(0, 0, W, H);
    if (!view || !view.tags) return;
    const u = parseFloat(root.style.getPropertyValue('--u')) || 1;
    const list = view.tags().slice().sort((a, b) => b.dist - a.dist).slice(-gfx.opts.tags);
    for (const tg of list) {
      const p = C.byId(tg.id); if (!p) continue;
      const x = tg.sx * W, y = tg.sy * H, own = tg.id === view.focus;
      const px = Math.max(12 * dpr, (own ? 30 : 26) * u * dpr * Math.max(0.6, tg.scale));
      const w = drawNameLabel(tagCtx, x + px * 0.65, y, p.name, C.slot(tg.id), px, own ? 1 : 0.92);
      const im = markerImg(tg.id), bs = px * 1.85;
      if (im.complete && im.naturalWidth) tagCtx.drawImage(im, x + px * 0.65 - w / 2 - bs * 0.62, y - px * 1.5 / 2 - bs / 2, bs, bs);
    }
  }
  function loop(now) {
    raf = requestAnimationFrame(loop);
    if (document.hidden) { last = 0; return; }
    const dt = last ? Math.min(0.1, (now - last) / 1000) : 0.016; last = now;
    const g = T.game;
    let drew = false;
    if (g && g.view && root.dataset.screen === 'game') {
      try { drew = g.view.render(now, dt); } catch (e) { console.error('[tv] render', e); }
      try { g.frame(now); } catch (e) { console.error(e); }
      drawTags(KART_GAMES.includes(g.game) ? g.view : null);
      if (drew || g.game === 'sizzle') { if (fps.feed(dt)) stepDownTv(); }
    }
    if (now - hudAt > 250) { hudAt = now; paintChip(); if (T.screen) { try { T.screen.update(); } catch (e) { console.error(e); } } }
    frames++;
    if (now - fpsAt > 500) { fpsShown = (frames * 1000) / (now - fpsAt || 1); frames = 0; fpsAt = now; if (!panel.hidden) { fpsEl.textContent = t('tv.fps', { fps: Math.round(fpsShown) }); fpsEl.dataset.slow = fpsShown < 40 ? '1' : '0'; } }
  }
  raf = requestAnimationFrame(loop);
  paintShell(); render();
  // the level: ?tvgfx=<level> (tests), else detected once for this browser and GPU (gfx.js)
  { const q = new URLSearchParams(location.search).get('tvgfx'); if (TV_LEVELS.includes(q) || q === 'auto') setTvPref(q); else setTimeout(() => detectTvGfx().catch((e) => console.warn('[tv] gpu detect', e)), 1200); }

  const handle = {
    root, feed, voice, C, audio,
    /** A frame or session as if from the socket (tests, recordings). */
    ingest: (m) => feed.ingest(m),
    get gfx() { return gfx; },
    get screen() { return root.dataset.screen; },
    get fps() { return fpsShown; },
    fpsMonitor: fps,
    /** The turn prompt is up (a phone held upright). */
    get turnPrompt() { return !!(turnUp && turnUp.shown); },
    stats: () => ({ screen: root.dataset.screen, key: T.screenKey, gfx: { level: gfx.level, res: gfx.res }, fps: +fpsShown.toFixed(1), link: T.link, game: T.game && T.game.view ? T.game.view.stats() : null }),
    exit() {
      T.destroyed = true; cancelAnimationFrame(raf); feed.close(); voice.destroy(); offGfx(); if (turnUp) turnUp.destroy();
      if (audio) { audio.stopAll(); audio.speaking(false); audio.setMuted(false); audio.setRole('phone'); }
      for (const k of ['pointerdown', 'keydown', 'touchend']) removeEventListener(k, unlockSound, { capture: true });
      removeEventListener('resize', resize); removeEventListener('keydown', onKey); removeEventListener('pointerdown', onDown, true);
      if (T.screen) T.screen.destroy();
      root.remove(); document.documentElement.classList.remove('tv-on'); active = null;
      if (globalThis.__peTv === handle) delete globalThis.__peTv;
    },
  };
  globalThis.__peTv = handle;
  return handle;
}
void setColors; void slotInfo; void fitText; void GAMES;
