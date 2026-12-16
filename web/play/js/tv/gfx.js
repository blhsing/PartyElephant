// Party Elephant Online, browser TV view: its own graphics settings (docs/ONLINE_SERVICE_PLAN.md item 4). A watcher is not a player, so a
// change here never pauses the game and never touches the phone's choice (pe.gfx / pe.res / pe.models stay as they are).
//   Levels: basic (the procedural meshes), low (the TV's reduced models, untextured), standard (textured, 512 px), high (1024 px, the TV's own
//   resolution), ultra (desktop only: high plus the densest dressing, 1.4x the draw distance, every kart drawn with its contact shadow and
//   name tag, up to 2.5x pixel ratio). Resolution scale: auto (the level's pixel-ratio cap, lowered by the view while frames run long) or a
//   fixed share of the screen's pixels (100 / 75 / 50).
//   Stored in localStorage `pe.tvgfx` = { v, pref: 'auto'|<level>, res, detected: { level, why, gpu, ms, at } }.
//   Auto: detected once on the first load (gpucaps.js: static checks and its GPU benchmark), re-detected after 30 days or on another GPU.
//   FpsMonitor: while the view runs under STEP_FPS for STEP_SECONDS (after a grace period), the view steps one level down with a toast.
import { staticCaps, benchmark } from '../gpucaps.js';

export const TV_LEVELS = ['basic', 'low', 'standard', 'high', 'ultra'];
export const TV_PREFS = ['auto', ...TV_LEVELS];
export const TV_RES = ['auto', '100', '75', '50'];
export const STEP_FPS = 40, STEP_SECONDS = 5, GRACE_SECONDS = 5;
const KEY = 'pe.tvgfx', VERSION = 1, DAY = 86400000;

let mem = null, memOnly = false;   // private mode (storage refuses writes): the settings last for the page
function read() {
  let v = memOnly ? mem : null;
  if (!memOnly) try { const s = localStorage.getItem(KEY); v = s ? JSON.parse(s) : null; } catch (e) { v = e instanceof SyntaxError ? null : mem; }   // memory only without storage
  return v && v.v === VERSION ? v : { v: VERSION, pref: 'auto', res: 'auto', detected: null };
}
function write(v) { mem = { ...v, v: VERSION }; try { localStorage.setItem(KEY, JSON.stringify(mem)); } catch { memOnly = true; } }

/** A desktop browser: no touch screen, or a non-mobile user agent (the TV view opens by itself there; Ultra is offered only there). */
export function isDesktop(nav = globalThis.navigator, win = globalThis) {
  const ua = String((nav && nav.userAgent) || '');
  const mobileUa = /Android|iPhone|iPad|iPod|Mobile|Silk|Kindle|Opera Mini|IEMobile|LINE\//i.test(ua) || (/Macintosh/.test(ua) && (nav && nav.maxTouchPoints) > 1);
  const touch = !!(nav && nav.maxTouchPoints > 0) || (win && 'ontouchstart' in win);
  return !mobileUa || !touch;
}

/** The current settings: { pref, level (effective), res, detected, auto }. */
export function tvGfx() {
  const s = read();
  const level = s.pref !== 'auto' && TV_LEVELS.includes(s.pref) ? s.pref : (s.detected && TV_LEVELS.includes(s.detected.level) ? s.detected.level : 'standard');
  return { pref: TV_PREFS.includes(s.pref) ? s.pref : 'auto', level: clampLevel(level), res: TV_RES.includes(s.res) ? s.res : 'auto', detected: s.detected, auto: s.pref === 'auto' };
}
/** Ultra only on a desktop (a phone watching gets High at most). */
export function clampLevel(level, desktop = isDesktop()) { return level === 'ultra' && !desktop ? 'high' : level; }

const listeners = new Set();
export function onTvGfxChange(f) { listeners.add(f); return () => listeners.delete(f); }
function tell(why) { const g = tvGfx(); for (const f of [...listeners]) { try { f(g, why); } catch (e) { console.warn('tvgfx listener', e); } } }

/** The watcher's choice: 'auto' or a level. */
export function setTvPref(pref) {
  if (!TV_PREFS.includes(pref)) return;
  const s = read(); if (s.pref === pref) return;
  write({ ...s, pref }); tell('pref');
}
export function setTvRes(res) {
  if (!TV_RES.includes(res)) return;
  const s = read(); if (s.res === res) return;
  write({ ...s, res }); tell('res');
}
/** The fps monitor's step: one level down from the effective one, stored (Auto: as the detected level; a manual choice: as the new choice). */
export function stepDownTv() {
  const g = tvGfx(), next = lowerLevel(g.level);
  if (next === g.level) return null;
  const s = read();
  if (s.pref === 'auto') write({ ...s, detected: { ...(s.detected || {}), level: next, why: 'slow', at: Date.now() } });
  else write({ ...s, pref: next });
  tell('step');
  return next;
}
export const lowerLevel = (l) => TV_LEVELS[Math.max(0, TV_LEVELS.indexOf(l) - 1)] || 'basic';

/**
 * The level for this browser from what it can do: no WebGL2 -> basic; the phone's static checks failing (weak GPU, small textures) -> low;
 * then the GPU benchmark (gpucaps.benchmark, ms per frame of ~0.9 M PBR-like fragments): <= 2.5 ms on a desktop with 8 GB or more (or
 * unknown) -> ultra, <= 5 -> high, <= 12 -> standard, else low; a failed benchmark -> standard.
 */
export function levelFor(caps, ms, desktop = isDesktop()) {
  if (!caps.webgl2) return { level: 'basic', why: 'no webgl2' };
  if (!caps.ok) return { level: 'low', why: caps.why };
  if (ms == null) return { level: 'standard', why: 'benchmark failed' };
  const mem = caps.memory == null || caps.memory >= 8;
  const level = ms <= 2.5 && desktop && mem ? 'ultra' : ms <= 5 ? 'high' : ms <= 12 ? 'standard' : 'low';
  return { level, why: `benchmark ${ms.toFixed(1)} ms` };
}
let detecting = null;
/** Detects the level once (first load, a stale result or another GPU) and stores it; resolves to tvGfx(). */
export function detectTvGfx(force = false, deps = { staticCaps, benchmark }) {
  if (detecting && !force) return detecting;
  detecting = (async () => {
    const s = read(), caps = deps.staticCaps();
    const fresh = s.detected && s.detected.gpu === caps.gpu && Date.now() - (s.detected.at || 0) < 30 * DAY && s.detected.why !== 'pending';
    if (!force && fresh) return tvGfx();
    const ms = caps.webgl2 && caps.ok ? await deps.benchmark() : null;
    const d = levelFor(caps, ms);
    write({ ...read(), detected: { ...d, gpu: caps.gpu, ms, at: Date.now() } });
    tell('detected');
    return tvGfx();
  })();
  return detecting;
}

/**
 * What a level means for the renderers (rally3d / pop3d / sizzle3d options) and the TV view:
 *   models: 'light' for basic; decision: the models3d decision (manual: never demoted by models3d itself, our FpsMonitor decides)
 *   detail (0..2), dprCap, fogScale (x the renderer's own draw distance), maxOthers (karts drawn), tags (name tags shown), sizzleCells, sizzle
 */
export function levelOptions(level, gpu = '') {
  const L = {
    basic: { models: 'light', decision: null, detail: 0, dprCap: 1, fogScale: 1, maxOthers: 10, tags: 10, sizzleCells: 4, sizzle: { dprCap: 1, detail: 0 } },
    low: { decision: { mode: 'full', lite: true, tex: 512 }, detail: 1, dprCap: 1.25, fogScale: 1, maxOthers: 14, tags: 12, sizzleCells: 6, sizzle: { dprCap: 1.25, detail: 1 } },
    standard: { decision: { mode: 'full', lite: false, tex: 512 }, detail: 1, dprCap: 1.5, fogScale: 1, maxOthers: 18, tags: 16, sizzleCells: 8, sizzle: { dprCap: 1.5, detail: 1 } },
    high: { decision: { mode: 'full', lite: false, tex: 1024 }, detail: 1, dprCap: 2, fogScale: 1.15, maxOthers: 24, tags: 24, sizzleCells: 8, sizzle: { dprCap: 2, detail: 1 } },
    ultra: { decision: { mode: 'full', lite: false, tex: 1024 }, detail: 2, dprCap: 2.5, fogScale: 1.4, maxOthers: 36, tags: 36, sizzleCells: 8, sizzle: { dprCap: 2.5, detail: 1 } },
  }[level] || null;
  if (!L) return levelOptions('standard', gpu);
  return { level, ...L, decision: L.decision ? { ...L.decision, why: 'tv', manual: true, gpu } : null };
}

/** The canvas pixel ratio: auto = min(devicePixelRatio, cap) x the view's adaptive scale; a fixed share = devicePixelRatio x share. */
export function tvPixelRatio(res, cap, adaptive = 1, dpr = (globalThis.devicePixelRatio || 1)) {
  if (res === 'auto') return Math.min(dpr, cap) * adaptive;
  return dpr * (+res / 100);
}

/**
 * The fps monitor: fed with every frame interval; `feed` returns true once the mean frame rate stayed under STEP_FPS for STEP_SECONDS
 * (after GRACE_SECONDS; a hidden tab's or a breakpoint's long gap counts as no frame). reset() after a level change.
 */
export class FpsMonitor {
  constructor(opts = {}) { this.fps = opts.fps ?? STEP_FPS; this.need = opts.seconds ?? STEP_SECONDS; this.graceS = opts.grace ?? GRACE_SECONDS; this.reset(); }
  reset(grace = this.graceS) { this.grace = grace; this.avg = 1000 / 60; this.under = 0; this.frames = 0; this.tripped = false; }
  feed(dtSec) {
    if (this.tripped || !(dtSec > 0) || dtSec > 0.5) return false;
    this.frames++;
    this.avg += (dtSec * 1000 - this.avg) * 0.08;
    if (this.grace > 0) { this.grace -= dtSec; return false; }
    if (this.avg > 1000 / this.fps) this.under += dtSec; else this.under = Math.max(0, this.under - dtSec * 2);
    if (this.under >= this.need) { this.tripped = true; return true; }
    return false;
  }
  get fpsNow() { return 1000 / Math.max(1, this.avg); }
}
