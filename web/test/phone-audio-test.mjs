// The phone plays sound only on Sizzle Cube's play screen (web/play/js/fx.js soundAllowed): outside it play(), loopSound(),
// preloadSound() and unlockAudio() make no AudioContext, fetch / decode no sound and start nothing; inside it they work,
// and leaving the screen silences the loops. Plain node with a fake DOM and Web Audio, no browser:
//   node web/test/phone-audio-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const manifestText = fs.readFileSync(path.join(here, '../play/audio/manifest.json'), 'utf8');

// ---- a forgiving fake browser: any unknown property is a callable no-op returning another stub
const stub = () => new Proxy(function () { }, {
  get: (t, k) => (k === Symbol.toPrimitive ? () => '' : k === 'then' ? undefined : k in t ? t[k] : stub()),
  apply: () => stub(), construct: () => stub(),
});
const listeners = {};
const doc = Object.assign(stub(), {
  hidden: false, visibilityState: 'visible',
  addEventListener: (k, f) => { (listeners[k] ||= []).push(f); },
  getElementById: () => null, querySelector: () => null, querySelectorAll: () => [],
});
const mem = new Map();
Object.assign(globalThis, {
  window: globalThis, document: doc,
  location: { search: '', hash: '', href: 'http://phone.test/play/', pathname: '/play/', origin: 'http://phone.test', host: 'phone.test', protocol: 'http:' },
  localStorage: { getItem: (k) => mem.get(k) ?? null, setItem: (k, v) => mem.set(k, String(v)), removeItem: (k) => mem.delete(k) },
  history: stub(), matchMedia: () => ({ matches: false, addEventListener() { }, addListener() { } }),
  addEventListener: () => { }, removeEventListener: () => { },
});
try { Object.defineProperty(globalThis, 'navigator', { value: Object.assign(stub(), { userAgent: 'node', language: 'en', languages: ['en'], maxTouchPoints: 0, vibrate: () => true }), configurable: true }); } catch { /* */ }

// ---- fake Web Audio + fetch, counting what happens
const log = { contexts: 0, decodes: 0, starts: 0, soundFetches: 0 };
const param = () => ({ value: 0, setValueAtTime() { }, setTargetAtTime() { }, cancelScheduledValues() { }, exponentialRampToValueAtTime() { } });
const node = (extra = {}) => ({ connect() { }, disconnect() { }, gain: param(), frequency: param(), Q: param(), ...extra });
class FakeAC {
  constructor() { log.contexts++; this.state = 'running'; this.currentTime = 0; this.destination = node(); }
  createGain() { return node(); }
  createBiquadFilter() { return node(); }
  createOscillator() { return node({ start() { log.starts++; }, stop() { } }); }
  createBufferSource() { return node({ start() { log.starts++; }, stop() { } }); }
  decodeAudioData(data, ok) { log.decodes++; const b = { duration: 9 }; ok(b); return Promise.resolve(b); }
  resume() { this.state = 'running'; return Promise.resolve(); }
}
globalThis.AudioContext = FakeAC;
globalThis.fetch = async (u) => {
  const s = String(u);
  if (s.endsWith('manifest.json')) return { ok: true, json: async () => JSON.parse(manifestText) };
  log.soundFetches++;
  return { ok: true, arrayBuffer: async () => new ArrayBuffer(8) };
};

const { S, changed } = await import('../play/js/store.js');
const fx = await import('../play/js/fx.js');
const settle = () => new Promise((r) => setTimeout(r, 30));

let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };
const snap = () => ({ ...log });
const same = (a, b) => a.contexts === b.contexts && a.decodes === b.decodes && a.starts === b.starts && a.soundFetches === b.soundFetches;

async function everySound() {
  fx.unlockAudio();
  fx.preloadSound('sizzle_loop'); fx.preloadSound('tap');
  fx.play('tap'); fx.play('go'); fx.play('your_turn');
  fx.loopSound('sizzle_loop', 1, 1); fx.loopSound('sizzle_burn', 0.5, 0.5);
  await settle();
  fx.play('tap');
  await settle();
}
function at(phase, id, playing = true) { S.phase = phase; S.st = id ? { playing, minigame: { id }, round: 1 } : { playing: false }; changed(); }

// ---- outside Sizzle Cube's play screen: nothing at all
const silent = [
  ['lobby', null], ['pick', 'rally'], ['practice', 'rally'], ['playing', 'rally'], ['playing', 'pop'], ['playing', 'glide'],
  ['playing', 'trapdoor'], ['countdown', 'bumper'], ['roundResults', 'sizzle'], ['podium', 'sizzle'], ['whiteElephant', null], ['finished', null],
];
for (const [phase, id] of silent) {
  at(phase, id);
  const before = snap();
  await everySound();
  check(!fx.soundAllowed(), `soundAllowed() false in ${phase}/${id}`);
  check(same(before, log), `no audio in ${phase}/${id}: ${JSON.stringify(before)} -> ${JSON.stringify(log)}`);
  check(Object.keys(fx.loopState()).length === 0, `no loop voice in ${phase}/${id}`);
}
at('playing', 'sizzle', false); // sitting the round out (wait screen)
{ const before = snap(); await everySound(); check(same(before, log), 'no audio while sitting Sizzle Cube out'); }
check(log.contexts === 0 && log.soundFetches === 0 && log.decodes === 0, 'no AudioContext, fetch or decode before Sizzle Cube');

// ---- on Sizzle Cube's play screen: sounds load and play, the loops run
for (const phase of ['practice', 'playing']) {
  at(phase, 'sizzle');
  check(fx.soundAllowed(), `soundAllowed() true in ${phase}/sizzle`);
  const before = snap();
  await everySound();
  check(log.contexts === 1, `one AudioContext in ${phase}/sizzle (${log.contexts})`);
  check(log.starts > before.starts, `sounds start in ${phase}/sizzle`);
  check(log.contexts > 0 && log.decodes > 0 && log.soundFetches > 0, `sounds are fetched and decoded in ${phase}/sizzle`);
  const ls = fx.loopState();
  check('sizzle_loop' in ls && 'sizzle_burn' in ls, `sizzle loops live in ${phase}/sizzle: ${JSON.stringify(ls)}`);
}

// ---- leaving the screen silences the loops at once and nothing more plays
at('roundResults', 'sizzle');
await settle();
check(Object.keys(fx.loopState()).length === 0, `loops stop on leaving Sizzle Cube: ${JSON.stringify(fx.loopState())}`);
{ const before = snap(); await everySound(); check(same(before, log), 'no audio after leaving Sizzle Cube'); }

// ---- haptics are untouched
at('lobby', null);
check(fx.vibrate('tap') !== false || !(await import('../play/js/base.js')).env.canVibrate, 'vibration still works outside Sizzle Cube');

console.log(`phone-audio: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
