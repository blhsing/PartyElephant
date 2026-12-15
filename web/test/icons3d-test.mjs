// The 3D icons of the kart games (assets-src/ui/icons3d/build_icons.py -> game/assets/ui/icons3d/<set>/<id>.png for the TV,
// export_web.py -> web/play/img/icons3d/<set>/<id>.webp for the phone), no browser needed:
//   node web/test/icons3d-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Every id the screens ask for has both pictures, the phone copies are small WebP, the talent table (icons3d.js) matches the game's
// (popdrive.js TALENT_IDS, KartTalents.Ids, the TV's TalentArt colours), and no screen keeps a private copy of the talent glyphs.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import path from 'node:path';

// base.js (h, prefs) reads the page at import: a minimal fake browser
globalThis.localStorage = { getItem: () => null, setItem: () => {}, removeItem: () => {} };
Object.defineProperty(globalThis, 'navigator', { value: { language: 'en', deviceMemory: 8, hardwareConcurrency: 8 }, configurable: true });
globalThis.location = { search: '', href: 'http://x/' };
globalThis.document = { createElement: () => ({ getContext: () => null }), documentElement: { dataset: {} }, querySelector: () => null };
const { TALENT_IDS, TALENT_COLOR, CHIP_ICON } = await import('../play/js/icons3d.js');
const { ITEM_IDS: POP_IDS, TALENT_IDS: DRIVE_TALENTS } = await import('../play/js/popdrive.js');
const { ITEM_IDS: RALLY_IDS } = await import('../play/js/rallyitems.js');

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const here = path.dirname(new URL(import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1'));
const repo = path.join(here, '..', '..');
const read = (p) => fs.readFileSync(path.join(repo, p), 'utf8');

const SETS = {
  badge: ['rally', 'pop'],
  talent: TALENT_IDS,
  pop: POP_IDS,
  rally: RALLY_IDS,
  event: ['overtake', 'leadChange', 'finish', 'pop', 'fall', 'crash', 'critterHit', 'boost', 'safe', 'respawn', 'wrongWay', 'santa', 'lightsOn', 'lastLap',
    'gremlin', 'shake', 'zoneWarn', 'jump', 'shortcut', 'itemBox', 'photoFinish', 'steal'],
};

test('talent table: the game order, the TV colours', () => {
  assert.deepEqual(TALENT_IDS, DRIVE_TALENTS);
  const ids = read('src/PartyElephant.Core/Minigames/Common/KartTalents.cs').match(/Ids\s*=\s*\[([^\]]+)\]/);
  assert.ok(ids, 'KartTalents.Ids');
  assert.deepEqual(ids[1].split(',').map((s) => s.trim().replace(/^"|"$/g, '')), TALENT_IDS);
  const pal = read('game/src/Ui/Pal.cs'), art = read('game/src/Ui/TalentArt.cs');
  const fills = art.match(/Fills = \[([^\]]+)\]/)[1].split(',').map((s) => s.trim());
  const hexOf = (f) => { const m = f.match(/new\("([0-9A-F]{6})"\)/i) || pal.match(new RegExp(`\\b${f.replace('Pal.', '')} = new\\("([0-9A-F]{6})"\\)`, 'i')); assert.ok(m, f); return '#' + m[1].toUpperCase(); };
  assert.deepEqual(TALENT_COLOR, fills.map(hexOf));
});
test('every icon exists for the TV (512 px PNG) and the phone (WebP under 16 KB)', () => {
  for (const [set, ids] of Object.entries(SETS))
    for (const id of ids) {
      const png = path.join(repo, 'game/assets/ui/icons3d', set, id + '.png'), webp = path.join(repo, 'web/play/img/icons3d', set, id + '.webp');
      assert.ok(fs.existsSync(png), png);
      const b = fs.readFileSync(png);
      assert.equal(b.readUInt32BE(16), 512, `${set}/${id} width`); assert.equal(b.readUInt32BE(20), 512, `${set}/${id} height`);
      assert.ok(fs.existsSync(webp), webp);
      const w = fs.readFileSync(webp);
      assert.equal(w.toString('ascii', 8, 12), 'WEBP');
      assert.ok(w.length < 16 * 1024, `${set}/${id}.webp ${w.length} bytes`);
    }
});
test('the TV imports every icon with mipmaps (small HUD sizes)', () => {
  for (const [set, ids] of Object.entries(SETS))
    for (const id of ids) {
      const f = path.join(repo, 'game/assets/ui/icons3d', set, id + '.png.import');
      assert.ok(fs.existsSync(f), f);
      assert.match(fs.readFileSync(f, 'utf8'), /mipmaps\/generate=true/, f);
    }
});
test('every Pop status chip, banner line and TV highlight kind has its icon', () => {
  for (const [k, [set, id]] of Object.entries(CHIP_ICON)) assert.ok(SETS[set].includes(id), 'chip ' + k);
  for (const f of ['web/play/js/popscreen.js', 'web/play/js/rallyscreen.js'])
    for (const [, set, id] of read(f).matchAll(/ic = '(\w+)\/(\w+)'/g)) assert.ok(SETS[set] && SETS[set].includes(id), `${f}: ${set}/${id}`);
  const ov = read('game/src/Broadcast/HighlightOverlay.cs');
  const map = ov.slice(ov.indexOf('IconOf(HlKind k)'), ov.indexOf('public void ShowBug'));
  for (const [, id] of map.matchAll(/=> "(\w+)"/g)) assert.ok(SETS.event.includes(id), 'highlight ' + id);
});
test('no screen keeps its own talent or item glyph table', () => {
  for (const f of ['web/play/js/pickscreen.js', 'web/play/js/popscreen.js', 'web/play/js/rallyscreen.js']) {
    const s = read(f);
    assert.ok(!/TALENT_ICON\s*=/.test(s), f + ': TALENT_ICON');
    assert.ok(!/const ITEM_ICON\s*=/.test(s), f + ': ITEM_ICON');
  }
});

console.log(`icons3d: ${passed} passed, ${failed} failed`);
if (failed) process.exit(1);
