// The online views' playback of the server streams under a real network (web/play/js/playclock.js and its users glidestream.js,
// trapdoorview.js, bumperstream.js): other players must never move back and forth. A player runs round a circle at a steady speed
// on the server; its samples cross a link with a round trip, jitter, a slower path for a while and 1-3 s stalls that end in a burst
// (the Azure link); the phone draws at ~60 fps. Measured per stream: frames whose drawn step goes against the true motion (back
// steps, and the largest in cm), playback-clock steps back, the largest error against the true path at the drawn tick, frame jumps.
//   node web/test/playclock-test.mjs [--verbose]
import assert from 'node:assert/strict';
import { PlaybackClock } from '../play/js/playclock.js';
import { GlideStream } from '../play/js/glidestream.js';
import { TrapdoorStream } from '../play/js/trapdoorview.js';
import { BumperStream, parseBumperView } from '../play/js/bumperstream.js';
import { rng } from './predict-harness.mjs';

const verbose = process.argv.includes('--verbose');
let failures = 0;
const check = (name, fn) => { try { fn(); console.log('ok   ' + name); } catch (e) { failures++; console.log('FAIL ' + name + '\n     ' + (e && e.message)); } };
const MS = 1000 / 60;
const cm = (v) => Math.round(v * 100);
// the true path: 3 m/s round a 3 m circle (and a 1 m wobble so the speed is not constant)
const truth = (t) => { const s = t / 60, a = s * 1.0; const r = 3 + 0.6 * Math.sin(s * 2.3); return [Math.cos(a) * r, Math.sin(a) * r]; };

/** The three streams behind one interface: feed(tick, now), draw(now) -> { t (playback tick), p: [x, y] } | null. */
const streams = {
  glide: () => {
    const st = new GlideStream();
    let first = true;
    return {
      every: 5,
      feed(k, now) {
        const p = truth(k);
        const m = { t: 'view', tk: k, me: 1, r: 600, v: 1600, dz: 0, g: [1, 0, 0, 0, 0, 0, 3, 0, 7, cm(p[0]), cm(p[1]), 0, 0, 0, 3, 0], sw: [], cam: [0, 0, 160], al: 2 };
        if (first) { m.ro = [{ id: 1, sl: 0, n: 'a', a: '', b: false }, { id: 7, sl: 1, n: 'b', a: '', b: false }]; m.r0 = 600; first = false; }
        st.feed(m, now);
      },
      draw(now) { const s = st.sample(now); if (!s) return null; const g = s.gliders.find((x) => x.id === 7); return { t: s.t, p: [g.x, g.y] }; },
    };
  },
  trapdoor: () => {
    const st = new TrapdoorStream();
    st.setLink('relay');
    let first = true;
    return {
      every: 4,
      feed(k, now) {
        const p = truth(k);
        const m = { t: 'view', n: k, ph: 0, a: 0, sk: 1, sw: 1571, fa: 0, p: [0, 0, 0, 0, 0, cm(p[0]), cm(p[1]), 0, 0, 1] };
        if (first) { Object.assign(m, { ids: [1, 7], sl: [0, 1], ro: 7, ri: 2.2, wn: 6, pr: 0 }); first = false; }
        st.feed(m, now);
      },
      draw(now) { const s = st.sample(now); if (!s) return null; const g = s.pl.find((x) => x.id === 7); return { t: s.n, p: [g.x, -g.z] }; },
    };
  },
  bumper: () => {
    const st = new BumperStream({ delayMs: 125 });
    return {
      every: 4,
      feed(k, now) {
        const p = truth(k), q = truth(k + 1), v = [(q[0] - p[0]) * 60, (q[1] - p[1]) * 60];
        st.push(parseBumperView({ t: 'view', k, tk: k, r: 7, tm: k / 60, al: 2, b: [[1, 0, 0, 0, 0, 0, 0, 100, 0], [7, 0, cm(p[0]), 0, cm(p[1]), cm(v[0]), cm(v[1]), 100, 0]] }), now);
      },
      draw(now) { const s = st.at(now); if (!s) return null; const b = s.balls.find((x) => x.id === 7); return { t: s.k, p: [b.x, -b.z] }; },
    };
  },
};

/** Runs a stream for `ms` over a link: rtt, jitter (ms), slow: [[startMs, durMs, extraMs]] a slower path, stalls: [[startMs, durMs]]. */
function run(make, { rtt = 200, jitter = 0, slow = [], stalls = [], ms = 30000, seed = 5 } = {}) {
  const R = rng(seed), s = make();
  const extra = (t) => { for (const [a, d, x] of slow) if (t >= a && t < a + d) return x; return 0; };
  const held = (t) => { for (const [a, d] of stalls) if (t >= a && t < a + d) return a + d; return null; };
  const q = [];
  let last = 0;
  for (let k = 600; (k - 600) * MS < ms; k += s.every) {
    const sent = (k - 600) * MS;
    let at = Math.max(last, sent + rtt / 2 + extra(sent) + (R() * 2 - 1) * jitter);
    const h = held(at); if (h != null) at = h + R() * 3;
    last = at; q.push({ k, at });
  }
  let backSteps = 0, backCm = 0, clockBack = 0, maxErr = 0, maxStep = 0, prev = null;
  for (let now = 0, i = 0; now < ms; now += MS + (R() * 2 - 1) * 1.5) {
    while (i < q.length && q[i].at <= now) { s.feed(q[i].k, 1000 + q[i].at); i++; }
    const d = s.draw(1000 + now);
    if (!d) continue;
    const tr = truth(d.t);
    if (prev && now > 1500) {
      if (d.t < prev.t - 1e-6) clockBack++;
      maxErr = Math.max(maxErr, Math.hypot(d.p[0] - tr[0], d.p[1] - tr[1]));
      const a = truth(d.t - 1), b = truth(d.t + 1), vx = b[0] - a[0], vy = b[1] - a[1], vl = Math.hypot(vx, vy);
      const along = ((d.p[0] - prev.p[0]) * vx + (d.p[1] - prev.p[1]) * vy) / vl;
      if (along < -0.005) { backSteps++; backCm = Math.max(backCm, -along * 100); }
      maxStep = Math.max(maxStep, Math.hypot(d.p[0] - prev.p[0], d.p[1] - prev.p[1]));
    }
    prev = d;
  }
  return { backSteps, backCm: +backCm.toFixed(1), clockBack, maxErrCm: +(maxErr * 100).toFixed(1), maxStepCm: +(maxStep * 100).toFixed(1) };
}

const NETS = {
  'jitter ±30': { rtt: 150, jitter: 30 },
  'jitter ±60': { rtt: 250, jitter: 60 },
  'slower path +150 ms for 5 s': { rtt: 200, jitter: 20, slow: [[8000, 5000, 150]] },
  'stalls 1-3 s, bursts': { rtt: 250, jitter: 60, stalls: [[6000, 1000], [12000, 2000], [20000, 3000]] },
};
const rows = [];
for (const [name, make] of Object.entries(streams)) {
  for (const [net, o] of Object.entries(NETS)) {
    const r = run(make, o);
    rows.push({ stream: name, net, ...r });
    check(`${name}, ${net}: other players never step back, the clock never goes back`, () => {
      assert.equal(r.clockBack, 0, 'playback clock steps back');
      assert.ok(r.backCm < 1, `largest backward step ${r.backCm} cm (${r.backSteps} frames)`);
    });
  }
}

// ------------------------------------------------------------------ the clock itself
check('clock: the delay grows with the jitter at once and shrinks slowly; it stays in [min, max]', () => {
  const c = new PlaybackClock({ minDelayMs: 150, maxDelayMs: 600 });
  const R = rng(3);
  let now = 0;
  for (let k = 0; k < 600; k += 5) { now = k * MS + 100 + R() * 10; c.arrive(k, now); c.tick(now); }
  const calm = c.delayMs;
  for (let k = 600; k < 900; k += 5) { now = k * MS + 100 + R() * 200; c.arrive(k, now); c.tick(now); }
  const rough = c.delayMs;
  for (let k = 900; k < 1500; k += 5) { now = k * MS + 100 + R() * 10; c.arrive(k, now); c.tick(now); }
  const after = c.delayMs;
  if (verbose) console.log('     delay calm', calm.toFixed(0), 'rough', rough.toFixed(0), 'calm again', after.toFixed(0));
  assert.ok(calm >= 150 && calm < 200, `calm ${calm}`);
  assert.ok(rough > calm + 100 && rough <= 600, `rough ${rough}`);
  assert.ok(after < rough && after > calm, `shrinks slowly: ${after}`);
});
check('clock: after a 3 s stall the burst is caught up at most 3x, then it runs at real time', () => {
  const c = new PlaybackClock({ minDelayMs: 150 });
  let k = 0, prev = null, maxRate = 0;
  for (let now = 0; now < 12000; now += MS) {
    while (k * MS + 100 <= now && !(now > 4000 && now < 7000)) { c.arrive(k, Math.max(now, k * MS + 100)); k += 5; }
    const t = c.tick(now);
    if (prev != null && now > 1000) maxRate = Math.max(maxRate, (t - prev) / 1);
    prev = t;
  }
  assert.ok(maxRate <= 3.01, `rate ${maxRate}`);
  const lag = 12000 / MS - prev;
  assert.ok(lag > 6 && lag < 16, `back to the normal delay: ${(lag * MS).toFixed(0)} ms behind`);
});

console.table(rows);
if (failures) { console.log(`${failures} failed`); process.exit(1); }
console.log('all passed');
