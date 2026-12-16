// Party Elephant Online: the HTTP side of the online service (docs/ONLINE_CONTRACT.md "HTTP API"), mode detection and the device choice.
// No DOM, no imports: node tests load it with a stubbed fetch.
//
// Every URL is relative to the page's root (this file is js/online/api.js, the page is ../../), so the same code works on the intranet
// (http://aiservices/PartyElephant/) and through Azure (https://…/PartyElephant/). Same-origin cookies ride along (`pe_auth`, HttpOnly);
// the token the service also returns is kept for the WebSocket's hello and `auth=` query (browsers that drop cookies on WebSockets).

export const pageBase = () => new URL('../../', import.meta.url);
export const apiUrl = (p) => new URL(p.replace(/^\//, ''), pageBase()).href;
const CONFIG_TIMEOUT_MS = 4000;
const CALL_TIMEOUT_MS = 15000;

/** fetch with a timeout; never throws (returns { ok:false, status:0 } on a network error). JSON body parsed when there is one. */
export async function call(method, path, body, timeoutMs = CALL_TIMEOUT_MS) {
  const ac = typeof AbortController === 'function' ? new AbortController() : null;
  const timer = ac ? setTimeout(() => ac.abort(), timeoutMs) : 0;
  const headers = { Accept: 'application/json' };
  if (method !== 'GET') headers['X-PE'] = '1';                    // every non-GET call needs it (CSRF guard)
  if (body !== undefined) headers['Content-Type'] = 'application/json';
  try {
    const res = await fetch(apiUrl(path), {
      method, headers, credentials: 'same-origin', cache: 'no-store',
      body: body === undefined ? undefined : JSON.stringify(body), signal: ac ? ac.signal : undefined,
    });
    let data = null;
    try { data = await res.json(); } catch { data = null; }
    return { ok: res.ok, status: res.status, data, retryAfter: Number(res.headers && res.headers.get && res.headers.get('Retry-After')) || null };
  } catch (e) {
    return { ok: false, status: 0, data: null, error: (e && e.name) || 'network' };
  } finally { clearTimeout(timer); }
}

/**
 * Online mode: no `room` in the address and GET api/online/config answers with JSON ({tmcAuth, minigames, voice}).
 * Returns the config, or null (laptop mode: the room screen, exactly as before). With a room code nothing is fetched at all.
 */
export async function detectOnline(qs = new URLSearchParams(location.search)) {
  if ((qs.get('room') || '').trim()) return null;
  if (qs.has('offline')) return null;                               // dev: force the room screen
  const r = await call('GET', 'api/online/config', undefined, CONFIG_TIMEOUT_MS);
  if (!r.ok || !r.data || typeof r.data !== 'object' || !('tmcAuth' in r.data)) return null;
  const c = r.data;
  return {
    tmcAuth: !!c.tmcAuth,
    voice: c.voice !== false,
    minigames: Array.isArray(c.minigames) ? c.minigames.map((m) => (typeof m === 'string' ? { id: m } : m)).filter((m) => m && m.id) : [],
  };
}

/** Desktop browser (no touch, or a non-mobile user agent) or `?tv=1`: the TV broadcast view instead of the controller. */
export function wantsTvView(nav = navigator, qs = new URLSearchParams(location.search)) {
  if (qs.get('tv') === '1') return true;
  if (qs.get('tv') === '0') return false;
  const ua = nav.userAgent || '';
  const touch = (nav.maxTouchPoints || 0) > 0;
  const mobileUa = /Android|iPhone|iPad|iPod|Mobile|Silk|KFAPWI|Windows Phone|HarmonyOS/i.test(ua) || (/Macintosh/.test(ua) && touch); // iPadOS says Macintosh
  return !touch || !mobileUa;
}

// ---------------------------------------------------------------- auth
/** → { ok, employeeId, name, token } | { ok:false, reason: 'bad'|'throttled'|'banned'|'network'|'server'|'missing', retryAfter }
 *  (the service answers 401 wrongPassword, 403 banned, 429 throttled, 503 unavailable as {ok:false, error}) */
export async function signIn(account, password) {
  account = String(account || '').trim();
  if (!account || !password) return { ok: false, reason: 'missing' };
  const r = await call('POST', 'api/online/auth/signin', { account, password });
  if (r.ok && r.data && r.data.ok !== false && r.data.employeeId) return { ok: true, employeeId: String(r.data.employeeId), name: r.data.name || '', token: r.data.token || null };
  const err = (r.data && (r.data.error || r.data.reason)) || '';
  const retryAfter = (r.data && (r.data.retryAfter || (r.data.extra && r.data.extra.retryAfter))) || r.retryAfter || null;
  if (r.status === 429 || err === 'throttled') return { ok: false, reason: 'throttled', retryAfter };
  if (err === 'banned') return { ok: false, reason: 'banned' };
  if (r.status === 401 || r.status === 403 || (r.ok && r.data && r.data.ok === false)) return { ok: false, reason: 'bad' };
  return { ok: false, reason: r.status === 0 ? 'network' : 'server' };
}
/** The cookie's session ({signedIn, employeeId, name, admin, prefs, token}) → { ok, employeeId, name, token, prefs } or null (signed out /
 *  unreachable). */
export async function whoAmI() {
  const r = await call('GET', 'api/online/auth/me');
  const d = r.data;
  if (!r.ok || !d || d.ok === false || d.signedIn === false || !d.employeeId) return null;
  return { ok: true, employeeId: String(d.employeeId), name: d.name || '', token: d.token || null, admin: d.admin === true, prefs: d.prefs && typeof d.prefs === 'object' ? d.prefs : null };
}
export const signOut = () => call('POST', 'api/online/auth/signout', {});

// ---------------------------------------------------------------- prefs
export const PREF_KEYS = ['avatar', 'car', 'paint', 'talent', 'lang', 'gfx', 'voiceMute'];
export async function loadPrefs() {
  const r = await call('GET', 'api/online/me/prefs');
  if (!r.ok || !r.data || typeof r.data !== 'object') return null;
  const p = r.data.prefs && typeof r.data.prefs === 'object' ? r.data.prefs : r.data;
  return Object.fromEntries(PREF_KEYS.filter((k) => p[k] !== undefined && p[k] !== null).map((k) => [k, p[k]]));
}
export async function savePrefsRemote(p) {
  const body = Object.fromEntries(PREF_KEYS.map((k) => [k, p[k] === undefined ? null : p[k]]));
  return (await call('PUT', 'api/online/me/prefs', body)).ok;
}
export const speechUrl = (clip) => apiUrl('api/online/speech/' + encodeURIComponent(String(clip)) + '.ogg');
