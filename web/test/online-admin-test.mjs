// The online admin UI (src/PartyElephant.Online/wwwroot-admin/) in headless Chrome or Edge (DevTools protocol, no library) against
// tools/online-admin-mock.mjs (started here):
//   - not signed in: the TMC sign-in form; a wrong password shows the error; a non-admin sees "not authorised" and can sign out;
//   - the admin gets the console: live view (rotation, minigame, phase, players with ping and status, bots), refreshed every 2 s;
//   - settings: a changed value marks the form dirty, Save sends one PUT with the contract's fields, the mock keeps them; an out-of-range
//     value is refused before sending;
//   - skip: the confirm dialog; Cancel sends nothing, Confirm sends one POST /admin/skip;
//   - players: search, profile, ban with a confirm; health cards; the export link; the language toggle (zh-TW / en);
//   - no page errors. Screenshots go to .local/shots/admin/ (SHOTS=dir to override).
//   node web/test/online-admin-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const repo = path.join(here, '..', '..');
const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
if (!exe) { console.log('online-admin: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const shots = process.env.SHOTS || path.join(repo, '.local', 'shots', 'admin');
fs.mkdirSync(shots, { recursive: true });

const srvPort = 48100 + Math.floor(Math.random() * 90);
const srv = spawn(process.execPath, [path.join(repo, 'tools', 'online-admin-mock.mjs'), String(srvPort)], { stdio: 'ignore' });
const port = 9300 + Math.floor(Math.random() * 500);
const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-admin-'));
const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', '--disable-gpu', '--lang=en-US', 'about:blank'], { stdio: 'ignore' });
const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
let ver = null;
for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
if (!ver) { console.error('browser did not start'); stop(); process.exit(1); }
const origin = `http://127.0.0.1:${srvPort}`;
const page = `${origin}/PartyElephant/admin/`;
for (let i = 0; i < 50; i++) { try { if ((await fetch(page)).ok) break; } catch { /* starting */ } await sleep(100); }
const mock = async (p, method = 'GET') => (await fetch(origin + p, { method })).json();

const ws = new WebSocket(ver.webSocketDebuggerUrl);
await new Promise((r) => ws.addEventListener('open', r, { once: true }));
let id = 0; const pend = new Map(); const errors = [];
ws.addEventListener('message', (ev) => {
  const m = JSON.parse(ev.data);
  if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
  else if (m.method === 'Runtime.exceptionThrown') errors.push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  else if (m.method === 'Runtime.consoleAPICalled' && m.params.type === 'error') errors.push('console.error: ' + m.params.args.map((a) => a.value ?? a.description).join(' '));
});
const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };

const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => { if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; });
await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
await call('Emulation.setLocaleOverride', { locale: 'en-US' }, sessionId).catch(() => {});
const size = (w, h, mobile = false) => call('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: mobile ? 2 : 1, mobile }, sessionId);
await size(1440, 1000);
const until = async (expr, ms = 6000) => { const t = Date.now(); while (Date.now() - t < ms) { if (await ev(expr).catch(() => false)) return true; await sleep(100); } return false; };
const shot = async (name, full = true) => {
  let clip;
  if (full) { const m = await call('Page.getLayoutMetrics', {}, sessionId); const c = m.cssContentSize || m.contentSize; clip = { x: 0, y: 0, width: Math.ceil(c.width), height: Math.min(Math.ceil(c.height), 6000), scale: 1 }; }
  const r = await call('Page.captureScreenshot', { format: 'png', captureBeyondViewport: full, ...(clip ? { clip } : {}) }, sessionId);
  fs.writeFileSync(path.join(shots, name + '.png'), Buffer.from(r.data, 'base64'));
};
const visible = (sel) => `(() => { const e = document.querySelector(${JSON.stringify(sel)}); if (!e) return false; const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && getComputedStyle(e).visibility !== 'hidden'; })()`;
const text = (sel) => ev(`(document.querySelector(${JSON.stringify(sel)})?.textContent || '').replace(/\\s+/g, ' ').trim()`);
const setVal = (sel, v) => ev(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); e.focus(); e.value = ${JSON.stringify(String(v))}; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); return true; })()`);
const click = (sel) => ev(`(() => { const e = document.querySelector(${JSON.stringify(sel)}); if (!e) return false; e.click(); return true; })()`);
const go = async (url) => { await call('Page.navigate', { url }, sessionId); await until('document.readyState === "complete"'); };
const signIn = async (account, password) => { await setVal('#signin-account', account); await setVal('#signin-password', password); await click('#signin-submit'); };

try {
  // ---- sign-in ----
  await go(page);
  check(await until(visible('#screen-signin')), 'the sign-in form shows when not signed in');
  check(await ev(`document.documentElement.lang`) === 'en', 'an English browser gets English');
  await shot('01-signin', false);
  await signIn('902216', 'wrong');
  check(await until(`(document.querySelector('#signin-error')?.textContent || '').trim().length > 0`), 'a wrong password shows an error');
  await shot('02-signin-error', false);

  // ---- a non-admin ----
  await signIn('100001', 'player');
  check(await until(visible('#screen-denied')), 'a non-admin sees "not authorised"');
  check(/100001/.test(await text('#screen-denied')), 'the denied screen names the employee ID');
  check(!(await ev(visible('#screen-console'))), 'a non-admin never sees the console');
  await shot('03-denied', false);
  await click('#denied-signout');
  check(await until(visible('#screen-signin')), 'sign out returns to the sign-in form');

  // ---- the admin ----
  await signIn('902216', 'admin');
  check(await until(visible('#screen-console')), 'the admin gets the console');
  check(await until(`document.querySelectorAll('#live-players tbody tr').length >= 5`), 'the live players table fills');
  check(/Jingle Pop/.test(await text('#live-minigame')), 'the current minigame shows (Jingle Pop in the mock)');
  check(/Playing/i.test(await text('#live-phase')), 'the phase shows');
  check(/12/.test(await text('#live-rotation')), 'the rotation number shows');
  check(/100002/.test(await text('#live-players')), 'players show their employee ID');
  check(await ev(`!!document.querySelector('#live-players .chip[data-status="late"]') && !!document.querySelector('#live-players .chip[data-status="spectating"]')`), 'late and spectating statuses show');
  check(await ev(`!!document.querySelector('#live-players [data-ping="bad"]')`), 'a slow ping is graded bad');
  check(await ev(`document.querySelectorAll('#live-bots li').length`) >= 1, 'the filler bots show');
  const left1 = await text('#live-left');
  await sleep(2600);
  check((await text('#live-left')) !== left1, 'the live view refreshes every 2 s');
  await shot('04-live');

  // ---- skip with a confirm ----
  const logBefore = (await mock('/__mock/log')).filter((x) => x.path === 'skip').length;
  await click('#btn-skip');
  check(await until(`document.querySelector('#confirm')?.open === true`), 'Skip opens the confirm dialog');
  await shot('05-skip-confirm', false);
  await click('#confirm-cancel');
  check(await until(`!document.querySelector('#confirm').open`), 'Cancel closes the dialog');
  await sleep(300);
  check((await mock('/__mock/log')).filter((x) => x.path === 'skip').length === logBefore, 'Cancel sends no skip');
  await click('#btn-skip');
  await until(`document.querySelector('#confirm')?.open === true`);
  await click('#confirm-ok');
  check(await until(`!document.querySelector('#confirm').open`), 'Confirm closes the dialog');
  await sleep(400);
  check((await mock('/__mock/log')).filter((x) => x.path === 'skip' && x.method === 'POST').length === logBefore + 1, 'Confirm sends one POST /admin/skip');
  check(await until(`/Jingle Rally|Sizzle Cube/.test(document.querySelector('#live-minigame').textContent) || /Podium/i.test(document.querySelector('#live-phase').textContent)`, 4000), 'the live view moves on after a skip');
  await click('#btn-reset');
  check(await until(`document.querySelector('#confirm')?.open === true && document.querySelector('#confirm').classList.contains('danger')`), 'Reset opens a destructive confirm');
  await shot('06-reset-confirm', false);
  await click('#confirm-cancel');

  // ---- settings ----
  await click('[data-tab="settings"]');
  check(await until(visible('#settings-form') + ` && document.querySelector('#settings-form [name=minPlayers]').value === '8'`), 'the settings load (min players 8)');
  check(await ev(`document.querySelector('#settings-form [name=practiceCapSeconds]').value`) === '60', 'the practice cap loads (60)');
  check(await ev(`document.querySelector('#settings-form [name=writerEnabled]').checked`) === false, 'the writer is off');
  check(await ev(`document.querySelector('#settings-save').disabled`), 'Save is disabled while nothing changed');
  await setVal('#settings-form [name=minPlayers]', 99);
  check(await until(`!document.querySelector('#settings-save').disabled`), 'a change enables Save');
  await click('#settings-save');
  check(await until(`!!document.querySelector('#settings-form [name=minPlayers]').closest('.field')?.classList.contains('invalid')`), 'an out-of-range value is flagged');
  check(!(await mock('/__mock/log')).some((x) => x.path === 'settings' && x.method === 'PUT'), 'an invalid form sends nothing');
  await shot('07-settings-invalid');
  await setVal('#settings-form [name=minPlayers]', 6);
  await setVal('#settings-form [name=practiceCapSeconds]', 45);
  await click('#settings-form [name=writerEnabled]');
  await click('#settings-form [name=minigames][value=glide]');
  await click('#settings-save');
  check(await until(`document.querySelector('#settings-save').disabled`), 'Save settles after saving');
  const puts = (await mock('/__mock/log')).filter((x) => x.path === 'settings' && x.method === 'PUT');
  check(puts.length === 1, 'one PUT /admin/settings');
  const b = puts[0]?.body || {};
  check(b.minPlayers === 6 && b.practiceCapSeconds === 45 && b.writerEnabled === true && b.podiumSeconds === 20 && b.idleGraceSeconds === 15 && b.rallyLaps === 3 && b.voiceEnabled === true,
    'the PUT carries the contract fields with the new values ' + JSON.stringify(b));
  check(Array.isArray(b.minigames) && b.minigames.includes('glide') && b.minigames.includes('rally'), 'the PUT carries the enabled minigames');
  const s = await (await fetch(origin + '/PartyElephant/api/online/admin/settings', { headers: { cookie: '' } })).status;
  check(s === 401, 'the admin API refuses a request without the cookie');
  check(await until(`document.querySelector('.toast')`), 'a saved toast shows');
  await shot('08-settings-saved');

  // ---- players ----
  await click('[data-tab="players"]');
  await setVal('#players-q', 'Howard');
  check(await until(`document.querySelectorAll('#players-list li').length === 1`), 'search finds one player');
  await click('#players-list .directory-person');
  check(await until(`/100002/.test(document.querySelector('#profile')?.textContent || '') && document.querySelectorAll('#profile-games tbody tr').length > 0`), 'the profile shows with per-minigame history');
  await click('#profile-ban');
  check(await until(`document.querySelector('#confirm')?.open === true`), 'Ban asks to confirm');
  await click('#confirm-ok');
  await sleep(500);
  const ban = (await mock('/__mock/log')).find((x) => x.path === 'ban');
  check(ban && ban.body.employeeId === '100002' && ban.body.on === true, 'Ban sends {employeeId, on:true}');
  check(await until(`/Unban|解除/.test(document.querySelector('#profile-ban').textContent)`), 'the button turns to Unban');
  await shot('09-players');

  // ---- health, export ----
  await click('[data-tab="health"]');
  check(await until(`document.querySelectorAll('#health-cards [data-state]').length === 4`), 'four health cards');
  check(await ev(`!!document.querySelector('#health-cards [data-state="down"]')`), 'a down service shows as down');
  await shot('10-health');
  await click('[data-tab="export"]');
  const href = await ev(`document.querySelector('#export-link')?.getAttribute('href')`);
  check(/admin\/export\.csv$/.test(href || ''), 'the export link points at export.csv');
  const csv = await ev(`fetch(document.querySelector('#export-link').href).then((r) => r.text())`);
  check(/^\uFEFF?date,source,rotation,game,employeeId/.test(csv), 'the export downloads CSV with the session cookie');
  await shot('11-export', false);

  // ---- idle, language ----
  await mock('/__mock/idle?on=1', 'POST');
  await click('[data-tab="live"]');
  check(await until(`document.querySelector('#screen-console').classList.contains('is-idle') || document.querySelector('#live')?.classList.contains('is-idle')`, 4000), 'the idle state shows');
  await shot('12-idle');
  await mock('/__mock/idle?on=0', 'POST');
  await click('#lang-toggle');
  check(await until(`document.documentElement.lang === 'zh-TW' && /管理|即時/.test(document.body.textContent)`), 'the toggle switches to Chinese');
  await until(`document.querySelectorAll('#live-players tbody tr').length >= 5`);
  await sleep(300);
  await shot('13-live-zh');
  await size(390, 844, true);
  await sleep(400);
  await shot('14-live-phone-zh');
  await go(page);
  check(await until(`document.documentElement.lang === 'zh-TW'`), 'the chosen language is kept');
  await click('#lang-toggle');
  await size(1440, 1000);
} catch (e) {
  failed++; console.log('FAIL  ' + (e.stack || e));
}
check(errors.length === 0, 'no page errors: ' + errors.join(' | '));
await call('Target.closeTarget', { targetId }).catch(() => {});
stop();
console.log(`online-admin: ${passed} passed, ${failed} failed (shots: ${shots})`);
process.exit(failed ? 1 : 0);
