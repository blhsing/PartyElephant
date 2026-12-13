// Unit tests for the phone's Graphics choice (web/play/js/gpucaps.js: Auto | High | Standard | Light), no browser needed:
//   node web/test/gpucaps-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers: the manual choice over the detection, the High texture rule, no WebGL2, ?models= still wins, the status line data, the change
// listeners, Sizzle's quality, and that a manual choice is never demoted by FrameWatch (models3d.js only reports it).
import assert from 'node:assert/strict';

// ---- a fake browser: localStorage, navigator, location, a canvas whose WebGL2 context reports a capable GPU
const store = new Map();
globalThis.localStorage = { getItem: (k) => (store.has(k) ? store.get(k) : null), setItem: (k, v) => store.set(k, String(v)), removeItem: (k) => store.delete(k) };
const nav = { deviceMemory: 8, hardwareConcurrency: 8 };
Object.defineProperty(globalThis, 'navigator', { value: nav, configurable: true });
let search = '';
globalThis.location = { get search() { return search; } };
let webgl2 = true;
globalThis.document = {
  createElement: () => ({
    getContext: (kind) => (kind === 'webgl2' && webgl2 ? {
      MAX_TEXTURE_SIZE: 1, RENDERER: 2, getParameter: (p) => (p === 1 ? 8192 : 'Adreno (TM) 740'), getExtension: () => null,
    } : null),
  }),
};
const caps = await import('../play/js/gpucaps.js');
const { modelsMode, graphicsPref, setGraphicsPref, onGraphicsChange, graphicsStatus, sizzleQuality, levelOf, FrameWatch } = caps;

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const benchStored = (ms, mode = 'full') => store.set('pe.models', JSON.stringify({ v: 2, mode, why: `benchmark ${ms.toFixed(1)} ms`, ms, at: Date.now(), gpu: 'Adreno (TM) 740' }));

console.log('graphics choice');
test('default is auto: the detection decides (benchmark 3 ms -> High)', () => {
  benchStored(3);
  assert.equal(graphicsPref(), 'auto');
  const st = graphicsStatus();
  assert.equal(st.level, 'high');
  assert.deepEqual(st.why, { k: 'bench', ms: 3 });
  assert.equal(st.manual, false);
});
test('auto with a slow benchmark is Light, a medium one Standard', () => {
  benchStored(20, 'light');
  assert.equal(graphicsStatus().level, 'light');
  benchStored(8);
  assert.equal(graphicsStatus().level, 'standard');
});
test('a manual choice overrides the detection, including a stored "too slow" demotion', () => {
  store.set('pe.models', JSON.stringify({ v: 2, mode: 'light', why: 'slow', at: Date.now(), gpu: 'Adreno (TM) 740', demotions: 1 }));
  assert.equal(graphicsStatus().level, 'light');
  setGraphicsPref('high');
  let d = modelsMode();
  assert.equal(d.mode, 'full'); assert.equal(d.tex, 1024); assert.equal(d.manual, true);
  setGraphicsPref('standard');
  d = modelsMode();
  assert.equal(d.mode, 'full'); assert.equal(d.tex, 512);
  setGraphicsPref('light');
  assert.equal(modelsMode().mode, 'light');
  assert.equal(graphicsStatus().why.k, 'manual');
});
nav.deviceMemory = 3;   // read once per page: a fresh module copy for a 3 GB phone
const low = await import('../play/js/gpucaps.js?lowmem');
low.staticCaps();
nav.deviceMemory = 8;
test('High keeps 512 px textures when the phone says it has under 4 GB', () => {
  low.setGraphicsPref('high');
  assert.equal(levelOf(low.modelsMode()), 'standard');
  setGraphicsPref('high');
  assert.equal(levelOf(modelsMode()), 'high');
});
test('?models= (debug) still wins over the choice; ?tex= sets the texture size', () => {
  setGraphicsPref('light');
  search = '?models=full';
  assert.equal(modelsMode().mode, 'full');
  search = '?tex=1024';
  setGraphicsPref('standard');
  assert.equal(modelsMode().tex, 1024);
  search = '';
});
test('listeners hear each change once (the views rebuild), unknown values are ignored', () => {
  const seen = [];
  const off = onGraphicsChange((v) => seen.push(v));
  setGraphicsPref('light'); setGraphicsPref('light'); setGraphicsPref('bogus'); setGraphicsPref('auto');
  off();
  setGraphicsPref('high');
  assert.deepEqual(seen, ['light', 'auto']);
  assert.equal(graphicsPref(), 'high');
});
test('Sizzle quality follows the choice', () => {
  assert.deepEqual(sizzleQuality('light'), { dprCap: 1, detail: 0 });
  assert.deepEqual(sizzleQuality('standard'), { dprCap: 1.5, detail: 1 });
  assert.deepEqual(sizzleQuality('high'), { dprCap: 2, detail: 1 });
  assert.equal(sizzleQuality('auto').dprCap, 2);       // 8 cores, 8 GB: not weak
});
test('FrameWatch still flags a slow phone (models3d.js turns that into a hint for a manual choice)', () => {
  const w = new FrameWatch(0);
  let slow = false;
  for (let i = 0; i < 60 * 8 && !slow; i++) slow = w.feed(1 / 20);
  assert.ok(slow);
});
test('no WebGL2: nothing but Light can run, and the status says why', async () => {
  // a fresh module copy (the static checks are cached per page)
  webgl2 = false;
  const fresh = await import('../play/js/gpucaps.js?nowebgl2');
  fresh.setGraphicsPref('high');
  const st = fresh.graphicsStatus();
  assert.equal(st.pref, 'high'); assert.equal(st.level, 'light'); assert.equal(st.why.k, 'noWebgl2');
  webgl2 = true;
});

await new Promise((r) => setTimeout(r, 10));
console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
