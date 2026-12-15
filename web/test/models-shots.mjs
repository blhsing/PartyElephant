// Dev harness: screenshots and frame timing of the phone's 3D views in full and light model mode (web/test/models-view.html) with headless
// Chrome or Edge over the DevTools protocol (no library). Needs web/test/models-serve.mjs running.
//   node web/test/models-shots.mjs [outDir=.local/shots] [base=http://127.0.0.1:47820] [cases...]   cases: rally-full rally-light pop-full pop-light (rally-auto / pop-auto: auto-detect, then the join-time benchmark;
//   rally-high / pop-high: full with the 1024 px tier; rally-standard / pop-standard: full, 512 px; rally-low / pop-low: the Low level (untextured LODs,
//   lite shader, pixel ratio 1.5); rally-light / pop-light: the procedural meshes (the manual Basic choice). The avatars drive on every level but light.)
//   A case may carry models-view.html flags after '+': rally-low+close (two rivals close up, turned to the camera); a flag with '=' keeps its value (pop-full+at=31,8,0).
//   Env: THROTTLE=4 slows the page's CPU fourfold (DevTools CPU throttling, ~ a mid-range phone's JS); DPR=2.625 sets the device pixel ratio (default 2).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const out = path.resolve(process.argv[2] || '.local/shots');
const base = process.argv[3] || 'http://127.0.0.1:47820';
const cases = process.argv.slice(4).length ? process.argv.slice(4) : ['rally-full', 'rally-light', 'pop-full', 'pop-light'];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
fs.mkdirSync(out, { recursive: true });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-shots-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--window-size=412,860', 'about:blank'], { stdio: 'ignore' });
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

const results = {};
for (const c of cases) {
  const [name, ...flags] = c.split('+');               // rally-low+close: extra models-view.html flags (?close=1)
  const [game, models] = name.split('-');
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: 412, height: 860, deviceScaleFactor: +(process.env.DPR || 2), mobile: true }, sessionId);
  if (+process.env.THROTTLE > 1) await call('Emulation.setCPUThrottlingRate', { rate: +process.env.THROTTLE }, sessionId);
  const mq = models === 'high' ? 'full&tex=1024' : models === 'standard' ? 'full&tex=512' : models;
  await call('Page.navigate', { url: `${base}/test/models-view.html?game=${game}&models=${mq}&nohud${flags.map((x) => '&' + (x.includes('=') ? x : x + '=1')).join('')}` }, sessionId);
  let r = null;
  for (let i = 0; i < 240; i++) {
    await sleep(500);
    const v = await call('Runtime.evaluate', { expression: 'JSON.stringify(globalThis.__result || null)', returnByValue: true }, sessionId).catch(() => null);
    r = v && v.result && v.result.value ? JSON.parse(v.result.value) : null;
    if (r && r.ready) break;
  }
  const shot = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
  const file = path.join(out, `${c.replace(/\+/g, '_')}.png`);
  fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
  const gpu = await call('Runtime.evaluate', { expression: "(() => { const g = document.createElement('canvas').getContext('webgl2'); const d = g && g.getExtension('WEBGL_debug_renderer_info'); return d ? g.getParameter(d.UNMASKED_RENDERER_WEBGL) : ''; })()", returnByValue: true }, sessionId);
  if (models === 'auto') { // the join-time probe: benchmark, stored decision, texture size
    const p = await call('Runtime.evaluate', { expression: "import('/js/gpucaps.js').then((m) => m.probeModels(true)).then((d) => JSON.stringify(d))", awaitPromise: true, returnByValue: true }, sessionId);
    r = { ...r, probe: JSON.parse(p.result.value) };
    console.log('  probe:', p.result.value);
  }
  results[c] = { file, gpu: gpu.result.value, ...r };
  const st = r && r.stats;
  console.log(c, JSON.stringify({ ready: r && r.ready, mode: r && r.mode, timing: r && r.timing, draws: st && st.draws, tris: st && st.tris, scenery: st && st.scenery, payload: r && r.payload && r.payload.kb, models: st && st.models, decision: r && r.decision }));
  await call('Target.closeTarget', { targetId });
}
fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(results, null, 1));
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 800);
