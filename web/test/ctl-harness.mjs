// Shared by web/test/controller-landscape-test.mjs and web/test/controller-shots.mjs: headless Chrome or Edge over the DevTools protocol
// (no library), web/test/models-serve.mjs for the page, and the phones the controller screens are checked on (touch emulation, landscape
// both ways, iPhone insets, Android's navigation bar, and phones held sideways with the browser upright: orientation lock).
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import path from 'node:path';
import os from 'node:os';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const IPHONE = 'Mozilla/5.0 (iPhone; CPU iPhone OS 18_2 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.2 Mobile/15E148 Safari/604.1';
/** w x h = the browser's viewport; angle = screen.orientation.angle; insets = the safe area (viewport sides); force = gravity held sideways
 *  (90: the phone turned counter-clockwise, -90: clockwise) while the browser stays upright. */
export const PHONES = {
  android: { ua: ANDROID, w: 740, h: 360, dpr: 2.625, angle: 90, type: 'landscapePrimary' },
  android270: { ua: ANDROID, w: 740, h: 360, dpr: 2.625, angle: 270, type: 'landscapeSecondary' },
  // edge to edge with the 3-button navigation bar on the right (a 48 px inset) and a short screen
  androidNav: { ua: 'Mozilla/5.0 (Linux; Android 15; SM-A256E) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/134.0.0.0 Mobile Safari/537.36', w: 800, h: 340, dpr: 2.625, angle: 90, type: 'landscapePrimary', insets: { top: 0, left: 0, bottom: 0, right: 48 } },
  // iPhone 14 in landscape: the notch side and the home bar
  iphone: { ua: IPHONE, w: 844, h: 390, dpr: 3, angle: 90, type: 'landscapePrimary', insets: { top: 0, left: 47, bottom: 21, right: 47 } },
  iphoneSE: { ua: IPHONE, w: 667, h: 375, dpr: 2, angle: 90, type: 'landscapePrimary' },
  // held sideways with the browser upright (orientation lock): the UI turns 90 / -90 degrees (html.rot90 / rot270) from gravity
  iphoneLocked90: { ua: IPHONE, w: 390, h: 844, dpr: 3, angle: 0, type: 'portraitPrimary', insets: { top: 47, left: 0, bottom: 34, right: 0 }, force: 90 },
  iphoneLocked270: { ua: IPHONE, w: 390, h: 844, dpr: 3, angle: 0, type: 'portraitPrimary', insets: { top: 47, left: 0, bottom: 34, right: 0 }, force: -90 },
  androidLocked90: { ua: ANDROID, w: 360, h: 740, dpr: 2.625, angle: 0, type: 'portraitPrimary', insets: { top: 24, left: 0, bottom: 48, right: 0 }, force: 90 },
  // upright portrait: the layout as it always was
  portrait: { ua: ANDROID, w: 360, h: 740, dpr: 2.625, angle: 0, type: 'portraitPrimary', insets: { top: 24, left: 0, bottom: 0, right: 0 }, force: 0 },
};

/** Starts the page server and the browser. Returns { srvPort, open(phone, url) -> page, close() }. gpu: the real GPU (pictures at High graphics), else SwiftShader. */
export async function startBrowser(tag = 'ctl', { gpu = false } = {}) {
  const browsers = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe', '/usr/bin/google-chrome', '/usr/bin/chromium'];
  const exe = process.env.CHROME || browsers.find((b) => fs.existsSync(b));
  if (!exe) return null;
  const srvPort = 47900 + Math.floor(Math.random() * 90);
  const srv = spawn(process.execPath, [path.join(here, 'models-serve.mjs'), String(srvPort)], { stdio: 'ignore' });
  const port = 9300 + Math.floor(Math.random() * 500);
  const prof = fs.mkdtempSync(path.join(os.tmpdir(), 'pe-' + tag + '-'));
  const proc = spawn(exe, ['--headless=new', `--remote-debugging-port=${port}`, `--user-data-dir=${prof}`, '--no-first-run', ...(gpu ? ['--enable-gpu', '--ignore-gpu-blocklist', '--use-angle=d3d11', '--disable-background-timer-throttling', '--disable-renderer-backgrounding'] : ['--use-angle=swiftshader']), '--enable-unsafe-swiftshader', 'about:blank'], { stdio: 'ignore' });
  const stop = () => { try { proc.kill(); } catch { /* */ } try { srv.kill(); } catch { /* */ } };
  let ver = null;
  for (let i = 0; i < 60 && !ver; i++) { await sleep(200); try { ver = await (await fetch(`http://127.0.0.1:${port}/json/version`)).json(); } catch { /* starting */ } }
  if (!ver) { stop(); throw new Error('browser did not start'); }
  for (let i = 0; i < 50; i++) { try { if ((await fetch(`http://127.0.0.1:${srvPort}/test/controller-view.html`)).ok) break; } catch { /* starting */ } await sleep(100); }
  const ws = new WebSocket(ver.webSocketDebuggerUrl);
  await new Promise((r) => ws.addEventListener('open', r, { once: true }));
  let id = 0; const pend = new Map(); const errorsOf = new Map();
  ws.addEventListener('message', (ev) => {
    const m = JSON.parse(ev.data);
    if (m.id && pend.has(m.id)) { pend.get(m.id)(m); pend.delete(m.id); }
    else if (m.method === 'Runtime.exceptionThrown' && errorsOf.has(m.sessionId)) errorsOf.get(m.sessionId).push(m.params.exceptionDetails.exception?.description || m.params.exceptionDetails.text);
  });
  const call = (method, params = {}, sessionId) => new Promise((res, rej) => { const i = ++id; pend.set(i, (m) => (m.error ? rej(new Error(method + ': ' + m.error.message)) : res(m.result))); ws.send(JSON.stringify({ id: i, method, params, sessionId })); });

  /** readyExpr: when the page is up (default: controller-view.html's __ctl.ready). */
  async function open(P, url, { gfx = 'high', readyExpr = '!!(globalThis.__ctl && __ctl.ready)' } = {}) {
    const { targetId } = await call('Target.createTarget', { url: 'about:blank' });
    const { sessionId } = await call('Target.attachToTarget', { targetId, flatten: true });
    const errors = []; errorsOf.set(sessionId, errors);
    const ev = (expression) => call('Runtime.evaluate', { expression, returnByValue: true, awaitPromise: true }, sessionId).then((r) => { if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text); return r.result.value; });
    await call('Page.enable', {}, sessionId); await call('Runtime.enable', {}, sessionId);
    await call('Emulation.setUserAgentOverride', { userAgent: P.ua, platform: P.ua.includes('iPhone') ? 'iPhone' : 'Linux armv8l' }, sessionId);
    await call('Emulation.setDeviceMetricsOverride', { width: P.w, height: P.h, deviceScaleFactor: P.dpr, mobile: true, screenOrientation: { type: P.type, angle: P.angle } }, sessionId);
    await call('Emulation.setTouchEmulationEnabled', { enabled: true, maxTouchPoints: 5 }, sessionId);
    let insetsOk = !P.insets;
    if (P.insets) insetsOk = await call('Emulation.setSafeAreaInsetsOverride', { insets: P.insets }, sessionId).then(() => true, () => false);
    // the phone's pose for the browser's own sensor events: held sideways (orientation lock) or tilted back a little, upright
    const side = P.force || (P.angle === 90 ? 90 : P.angle === 270 ? -90 : 0);   // which device edge is up: 90 = the right edge (turned counter-clockwise)
    const gamma = side > 0 ? -70 : side < 0 ? 70 : 0, beta = side ? 0 : 40;
    await call('DeviceOrientation.setDeviceOrientationOverride', { alpha: 0, beta, gamma }, sessionId).catch(() => {});
    await call('Page.addScriptToEvaluateOnNewDocument', { source: `try { localStorage.setItem('pe.gfx', ${JSON.stringify(gfx)}); } catch {}` }, sessionId);
    await call('Page.navigate', { url: `http://127.0.0.1:${srvPort}${url}` }, sessionId);
    let ready = false;
    for (let i = 0; i < 80 && !ready; i++) { await sleep(150); ready = await ev(readyExpr).catch(() => false); }
    const touch = (type, pts) => call('Input.dispatchTouchEvent', { type, touchPoints: pts }, sessionId);
    /** A phone with motion sensors held as P says: both readings the UI takes (deviceorientation, then accelerationIncludingGravity)
     *  agree, every 30 ms (as web/test/item-slot-test.mjs). */
    const holdSensors = () => ev(`(async () => { const { motion } = await import('/js/sensors.js'); motion.status = 'granted';
      const feed = () => { const now = performance.now(); motion.raw.beta = ${beta}; motion.raw.gamma = ${gamma}; motion.rawAt = now;
        motion.acc = [${(-Math.cos(beta * Math.PI / 180) * Math.sin(gamma * Math.PI / 180) * 9.8).toFixed(3)}, ${(Math.sin(beta * Math.PI / 180) * 9.8).toFixed(3)}, 0]; motion.accAt = now; };
      feed(); clearInterval(globalThis.__gt); globalThis.__gt = setInterval(feed, 30); })()`);
    const shot = async (file) => {
      const r = await call('Page.captureScreenshot', { format: 'png' }, sessionId);
      fs.mkdirSync(path.dirname(file), { recursive: true });
      fs.writeFileSync(file, Buffer.from(r.data, 'base64'));
    };
    return { ready, ev, touch, errors, insetsOk, holdSensors, shot, call: (m, p) => call(m, p, sessionId), close: () => call('Target.closeTarget', { targetId }) };
  }
  return {
    srvPort, open,
    close() { try { ws.close(); } catch { /* */ } stop(); setTimeout(() => { try { fs.rmSync(prof, { recursive: true, force: true }); } catch { /* locked */ } }, 600); },
  };
}
