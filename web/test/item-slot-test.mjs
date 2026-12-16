// A finger tap on the item slots of the kart drive screens (web/test/rules-view.html: popscreen.js / rallyscreen.js in the practice
// phase), in headless Chrome or Edge with a touch phone held sideways (DevTools protocol, no library; starts its own
// web/test/models-serve.mjs). For Jingle Rally and Jingle Pop, as an Android phone in landscape (both ways) and as phones whose browser
// stays upright (orientation lock: the UI is turned 90 / -90 degrees from the motion sensors, html.rot90 / rot270):
//   - the slot is the element under the finger (nothing above it eats the touch);
//   - a tap on slot 1 sets the C bit, a tap on slot 2 the E bit in 3+ of the input samples the screen hands the input loop
//     (ctl.sample().b, read once per frame by app.js inputLoop): the server reads the press edge between two of its ticks;
//   - the same when a long frame (200 ms: a phone busy drawing the 3D view) follows the tap: the press is kept until it was sampled;
//   - the same with a thumb held on the gas (multi-touch).
// (Jingle Pop's slot 1 sends C only while it holds a ready item, popdrive.js slotButtons: with no server here its bit is not checked.)
//   node web/test/item-slot-test.mjs [games...]        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const games = process.argv.slice(2).length ? process.argv.slice(2) : ['rally', 'pop'];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('item-slot: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 47900 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-slot-'));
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

const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const PHONES = {
  landscape: { w: 740, h: 360, angle: 90, type: 'landscapePrimary' },
  landscape270: { w: 740, h: 360, angle: 270, type: 'landscapeSecondary' },
  // held sideways with the browser still upright (orientation lock): the UI turns 90 / -90 degrees (html.rot90 / rot270) from gravity
  locked90: { w: 360, h: 740, angle: 0, type: 'portraitPrimary', force: 90 },
  locked270: { w: 360, h: 740, angle: 0, type: 'portraitPrimary', force: -90 },
};
let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };
const BTN = { A: 1, C: 4, E: 16 };

for (const game of games) for (const [phone, P] of Object.entries(PHONES)) {
  const tag = `${game}/${phone}`;
  errors.length = 0;
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => { if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: ANDROID, platform: 'Linux armv8l' }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: P.w, height: P.h, deviceScaleFactor: 2.625, mobile: true, screenOrientation: { type: P.type, angle: P.angle } }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/test/rules-view.html?game=${game}` }, sessionId);
  let ready = false;
  for (let i = 0; i < 60 && !ready; i++) { await sleep(200); ready = await ev('!!(globalThis.__rules && __rules.ready && document.querySelector(".dr-slot"))').catch(() => false); }
  check(ready, `${tag}: the drive screen is up`);
  if (!ready) { await call('Target.closeTarget', { targetId }); continue; }
  // close the rules sheet (it opens by itself on a fresh phone)
  await ev('(() => { const x = __rules.sheet() && __rules.sheet().querySelector(".sheet-x .btn"); if (x) x.click(); })()');
  await sleep(600);
  // the input samples the screen hands the input loop (app.js inputLoop: ctl.sample() once per frame), here every 16 ms
  await ev(`(() => { const ctl = __rules.screen.ctl; globalThis.__bits = []; clearInterval(globalThis.__bt); globalThis.__bt = setInterval(() => { try { __bits.push(ctl.sample().b | 0); } catch (e) { __bits.push(-1); } }, 16); })()`);
  // a phone with motion sensors (as the user's Android): gravity along the device x axis held sideways (+x: the UI turns 90, -x: -90)
  if (P.force) {
    await ev(`(async () => { const { motion } = await import('/js/sensors.js'); motion.status = 'granted'; const g = ${P.force > 0 ? 9.8 : -9.8};
      clearInterval(globalThis.__gt); globalThis.__gt = setInterval(() => { motion.acc = [g, 0, 0]; motion.accAt = performance.now(); }, 30); })()`);
    await sleep(1200);
    const rot = await ev('document.documentElement.className');
    // (the emulated gravity does not always turn a UI already turned the other way: then this phone runs as the 90 degree one)
    if (!rot.includes(P.force === 90 ? 'rot90' : 'rot270')) console.log(`note  ${tag}: the UI stayed ${rot.match(/rot\d+/)} (emulated sensors)`);
    check(/rot(90|270)/.test(rot), `${tag}: the UI is turned (${rot})`);
  }
  const touch = (type, pts) => call('Input.dispatchTouchEvent', { type, touchPoints: pts }, sessionId);
  const samplesWith = async (bit) => { const bits = await ev('__bits.slice()'); return { n: bits.filter((b) => b > 0 && (b & bit)).length, seen: [...new Set(bits)].join(',') }; };
  for (const n of [0, 1]) {
    const bit = n ? BTN.E : BTN.C;
    const at = await ev(`(() => { const s = document.querySelectorAll('.dr-slot')[${n}]; const r = s.getBoundingClientRect(); const x = r.left + r.width / 2, y = r.top + r.height / 2; const e = document.elementFromPoint(x, y); return { x, y, top: e ? (e.closest('.dr-slot') === s ? 'slot' : (e.id || e.className || e.tagName)) : null }; })()`);
    check(at.top === 'slot', `${tag}: slot ${n + 1} is the element under the finger (${at.top} at ${at.x.toFixed(0)},${at.y.toFixed(0)})`);
    if (game === 'pop' && n === 0) continue;
    // a quick tap
    await ev('__bits.length = 0');
    await touch('touchStart', [{ x: at.x, y: at.y, id: 1 }]); await sleep(50); await touch('touchEnd', []);
    await sleep(300);
    let r = await samplesWith(bit);
    check(r.n >= 3, `${tag}: a tap on slot ${n + 1} goes out in 3+ input samples (${r.n}; bits ${r.seen})`);
    // a quick tap with a long frame right after it (a phone busy drawing): the press must not run out before an input sample reads it
    await ev(`(() => { const s = document.querySelectorAll('.dr-slot')[${n}]; if (!s.__jank) { s.__jank = true; s.addEventListener('touchstart', () => { if (!globalThis.__jank) return; const t = performance.now(); while (performance.now() - t < globalThis.__jank); }); } globalThis.__jank = 200; __bits.length = 0; })()`);
    await Promise.all([touch('touchStart', [{ x: at.x, y: at.y, id: 4 }]), touch('touchEnd', [])]);
    await sleep(300);
    await ev('globalThis.__jank = 0');
    r = await samplesWith(bit);
    check(r.n >= 3, `${tag}: a tap on slot ${n + 1} followed by a 200 ms frame still goes out in 3+ input samples (${r.n}; bits ${r.seen})`);
    // a tap while a thumb holds the gas (right half, low)
    const gas = await ev(`(() => { const z = document.querySelector('.ra-zone.right'); const r = z.getBoundingClientRect(); return { x: r.left + r.width / 2, y: r.top + r.height * 0.75 }; })()`);
    await touch('touchStart', [{ x: gas.x, y: gas.y, id: 2 }]); await sleep(80);
    await ev('__bits.length = 0');
    await touch('touchStart', [{ x: gas.x, y: gas.y, id: 2 }, { x: at.x, y: at.y, id: 3 }]); await sleep(50);
    await touch('touchEnd', [{ x: gas.x, y: gas.y, id: 2 }]); await sleep(200);
    await touch('touchEnd', []); await sleep(100);
    r = await samplesWith(bit);
    check(r.n >= 3, `${tag}: a tap on slot ${n + 1} with a thumb on the gas goes out in 3+ input samples (${r.n}; bits ${r.seen})`);
  }
  check(errors.length === 0, `${tag}: no page errors (${errors.slice(0, 2).join(' | ')})`);
  await call('Target.closeTarget', { targetId });
}
console.log(`item-slot: ${passed} passed, ${failed} failed`);
ws.close(); stop();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(failed ? 1 : 0); }, 800);
