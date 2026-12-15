// Exports the TV's Blender-rendered boost sheet (game/assets/minigames/fx/boost_fx.png, assets-src/fx/fx_boost.py: 8 x 8 cells of 256 px) for the
// phone: rows 0-1 FLAME (16 life frames), 2 BURST (8), 3 STREAK (cells 0-3) and CHEVRON (4-7), 5 STEAM (8), at 128 px a cell -> web/play/img/
// rally_boost_fx.webp (1024 x 640). The glowing cells keep their temperature (R) as grey, the steam its density; alpha as is. Each 2 x 2 block
// is averaged with the temperature weighted by alpha (no dark fringes). Uses headless Chrome or Edge (canvas WebP encoder), no libraries.
//   node web/play/_tools/export_boost_fx.mjs [quality=0.9]
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..', '..');
const src = path.join(repo, 'game', 'assets', 'minigames', 'fx', 'boost_fx.png');
const out = path.join(repo, 'web', 'play', 'img', 'rally_boost_fx.webp');
const quality = Number(process.argv[2]) || 0.9;
const exe = process.env.CHROME || ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'].find((b) => fs.existsSync(b));
if (!exe) { console.error('no Chrome / Edge (set CHROME)'); process.exit(1); }
const port = 9800 + Math.floor(Math.random() * 150);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-bfx-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', 'about:blank'], { stdio: 'ignore' });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
let ver = null;
for (let i = 0; i < 50 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
ws.addEventListener('message', (ev) => { const m = JSON.parse(ev.data); if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); } });
const call = (method, params = {}, sessionId) => new Promise((res) => { const i = ++id; pend.set(i, res); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
const { result: { targetId } } = await call('Target.createTarget', { url: 'about:blank' });
const { result: { sessionId } } = await call('Target.attachToTarget', { targetId, flatten: true });
const dataUrl = 'data:image/png;base64,' + fs.readFileSync(src).toString('base64');
const code = `(async () => {
  const img = new Image(); img.src = ${JSON.stringify(dataUrl)}; await img.decode();
  const S = 256, D = 128, rows = [0, 1, 2, 3, 5];
  const a = document.createElement('canvas'); a.width = img.width; a.height = img.height;
  const ax = a.getContext('2d', { willReadFrequently: true, colorSpace: 'srgb' }); ax.drawImage(img, 0, 0);
  const sd = ax.getImageData(0, 0, a.width, a.height).data, W = a.width;
  const b = document.createElement('canvas'); b.width = 8 * D; b.height = rows.length * D;
  const bx = b.getContext('2d'); const od = bx.createImageData(b.width, b.height), o = od.data;
  rows.forEach((row, ri) => {
    for (let y = 0; y < D; y++) for (let x = 0; x < b.width; x++) {
      let ra = 0, aa = 0;
      for (let j = 0; j < 2; j++) for (let i = 0; i < 2; i++) { const k = ((row * S + y * 2 + j) * W + x * 2 + i) * 4; ra += sd[k] * sd[k + 3]; aa += sd[k + 3]; }
      const k = ((ri * D + y) * b.width + x) * 4, g = aa > 0 ? Math.round(ra / aa) : 0;
      o[k] = o[k + 1] = o[k + 2] = g; o[k + 3] = Math.round(aa / 4);
    }
  });
  bx.putImageData(od, 0, 0);
  return b.toDataURL('image/webp', ${quality});
})()`;
const r = await call('Runtime.evaluate', { expression: code, awaitPromise: true, returnByValue: true }, sessionId);
const url = r.result && r.result.result && r.result.result.value;
if (!url || !url.startsWith('data:image/webp')) { console.error('export failed', JSON.stringify(r).slice(0, 400)); proc.kill(); process.exit(1); }
fs.writeFileSync(out, Buffer.from(url.slice(url.indexOf(',') + 1), 'base64'));
console.log(`${out}: ${fs.statSync(out).size} bytes`);
ws.close(); proc.kill();
setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } process.exit(0); }, 500);
