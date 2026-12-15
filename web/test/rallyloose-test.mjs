// Unit tests for the Jingle Rally loose props on the phone (rallyloose.js; no browser needed):
//   node web/test/rallyloose-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers the track JSON rows (both tracks; the Sugar lane's log, the stones, the presents), the mirrored rows, the view's `lp` words, the easing
// between two views and the snap home, and the kart port meeting the log where the server has it (it loses speed by the mass ratio, never
// drives through it) while a light present is left to fly.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrackModel, mirrorTrack } from '../play/js/rallytrack.js';
import { parseView } from '../play/js/rallydrive.js';
import { LooseProps, mirrorLooseRow, parseLp } from '../play/js/rallyloose.js';
import { KartSim } from '../play/js/rallykart.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg || ''} ${a} vs ${b} (eps ${eps})`);
const load = (name) => JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${name}.json`, import.meta.url), 'utf8'));

const santa = load('santa-workshop-run');

test('track JSON: loose rows on both tracks (a log, stones and presents on Santa; presents on Toyland)', () => {
  const s = new LooseProps(santa.loose), t = new LooseProps(load('toyland-circuit').loose);
  assert.ok(s.items.some((i) => i.kind === 0), 'a log');
  assert.ok(s.items.some((i) => i.kind === 1), 'stones');
  assert.ok(s.items.some((i) => i.kind === 2), 'presents');
  assert.ok(t.items.every((i) => i.kind === 2) && t.items.length > 0, 'Toyland: presents');
  for (const i of s.items) { assert.ok(i.mass > 0 && i.r > 0 && i.height > 0); near(i.psi, Math.atan2(Math.cos(i.yaw), Math.sin(i.yaw)), 1e-9, 'psi = pi/2 - yaw'); }
  // the obstacles: presents left them, the trail's fences and marker poles joined
  assert.ok(!santa.obstacles.some((o) => o[0] === 8), 'no present among the fixed obstacles');
  assert.ok(santa.obstacles.some((o) => o[0] === 11) && santa.obstacles.some((o) => o[0] === 12), 'fence circles and marker poles');
});

test('mirrored rows: x negated, the axis turned (twice is the plain row)', () => {
  for (const r of santa.loose) {
    const m = mirrorLooseRow(r), back = mirrorLooseRow(m);
    near(m[2], -r[2], 1e-9); near(m[4], r[4], 1e-9);
    // the axis (cos yaw, -sin yaw) becomes (-cos yaw, -sin yaw)
    near(Math.cos(m[5]), -Math.cos(r[5]), 1e-9); near(Math.sin(m[5]), Math.sin(r[5]), 1e-9);
    near(Math.cos(back[5]), Math.cos(r[5]), 1e-9); near(Math.sin(back[5]), Math.sin(r[5]), 1e-9);
  }
  const mt = new TrackModel(mirrorTrack(santa));
  assert.equal(mt.loose.items.length, santa.loose.length);
});

test('view lp: six ints per moved prop, eased over one view interval, a put-back snaps home', () => {
  assert.equal(parseLp([1, 2, 3]), null);
  assert.deepEqual(parseLp([0, 100, -50, 2, 300, 150]), [0, 100, -50, 2, 300, 150]);
  assert.deepEqual(parseView({ k: 5, me: { x: 1 }, lp: [0, 100, -50, 2, 300, 150] }).loose, [0, 100, -50, 2, 300, 150]);
  assert.equal(parseView({ k: 5, me: { x: 1 } }).loose, null);
  const lp = new LooseProps(santa.loose);
  const i = lp.items.findIndex((x) => x.kind === 0), it = lp.items[i];
  lp.apply(null, 0);
  lp.apply([i, 100, 0, 0, 0, 0], 50);
  near(lp.drawPose(i, 50).cx, it.x, 1e-9, 'at the newest view: still the previous pose');
  near(lp.drawPose(i, 75).cx, it.x + 0.5, 1e-9, 'half way');
  near(lp.drawPose(i, 100).cx, it.x + 1, 1e-9, 'one interval on: the newest pose');
  lp.apply([i, 200, 0, 0, 500, 120], 100);
  near(lp.drawPose(i, 125).cx, it.x + 1.5, 1e-9);
  near(lp.drawPose(i, 150).yaw, it.yaw + 0.5, 1e-9, 'the yaw change');
  near(lp.solid(i).psi, Math.atan2(Math.sin(it.psi - 0.5), Math.cos(it.psi - 0.5)), 1e-9, 'the collider turns the other way in sim heading');
  // the art origin sits axisOffset behind the collider centre along the axis
  const p = lp.drawPose(i, 150), ax = Math.cos(p.yaw), az = -Math.sin(p.yaw);
  near(p.x, p.cx - ax * it.off, 1e-9); near(p.z, p.cz - az * it.off, 1e-9);
  lp.apply(null, 150);
  near(lp.drawPose(i, 160).cx, it.x, 1e-9, 'back on its spot at once');
});

test('kart port: the log where the server has it is solid and costs speed by the mass ratio; a present flies', () => {
  const model = new TrackModel(santa);
  const lp = model.loose;
  const i = lp.items.findIndex((x) => x.kind === 0), it = lp.items[i];
  // aim at the log's free half from the road side, 2.9 m out (as RallyLoosePropTests)
  const ax = Math.sin(it.psi), az = -Math.cos(it.psi);
  const tx = it.x + ax * -0.9, tz = it.z + az * -0.9;
  const piece = model.pieces[3];
  const tp = piece.project(tx, tz, -1, it.y);
  const sd = tp.d - Math.sign(tp.d) * 2.9, at = piece.positionAt(tp.s, sd);
  const h = Math.atan2(tx - at.x, -(tz - at.z)), v0 = 12;
  const run = (withLoose) => {
    const k = new KartSim(model, 0);
    k.load({ x: at.x, y: at.y, z: at.z, h, vx: Math.sin(h) * v0, vy: 0, vz: -Math.cos(h) * v0, om: 0, gr: 1, sf: 0, car: 0, s: 0, rt: 3 });
    k.loose = withLoose ? lp : null;
    let minDist = 99;
    for (let t = 0; t < 30; t++) {
      k.tick(0, false, false);
      // the kart's centre against the log's axis
      const dx = k.x - it.x, dz = k.z - it.z, along = Math.max(-it.hl, Math.min(it.hl, dx * ax + dz * az));
      minDist = Math.min(minDist, Math.hypot(dx - ax * along, dz - az * along));
    }
    return { sp: Math.hypot(k.vx, k.vz), minDist };
  };
  const off = run(false), on = run(true);
  console.log(`      kart into the log at ${v0} m/s: speed after 0.5 s ${on.sp.toFixed(2)} (without the log ${off.sp.toFixed(2)}), closest ${on.minDist.toFixed(2)} m to its axis (without ${off.minDist.toFixed(2)})`);
  assert.ok(off.minDist < 0.5, 'without it the kart drives over the spot');
  assert.ok(on.minDist > it.r + 0.6, 'with it the kart stops at its side');
  assert.ok(on.sp < off.sp - 3, 'and loses speed');
  // presents are light: the port drives on (the server throws them)
  const pi = lp.items.findIndex((x) => x.kind === 2);
  assert.ok(lp.items[pi].mass < 0.6);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
