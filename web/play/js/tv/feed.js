// Party Elephant Online, browser TV view: the spectator feed (docs/ONLINE_CONTRACT.md, WebSocket `/PartyElephant/online/ws?role=tv`).
//
// The online service sends { t:'tv', kind } messages (src/PartyElephant.Online/Hosting/OnlineGameHost.Tv.cs): hello, session {view},
// standings {rotation, standings}, frame {game, k, practice, final?, data: the TV frame}, views {game, k, practice, full, cam: {focus},
// views: [{id, t: 'view'|'sz', ...phone view}]}, event {name, data}; host lines as plain { t:'say', seat, clip, text, ms, lang, cut? }.
// Close code 4502: offline (retried with a backoff). The socket asks for the page's language (?lang=).
// Also understood (compact form, recordings and tests; any `tv` frame may carry several parts at once; unknown fields are ignored):
//   { t:'tv', s: SessionView }                         the session (as the display's `session.view`, PROTOCOL.md §3), on change
//   { t:'tv', g: '<minigame id>', k: tick, pr?: practice, fin?: final, d: <spectator view>, cam?: { f: playerId, k: 'leader'|'battle'|'action' } }
//        <spectator view> per game, either the phone view for everyone (Rally / Pop `view` without `me`, `near` = every kart, plus `pl` place,
//        `lp` lap, `ft` finish time / `b` balloons per kart) or the display frame (`IMinigame.Snapshot()`: RallyFrame / PopFrame `k[]`,
//        SizzleFrame `pn[]`, GlideFrame, TrapdoorFrame, BumperFrame); the game views (tv/*.js) accept both
//   { t:'tv', st: [{ id, pl, lp?, gap?, b?, fp?, out? }] } standings (optional: derived from the frames when absent)
//   { t:'tv', ev: { name, data } }                     a session event (roundResults, phase, ...), as the display's `event`
//   { t:'tv', say: { seat:'pbp'|'col', clip, text, ms, name? } }  or the phones' { t:'say', seat, clip, text, ms }: a host line
//   The display's own messages are accepted too: { t:'session', view }, { t:'frame', game, tick, practice, final, data }, { t:'event', name, data }.
// The first frames after a (re)connect should be a session and a full game view (`trk`/`arena`/`geo`), as phones get.
//
//   const feed = new TvFeed({ onSession, onFrame, onStandings, onSay, onEvent, onLink });  feed.start();  feed.ingest(msg) (tests, recordings)

/** The socket address next to the page: <origin>/<base>/online/ws?role=tv, where <base> is the page's /PartyElephant/ (or its folder). */
export function tvSocketUrl(loc = globalThis.location, lang = '') {
  const q = new URLSearchParams(loc.search || '');
  if (q.get('tvws')) return q.get('tvws');
  const path = String(loc.pathname || '/');
  const m = /^(.*?\/PartyElephant\/)/i.exec(path);
  const base = m ? m[1] : path.replace(/[^/]*$/, '');
  const auth = q.get('auth');
  return (loc.protocol === 'https:' ? 'wss://' : 'ws://') + loc.host + base + 'online/ws?role=tv' + (lang ? '&lang=' + encodeURIComponent(lang) : '') + (auth ? '&auth=' + encodeURIComponent(auth) : '');
}
/** An HTTP address next to the page (api/online/...). */
export function tvApiUrl(rel, loc = globalThis.location) {
  const path = String(loc.pathname || '/');
  const m = /^(.*?\/PartyElephant\/)/i.exec(path);
  const base = m ? m[1] : path.replace(/[^/]*$/, '');
  return loc.protocol + '//' + loc.host + base + rel.replace(/^\//, '');
}

/** Splits one message into its parts: [{ kind: 'session'|'frame'|'standings'|'event'|'say', ... }]. */
export function partsOf(m) {
  if (!m || typeof m !== 'object') return [];
  const out = [];
  if (m.t === 'say') { out.push({ kind: 'say', say: sayOf(m) }); return out; }
  if (m.t === 'session' && m.view) { out.push({ kind: 'session', session: m.view }); return out; }
  if (m.t === 'frame' && m.data) { out.push({ kind: 'frame', game: String(m.game || ''), tick: num(m.tick, num(m.data.t, 0)), practice: !!m.practice, final: !!m.final, data: m.data, cam: null }); return out; }
  if (m.t === 'event' && m.name) { out.push({ kind: 'event', name: m.name, data: m.data || {} }); return out; }
  if (m.t !== 'tv') return out;
  // the online service's feed (src/PartyElephant.Online/Hosting/OnlineGameHost.Tv.cs): { t:'tv', kind: hello|session|standings|frame|views|event }
  switch (m.kind) {
    case 'hello': out.push({ kind: 'hello', minigames: Array.isArray(m.minigames) ? m.minigames : null, tmcAuth: !!m.tmcAuth }); return out;
    case 'session': if (m.view && typeof m.view === 'object') out.push({ kind: 'session', session: m.view }); return out;
    case 'standings': if (Array.isArray(m.standings)) out.push({ kind: 'rotation', rotation: num(m.rotation, 0), rows: m.standings }); return out;
    case 'frame': if (m.data && typeof m.data === 'object') out.push({ kind: 'frame', game: String(m.game || ''), tick: num(m.k, num(m.data.t, 0)), practice: !!m.practice, final: !!m.final, data: m.data, cam: null }); return out;
    case 'views': if (Array.isArray(m.views)) out.push({ kind: 'views', game: String(m.game || ''), tick: num(m.k, 0), practice: !!m.practice, full: !!m.full, focus: m.cam && typeof m.cam.focus === 'number' ? m.cam.focus : null, views: m.views }); return out;
    case 'event': if (m.name) out.push({ kind: 'event', name: m.name, data: m.data || {} }); return out;
    default: break;
  }
  const s = m.s || m.session;
  if (s && typeof s === 'object') out.push({ kind: 'session', session: s });
  const d = m.d || m.data || m.view;
  if ((m.g || m.game) && d && typeof d === 'object') {
    out.push({ kind: 'frame', game: String(m.g || m.game), tick: num(m.k, num(d.k, num(d.t, 0))), practice: !!(m.pr ?? m.practice), final: !!(m.fin ?? m.final), data: d, cam: m.cam || null });
  }
  const st = m.st || m.standings;
  if (Array.isArray(st)) out.push({ kind: 'standings', rows: st.filter((r) => r && typeof r.id === 'number') });
  const ev = m.ev || m.event;
  if (ev && ev.name) out.push({ kind: 'event', name: ev.name, data: ev.data || {} });
  if (m.say && typeof m.say === 'object') out.push({ kind: 'say', say: sayOf(m.say) });
  return out;
}
const num = (v, d) => (typeof v === 'number' && Number.isFinite(v) ? v : d);
function sayOf(m) {
  return { seat: m.seat === 'col' ? 'col' : 'pbp', clip: m.clip ? String(m.clip) : '', text: String(m.text || ''), ms: Math.max(600, Math.min(20000, num(m.ms, 2500))), name: m.name ? String(m.name) : '', lang: m.lang ? String(m.lang) : '', cut: !!m.cut };
}

/** The connection with its reconnects. Link states: 'connecting' | 'live' | 'reconnecting' | 'offline' (no frame for 20 s or 3 failed tries). */
export class TvFeed {
  constructor(h = {}) {
    this.h = h; this.url = h.url || null; this.WS = h.WebSocket || globalThis.WebSocket;
    this.ws = null; this.link = 'connecting'; this.tries = 0; this.closed = false; this.timer = 0; this.watch = 0;
    this.lastAt = 0; this.frames = 0; this.bytes = 0;
    this.session = null; this.standings = null;
  }
  start() {
    if (!this.url) this.url = tvSocketUrl(globalThis.location, this.h.lang || '');
    this.open();
    this.watch = setInterval(() => this.check(), 2000);
    return this;
  }
  open() {
    if (this.closed || !this.WS) return;
    let ws;
    try { ws = new this.WS(this.url); } catch (e) { this.fail(); return; }
    this.ws = ws;
    ws.onopen = () => { this.tries = 0; this.lastAt = Date.now(); this.setLink('live'); };
    ws.onmessage = (e) => {
      this.lastAt = Date.now();
      const text = typeof e.data === 'string' ? e.data : '';
      this.bytes += text.length;
      let m; try { m = JSON.parse(text); } catch { return; }
      this.ingest(m);
    };
    ws.onclose = (e) => { if (this.ws === ws) { this.ws = null; this.closeCode = e && e.code; this.fail(e && e.code === 4502); } };   // 4502: the service is offline
    ws.onerror = () => { /* onclose follows */ };
  }
  fail(offline = false) {
    if (this.closed) return;
    this.tries++;
    this.setLink(offline || this.tries >= 3 ? 'offline' : 'reconnecting');
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.open(), Math.min(10000, 600 * 2 ** Math.min(4, this.tries - 1)));
  }
  check() {
    if (this.closed || !this.ws || this.link !== 'live') return;
    if (Date.now() - this.lastAt > 20000) { try { this.ws.close(); } catch { /* */ } }   // silent socket: reconnect
  }
  setLink(s) { if (s !== this.link) { this.link = s; if (this.h.onLink) this.h.onLink(s); } }
  /** One message from the socket (or a test / a recording). */
  ingest(m) {
    for (const p of partsOf(m)) {
      switch (p.kind) {
        case 'session': this.session = p.session; if (this.h.onSession) this.h.onSession(p.session); break;
        case 'frame': this.frames++; if (this.h.onFrame) this.h.onFrame(p); break;
        case 'standings': this.standings = p.rows; if (this.h.onStandings) this.h.onStandings(p.rows); break;
        case 'rotation': this.rotation = p; if (this.h.onRotation) this.h.onRotation(p); break;
        case 'views': this.frames++; if (this.h.onViews) this.h.onViews(p); break;
        case 'hello': this.hello = p; if (this.h.onHello) this.h.onHello(p); break;
        case 'event': if (this.h.onEvent) this.h.onEvent(p.name, p.data); break;
        case 'say': if (this.h.onSay) this.h.onSay(p.say); break;
        default: break;
      }
    }
  }
  close() { this.closed = true; clearTimeout(this.timer); clearInterval(this.watch); if (this.ws) { const w = this.ws; this.ws = null; try { w.close(); } catch { /* */ } } }
}
