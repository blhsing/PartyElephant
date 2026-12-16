// The phone page's boot status line (web/play/index.html, the classic inline script before the modules): runs that script in a
// small fake DOM (node:vm, no browser) and checks what the line under the spinner says:
//   - the stages as modules report them; quiet (no error state) while all goes well;
//   - a module that fails to load (the <script type="module"> error event) shows "Could not load" and the file;
//   - a JS error (a SyntaxError from a module that does not parse on this browser) shows its text and file:line:col;
//   - an unhandled promise rejection and a WebSocket close code show up;
//   - 8 s on one stage shows the stage, the wait and "tap to retry"; a tap then reloads the page;
//   - in Chinese (navigator.language zh-TW) the texts are Chinese.
//   node web/test/boot-status-test.mjs        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import fs from 'node:fs';
import path from 'node:path';
import vm from 'node:vm';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const html = fs.readFileSync(path.join(here, '../play/index.html'), 'utf8');
const m = /<script>\s*([\s\S]*?__peBoot[\s\S]*?)<\/script>/.exec(html);
if (!m) { console.error('boot-status: no inline boot script in index.html'); process.exit(1); }
const code = m[1];
if (!/<script type="module" src="js\/app\.js(\?v=[^"]*)?" onerror=/.test(html)) { console.error('boot-status: the module script has no onerror'); process.exit(1); }
if (html.indexOf(code) > html.indexOf('type="module"')) { console.error('boot-status: the boot script must come before the module script'); process.exit(1); }

let failures = 0;
const check = (ok, what, got) => { if (!ok) { failures++; console.error('FAIL', what, got !== undefined ? JSON.stringify(got) : ''); } };

/** A tiny DOM: elements with ids, parentNode, appendChild / removeChild, textContent, dataset, style, className. */
function page(lang) {
  const byId = new Map();
  const mk = (tag) => {
    const el = {
      tagName: tag.toUpperCase(), id: '', className: '', textContent: '', style: {}, dataset: {}, attrs: {}, parentNode: null, children: [],
      setAttribute(k, v) { this.attrs[k] = v; },
      appendChild(c) { if (c.parentNode) c.parentNode.removeChild(c); c.parentNode = this; this.children.push(c); if (c.id) byId.set(c.id, c); return c; },
      removeChild(c) { this.children = this.children.filter((x) => x !== c); c.parentNode = null; if (c.id && byId.get(c.id) === c) byId.delete(c.id); return c; },
      remove() { if (this.parentNode) this.parentNode.removeChild(this); },
      closest(sel) { for (let e = this; e; e = e.parentNode) if (sel === '#' + e.id) return e; return null; },
    };
    return el;
  };
  const body = mk('body');
  const boot = mk('div'); boot.id = 'boot'; body.appendChild(boot);
  const st = mk('p'); st.id = 'bootst'; boot.appendChild(st);
  const listeners = {}, docListeners = {}, timers = [];
  let now = 1000000, reloaded = 0;
  const document = {
    body,
    getElementById: (id) => { const e = byId.get(id); return e && isIn(e) ? e : null; },
    createElement: mk,
    addEventListener: (t, f) => { (docListeners[t] = docListeners[t] || []).push(f); },
  };
  function isIn(e) { for (let x = e; x; x = x.parentNode) if (x === body) return true; return false; }
  const window = {
    addEventListener: (t, f) => { (listeners[t] = listeners[t] || []).push(f); },
  };
  const ctx = {
    window, document, navigator: { language: lang }, location: { reload: () => { reloaded++; } },
    performance: { now: () => now - 1000000 },
    Date: { now: () => now },
    setInterval: (f) => { timers.push(f); return timers.length; },
    Math, String, RegExp, Error,
  };
  window.window = window;
  vm.createContext(ctx);
  // window and the global object are one in a browser
  for (const k of Object.keys(ctx)) if (k !== 'window') window[k] = ctx[k];
  vm.runInContext(code + '\n;globalThis.__peBoot = window.__peBoot;', ctx);
  const B = ctx.__peBoot;
  return {
    B, ctx, boot,
    text: () => { const p = document.getElementById('bootst'); return p ? p.textContent : null; },
    state: () => { const p = document.getElementById('bootst'); return p ? p.dataset.state : null; },
    fire: (t, ev) => { for (const f of listeners[t] || []) f(ev); },
    tap: (target) => { for (const f of docListeners.click || []) f({ target }); },
    tick: (ms) => { now += ms; for (const f of timers) f(); },
    reloaded: () => reloaded,
    removeBoot: () => boot.remove(),
    statusEl: () => document.getElementById('bootst'),
  };
}

// 1. all well: stages, then joined: quiet
{
  const p = page('en-US');
  check(/Loading scripts/.test(p.text()), 'start: loading scripts', p.text());
  check(p.state() === 'ok', 'start: ok state', p.state());
  p.B.mod('base.js');
  check(/Loaded base\.js/.test(p.text()), 'module stage', p.text());
  p.tick(5000); p.B.stage('boot'); p.tick(5000);
  check(p.state() === 'ok', 'a new stage restarts the 8 s clock', p.text());
  p.removeBoot();                       // app.js removes #boot once the first screen is drawn
  p.B.ws('open', 'wss://example.test/PartyElephant/api/play?room=ABCD');
  check(p.statusEl() === null, 'connecting quietly after boot: no bar', p.text());
  p.B.done();
  p.fire('error', { message: 'TypeError: x is undefined', filename: 'https://h/PartyElephant/play/js/rally3d.js', lineno: 3, colno: 9 });
  check(p.statusEl() === null, 'after joining, errors do not show', p.text());
}

// 2. the module script fails to load (onerror on <script type="module">, or a dependency 404 seen as a SCRIPT error event)
{
  const p = page('en-US');
  p.fire('error', { target: { tagName: 'SCRIPT', src: 'https://h/PartyElephant/play/js/app.js' } });
  check(/Could not load https:\/\/h\/PartyElephant\/play\/js\/app\.js/.test(p.text()), 'load failure shows the file', p.text());
  check(/tap to retry/.test(p.text()) && p.state() === 'error', 'load failure: tap to retry', p.text());
  p.tap(p.statusEl());
  check(p.reloaded() === 1, 'tap reloads', p.reloaded());
  // the inline onerror attribute path
  const q = page('en-US');
  vm.runInContext("window.__peBoot && __peBoot.fail('Could not load js/app.js', '')", q.ctx);
  check(/Error: Could not load js\/app\.js/.test(q.text()), 'onerror attribute shows the error', q.text());
}

// 3. a module that does not parse on this Safari: the SyntaxError text and its file:line:col
{
  const p = page('en-US');
  p.fire('error', { message: 'SyntaxError: Unexpected token \'{\'', filename: 'https://h/PartyElephant/play/js/rallyworld.js', lineno: 42, colno: 10 });
  check(/SyntaxError: Unexpected token/.test(p.text()), 'syntax error text', p.text());
  check(/js\/rallyworld\.js:42:10/.test(p.text()), 'syntax error file:line:col', p.text());
  // the first error stays (a cascade of later ones does not hide the cause)
  p.fire('error', { message: 'later', filename: 'x.js', lineno: 1, colno: 1 });
  check(/rallyworld/.test(p.text()) && !/later/.test(p.text()), 'first error kept', p.text());
  // an image that fails is not a boot error
  const q = page('en-US');
  q.fire('error', { target: { tagName: 'IMG', src: 'img/pao.webp' } });
  check(q.state() === 'ok', 'image errors ignored', q.text());
}

// 4. unhandled rejection, WebSocket close code, the 8 s timeout (also after #boot is gone: a bar), Chinese
{
  const p = page('en-US');
  p.fire('unhandledrejection', { reason: { name: 'TypeError', message: 'undefined is not a function', stack: 'boot@https://h/PartyElephant/play/js/app.js:280:5' } });
  check(/TypeError: undefined is not a function/.test(p.text()) && /js\/app\.js:280:5/.test(p.text()), 'rejection text and place', p.text());

  const w = page('en-US');
  w.B.stage('boot'); w.removeBoot();
  w.B.ws('open', 'wss://h/PartyElephant/api/play?room=ABCD');
  w.B.ws('close', 1006);
  w.tick(9000);
  const el = w.statusEl();
  check(el && el.className === 'bar', 'a stall after boot shows a bar', el && el.className);
  check(/Connecting to the room/.test(w.text()) && /wss:\/\/h\/PartyElephant\/api\/play\?room=ABCD/.test(w.text()), 'stalled stage and url', w.text());
  check(/WebSocket closed, code 1006/.test(w.text()), 'close code', w.text());
  check(/Stuck on this step \(9 s\) · tap to retry/.test(w.text()) && w.state() === 'slow', 'timeout text', w.text());
  w.B.done();
  check(w.statusEl() === null, 'joined clears the bar', w.text());

  const r = page('en-US');
  r.B.stage('room'); r.tick(60000);
  check(r.state() === 'ok', 'the room-code screen waits for the player: no timeout', r.text());

  const z = page('zh-TW');
  check(/載入程式中/.test(z.text()), 'Chinese stage', z.text());
  z.tick(8500);
  check(/卡在這一步太久了/.test(z.text()) && /點一下重試/.test(z.text()), 'Chinese timeout', z.text());
}

if (failures) { console.error(`boot-status: ${failures} failure(s)`); process.exit(1); }
console.log('boot-status: all checks passed');
