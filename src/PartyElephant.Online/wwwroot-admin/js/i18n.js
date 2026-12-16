// zh-TW / en strings (strings.js), following the browser language, with a toggle kept in localStorage (pe.adminLang).
import { STRINGS } from './strings.js';

const KEY = 'pe.adminLang';
let lang = pick();
const listeners = [];

function pick() {
  try { const s = localStorage.getItem(KEY); if (s === 'en' || s === 'zh-TW') return s; } catch { /* private mode */ }
  const langs = navigator.languages && navigator.languages.length ? navigator.languages : [navigator.language || 'en'];
  for (const l of langs) {
    const x = String(l).toLowerCase();
    if (x.startsWith('zh')) return 'zh-TW';
    if (x.startsWith('en')) return 'en';
  }
  return 'en';
}

export const getLang = () => lang;

export function setLang(l) {
  lang = l === 'zh-TW' ? 'zh-TW' : 'en';
  try { localStorage.setItem(KEY, lang); } catch { /* */ }
  apply();
  for (const f of listeners) f(lang);
}

export const onLang = (f) => listeners.push(f);

/** A string by key, with {name} placeholders filled from vars. Missing keys fall back to English, then the key. */
export function t(key, vars) {
  let s = (STRINGS[lang] && STRINGS[lang][key]) ?? STRINGS.en[key] ?? key;
  if (vars) s = s.replace(/\{(\w+)\}/g, (m, k) => (k in vars ? String(vars[k]) : m));
  return s;
}

/** Fills [data-i18n] text, [data-i18n-placeholder], [data-i18n-title] and [data-i18n-aria] under root. */
export function apply(root = document) {
  document.documentElement.lang = lang;
  document.title = t('app.title');
  for (const e of root.querySelectorAll('[data-i18n]')) e.textContent = t(e.dataset.i18n);
  for (const e of root.querySelectorAll('[data-i18n-placeholder]')) e.placeholder = t(e.dataset.i18nPlaceholder);
  for (const e of root.querySelectorAll('[data-i18n-title]')) e.title = t(e.dataset.i18nTitle);
  for (const e of root.querySelectorAll('[data-i18n-aria]')) e.setAttribute('aria-label', t(e.dataset.i18nAria));
}

/** Locale-aware number and date formatting. */
export const fmtNum = (n, digits = 0) => (n == null || !Number.isFinite(Number(n)) ? '–' : Number(n).toLocaleString(lang, { maximumFractionDigits: digits, minimumFractionDigits: digits }));
export const fmtDate = (iso) => {
  if (!iso) return '–';
  const d = new Date(iso);
  return Number.isNaN(d.getTime()) ? '–' : d.toLocaleString(lang, { month: 'short', day: 'numeric', hour: '2-digit', minute: '2-digit', hour12: false });
};
export function fmtAgo(iso, now = Date.now()) {
  if (!iso) return '–';
  const s = Math.max(0, Math.round((now - new Date(iso).getTime()) / 1000));
  if (s < 60) return t('time.secondsAgo', { n: s });
  if (s < 3600) return t('time.minutesAgo', { n: Math.round(s / 60) });
  if (s < 86400) return t('time.hoursAgo', { n: Math.round(s / 3600) });
  return t('time.daysAgo', { n: Math.round(s / 86400) });
}
