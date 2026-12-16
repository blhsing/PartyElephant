// Party Elephant Online: the Admin button (shared by the browser TV view and the online phone pages). It shows only for a signed-in admin:
// GET api/online/auth/me answers { signedIn, admin: true } (Admins, employee 902216). Anyone else, or a spectator who is not signed in, gets
// no button and no prompt. The button opens /PartyElephant/admin/ in a new tab.
//   const btn = await adminButton({ className: 'tv-tool', icon: iconElement, label: 'Admin' });   // null when not an admin
//   await isAdmin()   adminUrl()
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
