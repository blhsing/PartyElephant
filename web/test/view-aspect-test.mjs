// The 3D views after the phone is turned from upright (the "Turn your phone sideways" prompt, turnprompt.js) to landscape, in headless
// Chrome or Edge with an Android phone (web/test/ctl-harness.mjs; DevTools protocol, no library). A real phone reported Trapdoor Twirl
// stretched sideways after turning: gravity says "sideways" a moment before the browser turns its viewport, orientUi turns the portrait page
// for that moment, and a canvas sized from its (turned) bounding rect kept that shape once the viewport had turned.
// For each landscape view (Trapdoor, Glide, Bumper: the online screens in web/test/settings-view.html; Rally, Pop: the drive screens in
// web/test/rules-view.html fed views; the TV broadcast on a phone: web/test/tv-view.html with Rally and Trapdoor):
//   1. upright (390 x 844, gravity upright): the prompt shows;
//   2. the phone turns: gravity sideways while the viewport is still portrait (500 ms), then the viewport turns (844 x 390, angle 90);
//   3. the prompt is gone, every canvas's pixel buffer has its layout box's shape, and the newest projection (gl3d.js mPersp.last) has
//      the 3D canvas's aspect;
//   4. the address bar hides (844 x 430): the same again;
// and the other way round for the views that are 3D: the viewport turns first, gravity after.
//   node web/test/view-aspect-test.mjs [views...]   (views: trapdoor glide bumper rally pop tv-rally tv-trapdoor)
import { startBrowser, sleep } from './ctl-harness.mjs';
import { startOf, suiteByName } from './parity.mjs';

const ALL = ['trapdoor', 'glide', 'bumper', 'rally', 'pop', 'tv-rally', 'tv-trapdoor'];
const views = process.argv.slice(2).length ? process.argv.slice(2) : ALL;
const B = await startBrowser('aspect');
if (!B) { console.log('view-aspect: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
let passed = 0, failed = 0;
const check = (ok, what, extra) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (extra !== undefined ? '  ' + JSON.stringify(extra) : '')); } };

const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const UP = { ua: ANDROID, w: 390, h: 844, dpr: 2, angle: 0, type: 'portraitPrimary', force: 0 };
const row0 = startOf(suiteByName('santa-workshop-run').scenarios.find((s) => s.name === 'straight'));

const PAGE = {
  trapdoor: ['/test/settings-view.html?game=trapdoor', '!!(globalThis.__set && __set.ready)'],
  glide: ['/test/settings-view.html?game=glide', '!!(globalThis.__set && __set.ready)'],
  bumper: ['/test/settings-view.html?game=bumper', '!!(globalThis.__set && __set.ready)'],
  rally: ['/test/rules-view.html?game=rally', '!!(globalThis.__rules && __rules.ready && document.querySelector(".ra-root"))'],
  pop: ['/test/rules-view.html?game=pop', '!!(globalThis.__rules && __rules.ready && document.querySelector(".ra-root"))'],
  'tv-rally': ['/test/tv-view.html?scene=rally&n=8&settle=2&tvgfx=low', '!!(globalThis.__peTv && document.querySelector(".tv"))'],
  'tv-trapdoor': ['/test/tv-view.html?scene=trapdoor&n=8&settle=2&tvgfx=low', '!!(globalThis.__peTv && document.querySelector(".tv"))'],
};
/** Rally / Pop: views of a kart at the start (as web/test/drive-hud-test.mjs), so the track and the 3D view come up. */
const driveFeed = (game) => `(async () => {
  const ctl = __rules.screen.ctl, row0 = ${JSON.stringify(row0)};
  const me = ${JSON.stringify(game)} === 'rally' ? { ...row0, vx: 0, vy: 0, vz: 0, om: 0, s: 0, lp: 1, pl: 1, car: 0 }
    : { x: 0, y: 0, z: 29, h: 4.712, vx: 0, vy: 0, vz: 0, om: 0, gr: 1, s: 0, b: 3, pl: 2, al: 6, left: 150, car: 0 };
  const full = ${JSON.stringify(game)} === 'rally' ? { trk: 'santa-workshop-run', laps: 3 } : { arena: 'snow-globe', pc: 8 };
  let k = 0; clearInterval(globalThis.__feed); globalThis.__feed = setInterval(() => { k += 2; ctl.driveView({ k, me, near: [], ...(k <= 4 ? full : {}) }); }, 33);
  for (let i = 0; i < 100 && !(ctl.state && ctl.state.renderer); i++) await new Promise((r) => setTimeout(r, 100));
  return !!(ctl.state && ctl.state.renderer);
})()`;
/** Glide: synthetic views at the server's ~12 Hz (web/test/glide-synth.mjs, as web/test/glide-view.html), so the tunnel is drawn. */
const GLIDE_FEED = `(async () => {
  const { glideSynth } = await import('/test/glide-synth.mjs'); const sy = glideSynth({ n: 6, me: 1 }); const ctl = __set.screen.ctl;
  let t = 1500, full = true; clearInterval(globalThis.__feed); globalThis.__feed = setInterval(() => { t += 5; ctl.driveView(sy.view(t, full, false)); full = false; }, 83);
  return true; })()`;
/** The phone's pose for the page's sensors, every 30 ms: __pose = [beta, gamma] (upright: [40, 0]; the right edge up: [0, -70]). */
const SENSORS = `(async () => { const { motion } = await import('/js/sensors.js'); globalThis.__pose = [40, 0];
  const feed = () => { const now = performance.now(), [b, g] = __pose, B = b * Math.PI / 180, G = g * Math.PI / 180; motion.status = 'granted';
    motion.raw.beta = b; motion.raw.gamma = g; motion.rawAt = now; motion.acc = [-Math.cos(B) * Math.sin(G) * 9.8, Math.sin(B) * 9.8, 0]; motion.accAt = now; };
  feed(); clearInterval(globalThis.__gt); globalThis.__gt = setInterval(feed, 30); })()`;
/** Every visible canvas: its buffer against its layout box; the newest projection's aspect against the biggest (the 3D view). */
const MEASURE = `(async () => {
  const { mPersp } = await import('/js/gl3d.js');
  const cs = [...document.querySelectorAll('canvas')].filter((c) => c.clientWidth >= 120 && c.clientHeight >= 60 && c.getClientRects().length && c.width > 2)
    .map((c) => ({ cls: String(c.className || c.parentElement.className || 'canvas').slice(0, 24), cw: c.clientWidth, ch: c.clientHeight, w: c.width, h: c.height }));
  const p = document.querySelector('.turn-prompt');
  const big = cs.slice().sort((a, b) => b.cw * b.ch - a.cw * a.ch)[0] || null;
  return { vw: innerWidth, vh: innerHeight, prompt: !!(p && !p.hidden), cs, big, persp: mPersp.last ?? null, html: document.documentElement.className };
})()`;
/** Until the views have drawn 3 more frames (a projection each) after a change: a heavy view draws a few frames a second under SwiftShader
 *  (Pop: 4 to 7), and the aspect is only that of the newest frame drawn. Each frame sizes its canvas first, so none is drawn stale. */
async function drawn(page, frames = 3, ms = 8000) {
  const n0 = await page.ev("import('/js/gl3d.js').then((m) => m.mPersp.n || 0)");
  for (const t0 = Date.now(); Date.now() - t0 < ms;) { if ((await page.ev("import('/js/gl3d.js').then((m) => m.mPersp.n || 0)")) >= n0 + frames) return true; await sleep(100); }
  return false;
}
const aspectOk = (a, b, tol = 0.03) => a > 0 && b > 0 && Math.abs(a / b - 1) <= tol;

async function landscapeChecks(page, tag, m) {
  check(!m.prompt, `${tag}: the prompt is gone`, m);
  check(m.vw > m.vh, `${tag}: the viewport is landscape (${m.vw} x ${m.vh})`);
  check(m.cs.length > 0, `${tag}: a canvas is up`, m);
  for (const c of m.cs) check(aspectOk(c.w / c.h, c.cw / c.ch), `${tag}: canvas ${c.cls}: its buffer ${c.w} x ${c.h} has its box's shape ${c.cw} x ${c.ch}`);
  if (m.big) check(m.big.cw > m.big.ch, `${tag}: the 3D view's box is landscape (${m.big.cw} x ${m.big.ch})`);
  if (m.big && m.persp != null) check(aspectOk(m.persp, m.big.w / m.big.h), `${tag}: the projection's aspect ${(+m.persp).toFixed(3)} is the canvas's ${(m.big.w / m.big.h).toFixed(3)}`);
  else check(false, `${tag}: a projection was drawn`, m);
}

for (const v of views) {
  for (const order of ['gravity-first', 'viewport-first']) {
    const tag = `${v}/${order}`;
    const [url, ready] = PAGE[v];
    const page = await B.open(UP, url, { readyExpr: ready, gfx: 'standard' });
    check(page.ready, `${tag}: the page is up`);
    if (!page.ready) { await page.close(); continue; }
    await page.ev(SENSORS);
    if (v === 'rally' || v === 'pop') check(await page.ev(driveFeed(v)), `${tag}: the drive screen's 3D view is up`);
    if (v === 'glide') await page.ev(GLIDE_FEED);
    await page.ev(`document.querySelectorAll('#sheets .sheet-wrap .sheet-x .btn').forEach((b) => b.click())`).catch(() => {});
    await sleep(1500);
    const up = await page.ev(MEASURE);
    check(up.prompt, `${tag}: upright: the prompt shows`, { vw: up.vw, vh: up.vh, html: up.html });
    // the phone turns to the right edge up (screen angle 90)
    const turnViewport = (w, h) => page.call('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 2, mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } });
    // the pose: the page's sensor stub and the browser's own deviceorientation events agree (the harness set the browser's to upright)
    const pose = async (beta, gamma) => { await page.call('DeviceOrientation.setDeviceOrientationOverride', { alpha: 0, beta, gamma }).catch(() => {}); await page.ev(`globalThis.__pose = [${beta}, ${gamma}]`); };
    if (order === 'gravity-first') {
      await pose(0, -70);      // sideways while the browser is still portrait: the page is turned for this moment (orientUi, the drive screens)
      // (until the page has turned: a heavy 3D view runs few frames a second under SwiftShader, and orientUi smooths gravity per frame)
      const MID = `(() => ({ html: document.documentElement.className, turned: !!document.querySelector('.turned, .rot, [data-turned="90"], [data-turned="-90"]') }))()`;
      for (let i = 0; i < 30; i++) { const m = await page.ev(MID); if (/rot90|rot270/.test(m.html) || m.turned) break; await sleep(100); }
      await sleep(300);
      const mid = await page.ev(`(() => ({ html: document.documentElement.className, turned: !!document.querySelector('.turned, .rot, [data-turned="90"], [data-turned="-90"]') }))()`);
      check(/rot90|rot270/.test(mid.html) || mid.turned, `${tag}: held sideways in a portrait viewport, the page is turned for that moment`, mid);
      await turnViewport(844, 390);
    } else {
      await turnViewport(844, 390);
      await sleep(80);
      await pose(0, -70);
    }
    await sleep(1000);
    check(await drawn(page), `${tag}: the view draws on after the turn`);
    await landscapeChecks(page, tag, await page.ev(MEASURE));
    // the address bar slides away: a taller landscape viewport
    await turnViewport(844, 430);
    await sleep(300);
    check(await drawn(page), `${tag}/no address bar: the view draws on`);
    // Rally holds its buffer for half a second (gpucaps.js sizeHolder: Safari's toolbar), but its picture has the box's shape all the while
    if (v === 'rally') { const h = await page.ev(MEASURE); check(Math.abs(h.persp - 844 / 430) < 0.02, `${tag}/no address bar: not stretched while the buffer is held`, { persp: h.persp, box: 844 / 430 }); }
    await sleep(900);
    check(await drawn(page), `${tag}/no address bar: the view draws on once settled`);
    await landscapeChecks(page, `${tag}/no address bar`, await page.ev(MEASURE));
    check(page.errors.length === 0, `${tag}: no page errors`, page.errors.slice(0, 2));
    await page.close();
  }
}

B.close();
console.log(`view-aspect: ${passed} passed, ${failed} failed`);
setTimeout(() => process.exit(failed ? 1 : 0), 800);
