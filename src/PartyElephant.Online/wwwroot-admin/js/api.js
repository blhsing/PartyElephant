// The admin API (docs/ONLINE_CONTRACT.md "HTTP API"), relative to the page so it works under any path base:
// the page is /PartyElephant/admin/, so ../api/online/ is /PartyElephant/api/online/. The session is the HttpOnly pe_auth cookie.
const BASE = new URL('../api/online/', document.baseURI).pathname;

export class ApiError extends Error {
  constructor(status, body) {
    super((body && body.error) || 'http' + status);
    this.status = status;
    this.body = body || {};
  }
}

async function call(method, path, body) {
  const init = { method, credentials: 'same-origin', headers: { accept: 'application/json' }, cache: 'no-store' };
  if (method !== 'GET') init.headers['X-PE'] = '1';
  if (body !== undefined) { init.headers['content-type'] = 'application/json'; init.body = JSON.stringify(body); }
  let res;
  try { res = await fetch(BASE + path, init); } catch (e) { throw new ApiError(0, { error: 'network' }); }
  let data = null;
  try { data = await res.json(); } catch { data = null; }
  if (!res.ok || (data && data.ok === false)) throw new ApiError(res.status, data);
  return data;
}

export const api = {
  me: () => call('GET', 'auth/me'),
  signIn: (account, password) => call('POST', 'auth/signin', { account, password }),
  signOut: () => call('POST', 'auth/signout', {}),
  state: () => call('GET', 'admin/state'),
  settings: () => call('GET', 'admin/settings'),
  saveSettings: (s) => call('PUT', 'admin/settings', s),
  skip: () => call('POST', 'admin/skip', {}),
  reset: () => call('POST', 'admin/reset', {}),
  ban: (employeeId, on) => call('POST', 'admin/ban', { employeeId, on }),
  players: (q) => call('GET', 'admin/players?q=' + encodeURIComponent(q || '')),
  player: (id) => call('GET', 'admin/players/' + encodeURIComponent(id)),
  health: () => call('GET', 'admin/health'),
  exportUrl: () => BASE + 'admin/export.csv',
};
