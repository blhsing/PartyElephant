// Party Elephant phone page: shared state and helpers used by every screen.
import { env } from './base.js';
import { tagsForPlayers } from './maptags.js';

export const MG_PHASES = ['practice', 'countdown', 'playing'];

export const S = {
  room: (env.qs.get('room') || '').trim().toUpperCase(),
  conn: null,               // connection object (js/net/connection.js)
  link: 'connecting',       // 'connecting' | 'direct' | 'relay' | 'offline'
  linkDetail: {},
  welcomed: false,          // got at least one welcome on this page load
  playerId: null,
  you: null,                // PlayerView of this phone's player
  registered: false,
  canEdit: true,
  phase: 'lobby',
  st: null,                 // latest `state` message
  stAt: 0,                  // performance.now() when it came (phaseLeft counts down from there)
  we: null,                 // latest WhiteElephantView
  fb: {},                   // latest minigame cue
  taken: [],
  bye: null,                // 'quit' | 'replaced' | 'kicked' | 'full'
  editing: false,           // rename / re-pick screen open (registered players)
  nameError: null,          // 'taken' | 'invalid' | 'tooLong'
  avatarError: false,
  uplinkAsked: false,
  busyUntil: 0,             // system UI (camera, permission prompt) may cover the page: do not report "hidden"
  online: false,            // Party Elephant Online (js/online/): no room code and the online service answered
  tmcName: null,            // online with TMC sign-in: the signed-in person's real name (no name typing)
};
/** Online-mode hooks (js/online/online.js fills them; laptop mode leaves them empty): settingsRows(row, toggle, slider) → extra rows,
 *  signOut(), tvView() — the screens call them only when S.online. */
export const hooks = {};

const sendTaps = new Set();
/** Watches what the phone sends (online mode keeps the player's prefs from the picks it makes). */
export function onSend(f) { sendTaps.add(f); }

const listeners = new Set();
let queued = false;
/** Ask for a re-render (coalesced). */
export function changed() {
  if (queued) return;
  queued = true;
  queueMicrotask(() => { queued = false; listeners.forEach((f) => { try { f(); } catch (e) { console.error(e); } }); });
}
export function onChange(f) { listeners.add(f); }

export function send(msg) {
  if (sendTaps.size) sendTaps.forEach((f) => { try { f(msg); } catch (e) { console.error(e); } });
  return S.conn ? S.conn.send(msg) : false;
}
export function setBusy(on, ms = 120000) { S.busyUntil = on ? Date.now() + ms : 0; }

/** Registered players (have a name and an avatar), join order. */
export function players() {
  const list = (S.st && S.st.players) || [];
  return list.filter((p) => p.name && p.avatarId).sort((a, b) => a.joinSeq - b.joinSeq);
}
/**
 * Seconds left in the current timed phase (round results, podium, kart pick, countdown, the online practice cap), or null.
 * The server resends `state` only when something in it changes, and in several timed phases that is not every second, so the
 * phone counts down itself from the last state: `phaseEndsMs` (the exact time left when it was sent; `phaseEndsIn`, whole
 * seconds, from an older server) minus the time since it came, the way the TV view counts down (tv/tv.js phaseLeft). The clock
 * stands still while the game is paused (the server's phase timer does too; the next state brings the new value).
 */
export function phaseLeft() {
  const st = S.st;
  if (!st || st.phaseEndsIn == null) return null;
  const base = typeof st.phaseEndsMs === 'number' && Number.isFinite(st.phaseEndsMs) ? st.phaseEndsMs / 1000 : Number(st.phaseEndsIn);
  if (!Number.isFinite(base)) return null;
  if (st.paused || st.resumeIn != null) return Math.max(0, base);
  return Math.max(0, base - Math.max(0, performance.now() - (S.stAt || 0)) / 1000);
}
/** phaseLeft() in whole seconds as shown (rounded up like the server's `phaseEndsIn`), or null. */
export function phaseSecondsLeft() {
  const n = phaseLeft();
  return n == null ? null : Math.ceil(n - 1e-6);
}
export function playerById(id) { return ((S.st && S.st.players) || []).find((p) => p.id === id) || null; }
export const isMe = (id) => id != null && id === S.playerId;
export const inMinigame = () => MG_PHASES.includes(S.phase);
/**
 * Slot number (1-based) for a player's colour, marker shape and number: the server's stable `slot` (0..35) + 1, the
 * same seat the TV uses, kept through quits and late joins. Falls back to join order for a server without `slot`.
 */
export function slotOf(id) {
  const p = playerById(id) || (isMe(id) ? S.you : null);
  if (p && Number.isInteger(p.slot) && p.slot >= 0) return p.slot + 1;
  const i = players().findIndex((x) => x.id === id);
  return i < 0 ? 1 : i + 1;
}

/** Colour of a kart body (1-based like slotOf): the kart paint picked before a kart game (PlayerView.paint 0..35), else the slot colour. */
export function paintOf(id) {
  const p = playerById(id) || (isMe(id) ? S.you : null);
  if (p && Number.isInteger(p.paint) && p.paint >= 0 && p.paint < 36) return p.paint + 1;
  return slotOf(id);
}

/**
 * The player's tag inside every slot marker (a Chinese character from the name, last character first, or two letters; unique in the
 * game): MapTags over every registered player in seat order (maptags.js tagsForPlayers, the same rule and the same player list as the
 * TV's PlayerTags), so the TV and every phone show the same badge for a player. `n` is the 1-based slot (slotOf); null when unknown.
 */
let tagKey = '', tagMap = new Map();
export function tagOfSlot(n) {
  const list = players();
  let key = '';
  for (const p of list) key += p.id + ':' + p.slot + ':' + p.joinSeq + ':' + p.name + '\u0001';
  if (key !== tagKey) { tagKey = key; tagMap = tagsForPlayers(list); }
  return tagMap.get((n | 0) - 1) ?? null;
}
export const tagOf = (id) => tagOfSlot(slotOf(id));
/** Host setting labelStyle (state message): the floating labels above karts and avatars show the name alone ('name', the default)
 *  or the slot badge ('badge'). Lists and every other badge are not affected. */
export const nameOnlyLabels = () => !(S.st && S.st.labelStyle === 'badge');
/** Avatar ids a human may not pick: held by another HUMAN. A bot's avatar is free — the bot moves to another one. */
export function avatarTaken(id) {
  if (!id || (S.you && S.you.avatarId === id)) return false;
  const owner = ((S.st && S.st.players) || []).find((p) => p.avatarId === id && p.id !== S.playerId);
  if (owner) return !owner.isBot;
  return (S.taken || []).includes(id) && !!S.st; // listed but owner unknown yet: treat as taken once we have a roster
}
/** Demo mode as a phone sees it: a game is running and every other player is a bot. */
export function demoRunning() {
  const others = players().filter((p) => p.id !== S.playerId && !p.left);
  return S.phase !== 'lobby' && others.length > 0 && others.every((p) => p.isBot);
}
export function ranking() {
  return players().slice().sort((a, b) => (a.rank || 999) - (b.rank || 999) || a.joinSeq - b.joinSeq);
}
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('store.js'); // boot status line (index.html)
