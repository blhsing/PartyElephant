// Party Elephant Online: the phone page's online mode (docs/ONLINE_SERVICE_PLAN.md items 3, 5–7; docs/ONLINE_CONTRACT.md).
//
// Online mode = no `?room=` and api/online/config answers (api.js detectOnline). Then, instead of the laptop's relay:
//   - desktop browsers (no touch, or a non-mobile user agent) and `?tv=1` open the TV broadcast view (js/tv/, see enterTvView);
//   - with TMC sign-in (config.tmcAuth) the sign-in screen comes first (screens.js), the real name replaces the name box, and the
//     player's prefs come from the service (prefs.js);
//   - the phone connects to online/ws (net/connection.js `online`), sending the auth token in hello and as the `auth=` query;
//   - lobby and wait become the online lobby (rotation strip, "you'll join at the next minigame", the rotation's ranking, the
//     "Watch the TV view" switch), the podium becomes the rotation podium; there is no White Elephant;
//   - the hosts speak: `say` → voice.js (its own audio channel, muteable in the settings), with a caption;
//   - the TV's music and effects play on the phone too (gameaudio.js, the phone mix; music and effects volume in the settings), ducked
//     under the host voice: in the landscape games the phone is the player's only screen.
// The service (src/PartyElephant.Online): `welcome` adds {online, tmc:{employeeId, name}, prefs}, `state` adds `perpetual` (rotation, idle,
// minigames, standings), a hello without a sign-in gets reject{invalid, auth}, `watch {on}` turns this socket into a TV feed ({t:'tv'}
// frames, handed to the TV view) and back (the service replays the hello: the player returns at the next minigame).
// Laptop mode (`?room=`) never runs any of it: app.js calls initOnline only without a room code, and it returns false unless the service
// answers.
import { env, prefs, savePrefs } from '../base.js';
import { S, hooks, changed, onChange, send, avatarTaken } from '../store.js';
import { detectOnline, wantsTvView, whoAmI, signIn, signOut, speechUrl } from './api.js';
import { startPrefs, presetPick, notePref, flushPrefs, adoptPrefs } from './prefs.js';
import { enableVoice, onSay, unlockVoice, setVoiceMuted, setVoiceVolume, voiceVolume, stopVoice, onVoiceActivity } from './voice.js';
import { enableGameAudio } from './gameaudio.js';
import { settingsRows, syncCaptionSlot } from './screens.js';
import { setAdminAccess, hasAdminAccess, onAdminChange, adminHeaderButton } from './adminlink.js';

export const O = {
  config: null,
  auth: null,            // { employeeId, name, token }
  tv: false,             // the TV view instead of the controller: a desktop, or a phone that chose to watch before joining
  tvByChoice: false,     // …that phone (it gets "Back to sign-in" / "Back to playing")
  watching: false,       // a joined phone's "Watch the TV view" switch is on (the socket is a TV feed now)
  started: false,        // the phone socket was opened
  autoJoined: false,
  start: null,           // app.js start()
  feed: new Set(),       // extra listeners for the socket's {t:'tv'} frames while watching
  tvHandle: null,        // the open TV view (js/tv/tv.js enterTvView handle), set by screens.js tvScreen
  pending: [],           // TV frames that came before the view was up
};
const TOKEN_KEY = 'onlineAuth';  // in the page's prefs (localStorage): { employeeId, name, token } for the WebSocket fallback
export const SIGNIN_DWELL_MS = 850;  // the sign-in screen shows "Signed in as …" this long before it moves on
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

/** Boot (app.js, only without a room code). Resolves true in online mode, after the first screen is known. */
export async function initOnline({ start, detect = detectOnline } = {}) {
  const config = await detect();
  if (!config) return false;
  O.config = config;
  O.start = start;
  S.online = true;
  if (typeof document !== 'undefined' && document.body) document.body.classList.add('online');
  enableVoice(speechUrl, config.voice);
  startGameAudio();
  hooks.settingsRows = settingsRows;
  hooks.signOut = doSignOut;
  hooks.enterTvView = enterTvView;
  hooks.setVoiceMuted = (m) => { setVoiceMuted(m); notePref('voiceMute', !!m); };
  hooks.setVoiceVolume = setVoiceVolume;
  hooks.voiceVolume = voiceVolume;
  hooks.screenMounted = syncCaptionSlot;
  // the admin's crown in the online lobby / wait header (adminlink.js; the settings row and the TV view use the same helper)
  hooks.headerExtraKey = () => (hasAdminAccess() && typeof document !== 'undefined' && document.body.dataset.screen === 'olobby' ? 'ol-admin-head' : '');
  hooks.headerExtra = adminHeaderButton;
  setAdminAccess({ online: true, me: null });
  onAdminChange(() => changed());
  onChange(() => { if (S.phase === 'pick') presetPick(send); }); // a kart pick starts: ask for the saved car, talent and colour
  if (typeof addEventListener === 'function') {
    // iOS starts audio inside touchend / click, Android inside pointerdown: listen to all three
    for (const k of ['pointerdown', 'touchend', 'click']) addEventListener(k, unlockAll, { capture: true, passive: true });
    addEventListener('pagehide', () => { flushPrefs(); });
  }
  if (wantsTvView()) {   // no sign-in needed to watch; an admin's cookie still shows the Admin control
    O.tv = true;
    if (config.tmcAuth) whoAmI().then((me) => setAdminAccess({ online: true, me })).catch(() => { });
    return true;
  }
  await resumeSession();
  return true;
}

// ---------------------------------------------------------------- the game audio on the phone (online mode only)
let phaseKey = '', phaseAt = 0;
function startGameAudio() {
  const ga = enableGameAudio({
    role: 'phone',
    // music waits until the screen's own downloads (the minigame's models) had a head start
    ready: () => Date.now() - phaseAt > (['practice', 'countdown', 'playing'].includes(S.phase) ? 4000 : 2000),
  });
  onVoiceActivity((on) => ga.speaking(on));
  hooks.volumesChanged = () => ga.volumesChanged();
  hooks.haptic = (name, strength) => ga.haptic(name, strength);
  hooks.view = (m) => { if (Array.isArray(m.ev) && S.st && S.st.minigame && !S.st.practice) ga.events(S.st.minigame.id, m.ev); };
  onChange(() => {
    if (O.tv || O.watching) return;                    // the TV view drives the audio while it is open
    const st = S.st || {};
    const game = (st.minigame && st.minigame.id) || '';
    const key = S.phase + '|' + game + '|' + st.round;
    if (key !== phaseKey) { phaseKey = key; phaseAt = Date.now(); }
    ga.state({ phase: S.phase, game, round: st.round, endsIn: typeof st.phaseEndsIn === 'number' ? st.phaseEndsIn : null });
  });
}
function unlockAll() {
  unlockVoice();
  const ga = enableGameAudio();
  if (ga) ga.unlock();
}

/** TMC: the cookie's session (or the remembered token when this browser drops cookies), then prefs, then the socket. */
async function resumeSession() {
  if (!O.config.tmcAuth) { begin(); return; }
  const me = await whoAmI();
  setAdminAccess({ online: true, me });
  const kept = prefs[TOKEN_KEY];
  if (me) setAuth({ ...me, token: me.token || (kept && kept.employeeId === me.employeeId ? kept.token : null) });
  else if (kept && kept.token && kept.employeeId) setAuth(kept);   // the socket checks it (reject auth / 4401 → sign in again)
  if (O.auth) await afterSignIn(me && me.prefs);
}
function setAuth(a) {
  O.auth = { employeeId: String(a.employeeId), name: a.name || '', token: a.token || null };
  S.tmcName = O.auth.name || null;
  savePrefs({ [TOKEN_KEY]: O.auth });
}
async function afterSignIn(known) {
  try { await startPrefs(known ? { loader: async () => known } : undefined); } catch (e) { console.warn('prefs', e); }
  begin();
}
function begin() {
  if (O.started || !O.start) return;
  O.started = true;
  O.start();
}

/**
 * The sign-in form (screens.js) → { ok, name } or { ok:false, reason, retryAfter }. On success the form shows "Signed in as …" for
 * SIGNIN_DWELL_MS, then the page moves on by itself (prefs, socket, join or the lobby).
 */
export async function submitSignIn(account, password, dwell = SIGNIN_DWELL_MS) {
  const r = await signIn(account, password);
  if (!r.ok) return r;
  (async () => {
    await sleep(dwell);
    setAuth(r);
    changed();
    whoAmI().then((me) => setAdminAccess({ online: true, me: me && me.employeeId === r.employeeId ? me : null })).catch(() => { });
    await afterSignIn();
    changed();
  })();
  return r;
}
async function doSignOut() {
  setAdminAccess({ online: true, me: null });
  await flushPrefs();
  try { await signOut(); } catch { }
  savePrefs({ [TOKEN_KEY]: null });
  location.reload();
}
/** The session is gone (reject auth, close 4401): forget it and show the sign-in form. */
function signedOut() {
  if (!O.config || !O.config.tmcAuth) return;
  setAdminAccess({ online: true, me: null });
  O.auth = null; S.tmcName = null; O.started = false; O.autoJoined = false;
  savePrefs({ [TOKEN_KEY]: null });
  if (S.conn) S.conn.close();
  S.welcomed = false; S.registered = false;
  changed();
}

/** connection.js options for the online socket. */
export function onlineConnectOptions() {
  return { online: { url: 'online/ws', auth: () => (O.auth && O.auth.token) || null } };
}
/** app.js hello(): the auth token rides along (the service keys the player as tmc:<employeeId>). */
export function onlineHello(m) {
  if (O.auth && O.auth.token) m.auth = O.auth.token;
  return m;
}
/** app.js onMessage: online-only messages. Returns true when handled (app.js then stops). */
export function onlineMessage(m) {
  switch (m.t) {
    case 'say':   // watching: the TV view speaks and captions it (one voice, one caption)
      if (O.watching && O.tvHandle) O.tvHandle.ingest(m); else onSay(m);
      return true;
    case 'tv':    // watching: this socket is the TV view's feed
      if (O.tvHandle) O.tvHandle.ingest(m);
      else if (O.watching) { O.pending.push(m); if (O.pending.length > 40) O.pending.shift(); }
      O.feed.forEach((f) => { try { f(m); } catch (e) { console.error(e); } });
      return true;
    case 'reject':
      if (m.detail === 'auth') { signedOut(); return true; }
      if (m.reason === 'locked' && m.detail === 'name' && S.tmcName) return true; // TMC: the name is the directory's (never a toast)
      return false;
    case 'welcome':
      if (m.tmc && m.tmc.name) { S.tmcName = m.tmc.name; if (O.auth && !O.auth.name) O.auth.name = m.tmc.name; }
      if (m.prefs && typeof m.prefs === 'object') adoptPrefs(m.prefs);
      if (O.watching) send({ t: 'watch', on: true, lang: prefs.lang }); // a new connection while watching: still watching
      queueMicrotask(autoJoin);
      return false;
  }
  return false;
}
/** TMC: the name is known and the saved avatar is free: join straight away (the join screen shows only when the avatar is taken). */
function autoJoin() {
  if (O.autoJoined || !O.auth || S.registered || !S.welcomed || !prefs.avatarId || O.watching) return;
  if (avatarTaken(prefs.avatarId)) return;
  O.autoJoined = true;
  send({ t: 'setAvatar', avatarId: prefs.avatarId });
}
/** The socket closed with 4401: the session is gone, sign in again. */
export function onlineLinkState(state, detail) {
  if (state === 'offline' && detail && detail.reason === 'auth') signedOut();
}

/** Screen routing (app.js pickScreen): a screen that comes before the game's own, or null. */
export function onlineGate() {
  if (O.tv || O.watching) return 'tv';
  if (O.config && O.config.tmcAuth && !O.auth) return 'signin';
  return null;
}
/** The game's own screen key → its online version (lobby / wait → the online lobby, podium → the rotation podium). */
export function onlineScreenKey(key) {
  const name = key.split(':')[0];
  if (name === 'lobby' || name === 'wait') return 'olobby';
  if (name === 'podium') return 'opodium';
  if (name === 'room') return 'connect';
  if (name === 'we' || name === 'finished') return 'olobby'; // never online; just in case
  return key;
}

/**
 * The TV broadcast view: a desktop (no sign-in), a phone before joining, or a joined phone's "Watch the TV view" switch (`watch {on}`:
 * the service takes the player out and feeds this socket the TV frames; `watch {on:false}` brings the player back at the next
 * minigame). The view itself is built in js/tv/ (screens.js tvScreen mounts it).
 */
export function enterTvView() {
  if (O.tv || O.watching) return;
  if (S.welcomed && S.conn) { O.watching = true; send({ t: 'watch', on: true, lang: prefs.lang }); }
  else { O.tv = true; O.tvByChoice = true; }
  stopVoice();
  changed();
}
export function leaveTvView() {
  if (O.watching) { O.watching = false; O.pending = []; send({ t: 'watch', on: false }); }
  if (O.tv) { O.tv = false; O.tvByChoice = false; if (!O.started) resumeSession(); }
  changed();
}
/** The TV view runs on a phone (it shows the way back), not as a desktop's own view. */
export const tvOnPhone = () => O.watching || O.tvByChoice;
/** The TV view's feed while a joined phone watches: the socket's {t:'tv'} frames. Returns an unsubscribe function. */
export function subscribeTvFeed(f) { O.feed.add(f); return () => O.feed.delete(f); }
if (env.dev) globalThis.__peOnlineState = O; // tests (dev server only); not __peOnline, which glidescreen.js reads as "online"
