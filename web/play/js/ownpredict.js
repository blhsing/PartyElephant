// Party Elephant phone page: own-avatar prediction for the online landscape views that redraw the TV's whole scene (Glide Academy,
// Trapdoor Twirl, Bumper Bash). No DOM; node-tested by web/test/predict-test.mjs.
//
// The phone runs its own avatar on a JS port of the sim's movement (glidephys.js, trapdoorphys.js, bumperphys.js) at 60 ticks a second,
// on exactly the input packets it sends (app.js calls input(seq, packet) for every `in` it sends), so the avatar answers the stick or the
// tilt on the next frame instead of a round trip later. The other players stay as they were: interpolated from the server's samples,
// a little in the past.
//
// Reconciliation (PROTOCOL "Own-avatar prediction"): every server view carries, for the phone's own player, the state of its avatar
// at the view's tick `tk`, the `seq` of the `in` packet that tick ran on (`ak`) and how many ticks in a row it had run on it (`an`).
// The phone remembers which packet was current on each of its own ticks, so it knows which of its ticks the sample matches: it takes
// the server's state there and replays the packets of its later ticks (the rest of packet `ak`'s ticks, then every newer packet). The
// result replaces the predicted avatar; the difference to what was on screen is kept as a visual offset that fades in ~150 ms, so a
// small disagreement (a bump the phone did not see, network jitter) is blended, never popped. A large one (more than `snapDist`)
// snaps. While the server owns the avatar (falling, knocked out, airborne after a hit: `owned` views), the phone shows the server's
// interpolated avatar, eased in from where the predicted one was; it never shows a fall or a knock-out the server has not sent.
//
//   const p = new OwnPredictor({ step: (s, inp, tick) => ..., pos: (s) => [x, y], vis: ['x', 'y'] });
//   p.input(seq, packet)                 each `in` sent (app.js), in order
//   p.server(state, ak, an, tk, now)     each server view with this player's state (the newest only)
//   p.advance(now); p.shown(now)         each frame: run the due ticks, the state to draw (offset and sub-tick interpolation included)
const STEP_MS = 1000 / 60;

export class OwnPredictor {
  /**
   * opts: step(state, input, tick) one sim tick (mutates state; tick = the estimated server tick it runs as); clone(state);
   * pos(state) -> [..] position for the error measure; vis: numeric keys blended on screen; ang: keys among vis that are angles (rad);
   * snapDist (m) larger corrections snap; blendMs (fade of a correction, ~95 %); histTicks (input memory).
   */
  constructor(opts) {
    this.step = opts.step;
    this.clone = opts.clone || ((s) => ({ ...s }));
    this.pos = opts.pos || ((s) => [s.x, s.y]);
    this.vis = opts.vis || ['x', 'y'];
    this.ang = new Set(opts.ang || []);
    this.snapDist = opts.snapDist ?? 1.5;
    this.blendMs = opts.blendMs ?? 150;
    this.histTicks = opts.histTicks ?? 240;
    this.seq = 0; this.inp = null;            // the newest packet sent (what the server will run on next)
    this.clock = 0;                           // ms, the time of the last advance (the corrections fade on it)
    this.stats = { n: 0, sum: 0, max: 0, snaps: 0, adopts: 0, errs: [] };
    this.reset();
  }

  /** Forget the avatar (a new round, a resume, the server took it over): the next server state is taken as it is. */
  reset() {
    this.have = false; this.cur = null; this.prev = null; this.hist = []; this.lt = 0; this.acc = 0; this.lastNow = null;
    this.lastTk = -1; this.corr = []; this.tickOff = null; this.offs = []; this.frozen = false;
  }

  /** An `in` packet went out (seq, the fields as sent: { sx, sy, b, tx, ty, f }). The local ticks from now on run on it. */
  input(seq, inp) { this.seq = seq; this.inp = inp; }

  /** The server tick the shown avatar stands for (fractional; null before the first match). For things the phone draws on the
   *  avatar's clock instead of the stream's (Glide's swarms: what the glider meets is where it is on the server at that tick). */
  serverTick() { return this.tickOff == null || !this.have ? null : this.lt + this.tickOff + this.acc / STEP_MS; }

  /** Runs the 60 Hz ticks due at `now` (ms). Not while frozen (paused, counting down) or before the first server state. */
  advance(now) {
    if (this.lastNow == null) this.lastNow = now;
    let dt = now - this.lastNow; this.lastNow = now;
    if (dt < 0) dt = 0; if (dt > 250) dt = 250;
    this.clock = now;
    this._prune();
    if (this.frozen || !this.inp) { this.acc = 0; return 0; }
    this.acc += dt;
    let n = 0;
    // the packets are remembered per tick also before the first server state (its `ak` is a packet sent a round trip ago)
    while (this.acc >= STEP_MS - 1e-6 && n < 15) {
      this.acc -= STEP_MS; n++;
      this.lt++;
      this.hist.push({ lt: this.lt, seq: this.seq, inp: this.inp });
      if (this.hist.length > this.histTicks) this.hist.shift();
      if (!this.have) continue;
      this.prev = this.clone(this.cur);
      this.step(this.cur, this.inp, this._tickOf(this.lt));
    }
    if (n >= 15) this.acc = 0;
    return n;
  }

  /** Paused / not ticking on the server: hold the avatar; on release the next server state is taken as it is. */
  setFrozen(f) {
    f = !!f;
    if (f === this.frozen) return;
    this.frozen = f;
    if (!f) { this.have = false; this.hist = []; this.acc = 0; }
  }

  _tickOf(lt) { return this.tickOff == null ? 0 : Math.round(lt + this.tickOff); }

  // Corrections fade out along a smoothstep over blendMs (no jerk at the start or the end); several can overlap.
  _w(c) { const u = Math.max(0, Math.min(1, ((this.clock || 0) - c.t0) / this.blendMs)); return 1 - u * u * (3 - 2 * u); }
  _prune() { if (this.corr.length) this.corr = this.corr.filter((c) => this._w(c) > 0); }

  _interp(a, b, f) {
    const o = {};
    for (const key of this.vis) {
      const x = a ? a[key] : b[key], y = b[key];
      if (this.ang.has(key)) { let d = (y - x) % (2 * Math.PI); if (d > Math.PI) d -= 2 * Math.PI; if (d < -Math.PI) d += 2 * Math.PI; o[key] = x + d * f; }
      else o[key] = x + (y - x) * f;
    }
    return o;
  }

  /** The state drawn now: the predicted avatar between its last two ticks, plus the fading correction offset. */
  shown() {
    if (!this.have) return null;
    const f = Math.max(0, Math.min(1, this.acc / STEP_MS));
    const s = { ...this.cur, ...this._interp(this.prev, this.cur, f) };
    for (const c of this.corr) { const w = this._w(c); for (const key in c.d) s[key] += c.d[key] * w; }
    return s;
  }

  /** Keep the picture where it was while the avatar's state changes from `before` (shown) to the new one (unless it is a snap). */
  _keep(before, snap) {
    if (snap || !before) { this.corr = []; return; }
    const after = this.shown(), d = {};
    for (const key of this.vis) {
      let v = before[key] - after[key];
      if (this.ang.has(key)) { v %= 2 * Math.PI; if (v > Math.PI) v -= 2 * Math.PI; if (v < -Math.PI) v += 2 * Math.PI; }
      if (Number.isFinite(v) && v !== 0) d[key] = v;
    }
    this.corr.push({ t0: this.clock || 0, d });
    if (this.corr.length > 8) this.corr.shift();
  }

  _dist(a, b) { const p = this.pos(a), q = this.pos(b); let s = 0; for (let i = 0; i < p.length; i++) s += (p[i] - q[i]) ** 2; return Math.sqrt(s); }

  /**
   * The server's state of the avatar at its tick `tk`, which ran on packet `ak` for `an` ticks in a row. Returns
   * { err (m, between the corrected and the previous prediction), snap } or null when ignored (old sample).
   * `opts.shownBefore`: what was on screen (when the avatar was not predicted: the server's interpolated avatar), for the ease-in.
   */
  server(state, ak, an, tk, now, opts = {}) {
    if (tk <= this.lastTk) return null;
    this.lastTk = tk;
    const was = this.have;
    const before = was ? this.shown() : opts.shownBefore || null;
    const old = was ? this.cur : null;
    // Which of our ticks the sample stands for: packet ak's first tick + an - 1. The ticks after it are replayed: the rest of packet
    // ak's ticks, then every newer packet's. A packet we have no record of (sent before our memory starts, or ak = 0): replay the
    // newer ones we have. None newer (an old sample, nothing sent yet): nothing to replay, the state is taken as it is.
    let first = this.hist.length;
    for (let i = 0; i < this.hist.length; i++) if (this.hist[i].seq >= ak) { first = i; break; }
    let start = first;
    if (first < this.hist.length && this.hist[first].seq === ak) {
      start = first + Math.max(1, an);
      for (let i = first; i < this.hist.length; i++) if (this.hist[i].seq > ak) { start = Math.min(start, i); break; }
      start = Math.min(start, this.hist.length);
    }
    const s = this.clone(state);
    let prev = null;
    const replay = this.hist.length - start;
    for (let i = start; i < this.hist.length; i++) { prev = this.clone(s); this.step(s, this.hist[i].inp, tk + 1 + (i - start)); }
    this.hist.splice(0, first);
    this._tickOffset(tk + replay - this.lt, !was);
    this.cur = s; this.prev = prev; this.have = true;
    if (!was) {
      // the avatar was not predicted until now (the first sample, after a resume, a fall or a respawn): ease in from what was drawn
      this.stats.adopts++;
      const snap = !before || this._dist(before, s) > this.snapDist;
      this._keep(before, snap);
      return { err: 0, snap, replay, adopt: true };
    }
    const err = this._dist(old, s);
    const snap = err > this.snapDist;
    const st = this.stats; st.n++; st.sum += err; if (err > st.max) st.max = err; if (snap) st.snaps++;
    st.errs.push(err); if (st.errs.length > 600) st.errs.shift();
    this._keep(before, snap);
    return { err, snap, replay };
  }

  /** Server tick = local tick + offset: the median of the recent matches (a late packet shifts one match, not the clock). */
  _tickOffset(o, hard) {
    const offs = this.offs;
    if (hard) offs.length = 0;
    offs.push(o); if (offs.length > 9) offs.shift();
    const med = offs.slice().sort((a, b) => a - b)[offs.length >> 1];
    if (this.tickOff == null || hard || Math.abs(med - this.tickOff) > 20) this.tickOff = med;
    else this.tickOff += Math.max(-0.5, Math.min(0.5, med - this.tickOff));
  }

  /** Mean / 95th percentile / max of the corrections (m), snaps, adopts. */
  errorStats() {
    const e = this.stats.errs.slice().sort((a, b) => a - b);
    return { n: this.stats.n, mean: this.stats.n ? this.stats.sum / this.stats.n : 0, p95: e.length ? e[Math.floor(e.length * 0.95)] : 0, max: this.stats.max, snaps: this.stats.snaps, adopts: this.stats.adopts };
  }
}

/**
 * Hand-over between the predicted avatar and the server's interpolated one (falls, knock-outs, pops: the server owns the avatar):
 * the picture eases from where it was to the new source over `ms`, unless the jump is larger than `snap` (a respawn).
 *   const ease = new Ease(150, 3); ease.from(shownState, keys); ... s = ease.apply(target, now)
 */
export class Ease {
  constructor(ms = 150, snap = 3) { this.ms = ms; this.snap = snap; this.off = null; this.at = 0; }
  /** Start easing from `shown` toward whatever apply() gets next (call once at the switch). */
  from(shown, keys, now) { this.pending = shown ? { shown, keys } : null; this.off = null; this.at = now; }
  apply(target, now, dist = (a, b) => Math.hypot(a.x - b.x, a.y - b.y, (a.z || 0) - (b.z || 0))) {
    if (!target) return target;
    if (this.pending) {
      const { shown, keys } = this.pending; this.pending = null;
      if (dist(shown, target) <= this.snap) { this.off = {}; for (const k of keys) this.off[k] = shown[k] - target[k]; this.at = now; }
    }
    if (!this.off) return target;
    const u = Math.max(0, Math.min(1, (now - this.at) / this.ms)), f = 1 - u * u * (3 - 2 * u);
    if (f <= 0) { this.off = null; return target; }
    const o = { ...target };
    for (const k in this.off) o[k] += this.off[k] * f;
    return o;
  }
}
