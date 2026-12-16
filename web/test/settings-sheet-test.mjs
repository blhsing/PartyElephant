// The settings sheet on a phone held in landscape (web/test/settings-view.html: screens-game.js openSettings over the drive screens, Glide,
// Trapdoor and Bumper's landscape views, the landscape overlay controller and the online lobby, with the online rows: host voice, the
// account and the Admin card), and the rules sheet of the same screens, in headless Chrome or Edge as an Android phone with touch input
// (DevTools protocol, no library; starts its own web/test/models-serve.mjs). For every screen, on 740 x 360 and 844 x 390 screens:
//   - Android's 3-button navigation bar on the right and on the left (a safe-area inset), and on the right with no inset at all (Chrome /
//     Brave drawing the page under the bar while env(safe-area-inset-*) stays 0);
//   - the phone held sideways with the browser upright (orientation lock: the drive screens turn their UI and the sheets with it), the bar
//     at the phone's bottom with an inset (edge to edge) and without;
// and checks:
//   - a finger tap on the screen's gear (Rules button) opens the sheet; its card, its controls and its close button stay inside the screen
//     and clear of the navigation bar;
//   - a finger drag scrolls the sheet's body (not the page under it, which never moves) down to its last control, which is then fully in
//     view and clear of the bar; the close button is still on the screen, on top, and a tap on it closes the sheet;
//   - with --shots=dir: 844 x 390 screenshots of the settings sheet, bar on the right, scrolled to the top and to the bottom (Rally, Bumper).
//   node web/test/settings-sheet-test.mjs [screens...] [--shots=dir]   (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const shotsArg = args.find((a) => a.startsWith('--shots='));
const shots = shotsArg ? path.resolve(shotsArg.slice(8)) : null;
const games = args.filter((a) => !a.startsWith('--')).length ? args.filter((a) => !a.startsWith('--')) : ['rally', 'pop', 'glide', 'trapdoor', 'bumper', 'stick', 'lobby'];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('settings-sheet: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
if (shots) fs.mkdirSync(shots, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 48100 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9800 + Math.floor(Math.random() * 400);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-settings-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
for (let i = 0; i < 50; i++) { try { if ((await fetch(`http://127.0.0.1:${srvPort}/test/settings-view.html`)).ok) break; } catch { /* starting */ } await sleep(100); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); const errors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

const UA = 'Mozilla/5.0 (Linux; Android 15; SM-A256E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Mobile Safari/537.36';
const BAR = 48;
const SCREENS = [{ w: 740, h: 360, dpr: 2.625 }, { w: 844, h: 390, dpr: 3 }];
// where the navigation bar is: the side of the phone's bottom edge (landscape-primary: the right; landscape-secondary: the left), with or
// without a safe-area inset for it
// guard: the screen edges (in the screen's own axes) the sheet's content and close button must keep clear of
const NAVS = [
  { name: 'right', angle: 90, type: 'landscapePrimary', insets: { top: 0, left: 0, bottom: 0, right: BAR }, guard: { l: 0, r: BAR, t: 0, b: 0 } },
  { name: 'left', angle: 270, type: 'landscapeSecondary', insets: { top: 0, left: BAR, bottom: 0, right: 0 }, guard: { l: BAR, r: 0, t: 0, b: 0 } },
  { name: 'right-no-inset', angle: 90, type: 'landscapePrimary', insets: null, guard: { l: 0, r: BAR, t: 0, b: 0 }, one: true },
  // held sideways with the browser still upright (orientation lock): the drive screens turn their UI 90 degrees (html.rot90), the bar is
  // at the phone's bottom (the sheet's right), with an inset (Chrome edge to edge) or without; the status bar on top
  { name: 'locked', portrait: true, angle: 0, type: 'portraitPrimary', insets: { top: 24, left: 0, bottom: BAR, right: 0 }, guard: { l: 0, r: 0, t: 24, b: BAR }, turns: true },
  { name: 'locked-no-inset', portrait: true, angle: 0, type: 'portraitPrimary', insets: null, guard: { l: 0, r: 0, t: 0, b: BAR }, turns: true, one: true },
];
const TURNS = new Set(['rally', 'pop']);     // the screens that turn their UI in a portrait browser held sideways
let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };

for (const game of games) for (const S of SCREENS) for (const N of NAVS) {
  if (N.one && S.w !== 844) continue;       // the inset-less bar: one screen size is enough
  if (N.turns && !TURNS.has(game)) continue;
  const W = N.portrait ? S.h : S.w, H = N.portrait ? S.w : S.h;     // the viewport (CSS px)
  const tag = `${game}/${S.w}x${S.h}/${N.name}`;
  errors.length = 0;
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => { if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: UA, platform: 'Linux armv8l' }, sessionId);
  // the page fills the whole screen, under the bar (edge to edge)
  await call('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: S.dpr, mobile: true, screenWidth: W, screenHeight: H, screenOrientation: { type: N.type, angle: N.angle } }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  let insetsOk = true;
  if (N.insets) await call('Emulation.setSafeAreaInsetsOverride', { insets: N.insets }, sessionId).catch(() => { insetsOk = false; });
  if (N.insets && !insetsOk) { console.log(`  ${tag}: this browser cannot emulate safe-area insets; skipped`); await call('Target.closeTarget', { targetId }); continue; }
  await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/test/settings-view.html?game=${game}` }, sessionId);
  const touch = (type, x, y) => call('Input.dispatchTouchEvent', { type, touchPoints: type === 'touchEnd' ? [] : [{ x, y }] }, sessionId);
  const tap = async (x, y) => { await touch('touchStart', x, y); await sleep(60); await touch('touchEnd'); await sleep(350); };
  const drag = async ([x0, y0], [x1, y1]) => {
    await touch('touchStart', x0, y0);
    for (let i = 1; i <= 8; i++) { await sleep(16); await touch('touchMove', x0 + (x1 - x0) * i / 8, y0 + (y1 - y0) * i / 8); }
    await sleep(16); await touch('touchEnd'); await sleep(250);
  };
  let ready = false;
  for (let i = 0; i < 150 && !ready; i++) { await sleep(200); ready = await ev('!!(globalThis.__set && __set.ready && __set.gear())').catch(() => false); }
  check(ready, `${tag}: the screen is up with a settings gear`);
  if (!ready) { await call('Target.closeTarget', { targetId }); continue; }
  // held sideways: the motion sensors say so (the right edge up: html.rot90). Without a reading the page could not tell it from an upright
  // phone, and the "Turn your phone sideways" prompt (turnprompt.js; web/test/turn-prompt-test.mjs) would cover the screen. The status is
  // kept 'granted': the page's own probe (no real sensor events headless) would turn it to 'unavailable' and bring up the touch-steer card
  if (N.portrait) await ev(`(async () => { const { motion } = await import('/js/sensors.js'); motion.status = 'granted';
    const feed = () => { const now = performance.now(); motion.status = 'granted'; motion.raw.beta = 0; motion.raw.gamma = -90; motion.rawAt = now; motion.acc = [9.8, 0, 0]; motion.accAt = now; };
    feed(); clearInterval(globalThis.__gt); globalThis.__gt = setInterval(feed, 30); })()`);
  // the drive screens open the rules sheet by themselves while motion is undecided: closed first
  await sleep(1200);
  await ev(`document.querySelectorAll('#sheets .sheet-wrap .sheet-x .btn').forEach((b) => b.click())`);
  await sleep(400);
  check(!(await ev('!!__set.sheet()')), `${tag}: no sheet open before the gear`);
  const GEAR = `(() => { const r = __set.gear().getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`;
  // the Rules button of a practice screen (the rules sheet is the same sheet: it must fit and scroll the same way)
  const RULES = `(() => { const b = [...document.querySelectorAll('#screen .btn')].find((x) => /rules|how to play/i.test(x.textContent) && x.getClientRects().length); if (!b) return null; const r = b.getBoundingClientRect(); return [r.x + r.width / 2, r.y + r.height / 2]; })()`;
  const sheetChecks = async (what, opener) => {
    const g = await ev(opener);
    if (!g) { check(false, `${tag} ${what}: no button for the ${what} sheet`); return; }
    await tap(g[0], g[1]);
    const open = await ev('!!__set.sheet()');
    check(open, `${tag} ${what}: a tap on its button opens the ${what} sheet`);
    if (!open) return;
    await sleep(700);         // the sheet's slide-in (its pop overshoot settles)
    const G = N.guard;
    const measure = () => ev(`(() => {
      const w = __set.sheet(), card = w.querySelector('.sheet'), x = w.querySelector('.sheet-x .btn'), body = w.querySelector('.sheet-body');
      const r = (e) => { const b = e.getBoundingClientRect(); return { l: b.left, t: b.top, r: b.right, b: b.bottom }; };
      const br = body.getBoundingClientRect();
      // the controls: buttons, inputs, links, segment buttons (visible ones)
      const ctl = [...body.querySelectorAll('button, input, a, select, .seg')].filter((e) => e.getClientRects().length && getComputedStyle(e).visibility !== 'hidden');
      const last = ctl[ctl.length - 1];
      // the controls fully inside the body's visible box
      const shown = ctl.filter((e) => { const b = e.getBoundingClientRect(); return b.top >= br.top - 1 && b.bottom <= br.bottom + 1 && b.left >= br.left - 1 && b.right <= br.right + 1; }).map(r);
      const xr = x && r(x), xc = xr && document.elementFromPoint((xr.l + xr.r) / 2, (xr.t + xr.b) / 2);
      const gameRoot = document.querySelector('#screen > *');
      return { rot: document.documentElement.classList.contains('rot90') ? 90 : document.documentElement.classList.contains('rot270') ? 270 : 0, vw: innerWidth, vh: innerHeight, sw: document.documentElement.scrollWidth, card: r(card), x: xr, xTop: !!(xc && x.contains(xc)), body: r(body),
        scrollTop: body.scrollTop, over: body.scrollHeight - body.clientHeight, last: last && r(last), lastName: last && (last.textContent || last.getAttribute('aria-label') || last.tagName).trim().slice(0, 40),
        shown, n: ctl.length, pageY: scrollY, rootScroll: gameRoot ? gameRoot.scrollTop + '|' + gameRoot.scrollLeft : '',
        ovf: getComputedStyle(body).overflowY, osb: getComputedStyle(body).overscrollBehaviorY };
    })()`);
    // inside the screen and clear of the bars (screen axes)
    const safe = (b) => b && b.l >= G.l - 1 && b.r <= W - G.r + 1 && b.t >= G.t - 1 && b.b <= H - G.b + 1;
    const onScreen = (b) => b && b.l >= -1 && b.r <= W + 1 && b.t >= -1 && b.b <= H + 1;
    const top = await measure().catch((e) => { console.log(`  ${tag} ${what}: ${e.message.split('\n')[0]}`); return null; });
    check(!!top, `${tag} ${what}: the sheet stays open`);
    if (!top) return;
    if (N.turns) check(top.rot === 90, `${tag} ${what}: the UI is turned (${top.rot})`);
    if (process.env.VERBOSE) console.log(tag, 'top', JSON.stringify({ ...top, shown: top.shown.length }));
    check(onScreen(top.card), `${tag} ${what}: the sheet fits the screen (${JSON.stringify(top.card)})`);
    check(top.sw <= top.vw + 1, `${tag} ${what}: the page is not wider than the screen (${top.sw})`);
    check(top.shown.length > 0 && top.shown.every(safe), `${tag} ${what}: the sheet's controls in view are clear of the navigation bar (${top.shown.length}; ${JSON.stringify(top.shown.filter((b) => !safe(b)).slice(0, 2))})`);
    check(safe(top.x) && top.xTop, `${tag} ${what}: the close button is on the screen, clear of the bar, on top (${JSON.stringify(top.x)} ${top.xTop})`);
    check(top.ovf === 'auto' && top.osb === 'contain', `${tag} ${what}: the body scrolls on its own (overflow ${top.ovf}, overscroll ${top.osb})`);
    if (shots && S.w === 844 && N.name === 'right' && what === 'settings' && (game === 'rally' || game === 'bumper')) {
      const { data } = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
      fs.writeFileSync(path.join(shots, `${what}-${game}-top.png`), Buffer.from(data, 'base64'));
    }
    // finger drags up on the body until it stops moving (the page under it must not move)
    // the drag starts in the body's left padding, clear of the bar (never on a slider), and goes towards the sheet's top: on the screen
    // upwards, or rightwards when the UI is turned 90 degrees (the sheet's top is the phone's right edge)
    const B = top.body;
    const from = top.rot === 90 ? [Math.max(B.l, G.l) + 20, Math.max(B.t, G.t) + 8] : [Math.max(B.l, G.l) + 8, Math.min(B.b, H - G.b) - 20];
    const to = top.rot === 90 ? [Math.min(B.r, W - G.r) - 20, from[1]] : [from[0], Math.max(B.t, G.t) + 20];
    let m = top, prev = -1;
    for (let i = 0; i < 25 && m.scrollTop > prev + 0.5; i++) {
      prev = m.scrollTop;
      await drag(from, to);
      const mm = await measure().catch(async (e) => { console.log(`  ${tag} ${what}: after a drag from ${from} to ${to}: ${e.message.split('\n')[0]} (${await ev('location.href').catch(() => '?')})`); return null; });
      if (!mm) break;
      m = mm;
    }
    if (process.env.VERBOSE) console.log(tag, 'end', JSON.stringify({ ...m, shown: m.shown.length }));
    check(top.over <= 1 || m.scrollTop >= m.over - 2, `${tag} ${what}: a finger drag scrolls the sheet to its end (${Math.round(m.scrollTop)} of ${m.over})`);
    check(m.pageY === top.pageY && m.rootScroll === top.rootScroll, `${tag} ${what}: the page under the sheet does not move (${top.pageY} -> ${m.pageY}, ${top.rootScroll} -> ${m.rootScroll})`);
    check(m.last && m.last.t >= m.body.t - 1 && m.last.b <= m.body.b + 1 && m.last.l >= m.body.l - 1 && m.last.r <= m.body.r + 1 && safe(m.last), `${tag} ${what}: the last control (${m.lastName}) is in view and clear of the bar (${JSON.stringify(m.last)})`);
    check(onScreen(m.card), `${tag} ${what}: scrolled, the sheet still fits the screen`);
    check(m.shown.every(safe), `${tag} ${what}: scrolled, the controls in view are clear of the navigation bar (${JSON.stringify(m.shown.filter((b) => !safe(b)).slice(0, 2))})`);
    check(safe(m.x) && m.xTop, `${tag} ${what}: scrolled, the close button is still on the screen and on top (${JSON.stringify(m.x)})`);
    if (shots && S.w === 844 && N.name === 'right' && what === 'settings' && (game === 'rally' || game === 'bumper')) {
      const { data } = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
      fs.writeFileSync(path.join(shots, `${what}-${game}-bottom.png`), Buffer.from(data, 'base64'));
    }
    if (m.x) { await tap((m.x.l + m.x.r) / 2, (m.x.t + m.x.b) / 2); await sleep(200); check(!(await ev('!!__set.sheet()')), `${tag} ${what}: a tap on the close button closes the sheet`); }
    await sleep(300);
  };
  await sheetChecks('settings', GEAR);
  if (game !== 'lobby') await sheetChecks('rules', RULES);
  check(errors.length === 0, `${tag}: no page errors (${errors.slice(0, 2).join(' | ')})`);
  await call('Target.closeTarget', { targetId });
}
console.log(`settings-sheet: ${passed} passed, ${failed} failed`);
ws.close(); stop();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(failed ? 1 : 0); }, 800);
