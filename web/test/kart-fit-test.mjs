// Unit tests for the phone's kart fit (web/play/js/kartfx.js wheelLift / groundNormal, web/play/js/models3d.js driver seat), no browser needed:
//   node web/test/kart-fit-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// The TV's KartFit (game/src/Minigames/Common/Logic/KartFit.cs) is the reference: the tables here must match it, and the same geometry checks
// run on the car glbs in tests/PartyElephant.Tests/GameKartGroundContactTests.cs. Covers: a tyre lifted by wheelLift touches a sloped, banked
// ground within a millimetre through camber and steering (never under it), groundNormal recovers the ground from the four hubs in any order,
// and the driver table (rims, scale, feet) and the wheel travel are the TV's.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';

// models3d.js reads the Graphics choice (gpucaps.js) at import: a minimal fake browser
globalThis.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
Object.defineProperty(globalThis, 'navigator', { value: { deviceMemory: 8, hardwareConcurrency: 8 }, configurable: true });
globalThis.location = { search: '' };
globalThis.document = { createElement: () => ({ getContext: () => null }) };

const { wheelLift, groundNormal, WHEEL_TRAVEL } = await import('../play/js/kartfx.js');
const { DRIVER_RIM, DRIVER_SCALE, driverFeet, CAR_FILES } = await import('../play/js/models3d.js');

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };

const here = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'));
const kartFit = fs.readFileSync(path.join(here, '../../game/src/Minigames/Common/Logic/KartFit.cs'), 'utf8');
const csFloats = (re) => { const m = kartFit.match(re); assert.ok(m, 'KartFit.cs: ' + re); return m[1].split(',').map((s) => parseFloat(s)); };
const csStrings = (re) => { const m = kartFit.match(re); assert.ok(m, 'KartFit.cs: ' + re); return m[1].split(',').map((s) => s.trim().replace(/"/g, '')); };

// ---- small vector helpers
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const norm = (a) => { const l = Math.hypot(a[0], a[1], a[2]); return [a[0] / l, a[1] / l, a[2] / l]; };
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const rotX = (v, t) => [v[0], v[1] * Math.cos(t) - v[2] * Math.sin(t), v[1] * Math.sin(t) + v[2] * Math.cos(t)];
const rotZ = (v, t) => [v[0] * Math.cos(t) - v[1] * Math.sin(t), v[0] * Math.sin(t) + v[1] * Math.cos(t), v[2]];
const rotY = (v, t) => [v[0] * Math.cos(t) + v[2] * Math.sin(t), v[1], -v[0] * Math.sin(t) + v[2] * Math.cos(t)];

console.log('the TV\'s numbers');
test('driver table, scale and wheel travel match KartFit.cs', () => {
  assert.deepEqual(DRIVER_RIM, csFloats(/Rim = \[([^\]]+)\]/));
  assert.equal(DRIVER_SCALE, csFloats(/DriverScale = ([\d.]+)f/)[0]);
  assert.equal(WHEEL_TRAVEL, csFloats(/MaxTravel = ([\d.]+)f/)[0]);
  assert.deepEqual(CAR_FILES, csStrings(/Cars = \[([^\]]+)\]/));
});
test('drivers sit with the shoulders 5 cm above the rim (KartFit.DriverFeet)', () => {
  const [frac] = csFloats(/ShoulderFrac = ([\d.]+)f/), [clear] = csFloats(/ShoulderClear = ([\d.]+)f/);
  for (let car = 0; car < 6; car++) {
    const feet = driverFeet(car);
    assert.ok(Math.abs(feet - (DRIVER_RIM[car] + clear - frac * DRIVER_SCALE)) < 1e-6, `car ${car}: feet ${feet}`);
    assert.ok(feet + frac * DRIVER_SCALE > DRIVER_RIM[car] + 0.02, `car ${car}: shoulders under the rim`);
    assert.ok(feet + DRIVER_SCALE > DRIVER_RIM[car] + 0.4, `car ${car}: the head does not clear the rim`);
  }
});

console.log('tyres on the ground');
test('groundNormal recovers a sloped, banked ground from four hubs in any order', () => {
  for (const [slope, bank] of [[0, 0], [0.28, -0.12], [-0.34, 0.12]]) {
    const n = norm(rotZ(rotX([0, 1, 0], slope), bank));
    const y = (x, z) => -(n[0] * x + n[2] * z) / n[1];
    const hubs = [[-0.7, 0.9], [0.7, 0.9], [0.7, -0.8], [-0.7, -0.8]].map(([x, z]) => [x, y(x, z), z]);
    for (const order of [[0, 1, 2, 3], [3, 1, 0, 2], [2, 0, 3, 1]]) {
      const g = groundNormal(order.map((i) => hubs[i]));
      assert.ok(dot(g, n) > 0.99999, `slope ${slope} bank ${bank} order ${order}: ${g}`);
    }
  }
  assert.deepEqual(groundNormal([[0, 1, 0], [1, null, 0]]), [0, 1, 0]);
});
test('a lifted tyre touches the ground within a millimetre through slope, bank, camber and steering', () => {
  const radius = 0.31, side = 0.13;
  let worst = 0, worstUnder = 0;
  for (const slope of [-0.34, 0, 0.28]) for (const bank of [-0.12, 0, 0.12]) for (const camber of [-0.25, 0, 0.2]) for (const steer of [0, 0.45]) for (const drop of [-0.15, 0, 0.15]) {
    const n = norm(rotY(rotZ(rotX([0, 1, 0], slope), bank), 0.7));
    const groundAt = (x, z) => -(n[0] * x + n[2] * z) / n[1];
    const hub = [0.8, 0.31 + drop, 1.1];
    const axle = norm(rotY(rotZ([1, 0, 0], camber), steer));
    const g = groundAt(hub[0], hub[2]);
    const lift = wheelLift(hub[1], axle, radius, g, groundNormal([[-1, groundAt(-1, -1), -1], [1, groundAt(1, -1), -1], [1, groundAt(1, 1), 1], [-1, groundAt(-1, 1), 1]]), side);
    // the tyre: two rims of the cylinder, sampled finely
    const u = norm(cross(axle, [0, 1, 0])), v = cross(axle, u);
    let low = Infinity;
    for (const s of [-side, side]) for (let i = 0; i < 720; i++) {
      const t = (i / 720) * Math.PI * 2;
      const p = [0, 1, 2].map((k) => hub[k] + axle[k] * s + radius * (Math.cos(t) * u[k] + Math.sin(t) * v[k]) + (k === 1 ? lift : 0));
      low = Math.min(low, dot(n, p));
    }
    worst = Math.max(worst, Math.abs(low)); worstUnder = Math.min(worstUnder, low);
  }
  assert.ok(worstUnder > -0.001, `a tyre sinks ${(-worstUnder * 100).toFixed(2)} cm`);
  assert.ok(worst < 0.001, `a tyre is ${(worst * 100).toFixed(2)} cm off the ground`);
});
test('the travel is capped', () => {
  assert.equal(wheelLift(5, [1, 0, 0], 0.3, 0), -WHEEL_TRAVEL);
  assert.equal(wheelLift(-5, [1, 0, 0], 0.3, 0), WHEEL_TRAVEL);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
