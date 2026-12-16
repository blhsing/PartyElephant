// Dev harness: landscape screenshots and frame timing of Bumper Bash's online view (web/test/bumper-view.html: bumperscreen.js + bumper3d.js fed by
// bumper-fake.mjs) with headless Chrome or Edge over the DevTools protocol (no library). Needs web/test/models-serve.mjs running.
//   node web/test/bumper-shots.mjs [outDir=.local/shots/bumper] [base=http://127.0.0.1:47820] [cases...]
//   cases: high standard low light (the graphics levels), spectator-high (the bare view for the browser TV view); flags after '+' go to the page
//   (high+t=40: 40 s in, the ice has shrunk; low+n=24; high+lang=zh-TW). Env: W / H (CSS px, default 844 x 390, a landscape phone), DPR (default 2),
//   THROTTLE (DevTools CPU throttling).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const out = path.resolve(process.argv[2] || '.local/shots/bumper');
const base = process.argv[3] || 'http://127.0.0.1:47820';
const cases = process.argv.slice(4).length ? process.argv.slice(4) : ['high', 'low'];
const W = +process.env.W || 844, H = +process.env.H || 390;
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
fs.mkdirSync(out, { recursive: true });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-bb-shots-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', `--window-size=${W},${H}`, 'about:blank'], { stdio: 'ignore' });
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
  else if (m.method === 'Runtime.consoleAPICalled' && m.params.type !== 'debug') console.log('  console.' + m.params.type + ':', m.params.args.map((a) => a.value ?? a.description).join(' ').slice(0, 300));
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

const results = {};
for (const c of cases) {
  const [name, ...flags] = c.split('+');
  const spectator = name.startsWith('spectator-'), level = spectator ? name.slice(10) : name;
  const mq = level === 'high' ? 'models=full&tex=1024' : level === 'standard' ? 'models=full&tex=512' : level === 'low' ? 'models=low' : level === 'light' ? 'models=light' : '';
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: +(process.env.DPR || 2), mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId).catch(() => {});
  if (+process.env.THROTTLE > 1) await call('Emulation.setCPUThrottlingRate', { rate: +process.env.THROTTLE }, sessionId);
  const extra = flags.map((x) => '&' + (x.includes('=') ? x : x + '=1')).join('');
  await call('Page.navigate', { url: `${base}/test/bumper-view.html?${mq}${spectator ? '&spectator=1' : ''}${extra}` }, sessionId);
  let r = null;
  for (let i = 0; i < 120; i++) {
    await sleep(500);
    const v = await call('Runtime.evaluate', { expression: 'JSON.stringify(globalThis.__result || null)', returnByValue: true }, sessionId).catch(() => null);
    r = v && v.result && v.result.value ? JSON.parse(v.result.value) : null;
    if (r && r.ready) break;
  }
  const shot = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
  const file = path.join(out, `${c.replace(/[+=,]/g, '_')}.png`);
  fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
  results[c] = { file, ...r };
  console.log(c, JSON.stringify({ ready: r && r.ready, timing: r && r.timing, stats: r && r.stats }));
  await call('Target.closeTarget', { targetId });
}
fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(results, null, 1));
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 800);
