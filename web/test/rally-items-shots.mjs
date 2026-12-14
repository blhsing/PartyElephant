// Dev harness: screenshots of Jingle Rally's items on the phone (web/test/rally-items.html: the 3D view or the 2D fallback with the item HUD),
// with headless Chrome or Edge over the DevTools protocol (no library). Serve, then shoot:
//   node web/test/models-serve.mjs                                       (static server on 127.0.0.1:47820)
//   node web/test/rally-items-shots.mjs [outDir=.local/shots/phone-items] [base=http://127.0.0.1:47820] [query=] [size=860x412] [suffix=]
// query: extra page parameters, e.g. "no3d" (2D fallback), "lang=zh-TW", "models=full". Writes <outDir>/<scene><suffix>.png and an index.html.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const out = path.resolve(process.argv[2] || '.local/shots/phone-items');
const base = process.argv[3] || 'http://127.0.0.1:47820';
const extra = process.argv[4] || '';
const [VW, VH] = (process.argv[5] || '860x412').split('x').map(Number);
const suffix = process.argv[6] || '';
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
fs.mkdirSync(out, { recursive: true });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-ritems-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', `--window-size=${VW},${VH}`, 'about:blank'], { stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let ver = null;
for (let i = 0; i < 50 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); proc.kill(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') console.log('  page exception:', m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  else if (m.method === 'Runtime.consoleAPICalled' && m.params.type !== 'debug') console.log('  console.' + m.params.type + ':', m.params.args.map((a) => a.value ?? a.description).join(' '));
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
const evalJs = async (expression, sessionId) => { const r = await call('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }, sessionId); return r.result && r.result.value; };

const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
await call('Emulation.setDeviceMetricsOverride', { width: VW, height: VH, deviceScaleFactor: 1, mobile: true }, sessionId);
await call('Page.navigate', { url: `${base}/test/rally-items.html?w=${VW}&h=${VH}${extra ? '&' + extra : ''}` }, sessionId);
let names = null;
for (let i = 0; i < 120 && !names; i++) { await sleep(500); const v = await evalJs('JSON.stringify(globalThis.__items || null)', sessionId).catch(() => null); const r = v ? JSON.parse(v) : null; if (r && r.ready) names = r.names; }
if (!names) { console.error('the harness did not load'); proc.kill(); process.exit(1); }
await sleep(400);          // fonts and icons
const shot = [];
for (let i = 0; i < names.length; i++) {
  const r = await evalJs(`__show(${i}).then((x) => JSON.stringify(x))`, sessionId);
  await sleep(80);
  const png = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
  const file = path.join(out, `${names[i]}${suffix}.png`);
  fs.writeFileSync(file, Buffer.from(png.data, 'base64'));
  shot.push(names[i] + suffix);
  console.log(names[i] + suffix, r);
}
const all = fs.readdirSync(out).filter((f) => f.endsWith('.png')).map((f) => f.slice(0, -4)).sort();
fs.writeFileSync(path.join(out, 'index.html'), '<!doctype html><meta charset="utf-8"><style>body{background:#111;color:#eee;font:13px sans-serif} figure{display:inline-block;margin:4px} img{width:430px}</style>'
  + all.map((n) => `<figure><img src="${n}.png"><figcaption>${n}</figcaption></figure>`).join(''));
console.log(`${shot.length} shots in ${out}`);
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 800);
