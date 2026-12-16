// Party Elephant Online: the phone page's online mode (docs/ONLINE_SERVICE_PLAN.md items 3, 5–7; docs/ONLINE_CONTRACT.md).
//
// Online mode = no `?room=` and api/online/config answers (api.js detectOnline). Then, instead of the laptop's relay:
//   - desktop browsers (no touch, or a non-mobile user agent) and `?tv=1` open the TV broadcast view (js/tv/, see enterTvView);
//   - with TMC sign-in (config.tmcAuth) the sign-in screen comes first (screens.js), the real name replaces the name box, and the
//     player's prefs come from the service (prefs.js);
//   - the phone connects to online/ws (net/connection.js `online`), sending the auth token in hello and as the `auth=` query;
//   - lobby and wait become the online lobby (rotation strip, "you'll join at the next minigame", the rotation's ranking, the
//     "Watch the TV view" switch), the podium becomes the rotation podium; there is no White Elephant;
//   - the hosts speak: `say` → voice.js (its own audio channel, muteable in the settings).
// Laptop mode (`?room=`) never runs any of it: app.js calls initOnline only without a room code, and it returns false unless the service
// answers.
import { env, prefs, savePrefs } from '../base.js';
import { S, hooks, changed, onChange, send, avatarTaken } from '../store.js';
import { detectOnline, wantsTvView, whoAmI, signIn, signOut, speechUrl } from './api.js';
import { startPrefs, presetPick, notePref, flushPrefs } from './prefs.js';
import { enableVoice, onSay, unlockVoice, setVoiceMuted, setVoiceVolume, voiceVolume } from './voice.js';
import { settingsRows } from './screens.js';

export const O = {
  config: null,
  auth: null,            // { employeeId, name, token }
  tv: false,             // desktop: the TV view instead of the controller (or the fallback screen when it cannot load)
  watching: false,       // phone: "Watch the TV view" is on
  started: false,        // the phone socket was opened
  autoJoined: false,
  start: null,           // app.js start()
};
const TOKEN_KEY = 'onlineAuth';  // in the page's prefs (localStorage): { employeeId, name, token } for the WebSocket fallback

/** Boot (app.js, only without a room code). Resolves true in online mode, after the first screen is known. */
export async function initOnline({ start, detect = detectOnline } = {}) {
  const config = await detect();
  if (!config) return false;
  O.config = config;
  O.start = start;
  S.online = true;
  if (typeof document !== 'undefined' && document.body) document.body.classList.add('online');
  enableVoice(speechUrl, config.voice);
  hooks.settingsRows = settingsRows;
  hooks.signOut = doSignOut;
  hooks.enterTvView = enterTvView;
  onChange(() => { if (S.phase === 'pick') presetPick(send); }); // a kart pick starts: ask for the saved car, talent and colour
  hooks.setVoiceMuted = (m) => { setVoiceMuted(m); notePref('voiceMute', !!m); };
  hooks.setVoiceVolume = setVoiceVolume;
  hooks.voiceVolume = voiceVolume;
  if (typeof addEventListener === 'function') addEventListener('pointerdown', unlockVoice, { capture: true, passive: true });
  if (typeof addEventListener === 'function') addEventListener('pagehide', () => { flushPrefs(); });
  if (wantsTvView()) { O.tv = true; return true; }   // no sign-in needed to watch
  await resumeSession();
  return true;
}

/** TMC: the cookie's session (or the remembered token when this browser drops cookies), then prefs, then the socket. */
async function resumeSession() {
  if (!O.config.tmcAuth) { begin(); return; }
  const me = await whoAmI();
  const kept = prefs[TOKEN_KEY];
  if (me) setAuth({ ...me, token: me.token || (kept && kept.employeeId === me.employeeId ? kept.token : null) });
  else if (kept && kept.token && kept.employeeId) setAuth(kept);   // the socket checks it (4401 → sign in again)
  if (O.auth) await afterSignIn();
}
function setAuth(a) {
  O.auth = { employeeId: String(a.employeeId), name: a.name || '', token: a.token || null };
  S.tmcName = O.auth.name || null;
  savePrefs({ [TOKEN_KEY]: O.auth });
}
async function afterSignIn() {
  try { await startPrefs(); } catch (e) { console.warn('prefs', e); }
  begin();
}
function begin() {
  if (O.started || !O.start) return;
  O.started = true;
  O.start();
}

/** The sign-in form (screens.js) → { ok } or { ok:false, reason, retryAfter }. On success the page moves on by itself. */
export async function submitSignIn(account, password) {
  const r = await signIn(account, password);
  if (!r.ok) return r;
  setAuth(r);
  changed();
  await afterSignIn();
  changed();
  return r;
}
async function doSignOut() {
  await flushPrefs();
  try { await signOut(); } catch { }
  savePrefs({ [TOKEN_KEY]: null });
  location.reload();
}

/** connection.js options for the online socket. */
export function onlineConnectOptions() {
  return { online: { url: 'online/ws', auth: () => (O.auth && O.auth.token) || null } };
}
/** app.js hello(): the auth token rides along (the server keys the player as tmc:<employeeId>). */
export function onlineHello(m) {
  if (O.auth && O.auth.token) m.auth = O.auth.token;
  return m;
}
/** app.js onMessage: online-only messages. Returns true when handled. */
export function onlineMessage(m) {
  if (m.t === 'say') { onSay(m); return true; }
  if (m.t === 'welcome') {
    if (O.watching) send({ t: 'watch', on: true });   // a new connection: still watching
    queueMicrotask(autoJoin);
  }
  return false;
}
/** TMC: the name is known and the saved avatar is free: join straight away (the join screen shows only when the avatar is taken). */
function autoJoin() {
  if (O.autoJoined || !O.auth || S.registered || !S.welcomed || !prefs.avatarId) return;
  if (avatarTaken(prefs.avatarId)) return;
  O.autoJoined = true;
  if (!S.you || !S.you.name) send({ t: 'setName', name: O.auth.name });
  send({ t: 'setAvatar', avatarId: prefs.avatarId });
}
/** The socket closed with 4401: the session is gone, sign in again. */
export function onlineLinkState(state, detail) {
  if (state === 'offline' && detail && detail.reason === 'auth' && O.config && O.config.tmcAuth) {
    O.auth = null; S.tmcName = null; O.started = false;
    savePrefs({ [TOKEN_KEY]: null });
  }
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
 * The TV broadcast view: on a desktop (no sign-in), or a phone's "Watch the TV view" switch (`watch {on}` tells the server this player
 * sits out; it rejoins at the next minigame). The view itself is built in js/tv/ (screens.js tvScreen mounts it).
 */
export function enterTvView() {
  if (O.tv || O.watching) return;
  if (S.welcomed) { O.watching = true; send({ t: 'watch', on: true }); }
  else O.tv = true;
  changed();
}
export function leaveTvView() {
  if (O.watching) { O.watching = false; send({ t: 'watch', on: false }); }
  if (O.tv) { O.tv = false; resumeSession(); }
  changed();
}
export const isDesktopTv = () => O.tv;
if (env.dev) globalThis.__peOnline = O;
