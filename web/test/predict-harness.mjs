// Latency harness for the own-avatar prediction (web/play/js/ownpredict.js): a 60 Hz "server" running the JS movement port (as the C#
// sim does: the newest packet that has arrived runs each tick, the view every few ticks carries `ak` / `an`), a network with a round
// trip, jitter and optionally the HTTP tunnel's bursts (packets held and delivered together), and a phone drawing at ~60 fps that
// sends its input every frame (as app.js: changed packets at once, unchanged ones every 66 ms) and runs the game's prediction glue.
// Millisecond event loop, deterministic (seeded).
//   const r = runLatency({ ...game, rtt: 250, jitter: 60, ms: 20000 });
//   r.response: frames from an input change to the first frame that shows it; r.err: the predictor's error stats; r.jump: the largest
//   frame-to-frame jump of the drawn avatar beyond its own motion (m); r.serverAnswerMs: when a view first showed the change (no prediction)

export function rng(seed) {
  let s = seed >>> 0 || 1;
  return () => { s ^= s << 13; s >>>= 0; s ^= s >> 17; s ^= s << 5; s >>>= 0; return s / 4294967296; };
}

/**
 * opts: {
 *   server: { init() -> state, step(state, inp, tick), perturb?(state, tick), view(state, tick, ak, an, first) -> msg, every (ticks) },
 *   client: (send) => { input(seq, pkt), view(msg, now), frame(now) -> {x, y, ...} drawn own avatar or null, stats() },
 *   script(tMs, drawn) -> packet fields { sx, sy, b, tx, ty } (drawn: the own avatar on the last frame, so the "player" can steer by
 *   what is on screen), steps: [tMs...] times of the step changes to time the response at, axis(drawn) -> the number the response is
 *   read from (e.g. drawn velocity x), axisIn(packet) -> the input that drives it, rtt, jitter, burstMs (0: none), ms, seed, fps
 * }
 */
export function runLatency(o) {
  const R = rng(o.seed || 7);
  const rtt = o.rtt ?? 250, jit = o.jitter ?? 0, burst = o.burstMs || 0, total = o.ms ?? 20000, frameMs = 1000 / (o.fps || 60);
  const tickMs = 1000 / 60;
  // network lanes (order kept)
  const lane = () => { let last = 0; return (now) => { const at = Math.max(last, now + rtt / 2 + (R() * 2 - 1) * jit); last = at; return at; }; };
  const upAt = lane(), downAt = lane();
  const upQ = [], downQ = [];
  // server
  const playout = o.playout || 0;
  const srv = { st: o.server.init(), tick: 0, inp: null, seq: 0, rcvSeq: 0, q: [], lastSeq: null, run: 0, first: true };
  // client
  const cl = o.client();
  let seq = 0, lastSent = -1e9, lastBody = '', prevPkt = null;
  const drawn = [];      // { t, d } per frame
  const sendTimes = [];  // { t, seq, pkt }
  let nextTick = 0, nextFrame = 3.3, nextBurst = burst;
  const serverChange = [];   // first arrival time of a view made after each step
  const steps = (o.steps || []).map((t) => ({ t, frame: null, seenAt: null }));
  for (let now = 0; now <= total; now += 0.5) {
    // uplink deliveries (burst: only at the burst instants)
    if (!burst || now >= nextBurst) {
      if (burst && now >= nextBurst) nextBurst += burst;
      while (upQ.length && upQ[0].at <= now) {
        const p = upQ.shift();
        if (p.pkt.seq <= srv.rcvSeq) continue;
        srv.rcvSeq = p.pkt.seq;
        if (playout) srv.q.push(p.pkt); else { srv.inp = p.pkt; srv.seq = p.pkt.seq; }
      }
    }
    // server tick
    if (now >= nextTick) {
      nextTick += tickMs;
      srv.tick++;
      if (playout && srv.q.length) {        // the server's playout queue: one packet per tick, in order, at most `playout` behind
        while (srv.q.length > playout) srv.q.shift();
        srv.inp = srv.q.shift(); srv.seq = srv.inp.seq;
      }
      const s = srv.inp ? srv.seq : 0;
      srv.run = s === srv.lastSeq ? srv.run + 1 : 1; srv.lastSeq = s;
      o.server.step(srv.st, srv.inp || { sx: 0, sy: 0, b: 0, tx: 0, ty: 0, seq: 0 }, srv.tick);
      if (o.server.perturb) o.server.perturb(srv.st, srv.tick);
      if (srv.tick % (o.server.every || 5) === 0) {
        const msg = o.server.view(srv.st, srv.tick, s, srv.run, srv.first); srv.first = false;
        downQ.push({ at: downAt(now), msg, madeAt: now, ak: s });
      }
    }
    // downlink
    while (downQ.length && downQ[0].at <= now) {
      const d = downQ.shift();
      cl.view(d.msg, now);
      for (const st of steps) if (st.seenAt == null && st.sentSeq != null && d.ak >= st.sentSeq) st.seenAt = now;
    }
    // phone frame: input loop, then the drawing (as the rAF callbacks)
    if (now >= nextFrame) {
      nextFrame += frameMs + (R() * 2 - 1) * 1.2;
      const rf = o.reactFrames ?? 9;   // the player reacts to what was on screen ~150 ms ago (a human's reaction time)
      const last = drawn.length ? drawn[Math.max(0, drawn.length - 1 - rf)].d : null;
      const pkt = o.script(now, last);
      const r3 = (v) => Math.round(v * 1000) / 1000;
      const body = [r3(pkt.sx || 0), r3(pkt.sy || 0), pkt.b | 0, r3(pkt.tx || 0), r3(pkt.ty || 0)].join(',');
      if (body !== lastBody || now - lastSent >= 66) {
        const p = { t: 'in', sx: r3(pkt.sx || 0), sy: r3(pkt.sy || 0), b: pkt.b | 0, tx: r3(pkt.tx || 0), ty: r3(pkt.ty || 0), f: 0, seq: ++seq };
        upQ.push({ at: upAt(now), pkt: p });
        cl.input(p.seq, p);
        lastBody = body; lastSent = now;
        for (const st of steps) if (st.sentSeq == null && now >= st.t) { st.sentSeq = p.seq; st.sentAt = now; st.want = Math.sign(o.axisIn(p) - o.axisIn(prevPkt || p)); st.din = Math.abs(o.axisIn(p) - o.axisIn(prevPkt || p)); }
        prevPkt = p;
      }
      const d = cl.frame(now);
      drawn.push({ t: now, d: d ? { ...d } : null, ap: cl.applied ? cl.applied() : null });
    }
  }
  // response: frames from the step's packet to the first drawn frame made with it (the drawn avatar ran a tick on the new packet);
  // responseAxis (large input steps only): to the first drawn frame whose axis moved toward the new input (a dash or a lunge that
  // carries the avatar the other way can hide it for a while)
  const response = [], responseAxis = [];
  for (const st of steps) {
    const i0 = drawn.findIndex((f) => f.t >= st.sentAt);
    if (i0 < 1 || !drawn[i0 - 1].d) { response.push(null); continue; }
    let ka = null;
    for (let i = i0; i < Math.min(drawn.length, i0 + 60); i++) if (drawn[i].d && drawn[i].ap != null && drawn[i].ap >= st.sentSeq) { ka = i - i0; break; }
    response.push(ka);
    if (!(st.din >= 0.4)) continue;
    const base = o.axis(drawn[i0 - 1].d), want = st.want || 1;
    let k = null;
    for (let i = i0; i < Math.min(drawn.length, i0 + 60); i++) {
      const d = drawn[i].d; if (!d) continue;
      if ((o.axis(d) - base) * want > (o.respEps ?? 0.02)) { k = i - i0; break; }
    }
    responseAxis.push(k);
  }
  // smoothness: the drawn avatar's frame-to-frame step against its own velocity (pops show as a large excess)
  let jump = 0;
  for (let i = 2; i < drawn.length; i++) {
    const a = drawn[i - 2].d, b = drawn[i - 1].d, c = drawn[i].d;
    if (!a || !b || !c) continue;
    const d1 = [b.x - a.x, b.y - a.y], d2 = [c.x - b.x, c.y - b.y];
    const ex = Math.hypot(d2[0] - d1[0], d2[1] - d1[1]);   // change of the per-frame step (acceleration x dt^2 + pops)
    jump = Math.max(jump, ex);
  }
  return {
    response, responseAxis, err: cl.stats(), jump,
    serverAnswerMs: steps.map((s) => (s.seenAt != null ? Math.round(s.seenAt - s.sentAt) : null)),
    frames: drawn.length,
  };
}
