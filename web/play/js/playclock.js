// Party Elephant phone page: the playback clock of the online landscape views' server streams (glidestream.js, trapdoorview.js,
// bumperstream.js). No DOM; node-tested by web/test/playclock-test.mjs.
//
// The views play the server's samples back a little late and interpolate between them. The clock that says which server tick to show
// now used to be "now - base - delay", with `base` re-picked from the arrival times: when it changed (a late burst after a stall, a
// slower path for a while, a window rolling over), the picture jumped back or forward, and the other players went back and forth.
// This clock instead:
//   - never goes backwards: it runs at a rate of 0.5-3x real time, steered toward the target (now - base - delay);
//   - base: the least delayed arrival of the last 4 s (a late sample never drags it; a slower path raises it once the faster samples
//     have left the window, and the clock then slows down a little instead of stepping back);
//   - delay: an adaptive jitter buffer: the sample interval plus the 90th percentile of the recent arrival spread, at least `minDelayMs`
//     and at most `maxDelayMs` (samples over 400 ms late are stalls, not jitter); it grows at once (the clock eases into it) and
//     shrinks slowly (15 ms a second);
//   - starved (no newer sample): it stops `holdTicks` past the newest sample (no running ahead to snap back from); after a stall the
//     burst is caught up by running faster (up to 3x), not by a jump; only a gap of more than 5 s (a hidden tab) jumps.
//   const c = new PlaybackClock({ minDelayMs: 150 });  c.arrive(tick, now) per sample;  c.tick(now) per frame -> fractional tick
export const TICK_MS = 1000 / 60;

export class PlaybackClock {
  /** opts: minDelayMs, maxDelayMs, holdTicks (how far past the newest sample it may run), windowMs (base and jitter memory). */
  constructor(opts = {}) {
    this.minDelayMs = opts.minDelayMs ?? 150;
    this.maxDelayMs = opts.maxDelayMs ?? 600;
    this.holdTicks = opts.holdTicks ?? 3;
    this.windowMs = opts.windowMs ?? 4000;
    this.reset();
  }
  reset() {
    this.hist = []; this.base = null; this.newest = null; this.interval = 5; this.jitterMs = 0;
    this.delay = this.minDelayMs; this.want = this.minDelayMs; this.pt = null; this.ptPrev = null; this.lastNow = null; this.lastArrive = null;
  }
  /** The delay the clock steers toward (ms). */
  get delayMs() { return this.delay; }
  /** A sample of server tick `t` arrived at local time `now` (ms). Older-than-newest samples still inform the base and the jitter. */
  arrive(t, now) {
    const o = now - t * TICK_MS;
    if (this.newest != null && t > this.newest) { const d = t - this.newest; if (d <= 30) this.interval = this.interval * 0.8 + d * 0.2; }
    if (this.newest == null || t > this.newest) this.newest = t;
    // a burst: delivered right after the previous sample (a stall's backlog); it says nothing about the jitter
    const burst = this.lastArrive != null && now - this.lastArrive < 4;
    this.lastArrive = now;
    this.hist.push({ o, at: now, burst });
    while (this.hist.length > 1 && now - this.hist[0].at > this.windowMs) this.hist.shift();
    let base = Infinity;
    for (const h of this.hist) if (h.o < base) base = h.o;
    this.base = base;
    // jitter: the 90th percentile of how much later than the best path the recent samples came; a stall (over 400 ms late) and
    // the burst after it are not jitter: no buffer could hide a 1-3 s stall, so it does not make the picture later for seconds after
    const d = this.hist.filter((h) => !h.burst && h.o - base <= 400).map((h) => h.o - base).sort((a, b) => a - b);
    this.jitterMs = d[Math.floor((d.length - 1) * 0.9)] || 0;
    const want = Math.max(this.minDelayMs, Math.min(this.maxDelayMs, this.interval * TICK_MS * 1.2 + this.jitterMs + 20));
    if (want > this.delay) this.delay = want;
    this.want = want;
  }
  /** The playback tick at local time `now` (fractional; null before any sample). Monotonic. */
  tick(now) {
    if (this.base == null) return null;
    const dt = this.lastNow == null ? 0 : Math.max(0, Math.min(1000, now - this.lastNow));
    this.lastNow = now;
    if (this.want < this.delay) this.delay = Math.max(this.want, this.delay - dt * 0.015);
    const target = (now - this.base - this.delay) / TICK_MS;
    if (this.pt == null || target - this.pt > 300) this.pt = target;          // the first sample, or back from a long gap: jump
    else {
      const err = target - (this.pt + dt / TICK_MS);   // ahead of / behind the target at real-time speed
      const rate = 1 + Math.max(-0.5, Math.min(2, err / 30));
      this.pt += (dt / TICK_MS) * rate;
    }
    // starved: stop a little past the newest sample (but never step back)
    const cap = this.newest + this.holdTicks;
    if (this.pt > cap) this.pt = Math.max(cap, this.ptPrev ?? -Infinity);
    if (this.ptPrev != null && this.pt < this.ptPrev) this.pt = this.ptPrev;
    this.ptPrev = this.pt;
    return this.pt;
  }
}
