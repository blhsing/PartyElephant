// Unit tests for Glide Academy's online phone view stream (web/play/js/glidestream.js), no browser needed:
//   node web/test/glide-view-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers: decoding the server's GlidePhoneView (centimetres -> metres), the playback clock and interpolation from synthetic frames
// (glide-synth.mjs at the server's 12 Hz with network jitter), swarms flying on exactly between samples and fading after the server drops
// them, moving swarms evaluated from their motion descriptors, events firing once, a new round resetting the stream, the camera's framing,
// and the motion formulas against the C# sim's own element positions (glide-vectors.json: real views printed by
// GlidePhoneViewTests.Prints_vectors_for_the_phone_test).
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { GlideStream, GlideCamera, decodeView, evalMotion, tri, FADE_SPAN } from '../play/js/glidestream.js';
import { glideSynth } from './glide-synth.mjs';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e && e.stack || e)); } };
const near = (a, b, eps, what = '') => assert.ok(Math.abs(a - b) <= eps, `${what} ${a} vs ${b} (±${eps})`);
const MS = 1000 / 60;
/** Feeds views every 5 ticks from tick `from` to `to` with a send delay of base + jitter ms; returns { st, arrivals: [{ at, k }] }. */
function play(sy, from, to, { jitter = 0, me = true, onEvent = null, st = new GlideStream({ onEvent }) } = {}) {
  let seed = 7;
  const rnd = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
  const msgs = [];
  for (let k = from; k <= to; k += 5) msgs.push({ k, at: 1000 + k * MS + 40 + rnd() * jitter, m: sy.view(k, k === from, !me) });
  msgs.sort((a, b) => a.at - b.at);
  return { st, msgs, feedUntil(t) { while (msgs.length && msgs[0].at <= t) { const x = msgs.shift(); st.feed(x.m, x.at); } } };
}

console.log('decoding');
test('centimetres to metres, gliders and swarms', () => {
  const sy = glideSynth({ n: 5, me: 2 });
  const v = decodeView(sy.view(1300, true));
  assert.equal(v.t, 1300);
  assert.equal(v.me, sy.ids[2]);
  assert.equal(v.g.length, 5);
  near(v.r, sy.radius(1300), 0.006, 'radius');
  near(v.v, sy.speed(1300), 0.006, 'speed');
  assert.ok(v.ro && v.ro.length === 5 && v.r0 > 0);
  for (const g of v.g) assert.ok(Math.hypot(g.x, g.y) < v.r + 1, 'glider inside the tunnel');
  for (const s of v.sw) { assert.ok(s.z <= 80 && s.z >= -6); near(s.spd, sy.speed(Math.round(1300 - s.ag * 60)), 0.3, 'swarm speed from age'); }
  assert.equal(decodeView(sy.view(1300, false)).ro, null);
});
test('the body has tk, never t/k of its own (the server adds t:"view" and k)', () => {
  const vec = JSON.parse(fs.readFileSync(new URL('./glide-vectors.json', import.meta.url)));
  for (const v of vec) { assert.equal(typeof v.tk, 'number'); assert.ok(!('t' in v) && !('k' in v)); }
  const d = decodeView({ t: 'view', k: 9999, ...vec[0] });
  assert.equal(d.t, vec[0].tk);
});

console.log('motion formulas vs the C# sim (glide-vectors.json)');
test('every moving element evaluated from g0 / b0 at its age matches the server position', () => {
  const vec = JSON.parse(fs.readFileSync(new URL('./glide-vectors.json', import.meta.url)));
  let checked = 0, maxErr = 0;
  const kinds = new Set();
  for (const raw of vec) {
    const v = decodeView(raw);
    for (const s of v.sw) {
      if (!s.m) continue;
      s.m.forEach((m) => kinds.add(m.p));
      const src = s.k === 0 ? s.g0 : s.b0, now = s.k === 0 ? s.g : s.b;
      assert.ok(src && src.length === now.length, 'unmoved positions for every element');
      for (let k = 0; k * 3 + 2 < src.length; k++) {
        const p = evalMotion(s, [src[k * 3], src[k * 3 + 1], src[k * 3 + 2]], k, s.ag, v.r);
        const e = Math.max(Math.abs(p[0] - now[k * 3]), Math.abs(p[1] - now[k * 3 + 1]), Math.abs(p[2] - now[k * 3 + 2]));
        maxErr = Math.max(maxErr, e); checked++;
      }
    }
  }
  console.log(`      ${checked} elements, patterns ${[...kinds].join(' ')}, max error ${(maxErr * 100).toFixed(1)} cm`);
  assert.ok(checked > 50, 'enough moving elements in the vectors');
  assert.ok(kinds.size >= 6, 'several patterns covered');
  assert.ok(maxErr <= 0.04, 'within rounding');
});
test('tri has the phase of sin', () => { near(tri(Math.PI / 2), 1, 1e-9); near(tri(0), 0, 1e-9); near(tri(-Math.PI / 2), -1, 1e-9); near(tri(Math.PI / 4), 0.5, 1e-9); });

console.log('playback');
test('plays back a little late and interpolates gliders between samples', () => {
  const sy = glideSynth({ n: 8, me: 0 });
  const p = play(sy, 600, 900);
  p.feedUntil(1000 + 800 * MS + 40);
  const now = 1000 + 800 * MS + 40;
  const s = p.st.sample(now);
  assert.ok(s, 'a scene');
  const lag = (800 - s.t) * MS;
  assert.ok(lag >= 140 && lag <= 260, 'delay ' + lag.toFixed(0) + ' ms');
  // a glider between two samples: the lerp of the two
  const k0 = Math.floor(s.t / 5) * 5, f = (s.t - k0) / 5;
  const a = decodeView(sy.view(k0)).g[3], b = decodeView(sy.view(k0 + 5)).g[3], g = s.gliders[3];
  near(g.x, a.x + (b.x - a.x) * f, 0.002, 'x'); near(g.y, a.y + (b.y - a.y) * f, 0.002, 'y');
  assert.equal(s.gliders.filter((x) => x.me).length, 1);
  assert.equal(s.gliders.find((x) => x.me).id, sy.ids[0]);
});
test('smooth under network jitter: no glider jumps more than its speed allows between frames', () => {
  const sy = glideSynth({ n: 6, me: 0 });
  const p = play(sy, 300, 1200, { jitter: 70 });
  let prev = null, maxStep = 0, holds = 0;
  for (let t = 1000 + 400 * MS; t < 1000 + 1150 * MS; t += 16.7) {
    p.feedUntil(t);
    const s = p.st.sample(t);
    if (prev) for (let i = 0; i < 4; i++) maxStep = Math.max(maxStep, Math.hypot(s.gliders[i].x - prev.gliders[i].x, s.gliders[i].y - prev.gliders[i].y));
    if (prev && s.t === prev.t) holds++;
    prev = s;
  }
  assert.ok(maxStep < 0.2, 'max step ' + maxStep.toFixed(3) + ' m per frame');
  assert.ok(holds < 5, 'playback stalled ' + holds + ' times');
});
test('swarms fly on between samples at their own speed, then fade out behind the flock', () => {
  const sy = glideSynth({ n: 4 });
  const p = play(sy, 600, 1500);
  const zs = new Map();
  let faded = false, last = null;
  for (let t = 1000 + 700 * MS; t < 1000 + 1450 * MS; t += 16.7) {
    p.feedUntil(t);
    const s = p.st.sample(t);
    for (const w of s.swarms) {
      const prev = zs.get(w.id);
      if (prev) { const dz = prev.z - w.z, want = sy.speed(600) * (s.t - prev.t) / 60; near(dz, want, 0.6, 'swarm ' + w.id + ' step'); }
      zs.set(w.id, { z: w.z, t: s.t });
      assert.ok(w.z >= -FADE_SPAN - 2.01);
      if (w.z < 0 && w.fade < 1 && w.fade > 0) faded = true;
      // its distance is the server's own at the playback tick
      const srv = sy.view(Math.round(s.t)).sw.find((x) => x.id === w.id);
      if (srv) near(w.z, srv.z / 100, 0.45, 'z vs server');
    }
    last = s;
  }
  assert.ok(faded, 'a passed swarm faded out');
  assert.ok(last.swarms.length >= 1);
});
test('moving swarms are evaluated at the playback age (a windmill wall turns smoothly)', () => {
  const sy = glideSynth({ n: 4 });
  const p = play(sy, 300, 700);
  let seen = 0;
  for (let t = 1000 + 340 * MS; t < 1000 + 680 * MS; t += 16.7) {
    p.feedUntil(t);
    const s = p.st.sample(t);
    for (const w of s.swarms) {
      if (!w.m || w.k !== 0) continue;
      const th = 0.6 * w.ag + 0.3, g0 = w.g0;
      const x = g0[0] * Math.cos(th) - g0[1] * Math.sin(th), y = g0[0] * Math.sin(th) + g0[1] * Math.cos(th);
      const l = Math.hypot(x, y), lim = Math.max(0, s.r - 0.6 * g0[2]), k = l > lim ? lim / l : 1;
      near(w.g[0], x * k, 0.02, 'gap x'); near(w.g[1], y * k, 0.02, 'gap y');
      seen++;
    }
  }
  assert.ok(seen > 20, 'windmill frames checked: ' + seen);
});
test('events fire once each, as playback passes them', () => {
  const sy = glideSynth({ n: 8 });
  const evs = [];
  const p = play(sy, 400, 1400, { onEvent: (e) => evs.push(e) });
  for (let t = 1000 + 420 * MS; t < 1000 + 1400 * MS; t += 16.7) { p.feedUntil(t); p.st.sample(t); }
  const hits = evs.filter((e) => e.k === 'hit' && e.t === 540);
  assert.equal(hits.length, 2, 'hits at 9 s: ' + hits.length);   // gliders 1 and 5
  assert.equal(evs.filter((e) => e.k === 'out').length, 1);
  const keys = evs.map((e) => e.t + e.k + e.p);
  assert.equal(new Set(keys).size, keys.length, 'no duplicates');
});
test('a new round (the tick goes back) starts over; the roster survives in the full message', () => {
  const sy = glideSynth({ n: 3 });
  const st = new GlideStream();
  for (let k = 1000; k <= 1100; k += 5) st.feed(sy.view(k, k === 1000), 1000 + k * MS);
  assert.ok(st.roster && st.lastT === 1100);
  assert.equal(st.feed(sy.view(1100), 5000), null, 'a duplicate is dropped');
  st.feed(sy.view(0, true), 9000);
  assert.equal(st.lastT, 0);
  assert.equal(st.buf.length, 1);
  assert.ok(st.roster);
  assert.ok(st.sample(9200));
});

console.log('camera');
test('frames the flying flock, wider with speed', () => {
  const sy = glideSynth({ n: 36 });
  const st = new GlideStream();
  for (let k = 0; k <= 60; k += 5) st.feed(sy.view(1800 + k), 1000 + k * MS);
  const s = st.sample(1000 + 60 * MS + 400);
  const cam = new GlideCamera();
  const c = cam.update(s, 0.016, { aspect: 844 / 390 });
  assert.ok(c.pos[2] >= 5.5 && c.pos[2] < 60, 'distance ' + c.pos[2]);
  assert.ok(c.fov > 60 * Math.PI / 180 && c.fov <= 75 * Math.PI / 180);
  const slow = new GlideCamera().update({ ...s, v: 16 }, 0.016, {}), fast = new GlideCamera().update({ ...s, v: 42 }, 0.016, {});
  assert.ok(fast.fov > slow.fov);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
