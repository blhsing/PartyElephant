// The rules sheet over a minigame's phone screen (web/test/rules-view.html: screens-game.js openRules over popscreen.js / rallyscreen.js /
// the play screen), in headless Chrome or Edge with a touch phone held sideways (DevTools protocol, no library; starts its own
// web/test/models-serve.mjs). For every minigame, as an Android phone and as an iPhone (whose buttons are switch checkboxes):
//   - the sheet fits the screen: its card and its close button are inside the viewport, the page is not wider than the screen, the
//     minigame's badge stays small;
//   - a finger tap on the backdrop above the sheet closes it, and afterwards the page still answers taps: the Rules button opens the
//     sheet again, and its close button closes it.
//   node web/test/rules-sheet-test.mjs [games...]        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const games = process.argv.slice(2).length ? process.argv.slice(2) : ['pop', 'rally', 'sizzle', 'glide', 'trapdoor', 'bumper'];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('rules-sheet: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 47900 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-rules-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--disable-gpu', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
for (let i = 0; i < 50; i++) { try { if ((await fetch(`http://127.0.0.1:${srvPort}/test/rules-view.html`)).ok) break; } catch { /* starting */ } await sleep(100); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); const errors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

const PHONES = {
  android: { ua: 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36', w: 740, h: 360, dpr: 2.625 },
  iphone: { ua: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1', w: 667, h: 375, dpr: 2 },
  // held sideways with the browser still upright (orientation lock): the drive screens turn their UI 90 degrees (html.rot90 / rot270)
  iphoneLocked: { ua: 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1', w: 375, h: 667, dpr: 2, portrait: true },
  // Android landscape, edge to edge, with the 3-button navigation bar on the right (a 48 px safe-area inset) and a short screen
  androidNav: { ua: 'Mozilla/5.0 (Linux; Android 15; SM-A256E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Mobile Safari/537.36', w: 800, h: 340, dpr: 2.625, insets: { top: 0, left: 0, bottom: 0, right: 48 } },
  // the Wi-Fi sign-in popup (Android's captive portal app: a WebView, "; wv)"; restricted: no motion, no camera)
  androidPortal: { ua: 'Mozilla/5.0 (Linux; Android 14; Pixel 7 Build/AP2A; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/131.0.0.0 Mobile Safari/537.36', w: 740, h: 360, dpr: 2.625 },
  // Brave with Shields up: storage may throw (blocked localStorage / sessionStorage); the page must still run
  braveNoStorage: { ua: 'Mozilla/5.0 (Linux; Android 14; K) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36', w: 740, h: 360, dpr: 2.625, noStorage: true },
};
let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };

for (const game of games) for (const [phone, P] of Object.entries(PHONES)) {
  const tag = `${game}/${phone}`;
  errors.length = 0;
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => r.result.value);
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: P.ua, platform: phone === 'iphone' ? 'iPhone' : 'Linux armv8l' }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: P.w, height: P.h, deviceScaleFactor: P.dpr, mobile: true, screenOrientation: P.portrait ? { type: 'portraitPrimary', angle: 0 } : { type: 'landscapePrimary', angle: 90 } }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  let insetsOk = true;
  if (P.insets) await call('Emulation.setSafeAreaInsetsOverride', { insets: P.insets }, sessionId).catch(() => { insetsOk = false; });
  if (P.noStorage) await call('Page.addScriptToEvaluateOnNewDocument', { source: "for (const k of ['localStorage', 'sessionStorage']) Object.defineProperty(window, k, { get() { throw new DOMException('blocked', 'SecurityError'); } });" }, sessionId);
  await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/test/rules-view.html?game=${game}` }, sessionId);
  const tap = async (x, y) => {
    await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] }, sessionId);
    await sleep(60);
    await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }, sessionId);
    await sleep(350);
  };
  // the sheet opens by itself on a fresh phone (the rules were never seen); the Rules button otherwise
  let open = false;
  for (let i = 0; i < 60 && !open; i++) { await sleep(200); open = await ev('!!(globalThis.__rules && __rules.ready && __rules.sheet())').catch(() => false); }
  // the locked phone is held sideways: its motion sensors say so (the right edge up). Without them the page could not tell it from an upright
  // phone, and the "Turn your phone sideways" prompt (turnprompt.js; web/test/turn-prompt-test.mjs) would cover the screen. The status is
  // kept 'granted': the page's own probe (no real sensor events headless) would turn it to 'unavailable' and bring up the touch-steer card
  if (P.portrait && open) {
    await ev(`(async () => { const { motion } = await import('/js/sensors.js'); motion.status = 'granted';
      const feed = () => { const now = performance.now(); motion.status = 'granted'; motion.raw.beta = 0; motion.raw.gamma = -90; motion.rawAt = now; motion.acc = [9.8, 0, 0]; motion.accAt = now; };
      feed(); clearInterval(globalThis.__gt); globalThis.__gt = setInterval(feed, 30); })()`);
    await sleep(500);
  }
  if (!open) {
    const b = await ev(`(() => { const b = [...document.querySelectorAll('.btn')].find((x) => /rules|how to play/i.test(x.textContent)); if (!b) return null; const r = b.getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
    if (b) await tap(b[0], b[1]);
    open = await ev('!!__rules.sheet()');
  }
  check(open, `${tag}: the rules sheet opens`);
  if (!open) { await call('Target.closeTarget', { targetId }); continue; }
  await sleep(800);         // the sheet's slide-in (its pop overshoot settles)
  const fit = await ev(`(() => {
    const w = __rules.sheet(), card = w.querySelector('.sheet'), x = w.querySelector('.sheet-x'), badge = w.querySelector('.rules-badge');
    const r = (e) => { const b = e.getBoundingClientRect(); return { l: b.left, t: b.top, r: b.right, b: b.bottom, w: b.width, h: b.height }; };
    const body = w.querySelector('.sheet-body'), cta = w.querySelector('.rules-cta .btn');
    const before = body.scrollTop; body.scrollTop = 1e6; const scrolled = body.scrollTop; body.scrollTop = before;
    return { rot: document.documentElement.className, vw: innerWidth, vh: innerHeight, sw: document.documentElement.scrollWidth, card: r(card), x: x && r(x), badge: badge && r(badge),
      cta: cta && r(cta), over: body.scrollHeight - body.clientHeight, scrolled };
  })()`);
  // the safe area: Android's navigation bar on the right edge
  const ins = P.insets && insetsOk ? P.insets : { top: 0, left: 0, bottom: 0, right: 0 };
  const inside = (b) => b && b.l >= ins.left - 1 && b.t >= -1 && b.r <= fit.vw - ins.right + 1 && b.b <= fit.vh + 1;
  check(inside(fit.cta), `${tag}: the main button (turn on motion / got it) is in view without scrolling (${JSON.stringify(fit.cta)})`);
  check(fit.over <= 1 || fit.scrolled >= fit.over - 1, `${tag}: the rules scroll inside the sheet (${fit.over} px more, scrolled ${fit.scrolled})`);
  if (process.env.VERBOSE) console.log(tag, JSON.stringify(fit));
  if (P.insets && !insetsOk) console.log(`  ${tag}: this browser cannot emulate safe-area insets (Emulation.setSafeAreaInsetsOverride); checked without`);
  check(fit.card.l >= -1 && fit.card.t >= -1 && fit.card.r <= fit.vw + 1 && fit.card.b <= fit.vh + 1, `${tag}: the sheet fits the screen (${JSON.stringify(fit.card)} in ${fit.vw} x ${fit.vh})`);
  check(inside(fit.x), `${tag}: the close button is on the screen (${JSON.stringify(fit.x)})`);
  check(fit.sw <= fit.vw + 1, `${tag}: the page is not wider than the screen (${fit.sw} > ${fit.vw})`);
  check(!fit.badge || (fit.badge.w <= 80 && fit.badge.h <= 80), `${tag}: the badge stays small (${fit.badge && fit.badge.w} x ${fit.badge && fit.badge.h})`);
  // a tap on the backdrop above the sheet closes it
  // the backdrop: above the card (its physical top: the right side when the UI is turned 90 degrees, the left side at 270)
  const gapAt = fit.card.t > 10 ? [Math.min(fit.vw - 20, 40), fit.card.t / 2] : fit.card.r < fit.vw - 10 ? [(fit.card.r + fit.vw) / 2, 60] : [fit.card.l / 2, fit.vh - 60];
  await tap(gapAt[0], gapAt[1]);
  check(!(await ev('!!__rules.sheet()')), `${tag}: a tap on the backdrop closes the sheet`);
  // and the page answers taps afterwards: the Rules button opens the sheet again, its close button closes it
  await sleep(300);
  const rb = await ev(`(() => { const b = [...document.querySelectorAll('.btn')].find((x) => /rules|how to play/i.test(x.textContent) && x.offsetParent); if (!b) return null; const r = b.getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
  if (rb) {
    await tap(rb[0], rb[1]);
    check(await ev('!!__rules.sheet()'), `${tag}: after the backdrop tap, a tap on Rules opens the sheet again`);
    const xb = await ev(`(() => { const x = __rules.sheet() && __rules.sheet().querySelector('.sheet-x .btn'); if (!x) return null; const r = x.getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`);
    if (xb) { await tap(xb[0], xb[1]); check(!(await ev('!!__rules.sheet()')), `${tag}: a tap on the close button closes it`); }
  } else check(false, `${tag}: no Rules button on the page`);
  check(errors.length === 0, `${tag}: no page errors (${errors.slice(0, 2).join(' | ')})`);
  await call('Target.closeTarget', { targetId });
}
// the real page (index.html with its version stamp and import map: web/play/_tools/stamp.mjs) boots, and loads its modules versioned
{
  errors.length = 0;
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => r.result.value);
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: PHONES.androidPortal.ua }, sessionId);
  await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/index.html?room=TEST&nodev` }, sessionId);
  let booted = false;
  for (let i = 0; i < 50 && !booted; i++) { await sleep(200); booted = await ev("document.querySelector('#screen') && document.querySelector('#screen').children.length > 0").catch(() => false); }
  check(booted, 'index.html: the page boots (with the import map)');
  const res = await ev("performance.getEntriesByType('resource').map((e) => e.name).filter((n) => /\\/js\\/(base|widgets)\\.js|\\/css\\/app\\.css/.test(n))");
  check(res.length >= 3 && res.every((n) => /\?v=[0-9a-f]+/.test(n)), `index.html: css and modules load versioned (${res.join(', ')})`);
  check(errors.length === 0, `index.html: no page errors (${errors.slice(0, 2).join(' | ')})`);
  await call('Target.closeTarget', { targetId });
}
console.log(`rules-sheet: ${passed} passed, ${failed} failed`);
ws.close(); stop();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(failed ? 1 : 0); }, 800);
