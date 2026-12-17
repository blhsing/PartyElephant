// The phone page against the REAL online service (src/PartyElephant.Online, Development environment, dev accounts, a fresh data
// folder), in headless Chrome or Edge (DevTools protocol, no library). The stub (online-stub.mjs) answers what a test tells it to;
// this one runs the real perpetual game with bots through a whole rotation, so what the phone gets is what the service sends
// (the page and audio/online/ come from the build's own play/ folder, as deployed):
//   - sign in (dev account), pick an avatar; Sizzle Cube: a first tap unlocks the game audio, its music downloads (audio/mp4) and plays;
//   - Sizzle Cube's practice: flicks from the phone are each tossed once by the service (numbered flicks), and the own-pan prediction's
//     corrections stay small (no cube pulled back);
//   - every between-round screen counts down every second with no help (the round results, also with the settings open; the kart
//     pick; the rotation podium), and the page's timers never stall there;
//   - a reload between rounds: the audio waits for a touch; Jingle Rally's practice is the 3D chase view (never the 2D overhead
//     map), a touch on the drive pad unlocks the audio and its music plays; its settings sheet (landscape, a 3-button nav bar on the
//     right that Chrome reports as no inset) scrolls with a finger and keeps clear of the bar; a reload mid-race comes back on the drive
//     screen within the idle grace (not the "next game" screen) and holding the gas moves the kart;
//   - every settings sheet has the Music row and the page version (pageversion.js), and a newer page on the server offers the
//     "new version, tap to reload" pill outside a round, never reloading by itself.
// Screenshots go to <out> (default .local/shots/online-real).
//   node web/test/online-real-test.mjs [out]      (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path, DOTNET=path)
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import net from 'node:net';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const out = path.resolve(process.argv[2] || path.join(repo, '.local', 'shots', 'online-real'));
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('online-real: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const dotnet = process.env.DOTNET || (fs.existsSync('C:/Program Files/dotnet/dotnet.exe') ? 'C:/Program Files/dotnet/dotnet.exe' : 'dotnet');
fs.mkdirSync(out, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const freePort = () => new Promise((res) => { const s = net.createServer(); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const t0 = Date.now();
const log = (...a) => { if (process.env.VERBOSE) console.log(((Date.now() - t0) / 1000).toFixed(1).padStart(6), ...a); };

// ---------------------------------------------------------------- the service
const proj = path.join(repo, 'src', 'PartyElephant.Online', 'PartyElephant.Online.csproj');
const b = spawnSync(dotnet, ['build', proj, '-c', 'Debug', '--nologo', '-v', 'q'], { encoding: 'utf8' });
if (b.error) { console.log('online-real: SKIPPED (no dotnet: ' + b.error.message + ')'); process.exit(0); }
if (b.status !== 0) { console.log('online-real: FAIL build\n' + (b.stdout || '').slice(-2000)); process.exit(1); }
const bin = path.join(repo, 'src', 'PartyElephant.Online', 'bin', 'Debug', 'net10.0', process.platform === 'win32' ? 'PartyElephant.Online.exe' : 'PartyElephant.Online');
const data = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-online-real-'));
// a short rotation: Sizzle (played out: the round results), Rally (the pick and the practice, then skipped by the admin), Glide
// (skipped: the podium); 2 players (a bot fills up)
fs.writeFileSync(path.join(data, 'online-settings.json'), JSON.stringify({ minPlayers: 2, practiceCapSeconds: 60, podiumSeconds: 12, idleGraceSeconds: 15, minigames: ['sizzle', 'rally', 'glide'], rallyLaps: 1, voiceEnabled: true }));
const svcPort = await freePort();
const svcLog = fs.createWriteStream(path.join(out, 'service.log'));
const svc = spawn(bin, [
  // the page from the build's own play/ folder (web/play plus audio/online, as deployed), the models from the checkout
  `--Online:DataDir=${data}`, `--Online:Url=http://127.0.0.1:${svcPort}`,
  `--Online:ModelsRoot=${path.join(repo, 'game', 'assets', 'minigames')}`, '--Online:Fresh=true', '--Internet:FrontUrl=',
  '--Online:DevAccounts:902216=pw|Ben Test', '--Online:DevAccounts:900002=pw|Bob Test',
], { cwd: path.dirname(bin), env: { ...process.env, DOTNET_ENVIRONMENT: 'Development', ASPNETCORE_ENVIRONMENT: 'Development' }, stdio: ['ignore', 'pipe', 'pipe'] });
svc.stdout.pipe(svcLog); svc.stderr.pipe(svcLog);
const base = `http://127.0.0.1:${svcPort}/PartyElephant/`;
let up = false;
for (let i = 0; i < 150 && !up; i++) { await sleep(200); try { up = (await fetch(base + 'api/online/health')).ok; } catch { /* starting */ } }
if (!up) { console.log('online-real: FAIL the service did not start (see ' + path.join(out, 'service.log') + ')'); svc.kill(); process.exit(1); }

// ---------------------------------------------------------------- the browser
const cdpPort = await freePort();
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-online-real-prof-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${cdpPort}`, `--user-data-dir=${prof}`, '--no-first-run', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { svc.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${cdpPort}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
const pageErrors = [];
const requests = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') pageErrors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  else if (m.method === 'Network.responseReceived') requests.push({ url: m.params.response.url, status: m.params.response.status, mime: m.params.response.mimeType });
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let failed = 0, passed = 0;
const check = (ok, what, got) => { if (ok) { passed++; log('ok    ' + what); } else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got).slice(0, 600) : '')); } return ok; };

const PHONE_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
async function open(url, { w = 390, hgt = 844 } = {}) {
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId); await call('Network.enable', {}, sessionId);
  // timer stalls (a frozen main thread freezes every countdown): gaps over 600 ms in a 100 ms interval, with the screen they hit
  await call('Page.addScriptToEvaluateOnNewDocument', { source: `window.__stalls = []; (() => { let last = performance.now(); setInterval(() => { const n = performance.now(); if (n - last > 600) window.__stalls.push({ at: Math.round(last), ms: Math.round(n - last), screen: document.body && document.body.dataset.screen }); last = n; }, 100); })();` }, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: PHONE_UA }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: w, height: hgt, deviceScaleFactor: 2, mobile: true }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  await call('Page.navigate', { url }, sessionId);
  const page = { targetId, sessionId };
  page.eval = async (expr, gesture = false) => {
    const r = await call('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true, userGesture: gesture }, sessionId);
    if (r.exceptionDetails) throw new Error('eval: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
    return r.result.value;
  };
  page.wait = async (expr, ms = 8000) => { const s = Date.now(); while (Date.now() - s < ms) { try { if (await page.eval(expr)) return true; } catch { /* loading */ } await sleep(100); } return false; };
  page.shot = async (name) => { const { data: d } = await call('Page.captureScreenshot', { format: 'png' }, sessionId); fs.writeFileSync(path.join(out, name + '.png'), Buffer.from(d, 'base64')); };
  page.size = (width, height, landscape) => call('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 2, mobile: true, screenOrientation: landscape ? { type: 'landscapePrimary', angle: 90 } : { type: 'portraitPrimary', angle: 0 } }, sessionId);
  /** A real touch (Input.dispatchTouchEvent: touchstart/pointerdown … touchend) at x, y. */
  page.touch = async (x, y, holdMs = 80) => {
    await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x, y }] }, sessionId);
    await sleep(holdMs);
    await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }, sessionId);
  };
  page.close = () => call('Target.closeTarget', { targetId });
  return page;
}
const SCREEN = "(document.getElementById('screen') && document.getElementById('screen').dataset.screen)";
/** The screen and the seconds its countdown line shows (null when it shows none). */
const SHOWN = `(() => {
  const sc = ${SCREEN};
  const sel = { results: '.screen.results p.next', pick: '.pk-clock' }[sc];
  const el = sc === 'opodium' ? ([...document.querySelectorAll('#screen strong, .ol-podium-next')].find((e) => /(New rotation in|新一輪)/.test(e.textContent)) || null) : sel && document.querySelector(sel);
  const m = el && /(\\d+)/.exec(el.textContent || '');
  return { sc, n: m ? +m[1] : null, text: el ? el.textContent.trim() : null };
})()`;
/** Watches the screen's countdown for ~ms: it must fall by one every second (no new state needed), never stand still for 1.6 s. */
async function checkCountdown(p, sc, ms = 4200) {
  const seen = [];
  const s0 = Date.now();
  while (Date.now() - s0 < ms) {
    const s = await p.eval(SHOWN).catch(() => null);
    if (s && s.sc === sc && s.n != null) seen.push([Date.now() - s0, s.n]);
    await sleep(100);
  }
  const first = seen[0], last = seen[seen.length - 1];
  let longest = 0, since = 0;
  for (let i = 1; i < seen.length; i++) if (seen[i][1] !== seen[i - 1][1]) { longest = Math.max(longest, seen[i][0] - since); since = seen[i][0]; }
  if (last) longest = Math.max(longest, last[0] - since);
  const fell = first && last ? first[1] - last[1] : 0;
  check(seen.length > 10 && fell >= Math.floor(ms / 1000) - 1 && longest < 1600 && seen.every((x, i) => i === 0 || x[1] <= seen[i - 1][1]),
    `${sc}: the countdown falls every second (${first && first[1]} → ${last && last[1]})`, { first, last, longest, n: seen.length });
  return seen;
}

/** Opens the settings sheet: the Music row and the page version; landscape: it scrolls and stays clear of the nav bar. */
async function checkSettings(p, where, { shot, navRight = 0, scroll = false } = {}) {
  const opened = await p.eval(`(() => {
    const g = document.querySelector('.ra-mini.gear, .play-gear, .gl3-gear, .td-gear, .hdr .gear');
    if (!g) return false; g.click(); return true; })()`);
  check(opened, where + ': a settings button');
  check(await p.wait("!!document.querySelector('.sheet.settings')"), where + ': the settings sheet opens');
  await sleep(600);
  const r = await p.eval(`(() => {
    const s = document.querySelector('.sheet.settings');
    const rows = [...s.querySelectorAll('.set-row')].map((x) => (x.querySelector('b') || {}).textContent);
    const v = (document.querySelector('script[type=importmap]') || {}).dataset?.v;
    const ver = s.querySelector('.set-version');
    return { rows, music: rows.some((x) => /^(Music|音樂)$/.test(x || '')), ver: ver ? ver.textContent : null, v };
  })()`);
  check(r.music, where + ': the Music row in the settings', r.rows);
  check(!!r.ver && !!r.v && r.ver.includes(r.v), where + ': the page version at the bottom of the settings', r);
  if (scroll) {
    // the sheet's body scrolls (a finger drag on the sheet), down to the version line, which then sits inside the screen and clear of the nav bar
    const g = await p.eval(`(() => { const b = document.querySelector('.sheet.settings .sheet-body') || document.querySelector('.sheet.settings'); const r = b.getBoundingClientRect(); const t = Math.max(0, r.top), bt = Math.min(innerHeight, r.bottom); return { x: r.left + r.width / 2, y: t + (bt - t) * 0.75, top: b.scrollTop, sh: b.scrollHeight, ch: b.clientHeight }; })()`);
    await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: g.x, y: g.y }] }, p.sessionId);
    for (let k = 1; k <= 6; k++) { await call('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [{ x: g.x, y: g.y - k * 30 }] }, p.sessionId); await sleep(16); }
    await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }, p.sessionId);
    await sleep(500);
    const dragged = await p.eval("(document.querySelector('.sheet.settings .sheet-body') || document.querySelector('.sheet.settings')).scrollTop");
    // then to the end (the drag's travel is what counts above; a headless software-GL page drags slowly)
    await p.eval("(() => { const b = document.querySelector('.sheet.settings .sheet-body') || document.querySelector('.sheet.settings'); b.scrollTop = b.scrollHeight; return true; })()");
    await sleep(300);
    const after = await p.eval(`(() => { const b = document.querySelector('.sheet.settings .sheet-body') || document.querySelector('.sheet.settings'); const v = document.querySelector('.sheet.settings .set-version').getBoundingClientRect(); const s = document.querySelector('.sheet.settings').getBoundingClientRect(); const rows = [...document.querySelectorAll('.sheet.settings .set-row')].map((x) => x.getBoundingClientRect().right); return { top: b.scrollTop, v: { top: v.top, bottom: v.bottom }, rowRight: Math.max(...rows), sheet: { l: s.left, r: s.right }, w: innerWidth, h: innerHeight }; })()`);
    check(g.sh <= g.ch + 2 || dragged > g.top + 20, where + ': the settings sheet scrolls with a finger', { before: g, dragged });
    check(after.v.bottom <= after.h + 1 && after.v.top >= 0, where + ': scrolled to the end, the page version is on screen', after);
    check(after.rowRight <= after.w - navRight + 1, where + ': the rows stay clear of the nav bar (' + navRight + ' px)', after);
  }
  if (shot) await p.shot(shot);
  await p.eval("(() => { const x = document.querySelector('.sheet.settings .sheet-x button, .sheet.settings .sheet-x label, .sheet-x button'); if (x) x.click(); return true; })()");
  await p.wait("!document.querySelector('.sheet.settings')", 3000);
  return r;
}
const audio = (p) => p.eval("(() => { const g = window.__peGameAudio; if (!g) return null; return { locked: g.locked, music: g.music, wanted: g.wanted, log: g.log.slice(-12) }; })()");
const admin = (p, what) => p.eval(`fetch('api/online/admin/${what}', { method: 'POST', headers: { 'X-PE': '1' }, credentials: 'same-origin' }).then((r) => r.status)`);
const closeRules = (p) => p.eval("(() => { const x = document.querySelector('.sheet:not(.settings) .sheet-x button, .sheet:not(.settings) .sheet-x label'); if (x) x.click(); return true; })()");
/** The phone's own state (store.js, the same module instance through the import map): the minigame, the phase, the round. */
const game = (p) => p.eval(`import(new URL('js/store.js', location.href).href).then(({ S }) => ({ id: S.st && S.st.minigame && S.st.minigame.id, phase: S.phase, round: S.st && S.st.round, rounds: S.st && S.st.rounds, playing: !!(S.st && S.st.playing) }))`);
/** The admin's Skip (this account is an admin): practice → countdown, then the run → the next round (or the podium). */
async function skipRound(p) {
  const g0 = await game(p);
  for (let i = 0; i < 4; i++) {
    await admin(p, 'skip');
    await sleep(1200);
    const g = await game(p);
    if (g.round !== g0.round || !['practice', 'countdown', 'playing', 'pick'].includes(g.phase)) return;
  }
}

try {
  const p = await open(base);
  // no user gesture until the drive pad: every click below is a script click (no user activation), so the audio stays locked
  check(await p.wait(`${SCREEN} === 'signin'`, 15000), 'phone: the sign-in screen', await p.eval(SCREEN).catch(() => null));
  await p.eval(`(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = '902216'; f.querySelector('#ol-password').value = 'pw'; f.requestSubmit(); return true; })()`);
  check(await p.wait(`${SCREEN} === 'join'`, 15000), 'a new account: the join screen', await p.eval(SCREEN).catch(() => null));
  await p.eval("(() => { document.querySelector('.av-cell:not(.taken)').click(); return true; })()");
  await sleep(300);
  await p.eval("(() => { const b = [...document.querySelectorAll('.screen.join .btn.green, .screen.join button.green')].pop(); b.click(); return true; })()");
  check(await p.wait(`['play', 'pick'].includes(${SCREEN})`, 20000), 'joined: the rotation starts', await p.eval(SCREEN).catch(() => null));
  await p.shot('01-first-game');
  const a0 = await audio(p);
  check(a0 && a0.locked, 'audio: locked until the first touch (autoplay)', a0);

  // ------------------------------------------------ follow the rotation (its order is shuffled)
  const done = { results: false, reload: false, pick: false, rally: false, podium: false, sizzle: false };
  const end = Date.now() + 8 * 60 * 1000;
  while (Date.now() < end && !done.podium) {
    const sc = await p.eval(SCREEN).catch(() => null);
    const g = await game(p).catch(() => ({}));
    if (sc === 'play' && g.id === 'rally' && g.phase === 'practice' && !done.rally) {
      // ---- Jingle Rally practice, landscape with a 3-button nav bar on the right (Chrome's 0-inset case)
      done.rally = true;
      await p.size(844, 390, true);
      await sleep(500);
      await closeRules(p);
      check(await p.wait('!!(window.__peRally && window.__peRally.st.renderer)', 30000), 'practice: a renderer is up');
      const rend = await p.eval('({ kind: window.__peRally.st.renderer.kind, why: window.__peRally.st.rendererWhy })');
      check(rend.kind !== '2d', 'practice: the 3D chase view, not the 2D overhead map', rend);
      log('renderer', JSON.stringify(rend));
      check((await audio(p)).locked, 'practice: no touch yet, the audio is still locked');
      await p.touch(700, 300, 300);  // the gas pad (right half): the first touch on this page
      check(await p.wait('window.__peGameAudio && !window.__peGameAudio.locked', 3000), 'practice: the first touch, on the drive pad, unlocks the audio', await audio(p));
      check(await p.wait("window.__peGameAudio.music === 'rally'", 20000), 'practice: Jingle Rally\'s music plays', await audio(p));
      const mus = requests.filter((r) => /audio\/online\//.test(r.url));
      check(mus.some((r) => /manifest\.json$/.test(r.url) && r.status === 200) && mus.some((r) => /music_rally\.m4a/.test(r.url) && r.status === 200 && /audio\/(mp4|x-m4a|aac)/.test(r.mime)),
        'audio: the manifest and the music file come from the service (m4a as audio/mp4)', mus.map((r) => [r.url.replace(/^.*audio\/online\//, ''), r.status, r.mime]));
      await p.shot('03-rally-practice-land');
      await checkSettings(p, 'rally practice (landscape, nav bar right)', { shot: '04-settings-practice', navRight: 48, scroll: true });
      // ---- a reload mid-race (the service keeps a dropped phone's kart for the idle grace, 15 s): back on the drive screen, gas moves the kart
      await admin(p, 'skip');                                   // practice → countdown → the race
      check(await p.wait("import(new URL('js/store.js', location.href).href).then(({ S }) => S.phase === 'playing')", 20000), 'rally: the race is on', await game(p));
      await sleep(1500);
      await call('Page.reload', {}, p.sessionId);
      const back = await p.wait(`${SCREEN} === 'play' && !!(window.__peRally && window.__peRally.st.serverMe)`, 12000);
      check(back, 'reload mid-race: back on the drive screen within the grace (not the "next game" screen)', await p.eval(`({ screen: ${SCREEN}, variant: (document.querySelector('.ol-lobby') || { dataset: {} }).dataset.variant })`).catch(() => null));
      if (back) {
        await closeRules(p);
        const g1 = await game(p);
        check(g1.playing && g1.phase === 'playing', 'reload mid-race: still a racer', g1);
        const pos = () => p.eval('(() => { const m = window.__peRally.st.serverMe; return m ? { x: m.x, z: m.z } : null; })()');
        const a = await pos();
        await call('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [{ x: 700, y: 300 }] }, p.sessionId);   // hold the gas (right half)
        await sleep(3500);
        const b2 = await pos();
        await call('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] }, p.sessionId);
        const moved = a && b2 ? Math.hypot(b2.x - a.x, b2.z - a.z) : 0;
        check(moved > 3, `reload mid-race: holding the gas moves the kart (${moved.toFixed(1)} m in 3.5 s)`, { a, b: b2 });
        await p.shot('05-rally-after-reload');
      }
      await p.size(390, 844, false);
      await skipRound(p);
    } else if (sc === 'play' && g.id === 'sizzle' && g.phase === 'practice' && !done.sizzle) {
      // ---- Sizzle Cube practice: six flicks, ~1.6 s apart (a cube that rests and cooks between them), then the numbers
      done.sizzle = true;
      await closeRules(p);
      check(await p.wait('!!(window.__peSizzle && window.__peSizzle.stats().predictor)', 20000), 'sizzle: the own pan runs the predictor', await p.eval('window.__peSizzle && window.__peSizzle.stats()').catch(() => null));
      for (let i = 0; i < 6; i++) { await p.eval("import(new URL('js/sensors.js', location.href).href).then((m) => { m.injectFlick(1.9); return true; })"); await sleep(1600); }
      await sleep(1500);
      const st = await p.eval('window.__peSizzle.stats()');
      log('sizzle', JSON.stringify(st));
      check(st.flicks === 6 && st.serverTosses === 6 && !st.pending, 'sizzle: every flick tossed once by the service', st);
      check(st.predictor && st.predictor.p95 * 30 < 2 && st.predictor.snaps === 0, 'sizzle: the prediction needs only small corrections (p95 < 2 cm, no snaps)', st.predictor);
      await p.shot('02b-sizzle-practice');
    } else if (sc === 'play' && g.id !== 'rally' && done.results && ['practice', 'countdown', 'playing'].includes(g.phase)) {
      await skipRound(p);            // the round results were seen: the other games need not be played out
    } else if (sc === 'play' && g.phase === 'practice' && !g.closedRules) {
      await closeRules(p);
      await sleep(1000);
    } else if (sc === 'pick' && !done.pick) {
      done.pick = true;
      await checkCountdown(p, 'pick', 3200);
      await p.shot('02-pick');
    } else if (sc === 'results' && !done.results && g.round < g.rounds) {
      done.results = true;
      await checkCountdown(p, 'results', 4200);
      await p.shot('05-results');
      await checkSettings(p, 'results', { shot: '06-settings-results' });
      await checkCountdown(p, 'results', 2200);
      const stalls = await p.eval('window.__stalls');
      check(!stalls.some((x) => x.screen === 'results' || x.screen === 'pick'), 'no timer stalls on the between-round screens', stalls);
      if (!done.rally) {
        // a reload between rounds (a stale tab picks up the new page): the phone still plays the next round
        done.reload = true;
        await call('Page.reload', {}, p.sessionId);
        check(await p.wait(`['results', 'pick', 'play'].includes(${SCREEN}) && !!window.__peGameAudio`, 20000), 'reload between rounds: back in the game', await p.eval(SCREEN).catch(() => null));
        check(await p.wait(`['pick', 'play'].includes(${SCREEN})`, 30000), 'reload between rounds: the next round includes this phone', await p.eval(SCREEN).catch(() => null));
      }
    } else if (sc === 'opodium') {
      done.podium = true;
      await checkCountdown(p, 'opodium', 4200);
      await p.shot('07-podium');
      await checkSettings(p, 'podium', { shot: '08-settings-podium' });
    }
    await sleep(250);
  }
  check(done.results && done.pick && done.rally && done.podium, 'the rotation went round: results, kart pick, Rally practice, podium', done);

  // a newer page on the server: the "new version, tap to reload" pill (pageversion.js) is offered, never a reload by itself
  const pv = await p.eval(`(async () => {
    const m = await import(new URL('js/pageversion.js', location.href).href);
    const real = window.fetch;
    window.fetch = (u, o) => (String(u).includes('vcheck=') ? Promise.resolve(new Response('<script type="importmap" data-v="ffffffffff">{}</script>', { status: 200 })) : real(u, o));
    await m.checkPageVersion(true);
    window.fetch = real;
    await new Promise((r) => setTimeout(r, 300));
    const bar = document.querySelector('.update-bar');
    return { st: m.pageVersionState(), bar: bar ? { text: bar.textContent, hidden: bar.hidden } : null };
  })()`);
  check(pv.st.newer === 'ffffffffff' && pv.bar && !pv.bar.hidden && /New version|新版本/.test(pv.bar.text), 'new version: the reload pill is offered on the podium', pv);
  await p.shot('09-update-pill');
  // the next rotation: the pill waits while this phone plays a round, and the page never reloaded by itself
  check(await p.wait(`['play', 'pick'].includes(${SCREEN})`, 30000), 'the next rotation starts', await p.eval(SCREEN).catch(() => null));
  if (await p.wait(`${SCREEN} === 'play'`, 45000)) check(await p.eval("!!window.__peGameAudio && document.querySelector('.update-bar').hidden"), 'new version: no reload by itself, the pill waits during the round');
  log('timer stalls', JSON.stringify(await p.eval('window.__stalls')));
  await p.close();
} catch (e) {
  failed++; console.log('FAIL  ' + (e && e.stack || e));
} finally {
  stop();
}
if (pageErrors.length) console.log('page errors:\n  ' + pageErrors.slice(0, 8).join('\n  '));
check(!pageErrors.length, 'no page errors');
console.log(`online-real: ${passed} passed, ${failed} failed (screenshots: ${out})`);
process.exit(failed ? 1 : 0);
