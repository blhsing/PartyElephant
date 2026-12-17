// Party Elephant phone page: header, settings, lobby, waiting, controller (practice / countdown / playing),
// round results, podium, finished, internet-provider flow.
import { h, t, has, env, prefs, savePrefs, getLang, setLang, clamp } from './base.js';
import { btn, iconBtn, icon, avatarTile, avatarFull, slotMarker, slotInfo, sheet, confirmSheet, turnedScroll, turnedTaps, navGuard, toast, toyTitle, garland, pao, tag, ICONS } from './widgets.js';
import { S, send, changed, players, playerById, slotOf, tagOfSlot, ranking, isMe, setBusy, demoRunning, hooks, phaseSecondsLeft } from './store.js';
import { play, vibrate, applyVolumes, audioInfo, confetti, flash, loopSound, stopLoops, preloadSound } from './fx.js';
import { motion, requestMotion, probeMotion, calibrate, sensorsUsable } from './sensors.js';
import { createController, needsMotion } from './controllers.js';
import { orientUi } from './controlleroverlay.js';
import { openBrowserSheet, portalCard } from './screens-join.js';
import { makeDrive } from './rallyscreen.js';
import { makePop } from './popscreen.js';
import { makeGlide3D, glide3dWanted } from './glidescreen.js';
import { makeTrapdoorLand, landscapeView } from './trapdoorscreen.js';
import { makeBumper, bumperLandscapeOn } from './bumperscreen.js';
import { badgeImg } from './icons3d.js';
import { GRAPHICS, graphicsPref, setGraphicsPref, graphicsStatus, probeModels, RESOLUTIONS, resolutionPref, setResolutionPref } from './gpucaps.js';

import { noteGfxAdjust, myGfxHold, sendGfxReady, gfxReadyCard } from './gfxready.js';
import { pageVersion } from './pageversion.js';

/** The kart games: their badge is the Blender medallion (icons3d.js badge set). */
const KART_GAMES = new Set(['rally', 'pop']);

export const mgName = (mg) => (mg ? (getLang() === 'zh-TW' ? mg.nameZh : mg.nameEn) : '');
const scheme = (mg) => String((mg && mg.controls) || 'stick').toLowerCase();

// ---------------------------------------------------------------- header
/** The link's i18n key: online mode's one socket to the service reads "Online" instead of "Relay". */
const linkKey = () => 'conn.' + (S.online && S.link === 'relay' ? 'online' : S.link);
export function makeHeader(el) {
  let sig = '';
  const badge = () => {
    const k = S.link === 'direct' ? 'wifi' : S.link === 'relay' ? 'cloud' : S.link === 'offline' ? 'offline' : 'hourglass';
    return h('button.badge.' + S.link, {
      type: 'button', 'aria-label': t(linkKey()),
      onclick: () => toast(t(linkKey() + '.tip') + (S.conn && S.conn.rtt != null && S.link !== 'offline' ? ` (${S.conn.rtt} ms)` : '')),
    }, icon(k), h('span', t(linkKey())));
  };
  return {
    update() {
      const me = S.registered && S.you && !S.bye;
      const n = me ? slotOf(S.playerId) : 0;
      const quiet = !!S.bye || !!S.handoff || (!S.room && !env.dev && !S.online); // not trying to connect: no connection badge
      // online: an extra header control for this screen (the admin's Admin button on the online lobby; online/adminlink.js)
      const extraKey = S.online && hooks.headerExtraKey ? hooks.headerExtraKey() : '';
      const s = [me, n, me && tagOfSlot(n), me && S.you.name, me && S.you.avatarId, me && S.you.points, me && S.you.rank, S.link, S.phase, getLang(), me && S.you.isProvider, quiet, extraKey].join('|');
      if (s === sig) return;
      sig = s;
      const gear = iconBtn('gear', openSettings, t('settings.title'), 'gear');
      if (me) {
        const si = slotInfo(n);
        el.className = 'hdr me' + (extraKey ? ' ' + extraKey : '');
        el.style.setProperty('--slot', si.color);
        el.style.setProperty('--slot-text', si.textOn);
        document.documentElement.style.setProperty('--slot', si.color);
        document.documentElement.style.setProperty('--slot-deep', si.deep);
        document.documentElement.style.setProperty('--slot-light', si.light);
        el.replaceChildren(...[
          h('div.hdr-who', slotMarker(n, 34), avatarTile(S.you.avatarId, 46), h('div.hdr-name', h('b.name', S.you.name),
            h('span.hdr-sub', S.phase === 'lobby' ? t('hdr.lobby') : t('hdr.score', { pts: S.you.points || 0, rank: S.you.rank || '–' })))),
          badge(), extraKey && hooks.headerExtra ? hooks.headerExtra() : null, gear].filter(Boolean));
      } else {
        const b = quiet ? null : badge();
        el.className = 'hdr plain';
        el.replaceChildren(h('div.hdr-who', h('div.hdr-name', h('b.brand', t('app.title')))),
          btn({ icon: 'lang', label: getLang() === 'zh-TW' ? 'EN' : '中文', kind: 'cream', small: true, block: false, cls: 'langbtn', onclick: () => switchLang(getLang() === 'zh-TW' ? 'en' : 'zh-TW') }),
          ...[b, gear].filter(Boolean));
      }
    },
  };
}
export function switchLang(l) {
  setLang(l);
  send({ t: 'prefs', lang: l });
  S.langRev = (S.langRev || 0) + 1;
  changed();
}

// ---------------------------------------------------------------- settings sheet
function toggle(on, onchange, label) {
  const input = h('input', { type: 'checkbox', checked: !!on, 'aria-label': label, onchange: () => { play('tap', 0.6); vibrate('tap'); onchange(input.checked); } });
  if (env.isIOS) input.setAttribute('switch', '');
  return h('label.tgl', input, h('i'));
}
function slider(value, oninput, label) {
  const r = h('input.range', { type: 'range', min: 0, max: 100, step: 5, value: Math.round(value * 100), 'aria-label': label, oninput: () => { setFill(); oninput(r.value / 100); } });
  const setFill = () => r.style.setProperty('--v', r.value + '%');
  setFill();
  return r;
}
// ---------------------------------------------------------------- Graphics (gpucaps.js: Auto | High | Standard | Low | Basic = 'light')
const GFX_ICON = { high: 'star', standard: 'gfx', low: 'gfx', light: 'bolt' };
/** "Auto: High (benchmark 6 ms)" / "Your choice: Standard" for the current decision. */
export function graphicsLine(st = graphicsStatus()) {
  const level = t('gfx.level.' + st.level);
  if (st.pref === 'auto') return t('gfx.statusAuto', { level, why: t('gfx.why.' + st.why.k, st.why) });
  if (st.pref !== st.level) return t('gfx.statusUnavailable', { want: t('gfx.level.' + st.pref), level, why: t('gfx.why.' + st.why.k, st.why) });
  return t('gfx.statusManual', { level });
}
function graphicsRow(row) {
  const status = h('p.gfx-status');
  const desc = h('p.fine');
  const badge = h('span.gfx-badge');
  const segs = GRAPHICS.map((g) => h('button.seg', { type: 'button', 'data-g': g, onclick: () => {
    if (graphicsPref() === g) return;
    play('tap', 0.6); vibrate('tap');
    setGraphicsPref(g);            // the running 3D view rebuilds with it (rallyscreen / popscreen / sizzle3d listen)
    noteGfxAdjust();               // a kart game paused: the game now waits for my Ready (gfxready.js)
    paint();
    toast(t('gfx.applied', { level: t('gfx.level.' + graphicsStatus().level) }), 'good');
  } }, t('gfx.pref.' + g)));
  function paint() {
    const st = graphicsStatus();
    segs.forEach((b) => b.classList.toggle('on', b.dataset.g === st.pref));
    badge.className = 'gfx-badge ' + st.level;
    badge.replaceChildren(icon(GFX_ICON[st.level]), h('span', t('gfx.level.' + st.level)));
    status.textContent = graphicsLine(st);
    desc.textContent = t('gfx.desc.' + st.pref);
    // Auto before the benchmark has run: run it now (once per page) and show its answer
    if (st.pref === 'auto' && st.decision.pending) probeModels().then(() => { if (status.isConnected) paint(); }).catch(() => { });
  }
  paint();
  return row('gfx', t('gfx.title'), badge, [h('div.segs.gfx-segs', segs), status, desc]);
}

/** Resolution: Auto | Native | 75 % | 50 % of the screen's pixels (gpucaps.js renderDpr); applies at once. */
function resolutionRow(row) {
  const desc = h('p.fine');
  const segs = RESOLUTIONS.map((r) => h('button.seg', { type: 'button', 'data-r': r, onclick: () => {
    if (resolutionPref() === r) return;
    play('tap', 0.6); vibrate('tap');
    setResolutionPref(r);
    noteGfxAdjust();
    paint();
  } }, t('res.pref.' + r)));
  function paint() {
    const p = resolutionPref();
    segs.forEach((b) => b.classList.toggle('on', b.dataset.r === p));
    const d = window.devicePixelRatio || 1;
    desc.textContent = t('res.desc.' + p, { w: Math.round(screen.width * d), h: Math.round(screen.height * d) });
  }
  paint();
  return row('gfx', t('res.title'), null, [h('div.segs.gfx-segs', segs), desc]);
}

// ---------------------------------------------------------------- settings sheet (any screen, any time; pauses a running minigame)
let settingsOpen = null, settingsOpts = {}, settingsPauseEl = null, settingsReopening = false;
/** The sheet is open (app.js says so again after a reconnect). */
export const settingsIsOpen = () => !!(settingsOpen && !settingsOpen.closed);
/** The open sheet holds the game: my own PhoneSettings reason is in the state. */
const holdingGame = () => !!(S.st && S.st.paused && (S.st.pauseReasons || []).some((r) => r.reason === 'phoneSettings' && isMe(r.playerId)));
const mmss = (s) => `${Math.floor(Math.max(0, s) / 60)}:${String(Math.max(0, s) % 60).padStart(2, '0')}`;
/** The note at the top of the open sheet: "The game is paused for everyone while you are here · 0:42" + Back to the game. */
function paintSettingsPause() {
  const el = settingsPauseEl;
  if (!el || !el.isConnected) return;
  const gfx = myGfxHold();
  const mine = S.st && (S.st.pauseReasons || []).find((r) => r.reason === 'phoneSettings' && isMe(r.playerId));
  const s = sigOf(!!mine && holdingGame(), mine && mine.secondsLeft, gfx && gfx.secondsLeft, getLang());
  if (el.dataset.sig === s) return;
  el.dataset.sig = s;
  if (gfx) {
    // I changed the graphics during a kart game's pause: the game waits for my Ready (gfxready.js); I can close the
    // sheet first to look at the game with the new settings
    el.hidden = false;
    el.replaceChildren(icon('gfx'), h('div', h('b', t('gfxPause.sheetTitle')),
      h('span', t('gfxPause.auto', { time: mmss(gfx.secondsLeft ?? 0) }))),
    btn({ label: t('gfxPause.look'), icon: 'zoom', kind: 'cream', small: true, block: false, onclick: () => settingsOpen && settingsOpen.close() }),
    btn({ label: t('gfxPause.ready'), icon: 'check', kind: 'green', small: true, block: false, quiet: true, onclick: () => { if (settingsOpen) settingsOpen.close(); sendGfxReady(); } }));
    return;
  }
  el.hidden = !(mine && holdingGame());
  if (el.hidden) { el.replaceChildren(); return; }
  el.replaceChildren(icon('hourglass'), h('div', h('b', t('settings.pausedForAll')),
    h('span', t('settings.autoResume', { time: mmss(mine.secondsLeft ?? 0) }))),
  btn({ label: t('settings.backToGame'), icon: 'check', kind: 'green', small: true, block: false, onclick: () => settingsOpen && settingsOpen.close() }));
}
/**
 * Opens the settings sheet: Graphics, language, sound, vibration, plus `opts.extra` rows (the drive screens' controls) on top.
 * During the countdown or the run of a minigame the player takes part in, the server pauses the game for everyone while it is open
 * (`settings {open}`); elsewhere nothing waits.
 */
export function openSettings(opts = {}) {
  if (settingsOpen && !settingsOpen.closed) return;
  settingsOpts = opts || {};
  const seg = (l, label) => h('button.seg' + (getLang() === l ? '.on' : ''), { type: 'button', onclick: () => {
    play('tap', 0.6);
    // rebuilt in the new language without telling the server it closed (a closed sheet would resume the game for a moment)
    settingsReopening = true; settingsOpen.close(); settingsReopening = false;
    switchLang(l); setTimeout(() => openSettings(settingsOpts), 200);
  } }, label);
  const row = (ic, label, control, extra) => h('div.set-row', icon(ic), h('div.set-main', h('div.set-top', h('b', label), control), extra));
  settingsPauseEl = h('div.set-pause');
  settingsPauseEl.hidden = true;
  const extra = settingsOpts.extra && settingsOpts.extra.length ? [settingsOpts.extraTitle && h('h4.set-sub', settingsOpts.extraTitle), ...settingsOpts.extra, h('h4.set-sub', t('settings.general'))] : [];
  const rows = [
    ...extra,
    graphicsRow(row),
    resolutionRow(row),
    row('lang', t('settings.language'), h('div.segs', seg('zh-TW', '繁體中文'), seg('en', 'English'))),
    ...(S.online && hooks.settingsRows ? hooks.settingsRows(row, toggle, slider) : []), // online: Host voice, the signed-in account
    row('volume', t('settings.sfx'), toggle(prefs.sfxOn, (v) => { savePrefs({ sfxOn: v }); applyVolumes(); if (v) play('ready'); }, t('settings.sfx')),
      slider(prefs.sfxVol, (v) => { savePrefs({ sfxVol: v }); applyVolumes(); }, t('settings.sfxVol'))),
    (audioInfo.hasMusic || S.online) && row('music', t('settings.music'), toggle(prefs.musicOn, (v) => { savePrefs({ musicOn: v }); applyVolumes(); }, t('settings.music')),
      slider(prefs.musicVol, (v) => { savePrefs({ musicVol: v }); applyVolumes(); }, t('settings.musicVol'))),
    row('vibrate', t('settings.vibration'), toggle(prefs.vibration, (v) => {
      savePrefs({ vibration: v }); send({ t: 'prefs', vibration: v });
      if (v) { vibrate('go'); flash('#FFC93C', 0.8); }
      document.querySelectorAll('input.hx').forEach((x) => (v ? x.setAttribute('switch', '') : x.removeAttribute('switch')));
    }, t('settings.vibration')), h('p.fine', t(env.isIOS ? 'settings.vibrationIOS' : env.canVibrate ? 'settings.vibrationAndroid' : 'settings.vibrationNone'))),
  ];
  const info = h('div.set-info',
    S.room && h('span.ticket.mini', t('common.room'), ' ', h('b', S.room)),
    h('span.conn-line.' + S.link, icon(S.link === 'direct' ? 'wifi' : S.link === 'relay' ? 'cloud' : 'offline'), t(linkKey() + '.tip')));
  const canQuit = S.registered && S.you && !S.you.left && !S.bye;
  const wasOpen = settingsSent;
  settingsOpen = sheet([
    settingsPauseEl, rows, info,
    env.restricted && btn({ label: t('portal.cardBtn'), icon: 'share', kind: 'ice', small: true, onclick: () => { settingsOpen.close(); openBrowserSheet(); } }),
    S.registered && S.canEdit && !S.bye && btn({ label: t('lobby.edit'), icon: 'pencil', kind: 'cream', small: true, onclick: () => { settingsOpen.close(); S.editing = true; changed(); } }),
    canQuit && btn({
      label: t('settings.quit'), icon: 'door', kind: 'berry', small: true, onclick: async () => {
        settingsOpen.close();
        const lobby = S.phase === 'lobby';
        if (await confirmSheet({ title: t('quit.title'), text: t(lobby ? 'quit.textLobby' : 'quit.text'), yes: t('quit.yes'), no: t('quit.no'), kind: 'berry', icon: 'door', tab: 'red' })) send({ t: 'quit' });
      },
    }),
    pageVersion() && h('p.set-version', t('settings.version', { v: pageVersion() })), // which page this phone runs (a stale tab shows an old one)
  ], { title: t('settings.title'), tab: 'gold', cls: 'settings', onClose: () => {
    settingsPauseEl = null;
    if (!settingsReopening) tellSettings(false);
    changed();
  } });
  if (!wasOpen) tellSettings(true);
  paintSettingsPause();
  changed();
}
let settingsSent = false;
/** `settings {open}` to the server (also resent after a reconnect while the sheet is open, see app.js). */
export function tellSettings(open, force = false) {
  if (open === settingsSent && !force) return;
  settingsSent = open;
  if (S.welcomed && !S.bye) send({ t: 'settings', open });
}

// ---------------------------------------------------------------- shared pieces
/** Tiny robot corner badge for bot players (lists, podium, gallery). */
export const botMark = (p) => (p && p.isBot ? h('i.botmark', { title: 'Bot' }, icon('bot')) : null);
function botLabel(p) {
  const k = 'bot.skill.' + String(p.botSkill || '').toLowerCase();
  return h('em.bot', icon('bot'), p.botSkill && has(k) ? t('bot.label') + ' · ' + t(k) : t('bot.label'));
}
function rosterChip(p) {
  const n = slotOf(p.id);
  return h('div.rost' + (isMe(p.id) ? '.me' : '') + (!p.connected ? '.away' : '') + (p.left ? '.left' : ''), { style: { '--c': slotInfo(n).color } },
    h('span.rost-av', avatarTile(p.avatarId, 46), slotMarker(n, 24), botMark(p)),
    h('span.rost-name', h('b.name', p.name), isMe(p.id) ? h('em', t('common.you')) : p.isBot ? botLabel(p) : !p.connected ? h('em.off', t('common.away')) : p.isProvider ? h('em.net', t('common.provider')) : null));
}
function rosette(rank, size = '') {
  const cls = rank === 1 ? 'gold' : rank === 2 ? 'silver' : rank === 3 ? 'bronze' : 'plain';
  return h('span.rosette.' + cls + (size ? '.' + size : ''), rank > 0 ? String(rank) : '–');
}
/** Ranking list. deltaOf(player) → points gained this round (number) or null. */
export function rankList(deltaOf) {
  return h('ol.rank', ranking().map((p, i) => h('li.rk' + (isMe(p.id) ? '.me' : '') + (p.left ? '.left' : ''), { style: { '--i': String(Math.min(i, 14)), '--c': slotInfo(slotOf(p.id)).color } },
    rosette(p.rank), h('span.rost-av', avatarTile(p.avatarId, 38), slotMarker(slotOf(p.id), 20), botMark(p)), h('span.rk-name', h('b.name', p.name), p.left && h('em', t('common.left')), p.late && !p.left && h('em', t('common.late'))),
    deltaOf && deltaOf(p) != null && h('span.rk-delta', '+' + deltaOf(p)), h('span.rk-pts', String(p.points || 0)))));
}
function roundLabel() { return S.st && S.st.rounds ? t('common.round', { n: S.st.round || 1, of: S.st.rounds }) : ''; }
const sigOf = (...a) => JSON.stringify(a);

// ---------------------------------------------------------------- lobby
export function lobbyScreen() {
  const count = h('span.count');
  const roster = h('div.roster');
  const provider = h('div');
  let sig = '';
  const el = h('div.screen.lobby', garland(),
    h('div.scroll',
      h('section.giftbox.card.waitcard', h('div.tab.gold', t('lobby.title')), pao('bob'), h('div', h('p.lead', t('lobby.text')), h('p.sub', icon('tv'), t('lobby.watchTv')))),
      provider,
      env.restricted && portalCard(),
      h('div.sec-head', h('h3', t('lobby.players')), count),
      roster,
      h('div.bar-space')),
    h('div.bottombar', btn({ label: t('lobby.edit'), icon: 'pencil', kind: 'cream', onclick: () => { S.editing = true; changed(); } })));
  return {
    el,
    update() {
      // human players first, then the bots (each in join order), like the TV lobby
      const list = players().filter((p) => !p.left || p.connected).sort((a, b) => (a.isBot ? 1 : 0) - (b.isBot ? 1 : 0));
      const s = sigOf(list.map((p) => [p.id, p.name, p.avatarId, p.connected, p.isProvider]), S.playerId, getLang());
      if (s === sig) return;
      sig = s;
      count.textContent = t('lobby.count', { n: list.length });
      roster.replaceChildren(...list.map(rosterChip));
      provider.replaceChildren(...(S.you && S.you.isProvider ? [h('div.card.notice.net', icon('cloud'), h('div', h('b', t('uplink.youAre')), h('p', t('uplink.youAreText'))))] : []));
    },
  };
}

// ---------------------------------------------------------------- waiting (late joiner, or sitting this minigame out)
export function waitScreen() {
  const now = h('p.sub');
  const list = h('div');
  const tab = h('div.tab.ice');
  const lead = h('p.lead');
  const editBtn = btn({ label: t('lobby.edit'), icon: 'pencil', kind: 'cream', onclick: () => { S.editing = true; changed(); } });
  let sig = '';
  const el = h('div.screen.wait', garland(),
    h('div.scroll',
      h('section.giftbox.card.waitcard', tab, pao('bob'), h('div', lead, now)),
      h('div.sec-head', h('h3', t('common.ranking'))),
      list, h('div.bar-space')),
    h('div.bottombar', editBtn));
  return {
    el,
    update() {
      const mg = S.st && S.st.minigame;
      const s = sigOf(ranking().map((p) => [p.id, p.points, p.rank, p.left, p.name, p.avatarId]), mg && mg.id, S.st && S.st.round, S.canEdit, demoRunning(), S.phase);
      if (s === sig) return;
      sig = s;
      const demo = demoRunning(); // every other player is a bot: the game is playing itself
      tab.textContent = t(demo ? 'wait.demoTitle' : 'wait.title');
      lead.textContent = t(demo ? 'wait.demoText' : 'wait.text');
      now.replaceChildren(icon('tv'), mg ? t('wait.now', { game: mgName(mg), round: roundLabel() }) : t('lobby.watchTv'));
      list.replaceChildren(rankList());
      editBtn.parentElement.hidden = !S.canEdit;
    },
  };
}

// ---------------------------------------------------------------- rules / motion sheet (practice)
function pictogram(sc) {
  const kind = sc === 'panflick' ? 'pan' : sc === 'tilt' || sc === 'drive' ? 'tilt' : sc === 'stickdash' ? 'dash' : 'stick';
  const el = h('div.picto.' + kind);
  el.innerHTML = kind === 'pan' || kind === 'tilt'
    ? `<div class="picto-phone">${ICONS.phone}</div><i class="picto-arrow a1"></i><i class="picto-arrow a2"></i>`
    : `<div class="picto-pad"><i></i></div>${kind === 'dash' ? `<div class="picto-dash">${ICONS.bolt}</div>` : ''}`;
  return el;
}
/** Glide Academy: Tilt | Stick cards with a small looping animation of each (PLAN §4 "Glide Academy controls"). */
function glideChoice(onPick) {
  const art = (m) => m === 'stick' ? h('div.gc-art', h('div.picto-pad', h('i')))
    : h('div.gc-art', h('div.gc-phone', { html: ICONS.phone }));
  const card = (m) => h('button.glide-card.' + m, { type: 'button', 'data-m': m, onclick: () => { if (prefs.glideCtl !== m) { savePrefs({ glideCtl: m }); play('tap', 0.6); vibrate('tap'); } onPick(m); } },
    art(m), h('b', t('glide.ctl' + m[0].toUpperCase() + m.slice(1))), h('span', t('glide.ctl' + m[0].toUpperCase() + m.slice(1) + 'Desc')));
  const el = h('div.glide-choice', h('p.gc-q', t('glide.choose')), h('div.gc-row', card('tilt'), card('stick')));
  const refresh = () => el.querySelectorAll('.glide-card').forEach((c) => c.classList.toggle('on', c.dataset.m === (prefs.glideCtl === 'stick' ? 'stick' : 'tilt')));
  refresh();
  return { el, refresh };
}
export function openRules(mg, onDone) {
  const sc = scheme(mg);
  const wantsMotion = () => needsMotion(sc) && !(glide && prefs.glideCtl === 'stick'); // Glide's Stick needs no sensors
  const glide = sc === 'tilt';
  const status = h('div.motion-status');
  let stage = 'read';
  const primary = btn({ label: '', kind: 'green', onclick: step });
  const skip = btn({ label: t('motion.useTouch'), kind: 'cream', small: true, onclick: () => { stage = 'done'; s.close(); } });
  const choice = glide ? glideChoice(() => { choice.refresh(); paint(); }) : null;
  function paint() {
    status.hidden = false;
    if (!wantsMotion()) { stage = 'read'; primary.setLabel(t('rules.gotIt')); skip.hidden = true; status.hidden = true; return; }
    const st = motion.status;
    status.className = 'motion-status ' + st;
    if (st === 'granted' && sensorsUsable()) {
      stage = 'calibrate';
      status.replaceChildren(icon('check'), h('span', t('motion.on') + ' ' + t(sc === 'panflick' ? 'motion.holdPan' : sc === 'drive' ? 'motion.holdSteer' : 'motion.holdFlat')));
      primary.setLabel(t(sc === 'drive' ? 'rules.gotIt' : 'motion.calibrate'));   // the drive screens need no calibration: level is straight ahead
      skip.hidden = true;
    } else if (st === 'unknown') {
      stage = 'ask';
      status.replaceChildren(icon('phone'), h('span', t('motion.need')));
      primary.setLabel(t('motion.enable'));
      skip.setLabel(t(glide ? 'glide.useStick' : 'motion.useTouch'));
      skip.hidden = false;
    } else {
      stage = 'touch';
      status.replaceChildren(icon('hand'), h('span', t(st === 'denied' ? 'motion.denied' : 'motion.none') + ' ' + t(sc === 'panflick' ? 'motion.touchPan' : sc === 'drive' ? 'rally.calibrate.touch' : glide ? 'glide.touchStick' : 'motion.touchTilt'),
        env.restricted && h('button.linkbtn', { type: 'button', onclick: () => { s.close(); openBrowserSheet(); } }, t('portal.cardBtn'))));
      primary.setLabel(t('rules.gotIt'));
      skip.hidden = true;
    }
  }
  async function step() {
    if (stage === 'ask') {
      primary.setDisabled(true);
      setBusy(true, 15000); // the iOS permission prompt covers the page for a moment
      await requestMotion();
      setBusy(false);
      primary.setDisabled(false);
      if (motion.status === 'granted') calibrate();
      paint();
      return;
    }
    if (stage === 'calibrate') { calibrate(); play('ready', 0.8); }
    stage = 'done';
    s.close();
  }
  const s = sheet([
    // the head row stays at the top of the scrolling sheet: badge, title, the main button (turn on motion / got it: always in view,
    // left of the tilting-phone pictogram) and the pictogram
    h('div.rules-head', KART_GAMES.has(mg.id) && badgeImg(mg.id, 56, 'rules-badge'), toyTitle(mgName(mg)), h('div.rules-cta', primary), pictogram(sc)),
    h('p.rules-text', t(mg.rulesKey || `mg.${mg.id}.rules`)),
    h('div.howto', h('b', t('rules.controls')), h('p', t(`mg.${mg.id}.controls`))),
    choice && choice.el,
    status, skip,
  ].filter(Boolean), { title: t('rules.title'), tab: 'green', cls: 'rules', onClose: () => { stage = 'closed'; savePrefs({ seenRules: { ...prefs.seenRules, [mg.id]: true } }); onDone && onDone(); } });
  paint();
  return s;
}

// ---------------------------------------------------------------- Sizzle Cube sound (PLAN §4: from the phone, not the TV)
// fb.level = cook of the face on the pan (0 raw … 1 done … 2 burnt; null in the air / lost / done / out).
// cooking → sizzle, loud and bright when raw, easing down toward done; flipNow below 1.2 → quiet sizzle (flip_cue has
// played); from 1.2 → crackle, harsher toward 2; anything else → fade out. Without `level` (older server): cooking →
// sizzle, flipNow → crackle. Silent while the game is paused.
const lerp = (a, b, k) => a + (b - a) * clamp(k, 0, 1);
function sizzleSound(fb) {
  const st = fb.state || '';
  const lv = typeof fb.level === 'number' ? fb.level : null;
  let sz = 0, szB = 1, bn = 0, bnB = 1;
  if (S.st && S.st.paused) { /* silent */ }
  else if (st === 'cooking') { const k = lv == null ? 0.3 : lv; sz = lerp(1, 0.35, k); szB = lerp(1, 0.35, k); }
  else if (st === 'flipNow') {
    if (lv != null && lv < 1.2) { sz = 0.25; szB = 0.3; }
    else { const k = lv == null ? 0.3 : (lv - 1.2) / 0.8; bn = lerp(0.6, 1, k); bnB = lerp(0.6, 1, k); }
  }
  loopSound('sizzle_loop', sz, szB);
  loopSound('sizzle_burn', bn, bnB);
}

// ---------------------------------------------------------------- controller screen
const HINT_STATES = { airborne: 'orange', flipNow: 'gold', hit: 'red', out: 'grey', lost: 'red', won: 'gold', done: 'gold', countdown: 'orange' };
export function playScreen() {
  const mg = S.st.minigame;
  const sc = scheme(mg);
  if (sc === 'drive') return mg.id === 'pop' ? makePop(mg, { openRules, openSettings }) : makeDrive(mg, { openRules, openSettings });   // Jingle Rally: its own landscape screen
  if (mg.id === 'glide' && glide3dWanted()) return makeGlide3D(mg, { openRules, openSettings });   // online: the TV's Glide screen on the phone, landscape
  if (landscapeView(mg.id)) return makeTrapdoorLand(mg, { openRules, openSettings });   // online: the TV's Trapdoor screen in landscape with the overlay controls
  // Bumper Bash in online play: the TV's rink redrawn in landscape under the overlay controls (bumperscreen.js); the party keeps the portrait pad
  if (mg.id === 'bumper' && bumperLandscapeOn()) return makeBumper(mg, { openRules, openSettings, mgName });
  const ctl = createController(sc, mg.id);
  if (mg.id === 'sizzle') { preloadSound('sizzle_loop'); preloadSound('sizzle_burn'); }
  const hint = h('div.hintline');
  const phaseTag = h('span.phase-tag');
  const readyCount = h('span.ready-count');
  const count = h('div.countdown');
  const over = h('div.overlay-state');
  const readyBtn = btn({ label: '', kind: 'cream', cls: 'ready', quiet: true, onclick: () => { const r = !(S.you && S.you.ready); send({ t: 'ready', ready: r }); play(r ? 'ready' : 'tap', 0.8); vibrate('tap'); } });
  const rulesBtn = btn({ icon: 'book', label: t('rules.short'), kind: 'cream', small: true, block: false, onclick: () => { rules = openRules(mg); } });
  const bottom = h('div.play-bottom', rulesBtn, h('div.ready-wrap', readyBtn, readyCount));
  // iOS only grants motion access inside a tap: when the rules sheet never asked (joined mid-game, sheet dismissed), offer the tap here
  const motionBtn = btn({ icon: 'phone', label: t('motion.enable'), kind: 'gold', small: true, block: false, cls: 'motionbtn', onclick: async () => { await requestMotion(); if (motion.status === 'granted') calibrate(); changed(); } });
  motionBtn.hidden = true;
  // landscape only (the header is hidden there): the settings gear at the end of the top bar
  const gear = iconBtn('gear', () => openSettings(), t('settings.title'), 'play-gear');
  const head = h('div.play-head',
    h('div.play-top', KART_GAMES.has(mg.id) ? badgeImg(mg.id, 44, 'mg-badge3d') : h('span.mg-badge.' + mg.id, icon({ sizzle: 'flame', glide: 'glider', trapdoor: 'trapdoor', bumper: 'bumper' }[mg.id] || 'star')),
      h('div.mg-title', h('b', mgName(mg)), h('span', roundLabel())), phaseTag),
    hint, gear);
  // Sizzle Cube is played like a pan held upright: in a landscape browser it asks for the phone upright (app.css), never a landscape layout
  const upright = sc === 'panflick' && h('div.upright-card', h('div.upright-phone', icon('phone')), h('b', t('ctl.turnUpright')));
  const root = h('div.play-root', { 'data-scheme': sc }, head, motionBtn, ctl.el, bottom, count, over, upright);
  const el = h('div.screen.play.ctl-screen', { 'data-scheme': sc }, root);
  // the stick and tilt games in landscape: the browser's own, or a phone held sideways with the orientation locked (the UI turns
  // from gravity as the drive screens do); an upright phone keeps the portrait layout
  const tilting = () => sc === 'tilt' && ctl.mode === 'tilt';   // Glide's tilt steers: no turning under it (only on Re-centre / calibrate)
  const orient = ctl.setLandscape ? orientUi(root, { canTurn: () => !tilting(), onChange: (land) => { if (land !== ctl.landscape()) ctl.setLandscape(land); } }) : null;
  const prevCalibrate = motion.onCalibrate;
  if (orient) motion.onCalibrate = () => { if (prevCalibrate) prevCalibrate(); orient.repick(); };
  if (orient && !needsMotion(sc)) probeMotion();   // Android: the sensors tell a phone held sideways (no prompt; iOS asks only in motion games)
  let rules = null, lastPhase = '', lastCount = null, lastState = '', lastHint = '', goTimer = null, lastReady = null;

  // Rules sheet: once per minigame id; motion games also whenever the sensors still need the player's tap (iOS asks
  // on every page load) so the permission request always happens inside a tap handler.
  const autoRules = async () => {
    const key = mg.id + ':' + S.st.round;
    if (S.rulesShownFor === key) return;
    S.rulesShownFor = key;
    if (needsMotion(sc)) await probeMotion(); // Android/desktop: learn whether sensors deliver events (no prompt)
    if (destroyed || S.phase !== 'practice') return;
    const motionGame = needsMotion(sc) && !(sc === 'tilt' && prefs.glideCtl === 'stick');
    if (!prefs.seenRules[mg.id] || (motionGame && motion.status === 'unknown')) rules = openRules(mg);
  };
  let destroyed = false;

  return {
    el, ctl,
    onFb(fb) {
      ctl.feedback(fb);
      if (mg.id === 'sizzle') sizzleSound(fb);
      const st = fb.state || '';
      if (st !== lastState) {
        el.dataset.state = st;
        const playing = S.phase === 'playing';
        if (st === 'flipNow') { play('flip_cue'); flash('#FFC93C', 1); }
        else if (st === 'hit') { play('hit'); flash('#F2364B', 1); }
        else if (st === 'lost') { play('error', 0.8); flash('#F2364B', 0.8); }
        else if ((st === 'out' || st === 'respawn') && lastState && lastState !== 'spectate') { play('out'); flash('#F2364B', 1); }
        else if (st === 'won' || st === 'done') { play('ready'); flash('#FFC93C', 1); if (playing) confetti(30); }
        lastState = st;
        const big = playing && (st === 'out' || st === 'spectate') ? 'out' : playing && (st === 'won' || st === 'done') ? 'won' : '';
        over.className = 'overlay-state ' + big;
        over.replaceChildren(...(big === 'out' ? [icon('puff', 'puffic'), h('b', t('play.out')), h('span', icon('tv'), t('play.watchTv'))]
          : big === 'won' ? [icon('star'), h('b', t(st === 'done' ? 'play.done' : 'play.won')), h('span', icon('tv'), t('play.watchTv'))] : []));
      }
      const key = fb.hint || '';
      if (key !== lastHint || st !== hint.dataset.st) {
        lastHint = key; hint.dataset.st = st;
        hint.textContent = key ? t(key) : '';
        hint.className = 'hintline ' + (HINT_STATES[st] || '');
      }
    },
    update() {
      motionBtn.hidden = !(env.needsMotionTap && needsMotion(sc) && !(sc === 'tilt' && prefs.glideCtl === 'stick') && motion.status === 'unknown');
      if (mg.id === 'sizzle') sizzleSound(S.fb || {});
      const phase = S.phase;
      if (phase !== lastPhase) {
        el.dataset.phase = phase;
        phaseTag.textContent = t('play.phase.' + phase);
        phaseTag.className = 'phase-tag ' + phase;
        bottom.hidden = phase !== 'practice';
        if (phase === 'practice') autoRules();
        if (phase !== 'practice' && rules) { rules.close(); rules = null; }
        if (phase === 'playing' && lastPhase === 'countdown') {
          count.className = 'countdown go show'; count.textContent = t('play.go');
          play('go'); flash('#27B36A', 1);
          clearTimeout(goTimer); goTimer = setTimeout(() => { count.className = 'countdown'; }, 900);
        }
        lastPhase = phase;
        this.onFb(S.fb || {});
      }
      if (phase === 'countdown') {
        const n = S.st.phaseEndsIn;
        if (n !== lastCount && n != null) {
          lastCount = n;
          count.className = 'countdown show'; count.textContent = String(Math.max(1, n));
          void count.offsetWidth; count.classList.add('punch');
          play('tap', 0.9);
        }
      } else if (phase === 'practice') { lastCount = null; if (!count.classList.contains('go')) count.className = 'countdown'; }
      const ready = !!(S.you && S.you.ready);
      if (ready !== lastReady || !readyBtn.dataset.l || readyBtn.dataset.l !== getLang()) {
        lastReady = ready; readyBtn.dataset.l = getLang();
        readyBtn.classList.toggle('green', ready); readyBtn.classList.toggle('cream', !ready);
        readyBtn.replaceChildren(...[readyBtn.querySelector('input.hx'), icon(ready ? 'check' : 'hourglass'),
          h('span.lbl-wrap', h('span.lbl', t(ready ? 'play.ready' : 'play.notReady')), h('span.sub', t(ready ? 'play.readySub' : 'play.notReadySub')))].filter(Boolean));
      }
      const part = players().filter((p) => p.playing && !p.left);
      readyCount.textContent = t('play.readyCount', { n: part.filter((p) => p.ready).length, of: part.length });
    },
    /** The landscape turn (tests). */
    orient,
    destroy() {
      destroyed = true; ctl.destroy(); clearTimeout(goTimer);
      if (orient) { orient.destroy(); motion.onCalibrate = prevCalibrate; }
      if (rules) rules.close();
      if (mg.id === 'sizzle') stopLoops();
    },
  };
}

// ---------------------------------------------------------------- round results
export function resultsScreen() {
  const res = S.st.lastResults || { placements: [] };
  const mine = res.placements.find((p) => isMe(p.playerId));
  const deltas = new Map(res.placements.map((p) => [p.playerId, p.points]));
  const next = h('p.next');
  const list = h('div');
  const mgInfo = S.st.minigame;
  const top = mine
    ? h('section.giftbox.card.resultcard' + (mine.place === 1 ? '.win' : ''), h('div.tab.' + (mine.place === 1 ? 'gold' : 'red'), t('results.yours')),
      rosette(mine.place, 'big'), h('div.result-main', h('b.plus', '+' + mine.points), h('span', t('results.points', { n: mine.points })),
        h('span.sub', t(mine.place === 1 ? 'results.first' : 'results.place', { n: mine.place }))))
    : h('section.giftbox.card.resultcard', h('div.tab.ice', t('results.yours')), icon('hourglass', 'bigic'), h('div.result-main', h('span', t('results.satOut'))));
  const el = h('div.screen.results', garland(),
    h('div.scroll', h('div.sec-head.center', h('h2.title', roundLabel()), mgInfo && h('span.count', mgName(mgInfo))), top,
      h('div.sec-head', h('h3', t('common.ranking'))), list, next, h('div.bar-space')));
  if (mine && mine.place === 1) { confetti(40); play('ready'); }
  let sig = '';
  return {
    el,
    update() {
      const n = phaseSecondsLeft(); // counted down on the phone (the server does not resend the state every second here)
      next.textContent = S.st.lastRound ? t('results.final') : n != null ? t('results.next', { n }) : '';
      const s = sigOf(ranking().map((p) => [p.id, p.points, p.rank, p.left]));
      if (s !== sig) { sig = s; list.replaceChildren(rankList((p) => (deltas.has(p.id) ? deltas.get(p.id) : null))); }
    },
  };
}

// ---------------------------------------------------------------- podium
function podiumBlock(r, top) {
  const el = h('div.podium');
  [1, 0, 2].forEach((i) => {
    const p = top[i];
    if (!p) { el.append(h('div.pod.empty')); return; }
    el.append(h('div.pod.p' + (i + 1) + (isMe(p.id) ? '.me' : ''),
      i === 0 && h('span.crown', icon('crown')),
      avatarFull(p.avatarId), tag([slotMarker(slotOf(p.id), 24), p.isBot && icon('bot', 'tagbot'), h('b.name', p.name)]), h('div.step', h('b', String(i + 1)), h('span', t('common.points', { n: p.points || 0 })))));
  });
  void r;
  return el;
}
export function podiumScreen(finished) {
  const r = ranking();
  const top = r.filter((p) => p.rank >= 1).slice(0, 3);
  const me = S.you;
  const mineTop = me && me.rank >= 1 && me.rank <= 3;
  const extra = h('div');
  const el = h('div.screen.podiumscreen' + (finished ? '.finished' : ''), garland(),
    h('div.scroll',
      h('div.sec-head.center', h('h2.title.big', toyTitle(t(finished ? 'final.title' : 'podium.title')))),
      podiumBlock(r, top),
      me && h('section.card.yourrank' + (mineTop ? '.top' : ''), rosette(me.rank, 'big'), h('div', h('b', t(mineTop ? 'podium.youTop' : 'podium.you', { n: me.rank })), h('span', t('common.points', { n: me.points || 0 })))),
      extra,
      h('div.sec-head', h('h3', t('common.ranking'))), rankList(),
      h('p.next', icon('tv'), t(finished ? 'final.thanks' : 'podium.watchTv')), h('div.bar-space')));
  confetti(mineTop ? 60 : 30);
  if (mineTop) { play('ready'); vibrate('win'); flash('#FFC93C', 1); }
  return { el, extra, update() { } };
}

// ---------------------------------------------------------------- internet provider (hotspot credentials)
let uplinkSheet = null;
export function openUplink() {
  if (uplinkSheet && !uplinkSheet.closed) return;
  const os = env.isIOS ? 'ios' : 'android';
  const ssid = h('input.text-input', { type: 'text', value: prefs.hotspotSsid || '', placeholder: t('uplink.ssidPh'), autocomplete: 'off', autocapitalize: 'off', spellcheck: false, 'aria-label': t('uplink.ssid') });
  const pw = h('input.text-input', { type: 'text', placeholder: t('uplink.passwordPh'), autocomplete: 'off', autocapitalize: 'off', spellcheck: false, 'aria-label': t('uplink.password') });
  const err = h('p.field-msg.taken');
  const steps = (prefix, n) => h('ol.steps', Array.from({ length: n }, (_, i) => h('li', h('b.stepno', String(i + 1)), h('span', t(`${prefix}.step${i + 1}`)))));
  const sendBtn = btn({
    label: t('uplink.send'), kind: 'green', onclick: () => {
      const s = ssid.value.trim(), p = pw.value;
      const bytes = new TextEncoder().encode(s).length;
      const pwOk = /^[\x20-\x7E]{8,63}$/.test(p) || /^[0-9a-fA-F]{64}$/.test(p);
      const e = !s ? 'net.err.ssidEmpty' : bytes > 32 ? 'net.err.ssidTooLong' : (p.length < 8 || p.length > 64) ? 'net.err.passwordLength' : !pwOk ? 'net.err.passwordChars' : null;
      if (e) { err.textContent = t(e); play('error', 0.7); return; }
      savePrefs({ hotspotSsid: s });
      send({ t: 'uplink', ssid: s, password: p });
      S.uplinkAsked = false;
      body.replaceChildren(h('div.sheet-icon', icon('cloud')), h('p.sheet-text', t('uplink.sentText')), steps('uplink.leave', 3),
        h('p.fine', t('uplink.sentFine')), btn({ label: t('common.ok'), kind: 'green', onclick: () => uplinkSheet.close() }));
    },
  });
  uplinkSheet = sheet([
    h('p.sheet-text', t('uplink.text')),
    steps('uplink.' + os, 3),
    h('label.field', h('span', t('uplink.ssid')), ssid),
    h('label.field', h('span', t('uplink.password')), pw),
    err, sendBtn, h('p.fine', t('uplink.fine')),
  ], { title: t('uplink.title'), tab: 'ice', cls: 'uplink' });
  const body = uplinkSheet.body;
  play('your_turn'); vibrate('yourTurn');
}

// ---------------------------------------------------------------- overlays: pause, reconnecting
export function makeOverlays(pauseEl, linkEl) {
  let sig = '', lsig = '';
  // a tall card on a short landscape screen scrolls inside its veil (app.css .veil), also when the veil is turned with the UI
  turnedScroll(pauseEl); turnedScroll(linkEl); turnedTaps(pauseEl); turnedTaps(linkEl); navGuard();
  return {
    update() {
      const st = S.st;
      const paused = !!(st && (st.paused || st.resumeIn != null)) && S.registered && !S.bye && S.welcomed;
      const reasonsAll = (st && st.pauseReasons) || [];
      const adjusting = (r) => r.reason === 'phoneSettings' || r.reason === 'graphicsAdjust';
      // my own open settings sheet is what holds the game: the sheet says so itself (no veil under it)
      const onlyMine = paused && st.resumeIn == null && settingsIsOpen() && reasonsAll.length > 0 && reasonsAll.every((r) => adjusting(r) && isMe(r.playerId));
      // I changed the graphics during a kart game's pause and closed the sheet: the frozen game shows through, with Ready on it
      const gfx = paused && st.resumeIn == null && !settingsIsOpen() ? myGfxHold() : null;
      const s = sigOf(paused, onlyMine, reasonsAll, st && st.resumeIn, getLang(), settingsIsOpen(), !!gfx);
      if (s !== sig) {
        sig = s;
        pauseEl.hidden = !paused || onlyMine;
        pauseEl.classList.toggle('gfx', !!gfx);
        if (gfx) {
          // built once per hold (and language); the seconds update in place so it does not pop in again every second
          const card = pauseEl.firstChild;
          if (card && card.update && card.dataset.lang === getLang()) card.update(gfx);
          else {
            const c = gfxReadyCard(gfx, { onChange: () => openSettings(settingsOpts) });
            c.dataset.lang = getLang();
            pauseEl.replaceChildren(c);
          }
        }
        else if (paused && !onlyMine) {
          const resume = st.resumeIn;
          const others = reasonsAll.filter((r) => !(adjusting(r) && isMe(r.playerId)));
          const settingsOnly = others.length > 0 && others.every(adjusting);
          const gfxOnly = settingsOnly && others.every((r) => r.reason === 'graphicsAdjust');
          const skippable = others.some((r) => r.reason === 'phoneSettings' && r.canSkip) && !settingsIsOpen();
          const skipBtn = skippable && btn({ label: t('pause.skipWait'), icon: 'bolt', kind: 'gold', small: true, block: false, onclick: () => { send({ t: 'skipWait' }); play('tap', 0.8); vibrate('tap'); } });
          let body;
          if (resume != null) body = [pao('bob'), h('b.pause-count', String(resume)), h('span.pause-title', t('pause.resuming'))];
          else if (settingsOnly) {
            // "Waiting for Ada, adjusting settings…": the player's avatar, the time until the game goes on by itself, and "Don't wait"
            const ps = others.map((r) => playerById(r.playerId)).filter(Boolean);
            const left = Math.min(...others.map((r) => r.secondsLeft ?? 60));
            body = [
              h('div.pause-avs', ps.slice(0, 4).map((p) => h('span.rost-av', { style: { '--c': slotInfo(slotOf(p.id)).color } }, avatarTile(p.avatarId, ps.length > 1 ? 74 : 104), slotMarker(slotOf(p.id), 28)))),
              h('span.pause-title', ps.length === 1 ? t('pause.waitingFor', { name: ps[0].name }) : t('pause.waitingForN', { n: ps.length })),
              // graphics: "…to finish adjusting their graphics", and no skipping (they press Ready, or a minute passes)
              h('p.pause-sub', icon(gfxOnly ? 'gfx' : 'gear'), t(gfxOnly ? (ps.length === 1 ? 'pause.adjustingGfx' : 'pause.adjustingGfxN') : ps.length === 1 ? 'pause.adjusting' : 'pause.adjustingN')),
              h('p.pause-time', t('pause.autoResume', { time: mmss(left) })),
              skipBtn || h('p.fine', t(gfxOnly ? 'pause.gfxWaitReady' : 'pause.skipLater')),
            ];
          } else {
            const reasons = others.slice(0, 3).map((r) => {
              const p = r.playerId != null ? playerById(r.playerId) : null;
              return h('li', icon(r.reason === 'phoneDisconnected' ? 'offline' : r.reason === 'phoneHidden' ? 'phone' : r.reason === 'hostUnfocused' ? 'tv' : r.reason === 'phoneSettings' ? 'gear' : r.reason === 'graphicsAdjust' ? 'gfx' : 'hourglass'),
                t('pause.' + r.reason, { name: p ? p.name : '' }).replace(/\s+/g, ' ').trim());
            });
            body = [pao('bob'), h('span.pause-title', toyTitle(t('pause.title'))), h('ul.pause-why', reasons), skipBtn || h('p.fine', t('pause.wait'))];
          }
          pauseEl.replaceChildren(h('div.pause-card' + (settingsOnly && resume == null ? '.settings' : ''), body));
          if (resume != null) play('tap', 0.8);
        }
      }
      paintSettingsPause();
      const down = S.welcomed && !S.bye && !S.handoff && S.link !== 'direct' && S.link !== 'relay';
      const l = sigOf(down, S.link, S.linkDetail.reason, getLang());
      if (l !== lsig) {
        lsig = l;
        linkEl.hidden = !down;
        if (down) {
          const r = S.linkDetail.reason;
          linkEl.replaceChildren(h('div.link-card', h('div.dots', h('i'), h('i'), h('i')),
            h('b', t(S.link === 'offline' ? 'conn.lost' : 'conn.reconnecting')),
            h('span', S.link === 'offline' ? t('conn.offline.' + (['noHost', 'hostLeft', 'busy', 'full', 'badRoom', 'serviceDown', 'refused'].includes(r) ? r : 'network')) : t('conn.reconnectingText')),
            btn({ label: t('conn.retry'), kind: 'cream', small: true, block: false, onclick: () => S.conn && S.conn.reconnect() })));
        }
      }
    },
  };
}
export { clamp };
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('screens-game.js'); // boot status line (index.html)
