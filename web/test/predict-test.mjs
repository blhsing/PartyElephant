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
import { trapStep } from '../play/js/trapdoorphys.js';
import { bumperStep, chargeLevel } from '../play/js/bumperphys.js';
import { trapdoorOwnPredictor } from '../play/js/trapdoorpredict.js';
import { bumperOwnPredictor } from '../play/js/bumperpredict.js';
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

const trapVec = load('predict-trapdoor.json');
check('trapdoor: JS port follows the C# player: walk, lunges, pillar and wall (predict-trapdoor.json)', () => {
  assert.ok(trapVec, 'predict-trapdoor.json missing (run PredictionParityTests)');
  const s0 = trapVec.s0;
  const r = parity(trapVec, () => ({ x: s0[0], z: s0[1], vx: s0[2], vz: s0[3], yaw: s0[4], lunge: s0[5], cd: s0[6], kbx: 0, kbz: 0, ldx: 0, ldz: 0, stagger: 0, pb: 0 }),
    (s, row, tick, v) => trapStep(s, { sx: row[1], sy: row[2], b: row[3] }, { ro: v.ro, fa: 0 }), ['x', 'z', 'vx', 'vz', 'yaw', 'lunge', 'cd']);
  if (verbose) console.log('     trapdoor parity: worst', r.worst.toExponential(2), 'at tick', r.at, 'of', r.ticks);
  assert.ok(r.worst < 0.005, `worst ${r.worst} at tick ${r.at}`);
  assert.ok(trapVec.st.filter((p, i) => i && p[5] > trapVec.st[i - 1][5]).length === 2, 'lunged twice (the other presses fell in the cooldown)');
});

const bumpVec = load('predict-bumper.json');
check('bumper: JS port follows the C# ball: roll, spin, charge, dashes, the hold timeout (predict-bumper.json)', () => {
  assert.ok(bumpVec, 'predict-bumper.json missing (run PredictionParityTests)');
  const r = parity(bumpVec, () => ({ x: 0, z: 0, vx: 0, vz: 0, wx: 0, wy: 0, wz: 0, cd: 0, cdLen: 1, act: 0, charge: 0, held: false, since: 0, seen: -2147483648 }),
    (s, row) => bumperStep(s, { seq: row[0], sx: row[1], sy: row[2], b: row[3] }), ['x', 'z', 'vx', 'vz', 'wx', 'wy', 'wz']);
  if (verbose) console.log('     bumper parity: worst', r.worst.toExponential(2), 'at tick', r.at, 'of', r.ticks);
  assert.ok(r.worst < 0.005, `worst ${r.worst} at tick ${r.at}`);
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
        stats: () => own.stats(), applied: () => (own.pred.have && own.pred.hist.length ? own.pred.hist[own.pred.hist.length - 1].seq : null),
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
      assertResponse(r);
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
  assertResponse(r);
  assert.equal(r.err.snaps, 0, 'snaps');
  assert.ok(r.err.max > 0.1, 'the bumps did show up as corrections');
  assert.ok(r.jump < 0.1, `largest frame-to-frame pop ${r.jump} m`);
});

// ------------------------------------------------------------------ 2b. latency: Trapdoor Twirl
const cm = (v) => Math.round(v * 100);
function trapGame({ shoves = false } = {}) {
  const ro = 2.2 + 3 + 0.9 * Math.sqrt(6);
  let k = 3;
  const rnd = () => { k = (k * 1103515245 + 12345) & 0x7fffffff; return k / 0x7fffffff; };
  return {
    server: {
      init: () => ({ x: 4.5, z: 0, vx: 0, vz: 0, yaw: 1.57, kbx: 0, kbz: 0, lunge: 0, ldx: 0, ldz: 0, cd: 0, stagger: 0, pb: 0 }),
      step: (s, inp) => trapStep(s, inp, { ro, fa: 0 }),
      // other players pushing into ours (the server's soft pushes and an occasional light shove, unknown to the phone)
      perturb: shoves ? (s, tick) => { if (tick % 83 === 0) { const a = rnd() * Math.PI * 2; s.kbx += Math.cos(a) * 1.5; s.kbz += Math.sin(a) * 1.5; s.stagger = 6; } } : null,
      every: 4,
      view: (s, tk, ak, an, first) => ({ t: 'view', n: tk, ph: 0, a: 0, sk: 1, sw: 1571, fa: 0, p: [cm(s.x), cm(s.z), 0, Math.round(s.yaw * 1000), s.vx * s.vx + s.vz * s.vz > 0.25 ? 1 : 0],
        ...(first ? { ids: [100], sl: [0], ro, ri: 2.2, wn: 6, pr: 0 } : {}), ak, an,
        mx: [cm(s.vx), cm(s.vz), cm(s.kbx), cm(s.kbz), s.lunge, Math.round(s.ldx * 1000), Math.round(s.ldz * 1000), s.cd, s.stagger, s.pb] }),
    },
    client: () => {
      const own = trapdoorOwnPredictor({ meId: 100 });
      return {
        input: (seq, p) => own.input(seq, p), view: (m, now) => own.view(m, now),
        frame: (now) => { const d = own.own(now, null); return d ? { x: d.x, y: -d.z, vx: own.pred.shown().vx } : null; },
        stats: () => own.stats(), applied: () => (own.pred.have && own.pred.hist.length ? own.pred.hist[own.pred.hist.length - 1].seq : null),
      };
    },
    // running round the ring between spots that hop every 1.2 s (75 degrees on, so the path clears the pillar), a shove now and then
    script: (t, d) => {
      const ph = Math.floor(t / 1200), a = ph * 1.3, tg = [Math.cos(a) * 4.6, Math.sin(a) * 4.6];
      const p = d || { x: 4.5, y: 0 }, dx = tg[0] - p.x, dz = tg[1] - p.y, l = Math.hypot(dx, dz), g = Math.min(1, l / 1.2) / Math.max(l, 1e-6);
      return { sx: dx * g, sy: dz * g, b: (t % 2500) > 1900 && (t % 2500) < 1960 ? 1 : 0 };
    },
    steps: Array.from({ length: 14 }, (_, i) => 1200 * (i + 1)),
    axis: (d) => d.vx, axisIn: (p) => p.sx,
  };
}
latencySuite('trapdoor', trapGame, [[250, 0, 0, 0.12, 0.3, 0.08], [150, 30, 0, 0.3, 0.6, 0.08], [250, 60, 0, 0.45, 0.9, 0.08],
  [300, 80, 0, 0.55, 1.1, 0.09], [250, 60, 50, 0.55, 1.0, 0.08]]);
check('trapdoor: 250 ms round trip with pushes from other players: blended, not snapped', () => {
  const r = runLatency({ ...trapGame({ shoves: true }), rtt: 250, jitter: 60, ms: 20000, seed: 9 });
  latRows.push({ game: 'trapdoor+pushes', rtt: 250, jitter: 60, burstMs: 0, ...summary(r) });
  assertResponse(r);
  assert.equal(r.err.snaps, 0, 'snaps');
  assert.ok(r.jump < 0.12, `largest frame-to-frame pop ${r.jump} m`);
});

// ------------------------------------------------------------------ 2c. latency: Bumper Bash
function bumperGame({ hits = false } = {}) {
  let k = 5;
  const rnd = () => { k = (k * 1103515245 + 12345) & 0x7fffffff; return k / 0x7fffffff; };
  const mm = (v) => Math.round(v * 1000);
  return {
    server: {
      init: () => ({ x: 0, z: 0, vx: 0, vz: 0, wx: 0, wy: 0, wz: 0, cd: 0, cdLen: 1, act: 0, charge: 0, held: false, since: 0, seen: -1 }),
      step: (s, inp) => bumperStep(s, inp),
      // bumps by other balls (the server's collisions, unknown to the phone): a 2-4 m/s kick now and then
      perturb: hits ? (s, tick) => { if (tick % 131 === 0) { const a = rnd() * Math.PI * 2, v = 2 + 2 * rnd(); s.vx += Math.cos(a) * v; s.vz += Math.sin(a) * v; } } : null,
      every: 4,
      view: (s, tk, ak, an) => ({ t: 'view', k: tk, tk, r: 7, tm: tk / 60, al: 6,
        b: [[100, s.act > 0 ? 1 : 0, cm(s.x), 0, cm(s.z), cm(s.vx), cm(s.vz), Math.round((1 - s.cd / Math.max(1, s.cdLen)) * 100), Math.round(chargeLevel(s.charge) * 100)]],
        ak, an, mx: [mm(s.x), mm(s.z), mm(s.vx), mm(s.vz), cm(s.wx), cm(s.wy), cm(s.wz), s.cd, s.cdLen, s.act, s.charge, s.held ? 1 : 0, s.since] }),
    },
    client: () => {
      const own = bumperOwnPredictor({ meId: 100, snapDist: 3 });
      return {
        input: (seq, p) => own.input(seq, p), view: (m, now) => own.view(m, now),
        frame: (now) => { const d = own.own(now, null); return d ? { x: d.x, y: -d.z, vx: own.pred.shown().vx } : null; },
        stats: () => own.stats(), applied: () => (own.pred.have && own.pred.hist.length ? own.pred.hist[own.pred.hist.length - 1].seq : null),
      };
    },
    // rolling between spots on the ice that hop every 1.4 s; every 3 s a charged dash (A held 0.4 s, then released)
    script: (t, d) => {
      const ph = Math.floor(t / 1400), a = ph * 2.4, tg = [Math.cos(a) * 3, Math.sin(a) * 3];
      const p = d || { x: 0, y: 0 }, dx = tg[0] - p.x, dz = tg[1] - p.y, l = Math.hypot(dx, dz), g = Math.min(1, l / 1.5) / Math.max(l, 1e-6);
      return { sx: dx * g, sy: dz * g, b: (t % 3000) > 2200 && (t % 3000) < 2600 ? 1 : 0 };
    },
    steps: Array.from({ length: 13 }, (_, i) => 1400 * (i + 1)),
    axis: (d) => d.vx, axisIn: (p) => p.sx,
  };
}
// a dash is 5-13 m/s at once: a few ticks of jitter in when it fires move the ball half a metre or more (blended up to 3 m), and the
// dash itself is a step of up to 22 cm in the per-frame motion (the pop limit). A lunge (Trapdoor) is a 5 cm step.
latencySuite('bumper', bumperGame, [[250, 0, 0, 0.15, 0.6, 0.25], [150, 30, 0, 0.4, 2.0, 0.3], [250, 60, 0, 0.6, 2.5, 0.3],
  [300, 80, 0, 0.7, 3.0, 0.3], [250, 60, 50, 0.7, 3.0, 0.3]]);
check('bumper: 250 ms round trip with hits from other balls: blended or (big hits) snapped, never lost', () => {
  const r = runLatency({ ...bumperGame({ hits: true }), rtt: 250, jitter: 60, ms: 20000, seed: 13 });
  latRows.push({ game: 'bumper+hits', rtt: 250, jitter: 60, burstMs: 0, ...summary(r) });
  assertResponse(r);
  assert.ok(r.err.max > 0.3, 'the hits did show up as corrections');
  assert.ok(r.err.snaps <= 3, `snaps ${r.err.snaps}`);
});

function assertResponse(r) {
  assert.ok(r.response.length >= 8 && r.response.every((k) => k != null && k <= 1), `frames to the first frame drawn with the new packet: ${r.response}`);
  const ax = r.responseAxis.filter((k) => k != null).sort((a, b) => a - b);
  assert.ok(ax.length >= 3 && ax[ax.length >> 1] <= 1, `frames to a visible change (large input steps): ${r.responseAxis}`);
}
function summary(r) {
  const ax = r.responseAxis.filter((k) => k != null).sort((a, b) => a - b);
  return { respFrames: Math.max(...r.response), visFramesMedian: ax[ax.length >> 1], visFramesMax: ax[ax.length - 1], serverAnswerMs: Math.round(r.serverAnswerMs.reduce((a, b) => a + b, 0) / r.serverAnswerMs.length),
    corrMean: +(r.err.mean * 100).toFixed(1), corrP95: +(r.err.p95 * 100).toFixed(1), corrMax: +(r.err.max * 100).toFixed(1), snaps: r.err.snaps, popCm: +(r.jump * 100).toFixed(1) };
}

console.log('\nlatency runs (corrections and pops in cm; serverAnswerMs: when the first view made on the new input arrived, i.e. the old picture\'s lag before its playback delay):');
console.table(latRows);
if (failures) { console.log(`${failures} failed`); process.exit(1); }
console.log('all passed');
