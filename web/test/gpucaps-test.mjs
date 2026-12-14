// Unit tests for the phone's Graphics choice (web/play/js/gpucaps.js: Auto | High | Standard | Low | Light = "Basic"), no browser needed:
//   node web/test/gpucaps-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers: the automatic floor (a weak, slow or demoted phone gets Low, never Light; only no WebGL2 means Light), the manual choice over the
// detection (Light only when chosen), the High texture rule, ?models= still wins, the status line data, the change listeners, Sizzle's quality,
// and that a manual choice is never demoted by FrameWatch (models3d.js only reports it).
import assert from 'node:assert/strict';

// ---- a fake browser: localStorage, navigator, location, a canvas whose WebGL2 context reports a capable GPU
const store = new Map();
globalThis.localStorage = { getItem: (k) => (store.has(k) ? store.get(k) : null), setItem: (k, v) => store.set(k, String(v)), removeItem: (k) => store.delete(k) };
const nav = { deviceMemory: 8, hardwareConcurrency: 8 };
Object.defineProperty(globalThis, 'navigator', { value: nav, configurable: true });
let search = '';
globalThis.location = { get search() { return search; } };
let webgl2 = true, gpuName = 'Adreno (TM) 740';
globalThis.document = {
  createElement: () => ({
    getContext: (kind) => (kind === 'webgl2' && webgl2 ? {
      MAX_TEXTURE_SIZE: 1, RENDERER: 2, getParameter: (p) => (p === 1 ? 8192 : gpuName), getExtension: () => null,
    } : null),
  }),
};
const caps = await import('../play/js/gpucaps.js');
const { modelsMode, graphicsPref, setGraphicsPref, onGraphicsChange, graphicsStatus, sizzleQuality, levelOf, FrameWatch } = caps;

let passed = 0, failed = 0;
const test = async (name, fn) => { try { await fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const benchStored = (ms, mode = 'full') => store.set('pe.models', JSON.stringify({ v: 3, mode, why: `benchmark ${ms.toFixed(1)} ms`, ms, at: Date.now(), gpu: 'Adreno (TM) 740' }));

console.log('graphics choice');
await test('default is auto: the detection decides (benchmark 3 ms -> High)', () => {
  benchStored(3);
  assert.equal(graphicsPref(), 'auto');
  const st = graphicsStatus();
  assert.equal(st.level, 'high');
  assert.deepEqual(st.why, { k: 'bench', ms: 3 });
  assert.equal(st.manual, false);
});
await test('auto with a slow benchmark is Low (the same models, reduced), a medium one Standard', () => {
  benchStored(20, 'low');
  const st = graphicsStatus();
  assert.equal(st.level, 'low');
  assert.equal(st.decision.mode, 'full'); assert.equal(st.decision.lite, true); assert.equal(st.decision.tex, 512);
  assert.deepEqual(st.why, { k: 'bench', ms: 20 });
  benchStored(8);
  assert.equal(graphicsStatus().level, 'standard');
});
await test('probeModels: a benchmark over BENCH_MAX_MS or a failed one stores Low, never Light', async () => {
  const fresh = await import('../play/js/gpucaps.js?probe');
  store.delete('pe.models');
  // no real GPU here: the benchmark's fake context has no programs -> null -> "benchmark failed" (its console warning muted)
  const warn = console.warn; console.warn = () => { };
  const d = await fresh.probeModels(true).finally(() => { console.warn = warn; });
  assert.equal(fresh.levelOf(d), 'low'); assert.equal(d.why, 'benchmark failed');
  assert.equal(JSON.parse(store.get('pe.models')).mode, 'low');
});
await test('an old v2 record (which could say light) is ignored: the probe decides again', () => {
  store.set('pe.models', JSON.stringify({ v: 2, mode: 'light', why: 'benchmark 20.0 ms', ms: 20, at: Date.now(), gpu: 'Adreno (TM) 740' }));
  const d = modelsMode();
  assert.notEqual(levelOf(d), 'light'); assert.equal(d.pending, true);
});
await test('a stored "too slow while playing" demotion is Low, not Light', () => {
  caps.demoteModels('slow');
  const st = graphicsStatus();
  assert.equal(st.level, 'low'); assert.equal(st.why.k, 'slow');
  assert.equal(JSON.parse(store.get('pe.models')).demotions, 1);
});
await test('a manual choice overrides the detection, including a stored "too slow" demotion', () => {
  store.set('pe.models', JSON.stringify({ v: 3, mode: 'low', why: 'slow', at: Date.now(), gpu: 'Adreno (TM) 740', demotions: 1 }));
  assert.equal(graphicsStatus().level, 'low');
  setGraphicsPref('high');
  let d = modelsMode();
  assert.equal(d.mode, 'full'); assert.equal(d.tex, 1024); assert.equal(d.manual, true);
  setGraphicsPref('standard');
  d = modelsMode();
  assert.equal(d.mode, 'full'); assert.equal(d.tex, 512);
  setGraphicsPref('low');
  d = modelsMode();
  assert.equal(levelOf(d), 'low'); assert.equal(d.manual, true);
  setGraphicsPref('light');
  assert.equal(modelsMode().mode, 'light');
  assert.equal(graphicsStatus().level, 'light');
  assert.equal(graphicsStatus().why.k, 'manual');
});
nav.deviceMemory = 3;   // read once per page: a fresh module copy for a 3 GB phone
const low = await import('../play/js/gpucaps.js?lowmem');
low.staticCaps();
nav.deviceMemory = 8;
await test('auto on a phone that fails the static checks (3 GB) is Low, never Light', () => {
  low.setGraphicsPref('auto');
  const st = low.graphicsStatus();
  assert.equal(st.level, 'low'); assert.deepEqual(st.why, { k: 'memory', gb: '3' });
  low.setGraphicsPref('light');
  assert.equal(low.graphicsStatus().level, 'light');           // ... unless the player picks Basic
});
await test('High keeps 512 px textures when the phone says it has under 4 GB', () => {
  low.setGraphicsPref('high');
  assert.equal(levelOf(low.modelsMode()), 'standard');
  setGraphicsPref('high');
  assert.equal(levelOf(modelsMode()), 'high');
});
await test('?models= (debug) still wins over the choice; ?tex= sets the texture size', () => {
  setGraphicsPref('light');
  search = '?models=full';
  assert.equal(modelsMode().mode, 'full');
  search = '?models=low';
  assert.equal(levelOf(modelsMode()), 'low');
  search = '?tex=1024';
  setGraphicsPref('standard');
  assert.equal(modelsMode().tex, 1024);
  search = '';
});
await test('listeners hear each change once (the views rebuild), unknown values are ignored', () => {
  const seen = [];
  const off = onGraphicsChange((v) => seen.push(v));
  setGraphicsPref('light'); setGraphicsPref('light'); setGraphicsPref('bogus'); setGraphicsPref('auto');
  off();
  setGraphicsPref('high');
  assert.deepEqual(seen, ['light', 'auto']);
  assert.equal(graphicsPref(), 'high');
});
await test('Sizzle quality follows the choice', () => {
  assert.deepEqual(sizzleQuality('light'), { dprCap: 1, detail: 0 });
  assert.deepEqual(sizzleQuality('low'), { dprCap: 1.25, detail: 1 });
  assert.deepEqual(sizzleQuality('standard'), { dprCap: 1.5, detail: 1 });
  assert.deepEqual(sizzleQuality('high'), { dprCap: 2, detail: 1 });
  assert.equal(sizzleQuality('auto').dprCap, 2);       // 8 cores, 8 GB: not weak
});
await test('FrameWatch still flags a slow phone (models3d.js turns that into a hint for a manual choice)', () => {
  const w = new FrameWatch(0);
  let slow = false;
  for (let i = 0; i < 60 * 8 && !slow; i++) slow = w.feed(1 / 20);
  assert.ok(slow);
});
await test('no WebGL2: nothing but Light can run (the one automatic Light), and the status says why', async () => {
  // a fresh module copy (the static checks are cached per page)
  webgl2 = false;
  const fresh = await import('../play/js/gpucaps.js?nowebgl2');
  fresh.setGraphicsPref('high');
  let st = fresh.graphicsStatus();
  assert.equal(st.pref, 'high'); assert.equal(st.level, 'light'); assert.equal(st.why.k, 'noWebgl2');
  fresh.setGraphicsPref('auto');
  st = fresh.graphicsStatus();
  assert.equal(st.level, 'light'); assert.equal(st.why.k, 'noWebgl2'); assert.equal(st.manual, false);
  webgl2 = true;
});
await test('auto never yields Light with WebGL2, whatever the static checks, benchmark or demotion say', async () => {
  const cases = [[{ deviceMemory: 2, hardwareConcurrency: 8 }, 'Adreno (TM) 740'], [{ deviceMemory: 8, hardwareConcurrency: 2 }, 'Adreno (TM) 740'],
    [{ deviceMemory: 8, hardwareConcurrency: 8 }, 'Mali-G52'], [{ deviceMemory: 8, hardwareConcurrency: 8 }, 'Google SwiftShader']];
  let n = 0;
  for (const [nv, gpu] of cases) {
    Object.assign(nav, nv); gpuName = gpu;
    const m = await import('../play/js/gpucaps.js?static' + n++);
    m.setGraphicsPref('auto');
    for (const rec of [null, { mode: 'low', why: 'benchmark 40.0 ms', ms: 40 }, { mode: 'low', why: 'slow', demotions: 3 }, { mode: 'full', why: 'benchmark 2.0 ms', ms: 2 }]) {
      if (rec) store.set('pe.models', JSON.stringify({ v: 3, at: Date.now(), gpu, ...rec })); else store.delete('pe.models');
      const d = m.modelsMode();
      assert.equal(d.mode, 'full', JSON.stringify([nv, gpu, rec]));
      assert.equal(m.levelOf(d), 'low', JSON.stringify([nv, gpu, rec]));   // failing a static check: Low even with a fast stored benchmark
    }
  }
  Object.assign(nav, { deviceMemory: 8, hardwareConcurrency: 8 }); gpuName = 'Adreno (TM) 740';
});

await new Promise((r) => setTimeout(r, 10));
console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
