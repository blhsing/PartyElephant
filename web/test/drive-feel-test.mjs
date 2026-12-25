// How driving feels on the phone (Rally and Pop): node web/test/drive-feel-test.mjs   (the user: "the driving in rally and pop still don't feel natural")
// 1. The drawn kart moves evenly: Predictor.pose and frameDue at 60, 90 and 120 Hz, over a good and a bad link. Drawn from the raw 60 Hz
//    ticks, the step from frame to frame was up to 38 % uneven, and a 90 Hz phone drew only every second frame.
// 2. The kart goes where its nose points: a full-lock corner on ordinary ground does not slide, and ends when the wheel is straight again
//    (it slid 12 to 16 degrees and turned 13 to 21 more after the release; the 3 to 6 left are the nose coming to rest). Ice still slides, and so does a kart that spins out.
import assert from 'node:assert/strict';
import { KartSim, CARS } from '../play/js/rallykart.js';
import { Predictor, frameDue } from '../play/js/rallydrive.js';
import { sizeHolder } from '../play/js/gpucaps.js';
import { modelOf, suiteByName, startOf } from './parity.mjs';
import { V as POPV, F as POPF, modelOf as popModelOf } from './pop-parity.mjs';
import { PopDyn } from '../play/js/popmodel.js';
import { PopKartSim } from '../play/js/popkart.js';

let passed = 0, failed = 0;
function test(name, fn) { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e && e.message)); } }
const S = suiteByName('santa-workshop-run'), base = modelOf(S), st0 = startOf(S.scenarios.find((s) => s.name === 'slalom')), tp0 = base.project(st0.x, st0.z, -1);
const MS = 1000 / 60, D = 180 / Math.PI, wrap = (a) => Math.atan2(Math.sin(a), Math.cos(a)), r2 = (v) => Math.round(v * 100) / 100;
/** An endless flat field of one surface: the real kart, without the track. */
function field(surface) {
  const m = Object.create(base);
  Object.assign(m, { project: () => ({ ...tp0, d: 0 }), surfaceAt: () => surface, groundHeight: () => 0, baseHeight: () => 0, hasGroundAt: () => true, hasGround: () => true, outOfBounds: () => false, ceilingAt: () => 0, roadSlope: () => 0, slope: () => [0, 0], wallLimits: () => [-1e9, 1e9] });
  m.pieces = [m]; return m;
}
const row = (car) => ({ ...st0, y: 0, vx: 0, vz: 0, vy: 0, gr: 1, car, s: 0 });
const ROAD = 0, ICE = 3, VERGE = 6;

{ // 3. A tree beside the road holds nobody: pressed square against a trunk with the gas held, a kart turns around it to the side it is steered to
  //    (at no speed it cannot steer, so it stood there until it was reversed: 334 of 810 drives off the road ended like that).
  const items = base.pieces[0].obstacles.items; let n = 0, wrong = 0, held = 0;
  for (let i = 0; i < items.length; i += 9) for (const steer of [-1, 1]) {
    const o = items[i], h = i * 0.7, far = o.r + 3, x = o.x - Math.sin(h) * far, z = o.z + Math.cos(h) * far, k = new KartSim(base, 0);
    k.load({ ...st0, x, z, y: o.y, h, vx: 0, vz: 0, vy: 0, gr: 1, car: 0, s: 0 }); let hit = NaN, turn = 0;
    for (let t = 0; t < 240 && k.state === 'racing' && Math.abs(turn) < 0.5; t++) { k.tick(hit === hit ? steer : 0, 1, 0); if (hit !== hit && k.onTrunk > 0) hit = k.psi; if (hit === hit) turn = wrap(k.psi - hit); }
    if (hit !== hit) continue;
    n++; if (Math.abs(turn) < 0.3) held++; else if (Math.sign(turn) !== steer && k.onBank === 0) wrong++;
  }
  test(`a kart pressed against a trunk turns around it, the way it is steered (${n} cases)`, () => { assert.ok(n > 100); assert.equal(held, 0, held + ' held'); assert.equal(wrong, 0, wrong + ' the other way'); });
  let drives = 0, stopped = 0;
  for (let s = 5; s < base.length; s += 25) for (const side of [-1, 1]) for (const ang of [0.35, 0.8, 1.4]) {
    const p = base.positionAt(s, 0), h = Math.atan2(p.tx, -p.tz) + side * ang, k = new KartSim(base, 0); let still = 0; drives++;
    k.load({ ...st0, x: p.x, y: p.y, z: p.z, h, vx: Math.sin(h) * 18, vz: -Math.cos(h) * 18, vy: 0, gr: 1, car: 0, s: 0 });
    for (let t = 0; t < 420 && k.state === 'racing' && still < 60; t++) { k.tick(0, 1, 0); still = Math.hypot(k.vx, k.vz) < 0.5 ? still + 1 : 0; }
    assert.ok(Number.isFinite(k.x)); if (still >= 60) stopped++;
  }
  test(`off the road with the gas held and no steering: ${stopped} of ${drives} drives end standing (at most 4 %)`, () => assert.ok(stopped <= drives * 0.04));
}

{ // Pop: the same for the big tree, the poles, the maze and the rocks (every kart that met the tree or a wall of the maze square on stayed there)
  const m = popModelOf(POPV.suites.find((s) => s.name === 'p12')), zero = Object.fromEntries(POPF.map((k) => [k, 0])); let n = 0, held = 0;
  for (const o of m.solids) for (let a = 0; a < 8; a++) for (const steer of [-1, 0, 1]) {
    const h = a * Math.PI / 4, far = (o.r || Math.max(o.hx, o.hz)) + 4, x = o.x - Math.sin(h) * far, z = o.z + Math.cos(h) * far, dyn = new PopDyn(m), g = m.groundAt(x, z, 1.5, dyn);
    if (!g.has) continue;
    const k = new PopKartSim(m, dyn, 0); k.load({ ...zero, x, y: g.y, z, h, gr: 1, vx: Math.sin(h) * 8, vz: -Math.cos(h) * 8 }); k.clock = 0; n++; let still = 0;
    for (let t = 0; t < 300 && k.state === 'alive' && still < 90; t++) { k.tick(still > 10 ? steer : 0, 1, 0, 0); still = Math.hypot(k.vx, k.vz) < 0.6 ? still + 1 : 0; }
    if (still >= 90) held++;
  }
  test(`Pop: nothing solid holds a kart with the gas held (${n} cases)`, () => { assert.ok(n > 100); assert.equal(held, 0, held + ' held'); });
}

/** Unevenness (rms of drawn step / true step - 1) and frames a second of a drive over a simulated link. */
function drawn(hz, rtt, jit) {
  let rnd = 5; const rand = () => (rnd = (rnd * 1664525 + 1013904223) >>> 0) / 4294967296;
  const m = field(ROAD), srv = new KartSim(m, 0), pr = new Predictor(m); srv.load(row(0)); pr.rttMs = rtt; pr.onServer(row(0), 0, rtt / 2);
  const up = [], down = [], steps = [], inp = (t) => 0.45 * Math.sin(t / 700);
  let latest = 0, tk = 0, now = rtt / 2, pkt = 0, last = 0, prev = null, frames = 0;
  while (now < 12000) {
    now += 1000 / hz + (rand() - 0.5) * 1.5;
    if (now - pkt > 33) { pkt = now; up.push({ at: now + rtt / 2 + rand() * jit, i: inp(now) }); }
    for (; tk * MS < now;) {
      const T = tk * MS;
      for (let i = up.length - 1; i >= 0; i--) if (up[i].at <= T) { latest = up[i].i; up.splice(0, i + 1); break; }
      srv.tick(latest, 1, 0); tk++;
      if (tk % 2 === 0) { const v = srv.view(); down.push({ k: tk, at: T + rtt / 2 + rand() * jit, me: { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, rt: v.rt, car: 0 } }); }
    }
    down.sort((a, b) => a.at - b.at); while (down.length && down[0].at <= now) { const d = down.shift(); pr.onServer(d.me, d.k, now); }
    const i = inp(now); pr.advance(now, () => ({ steer: i, accel: 1, brake: 0 }));
    if (!frameDue(now, last, 60)) continue;
    const dt = now - last; last = now;
    const p = pr.pose(), sp = Math.hypot(pr.kart.vx, pr.kart.vz);
    if (now > 4000) { frames++; if (prev) steps.push(((p.x - prev.x) * pr.kart.vx + (p.z - prev.z) * pr.kart.vz) / sp / (sp * dt / 1000)); }
    prev = p;
  }
  return { uneven: Math.sqrt(steps.reduce((a, v) => a + (v - 1) ** 2, 0) / steps.length), fps: frames / 8, back: steps.filter((v) => v < 0.5).length, snaps: pr.stats.snaps };
}
for (const [hz, want] of [[60, 60], [90, 90], [120, 60]]) for (const [rtt, jit] of [[6, 2], [75, 30], [75, 120]])
  test(`${hz} Hz display, ${rtt} ms round trip, ${jit} ms jitter: the drawn kart moves evenly`, () => {
    const r = drawn(hz, rtt, jit);
    assert.ok(r.uneven < 0.06, `uneven ${(r.uneven * 100).toFixed(1)} %`); assert.equal(r.back, 0, 'frames that hardly moved'); assert.equal(r.snaps, 0);
    assert.ok(Math.abs(r.fps - want) < want * 0.08, `${r.fps.toFixed(0)} frames a second`);
  });

test('the drawn kart eases a correction out and never adds delay; a respawn is a cut', () => {
  const m = field(ROAD), p = new Predictor(m); p.onServer(row(0), 0, 0); p.advance(0, () => ({ steer: 0, accel: 1, brake: 0 }));
  for (let t = 1; t <= 60; t++) p.advance(t * MS, () => ({ steer: 0, accel: 1, brake: 0 }));
  const a = p.pose(); p.kart.x += 1; p.easeFrom(a); const b = p.pose();
  assert.ok(Math.hypot(a.x - b.x, a.z - b.z) < 1e-6, 'the picture did not jump');
  p.advance(60 * MS + 330, () => ({ steer: 0, accel: 1, brake: 0 })); assert.ok(Math.hypot(p.drawOff.x, p.drawOff.z) < 0.11, 'eased out in a third of a second');
  p.easeFrom({ x: p.kart.x + 40, y: 0, z: p.kart.z, psi: 0 }); assert.equal(p.drawOff.x, 0, 'a jump of 40 m is a cut');
});

function corner(car, surface, steer = 1) {
  const k = new KartSim(field(surface), car); k.load(row(car)); for (let t = 0; t < 600; t++) k.tick(0, 1, 0);
  const path = () => Math.atan2(k.vx, -k.vz); let slip = 0, first = 0; const p0 = path();
  for (let t = 1; t <= 60; t++) { k.tick(steer, 1, 0); slip = Math.max(slip, Math.abs(wrap(k.psi - path())) * D); if (!first && Math.abs(wrap(path() - p0)) * D > 5) first = t * MS; }
  const p1 = path(); for (let t = 0; t < 60; t++) k.tick(0, 1, 0);
  return { slip, first, over: Math.abs(wrap(path() - p1)) * D };
}
for (const [name, sf] of [['road', ROAD], ['verge', VERGE]])
  test(`full lock on the ${name}: no slide, and straight again when the wheel is, for every car`, () => {
    for (let c = 0; c < CARS.length; c++) { const r = corner(c, sf); assert.ok(r.slip < 2, `car ${c} slid ${r.slip.toFixed(1)} deg`); assert.ok(r.over < 6.5, `car ${c} turned ${r.over.toFixed(1)} deg more`); assert.ok(r.first < 200, `car ${c} answered after ${r.first.toFixed(0)} ms`); }
  });
test('ice still slides, and a kart that spins out slides on', () => {
  assert.ok(corner(0, ICE).slip > 6, 'ice slip ' + corner(0, ICE).slip.toFixed(1));
  const k = new KartSim(field(ROAD), 0); k.load(row(0)); for (let t = 0; t < 300; t++) k.tick(0, 1, 0);
  const a = Math.atan2(k.vx, -k.vz); k.spinTicks = 40; k.spinRate = 9; for (let t = 0; t < 12; t++) k.tick(0, 0, 0);
  assert.ok(Math.abs(wrap(k.psi - a)) * D - Math.abs(wrap(Math.atan2(k.vx, -k.vz) - a)) * D > 40, 'the nose spins well ahead of the path');
});
// 3. The canvas size (Rally, the drive screens' overlay). A view asks every frame; the wait used to start again each time, so a drawing view kept
//    its old buffer, stretched, for good. And Safari's toolbar must not cost a new buffer per step (the WebContent crash on iPhones).
{
  const wait = (ms) => new Promise((r) => setTimeout(r, ms));
  let W = 844, H = 390, box = [844, 390], sizes = 0;
  const holder = sizeHolder(() => frame(true), 120);
  function frame(settled = false) { const [w, h] = box; if (w === W && h === H) { holder.clear(); return; } if (!settled && holder.hold(W, H, w, h)) return; W = w; H = h; sizes++; }
  const run = async (ms, each = () => {}) => { for (const t0 = Date.now(); Date.now() - t0 < ms;) { each(Date.now() - t0); frame(); await wait(8); } };
  box = [844, 430]; await run(60); const early = H; await run(200);
  test('the address bar hides while the game draws every frame: held for a moment, then the exact size', () => { assert.equal(early, 390); assert.equal(H, 430); assert.equal(sizes, 1); });
  sizes = 0; await run(500, (t) => { box = [844, 390 + Math.round(20 + 20 * Math.sin(t / 25))]; }); const during = sizes; box = [844, 390]; await run(260);
  test('a toolbar storm costs no new buffer until it stops', () => { assert.equal(during, 0, during + ' buffers during the storm'); assert.ok(sizes <= 1); assert.equal(H, 390); });
  sizes = 0; box = [390, 844]; frame(); test('a turn of the phone is taken at once', () => { assert.equal(sizes, 1); assert.equal(W, 390); });
}
console.log(`drive-feel: ${passed} passed, ${failed} failed`); process.exit(failed ? 1 : 0);
