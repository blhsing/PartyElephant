// Network harness for Glide Academy's online phone view (glidestream.js playback, glidepredict.js own-glider prediction): a 60 Hz
// stand-in server (the own glider on glidephys.js, bots weaving on a smooth path, swarms with the sim's hit rule GlideAcademy.HitBy
// judged at the arrival tick), a network with a round trip, jitter and stalls (both directions held for 1-3 s, then delivered in a
// burst, as the Azure link does), and a phone that draws at ~60 fps exactly as glide3d.js does (stream.sample(now, own.clock(now)),
// the own glider from own.own()). A scripted player steers by what is on screen toward a spot near the next obstacle's edge, so many
// swarms are close calls. Millisecond event loop, deterministic (seeded).
//   const r = runGlideNet({ rtt: 250, jitter: 60, stalls: [[8000, 2000]], ms: 30000, predict: true });
//   r.judged: per resolved swarm { T, hit (server), srv: [x, y], ph: [x, y] (the drawn own glider when the drawn swarms stood at tick T),
//            err (m), mSrv / mPh (clearance m: > 0 clear, < 0 contact, from the server's and the drawn position) }
//   r.remote: { backSteps, backCm, maxErrCm, clockBack, clockJumps } remote gliders' smoothness against the true paths
//   r.cue: ms from the drawn contact to the hit cue (the stream's 'hit' event) for each server hit on the own glider
import { glideStep, radiusAt, startRadius } from '../play/js/glidephys.js';
import { GlideStream, evalMotion } from '../play/js/glidestream.js';
import { glideOwnPredictor } from '../play/js/glidepredict.js';
import { rng } from './predict-harness.mjs';

export const HIT_RADIUS = 0.4, GAP_FORGIVE = 0.2, SPAWN_Z = 80;
const cm = (v) => Math.round(v * 100);

/** GlideAcademy.HitBy as a signed clearance (m): > 0 clear by that much, <= 0 hit (wall: inside a gap's forgiven rim; balls). */
export function clearance(kind, gaps, balls, p) {
  let c = Infinity;
  if (kind === 0) {
    let best = -Infinity;
    for (let k = 0; k + 2 < gaps.length; k += 3) best = Math.max(best, gaps[k + 2] - GAP_FORGIVE - Math.hypot(p[0] - gaps[k], p[1] - gaps[k + 1]));
    c = best >= 0 ? best + 1e-9 : best;   // inside (>= 0: <= rim) is clear
  }
  for (let k = 0; k + 2 < balls.length; k += 3) c = Math.min(c, Math.hypot(p[0] - balls[k], p[1] - balls[k + 1]) - balls[k + 2] - HIT_RADIUS);
  return c;
}

/** The swarm elements at swarm age `age` ticks (the sim's Eval: motions from the base spots, clamped into the tunnel R). */
function elements(s, ageTicks, R) {
  if (!s.m) return { g: s.g0, b: s.b0 };
  const w = { k: s.k, ta: s.ta / 60, m: s.m }, tau = ageTicks / 60;
  const g = [], b = [];
  for (let j = 0; j + 2 < s.g0.length; j += 3) g.push(...evalMotion(w, [s.g0[j], s.g0[j + 1], s.g0[j + 2]], j / 3, tau, R));
  for (let j = 0; j + 2 < s.b0.length; j += 3) b.push(...evalMotion(w, [s.b0[j], s.b0[j + 1], s.b0[j + 2]], j / 3, tau, R));
  return { g, b };
}

export function runGlideNet(o = {}) {
  const R = rng(o.seed || 11);
  const rtt = o.rtt ?? 250, jit = o.jitter ?? 0, total = o.ms ?? 30000, frameMs = 1000 / (o.fps || 60), tickMs = 1000 / 60;
  const stalls = o.stalls || [];               // [[startMs, durMs]]: both directions hold everything, then deliver it at once
  const predict = o.predict ?? true;
  const nBots = o.bots ?? 5, r0 = startRadius(nBots + 1);
  const stalledUntil = (t) => { for (const [a, d] of stalls) if (t >= a && t < a + d) return a + d; return null; };
  const lane = () => { let last = 0; return (now) => { let at = Math.max(last, now + rtt / 2 + (R() * 2 - 1) * jit); const h = stalledUntil(at); if (h != null) at = h + (R() * 2); last = Math.max(last, at); return at; }; };
  const upAt = lane(), downAt = lane();
  const upQ = [], downQ = [];

  // ---- server ----
  const ME = 100, BOT = (i) => 103 + i * 3;
  const srv = { st: { x: 0, y: 0, vx: 0, vy: 0 }, tick: 600, inp: null, seq: 0, lastSeq: null, run: 0, swarms: [], nextSw: 620, nextId: 1, ev: [], invuln: 0, first: true };
  const radius = (t) => radiusAt(r0, t);
  const speed = (t) => 16 + 0.25 * (t / 60);
  const bot = (i, t) => {   // a smooth weave (the truth the remote gliders are drawn from)
    const s = t / 60, home = 0.55 * radius(t) * Math.sqrt((i + 0.5) / nBots), a = i * 2.4 + 0.35 * Math.sin(s * 0.8 + i);
    return [Math.cos(a) * home + 0.9 * Math.sin(s * 1.7 + i * 2.1), Math.sin(a) * home + 0.7 * Math.cos(s * 1.3 + i)];
  };
  function spawn(t) {
    const Rt = radius(t), v = speed(t), kind = srv.nextId % 3 === 0 ? 1 : 0, moving = srv.nextId % 4 === 1;
    const s = { id: srv.nextId++, spawn: t, v, k: kind, ta: Math.ceil(SPAWN_Z / (v / 60)), g0: [], b0: [], m: null, resolved: false };
    if (kind === 0) {
      const n = 1 + (s.id % 2);
      for (let j = 0; j < n; j++) { const a = R() * Math.PI * 2, d = R() * (Rt - 1.6); s.g0.push(Math.cos(a) * d, Math.sin(a) * d, 1.1 + R() * 0.9); }
      if (moving) s.m = [{ p: 'windmill', ph: R() * 6, w: 0.5 + R() * 0.5, a: 0, b: 0, d: 0, cx: 0, cy: 0 }];
    } else {
      for (let j = 0; j < 7; j++) { const a = R() * Math.PI * 2, d = Math.sqrt(R()) * Rt * 0.9; s.b0.push(Math.cos(a) * d, Math.sin(a) * d, 0.5 + R() * 0.5); }
      if (moving) s.m = [{ p: 'slideH', ph: R() * 6, w: 1.2 + R(), a: 0.8 + R() * 0.6, b: 0, d: 0, cx: 0, cy: 0 }];
    }
    srv.swarms.push(s);
  }
  const judged = [];
  const judgeDrawn = o.judgeDrawn ?? false;   // the server judges on the phone's reported picture (GlideAcademy.ReportView)
  Object.assign(srv, { reports: [], reportAt: -1e9, pending: [], invulnUntil: 0 });
  function applyHit(j, t) { j.hit = true; j.evT = t; srv.invuln = 90; srv.invulnUntil = t + 90; srv.ev.push({ t, k: 'hit', p: ME }); }
  function report(pkt) {
    if (pkt.gk == null) return;
    const l = srv.reports;
    if (l.length && pkt.gk <= l[l.length - 1].k) return;
    l.push({ k: pkt.gk, p: [pkt.gx / 100, pkt.gy / 100] });
    if (l.length > 400) l.shift();
    srv.reportAt = srv.tick;
  }
  function drawnAt(T) {
    const l = srv.reports;
    if (!l.length || l[l.length - 1].k < T) return { waiting: true };
    if (l[0].k > T) return { waiting: false, p: null };
    let k = l.length - 1;
    while (k > 0 && l[k - 1].k >= T) k--;
    if (k === 0) return { waiting: false, p: l[0].p };
    const a = l[k - 1], b = l[k], u = Math.max(0, Math.min(1, (T - a.k) / Math.max(1e-9, b.k - a.k)));
    if (b.k - a.k > 6) return { waiting: false, p: b.p };   // the picture jumped past T: the first one drawn after it
    return { waiting: false, p: [a.p[0] + (b.p[0] - a.p[0]) * u, a.p[1] + (b.p[1] - a.p[1]) * u] };
  }
  function serverTick() {
    srv.tick++;
    const t = srv.tick, s0 = srv.inp ? srv.seq : 0;
    srv.run = s0 === srv.lastSeq ? srv.run + 1 : 1; srv.lastSeq = s0;
    glideStep(srv.st, srv.inp || { tx: 0, ty: 0 }, radius(t));
    if (srv.invuln > 0) srv.invuln--;
    if (t >= srv.nextSw) { spawn(t); srv.nextSw = t + Math.round(60 * (o.swarmEvery ?? 1.25)); }
    for (const s of srv.swarms) {
      const age = t - s.spawn;
      if (!s.resolved && age >= s.ta) {
        s.resolved = true;
        const el = elements(s, age, radius(t)), p = [srv.st.x, srv.st.y];
        const c = clearance(s.k, el.g, el.b, p);
        const j = { T: t, id: s.id, k: s.k, hit: false, inv: false, srv: p, mSrv: c, el, repAt: srv.reportAt, lastK: srv.reports.length ? srv.reports[srv.reports.length - 1].k : null };
        judged.push(j);
        if (srv.invuln > 0) { j.inv = true; continue; }
        // GlideAcademy.Resolve: a reporting phone is judged on its picture (JudgePending), the others at once
        if (judgeDrawn && t - srv.reportAt <= 600) srv.pending.push(j);
        else if (c <= 0) applyHit(j, t);
      }
    }
    // GlideAcademy.JudgePending
    while (srv.pending.length) {
      const j = srv.pending[0], d = drawnAt(j.T);
      if (d.waiting && t - j.T < 240) break;
      srv.pending.shift();
      if (j.T < srv.invulnUntil) { j.inv = true; continue; }
      const at = d.p && Math.hypot(d.p[0], d.p[1]) <= radius(j.T) - 0.5 + 0.5 ? d.p : j.srv;
      j.judgedOn = at; j.judgedAt = t;
      if (clearance(j.k, j.el.g, j.el.b, at) <= 0) applyHit(j, t);
    }
    srv.swarms = srv.swarms.filter((s) => SPAWN_Z - (t - s.spawn) * s.v / 60 > -6);
    srv.ev = srv.ev.filter((e) => e.t > t - 20);
    if (t % 5 === 0) {
      const g = [ME, cm(srv.st.x), cm(srv.st.y), 0, 0, 0, 3, srv.invuln > 0 ? 1 : 0];
      for (let i = 0; i < nBots; i++) { const b = bot(i, t); g.push(BOT(i), cm(b[0]), cm(b[1]), 0, 0, 0, 3, 0); }
      const sw = srv.swarms.map((s) => {
        const age = t - s.spawn, el = elements(s, age, radius(t)), C = (a) => a.map(cm);
        const w = { id: s.id, k: s.k, z: cm(SPAWN_Z - age * s.v / 60), ag: cm(age / 60), ta: cm(s.ta / 60), g: C(el.g), b: C(el.b) };
        if (s.m) { w.m = s.m; if (s.k === 0) w.g0 = C(s.g0); else w.b0 = C(s.b0); }
        return w;
      });
      const m = { t: 'view', tk: t, me: ME, r: cm(radius(t)), v: cm(speed(t)), dz: 0, g, sw, cam: [0, 0, 160], al: nBots + 1, ak: s0, an: srv.run, mv: [cm(srv.st.vx), cm(srv.st.vy)] };
      if (srv.ev.length) m.ev = srv.ev.slice();
      if (srv.first) { m.r0 = cm(r0); m.ro = [{ id: ME, sl: 0, n: 'me', a: '', b: false }]; srv.first = false; }
      downQ.push({ at: downAt(nowMs), m: JSON.parse(JSON.stringify(m)) });
    }
  }

  // ---- phone ----
  const stream = new GlideStream({ onEvent: (e) => { if (e.k === 'hit' && e.p === ME) cueAt.push({ t: e.t, now: nowMs }); } });
  const own = predict ? glideOwnPredictor({}) : null;
  const cueAt = [], arriveAt = [];
  const frames = [];          // { now, st (swarm tick drawn), rt, me: [x, y], bots: Map id -> [x, y] }
  let seq = 0, lastBody = '', lastSent = -1e9, nowMs = 0;
  function script(now) {
    // the player looks at the frame ~150 ms ago: the nearest swarm ahead, a spot near its edge (inside a gap's rim by `edge`, or
    // between the balls), and tilts toward it
    const f = frames.length > 9 ? frames[frames.length - 10] : frames[frames.length - 1];
    if (!f || !f.sw) return { tx: 0, ty: 0 };
    const ahead = f.sw.filter((w) => w.z > 0.5).sort((a, b) => a.z - b.z)[0];
    if (!ahead) return { tx: 0, ty: 0 };
    const p = f.me;
    let tg = p;
    const edge = ((ahead.id * 7919) % 100) / 100;   // 0..1: how close to the edge this one is flown (some clean, some grazing)
    if (ahead.k === 0 && ahead.g.length) {
      let best = null, bd = Infinity;
      for (let k = 0; k + 2 < ahead.g.length; k += 3) { const d = Math.hypot(ahead.g[k] - p[0], ahead.g[k + 1] - p[1]); if (d < bd) { bd = d; best = k; } }
      const gx = ahead.g[best], gy = ahead.g[best + 1], gr = ahead.g[best + 2] - GAP_FORGIVE;
      const dx = p[0] - gx, dy = p[1] - gy, l = Math.hypot(dx, dy) || 1;
      const rr = Math.max(0, gr * (0.55 + 0.6 * edge));   // up to 15 % outside the forgiven rim
      tg = [gx + dx / l * rr, gy + dy / l * rr];
    } else if (ahead.b.length) {
      let best = p, bc = -Infinity;
      for (let a = 0; a < 16; a++) for (const d of [0, 0.8, 1.6]) {
        const q = [p[0] + Math.cos(a * 0.39) * d, p[1] + Math.sin(a * 0.39) * d];
        if (Math.hypot(q[0], q[1]) > f.r - 0.5) continue;
        const c = clearance(1, [], ahead.b, q) - 0.25 * d;
        if (c > bc) { bc = c; best = q; }
      }
      // fly close to the nearest ball: aim between the clear spot and the ball by `edge`
      tg = best;
    }
    const cl = (v) => Math.max(-0.6, Math.min(0.6, v));
    return { tx: cl(0.5 * (tg[0] - p[0]) + 0.02 * Math.sin(now / 90)), ty: cl(0.5 * (tg[1] - p[1]) + 0.02 * Math.cos(now / 110)) };
  }

  let nextTick = 0, nextFrame = 3.3, lastUp = -1e9, pendingUp = null;
  const throttleMs = o.throttleMs ?? 33;
  for (nowMs = 0; nowMs <= total; nowMs += 0.5) {
    while (upQ.length && upQ[0].at <= nowMs) { const p = upQ.shift(); if (p.pkt.seq > srv.seq || !srv.inp) { srv.inp = p.pkt; srv.seq = p.pkt.seq; report(p.pkt); } }
    if (nowMs >= nextTick) { nextTick += tickMs; serverTick(); }
    while (downQ.length && downQ[0].at <= nowMs) {
      const d = downQ.shift();
      if (own) own.view(d.m, nowMs);
      stream.feed(d.m, nowMs);
      if (d.m.ev) for (const e of d.m.ev) if (e.k === 'hit' && e.p === ME && !arriveAt.some((a) => a.t === e.t)) arriveAt.push({ t: e.t, now: nowMs });
    }
    if (pendingUp && nowMs - lastUp >= throttleMs) { upQ.push({ at: upAt(nowMs), pkt: pendingUp }); lastUp = nowMs; pendingUp = null; }
    if (nowMs >= nextFrame) {
      nextFrame += frameMs + (R() * 2 - 1) * 1.2;
      const pkt = script(nowMs);
      const r3 = (v) => Math.round(v * 1000) / 1000;
      const body = r3(pkt.tx) + ',' + r3(pkt.ty);
      if (body !== lastBody || nowMs - lastSent >= 66) {
        const p = { t: 'in', sx: 0, sy: 0, b: 0, tx: r3(pkt.tx), ty: r3(pkt.ty), f: 0, seq: ++seq };
        // glidescreen.js report(): the last frame's drawn swarm tick and own glider
        const lf = frames[frames.length - 1];
        if (judgeDrawn && lf) Object.assign(p, { gk: Math.round(lf.st * 100) / 100, gx: Math.round(lf.me[0] * 100), gy: Math.round(lf.me[1] * 100) });
        // the relay's input throttle (connection.js: at most one packet per throttleMs, latest wins)
        if (throttleMs && nowMs - lastUp < throttleMs) { pendingUp = p; } else { upQ.push({ at: upAt(nowMs), pkt: p }); lastUp = nowMs; pendingUp = null; }
        if (own) own.input(p.seq, p);
        lastBody = body; lastSent = nowMs;
      }
      // the frame as glide3d.js draws it
      const ownT = own ? own.clock(nowMs) : null;
      const sc = stream.sample(nowMs, ownT);
      if (!sc) continue;
      const gi = sc.gliders.findIndex((g) => g.me);
      let me = gi >= 0 ? [sc.gliders[gi].x, sc.gliders[gi].y] : [0, 0];
      if (own) { const d = own.own(nowMs, gi >= 0 ? sc.gliders[gi] : null); if (d) me = [d.x, d.y]; }
      const bots = new Map();
      for (const g of sc.gliders) if (!g.me) bots.set(g.id, [g.x, g.y]);
      frames.push({ now: nowMs, st: sc.swarmT ?? sc.t, rt: sc.t, me, bots, r: sc.r, sw: sc.swarms.map((w) => ({ id: w.id, k: w.k, z: w.z, g: w.g, b: w.b })) });
    }
  }

  // ---- hit agreement: the drawn own glider at the moment the drawn swarms stood at the judged tick ----
  for (const j of judged) {
    let i = frames.findIndex((f) => f.st >= j.T);
    if (i < 1) { j.ph = null; continue; }
    const a = frames[i - 1], b = frames[i], u = (j.T - a.st) / Math.max(1e-6, b.st - a.st);
    j.ph = b.st - a.st > 6 ? b.me.slice() : [a.me[0] + (b.me[0] - a.me[0]) * u, a.me[1] + (b.me[1] - a.me[1]) * u];
    j.drawnAt = a.now + (b.now - a.now) * u;
    j.err = Math.hypot(j.ph[0] - j.srv[0], j.ph[1] - j.srv[1]);
    j.mPh = clearance(j.k, j.el.g, j.el.b, j.ph);
    // what the phone drew for this swarm at that frame (its own swarm picture: depth and elements)
    const w = b.sw.find((x) => x.id === j.id);
    j.drawnZ = w ? w.z : null;
  }
  // ---- remote gliders: every frame's drawn position against the true path at the playback tick, and backward motion ----
  let backSteps = 0, backCm = 0, maxErr = 0, clockBack = 0, clockJumps = 0;
  for (let k = 1; k < frames.length; k++) {
    const a = frames[k - 1], b = frames[k], dtT = b.rt - a.rt;
    if (dtT < -0.01) clockBack++;
    if (Math.abs(dtT - (b.now - a.now) / tickMs) > 3) clockJumps++;
    for (let i = 0; i < nBots; i++) {
      const id = BOT(i), pa = a.bots.get(id), pb = b.bots.get(id);
      if (!pa || !pb) continue;
      const tr = bot(i, b.rt);
      maxErr = Math.max(maxErr, Math.hypot(pb[0] - tr[0], pb[1] - tr[1]));
      // backward: the drawn step against the true motion over the frame's span (the true path's direction at the playback time)
      const t0 = bot(i, b.rt - 0.5), t1 = bot(i, b.rt + 0.5), vx = t1[0] - t0[0], vy = t1[1] - t0[1], vl = Math.hypot(vx, vy);
      if (vl < 0.004) continue;   // nearly still: no direction
      const along = ((pb[0] - pa[0]) * vx + (pb[1] - pa[1]) * vy) / vl;
      if (along < -0.005) { backSteps++; backCm = Math.max(backCm, -along * 100); }
    }
  }
  const cue = [];
  for (const j of judged) if (j.hit && j.drawnAt != null) {
    const c = cueAt.find((x) => x.t === j.evT), a = arriveAt.find((x) => x.t === j.evT);
    cue.push({ T: j.T, playbackMs: c ? Math.round(c.now - j.drawnAt) : null, arriveMs: a ? Math.round(a.now - j.drawnAt) : null });
  }
  return { judged: judged.filter((j) => j.ph), remote: { backSteps, backCm: +backCm.toFixed(1), maxErrCm: +(maxErr * 100).toFixed(1), clockBack, clockJumps, frames: frames.length }, cue, err: own ? own.stats() : null };
}

/** Summary of a run's hit agreement (cm): position error at the judged tick, unfair hits (server hit, drawn clear by > tol) and lucky
 *  misses (server clear, drawn in contact by > tol). */
export function hitSummary(r, tol = 0.05) {
  const e = r.judged.map((j) => j.err).sort((a, b) => a - b);
  const hits = r.judged.filter((j) => j.hit);
  const unfair = hits.filter((j) => j.mPh > tol), lucky = r.judged.filter((j) => !j.hit && !j.inv && j.mPh < -tol);
  return {
    judged: r.judged.length, hits: hits.length, errMeanCm: +(100 * e.reduce((a, b) => a + b, 0) / Math.max(1, e.length)).toFixed(1),
    errP95Cm: +(100 * (e[Math.floor(e.length * 0.95)] || 0)).toFixed(1), errMaxCm: +(100 * (e[e.length - 1] || 0)).toFixed(1),
    unfair: unfair.length, unfairMaxCm: +(100 * Math.max(0, ...unfair.map((j) => j.mPh))).toFixed(1), lucky: lucky.length,
    cueArriveMs: Math.round(median(r.cue.map((c) => c.arriveMs).filter((x) => x != null))), cuePlaybackMs: Math.round(median(r.cue.map((c) => c.playbackMs).filter((x) => x != null))),
  };
}
const median = (a) => { if (!a.length) return NaN; const s = a.slice().sort((x, y) => x - y); return s[s.length >> 1]; };
