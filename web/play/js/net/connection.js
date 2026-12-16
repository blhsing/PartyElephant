// Party Elephant: phone ⇄ laptop connection (docs/PROTOCOL.md §5). Vanilla ES module, no build step.
//
//   import { connect } from './js/net/connection.js';
//   const conn = connect(room, {
//     hello: () => ({ t: 'hello', playerKey, name, avatarId, lang, client, ua }), // sent first on every new link
//     onMessage: (msg) => { ... },            // every server → phone message, whichever path it came by
//     onState: (state, detail) => { ... },    // 'connecting' | 'direct' | 'relay' | 'offline'
//   });
//   conn.send({ t: 'ready', ready: true });   // reliable, ordered
//   conn.sendInput({ t: 'in', sx, sy, b, tx, ty, f, seq }); // latest-wins, may be dropped
//
// Paths: the page's own origin (Azure) relays messages over a WebSocket at once; meanwhile a WebRTC data channel
// is negotiated through the same socket and, once it opens, traffic moves to it ("direct"). If it fails, traffic
// moves back to the relay and a new direct attempt is scheduled. All of it reconnects by itself.
//
// Online mode (docs/ONLINE_CONTRACT.md, js/online/): connect('ONLINE', handlers, { online: { url: 'online/ws', auth: () => token } })
// speaks the phone protocol bare over one WebSocket to the online service (no relay envelopes, no WebRTC), with the auth token as the
// `auth=` query fallback and a keep-alive ping. Close codes: 4401 (not signed in) ends it with reason 'auth'; 4502 (the online game or its
// tunnel is down) and other 4xxx refusals retry slowly with reason 'serviceDown' / 'refused'. Without `online` nothing changes.

const STATES = Object.freeze(['connecting', 'direct', 'relay', 'offline']);
const DEFAULT_ICE = [{ urls: ['stun:stun.l.google.com:19302', 'stun:stun1.l.google.com:19302'] }];
const OFFLINE_AFTER_MS = 8000;      // 'connecting' turns into 'offline' after this long without a link
const WS_PING_MS = 25000;           // Azure closes sockets idle for 75 s
const ONLINE_PING_MS = 2000;        // online: the ping is also the round-trip clock of the kart prediction (rallydrive.js Predictor.rttMs)
const DC_PING_MS = 3000;            // data-channel keepalive / RTT probe
const DC_DEAD_MS = 8000;            // no pong for this long → the direct path is considered lost
const DIRECT_OPEN_TIMEOUT_MS = 12000;
const RELAY_INPUT_MIN_GAP_MS = 33;  // ≤ 30 input packets/s through Azure
const RTT_MAX_MS = 3000;            // a longer "round trip" is a ping that waited out a frozen page (screen off), not the link
const QUEUE_MAX = 64;               // messages kept while no path is up
const QUEUE_MAX_AGE_MS = 15000;

/**
 * The round trip from ping / pong samples (ms): the (lower) median of the newest 9, so one stalled pong (the online tunnel holds everything for a
 * second or more now and then) does not move it. `ms` is null until the first sample.
 */
export class RttEstimator {
  constructor(n = 9) { this.n = n; this.s = []; this.ms = null; }
  add(ms) {
    if (!(ms >= 0 && ms < 10000)) return this.ms;
    this.s.push(ms); if (this.s.length > this.n) this.s.shift();
    const o = this.s.slice().sort((a, b) => a - b);
    this.ms = Math.round(o[(o.length - 1) >> 1]);
    return this.ms;
  }
}

let current = null;
/** Socket events for the page's boot status line (index.html), until the player has joined. */
function bootNote(kind, detail) { const b = globalThis.__peBoot; if (b && typeof b.ws === 'function') try { b.ws(kind, detail); } catch { } }
if (globalThis.__peBoot && globalThis.__peBoot.mod) globalThis.__peBoot.mod('net/connection.js');

/** Opens (and keeps open) the connection for `room`. Replaces a previous connect(). */
export function connect(room, handlers, options = {}) {
  if (current) current.close();
  current = new Connection(room, handlers, options);
  current._start();
  return current;
}
/** Module-level shortcuts for the last connect(). */
export function send(msg) { return current ? current.send(msg) : false; }
export function sendInput(msg) { return current ? current.sendInput(msg) : false; }
export function close() { if (current) current.close(); }
export function getConnection() { return current; }
export { STATES };

class Connection {
  constructor(room, handlers, options) {
    if (!handlers || typeof handlers.hello !== 'function') throw new Error('connect(room, { hello() }) is required');
    this.room = String(room || '').trim().toUpperCase();
    this.handlers = handlers;
    this.options = options;
    const base = options.base ? new URL(options.base, location.href) : new URL('../../', import.meta.url);
    this.base = base.href.endsWith('/') ? base.href : base.href + '/';
    // Raw mode for the server's bare dev socket (ws://localhost:47801/ws): opt-in only. The dev server also maps
    // /api/play with the same envelopes as Azure, which the default mode uses (WebRTC included).
    this.online = options.online && options.online.url ? options.online : null;
    // online: the same bare protocol as the dev socket
    this.dev = this.online ? true : options.dev ?? new URLSearchParams(location.search).has('devws');
    this.directEnabled = options.direct !== false && !this.dev && typeof RTCPeerConnection === 'function';
    this.state = 'connecting';
    this.detail = { reason: null };
    this.rtt = null;           // ms, last measured on the active path (relay: phone ⇄ Azure only; online: phone ⇄ the service, median of 9)
    this._rttEst = new RttEstimator();
    this.peer = null;          // Azure's id for this phone's socket
    this.active = null;        // 'relay' | 'direct' | null
    this._ws = null;
    this._wsReady = false;
    this._relayAttached = false;
    this._wsAttempt = 0;
    this._wsTimer = null;
    this._ice = options.iceServers || DEFAULT_ICE;
    this._rtc = null;          // current direct attempt / channel
    this._rtcAttempt = 0;
    this._rtcTimer = null;
    this._rtcDisabled = false;
    this._queue = [];
    this._stopped = false;
    this._lostAt = Date.now();
    this._offlineTimer = null;
    this._lastRelayInputAt = 0;
    this._pendingInput = null;
    this._pendingInputTimer = null;
    this._wakeAt = 0;          // performance.now() when the page last came back (pings sent before it measure the freeze, not the link)
    this._onVisible = () => { if (document.visibilityState === 'visible') { this._woke(); this._nudge(); } };
    this._onOnline = () => this._netChanged();
    this._onNetChange = () => this._netChanged();
  }

  // ------------------------------------------------------------------ public API

  /** Reliable, ordered. Returns true if sent now or queued until a path is up (max 64, 15 s). */
  send(msg) {
    if (this._stopped) return false;
    if (this._sendActive(msg)) return true;
    if (msg && msg.t === 'in') return false;
    this._queue.push({ msg, at: Date.now() });
    if (this._queue.length > QUEUE_MAX) this._queue.shift();
    return true;
  }

  /** Unreliable, latest-wins (input packets). Over the relay it is throttled to 30/s. False = dropped. */
  sendInput(msg) {
    if (this._stopped) return false;
    if (this.active === 'direct') {
      const ch = this._rtc && this._rtc.inp;
      if (ch && ch.readyState === 'open') {
        if (ch.bufferedAmount > 16384) return false; // stale; the next packet replaces it
        try { ch.send(JSON.stringify(msg)); return true; } catch { return false; }
      }
      return this._sendActive(msg);
    }
    if (this.active === 'relay') {
      const now = performance.now();
      const wait = RELAY_INPUT_MIN_GAP_MS - (now - this._lastRelayInputAt);
      if (wait <= 0 && !this._pendingInputTimer) { this._lastRelayInputAt = now; return this._relayInput(msg); }
      this._pendingInput = msg;
      if (!this._pendingInputTimer) {
        this._pendingInputTimer = setTimeout(() => {
          this._pendingInputTimer = null;
          const m = this._pendingInput; this._pendingInput = null;
          if (m && this.active === 'relay') { this._lastRelayInputAt = performance.now(); this._relayInput(m); }
          else if (m) this.sendInput(m);
        }, Math.max(0, wait));
      }
      return true;
    }
    return false;
  }

  /** Stops everything (no more reconnects). */
  close() {
    this._stop('closed', true);
  }

  /** Reconnects now: after a 'closed' stop, or to skip the backoff wait. */
  reconnect() {
    if (this._stopped) { this._stopped = false; this.detail = { reason: null }; this._listen(true); }
    this._nudge(true);
  }

  // ------------------------------------------------------------------ lifecycle

  _start() {
    this._listen(true);
    this._setState();
    this._openWs();
  }

  _listen(on) {
    const f = on ? 'addEventListener' : 'removeEventListener';
    document[f]('visibilitychange', this._onVisible);
    window[f]('online', this._onOnline);
    // Network Information API (Android Chrome): Wi-Fi ⇄ mobile data switches, e.g. the internet-provider phone
    // leaving the game Wi-Fi. Not available on iPhone; there the Azure socket reconnect does the same job.
    if (navigator.connection && navigator.connection[f]) navigator.connection[f]('change', this._onNetChange);
  }

  /** The phone changed networks. There is no "not on the game Wi-Fi ⇒ relay only" rule: the provider phone reaches
   *  the laptop directly over its own hotspot / USB tether (the laptop is a client there), so try direct again at
   *  once with fresh candidates. An open channel is left alone; its keepalive notices if it died. */
  _netChanged() {
    if (this._stopped) return;
    this._rtcAttempt = 0;
    if (this.active === 'direct') return;
    if (this._rtc && !this._rtc.open) this._closeRtc(true); // candidates from the old network
    clearTimeout(this._rtcTimer);
    this._nudge(true);
  }

  /** The page came back / the network returned: retry now instead of waiting for the backoff. */
  _nudge(force) {
    if (this._stopped) return;
    if (!this._ws || (force && !this._wsReady)) { clearTimeout(this._wsTimer); this._wsAttempt = 0; if (!this._ws) this._openWs(); }
    if (this._rtc === null && this._wsReady && this.active !== 'direct' && this.directEnabled && !this._rtcDisabled) {
      clearTimeout(this._rtcTimer); this._startDirect();
    }
  }

  _stop(reason, closeSockets) {
    if (this._stopped && this.detail.reason === reason) return;
    this._stopped = true;
    this.detail = { reason };
    clearTimeout(this._wsTimer); clearTimeout(this._rtcTimer); clearTimeout(this._offlineTimer);
    clearTimeout(this._pendingInputTimer); this._pendingInputTimer = null;
    clearInterval(this._wsPing);
    this._listen(false);
    if (closeSockets) {
      this._closeRtc(false);
      if (this._ws) { const ws = this._ws; this._ws = null; try { ws.close(1000); } catch { } }
    }
    this.active = null;
    this._wsReady = false;
    this._queue = [];
    this._setState();
  }

  _setState() {
    let s;
    if (this.active === 'direct') s = 'direct';
    else if (this.active === 'relay') s = 'relay';
    else if (this._stopped || ['noHost', 'badRoom', 'full', 'auth', 'serviceDown'].includes(this.detail.reason)) s = 'offline';
    else s = Date.now() - this._lostAt >= OFFLINE_AFTER_MS ? 'offline' : 'connecting';
    if (s === 'connecting') {
      clearTimeout(this._offlineTimer);
      this._offlineTimer = setTimeout(() => this._setState(), OFFLINE_AFTER_MS - (Date.now() - this._lostAt) + 20);
    }
    const detail = { ...this.detail, dev: this.dev, rtt: this.rtt };
    if (s !== this.state || s === 'offline' && detail.reason !== this._lastReason) {
      this.state = s;
      this._lastReason = detail.reason;
      try { this.handlers.onState && this.handlers.onState(s, detail); } catch (e) { console.error(e); }
    }
  }

  _deliver(msg, via) {
    if (via !== this.active) return; // e.g. the server's bye{replaced} to the path we just left
    try { this.handlers.onMessage && this.handlers.onMessage(msg); } catch (e) { console.error(e); }
  }

  _pathUp(kind) {
    this.active = kind;
    this.detail = { reason: null };
    let hello;
    try { hello = this.handlers.hello(); } catch (e) { console.error(e); }
    if (hello) this._sendActive(hello);
    const now = Date.now();
    const q = this._queue; this._queue = [];
    for (const item of q) if (now - item.at <= QUEUE_MAX_AGE_MS && item.msg.t !== 'hello') this._sendActive(item.msg);
    this._setState();
  }

  _pathDown(kind) {
    if (this.active !== kind) return;
    this.active = null;
    this._lostAt = Date.now();
    if (kind === 'direct' && this._wsReady && !this.dev) {
      if (this._relayAttached) this._pathUp('relay'); // never detached: the relay link is still on
      else this._attachRelay();
    } else this._setState();
  }

  _sendActive(msg) {
    if (this.active === 'direct') {
      const ch = this._rtc && this._rtc.msg;
      if (ch && ch.readyState === 'open') { try { ch.send(JSON.stringify(msg)); return true; } catch { return false; } }
      return false;
    }
    if (this.active === 'relay') return this._wsSend(this.dev ? msg : { t: 'msg', m: msg });
    return false;
  }

  _relayInput(msg) {
    if (!this._ws || this._ws.bufferedAmount > 65536) return false;
    return this._wsSend(this.dev ? msg : { t: 'msg', m: msg });
  }

  // ------------------------------------------------------------------ signaling / relay socket

  _wsUrl() {
    const u = new URL(this.online ? this.online.url : this.dev ? '/ws' : 'api/play', this.base);
    u.protocol = u.protocol === 'https:' ? 'wss:' : 'ws:';
    if (this.online) {
      let tok = null;
      try { tok = typeof this.online.auth === 'function' ? this.online.auth() : this.online.auth; } catch { }
      if (tok) u.searchParams.set('auth', tok);
      return u.href;
    }
    if (!this.dev) u.searchParams.set('room', this.room);
    return u.href;
  }

  _openWs() {
    if (this._stopped || this._ws) return;
    let ws;
    const url = this._wsUrl();
    bootNote('open', url);
    try { ws = new WebSocket(url); } catch (e) { bootNote('error', e && e.message); this._scheduleWs(); return; }
    this._ws = ws;
    this._wsReady = false;
    ws.onopen = () => {
      if (ws !== this._ws) return;
      if (this.dev) { this._wsReady = true; this._wsAttempt = 0; this._relayAttached = true; this._pathUp('relay'); }
      clearInterval(this._wsPing);
      const ping = () => this._wsSend({ t: 'ping', at: performance.now() });
      if (!this.dev || this.online) this._wsPing = setInterval(ping, this.online ? ONLINE_PING_MS : WS_PING_MS);
      if (this.online) ping();
    };
    ws.onmessage = (ev) => {
      if (ws !== this._ws) return;
      let m;
      try { m = JSON.parse(ev.data); } catch { return; }
      // online: the service answers the ping itself, over the same tunnel as the game, so this is the kart prediction's round trip (it used
      // to fall through to the page and leave `rtt` null: the prediction then assumed 40 ms on a 150-250 ms internet path)
      if (this.online && m && m.t === 'pong') { if (typeof m.at === 'number') this.rtt = this._rttEst.add(performance.now() - m.at); return; }
      if (this.dev) { this._deliver(m, 'relay'); return; }
      this._onCloudMessage(m);
    };
    ws.onclose = (ev) => {
      if (ws !== this._ws) return;
      bootNote('close', ev.code + (ev.reason ? ' ' + ev.reason : ''));
      this._ws = null;
      this._wsReady = false;
      this._relayAttached = false;
      clearInterval(this._wsPing);
      // A direct attempt still negotiating needs this socket; an open channel does not.
      if (this._rtc && !this._rtc.open) this._closeRtc(true);
      if (this.online && ev.code >= 4400 && ev.code < 4600) {
        // online (the Azure front door / the service): 4401 not signed in → stop (the page shows the sign-in form); 4502 the online
        // game or its tunnel is down, and any other 4000 + HTTP status the service refused: retry with the slow backoff
        if (ev.code === 4401) { this._pathDown('relay'); this._stop('auth', true); return; }
        this.detail = { reason: ev.code >= 4500 ? 'serviceDown' : 'refused' };
        this._pathDown('relay');
        this._setState();
        this._scheduleWs(true);
        return;
      }
      switch (ev.code) {
        case 4000: this._pathDown('relay'); this._stop('closed', true); return;             // closed by the game
        case 4400: this._pathDown('relay'); this._stop('badRoom', true); return;
        case 4404: this.detail = { reason: 'noHost' }; break;                                // laptop not hosting (yet)
        case 4410: this.detail = { reason: 'hostLeft' }; break;                              // laptop dropped; it comes back
        case 4503: this.detail = { reason: this.detail.reason === 'full' ? 'full' : 'busy' }; break;
        default: if (!this.detail.reason) this.detail = { reason: 'network' };
      }
      this._pathDown('relay');
      this._setState();
      this._scheduleWs(ev.code === 4404 || ev.code === 4503);
    };
    ws.onerror = () => { bootNote('error'); };
  }

  _scheduleWs(slow) {
    if (this._stopped) return;
    clearTimeout(this._wsTimer);
    const n = this._wsAttempt++;
    const base = slow ? 3000 : 500;
    const delay = Math.min(slow ? 15000 : 10000, base * Math.pow(2, n)) * (0.8 + Math.random() * 0.4);
    this._wsTimer = setTimeout(() => this._openWs(), n === 0 && !slow ? 200 : delay);
  }

  _wsSend(obj) {
    const ws = this._ws;
    if (!ws || ws.readyState !== WebSocket.OPEN) return false;
    try { ws.send(JSON.stringify(obj)); return true; } catch { return false; }
  }

  _onCloudMessage(m) {
    switch (m.t) {
      case 'ready':
        this.peer = m.peer;
        if (Array.isArray(m.ice) && m.ice.length) this._ice = this.options.iceServers || m.ice;
        this._wsReady = true;
        this._wsAttempt = 0;
        if (this.active !== 'direct') this._rtcAttempt = 0; // a new socket often means a new network: retry soon
        if (this.active !== 'direct') this._attachRelay();
        if (!this._rtc && this.active !== 'direct' && this.directEnabled && !this._rtcDisabled) this._startDirect();
        break;
      case 'msg':
        if (!m.m || typeof m.m !== 'object') break;
        if (typeof m.m.t === 'string' && m.m.t[0] === '_') { if (m.m.t === '_bye') this._pathClosedByGame('relay'); break; }
        this._deliver(m.m, 'relay');
        break;
      case 'sig':
        if (m.s) this._onSignal(m.s);
        break;
      case 'bye':
        if (m.reason === 'full') this.detail = { reason: 'full' };
        else if (m.reason === 'noHost' || m.reason === 'badRoom') this.detail = { reason: m.reason };
        break; // the close code that follows decides what happens
      case 'pong':
        if (typeof m.at === 'number' && this.active === 'relay') this._rttSample(m.at);
        break;
    }
  }

  _attachRelay() {
    if (this._relayAttached || !this._wsReady) return;
    if (!this._wsSend({ t: 'link', on: true })) return;
    this._relayAttached = true;
    this._pathUp('relay');
  }

  _detachRelay() {
    if (!this._relayAttached) return;
    this._relayAttached = false;
    this._wsSend({ t: 'link', on: false });
  }

  // ------------------------------------------------------------------ direct (WebRTC)

  async _startDirect() {
    if (this._stopped || this._rtc || !this._wsReady) return;
    const id = Math.random().toString(36).slice(2, 10);
    let pc;
    try { pc = new RTCPeerConnection({ iceServers: this._ice }); } catch (e) { this._rtcDisabled = true; return; }
    const r = { id, pc, msg: null, inp: null, open: false, gotFirst: false, lastPong: 0, ping: null, timer: null, discTimer: null, n: 0 };
    this._rtc = r;
    r.msg = pc.createDataChannel('msg', { ordered: true });
    r.inp = pc.createDataChannel('in', { ordered: false, maxRetransmits: 0 });
    pc.onicecandidate = (ev) => {
      if (this._rtc !== r) return;
      if (ev.candidate && ev.candidate.candidate)
        this._wsSend({ t: 'sig', s: { type: 'cand', pc: id, candidate: ev.candidate.candidate, sdpMid: ev.candidate.sdpMid, sdpMLineIndex: ev.candidate.sdpMLineIndex } });
    };
    pc.onconnectionstatechange = () => {
      if (this._rtc !== r) return;
      const s = pc.connectionState;
      if (s === 'failed' || s === 'closed') this._directFailed(r);
      else if (s === 'disconnected') { clearTimeout(r.discTimer); r.discTimer = setTimeout(() => { if (pc.connectionState === 'disconnected') this._directFailed(r); }, 4000); }
    };
    r.msg.onopen = () => this._directOpen(r);
    r.msg.onclose = () => this._directFailed(r);
    const onMsg = (ev) => {
      if (this._rtc !== r) return;
      let m;
      try { m = JSON.parse(typeof ev.data === 'string' ? ev.data : new TextDecoder().decode(ev.data)); } catch { return; }
      if (m && typeof m.t === 'string' && m.t[0] === '_') { this._onDirectControl(r, m); return; }
      if (!r.gotFirst) { r.gotFirst = true; this._detachRelay(); } // the server answered our hello here
      this._deliver(m, 'direct');
    };
    r.msg.onmessage = onMsg;
    r.inp.onmessage = onMsg;
    r.timer = setTimeout(() => { if (this._rtc === r && !r.open) this._directFailed(r); }, DIRECT_OPEN_TIMEOUT_MS);
    try {
      const offer = await pc.createOffer();
      await pc.setLocalDescription(offer);
      if (this._rtc !== r) return;
      this._wsSend({ t: 'sig', s: { type: 'offer', pc: id, sdp: pc.localDescription.sdp } });
    } catch (e) {
      this._directFailed(r);
    }
  }

  async _onSignal(s) {
    const r = this._rtc;
    if (s.type === 'unavailable' && (!s.pc || (r && s.pc === r.id))) {
      if (!s.pc) this._rtcDisabled = true; // the laptop has direct connections turned off
      if (r) this._directFailed(r);
      return;
    }
    if (!r || s.pc !== r.id) return;
    try {
      if (s.type === 'answer') await r.pc.setRemoteDescription({ type: 'answer', sdp: s.sdp });
      else if (s.type === 'cand' && s.candidate) await r.pc.addIceCandidate({ candidate: s.candidate, sdpMid: s.sdpMid, sdpMLineIndex: s.sdpMLineIndex });
    } catch (e) { /* a bad candidate is not fatal */ }
  }

  _directOpen(r) {
    if (this._rtc !== r || r.open) return;
    r.open = true;
    clearTimeout(r.timer);
    this._rtcAttempt = 0;
    r.lastPong = performance.now(); r.lastBeat = r.lastPong;
    r.ping = setInterval(() => {
      if (this._rtc !== r) return;
      const now = performance.now();
      // the timer itself ran this late: the page was frozen (screen off) and its pongs could not be read meanwhile; the channel gets a fresh
      // DC_DEAD_MS to answer instead of being dropped at once (a live channel would be torn down and the phone sent through the relay)
      if (now - r.lastBeat > DC_PING_MS * 2) this._woke();
      r.lastBeat = now;
      if (now - r.lastPong > DC_DEAD_MS) { this._directFailed(r); return; }
      try { r.msg.send(JSON.stringify({ t: '_ping', n: performance.now() })); } catch { }
    }, DC_PING_MS);
    this._pathUp('direct');
    // If the laptop never answers on this channel, still leave the relay after a while.
    setTimeout(() => { if (this._rtc === r && this.active === 'direct' && !r.gotFirst) { r.gotFirst = true; this._detachRelay(); } }, 5000);
  }

  /** A round trip measured by a ping sent at `sentAt` (performance.now()). Not one sent before the page last came back (it waited out the
   *  freeze: the drive screens' prediction took seconds of "latency" and fought the server's kart), nor one longer than RTT_MAX_MS. */
  _rttSample(sentAt) {
    const v = performance.now() - sentAt;
    if (sentAt < this._wakeAt || !(v >= 0) || v > RTT_MAX_MS) return;
    this.rtt = Math.round(v);
  }

  /** The page came back (or its timers ran late: it was frozen): older pings no longer measure the link; the direct channel gets a fresh
   *  wait for its pong and a ping now, the relay a ping now, so the round trip is measured again at once. */
  _woke() {
    const now = performance.now();
    this._wakeAt = now;
    const r = this._rtc;
    if (r && r.open) { r.lastPong = now; r.lastBeat = now; try { r.msg.send(JSON.stringify({ t: '_ping', n: now })); } catch { } }
    if (this.active === 'relay' && this._ws && (!this.dev || this.online)) this._wsSend({ t: 'ping', at: now });
  }

  _onDirectControl(r, m) {
    if (m.t === '_pong') {
      r.lastPong = performance.now();
      if (typeof m.n === 'number' && this.active === 'direct') this._rttSample(m.n);
    } else if (m.t === '_bye') {
      this._pathClosedByGame('direct');
    }
  }

  /** The server closed the connection on one path. If that is the active path the game really closed us
   *  (kick, room full, another device took over this player): stop, no automatic reconnect. If it is a path we
   *  already left (the server closes the old path with "replaced" after our hello on the new one), ignore it. */
  _pathClosedByGame(path) {
    if (path === 'relay') this._relayAttached = false; // the laptop already dropped this relay link
    if (this.active === path) this._stop('closed', true);
  }

  _directFailed(r) {
    if (this._rtc !== r) return;
    const wasOpen = r.open;
    this._closeRtc(true);
    this._pathDown('direct');
    if (this._stopped || this._rtcDisabled || !this.directEnabled) return;
    // Retry forever, whatever network the phone is on: 3 s, 6 s, 12 s, 24 s, then every 30 s (a channel that
    // worked retries sooner). The laptop may need ~10–30 s to move onto the provider phone's hotspot.
    const n = wasOpen ? 0 : this._rtcAttempt++;
    const delay = Math.min(30000, 3000 * Math.pow(2, n)) * (0.8 + Math.random() * 0.4);
    clearTimeout(this._rtcTimer);
    this._rtcTimer = setTimeout(() => { if (!this._rtc && this._wsReady) this._startDirect(); }, delay);
  }

  _closeRtc(tellLaptop) {
    const r = this._rtc;
    if (!r) return;
    this._rtc = null;
    clearTimeout(r.timer); clearTimeout(r.discTimer); clearInterval(r.ping);
    if (tellLaptop) this._wsSend({ t: 'sig', s: { type: 'close', pc: r.id } });
    try { r.pc.close(); } catch { }
  }
}
