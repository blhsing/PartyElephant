// Party Elephant Online: the shared Admin entry (design: astra, thread astra-online-ui). Used by the phone's online screens and by the
// browser TV view (js/tv/), so every Admin button looks the same: a white candy control with a gold crown, a native same-tab link to
// the admin UI (`admin/` under the page root: /PartyElephant/admin/ on Azure and on the intranet).
//   setAdminAccess({ online, me })  the online sign-in layer publishes the verified GET api/online/auth/me answer (me: null = unknown /
//                                   signed out); only `admin: true`, in online mode, without `?room=`, shows anything
//   hasAdminAccess(), onAdminChange(f) → unsubscribe
//   refreshAdminAccess()            asks api/online/auth/me itself (a TV view that runs without the phone's sign-in layer)
//   adminHeaderButton()             the lobby / wait header's round crown (null when not admin)
//   adminSettingsRow(row)           the settings sheet's Admin card (row = the sheet's row helper)
//   adminTvButton({ phone })        the TV view's control: a crown + "Admin" pill (desktop) or a round crown beside "Back to playing"
// The admin page and its API check the permission themselves; this module only decides what is shown. The flag is never stored.
import { h, t } from '../base.js';
import { icon } from '../widgets.js';
import { apiUrl, whoAmI } from './api.js';

let verifiedAdmin = false;
const listeners = new Set();
export const adminHref = () => apiUrl('admin/');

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
  return h('a.ol-admin-link.' + cls, { href: adminHref(), 'aria-label': t('online.admin.open'), title: t('online.admin.open') }, ...children);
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
