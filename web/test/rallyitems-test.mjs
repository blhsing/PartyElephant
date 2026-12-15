// Unit tests for the Jingle Rally items on the phone (rallyitems.js, the item fields of rallydrive.js parseView; no browser needed):
//   node web/test/rallyitems-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers the item table against the sim's (RallyItems.Names in JingleRally.Items.cs) and both i18n files, the wire parsing (me.it / fx / sx /
// wn, near fx, pj, the server-owned flag), what a slot shows (held, charges, roulette), the events between two views, the tow target and
// the pudding blobs.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { ITEM_IDS, ITEM_ICON, ITEM_BG, ITEM_COUNT, itemKey, FX, PJ, WN, fxOrbit, parseItemsMe, parsePj, slotLook, itemEvents, towTarget, splatBlobs, drawSplat } from '../play/js/rallyitems.js';
import { parseView, OthersStream } from '../play/js/rallydrive.js';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const read = (rel) => fs.readFileSync(new URL(rel, import.meta.url), 'utf8');

test('item table matches the sim', () => {
  const cs = read('../../src/PartyElephant.Core/Minigames/Rally/JingleRally.Items.cs');
  const names = [...cs.match(/Names =\s*\[([\s\S]*?)\];/)[1].matchAll(/"(\w+)"/g)].map((m) => m[1]);
  assert.deepEqual(ITEM_IDS, names);
  assert.equal(ITEM_ICON.length, ITEM_COUNT); assert.equal(ITEM_BG.length, ITEM_COUNT);
  assert.equal(new Set(ITEM_BG).size, ITEM_COUNT, 'every item its own colour');
  const fx = cs.match(/FxShield = 1, FxBell = 2, FxStar = 4, FxFrost = 8, FxSplat = 16, FxTow = 32, FxInvuln = 64, FxDizzy = 128, FxLaunched = 1024, FxBoostItem = 2048/);
  assert.ok(fx, 'Fx bits as in the sim');
  assert.ok(/PjSnowball = 1, PjCurling = 2, PjRobin = 3, PjOwl = 4, PjCandyCane = 5, PjSlick = 6, PjPrank = 7, PjJack = 8/.test(cs), 'Pj types as in the sim');
  assert.deepEqual([PJ.snowball, PJ.curling, PJ.robin, PJ.owl, PJ.cane, PJ.slick, PJ.prank, PJ.jack], [1, 2, 3, 4, 5, 6, 7, 8]);
  assert.equal(itemKey(0), 'rally.items.snowball'); assert.equal(itemKey(17), 'rally.items.baubleShield'); assert.equal(itemKey(-1), ''); assert.equal(itemKey(18), '');
});

test('i18n: every item name and the item HUD strings in both languages', () => {
  const en = JSON.parse(read('../play/i18n/en.json')), zh = JSON.parse(read('../play/i18n/zh-TW.json'));
  for (const id of ITEM_IDS) for (const [n, d] of [['en', en], ['zh-TW', zh]]) assert.ok(typeof d['rally.items.' + id] === 'string' && d['rally.items.' + id].length > 0, n + ' rally.items.' + id);
  for (const k of ['rally.autopilot', 'rally.warnRobin', 'rally.warnOwl', 'rally.warnStar']) { assert.ok(en[k], 'en ' + k); assert.ok(zh[k], 'zh ' + k); }
  assert.equal(zh['rally.items.snowOwl'], '雪鴞'); assert.equal(en['rally.items.mistletoe'], 'Mistletoe Magnet');
  assert.ok(!/no items yet/.test(en['mg.rally.controls']) && !/還沒有道具/.test(zh['mg.rally.controls']), 'the stale "no items yet" is gone');
});

test('icons exist for every slot glyph', () => {
  const w = read('../play/js/widgets.js');
  for (const name of new Set(ITEM_ICON)) assert.ok(new RegExp('\\n  ' + name + ': svg\\(').test(w), 'icon ' + name);
});
test('every item has its 3D icon (the slots and the roulette: icons3d.js rally set), and slotLook names the item pictured', () => {
  for (const id of ITEM_IDS) assert.ok(fs.existsSync(new URL(`../play/img/icons3d/rally/${id}.webp`, import.meta.url)), 'webp ' + id);
  assert.equal(slotLook([4, 1, 0, -1, 0, 0], 0).item, 4);
  assert.equal(slotLook([4, 1, 0, -1, 0, 0], 1).item, -1);
  const spin = slotLook([4, 1, 30, -1, 0, 0], 0, 1234);
  assert.ok(spin.spin && spin.item >= 0 && spin.item < ITEM_COUNT);
});

test('parse: own items, effects, splat, warnings, items in play', () => {
  const none = parseItemsMe({ x: 0 });
  assert.deepEqual(none, { it: [-1, 0, 0, -1, 0, 0], fx: 0, sx: 0, wn: 0 });
  const v = parseView({ k: 9, me: { x: 1, it: [7, 3, 0, 3, 1, 42], ix: 4 | (2 << 8), sx: 2.5, wn: 3 }, near: [{ id: 4, x: 0, y: 0, z: 0, h: 0, sp: 0, s: 0, ix: 65, fx: 4 }],
    pj: [{ ty: 3, o: 4, x: 1, y: 2, z: 3, h: 0.5, a: 0.25, tg: 2 }, { ty: 6, o: 2, x: 5, y: 0, z: 6, h: 0, a: 0.01 }, { nope: 1 }] });
  assert.deepEqual(v.me.it, [7, 3, 0, 3, 1, 42]);
  assert.equal(v.me.fx & FX.star, FX.star); assert.equal(fxOrbit(v.me.fx), 2);
  assert.equal(v.me.sx, 2.5); assert.equal(v.me.wn, WN.robin | WN.owl);
  assert.equal(v.me.ap, 1, 'Shooting Star: the server steers');
  assert.equal(parseView({ k: 1, me: { x: 0, ix: FX.shield } }).me.ap, 0);
  assert.equal(parseView({ k: 1, me: { x: 0, ix: FX.dizzy } }).me.ap, 1);
  assert.equal(v.near[0].fx, 65);
  assert.equal(v.pj.length, 2);
  assert.deepEqual(v.pj[0], { ty: 3, o: 4, x: 1, y: 2, z: 3, h: 0.5, a: 0.25, tg: 2 });
  assert.equal(v.pj[1].tg, -1);
  assert.equal(parseView({ k: 1, me: { x: 0 } }).pj, null);
  assert.equal(parsePj(null), null);
});

test('the rival stream keeps the effect bits', () => {
  const os = new OthersStream();
  const mk = (k, x, ix) => parseView({ k, me: { x: 0 }, near: [{ id: 5, x, y: 0, z: 0, h: 0, sp: 10, s: 0, ix }] });   // the server sends item bits as ix
  os.feed(mk(10, 0, 0), 1000); os.feed(mk(12, 0.5, FX.shield), 1033);
  const a = os.sample(1033 + 200, 100).get(5);
  assert.equal(a.fx, FX.shield);
});

test('slot look: empty, held with charges, roulette', () => {
  const e = slotLook([-1, 0, 0, -1, 0, 0], 0);
  assert.equal(e.empty, true); assert.equal(e.key, '');
  const held = slotLook([7, 3, 0, 17, 1, 0], 0);
  assert.deepEqual([held.id, held.icon, held.bg, held.key, held.charge, held.spin, held.dim], [7, 'cocoa', ITEM_BG[7], 'rally.items.tripleCocoa', '×3', false, false]);
  const second = slotLook([7, 3, 0, 17, 1, 0], 1);
  assert.equal(second.key, 'rally.items.baubleShield'); assert.equal(second.charge, '');
  // roulette: a spinning glyph, no name yet, cycling over time, slower near the end
  const r0 = slotLook([4, 1, 60, -1, 0, 0], 0, 0), r1 = slotLook([4, 1, 60, -1, 0, 0], 0, 75);
  assert.equal(r0.spin, true); assert.equal(r0.key, ''); assert.equal(r0.dim, true);
  assert.notEqual(r0.icon + r0.bg, r1.icon + r1.bg, 'the glyph changes every 70 ms at first');
  const late0 = slotLook([4, 1, 2, -1, 0, 0], 0, 0), late1 = slotLook([4, 1, 2, -1, 0, 0], 0, 75);
  assert.equal(late0.icon + late0.bg, late1.icon + late1.bg, 'slower at the end');
});

test('events between two views', () => {
  const me = (it, fx = 0, sx = 0, wn = 0) => ({ it, fx, sx, wn });
  assert.deepEqual(itemEvents(me([0, 1, 0, -1, 0, 0]), null), []);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0]), me([0, 1, 0, -1, 0, 0])), ['use']);
  assert.deepEqual(itemEvents(me([7, 2, 0, -1, 0, 0]), me([7, 3, 0, -1, 0, 0])), ['use'], 'a cocoa charge');
  assert.deepEqual(itemEvents(me([3, 1, 0, -1, 0, 0]), me([0, 1, 0, 3, 1, 0])), ['use'], 'slot 2 moves up after slot 1 is used');
  assert.deepEqual(itemEvents(me([5, 1, 60, -1, 0, 0]), me([-1, 0, 0, -1, 0, 0])), ['roll']);
  assert.deepEqual(itemEvents(me([5, 1, 0, -1, 0, 0]), me([5, 1, 3, -1, 0, 0])), ['land']);
  assert.deepEqual(itemEvents(me([2, 2, 0, -1, 0, 0], FX.dizzy | FX.invuln), me([2, 3, 0, -1, 0, 0])), ['hit'], 'hit: not a use');
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], FX.dizzy | FX.launched), me([-1, 0, 0, -1, 0, 0])), ['hit', 'launch']);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], FX.splat, 4), me([-1, 0, 0, -1, 0, 0])), ['splat']);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], FX.splat, 3.9), me([-1, 0, 0, -1, 0, 0], FX.splat, 4)), []);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], FX.frost), me([-1, 0, 0, -1, 0, 0])), ['frost']);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], 0, 0, WN.owl | WN.robin), me([-1, 0, 0, -1, 0, 0], 0, 0, WN.robin)), ['owl']);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], FX.star), me([13, 1, 0, -1, 0, 0])), ['use', 'star']);
  assert.deepEqual(itemEvents(me([-1, 0, 0, -1, 0, 0], 0), me([-1, 0, 0, -1, 0, 0], FX.shield)), ['shieldOff']);
});

test('tow target: the nearest kart ahead within 90 m', () => {
  const k = { x: 0, z: 0 };
  const others = [{ id: 1, x: 0, z: 30 }, { id: 2, x: 2, z: -40 }, { id: 3, x: 0, z: -20 }, { id: 4, x: 60, z: -5 }, { id: 5, x: 0, z: -95 }];
  assert.equal(towTarget(k, 0, others), 3);                     // heading 0 = -z
  assert.equal(towTarget(k, Math.PI, others), 1);
  assert.equal(towTarget(k, Math.PI / 2, others), 4);            // +x
  assert.equal(towTarget(k, -Math.PI / 2, others), null);
});

test('pudding blobs: seeded, on screen, drawn without errors', () => {
  const a = splatBlobs(42, 2), b = splatBlobs(42, 2), c = splatBlobs(43, 2);
  assert.deepEqual(a, b); assert.notDeepEqual(a, c);
  assert.equal(a.length, 6);
  for (const bl of a) { assert.ok(bl.x > 0 && bl.x < 2 && bl.y > 0 && bl.y < 1, 'inside'); assert.ok(bl.r > 0.04 && bl.r < 0.26); }
  assert.ok(a.some((bl) => bl.holly));
  // a stub 2D context: counts the fills
  let fills = 0;
  const ctx = new Proxy({}, { get: (t, k) => (k === 'fill' ? () => { fills++; } : k in t ? t[k] : () => { }), set: (t, k, v) => { t[k] = v; return true; } });
  drawSplat(ctx, 800, 400, a, 1, 0.5);
  assert.ok(fills > 30, 'fills ' + fills);
  fills = 0; drawSplat(ctx, 800, 400, a, 0, 0.5); assert.equal(fills, 0, 'faded out: nothing');
});

// ---- the boost effects (boostfx.js): the TV's palettes, the source of my kart's boost
const { BSRC, BOOST_PALETTES, BoostSource, exhaustOf } = await import('../play/js/boostfx.js');
test('boost palettes and sources match the TV (RallyBoostFx.Palettes, Src)', () => {
  const cs = read('../../game/src/Minigames/Rally/RallyBoostFx.cs');
  const tv = [...cs.match(/Palettes =\s*\[([\s\S]*?)\];/)[1].matchAll(/\("(\w{6})", "(\w{6})", "(\w{6})", ([\d.]+)f\)/g)].map((m) => [m[1], m[2], m[3], +m[4]]);
  assert.deepEqual(BOOST_PALETTES, tv);
  const src = cs.match(/enum Src \{([^}]*)\}/)[1].split(',').map((s) => s.trim().split(' ')[0].toLowerCase());
  assert.deepEqual(Object.keys(BSRC), src);
  assert.ok(fs.existsSync(new URL('../play/img/rally_boost_fx.webp', import.meta.url)), 'the exported sheet');
});
test('boost source: strip, pad, ring, drift tiers, landing, cocoa, Sugar Rush, Tow Hook', () => {
  const b = new BoostSource();
  assert.deepEqual(b.frame(['pad'], 0, false, true, 1), { fired: BSRC.pad, src: BSRC.pad });
  assert.equal(b.frame([], 0, false, true, 1.1).fired, null, 'a boost going on fires nothing');
  b.frame([], 0, false, false, 2);
  b.frame([], 3, false, false, 3);                                     // drifting at tier 3 ...
  assert.equal(b.frame(['boost'], 0, false, true, 3.1).src, BSRC.drift3, '... and released');
  b.frame([], 0, false, false, 4); b.frame([], 1, false, false, 4.1);
  assert.equal(b.frame(['boost'], 0, false, true, 4.2).src, BSRC.drift1);
  b.frame([], 0, false, false, 5);
  assert.equal(b.frame(['boost'], 0, true, true, 5.1).src, BSRC.strip, 'on a strip');
  b.frame([], 0, false, false, 6);
  assert.equal(b.frame(['ring'], 0, false, true, 6.1).src, BSRC.ring);
  b.frame([], 0, false, false, 7); b.item(6, 7.1);
  assert.equal(b.frame([], 0, false, true, 7.3).src, BSRC.cocoa, 'the server boosts after a cocoa');
  b.frame([], 0, false, false, 8); b.talent(0, 8.1);
  assert.equal(b.frame([], 0, false, true, 8.2).src, BSRC.sugar);
  b.frame([], 0, false, false, 9); b.talent(3, 9.1);
  assert.equal(b.frame([], 0, false, true, 12).src, BSRC.slingshot, 'the slingshot comes after the reel-in');
  b.frame([], 0, false, false, 30);
  assert.equal(b.frame([], 0, false, true, 31).src, BSRC.generic, 'a Santa gift or a landing');
  const e = exhaustOf({ x: 0, y: 0, z: 0, fx: 0, fz: -1, car: 0 });
  assert.ok(e.z > 1.2 && e.z < 1.3 && e.y > 0.5 && e.y < 0.7, 'the pipe behind the kart: ' + JSON.stringify(e));
});

console.log(`\n${passed} passed, ${failed} failed`);
if (failed) process.exit(1);
