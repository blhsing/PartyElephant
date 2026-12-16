// "Turn your phone sideways" (web/play/js/turnprompt.js) on every landscape screen, in headless Chrome or Edge with touch phones
// (web/test/ctl-harness.mjs; DevTools protocol, no library):
//   - upright: a portrait viewport (390x844) with the motion sensors saying upright, and the same without any sensor data (the viewport
//     decides): the prompt covers the screen;
//   - sideways: a landscape viewport (844x390): no prompt;
//   - rotation lock: a portrait viewport whose sensors say the phone is held sideways: no prompt (the screen turns its UI, the TV view
//     turns the broadcast);
//   - the game screens send neutral inputs while the prompt is up (Rally and Pop: a held throttle key sends no A bit and no steering; Bumper
//     Bash: a held stick key sends no stick), and the inputs come back once the phone is sideways;
//   - Rally and Pop: the rules sheet stands upright over the prompt (readable, its buttons reachable), turned again with the UI sideways;
//   - the TV view (web/test/tv-view.html): the broadcast under the prompt keeps running, the prompt carries the view's "Back to playing"
//     (a tap goes through the original) and the Admin link when it shows; sideways the broadcast fills the screen; rotation-locked it is
//     turned to the phone.
// Screenshots of the prompt over the TV view and over Rally, in English and Chinese, go to <out> (default .local/shots/turn-prompt).
//   node web/test/turn-prompt-test.mjs [out]        (portable node: .local/tools/node-v26.15.0-win-x64/node.exe; CHROME=path to override)
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { startBrowser, sleep } from './ctl-harness.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const out = path.resolve(process.argv[2] || path.join(here, '..', '..', '.local', 'shots', 'turn-prompt'));
const B = await startBrowser('turn');
if (!B) { console.log('turn-prompt: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
let passed = 0, failed = 0;
const check = (ok, what, extra) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what + (extra !== undefined ? '  ' + JSON.stringify(extra) : '')); } };

const ANDROID = 'Mozilla/5.0 (Linux; Android 14; Pixel 7) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36';
const PHONES = {
  upright: { ua: ANDROID, w: 390, h: 844, dpr: 2, angle: 0, type: 'portraitPrimary', force: 0, sensors: true },
  uprightNoSensors: { ua: ANDROID, w: 390, h: 844, dpr: 2, angle: 0, type: 'portraitPrimary', force: 0, sensors: false },
  sideways: { ua: ANDROID, w: 844, h: 390, dpr: 2, angle: 90, type: 'landscapePrimary', sensors: true },
  locked: { ua: ANDROID, w: 390, h: 844, dpr: 2, angle: 0, type: 'portraitPrimary', force: 90, sensors: true },
};
const UPRIGHT = new Set(['upright', 'uprightNoSensors']);

/** The prompt as the player sees it: shown, and the element in the middle of the screen is part of it. */
const promptJs = `(() => { const p = document.querySelector('.turn-prompt'); const shown = !!p && !p.hidden && getComputedStyle(p).display !== 'none' && getComputedStyle(p).visibility !== 'hidden';
  const e = document.elementFromPoint(innerWidth / 2, innerHeight / 2); const r = p && p.getBoundingClientRect();
  return { shown, top: !!(e && e.closest('.turn-prompt')), full: !!r && r.width >= innerWidth - 1 && r.height >= innerHeight - 1, title: p ? (p.querySelector('.turn-title') || {}).textContent : null }; })()`;
const keyEv = (page, type, key, code, vk) => page.call('Input.dispatchKeyEvent', { type, key, code, windowsVirtualKeyCode: vk, nativeVirtualKeyCode: vk });

async function openOn(ph, url, ready) {
  const P = PHONES[ph];
  const page = await B.open(P, url, { readyExpr: ready });
  if (page.ready && P.sensors) await page.holdSensors();
  await sleep(900);
  return page;
}

// ---------------------------------------------------------------- the drive screens: Rally and Pop (web/test/rules-view.html)
for (const game of ['rally', 'pop']) {
  for (const ph of Object.keys(PHONES)) {
    const tag = `${game}/${ph}`, up = UPRIGHT.has(ph);
    const page = await openOn(ph, `/test/rules-view.html?game=${game}`, '!!(globalThis.__rules && __rules.ready && document.querySelector(".ra-root"))');
    check(page.ready, `${tag}: the drive screen is up`);
    if (!page.ready) { await page.close(); continue; }
    // the rules sheet opens by itself on a fresh phone: upright, it stands upright over the prompt (readable); sideways it is turned with the UI
    const sh = await page.ev(`(() => { const s = document.querySelector('#sheets .sheet'); if (!s) return null; const r = s.getBoundingClientRect(); return { tf: getComputedStyle(document.getElementById('sheets')).transform, w: r.width, h: r.height, html: document.documentElement.className }; })()`);
    check(!!sh, `${tag}: the rules sheet is open`);
    if (sh && up) check(sh.tf === 'none' && sh.html.includes('turn-up'), `${tag}: the rules sheet stands upright over the prompt`, sh);
    if (sh && ph === 'locked') check(sh.tf !== 'none' && !sh.html.includes('turn-up'), `${tag}: the rules sheet is turned with the UI`, sh);
    if (game === 'rally' && ph === 'upright') await page.shot(path.join(out, 'rally-upright-rules-en.png'));
    await page.ev('(() => { const x = __rules.sheet() && __rules.sheet().querySelector(".sheet-x .btn"); if (x) x.click(); })()');
    await sleep(500);
    const pr = await page.ev(promptJs);
    check(pr.shown === up, `${tag}: the prompt ${up ? 'shows' : 'stays away'}`, pr);
    if (up) check(pr.top && pr.full && pr.title === 'Turn your phone sideways', `${tag}: the prompt covers the screen`, pr);
    else check(!pr.top, `${tag}: the game is what the player sees`, pr);
    // a held throttle (W) and right steering (D): neutral while the prompt is up
    await page.ev(`(() => { const ctl = __rules.screen.ctl; globalThis.__in = []; clearInterval(globalThis.__it); globalThis.__it = setInterval(() => { const s = ctl.sample(); __in.push([s.b | 0, +s.tx.toFixed(2)]); }, 16); })()`);
    await keyEv(page, 'keyDown', 'w', 'KeyW', 87); await keyEv(page, 'keyDown', 'd', 'KeyD', 68);
    await sleep(500);
    const ins = await page.ev('__in.slice(-12)');
    await keyEv(page, 'keyUp', 'w', 'KeyW', 87); await keyEv(page, 'keyUp', 'd', 'KeyD', 68);
    if (up) check(ins.length > 5 && ins.every(([b, tx]) => b === 0 && tx === 0), `${tag}: no throttle, no steering while the prompt is up`, ins);
    else check(ins.length > 5 && ins.some(([b]) => b & 1) && ins.some(([, tx]) => tx > 0.3), `${tag}: the throttle and the wheel work`, ins);
    if (game === 'rally' && ph === 'upright') {
      await page.shot(path.join(out, 'rally-upright-en.png'));
      await page.ev(`(async () => { const b = await import('/js/base.js'); b.setLang('zh-TW'); })()`);
      await sleep(400);
      const zh = await page.ev(promptJs);
      check(zh.title === '請把手機橫過來', `${tag}: the prompt in Chinese`, zh);
      await page.shot(path.join(out, 'rally-upright-zh-TW.png'));
    }
    if (game === 'rally' && ph === 'locked') await page.shot(path.join(out, 'rally-locked-sideways.png'));
    check(page.errors.length === 0, `${tag}: no page errors`, page.errors.slice(0, 2));
    await page.close();
  }
}

// ---------------------------------------------------------------- an online stick game: Bumper Bash (bumperscreen.js, orientUi)
for (const ph of Object.keys(PHONES)) {
  const tag = `bumper/${ph}`, up = UPRIGHT.has(ph);
  const page = await openOn(ph, '/test/bumper-view.html?models=light&n=6', '!!(globalThis.__bb && __bb.scr)');
  check(page.ready, `${tag}: the screen is up`);
  if (!page.ready) { await page.close(); continue; }
  const pr = await page.ev(promptJs);
  check(pr.shown === up && pr.top === up, `${tag}: the prompt ${up ? 'shows' : 'stays away'}`, pr);
  const land = await page.ev(`document.querySelector('.bb-root').classList.contains('land')`);
  check(land === !up, `${tag}: the landscape layout ${up ? 'is not up (the prompt covers the portrait one)' : 'is up'}`);
  await page.ev(`(() => { const ctl = __bb.scr.ctl; globalThis.__in = []; clearInterval(globalThis.__it); globalThis.__it = setInterval(() => { const s = ctl.sample(); __in.push([+s.sx.toFixed(2), +s.sy.toFixed(2), s.b | 0]); }, 16); })()`);
  await keyEv(page, 'keyDown', 'ArrowUp', 'ArrowUp', 38); await keyEv(page, 'keyDown', ' ', 'Space', 32);
  await sleep(400);
  const ins = await page.ev('__in.slice(-10)');
  await keyEv(page, 'keyUp', 'ArrowUp', 'ArrowUp', 38); await keyEv(page, 'keyUp', ' ', 'Space', 32);
  if (up) check(ins.length > 5 && ins.every(([x, y, b]) => x === 0 && y === 0 && b === 0), `${tag}: neutral inputs while the prompt is up`, ins);
  else check(ins.length > 5 && ins.some(([, y]) => y > 0.5), `${tag}: the stick works`, ins);
  check(page.errors.length === 0, `${tag}: no page errors`, page.errors.slice(0, 2));
  await page.close();
}

// ---------------------------------------------------------------- Glide Academy with Tilt (the tilt steers: the layout still turns out of portrait)
for (const ph of ['upright', 'locked']) {
  const tag = `glide-tilt/${ph}`, up = ph === 'upright';
  const page = await openOn(ph, '/test/glide-view.html?screen=1&ctl=tilt&practice=1&models=light&n=4', '!!document.querySelector(".gl3-root .ctl-ov")');
  check(page.ready, `${tag}: the screen is up`);
  if (!page.ready) { await page.close(); continue; }
  await sleep(600);
  const pr = await page.ev(promptJs);
  check(pr.shown === up, `${tag}: the prompt ${up ? 'shows' : 'stays away'}`, pr);
  check(page.errors.length === 0, `${tag}: no page errors`, page.errors.slice(0, 2));
  await page.close();
}

// ---------------------------------------------------------------- the TV broadcast view on a phone (web/test/tv-view.html)
for (const ph of Object.keys(PHONES)) {
  for (const lang of ph === 'upright' ? ['en', 'zh-TW'] : ['en']) {
    const tag = `tv/${ph}/${lang}`, up = UPRIGHT.has(ph);
    const page = await openOn(ph, `/test/tv-view.html?scene=rally&n=8&settle=2&tvgfx=low&admin=1&lang=${lang}`, '!!(globalThis.__peTv && document.querySelector(".tv"))');
    check(page.ready, `${tag}: the TV view is up`);
    if (!page.ready) { await page.close(); continue; }
    // the phone's "Back to playing" pill, as online/screens.js puts it in the view's tool cluster
    await page.ev(`(() => { const sh = document.querySelector('.tv .tv-shell'); const b = document.createElement('button'); b.className = 'ol-tv-back ol-tv-back-inline'; b.type = 'button';
      b.innerHTML = '<span class="ol-tv-back-face"><span>' + (document.documentElement.lang === 'zh-TW' ? '回到遊戲' : 'Back to playing') + '</span></span>'; b.onclick = () => { globalThis.__back = (globalThis.__back || 0) + 1; }; sh.append(b); })()`);
    for (let i = 0; i < 30; i++) { if (await page.ev('!!(globalThis.__result && __result.ready)')) break; await sleep(200); }
    await sleep(500);
    const pr = await page.ev(promptJs);
    const tv = await page.ev(`(() => { const r = document.querySelector('.tv').getBoundingClientRect(); return { prompt: __peTv.turnPrompt, turned: document.querySelector('.tv').dataset.turned || '', w: r.width, h: r.height, screen: __peTv.screen, frames: __peTv.stats().game }; })()`);
    check(pr.shown === up && tv.prompt === up, `${tag}: the prompt ${up ? 'shows' : 'stays away'}`, { pr, tv });
    if (up) {
      check(pr.top && pr.full, `${tag}: the prompt covers the broadcast`, pr);
      const tools = await page.ev(`(() => { const t = document.querySelector('.turn-prompt .turn-tools'); const b = t && t.querySelector('.ol-tv-back'), a = t && t.querySelector('a.ol-admin-tv');
        const vis = (e) => { if (!e) return false; const r = e.getBoundingClientRect(); const x = document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2); return r.width > 0 && !!x && e.contains(x); };
        return { back: vis(b), admin: vis(a), href: a ? a.getAttribute('href') : null }; })()`);
      check(tools.back, `${tag}: "Back to playing" is on the prompt`, tools);
      check(tools.admin, `${tag}: the Admin link is on the prompt (signed in as an admin)`, tools);
      await page.ev(`document.querySelector('.turn-prompt .turn-tools .ol-tv-back').click()`);
      check(await page.ev('globalThis.__back === 1'), `${tag}: a tap on the prompt's "Back to playing" goes through the view's own`);
      // the broadcast keeps running underneath: the game view draws on
      const f0 = await page.ev('JSON.stringify(__peTv.stats().game)');
      await sleep(600);
      check(await page.ev('JSON.stringify(__peTv.stats().game)') !== f0 || (tv.frames && tv.frames.frames > 0), `${tag}: the broadcast keeps running under the prompt`);
      if (ph === 'upright') await page.shot(path.join(out, `tv-upright-${lang}.png`));
    } else {
      check(!pr.top, `${tag}: the broadcast is what the player sees`, pr);
      if (ph === 'locked') check(tv.turned === '90' && Math.round(tv.w) === 390 && Math.round(tv.h) === 844, `${tag}: the broadcast is turned to the phone held sideways`, tv);
      else check(tv.turned === '' && Math.round(tv.w) === 844 && Math.round(tv.h) === 390, `${tag}: the broadcast fills the landscape screen`, tv);
      await page.shot(path.join(out, `tv-${ph}.png`));
    }
    check(page.errors.length === 0, `${tag}: no page errors`, page.errors.slice(0, 2));
    await page.close();
  }
}

// ---------------------------------------------------------------- turning: the same page goes upright -> sideways -> upright
{
  const tag = 'rally/turning';
  const page = await openOn('upright', '/test/rules-view.html?game=rally', '!!(globalThis.__rules && __rules.ready && document.querySelector(".ra-root"))');
  await page.ev('(() => { const x = __rules.sheet() && __rules.sheet().querySelector(".sheet-x .btn"); if (x) x.click(); })()');
  check((await page.ev(promptJs)).shown, `${tag}: upright: the prompt`);
  const hold = (gamma, beta) => page.ev(`(() => { clearInterval(globalThis.__gt); const g = ${gamma} * Math.PI / 180, b = ${beta} * Math.PI / 180; globalThis.__gt = setInterval(async () => { const { motion } = await import('/js/sensors.js'); const now = performance.now();
    motion.raw.beta = ${beta}; motion.raw.gamma = ${gamma}; motion.rawAt = now; motion.acc = [-Math.cos(b) * Math.sin(g) * 9.8, Math.sin(b) * 9.8, 0]; motion.accAt = now; }, 30); })()`);
  await hold(-70, 0);                 // turned sideways, the rotation lock on: the viewport stays portrait
  await sleep(900);
  check(!(await page.ev(promptJs)).shown, `${tag}: held sideways (rotation lock): the prompt goes`);
  await hold(0, 40);
  await sleep(900);
  check((await page.ev(promptJs)).shown, `${tag}: upright again: the prompt is back`);
  await page.close();
}

B.close();
console.log(`turn-prompt: ${passed} passed, ${failed} failed  (shots: ${out})`);
setTimeout(() => process.exit(failed ? 1 : 0), 800);
