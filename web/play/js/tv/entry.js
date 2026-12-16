// Party Elephant Online: whether the page opens the browser TV view by itself (light: the phone page imports this at boot; tv.js only then).
//   ?tv=1 -> yes; ?tv=0, a laptop room (?room=) or the laptop's dev server -> no; otherwise a desktop browser (no touch, or a non-mobile
//   user agent) in online mode (no room and GET api/online/config answers) -> yes.
import { isDesktop } from './gfx.js';
import { tvApiUrl } from './feed.js';

export async function tvWanted(loc = globalThis.location, opts = {}) {
  const q = new URLSearchParams(loc.search || '');
  if (q.get('tv') === '1') return true;
  if (q.get('tv') === '0' || q.get('room') || opts.dev) return false;
  if (!(opts.desktop ?? isDesktop())) return false;
  try {
    const ac = typeof AbortController === 'function' ? new AbortController() : null, tm = ac ? setTimeout(() => ac.abort(), 2500) : 0;
    const r = await (opts.fetch || fetch)(tvApiUrl('api/online/config', loc), { signal: ac && ac.signal, cache: 'no-store' });
    clearTimeout(tm);
    if (!r.ok) return false;
    const j = await r.json();
    return !!j && typeof j === 'object' && !Array.isArray(j);
  } catch { return false; }
}

/** Opens the TV view (loads tv.js on demand). */
export async function openTv(opts = {}) { const m = await import('./tv.js'); return m.enterTvView(opts); }
