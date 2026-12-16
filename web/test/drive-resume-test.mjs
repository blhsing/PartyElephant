// The drive screens coming back after the phone's screen was off (Jingle Rally rallyscreen.js, Jingle Pop popscreen.js; both use
// rallydrive.js Predictor and drivepad.js). Real play on an Android phone: "my kart gets stuck, moving back and forth, shaking, with the
// acceleration pedal pressed, after I resume from turning off the screen". What the page met on the way back:
//   - a ping sent just before the screen went off was answered after it came back: the connection measured the freeze as the round trip
//     (seconds), the prediction took it as the latency and ran its shadow kart that far behind: every server view missed by metres, snap,
//     replay, snap back (the kart jumped back and forth and crawled);
//   - the socket's backlog of views came in one burst, the inputs, time alignment and stream clock were from before the freeze;
//   - fingers on the screen when it went off never sent their touchend (a pedal stayed pressed with no thumb on it);
//   - the server kept the phone's last packet (gas held, the wheel turned) while the page was hidden, where the game does not pause.
// Part 1 (node): the predictor through a screen-off gap, against a simulated server that keeps running, with the views piled up and the
// stale round trip, for both orders of the burst and the page's resume; the connection's round-trip samples across a wake.
// Part 2 (headless Chrome or Edge, touch phone in landscape; skipped without one): the real Rally and Pop screens (web/test/rules-view.html)
// fed by an in-page server that keeps ticking through a frozen page (Page.setWebLifecycleState) and delivers its backlog at once; a stale
// finger on the brake, the thumb still on the gas: after the page is back the brake is free, the gas is held again on the thumb's next move,
// the prediction started over (Predictor.resume) and the shown kart drives on with the server's, never backwards.
//   node web/test/drive-resume-test.mjs [--no-browser]       (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path)
import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';
import { KartSim } from '../play/js/rallykart.js';
import { Predictor, MAX_RTT_MS } from '../play/js/rallydrive.js';
import { wrapAngle } from '../play/js/rallytrack.js';
import { F, CAR, modelOf, suiteByName, startOf } from './parity.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
let passed = 0, failed = 0;
const test = async (name, fn) => { try { await fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
void F;

// ---------------------------------------------------------------- part 1: the predictor through a screen-off gap
console.log('predictor: screen off and on');
const SANTA = suiteByName('santa-workshop-run');
const model = modelOf(SANTA);
const r2 = (v) => Math.round(v * 100) / 100;
const TICK = 1000 / 60;

/** The player: gas held, steering for a point on the centre line ahead of the kart on the phone's screen (as a thumb and a wheel would). */
function autopilot(k) {
  if (!k) return [0, 1, 0];
  const m = k.m || model, tp = m.project(k.x, k.z, -1, k.y), sp = Math.hypot(k.vx, k.vz);
  const aim = (look) => { const p = m.positionAt(tp.s + look, 0); return wrapAngle(Math.atan2(p.x - k.x, -(p.z - k.z)) - k.psi); };
  let err = aim(Math.max(8, 6 + sp * 0.4));
  if (Math.abs(err) > 1) err = aim(26);
  return [Number.isFinite(err) ? Math.max(-1, Math.min(1, err * 2.4)) : 0, 1, 0];
}

/**
 * A drive with the phone away for `gap` ticks from tick `at`: the phone runs no frames and reads no views meanwhile, the server keeps
 * ticking (online play does not pause for a hidden page) on an idle input (the server drops a hidden phone's input), its views pile up
 * in the socket and arrive in one burst when the page is back; then the player drives on, gas held (autopilot). `staleRtt`: the round
 * trip read from then on is the freeze (ms; the old connection took the pong of a ping sent before the screen went off; null: the link's,
 * as connection.js measures it now). `resumeFirst`: the page's resume runs before the burst is read (else after it); `withResume` false:
 * the page does not call Predictor.resume (the old page). Returns the shown kart against the server truth after the page is back (from
 * `settle` ticks on), the shown kart's backward steps while the server's kart drives forward, the snaps after the page is back, and the
 * server kart's speed at the end.
 */
function screenOff(scName, { up = 2, down = 2, every = 2, at = 150, gap = 600, after = 420, staleRtt = null, resumeFirst = true, withResume = true, settle = 30 } = {}) {
  const sc = SANTA.scenarios.find((x) => x.name === scName);
  const row0 = startOf(sc), ci = CAR.indexOf(sc.car);
  const server = new KartSim(model, ci); server.load({ ...row0, car: ci, s: 0 });
  const pred = new Predictor(model);
  pred.rttMs = (up + down) * TICK;
  pred.onServer({ ...row0, car: ci, s: 0 }, 0, 0);
  const away = (t) => t >= at && t < at + gap;
  const sent = [], inflight = [], srvAt = [], shown = [];
  let latest = [0, 0, 0], lastK = -1, prev = null, back = 0, snaps0 = 0, woke = false;
  for (let t = 0; t < at + gap + after; t++) {
    const now = (t + 1) * TICK;
    // the server: the newest input that arrived (idle while the page is hidden), one tick, a view every `every` ticks
    while (sent.length && sent[0].at <= t) latest = sent.shift().inp;
    server.tick(...(away(t) ? [0, 0, 0] : latest)); srvAt.push([server.x, server.z, server.vx, server.vz]);
    if (t % every === 0) { const v = server.view(); inflight.push({ k: t + 1, at: t + down, me: { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, rt: v.rt, car: ci } }); }
    if (away(t)) continue;                                 // the page is frozen: no frame, no view read, nothing sent
    const deliver = () => { while (inflight.length && inflight[0].at <= t) { const pk = inflight.shift(); if (pk.k <= lastK) continue; lastK = pk.k; pred.rttMs = woke && staleRtt ? staleRtt : (up + down) * TICK; pred.onServer(pk.me, pk.k, now); } };
    if (t === at + gap) {                                  // back: the page's resume and the backlog of views, in either order
      woke = true; snaps0 = pred.stats.snaps;
      if (resumeFirst) { if (withResume) pred.resume(now); deliver(); } else { deliver(); if (withResume) pred.resume(now); }
    }
    // the phone's frame: the player's input from the kart on the screen, the prediction, the views that arrived
    const inp = autopilot(pred.have ? pred.kart : null);
    sent.push({ at: t + up, inp });
    pred.advance(now, () => ({ steer: inp[0], accel: inp[1], brake: inp[2] }));
    deliver();
    if (t > at + gap) {
      const k = pred.kart, sv = srvAt[t];
      if (prev && pred.have && Math.hypot(sv[2], sv[3]) > 3) { const dx = k.x - prev[0], dz = k.z - prev[1]; if (dx * sv[2] + dz * sv[3] < -0.05 * Math.hypot(sv[2], sv[3])) back++; }
      prev = pred.have ? [k.x, k.z] : null;
      if (t >= at + gap + settle) shown.push({ t, x: k.x, z: k.z });
    }
  }
  // the shown kart at tick t is where the server's kart is once it has run tick t's input (`up` ticks later)
  const errs = [];
  for (const x of shown) if (x.t + up < srvAt.length) { const v = srvAt[x.t + up]; errs.push(Math.hypot(x.x - v[0], x.z - v[1])); }
  errs.sort((p, q) => p - q);
  const end = srvAt[srvAt.length - 1];
  return { n: errs.length, mean: errs.reduce((p, q) => p + q, 0) / Math.max(1, errs.length), p95: errs[Math.floor(errs.length * 0.95)] ?? 0, max: errs[errs.length - 1] ?? 0, back, snaps: pred.stats.snaps - snaps0, resumes: pred.stats.resumes || 0, oneWay: pred.oneWayTicks, speed: Math.hypot(end[2], end[3]) };
}

for (const [sc, net] of [['straight', { up: 1, down: 1 }], ['slalom', { up: 2, down: 2 }], ['route_veil_heavy', { up: 4, down: 3 }]]) for (const resumeFirst of [true, false]) {
  const r = screenOff(sc, { resumeFirst, ...net }), base = screenOff(sc, { ...net, gap: 0, withResume: false });   // base: the same drive, never away
  await test(`${sc} start, rtt ${((net.up + net.down) * TICK).toFixed(0)} ms, ${resumeFirst ? 'resume then the backlog' : 'the backlog then resume'}: after 10 s away the kart drives on with the server's (end speed ${r.speed.toFixed(1)} m/s; shown vs server mean ${r.mean.toFixed(2)} p95 ${r.p95.toFixed(2)} max ${r.max.toFixed(2)} m, ${r.back} backward steps, ${r.snaps} snaps; never away p95 ${base.p95.toFixed(2)})`, () => {
    assert.ok(r.resumes >= 1, 'resumes ' + r.resumes);     // the backlog first: the predictor resumes by itself, then the page again
    assert.ok(r.n > 300, 'samples ' + r.n);
    assert.ok(r.speed > 12, 'end speed ' + r.speed);
    assert.ok(r.p95 < base.p95 + 0.4, 'p95 ' + r.p95); assert.ok(r.max < 2.5, 'max ' + r.max);
    assert.equal(r.back, 0, 'backward steps');
    assert.equal(r.snaps, 0, 'snaps');
  });
}
await test(`a round trip of seconds (a ping across the freeze) is capped at ${MAX_RTT_MS} ms`, () => {
  const p = new Predictor(model);
  p.rttMs = 4000; assert.equal(p.oneWayTicks, Math.round(MAX_RTT_MS / 2 / TICK));
  p.rttMs = 40; assert.equal(p.oneWayTicks, 1);
  p.rttMs = null; assert.equal(p.oneWayTicks, 0);
});
await test('a stale round trip (the old connection took the freeze for it) still puts the shown kart metres off the server, capped or not: connection.js must not take it', () => {
  const r = screenOff('slalom', { withResume: false, staleRtt: 4000 });
  assert.ok(r.p95 > 1.0 || r.back > 0 || r.snaps > 1, JSON.stringify(r));
});

// ---------------------------------------------------------------- part 1b: the connection's round trip across a wake
console.log('connection: round trip across a wake');
{
  // the smallest page the module needs: no sockets open (the WebSocket never connects), events recorded
  const NodeWebSocket = globalThis.WebSocket;           // the browser part's DevTools socket
  const listeners = {};
  const on = (o) => ({ addEventListener: (k, f) => { (listeners[o + k] = listeners[o + k] || []).push(f); }, removeEventListener: () => { } });
  globalThis.document = { visibilityState: 'visible', ...on('doc:') };
  globalThis.window = globalThis; Object.assign(globalThis, on('win:'));
  globalThis.WebSocket = class { constructor() { this.readyState = 0; } send() { } close() { } };
  globalThis.location = new URL('http://localhost/');
  const { connect } = await import('../play/js/net/connection.js');
  const c = connect('DEV', { hello: () => ({ t: 'hello' }) }, { dev: true });
  const now = () => performance.now();
  await test('a pong to a ping sent before the page came back is not the round trip', () => {
    c.rtt = 35;
    const before = now() - 5000;
    document.visibilityState = 'visible'; for (const f of listeners['doc:visibilitychange'] || []) f();
    c._rttSample(before);
    assert.equal(c.rtt, 35);
    c._wakeAt = now() - 1000;
    c._rttSample(now() - 42);
    assert.ok(c.rtt >= 40 && c.rtt < 200, 'rtt ' + c.rtt);
  });
  await test('a round trip longer than 3 s is not believed', () => {
    c._wakeAt = 0; c.rtt = 35;
    c._rttSample(now() - 9000);
    assert.equal(c.rtt, 35);
  });
  await test('waking gives an open direct channel a fresh wait for its pong and pings it now', () => {
    const sentMsgs = [];
    c._rtc = { open: true, lastPong: now() - 60000, lastBeat: now() - 60000, msg: { send: (s) => sentMsgs.push(JSON.parse(s)) } };
    c._woke();
    assert.ok(now() - c._rtc.lastPong < 100);
    assert.equal(sentMsgs.length, 1); assert.equal(sentMsgs[0].t, '_ping');
    c._rtc = null;
  });
  c.close();
  globalThis.WebSocket = NodeWebSocket;
}

// ---------------------------------------------------------------- part 2: the real screens in a frozen and thawed page
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (process.argv.includes('--no-browser') || !exe) console.log(`browser part: SKIPPED (${exe ? '--no-browser' : 'no Chrome / Edge; set CHROME'})`);
else await browserPart();

console.log(`\ndrive-resume: ${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);

async function browserPart() {
  console.log('the drive screens in a page frozen and thawed (headless browser)');
  const srvPort = 47900 + Math.floor(Math.random() * 90);
  const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
  const port = 9300 + Math.floor(Math.random() * 500);
  const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-resume-'));
  const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--disable-gpu', 'about:blank'], { stdio: 'ignore' });
  const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
  try {
    let ver = null;
    for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
    if (!ver) { failed++; console.log('FAIL  the browser did not start'); return; }
    for (let i = 0; i < 50; i++) { try { if ((await fetch(`http://127.0.0.1:${srvPort}/test/rules-view.html`)).ok) break; } catch { /* starting */ } await sleep(100); }
    const ws = new WebSocket(ver.webSocketDebuggerUrl);
    await new Promise((r) => ws.addEventListener('open', r, { once: true }));
    let id = 0; const pend = new Map(); const errors = [];
    ws.addEventListener('message', (ev) => {
      const m = JSON.parse(ev.data);
      if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
      else if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
    });
    const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; const tm = setTimeout(() => { pend.delete(i); rej(new Error(method + ': no answer in 20 s')); }, 20000); pend.set(i, (m) => { clearTimeout(tm); if (m.error) rej(new Error(method + ': ' + m.error.message)); else res(m.result); }); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });
    const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
    const row0 = startOf(SANTA.scenarios.find((s) => s.name === 'straight'));
    for (const game of ['rally', 'pop']) {
      errors.length = 0;
      const tag = game;
      const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
      const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
      const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => { if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; });
      await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
      await call('Emulation.setUserAgentOverride', { userAgent: ANDROID, platform: 'Linux armv8l' }, sessionId);
      await call('Emulation.setDeviceMetricsOverride', { width: 844, height: 390, deviceScaleFactor: 2.625, mobile: true, screenOrientation: { type: 'landscapePrimary', angle: 90 } }, sessionId);
      await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
      await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}/test/rules-view.html?game=${game}&fps=60&no3d` }, sessionId);
      let ready = false;
      for (let i = 0; i < 60 && !ready; i++) { await sleep(200); ready = await ev('!!(globalThis.__rules && __rules.ready && document.querySelector(".ra-zone.right"))').catch(() => false); }
      if (!ready) { failed++; console.log(`FAIL  ${tag}: the drive screen is up`); await call('Target.closeTarget', { targetId }); continue; }
      await ev('(() => { const x = __rules.sheet() && __rules.sheet().querySelector(".sheet-x .btn"); if (x) x.click(); })()');
      await sleep(400);
      // the page's visibility as the test sets it (a real screen-off also hides the page), and an in-page server: Rally's own kart sim (Pop:
      // the arena sim) ticking at 60 Hz on wall time, so a frozen page's timer catches up on all the ticks it missed at once and the views of
      // those ticks come in one burst (the socket's backlog); the phone's input as app.js sends it (one sample per frame), idle while hidden
      await ev(`(async () => {
        globalThis.__vis = 'visible';
        Object.defineProperty(document, 'visibilityState', { configurable: true, get: () => globalThis.__vis });
        Object.defineProperty(document, 'hidden', { configurable: true, get: () => globalThis.__vis === 'hidden' });
        const { S } = await import('/js/store.js');
        S.conn = { rtt: 20 };
        const game = ${JSON.stringify(game)}, H = 1000 / 60, row0 = ${JSON.stringify(row0)};
        let kart, full;
        if (game === 'rally') {
          const { KartSim } = await import('/js/rallykart.js'); const { TrackModel } = await import('/js/rallytrack.js');
          const model = new TrackModel(await (await fetch('/data/rally/santa-workshop-run.json')).json());
          kart = new KartSim(model, 0); kart.load({ ...row0, car: 0, s: 0 });
          full = { trk: 'santa-workshop-run', laps: 3 };
        } else {
          // the arena's own sim (popkart.js through popdrive.js), from the start of pop-vectors' straight drives
          const pd = await import('/js/popdrive.js');
          const arena = 'snow-globe', w = pd.makePopWorld(await (await fetch('/data/pop/' + arena + '.json')).json(), 21);   // the outer ring (88 m): room to drive straight
          kart = pd.makePopPredictor(w.model, w.dyn).kart;
          kart.load({ x: 0, y: 0, z: 29, h: 4.712, vx: 0, vy: 0, vz: 0, om: 0, gr: 1, s: 0, car: 0 });
          full = { arena, pc: 21 };
        }
        const ctl = __rules.screen.ctl;
        const srv = globalThis.__srv = { kart, k: 0, t0: performance.now(), inp: [0, 0, 0], away: false, frames: [], burst: 0 };
        const inLoop = () => { requestAnimationFrame(inLoop); const c = ctl.sample(); srv.bits = c.b; if (!srv.away) srv.inp = [c.tx, c.b & 1, c.b & 2]; };
        requestAnimationFrame(inLoop);
        document.addEventListener('visibilitychange', () => { srv.away = document.visibilityState === 'hidden'; if (srv.away) srv.inp = [0, 0, 0]; });
        const view = () => { const v = kart.view(); return { k: srv.k, me: { ...v, lp: 1, pl: 1, car: 0, b: 3, al: 4, it: [-1, 0, 0, -1, 0, 0], left: 99 }, near: [], ...(srv.k <= 2 ? full : {}) }; };
        setInterval(() => {
          const due = Math.floor((performance.now() - srv.t0) / H); let n = 0;
          while (srv.k < due) { kart.tick(srv.inp[0], srv.inp[1], srv.inp[2]); srv.k++; if (srv.k % 2 === 0) { ctl.driveView(view()); n++; } }
          if (n > 5) srv.burst = Math.max(srv.burst, n);
        }, 8);
        // the frames: the server's kart and the shown one
        const rec = () => { requestAnimationFrame(rec); const pr = ctl.predictor; if (!pr || !pr.have) return; const k = pr.kart, s = srv.kart; srv.frames.push({ t: performance.now(), k: srv.k, sx: s.x, sz: s.z, svx: s.vx, svz: s.vz, x: k.x, z: k.z, b: srv.bits }); if (srv.frames.length > 2000) srv.frames.shift(); };
        requestAnimationFrame(rec);
      })()`);
      // the prediction is up (the track or arena loaded from the first view)
      let have = false;
      for (let i = 0; i < 50 && !have; i++) { await sleep(200); have = await ev('!!(__rules.screen.ctl.predictor && __rules.screen.ctl.predictor.have)'); }
      if (!have) { failed++; console.log(`FAIL  ${tag}: the prediction is up`); await call('Target.closeTarget', { targetId }); continue; }
      // the thumb on the gas and a finger on the brake (touch events as the phone's browser sends them; made in the page: the DevTools input
      // of a page that was frozen is not answered). Neither finger's touchend will come: the screen goes off under them
      await ev(`(() => { const zl = document.querySelector('.ra-zone.left'), zr = document.querySelector('.ra-zone.right'), rl = zl.getBoundingClientRect(), rr = zr.getBoundingClientRect();
        const gas = globalThis.__gas = new Touch({ identifier: 5, target: zr, clientX: rr.right - rr.width * 0.25, clientY: rr.bottom - rr.height * 0.2 });
        const brake = new Touch({ identifier: 77, target: zl, clientX: rl.left + 40, clientY: rl.bottom - 40 });
        zr.dispatchEvent(new TouchEvent('touchstart', { bubbles: true, cancelable: true, touches: [gas], targetTouches: [gas], changedTouches: [gas] }));
        zl.dispatchEvent(new TouchEvent('touchstart', { bubbles: true, cancelable: true, touches: [gas, brake], targetTouches: [brake], changedTouches: [brake] })); })()`);
      await sleep(900);
      const before = await ev('__srv.bits');
      await test(`${tag}: gas and brake held before the screen goes off (bits ${before})`, () => { assert.equal(before & 3, 3); });
      // the screen goes off: hidden, then the page frozen for 2.5 s (no frames, no timers: the main thread held, as a frozen page; a page
      // frozen through DevTools, Page.setWebLifecycleState, got no animation frames in headless Chrome afterwards); the server's kart coasts
      await ev(`(() => { globalThis.__vis = 'hidden'; document.dispatchEvent(new Event('visibilitychange')); __srv.frames.length = 0; __srv.snaps0 = __rules.screen.ctl.predictor.stats.snaps; })()`);
      await ev('(() => { const t = performance.now(); while (performance.now() - t < 2500); })()');
      // back: visible; nothing is held until a finger says so (the brake finger has gone; its end never came)
      await ev(`(() => { globalThis.__vis = 'visible'; document.dispatchEvent(new Event('visibilitychange')); })()`);
      await sleep(80);
      const right = await ev('(__srv.bits & 3)');
      // the gas thumb, still on the screen, moves a little: held again
      await ev(`(() => { const zr = document.querySelector('.ra-zone.right'), g = __gas; const t = new Touch({ identifier: 5, target: zr, clientX: g.clientX + 1, clientY: g.clientY });
        zr.dispatchEvent(new TouchEvent('touchmove', { bubbles: true, cancelable: true, touches: [t], targetTouches: [t], changedTouches: [t] })); })()`);
      await sleep(3000);
      const res = await ev(`(() => { const pr = __rules.screen.ctl.predictor; const f = __srv.frames; let back = 0, moving = 0;
        for (let i = 1; i < f.length; i++) { const a = f[i - 1], b = f[i], sv = Math.hypot(b.svx, b.svz); if (sv < 3) continue; moving++; if ((b.x - a.x) * b.svx + (b.z - a.z) * b.svz < -0.25 * sv) back++; }
        const last = f[f.length - 1] || {}; const err = f.slice(-60).map((r) => Math.hypot(r.x - r.sx, r.z - r.sz)).sort((a, b) => a - b);
        return { snaps: pr.stats.snaps - __srv.snaps0, resumes: pr.stats.resumes || 0, back, moving, frames: f.length, bits: __srv.bits, speed: Math.hypot(last.svx || 0, last.svz || 0), dist: f.length ? Math.hypot(last.sx - f[0].sx, last.sz - f[0].sz) : 0, errMed: err[err.length >> 1] ?? -1, errMax: err[err.length - 1] ?? -1, burst: __srv.burst }; })()`);
      await test(`${tag}: right after the page is back the fingers whose touchend never came are let go (bits ${right})`, () => { assert.equal(right & 3, 0); });
      await test(`${tag}: the prediction started over from the server, no snap (resumes ${res.resumes}, snaps ${res.snaps}; the backlog came as a burst of ${res.burst} views)`, () => { assert.ok(res.resumes >= 1); assert.equal(res.snaps, 0, 'snaps'); });
      await test(`${tag}: the thumb still on the gas is held again on its next move, the brake stays free (bits ${res.bits})`, () => { assert.equal(res.bits & 3, 1); });
      await test(`${tag}: the kart drives on with the server's: ${res.back} frames jumping back (25 cm or more) of ${res.moving} moving, ${res.dist.toFixed(0)} m driven, speed ${res.speed.toFixed(1)} m/s (${res.frames} frames), shown vs server median ${res.errMed.toFixed(2)} max ${res.errMax.toFixed(2)} m`, () => {
        assert.ok(res.moving > 30, 'moving frames ' + res.moving);
        assert.ok(res.dist > 10 && res.speed > 3, 'driven ' + res.dist + ' m, speed ' + res.speed);
        assert.equal(res.back, 0, "frames that jump back");
        assert.ok(res.errMax < 3, 'shown vs server ' + res.errMax);
      });
      await ev(`(() => { const zr = document.querySelector('.ra-zone.right'); zr.dispatchEvent(new TouchEvent('touchend', { bubbles: true, cancelable: true, touches: [], targetTouches: [], changedTouches: [__gas] })); })()`);
      await test(`${tag}: no page errors (${errors.slice(0, 2).join(' | ')})`, () => { assert.equal(errors.length, 0); });
      await call('Target.closeTarget', { targetId });
    }
    ws.close();
  } finally {
    stop();
    await sleep(500);
    try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ }
  }
}
