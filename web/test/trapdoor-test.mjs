// Unit tests for the phone's Trapdoor Twirl landscape view data side (web/play/js/trapdoorview.js; no browser needed):
//   node web/test/trapdoor-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers the `view` stream played back from ~10-15 samples a second (the fake sim, trapdoor-fake.mjs): smooth roulette angle at 30 fps,
// the brake never passing the stop, events once each, a held (unchanged) stage, practice -> round restarts, a new player set; and the
// stage layout (posts, bulbs, islands), the trapdoor layout per sector set, the sector test, and the HUD strings in both languages.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrapdoorStream, stageLayout, flapLayout, inSector, wheelAngle, outerRadius, treeScale, angleDiff, PHASES } from '../play/js/trapdoorview.js';
import { makeFakeTrapdoor, LEN } from './trapdoor-fake.mjs';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e && e.stack || e).toString().split('\n').slice(0, 3).join('\n      ')); } };
const TAU = Math.PI * 2;

/** Feeds the fake at 15 samples a second (every 4 ticks, 66.7 ms apart) and renders at 30 fps; returns the rendered states. */
function play(fake, seconds, { start = fake.full(), jitter = 0, every = 4 } = {}) {
  const s = new TrapdoorStream();
  s.setLink('direct');
  let now = 1000, nextFeed = now;
  s.feed(start, now);
  const out = [];
  let seed = 5;
  const rnd = () => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; };
  for (let f = 0; f < seconds * 30; f++) {
    now += 1000 / 30;
    while (nextFeed <= now) { nextFeed += every * 1000 / 60; s.feed(fake.advance(every), nextFeed + rnd() * jitter); }
    const v = s.sample(now);
    if (v) out.push(v);
  }
  return { s, out };
}

test('stream: nothing before the first full message, then every player in id order', () => {
  const s = new TrapdoorStream();
  const f = makeFakeTrapdoor({ n: 6 });
  assert.equal(s.feed(f.advance(4), 0), false, 'a partial view without the ids is ignored');
  assert.equal(s.sample(100), null);
  s.feed(f.full(), 0);
  const v = s.sample(400);
  assert.ok(v && v.ok);
  assert.deepEqual(v.pl.map((p) => p.id), f.ids);
  assert.equal(v.ro, Math.round(outerRadius(6) * 100) / 100);
});

test('stream: the sweeping wheel turns smoothly at 30 fps from 15 samples a second (no step bigger than the spin allows)', () => {
  const f = makeFakeTrapdoor({ n: 8 });
  const { out } = play(f, 2.5, { jitter: 20 });
  const sweep = out.filter((v) => v.ph === 'sweep' && !v.starved);
  assert.ok(sweep.length > 30);
  let worst = 0;
  for (let i = 1; i < sweep.length; i++) worst = Math.max(worst, Math.abs(angleDiff(sweep[i - 1].ang, sweep[i].ang)));
  // 5 rad/s at 30 fps = 0.167 rad a frame; allow for jitter correction but no jumps
  assert.ok(worst < 0.3, 'largest frame step ' + worst.toFixed(3));
});

test('stream: while braking the wheel never runs past where it stops, and stops there', () => {
  const f = makeFakeTrapdoor({ n: 8 });
  const { out } = play(f, 11);
  const count = out.filter((v) => v.ph === 'count');
  assert.ok(count.length > 100);
  const dir = Math.sign(count[0].av) || 1;
  let back = 0;
  for (let i = 1; i < count.length; i++) if (angleDiff(count[i - 1].ang, count[i].ang) * dir < -0.02) back++;
  assert.equal(back, 0, 'the wheel crept backwards');
  const drop = out.find((v) => v.ph === 'drop');
  assert.ok(drop);
  assert.ok(Math.abs(angleDiff(count[count.length - 1].ang, drop.ang)) < 0.08, 'the stop matches the frozen angle');
});

test('stream: the countdown runs down, the doors open in the drop and shut in the rest', () => {
  const f = makeFakeTrapdoor({ n: 4 });
  const { out } = play(f, 11);
  const cds = out.filter((v) => v.ph === 'count').map((v) => v.cd);
  assert.ok(cds[0] > 4.5 && cds[cds.length - 1] < 0.3);
  for (let i = 1; i < cds.length; i++) assert.ok(cds[i] <= cds[i - 1] + 1e-6);
  assert.ok(out.some((v) => v.ph === 'drop' && v.open && v.fa > 1.4));
  assert.ok(out.filter((v) => v.ph === 'sweep').every((v) => !v.open));
});

test('stream: events come once each, in order, as playback passes them', () => {
  const f = makeFakeTrapdoor({ n: 10 });
  const { out } = play(f, 12);
  const ev = out.flatMap((v) => v.events);
  const keys = ev.map((e) => e.t + ':' + e.k + ':' + e.p);
  assert.equal(new Set(keys).size, keys.length, 'an event fired twice');
  for (const k of ['count', 'brake', 'freeze']) assert.ok(ev.some((e) => e.k === k), 'no ' + k);
  for (let i = 1; i < ev.length; i++) assert.ok(ev[i].t >= ev[i - 1].t - 0.001);
  const fz = out.find((v) => v.events.some((e) => e.k === 'freeze'));
  assert.ok(fz.n >= ev.find((e) => e.k === 'freeze').t - 0.5, 'an event fired before playback reached it');
});

test('stream: a fall shows: the player drops (y falls) and is then gone (state 3)', () => {
  const f = makeFakeTrapdoor({ n: 16 });
  const { out } = play(f, 12);
  const fell = out.flatMap((v) => v.events).filter((e) => e.k === 'fell').map((e) => e.p);
  assert.ok(fell.length > 0, 'nobody fell in the fake');
  const id = fell[0];
  const states = out.map((v) => v.pl.find((p) => p.id === id));
  assert.ok(states.some((p) => p.s === 2 && p.y < -0.5));
  assert.equal(states[states.length - 1].s, 3);
});

test('stream: positions are interpolated between samples (no 15 Hz stepping)', () => {
  const f = makeFakeTrapdoor({ n: 6 });
  const { out } = play(f, 2);
  const xs = out.slice(10, 40).map((v) => v.pl[0].z);
  const distinct = new Set(xs.map((x) => x.toFixed(4))).size;   // player 0 jogs round the ring from angle 0: along z
  assert.ok(distinct > 25, 'frames repeat the same position: ' + distinct);
});

test('stream: a stage held unchanged (resent only every 0.5 s) holds, it is not smeared over the gap', () => {
  const s = new TrapdoorStream();
  const f = makeFakeTrapdoor({ n: 4 });
  const a = f.full(); s.feed(a, 0);
  const b = { ...f.advance(30), n: a.n + 30, k: a.n + 30 };
  s.feed(b, 500);
  assert.equal(s.buf.length, 3, 'a hold sample is inserted before the late one');
  assert.equal(s.buf[1].n, b.n - 3);
  assert.deepEqual(s.buf[1].p, s.buf[0].p);
});

test('stream: practice -> the real round (the tick goes back) and a new player set start over', () => {
  const s = new TrapdoorStream();
  const f = makeFakeTrapdoor({ n: 4, practice: true });
  s.feed(f.full(), 0);
  for (let i = 0; i < 40; i++) s.feed(f.advance(4), i * 66);
  assert.ok(s.lastN > 150);
  const g = makeFakeTrapdoor({ n: 4 });
  s.feed(g.full(), 3000);
  assert.equal(s.lastN, 0, 'restarted');
  const gen = s.gen;
  const h = makeFakeTrapdoor({ n: 5 });
  s.feed(h.full(), 4000);
  assert.equal(s.gen, gen + 1, 'a new set of players rebuilds');
  assert.equal(s.meta.ids.length, 5);
});

test('stream: starved (the stream stopped), it holds the last state and keeps the wheel turning only briefly', () => {
  const f = makeFakeTrapdoor({ n: 4 });
  const s = new TrapdoorStream();
  s.feed(f.full(), 0);
  for (let i = 1; i <= 10; i++) s.feed(f.advance(4), i * 66.7);
  const a = s.sample(2000), b = s.sample(4000);
  assert.ok(a.starved && b.starved);
  assert.ok(Math.abs(angleDiff(a.ang, b.ang)) < 1e-6, 'the wheel keeps turning without data');
});

test('wheelAngle: integrates the spin between samples and lands on the later sample', () => {
  const a = { n: 0, a: 0, av: 6, aa: 0, ph: 'sweep' }, b = { n: 4, a: 0.4, av: 6, aa: 0, ph: 'sweep' };
  assert.ok(Math.abs(wheelAngle(a, b, 2 / 60).ang - 0.2) < 1e-6);
  assert.ok(Math.abs(wheelAngle(a, b, 4 / 60).ang - 0.4) < 1e-6);
  // braking to a stop inside the interval: never past it
  const c = { n: 0, a: 0, av: 2, aa: -4, ph: 'count' }, d = { n: 60, a: 0.5, av: 0, aa: 0, ph: 'count' };
  const end = wheelAngle(c, d, 1).ang;
  assert.ok(Math.abs(end - 0.5) < 1e-6);
  for (let t = 0; t <= 1; t += 0.05) assert.ok(wheelAngle(c, d, t).ang <= 0.5 + 1e-6);
});

test('layout: rim posts every ~2.4 m (8..28), six bulbs per span hanging between them, seven islands outside the rim', () => {
  for (const n of [1, 8, 16, 36]) {
    const ro = outerRadius(n), l = stageLayout(ro);
    assert.equal(l.posts.length, Math.max(8, Math.min(28, Math.floor(TAU * ro / 2.4))));
    assert.equal(l.bulbs.length, l.posts.length * 6);
    assert.ok(l.bulbs.every((b) => b.y <= 0 && b.y >= -0.17));
    assert.equal(l.islands.length, 7);
    for (const s of l.islands) { const r = Math.hypot(s.x, s.z); assert.ok(r >= ro + 5 - 1e-9 && r <= ro + 10 + 1e-9); assert.ok(s.y <= -2.5 && s.y >= -5.5); assert.ok('abc'.includes(s.kind)); }
  }
  assert.equal(treeScale(outerRadius(1)), 0.8);
  assert.equal(treeScale(outerRadius(36)), 1);
});

test('flaps: two doors per open quarter, hinged on its radial edges, reaching toward its centre line', () => {
  const one = flapLayout(1, Math.PI / 2);
  assert.equal(one.length, 2);
  for (const f of one) { assert.ok(Math.abs(Math.abs(f.off) - Math.PI / 4) < 1e-9); assert.equal(f.dir, -Math.sign(f.off)); assert.ok(Math.abs(f.span - Math.PI / 4) < 1e-9); }
  assert.equal(flapLayout(2, Math.PI / 2).length, 4);
  const three = flapLayout(1, 3 * Math.PI / 2);
  assert.equal(three.length, 6);
  // every door covers its half of a quarter: together they tile the sector exactly once
  const cover = three.map((f) => [Math.min(f.off, f.off + f.dir * f.span), Math.max(f.off, f.off + f.dir * f.span)]).sort((a, b) => a[0] - b[0]);
  assert.ok(Math.abs(cover[0][0] + 3 * Math.PI / 4) < 1e-9 && Math.abs(cover[5][1] - 3 * Math.PI / 4) < 1e-9);
  for (let i = 1; i < 6; i++) assert.ok(Math.abs(cover[i][0] - cover[i - 1][1]) < 1e-9);
});

test('inSector: the TV shader test (k sectors, wrap-around)', () => {
  assert.ok(inSector(0.1, 0, 1, Math.PI / 2));
  assert.ok(!inSector(1.0, 0, 1, Math.PI / 2));
  assert.ok(inSector(Math.PI + 0.1, 0, 2, Math.PI / 2));
  assert.ok(inSector(-3.1, 3.1, 1, 0.3));
});

test('fake: the phases run in the sim order with the sim lengths', () => {
  const f = makeFakeTrapdoor({ n: 2 });
  const seen = [];
  for (let i = 0; i < 60 * 12; i++) { const m = f.advance(1); const ph = PHASES[m.ph]; if (seen[seen.length - 1] !== ph) seen.push(ph); }
  assert.deepEqual(seen.slice(0, 5), ['sweep', 'count', 'drop', 'rest', 'sweep']);
  assert.equal(LEN.count, 300);
});

test('i18n: the HUD strings exist in both languages', () => {
  for (const lang of ['en', 'zh-TW']) {
    const d = JSON.parse(fs.readFileSync(new URL(`../play/i18n/${lang}.json`, import.meta.url), 'utf8'));
    for (const k of ['td.wave', 'td.twoTraps', 'td.oneSafe', 'td.loading', 'td.you', 'ctl.shove', 'play.out', 'play.won']) assert.ok(d[k], lang + ' ' + k);
    assert.match(d['td.wave'], /\{n\}.*\{total\}/);
  }
});

test('assets: the stage glbs, their textures and the clips are there', () => {
  const dir = new URL('../../game/assets/minigames/trapdoor/phone/', import.meta.url);
  const meta = JSON.parse(fs.readFileSync(new URL('stage.json', dir), 'utf8'));
  for (const f of ['td_box', 'td_pillar', 'td_star', 'td_post', 'td_island_a', 'td_island_b', 'td_island_c']) {
    const b = fs.readFileSync(new URL(f + '.glb', dir));
    assert.equal(b.toString('latin1', 0, 4), 'glTF');
    const j = JSON.parse(b.toString('utf8', 20, 20 + b.readUInt32LE(12)));
    for (const im of j.images || []) {
      assert.ok(im.uri && /\.webp$/.test(im.uri), f + ': embedded image');
      assert.ok(fs.existsSync(new URL(im.uri, dir)), f + ': ' + im.uri);
      assert.ok(fs.existsSync(new URL(im.uri.replace(/\.webp$/, '_512.webp'), dir)), f + ': 512 copy of ' + im.uri);
    }
  }
  assert.ok(meta.anchors.StarAnchor && meta.anchors.BulbAnchor);
  for (const m of ['d', 'n']) for (const z of ['', '_512']) assert.ok(fs.existsSync(new URL(`td_wood_${m}${z}.webp`, dir)), 'floor ' + m + z);
  const clips = JSON.parse(fs.readFileSync(new URL('../play/trapdoor3d/clips.json', import.meta.url), 'utf8')).clips;
  for (const c of ['idle', 'run', 'fall', 'jump', 'shock', 'cheer', 'effort']) assert.ok(clips.includes(c), 'clip ' + c);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
