// Party Elephant Online, browser TV view: small DOM pieces shared by the screens and the HUD (astra's design: css/tv.css, the markup spec
// in the commit notes): player colours, badges, bot and ready markers, emblems, the display heading, text fitting, FLIP reorders, the wipe.
import { h, t, getLang } from '../base.js';
import { icon, slotInfo, slotMarker } from '../widgets.js';

export const GAMES = ['rally', 'pop', 'sizzle', 'glide', 'trapdoor', 'bumper'];
export const KART_GAMES = ['rally', 'pop'];
const reduced = () => !!(globalThis.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches);

const CSS = new URL('../../css/tv.css', import.meta.url);
/** Loads css/tv.css once (with the page's code version, stamp.mjs); resolves when it has loaded (or failed). The TV view and the phone's online podium. */
export function loadTvCss() {
  const old = document.querySelector('link[data-tv-css]');
  if (old) return old._loaded || Promise.resolve();
  const v = (document.querySelector('script[type="importmap"]') || {}).dataset?.v;
  const l = h('link', { rel: 'stylesheet', href: CSS.href + (v ? '?v=' + v : ''), 'data-tv-css': '1' });
  l._loaded = new Promise((res) => { l.onload = res; l.onerror = res; });
  document.head.append(l);
  return l._loaded;
}

/** The four player colour properties of a 1-based slot. */
export function colors(slot) {
  const s = slotInfo(slot || 1);
  return { '--slot': s.color, '--slot-light': s.light, '--slot-deep': s.deep, '--slot-text': s.textOn };
}
export function setColors(el, slot) { for (const [k, v] of Object.entries(colors(slot))) el.style.setProperty(k, v); return el; }

/** The slot badge (sized by tv.css, so the phone widget's inline size is dropped). */
export function badge(slot, tag) {
  const el = slotMarker(slot || 1, 36, tag ?? null);
  el.style.width = ''; el.style.height = '';
  return el;
}
export const botMark = (p) => (p && p.isBot ? h('span.tv-bot', { 'aria-label': t('tv.bot'), title: t('tv.bot') }, icon('bot')) : null);
export const readyMark = (ready) => h('span.tv-ready', { 'data-ready': ready ? '1' : '0', 'aria-label': t(ready ? 'tv.ready' : 'tv.notReady') }, icon(ready ? 'check' : 'hourglass'));
export function nameEl(text, tag = 'span') { const el = h(tag + '.tv-name'); el.textContent = text || ''; return el; }

const EMBLEM_ICON = { sizzle: 'flame', glide: 'glider', trapdoor: 'trapdoor', bumper: 'bumper' };
const IMG = (p) => new URL('../../img/' + p, import.meta.url).href;
export const img = (p) => h('img', { src: IMG(p), alt: '', draggable: false });
export function emblem(game, ic) {
  if (game === 'rally' || game === 'pop') return h('span.tv-emblem', { 'data-rendered': '1', 'data-emblem': game, 'aria-hidden': 'true' }, img('icons3d/badge/' + game + '.webp'));
  return h('span.tv-emblem', { 'data-emblem': game || ic || 'gift', 'aria-hidden': 'true' }, icon(ic || EMBLEM_ICON[game] || 'gift'));
}
/** The display heading: one <b> per grapheme. */
export function setTitle(el, text) {
  el.setAttribute('aria-label', text);
  const seg = typeof Intl !== 'undefined' && Intl.Segmenter ? [...new Intl.Segmenter(undefined, { granularity: 'grapheme' }).segment(text)].map((s) => s.segment) : Array.from(text);
  el.replaceChildren(...seg.map((ch) => { const b = document.createElement('b'); b.setAttribute('aria-hidden', 'true'); b.textContent = ch === ' ' ? ' ' : ch; return b; }));
  return el;
}
export const title = (text, tag = 'h1') => setTitle(h(tag + '.tv-title'), text);
export const tab = (text, tone) => h('span.tv-tab', tone ? { 'data-tone': tone } : null, text);
export const chip = (ic, ...kids) => h('div.tv-foot-chip', icon(ic), ...kids);

/** The minigame's name: the session's own (MinigameInfo) when it is that game, else the tv.game.* string. */
export function gameName(id, info) {
  if (info && info.id === id) { const n = getLang() === 'zh-TW' ? info.nameZh : info.nameEn; if (n) return n; }
  return t('tv.game.' + id);
}

/** English 1st / 2nd ...; Chinese 第 N 名 (short: 第N). */
export function ordinal(rank, short = false) {
  if (getLang() === 'zh-TW') return short ? '第' + rank : '第 ' + rank + ' 名';
  const l2 = rank % 100;
  if (l2 >= 11 && l2 <= 13) return rank + 'th';
  return rank + ({ 1: 'st', 2: 'nd', 3: 'rd' }[rank % 10] || 'th');
}
export const mmss = (s) => { s = Math.max(0, Math.ceil(s)); return Math.floor(s / 60) + ':' + String(s % 60).padStart(2, '0'); };

/** Shrinks a name or a fitted label (--fit) until it fits its box, down to `min`. */
export function fitText(el, min = 0.72) {
  el.style.removeProperty('--fit');
  const avail = el.clientWidth, need = el.scrollWidth;
  if (!avail || need <= avail + 1) return;
  el.style.setProperty('--fit', String(Math.max(min, Math.min(1, (avail - 1) / need))));
}
export function fitTitle(el, min = 0.64) {
  el.style.removeProperty('--fit');
  const avail = el.parentElement ? el.parentElement.clientWidth : 0, need = el.scrollWidth;
  if (!avail || !need) return;
  const u = parseFloat(getComputedStyle(el.closest('.tv') || el).getPropertyValue('--u')) || 1, pad = 12 * u;
  if (need > avail - pad) el.style.setProperty('--fit', String(Math.max(min, (avail - pad) / need)));
}
export function fitAll(root) {
  const run = () => {
    root.querySelectorAll('.tv-name, .tv-fit').forEach((el) => fitText(el, el.classList.contains('tv-name') ? 0.72 : 0.68));
    root.querySelectorAll('.tv-title').forEach((el) => fitTitle(el));
  };
  const f = document.fonts && document.fonts.ready;
  requestAnimationFrame(run);
  if (f) f.then(() => requestAnimationFrame(run)).catch(() => {});
}

/** Reorders keyed rows (FLIP: from where each row was to where it lands, by transform), removes the rows no longer listed. */
export function reorder(container, nodes, ms = 0) {
  const before = new Map();
  for (const n of container.children) before.set(n, n.getBoundingClientRect());
  const changed = nodes.some((n, i) => container.children[i] !== n) || container.children.length !== nodes.length;
  if (!changed) return;
  for (const n of nodes) { n.classList.remove('tv-flip'); n.style.transform = ''; container.appendChild(n); }
  const keep = new Set(nodes);
  for (const n of [...container.children]) if (!keep.has(n)) n.remove();
  if (reduced()) return;
  const moved = [];
  for (const n of nodes) {
    const a = before.get(n); if (!a) continue;
    const b = n.getBoundingClientRect(), dx = a.left - b.left, dy = a.top - b.top;
    if (Math.abs(dx) < 0.5 && Math.abs(dy) < 0.5) continue;
    n.style.transform = `translate3d(${dx}px,${dy}px,0)`;
    if (ms) n.style.transitionDuration = ms + 'ms';
    moved.push(n);
  }
  if (!moved.length) return;
  void container.offsetWidth;
  requestAnimationFrame(() => { for (const n of moved) { n.classList.add('tv-flip'); n.style.transform = ''; } });
}

/** Restarts a one-shot animation class. */
export function pulse(el, cls, ms) {
  el.classList.remove(cls); void el.offsetWidth; el.classList.add(cls);
  if (ms) setTimeout(() => el.classList.remove(cls), ms);
}
/** Adds `.is-leaving`, then removes the element. */
export function leave(el, ms = 220) { if (!el || el.dataset.leaving) return; el.dataset.leaving = '1'; el.classList.add('is-leaving'); setTimeout(() => el.remove(), ms); }

/** The ribbon wipe: cover, swap behind it, reveal. Resolves when revealed. A newer wipe supersedes an older one. */
let wipeSeq = 0;
export async function wipe(root, swap) {
  const w = root.querySelector('.tv-wipe'), sheet = w && w.querySelector('.tv-wipe-sheet');
  const my = ++wipeSeq;
  if (!w || reduced() || document.hidden) { swap(); return; }
  const anim = (ms) => new Promise((res) => { let done = false; const fin = () => { if (done) return; done = true; clearTimeout(tm); sheet.removeEventListener('animationend', onEnd); res(); }; const onEnd = (e) => { if (e.target === sheet) fin(); }; const tm = setTimeout(fin, ms); sheet.addEventListener('animationend', onEnd); });
  w.dataset.step = 'cover';
  await anim(420);
  if (my !== wipeSeq) { swap(); return; }
  w.dataset.step = 'hold';
  swap();
  await new Promise((r) => requestAnimationFrame(() => requestAnimationFrame(r)));
  if (my !== wipeSeq) return;
  w.dataset.step = 'reveal';
  await anim(460);
  if (my === wipeSeq) w.dataset.step = 'idle';
}

/** Deterministic pseudo-random numbers (the decorative snow and confetti never rearrange on a rebuild). */
export function rng(seed = 1) { let s = seed >>> 0 || 1; return () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; }; }
