// Sizzle Cube's own-pan prediction on the phone (web/play/js/sizzlepredict.js):
//   1. Parity of the JS physics port with the C# sim (web/test/sizzle-vectors.json from tools/sizzle-phone): whole runs from the first
//      state, and short runs (0.5 s, a slow round trip's worth) restarted from every exported server state, the way the predictor replays.
//   2. Latency: a simulated server (the JS port, 60 Hz, latest input wins, `sz` every 50 ms with ph / ak / an) behind a network of
//      150..300 ms round trip with jitter and loss. Measures how late the shown pan follows a tilt and a flick, before (the old interpolated
//      stream, SzStream) and with the predictor, and how big its corrections are.
// node web/test/sizzle-test.mjs [--verbose]
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { PanSim, SzStream, SizzlePredictor, ShownPose, qangle, qnorm, HZ, RIM_R, ST_LOST, ST_PLAY, PREDICTED_EVENTS } from '../play/js/sizzlepredict.js';

const verbose = process.argv.includes('--verbose');
const V = JSON.parse(fs.readFileSync(new URL('sizzle-vectors.json', import.meta.url), 'utf8'));
let failed = 0;
const check = (ok, what, detail = '') => { console.log((ok ? 'ok   ' : 'FAIL ') + what + (detail ? '  ' + detail : '')); if (!ok) failed++; };
const S = V.scale;

// ---------------------------------------------------------------- 1. parity
const poseErr = (sim, row) => {
  const ph = sim.ph;
  const dx = Math.hypot(ph.X[0] - row[0] / S, ph.X[1] - row[1] / S, ph.X[2] - row[2] / S);
  const dq = qangle(ph.Q, qnorm([row[3] / S, row[4] / S, row[5] / S, row[6] / S]));
  const pa = ph.pa();
  const dpa = Math.max(...pa.map((v, i) => Math.abs(v - row[7 + i] / S)));
  return { dx, dq, dpa };
};
const inputOf = (r) => ({ tx: r[0], ty: r[1], f: r[2], seq: r[3], b: r[4] | 0 });

function parityRun(sc) {
  const sim = new PanSim();
  const st0 = sc.states[0];
  sim.load(st0.ph, 0);
  const byT = new Map(sc.states.map((s) => [s.t, s]));
  const reset = new Set(sc.events.filter((e) => e[1] === 'newcube' || e[1] === 'done').map((e) => e[0]));
  let prev = -1e9, maxDx = 0, maxDq = 0, maxDpa = 0, sumDx = 0, firstBad = -1;
  const evJs = [];
  for (let t = 1; t <= sc.inputs.length; t++) {
    const inp = inputOf(sc.inputs[t - 1]);
    const ev = [];
    sim.step(inp, prev, ev); prev = inp.seq;
    for (const e of ev) evJs.push([t, e.k]);
    if (reset.has(t)) { const s = byT.get(t); sim.load(s.ph, s.s); continue; }   // the server's cube: a new one (random turn) or all done
    const e = poseErr(sim, sc.poses[t - 1]);
    maxDx = Math.max(maxDx, e.dx); maxDq = Math.max(maxDq, e.dq); maxDpa = Math.max(maxDpa, e.dpa); sumDx += e.dx;
    if (firstBad < 0 && e.dx > 0.01) firstBad = t;
  }
  // the pan's cosmetic events on the same tick (± 2)
  const evCs = sc.events.filter((e) => PREDICTED_EVENTS.has(e[1]) || e[1] === 'lost').map((e) => [e[0], e[1]]);
  let evMiss = 0;
  for (const [t, k] of evCs) if (!evJs.some(([tj, kj]) => kj === k && Math.abs(tj - t) <= 2)) evMiss++;
  return { name: sc.name, ticks: sc.inputs.length, meanDx: sumDx / sc.inputs.length, maxDx, maxDq, maxDpa, firstBad, events: evCs.length, evMiss };
}

/** From every exported state: load, run `n` ticks on the logged inputs, compare with the C# pose there. */
function restartRuns(sc, n = 30) {
  const errs = [], rots = [], pans = [];
  const reset = sc.events.filter((e) => e[1] === 'newcube' || e[1] === 'done').map((e) => e[0]);
  for (const st of sc.states) {
    if (st.t + n > sc.inputs.length) break;
    if (reset.some((t) => t > st.t && t <= st.t + n)) continue;
    const sim = new PanSim();
    sim.load(st.ph, st.s ?? 0);
    let prev = st.t > 0 ? sc.inputs[st.t - 1][3] : -1e9;
    for (let t = st.t + 1; t <= st.t + n; t++) { const inp = inputOf(sc.inputs[t - 1]); sim.step(inp, prev, null); prev = inp.seq; }
    const e = poseErr(sim, sc.poses[st.t + n - 1]);
    errs.push(e.dx); rots.push(e.dq); pans.push(e.dpa);
  }
  const q = (a, p) => { const s = a.slice().sort((x, y) => x - y); return s.length ? s[Math.min(s.length - 1, Math.floor(s.length * p))] : 0; };
  return { n: errs.length, p50: q(errs, 0.5), p95: q(errs, 0.95), max: q(errs, 1), rotP95: q(rots, 0.95), panMax: q(pans, 1) };
}

console.log('-- parity: JS port against the C# sim (units: 1 = 30 cm; rad)');
const R = V.scenarios.map(parityRun);
for (const r of R) console.log(`   ${r.name.padEnd(12)} ${r.ticks} ticks  mean ${r.meanDx.toFixed(5)}  max ${r.maxDx.toFixed(4)}  rot max ${r.maxDq.toFixed(4)}  pan max ${r.maxDpa.toFixed(5)}  events ${r.events - r.evMiss}/${r.events}${r.firstBad >= 0 ? '  first > 1 cm at tick ' + r.firstBad : ''}`);
// the pan follows the inputs exactly (no contacts): tight; the cube runs free over whole scenarios (seconds of tumbling, float vs double):
// it may drift, but a whole run stays within a few cm and the cosmetic events land on the same ticks
for (const r of R) check(r.maxDpa < 0.002, `${r.name}: pan pose matches the C# sim`, r.maxDpa.toFixed(5));
for (const r of R) check(r.evMiss <= Math.max(0, Math.floor(r.events * 0.1)), `${r.name}: flips, hits, landings and losses on the same ticks`, `${r.events - r.evMiss}/${r.events}`);
const RR = V.scenarios.map((sc) => ({ name: sc.name, ...restartRuns(sc) }));
console.log('-- parity from the server\'s exported state, 30 ticks on (0.5 s: what one replay covers on a slow link)');
for (const r of RR) console.log(`   ${r.name.padEnd(12)} ${r.n} restarts  p50 ${r.p50.toFixed(5)}  p95 ${r.p95.toFixed(5)}  max ${r.max.toFixed(4)}  rot p95 ${r.rotP95.toFixed(4)}  pan max ${r.panMax.toFixed(5)}`);
const all = RR.reduce((a, r) => a.concat([r.p95]), []);
check(Math.max(...all) < 0.01, 'replays from the server state: p95 under 3 mm', Math.max(...all).toFixed(5));
check(Math.max(...RR.map((r) => r.max)) < 0.12, 'replays from the server state: never a snap-sized miss', Math.max(...RR.map((r) => r.max)).toFixed(4));

// ---------------------------------------------------------------- 2. latency
/** Seeded random (mulberry32). */
function rng(seed) { let a = seed >>> 0; return () => { a = (a + 0x6D2B79F5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; }; }
const M = (v) => Math.round(v * 1000);

/**
 * One simulated session. script(tMs) -> {tx, ty, flick}. Returns per-frame records of the shown pan (old stream and predictor) and of
 * the ideal pan (the same sim run on the phone's own inputs with no network at all).
 */
// serverFlick: what the server makes of a flick (a stand-in for a fling the phone and the server see differently); newCube: a lost cube
// is replaced after 66 ticks as SizzleCube.NewCube does, and the cook levels `c` reset (the cube starts seared: cook0)
// stalls: [[startMs, lengthMs], ...] the server process freezes (the shared online instance): no ticks, no input taken, no views; then
// OnlineGameHost.RunLoop catches up 6 ticks per pass (each pass takes the queued packets first: the newest wins) and gives up on time
// more than 30 ticks behind. flickMode: 'hold4' (a flick rides 4 packets, the old phone) or 'serial' (numbered, repeated until a view
// acknowledges it, controllers.js)
function simulate({ rttMs, jitterMs, loss = 0, viewMs = 50, durationMs = 8000, script, seed = 1, serverFlick = (g) => g, newCube = false, cook0 = [0, 0, 0, 0, 0, 0], stalls = [], flickMode = 'serial' }) {
  const stalled = (t) => stalls.some(([a, d]) => t >= a && t < a + d);
  let flSerial = 0, fl = null, ackSeen = 0, srvTosses = 0, phoneFlicks = 0;
  let srvC = cook0.slice(), lostTicks = 0, gen = 0, srvLosses = 0;
  const sel = new ShownPose();
  const rand = rng(seed);
  const server = new PanSim(), ideal = new PanSim();
  const pred = new SizzlePredictor(), stream = new SzStream(130);
  const upQ = [], downQ = [];
  let seq = 0, lastBody = '', lastSentAt = -1e9, flickHold = 0, flickVal = 0;
  let srvInput = { tx: 0, ty: 0, f: 0, seq: 0 }, srvRun = 0, srvPrev = -1, srvTick = 0, lastViewAt = -1e9;
  let idealPrev = -1, idealCur = { tx: 0, ty: 0, f: 0, seq: 0 };
  const frames = [];
  const oneWay = () => rttMs / 2 + rand() * jitterMs;
  const srvPhase = rand() * 16.67, inPhase = rand() * 16.67;
  let nextSrv = srvPhase, nextIn = inPhase, nextFrame = 0;
  const pendingFlick = { g: 0 };
  for (let now = 0; now <= durationMs; now += 1) {
    // ---- the phone's input loop (~60/s; a changed packet always goes, an unchanged one every 66 ms; a flick rides 4 packets)
    if (now >= nextIn) {
      nextIn += 16.67;
      const c = script(now);
      if (c.flick) { pendingFlick.g = c.flick; phoneFlicks++; }
      const r = (v) => Math.round(v * 1000) / 1000;
      let f, b = 0;
      if (flickMode === 'serial') {
        if (pendingFlick.g > 0) { flSerial = flSerial % 255 + 1; fl = { g: pendingFlick.g, serial: flSerial, first: 0 }; pendingFlick.g = 0; }
        if (fl && fl.first && ackSeen >= fl.first) fl = null;
        f = fl ? fl.g : 0; b = fl ? fl.serial : 0;
      } else {
        if (pendingFlick.g > 0) { flickVal = pendingFlick.g; flickHold = 4; pendingFlick.g = 0; }
        f = flickHold > 0 ? flickVal : 0;
      }
      const body = `${r(c.tx)},${r(c.ty)},${f},${b}`;
      if (body !== lastBody || flickHold > 0 || now - lastSentAt >= 66) {
        const pkt = { seq: ++seq, tx: r(c.tx), ty: r(c.ty), f, b };
        if (fl && !fl.first) fl.first = pkt.seq;
        if (flickHold > 0) flickHold--;
        lastBody = body; lastSentAt = now;
        pred.sent(pkt, now);
        idealCur = pkt;
        if (rand() >= loss) upQ.push({ at: now + oneWay(), pkt });
      }
    }
    // ---- the network up: the server keeps the newest by seq
    if (!stalled(now)) for (let i = upQ.length - 1; i >= 0; i--) if (upQ[i].at <= now) { const p = upQ[i].pkt; if (p.seq > srvInput.seq) srvInput = p; upQ.splice(i, 1); }
    // ---- server tick (60 Hz) and its view (every viewMs)
    for (let pass = 0; !stalled(now) && now >= nextSrv && pass < 6; pass++) {
      nextSrv += 1000 / HZ;
      srvTick++;
      srvRun = srvInput.seq !== srvPrev ? 1 : Math.min(30, srvRun + 1);
      const sev = [];
      server.step(srvInput.f ? { ...srvInput, f: serverFlick(srvInput.f) } : srvInput, srvPrev, sev); srvPrev = srvInput.seq;
      srvTosses += sev.filter((e) => e.k === 'flip' || e.k === 'hop').length;
      if (server.st === ST_LOST && lostTicks === 0) srvLosses++;
      if (newCube && server.st === ST_LOST && ++lostTicks >= 66) {
        lostTicks = 0; gen++; srvC = [0, 0, 0, 0, 0, 0];
        const ph = server.ph; ph.reset(); ph.X = [ph.X[0], ph.X[1] + 0.3, ph.X[2]]; ph.Touching = 0;
        server.st = ST_PLAY; server.resting = false; server.airborne = false; server.dropping = true; server.restTicks = 0;
      }
      idealCur && ideal.step(idealCur, idealPrev, null); idealPrev = idealCur.seq;
      if (now - lastViewAt >= viewMs) {
        lastViewAt = now;
        const ph = server.ph;
        const m = { k: srvTick, s: server.code(), f: server.down, q: ph.Q.map(M), p: ph.X.map(M), pa: ph.pa().map(M), c: srvC.slice(), nd: 0, oi: 0, g: gen, ph: ph.exportState(server.restBits()), ak: srvInput.seq, an: srvRun, hf: server.heldTicks > 0 ? [Math.round(server.heldF * 100), server.heldTicks] : undefined };
        if (rand() >= loss) downQ.push({ at: now + oneWay(), m: JSON.parse(JSON.stringify(m)) });
      }
    }
    if (!stalled(now) && now - nextSrv > 30 * 1000 / HZ) nextSrv = now;   // far behind: RunLoop gives the time up
    // ---- the network down (unordered: a late packet is superseded)
    for (let i = 0; i < downQ.length; i++) if (downQ[i].at <= now) { const { m } = downQ[i]; downQ.splice(i--, 1); if (stream.feed(m, now)) pred.onServer(m, now); if (m.ak > ackSeen) ackSeen = m.ak; }
    // ---- the phone draws (30 fps)
    if (now >= nextFrame) {
      nextFrame += 1000 / 30;
      pred.advance(now);
      const d = pred.display(now), o = stream.sample(now);
      const shown = o ? sel.pick(o, d, now) : null;
      frames.push({ now, pred: d, old: o, shown, oc: o && o.c, os: o && o.s, ideal: { pa: ideal.ph.pa(), p: ideal.ph.X.slice(), q: ideal.ph.Q.slice() }, server: { pa: server.ph.pa(), p: server.ph.X.slice() } });
    }
  }
  return { frames, pred, srvTosses, phoneFlicks, srvLosses };
}

/** First frame time at/after t0 when f(frame) holds. */
const when = (frames, t0, f) => { for (const fr of frames) if (fr.now >= t0 && f(fr)) return fr.now; return Infinity; };
const panTilt = (pa) => (pa ? Math.hypot(pa[0], pa[1]) : 0);

const LINKS = [
  { name: 'rtt 150 ms, jitter 30', rttMs: 150, jitterMs: 30 },
  { name: 'rtt 220 ms, jitter 60', rttMs: 220, jitterMs: 60, loss: 0.02 },
  { name: 'rtt 300 ms, jitter 80, 5% loss', rttMs: 300, jitterMs: 80, loss: 0.05 },
];
// a tilt step at 2 s (level -> 0.8, the pan tilts ~15 deg) and back at 4 s; a flick at 6 s
const stepScript = (t) => ({ tx: t >= 2000 && t < 4000 ? 0.8 : 0, ty: 0, flick: t >= 6000 && t < 6017 ? 1.9 : 0 });
console.log('-- latency of the shown pan behind the ideal (no network) pan, ms; old = interpolated stream, new = predictor');
const lat = [];
for (const L of LINKS) {
  const runs = [1, 2, 3, 4, 5].map((seed) => simulate({ ...L, script: stepScript, seed }));
  const one = (fr, key, t0, thr) => when(fr, t0, (x) => x[key] && panTilt(x[key].pa) >= thr) - when(fr, t0, (x) => panTilt(x.ideal.pa) >= thr);
  const lift = (fr, key) => when(fr, 6000, (x) => x[key] && x[key].pa[3] > (x.ideal.pa[3] < 0 ? 0 : 0) && x[key].p[1] > 0.2) - when(fr, 6000, (x) => x.ideal.p[1] > 0.2);
  const firstMove = (fr, key) => when(fr, 2000, (x) => x[key] && panTilt(x[key].pa) > 0.005) - 2000;
  const r = {
    name: L.name,
    oldTilt: runs.map((x) => one(x.frames, 'old', 2000, 0.12)), newTilt: runs.map((x) => one(x.frames, 'pred', 2000, 0.12)),
    oldMove: runs.map((x) => firstMove(x.frames, 'old')), newMove: runs.map((x) => firstMove(x.frames, 'pred')),
    oldToss: runs.map((x) => lift(x.frames, 'old')), newToss: runs.map((x) => lift(x.frames, 'pred')),
    err: runs.map((x) => x.pred.errorStats()),
    // how far the shown cube is from the ideal one, per frame (cm), after the start
    gap: runs.flatMap((x) => x.frames.filter((f) => f.now > 1000 && f.pred).map((f) => Math.hypot(f.pred.p[0] - f.ideal.p[0], f.pred.p[1] - f.ideal.p[1], f.pred.p[2] - f.ideal.p[2]) * 30)),
  };
  const avg = (a) => a.reduce((s, v) => s + v, 0) / a.length;
  const pct = (a, p) => a.slice().sort((x, y) => x - y)[Math.floor((a.length - 1) * p)];
  console.log(`   ${r.name}`);
  console.log(`      tilt: pan starts moving after  old ${avg(r.oldMove).toFixed(0)}  new ${avg(r.newMove).toFixed(0)}  (first frame: <= 33)`);
  console.log(`      tilt: reaches half way, behind ideal by  old ${avg(r.oldTilt).toFixed(0)}  new ${avg(r.newTilt).toFixed(0)}`);
  console.log(`      flick: cube up 6 cm, behind ideal by  old ${avg(r.oldToss).toFixed(0)}  new ${avg(r.newToss).toFixed(0)}`);
  const e = r.err;
  console.log(`      corrections per sample (cm): mean ${(avg(e.map((x) => x.mean)) * 30).toFixed(2)}  p95 ${(avg(e.map((x) => x.p95)) * 30).toFixed(2)}  max ${(Math.max(...e.map((x) => x.max)) * 30).toFixed(2)}  snaps ${e.map((x) => x.snaps).join('/')}`);
  console.log(`      shown cube vs ideal cube (cm): mean ${avg(r.gap).toFixed(2)}  p95 ${pct(r.gap, 0.95).toFixed(2)}  max ${Math.max(...r.gap).toFixed(2)}`);
  lat.push({ ...r, avg, pct });
}
for (const r of lat) {
  check(Math.max(...r.newMove) <= 34, `${r.name}: own pan answers a tilt within one frame`, r.newMove.join('/'));
  check(Math.max(...r.newTilt) <= 34, `${r.name}: own pan keeps up with the ideal pan (within a frame)`, r.newTilt.join('/'));
  check(Math.max(...r.newToss) <= 34, `${r.name}: a flick tosses the cube within a frame`, r.newToss.join('/'));
  check(r.avg(r.oldMove) > 150, `${r.name}: (before) the stream waited for the server`, r.oldMove.join('/'));
  check(r.err.every((x) => x.p95 * 30 < 1.0), `${r.name}: corrections small (p95 < 1 cm)`, r.err.map((x) => (x.p95 * 30).toFixed(2)).join('/'));
  check(r.err.every((x) => x.snaps <= 2), `${r.name}: at most a couple of snaps`, r.err.map((x) => x.snaps).join('/'));
}

// a long random session: a shaky hand, many flicks, losses and new cubes are server-owned and are left out here (the sim has no new cube)
{
  const rnd = rng(99);
  const flicks = new Set(); for (let t = 800; t < 20000; t += 900 + Math.floor(rnd() * 700)) flicks.add(Math.round(t / 16.67));
  const script = (t) => ({ tx: Math.sin(t * 0.0011) * 0.3, ty: Math.cos(t * 0.0007) * 0.25, flick: flicks.has(Math.round(t / 16.67)) ? 1.6 + (Math.round(t) % 5) * 0.12 : 0 });
  for (const L of LINKS) {
    const { pred, frames } = simulate({ ...L, script, durationMs: 20000, seed: 7 });
    const e = pred.errorStats();
    const gap = frames.filter((f) => f.pred && !f.pred.lost).map((f) => Math.hypot(f.pred.p[0] - f.server.p[0], f.pred.p[2] - f.server.p[2]) * 30);
    console.log(`   20 s of flicks, ${L.name}: corrections mean ${(e.mean * 30).toFixed(2)} cm  p95 ${(e.p95 * 30).toFixed(2)}  max ${(e.max * 30).toFixed(2)}  snaps ${e.snaps} ${JSON.stringify(pred.stats.why || {})}  (${e.n} samples)`);
    check(e.p95 * 30 < 2, `20 s of flicks, ${L.name}: p95 correction under 2 cm`, (e.p95 * 30).toFixed(2));
    check(e.snaps <= 5, `20 s of flicks, ${L.name}: few snaps`, String(e.snaps));
    void gap;
  }
}

// ---------------------------------------------------------------- 3. a lost cube and the new one (the user's "the fried sides remained")
{
  const fling = (t) => ({ tx: 0.25, ty: 0, flick: t >= 1500 && t < 1517 ? 4.4 : 0 });
  for (const L of LINKS) {
    // the server loses the cube too: after the new cube drops in, no frame may show a cube in the pan painted with the old seared faces
    const { frames } = simulate({ ...L, script: fling, durationMs: 5000, newCube: true, cook0: [150, 0, 0, 200, 120, 0], seed: 3 });
    const seared = (c) => c && c.some((v) => v > 0);
    const lostAt = frames.find((f) => f.os === 3)?.now ?? Infinity, rawAt = frames.find((f) => f.now > lostAt && f.oc && !seared(f.oc))?.now ?? Infinity;
    const bad = frames.filter((f) => f.now > lostAt && f.shown && seared(f.oc) && Math.hypot(f.shown.p[0] - f.shown.pa[2], f.shown.p[2] - f.shown.pa[4]) < RIM_R && f.shown.p[1] > -0.05 && f.shown.p[1] < 0.6);
    const after = frames.filter((f) => f.now > rawAt + 400 && f.shown);
    check(lostAt < Infinity && rawAt < Infinity, `new cube, ${L.name}: the stream shows the loss, then a raw cube`, `lost ${lostAt.toFixed(0)} ms, raw ${rawAt.toFixed(0)} ms`);
    check(bad.length === 0, `new cube, ${L.name}: never the old seared faces on a cube in the pan`, `${bad.length} frames ${JSON.stringify(bad.slice(0, 2).map((f) => ({ t: Math.round(f.now), s: f.os, owner: f.shown.owner, p: f.shown.p.map((v) => +v.toFixed(3)), pa: f.shown.pa.map((v) => +v.toFixed(3)), predLost: f.pred && f.pred.lost })))}`);
    check(after.length > 0 && after.every((f) => f.shown.owner === 'pred'), `new cube, ${L.name}: the new cube is predicted again`);
  }
  // (a slow link: the prediction runs long enough on its own for the cube to leave the pan before the server's answer comes)
  for (const L of [{ name: 'rtt 600 ms, jitter 100', rttMs: 600, jitterMs: 100 }, { name: 'rtt 800 ms, jitter 150', rttMs: 800, jitterMs: 150 }]) {
    // the phone's prediction flings the cube out, the server keeps it (it took the flick as a soft one): the shown cube never goes off
    // the pan to the counter and then snaps back seared; it follows the server's toss instead
    const { frames } = simulate({ ...L, script: fling, durationMs: 4500, serverFlick: () => 1.6, cook0: [150, 0, 0, 200, 120, 0], seed: 4 });
    const predLost = frames.find((f) => f.pred && f.pred.lost);
    const offPan = frames.filter((f) => f.shown && f.shown.p[1] < 0.05);
    const end = frames[frames.length - 1].shown;
    check(!!predLost, `mispredicted fling, ${L.name}: the prediction alone loses the cube`);
    check(offPan.length === 0, `mispredicted fling, ${L.name}: the shown cube never lands off the pan`, `${offPan.length} frames`);
    check(Math.hypot(end.p[0] - end.pa[2], end.p[2] - end.pa[4]) < RIM_R && end.owner === 'pred', `mispredicted fling, ${L.name}: it ends in the pan, predicted again`);
  }
}

// ---------------------------------------------------------------- 4. the shared online instance freezes ("my cube keeps getting reset back")
// ~75 ms round trip with jitter, and every 2.5..5 s the server process stalls for 200..860 ms: no ticks, packets and views pile up, then a
// burst. Flicks every ~1.3 s, the phone tilted a little. Old phone (a flick rides 4 packets) against numbered flicks.
{
  const runStalls = (flickMode, seed) => {
    const rnd = rng(seed);
    const stalls = []; for (let t = 1500; t < 40000; t += 2500 + rnd() * 2500) stalls.push([t, 200 + rnd() * 660]);
    const flicks = []; for (let t = 900; t < 40000; t += 1100 + rnd() * 600) flicks.push(t);
    let fi = 0;   // each flick once: the first input tick at or after its time
    const script = (t) => { let flick = 0; if (fi < flicks.length && t >= flicks[fi]) { flick = 1.9; fi++; } return { tx: Math.sin(t * 0.0013) * 0.12, ty: Math.cos(t * 0.0009) * 0.1, flick }; };
    const r = simulate({ rttMs: 75, jitterMs: 30, viewMs: 50, durationMs: 40000, script, seed, stalls, flickMode, newCube: true });
    const sh = r.frames.filter((x) => x.shown);
    let jumps = 0; for (let i = 1; i < sh.length; i++) { const a = sh[i - 1], b = sh[i]; if (!a.pred || !b.pred) continue;
      const ds = Math.hypot(...[0, 1, 2].map((k) => b.shown.p[k] - a.shown.p[k] - (b.pred.p[k] - a.pred.p[k]))); if (ds * 30 > 4) jumps++; }
    return { ...r, e: r.pred.errorStats(), jumps, stalls: stalls.length };
  };
  for (const seed of [21, 22, 23]) {
    const old = runStalls('hold4', seed), now = runStalls('serial', seed);
    const big = (x) => x.pred.stats.errs.filter((v) => v * 30 > 5).length;
    console.log(`   stalls (seed ${seed}, ${now.stalls} stalls of 200..860 ms in 40 s, rtt 75 ±30):`);
    for (const [n, x] of [['old phone ', old], ['numbered  ', now]]) console.log(`      ${n} flicks ${x.phoneFlicks} -> server tosses ${x.srvTosses} (cubes lost ${x.srvLosses}); corrections mean ${(x.e.mean * 30).toFixed(2)} cm p95 ${(x.e.p95 * 30).toFixed(2)} max ${(x.e.max * 30).toFixed(1)}; over 5 cm ${big(x)}; snaps ${x.e.snaps} ${JSON.stringify(x.pred.stats.why || {})}; frames with a > 4 cm pull ${x.jumps}`);
    check(now.srvTosses === now.phoneFlicks, `stalls seed ${seed}: no flick lost in a burst (${now.srvTosses}/${now.phoneFlicks}; old phone ${old.srvTosses})`);
    check(big(now) <= 2 && now.e.snaps <= 1, `stalls seed ${seed}: the cube is not pulled back (corrections over 5 cm: ${big(now)}, snaps ${now.e.snaps})`);
  }
}

if (verbose) console.log(JSON.stringify(R, null, 1));
assert.equal(failed, 0, failed + ' check(s) failed');
console.log('sizzle-test: all checks passed');
