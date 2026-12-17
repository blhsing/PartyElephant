// Phone pictures of the AI gift price (web/test/price-view.html: the white elephant gallery with a 3-item estimate, a single item, one
// still pricing and one with unpriced items; and the first gift's viewer with its receipt), in headless Chrome or Edge as a phone
// (DevTools protocol, no library; starts its own web/test/models-serve.mjs). Also checks that the tickets stay inside their tiles.
//   node web/test/price-shots.mjs [outDir] [--lang=en|zh-TW]   (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = process.argv.slice(2);
const out = path.resolve(args.find((a) => !a.startsWith('--')) || path.join(os.tmpdir(), 'pe-price-shots'));
const langs = (args.find((a) => a.startsWith('--lang='))?.slice(7) || 'zh-TW,en').split(',');
fs.mkdirSync(out, { recursive: true });
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('price-shots: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 47900 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-price-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--disable-gpu', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
for (let i = 0; i < 50; i++) { try { if ((await fetch(`http://127.0.0.1:${srvPort}/test/price-view.html`)).ok) break; } catch { /* starting */ } await sleep(100); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); const errors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };
for (const lang of langs) for (const viewer of [false, true]) {
  const tag = `${lang}${viewer ? '-viewer' : ''}`;
  errors.length = 0;
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => r.result.value);
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36' }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true }, sessionId);
  await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/test/price-view.html?lang=${lang}${viewer ? '&viewer=1' : ''}` }, sessionId);
  let ready = false;
  for (let i = 0; i < 60 && !ready; i++) { await sleep(200); ready = await ev('!!(globalThis.__price && __price.ready)').catch(() => false); }
  check(ready, `${tag}: page ready`);
  if (!viewer) {
    await ev(`document.querySelector('.gifts')?.scrollIntoView({ block: 'start' })`);
    await sleep(400);
    const fit = await ev(`[...document.querySelectorAll('.gift')].map((g) => { const t = g.querySelector('.price-tag'); if (!t) return null; const a = g.getBoundingClientRect(), b = t.getBoundingClientRect(); return { inside: b.left >= a.left && b.right <= a.right + 8 && b.bottom <= a.bottom, text: t.textContent, pending: t.classList.contains('pending') }; })`);
    check(fit.filter(Boolean).length === 4, `${tag}: four tickets (${JSON.stringify(fit)})`);
    check(fit.every((f) => !f || f.inside), `${tag}: tickets inside their tiles (${JSON.stringify(fit)})`);
    check(fit.some((f) => f && f.pending), `${tag}: one pricing shimmer`);
  } else {
    const rows = await ev(`document.querySelectorAll('.price-receipt .pr-row').length`);
    check(rows === 4, `${tag}: receipt rows ${rows}`);
  }
  check(errors.length === 0, `${tag}: no page errors (${errors.join(' | ')})`);
  const shot = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
  const file = path.join(out, `phone-price-${tag}.png`);
  fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
  console.log('wrote', file);
  await call('Target.closeTarget', { targetId });
}
stop();
console.log(`price-shots: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
