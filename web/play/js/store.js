// Party Elephant phone page: shared state and helpers used by every screen.
import { env } from './base.js';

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
  we: null,                 // latest WhiteElephantView
  fb: {},                   // latest minigame cue
  taken: [],
  bye: null,                // 'quit' | 'replaced' | 'kicked' | 'full'
  editing: false,           // rename / re-pick screen open (registered players)
  nameError: null,          // 'taken' | 'invalid'
  avatarError: false,
  uplinkAsked: false,
  busyUntil: 0,             // system UI (camera, permission prompt) may cover the page: do not report "hidden"
};

const listeners = new Set();
let queued = false;
/** Ask for a re-render (coalesced). */
export function changed() {
  if (queued) return;
  queued = true;
  queueMicrotask(() => { queued = false; listeners.forEach((f) => { try { f(); } catch (e) { console.error(e); } }); });
}
export function onChange(f) { listeners.add(f); }

export function send(msg) { return S.conn ? S.conn.send(msg) : false; }
export function setBusy(on, ms = 120000) { S.busyUntil = on ? Date.now() + ms : 0; }

/** Registered players (have a name and an avatar), join order. */
export function players() {
  const list = (S.st && S.st.players) || [];
  return list.filter((p) => p.name && p.avatarId).sort((a, b) => a.joinSeq - b.joinSeq);
}
export function playerById(id) { return ((S.st && S.st.players) || []).find((p) => p.id === id) || null; }
export const isMe = (id) => id != null && id === S.playerId;
export const inMinigame = () => MG_PHASES.includes(S.phase);
/**
 * Slot number (1-based) used for the player's colour and marker. During a minigame it is the participant index in
 * join order (what the TV uses for pans, gliders and balls); otherwise the index among all registered players.
 */
export function slotOf(id) {
  let list = players();
  if (inMinigame() || S.phase === 'roundResults') {
    const part = list.filter((p) => p.playing);
    if (part.some((p) => p.id === id)) list = part;
  }
  const i = list.findIndex((p) => p.id === id);
  return i < 0 ? 1 : i + 1;
}
export function ranking() {
  return players().slice().sort((a, b) => (a.rank || 999) - (b.rank || 999) || a.joinSeq - b.joinSeq);
}
