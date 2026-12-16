// Dev harness: a small stand-in for the server's Trapdoor Twirl sim that writes the phone's `view` stream (TrapdoorView, docs/PROTOCOL.md
// "trapdoor"): the wheel sweeping, braking to its stop over the countdown, the doors opening, players jogging round the ring, running
// clear when the stop shows and dropping through when they don't, a few shoves. Not the real rules (TrapdoorTwirl.cs): close enough to
// exercise and picture the view (web/test/trapdoor-view.html, web/test/trapdoor-test.mjs).
//   const f = makeFakeTrapdoor({ n: 16, traps: 1, practice: false, endAfter: 0 });
//   f.full() -> the first ("full") message;  f.advance(ticks) -> the message after that many ticks (a new sample every 4 ticks)
const TAU = Math.PI * 2;
const wrap = (a) => { a = (a + Math.PI) % TAU; if (a < 0) a += TAU; return a - Math.PI; };
export const AVATARS = ['f-cute-01', 'm-cool-02', 'f-evil-03', 'm-cute-04', 'f-cool-05', 'm-evil-06', 'f-cute-07', 'm-cool-08', 'f-evil-09', 'm-cute-10', 'f-cool-11', 'm-evil-12'];
export const LEN = { sweep: 180, count: 300, drop: 90, rest: 90 };

export function makeFakeTrapdoor({ n = 16, traps = 1, practice = false, endAfter = 0, seed = 7 } = {}) {
  let s = seed >>> 0;
  const rnd = () => { s = (Math.imul(s, 1664525) + 1013904223) >>> 0; return s / 4294967296; };
  const ri = 2.2, ro = 2.2 + 3 + 0.9 * Math.sqrt(Math.max(1, n)), mid = (ri + ro) / 2;
  const ids = Array.from({ length: n }, (_, i) => 101 + i);
  const pl = ids.map((id, i) => {
    const a = TAU * i / n + rnd() * 0.2, r = n > 12 ? (i % 2 ? mid + 1.0 : mid - 0.7) : mid;
    return { id, x: Math.cos(a) * r, z: Math.sin(a) * r, y: 0, vy: 0, yaw: a + Math.PI / 2, s: 0, st: 0, dir: rnd() < 0.5 ? 1 : -1, r, slow: i % 5 === 3, react: 40 + rnd() * 60 };
  });
  const sk = traps === 2 ? 2 : 1, sw = traps === 3 ? 3 * Math.PI / 2 : Math.PI / 2;
  let tick = 0, wave = 0, phase = 'sweep', pt = 0, ang = rnd() * TAU, spin = 5, a0 = 0, stop = 0, finished = false, win = null;
  const events = [];
  const emit = (k, p = -1, v) => events.push(v == null ? { t: tick, k, p } : { t: tick, k, p, v });
  const inSector = (a, c) => { const seg = TAU / sk; const d = Math.abs((((a - c + seg / 2) % seg) + seg) % seg - seg / 2); return d <= sw / 2; };
  const alpha = () => spin / (LEN.count / 60);
  function startWave() { spin = (5 + 0.8 * (wave % 6)) * (wave % 2 ? -1 : 1); phase = 'sweep'; pt = 0; }
  startWave();
  function fa() { const t = pt / 60; return phase === 'drop' ? Math.PI / 2 * Math.min(1, t / 0.25) : phase === 'rest' ? Math.PI / 2 * Math.max(0, 1 - t / 0.7) : 0; }
  function tickOnce() {
    if (finished) return;
    tick++; pt++;
    if (phase === 'sweep') ang = wrap(ang + spin / 60);
    else if (phase === 'count') { const tau = pt / 60; ang = wrap(a0 + Math.sign(spin) * (Math.abs(spin) * tau - 0.5 * Math.abs(alpha()) * tau * tau)); }
    if (pt >= LEN[phase]) {
      if (phase === 'sweep') { phase = 'count'; pt = 0; a0 = ang; const T = LEN.count / 60; stop = wrap(a0 + Math.sign(spin) * (Math.abs(spin) * T - 0.5 * Math.abs(alpha()) * T * T)); emit('count'); emit('brake'); }
      else if (phase === 'count') { phase = 'drop'; pt = 0; emit('freeze'); }
      else if (phase === 'drop') {
        if (endAfter && wave + 1 >= endAfter) { finished = true; win = pl.filter((p) => p.s < 2).map((p) => p.id); emit('end'); return; }
        phase = 'rest'; pt = 0;
      } else { wave++; startWave(); }
    }
    for (const p of pl) {
      if (p.s >= 2) {
        p.st++;
        if (p.s === 2) { p.vy -= 20 / 60; p.y += p.vy / 60; if (p.st >= 60) p.s = 3; }
        if (practice && p.st >= 120) { const a = ang + Math.PI + (rnd() - 0.5); p.x = Math.cos(a) * mid; p.z = Math.sin(a) * mid; p.y = 0; p.vy = 0; p.s = 0; p.st = 0; emit('spawn', p.id); }
        continue;
      }
      const r = Math.hypot(p.x, p.z), a = Math.atan2(p.z, p.x);
      let va = p.dir * 0.25, vr = (p.r - r) * 0.8;
      if (phase === 'count' && pt > p.react && !p.slow) {
        // run to the nearer safe edge of the stop
        if (inSector(a, stop) || inSector(a + 0.25 * p.dir, stop)) { const d = wrap(a - stop); va = (d >= 0 ? 1 : -1) * 4.2 / Math.max(r, 1); }
        else va = 0.05 * p.dir;
      }
      if (phase === 'drop' && fa() > 0.3 && inSector(a, stop)) { p.s = 2; p.st = 0; p.vy = 0; emit('fell', p.id); continue; }
      const na = a + va / 60;
      const nr = Math.min(ro - 0.45, Math.max(ri + 0.45, r + vr / 60));
      const nx = Math.cos(na) * nr, nz = Math.sin(na) * nr;
      const vx = (nx - p.x) * 60, vz = (nz - p.z) * 60;
      p.x = nx; p.z = nz;
      const sp = Math.hypot(vx, vz);
      if (sp > 0.5) p.yaw = Math.atan2(vz, vx);
      p.s = sp > 0.5 ? 1 : 0;
      if (phase === 'sweep' && rnd() < 0.0008) {
        emit('shove', p.id);
        const o = pl.find((q) => q !== p && q.s < 2 && Math.hypot(q.x - p.x, q.z - p.z) < 1.4);
        if (o) emit('shoved', o.id, 4.2);
      }
    }
    while (events.length && events[0].t <= tick - 20) events.shift();
  }
  const ph = () => ['sweep', 'count', 'drop', 'rest'].indexOf(phase);
  function msg(full) {
    const p = [];
    for (const q of pl) p.push(Math.round(q.x * 100), Math.round(q.z * 100), Math.round(q.y * 100), Math.round(wrap(q.yaw) * 1000), q.s);
    let av = 0, aa = 0;
    if (phase === 'sweep') av = spin;
    else if (phase === 'count') { const tau = pt / 60; av = Math.sign(spin) * Math.max(0, Math.abs(spin) - Math.abs(alpha()) * tau); aa = av ? -Math.sign(spin) * Math.abs(alpha()) : 0; }
    const m = {
      t: 'view', k: tick, n: tick, w: wave + 1, ph: ph(), cd: phase === 'count' ? Math.round((LEN.count - pt) / 60 * 100) : 0,
      a: Math.round(((ang % TAU) + TAU) % TAU * 1000), av: Math.round(av * 1000), aa: Math.round(aa * 1000), sk, sw: Math.round(sw * 1000), fa: Math.round(fa() * 1000), p,
    };
    if (events.length) m.ev = events.map((e) => ({ ...e }));
    if (win) m.win = win.slice();
    if (full) Object.assign(m, { ids: ids.slice(), sl: ids.map((_, i) => i), ri, ro: Math.round(ro * 100) / 100, wn: 6, pr: practice ? 1 : 0 });
    return m;
  }
  return {
    ids, ro,
    get phase() { return phase; }, get tick() { return tick; }, get finished() { return finished; },
    full: () => msg(true),
    /** Runs `ticks` sim ticks and returns the message of the newest sample. */
    advance(ticks = 4) { for (let i = 0; i < ticks; i++) tickOnce(); return msg(false); },
    /** Runs until the phase is `want` and `after` ticks into it. */
    seek(want, after = 0) { for (let i = 0; i < 60 * 60 && !(phase === want && pt >= after); i++) tickOnce(); return msg(true); },
  };
}
