// Unit tests for the phone's pick-screen kart (web/play/js/pickkart.js), no browser needed:
//   node web/test/pickkart-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// The TV's PickKarts (game/src/Screens/PickKarts.cs) is the reference: the pose constants must match it, the camera fit keeps the whole sweep in
// 90 % x 86 % of the canvas with the silhouette centre 2 % above the middle, and the fallback sheet tiles cover the 36 paints.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';

const { HERO, SWEEP, PERIOD, ELEV, DASHER, SHEET, CAR_IDS, CAR_FIT, carIndex, pickFit, sweepYaw, sheetTile } = await import('../play/js/pickkart.js');

// pickcars.js (DOM-free helpers) needs base.js, which reads the page at import: a minimal fake browser
globalThis.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
Object.defineProperty(globalThis, 'navigator', { value: { language: 'en' }, configurable: true });
globalThis.location = { search: '', href: 'http://x/' };
globalThis.document = { createElement: () => ({ getContext: () => null }), documentElement: { dataset: {} }, querySelector: () => null };
const { barFill, barText } = await import('../play/js/pickcars.js');

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const here = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'));
const cs = fs.readFileSync(path.join(here, '../../game/src/Screens/PickKarts.cs'), 'utf8');
const csFloat = (re) => { const m = cs.match(re); assert.ok(m, 'PickKarts.cs: ' + re); return parseFloat(m[1]); };

test('pose constants match PickKarts.cs', () => {
  assert.equal(HERO, csFloat(/HeroYaw = ([\d.]+)f/));
  assert.equal(SWEEP, csFloat(/Sweep = ([\d.]+)f/));
  assert.equal(PERIOD, csFloat(/Period = ([\d.]+)f/));
  assert.equal(ELEV, csFloat(/Elevation = ([\d.]+)f/));
});
test('the sweep stays between 38° and 70° and starts at the hero angle', () => {
  assert.equal(sweepYaw(0), HERO);
  for (let t = 0; t < PERIOD; t += 0.1) { const y = sweepYaw(t); assert.ok(y >= HERO - SWEEP - 1e-9 && y <= HERO + SWEEP + 1e-9, `t ${t}: ${y}`); }
  assert.ok(Math.abs(sweepYaw(PERIOD / 4) - (HERO + SWEEP)) < 1e-9);
});
test('the fit keeps the sweep bounds in 90 % of the width and 86 % of the height', () => {
  for (const aspect of [16 / 9, 1, 2.6, 0.8]) {
    const f = pickFit(aspect), su = DASHER.u[1] - DASHER.u[0], sv = DASHER.v[1] - DASHER.v[0];
    const w = f.size * aspect;
    assert.ok(su <= 0.9 * w + 1e-9 && sv <= 0.86 * f.size + 1e-9, `aspect ${aspect}`);
    assert.ok(Math.abs(su - 0.9 * w) < 1e-9 || Math.abs(sv - 0.86 * f.size) < 1e-9, `aspect ${aspect}: one side touches its limit`);
    // the target projects to the bounds' centre, shifted down by 2 % of the height (the silhouette sits 2 % above the middle)
    const e = ELEV * Math.PI / 180, u = -f.target[0], v = f.target[1] * Math.cos(e) + f.target[2] * Math.sin(e);
    assert.ok(Math.abs(u - (DASHER.u[0] + DASHER.u[1]) / 2) < 1e-9);
    assert.ok(Math.abs(v - ((DASHER.v[0] + DASHER.v[1]) / 2 - 0.02 * f.size)) < 1e-9);
  }
});
test('fallback tiles: 12 hues per tone sheet, 4 x 3, no overlap', () => {
  const seen = new Set();
  for (let p = 0; p < 36; p++) {
    const t = sheetTile(p);
    assert.equal(t.tone, Math.floor(p / 12));
    assert.ok(t.x >= 0 && t.x + SHEET.w <= SHEET.w * 4 && t.y >= 0 && t.y + SHEET.h <= SHEET.h * 3);
    const k = `${t.tone}:${t.x}:${t.y}`;
    assert.ok(!seen.has(k), 'duplicate tile ' + k);
    seen.add(k);
  }
  assert.deepEqual(sheetTile(-1), sheetTile(35));
});
test('the three fallback sheets exist at their size (assets-src/ui/icons3d build, pick set)', () => {
  for (const name of ['plain', 'dots', 'stripes']) {
    const f = path.join(here, `../play/img/pick/dasher_pick_${name}.webp`);
    assert.ok(fs.existsSync(f), f);
    const b = fs.readFileSync(f);
    assert.equal(b.toString('ascii', 0, 4), 'RIFF'); assert.equal(b.toString('ascii', 8, 12), 'WEBP');
    assert.ok(b.length < 400 * 1024, `${name}: ${b.length} bytes`);
  }
});

test('cars: the game\'s order, a fit for each, the roster thumbnail sheets', () => {
  const rc = fs.readFileSync(path.join(here, '../../src/PartyElephant.Core/Minigames/Rally/RallyCars.cs'), 'utf8');
  const ids = [...rc.matchAll(/public static readonly RallyCar \w+ = new\("(\w+)"/g)].map((m) => m[1]);
  assert.deepEqual(CAR_IDS, ids);
  assert.equal(CAR_FIT.length, CAR_IDS.length);
  for (const f of CAR_FIT) { assert.ok(f.u[1] > f.u[0] && f.v[1] > f.v[0] && f.foot.length === 2 && f.wheels.length === 4); }
  assert.equal(carIndex('snowplow'), 2); assert.equal(carIndex(undefined), 0);
  for (const id of CAR_IDS) {
    const b = fs.readFileSync(path.join(here, `../play/img/pick/mini_${id}.webp`));
    assert.equal(b.toString('ascii', 8, 12), 'WEBP');
    assert.ok(b.length < 80 * 1024, `${id}: ${b.length} bytes`);
  }
});

test('car sheets (data/cars.json, from RallyCarSheet: SessionPickTests keeps them equal): both games, six bars, wording for every trait', () => {
  const d = JSON.parse(fs.readFileSync(path.join(here, '../play/data/cars.json'), 'utf8'));
  assert.deepEqual(d.bars, ['speed', 'accel', 'handling', 'weight', 'drift', 'offroad']);
  const en = JSON.parse(fs.readFileSync(path.join(here, '../play/i18n/en.json'), 'utf8')), zh = JSON.parse(fs.readFileSync(path.join(here, '../play/i18n/zh-TW.json'), 'utf8'));
  for (const game of ['rally', 'pop']) {
    assert.deepEqual(d[game].map((c) => c.id), CAR_IDS);
    for (const c of d[game]) {
      assert.equal(c.bars.length, 6);
      assert.ok(c.bars.every((v) => v >= 0.5 && v <= 5.5), c.id);
      for (const k of [...c.pros.map((x) => 'pick.car.pro.' + x), ...c.cons.map((x) => 'pick.car.con.' + x)]) { assert.ok(en[k], 'en ' + k); assert.ok(zh[k], 'zh ' + k); }
    }
  }
  for (const k of d.bars) { assert.ok(en['pick.stat.' + k] && zh['pick.stat.' + k], k); }
  assert.equal(barFill(5.5), 1); assert.equal(barFill(0), 0); assert.equal(barText(3), '3'); assert.equal(barText(4.44), '4.4');
});

console.log(`pickkart: ${passed} passed, ${failed} failed`);
if (failed) process.exit(1);
