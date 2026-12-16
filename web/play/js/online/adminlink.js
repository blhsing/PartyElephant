// Party Elephant Online: the Admin button (shared by the browser TV view and the online phone pages). It shows only for a signed-in admin:
// GET api/online/auth/me answers { signedIn, admin: true } (Admins, employee 902216). Anyone else, or a spectator who is not signed in, gets
// no button and no prompt. The button opens /PartyElephant/admin/ in a new tab.
//   const btn = await adminButton({ className: 'tv-tool', icon: iconElement, label: 'Admin' });   // null when not an admin
//   await isAdmin()   adminUrl()
import { h, t } from '../base.js';
import { icon } from '../widgets.js';
import { whoAmI } from './api.js';

const baseOf = (loc) => { const p = String(loc.pathname || '/'), m = /^(.*?\/PartyElephant\/)/i.exec(p); return m ? m[1] : p.replace(/[^/]*$/, ''); };

/** The admin UI next to the page: <origin>/PartyElephant/admin/. */
export function adminUrl(loc = globalThis.location) { return loc.protocol + '//' + loc.host + baseOf(loc) + 'admin/'; }

/** True when the signed-in user is an admin (cookie pe_auth, or opts.token as ?auth=); false when not signed in, not an admin or offline. */
export async function isAdmin(opts = {}) {
  const loc = opts.loc || globalThis.location;
  const url = loc.protocol + '//' + loc.host + baseOf(loc) + 'api/online/auth/me' + (opts.token ? '?auth=' + encodeURIComponent(opts.token) : '');
  try {
    const r = await (opts.fetch || fetch)(url, { credentials: 'same-origin', cache: 'no-store' });
    if (!r.ok) return false;
    const j = await r.json();
    return !!(j && j.signedIn !== false && j.admin === true);
  } catch { return false; }
}

/** The button (an <a> styled by the caller's class) when the user is an admin, else null. */
export async function adminButton(opts = {}) {
  if (!(await isAdmin(opts))) return null;
  const doc = opts.document || globalThis.document;
  const a = doc.createElement('a');
  a.href = adminUrl(opts.loc || globalThis.location);
  a.target = '_blank'; a.rel = 'noopener';
  a.className = opts.className || 'admin-link';
  a.dataset.action = 'admin';
  const label = opts.label || 'Admin';
  a.title = label; a.setAttribute('aria-label', label);
  if (opts.icon) a.append(opts.icon); else a.textContent = label;
  return a;
}

// ---------------------------------------------------------------- the phone's online screens (design: astra, thread astra-online-ui)
// The phone's sign-in layer (online/online.js) publishes the verified auth/me answer once; the phone's Admin controls (a crown in the online
// lobby / wait header, an Admin card in the settings sheet, and a crown or crown + Admin pill for a TV corner) are built from it, with no
// request of their own. Native same-tab links to adminUrl(). Never shown in laptop mode (?room=).
let verifiedAdmin = false;
const listeners = new Set();

/** Publish the latest verified access state. Returns true when the visibility changed (listeners are told). */
export function setAdminAccess({ online, me } = {}) {
  const laptopRoom = typeof location !== 'undefined' && new URLSearchParams(location.search).has('room');
  const next = online === true && !laptopRoom && !!me && me.admin === true;
  if (verifiedAdmin === next) return false;
  verifiedAdmin = next;
  listeners.forEach((f) => { try { f(next); } catch (e) { console.error(e); } });
  return true;
}
export const hasAdminAccess = () => verifiedAdmin;
export function onAdminChange(f) { listeners.add(f); return () => listeners.delete(f); }
/** For a page without the phone's sign-in layer (a standalone TV view): one auth/me request, published here. */
export async function refreshAdminAccess() {
  let me = null;
  try { me = await whoAmI(); } catch { me = null; }
  setAdminAccess({ online: true, me });
  return verifiedAdmin;
}

const adminCrown = () => h('span.ol-admin-icon', { 'aria-hidden': 'true' }, icon('crown'));
function adminLink(cls, ...children) {
  return h('a.ol-admin-link.' + cls, { href: adminUrl(), 'aria-label': t('online.admin.open'), title: t('online.admin.open') }, ...children);
}
/** The online lobby / wait header: a round crown, just before the settings gear. */
export function adminHeaderButton() {
  if (!hasAdminAccess()) return null;
  return adminLink('ol-admin-header', h('span.ol-admin-face', adminCrown()));
}
/** The settings sheet: an Admin card after the TMC account card. `row(icon, title, control, extra)` is the sheet's row helper. */
export function adminSettingsRow(row) {
  if (!hasAdminAccess()) return null;
  const open = adminLink('ol-admin-open.btn.cream.small.block', adminCrown(), h('span.lbl-wrap', h('span.lbl', t('online.admin.open'))));
  const el = row('crown', t('online.admin.title'), null, [h('p.fine.ol-admin-desc', t('online.admin.desc')), open]);
  el.classList.add('ol-admin-row');
  return el;
}
/** The TV view: a crown + "Admin" pill top right (desktop), or a round crown left of "Back to playing" (phone). */
export function adminTvButton({ phone = false } = {}) {
  if (!hasAdminAccess()) return null;
  return adminLink('ol-admin-tv.' + (phone ? 'ol-admin-tv-phone' : 'ol-admin-tv-desktop'),
    h('span.ol-admin-face', adminCrown(), !phone && h('span.ol-admin-label', t('online.admin.title'))));
}
/**
 * The TV view's top-right controls group (the Admin control, then the phone's "Back to playing"), kept in sync with the access state.
 * `exclusion()` is the group's rectangle in the host's CSS pixels plus 8 px clearance (null when empty): broadcast graphics in the
 * top-right corner move below it.
 */
export function tvTools({ phone = false, back = null, host = null } = {}) {
  const tools = h('div.ol-admin-tv-tools.' + (phone ? 'ol-admin-tools-phone' : 'ol-admin-tools-desktop'), adminTvButton({ phone }), back);
  const sync = () => {
    const old = tools.querySelector('.ol-admin-tv');
    const next = adminTvButton({ phone });
    if (!next) { if (old) { if (old === document.activeElement && back) back.focus(); old.remove(); } return; }
    if (!old) tools.prepend(next);
  };
  const off = onAdminChange(sync);
  const exclusion = () => {
    if (!host || !tools.childElementCount) return null;
    const hr = host.getBoundingClientRect(), r = tools.getBoundingClientRect();
    if (!hr.width || !hr.height || !r.width || !r.height) return null;
    const c = 8;
    const left = Math.max(0, r.left - hr.left - c), top = Math.max(0, r.top - hr.top - c);
    const right = Math.min(hr.width, r.right - hr.left + c), bottom = Math.min(hr.height, r.bottom - hr.top + c);
    return { left, top, right, bottom, width: right - left, height: bottom - top };
  };
  return { el: tools, sync, exclusion, destroy: off };
}
