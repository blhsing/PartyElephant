// Jingle Rally's item boxes on a phone in the ONLINE game, against the REAL online service (src/PartyElephant.Online, run here as
// web/test/online-real-test.mjs does) over a link like Azure's: about 75 ms round trip, and the instance stalling for 200-860 ms every
// few seconds (nothing in or out meanwhile, then a burst). User report: "gift boxes don't disappear after my kart touches them in rally
// online". The server takes a box when a kart touches it and puts it back after 1 s (JingleRally.BoxRespawnTicks); the phone drew only
// the server's word (view `ib`), a round trip after the shown kart had driven through, and a stall could swallow most of that second:
// the box stayed in place. Now the phone takes it the moment the shown kart touches it (rallyboxes.js BoxPredict) and keeps it gone until
// the server has shown it down and up again.
// The phone drives Rally's practice (the 2D view: a fast page) with an autopilot that aims at the boxes ahead, and every frame records:
//   - each touch of a box that was up (the footprint test of the sim), and how long until the box is gone as drawn now (predicted) and as
//     the server's `ib` alone drew it (the old page);
//   - the server's confirmation (its `ib` shows the box down) and the item slot filling (the server counted the pickup);
// Checks: the touched boxes go within a frame; every item the server hands out comes with its box gone; a take the server never
// confirms comes back (no box hidden for good); the old page's delays are reported for comparison.
//   node web/test/online-boxes-test.mjs [out]      (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path, DOTNET=path)
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import net from 'node:net';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const out = path.resolve(process.argv[2] || path.join(repo, '.local', 'shots', 'online-boxes'));
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('online-boxes: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const dotnet = process.env.DOTNET || (fs.existsSync('C:/Program Files/dotnet/dotnet.exe') ? 'C:/Program Files/dotnet/dotnet.exe' : 'dotnet');
fs.mkdirSync(out, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const freePort = () => new Promise((res) => { const s = net.createServer(); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const t0 = Date.now();
const log = (...a) => { if (process.env.VERBOSE) console.log(((Date.now() - t0) / 1000).toFixed(1).padStart(6), ...a); };

// ---------------------------------------------------------------- the service: Rally only, a long practice, a bot fills up
const proj = path.join(repo, 'src', 'PartyElephant.Online', 'PartyElephant.Online.csproj');
const b = spawnSync(dotnet, ['build', proj, '-c', 'Debug', '--nologo', '-v', 'q'], { encoding: 'utf8' });
if (b.error) { console.log('online-boxes: SKIPPED (no dotnet: ' + b.error.message + ')'); process.exit(0); }
if (b.status !== 0) { console.log('online-boxes: FAIL build\n' + (b.stdout || '').slice(-2000)); process.exit(1); }
const bin = path.join(repo, 'src', 'PartyElephant.Online', 'bin', 'Debug', 'net10.0', process.platform === 'win32' ? 'PartyElephant.Online.exe' : 'PartyElephant.Online');
const data = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-online-boxes-'));
fs.writeFileSync(path.join(data, 'online-settings.json'), JSON.stringify({ minPlayers: 2, practiceCapSeconds: 120, podiumSeconds: 12, idleGraceSeconds: 15, minigames: ['rally'], rallyLaps: 3, voiceEnabled: false }));
const svcPort = await freePort();
const svcLog = fs.createWriteStream(path.join(out, 'service.log'));
const svc = spawn(bin, [
  `--Online:DataDir=${data}`, `--Online:Url=http://127.0.0.1:${svcPort}`,
  `--Online:ModelsRoot=${path.join(repo, 'game', 'assets', 'minigames')}`, '--Online:Fresh=true', '--Internet:FrontUrl=',
  '--Online:DevAccounts:902216=pw|Ben Test',
], { cwd: path.dirname(bin), env: { ...process.env, DOTNET_ENVIRONMENT: 'Development', ASPNETCORE_ENVIRONMENT: 'Development' }, stdio: ['ignore', 'pipe', 'pipe'] });
svc.stdout.pipe(svcLog); svc.stderr.pipe(svcLog);
const base = `http://127.0.0.1:${svcPort}/PartyElephant/`;
let up = false;
for (let i = 0; i < 150 && !up; i++) { await sleep(200); try { up = (await fetch(base + 'api/online/health')).ok; } catch { /* starting */ } }
if (!up) { console.log('online-boxes: FAIL the service did not start (see ' + path.join(out, 'service.log') + ')'); svc.kill(); process.exit(1); }

// ---------------------------------------------------------------- the browser
const cdpPort = await freePort();
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-online-boxes-prof-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${cdpPort}`, `--user-data-dir=${prof}`, '--no-first-run', '--use-angle=swiftshader', '--enable-unsafe-swiftshader',
  '--disable-background-timer-throttling', '--disable-renderer-backgrounding', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { svc.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${cdpPort}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); const pageErrors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') pageErrors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
let failed = 0, passed = 0;
const check = (ok, what, got) => { if (ok) { passed++; console.log('ok    ' + what); } else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got).slice(0, 800) : '')); } return ok; };

// The link: every message each way waits half the round trip, and the service "stalls" now and then (200-860 ms, every 4-7 s): nothing
// goes in or out meanwhile, then everything held comes in one burst, in order (WebSocket wrapped before the page's own scripts run).
const LINK = `(() => {
  const HALF = 37, fz = window.__fz = { until: 0, n: 0, ms: [] };
  (function next() { setTimeout(() => { const ms = 200 + Math.random() * 660; fz.until = performance.now() + ms; fz.n++; fz.ms.push(Math.round(ms)); next(); }, 4000 + Math.random() * 3000); })();
  const WS = window.WebSocket;
  class LinkWS extends WS {
    constructor(...a) {
      super(...a); this._q = []; this._h = null; this._t = 0;
      WS.prototype.addEventListener.call(this, 'message', (ev) => { this._q.push([Math.max(performance.now(), fz.until) + HALF, ev.data]); this._pump(); });
    }
    _pump() {
      if (this._t) return;
      const go = () => {
        this._t = 0;
        const now = performance.now();
        while (this._q.length && this._q[0][0] <= now && now >= fz.until) { const d = this._q.shift()[1]; if (this._h) try { this._h({ data: d, target: this }); } catch (e) { setTimeout(() => { throw e; }); } }
        if (this._q.length) this._t = setTimeout(go, Math.max(1, Math.max(this._q[0][0], fz.until) - now));
      };
      go();
    }
    set onmessage(f) { this._h = f; } get onmessage() { return this._h; }
    send(d) { const wait = Math.max(performance.now(), fz.until) + HALF - performance.now(); setTimeout(() => { try { if (this.readyState === 1) WS.prototype.send.call(this, d); } catch { } }, wait); }
  }
  window.WebSocket = LinkWS;
})();`;

const PHONE_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
await call('Page.addScriptToEvaluateOnNewDocument', { source: LINK }, sessionId);
await call('Emulation.setUserAgentOverride', { userAgent: PHONE_UA }, sessionId);
await call('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true }, sessionId);
await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
await call('Page.navigate', { url: base + '?no3d' }, sessionId);
const ev = async (expr) => { const r = await call('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true }, sessionId); if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; };
const wait = async (expr, ms = 8000) => { const s = Date.now(); while (Date.now() - s < ms) { try { if (await ev(expr)) return true; } catch { /* loading */ } await sleep(150); } return false; };
const SCREEN = "(document.getElementById('screen') && document.getElementById('screen').dataset.screen)";
const game = () => ev(`import(new URL('js/store.js', location.href).href).then(({ S }) => ({ id: S.st && S.st.minigame && S.st.minigame.id, phase: S.phase }))`);
const admin = (what) => ev(`fetch('api/online/admin/${what}', { method: 'POST', headers: { 'X-PE': '1' }, credentials: 'same-origin' }).then((r) => r.status)`);

try {
  check(await wait(`${SCREEN} === 'signin'`, 15000), 'phone: the sign-in screen');
  await ev(`(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = '902216'; f.querySelector('#ol-password').value = 'pw'; f.requestSubmit(); return true; })()`);
  check(await wait(`${SCREEN} === 'join'`, 15000), 'the join screen');
  await ev("(() => { document.querySelector('.av-cell:not(.taken)').click(); return true; })()");
  await sleep(300);
  await ev("(() => { const b = [...document.querySelectorAll('.screen.join .btn.green, .screen.join button.green')].pop(); b.click(); return true; })()");
  // the kart pick, then the practice (the admin skips the pick's wait)
  let inPractice = false;
  for (let i = 0; i < 60 && !inPractice; i++) {
    const g = await game().catch(() => ({}));
    if (g.id === 'rally' && g.phase === 'practice' && await ev(`${SCREEN} === 'play'`)) inPractice = true;
    else { if (g.phase === 'pick') await admin('skip'); await sleep(1000); }
  }
  check(inPractice, 'Jingle Rally practice on the phone', await game().catch(() => null));
  if (!inPractice) throw new Error('no practice');
  await call('Emulation.setDeviceMetricsOverride', { width: 844, height: 390, deviceScaleFactor: 2, mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } }, sessionId);
  await ev("(() => { const x = document.querySelector('.sheet:not(.settings) .sheet-x button, .sheet:not(.settings) .sheet-x label'); if (x) x.click(); return true; })()");
  check(await wait('!!(window.__peRally && window.__peRally.st.predictor && window.__peRally.st.predictor.have && window.__peRally.st.boxSpots)', 30000), 'practice: the prediction and the boxes are up');

  // the autopilot (a phone with motion sensors, so the wheel is read: patched to aim at the next box ahead) with the gas held, and the
  // per-frame record of touches, the boxes as drawn now and by the server's word alone, and the item slots
  await ev(`(async () => {
    const R = window.__peRally, st = R.st;
    const { motion } = await import(new URL('js/sensors.js', location.href).href);
    const { kartTouchesBox, boxDown } = await import(new URL('js/rallyboxes.js', location.href).href);
    const { wrapAngle } = await import(new URL('js/rallytrack.js', location.href).href);
    motion.status = 'granted';
    setInterval(() => { const n = performance.now(); motion.raw.beta = 0; motion.raw.gamma = -90; motion.rawAt = n; motion.acc = [9.8, 0, 0]; motion.accAt = n; }, 30);
    dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowUp' }));
    R.steering.read = () => {
      const pr = st.predictor; if (!pr || !pr.have || !st.boxSpots) return 0;
      const k = pr.kart, m = st.model, tp = m.project(k.x, k.z, -1, k.y), sp = Math.hypot(k.vx, k.vz);
      // the nearest box 6-70 m ahead along the road that is up (else the centre line)
      let aim = null, bestDs = 1e9;
      for (const b of st.boxSpots) {
        if (st.boxes.down(b.i)) continue;
        const bp = m.project(b.x, b.z, -1, b.y); let ds = bp.s - tp.s; if (ds < -m.length / 2) ds += m.length;
        if (ds > 6 && ds < 70 && ds < bestDs && Math.abs(b.y - k.y) < 3) { bestDs = ds; aim = b; }
      }
      const p = aim || m.positionAt(tp.s + Math.max(8, 6 + sp * 0.4), 0);
      let err = wrapAngle(Math.atan2(p.x - k.x, -(p.z - k.z)) - k.psi);
      if (Math.abs(err) > 1) { const q = m.positionAt(tp.s + 26, 0); err = wrapAngle(Math.atan2(q.x - k.x, -(q.z - k.z)) - k.psi); }
      return Math.max(-1, Math.min(1, err * 2.4));
    };
    const rec = window.__boxRec = { touches: [], picks: [], frames: 0 };
    let lastTouching = new Set(), lastIt = null;
    const loop = () => {
      requestAnimationFrame(loop);
      const pr = st.predictor; if (!pr || !pr.have || !st.boxSpots) return;
      rec.frames++;
      const now = performance.now(), k = pr.kart, shape = k.body && k.body.shape;
      const touching = new Set();
      for (const b of st.boxSpots) if (Math.abs(b.x - k.x) < 4 && Math.abs(b.z - k.z) < 4 && shape && kartTouchesBox(shape, k.x, k.y, k.z, k.psi, b)) touching.add(b.i);
      for (const i of touching) if (!lastTouching.has(i)) rec.touches.push({ i, at: now, serverDownBefore: boxDown(st.ib, i), shownAt: null, serverAt: null, backAt: null });
      lastTouching = touching;
      for (const t of rec.touches) {
        if (t.serverDownBefore) continue;
        const sh = boxDown(st.boxes.shown(), t.i), sv = boxDown(st.ib, t.i);
        if (sh && t.shownAt == null) t.shownAt = now;
        if (sv && t.serverAt == null && now - t.at < 2500) t.serverAt = now;   // later: somebody else's take of a box that had come back
        if (!sh && t.shownAt != null && t.backAt == null) t.backAt = now;
      }
      const it = st.serverMe && st.serverMe.it;
      if (it && lastIt) for (let s = 0; s < 2; s++) if (lastIt[s * 3] < 0 && it[s * 3] >= 0) rec.picks.push({ at: now, slot: s });
      if (it) lastIt = it.slice();
      // use a held item now and then, so the slots empty and later boxes give items again
      if (it && it[0] >= 0 && it[2] <= 0 && Math.random() < 0.02) dispatchEvent(new KeyboardEvent('keydown', { key: 'z' })), setTimeout(() => dispatchEvent(new KeyboardEvent('keyup', { key: 'z' })), 120);
      if (it && it[3] >= 0 && it[5] <= 0 && Math.random() < 0.02) dispatchEvent(new KeyboardEvent('keydown', { key: 'c' })), setTimeout(() => dispatchEvent(new KeyboardEvent('keyup', { key: 'c' })), 120);
    };
    requestAnimationFrame(loop);
    return true;
  })()`);
  // drive (a practice lap and more)
  const DRIVE = Number(process.env.DRIVE_S || 70) * 1000;
  for (let s = 0; s < DRIVE; s += 10000) { await sleep(10000); log(JSON.stringify(await ev('({ touches: __boxRec.touches.length, picks: __boxRec.picks.length, frames: __boxRec.frames, stalls: __fz.n })'))); }
  await sleep(2500);                                               // the last touches get the server's word
  const r = await ev(`({ rec: window.__boxRec, fz: window.__fz, game: null })`);
  fs.writeFileSync(path.join(out, 'record.json'), JSON.stringify(r, null, 1));
  const fresh = r.rec.touches.filter((t) => !t.serverDownBefore);
  const pct = (a, q) => { const s = a.slice().sort((x, y) => x - y); return s.length ? Math.round(s[Math.min(s.length - 1, Math.floor(s.length * q))]) : null; };
  const shownDelay = fresh.filter((t) => t.shownAt != null).map((t) => t.shownAt - t.at);
  const serverDelay = fresh.filter((t) => t.serverAt != null).map((t) => t.serverAt - t.at);
  const confirmed = fresh.filter((t) => t.serverAt != null), unconfirmed = fresh.filter((t) => t.serverAt == null);
  console.log(`      ${fresh.length} touches of a box that was up, ${r.rec.picks.length} items picked up, ${r.fz.n} stalls (${r.fz.ms.join(', ')} ms), ${r.rec.frames} frames`);
  console.log(`      gone as drawn now: median ${pct(shownDelay, 0.5)} ms, max ${pct(shownDelay, 1)} ms; by the server's word alone (the old page): median ${pct(serverDelay, 0.5)} ms, max ${pct(serverDelay, 1)} ms, never ${unconfirmed.length}`);
  check(fresh.length >= 5, `the autopilot drove through boxes (${fresh.length})`);
  check(r.fz.n >= 5, `the link stalled now and then (${r.fz.n} stalls)`);
  check(fresh.every((t) => t.shownAt != null && t.shownAt - t.at <= 50), 'every touched box is gone within a frame (predicted)', fresh.filter((t) => t.shownAt == null || t.shownAt - t.at > 50));
  check(confirmed.every((t) => t.backAt == null || t.backAt >= t.serverAt), 'a box the server took stays gone until the server puts it back', confirmed.filter((t) => t.backAt != null && t.backAt < t.serverAt));
  check(unconfirmed.every((t) => t.backAt != null), 'a take the server never counted comes back (no box hidden for good)', unconfirmed);
  // every item the server hands out comes with a touched box gone on the phone (the pickup shows a round trip or a stall after the touch)
  const unmatched = r.rec.picks.filter((p) => !r.rec.touches.some((t) => t.shownAt != null && p.at - t.at >= 0 && p.at - t.at < 2500));
  check(r.rec.picks.length >= 2 && unmatched.length === 0, `every item picked up came with its box gone on the phone (${r.rec.picks.length} items)`, unmatched);
  check(pageErrors.length === 0, 'no page errors', pageErrors.slice(0, 3));
} catch (e) {
  failed++; console.log('FAIL  ' + (e && e.stack || e));
} finally {
  console.log(`online-boxes: ${passed} passed, ${failed} failed`);
  try { ws.close(); } catch { /* */ }
  stop();
  setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); fs.rmSync(data, { recursive: true, force: true }); } catch { /* locked */ } process.exit(failed ? 1 : 0); }, 800);
}
