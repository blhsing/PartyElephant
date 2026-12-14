// Player tags parity: the JS port (web/play/js/maptags.js) against the golden cases in maptags-vectors.json, which
// tests/PartyElephant.Tests/MapTagsTests.cs checks against MapTags.cs. Both pass = the TV and the phones show the same tag.
// Run: node web/test/maptags-test.mjs
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { buildTags, candidates, isCjk, tagsForPlayers } from '../play/js/maptags.js';

const V = JSON.parse(fs.readFileSync(new URL('./maptags-vectors.json', import.meta.url), 'utf8'));
let n = 0;
for (const c of V.build) {
  assert.deepEqual(buildTags(c.names, c.seats ?? null), c.tags, c.why);
  assert.equal(new Set(c.tags).size, c.tags.length, 'unique: ' + c.why);
  n++;
}
for (const c of V.players) {
  const got = Object.fromEntries([...tagsForPlayers(c.players)].map(([k, v]) => [String(k), v]));
  assert.deepEqual(got, c.bySeat, c.why);
  n++;
}
// the range edges one code unit either side
assert.equal(isCjk(0x33FF), false); assert.equal(isCjk(0x3400), true); assert.equal(isCjk(0x9FFF), true); assert.equal(isCjk(0xA000), false);
assert.equal(isCjk(0xF8FF), false); assert.equal(isCjk(0xF900), true); assert.equal(isCjk(0xFAFF), true); assert.equal(isCjk(0xFB00), false);
assert.deepEqual(candidates('王小明'), ['明', '小', '王']);
assert.deepEqual(candidates('Ada Lovelace').slice(0, 3), ['AL', 'AD', 'AA']);
console.log(`maptags: ${n} golden cases match`);
