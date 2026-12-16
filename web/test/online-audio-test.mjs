// Online mode's game audio (web/play/js/online/gameaudio.js): the TV's music, crowd and effects in the browser. Plain node with a fake DOM,
// fetch and Web Audio, no browser:
//   - laptop mode: the modules load, states, haptics and the settings change, and no AudioContext is made and no audio file is asked for;
//   - autoplay: the context starts suspended (locked) until a gesture's unlock(); effects stay silent until then, music waits;
//   - the music cue per phase (lobby title, the minigame's track, pop's lobby → battle, rally's final lap), crossfades, lazy downloads
//     behind the host's ready() gate (music after the game's own assets), effects preloaded per minigame;
//   - the phone's music / effects settings (off → no download, bus at 0), the TV's mute, ducking under the host voice;
//   - the TV role: frame events → effects and the crowd (beds in play only, reactions with cooldowns), the countdown beeps.
//   node web/test/online-audio-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const audioDir = path.join(here, '../online-audio');
const stub = () => new Proxy(function () { }, {
  get: (t, k) => (k === Symbol.toPrimitive ? () => '' : k === 'then' ? undefined : k in t ? t[k] : stub()),
  apply: () => stub(), construct: () => stub(),
});
globalThis.Node = function Node() { };
function el(tag) {
  const e = {
    tagName: String(tag).toUpperCase(), children: [], attrs: {}, style: { setProperty() { } }, dataset: {}, className: '', hidden: false, isConnected: true, textContent: '',
    classList: { add() { }, remove() { }, contains: () => false, toggle() { } },
    setAttribute(k, v) { e.attrs[k] = v; }, getAttribute(k) { return e.attrs[k]; }, removeAttribute(k) { delete e.attrs[k]; },
    addEventListener() { }, append(...k) { e.children.push(...k); }, replaceChildren(...k) { e.children = k; }, remove() { }, querySelector: () => null, querySelectorAll: () => [],
    get offsetWidth() { return 1; },
  };
  return Object.setPrototypeOf(e, globalThis.Node.prototype);
}
const winListeners = {};
const doc = Object.assign(stub(), {
  hidden: false, visibilityState: 'visible', body: el('body'), documentElement: el('html'),
  createElement: el, createTextNode: (s) => ({ text: s }),
  addEventListener() { }, removeEventListener() { }, getElementById: () => null, querySelector: () => null, querySelectorAll: () => [],
});
const mem = new Map();
Object.assign(globalThis, {
  window: globalThis, document: doc,
  location: { search: '', hash: '', href: 'https://pe.test/PartyElephant/', pathname: '/PartyElephant/', origin: 'https://pe.test', host: 'pe.test', hostname: 'pe.test', port: '', protocol: 'https:' },
  localStorage: { getItem: (k) => mem.get(k) ?? null, setItem: (k, v) => mem.set(k, String(v)), removeItem: (k) => mem.delete(k) },
  history: stub(), matchMedia: () => ({ matches: false, addEventListener() { }, addListener() { } }),
  addEventListener: (k, f) => { (winListeners[k] ||= []).push(f); }, removeEventListener() { },
});
Object.defineProperty(globalThis, 'navigator', { value: { userAgent: 'Mozilla/5.0 (Linux; Android 14) Mobile', language: 'en', languages: ['en'], maxTouchPoints: 5, vibrate: () => true }, configurable: true });

// ---- fake fetch: the real web/online-audio manifest; every audio request recorded
const fetches = [];
globalThis.fetch = async (u) => {
  const url = new URL(String(u));
  fetches.push(url.pathname);
  const m = /\/audio\/online\/(.+)$/.exec(url.pathname);
  if (m && m[1] === 'manifest.json') { const j = JSON.parse(fs.readFileSync(path.join(audioDir, 'manifest.json'), 'utf8')); return { ok: true, status: 200, json: async () => j }; }
  if (m && fs.existsSync(path.join(audioDir, m[1]))) return { ok: true, status: 200, arrayBuffer: async () => new ArrayBuffer(16) };
  return { ok: false, status: 404, json: async () => ({}), arrayBuffer: async () => new ArrayBuffer(0) };
};
const audioFetches = () => fetches.filter((p) => p.includes('/audio/online/'));
// ---- fake Web Audio: starts suspended (the browser's autoplay rule) until resume()
const A = { contexts: 0, starts: [], ctx: null };
const param = (v = 1) => ({ value: v, setTargetAtTime(x) { this.value = x; }, cancelScheduledValues() { }, setValueAtTime(x) { this.value = x; } });
class FakeAC {
  constructor() { A.contexts++; A.ctx = this; this.state = 'suspended'; this.currentTime = 0; this.destination = {}; }
  createGain() { return { gain: param(1), connect() { } }; }
  createBufferSource() { const s = { playbackRate: param(1), connect() { }, start() { A.starts.push(s); if (!s.loop) setTimeout(() => s.onended && s.onended(), 5); }, stop() { s.stopped = true; } }; return s; }
  decodeAudioData(d, ok) { const b = { duration: 60 }; ok(b); return Promise.resolve(b); }
  resume() { this.state = 'running'; return Promise.resolve(); }
  suspend() { this.state = 'suspended'; return Promise.resolve(); }
  close() { return Promise.resolve(); }
}
globalThis.AudioContext = FakeAC;

let passed = 0, failed = 0;
const check = (ok, what, got) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got) : '')); } };
const settle = (ms = 30) => new Promise((r) => setTimeout(r, ms));

const { S, changed, hooks } = await import('../play/js/store.js');
const base = await import('../play/js/base.js');
const fx = await import('../play/js/fx.js');
await import('../play/js/online/online.js');
const ga = await import('../play/js/online/gameaudio.js');

// ---------------------------------------------------------------- laptop mode: nothing at all
{
  S.online = false;
  for (const phase of ['lobby', 'pick', 'countdown', 'playing', 'roundResults', 'podium']) {
    S.phase = phase; S.st = { phase, minigame: { id: 'rally' }, round: 1, phaseEndsIn: 3 }; changed(); await settle(5);
  }
  fx.applyVolumes(); fx.haptic('hit'); fx.play('tap'); fx.unlockAudio();
  for (const f of winListeners.pointerdown || []) f({});
  await settle(50);
  check(ga.gameAudio() === null, 'laptop mode: the game audio is never switched on');
  check(A.contexts === 0, 'laptop mode: no AudioContext', A.contexts);
  check(audioFetches().length === 0, 'laptop mode: no audio/online request', audioFetches());
  check(!hooks.haptic && !hooks.view && !hooks.volumesChanged, 'laptop mode: online.js left the hooks empty');
}

// ---------------------------------------------------------------- the cue table
{
  const c = ga.MUSIC_FOR.cue;
  check(c('lobby', '') === 'title' && c('pick', 'pop') === 'pop_lobby' && c('practice', 'glide') === 'glide_1' && c('countdown', 'rally') === 'rally', 'cues: lobby, pick, practice, countdown');
  check(c('playing', 'pop') === 'pop' && c('playing', 'rally', 'final') === 'rally_final' && c('playing', 'sizzle') === 'sizzle', 'cues: playing (pop battle, rally final lap)');
  check(c('roundResults', 'rally') === null && c('podium', '') === null, 'cues: the results jingle and the podium drum roll instead of a loop');
  const quiet = ga.bedLevels(0), loud = ga.bedLevels(1);
  check(quiet.murmur === 1 && quiet.roaring === 0 && loud.roaring === 1 && loud.murmur < 0.5, 'crowd beds: murmur when quiet, roaring when excited', { quiet, loud });
}

// ---------------------------------------------------------------- phone: gating, autoplay unlock, lazy music
let gate = false;
const e = ga.enableGameAudio({ role: 'phone', ready: () => gate });
{
  check(e && e.role === 'phone', 'enabled (online mode): phone role');
  e.state({ phase: 'lobby', game: '', round: 0, endsIn: null });
  await settle(60);
  check(A.contexts === 1 && e.locked, 'a context is made, suspended until a gesture (autoplay rule)', { n: A.contexts, locked: e.locked });
  check(audioFetches().every((p) => !p.includes('music_')), 'music waits for the ready() gate (the game\'s own assets first)', audioFetches());
  gate = true;
  await settle(700);
  check(audioFetches().some((p) => p.endsWith('music_title.m4a')), 'then the lobby music is downloaded', audioFetches());
  check(e.music === 'title' && e.wanted === 'title', 'lobby: title (queued on the suspended context)', e.music);
  const before = A.starts.length;
  // effects are silent while locked
  e.state({ phase: 'pick', game: 'bumper', round: 1 });
  e.state({ phase: 'countdown', game: 'bumper', round: 1, endsIn: 3 });
  await settle(80);
  check(!e.log.some((l) => l.startsWith('sfx ')), 'locked: no effect plays', e.log.filter((l) => l.startsWith('sfx')));
  e.unlock();
  await settle(20);
  check(!e.locked && A.ctx.state === 'running', 'unlock() from a gesture starts the audio');
  check(audioFetches().some((p) => p.endsWith('sfx_bump.m4a')) && audioFetches().some((p) => p.endsWith('sfx_countdown_go.m4a')), 'the minigame\'s effects are preloaded when it is known', audioFetches());
  await settle(1200);
  check(e.music === 'bumper', 'pick / countdown: the minigame\'s track', e.music);
  check(e.log.includes('sfx countdown_beep'), 'countdown: beeps', e.log);
  e.state({ phase: 'playing', game: 'bumper', round: 1, endsIn: 60 });
  await settle(60);
  check(e.log.includes('sfx countdown_go'), 'playing: GO', e.log.slice(-5));
  e.events('bumper', [{ t: 10, k: 'hit', p: 1, v: 9 }, { t: 10, k: 'hit', p: 1, v: 9 }, { t: 12, k: 'fell', p: 2 }]);
  await settle(60);
  check(e.log.filter((l) => l === 'sfx bump_big').length === 1 && e.log.includes('sfx elimination_fall'), 'frame events → effects, each event once', e.log.slice(-6));
  check(!e.log.some((l) => l.startsWith('crowd') || l.startsWith('bed')), 'phone: no crowd', e.log.filter((l) => l.startsWith('crowd') || l.startsWith('bed')));
  check(A.starts.length > before, 'sounds started after the unlock');
}

// ---------------------------------------------------------------- the player's settings and ducking
{
  S.online = true;                          // as online.js wires it (initOnline → startGameAudio)
  hooks.volumesChanged = () => e.volumesChanged();
  const busMusic = () => A.starts.length;   // (buses are internal: check the behaviour instead)
  base.savePrefs({ sfxOn: false });
  fx.applyVolumes();                        // the settings sheet's toggles call this; online it reaches the game audio
  const n = e.log.length;
  e.events('bumper', [{ t: 20, k: 'fell', p: 3 }]);
  await settle(60);
  check(!e.log.slice(n).some((l) => l.startsWith('sfx ')), 'effects off in the settings: no effect', e.log.slice(n));
  base.savePrefs({ sfxOn: true, musicOn: false });
  fx.applyVolumes();
  await settle(20);
  check(e.music === null, 'music off in the settings: the track stops', e.music);
  e.state({ phase: 'roundResults', game: 'bumper', round: 1 });
  e.state({ phase: 'lobby', game: '', round: 2 });
  await settle(700);
  check(e.music === null, 'music off: no new track starts', e.music);
  base.savePrefs({ musicOn: true });
  fx.applyVolumes();
  await settle(700);
  check(e.music === 'title', 'music on again: the current cue comes back', e.music);
  e.speaking(true);
  check(e.log.at(-1) === 'duck', 'the host voice ducks the game audio');
  e.speaking(false);
  check(e.log.at(-1) === 'unduck', 'and lets it back up');
  void busMusic;
}

// ---------------------------------------------------------------- the TV view: crowd and mute
{
  ga.enableGameAudio({ role: 'tv', ready: () => true });
  check(e.role === 'tv', 'the TV view takes the engine over (tv role)');
  e.state({ phase: 'countdown', game: 'trapdoor', round: 3, endsIn: 3 });
  e.state({ phase: 'playing', game: 'trapdoor', round: 3, endsIn: 40 });
  await settle(700);
  check(e.log.some((l) => l.startsWith('bed ')), 'TV: the crowd beds play during the round', e.log.filter((l) => l.startsWith('bed')));
  e.events('trapdoor', [{ t: 100, k: 'fell', p: 4 }]);
  await settle(80);
  check(e.log.includes('crowd gasp') && e.log.includes('sfx elimination_fall'), 'TV: a fall → its effect and a gasp', e.log.slice(-6));
  const g = e.log.filter((l) => l === 'crowd gasp').length;
  e.events('trapdoor', [{ t: 110, k: 'fell', p: 5 }]);
  await settle(80);
  check(e.log.filter((l) => l === 'crowd gasp').length === g, 'TV: reactions keep the TV\'s cooldown', g);
  e.setMuted(true);
  const n = e.log.length;
  e.events('trapdoor', [{ t: 300, k: 'freeze', p: -1 }]);
  await settle(60);
  check(!e.log.slice(n).some((l) => l.startsWith('sfx ')), 'TV muted: nothing plays', e.log.slice(n));
  e.setMuted(false);
  e.state({ phase: 'roundResults', game: '', round: 3 });
  await settle(1400);
  check(e.log.includes('sfx whistle_end') && e.log.includes('jingle results_jingle_synth'), 'round over: whistle, then the results jingle', e.log.slice(-6));
  e.stopAll();
  check(e.music === null, 'stopAll (the TV view closes): silence');
}

console.log(`online-audio: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
