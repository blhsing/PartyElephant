// Sizzle Cube on the phone, in headless Chrome (web/test/controller-view.html, no server: the test plays the server's `sz` messages):
//   - the own pan runs on the predictor: a sent packet moves the pan on the next frames, before any server sample answers it;
//   - once the player is done, the pad turns into the split-screen watch view of the cooks still at it (sizzlewatch.js): cells by
//     orientation and graphics level, names and progress, the "finished" banner, no done overlay; cells stay with their players.
// Also the cell picking rules (pickCells) without a browser. Screenshots go to the folder given (default: the temp folder).
// node web/test/sizzle-watch-test.mjs [shots folder] [en|zh-TW] [readme]   (readme: the portrait phone at 390x844, dpr 2, as the README's phone shots)
import path from 'node:path';
import os from 'node:os';
import assert from 'node:assert/strict';
import { startBrowser, PHONES, sleep } from './ctl-harness.mjs';
import { pickCells } from '../play/js/sizzlepredict.js';

let failed = 0;
const check = (ok, what) => { console.log((ok ? 'ok   ' : 'FAIL ') + what); if (!ok) failed++; };
const shots = process.argv[2] || path.join(os.tmpdir(), 'pe-sizzle-watch');
const lang = process.argv[3] === 'zh-TW' ? 'zh-TW' : 'en';
const readme = process.argv[4] === 'readme';
const NAMES = lang === 'zh-TW' ? ['王小明', 'Chen', '林美玲', 'Eli', '陳怡君', 'Gus', 'Hana'] : ['Bao', 'Chen', 'Dina', 'Eli', 'Fumi', 'Gus', 'Hana'];

// ---------------------------------------------------------------- pickCells
{
  const L = (...a) => a.map((x) => (typeof x === 'number' ? { id: x, leader: false } : { id: +x.slice(1), leader: true }));
  assert.deepEqual(pickCells([], L('L5', 'L6', 7, 8), 2), [5, 6], 'leaders first');
  assert.deepEqual(pickCells([5, 6], L('L5', 'L6', 7, 8), 4), [5, 6, 7, 8], 'grow keeps places');
  assert.deepEqual(pickCells([5, 6, 7, 8], L('L5', 'L6', 8, 9), 4), [5, 6, 9, 8], 'a gone player frees only its own cell');
  const shrunk = pickCells([7, 5, 6, 8], L('L5', 'L6', 7, 8), 2);
  assert.deepEqual(shrunk.filter((x) => x != null).sort(), [5, 6], 'shrinking drops non-leaders first');
  check(pickCells([5, 6, 7], L(6, 7), 3).join() === '6,7', 'fewer cooks than cells: the grid shrinks, the order stays');
  console.log('ok   pickCells rules');
}

const B = await startBrowser('szw');
if (!B) { console.log('skip: no Chrome / Edge found'); process.exit(0); }
const GEO = [0.30, 0.44, 0.10, 65, 0.6158, 0.24];
const players = (n) => Array.from({ length: n }, (_, i) => ({ id: 10 + i, name: NAMES[i], avatarId: ['m-cool-02', 'f-cute-05', 'f-evil-01', 'm-cute-07', 'f-cool-09', 'm-evil-04', 'f-cute-11'][i], slot: i + 1, joinSeq: i + 1, playing: true, left: false, ready: true, points: 0, rank: 0 }));
/** One `sz.w` entry: a pan of player id at time t (moving a little), nd faces done. */
const entry = (id, t, nd, leader) => {
  const a = Math.sin(t * 2 + id) * 0.12, h = Math.sin(t * 3 + id) * 0.5;
  const q = [Math.round(Math.sin(h / 2) * 1000), 0, 0, Math.round(Math.cos(h / 2) * 1000)];
  return [id, (id + Math.floor(t)) % 3 === 0 ? 1 : 0, 3, nd, 20, leader ? 1 : 0, ...q, Math.round(a * 300), 150 + (id % 2) * 40, 0, Math.round(a * 1000), 0, 0, 20, 0, ...[1, 1, 1, 0.5, 0, 0].map((x, i) => Math.round((i < nd ? 100 : i === nd ? 60 : 0) * x || (i < nd ? 100 : 0)))];
};

async function run(phone, nCooks, label) {
  const P = readme && phone === 'portrait' ? { ...PHONES.portrait, w: 390, h: 844, dpr: 2, insets: undefined } : PHONES[phone];
  const page = await B.open(P, '/test/controller-view.html?game=sizzle&phase=playing&motion=1&lang=' + lang);
  check(page.ready, `${label}: the page is up`);
  await page.holdSensors();
  await page.ev(`(async () => { const { S } = await import('/js/store.js'); S.st.players.push(...${JSON.stringify(players(nCooks))}); })()`);
  // ---- the own pan, predicted: a server sample with the physics state, then a tilt packet the server has not seen yet
  await page.ev(`__ctl.ctl.view({ t: 'sz', k: 300, s: 0, f: 3, q: [0, 0, 0, 1000], p: [0, 150, 0], pa: [0, 0, 0, 0, 0], c: [40, 0, 0, 0, 0, 0], nd: 0, oi: 10, geo: ${JSON.stringify(GEO)},
    ph: [0, 1505, 0, 0, 0, 0, 10000, 0, 0, 4, 0, 0, 256], ak: 50, an: 11 })`);
  let v3 = false;
  for (let i = 0; i < 60 && !v3; i++) { await sleep(100); v3 = await page.ev('!!(__ctl.ctl.view3d && __ctl.ctl.view3d.predictor && __ctl.ctl.view3d.predictor.have)'); }
  if (phone === 'portrait') {
    check(v3, `${label}: the own 3D view runs the predictor`);
    if (v3) {
      // the packet goes out at t0; the pan must be tilting on the frames right after, with no server sample since
      const r = await page.ev(`(async () => { const v = __ctl.ctl.view3d, t0 = performance.now();
        __ctl.ctl.onSent(51, { seq: 51, tx: 0.8, ty: 0, f: 0 });
        const tilt = () => { const d = v.predictor.display(performance.now()); return Math.hypot(d.pa[0], d.pa[1]); };
        await new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)));
        const a = tilt(), ms = performance.now() - t0;
        await new Promise((r) => setTimeout(r, 300));
        return { a, ms, b: tilt(), predicted: v.probe().predicted };
      })()`);
      check(r.a > 0.005 && r.predicted, `${label}: a tilt moves the own pan on the next frames, before any server answer (pan ${r.a.toFixed(3)} rad two frames after the packet)`);
      check(r.b > 0.2, `${label}: the pan reaches the tilt (${r.b.toFixed(3)} rad of ${(0.8 * 0.32).toFixed(3)})`);
      await page.shot(path.join(shots, `sizzle-own-${phone}.png`));
    }
  }
  // ---- done: the server's view carries the cooks still at it
  await page.ev(`__ctl.screen.onFb({ state: 'done', progress: 1, hint: 'mg.sizzle.hintDone' })`);
  const ids = players(nCooks).map((p) => p.id);
  const feed = (k, list, t) => page.ev(`__ctl.ctl.view(${JSON.stringify({ t: 'sz', k, s: 4, f: 3, q: [0, 0, 0, 1000], p: [0, 150, 0], pa: [0, 0, 0, 0, 0], c: [100, 100, 100, 100, 100, 100], nd: 6, oi: 0, fp: 2, wn: nCooks, w: list.map((id, j) => entry(id, t, (id % 5), j < 3)) })})`);
  for (let i = 0; i < 30; i++) { await feed(400 + i * 6, ids.slice(0, 6), i * 0.1); await sleep(100); }
  const st = await page.ev(`(() => { const w = __ctl.ctl.watch; const r = document.querySelector('.play-root'); const ov = document.querySelector('.overlay-state');
    return { watching: __ctl.ctl.watching, data: r && r.dataset.watch, cells: document.querySelectorAll('.szw-cell:not(.empty)').length, canvases: document.querySelectorAll('.szw-cell canvas').length,
      names: [...document.querySelectorAll('.szw-name')].map((e) => e.textContent), banner: (document.querySelector('.szw-banner') || {}).textContent,
      overlay: ov ? getComputedStyle(ov).display : 'none', ownCanvas: document.querySelectorAll('.panpad canvas').length, max: w && w.stats().max, order: w && w.cellIds,
      grid: (() => { const g = document.querySelector('.szw-grid'); return g ? g.getBoundingClientRect().height : 0; })(), drawn: w ? w.stats().views.filter((x) => x && x.frames > 3 && x.have).length : 0 }; })()`);
  console.log(`      ${label}: ${JSON.stringify(st)}`);
  const want = Math.min(nCooks, st.max || 0);
  check(st.watching && st.data === '1', `${label}: the pad turned into the watch view`);
  check(st.cells === want && want >= 2, `${label}: ${st.cells} live cells (cap ${st.max} for this orientation and level)`);
  check(st.canvases === want && st.drawn === want, `${label}: every cell draws its pan (${st.drawn}/${want})`);
  check(st.ownCanvas === 0, `${label}: the own 3D view gave its context back`);
  check(st.names.every((n) => n && !/\d/.test(n)) && st.names.length === want, `${label}: names on the cells, no seat numbers (${st.names.join(', ')})`);
  check((lang === 'en' ? /place 2/ : /2/).test(st.banner || ''), `${label}: the "finished" banner shows the place (${st.banner})`);
  check(st.overlay === 'none', `${label}: the done overlay does not cover the watch view`);
  check(st.grid > 150, `${label}: the grid fills the pad (${Math.round(st.grid)} px)`);
  await sleep(400);
  await page.shot(path.join(shots, `sizzle-watch-${phone}.png`));
  // ---- one cook finishes, another comes in: the others keep their cells
  const before = st.order;
  const next = ids.slice(0, 6).filter((id) => id !== before[0]).concat(ids.length > 6 ? [ids[6]] : []);
  for (let i = 0; i < 5; i++) { await feed(700 + i * 6, next, 3 + i * 0.1); await sleep(100); }
  const after = await page.ev('__ctl.ctl.watch.cellIds');
  const kept = before.slice(1).filter((id) => next.includes(id));
  const same = after.length >= before.length ? kept.every((id) => after.indexOf(id) === before.indexOf(id)) : kept.map((id) => after.indexOf(id)).every((v, i, arr) => v >= 0 && (i === 0 || v > arr[i - 1]));
  check(same, `${label}: cells stay with their players (${before.join(',')} -> ${after.join(',')})`);
  check(page.errors.length === 0, `${label}: no page errors (${page.errors.slice(0, 2).join(' | ')})`);
  await page.close();
}

try {
  await run('portrait', 5, 'portrait, 5 cooking');
  await run('android', 7, 'landscape, 7 cooking');
} finally { B.close(); }
console.log('screenshots: ' + shots);
assert.equal(failed, 0, failed + ' check(s) failed');
console.log('sizzle-watch-test: all checks passed');
