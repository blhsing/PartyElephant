// Party Elephant phone page: bootstrap, message routing, screen router, input loop, visibility reporting.
import { connect } from './net/connection.js';
import { lagSim } from './lagsim.js';
import { h, t, env, prefs, savePrefs, loadI18n, getLang, setLang, setNameRules } from './base.js';
import { loadAvatars, toast, watchNames } from './widgets.js';
import { S, send, changed, onChange, inMinigame, isMe, hooks, phaseSecondsLeft } from './store.js';
import { play, haptic, flash, keepAwake, stopVibration, unlockAudio } from './fx.js';
import { initPhotos, onPhotoChunk, onPhotoAck, resetPhotoTransfers } from './photos.js';
import { joinScreen, roomScreen, connectScreen, handoffScreen, byeScreen, openBrowserSheet, tmcScreen, setHelloBuilder } from './screens-join.js';
import { makeHeader, makeOverlays, lobbyScreen, waitScreen, playScreen, resultsScreen, podiumScreen, openUplink, rankList, settingsIsOpen, tellSettings } from './screens-game.js';
import { weScreen, giftGrid } from './screens-we.js';
import { kartPickScreen } from './pickscreen.js';
import { keepModelsFor } from './modelcache.js';
// Party Elephant Online (no room code and the online service answers): js/online/. Laptop mode never calls into it.
import { initOnline, onlineGate, onlineScreenKey, onlineConnectOptions, onlineHello, onlineMessage, onlineLinkState } from './online/online.js';
import { signinScreen, olobbyScreen, opodiumScreen, tvScreen } from './online/screens.js';
import { startPageVersionCheck, checkPageVersion, paint as paintUpdate } from './pageversion.js';

const $ = (id) => document.getElementById(id);
/** The boot status line (index.html's classic script; absent in tests): stage(key, detail), fail(msg, where), done(). */
const bootStatus = (fn, ...args) => { const b = globalThis.__peBoot; if (b && typeof b[fn] === 'function') try { b[fn](...args); } catch { } };
bootStatus('mod', 'app.js');
let header, overlays, cur = null, curKey = '';

// ---------------------------------------------------------------- screens
function finishedScreen() {
  const scr = podiumScreen(true);
  let sig = '';
  scr.update = () => {
    const w = S.we;
    const s = w ? JSON.stringify((w.gifts || []).map((g) => [g.giftId, g.ownerId, g.photoVersion])) : '';
    if (s === sig) return;
    sig = s;
    scr.extra.replaceChildren(...(w && (w.gifts || []).length ? [h('div.sec-head', h('h3', t('we.gallery'))), giftGrid(w, false)] : []));
  };
  return scr;
}
const SCREENS = {
  room: roomScreen, connect: connectScreen, tmc: tmcScreen, handoff: handoffScreen, bye: byeScreen, join: joinScreen, lobby: lobbyScreen,
  wait: waitScreen, play: playScreen, results: resultsScreen, pick: kartPickScreen, podium: () => podiumScreen(false), we: weScreen, finished: finishedScreen,
  signin: signinScreen, olobby: olobbyScreen, opodium: opodiumScreen, tv: tvScreen,
};
function pickScreen() {
  if (S.online) {
    if (S.bye || S.handoff) return gameScreen();
    return onlineGate() || onlineScreenKey(gameScreen());
  }
  return gameScreen();
}
function gameScreen() {
  if (!S.room && !env.dev && !S.online) return 'room';
  if (S.handoff) return 'handoff';
  if (S.bye) return 'bye';
  if (S.tmcNeeded && !S.welcomed) return 'tmc'; // TMC mode: sign in before joining (tmcsignin.js)
  if (!S.welcomed) return 'connect';
  if (!S.registered || (S.editing && S.canEdit)) return 'join:' + (S.registered ? 'edit' : 'new');
  if (S.you && S.you.left && S.phase !== 'finished') return 'bye';
  switch (S.phase) {
    case 'lobby': return 'lobby';
    case 'pick': // kart pick before a kart game's practice (pickscreen.js); a player sitting the round out waits
      return S.st && S.st.playing && S.st.minigame ? 'pick:' + S.st.minigame.id + ':' + S.st.round : 'wait';
    case 'practice': case 'countdown': case 'playing':
      return S.st && S.st.playing && S.st.minigame ? 'play:' + S.st.minigame.id + ':' + S.st.round : 'wait';
    case 'roundResults': return S.st && S.st.lastResults ? 'results:' + S.st.round : 'wait';
    case 'podium': return 'podium';
    case 'whiteElephant': return 'we';
    case 'finished': return 'finished';
    default: return 'lobby';
  }
}
function render() {
  if (S.editing && !S.canEdit) S.editing = false;
  const key = pickScreen() + '|' + getLang() + '|' + (S.langRev || 0);
  if (key !== curKey) {
    if (cur && cur.destroy) { try { cur.destroy(); } catch (e) { console.error(e); } }
    curKey = key;
    // the kart game's loaded models stay through its practice, race and rounds (and their result screens); they go once the phone is in
    // another minigame or out of the game (modelcache.js)
    const mgId = S.st && S.st.minigame && S.st.minigame.id;
    keepModelsFor((mgId === 'rally' || mgId === 'pop') && ['pick', 'practice', 'countdown', 'playing', 'roundResults'].includes(S.phase) ? mgId : null);
    const name = key.split(/[:|]/)[0];
    cur = SCREENS[name]();
    cur.name = name;
    const host = $('screen');
    host.replaceChildren(cur.el);
    host.dataset.screen = name;
    document.body.dataset.screen = name;
    if (name !== 'play') stopVibration();
    if (S.online && hooks.screenMounted) hooks.screenMounted(cur); // the hosts' caption slot of this screen (online/screens.js)
  }
  try { cur.update(); } catch (e) { console.error(e); }
  header.update();
  overlays.update();
  paintUpdate(); // the "new version, tap to reload" pill (pageversion.js) waits outside a round
  keepAwake(S.registered && !S.bye && (inMinigame() || S.phase === 'pick' || (S.phase === 'whiteElephant' && S.we && S.we.turn !== 'done')));
}

// ---------------------------------------------------------------- messages
function applyState(m) {
  const prevPhase = S.phase;
  if (m.you) S.you = m.you;
  if (typeof m.registered === 'boolean') S.registered = m.registered;
  if (typeof m.canEdit === 'boolean') S.canEdit = m.canEdit;
  if (m.taken) S.taken = m.taken;
  if (m.phase) S.phase = m.phase;
  if (m.room && !S.room) S.room = m.room;
  if (S.registered && S.you && S.you.name && S.you.avatarId && (prefs.name !== S.you.name || prefs.avatarId !== S.you.avatarId)) savePrefs({ name: S.you.name, avatarId: S.you.avatarId });
  if (S.phase !== prevPhase) {
    if (!inMinigame()) S.fb = {};
    if (S.phase !== 'whiteElephant' && S.phase !== 'finished') S.we = null;
    if (S.phase === 'lobby') S.rulesShownFor = null;
  }
}
function onWe(view) {
  const prev = S.we;
  S.we = view;
  if (!prev || S.playerId == null) return;
  // my gift changed hands → the "stolen from you" moment
  for (const g of prev.gifts || []) {
    if (!isMe(g.ownerId)) continue;
    const now = (view.gifts || []).find((x) => x.giftId === g.giftId);
    if (now && now.ownerId !== g.ownerId) {
      S.stolenMoment = { by: now.ownerId, number: g.number };
      play('steal'); flash('#8A5CF6', 1);
    }
  }
  const mineNow = isMe(view.currentPlayerId) && view.turn === 'choosing';
  const mineBefore = isMe(prev.currentPlayerId) && prev.turn === 'choosing';
  if (mineNow && !mineBefore) { play('your_turn'); flash('#FFC93C', 1); }
  if (view.turn === 'jumpWindow' && prev.turn !== 'jumpWindow' && (view.jumpEligible || []).includes(S.playerId)) play('your_turn', 0.7);
  if (view.turn === 'done' && prev.turn !== 'done') play('ready');
  if (view.turn === 'bonusDraw' && prev.turn !== 'bonusDraw') {
    if (isMe(view.bonusWinnerId)) { play('win'); flash('#FFC93C', 1); haptic('yourTurn'); }
    else play('your_turn', 0.7);
  }
}
function onMessage(m) {
  if (S.online && onlineMessage(m)) return; // say (host voice + caption); welcome is also seen there, then handled below
  switch (m.t) {
    case 'welcome':
      bootStatus('done');
      S.welcomed = true; S.playerId = m.playerId; S.bye = null;
      S.tmcNeeded = false; S.tmc = !!m.tmc; // TMC mode: the name is the AD name (no name box)
      if (settingsIsOpen()) tellSettings(true, true); // a new connection: the open settings sheet says so again (the server cleared it on the drop)
      setNameRules(m.nameBudget, m.nameUnits);
      applyState(m);
      if (S.claiming != null) { if (m.registered) toast(t('claim.done'), 'good'); S.claiming = null; }
      // a setName / setAvatar reject comes right before its welcome: keep that error on screen
      if (m.registered && Date.now() - (S.rejectAt || 0) > 1000) { S.nameError = null; S.avatarError = false; }
      break;
    case 'state':
      S.st = m; S.stAt = performance.now(); shownLeft = phaseSecondsLeft();
      applyState(m);
      break;
    case 'reject':
      S.rejectAt = Date.now();
      if (m.reason === 'nameTaken') { S.nameError = 'taken'; play('error'); }
      else if (m.reason === 'nameTooLong') { S.nameError = 'tooLong'; play('error'); }
      else if (m.reason === 'avatarTaken') { S.avatarError = true; play('error'); }
      else if (m.reason === 'kicked' || m.reason === 'full') { S.bye = m.reason; S.conn.close(); }
      else if (m.reason === 'locked') { S.editing = false; toast(t('toast.locked')); }
      else if (m.reason === 'invalid' && m.detail === 'claim') { S.claiming = null; toast(t('claim.failed')); play('error'); }
      else if (m.reason === 'invalid' && m.detail === 'name') S.nameError = 'invalid';
      break;
    case 'sz': // Sizzle Cube: this player's own pan, ~20–30/s, straight to the 3D view (no re-render)
      if (cur && cur.ctl && cur.ctl.view) cur.ctl.view(m);
      return;
    case 'view': // Jingle Rally / Pop: this player's own kart and the nearest karts; Glide (online): the whole scene; 12-30/s, straight to the view
      if (S.online && hooks.view) hooks.view(m);   // online: the scene's events → the game audio's effects
      if (cur && cur.ctl && cur.ctl.driveView) { S.fullView = null; cur.ctl.driveView(m); }
      else if (m.trk != null || m.arena != null || m.ro != null || m.ids != null || m.r0 != null) S.fullView = m;  // the full first message (Rally: trk, Pop: arena, Glide: ro, Trapdoor: ids, Bumper: r0) can beat the screen (page reload mid-race): keep it for the screen
      return;
    case 'fb': {
      if (env.dev && globalThis.__peFreezeFb && !m.test) break; // dev screenshots: hold an injected cue
      const { haptic: hname, strength } = m;
      if (m.state !== undefined || m.progress !== undefined || m.lives !== undefined || m.hint !== undefined || m.level !== undefined || m.detail !== undefined || !hname) {
        S.fb = { state: m.state, progress: m.progress, lives: m.lives, hint: m.hint, level: m.level, detail: m.detail };
        if (cur && cur.onFb) cur.onFb(S.fb);
      }
      if (hname) { onHaptic(hname, strength); if (S.online && hooks.haptic) hooks.haptic(hname, strength); }
      return; // no re-render: cues go straight to the controller
    }
    case 'we': onWe(m.view); break;
    case 'photo': onPhotoChunk(m); return;
    case 'photoAck': onPhotoAck(m); return;
    case 'photoReq': S.photoReq = { ...m, at: Date.now() }; if (!isMe(m.forPlayerId) || m.retake) toast(t(m.retake ? 'we.retakeToast' : 'we.photoToast')); break;
    case 'weJump':
      S.jumpResult = { ok: !!m.ok, reason: m.reason };
      if (m.ok) { play('ready'); flash('#FFC93C', 1); } else { play('error'); toast(t('we.jump.' + (m.reason || 'taken'))); }
      break;
    case 'toast': toast(t(m.key, m.args || {})); break;
    case 'uplinkReq': S.uplinkAsked = true; openUplink(); break;
    // ---- TMC mode (docs/TMC_LAPTOP_MODE.md): never sent by a laptop with TMC sign-in off
    case 'tmcNeeded':
      bootStatus('done');
      if (m.expired && prefs.tmcAuth) savePrefs({ tmcAuth: null });
      S.tmcNeeded = true; S.tmcExpired = !!m.expired; S.welcomed = false;
      break;
    case 'tmcSignin': if (S.tmcPending) { const r = S.tmcPending; S.tmcPending = null; r(m); } return;
    case 'tmcOff': S.tmcNeeded = false; if (S.tmcPending) { const r = S.tmcPending; S.tmcPending = null; r({ ok: false, error: 'off' }); } break; // the laptop lets this phone in as before
    case 'bye':
      // Stop here: reconnecting would say hello again, which rejoins a quitter / steals the player back from the other tab.
      S.bye = m.reason || 'quit'; S.editing = false; S.conn.close();
      break;
    default: return;
  }
  changed();
}
// The phase clock (store.js phaseLeft): the server does not resend `state` every second in every timed phase, so the page
// re-renders itself whenever the whole seconds shown change (round results "next round in", the podium, the kart pick, …).
let shownLeft = null;
setInterval(() => {
  const n = phaseSecondsLeft();
  if (n === shownLeft) return;
  shownLeft = n;
  changed();
}, 200);
function onHaptic(name, strength) {
  // `cooking` repeats every 0.4 s: buzz only (no glow); everything else also glows (the iPhone substitute).
  haptic(name, strength);
  if (name === 'yourTurn' || name === 'yourChance') play('your_turn', 0.9);
  else if (name === 'win') play('ready');
  else if (name === 'bump' && (strength ?? 1) > 0.5) play('hit', 0.5);
  else if (name === 'tick') play('tap', 0.8);
  else if (name === 'shoved') play('hit', 0.6);
  // Trapdoor Twirl: the shove victim gets `bump` — shake the controller
  if (name === 'shoved' || (name === 'bump' && S.st && S.st.minigame && S.st.minigame.id === 'trapdoor')) { const c = document.querySelector('.ctl'); if (c) { c.classList.remove('shoved'); void c.offsetWidth; c.classList.add('shoved'); setTimeout(() => c.classList.remove('shoved'), 450); } }
}

// ---------------------------------------------------------------- connection
function hello() {
  const m = { t: 'hello', playerKey: prefs.playerKey, lang: getLang(), client: env.client, ua: env.ua.slice(0, 300), vibration: !!prefs.vibration };
  const cp = env.qs.get('cp');
  if (cp) m.cp = cp;
  if (prefs.tmcAuth && !S.online) m.auth = prefs.tmcAuth; // TMC mode: the laptop's sign-in token (ignored by a laptop with TMC sign-in off)
  return S.online ? onlineHello(m) : m;
}
function start() {
  setHelloBuilder(hello);
  S.conn = connect(S.online ? 'ONLINE' : S.room || 'DEV', {
    hello,
    onMessage: LAG ? LAG.inbound(onMessage) : onMessage,
    onState: (state, detail) => {
      const was = S.link;
      S.link = state; S.linkDetail = detail || {};
      if (S.online) onlineLinkState(state, S.linkDetail);
      if ((state === 'direct' || state === 'relay') && was !== state) { visSent = null; reportVisibility(); if (was === 'offline' || was === 'connecting') checkPageVersion(); }
      if (state === 'offline' || state === 'connecting') resetPhotoTransfers();
      changed();
    },
  }, S.online ? onlineConnectOptions() : env.dev ? { dev: true } : {});
  initPhotos(send);
}

// ---------------------------------------------------------------- input loop (≤ 60 packets/s while a minigame runs)
let seq = 0, lastSent = 0, lastPacket = '', flickHold = 0, flickValue = 0;
// ?lag=250&jitter=60: simulated round trip and jitter (lagsim.js), to feel the own-avatar prediction on a fast link
const LAG = lagSim(env.qs);
function inputLoop(now) {
  requestAnimationFrame(inputLoop);
  if (!cur || cur.name !== 'play' || !cur.ctl) return;
  if (now - lastSent < 15.5) return;
  const c = cur.ctl.sample(); // also animates the controller (pan tilt, glider marker)
  if (S.st && S.st.paused) return;
  if (S.link !== 'direct' && S.link !== 'relay') return;
  // repeat a flick over a few packets: input packets may be dropped (fh: false = the controller repeats it itself, Sizzle's numbered flicks)
  if (c.f > 0 && c.fh !== false) { flickValue = c.f; flickHold = 4; }
  const f = c.fh === false ? c.f : flickHold > 0 ? flickValue : 0;
  const r = (v) => Math.round(v * 1000) / 1000;
  const body = `${r(c.sx)},${r(c.sy)},${c.b},${r(c.tx)},${r(c.ty)},${f}`;
  // Only an UNCHANGED packet may be skipped (idle keep-alive, 15/s). A changed one — a stick release, a small tilt
  // change — always goes out on this frame, and counts as sent only if the transport took it; a refused packet is
  // offered again on the next frame instead of waiting for the keep-alive.
  const differs = body !== lastPacket;
  if (!differs && flickHold <= 0 && now - lastSent < 66) return;
  const pkt = { t: 'in', sx: r(c.sx), sy: r(c.sy), b: c.b, tx: r(c.tx), ty: r(c.ty), f, seq: ++seq };
  // Glide online: what the screen drew (the server judges the own glider's hits on it); not part of the change test above
  if (cur.ctl.report) try { const rp = cur.ctl.report(); if (rp) Object.assign(pkt, rp); } catch (e) { console.error(e); }
  const sent = LAG ? LAG.send((p) => S.conn.sendInput(p), pkt) : S.conn.sendInput(pkt);
  if (env.dev) { const log = (globalThis.__peIn = globalThis.__peIn || []); log.push({ at: Math.round(now), sx: r(c.sx), sy: r(c.sy), tx: r(c.tx), ty: r(c.ty), b: c.b, sent: !!sent }); if (log.length > 400) log.shift(); }
  if (!sent) return;
  // own-avatar prediction (Glide, Trapdoor, Bumper online views; Sizzle's own pan): the screen's avatar runs on exactly the packets the server gets
  if (cur.ctl.onSent) try { cur.ctl.onSent(pkt.seq, pkt, now); } catch (e) { console.error(e); }
  if (flickHold > 0) flickHold--;
  lastPacket = body; lastSent = now;
}

// ---------------------------------------------------------------- visibility → `vis`
let visSent = null, blurTimer = null;
function reportVisibility() {
  const visible = document.visibilityState === 'visible';
  if (!visible && Date.now() < S.busyUntil) return; // system camera / permission prompt: not "away"
  if (visible === visSent || !S.welcomed) return;
  visSent = visible;
  send({ t: 'vis', visible });
}
document.addEventListener('visibilitychange', () => { clearTimeout(blurTimer); reportVisibility(); });
addEventListener('pagehide', () => { if (S.welcomed && visSent !== false && Date.now() >= S.busyUntil) { visSent = false; send({ t: 'vis', visible: false }); } });
addEventListener('pageshow', reportVisibility);
// Focus loss without hiding (notification shade, app switcher peek): report only if it lasts.
addEventListener('blur', () => {
  clearTimeout(blurTimer);
  blurTimer = setTimeout(() => {
    if (!document.hasFocus() && Date.now() >= S.busyUntil && S.welcomed && visSent !== false && !env.dev) { visSent = false; send({ t: 'vis', visible: false }); }
  }, 2500);
});
addEventListener('focus', () => { clearTimeout(blurTimer); S.busyUntil = 0; reportVisibility(); });

// ---------------------------------------------------------------- root scroll pin (Android sign-in popup)
// Android's Wi-Fi sign-in popup (CaptivePortalLogin) puts its WebView inside a native SwipeRefreshLayout, which takes
// over ANY downward finger drag whenever the WebView says its page is scrolled to the top (canScrollVertically(-1)).
// This page never scrolls its root (lists scroll inside `.scroll`), so the WebView always looks "at the top": the
// popup ate every drag-down (an avatar list scrolled down could not be scrolled back up) and cancelled every touch
// that drifted downward (pointercancel: the stick snapped back to the centre while still held). Fix: the root is 2px
// taller than the viewport (css `html.pin-root`), stays `overflow: hidden` (the user cannot scroll it) and is kept
// scrolled to 1px, so the WebView always reports "can scroll up" and the refresh layout never intercepts. Harmless
// in a normal browser; iOS is left alone.
function pinRootScroll() {
  if (env.isIOS) return;
  document.documentElement.classList.add('pin-root');
  const typing = () => { const a = document.activeElement; return !!a && a.matches('input,textarea'); };
  const pin = () => {
    // never 0 (the popup would take drags again); otherwise exactly 1, except while the keyboard may have shifted the page
    if (scrollY < 0.5 || (!typing() && Math.abs(scrollY - 1) > 0.5)) scrollTo(0, 1);
  };
  pin();
  addEventListener('scroll', pin, { passive: true });
  addEventListener('resize', pin);
  if (globalThis.visualViewport) visualViewport.addEventListener('resize', pin);
  document.addEventListener('focusout', () => setTimeout(pin, 50));
  addEventListener('pageshow', pin);
}

// ---------------------------------------------------------------- boot
async function boot() {
  bootStatus('stage', 'boot');
  // Party Elephant Online: ?tv=1, or a desktop browser in online mode (no room, the online service answers), opens the browser TV view
  // instead of the phone controller (tv/entry.js). A laptop room (?room=) and the dev server never do.
  if (!S.room && !env.dev || env.qs.get('tv') === '1') {
    const { tvWanted, openTv } = await import('./tv/entry.js');
    if (await tvWanted(location, { dev: env.dev })) { bootStatus('done'); await openTv(); return; }
  }
  header = makeHeader($('hdr'));
  overlays = makeOverlays($('pause'), $('link'));
  // without a room code, ask whether this is the online game (api/online/config, ≤ 4 s); with one, laptop mode as always
  const [, , online] = await Promise.all([loadI18n(), loadAvatars(), S.room ? false : initOnline({ start }).catch((e) => { console.warn('online', e); return false; })]);
  if (!S.room && !env.dev && !online) bootStatus('stage', 'room'); // waits for the player: no timeout
  if (online) bootStatus('done');
  watchNames();
  if (!prefs.lang) setLang(getLang());
  document.title = t('app.title');
  onChange(render);
  render();
  if (!online && (S.room || env.dev)) start();
  requestAnimationFrame(inputLoop);
  // iOS: stop double-tap zoom and rubber-band scrolling while a controller is on screen
  document.addEventListener('touchmove', (e) => { if (document.body.dataset.screen === 'play' && !e.target.closest('.sheet, .veil')) e.preventDefault(); }, { passive: false });
  document.addEventListener('gesturestart', (e) => e.preventDefault());
  document.addEventListener('contextmenu', (e) => { if (!e.target.closest('input,textarea,.sel')) e.preventDefault(); });
  addEventListener('pointerdown', unlockAudio, { once: true });
  $('boot').remove();
  // iPhone sign-in sheet cannot hold a WebSocket ("can't connect to the Wi-Fi network"): offer the move to Safari right away
  if (env.popup && env.isIOS && !env.dev) setTimeout(() => { if (!S.handoff) openBrowserSheet(); }, 900);
  pinRootScroll();
  // a long-open page offers a reload when a newer page is deployed (never by itself, and not while this phone plays a round)
  startPageVersionCheck({ busy: () => inMinigame() && !!(S.st && S.st.playing) });
  // full or light 3D models for this phone (gpucaps.js): the GPU benchmark runs once while the player joins, its result is kept
  setTimeout(() => { import('./gpucaps.js').then((m) => m.probeModels()).catch((e) => console.warn('models probe', e)); }, 1500);
}
boot().catch((e) => {
  console.error(e);
  const m = e && e.stack ? /([\w.\/-]+\.m?js):(\d+):(\d+)/.exec(String(e.stack)) : null;
  bootStatus('fail', (e && e.message) || String(e), m ? m[1].replace(/^.*\/play\//, '') + ':' + m[2] + ':' + m[3] : '');
  const b = $('boot'); if (b) b.textContent = getLang() === 'zh-TW' ? '無法啟動，請重新整理。' : 'Could not start. Please reload.'; });
void rankList;
// test hook (dev server only): lets an automated browser inspect and poke the page
if (env.dev) globalThis.__pe = { S, send, changed, onMessage };
