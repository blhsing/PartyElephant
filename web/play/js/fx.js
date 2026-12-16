// Party Elephant phone page: sounds (Web Audio), haptics, screen flash / edge glow, confetti, wake lock.
import { h, prefs, env, clamp } from './base.js';
import { onTap } from './widgets.js';
import { S, inMinigame, onChange, hooks } from './store.js';

// ---------------------------------------------------------------- audio
// The phone is silent except on Sizzle Cube's play screen (its sizzle loops and cues): every sound path below (play,
// loopSound, preloadSound, unlockAudio, the music element) asks this first, so nothing is loaded, decoded or played elsewhere.
// Haptics and the screen glow are not affected. The one exception is online mode's host voice (js/online/voice.js): its own
// channel and mute, never this module's buses, so soundAllowed() itself is the same in both modes.
export function soundAllowed() {
  const st = S.st;
  return !!(st && st.playing && st.minigame && st.minigame.id === 'sizzle' && inMinigame() && !S.bye && !S.handoff && !(S.you && S.you.left));
}
const AC = globalThis.AudioContext || globalThis.webkitAudioContext;
let ctx = null, sfxGain = null, musicGain = null, musicEl = null;
const buffers = new Map();   // name → AudioBuffer | 'missing'
let manifest = null;
const audioBase = new URL('../audio/', import.meta.url);
export const audioInfo = { hasMusic: false };

async function loadManifest() {
  if (manifest) return manifest;
  try { manifest = await (await fetch(new URL('manifest.json', audioBase))).json(); }
  catch { manifest = { sounds: {} }; }
  audioInfo.hasMusic = !!(manifest.music && Object.keys(manifest.music).length);
  return manifest;
}
function ensureCtx() {
  if (!AC) return null;
  if (!ctx) {
    try {
      ctx = new AC({ latencyHint: 'interactive' });
      sfxGain = ctx.createGain(); sfxGain.connect(ctx.destination);
      musicGain = ctx.createGain(); musicGain.connect(ctx.destination);
      applyVolumes();
    } catch { ctx = null; }
  }
  return ctx;
}
export function applyVolumes() {
  if (S.online && hooks.volumesChanged) hooks.volumesChanged();   // online mode's game audio (online/gameaudio.js) follows the same settings
  if (sfxGain) sfxGain.gain.value = prefs.sfxOn ? clamp(prefs.sfxVol, 0, 1) : 0;
  if (musicGain) musicGain.gain.value = prefs.musicOn ? clamp(prefs.musicVol, 0, 1) * 0.6 : 0;
  if (musicEl) { musicEl.volume = prefs.musicOn ? clamp(prefs.musicVol, 0, 1) * 0.6 : 0; if (!prefs.musicOn || !soundAllowed()) musicEl.pause(); else musicEl.play().catch(() => { }); }
}
async function loadSound(name) {
  if (buffers.has(name)) return buffers.get(name);
  if (!ctx || !soundAllowed()) return null; // not cached: asked again on the next call
  const m = await loadManifest();
  const entry = (m.sounds || {})[name];
  const files = entry ? entry.files : [name + '.m4a', name + '.mp3'];
  for (const f of files) {
    try {
      const res = await fetch(new URL(f, audioBase));
      if (!res.ok) continue;
      const data = await res.arrayBuffer();
      const buf = await new Promise((ok, no) => { const p = ctx.decodeAudioData(data, ok, no); if (p && p.then) p.then(ok, no); });
      buffers.set(name, buf);
      return buf;
    } catch { /* try the next format */ }
  }
  buffers.set(name, 'missing');
  return 'missing';
}
const SYNTH = { // fallback beeps when a file is missing: [frequency, seconds, type]
  tap: [660, 0.05, 'triangle'], ready: [880, 0.12, 'triangle'], your_turn: [784, 0.3, 'triangle'], flip_cue: [1175, 0.18, 'square'],
  hit: [160, 0.15, 'sawtooth'], out: [130, 0.4, 'sawtooth'], steal: [330, 0.3, 'square'], error: [200, 0.2, 'square'], go: [1046, 0.3, 'triangle'],
};
/** Plays a named phone sound (web/play/audio/manifest.json). Never throws; silent until the first user tap. */
export function play(name, vol = 1) {
  if (!prefs.sfxOn || !soundAllowed() || !ensureCtx() || ctx.state !== 'running') return;
  const b = buffers.get(name);
  if (b === undefined) { loadSound(name).then((x) => { if (x) play(name, vol); }); return; }
  try {
    const g = ctx.createGain(); g.gain.value = vol; g.connect(sfxGain);
    if (b === 'missing') {
      const s = SYNTH[name]; if (!s) return;
      const o = ctx.createOscillator(); o.type = s[2]; o.frequency.value = s[0];
      g.gain.setValueAtTime(vol * 0.25, ctx.currentTime); g.gain.exponentialRampToValueAtTime(0.001, ctx.currentTime + s[1]);
      o.connect(g); o.start(); o.stop(ctx.currentTime + s[1] + 0.02);
    } else {
      const src = ctx.createBufferSource(); src.buffer = b; src.connect(g); src.start();
    }
  } catch { /* audio is a nicety */ }
}
// ---------------------------------------------------------------- looping sounds (Sizzle Cube's sizzle on the phone)
// One voice per name: buffer source looping between the manifest's `loop` [start, end] (the files hold two identical
// periods, so the window is seamless whatever encoder delay the decoder keeps) → low-pass ("brightness") → gain →
// the SFX bus (so the SFX volume / mute apply). `loopSound(name, vol, bright)` with vol 0 fades out and stops.
// The wanted state is remembered: the loop starts once audio is unlocked and pauses while the page is hidden.
const loopWant = new Map();   // name → { vol, bright }
const loopVoice = new Map();  // name → { src, filter, gain }
const brightHz = (b) => 900 * Math.pow(16000 / 900, clamp(b, 0, 1));
export function loopSound(name, vol, bright = 1) {
  if (vol > 0.001) loopWant.set(name, { vol, bright }); else loopWant.delete(name);
  syncLoop(name);
}
export function stopLoops() { loopWant.clear(); [...loopVoice.keys()].forEach(syncLoop); }
/** Loads a (lazy) sound ahead of time, e.g. when a minigame screen opens. */
export function preloadSound(name) { if (ctx && !buffers.has(name) && soundAllowed()) loadSound(name); }
function syncLoop(name) {
  const allowed = soundAllowed();
  const want = loopWant.get(name);
  if (want && allowed) ensureCtx(); // suspended until the first tap on iOS; unlockAudio() re-syncs the loops on resume
  const live = want && allowed && !document.hidden && ctx && ctx.state === 'running';
  let v = loopVoice.get(name);
  if (!live) {
    if (v) {
      loopVoice.delete(name);
      const t0 = ctx.currentTime;
      try { v.gain.gain.cancelScheduledValues(t0); v.gain.gain.setTargetAtTime(0, t0, 0.04); v.src.stop(t0 + 0.25); } catch { }
    }
    return;
  }
  const b = buffers.get(name);
  if (b === undefined) { loadSound(name).then((x) => { if (x) syncLoop(name); }); return; }
  if (b === 'missing') return;
  const t0 = ctx.currentTime;
  if (!v) {
    try {
      const src = ctx.createBufferSource(); src.buffer = b; src.loop = true;
      const lp = (((manifest || {}).sounds || {})[name] || {}).loop;
      if (lp && lp[1] <= b.duration) { src.loopStart = lp[0]; src.loopEnd = lp[1]; }
      const filter = ctx.createBiquadFilter(); filter.type = 'lowpass'; filter.Q.value = 0.5; filter.frequency.value = brightHz(want.bright);
      const gain = ctx.createGain(); gain.gain.value = 0;
      src.connect(filter); filter.connect(gain); gain.connect(sfxGain);
      src.start(t0, src.loopStart || 0);
      v = { src, filter, gain };
      loopVoice.set(name, v);
    } catch { return; }
  }
  v.gain.gain.setTargetAtTime(want.vol, t0, 0.06);
  v.filter.frequency.setTargetAtTime(brightHz(want.bright), t0, 0.08);
}
const syncLoops = () => { new Set([...loopWant.keys(), ...loopVoice.keys()]).forEach(syncLoop); };
document.addEventListener('visibilitychange', syncLoops);
// leaving Sizzle Cube's play screen (or coming back) silences / resumes the loops and the music at once
onChange(() => { syncLoops(); if (musicEl && !soundAllowed()) musicEl.pause(); });
export const loopState = () => Object.fromEntries([...loopVoice.keys()].map((n) => [n, +loopVoice.get(n).gain.gain.value.toFixed(3)])); // tests

/** Call from any user gesture: unlocks audio on iOS/Android and preloads the sounds. */
export function unlockAudio() {
  if (!soundAllowed() || !ensureCtx()) return; // outside Sizzle Cube no context is made and nothing is preloaded
  if (ctx.state !== 'running') ctx.resume().then(() => loopWant.forEach((_, n) => syncLoop(n))).catch(() => { });
  if (!unlockAudio.done) {
    unlockAudio.done = true;
    loadManifest().then((m) => {
      Object.entries(m.sounds || {}).forEach(([n, e]) => { if (!e.lazy) loadSound(n); });
      const tracks = m.music ? Object.values(m.music) : [];
      if (tracks.length && tracks[0].files && tracks[0].files[0]) { // optional phone music loop, if the audio module ships one
        musicEl = new Audio(new URL(tracks[0].files[0], audioBase).href);
        musicEl.loop = true; applyVolumes();
      }
    });
  }
}
addEventListener('pointerdown', unlockAudio, { capture: true, passive: true });
addEventListener('keydown', unlockAudio, { capture: true, passive: true });
loadManifest();

// ---------------------------------------------------------------- haptics
// Named haptics (PROTOCOL §2.2) → Vibration API patterns in ms. Scaled by strength 0..1.
const PATTERNS = {
  tap: [12], tick: [22], go: [40, 40, 140], bump: [70], hit: [70, 30, 70], out: [320], win: [40, 60, 40, 60, 220],
  cooking: [26], flipNow: [90, 40, 90], land: [32], dash: [38], warning: [30, 50, 30], shove: [30], shoved: [60, 30, 90],
  yourTurn: [80, 60, 80, 60, 220], stolen: [220, 80, 220], yourChance: [50, 50, 50, 50, 120],
  // Jingle Rally (PROTOCOL rally): a boost starts, a drift tier was reached, the last-lap bell / the flag
  boost: [16, 24, 46], drift: [14], bell: [60, 50, 60, 50, 150],
  // Jingle Pop: a balloon popped, one stolen, the last balloon (three pulses), an item used
  pop: [60, 30, 60], steal: [30, 40, 30, 40, 90], last: [90, 70, 90, 70, 90], itemUse: [24, 20, 34],
};
// Visual partner for every haptic (the only cue on iPhone): [css colour, intensity 0..1]
const GLOW = {
  tick: ['#FF8A1F', 0.5], go: ['#27B36A', 1], bump: ['#FFFFFF', 0.6], hit: ['#F2364B', 1], out: ['#F2364B', 1], win: ['#FFC93C', 1],
  flipNow: ['#FFC93C', 1], land: ['#FFFFFF', 0.35], dash: ['#38B6FF', 0.6], warning: ['#FF8A1F', 0.9],
  yourTurn: ['#FFC93C', 1], stolen: ['#8A5CF6', 1], yourChance: ['#FFC93C', 1],
  boost: ['#38B6FF', 0.7], drift: ['#FFC93C', 0.3], bell: ['#FFC93C', 0.9],
  pop: ['#F2364B', 0.8], steal: ['#27B36A', 0.7], last: ['#F2364B', 1], itemUse: ['#FFC93C', 0.5],
};
export function vibrate(name, strength = 1) {
  if (!prefs.vibration || !env.canVibrate) return false;
  const p = PATTERNS[name] || PATTERNS.tap;
  const k = 0.35 + 0.65 * clamp(strength ?? 1, 0, 1);
  try { return navigator.vibrate(p.map((ms, i) => (i % 2 ? ms : Math.max(8, Math.round(ms * k))))); } catch { return false; }
}
/** A server haptic event: buzz where the phone can, and always show its glow (the iPhone substitute). */
export function haptic(name, strength = 1) {
  vibrate(name, strength);
  const g = GLOW[name];
  if (g) flash(g[0], g[1] * (0.5 + 0.5 * clamp(strength ?? 1, 0, 1)));
}
export function stopVibration() { try { env.canVibrate && navigator.vibrate(0); } catch { } }

// Button taps: sound + a short buzz on Android (iPhone ticks by itself through the switch control under the finger).
onTap((sound) => { play(sound, 0.7); vibrate('tap'); });

// ---------------------------------------------------------------- flash / edge glow
let flashEl = null, flashTimer = null;
export function flash(color = '#FFC93C', intensity = 1) {
  flashEl = flashEl || document.getElementById('flash');
  if (!flashEl) return;
  flashEl.style.setProperty('--glow', color);
  flashEl.style.setProperty('--amt', String(clamp(intensity, 0.15, 1)));
  flashEl.classList.remove('on');
  void flashEl.offsetWidth; // restart the animation
  flashEl.classList.add('on');
  clearTimeout(flashTimer);
  flashTimer = setTimeout(() => flashEl.classList.remove('on'), 520);
}

// ---------------------------------------------------------------- confetti (flat toy shapes, CSS transforms only)
export function confetti(count = 46, host = document.getElementById('confetti')) {
  if (!host || env.reducedMotion) return;
  const colors = ['#F2364B', '#FFC93C', '#27B36A', '#38B6FF', '#FF6FA3', '#8A5CF6', '#FFFFFF'];
  const frag = document.createDocumentFragment();
  for (let i = 0; i < count; i++) {
    const shape = i % 5 === 0 ? 'star' : i % 3 === 0 ? 'dot' : 'rect';
    frag.append(h('i.cf.' + shape, {
      style: {
        left: (Math.random() * 100).toFixed(1) + '%', background: shape === 'star' ? 'none' : colors[i % colors.length], color: colors[i % colors.length],
        animationDelay: (Math.random() * 0.5).toFixed(2) + 's', animationDuration: (1.6 + Math.random() * 1.4).toFixed(2) + 's',
        '--dx': ((Math.random() - 0.5) * 160).toFixed(0) + 'px', '--rot': ((Math.random() - 0.5) * 1080).toFixed(0) + 'deg',
      },
    }, shape === 'star' ? '★' : null));
  }
  host.append(frag);
  setTimeout(() => { host.replaceChildren(); }, 3600);
}

// ---------------------------------------------------------------- wake lock
let lock = null, wantLock = false;
async function acquire() {
  if (!wantLock || lock || !('wakeLock' in navigator) || document.visibilityState !== 'visible') return;
  try {
    lock = await navigator.wakeLock.request('screen');
    lock.addEventListener('release', () => { lock = null; });
    if (!wantLock) { lock.release().catch(() => { }); lock = null; }
  } catch { lock = null; }
}
/** Keep the screen on while a minigame (or your white elephant turn) is running. */
export function keepAwake(on) {
  wantLock = !!on;
  if (on) acquire();
  else if (lock) { lock.release().catch(() => { }); lock = null; }
}
document.addEventListener('visibilitychange', acquire);
