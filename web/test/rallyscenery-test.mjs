// Unit tests for the Rally view's textured scenery on the phone (rallyterrain.js, rallyscenery.js placeProps, rallylook.js; no browser needed):
//   node web/test/rallyscenery-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers, on both tracks: the TV's seed, the terrain never rising above a drivable road (the TV's rule, RallyTerrainField), the drawn grids'
// size budget, the prop placement (deterministic, nothing on or beside any road, every key in the pack) and the look table's shape.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrackModel } from '../play/js/rallytrack.js';
import { TerrainField, buildTerrainGeo, trackSeed } from '../play/js/rallyterrain.js';
import { placeProps } from '../play/js/rallyscenery.js';
import { SKY, LAYERS, SURFACES, SCATTER, OBSTACLES } from '../play/js/rallylook.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const info = JSON.parse(fs.readFileSync(new URL('../../game/assets/minigames/rally/phone/rally_phone_props.json', import.meta.url), 'utf8'));

test('seed: the TV folds the track id as a * 31 + c from 17 (int32), positive', () => {
  let a = 17; for (const c of 'ab') a = (a * 31 + c.charCodeAt(0)) | 0;
  assert.equal(trackSeed('ab'), a & 0x7fffffff);
  assert.ok(trackSeed('toyland-circuit') >= 0);
});

test('look: 11 layers, every surface on a layer, sky key points in order', () => {
  assert.equal(LAYERS.length, 11);
  for (const [k, v] of Object.entries(SURFACES)) { assert.ok(v.layer >= 0 && v.layer < 11, k); assert.match(v.col, /^#[0-9a-f]{6}$/i, k); }
  for (let i = 1; i < SKY.length; i++) assert.ok(SKY[i].d > SKY[i - 1].d);
  for (const lv of Object.values(SCATTER)) for (const k of Object.keys(lv.mix)) assert.ok(info[k], 'scatter key ' + k);
  for (const o of Object.values(OBSTACLES)) for (const k of o.keys) assert.ok(info[k], 'obstacle key ' + k);
});

for (const name of ['toyland-circuit', 'santa-workshop-run']) {
  const model = new TrackModel(JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${name}.json`, import.meta.url), 'utf8')));
  const tf = new TerrainField(model);
  test(`${name}: the terrain stays under every drivable road surface`, () => {
    let worst = -Infinity, at = null;
    for (const p of model.pieces) for (let k = 0; k < p.count; k++) {
      if (p.data.gaps.some((g) => p.U[k] > g.u0 && p.U[k] < g.u1)) continue;
      for (const lat of [-0.9, 0, 0.9]) {
        const d = lat * p.Half[k], x = p.X[k] - p.Tz[k] * d, z = p.Z[k] + p.Tx[k] * d, y = p.Y[k] + p.Bank[k] * d;
        const over = tf.height(x, z).h - y;
        // another road crossing above this spot lifts its embankment only where it is the road there; check against the highest road at (x, z)
        if (over > worst) { worst = over; at = [name, p.pieceIndex, k, lat]; }
      }
    }
    assert.ok(worst <= 0.05, `terrain ${worst.toFixed(2)} m above the road at ${at}`);
  });
  test(`${name}: terrain grids within the phone budget`, () => {
    const g = buildTerrainGeo(tf, { cell: 6, farCell: 24, surf: () => [1, 1, 1, 2] });
    const tris = (g.near.idx.length + g.far.idx.length) / 3;
    assert.ok(tris > 1000 && tris < 60000, 'tris ' + tris);     // stored; the view draws the chunks in view and in range
    assert.ok(g.near.col.every((c, i) => i % 4 !== 3 || c === 2));
  });
  test(`${name}: props are deterministic, in the pack and clear of the roads`, () => {
    const a = placeProps(model, tf, info, 'high'), b = placeProps(model, tf, info, 'high');
    assert.deepEqual(a, b);
    assert.ok(a.length > 100, 'props ' + a.length);
    const obsN = model.obstacles ? model.obstacles.items.length : 0;
    for (const it of a.slice(obsN * 2)) {            // the scatter (the obstacles stand where the server put them)
      assert.ok(info[it.key], it.key);
      for (const p of model.pieces) {
        const q = p.project(it.x, it.z, -1, it.y);
        const lim = p.vergeLimit(q.section ?? 0, p.Half[q.seg ?? 0] ?? 6);
        assert.ok(!(q.dist < lim && Math.abs(p.groundHeight(q) - it.y) < 3), `${it.key} at ${it.x.toFixed(1)},${it.z.toFixed(1)} on piece ${p.pieceIndex}`);
      }
    }
  });
}

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
