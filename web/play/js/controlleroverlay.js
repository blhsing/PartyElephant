// Party Elephant phone page: the touch controls of the controller minigames as one reusable component, and the landscape turn of the
// screen that holds them.
//   controllerOverlay(kind, { onAxis, onButton, transparent = true, landscape = true })
//     -> { el, relayout(), destroy(), sample(), feedback(fb), setLandscape(on), landscape(), mode }
//     kind: 'stick' | 'stickdash' (Bumper Bash: hold to charge the dash) | 'shove' (Trapdoor Twirl: a plain shove with a cooldown) |
//           'tilt' | 'glide' (Glide Academy: Tilt | Stick).
//     Landscape (`land-ctl`: the stick at the bottom left, the action button at the bottom right, both clear of the safe-area insets,
//     semi-transparent) or portrait (the laptop-mode play screen as it always was: landscape false). `transparent` drops every background
//     so the controls sit over a game view (a canvas); `el` fills its positioned parent (put it last, above the canvas).
//     onAxis(x, y): the stick (stick kinds: -1..1, y up) or Glide's steering (tilt or stick, the game's tx / ty) whenever it changes;
//     onButton(down): the action button (A) pressed / released. Both are optional: `sample()` gives the whole input packet
//     { sx, sy, b, tx, ty, f } (docs/PROTOCOL.md input) at any time. relayout(): after the parent's size or turn changed.
//     feedback(fb): the server's phone feedback (cooldown ring, airborne, lives ...). destroy(): stops everything.
//   orientUi(root) turns a screen into landscape: the browser's own landscape, or a portrait browser (orientation lock) held sideways,
//     read from gravity as the drive screens do (drivepad.js makeLandscape: html.rot90 / rot270, uiTransform), but a phone held upright
//     keeps the portrait layout.
import { h, t, clamp, env, prefs, savePrefs, getLang } from './base.js';
import { icon, ICONS } from './widgets.js';
import { motion, sensorsUsable, calibrate } from './sensors.js';
import { play, vibrate } from './fx.js';
import { GravitySource, rotVec, uiTransform } from './rallydrive.js';
import { screenAngle } from './drivepad.js';

const STICK_R = 62;      // px of knob travel = full deflection
const STICK_HOME = 104;  // landscape: the stick rests this far from the pad's bottom-left corner (base radius 86 + a margin)

// Desktop testing: arrows / WASD = stick or tilt, Space = dash / flick.
export const keys = new Set();
addEventListener('keydown', (e) => { if (!e.target.closest || !e.target.closest('input,textarea')) keys.add(e.key.toLowerCase()); });
addEventListener('keyup', (e) => keys.delete(e.key.toLowerCase()));
addEventListener('blur', () => keys.clear());
export const keyAxis = () => {
  const k = (a, b) => (keys.has(a) || keys.has(b) ? 1 : 0);
  return { x: k('arrowright', 'd') - k('arrowleft', 'a'), y: k('arrowup', 'w') - k('arrowdown', 's') };
};

/** A pointer position in `el`'s own (untransformed) axes, under the UI's turn (orientUi: motion.uiTurn). */
function localPoint(el, cx, cy) {
  const r = el.getBoundingClientRect();
  const rot = motion.uiTurn || 0;
  if (rot === 90) return [cy - r.top, r.right - cx];
  if (rot === -90) return [r.bottom - cy, cx - r.left];
  return [cx - r.left, cy - r.top];
}

/** Floating virtual joystick inside `pad`: the touch-down point becomes the centre. At rest it sits in the middle, or near the
 *  bottom-left corner when the pad says `data-home="corner"` (landscape). */
function makeStick(pad) {
  const base = h('div.stick-base', { html: '<svg viewBox="0 0 172 172"><g fill="none" stroke="#3A2348" stroke-opacity=".28" stroke-width="7" stroke-linecap="round" stroke-linejoin="round"><path d="M74 24l12-11 12 11M74 148l12 11 12-11M24 74L13 86l11 12M148 74l11 12-11 12"/></g></svg>' });
  const knob = h('div.stick-knob', h('i.shine'));
  pad.append(base, knob);
  const out = { x: 0, y: 0, active: false };
  let pid = null, ox = 0, oy = 0;
  const place = (el, x, y) => { el.style.transform = `translate3d(${x}px,${y}px,0)`; };
  const home = () => {
    const w = pad.clientWidth, hh = pad.clientHeight;
    if (pad.dataset.home === 'corner') { ox = Math.min(w / 2, STICK_HOME); oy = Math.max(hh / 2, hh - STICK_HOME); }
    else { ox = w / 2; oy = hh / 2; }
    place(base, ox, oy); place(knob, ox, oy);
  };
  const move = (e) => {
    const [px, py] = localPoint(pad, e.clientX, e.clientY);
    let dx = px - ox, dy = py - oy;
    const d = Math.hypot(dx, dy);
    if (d > STICK_R) { // drag the base along so the thumb never runs out of travel
      const over = d - STICK_R;
      ox += dx / d * over; oy += dy / d * over;
      dx = dx / d * STICK_R; dy = dy / d * STICK_R;
      place(base, ox, oy);
    }
    place(knob, ox + dx, oy + dy);
    out.x = dx / STICK_R; out.y = -dy / STICK_R;
  };
  const down = (e) => {
    if (pid !== null) return;
    pid = e.pointerId;
    try { pad.setPointerCapture(pid); } catch { }
    const [px, py] = localPoint(pad, e.clientX, e.clientY);
    ox = clamp(px, STICK_R, pad.clientWidth - STICK_R); oy = clamp(py, STICK_R, pad.clientHeight - STICK_R);
    place(base, ox, oy);
    out.active = true; pad.classList.add('active');
    move(e);
    e.preventDefault();
  };
  const up = (e) => {
    if (e.pointerId !== pid) return;
    pid = null; out.x = 0; out.y = 0; out.active = false; pad.classList.remove('active');
    home();
  };
  pad.addEventListener('pointerdown', down);
  pad.addEventListener('pointermove', (e) => { if (e.pointerId === pid) move(e); });
  pad.addEventListener('pointerup', up);
  pad.addEventListener('pointercancel', up);
  const ro = new ResizeObserver(() => { if (pid === null) home(); });
  ro.observe(pad);
  requestAnimationFrame(home);
  return {
    read() {
      const k = keyAxis();
      if (!out.active && (k.x || k.y)) { const n = Math.hypot(k.x, k.y) || 1; return { x: k.x / n, y: k.y / n }; }
      return out;
    },
    home() { if (pid === null) home(); },
    destroy() { ro.disconnect(); },
  };
}

function hearts(n, max = 3) {
  return Array.from({ length: max }, (_, i) => h('span.ic.heart' + (i < n ? '' : '.lost'), { html: i < n ? ICONS.heart : ICONS.heartEmpty }));
}

// ---------------------------------------------------------------- stick / stick + dash
// Bumper Bash charge-up dash (PLAN §4): hold to charge (ring fills locally from the press time, no network delay;
// full after DASH_FULL_MS), release to launch; `b` stays 1 in every input packet while the button is held, also when
// the finger slides off it (pointer capture). After release the ring shows the cooldown from `fb.progress`.
// `fb` state `charging` carries the server's charge in `progress`; the local clock is re-synced to it when they drift.
const DASH_FULL_MS = 1000;
function stickController(withDash, shove = false) {
  // shove (Trapdoor Twirl): the same button as a plain tap with a cooldown ring — no charge, no FULL
  const pad = h('div.pad.stickpad', h('span.pad-hint', t('ctl.stickHint')));
  const stick = makeStick(pad);
  let dashHeld = false, dashEl = null, ringEl = null, chargeEl = null, fullEl = null, lastReady = true, ready = true;
  let pressAt = 0, chargeAt = 0, dashPid = null, wasFull = false, raf = 0;
  const airTag = h('div.airborne-tag', icon('bumper'), h('b', t('ctl.airborne')));
  const el = h('div.ctl.' + (withDash ? 'ctl-dash' : 'ctl-stick'), pad, withDash && airTag);
  // PROTOCOL bumper: charge = (held s / 1.0)², full at 1 s; charging starts only once the dash is ready
  const charge = () => (!shove && dashHeld && chargeAt ? clamp(((performance.now() - chargeAt) / DASH_FULL_MS) ** 2, 0, 1) : 0);
  function paintCharge() {
    raf = 0;
    if (!dashEl) return;
    const c = charge();
    chargeEl.style.setProperty('--c', c.toFixed(3));
    dashEl.classList.toggle('charging', dashHeld && !shove);
    const full = dashHeld && c >= 1;
    if (full && !wasFull) { dashEl.classList.remove('full'); void dashEl.offsetWidth; dashEl.classList.add('full'); play('tap', 0.5); } // the server's `tick` haptic buzzes
    if (!dashHeld) dashEl.classList.remove('full');
    wasFull = full;
    if (dashHeld) raf = requestAnimationFrame(paintCharge);
  }
  if (withDash) {
    ringEl = h('i.cool');
    chargeEl = h('i.charge');
    fullEl = h('b.dash-full', t('ctl.dashFull'));
    const sw = env.isIOS ? h('input.hx', { type: 'checkbox', switch: true, 'aria-label': t('ctl.dash') }) : null;
    dashEl = h((env.isIOS ? 'label.dash' : 'div.dash') + (shove ? '.shove' : ''), { role: 'button' }, sw, ringEl, !shove && chargeEl, h('span.dash-face', icon(shove ? 'hand' : 'bolt'), h('b', t(shove ? 'ctl.shove' : 'ctl.dash'))), !shove && fullEl);
    const down = (e) => {
      if (dashPid !== null) return;
      dashPid = e.pointerId;
      try { dashEl.setPointerCapture(dashPid); } catch { } // keep holding when the thumb slides off the button
      dashHeld = true; pressAt = performance.now(); chargeAt = ready ? pressAt : 0; wasFull = false;
      dashEl.classList.add('down');
      vibrate('tap', 0.5);
      if (!raf) raf = requestAnimationFrame(paintCharge);
      if (!env.isIOS) e.preventDefault(); // iOS: the label's switch gives its native tick
    };
    const up = (e) => {
      if (e.pointerId !== dashPid) return;
      dashPid = null; dashHeld = false; chargeAt = 0;
      dashEl.classList.remove('down');
      paintCharge();
    };
    dashEl.addEventListener('pointerdown', down);
    dashEl.addEventListener('pointerup', up);
    dashEl.addEventListener('pointercancel', up);
    dashEl.addEventListener('lostpointercapture', up);
    el.append(h('div.dash-col', dashEl));
  }
  return {
    el, sticks: [stick],
    sample() {
      const s = stick.read();
      // keyboard (desktop tests): Space holds the dash like the button
      const key = keys.has(' ');
      if (withDash && key !== (dashEl.dataset.key === '1')) {
        dashEl.dataset.key = key ? '1' : '';
        if (dashPid === null) { dashHeld = key; if (key) { pressAt = performance.now(); chargeAt = ready ? pressAt : 0; wasFull = false; if (!raf) raf = requestAnimationFrame(paintCharge); } else paintCharge(); }
      }
      return { sx: s.x, sy: s.y, b: dashHeld ? 1 : 0, tx: 0, ty: 0, f: 0 };
    },
    feedback(fb) {
      // got shoved (Trapdoor Twirl): the victim's `bump` haptic shakes the controller (app.js onHaptic); a `shoved` state too
      if (fb.state === 'shoved' && !el.classList.contains('shoved')) { el.classList.add('shoved'); setTimeout(() => el.classList.remove('shoved'), 450); }
      if (!withDash) return;
      // Bumper `airborne`: popped into the air by a hit — no steering or dash until it lands (PROTOCOL bumper)
      const air = fb.state === 'airborne';
      if (air !== el.classList.contains('airborne')) {
        el.classList.toggle('airborne', air);
        if (air) { vibrate('bump', 0.8); play('hit', 0.5); airTag.classList.remove('pop'); void airTag.offsetWidth; airTag.classList.add('pop'); }
      }
      const p = fb.progress == null ? 1 : clamp(fb.progress, 0, 1);
      if (fb.state === 'charging') {
        // reconcile the local charge with the server's (only when they drift apart, so the ring does not jitter)
        if (dashHeld) {
          const at = performance.now() - Math.sqrt(p) * DASH_FULL_MS;
          if (!chargeAt || Math.abs(at - chargeAt) > 150) chargeAt = at;
        }
        return;
      }
      ringEl.style.setProperty('--p', String(p));
      ready = fb.state === 'dashReady' || p >= 1;
      if (ready && dashHeld && !chargeAt) chargeAt = performance.now(); // held through the cooldown: charging starts now
      dashEl.classList.toggle('ready', ready);
      if (ready && !lastReady) vibrate('tick', 0.4);
      lastReady = ready;
    },
    /** Local charge 0..1 (tests). */
    get charge() { return charge(); },
    destroy() { stick.destroy(); if (raf) cancelAnimationFrame(raf); },
  };
}

// ---------------------------------------------------------------- tilt / Glide (Tilt | Stick, PLAN §4)
const GLIDE_MODES = ['tilt', 'stick'];
const STICK_FULL = 0.7;       // full stick = a little past full steering (the game reads 0.6 as full), like a full tilt
const STICK_SMOOTH_S = 0.07;  // light smoothing so the stick is no twitchier than tilting
function tiltController(glide = false) {
  const glider = h('div.att-glider', { html: '<svg viewBox="0 0 64 64"><path d="M32 6l26 46-26-10L6 52z" fill="var(--slot)" stroke="#3A2348" stroke-width="4" stroke-linejoin="round"/><path d="M32 6v36" stroke="#3A2348" stroke-width="3"/><path d="M32 10l-16 34 16-5z" fill="#fff" opacity=".35"/></svg>' });
  const dial = h('div.att-dial', h('i.att-ring.r1'), h('i.att-ring.r2'), h('i.att-cross'), glider);
  const mode = h('div.pad-hint');
  const recenter = h('button.minibtn', { type: 'button', onclick: () => { calibrate(); vibrate('tap'); play('tap', 0.6); } }, t('ctl.recenter'));
  const lives = h('div.lives');
  // Glide Academy: Tilt | Stick, remembered on this phone; changeable during practice
  const seg = h('div.ctl-seg', GLIDE_MODES.map((m) => h('button.seg-b', { type: 'button', 'data-m': m, onclick: () => { if (prefs.glideCtl !== m) { savePrefs({ glideCtl: m }); play('tap', 0.6); vibrate('tap'); } } },
    icon(m === 'tilt' ? 'phone' : m), h('span', t('glide.ctl' + m[0].toUpperCase() + m.slice(1))))));
  const tiltpad = h('div.pad.tiltpad', dial, mode);
  // Stick: the same floating joystick as Trapdoor / Bumper (also the automatic choice without motion sensors)
  const stickHint = h('span.pad-hint');
  const stickpad = h('div.pad.stickpad.glidestick', stickHint);
  const stick = makeStick(stickpad);
  const el = h('div.ctl.ctl-tilt', h('div.ctl-top', lives, seg, recenter), tiltpad, stickpad);
  const sm = { x: 0, y: 0 };
  let lastT = 0, usable = null, lastLives = -1, current = 'tilt';
  const pref = () => (GLIDE_MODES.includes(prefs.glideCtl) ? prefs.glideCtl : 'tilt');
  /** The control in use: the chosen one, or the stick when tilting does not work here. */
  const eff = () => {
    const p = glide ? pref() : 'tilt';
    if (p === 'tilt') return sensorsUsable() ? 'tilt' : 'stick';
    return 'stick';
  };
  const read = (m) => {
    if (m === 'tilt') return motion.tilt;
    const s = stick.read();
    const now = performance.now();
    const dt = lastT ? Math.min(0.1, (now - lastT) / 1000) : 0.016;
    lastT = now;
    const k = 1 - Math.exp(-dt / STICK_SMOOTH_S);
    sm.x += (s.x * STICK_FULL - sm.x) * k; sm.y += (s.y * STICK_FULL - sm.y) * k;
    if (Math.abs(sm.x) < 0.005) sm.x = 0;
    if (Math.abs(sm.y) < 0.005) sm.y = 0;
    return sm;
  };
  seg.hidden = !glide;
  return {
    el, sticks: [stick],
    /** 'tilt' while the phone's tilt steers (the screen must not turn under it), else 'stick'. */
    get mode() { return current; },
    sample() {
      const m = eff();
      current = m;
      const c = read(m);
      const key = m + ':' + pref() + ':' + getLang();
      if (key !== usable) {
        usable = key;
        mode.textContent = t('ctl.tiltHint');
        // chose Tilt but the phone cannot do it: say why the stick is shown
        stickHint.textContent = t(glide && pref() !== 'stick' ? 'glide.stickAuto' : 'ctl.stickHint');
        recenter.hidden = m !== 'tilt'; // the stick needs no re-centring
        tiltpad.hidden = m === 'stick'; stickpad.hidden = m !== 'stick';
        el.classList.toggle('stickmode', m === 'stick');
        seg.querySelectorAll('.seg-b').forEach((b) => b.classList.toggle('on', b.dataset.m === pref()));
        if (m !== 'stick') { sm.x = sm.y = 0; }
        if (m === 'stick') requestAnimationFrame(() => stick.home());
      }
      if (m !== 'stick') {
        const R = dial.clientWidth / 2 - 30;
        const x = clamp(c.x / 0.7, -1, 1), y = clamp(c.y / 0.7, -1, 1);
        glider.style.transform = `translate3d(${(x * R).toFixed(1)}px,${(-y * R).toFixed(1)}px,0) rotate(${(x * 28).toFixed(1)}deg)`;
      }
      return { sx: 0, sy: 0, b: 0, tx: c.x, ty: c.y, f: 0 };
    },
    feedback(fb) {
      if (fb.lives != null && fb.lives !== lastLives) { lastLives = fb.lives; lives.replaceChildren(...hearts(fb.lives)); }
      el.classList.toggle('hit', fb.state === 'hit');
    },
    destroy() { stick.destroy(); },
  };
}

/**
 * The controls of a controller minigame (see the top of this file). Defaults suit a game view underneath (landscape, transparent);
 * the laptop-mode play screen asks for { landscape: false, transparent: false } and switches with `setLandscape(on)` (orientUi).
 */
export function controllerOverlay(kind, { onAxis = null, onButton = null, transparent = true, landscape = true } = {}) {
  const k = String(kind || 'stick').toLowerCase();
  const c = k === 'stickdash' ? stickController(true, false) : k === 'shove' ? stickController(true, true)
    : k === 'tilt' ? tiltController(false) : k === 'glide' ? tiltController(true) : stickController(false);
  c.el.classList.add('ctl-ov');
  if (transparent) c.el.classList.add('ov-clear');
  const rehome = () => c.sticks.forEach((s) => s.home());
  c.setLandscape = (on) => {
    on = !!on;
    c.el.classList.toggle('land-ctl', on);
    c.el.querySelectorAll('.stickpad').forEach((p) => { if (on) p.dataset.home = 'corner'; else delete p.dataset.home; });
    requestAnimationFrame(rehome);
  };
  c.landscape = () => c.el.classList.contains('land-ctl');
  c.relayout = () => { rehome(); requestAnimationFrame(rehome); };
  if (landscape) c.setLandscape(true);
  // callbacks: the input sampled once per frame, reported on change (the play screen polls sample() itself and passes none)
  if (onAxis || onButton) {
    const glideLike = k === 'tilt' || k === 'glide';
    let ax = null, ay = null, bt = null, raf = 0;
    const loop = () => {
      raf = requestAnimationFrame(loop);
      const s = c.sample();
      const x = glideLike ? s.tx : s.sx, y = glideLike ? s.ty : s.sy;
      if (onAxis && (x !== ax || y !== ay)) { ax = x; ay = y; try { onAxis(x, y); } catch (e) { console.error(e); } }
      const b = !!s.b;
      if (onButton && b !== bt) { const first = bt === null; bt = b; if (!first || b) try { onButton(b); } catch (e) { console.error(e); } }
    };
    raf = requestAnimationFrame(loop);
    const d = c.destroy;
    c.destroy = () => { cancelAnimationFrame(raf); d(); c.el.remove(); };
  }
  return c;
}

// ---------------------------------------------------------------- landscape turn
const SIDE_G = 0.5;        // in-plane gravity (g) needed to judge the pose; flatter holds keep the current layout
const SIDE_IN = 60;        // degrees from upright: held sideways (like the phone's own auto-rotate)
const SIDE_OUT = 35;       // back within this of upright: portrait again
const SIDE_MS = 300;       // a new pose must hold this long
/**
 * Lays `root` out in landscape when the phone is held sideways: the browser's own landscape viewport (no turn), or a portrait viewport
 * whose phone is held sideways (orientation lock): the root turned 90 / -90 degrees so its top edge is the phone's upper long edge, as the
 * drive screens do (html.rot90 / rot270 also turn #sheets, #pause, #link). An upright phone keeps the portrait layout.
 * `root` gets `land`, its size and turn, and the safe-area insets in its own axes as --ul, --ur, --ut, --ub.
 * `canTurn()` false: no turn from gravity now (Glide's tilt is steering), except `repick()` (on calibrate) and the very first reading.
 * `onChange(land, rot)` after every layout change.
 */
export function orientUi(root, { canTurn = () => true, onChange } = {}) {
  const grav = new GravitySource(env.isIOS);
  let side = 0, want = 0, since = 0, sm = null, key = '', raf = 0, first = true, lastUp = null, lastUpAt = 0;
  function sense(now) {
    const ori = motion.rawAt && now - motion.rawAt < 400 ? [motion.raw.beta, motion.raw.gamma] : null;
    const acc = motion.acc && now - motion.accAt < 400 ? motion.acc : null;
    const d = grav.read(ori, acc);
    if (!d) { sm = null; return null; }
    if (!sm) sm = [d[0], d[1]]; else { sm[0] += (d[0] - sm[0]) * 0.4; sm[1] += (d[1] - sm[1]) * 0.4; }
    return rotVec(sm[0], sm[1], screenAngle());
  }
  /** The pose from the up vector in viewport axes: 0 upright, 90 the right edge up (turned counter-clockwise), -90 the left edge up. */
  function judge(u, now, atOnce) {
    if (!u) return;
    const m = Math.hypot(u[0], u[1]);
    if (m < (atOnce ? 0.35 : SIDE_G)) { since = 0; return; }
    const th = Math.atan2(u[0], u[1]) * 180 / Math.PI;
    const inn = atOnce ? 45 : SIDE_IN, out = atOnce ? 45 : SIDE_OUT;
    let w = side;
    if (th > inn && th < 150) w = 90;
    else if (th < -inn && th > -150) w = -90;
    else if (Math.abs(th) < out) w = 0;
    if (w === side) { since = 0; return; }
    if (atOnce) { side = w; since = 0; return; }
    if (w !== want || !since) { want = w; since = now || 1; return; }
    if (now - since >= SIDE_MS) { side = w; since = 0; }
  }
  function layout() {
    const w = window.innerWidth, hh = window.innerHeight;
    const rot = hh > w ? side : 0;
    const land = hh <= w || rot !== 0;
    const k = rot + '|' + w + '|' + hh + '|' + land;
    if (k === key) return;
    key = k;
    if (rot) {
      const tr = uiTransform(rot, w, hh);
      root.style.width = tr.width + 'px'; root.style.height = tr.height + 'px'; root.style.transform = tr.transform;
    } else { root.style.width = ''; root.style.height = ''; root.style.transform = ''; }
    const html = document.documentElement;
    html.classList.toggle('rot90', rot === 90); html.classList.toggle('rot270', rot === -90);
    html.classList.toggle('ctl-land', land);
    root.classList.toggle('land', land);
    root.classList.toggle('turned', rot !== 0);
    // the safe-area insets in the root's own axes (the device's top edge is the UI's left side when turned counter-clockwise)
    const ins = rot === 90 ? ['--sat', '--sab', '--sar', '--sal'] : rot === -90 ? ['--sab', '--sat', '--sal', '--sar'] : ['--sal', '--sar', '--sat', '--sab'];
    ['--ul', '--ur', '--ut', '--ub'].forEach((v, i) => root.style.setProperty(v, `var(${ins[i]})`));
    motion.uiTurn = rot;
    if (onChange) onChange(land, rot);
  }
  function tick() {
    raf = requestAnimationFrame(tick);
    const now = performance.now();
    const up = sense(now);
    if (up) { lastUp = up; lastUpAt = now; }
    if (up && first) { first = false; judge(up, now, true); }
    else if (canTurn()) judge(up, now, false);
    else since = 0;
    layout();
  }
  layout();
  raf = requestAnimationFrame(tick);
  return {
    get land() { return root.classList.contains('land'); },
    get rot() { return motion.uiTurn || 0; },
    /** Judge the pose right now from the newest reading (a calibration: the player holds the phone as they mean to play). */
    repick() { const now = performance.now(); if (lastUp && now - lastUpAt < 400) judge(lastUp, now, true); layout(); },
    relayout() { key = ''; layout(); },
    destroy() {
      cancelAnimationFrame(raf);
      motion.uiTurn = 0;
      document.documentElement.classList.remove('rot90', 'rot270', 'ctl-land');
    },
  };
}
