// The page's own version (index.html's import map `data-v`, web/play/_tools/stamp.mjs) and a gentle "new version" offer: a phone that kept
// the page open for hours (or a tab restored from the browser's memory) keeps running the old code after a deploy. Every few minutes, and
// when the socket comes back, the page asks for index.html again (no cache) and compares its `data-v`; when it differs, a small pill offers
// "New version, tap to reload". It never reloads by itself, and it waits outside a minigame round (practice, countdown, race) so it never
// covers the controls. The settings sheet shows the version in small print (screens-game.js).
import { h, t } from './base.js';

/** The version this page was stamped with ('' when unstamped). */
export function pageVersion(doc = globalThis.document) {
  const m = doc && doc.querySelector && doc.querySelector('script[type="importmap"]');
  return (m && m.dataset && m.dataset.v) || '';
}
/** The `data-v` in an index.html text, or ''. */
export function versionIn(html) {
  const m = /<script type="importmap"[^>]*\sdata-v="([^"]+)"/.exec(String(html || ''));
  return m ? m[1] : '';
}

const EVERY_MS = 4 * 60 * 1000;
const MIN_GAP_MS = 45 * 1000;          // the reconnect check: not more often than this
let opts = null, newer = '', lastAt = 0, timer = 0, bar = null, busy = false;

/** The version the server has now ('' when unknown: offline, no stamp, an error page). */
async function serverVersion() {
  const u = new URL(location.pathname, location.href);
  u.searchParams.set('vcheck', String(Date.now()));
  const r = await fetch(u.href, { cache: 'no-store', credentials: 'same-origin' });
  if (!r.ok) return '';
  return versionIn(await r.text());
}
/** Asks the server now (also after a reconnect). */
export async function checkPageVersion(force = false) {
  if (!opts || busy || newer) return;
  const mine = pageVersion();
  if (!mine) return;
  if (!force && Date.now() - lastAt < MIN_GAP_MS) return;
  busy = true; lastAt = Date.now();
  try {
    const v = await serverVersion();
    if (v && v !== mine) { newer = v; paint(); }
  } catch { /* offline: next time */ } finally { busy = false; }
}
/** Shows or hides the pill (call on every render: it waits while a round runs). */
export function paint() {
  if (!opts || !newer || typeof document === 'undefined') return;
  const show = !opts.busy();
  if (show && !bar) {
    bar = h('button.update-bar', { type: 'button', onclick: () => location.reload() },
      h('b', t('update.title')), h('span', t('update.tap')));
    bar.dataset.v = newer;
    document.body.append(bar);
  }
  if (bar) bar.hidden = !show;
}
/**
 * Starts the checks. o.busy() → true while the pill must not show (a minigame round on this phone). Returns nothing; checkPageVersion()
 * may be called on a reconnect, paint() on every render.
 */
export function startPageVersionCheck(o) {
  if (opts) return;
  opts = { busy: () => false, ...o };
  clearInterval(timer);
  timer = setInterval(() => { if (!document.hidden) checkPageVersion(true); }, EVERY_MS);
  addEventListener('visibilitychange', () => { if (!document.hidden) checkPageVersion(); });
  setTimeout(() => checkPageVersion(true), 20000);   // a page restored from an old tab: soon after it opens
}
/** Tests: the state. */
export const pageVersionState = () => ({ mine: pageVersion(), newer, shown: !!bar && !bar.hidden });
