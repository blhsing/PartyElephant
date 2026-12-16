// Own-avatar prediction on the online phones (web/play/js/ownpredict.js and the per-game glue):
//   1. parity: the JS movement ports replay the scripted inputs of web/test/predict-*.json (made by the C# sims,
//      tests/PartyElephant.Tests/PredictionParityTests.cs) and must follow the C# trajectories tick by tick (cm-level);
//   2. latency: under a simulated 150-300 ms round trip with jitter (and the HTTP tunnel's bursts) the drawn own avatar answers an
//      input on the frame it is sent or the next one, and the server's corrections stay small, with no snaps in normal play.
// node web/test/predict-test.mjs [--verbose]
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { glideStep, radiusAt, startRadius } from '../play/js/glidephys.js';
import { glideOwnPredictor } from '../play/js/glidepredict.js';
import { OwnPredictor } from '../play/js/ownpredict.js';
import { runLatency } from './predict-harness.mjs';

const verbose = process.argv.includes('--verbose');
const load = (name) => { const f = new URL('./' + name, import.meta.url); return fs.existsSync(f) ? JSON.parse(fs.readFileSync(f, 'utf8')) : null; };
let failures = 0;
const check = (name, fn) => { try { fn(); console.log('ok   ' + name); } catch (e) { failures++; console.log('FAIL ' + name + '\n     ' + (e && e.message)); } };

// ------------------------------------------------------------------ 1. parity with the C# sims
function parity(vec, init, step, fields) {
  const s = init(vec);
  let worst = 0, at = -1;
  for (let t = 0; t < vec.in.length; t++) {
    step(s, vec.in[t], t + 1, vec);
    const want = vec.st[t];
    for (let k = 0; k < fields.length; k++) {
      const e = Math.abs(s[fields[k]] - want[k]);
      if (e > worst) { worst = e; at = t; }
    }
  }
  return { worst, at, ticks: vec.in.length };
}

const glideVec = load('predict-glide.json');
check('glide: JS port follows the C# glider (predict-glide.json)', () => {
  assert.ok(glideVec, 'predict-glide.json missing (run PredictionParityTests)');
  const r = parity(glideVec, () => ({ x: 0, y: 0, vx: 0, vy: 0 }),
    (s, row, tick, v) => glideStep(s, { tx: row[1], ty: row[2] }, radiusAt(v.r0, tick, v.practice)), ['x', 'y', 'vx', 'vy']);
  if (verbose) console.log('     glide parity: worst', r.worst.toExponential(2), 'at tick', r.at, 'of', r.ticks);
  assert.ok(Math.abs(glideVec.r0 - startRadius(1)) < 1e-5, 'start radius');
  assert.ok(r.worst < 0.005, `worst ${r.worst} m (or m/s) at tick ${r.at}`);
  // the wall was touched and the slalom ran (so the test covers more than a straight line)
  assert.ok(glideVec.st.some((p) => Math.hypot(p[0], p[1]) > radiusAt(glideVec.r0, 60) - 0.51), 'reached the tunnel wall');
});

// ------------------------------------------------------------------ predictor unit checks
check('predictor: replays the packets after the acknowledged one (exact when nothing else happened)', () => {
  const step = (s, inp) => { s.vx += (inp.tx * 7 - s.vx) * 0.1; s.x += s.vx / 60; };
  const p = new OwnPredictor({ step, pos: (s) => [s.x], vis: ['x', 'vx'] });
  const truth = { x: 0, vx: 0 }, hist = [];
  p.input(1, { tx: 0 });
  p.server({ x: 0, vx: 0 }, 0, 0, 100, 0);
  let now = 0, seq = 1;
  p.advance(0);
  for (let t = 0; t < 60; t++) {
    if (t % 3 === 0) p.input(++seq, { tx: Math.sin(t / 7) });
    now += 1000 / 60; p.advance(now);
    hist.push({ seq: p.seq, tx: p.inp.tx });
  }
  // the server ran the same packets, one per local tick, and reports tick 30 (packet hist[29].seq, run = how long it had run)
  for (let t = 0; t < 30; t++) step(truth, { tx: hist[t].tx });
  let run = 0; for (let t = 29; t >= 0 && hist[t].seq === hist[29].seq; t--) run++;
  const before = { ...p.cur };
  const r = p.server({ ...truth }, hist[29].seq, run, 130, now);
  assert.ok(r && !r.snap, 'no snap');
  assert.ok(Math.abs(p.cur.x - before.x) < 1e-9 && r.err < 1e-9, `replay reproduces the prediction (err ${r.err})`);
  assert.equal(Math.round(p.serverTick()), 160, 'server clock');
});

check('predictor: a correction fades out in ~150 ms (no pop), a large one snaps', () => {
  const step = (s) => { s.x += s.vx / 60; };
  const p = new OwnPredictor({ step, pos: (s) => [s.x], vis: ['x'], snapDist: 1.5, blendMs: 150 });
  p.input(1, {});
  p.server({ x: 0, vx: 0 }, 0, 0, 10, 0);
  let now = 0;
  for (let t = 0; t < 10; t++) { now += 1000 / 60; p.advance(now); }
  const shown0 = p.shown().x;
  p.server({ x: 0.3, vx: 0 }, 1, 10, 20, now);                // the server says 30 cm off: blended
  assert.ok(Math.abs(p.shown().x - shown0) < 1e-9, 'no pop at the correction');
  for (let t = 0; t < 9; t++) { now += 1000 / 60; p.advance(now); }
  assert.ok(Math.abs(p.shown().x - 0.3) < 0.03, `faded within 150 ms (${p.shown().x})`);
  p.server({ x: 5, vx: 0 }, 1, 20, 30, now);                  // 4.7 m: snaps
  assert.ok(Math.abs(p.shown().x - 5) < 1e-9, 'snapped');
  assert.equal(p.errorStats().snaps, 1);
});

// ------------------------------------------------------------------ 2. latency: Glide
function glideGame({ bumps = false } = {}) {
  const r0 = startRadius(6);
  const kick = rngKick(11);
  return {
    server: {
      init: () => ({ x: 0, y: 0, vx: 0, vy: 0 }),
      step: (s, inp, tick) => glideStep(s, inp, radiusAt(r0, tick)),
      // other gliders bumping into ours now and then (the server's soft bumps, unknown to the phone)
      perturb: bumps ? (s, tick) => { if (tick % 97 === 0) { const k = kick(); s.vx += k[0]; s.vy += k[1]; } } : null,
      every: 5,
      view: (s, tk, ak, an, first) => ({ t: 'view', tk, me: 100, r: Math.round(radiusAt(r0, tk) * 100), ...(first ? { r0: Math.round(r0 * 100), ro: [] } : {}),
        g: [100, Math.round(s.x * 100), Math.round(s.y * 100), 0, 0, 0, 3, 0], ak, an, mv: [Math.round(s.vx * 100), Math.round(s.vy * 100)] }),
    },
    client: () => {
      const own = glideOwnPredictor({});
      let lastFrame = null;
      return {
        input: (seq, p) => own.input(seq, p),
        view: (m, now) => own.view(m, now),
        frame: (now) => { own.clock(now); const d = own.own(now, null); if (d) { lastFrame = { ...d, vx: own.pred.shown().vx }; } return d ? lastFrame : null; },
        stats: () => own.stats(),
      };
    },
    // a player steering by what is on screen: toward a gap that hops to the other side of the tunnel every 1.5 s (a hard tilt),
    // with a little hand wobble
    script: (t, d) => {
      const ph = Math.floor(t / 1500), tg = [ph % 2 ? 2.2 : -2.2, 1.6 * Math.sin(ph * 1.3)];
      const p = d || { x: 0, y: 0 }, cl = (v) => Math.max(-0.6, Math.min(0.6, v));
      return { tx: cl(0.45 * (tg[0] - p.x) + 0.03 * Math.sin(t / 90)), ty: cl(0.45 * (tg[1] - p.y) + 0.03 * Math.cos(t / 110)) };
    },
    steps: Array.from({ length: 12 }, (_, i) => 1500 * (i + 1)),
    axis: (d) => d.vx, axisIn: (p) => p.tx,
  };
}
function rngKick(seed) { let s = seed; return () => { s = (s * 1103515245 + 12345) & 0x7fffffff; const a = (s / 0x7fffffff) * Math.PI * 2; return [Math.cos(a) * 1.5, Math.sin(a) * 1.5]; }; }

// The corrections are the server's truth: it runs the newest packet that has arrived on each tick, so uplink jitter changes how
// long each packet runs there (±60 ms of jitter: up to ~7 ticks), which no phone can know in advance. Without jitter they are ~1 cm
// (a frame drifting across a tick boundary); they grow with the jitter, and are blended, never snapped. Limits per run: [round trip,
// jitter, uplink burst ms, p95 limit m, max limit m, pop limit m].
const latRows = [];
function latencySuite(name, game, runs) {
  for (const [rtt, jitter, burstMs, p95, max, pop] of runs) {
    check(`${name}: ${rtt} ms round trip, ±${jitter} ms jitter${burstMs ? `, uplink in ${burstMs} ms bursts` : ''}: instant answer, small blended corrections, no snaps`, () => {
      const r = runLatency({ ...game(), rtt, jitter, burstMs, ms: 20000, seed: rtt + jitter + burstMs });
      latRows.push({ game: name, rtt, jitter, burstMs, ...summary(r) });
      assert.ok(r.response.every((k) => k != null && k <= 1), `response frames ${r.response}`);
      assert.equal(r.err.snaps, 0, 'snaps');
      assert.ok(r.err.p95 < p95, `p95 correction ${r.err.p95} m`);
      assert.ok(r.err.max < max, `max correction ${r.err.max} m`);
      assert.ok(r.jump < pop, `largest frame-to-frame pop ${r.jump} m`);
    });
  }
}
latencySuite('glide', glideGame, [[250, 0, 0, 0.12, 0.3, 0.04], [150, 30, 0, 0.35, 0.6, 0.06], [250, 60, 0, 0.5, 1.0, 0.08],
  [300, 80, 0, 0.6, 1.2, 0.08], [250, 60, 50, 0.6, 1.0, 0.08]]);
check('glide: 250 ms round trip with bumps from other gliders: blended, not snapped', () => {
  const r = runLatency({ ...glideGame({ bumps: true }), rtt: 250, jitter: 60, ms: 20000, seed: 5 });
  latRows.push({ game: 'glide+bumps', rtt: 250, jitter: 60, burstMs: 0, ...summary(r) });
  assert.ok(r.response.every((k) => k != null && k <= 1), `response frames ${r.response}`);
  assert.equal(r.err.snaps, 0, 'snaps');
  assert.ok(r.err.max > 0.1, 'the bumps did show up as corrections');
  assert.ok(r.jump < 0.1, `largest frame-to-frame pop ${r.jump} m`);
});

function summary(r) {
  return { respFrames: Math.max(...r.response), serverAnswerMs: Math.round(r.serverAnswerMs.reduce((a, b) => a + b, 0) / r.serverAnswerMs.length),
    corrMean: +(r.err.mean * 100).toFixed(1), corrP95: +(r.err.p95 * 100).toFixed(1), corrMax: +(r.err.max * 100).toFixed(1), snaps: r.err.snaps, popCm: +(r.jump * 100).toFixed(1) };
}

console.log('\nlatency runs (corrections and pops in cm; serverAnswerMs: when the first view made on the new input arrived, i.e. the old picture\'s lag before its playback delay):');
console.table(latRows);
if (failures) { console.log(`${failures} failed`); process.exit(1); }
console.log('all passed');
