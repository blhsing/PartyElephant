// Node test of the Bumper Bash landscape view's plain-data half (web/play/js/bumperstream.js): the `view` parser, the 15 Hz playback buffer
// (interpolation, popped balls' arcs, jitter, restarts), the once-only event queue, the TV's shore layout and rim posts, the shared camera,
// fed end to end by the stand-in sim (web/test/bumper-fake.mjs).
//   node web/test/bumper3d-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import assert from 'node:assert/strict';
import { BALL_R, WATER_Y, AIR_G, parseBumperView, BumperStream, EventQueue, shoreLayout, shoreHeight, lakeRadius, startRadius, mgHash, RimPosts, bumperCamera, POST_SPACING } from '../play/js/bumperstream.js';
import { FakeBumper } from './bumper-fake.mjs';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e.stack || e.message)); } };
const near = (a, b, eps = 1e-6, msg = '') => assert.ok(Math.abs(a - b) <= eps, `${msg} ${a} vs ${b}`);
const msg = (k, balls, extra = {}) => ({ t: 'view', k, r: 9, tm: k / 60, al: balls.length, b: balls, ...extra });

console.log('parseBumperView');
test('a ball is [id, s, x, y, z, vx, vz, d, c] in cm and percent, turned into view space (z flipped, y from the ball centre)', () => {
  const v = parseBumperView(msg(12, [[7, 0, 150, 0, 200, 300, -100, 100, 25], [8, 3]], { r0: 9.5, pr: 0, ko: [8], ev: [{ t: 11, k: 'fell', p: 8 }] }));
  const b = v.balls.get(7);
  assert.equal(v.k, 12); assert.equal(v.r0, 9.5); assert.equal(v.pr, false); assert.deepEqual(v.ko, [8]); assert.equal(v.ev.length, 1);
  near(b.x, 1.5); near(b.y, BALL_R); near(b.z, -2); near(b.vx, 3); near(b.vz, 1); near(b.d, 1); near(b.c, 0.25);
  assert.deepEqual(v.balls.get(8), { id: 8, s: 3 });
});
test('partial messages have no r0 / pr, broken ones are null', () => {
  const v = parseBumperView(msg(4, [[1, 0, 0, 0, 0, 0, 0, 100, 0]]));
  assert.equal(v.r0, null); assert.equal(v.pr, null); assert.deepEqual(v.ko, []);
  assert.equal(parseBumperView(null), null); assert.equal(parseBumperView({ t: 'view' }), null);
});

console.log('BumperStream');
test('plays back between samples, ~125 ms behind the newest, positions lerped', () => {
  const s = new BumperStream({ delayMs: 125 });
  s.push(parseBumperView(msg(0, [[1, 0, 0, 0, 0, 0, 0, 100, 0]])), 1000);
  s.push(parseBumperView(msg(4, [[1, 0, 100, 0, 0, 0, 0, 100, 0]])), 1000 + 4000 / 60);
  s.push(parseBumperView(msg(8, [[1, 0, 200, 0, 0, 0, 0, 100, 0]])), 1000 + 8000 / 60);
  // the newest (k 8) arrived at 1133 ms: at that moment the playback shows k 8 - 7.5 = 0.5 (1 m per 4 ticks)
  const r = s.at(1000 + 8000 / 60);
  near(r.k, 0.5, 1e-6); near(r.balls[0].x, 0.125, 1e-6);
  const r2 = s.at(1000 + 8000 / 60 + 100);       // 6 ticks later: k 6.5 -> x 1.625
  near(r2.k, 6.5, 1e-6); near(r2.balls[0].x, 1.625, 1e-6);
});
test('a late packet does not drag the clock; a duplicate or older one is dropped', () => {
  const s = new BumperStream({ delayMs: 125 });
  s.push(parseBumperView(msg(0, [[1, 0, 0, 0, 0, 0, 0, 100, 0]])), 0);
  assert.equal(s.push(parseBumperView(msg(4, [[1, 0, 4, 0, 0, 0, 0, 100, 0]])), 400), true);   // 333 ms late
  near(s.clock.base, 0, 1e-9);
  assert.equal(s.push(parseBumperView(msg(4, [[1, 0, 4, 0, 0, 0, 0, 100, 0]])), 410), false);
  assert.equal(s.push(parseBumperView(msg(2, [[1, 0, 2, 0, 0, 0, 0, 100, 0]])), 420), false);
});
test('a popped ball flies its parabola between the samples (the lerp alone would cut the top off)', () => {
  const s = new BumperStream({ delayMs: 0, adaptive: false });
  s.push(parseBumperView(msg(0, [[1, 4, 0, 50, 0, 0, 0, 100, 0]])), 0);
  s.push(parseBumperView(msg(4, [[1, 4, 0, 50, 0, 0, 0, 100, 0]])), 4000 / 60);
  const mid = s.at(2000 / 60).balls[0];
  near(mid.y, 0.5 + BALL_R + 0.5 * AIR_G * 0.25 * (4 / 60) ** 2, 1e-6);
});
test('a jump of more than 3 m snaps; a ball that comes back from out appears at once', () => {
  const s = new BumperStream({ delayMs: 0, adaptive: false });
  s.push(parseBumperView(msg(0, [[1, 0, 0, 0, 0, 0, 0, 100, 0], [2, 3]])), 0);
  s.push(parseBumperView(msg(4, [[1, 0, 500, 0, 0, 0, 0, 100, 0], [2, 0, 100, 0, 100, 0, 0, 100, 0]])), 4000 / 60);
  const r = s.at(2000 / 60);
  near(r.balls[0].x, 5); assert.equal(r.balls[0].jump, true);
  near(r.balls[1].x, 1);
});
test('the tick going back (practice -> the round) clears the buffer', () => {
  const s = new BumperStream();
  s.push(parseBumperView(msg(3000, [[1, 0, 0, 0, 0, 0, 0, 100, 0]])), 0);
  s.push(parseBumperView(msg(4, [[1, 0, 100, 0, 0, 0, 0, 100, 0]])), 100);
  assert.equal(s.samples.length, 1); assert.equal(s.newest.k, 4);
});
test('the ice radius is interpolated and its shrink rate is measured', () => {
  const s = new BumperStream({ delayMs: 0, adaptive: false });
  s.push(parseBumperView({ ...msg(0, []), r: 9 }), 0);
  s.push(parseBumperView({ ...msg(60, []), r: 8 }), 1000);
  const r = s.at(500);
  near(r.r, 8.5, 1e-9); near(r.rate, 1, 1e-9);
});

console.log('EventQueue');
test('each event once, released when the playback reaches it, in tick order', () => {
  const q = new EventQueue();
  q.add([{ t: 5, k: 'hit', p: 1 }, { t: 3, k: 'dash', p: 2 }]);
  q.add([{ t: 5, k: 'hit', p: 1 }, { t: 7, k: 'fell', p: 2 }]);       // repeated for 20 ticks
  assert.deepEqual(q.take(4).map((e) => e.k), ['dash']);
  assert.deepEqual(q.take(10).map((e) => e.k), ['hit', 'fell']);
  assert.deepEqual(q.take(99), []);
  q.add([{ t: 5, k: 'hit', p: 1 }]);
  assert.deepEqual(q.take(99), []);
});

console.log('shore layout, rim posts, camera');
test('the TV hash and the shore are deterministic and sized as on the TV', () => {
  for (let i = 0; i < 200; i++) { const h = mgHash(i); assert.ok(h >= 0 && h < 1); assert.equal(h, mgHash(i)); }
  assert.notEqual(mgHash(1), mgHash(2));
  const a = shoreLayout(startRadius(12), 12), b = shoreLayout(startRadius(12), 12);
  assert.deepEqual(a, b);
  assert.equal(a.trees.length, 18 + 6); assert.equal(a.canes.length, 12 + 4); assert.equal(a.gifts.length, 10); assert.equal(a.snowmen.length, 3);
  assert.equal(a.bulbs.length, a.trees.length * 4 + a.canes.length * 5);
  for (const t of a.trees) { const d = Math.hypot(t.pos[0], t.pos[2]); assert.ok(d > lakeRadius(startRadius(12)) + 3 && d < lakeRadius(startRadius(12)) + 9.3); }
  // the bank rises from under the water at the lake's edge
  near(shoreHeight(10, lakeRadius(10)), WATER_Y - 0.5); near(shoreHeight(10, lakeRadius(10) + 2.2), 0.5, 1e-9);
});
test('rim posts: one every ~1.9 m; as the ice shrinks they topple one at a time, released by crumble steps, then float and sink', () => {
  const r0 = startRadius(16), p = new RimPosts(r0);
  assert.equal(p.count, Math.floor((Math.PI * 2 * r0) / POST_SPACING));
  let r = r0, fell = 0, maxFalling = 0;
  for (let t = 0; t < 70; t += 1 / 60) {
    const nr = Math.max(2.4, r0 - Math.max(0, t - 5) * (r0 - 2.4) / 60);
    if (r - nr > 0.6 || (t > 5 && Math.floor(t * 60) % 36 === 0)) p.crumble(nr);
    r = nr;
    const { posts, topple } = p.step(r, 0.2, 1 / 60);
    fell += topple.length;
    maxFalling = Math.max(maxFalling, posts.filter((x) => x.state === 'fall').length);
    for (const x of posts) if (x.state === 'stand') near(Math.hypot(x.x, x.z), r - 0.02, 1e-6);
  }
  assert.equal(p.standing, p.target(r)); assert.equal(fell, p.count - p.target(r));
  assert.ok(maxFalling <= 6, 'they go one at a time, not all at once: ' + maxFalling);
});
test('the camera frames the whole rink at the start and the winner at the end', () => {
  const st = {}, balls = [{ s: 0, x: 3, y: BALL_R, z: 0 }, { s: 0, x: -3, y: BALL_R, z: 0 }];
  const c = bumperCamera(st, balls, 9, 1 / 60, true);
  near(c.at[0], 0); near(c.eye[0], 0); assert.ok(c.eye[2] > 15 && c.eye[1] > 18, c.eye.join());
  const st2 = {};
  bumperCamera(st2, balls, 9, 1 / 60, true);
  let e;
  for (let i = 0; i < 300; i++) e = bumperCamera(st2, balls, 9, 1 / 60, false, [balls[0]], i / 60);
  near(e.at[0], 3, 0.05); assert.ok(e.dist < c.dist / 2);
  const z = bumperCamera({}, balls, 9, 1 / 60, true, null, 0, 0.88);
  near(z.dist, c.dist * 0.88, 1e-6);
});

console.log('end to end (the stand-in sim at 15 Hz)');
test('a 12-player round plays back smoothly: no ball moves more than a dash allows between frames, knock-outs stay out', () => {
  const sim = new FakeBumper({ n: 12, seed: 5 });
  const s = new BumperStream({ delayMs: 125 }), q = new EventQueue();
  let now = 0, last = new Map(), worst = 0, events = 0;
  s.push(parseBumperView(sim.view(true)), now);
  for (let frame = 0; frame < 60 * 40; frame++) {
    now += 1000 / 60;
    sim.step();
    if (sim.tick % 4 === 0) { const v = parseBumperView(sim.view(false)); s.push(v, now + (frame % 7) * 3); q.add(v.ev); }   // up to 18 ms of jitter
    const r = s.at(now);
    events += q.take(r.k).length;
    for (const b of r.balls) {
      if (b.s === 3) continue;
      const p = last.get(b.id);
      if (p && !b.jump && p.s !== 3) worst = Math.max(worst, Math.hypot(b.x - p.x, b.z - p.z));
      last.set(b.id, b);
    }
  }
  assert.ok(worst < 0.5, 'largest step between two frames ' + worst.toFixed(3) + ' m');
  assert.ok(events > 10, 'events ' + events);
  const r = s.at(now);
  assert.ok(r.r < startRadius(12) - 3, 'the ice shrank: ' + r.r);
  for (const id of r.ko) assert.ok([2, 3].includes(r.balls.find((b) => b.id === id).s));
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
