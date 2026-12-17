// Party Elephant phone page: "Turn your phone sideways", the one full-screen prompt every landscape screen shows while the phone is held
// upright (the TV broadcast view on a phone, Jingle Rally, Jingle Pop, and the online Glide Academy / Trapdoor Twirl / Bumper Bash screens).
//   turnPrompt({ kind, host, upright, exits, onChange }) -> { el, shown, rot, update(), destroy() }
//     kind: 'drive' (Rally, Pop: the steering-wheel tip) | 'game' (the stick / tilt games) | 'tv' (the broadcast).
//     host: where the prompt goes (default document.body: above the game screen and the header, under the pause / link veils and the
//       sheets, so the rules sheet and its "Turn on motion" stay usable over it; over the TV view's root, app.css).
//     upright(): the screen's own answer, when it already judges the pose (orientUi screens: `() => !orient.land`, so the prompt shows
//       exactly while the portrait layout does). Without it the prompt judges the pose itself (PoseWatch below).
//     exits(): the TV view's ways out, kept reachable on the prompt: { back: the "Back to playing" button, admin: the Admin link's href }.
//     onChange({ shown, rot }) after every change; rot = 90 / -90 when a portrait viewport is held sideways (rotation lock), else 0.
//   The game keeps running underneath; the screen sends neutral inputs while `shown` (no throttle, no steering, no buttons).
//   Before the race (practice, the rules sheet) the prompt shows as well: the sheets (rules, settings) stand upright above it (html.turn-up
//   undoes the drive screens' html.rot90 / rot270 turn of #sheets), so the rules read in portrait and the rules sheet's "Turn on motion" (the
//   iOS permission needs a tap) stays reachable; Ready and the game's own buttons are behind the prompt until the phone is turned.
// Upright: the browser's viewport is portrait AND, when the motion sensors report (fresh gravity in the screen plane), the phone is not held
// sideways. A rotation-locked phone held sideways (portrait viewport, gravity sideways) never sees it; with no sensor data (no permission
// yet, none on the device) the viewport's shape decides. Landscape viewports (phones turned, tablets, desktops) never see it, and
// desktops (isDesktop: no touch or a desktop user agent) never at all. On iOS the sensors need a tap: the prompt carries "Turn on motion",
// so a rotation-locked iPhone held sideways can tell the page how it is held. ?turnprompt=0 switches the prompt off (tests, a fallback).
import { h, t, env, getLang } from './base.js';
import { icon } from './widgets.js';
import { motion, requestMotion, probeMotion } from './sensors.js';
import { GravitySource, rotVec } from './rallydrive.js';
import { screenAngle } from './drivepad.js';
import { isDesktop } from './tv/gfx.js';
import { viewportChanged } from './gpucaps.js';

// the same thresholds as controlleroverlay.js orientUi, so both agree on "sideways"
const SIDE_G = 0.5;        // in-plane gravity (g) needed to judge; flatter holds keep the current pose
const SIDE_IN = 60;        // degrees from upright: held sideways
const SIDE_OUT = 35;       // back within this of upright (or of upside down): upright again
const SIDE_MS = 300;       // a new pose must hold this long
const FRESH_MS = 400;      // sensor samples older than this do not count

/** The phone's pose from gravity: 0 upright, 90 the right edge up, -90 the left edge up; null before any reading. */
export class PoseWatch {
  constructor() { this.grav = new GravitySource(env.isIOS); this.side = null; this.want = 0; this.since = 0; this.sm = null; this.fresh = false; }
  /** The up vector in viewport axes from the newest samples (lightly smoothed), or null when the sensors are silent. */
  sense(now) {
    const ori = motion.rawAt && now - motion.rawAt < FRESH_MS ? [motion.raw.beta, motion.raw.gamma] : null;
    const acc = motion.acc && now - motion.accAt < FRESH_MS ? motion.acc : null;
    const d = this.grav.read(ori, acc);
    if (!d) { this.sm = null; return null; }
    if (!this.sm) this.sm = [d[0], d[1]]; else { this.sm[0] += (d[0] - this.sm[0]) * 0.4; this.sm[1] += (d[1] - this.sm[1]) * 0.4; }
    return rotVec(this.sm[0], this.sm[1], screenAngle());
  }
  /** Feeds one frame; `canChange` false keeps the current pose (after the first reading). Returns the pose (or null: no reading yet). */
  tick(now, canChange = true) {
    const u = this.sense(now);
    this.fresh = !!u;
    if (!u) { this.since = 0; return this.side; }
    const m = Math.hypot(u[0], u[1]);
    const first = this.side == null;
    if (m < (first ? 0.35 : SIDE_G)) { this.since = 0; return this.side; }
    if (!first && !canChange) { this.since = 0; return this.side; }
    const th = Math.atan2(u[0], u[1]) * 180 / Math.PI;
    const inn = first ? 45 : SIDE_IN, out = first ? 45 : SIDE_OUT;
    let w = first ? 0 : this.side;
    if (th > inn && th < 180 - inn) w = 90;
    else if (th < -inn && th > -180 + inn) w = -90;
    else if (Math.abs(th) < out || Math.abs(th) > 180 - out) w = 0;
    if (first) { this.side = w; this.since = 0; return w; }
    if (w === this.side) { this.since = 0; return w; }
    if (w !== this.want || !this.since) { this.want = w; this.since = now || 1; return this.side; }
    if (now - this.since >= SIDE_MS) { this.side = w; this.since = 0; }
    return this.side;
  }
}

/** Whether the prompt can show on this browser at all: a phone or tablet (touch and a mobile user agent), unless ?turnprompt=0. */
export function promptable() {
  const q = env.qs.get('turnprompt');
  if (q === '0') return false;
  if (q === '1') return true;
  return !isDesktop();
}

// a gold arrow round the phone, counter-clockwise from its top to its left side (the way the phone turns)
const ARC = '<svg viewBox="0 0 120 120"><g fill="none" stroke-linecap="round" stroke-linejoin="round"><path stroke="#3A2348" stroke-width="11" d="M60 5A55 55 0 0 0 5 60M-5 49L5 62l10-13"/><path stroke="#FFC93C" stroke-width="5.5" d="M60 5A55 55 0 0 0 5 60M-5 49L5 62l10-13"/></g></svg>';
const TIP = { drive: 'rally.turnTip', game: 'turn.gameTip', tv: 'turn.tvTip' };

export function turnPrompt({ kind = 'game', host = null, upright = null, exits = null, onChange = null } = {}) {
  const on = promptable();
  const pose = new PoseWatch();
  const tools = h('div.turn-tools.ol-admin-tv-tools.ol-admin-tools-phone');
  const card = h('div.turn-card', { role: 'alertdialog', 'aria-modal': 'true' });
  const el = h('div.turn-prompt', { hidden: true, 'data-kind': kind }, tools, card);
  // nothing under the prompt takes a touch (the game behind keeps running, its inputs are neutral)
  el.addEventListener('touchmove', (e) => e.preventDefault(), { passive: false });
  (host || document.body).append(el);
  let shown = false, rot = 0, raf = 0, cardKey = '', toolKey = '', dead = false;
  if (on && motion.status === 'unknown') probeMotion();      // Android: the sensors report without a prompt; iOS waits for the tap below

  function paintCard() {
    const lock = env.needsMotionTap && motion.status === 'unknown' ? 'tap' : (motion.status === 'denied' || motion.status === 'unavailable') ? 'off' : '';
    const key = getLang() + '|' + lock;
    if (key === cardKey) return;
    cardKey = key;
    el.lang = getLang() === 'zh-TW' ? 'zh-Hant' : 'en';
    const kids = [h('div.turn-phone', { 'aria-hidden': 'true' }, h('i.turn-arc', { html: ARC }), icon('phone')), h('b.turn-title', t('rally.turn')), h('p.turn-tip', t(TIP[kind] || TIP.game))];
    if (lock === 'tap') {
      // iOS grants the sensors only inside a tap; with the rotation lock on they are the only way to tell the phone is held sideways
      const b = h('button.btn.gold.small.turn-motion', { type: 'button', onclick: async () => { await requestMotion(); cardKey = ''; } }, icon('phone'), h('span.lbl-wrap', h('span.lbl', t('motion.enable'))));
      kids.push(h('p.turn-fine', t('turn.lockTap')), b);
    } else if (lock === 'off') kids.push(h('p.turn-fine', t('turn.lockOff')));
    card.replaceChildren(...kids);
  }
  function paintTools() {
    const x = exits ? exits() || {} : {};
    const key = (x.back ? 'b:' + x.back.textContent : '') + '|' + (x.admin || '') + '|' + getLang();
    if (key === toolKey) return;
    toolKey = key;
    const kids = [];
    if (x.admin) kids.push(h('a.ol-admin-link.ol-admin-tv.ol-admin-tv-phone', { href: x.admin, 'aria-label': t('tv.admin'), title: t('tv.admin') }, h('span.ol-admin-face', h('span.ol-admin-icon', { 'aria-hidden': 'true' }, icon('crown')))));
    if (x.back) {
      // the same pill as the broadcast's own (online/screens.js); a tap goes through the original, so the way back stays one code path
      const b = x.back.cloneNode(true);
      b.removeAttribute('id'); b.classList.add('turn-back');
      b.addEventListener('click', (e) => { e.preventDefault(); e.stopPropagation(); x.back.click(); });
      kids.push(b);
    }
    tools.replaceChildren(...kids);
  }
  function judge(now) {
    const portrait = window.innerHeight > window.innerWidth;
    const side = upright ? null : pose.tick(now);
    if (!on || !portrait) return { show: false, r: 0 };
    if (upright) return { show: !!upright(), r: 0 };
    // the pose from the sensors (a phone laid flat, or a moment without samples, keeps the last one); before any reading the viewport's
    // shape decides: upright
    const s = side ?? 0;
    return { show: s === 0, r: s };
  }
  function frame(now) {
    raf = requestAnimationFrame(frame);
    if (dead) return;
    const { show, r } = judge(now);
    if (show) { paintCard(); if (exits) paintTools(); }
    if (show !== shown || r !== rot) {
      shown = show; rot = r;
      el.hidden = !show;
      if (kind !== 'tv') document.documentElement.classList.toggle('turn-up', show);
      if (onChange) try { onChange({ shown, rot }); } catch (e) { console.error(e); }
      if (!show) viewportChanged();      // the view under it is seen again: every 3D view re-reads its canvas size and camera aspect
    }
  }
  const api = {
    el,
    /** The prompt is up: the screen sends neutral inputs. */
    get shown() { return shown; },
    /** 90 / -90: a portrait viewport held sideways (rotation lock); the TV view turns its broadcast by it. */
    get rot() { return rot; },
    /** Judge now (a resize, a new screen state) rather than at the next frame. */
    update() { if (!dead) { cancelAnimationFrame(raf); frame(performance.now()); } },
    destroy() {
      dead = true; cancelAnimationFrame(raf); el.remove();
      // the next screen's prompt may already be up (a screen change builds the new screen first)
      if (kind !== 'tv' && shown && !document.querySelector('.turn-prompt:not([hidden]):not([data-kind="tv"])')) document.documentElement.classList.remove('turn-up');
    },
  };
  frame(performance.now());
  return api;
}

/** The input packet while the prompt is up (docs/PROTOCOL.md input): no stick, no buttons, no tilt, no flick. */
export const NEUTRAL = Object.freeze({ sx: 0, sy: 0, b: 0, tx: 0, ty: 0, f: 0 });
