// Node test of the generic static-scenery pieces: glb.js bakeStaticGeometry / bakeStatic (many placed copies of glb models merged per texture
// set into chunks) and gl3d.js tieredTextureUrl (the graphics level's texture size).
//   node web/test/glb-bake-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import assert from 'node:assert/strict';
import { bakeStaticGeometry, bakeStatic } from '../play/js/glb.js';
import { tieredTextureUrl, mIdent, mTRS, qAxis, frustumPlanes, mPersp, mLookAt, mMul } from '../play/js/gl3d.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e.stack || e.message)); } };

// a model as loadGlb(..., { cpu: true }) leaves it: batches with the interleaved 24-float vertices (pos, nrm, col, uv, tan, mat, emi, part)
const vert = (x, y, z, part = 0) => [x, y, z, 0, 1, 0, 1, 1, 1, 1, 0, 0, 1, 0, 0, 1, 0.8, 0, 0, 0, 0, 0, 0, part];
function fakeModel(keys, parts = [mIdent()]) {
  return {
    partRest: parts,
    batches: keys.map((key, i) => ({ alphaMode: key.endsWith('BLEND') ? 'BLEND' : 'OPAQUE', cutoff: 0.5, doubleSided: false, nrmScale: 1, occStr: 1, hasTan: true, t: { tag: key },
      cpu: { key, f: new Float32Array([...vert(0, 0, 0), ...vert(1, 0, 0), ...vert(0, 1 + i, 0)]), idx: new Uint16Array([0, 1, 2]) } })),
  };
}
const at = (x, y, z, yaw = 0, s = 1) => mTRS(new Float32Array(16), [x, y, z], qAxis(0, 1, 0, yaw), s);

console.log('bakeStaticGeometry');
test('instances in one cell merge per texture set: draws = texture sets, not instances', () => {
  const fir = fakeModel(['atlas|OPAQUE', 'cards|MASK']), rock = fakeModel(['atlas|OPAQUE']);
  const ch = bakeStaticGeometry([{ model: fir, M: at(1, 0, 1) }, { model: fir, M: at(5, 0, 7) }, { model: rock, M: at(9, 0, 3) }], { cell: 40 });
  assert.equal(ch.length, 1);
  assert.deepEqual(ch[0].groups.map((g) => g.key).sort(), ['atlas|OPAQUE', 'cards|MASK']);
  const atlas = ch[0].groups.find((g) => g.key === 'atlas|OPAQUE');
  assert.equal(atlas.count, 9); assert.equal(atlas.idx.length, 9); assert.equal(ch[0].tris, 5);
  assert.ok(atlas.idx instanceof Uint16Array);
});
test('instances go whole into the chunk of their origin', () => {
  const m = fakeModel(['a']);
  const ch = bakeStaticGeometry([{ model: m, M: at(39.9, 0, 0, 0, 3) }, { model: m, M: at(40.1, 0, 0) }, { model: m, M: at(-0.1, 0, 0) }], { cell: 40 });
  assert.equal(ch.length, 3);
  const big = ch.find((c) => c.cx > 39 && c.cx < 42 && c.r > 2);
  assert.ok(big, 'the scaled instance keeps all its vertices in its own chunk (it reaches past the cell edge)');
});
test('vertices, normals and tangents follow the instance matrix; the part rest placement applies', () => {
  const m = fakeModel(['a'], [mIdent(), mTRS(new Float32Array(16), [0, 2, 0], [0, 0, 0, 1], 1)]);
  m.batches[0].cpu.f.set(vert(1, 0, 0, 1), 24);          // the second vertex belongs to part 1 (lifted 2 m)
  const ch = bakeStaticGeometry([{ model: m, M: at(10, 0, 0, Math.PI / 2, 2) }]);
  const f = ch[0].groups[0].f;
  const p = (i) => [f[i * 24], f[i * 24 + 1], f[i * 24 + 2]].map((v) => +v.toFixed(5));
  assert.deepEqual(p(0), [10, 0, 0]);
  assert.deepEqual(p(1), [10, 4, -2].map((v) => +v.toFixed(5)));   // part offset scaled by 2, x turned by a quarter about +Y onto -z
  assert.deepEqual([f[3], f[4], f[5]].map((v) => +v.toFixed(5)), [0, 1, 0]);
  assert.deepEqual([f[12], f[13], f[14]].map((v) => +Math.abs(v).toFixed(5)), [0, 0, 1]);
  assert.equal(f[23], 0, 'baked vertices sit in the single root part');
});
test('a tint multiplies the vertex colour; a mirrored instance flips its winding and tangent sign', () => {
  const m = fakeModel(['a']);
  const ch = bakeStaticGeometry([{ model: m, M: mTRS(new Float32Array(16), [0, 0, 0], [0, 0, 0, 1], [-1, 1, 1]), tint: [0.5, 0.25, 1] }]);
  const g = ch[0].groups[0];
  assert.deepEqual([g.f[6], g.f[7], g.f[8], g.f[9]], [0.5, 0.25, 1, 1]);
  assert.deepEqual([...g.idx], [0, 2, 1]);
  assert.equal(g.f[15], -1);
});
test('blend sets are drawn last; models without cpu data are refused', () => {
  const ch = bakeStaticGeometry([{ model: fakeModel(['glass|BLEND', 'a']), M: at(0, 0, 0) }]);
  assert.deepEqual(ch[0].groups.map((g) => g.key), ['a', 'glass|BLEND']);
  assert.throws(() => bakeStaticGeometry([{ model: { batches: [{ cpu: null }] }, M: at(0, 0, 0) }]), /cpu: true/);
});
test('more than 65535 vertices in one set use 32-bit indices', () => {
  const m = fakeModel(['a']);
  const ch = bakeStaticGeometry(Array.from({ length: 22000 }, (_, i) => ({ model: m, M: at((i % 100) * 0.1, 0, Math.floor(i / 100) * 0.1) })), { cell: 100 });
  assert.equal(ch.length, 1);
  assert.ok(ch[0].groups[0].idx instanceof Uint32Array);
});

console.log('bakeStatic (fake WebGL2)');
// a recording stand-in for the few GL calls bakeStatic makes
let objs = 0;
const gl = new Proxy({ RGBA32F: 1, RGBA: 2, FLOAT: 3, TEXTURE_2D: 4, NEAREST: 5, TEXTURE_MIN_FILTER: 6, TEXTURE_MAG_FILTER: 7, ARRAY_BUFFER: 8, ELEMENT_ARRAY_BUFFER: 9,
  STATIC_DRAW: 10, UNSIGNED_INT: 11, UNSIGNED_SHORT: 12 }, { get: (o, k) => (k in o ? o[k] : (...a) => (/^create/.test(k) ? { id: ++objs } : undefined)) });
test('one draw per texture set per visible chunk; range, distance and frustum skip chunks', () => {
  const m = fakeModel(['atlas', 'cards']);
  const inst = [];
  for (let i = 0; i < 50; i++) inst.push({ model: m, M: at(5 + (i % 5) * 6, 0, -5 - Math.floor(i / 5) * 3) });            // 50 near the origin
  for (let i = 0; i < 50; i++) inst.push({ model: m, M: at(205 + (i % 5) * 6, 0, -5 - Math.floor(i / 5) * 3) });          // 50 far east
  const bake = bakeStatic(gl, inst, { cell: 40 });
  assert.equal(bake.stats.draws, bake.stats.chunks * 2);
  const seen = [];
  const r = { draw: (model, M, o) => seen.push({ model, o }) };
  let res = bake.draw(r, { cam: [0, 2, 0] });
  assert.equal(res.chunks, bake.stats.chunks); assert.equal(res.draws, bake.stats.draws); assert.equal(res.tris, 200);
  seen.length = 0;
  res = bake.draw(r, { cam: [0, 2, 0], maxDist: 120, fade: [4, 10] });
  assert.ok(res.chunks > 0 && res.chunks < bake.stats.chunks, 'the far group is beyond the fog');
  assert.deepEqual(seen[0].o, { fade: [4, 10] }, 'glbRenderer options pass through');
  assert.equal(seen[0].model.parts[0].kind, 'root');
  const near = bake.draw(r, { cam: [0, 2, 0], range: [0, 100] }), far = bake.draw(r, { cam: [0, 2, 0], range: [100, 1e9] });
  assert.equal(near.chunks + far.chunks, bake.stats.chunks, 'a near / far pair splits the chunks without overlap');
  const VP = mMul(new Float32Array(16), mPersp(new Float32Array(16), 1, 1.5, 0.4, 400), mLookAt(new Float32Array(16), [0, 2, 0], [0, 2, -10], [0, 1, 0]));
  const lookNorth = bake.draw(r, { cam: [0, 2, 0], planes: frustumPlanes(VP) });
  assert.ok(lookNorth.chunks > 0 && lookNorth.chunks < bake.stats.chunks, 'the chunks east of the view are culled');
  bake.destroy();
});

console.log('tieredTextureUrl');
test('512 picks the half-size library and {size} placeholders', () => {
  assert.equal(tieredTextureUrl('/models/rally/textures/lib/snow_d.jpg', 512), '/models/rally/textures/lib_512/snow_d.jpg');
  assert.equal(tieredTextureUrl('/models/rally/textures/lib/snow_d.jpg', 1024), '/models/rally/textures/lib/snow_d.jpg');
  assert.equal(tieredTextureUrl('/t/asphalt_{size}.webp', 512), '/t/asphalt_512.webp');
  assert.equal(tieredTextureUrl('/t/asphalt_{size}.webp'), '/t/asphalt_1024.webp');
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
