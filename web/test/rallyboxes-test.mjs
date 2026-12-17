// Unit tests for the Jingle Rally item boxes on the phone (rallyboxes.js; no browser needed):
//   node web/test/rallyboxes-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers the box order and seating on both tracks (main loop first, then the shortcuts; on the road surface, normal up and tilted with
// the bank), the `ib` bit words, the take / pop-in scale curve and the drawAt angles (the box's up axis is the road normal).
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrackModel } from '../play/js/rallytrack.js';
import { parseView } from '../play/js/rallydrive.js';
import { itemBoxSpots, boxDown, boxScale, boxAngles, BOX_TAKE, BOX_POP, BoxPredict, kartTouchesBox, BOX_CONFIRM_MS } from '../play/js/rallyboxes.js';
import { KartSim } from '../play/js/rallykart.js';
import { mTRS, qAxis, qMul } from '../play/js/gl3d.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg || ''} ${a} vs ${b} (eps ${eps})`);

for (const name of ['toyland-circuit', 'santa-workshop-run']) {
  const json = JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${name}.json`, import.meta.url), 'utf8'));
  const model = new TrackModel(json);
  test(`${name}: box order and seating`, () => {
    const spots = itemBoxSpots(model);
    const counts = model.pieces.map((p) => (p.data.itemBoxes || []).length);
    assert.equal(spots.length, counts.reduce((a, b) => a + b, 0));
    // main loop first, in file order
    for (let i = 0; i < counts[0]; i++) {
      const b = model.data.itemBoxes[i], s = model.sAtU(b.u), p = model.positionAt(s, b.lateral * model.positionAt(s, 0).half);
      near(spots[i].x, p.x, 1e-9); near(spots[i].y, p.y, 1e-9); near(spots[i].z, p.z, 1e-9);
    }
    for (const sp of spots) {
      near(Math.hypot(...sp.n), 1, 1e-9, 'unit normal');
      assert.ok(sp.n[1] > 0.8, 'normal points up');
      assert.ok(sp.key === 'rallyBoxRisky' || /^rallyBox[0-6]$/.test(sp.key), sp.key);
    }
    assert.ok(spots.some((s) => s.risky) === model.pieces.some((p) => (p.data.itemBoxes || []).some((b) => b.risky)));
  });
}

test('ib words', () => {
  const ib = [(1 << 0) | (1 << 29), 1 << 3];
  assert.equal(boxDown(ib, 0), true);
  assert.equal(boxDown(ib, 1), false);
  assert.equal(boxDown(ib, 29), true);
  assert.equal(boxDown(ib, 33), true);
  assert.equal(boxDown(ib, 34), false);
  assert.equal(boxDown(ib, 95), false);
  assert.equal(boxDown(null, 0), false);
  assert.deepEqual(parseView({ k: 1, me: { x: 0 }, ib: [5] }).ib, [5]);
  assert.equal(parseView({ k: 1, me: { x: 0 } }).ib, null);
});

test('take and pop-in scale', () => {
  const anim = [];
  assert.equal(boxScale(anim, 0, false, 10), 1);                 // first seen up: drawn as it is
  assert.ok(boxScale(anim, 0, true, 11) >= 1);                   // taken: a little bulge first
  assert.ok(boxScale(anim, 0, true, 11.05) > 1);
  assert.equal(boxScale(anim, 0, true, 11 + BOX_TAKE + 0.01), 0);
  assert.equal(boxScale(anim, 0, true, 15), 0);
  assert.equal(boxScale(anim, 0, false, 16), 0);                 // back: grows from nothing
  let peak = 0;
  for (let t = 0; t <= BOX_POP; t += 0.01) peak = Math.max(peak, boxScale(anim, 0, false, 16 + t));
  assert.ok(peak > 1.05 && peak < 1.2, 'overshoot ' + peak);
  assert.equal(boxScale(anim, 0, false, 16 + BOX_POP + 0.01), 1);
  const anim2 = [];
  assert.equal(boxScale(anim2, 4, true, 3), 0);                  // first seen down: hidden at once
});

test('angles: the box stands on the road normal', () => {
  const M = new Float32Array(16);
  for (const n of [[0, 1, 0], [0.2, 0.97, 0.1], [-0.25, 0.95, -0.18]]) {
    const l = Math.hypot(...n), N = n.map((v) => v / l);
    for (const spin of [0, 0.7, 2.5, -1.9]) {
      const { yaw, pitch, roll } = boxAngles({ n: N, t: [0.6, 0.05, -0.8] }, spin);
      let q = qAxis(0, 1, 0, -yaw); q = qMul(q, qAxis(1, 0, 0, pitch)); q = qMul(q, qAxis(0, 0, 1, roll));
      mTRS(M, [0, 0, 0], q, 1);
      near(M[4], N[0], 1e-6, 'up x'); near(M[5], N[1], 1e-6, 'up y'); near(M[6], N[2], 1e-6, 'up z');
    }
  }
});

// the own kart's take, predicted (BoxPredict): the box goes when the shown kart touches it, stays gone until the server showed it down
// and up again (its respawn), and comes back when the server never counts the take
{
  const json = JSON.parse(fs.readFileSync(new URL('../play/data/rally/santa-workshop-run.json', import.meta.url), 'utf8'));
  const model = new TrackModel(json), spots = itemBoxSpots(model), b = spots[0];
  const kartAt = (x, z) => { const k = new KartSim(model, 0); k.load({ x, y: b.y, z, h: 0, vx: 0, vy: 0, vz: 0, om: 0, gr: 1, s: 0, car: 0 }); return k; };
  const word = (i) => { const w = []; w[(i / 30) | 0] = 1 << (i % 30); for (let j = 0; j < w.length; j++) w[j] = w[j] | 0; return w; };
  test('the touch: the box centre within 0.5 m of the footprint (as KartTouch.Footprint), not 2.2 m above or below', () => {
    const shape = kartAt(b.x, b.z).body.shape;
    assert.ok(kartTouchesBox(shape, b.x, b.y, b.z, 0, b));
    assert.ok(kartTouchesBox(shape, b.x - shape.hw - 0.45, b.y, b.z, 0, b));
    assert.ok(!kartTouchesBox(shape, b.x - shape.hw - 0.6, b.y, b.z, 0, b));
    assert.ok(!kartTouchesBox(shape, b.x, b.y + 2.3, b.z, 0, b));
  });
  test('a touched box goes at once and stays gone through in-flight views until the server shows it down, then up (its respawn)', () => {
    const p = new BoxPredict();
    p.server(null);
    p.touch(spots, kartAt(b.x + 20, b.z), 0);
    assert.equal(boxDown(p.shown(), b.i), false, 'not touched yet');
    p.touch(spots, kartAt(b.x, b.z), 100);
    assert.equal(boxDown(p.shown(), b.i), true, 'gone the frame the kart touches it');
    p.server(null); p.server(null);                       // views from before the server's take
    assert.equal(boxDown(p.shown(), b.i), true);
    p.touch(spots, kartAt(b.x + 30, b.z), 100 + BOX_CONFIRM_MS - 10);
    p.server(word(b.i));                                  // the server's take (late, after a stall)
    p.touch(spots, kartAt(b.x + 30, b.z), 100 + BOX_CONFIRM_MS + 500);
    assert.equal(boxDown(p.shown(), b.i), true, 'confirmed: no time limit any more');
    p.server(null);                                       // the server's respawn
    assert.equal(boxDown(p.shown(), b.i), false, 'back with the server');
  });
  test('a take the server never counts comes back after BOX_CONFIRM_MS; a box already down is not taken again', () => {
    const p = new BoxPredict();
    p.touch(spots, kartAt(b.x, b.z), 0);
    p.touch(spots, kartAt(b.x + 30, b.z), BOX_CONFIRM_MS - 1);
    assert.equal(boxDown(p.shown(), b.i), true);
    p.touch(spots, kartAt(b.x + 30, b.z), BOX_CONFIRM_MS + 1);
    assert.equal(boxDown(p.shown(), b.i), false);
    const q = new BoxPredict();
    q.server(word(b.i));                                  // another kart took it
    q.touch(spots, kartAt(b.x, b.z), 0);
    assert.equal(q.taken.size, 0);
    assert.equal(boxDown(q.shown(), b.i), true);
  });
}

console.log(`${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
