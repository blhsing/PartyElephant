// The full kart models carry over from the practice to the race (Jingle Rally and Jingle Pop), against the REAL online service
// (src/PartyElephant.Online, Development, dev accounts, bots fill the field), in headless Chrome or Edge (DevTools protocol, no library).
// Real phone report: "the actual race after a practice session has loaded all models still renders all karts as crude models at race
// start". The practice and the race are separate games: when the race's road (Rally: track, mirroring, night, sunset) or arena (Pop: arena,
// player count) differs from the practice's, the drive screen builds a new renderer with a new WebGL context, and every glb loaded in the
// practice had to come again (one at a time) while the light karts stood in.
// What is checked, for each game:
//   - the practice draws every kart and driver as its full model (glb car, avatar) once loaded;
//   - the first frame of the race's renderer (a new one or the practice's) draws no light kart and no simple driver for what the practice had
//     loaded, and from the start of the race on (the countdown preloaded every racer) no light kart and no simple driver at all.
// The per-frame counts come from models3d.js (globalThis.__peKartLog). Screenshots and the service log go to <out>.
//   node web/test/kart-carryover-test.mjs [out]     (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path, DOTNET=path)
import { spawn, spawnSync } from 'node:child_process';
import fs from 'node:fs';
import net from 'node:net';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.resolve(here, '..', '..');
const out = path.resolve(process.argv[2] || path.join(repo, '.local', 'shots', 'kart-carryover'));
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('kart-carryover: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const dotnet = process.env.DOTNET || (fs.existsSync('C:/Program Files/dotnet/dotnet.exe') ? 'C:/Program Files/dotnet/dotnet.exe' : 'dotnet');
fs.mkdirSync(out, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const freePort = () => new Promise((res) => { const s = net.createServer(); s.listen(0, '127.0.0.1', () => { const p = s.address().port; s.close(() => res(p)); }); });
const t0 = Date.now();
const log = (...a) => { if (process.env.VERBOSE) console.log(((Date.now() - t0) / 1000).toFixed(1).padStart(6), ...a); };

// ---------------------------------------------------------------- the service
const proj = path.join(repo, 'src', 'PartyElephant.Online', 'PartyElephant.Online.csproj');
const b = spawnSync(dotnet, ['build', proj, '-c', 'Debug', '--nologo', '-v', 'q'], { encoding: 'utf8' });
if (b.error) { console.log('kart-carryover: SKIPPED (no dotnet: ' + b.error.message + ')'); process.exit(0); }
if (b.status !== 0) { console.log('kart-carryover: FAIL build\n' + (b.stdout || '').slice(-2000)); process.exit(1); }
const bin = path.join(repo, 'src', 'PartyElephant.Online', 'bin', 'Debug', 'net10.0', process.platform === 'win32' ? 'PartyElephant.Online.exe' : 'PartyElephant.Online');
const data = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-carryover-'));
// the two kart games only, 6 players (bots fill up), a short practice cap; Rally one lap
fs.writeFileSync(path.join(data, 'online-settings.json'), JSON.stringify({ minPlayers: 6, practiceCapSeconds: 90, podiumSeconds: 8, idleGraceSeconds: 15, minigames: ['rally', 'pop'], rallyLaps: 1, voiceEnabled: false }));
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
if (!up) { console.log('kart-carryover: FAIL the service did not start (see ' + path.join(out, 'service.log') + ')'); svc.kill(); process.exit(1); }

// ---------------------------------------------------------------- the browser
const cdpPort = await freePort();
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-carryover-prof-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${cdpPort}`, `--user-data-dir=${prof}`, '--no-first-run', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { svc.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${cdpPort}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
const pageErrors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') pageErrors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let failed = 0, passed = 0;
const check = (ok, what, got) => { if (ok) { passed++; console.log('  ok  ' + what); } else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got).slice(0, 800) : '')); } return ok; };

const PHONE_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
async function open(url) {
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: PHONE_UA }, sessionId);
  await call('Emulation.setDeviceMetricsOverride', { width: 390, height: 844, deviceScaleFactor: 2, mobile: true }, sessionId);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  await call('Page.navigate', { url }, sessionId);
  const page = { targetId, sessionId };
  page.eval = async (expr) => {
    const r = await call('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true }, sessionId);
    if (r.exceptionDetails) throw new Error('eval: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
    return r.result.value;
  };
  page.wait = async (expr, ms = 8000) => { const s = Date.now(); while (Date.now() - s < ms) { try { if (await page.eval(expr)) return true; } catch { /* loading */ } await sleep(100); } return false; };
  page.shot = async (name) => { const { data: d } = await call('Page.captureScreenshot', { format: 'jpeg', quality: 70 }, sessionId); fs.writeFileSync(path.join(out, name + '.jpg'), Buffer.from(d, 'base64')); };
  page.close = () => call('Target.closeTarget', { targetId });
  page.size = (width, height, landscape) => call('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 2, mobile: true, screenOrientation: landscape ? { type: 'landscapePrimary', angle: 90 } : { type: 'portraitPrimary', angle: 0 } }, sessionId);
  return page;
}
const SCREEN = "(document.getElementById('screen') && document.getElementById('screen').dataset.screen)";
const admin = (p, what) => p.eval(`fetch('api/online/admin/${what}', { method: 'POST', headers: { 'X-PE': '1' }, credentials: 'same-origin' }).then((r) => r.status)`);
const closeRules = (p) => p.eval("(() => { const x = document.querySelector('.sheet:not(.settings) .sheet-x button, .sheet:not(.settings) .sheet-x label'); if (x) x.click(); return true; })()");
const game = (p) => p.eval(`import(new URL('js/store.js', location.href).href).then(({ S }) => ({ id: S.st && S.st.minigame && S.st.minigame.id, phase: S.phase, round: S.st && S.st.round, playing: !!(S.st && S.st.playing) }))`);
/** The per-frame kart log of models3d.js, each record stamped with the phase it was drawn in. */
const startLog = (p) => p.eval(`import(new URL('js/store.js', location.href).href).then(({ S }) => {
  const a = []; a.push = function (r) { r.phase = S.phase; r.at = Math.round(performance.now()); return Array.prototype.push.call(this, r); };
  window.__peKartLog = a; return true; })`);
const kartLog = (p) => p.eval('window.__peKartLog.slice()');
const cacheStats = (p) => p.eval("import(new URL('js/modelcache.js', location.href).href).then((m) => m.modelCacheStats())");
const HOOK = { rally: '__peRally', pop: '__pePop' };
async function skipRound(p) {
  const g0 = await game(p);
  for (let i = 0; i < 6; i++) {
    await admin(p, 'skip');
    await sleep(1200);
    const g = await game(p);
    if (g.round !== g0.round || !['practice', 'countdown', 'playing', 'pick'].includes(g.phase)) return;
  }
}

/** One kart game: its practice loads everything, then the countdown and the race start. */
async function practiceToRace(p, gid) {
  await p.size(844, 390, true);
  await sleep(500);
  await closeRules(p);
  const hook = HOOK[gid];
  check(await p.wait(`!!(window.${hook} && window.${hook}.st.renderer)`, 30000), `${gid} practice: a renderer is up`);
  const kind = await p.eval(`window.${hook}.st.renderer.kind`);
  check(kind !== '2d', `${gid} practice: the 3D view`, kind);
  await startLog(p);
  const cs0 = await cacheStats(p);
  check(cs0.game === gid || cs0.game === null, `${gid} practice: the model cache holds this game's models only`, cs0);
  // the practice loads every model it draws: wait until a stretch of frames has no light kart and no simple driver
  const loaded = await p.wait(`(() => { const l = window.__peKartLog; if (l.length < 20) return false; const t = l.slice(-15); return t.every((r) => r.phase === 'practice' && r.light === 0 && r.simple === 0); })()`, 90000);
  const prac = (await kartLog(p)).filter((r) => r.phase === 'practice');
  const last = prac[prac.length - 1] || {};
  check(loaded, `${gid} practice: every kart and driver drawn as its full model once loaded (${last.karts} karts, ${last.avatars} avatars)`, prac.slice(-3));
  await p.shot(`${gid}-1-practice`);
  const cs1 = await cacheStats(p);
  check(cs1.game === gid && cs1.ready > 0, `${gid} practice: the loaded models are kept for the race (${cs1.ready} records, ${cs1.images} images)`, cs1);
  const pracInst = last.inst;
  const pracKarts = Math.max(0, ...prac.slice(-15).map((r) => r.karts + r.light));
  // the race on another road / arena (drawn from the race's seed on the real service, so only sometimes): the screen takes the practice's
  // for another one, and the race's first full view rebuilds the renderer
  await p.eval(`(window.${hook}.st.modelKey = 'practice-road-forced-other', true)`);
  // the admin's skip: the practice ends, the countdown and the race follow
  await admin(p, 'skip');
  check(await p.wait("import(new URL('js/store.js', location.href).href).then(({ S }) => S.phase === 'playing')", 30000), `${gid}: the race is on`, await game(p));
  // the race's first seconds: at least 40 frames drawn in it (a new renderer on a software-GL page takes a while to build)
  await p.wait(`window.__peKartLog.filter((r) => r.phase === 'playing').length >= 40`, 40000);
  await p.shot(`${gid}-2-race`);
  const recs = (await kartLog(p)).filter((r) => r.phase === 'countdown' || r.phase === 'playing');
  const insts = [...new Set(recs.map((r) => r.inst))];
  const rebuilt = insts.some((i) => i !== pracInst);
  check(rebuilt, `${gid}: the race's renderer is a new one (another road / arena)`, insts);
  console.log(`      ${gid}: ${pracKarts} karts in the practice, ${Math.max(0, ...recs.map((r) => r.karts + r.light))} in the race`);
  // the first frame of every renderer after the practice: the karts and drivers the practice had loaded are full models at once
  for (const i of insts) {
    const first = recs.find((r) => r.inst === i);
    const allowed = Math.max(0, first.karts + first.light - pracKarts);
    check(first.light <= allowed && first.simple <= allowed, `${gid}: the first ${first.phase} frame of ${i === pracInst ? 'the practice\'s' : 'a new'} renderer draws what the practice loaded as full models (${first.light} light karts, ${first.simple} simple drivers)`, first);
  }
  const race = recs.filter((r) => r.phase === 'playing');
  const firstRace = race.slice(0, 10);
  check(firstRace.length > 0 && firstRace.every((r) => r.light === 0 && r.simple === 0), `${gid}: the race's first frames draw no light kart and no simple driver`, firstRace);
  const anyLight = race.filter((r) => r.light || r.simple);
  check(!anyLight.length, `${gid}: no light kart or simple driver anywhere in the race's first seconds`, anyLight.slice(0, 4));
  log(gid, 'countdown/race frames', recs.length, 'instances', insts);
  await p.eval('(window.__peKartLog = null, true)');
  await p.size(390, 844, false);
  return rebuilt;
}

try {
  const p = await open(base);
  check(await p.wait(`${SCREEN} === 'signin'`, 15000), 'phone: the sign-in screen', await p.eval(SCREEN).catch(() => null));
  await p.eval(`(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = '902216'; f.querySelector('#ol-password').value = 'pw'; f.requestSubmit(); return true; })()`);
  check(await p.wait(`${SCREEN} === 'join'`, 15000), 'a new account: the join screen', await p.eval(SCREEN).catch(() => null));
  await p.eval("(() => { document.querySelector('.av-cell:not(.taken)').click(); return true; })()");
  await sleep(300);
  await p.eval("(() => { const b = [...document.querySelectorAll('.screen.join .btn.green, .screen.join button.green')].pop(); b.click(); return true; })()");
  check(await p.wait(`['play', 'pick'].includes(${SCREEN})`, 20000), 'joined: the rotation starts', await p.eval(SCREEN).catch(() => null));

  const done = {};
  const end = Date.now() + 10 * 60 * 1000;
  while (Date.now() < end && !(done.rally && done.pop)) {
    const sc = await p.eval(SCREEN).catch(() => null);
    const g = await game(p).catch(() => ({}));
    if (sc === 'play' && (g.id === 'rally' || g.id === 'pop') && g.phase === 'practice' && !done[g.id]) {
      done[g.id] = true;
      await practiceToRace(p, g.id);
      await skipRound(p);
    } else if (sc === 'play' && ['practice', 'countdown', 'playing'].includes(g.phase) && done[g.id]) {
      await skipRound(p);
    }
    await sleep(300);
  }
  check(done.rally && done.pop, 'both kart games were played: Rally and Pop', done);
  // out of the kart games (the rotation's podium, the lobby): the cache is released
  if (await p.wait(`['opodium', 'olobby'].includes(${SCREEN})`, 60000)) {
    await sleep(500);
    const cs = await cacheStats(p);
    check(cs.game === null && cs.records === 0 && cs.images === 0, 'after the kart games (podium): the model cache is released', cs);
  } else check(false, 'the podium after the kart games', await p.eval(SCREEN).catch(() => null));
  await p.close();
} catch (e) {
  failed++; console.log('FAIL  ' + (e && e.stack || e));
} finally {
  stop();
}
if (pageErrors.length) console.log('page errors:\n  ' + pageErrors.slice(0, 8).join('\n  '));
check(!pageErrors.length, 'no page errors');
console.log(`kart-carryover: ${passed} passed, ${failed} failed (screenshots: ${out})`);
process.exit(failed ? 1 : 0);
