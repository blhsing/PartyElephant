// The phone's rotation podium in online mode (js/online/podium.js: the browser TV view's podium on the phone, css/tv.css "Phone podium"),
// in headless Chrome or Edge (DevTools protocol, no library) against web/test/online-stub.mjs (started here):
//   - portrait 390 x 844, the player 5th of 7: the TV's podium screen, the three winners with their avatars (3D on Standard graphics,
//     the pictures on Basic), the reveal 3rd → 2nd → 1st on the TV's timing with the confetti on the 1st, the next rotation's countdown
//     ticking on the phone, "You came 5th" and the player's Top-10 row, a host caption over the stage;
//   - landscape 844 x 390, the player 1st: the "You" badge on the winner's pill, no own-place card, the Top 10 beside the stage;
//   - Basic graphics: no WebGL canvas, the TV's full-body pictures, no confetti.
// Screenshots go to <out> (default .local/shots/podium): reveal stages in both orientations, Basic, zh-TW.
//   node web/test/online-podium-test.mjs [out]     (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.resolve(process.argv[2] || path.join(here, '..', '..', '.local', 'shots', 'podium'));
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('online-podium: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
fs.mkdirSync(out, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const srvPort = 47700 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(here, 'online-stub.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9800 + Math.floor(Math.random() * 400);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-podium-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11',
  '--enable-unsafe-swiftshader', '--disable-background-timer-throttling', '--disable-renderer-backgrounding', '--autoplay-policy=no-user-gesture-required', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const base = `http://127.0.0.1:${srvPort}`;
for (let i = 0; i < 50; i++) { try { if ((await fetch(base + '/__stub/log')).ok) break; } catch { /* */ } await sleep(100); }
const ctl = async (p, body) => (await fetch(base + '/__stub/' + p, body ? { method: 'POST', body: JSON.stringify(body) } : {})).json();

const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map();
const pageErrors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') pageErrors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  else if (m.method === 'Runtime.consoleAPICalled' && (m.params.type === 'warning' || m.params.type === 'error')) {
    const s = m.params.args.map((a) => a.value ?? a.description).join(' ');
    if (/podium/i.test(s)) console.log('  console.' + m.params.type + ': ' + s.slice(0, 400));
  }
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let failed = 0, passed = 0;
const check = (ok, what, got) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (got !== undefined ? '  got ' + JSON.stringify(got).slice(0, 500) : '')); } return ok; };

const PHONE_UA = 'Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
async function open(url, { w = 390, hgt = 844 } = {}) {
  const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
  const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
  await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
  await call('Emulation.setUserAgentOverride', { userAgent: PHONE_UA }, sessionId);
  const page = { targetId, sessionId };
  page.size = (width, height) => call('Emulation.setDeviceMetricsOverride', { width, height, deviceScaleFactor: 2, mobile: true, screenOrientation: width > height ? { type: 'landscapePrimary', angle: 90 } : { type: 'portraitPrimary', angle: 0 } }, sessionId);
  await page.size(w, hgt);
  await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
  await call('Page.navigate', { url }, sessionId);
  page.eval = async (expr, gesture = false) => {
    const r = await call('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true, userGesture: gesture }, sessionId);
    if (r.exceptionDetails) throw new Error('eval: ' + (r.exceptionDetails.exception?.description || r.exceptionDetails.text));
    return r.result.value;
  };
  page.wait = async (expr, ms = 8000) => { const t0 = Date.now(); while (Date.now() - t0 < ms) { try { if (await page.eval(expr)) return true; } catch { /* loading */ } await sleep(80); } return false; };
  page.shot = async (name) => { const { data } = await call('Page.captureScreenshot', { format: 'png' }, sessionId); fs.writeFileSync(path.join(out, name + '.png'), Buffer.from(data, 'base64')); };
  page.goto = (u) => call('Page.navigate', { url: u }, sessionId);
  page.close = () => call('Target.closeTarget', { targetId });
  return page;
}
const screen = "document.getElementById('screen') && document.getElementById('screen').dataset.screen";
const revealedQ = "[...document.querySelectorAll('.ol-tvpod .tv-winner:not(.is-empty)')].filter((w) => w.dataset.revealed === '1').map((w) => +w.dataset.rank).sort()";
const countdownQ = "(() => { const m = /(\\d+)/.exec((document.querySelector('.ol-tvpod .tv-foot-right') || {}).textContent || ''); return m ? +m[1] : null; })()";

// seven players: bots and people, the phone's player placed by `meRank`
const ROSTER = (me, meRank) => {
  const others = [
    { id: 2, name: 'Bot Holly', avatarId: 'f-cute-02', isBot: true, slot: 1 },
    { id: 5, name: 'Chen Mei', avatarId: 'f-cool-03', slot: 4 },
    { id: 3, name: 'Bot Ivy', avatarId: 'm-evil-01', isBot: true, slot: 2 },
    { id: 6, name: 'Alexandra', avatarId: 'f-evil-04', slot: 5 },
    { id: 7, name: '王小明', avatarId: 'm-cute-05', slot: 6 },
    { id: 8, name: 'Christopher', avatarId: 'm-cool-07', slot: 7 },
  ];
  const order = others.slice();
  order.splice(meRank - 1, 0, { ...me });
  const pts = [703, 698, 693, 148, 118, 113, 108];
  return order.map((p, i) => ({ connected: true, playing: false, joinSeq: p.id, ...p, rank: i + 1, points: pts[i] }));
};

try {
  const p = await open(`${base}/PartyElephant/`);
  check(await p.wait(`${screen} === 'signin'`, 10000), 'phone: the sign-in screen');
  // Standard graphics (the 3D avatars) for the first run
  await p.eval("localStorage.setItem('pe.gfx', 'standard'), window.__peShots = true, true");
  await p.eval("(() => { const f = document.querySelector('form.ol-signin-form'); f.querySelector('#ol-account').value = '902216'; f.querySelector('#ol-password').value = 'pw'; f.requestSubmit(); return true; })()", true);
  check(await p.wait(`${screen} === 'olobby'`, 10000), 'sign-in → the online lobby');
  const me = (await ctl('log')).players.find((x) => x.key === 'tmc:902216');
  await p.eval("document.body.dispatchEvent(new PointerEvent('pointerdown', { bubbles: true })), true", true);   // unlocks the audio and voice

  // ---------------------------------------------------------------- 1. portrait, 5th
  await ctl('state', { phase: 'roundResults', round: 3, rounds: 3, lastRound: true, phaseEndsIn: 5, lastResults: { round: 3, minigameId: 'rally', placements: [] }, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 5) });
  await p.wait(`${screen} === 'results'`);
  // (30 s instead of the service's 20: room for the slow screenshots before the countdown check)
  await ctl('state', { phase: 'podium', phaseEndsIn: 30, phaseEndsMs: 30000, lastResults: null, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 5) });
  check(await p.wait(`${screen} === 'opodium'`), 'the rotation podium screen', await p.eval(screen));
  const t0 = Date.now();
  check(await p.wait("!!document.querySelector('.ol-tvpod .tv.ol-tvpod-root .tv-page .tv-podium-stage') && !document.querySelector('.ol-tvpod-root[data-loading]')"), 'the TV podium (tv/screens.js podiumScreen) is mounted in the phone screen, tv.css loaded');
  check(await p.eval("getComputedStyle(document.querySelector('.ol-tvpod-root')).position") === 'relative', 'the TV root is embedded (not the fixed full-screen overlay)');
  check(await p.eval("document.querySelector('.ol-tvpod-root').dataset.orient") === 'portrait', 'portrait layout at 390 x 844');
  const names = await p.eval("[...document.querySelectorAll('.ol-tvpod .tv-winner:not(.is-empty)')].map((w) => [+w.dataset.rank, w.querySelector('.tv-name').textContent, w.querySelector('.tv-winner-points').textContent, w.dataset.avatar])");
  check(JSON.stringify(names.sort()) === JSON.stringify([[1, 'Bot Holly', '703 pts', 'f-cute-02'], [2, 'Chen Mei', '698 pts', 'f-cool-03'], [3, 'Bot Ivy', '693 pts', 'm-evil-01']]), 'the top 3 with names, points and their avatars', names);
  check(await p.eval("document.querySelectorAll('.ol-tvpod .tv-winner .tv-winner-body > img').length") === 3, 'every winner has the TV\'s full-body picture (the 2D fallback under the 3D avatar)');
  // the reveal on the TV's timing (0.7 / 2.4 / 4.3 s after the phase starts)
  const r0 = await p.eval(revealedQ);
  check(r0.length === 0, 'reveal: nobody shown at the start', r0);
  await p.shot('portrait-0-start');
  // (a screenshot with WebGL in SwiftShader can take seconds: the stage shots are best effort, the checks read the page's own log)
  await p.wait(`${revealedQ}.length === 1`, 4000);
  await p.shot('portrait-1-third');
  await p.wait(`${revealedQ}.length === 2`, 4000);
  await p.shot('portrait-2-second');
  await p.wait(`${revealedQ}.length === 3`, 4000);
  check(JSON.stringify(await p.eval(revealedQ)) === '[1,2,3]', 'all three places shown');
  // the page's own clock: each place on the TV's timing (tv/screens.js PODIUM_REVEAL 0.7 / 2.4 / 4.3 s after the phase began), the
  // confetti with the winner
  const log1 = (await p.eval('window.__pePodiumStats()')).revealLog;
  const ranks1 = log1.filter((x) => x.rank), conf1 = log1.find((x) => x.confetti);
  check(ranks1.map((x) => x.rank).join() === '3,2,1', 'reveal order: 3rd, 2nd, then the winner', log1);
  // (never early; "late" only by however long a screenshot held the page)
  check(ranks1.length === 3 && ranks1[0].age >= 0.7 && ranks1[1].age >= 2.4 && ranks1[2].age >= 4.3 && ranks1[2].age < 8,
    'reveal timing: 3rd at 0.7 s, 2nd at 2.4 s, 1st at 4.3 s', log1);
  check(conf1 && conf1.age === ranks1[2].age, 'the confetti starts with the winner, not before', log1);
  void t0;
  check(await p.wait("!document.querySelector('.ol-tvpod .tv-confetti').hidden && document.querySelectorAll('.ol-tvpod .tv-confetti > i').length > 10", 1500), 'the confetti with the winner');
  // the 3D avatars (Standard graphics): every winner drawn by podium3d.js, revealed, cheering
  check(await p.wait("document.querySelectorAll('.ol-tvpod .tv-winner[data-av3d=\"1\"]').length === 3", 8000), '3D: the three winners are 3D avatars (the pictures hidden)', await p.eval("[...document.querySelectorAll('.ol-tvpod .tv-winner')].map((w) => w.dataset.av3d)"));
  const st = await p.eval("window.__pePodiumStats ? window.__pePodiumStats() : null");
  check(st && st.level !== 'light' && st.v3d && st.v3d.avatars.length === 3 && st.v3d.avatars.every((a) => a.revealed), '3D: three avatars loaded and revealed', st);
  check(st && st.v3d && st.v3d.avatars.find((a) => a.rank === 1 && ['dance', 'cheer', 'win', 'taunt', 'fist_pump'].includes(a.clip)), '3D: the winner celebrates (victory clip)', st && st.v3d);
  const px = await p.eval("(() => { const c = document.querySelector('.ol-tvpod-3d'); const w = document.querySelector('.tv-winner[data-rank=\"1\"] .tv-winner-body').getBoundingClientRect(), r = c.getBoundingClientRect(); const g = c.getContext('webgl2') || c.getContext('webgl'); const s = c.width / r.width; const x = Math.round((w.left - r.left + w.width / 2) * s), y = Math.round(c.height - (w.top - r.top + w.height * 0.55) * s); const b = new Uint8Array(4 * 21); let n = 0; for (let k = -10; k <= 10; k++) { const o = new Uint8Array(4); g.readPixels(x + k * 2, y, 1, 1, g.RGBA, g.UNSIGNED_BYTE, o); if (o[3] > 0) n++; } return n; })()");
  check(px > 4, '3D: the winner\'s avatar is drawn in its box (pixels in the canvas)', px);
  await sleep(900);
  await p.shot('portrait-3-winner');
  // the player's own place: 5th
  const you = await p.eval("(() => { const c = document.querySelector('.ol-tvpod .ol-own-place'); return c && !c.hidden ? c.textContent : null; })()");
  check(you && /You came 5th/.test(you) && /118 pts/.test(you), 'own place: "You came 5th · 118 pts"', you);
  check(await p.eval("(() => { const r = document.querySelector('.ol-tvpod .tv-top-row[data-me=\"1\"]'); return r && r.querySelector('.tv-num').textContent === '5' && !!r.querySelector('.ol-you-badge'); })()"), 'own place: the player\'s Top-10 row is marked');
  check(await p.eval("document.querySelectorAll('.ol-tvpod .tv-top-row').length") === 4, 'the Top 10 lists places 4-7');
  // the countdown ticks on the phone with no new state
  const c0 = await p.eval(countdownQ);
  await sleep(2100);
  const c1 = await p.eval(countdownQ);
  const left = await p.eval("(async () => { const s = await import(new URL('js/store.js', location.href).href); return s.phaseSecondsLeft(); })()");
  check(c0 != null && c1 != null && c0 - c1 >= 2 && c0 <= 30 && Math.abs(c1 - left) <= 1, 'the next rotation\'s countdown ticks on the phone (the TV\'s footer chip)', [c0, c1, left]);
  // a host line: the caption floats over the stage
  await ctl('send', { t: 'say', seat: 'pbp', clip: 'line-020', text: 'Bot Holly takes the rotation! What a finish!', ms: 4000 });
  check(await p.wait("!!document.querySelector('.ol-tvpod .ol-tvpod-cap .ol-cap.ol-on')"), 'the host caption shows in the podium\'s caption slot');
  await sleep(500);
  await p.shot('portrait-4-caption');
  // nothing overflows the phone
  const over = await p.eval("(() => { const W = innerWidth, H = innerHeight; return [...document.querySelectorAll('.ol-tvpod .tv-winner-label, .ol-tvpod .tv-top-row, .ol-tvpod .ol-own-place, .ol-tvpod .tv-foot-chip, .ol-tvpod .tv-head')].filter((e) => { const r = e.getBoundingClientRect(); return r.width && (r.left < -1 || r.right > W + 1 || r.top < -1 || r.bottom > H + 1); }).map((e) => e.className); })()");
  check(over.length === 0, 'portrait: every label, row, card and chip is on screen', over);

  // ---------------------------------------------------------------- 2. landscape, the player wins
  await ctl('state', { phase: 'lobby', round: 0, minigame: null, phaseEndsIn: null, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 5).map((x) => ({ ...x, rank: 0, points: 0 })) });
  await p.wait(`${screen} === 'olobby'`);
  await p.size(844, 390);
  await sleep(300);
  await ctl('state', { phase: 'podium', phaseEndsIn: 20, phaseEndsMs: 20000, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 1) });
  check(await p.wait(`${screen} === 'opodium'`), 'landscape: the podium again');
  const tl = Date.now();
  check(await p.wait("document.querySelector('.ol-tvpod-root') && document.querySelector('.ol-tvpod-root').dataset.orient === 'landscape'"), 'landscape layout at 844 x 390');
  check(await p.eval(revealedQ + '.length') === 0, 'landscape: the reveal starts over for a new podium');
  await p.wait(`${revealedQ}.length === 2`, 4000);
  await sleep(200);
  await p.shot('landscape-2-second');
  await p.wait(`${revealedQ}.length === 3`, 4000);
  const log2 = (await p.eval('window.__pePodiumStats()')).revealLog;
  const ranks2 = log2.filter((x) => x.rank);
  check(ranks2.map((x) => x.rank).join() === '3,2,1' && ranks2[2].age >= 4.3, 'landscape: 3rd, 2nd, then the winner', log2);
  void tl;
  await p.wait("document.querySelectorAll('.ol-tvpod .tv-winner[data-av3d=\"1\"]').length === 3", 8000);
  await sleep(1200);
  await p.shot('landscape-3-winner');
  check(await p.eval("(() => { const w = document.querySelector('.ol-tvpod .tv-winner[data-me=\"1\"]'); return w && w.dataset.rank === '1' && !!w.querySelector('.ol-you-badge'); })()"), 'landscape: the player\'s winner pill has the "You" badge');
  check(await p.eval("document.querySelector('.ol-tvpod .ol-own-place').hidden"), 'on the podium: no own-place card');
  const lay = await p.eval("(() => { const s = document.querySelector('.ol-tvpod .tv-podium-stage').getBoundingClientRect(), r = document.querySelector('.ol-tvpod .tv-top-ten').getBoundingClientRect(); return { stageRight: s.right, railLeft: r.left }; })()");
  check(lay.railLeft >= lay.stageRight - 1, 'landscape: the Top 10 beside the stage (the TV\'s columns)', lay);
  const overL = await p.eval("(() => { const W = innerWidth, H = innerHeight; return [...document.querySelectorAll('.ol-tvpod .tv-winner-label, .ol-tvpod .tv-top-row, .ol-tvpod .tv-foot-chip, .ol-tvpod .tv-head')].filter((e) => { const r = e.getBoundingClientRect(); return r.width && (r.left < -1 || r.right > W + 1 || r.top < -1 || r.bottom > H + 1); }).map((e) => e.className); })()");
  check(overL.length === 0, 'landscape: everything on screen', overL);
  // a language switch rebuilds the screen without replaying the reveal
  await p.eval("(async () => { const b = await import(new URL('js/screens-game.js', location.href).href); b.switchLang('zh-TW'); return true; })()").catch(() => null);
  await sleep(700);
  const zh = await p.eval("(document.querySelector('.ol-tvpod .tv-heading .tv-title') || {}).getAttribute ? document.querySelector('.ol-tvpod .tv-heading .tv-title').getAttribute('aria-label') : null");
  if (zh === '恭喜得獎者！') {
    check((await p.eval(revealedQ)).length === 3, 'zh-TW: the rebuilt screen keeps the places shown (no replayed reveal)');
    await sleep(400);
    await p.shot('landscape-zh');
    await p.eval("(async () => { const b = await import(new URL('js/screens-game.js', location.href).href); b.switchLang('en'); return true; })()").catch(() => null);
  }

  // ---------------------------------------------------------------- 3. Basic graphics: the pictures, no 3D, no confetti
  await ctl('state', { phase: 'lobby', round: 0, minigame: null, phaseEndsIn: null, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 5).map((x) => ({ ...x, rank: 0, points: 0 })) });
  await p.wait(`${screen} === 'olobby'`);
  await p.eval("localStorage.setItem('pe.gfx', 'light'), true");
  await p.size(390, 844);
  await ctl('state', { phase: 'podium', phaseEndsIn: 20, phaseEndsMs: 20000, players: ROSTER({ ...me, avatarId: 'm-cool-02' }, 2) });
  await p.wait(`${screen} === 'opodium'`);
  await p.wait(`${revealedQ}.length === 3`, 6000);
  await sleep(700);
  check(!(await p.eval("!!document.querySelector('.ol-tvpod-3d')")), 'Basic: no WebGL canvas');
  check(await p.eval("document.querySelector('.ol-tvpod-root').dataset.effects") === 'low', 'Basic: the TV\'s low effects (no idle bob)');
  check(await p.eval("[...document.querySelectorAll('.ol-tvpod .tv-winner-body > img')].every((i) => getComputedStyle(i).visibility === 'visible' && i.complete && i.naturalWidth > 0)"), 'Basic: the TV\'s full-body pictures show');
  check(await p.eval("document.querySelector('.ol-tvpod .tv-confetti').hidden"), 'Basic: no confetti');
  check(await p.eval("(() => { const w = document.querySelector('.ol-tvpod .tv-winner[data-me=\"1\"]'); return !!w && w.dataset.rank === '2'; })()"), 'Basic: the player 2nd, marked on the podium');
  await p.shot('portrait-basic');
  await p.eval("localStorage.removeItem('pe.gfx'), true");

  check(pageErrors.length === 0, 'no page exceptions', pageErrors);
  await p.close();
} catch (e) {
  failed++;
  console.log('FAIL  ' + (e && e.stack || e));
} finally {
  stop();
}
console.log(`online-podium: ${passed} passed, ${failed} failed (shots: ${out})`);
process.exit(failed ? 1 : 0);
