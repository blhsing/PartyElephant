// The HUD of the kart drive screens (Jingle Rally rallyscreen.js, Jingle Pop popscreen.js) in landscape, in headless Chrome or Edge with
// touch emulation (web/test/ctl-harness.mjs, web/test/rules-view.html: the real screen, fed views of a kart at the start with two items and
// a ready talent). The right thumb holds the gas, so the tap targets it would have to let go for sit on the left:
//   - the two item slots and the talent are in the brake (left) half, top, each the element under the finger;
//   - the settings gear and the place / lap (Rally) or the balloons / place / status chips (Pop) are in the gas (right) half;
//   - all of it inside the safe area (the Android 3-button navigation bar on either side, an iPhone's notch) and the viewport, on phones
//     held either way and with the browser upright (orientation lock: the UI turned 90 / -90 degrees);
//   - nothing overlaps: the cluster, the banner and the practice buttons between them, the right column;
//   - the item and talent names under the slots, every one in en and zh-TW at 844x390 and 740x360 (a navigation bar on either side or
//     none): never overlapping, on screen, inside the safe area, on at most two lines (--label-shots <dir>: pictures of the longest).
//   node web/test/drive-hud-test.mjs [--shots <dir>]   (--shots: also 844x390 pictures of both screens at High graphics, plain and with a
//                                                        48 px navigation bar on the left and on the right; PHONES=a,b runs only those)
import { PHONES, startBrowser, sleep } from './ctl-harness.mjs';
import { startOf, suiteByName } from './parity.mjs';

const argv = process.argv.slice(2);
const shotsDir = argv.includes('--shots') ? argv[argv.indexOf('--shots') + 1] : null;
const B = await startBrowser('hud');
if (!B) { console.log('drive-hud: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };
const only = process.env.PHONES ? process.env.PHONES.split(',') : null;
const LAND = ['android', 'android270', 'androidNav', 'iphone', 'iphoneSE', 'iphoneLocked90', 'iphoneLocked270', 'androidLocked90'];
const NAV_LEFT = { ...PHONES.androidNav, angle: 270, type: 'landscapeSecondary', insets: { top: 0, left: 48, bottom: 0, right: 0 } };
const row0 = startOf(suiteByName('santa-workshop-run').scenarios.find((s) => s.name === 'straight'));
const inside = (r, P, pad = 0) => { const i = P.insets || {}; return r && r.l >= (i.left || 0) - pad && r.t >= (i.top || 0) - pad && r.r <= P.w - (i.right || 0) + pad && r.b <= P.h - (i.bottom || 0) + pad; };
const overlap = (a, b) => a && b && a.l < b.r && b.l < a.r && a.t < b.b && b.t < a.b;
const within = (p, z) => p && z && p.x >= z.l && p.x <= z.r && p.y >= z.t && p.y <= z.b;
const fmt = (r) => (r ? `${r.l.toFixed(0)},${r.t.toFixed(0)}-${r.r.toFixed(0)},${r.b.toFixed(0)}` : 'none');

/** The page's sensors as held (the UI turns from gravity), the views of a kart standing at the start, `phase` practice or playing. */
const feed = (game, phase) => `(async () => {
  const { S } = await import('/js/store.js');
  const ctl = __rules.screen.ctl, row0 = ${JSON.stringify(row0)};
  const close = () => { const x = __rules.sheet() && __rules.sheet().querySelector('.sheet-x .btn'); if (x) x.click(); };
  close();
  const it = [1, 1, 0, 3, 2, 0];
  const me = ${JSON.stringify(game)} === 'rally'
    ? { ...row0, vx: 0, vy: 0, vz: 0, om: 0, s: 0, lp: 2, pl: 1, car: 0, it, tal: 1, tc: 0 }
    : { x: 0, y: 0, z: 29, h: 4.712, vx: 0, vy: 0, vz: 0, om: 0, gr: 1, s: 0, b: 3, pl: 2, al: 6, left: 150, it, tal: 1, tc: 0, sh: 4, car: 0 };
  const full = ${JSON.stringify(game)} === 'rally' ? { trk: 'santa-workshop-run', laps: 3 } : { arena: 'snow-globe', pc: 8 };
  let k = 0; globalThis.__me = me;   // the label checks below change its items and talent
  clearInterval(globalThis.__feed); globalThis.__feed = setInterval(() => { k += 2; ctl.driveView({ k, me, near: [], ...(k <= 4 ? full : {}) }); }, 33);
  S.phase = ${JSON.stringify(phase)}; S.st.phase = ${JSON.stringify(phase)};
  for (let i = 0; i < 60 && !(ctl.predictor && ctl.predictor.have && document.querySelector('.dr-talent:not([hidden])')); i++) await new Promise((r) => setTimeout(r, 100));
  close();
  return !!(ctl.predictor && ctl.predictor.have);
})()`;

const measure = `(() => {
  const R = (e) => { if (!e) return null; const r = e.getBoundingClientRect(); return r.width ? { l: r.left, t: r.top, r: r.right, b: r.bottom, x: (r.left + r.right) / 2, y: (r.top + r.bottom) / 2 } : null; };
  const vis = (s) => [...document.querySelectorAll(s)].find((x) => x.getClientRects().length && getComputedStyle(x).visibility !== 'hidden' && !x.hidden);
  const under = (e, sel) => { const r = R(e); if (!r) return null; const t = document.elementFromPoint(r.x, r.y); return !!(t && t.closest(sel) === e); };
  const slots = [...document.querySelectorAll('.dr-slot')], tal = vis('.dr-talent'), gear = document.querySelector('.ra-mini.gear');
  const union = (rs) => rs.filter(Boolean).reduce((a, r) => a ? { l: Math.min(a.l, r.l), t: Math.min(a.t, r.t), r: Math.max(a.r, r.r), b: Math.max(a.b, r.b) } : { ...r }, null);
  return {
    rot: document.documentElement.className.match(/rot\\d+/)?.[0] || 'rot0',
    slots: slots.map(R), slotUnder: slots.map((s) => under(s, '.dr-slot')), tal: R(tal), talUnder: tal ? under(tal, '.dr-talent') : null,
    gear: R(gear), gearUnder: under(gear, '.gear'),
    zl: R(document.querySelector('.ra-zone.left')), zr: R(document.querySelector('.ra-zone.right')),
    cluster: union([...slots.map(R), R(tal)]),
    right: ['.ra-pos', '.ra-lap', '.po-balbox', '.po-place', '.po-fx'].map((s) => [s, R(vis(s))]).filter((x) => x[1]),
    topmid: R(document.querySelector('.ra-topmid')),
    mid: [R(vis('.ra-banner.show')), ...[...document.querySelectorAll('.ra-practice .btn')].map(R)].filter(Boolean),
  };
})()`;

// ---------------------------------------------------------------- finger taps on the swapped HUD (the cluster top left, in the brake half)
// The user pressed the talent (大風吹) and saw nothing happen. On every phone above (landscape either way, the browser upright with the UI
// turned 90 / -90 degrees): a tap on slot 1, slot 2 and the talent goes out as its button bit (C, E, D) in 3+ input samples
// (ctl.sample(), as app.js inputLoop), never as the brake (B) of the zone under the cluster; the talent tap again with a thumb held on the
// gas; and a talent that is recharging, or that the kart cannot use this moment (Rally: falling, s 3; Pop: falling, s 3), sends nothing and
// shakes (.nope) instead.
const BTN = { A: 1, B: 2, C: 4, D: 8, E: 16 };
async function tapChecks(page, tag, m) {
  await page.ev(`(() => { const ctl = __rules.screen.ctl; globalThis.__bits = []; clearInterval(globalThis.__bt); globalThis.__bt = setInterval(() => { try { __bits.push(ctl.sample().b | 0); } catch (e) { __bits.push(-1); } }, 16); })()`);
  const tapAt = async (p, held = []) => {
    await page.ev('__bits.length = 0');
    await page.touch('touchStart', [...held, { x: p.x, y: p.y, id: 7 }]); await sleep(50);
    await page.touch('touchEnd', [{ x: p.x, y: p.y, id: 7 }]); await sleep(300);
    return page.ev('__bits.slice()');
  };
  const count = (bits, bit) => bits.filter((b) => b > 0 && (b & bit)).length;
  for (const [name, r, bit] of [['slot 1', m.slots[0], BTN.C], ['slot 2', m.slots[1], BTN.E], ['the talent', m.tal, BTN.D]]) {
    const bits = await tapAt(r);
    check(count(bits, bit) >= 3, `${tag}: a tap on ${name} goes out in 3+ input samples (${count(bits, bit)}; bits ${[...new Set(bits)].join(',')})`);
    check(count(bits, BTN.B) === 0, `${tag}: a tap on ${name} is never the brake (bits ${[...new Set(bits)].join(',')})`);
  }
  // with the right thumb on the gas (the gas zone's centre, when nothing lies over it there)
  const gas = await page.ev(`(() => { const z = document.querySelector('.ra-zone.right'), r = z.getBoundingClientRect(); const x = (r.left + r.right) / 2, y = r.top + (r.bottom - r.top) * 0.75;
    const e = document.elementFromPoint(x, y); return { x, y, ok: !!(e && e.closest('.ra-zone.right')) }; })()`);
  if (gas.ok) {
    await page.touch('touchStart', [{ x: gas.x, y: gas.y, id: 2 }]); await sleep(120);
    const bits = await tapAt(m.tal, [{ x: gas.x, y: gas.y, id: 2 }]);
    await page.touch('touchEnd', [{ x: gas.x, y: gas.y, id: 2 }]); await sleep(100);
    check(count(bits, BTN.D) >= 3 && bits.slice(0, 8).every((b) => b & BTN.A), `${tag}: the talent tap with a thumb on the gas goes out, the gas stays held (bits ${[...new Set(bits)].join(',')})`);
  }
  // not ready: recharging, then charged but the kart falling: nothing goes out, the button shakes
  for (const [why, set] of [['recharging', 'me.tc = 20'], ['the kart falling', 'me.tc = 0; me.s = 3']]) {
    await page.ev(`(() => { const me = globalThis.__me; ${set}; })()`);
    await sleep(250);
    await page.ev(`(() => { globalThis.__nope = false; const t = document.querySelector('.dr-talent'); if (!t.__nopeWatch) { t.__nopeWatch = true; t.addEventListener('animationstart', (e) => { if (e.animationName === 'dr-nope') globalThis.__nope = true; }); } })()`);
    const bits = await tapAt(m.tal);
    const st = await page.ev(`({ nope: globalThis.__nope, cooling: document.querySelector('.dr-talent').classList.contains('cooling') })`);
    check(count(bits, BTN.D) === 0, `${tag}: a talent tap while ${why} sends nothing (bits ${[...new Set(bits)].join(',')})`);
    check(st.cooling && st.nope, `${tag}: the talent is dimmed while ${why} and a tap shakes it (cooling ${st.cooling}, shake ${st.nope})`);
  }
  await page.ev('(() => { const me = globalThis.__me; me.tc = 0; me.s = 0; clearInterval(globalThis.__bt); })()');
}

for (const game of ['rally', 'pop']) {
  for (const ph of [...LAND, 'navLeft']) {
    if (only && !only.includes(ph)) continue;
    const P = ph === 'navLeft' ? NAV_LEFT : PHONES[ph];
    for (const phase of ['practice', 'playing']) {
      const tag = `${game}/${ph}/${phase}`;
      const page = await B.open(P, `/test/rules-view.html?game=${game}&no3d`, { readyExpr: '!!(globalThis.__rules && __rules.ready && document.querySelector(".dr-slot"))' });
      check(page.ready, `${tag}: the page is up`);
      if (!page.ready) { await page.close(); continue; }
      if (P.insets) check(page.insetsOk, `${tag}: the safe-area insets are emulated`);
      await page.holdSensors();
      check(await page.ev(feed(game, phase)), `${tag}: the screen has a kart`);
      await sleep(700);
      const m = await page.ev(measure);
      check(m.slots.length === 2 && m.slots.every(Boolean) && m.tal, `${tag}: two slots and the talent are shown`);
      m.slots.forEach((s, i) => {
        check(m.slotUnder[i], `${tag}: slot ${i + 1} is the element under the finger`);
        check(within(s, m.zl), `${tag}: slot ${i + 1} is on the left (brake) side (${fmt(s)}; left zone ${fmt(m.zl)}, ${m.rot})`);
        check(inside(s, P), `${tag}: slot ${i + 1} is inside the safe area (${fmt(s)})`);
      });
      check(m.talUnder, `${tag}: the talent is the element under the finger`);
      check(within(m.tal, m.zl) && inside(m.tal, P), `${tag}: the talent is on the left side, inside the safe area (${fmt(m.tal)})`);
      check(m.gearUnder, `${tag}: the gear is the element under the finger`);
      check(within(m.gear, m.zr) && inside(m.gear, P), `${tag}: the gear is on the right (gas) side, inside the safe area (${fmt(m.gear)}; right zone ${fmt(m.zr)})`);
      for (const [s, r] of m.right) {
        check(within(r, m.zr) && inside(r, P), `${tag}: ${s} is on the right side, inside the safe area (${fmt(r)})`);
        check(!overlap(r, m.gear), `${tag}: ${s} clear of the gear (${fmt(r)} / ${fmt(m.gear)})`);
        check(!overlap(r, m.cluster), `${tag}: ${s} clear of the item cluster`);
      }
      for (let i = 0; i < m.right.length; i++) for (let j = i + 1; j < m.right.length; j++) check(!overlap(m.right[i][1], m.right[j][1]), `${tag}: ${m.right[i][0]} clear of ${m.right[j][0]}`);
      // the middle strip the banner and the practice buttons may fill (the banner grows up to its width)
      check(!overlap(m.topmid, m.cluster) && !overlap(m.topmid, m.gear) && m.right.every(([, r]) => !overlap(m.topmid, r)), `${tag}: the banner strip (${fmt(m.topmid)}) clear of the item cluster (${fmt(m.cluster)}), the gear and the right column`);
      for (const r of m.mid) check(!overlap(r, m.cluster) && !overlap(r, m.gear), `${tag}: the banner / practice buttons (${fmt(r)}) clear of the item cluster (${fmt(m.cluster)}) and the gear`);
      if (m.slots.every(Boolean) && m.tal) await tapChecks(page, tag, m);
      check(page.errors.length === 0, `${tag}: no page errors (${page.errors.slice(0, 2).join(' | ')})`);
      await page.close();
    }
  }
}

// ---------------------------------------------------------------- the item and talent names under the slots
// Every item name of the game, in en and zh-TW, held in both slots at once (so each label meets the longest neighbour there is: itself and
// every other name pass through both slots), with every talent: the three labels (slot 2, slot 1, talent; left to right) never overlap
// each other, stay inside the viewport and the safe area (a 48 px navigation bar on the left or on the right), clear of the banner strip,
// on at most two lines and at a readable size. --label-shots <dir>: a picture of the longest pair (Candy Cane Boomerang / Eggnog Slick).
const labelShots = argv.includes('--label-shots') ? argv[argv.indexOf('--label-shots') + 1] : null;
const LABEL_PHONES = {
  '844': { ...PHONES.android, w: 844, h: 390 },
  '844navR': { ...PHONES.android, w: 844, h: 390, insets: { top: 0, left: 0, bottom: 0, right: 48 } },
  '844navL': { ...PHONES.android, w: 844, h: 390, angle: 270, type: 'landscapeSecondary', insets: { top: 0, left: 48, bottom: 0, right: 0 } },
  '740': { ...PHONES.android, w: 740, h: 360 },
  '740navR': { ...PHONES.android, w: 740, h: 360, insets: { top: 0, left: 0, bottom: 0, right: 48 } },
  '740navL': { ...PHONES.android, w: 740, h: 360, angle: 270, type: 'landscapeSecondary', insets: { top: 0, left: 48, bottom: 0, right: 0 } },
};
const labelMeasure = `(() => {
  const R = (e) => { if (!e || !e.textContent) return null; const r = e.getBoundingClientRect(); return r.width ? { l: r.left, t: r.top, r: r.right, b: r.bottom } : null; };
  const lines = (e) => { if (!e || !e.firstChild) return 0; const rg = document.createRange(); rg.selectNodeContents(e); return new Set([...rg.getClientRects()].filter((q) => q.width > 0).map((q) => Math.round(q.top))).size; };
  const els = [...document.querySelectorAll('.dr-slot .po-itemname')].reverse();   // slot 2 is leftmost (row-reverse)
  const tal = document.querySelector('.dr-talent:not([hidden]) .po-itemname'); if (tal) els.push(tal);
  return { labels: els.map((e) => ({ text: e.textContent, r: R(e), lines: lines(e), fs: parseFloat(getComputedStyle(e).fontSize) })), topmid: document.querySelector('.ra-topmid').getBoundingClientRect().toJSON(), clock: R(document.querySelector('.po-time')) };
})()`;
const pairOver = (a, b) => a && b && a.l < b.r - 0.5 && b.l < a.r - 0.5 && a.t < b.b - 0.5 && b.t < a.b - 0.5;
for (const game of ['rally', 'pop']) for (const lang of ['en', 'zh-TW']) for (const [ph, P] of Object.entries(LABEL_PHONES)) {
  if (only && !only.includes(ph)) continue;
  const tag = `labels ${game}/${lang}/${ph}`;
  const page = await B.open(P, `/test/rules-view.html?game=${game}&no3d&lang=${lang}`, { readyExpr: '!!(globalThis.__rules && __rules.ready && document.querySelector(".dr-slot"))' });
  if (!page.ready) { check(false, `${tag}: the page is up`); await page.close(); continue; }
  if (P.insets) check(page.insetsOk, `${tag}: the safe-area insets are emulated`);
  await page.holdSensors();
  check(await page.ev(feed(game, 'playing')), `${tag}: the screen has a kart`);
  const n = await page.ev(`import('/js/${game === 'rally' ? 'rallyitems' : 'popdrive'}.js').then((m) => m.ITEM_IDS.length)`);
  let checked = 0, prev = '';
  for (let i = 0; i < n; i++) {
    await page.ev(`(() => { const me = globalThis.__me; me.it = [${i}, 1, 0, ${i}, 1, 0]; me.tal = ${i % 6}; })()`);
    let m = null;
    for (let k = 0; k < 20; k++) { await sleep(60); m = await page.ev(labelMeasure); if (m.labels.length === 3 && m.labels.every((x) => x.r && x.text !== '?') && m.labels.map((x) => x.text).join('|') !== prev) break; }
    const L = m.labels, names = L.map((x) => x.text).join(' / ');
    prev = L.map((x) => x.text).join('|');
    if (!(L.length === 3 && L.every((x) => x.r))) { check(false, `${tag}: item ${i}: three labels shown (${names})`); continue; }
    checked++;
    for (let a = 0; a < 3; a++) {
      check(inside(L[a].r, P), `${tag}: "${L[a].text}" inside the screen and the safe area (${fmt(L[a].r)})`);
      check(L[a].lines >= 1 && L[a].lines <= 2, `${tag}: "${L[a].text}" on one or two lines (${L[a].lines})`);
      check(L[a].fs >= 9, `${tag}: "${L[a].text}" at a readable size (${L[a].fs}px)`);
      check(!pairOver(L[a].r, m.topmid && { l: m.topmid.left, t: m.topmid.top, r: m.topmid.right, b: m.topmid.bottom }), `${tag}: "${L[a].text}" clear of the banner strip`);
      check(!pairOver(L[a].r, m.clock), `${tag}: "${L[a].text}" (${fmt(L[a].r)}) clear of the Pop clock (${fmt(m.clock)})`);
      for (let b = a + 1; b < 3; b++) check(!pairOver(L[a].r, L[b].r), `${tag}: "${L[a].text}" (${fmt(L[a].r)}) clear of "${L[b].text}" (${fmt(L[b].r)})`);
    }
  }
  check(checked === n, `${tag}: all ${n} item names measured (${checked})`);
  if (labelShots && game === 'rally' && (ph === '844' || ph === '740navL')) {
    const path = await import('node:path');
    await page.ev(`(() => { const me = globalThis.__me; me.it = [5, 1, 0, 8, 1, 0]; me.tal = 4; })()`);   // Candy Cane Boomerang, Eggnog Slick, Soot Cloud
    await sleep(500);
    await page.shot(path.join(labelShots, `labels-${game}-${lang}-${ph}.png`));
  }
  if (labelShots && game === 'pop' && ph === '844') {
    const path = await import('node:path');
    await page.ev(`(() => { const me = globalThis.__me; me.it = [13, 1, 0, 6, 1, 0]; me.tal = 0; })()`);   // Mistletoe Magnet, Fruitcake, Sugar Rush
    await sleep(500);
    await page.shot(path.join(labelShots, `labels-${game}-${lang}-${ph}.png`));
  }
  check(page.errors.length === 0, `${tag}: no page errors (${page.errors.slice(0, 2).join(' | ')})`);
  await page.close();
}

// ---------------------------------------------------------------- pictures: 844 x 390 at High graphics
if (shotsDir) {
  const path = await import('node:path');
  const G = await startBrowser('hudshots', { gpu: true });
  const base = { ...PHONES.android, w: 844, h: 390, dpr: 2 };
  const sets = [['', base], ['-navright', { ...base, insets: { top: 0, left: 0, bottom: 0, right: 48 } }], ['-navleft', { ...base, angle: 270, type: 'landscapeSecondary', insets: { top: 0, left: 48, bottom: 0, right: 0 } }]];
  for (const game of ['rally', 'pop']) for (const [suffix, P] of sets) {
    const page = await G.open(P, `/test/rules-view.html?game=${game}`, { gfx: 'high', readyExpr: '!!(globalThis.__rules && __rules.ready && document.querySelector(".dr-slot"))' });
    if (!page.ready) { console.log(`shot ${game}${suffix}: the page did not load`); await page.close(); continue; }
    await page.holdSensors();
    await page.ev(feed(game, 'playing'));
    await page.ev("(() => { const s = document.createElement('style'); s.textContent = '.ra-diag { display: none !important; }'; document.head.append(s); })()");   // no frame-rate line
    // the glb models load as they are first drawn: wait until the full models are in and nothing is queued
    let st = null;
    for (let i = 0; i < 120; i++) { await sleep(500); st = await page.ev('JSON.stringify((__rules.screen.ctl.stats().models) || null)').then(JSON.parse).catch(() => null); if (st && st.mode === 'full' && i > 6 && st.queued === 0) break; }
    await sleep(800);
    const file = path.join(shotsDir, `${game}-hud${suffix}.png`);
    await page.shot(file);
    console.log('shot', file, JSON.stringify(st));
    await page.close();
  }
  G.close();
}

console.log(`drive-hud: ${passed} passed, ${failed} failed`);
B.close();
setTimeout(() => process.exit(failed ? 1 : 0), 800);
