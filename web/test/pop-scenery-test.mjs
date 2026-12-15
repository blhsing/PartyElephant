// Node test of Jingle Pop's textured phone scenery placements (web/play/js/popscenery.js): the TV's layouts ported to the phone.
//   node web/test/pop-scenery-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { DotNetRandom, giftMoundLayout, sceneryInstances, resolveMatrix, aliasMatrix, matCol, matOf, MAT, MAT_STEP, trainCarAlias } from '../play/js/popscenery.js';
import { PopModel } from '../play/js/popmodel.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e.stack || e.message)); } };
const data = JSON.parse(fs.readFileSync(new URL('../play/data/pop/snow-globe.json', import.meta.url)));

test('DotNetRandom matches C# new Random(5) (values from .NET)', () => {
  const r = new DotNetRandom(5);
  assert.deepEqual([r.nextDouble(), r.nextDouble(), r.nextDouble(), r.nextDouble()], [0.33836984091362443, 0.2844184475412678, 0.2629626417825756, 0.6253758443637638]);
  assert.equal(r.next(7), 3);
});
test('the gift-mound layout: four sides, three layers, the ramp side open', () => {
  const l = giftMoundLayout();
  assert.equal(l.length, 60);
  assert.ok(l.every((g) => !(Math.abs(g.yawDeg) < 8 && g.pos[2] > 5 && Math.abs(g.pos[0]) < 5.5)), 'nothing on the ramp side');
  assert.ok(l.every((g) => g.size[1] > 0 && g.pos[1] + g.size[1] <= 4.31));
});
test('material codes survive in the vertex alpha and stay above the toon shader threshold', () => {
  for (let code = 0; code <= 9; code++) for (const p of [0, 0.3, 1]) {
    const c = matCol([0.2, 0.3, 0.4], code, p), m = matOf(Math.fround(c[3]));
    assert.equal(m.code, code); if (code) assert.ok(Math.abs(m.param - p) < 1e-3);
    assert.ok(c[3] > 0.85); assert.deepEqual(c.slice(0, 3), [0.2, 0.3, 0.4]);
  }
  assert.equal(MAT.ice, 4); assert.ok(MAT_STEP * 10 < 0.15);
});
test('the train cars follow PopTrain.TrainStem', () => {
  assert.deepEqual([0, 1, 2, 3, 4, 5].map(trainCarAlias), ['trainLoco', 'trainTender', 'trainGifts', 'trainCoach', 'trainGifts', 'trainCoach']);
});

for (const players of [8, 12, 36]) {
  test(`${players} players: every decor item, rock row, wall cell and landmark gets a kit prop`, () => {
    const model = new PopModel(data, players);
    const inst = sceneryInstances(model);
    const by = (a) => inst.filter((i) => i.alias === a).length;
    const decor = (k) => model.decor.filter((d) => d.kind === k).length;
    assert.equal(by('firTree'), decor('fir')); assert.equal(by('pine'), decor('pine')); assert.equal(by('snowman'), decor('snowman'));
    assert.equal(by('giftStack'), decor('giftStack')); assert.equal(by('cottage'), decor('cottage'));
    assert.equal(by('lantern'), model.decor.filter((d) => d.lantern).length);
    assert.equal(by('christmasTree'), 1);
    assert.equal(by('workshop'), model.radius >= 80 ? 1 : 0);
    for (const i of inst) { assert.equal(i.M.length, 16); assert.ok(i.M.every(Number.isFinite)); }
    // rock solids and plain walls are replaced (the light meshes of exactly these go away when the kit is on)
    const walls = model.solids.filter((s) => s.spin === 0 && s.id !== 'tree' && !s.breakable && s._gi < 0 && s.shape === 'rect' && !/^(browBoulder|ridge|rock)/i.test(s.id));
    assert.ok(by('giftWall') >= walls.length);
    console.log(`        ${players}: ${inst.length} props (${by('firTree')} firs, ${by('boulder')} rocks, ${by('giftWall')} wall cells, ${inst.filter((i) => /^giftBox|^present/.test(i.alias)).length} mound presents)`);
  });
}
test('fits: a height alias scales to its TV height, a box stretches to the wall cell, the mound keeps bows square', () => {
  const b = { min: [-1, 0, -1], max: [1, 4, 1], size: [2, 4, 2], center: [0, 2, 0] };
  const m = aliasMatrix('firTree', b);
  assert.ok(Math.abs(m[5] - 8.4 / 4) < 1e-6);
  const M = resolveMatrix({ alias: 'giftWall', M: new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]), box: [6, 3, 1] }, b);
  assert.ok(Math.abs(M[0] - 3) < 1e-6 && Math.abs(M[5] - 0.75) < 1e-6 && Math.abs(M[10] - 0.5) < 1e-6);
  const P = resolveMatrix({ alias: 'present', M: new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]), box: [6, 4, 1], keepRatio: true }, b);
  assert.ok(Math.abs(P[0] - 1.3) < 1e-6 && Math.abs(P[10] - 0.75) < 1e-6);
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
