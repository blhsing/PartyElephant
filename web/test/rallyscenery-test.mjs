// Unit tests for the Rally view's textured scenery on the phone (rallyterrain.js, rallyscenery.js placeProps, rallylook.js; no browser needed):
//   node web/test/rallyscenery-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers, on both tracks: the TV's seed, the terrain never rising above a drivable road (the TV's rule, RallyTerrainField), the drawn grids'
// size budget, the prop placement (deterministic, nothing on or beside any road, every key in the pack) and the look table's shape.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrackModel, mirrorTrack } from '../play/js/rallytrack.js';
import { buildTrackGeo } from '../play/js/rally3d.js';
import { hex } from '../play/js/gl3d.js';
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

// road paint (centre dashes, kerbs) on the road cells' own triangles: a separate quad folded along its own diagonal sank under a banking road
// (the zig-zag dashes); every paint vertex must lie a few mm above the road triangle under it, never below, on both tracks and their mirrors
for (const [name, mirror] of [['toyland-circuit', false], ['santa-workshop-run', false], ['santa-workshop-run', true]]) {
  test(`${name}${mirror ? ' (mirrored)' : ''}: road paint lies on the road surface`, () => {
    const json = JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${name}.json`, import.meta.url), 'utf8'));
    const model = new TrackModel(mirror ? mirrorTrack(json) : json);
    for (const skin of [false, true]) {
      const g = buildTrackGeo(model, 1, null, skin);
      const isCol = (v, c) => Math.abs(g.col[v * 4] - c[0]) < 1e-6 && Math.abs(g.col[v * 4 + 1] - c[1]) < 1e-6 && Math.abs(g.col[v * 4 + 2] - c[2]) < 1e-6;
      const road = [], paintV = new Set(), white = hex('FFFFFF'), dash = skin ? hex(SURFACES.centreLine.col) : white;
      for (let t = 0; t < g.idx.length; t += 3) {
        const [a, b, c] = [g.idx[t], g.idx[t + 1], g.idx[t + 2]];
        if ([a, b, c].every((v) => isCol(v, dash))) { paintV.add(a); paintV.add(b); paintV.add(c); }
        else road.push([a, b, c]);
      }
      const P = (v) => [g.pos[v * 3], g.pos[v * 3 + 1], g.pos[v * 3 + 2]];
      const grid = new Map(), key = (x, z) => Math.floor(x / 4) * 100000 + Math.floor(z / 4);
      for (const tri of road) { const c = tri.map(P), x0 = Math.min(...c.map((p) => p[0])), x1 = Math.max(...c.map((p) => p[0])), z0 = Math.min(...c.map((p) => p[2])), z1 = Math.max(...c.map((p) => p[2]));
        if (x1 - x0 > 30 || z1 - z0 > 30) continue;
        for (let x = Math.floor(x0 / 4); x <= Math.floor(x1 / 4); x++) for (let z = Math.floor(z0 / 4); z <= Math.floor(z1 / 4); z++) { const k = x * 100000 + z; if (!grid.has(k)) grid.set(k, []); grid.get(k).push(c); } }
      let checked = 0, worst = Infinity;
      for (const v of paintV) {
        const p = P(v); let best = null;
        for (const c of grid.get(key(p[0], p[2])) || []) {
          // inside the triangle in x / z (with a hair of slack for vertices on an edge), its height there
          const [A, B, C] = c, d = (B[0] - A[0]) * (C[2] - A[2]) - (C[0] - A[0]) * (B[2] - A[2]); if (Math.abs(d) < 1e-9) continue;
          const u = ((p[0] - A[0]) * (C[2] - A[2]) - (C[0] - A[0]) * (p[2] - A[2])) / d, w = ((B[0] - A[0]) * (p[2] - A[2]) - (p[0] - A[0]) * (B[2] - A[2])) / d;
          if (u < -1e-4 || w < -1e-4 || u + w > 1 + 1e-4) continue;
          const y = A[1] + (B[1] - A[1]) * u + (C[1] - A[1]) * w;
          if (Math.abs(p[1] - y) < 0.5 && (best == null || y < best)) best = y;        // the road cell: the lowest surface (other paint may lie above)
        }
        if (best == null) continue;
        checked++; worst = Math.min(worst, p[1] - best);
      }
      assert.ok(checked > 200, 'dash vertices checked ' + checked);
      assert.ok(worst > 0.004, `a dash vertex ${(worst * 100).toFixed(1)} cm against the road (skin ${skin})`);
    }
  });
}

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

// The user: "i can (and must) drive through the big red santa in the middle of the road as if he wasn't there in order to make the jump". The
// phone's Santa stand-in (a solid 43 m figure) stood on the landmark's spot, which on the TV is the middle of the arch the road runs through.
{
  const { landmarkFootprints, LANDMARK_CLEAR } = await import('../play/js/rallyworld.js');
  for (const [name, mirror] of [['toyland-circuit', false], ['santa-workshop-run', false], ['santa-workshop-run', true]]) {
    const json = JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${name}.json`, import.meta.url), 'utf8'));
    const m = new TrackModel(mirror ? mirrorTrack(json) : json);
    test(`landmark footprints ${name}${mirror ? ' mirrored' : ''}: every stand-in keeps ${LANDMARK_CLEAR} m off the drivable ground (Santa moved beside the road)`, () => {
      const fp = landmarkFootprints(m);
      for (const f of fp) {
        for (const p of m.pieces) for (let k = 0; k < p.count; k++) {
          const sec = p.data.sections[p.section[k]];
          const reach = Math.max(...[[sec.leftEdge, -1], [sec.rightEdge, 1]].map(([e, s]) => (e === 'verge' ? p.groundLimitAt(k, s) : e === 'shoulder' ? p.Half[k] + sec.shoulderWidth : p.Half[k] + 0.8)));
          const d = Math.hypot(p.X[k] - f.x, p.Z[k] - f.z);
          assert.ok(d >= f.r + reach + LANDMARK_CLEAR - 1e-6, `${f.id} (${f.kind}, r ${f.r.toFixed(1)}) ${(d - f.r - reach).toFixed(1)} m from the drivable ground of piece ${p.pieceIndex} sample ${k}`);
        }
      }
      if (name === 'santa-workshop-run') {
        const santa = fp.find((f) => f.kind === 'santa'), lm = m.data.landmarks.find((l) => l.kind === 'santa');
        assert.ok(santa.moved, 'Santa stood on the road: moved');
        assert.ok(Math.hypot(santa.x - lm.x, santa.z - lm.z) < 60, 'and still beside the Buckle Leap');
      }
    });
  }
}

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
