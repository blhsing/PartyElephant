// Party Elephant Online: the signed-in player's prefs (avatar, car, paint, talent, language, graphics level, voice mute), stored by the
// online service (GET / PUT api/online/me/prefs) so every device and the party laptop start from them.
//   - loaded once after sign-in and applied: language, graphics level and voice mute at once; the avatar presets the join screen
//     (prefs.avatarId); car, paint and talent preset each kart pick (presetPick: the server assigns a free colour and a talent when the
//     pick starts, the phone then asks for the saved ones);
//   - written (debounced) whenever the player changes one: the picks and the avatar are seen as they are sent (store.js onSend), the
//     language and voice through notePref, the graphics level through gpucaps.js onGraphicsChange.
import { prefs, savePrefs, getLang, setLang } from '../base.js';
import { S, onSend } from '../store.js';
import { GRAPHICS, graphicsPref, setGraphicsPref, onGraphicsChange } from '../gpucaps.js';
import { loadPrefs, savePrefsRemote, PREF_KEYS } from './api.js';

const SAVE_DELAY_MS = 900;
const P = {
  remote: null,          // what the service holds (after load / the last save)
  cur: {},               // what the phone has now
  timer: 0,
  enabled: false,        // signed in (TMC): prefs live on the server
  presetFor: null,       // pick round already preset
  loaded: false,         // the service's prefs were loaded (or adopted from welcome)
  saves: 0,              // tests
  saver: savePrefsRemote,
};
export const prefsState = P;

const same = (a, b) => PREF_KEYS.every((k) => (a[k] ?? null) === (b[k] ?? null));
function current() {
  return {
    ...P.cur,
    avatar: P.cur.avatar || prefs.avatarId || null,
    lang: getLang(),
    gfx: graphicsPref(),
    voiceMute: !!prefs.voiceMute,
  };
}
/** Something changed: save it soon (once for a burst of taps). */
export function notePref(k, v) {
  if (k) P.cur[k] = v;
  if (!P.enabled) return;
  clearTimeout(P.timer);
  P.timer = setTimeout(flushPrefs, SAVE_DELAY_MS);
}
export async function flushPrefs() {
  clearTimeout(P.timer);
  if (!P.enabled) return false;
  const now = current();
  if (P.remote && same(now, P.remote)) return false;
  P.saves++;
  const ok = await P.saver(now);
  if (ok) P.remote = now;
  return ok;
}

/** Loads the prefs (after sign-in) and applies them. Returns what was loaded (null when the service has none / failed). */
export async function startPrefs({ loader = loadPrefs } = {}) {
  P.enabled = true;
  const r = await loader();
  take(r);
  return r;
}
function take(r) {
  P.loaded = !!r;
  P.remote = r ? { ...r } : null;
  if (r) applyPrefs(r);
  P.cur = { avatar: r && r.avatar ? r.avatar : null, car: r && r.car != null ? r.car : null, paint: r && Number.isInteger(r.paint) ? r.paint : null, talent: r && r.talent != null ? r.talent : null };
  if (P.remote) P.remote = { ...current(), ...P.remote };   // fields the service had no value for are not a change
}
/** The service's copy in `welcome.prefs`: used when this page has none yet (the prefs request failed or was never made). */
export function adoptPrefs(r) {
  if (P.loaded || !r || typeof r !== 'object') return false;
  P.enabled = true;
  take(Object.fromEntries(PREF_KEYS.filter((k) => r[k] !== undefined && r[k] !== null).map((k) => [k, r[k]])));
  return true;
}
export function applyPrefs(r) {
  if (r.lang === 'en' || r.lang === 'zh-TW') { if (r.lang !== getLang()) { setLang(r.lang); S.langRev = (S.langRev || 0) + 1; } }
  if (typeof r.gfx === 'string' && GRAPHICS.includes(r.gfx) && r.gfx !== graphicsPref()) setGraphicsPref(r.gfx);
  if (typeof r.voiceMute === 'boolean') savePrefs({ voiceMute: r.voiceMute });
  if (typeof r.avatar === 'string' && r.avatar) savePrefs({ avatarId: r.avatar });
}

// what the phone sends tells which picks the player made
onSend((m) => {
  if (!P.enabled || !m) return;
  if (m.t === 'setAvatar' && m.avatarId) notePref('avatar', m.avatarId);
  else if (m.t === 'pick') {
    if (Number.isInteger(m.paint)) P.cur.paint = m.paint;
    if (typeof m.talent === 'string') P.cur.talent = m.talent;
    if (typeof m.car === 'string') P.cur.car = m.car;
    if (Number.isInteger(m.paint) || typeof m.talent === 'string' || typeof m.car === 'string') notePref();
  } else if (m.t === 'prefs' && m.lang) notePref('lang', m.lang);
});
onGraphicsChange(() => notePref());

/**
 * A kart pick has started for this player: ask for the saved car, talent and colour (the colour only when no other player in the round
 * holds it). Once per round; sends through `send` (store.js send) so the pick screen shows the server's answer as usual.
 */
export function presetPick(send) {
  if (!P.enabled || S.phase !== 'pick' || !S.st || !S.st.playing || !S.you) return false;
  const key = (S.st.minigame && S.st.minigame.id) + ':' + S.st.round;
  if (P.presetFor === key) return false;
  P.presetFor = key;
  const want = {};
  const { car, talent, paint } = P.cur;
  if (car && car !== (S.you.car || 'dasher')) want.car = car;
  if (talent && talent !== S.you.talent) want.talent = talent;
  if (Number.isInteger(paint) && paint !== S.you.paint) {
    const held = (S.st.players || []).some((p) => p.id !== S.playerId && p.playing && !p.left && p.paint === paint);
    if (!held) want.paint = paint;
  }
  if (!Object.keys(want).length) return false;
  send({ t: 'pick', ...want });
  return want;
}
