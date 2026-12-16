// Party Elephant Online: the hosts' voice and captions on the phone (server → phone `say {seat, clip, text, ms}`).
//
// The phone page is otherwise silent outside Sizzle Cube (fx.js soundAllowed). The host voice is the one exception, and only in online
// mode: it has its own channel (its own AudioContext and gain, never fx.js's SFX bus), its own mute (prefs.voiceMute, synced to the
// player's online prefs) and volume (prefs.voiceVol, this browser only). In laptop mode `say` is ignored: no context, no fetch, no caption.
// Captions show whether the voice is muted or not.
import { h, env, prefs, savePrefs, clamp } from '../base.js';

const AC = globalThis.AudioContext || globalThis.webkitAudioContext;
const DEDUPE_MS = 8000;        // the same clip from the phone socket and the TV feed (watching on a phone) plays once
const STALE_MS = 6000;         // a queued line older than this is dropped (the moment has passed)
const CAPTION_EXTRA_MS = 700;

const st = {
  enabled: false,              // online mode with voice on (config.voice); set by online.js
  ctx: null, gain: null,
  playing: null,               // { src, until }
  queue: [],
  recent: new Map(),           // clip → at
  buffers: new Map(),          // clip → Promise<AudioBuffer|null>
  captionEl: null, captionTimer: 0,
  urlOf: (clip) => clip,
  log: [],                     // tests: what happened
};
export const voiceState = st;
if (env.dev) globalThis.__peVoice = st; // tests (dev server only)

/** Online mode switches the channel on (config.voice !== false). Laptop mode never calls this. */
export function enableVoice(urlOf, on = true) { st.enabled = !!on; if (urlOf) st.urlOf = urlOf; }
export const voiceMuted = () => !!prefs.voiceMute;
/** May a clip be played right now? Online, voice on, not muted, page visible. */
export function voiceAllowed() {
  return st.enabled && !prefs.voiceMute && !(typeof document !== 'undefined' && document.hidden);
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
  if (!AC || !st.enabled) return null;
  if (!st.ctx) {
    try { st.ctx = new AC(); st.gain = st.ctx.createGain(); st.gain.connect(st.ctx.destination); applyVoiceVolume(); } catch { st.ctx = null; }
  }
  return st.ctx;
}
/** From a user gesture (any tap in online mode): iOS / Android only start audio inside one. */
export function unlockVoice() {
  if (!st.enabled || prefs.voiceMute) return;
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
  if (!voiceAllowed() || !item.clip || !ensureCtx()) { showCaption(item); st.log.push({ k: 'caption', clip: item.clip }); return 'caption'; }
  loadClip(item.clip); // start the download at once
  st.queue.push(item);
  pump();
  return 'queued';
}

async function pump() {
  if (st.playing || !st.queue.length) return;
  const item = st.queue.shift();
  if (Date.now() - item.at > STALE_MS) { pump(); return; }
  st.playing = { item };
  showCaption(item);
  const buf = await loadClip(item.clip);
  if (!buf || !voiceAllowed() || !st.ctx || st.ctx.state !== 'running') {
    st.log.push({ k: buf ? 'silent' : 'missing', clip: item.clip });
    st.playing = null; pump();
    return;
  }
  try {
    const src = st.ctx.createBufferSource(); src.buffer = buf; src.connect(st.gain);
    st.playing = { item, src };
    src.onended = () => { if (st.playing && st.playing.src === src) { st.playing = null; pump(); } };
    src.start();
    st.log.push({ k: 'play', clip: item.clip });
  } catch { st.playing = null; pump(); }
}
export function stopVoice() {
  st.queue = [];
  const p = st.playing; st.playing = null;
  if (p && p.src) try { p.src.stop(); } catch { }
}

// ---------------------------------------------------------------- caption
/** The caption element (index.html has no slot for it: it is made on first use, outside #screen, so screen changes keep it). */
function captionEl() {
  if (st.captionEl && st.captionEl.isConnected) return st.captionEl;
  if (typeof document === 'undefined' || !document.body || !document.body.append) return null;
  st.captionEl = h('div.ol-cap', { role: 'status', 'aria-live': 'polite', hidden: true });
  document.body.append(st.captionEl);
  return st.captionEl;
}
export const SEAT_NAME = { pbp: 'Holly', col: 'Jingle' };
function showCaption(item) {
  const el = captionEl();
  if (!el) return;
  el.className = 'ol-cap ' + item.seat;
  el.replaceChildren(h('span.ol-cap-dot', { 'aria-hidden': 'true' }), h('b.ol-cap-who', SEAT_NAME[item.seat]), h('span.ol-cap-text', item.text));
  el.hidden = false;
  void el.offsetWidth;
  el.classList.add('on');
  clearTimeout(st.captionTimer);
  st.captionTimer = setTimeout(() => { el.classList.remove('on'); st.captionTimer = setTimeout(() => { el.hidden = true; }, 350); }, item.ms + CAPTION_EXTRA_MS);
}
