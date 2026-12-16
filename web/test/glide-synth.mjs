// Synthetic Glide Academy phone views (GlidePhoneView, docs/PROTOCOL.md "Phone views") for the node test (glide-view-test.mjs) and the
// browser harness (glide-view.html): a flock of n gliders weaving in the tunnel, swarms of every kind spawning every ~1.6 s at 80 m and
// flying in at the forward speed (a wall with gaps, a scatter of baubles, a giant ornament, a windmill wall that turns, a giant that
// weaves), lives lost now and then, events. Pure function of the tick, so a test can ask for any sample.
//   const sy = glideSynth({ n: 12, me: 1 });  sy.view(tick, full) -> the message body as the server sends it ({ t:'view', k, ... })
const AV = []; for (const s of ['f', 'm']) for (const st of ['cute', 'cool', 'evil']) for (let i = 1; i <= 12; i++) AV.push(`${s}-${st}-${String(i).padStart(2, '0')}`);
const NAMES = ['Ann', 'Bob', 'Chen', 'Dana', 'Eli', '小美', 'Fay', 'Gus', '阿明', 'Hal', 'Ivy', 'Jo', 'Kai', 'Lin', 'Mo', 'Ned', 'Oli', 'Pat', 'Quin', 'Rae', 'Sam', 'Tia', 'Uma', 'Vic', 'Wen', 'Xu', 'Yan', 'Zoe', '大雄', 'Abe', 'Bea', 'Cy', 'Dot', 'Ed', 'Flo', 'Gil'];
const cm = (v) => Math.round(v * 100);
const SPAWN_Z = 80, EVERY = 96;   // a swarm every 1.6 s

export function glideSynth(opts = {}) {
  const n = opts.n ?? 12, me = opts.me ?? 0, R0 = 4 + 0.9 * Math.sqrt(Math.max(1, n));
  const ids = Array.from({ length: n }, (_, i) => 100 + i * 3);
  const golden = Math.PI * (3 - Math.sqrt(5));
  const radius = (tick) => 2.2 + (R0 - 2.2) * Math.exp(-(tick / 60) / 90);
  const speed = (tick) => 16 + 0.25 * (tick / 60);
  const dist = (tick) => { const s = tick / 60; return 16 * s + 0.125 * s * s; };
  /** Glider i at a tick: a slow weave around its home spot; lives drop every ~9 s for a few, one is out after 20 s. */
  function glider(i, tick) {
    const s = tick / 60, R = radius(tick);
    const home = n === 1 ? 0 : Math.sqrt((i + 0.5) / n) * R * 0.62;
    const a = i * golden + 0.25 * Math.sin(s * 0.7 + i);
    const x = Math.cos(a) * home + 0.6 * Math.sin(s * 1.3 + i * 2.1), y = Math.sin(a) * home + 0.4 * Math.cos(s * 1.1 + i);
    const vx = 0.6 * 1.3 * Math.cos(s * 1.3 + i * 2.1), vy = -0.4 * 1.1 * Math.sin(s * 1.1 + i);
    const hits = i % 4 === 1 ? Math.min(3, Math.floor(s / 9)) : 0;
    const out = i === n - 1 && s > 20;
    const blink = i % 4 === 1 && s > 9 && (s % 9) < 1.5;
    const state = out ? (s < 21 ? 2 : 3) : hits >= 3 ? 3 : blink ? 1 : 0;
    const fall = state === 2 ? (s - 20) : 0;
    return [ids[i], cm(x), cm(y - fall * fall * 6), cm(-fall * 8), cm(Math.max(-1, Math.min(1, vx / 7)) * 0.7), cm(Math.max(-1, Math.min(1, vy / 7)) * 0.5), out ? 0 : 3 - hits, state];
  }
  /** Swarm number j (spawned at tick j*EVERY + 30): kind and elements by j % 5. */
  function swarm(j, tick) {
    const spawn = j * EVERY + 30, age = tick - spawn;
    if (age < 0) return null;
    const v = speed(spawn), z = SPAWN_Z - age / 60 * v;
    if (z < -6) return null;
    const ta = Math.ceil(SPAWN_Z / (v / 60)) / 60, R = radius(tick), ag = age / 60;
    const kind = j % 5;
    const sw = { id: j + 1, z: cm(z), ag: cm(ag), ta: cm(ta), g: [], b: [] };
    if (kind === 0 || kind === 3) {
      sw.k = 0;
      const gaps = [[R * 0.35, R * 0.2, 1.6], [-R * 0.4, -R * 0.25, 1.4], [0.1, R * 0.5, 1.2]];
      if (kind === 3) {   // windmill: the gaps turn about the centre
        sw.m = [{ p: 'windmill', ph: 0.3, w: 0.6, a: 0, b: 0, d: 0, cx: 0, cy: 0 }];
        sw.g0 = gaps.flatMap((g) => g.map(cm));
        const th = 0.6 * ag + 0.3;
        sw.g = gaps.flatMap(([x, y, r]) => { const c = Math.cos(th), s = Math.sin(th); let px = x * c - y * s, py = x * s + y * c; const l = Math.hypot(px, py), lim = Math.max(0, R - 0.6 * r); if (l > lim) { px *= lim / l; py *= lim / l; } return [cm(px), cm(py), cm(r)]; });
      } else sw.g = gaps.flatMap((g) => g.map(cm));
    } else if (kind === 1) {
      sw.k = 1;
      for (let k = 0; k < 14; k++) { const a = k * 2.4 + j, d = R * Math.sqrt(((k * 7 + j) % 14 + 0.5) / 14) * 0.95; sw.b.push(cm(Math.cos(a) * d), cm(Math.sin(a) * d), cm(0.6 + ((k * 13) % 5) * 0.08)); }
    } else {
      sw.k = 2;
      const gr = R * 0.5;
      if (kind === 4) {   // a weaving giant
        sw.m = [{ p: 'weave', ph: 0, w: 0.9, a: R * 0.3, b: R * 0.25, d: 0, cx: 0, cy: 0 }];
        sw.b0 = [cm(R * 0.2), cm(-R * 0.1), cm(gr)];
        const th = 0.9 * ag;
        let gx = R * 0.2 + R * 0.3 * Math.sin(th), gy = -R * 0.1 + R * 0.25 * Math.sin(0.7 * th + 1);
        const l = Math.hypot(gx, gy); if (l > R) { gx *= R / l; gy *= R / l; }
        sw.b.push(cm(gx), cm(gy), cm(gr));
        for (let k = 0; k < 5; k++) { const a = k * 1.3, d = R * 0.8; sw.b.push(cm(Math.cos(a) * d), cm(Math.sin(a) * d), cm(0.7)); sw.b0.push(cm(Math.cos(a) * d), cm(Math.sin(a) * d), cm(0.7)); }
      } else {
        sw.b.push(cm(-R * 0.25), cm(R * 0.15), cm(gr));
        for (let k = 0; k < 6; k++) { const a = k * 1.1 + 2, d = R * 0.85; sw.b.push(cm(Math.cos(a) * d), cm(Math.sin(a) * d), cm(0.75)); }
      }
    }
    return sw;
  }
  function view(tick, full = false, spectator = false) {
    const g = [];
    for (let i = 0; i < n; i++) g.push(...glider(i, tick));
    const sw = [];
    for (let j = Math.max(0, Math.floor((tick - 30) / EVERY) - 6); j <= Math.floor((tick - 30) / EVERY); j++) { const s = swarm(j, tick); if (s) sw.push(s); }
    let cx = 0, cy = 0, al = 0;
    for (let i = 0; i < n; i++) if (g[i * 8 + 7] <= 1) { cx += g[i * 8 + 1]; cy += g[i * 8 + 2]; al++; }
    if (al) { cx /= al; cy /= al; }
    const ev = [];
    for (let i = 0; i < n; i++) {
      // hits every 9 s for every fourth glider; the last one goes out at 20 s
      for (let s = 9; s <= 27; s += 9) { const at = s * 60; if (i % 4 === 1 && tick >= at && tick < at + 20) ev.push({ t: at, k: 'hit', p: ids[i] }); }
      if (i === n - 1 && tick >= 1200 && tick < 1220) ev.push({ t: 1200, k: 'out', p: ids[i] });
    }
    for (let j = 0; j * EVERY + 30 <= tick; j++) { const at = j * EVERY + 30; if (tick - at < 20) ev.push({ t: at, k: 'swarm', p: -1 }); }
    const m = { t: 'view', k: tick, me: spectator ? -1 : ids[me], r: cm(radius(tick)), v: cm(speed(tick)), dz: cm(dist(tick)), g, sw, cam: [Math.round(cx), Math.round(cy), cm(Math.min(radius(tick) + 0.6, 1.6 + radius(tick) * 0.6))], al };
    m.tk = tick;   // the sample tick (not 't': that is the message type)
    if (ev.length) m.ev = ev;
    if (full) { m.ro = ids.map((id, i) => ({ id, sl: i, n: NAMES[i % NAMES.length], a: AV[(i * 7 + 3) % AV.length], b: i > 0 })); m.r0 = cm(R0); }
    return m;
  }
  return { n, ids, me: ids[me], view, radius, speed };
}
