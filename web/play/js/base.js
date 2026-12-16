// Party Elephant phone page: storage, environment detection, i18n, DOM helper. No dependencies.

// ---------------------------------------------------------------- storage (localStorage with memory fallback)
const qs = new URLSearchParams(location.search);
const PROFILE = qs.get('profile');             // dev: several players in one browser (?profile=b)
const KEY = 'pe.v1' + (PROFILE ? '.' + PROFILE : '');
let stored = {};
let storageWorks = true;
try {
  const raw = localStorage.getItem(KEY);
  if (raw) stored = JSON.parse(raw) || {};
  localStorage.setItem(KEY + '.probe', '1');
  localStorage.removeItem(KEY + '.probe');
} catch { storageWorks = false; }

function newKey() {
  const b = new Uint8Array(16);
  (globalThis.crypto || {}).getRandomValues ? crypto.getRandomValues(b) : b.forEach((_, i) => { b[i] = Math.random() * 256; });
  return btoa(String.fromCharCode(...b)).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

export const prefs = Object.assign({
  playerKey: null, name: '', avatarId: null, lang: null,
  sfxOn: true, sfxVol: 0.8, musicOn: true, musicVol: 0.5, vibration: true,
  motionOk: false,          // motion permission was granted before on this phone
  seenRules: {},            // minigame id → true once the rules sheet was read
  glideCtl: 'tilt',         // Glide Academy steering: 'tilt' | 'stick' (PLAN §4 "Glide Academy controls")
}, stored);
// Glide's former Move option (and its calibration) is gone: an older visit's choice becomes Tilt where the browser has
// motion sensors, else Stick (Tilt also falls back to the stick by itself when no sensor events arrive).
if (prefs.glideCtl !== 'tilt' && prefs.glideCtl !== 'stick') prefs.glideCtl = typeof DeviceOrientationEvent !== 'undefined' || typeof DeviceMotionEvent !== 'undefined' ? 'tilt' : 'stick';
delete prefs.moveCal;
// A link from the Wi-Fi sign-in popup carries its player key in the fragment (#k=…): adopt it so the browser
// continues as the same player, then drop it from the address bar.
// It may also arrive as the query parameter `k` (the Android intent:// link cannot carry a fragment of its own).
const keyRe = /^[A-Za-z0-9_-]{16,128}$/;
const fromHash = /(?:^#|&)k=([A-Za-z0-9_-]{16,128})(?:&|$)/.exec(location.hash || '');
const handedKey = fromHash ? fromHash[1] : (keyRe.test(qs.get('k') || '') ? qs.get('k') : null);
if (qs.has('k') || fromHash) {
  if (handedKey) prefs.playerKey = handedKey;
  qs.delete('k');
  const rest = qs.toString();
  try { history.replaceState(null, '', location.pathname + (rest ? '?' + rest : '')); } catch { }
}
if (!prefs.playerKey) prefs.playerKey = newKey();
persist();

function persist() { try { localStorage.setItem(KEY, JSON.stringify(prefs)); } catch { storageWorks = false; } }
export function savePrefs(patch) { Object.assign(prefs, patch); persist(); }

// ---------------------------------------------------------------- environment
const ua = navigator.userAgent || '';
const isIOS = /iPhone|iPad|iPod/.test(ua) || (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);
const isAndroid = /Android/.test(ua);
const hasOrientation = typeof DeviceOrientationEvent !== 'undefined';
const hasMotion = typeof DeviceMotionEvent !== 'undefined';
const needsMotionTap = hasMotion && typeof DeviceMotionEvent.requestPermission === 'function';
const hasCamera = !!(navigator.mediaDevices && navigator.mediaDevices.getUserMedia);
// Sign-in popup ("captive network assistant") detection. iOS: the popup's WebKit has no "Safari/" token and no
// motion permission API; Android: the portal app is a WebView ("; wv)"). Feature gaps count too.
const iosPopupUa = isIOS && !/CriOS|FxiOS|EdgiOS/.test(ua) && (!/Safari\//.test(ua) || !hasCamera || (hasMotion && !needsMotionTap));
const androidPopupUa = isAndroid && /; wv\)/.test(ua);
const reasons = [];
if (isIOS && hasMotion && !needsMotionTap) reasons.push('motion');
if (!hasOrientation && !hasMotion && (isIOS || isAndroid)) reasons.push('motion');
if (!hasCamera && (isIOS || isAndroid)) reasons.push('camera');
if (!storageWorks) reasons.push('storage');
if (!globalThis.isSecureContext && location.hostname !== 'localhost' && location.hostname !== '127.0.0.1') reasons.push('insecure');
const forced = qs.get('portal');               // dev: ?portal=ios | android | 0
const popup = forced ? forced !== '0' : (iosPopupUa || androidPopupUa);

export const env = {
  qs, ua, isIOS: forced === 'ios' ? true : isIOS, isAndroid: forced === 'android' ? true : isAndroid,
  hasOrientation, hasMotion, needsMotionTap, hasCamera, storageWorks,
  popup,                                        // looks like the Wi-Fi sign-in popup
  restricted: popup || reasons.includes('motion') && (isIOS || isAndroid) && forced !== '0',
  reasons: forced && forced !== '0' && !reasons.length ? ['motion', 'camera'] : reasons,
  client: popup ? 'portal' : 'browser',
  canVibrate: typeof navigator.vibrate === 'function',
  reducedMotion: !!(globalThis.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches),
  // served by the laptop's dev transport (plain WebSocket, no room); ?nodev exercises the real protocol against it
  dev: location.port !== '' && (location.hostname === 'localhost' || location.hostname === '127.0.0.1') && !qs.has('nodev'),
};
export const PUBLIC_URL = 'https://test-officialwebsite.azurewebsites.net/PartyElephant/';

// ---------------------------------------------------------------- i18n
const dict = { 'zh-TW': {}, en: {} };
let lang = prefs.lang || ((navigator.language || '').toLowerCase().startsWith('zh') ? 'zh-TW' : 'en');
export function getLang() { return lang; }
export function setLang(l) {
  lang = l === 'zh-TW' ? 'zh-TW' : 'en';
  savePrefs({ lang });
  document.documentElement.lang = lang;
  document.documentElement.dataset.lang = lang;
  showTitle();
}
/** Tab title and home-screen name in the phone's language only. */
function showTitle() {
  document.title = t('app.title');
  const m = document.querySelector('meta[name="apple-mobile-web-app-title"]');
  if (m) m.setAttribute('content', t('app.title'));
}
export async function loadI18n() {
  const base = new URL('../i18n/', import.meta.url);
  await Promise.all(Object.keys(dict).map(async (l) => {
    try { dict[l] = await (await fetch(new URL(l + '.json', base), { cache: 'no-cache' })).json(); } catch { /* keys show */ }
  }));
  document.documentElement.lang = lang;
  document.documentElement.dataset.lang = lang;
  showTitle();
}
export function has(key) { return key in dict[lang] || key in dict.en; }
/** t('lobby.count', {n: 3}) → text with {n} replaced. Unknown keys fall back to English, then to the key. */
export function t(key, args) {
  let s = dict[lang][key] ?? dict.en[key] ?? key;
  if (args) s = s.replace(/\{(\w+)\}/g, (m, k) => (k in args ? String(args[k]) : m));
  return s;
}
/** Same comparison as the server's NameRules.Key: NFKC, trimmed, case-folded, inner spaces collapsed. */
export function nameKey(s) {
  return cleanName(s).normalize('NFKC').trim().toUpperCase().toLowerCase();
}
/** Same as the server's NameRules.Clean: NFC, control / format chars removed, spaces collapsed, ≤ 32 text elements. */
export function cleanName(s) {
  const c = String(s || '').normalize('NFC').replace(/[\p{Cc}\p{Cf}]/gu, '').replace(/\s+/gu, ' ').trim();
  return graphemes(c).slice(0, 32).join('').trim();
}
const segmenter = typeof Intl !== 'undefined' && Intl.Segmenter ? new Intl.Segmenter(undefined, { granularity: 'grapheme' }) : null;
/** Text elements (grapheme clusters; code points where Intl.Segmenter is missing). */
export function graphemes(s) {
  return segmenter ? Array.from(segmenter.segment(s), (x) => x.segment) : [...s];
}

// ---------------------------------------------------------------- name width (PLAN §3 "Name length")
// Exact port of the server's NameRules.Width (src/PartyElephant.Core/Players/NameRules.cs); `welcome` may send the
// table (`nameUnits`, `nameBudget`), which then replaces these defaults.
export const nameRules = {
  budget: 10.0,
  units: { wide: 2.5, space: 0.5, narrow: 0.5, narrowChars: "ijlI.,'`!|:;", semi: 0.7, semiChars: 'ftr1-()[]/', broad: 1.4, broadChars: 'mwMW', capital: 1.15, normal: 0.95 },
};
export function setNameRules(budget, units) {
  if (typeof budget === 'number' && budget > 0) nameRules.budget = budget;
  if (units && typeof units === 'object') nameRules.units = { ...nameRules.units, ...units };
}
/** East-Asian Wide / Fullwidth characters and emoji (NameRules.IsWide). */
function isWide(cp) {
  return (cp >= 0x1100 && cp <= 0x115F) || (cp >= 0x2600 && cp <= 0x27BF) || (cp >= 0x2E80 && cp <= 0x303E) || (cp >= 0x3041 && cp <= 0x33FF)
    || (cp >= 0x3400 && cp <= 0x4DBF) || (cp >= 0x4E00 && cp <= 0x9FFF) || (cp >= 0xA000 && cp <= 0xA4CF) || (cp >= 0xAC00 && cp <= 0xD7A3)
    || (cp >= 0xF900 && cp <= 0xFAFF) || (cp >= 0xFE30 && cp <= 0xFE4F) || (cp >= 0xFF00 && cp <= 0xFF60) || (cp >= 0xFFE0 && cp <= 0xFFE6)
    || (cp >= 0x1F000 && cp <= 0x1FAFF) || (cp >= 0x20000 && cp <= 0x3FFFD);
}
function elementWidth(el) {
  const u = nameRules.units;
  for (const ch of el) if (isWide(ch.codePointAt(0))) return u.wide;
  const first = String.fromCodePoint(el.codePointAt(0));
  if (/^\s$/u.test(first)) return u.space;
  const c = first.length === 1 ? first.normalize('NFD')[0] : '\0'; // accented letters count as their base letter
  if (u.narrowChars.includes(c)) return u.narrow;
  if (u.semiChars.includes(c)) return u.semi;
  if (u.broadChars.includes(c)) return u.broad;
  if (/^\p{Lu}$/u.test(first)) return u.capital;
  return u.normal;
}
/** Display width of the cleaned name in units (NameRules.Width, rounded to 2 decimals). */
export function nameWidth(s) {
  let w = 0;
  for (const el of graphemes(cleanName(s))) w += elementWidth(el);
  return Math.round(w * 100) / 100;
}
export const nameFits = (s) => nameWidth(s) <= nameRules.budget + 1e-9;
/** Drops text elements from the end of the raw input until the cleaned name fits the budget. */
export function trimToBudget(raw) {
  let parts = graphemes(String(raw || ''));
  while (parts.length && !nameFits(parts.join(''))) parts.pop();
  return parts.join('');
}

// ---------------------------------------------------------------- DOM helper
/** h('div.card.big', {onclick, style, 'data-x': 1}, child, 'text', [more]) */
export function h(spec, props, ...kids) {
  const [tag, ...cls] = spec.split('.');
  const el = document.createElement(tag || 'div');
  if (cls.length) el.className = cls.join(' ');
  if (props && (props instanceof Node || typeof props !== 'object' || Array.isArray(props))) { kids.unshift(props); props = null; }
  if (props) for (const [k, v] of Object.entries(props)) {
    if (v == null || v === false) continue;
    if (k.startsWith('on') && typeof v === 'function') el.addEventListener(k.slice(2), v);
    else if (k === 'style' && typeof v === 'object') { for (const [p, x] of Object.entries(v)) { if (p.startsWith('--')) el.style.setProperty(p, x); else el.style[p] = x; } }
    else if (k === 'html') el.innerHTML = v;
    else if (k === 'class') el.className += (el.className ? ' ' : '') + v;
    else if (k in el && k !== 'list' && typeof v !== 'string') el[k] = v;
    else el.setAttribute(k, v === true ? '' : v);
  }
  add(el, kids);
  return el;
}
function add(el, kids) {
  for (const k of kids) {
    if (k == null || k === false) continue;
    if (Array.isArray(k)) add(el, k);
    else el.append(k instanceof Node ? k : document.createTextNode(String(k)));
  }
}
export const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
export const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('base.js'); // boot status line (index.html)
