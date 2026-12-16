// The controller screens in landscape (web/test/controller-view.html: screens-game.js playScreen with controlleroverlay.js controllerOverlay and
// orientUi), in headless Chrome or Edge with touch emulation (web/test/ctl-harness.mjs). For Glide Academy (Stick and Tilt), Trapdoor
// Twirl and Bumper Bash, on an Android phone in landscape (both ways, and with the navigation bar inset), an iPhone in landscape (notch
// and home bar insets), and phones held sideways with the browser upright (orientation lock: the UI turns 90 / -90 degrees from gravity):
//   - the screen is in landscape (turned when the browser is upright), the stick rests at the bottom left and the action button at the
//     bottom right, every control inside the safe area and the viewport, the top bar and the practice buttons clear of the thumbs;
//   - each control is the element under the finger (nothing above it eats the touch);
//   - a stick drag up and right (in the player's view) sends those axes; the button sends its bit (A); both thumbs work together;
//   - Glide Tilt: the tilt axes follow the held orientation (a roll to the player's right is +x, raising the top edge is +y);
//   - the settings gear opens the sheet inside the screen.
// Upright portrait keeps the portrait layout. Sizzle Cube stays portrait only: held sideways with the browser upright nothing turns and
// the pan keeps its size; in a landscape browser a "hold it upright" card shows. The bare controllerOverlay (transparent, the planned
// online mode's controls over a game view) is checked once per kind.
//   node web/test/controller-landscape-test.mjs [games...]   (games: glide-stick glide-tilt trapdoor bumper sizzle overlay; PHONES=a,b)
import { PHONES, startBrowser, sleep } from './ctl-harness.mjs';

const ALL = ['glide-stick', 'glide-tilt', 'trapdoor', 'bumper', 'sizzle', 'overlay'];
const games = process.argv.slice(2).length ? process.argv.slice(2) : ALL;
const B = await startBrowser('land');
if (!B) { console.log('controller-landscape: SKIPPED (no Chrome / Edge; set CHROME)'); process.exit(0); }
let passed = 0, failed = 0;
const check = (ok, what) => { if (ok) passed++; else { failed++; console.log('FAIL  ' + what); } };
const only = process.env.PHONES ? process.env.PHONES.split(',') : null;
const LAND = ['android', 'android270', 'androidNav', 'iphone', 'iphoneSE', 'iphoneLocked90', 'iphoneLocked270', 'androidLocked90'];
const URL = { 'glide-stick': '?game=glide&glide=stick', 'glide-tilt': '?game=glide&glide=tilt&motion=1', trapdoor: '?game=trapdoor', bumper: '?game=bumper', sizzle: '?game=sizzle&motion=1' };

/** A move of (ux, uy) px in the player's view (the UI's own axes) as a move on the screen, for the UI's turn. */
const viewMove = (rot, ux, uy) => (rot === 90 ? [-uy, ux] : rot === -90 ? [uy, -ux] : [ux, uy]);
const rectJs = `const R = (e) => { if (!e) return null; const r = e.getBoundingClientRect(); return { l: r.left, t: r.top, r: r.right, b: r.bottom, x: (r.left + r.right) / 2, y: (r.top + r.bottom) / 2 }; };
  const vis = (s) => [...document.querySelectorAll(s)].find((x) => x.getClientRects().length && getComputedStyle(x).visibility !== 'hidden');`;
const inside = (r, P, pad = 0) => { const i = P.insets || {}; return r && r.l >= (i.left || 0) - pad && r.t >= (i.top || 0) - pad && r.r <= P.w - (i.right || 0) + pad && r.b <= P.h - (i.bottom || 0) + pad; };
const overlap = (a, b) => a && b && a.l < b.r && b.l < a.r && a.t < b.b && b.t < a.b;
const fmt = (r) => (r ? `${r.l.toFixed(0)},${r.t.toFixed(0)}-${r.r.toFixed(0)},${r.b.toFixed(0)}` : 'none');

for (const game of games) {
  const phones = game === 'overlay' ? ['android', 'iphone'] : game === 'sizzle' ? ['android', 'iphoneLocked90', 'iphoneLocked270'] : [...LAND, 'portrait'];
  for (const ph of phones) {
    if (only && !only.includes(ph)) continue;
    const P = PHONES[ph], tag = `${game}/${ph}`;
    const kinds = game === 'overlay' ? ['glide', 'trapdoor', 'bumper'] : [null];
    for (const ovGame of kinds) {
      const t2 = ovGame ? `${tag}/${ovGame}` : tag;
      const page = await B.open(P, '/test/controller-view.html' + (ovGame ? `?game=${ovGame}&glide=stick&overlay=1` : URL[game]));
      check(page.ready, `${t2}: the page is up`);
      if (!page.ready) { await page.close(); continue; }
      if (P.insets) check(page.insetsOk, `${t2}: the safe-area insets are emulated`);
      const tilt = game === 'glide-tilt';
      // gravity as held. Glide Tilt: the pose streams as deviceorientation events (as a phone sends them, about 50 a second), so the test
      // can move it: a roll, a pitch
      const side = P.force || (P.angle === 90 ? 90 : P.angle === 270 ? -90 : 0);
      const b0 = side ? 0 : 40, g0 = side > 0 ? -70 : side < 0 ? 70 : 0;
      const pose = (beta, gamma) => page.ev(`(() => { globalThis.__pose = [${beta}, ${gamma}]; if (!globalThis.__pf) globalThis.__pf = setInterval(() => dispatchEvent(new DeviceOrientationEvent('deviceorientation', { alpha: 0, beta: __pose[0], gamma: __pose[1] })), 20); })()`);
      if (!tilt) await page.holdSensors(); else await pose(b0, g0);
      await sleep(700);
      const st = await page.ev(`(() => { const root = document.querySelector('.play-root'); return { land: root ? root.classList.contains('land') : null, html: document.documentElement.className, mode: __ctl.ctl.mode, rot: (__ctl.screen && __ctl.screen.orient) ? __ctl.screen.orient.rot : 0 }; })()`);
      const rot = st.rot;
      if (game === 'sizzle') {
        // portrait only: held sideways in an upright browser nothing turns; a landscape browser asks for the phone upright
        const z = await page.ev(`(() => { ${rectJs} return { pad: R(vis('.panpad')), card: R(vis('.upright-card')) }; })()`);
        if (P.force) {
          check(!/rot90|rot270|ctl-land/.test(st.html) && st.land === false, `${t2}: Sizzle keeps the portrait layout (${st.html})`);
          check(z.pad && z.pad.b - z.pad.t > 200 && !z.card, `${t2}: the pan keeps its size and no card shows (pad ${fmt(z.pad)})`);
        } else check(!!z.card && inside(z.card, P), `${t2}: a landscape browser shows the "hold it upright" card (${fmt(z.card)})`);
        check(page.errors.length === 0, `${t2}: no page errors (${page.errors.slice(0, 2).join(' | ')})`);
        await page.close();
        continue;
      }
      const landWanted = ph !== 'portrait';
      if (!ovGame) {
        check(st.land === landWanted, `${t2}: ${landWanted ? 'landscape' : 'portrait'} layout (land ${st.land})`);
        if (P.force) check(st.html.split(' ').includes(P.force > 0 ? 'rot90' : 'rot270') && rot === P.force, `${t2}: the UI is turned ${P.force} degrees (${st.html}; rot ${rot})`);
        else check(!/rot90|rot270/.test(st.html) && rot === 0, `${t2}: the UI is not turned (${st.html})`);
      }
      if (ph === 'portrait') {
        // portrait as always: the header shows, the controls fill the column under it
        const pr = await page.ev(`(() => { ${rectJs} return { hdr: R(vis('#hdr')), pad: R(vis('.stickpad, .tiltpad')), gear: R(vis('.play-gear')) }; })()`);
        check(pr.hdr && pr.hdr.b > 40 && !pr.gear && pr.pad && pr.pad.t > pr.hdr.b, `${t2}: the portrait layout is unchanged (header ${fmt(pr.hdr)}, pad ${fmt(pr.pad)})`);
      }
      // ---------------------------------------------------------------- where the controls are
      const L = await page.ev(`(() => { ${rectJs}
        const hit = (r, sel) => { if (!r) return null; const e = document.elementFromPoint(r.x, r.y); return e ? (e.closest(sel) ? 'ok' : (e.className && e.className.baseVal === undefined ? e.className : e.tagName)) : null; };
        const stick = R(vis('.stickpad:not([hidden]) .stick-base')), dash = R(vis('.dash')), dial = R(vis('.tiltpad:not([hidden]) .att-dial'));
        const head = R(vis('.play-head .play-top')), hint = R(vis('.hintline')), gear = R(vis('.play-gear')), ready = R(vis('.btn.ready')), rules = R(vis('.play-bottom > .btn')), top = R(vis('.ctl-top'));
        return { stick, dash, dial, head, hint, gear, ready, rules, top, hitStick: hit(stick, '.stickpad'), hitDash: hit(dash, '.dash'), hitReady: hit(ready, '.btn.ready'), hitGear: hit(gear, '.play-gear') }; })()`);
      const stickGame = game !== 'glide-tilt';
      const dashGame = game === 'trapdoor' || game === 'bumper' || ovGame === 'trapdoor' || ovGame === 'bumper';
      if (stickGame) {
        check(inside(L.stick, P), `${t2}: the stick is inside the safe area (${fmt(L.stick)})`);
        check(L.hitStick === 'ok', `${t2}: the stick pad is under the left thumb (${L.hitStick})`);
      } else check(inside(L.dial, P), `${t2}: the attitude dial is inside the safe area (${fmt(L.dial)})`);
      if (dashGame) {
        check(inside(L.dash, P), `${t2}: the button is inside the safe area (${fmt(L.dash)})`);
        check(L.hitDash === 'ok', `${t2}: the button is under the right thumb (${L.hitDash})`);
      }
      if (landWanted) {
        // in the player's view: the stick in the lower left, the button in the lower right (UI axes from the screen rects)
        const ui = (r) => { if (!r) return null; const [x, y] = rot === 90 ? [r.y, P.w - r.x] : rot === -90 ? [P.h - r.y, r.x] : [r.x, r.y]; return { x, y }; };
        const W = rot ? P.h : P.w, H = rot ? P.w : P.h;
        if (stickGame) { const s = ui(L.stick); check(s.x < W * 0.3 && s.y > H * 0.5, `${t2}: the stick rests in the bottom left of the player's view (${s.x.toFixed(0)},${s.y.toFixed(0)} of ${W}x${H})`); }
        if (dashGame) { const d = ui(L.dash); check(d.x > W * 0.7 && d.y > H * 0.5, `${t2}: the button sits in the bottom right of the player's view (${d.x.toFixed(0)},${d.y.toFixed(0)} of ${W}x${H})`); }
        if (!ovGame) {
          for (const [n, r] of [['title', L.head], ['hint', L.hint], ['gear', L.gear], ['ready', L.ready], ['rules', L.rules], ['glide row', L.top]]) {
            if (!r) continue;
            check(inside(r, P, 0.5), `${t2}: the ${n} is inside the safe area (${fmt(r)})`);
            check(!overlap(r, L.stick) && !overlap(r, L.dash), `${t2}: the ${n} is clear of the thumbs (${fmt(r)} vs stick ${fmt(L.stick)}, button ${fmt(L.dash)})`);
          }
          check(L.hitReady === 'ok' && L.hitGear === 'ok', `${t2}: Ready and the gear answer taps (${L.hitReady}, ${L.hitGear})`);
        }
      }
      // ---------------------------------------------------------------- input
      const last = () => page.ev('__ctl.inputs[__ctl.inputs.length - 1]');
      if (stickGame) {
        const s0 = { x: L.stick.x, y: L.stick.y };
        const go = async (ux, uy) => { const [dx, dy] = viewMove(rot, ux, uy); await page.touch('touchMove', [{ x: s0.x + dx, y: s0.y + dy, id: 1 }]); await sleep(300); return last(); };
        await page.touch('touchStart', [{ x: s0.x, y: s0.y, id: 1 }]); await sleep(60);
        const g = game.startsWith('glide') || ovGame === 'glide';
        const ax = (v) => (g ? [v.tx / 0.7, v.ty / 0.7] : [v.sx, v.sy]);
        let v = await go(0, -60);
        let [x, y] = ax(v);
        check(y > 0.85 && Math.abs(x) < 0.15, `${t2}: a stick drag up in the player's view is up (x ${x.toFixed(2)}, y ${y.toFixed(2)})`);
        v = await go(60, 0); [x, y] = ax(v);
        check(x > 0.85 && Math.abs(y) < 0.15, `${t2}: a stick drag right in the player's view is right (x ${x.toFixed(2)}, y ${y.toFixed(2)})`);
        if (dashGame) {
          // the second thumb on the button while the first holds the stick right
          const [dx, dy] = viewMove(rot, 60, 0);
          const held = { x: s0.x + dx, y: s0.y + dy, id: 1 };
          await page.touch('touchStart', [held, { x: L.dash.x, y: L.dash.y, id: 2 }]); await sleep(200);
          v = await last();
          check(v.b === 1 && v.sx > 0.85, `${t2}: both thumbs: the button sends A while the stick holds right (b ${v.b}, sx ${v.sx.toFixed(2)})`);
          if (ovGame) {
            const cb = await page.ev('({ axis: __ctl.axis, button: __ctl.button })');
            check(cb.button === true && cb.axis[0] > 0.85, `${t2}: the overlay's onAxis / onButton report it (${JSON.stringify(cb)})`);
          }
          await page.touch('touchEnd', [{ x: L.dash.x, y: L.dash.y, id: 2 }]); await sleep(200);
          v = await last();
          check(v.b === 0 && v.sx > 0.85, `${t2}: the button lets go of A, the stick still holds (b ${v.b}, sx ${v.sx.toFixed(2)})`);
        }
        await page.touch('touchEnd', []); await sleep(250);
        v = await last(); [x, y] = ax(v);
        check(Math.abs(x) < 0.05 && Math.abs(y) < 0.05, `${t2}: the stick lets go (x ${x.toFixed(2)}, y ${y.toFixed(2)})`);
        if (dashGame) {
          await page.touch('touchStart', [{ x: L.dash.x, y: L.dash.y, id: 3 }]); await sleep(150);
          v = await last();
          check(v.b === 1, `${t2}: the button alone sends A (b ${v.b})`);
          await page.touch('touchEnd', []); await sleep(150);
        }
      } else {
        // Glide Tilt: the tilt follows the held orientation. The pose as held, calibrated; then a roll to the player's right, then the
        // player's top edge raised.
        check(st.mode === 'tilt', `${t2}: tilt steers (${st.mode})`);
        await pose(b0, g0); await sleep(300);
        await page.ev(`import('/js/sensors.js').then((m) => m.calibrate())`); await sleep(300);
        // roll right in the player's view: the view's right edge goes down
        const roll = side > 0 ? [b0 + 20, g0] : side < 0 ? [b0 - 20, g0] : [b0, g0 + 20];
        await pose(...roll); await sleep(500);
        let v = await last();
        check(v.tx > 0.3 && Math.abs(v.ty) < 0.15, `${t2}: a roll to the player's right steers right (tx ${v.tx.toFixed(2)}, ty ${v.ty.toFixed(2)})`);
        // the view's top edge raised (for a phone turned counter-clockwise that is the device's right edge)
        const pitch = side > 0 ? [b0, g0 - 12] : side < 0 ? [b0, g0 + 12] : [b0 + 20, g0];
        await pose(...pitch); await sleep(500);
        v = await last();
        check(v.ty > 0.2 && Math.abs(v.tx) < 0.15, `${t2}: raising the player's top edge pitches up (tx ${v.tx.toFixed(2)}, ty ${v.ty.toFixed(2)})`);
        const html = await page.ev('document.documentElement.className');
        check(html === st.html, `${t2}: the UI does not turn while tilting (${html})`);
      }
      // ---------------------------------------------------------------- the settings sheet from the top bar's gear
      if (landWanted && !ovGame) {
        await page.touch('touchStart', [{ x: L.gear.x, y: L.gear.y, id: 5 }]); await sleep(40); await page.touch('touchEnd', []);
        let sh = null;   // the first sheet of a fresh browser can take a moment (the graphics benchmark row): wait for it, then for its slide-in
        for (let i = 0; i < 30 && !sh; i++) { await sleep(150); sh = await page.ev(`(() => { ${rectJs} return R(document.querySelector('#sheets .sheet')); })()`); }
        await sleep(500);
        if (sh) sh = await page.ev(`(() => { ${rectJs} return R(document.querySelector('#sheets .sheet')); })()`);
        check(sh && sh.l >= -1 && sh.t >= -1 && sh.r <= P.w + 1 && sh.b <= P.h + 1, `${t2}: the gear opens the settings sheet inside the screen (${fmt(sh)})`);
      }
      check(page.errors.length === 0, `${t2}: no page errors (${page.errors.slice(0, 2).join(' | ')})`);
      await page.close();
    }
  }
}
console.log(`controller-landscape: ${passed} passed, ${failed} failed`);
B.close();
setTimeout(() => process.exit(failed ? 1 : 0), 900);
