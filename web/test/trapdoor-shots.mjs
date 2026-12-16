// Dev harness: landscape screenshots of the phone's Trapdoor Twirl view (web/test/trapdoor-view.html, the fake stream) at the graphics
// levels, with headless Chrome or Edge over the DevTools protocol (no library). Serve first:
//   node web/test/models-serve.mjs 47877
//   node web/test/trapdoor-shots.mjs [outDir=.local/trapdoor-shots] [base=http://127.0.0.1:47877] [levels=high,low] [size=844x390] [dpr=2] [filter=regex]
// Shots per level: sweep (16 players), count (the stop showing, 2 s left), drop (the doors open, players falling), traps3 (three quarters:
// the glowing safe quarter), crowd36 (36 players), end (the winners), screen (the real routed screen with the rules sheet, no stream). Writes <outDir>/<level>_<shot>.png and index.html.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const out = path.resolve(process.argv[2] || '.local/trapdoor-shots');
const base = process.argv[3] || 'http://127.0.0.1:47877';
const levels = (process.argv[4] || 'high,low').split(',');
const [VW, VH] = (process.argv[5] || '844x390').split('x').map(Number);
const dpr = +(process.argv[6] || 2);
const filter = process.argv[7] ? new RegExp(process.argv[7]) : null;
const SHOTS = [
  ['sweep', 'n=16&seek=sweep&after=100&hold=1600'],
  ['count', 'n=16&seek=count&after=170&hold=1200'],
  ['drop', 'n=16&seek=drop&after=8&hold=1000'],
  ['traps3', 'n=12&traps=3&seek=count&after=200&hold=1100'],
  ['crowd36', 'n=36&seek=sweep&after=60&hold=1400'],
  ['end', 'n=8&end=1&seek=drop&after=89&hold=2600'],
  ['screen', '@/test/rules-view.html?game=trapdoor&land3d=1'],
];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
fs.mkdirSync(out, { recursive: true });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-td-'));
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
  else if (m.method === 'Runtime.consoleAPICalled' && /warn|error/.test(m.params.type)) console.log('  console.' + m.params.type + ':', m.params.args.map((a) => a.value ?? a.description).join(' '));
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
const evalJs = async (expression, sessionId) => { const r = await call('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true }, sessionId); return r.result && r.result.value; };

const done = [];
for (const level of levels) {
  for (const [name, qs] of SHOTS) {
    const tag = `${level}_${name}`;
    if (filter && !filter.test(tag)) continue;
    const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
    await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
    await call('Emulation.setDeviceMetricsOverride', { width: VW, height: VH, deviceScaleFactor: dpr, mobile: true }, sessionId);
    await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
    if (qs.startsWith('@')) {
      // the real screen (screens-game.js routing, trapdoorscreen.js) with the rules sheet up, as in practice: no stream
      await call('Page.navigate', { url: base + qs.slice(1) }, sessionId);
      await sleep(5000);
      fs.writeFileSync(path.join(out, tag + '.png'), Buffer.from((await call('Page.captureScreenshot', { format: 'png' }, sessionId)).data, 'base64'));
      console.log(tag, await evalJs('document.querySelector(".td-screen") ? "landscape screen" : "no landscape screen"', sessionId));
      done.push(tag);
      await call('Target.closeTarget', { targetId });
      continue;
    }
    const hold = +(/hold=(\d+)/.exec(qs) || [0, 1500])[1];
    // the stream starts once the page has loaded; hold counts from then, so wait for the assets first, then for the held moment
    await call('Page.navigate', { url: `${base}/test/trapdoor-view.html?level=${level}&${qs.replace(/hold=\d+/, 'hold=999999')}` }, sessionId);
    let ok = false;
    for (let i = 0; i < 160 && !ok; i++) { await sleep(250); ok = await evalJs('!!(globalThis.__td && __td.ready())', sessionId).catch(() => false); }
    if (!ok) console.log('  (not everything loaded)', await evalJs('globalThis.__td ? JSON.stringify(__td.view.probe()) : "no harness"', sessionId).catch(() => '?'));
    // restart the scenario now that everything is on the GPU, and hold it at the moment wanted
    await evalJs(`location.href = location.href.replace(/hold=\\d+/, 'hold=${hold}'); 1`, sessionId);
    ok = false;
    for (let i = 0; i < 160 && !ok; i++) { await sleep(250); ok = await evalJs('!!(globalThis.__td && __td.ready())', sessionId).catch(() => false); }
    await sleep(hold + 900);
    const png = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
    const file = path.join(out, tag + '.png');
    fs.writeFileSync(file, Buffer.from(png.data, 'base64'));
    const st = await evalJs('JSON.stringify(__td.view.probe())', sessionId).catch(() => '?');
    console.log(tag, st);
    done.push(tag);
    await call('Target.closeTarget', { targetId });
  }
}
fs.writeFileSync(path.join(out, 'index.html'), '<!doctype html><meta charset="utf-8"><style>body{background:#111;color:#eee;font:13px sans-serif} figure{display:inline-block;margin:4px} img{width:640px}</style>'
  + done.map((n) => `<figure><img src="${n}.png"><figcaption>${n}</figcaption></figure>`).join(''));
console.log(`${done.length} shots in ${out}`);
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 800);
