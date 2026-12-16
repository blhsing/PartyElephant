// Party Elephant Online: the hosts' voice and captions on the phone (server → phone `say {seat, clip, text, ms, lang, cut}`).
//
// The phone page is otherwise silent outside Sizzle Cube (fx.js soundAllowed). The host voice is the one exception, and only in online
// mode: it has its own channel (its own AudioContext and gain, never fx.js's SFX bus), its own mute (prefs.voiceMute, synced to the
// player's online prefs) and volume (prefs.voiceVol, this browser only). In laptop mode `say` is ignored: no context, no fetch, no caption.
// Captions show whether the voice is muted or not (and for clip-less lines when the service has the voice off).
// `cut: true` means the line cuts the one before it: whatever plays stops and the new line starts at once; otherwise lines queue.
//
// The caption (design: astra) is one element moved between slots (.ol-cap-slot) that the online screens provide: the garland band of the
// portrait lists, a band above the portrait controller, the gap between the drive HUD clusters (it turns with the drive screen) and the
// bottom of the TV view. No slot (sign-in, join): no caption.
import { h, t, env, prefs, savePrefs, clamp } from '../base.js';

const AC = globalThis.AudioContext || globalThis.webkitAudioContext;
const DEDUPE_MS = 8000;        // the same clip from the phone socket and the TV feed (watching on a phone) plays once
const STALE_MS = 6000;         // a queued line older than this is dropped (the moment has passed)
const CAPTION_EXTRA_MS = 450;
const CAPTION_FADE_MS = 160;

const st = {
  enabled: false,              // online mode (captions); set by online.js
  voiceOn: false,              // the service plays voice (config.voice)
  ctx: null, gain: null,
  playing: null,               // { item, src }
  queue: [],
  recent: new Map(),           // clip → at
  buffers: new Map(),          // clip → Promise<AudioBuffer|null>
  captionEl: null, captionSlot: null, captionItem: null, captionUntil: 0, captionTimer: 0, captionHideTimer: 0,
  urlOf: (clip) => clip,
  log: [],                     // tests: what happened
};
export const voiceState = st;
if (env.dev) globalThis.__peVoice = st; // tests (dev server only)

/** Online mode switches captions on, and the voice when the service has it (config.voice). Laptop mode never calls this. */
export function enableVoice(urlOf, voiceOn = true) { st.enabled = true; st.voiceOn = !!voiceOn; if (urlOf) st.urlOf = urlOf; }
export const voiceMuted = () => !!prefs.voiceMute;
/** May a clip be played right now? Online, voice on, not muted, page visible. */
export function voiceAllowed() {
  return st.enabled && st.voiceOn && !prefs.voiceMute && !(typeof document !== 'undefined' && document.hidden);
}
export function setVoiceMuted(m) {
  savePrefs({ voiceMute: !!m });
  if (m) stopVoice();
  applyVoiceVolume();
}
export function setVoiceVolume(v) { savePrefs({ voiceVol: clamp(v, 0, 1) }); applyVoiceVolume(); }
export const voiceVolume = () => (typeof prefs.voiceVol === 'number' ? clamp(prefs.voiceVol, 0, 1) : 0.9);
function applyVoiceVolume() { if (st.gain) st.gain.gain.value = prefs.voiceMute ? 0 : voiceVolume(); }

function ensureCtx() {
  if (!AC || !st.enabled || !st.voiceOn) return null;
  if (!st.ctx) {
    try { st.ctx = new AC(); st.gain = st.ctx.createGain(); st.gain.connect(st.ctx.destination); applyVoiceVolume(); } catch { st.ctx = null; }
  }
  return st.ctx;
}
/** From a user gesture (any tap in online mode): iOS / Android only start audio inside one. */
export function unlockVoice() {
  if (!st.enabled || !st.voiceOn || prefs.voiceMute) return;
  const c = ensureCtx();
  if (c && c.state !== 'running') c.resume().catch(() => { });
}

function loadClip(clip) {
  if (st.buffers.has(clip)) return st.buffers.get(clip);
  const p = (async () => {
    try {
      const res = await fetch(st.urlOf(clip), { credentials: 'same-origin' });
      if (!res.ok) return null;
      const data = await res.arrayBuffer();
      return await new Promise((ok, no) => { const r = st.ctx.decodeAudioData(data, ok, no); if (r && r.then) r.then(ok, no); });
    } catch { return null; }
  })();
  st.buffers.set(clip, p);
  if (st.buffers.size > 60) st.buffers.delete(st.buffers.keys().next().value); // named lines are one-offs: keep the cache small
  return p;
}

/** A `say` message: caption always (online), voice when allowed. Returns what it did ('ignored' | 'dup' | 'caption' | 'queued'). */
export function onSay(m) {
  if (!st.enabled || !m || typeof m !== 'object') return 'ignored';
  const now = Date.now();
  const key = m.clip || m.text || '';
  for (const [k, at] of st.recent) if (now - at > DEDUPE_MS) st.recent.delete(k);
  if (key && st.recent.has(key)) return 'dup';
  if (key) st.recent.set(key, now);
  const ms = Math.max(1200, Math.min(15000, Number(m.ms) || (String(m.text || '').length * 90 + 800)));
  const item = { seat: m.seat === 'col' ? 'col' : 'pbp', clip: m.clip || null, text: String(m.text || ''), ms, at: now };
  if (m.cut) stopVoice();                       // this line cuts the one before it
  if (!voiceAllowed() || !item.clip || !ensureCtx()) { showCaption(item); st.log.push({ k: 'caption', clip: item.clip }); return 'caption'; }
  loadClip(item.clip); // start the download at once
  st.queue.push(item);
  pump();
  return 'queued';
}

let activity = null, speakingNow = false;
/** The voice starts or stops sounding (the online game audio ducks under it: gameaudio.js). */
export function onVoiceActivity(f) { activity = f; }
function speakingIs(on) { if (on === speakingNow) return; speakingNow = on; if (activity) try { activity(on); } catch { } }

async function pump() {
  if (st.playing || !st.queue.length) { if (!st.playing) speakingIs(false); return; }
  const item = st.queue.shift();
  if (Date.now() - item.at > STALE_MS) { pump(); return; }
  const mine = { item };
  st.playing = mine;
  showCaption(item);
  const buf = await loadClip(item.clip);
  if (st.playing !== mine) return;              // cut while loading
  if (!buf || !voiceAllowed() || !st.ctx || st.ctx.state !== 'running') {
    st.log.push({ k: buf ? 'silent' : 'missing', clip: item.clip });
    st.playing = null; pump();
    return;
  }
  try {
    const src = st.ctx.createBufferSource(); src.buffer = buf; src.connect(st.gain);
    mine.src = src;
    src.onended = () => { if (st.playing === mine) { st.playing = null; pump(); } };
    src.start();
    speakingIs(true);
    st.log.push({ k: 'play', clip: item.clip });
  } catch { st.playing = null; pump(); }
}
export function stopVoice() {
  st.queue = [];
  const p = st.playing; st.playing = null;
  if (p && p.src) try { p.src.stop(); } catch { }
  speakingIs(false);
}

// ---------------------------------------------------------------- caption (one element, moved between the screens' slots)
function captionEl() {
  if (st.captionEl) return st.captionEl;
  if (typeof document === 'undefined' || !document.createElement) return null;
  st.captionEl = h('div.ol-cap', { role: 'status', 'aria-live': 'polite', 'aria-atomic': 'true', hidden: true });
  return st.captionEl;
}
/** The current screen's caption slot (null: this screen shows no caption). A line still running shows in the new slot. */
export function setCaptionSlot(slot) {
  const el = captionEl();
  if (!el) return;
  if (st.captionSlot && st.captionSlot.classList) st.captionSlot.classList.remove('ol-talking');
  st.captionSlot = slot || null;
  if (!slot) { if (el.remove) el.remove(); return; }
  slot.append(el);
  if (st.captionItem && st.captionUntil > Date.now()) {
    renderCaption(st.captionItem);
    el.hidden = false;
    el.classList.add('ol-on');
    slot.classList.add('ol-talking');
  } else {
    el.hidden = true;
    el.classList.remove('ol-on');
  }
}
export const captionSlot = () => st.captionSlot;
function renderCaption(item) {
  const el = captionEl();
  if (!el) return;
  const seat = item.seat === 'col' ? 'col' : 'pbp';
  el.classList.toggle('ol-pbp', seat === 'pbp');
  el.classList.toggle('ol-col', seat === 'col');
  el.replaceChildren(h('div.ol-cap-line', h('b.ol-cap-who', t('online.host.' + seat)), ' ', h('span.ol-cap-text', { dir: 'auto' }, item.text)));
}
let captionListener = null;
/** Called whenever a caption appears or goes (the drive screens check it against their HUD). */
export function onCaption(f) { captionListener = f; }
function showCaption(item) {
  const el = captionEl();
  if (!el || !item || !item.text) return;
  clearTimeout(st.captionTimer);
  clearTimeout(st.captionHideTimer);
  const duration = Math.max(0, Number(item.ms) || 0) + CAPTION_EXTRA_MS;
  st.captionItem = item;
  st.captionUntil = Date.now() + duration;
  renderCaption(item);
  if (st.captionSlot) {
    el.hidden = false;
    st.captionSlot.classList.add('ol-talking');
    if (!el.classList.contains('ol-on')) { void el.offsetWidth; el.classList.add('ol-on'); }
  }
  if (captionListener) captionListener(true);
  st.captionTimer = setTimeout(() => {
    st.captionItem = null;
    st.captionUntil = 0;
    el.classList.remove('ol-on');
    if (st.captionSlot) st.captionSlot.classList.remove('ol-talking');
    if (captionListener) captionListener(false);
    st.captionHideTimer = setTimeout(() => { el.hidden = true; el.replaceChildren(); }, CAPTION_FADE_MS);
  }, duration);
}
