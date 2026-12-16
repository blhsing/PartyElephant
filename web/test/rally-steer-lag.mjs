// Steering response of the phone's shown kart under network delay (the "kart turns slowly to my steering" report, online):
//   node web/test/rally-steer-lag.mjs [--report]       (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// 1. Step response: a kart at speed gets a full-lock steering step. The zero-latency kart (the sim on the phone's own inputs) is the
//    reference; the predictor's shown kart runs against a simulated server whose inputs arrive `up` ticks late and whose views arrive `down`
//    ticks (+ jitter) later. Measured: ms until the shown kart's heading has turned 30 and 60 degrees after the step, with the predictor
//    told the true round trip, the 40 ms default it kept online before (connection.js never read the online pong), and the round trip
//    measured by pings through the same link (connection.js RttEstimator).
// 2. Stalls: the online tunnel holds everything for 1-4 s now and then (measured through Azure). The views of the stall arrive in a burst;
//    the shown kart must not jump back to where the server had it seconds ago, nor drop into follow mode (laggy steering) for it.
import assert from 'node:assert/strict';
import { KartSim, CARS } from '../play/js/rallykart.js';
import { Predictor, Steering } from '../play/js/rallydrive.js';
import { RttEstimator } from '../play/js/net/connection.js';
import { wrapAngle } from '../play/js/rallytrack.js';
import { modelOf, suiteByName, startOf } from './parity.mjs';

let passed = 0, failed = 0;
function test(name, fn) { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('  FAIL ' + name + '\n       ' + (e && e.message)); } }

const SANTA = suiteByName('santa-workshop-run');
const model = modelOf(SANTA);
const r2 = (v) => Math.round(v * 100) / 100;
const MS = 1000 / 60;

/**
 * Drives `inputs` ([steer, accel, brake] per tick) from the start of scenario `scName` through a simulated link and the phone's predictor.
 * Link: inputs `up` ticks late, a view every 2 ticks `down` ticks (+ 0..jitter) late; `stall` = { at, len, dir: 'down' | 'both' } holds
 * everything sent in [at, at + len) until at + len (then it all arrives at once). `rttMs`: what the predictor is told (null = the truth;
 * 'est' = pinged every 2 s through the same link, as connection.js does online). Returns per tick the ideal (zero-latency) kart, the server's kart and the shown kart.
 */
function drive(inputs, { scName = 'slalom', car = 0, up, down, jitter = 0, rttMs = null, stall = null, seed = 7 }) {
  const sc = SANTA.scenarios.find((s) => s.name === scName);
  const row0 = { ...startOf(sc), car, s: 0 };
  const mk = () => { const k = new KartSim(model, car); k.load(row0); return k; };
  const ideal = mk(), server = mk();
  const pred = new Predictor(model);
  const est = rttMs === 'est' ? new RttEstimator() : null;
  if (est) for (let i = 0; i < 9; i++) est.add((up + down + (i % (jitter + 1))) * MS);   // the socket was up for a while before the race (lobby, pick)
  pred.rttMs = est ? 40 : rttMs ?? (up + down + jitter / 2) * MS;
  pred.onServer(row0, 0, down * MS);           // the first view, as late as any
  let rnd = seed; const rand = () => (rnd = (rnd * 1664525 + 1013904223) >>> 0) / 4294967296;
  const held = (t, dir) => (stall && (stall.dir === 'both' || stall.dir === dir) && t >= stall.at && t < stall.at + stall.len ? stall.at + stall.len - t : 0);
  const sent = [], inflight = [], pings = [];
  let latest = [0, 1, 0], lastK = -1;
  const out = { ideal: [], server: [], shown: [], pred };
  for (let t = 0; t < inputs.length; t++) {
    const now = (t + 1) * MS;
    const inp = inputs[t];
    ideal.tick(...inp);
    sent.push({ at: t + up + held(t, 'up'), inp });
    if (est && t % 120 === 0) pings.push({ sentAt: now, at: t + up + held(t, 'up') + down + Math.floor(rand() * (jitter + 1)) });
    sent.sort((a, b) => a.at - b.at);
    while (sent.length && sent[0].at <= t) latest = sent.shift().inp;
    server.tick(...latest);
    if (t % 2 === 0) {
      const v = server.view();
      inflight.push({ k: t + 1, at: t + down + held(t, 'down') + Math.floor(rand() * (jitter + 1)), me: { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, rt: v.rt, car } });
    }
    if (est) { for (let i = pings.length - 1; i >= 0; i--) if (pings[i].at <= t) { est.add(now - pings[i].sentAt + held(t, 'down') * MS); pings.splice(i, 1); } if (est.ms != null) pred.rttMs = est.ms; }
    pred.advance(now, () => ({ steer: inp[0], accel: inp[1], brake: inp[2] }));
    inflight.sort((a, b) => a.at - b.at || a.k - b.k);
    while (inflight.length && inflight[0].at <= t) { const pk = inflight.shift(); if (pk.k <= lastK) continue; lastK = pk.k; pred.onServer(pk.me, pk.k, now); }
    out.ideal.push({ x: ideal.x, z: ideal.z, psi: ideal.psi }); out.server.push({ x: server.x, z: server.z, psi: server.psi }); out.shown.push({ x: pred.kart.x, z: pred.kart.z, psi: pred.kart.psi });
  }
  return out;
}

/** Full-lock step: `pre` ticks straight on the gas, then full lock right (the road bends right there). Ticks to turn 30 / 60 degrees. */
export function stepResponse(cfg, pre = 20, post = 100) {
  const inputs = []; for (let i = 0; i < pre; i++) inputs.push([0, 1, 0]); for (let i = 0; i < post; i++) inputs.push([1, 1, 0]);
  const d = drive(inputs, cfg);
  const turned = (arr, deg) => { const p0 = arr[pre - 1].psi; for (let t = pre; t < arr.length; t++) if (Math.abs(wrapAngle(arr[t].psi - p0)) >= deg * Math.PI / 180) return t - pre + 1; return Infinity; };
  return { ideal30: turned(d.ideal, 30), ideal60: turned(d.ideal, 60), shown30: turned(d.shown, 30), shown60: turned(d.shown, 60), snaps: d.pred.stats.snaps, rttUsed: Math.round(d.pred.rttMs) };
}

const ms = (ticks) => (ticks === Infinity ? 'never' : Math.round(ticks * MS) + ' ms');
const nets = {
  'LAN direct (rtt 33 ms)': { up: 1, down: 1 },
  'intranet aiservices (rtt ~5-20 ms, measured p50 3 p99 20)': { up: 1, down: 1, jitter: 1 },
  'Azure tunnel median (rtt ~140-200 ms)': { up: 5, down: 5, jitter: 2 },
  'Azure tunnel busy (rtt ~250 ms)': { up: 7, down: 7, jitter: 4 },
};
const report = [];
console.log('steering step response, Dasher at speed (shown kart vs the zero-latency kart)');
for (const [label, cfg] of Object.entries(nets)) {
  const told40 = stepResponse({ ...cfg, rttMs: 40 }), truth = stepResponse({ ...cfg }), measured = stepResponse({ ...cfg, rttMs: 'est' });
  report.push({ label, told40, truth, measured });
  console.log(`  ${label}: 30 deg ideal ${ms(truth.ideal30)}, shown with rtt told 40 ms ${ms(told40.shown30)}, true rtt ${ms(truth.shown30)}, pinged rtt (${measured.rttUsed} ms) ${ms(measured.shown30)}` +
    ` | 60 deg ideal ${ms(truth.ideal60)}, told 40 ms ${ms(told40.shown60)}, true ${ms(truth.shown60)}, pinged ${ms(measured.shown60)}`);
}
for (const { label, truth, measured } of report) {
  test(`${label}: with the true round trip the shown kart turns 30 and 60 deg no later than the zero-latency kart (+2 ticks)`, () => assert.ok(truth.shown30 <= truth.ideal30 + 2 && truth.shown60 <= truth.ideal60 + 2, JSON.stringify(truth)));
  test(`${label}: with the pinged round trip, the same`, () => assert.ok(measured.shown30 <= measured.ideal30 + 2 && measured.shown60 <= measured.ideal60 + 2, JSON.stringify(measured)));
}

// ---------------------------------------------------------------- stalls
console.log('a stall of the link in the middle of a slalom (Azure tunnel, rtt ~170 ms)');
const slalom = (() => { const sc = SANTA.scenarios.find((s) => s.name === 'slalom'); const a = []; for (const [n, st, b] of sc.runs) for (let i = 0; i < n; i++) a.push([st, b & 1, b & 2]); return a; })();
function stallRun(stall) {
  const cfg = { up: 5, down: 5, jitter: 2, rttMs: 'est', stall };
  const d = drive(slalom, cfg);
  // the biggest jump of the shown kart in one tick beyond its own motion (a teleport), and the shown vs server-truth miss after recovery
  let jump = 0;
  for (let t = 1; t < d.shown.length; t++) { const a = d.shown[t - 1], b = d.shown[t], ia = d.ideal[t - 1], ib = d.ideal[t]; const step = Math.hypot(b.x - a.x, b.z - a.z), own = Math.hypot(ib.x - ia.x, ib.z - ia.z); jump = Math.max(jump, step - own); }
  const errs = []; for (let t = stall.at + stall.len + 30; t + cfg.up < d.shown.length; t++) { const s = d.server[t + cfg.up]; errs.push(Math.hypot(d.shown[t].x - s.x, d.shown[t].z - s.z)); }
  errs.sort((a, b) => a - b);
  return { jump: +jump.toFixed(2), snaps: d.pred.stats.snaps, follow: d.pred.stats.follow || 0, p95: +(errs[Math.floor(errs.length * 0.95)] || 0).toFixed(3), n: errs.length, len: slalom.length };
}
for (const [label, stall] of Object.entries({ 'views held 1.5 s': { at: 100, len: 90, dir: 'down' }, 'views held 3 s': { at: 80, len: 180, dir: 'down' } })) {
  const r = stallRun(stall);
  report.push({ label, ...r });
  test(`${label}: no jump back (largest ${r.jump} m), no snap (${r.snaps}), no follow mode (${r.follow}); after it shown vs server p95 ${r.p95} m`, () => {
    assert.ok(r.jump < 1.0, 'jump ' + r.jump); assert.equal(r.snaps, 0, 'snaps'); assert.equal(r.follow, 0, 'follow'); assert.ok(r.p95 < 1.0, 'p95 ' + r.p95);
  });
}
{
  // both ways held: the server ran on the old input meanwhile, so it really disagrees: one snap to its kart is right, then it settles
  const r = stallRun({ at: 100, len: 90, dir: 'both' });
  report.push({ label: 'inputs and views held 1.5 s', ...r });
  test(`inputs and views held 1.5 s: settles to the server's kart (p95 ${r.p95} m after, ${r.snaps} snaps, follow ${r.follow})`, () => { assert.ok(r.p95 < 1.0, 'p95 ' + r.p95); });
}

// ---------------------------------------------------------------- the wheel: a usual tilt, through the phone's mapping and smoothing
console.log('a human tilt (ramped in 0.25 s, held) at top speed, per car: ms to turn 45 degrees');
/** ms until the car at its Rally top speed has turned 45 degrees for a tilt ramped to `hold` degrees in 0.25 s (Steering: dead zone, full lock, smoothing). */
function tiltTurn(ci, hold, sens = 1) {
  const sc = SANTA.scenarios.find((s) => s.name === 'slalom'), top = CARS[ci].top;
  const r0 = { ...startOf(sc), car: ci, s: 0 }; r0.vx = Math.sin(r0.h) * top * 0.97; r0.vz = -Math.cos(r0.h) * top * 0.97;
  const k = new KartSim(model, ci); k.load(r0);
  const w = new Steering(); w.sens = sens;
  const p0 = k.psi;
  for (let t = 0; t < 300; t++) {
    const deg = Math.min(hold, hold * t / 15) * DEG;                          // the phone turned clockwise by deg: up leans right
    w.feed(Math.cos(Math.PI / 2 - deg), Math.sin(Math.PI / 2 - deg));
    k.tick(-w.read((t + 1) * MS), 1, 0);                                     // (the wheel reads clockwise negative in UI math axes)
    if (Math.abs(wrapAngle(k.psi - p0)) >= 45 * DEG) return Math.round((t + 1) * MS);
  }
  return Infinity;
}
const DEG = Math.PI / 180;
for (const hold of [15, 20, 25]) {
  const row = CARS.map((c, ci) => `${c.id} ${tiltTurn(ci, hold)}`);
  report.push({ tilt: hold, ms: row });
  console.log(`  tilt ${hold} deg: ` + row.join(', '));
}
test('a 20 degree tilt turns a Dasher at top speed 45 degrees within 1.3 s (1.6 s with the old 35 degree full lock)', () => {
  const ms = tiltTurn(0, 20); assert.ok(ms <= 1300, ms + ' ms');
  assert.ok(tiltTurn(0, 20, 0) > ms + 250, 'relaxed (the old normal) is clearly slower');
});

if (process.argv.includes('--report')) for (const r of report) console.log(JSON.stringify(r));
console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
