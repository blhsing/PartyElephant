// Dev harness: screenshots of the browser TV view (web/play/js/tv/) on synthetic `tv` frames (web/test/tv-view.html, web/test/tv-synth.mjs)
// with headless Chrome or Edge over the DevTools protocol (no library). Needs web/test/models-serve.mjs running.
//   node web/test/tv-shots.mjs [outDir=.local/tv-shots] [base=http://127.0.0.1:47831] [cases...]
//   A case is scene[,key=value...]: scene lobby|pick|practice|countdown|rally|pop|sizzle|glide|trapdoor|bumper|results|ranking|podium;
//   keys: gfx=basic|low|standard|high|ultra, w=, h= (CSS px, default 1600x900), dpr= (default 1), lang=en|zh-TW, n= players, say=1 (sayname=Big_Voice: the host's name, _ for a space, empty: none; sayseat=col), settle= s,
//   admin=1 (signed in as an admin: the Admin button), panel=1 (the graphics panel open), burn=ms (busy work per frame: the fps monitor's step-down, with its toast).
//   e.g.  rally,gfx=high,say=1   lobby,w=844,h=390,dpr=3   ranking,lang=zh-TW
// Prints per case the page's stats (screen, graphics level, fps, the game view's renderer stats) and every page exception; writes results.json.
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';

const out = path.resolve(process.argv[2] || '.local/tv-shots');
const base = process.argv[3] || 'http://127.0.0.1:47831';
const cases = process.argv.slice(4).length ? process.argv.slice(4) : ['lobby', 'pick', 'practice', 'countdown', 'rally,say=1', 'pop', 'sizzle', 'glide', 'results', 'ranking', 'podium'];
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge found (set CHROME)'); process.exit(1); }
fs.mkdirSync(out, { recursive: true });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-tvshots-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--autoplay-policy=no-user-gesture-required', '--window-size=1600,900', 'about:blank'], { stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let ver = null;
for (let i = 0; i < 50 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); proc.kill(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); let errors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') { const d = m.params.exceptionDetails; const s = (d.exception && d.exception.description) || d.text; errors.push(s); console.log('  page exception:', s); }
  else if (m.method === 'Runtime.consoleAPICalled' && (m.params.type === 'error' || m.params.type === 'warning')) { const s = m.params.args.map((a) => a.value ?? a.description).join(' '); if (!/\[models\]|\[pop scenery\]/.test(s)) console.log('  console.' + m.params.type + ':', s.slice(0, 300)); if (m.params.type === 'error') errors.push(s); }
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

const results = {};
for (const c of cases) {
  const [scene, ...kv] = c.split(',');
  const o = Object.fromEntries(kv.map((x) => x.split('=')));
  const W = +(o.w || 1600), H = +(o.h || 900), dpr = +(o.dpr || 1);
  errors = [];
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: W, height: H, deviceScaleFactor: dpr, mobile: !!o.mobile }, sessionId);
  const qs = new URLSearchParams({ scene, ...(o.gfx ? { tvgfx: o.gfx } : {}), ...(o.lang ? { lang: o.lang } : {}), ...(o.n ? { n: o.n } : {}), ...(o.say ? { say: '1' } : {}), ...(o.sayname !== undefined ? { sayname: o.sayname.replace(/_/g, ' ') } : {}), ...(o.sayseat ? { sayseat: o.sayseat } : {}), ...(o.panel ? { panel: '1' } : {}), ...(o.admin ? { admin: '1' } : {}), ...(o.burn ? { burn: o.burn } : {}), settle: o.settle || (['rally', 'pop', 'practice', 'countdown'].includes(scene) ? '9' : scene === 'sizzle' ? '8' : '5') });
  await call('Page.navigate', { url: `${base}/test/tv-view.html?${qs}` }, sessionId);
  let r = null;
  for (let i = 0; i < 120; i++) {
    await sleep(500);
    const v = await call('Runtime.evaluate', { expression: 'JSON.stringify(globalThis.__result || null)', returnByValue: true }, sessionId).catch(() => null);
    r = v && v.result && v.result.value ? JSON.parse(v.result.value) : null;
    if (r && r.ready) break;
  }
  const shot = await call('Page.captureScreenshot', { format: 'jpeg', quality: 88 }, sessionId);
  const file = path.join(out, c.replace(/[,=]/g, '_') + '.jpg');
  fs.writeFileSync(file, Buffer.from(shot.data, 'base64'));
  results[c] = { file, ...(r || {}), errors };
  const st = r && r.stats;
  console.log(c, JSON.stringify({ ready: r && r.ready, screen: st && st.screen, gfx: st && st.gfx, fps: st && st.fps, game: st && st.game && { w: st.game.w, h: st.game.h, drawMs: st.game.drawMs, karts: st.game.karts, pose: st.game.pose, cells: st.game.cells, models: st.game.models && { mode: st.game.models.mode, loaded: st.game.models.loaded } }, levels: r && r.levels, toast: r && r.toast, errors: errors.length }));
  await call('Target.closeTarget', { targetId });
}
fs.writeFileSync(path.join(out, 'results.json'), JSON.stringify(results, null, 1));
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 800);
