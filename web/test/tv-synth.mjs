// Synthetic `tv` frames for the browser TV view (web/play/js/tv/): a session of up to 36 players (mixed Chinese and English names, hard ones
// such as WilliamWWW and 歐陽子晴, Easy bots, three-digit totals) and the spectator views of every game, as the online service would send them
// (docs/ONLINE_CONTRACT.md, web/play/js/tv/feed.js). Used by web/test/tv-test.mjs (node) and web/test/tv-view.html (the screenshot harness).
//   synthSession({ phase, game, round, rounds, n, ... }) -> SessionView      synthRally(model, t, n, opts) / synthPop(model, t, n) / synthSizzle(t, n) /
//   synthGlide(t, n) / synthTrapdoor(t, n) / synthBumper(t, n) -> the game's spectator view at t seconds (tick = t * 60)

export const NAMES = ['王小明', 'WilliamWWW', 'Alexandra', 'Christopher', '歐陽子晴', '陳怡君', 'Pixel', '林家豪', 'Core', '張雅婷', 'Gizmo', 'Ben', '黃志偉', 'Magnet', '李佳穎', 'Neon',
  'Cody', '吳俊傑', 'Batty', '劉淑芬', 'Cubix', '蔡明哲', 'Tin Can', '鄭宇翔', 'Bearing', '許雅雯', 'Signal', '周冠宇', 'Rivet', '葉佩珊', 'Probe', '曾柏翰', 'Solder', '謝欣怡', 'Turbo', '郭建宏'];
const AV = ['f-cute', 'm-cool', 'f-evil', 'm-cute', 'f-cool', 'm-evil'];
export const avatarFor = (i) => AV[i % 6] + '-' + String((Math.floor(i / 6) % 12) + 1).padStart(2, '0');
export const GAME_INFO = {
  rally: { id: 'rally', nameZh: '叮噹飆車', nameEn: 'Jingle Rally' }, pop: { id: 'pop', nameZh: '叮噹爆爆樂', nameEn: 'Jingle Pop' }, sizzle: { id: 'sizzle', nameZh: '滋滋骰子牛', nameEn: 'Sizzle Cube' },
  glide: { id: 'glide', nameZh: '滑翔學園', nameEn: 'Glide Academy' }, trapdoor: { id: 'trapdoor', nameZh: '陷阱轉轉樂', nameEn: 'Trapdoor Twirl' }, bumper: { id: 'bumper', nameZh: '碰碰大亂鬥', nameEn: 'Bumper Bash' },
};
export const ORDER = ['rally', 'sizzle', 'pop', 'glide', 'trapdoor', 'bumper'];
const CARS = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking'];
const TALENTS = ['sugarRush', 'groupHug', 'iceRink', 'towHook', 'sootCloud', 'switcheroo'];

/** A deterministic score table: totals over `round` rounds (some three digits), last round's points. */
function scores(n, round) {
  const out = [];
  for (let i = 0; i < n; i++) {
    const rp = [];
    for (let r = 0; r < round; r++) rp.push(Math.max(0, Math.round(29 - ((i * 7 + r * 11) % n) * (29 / Math.max(1, n - 1)) + ((i + r) % 3))));
    out.push(rp);
  }
  return out;
}

export function synthSession(o = {}) {
  const n = o.n ?? 36, round = o.round ?? 2, rounds = o.rounds ?? 6, phase = o.phase || 'playing', game = o.game || ORDER[(round - 1) % ORDER.length];
  const bots = o.bots ?? Math.min(3, Math.max(0, n - 1));
  const sc = scores(n, Math.max(1, round));
  const players = Array.from({ length: n }, (_, i) => {
    const rp = sc[i].map((v) => (v + (i < 3 ? 90 : 0)) / (round > 0 ? 1 : 1));
    const total = rp.reduce((a, b) => a + b, 0) + (i < 4 ? 60 : 0);
    return {
      id: 100 + i, name: NAMES[i % NAMES.length] + (i >= NAMES.length ? String(i) : ''), avatarId: avatarFor(i), points: total, rank: 0, connected: true, ready: o.ready ? (i % 3 !== 1) : false,
      left: false, late: false, isBot: i >= n - bots, hidden: false, kicked: false, playing: true, squaredPoints: 0, joinSeq: i, slot: i, roundPoints: rp, lang: 'en',
      paint: o.picked === false ? null : (i * 5) % 36, talent: o.picked === false || i % 7 === 6 ? null : TALENTS[i % 6], car: CARS[i % 6],
    };
  });
  players.slice().sort((a, b) => b.points - a.points || a.joinSeq - b.joinSeq).forEach((p, i) => { p.rank = i + 1; });
  const res = phase === 'roundResults' ? { round, minigameId: game, placements: players.map((p, i) => ({ playerId: p.id, place: 0, points: sc[i][round - 1] })).sort((a, b) => b.points - a.points).map((x, i) => ({ ...x, place: i + 1 })) } : null;
  return {
    version: 1, gameId: 'online', phase, paused: false, pauseReasons: [], round, rounds, roundsPlayed: phase === 'lobby' ? 0 : round - 1, minigameOrder: ORDER.slice(0, rounds),
    minigame: phase === 'lobby' ? null : GAME_INFO[game], rulesKey: null, phaseEndsIn: o.left ?? (phase === 'countdown' ? 3 : phase === 'pick' ? 18 : phase === 'practice' ? 42 : phase === 'roundResults' ? 10 : phase === 'podium' ? 20 : null),
    lastRound: round >= rounds, playSeconds: 0, players, lastResults: res, settings: { minigames: ORDER.slice(), rallyLaps: 3 }, takenAvatars: [], demo: false,
  };
}

// ------------------------------------------------------------------ Rally: every kart round the road (phone view shape without `me`)
export function synthRally(model, t, n = 12, o = {}) {
  const L = model.length, laps = o.laps ?? 3;
  const karts = [];
  for (let i = 0; i < n; i++) {
    const v = 24 - (i % 12) * 0.55 + Math.sin(t * 0.3 + i) * 1.2;          // m/s: the field strings out
    const s0 = -i * 3.2 - Math.floor(i / 3) * 1.5;
    const dist = Math.max(0, s0 + v * t + (o.offset ?? 0));
    const lat = ((i % 3) - 1) * 0.42 * Math.cos(t * 0.4 + i);
    const p = model.positionAt(model.startS + dist, lat * model.positionAt(model.startS + dist, 0).half);
    const ahead = model.positionAt(model.startS + dist + 1.5, lat * 0.5);
    karts.push({ id: 100 + i, x: +p.x.toFixed(2), y: +(p.y + 0.02).toFixed(2), z: +p.z.toFixed(2), h: +Math.atan2(ahead.x - p.x, -(ahead.z - p.z)).toFixed(3), sp: +v.toFixed(2), s: 0, car: i % 6, gh: 0, dist, lp: Math.min(laps, 1 + Math.floor(dist / L)) });
  }
  const order = karts.slice().sort((a, b) => b.dist - a.dist);
  order.forEach((k, i) => { k.pl = i + 1; });
  const k = Math.round(t * 60);
  const ev = [];
  if (o.events !== false) {
    const sec = Math.floor(t);
    if (sec % 4 === 1) ev.push({ t: sec * 60 + 2, k: 'overtake', p: order[0].id, v: 1 });
    if (sec % 5 === 2) ev.push({ t: sec * 60 + 5, k: 'jump', p: order[2].id, v: 1.6 });
    if (sec % 6 === 3) ev.push({ t: sec * 60 + 7, k: 'crash', p: order[4].id, v: 11 });
  }
  return { k, near: karts.map(({ dist, ...x }) => x), trk: o.track || 'toyland-circuit', laps, night: false, mir: false, ev, ...(o.extra || {}) };
}

// ------------------------------------------------------------------ Pop: karts circling the arena, balloons lost over time
export function synthPop(model, t, n = 12, o = {}) {
  const R = (model && model.radius) || 60;
  const karts = [];
  for (let i = 0; i < n; i++) {
    const r = R * (0.25 + (i % 5) * 0.1), w = (i % 2 ? 1 : -1) * (0.18 + (i % 4) * 0.03), a = i * 2.4 + t * w;
    const x = Math.cos(a) * r, z = Math.sin(a) * r;
    const g = model && model.groundAt ? model.groundAt(x, z, 40, o.dyn || null) : { has: false };
    const out = i >= n - Math.floor(t / 8) - 1 && i > 2 && t > 4;
    const b = out ? 0 : Math.max(1, 3 - Math.floor((t + i * 3) / 14) % 3);
    karts.push({ id: 100 + i, x: +x.toFixed(2), y: +((g.has ? g.y : 0)).toFixed(2), z: +z.toFixed(2), h: +(Math.atan2(-Math.sin(a) * w, Math.cos(a) * w) + Math.PI / 2 * 0).toFixed(3), sp: 14, s: out ? 5 : 0, b, car: i % 6, gh: 0, iv: 0, sh: 0, ho: 0, fx: 0 });
  }
  // heading along the circle's tangent (0 = north = -z, clockwise): direction (sin h, -cos h) = sign(w) (-sin a, cos a)
  for (let i = 0; i < n; i++) { const w = i % 2 ? 1 : -1, a = i * 2.4 + t * w * (0.18 + (i % 4) * 0.03); karts[i].h = +Math.atan2(-Math.sin(a) * w, -Math.cos(a) * w).toFixed(3); }
  const alive = karts.filter((k) => k.s < 5).sort((a, b) => b.b - a.b || a.id - b.id), dead = karts.filter((k) => k.s >= 5);
  [...alive, ...dead].forEach((k, i) => { k.pl = i + 1; });
  const k = Math.round(t * 60), ev = [];
  const sec = Math.floor(t);
  if (sec % 3 === 1) ev.push({ t: sec * 60 + 3, k: 'pop', p: alive[Math.min(alive.length - 1, 3)].id, q: alive[0].id });
  return { k, near: karts, arena: 'snow-globe', pc: n, tl: 210, zr: t > 20 ? R * (1 - Math.min(0.5, (t - 20) / 120)) : 0, left: Math.max(0, 180 - t), al: alive.length, pj: [], ev };
}

// ------------------------------------------------------------------ Sizzle: SizzleFrame (pans)
export function synthSizzle(t, n = 12) {
  const pn = [];
  for (let i = 0; i < n; i++) {
    const speed = 0.08 + (i % 7) * 0.012, nd = Math.min(6, Math.floor(t * speed));
    const done = nd >= 6, tossing = !done && (t * 1.7 + i) % 5 < 0.6;
    const lost = !done && i % 9 === 4 && (t % 12) > 9;
    const s = done ? 4 : lost ? 3 : tossing ? 2 : ((t * speed) % 1) > 0.85 ? 1 : 0;
    const c = [0, 1, 2, 3, 4, 5].map((f) => (f < nd ? 100 + (f % 2) * 20 : f === nd ? Math.round(((t * speed) % 1) * 100) : 0));
    const ang = tossing ? ((t * 7) % (Math.PI * 2)) : 0;
    pn.push({ id: 100 + i, sl: i, s, f: 3, q: [Math.round(Math.sin(ang / 2) * 1000), 0, 0, Math.round(Math.cos(ang / 2) * 1000)], p: [0, tossing ? 150 + Math.round(Math.sin(((t * 1.7 + i) % 5) / 0.6 * Math.PI) * 220) : 150, 0],
      pa: [Math.round(Math.sin(t + i) * 60), Math.round(Math.cos(t * 0.7 + i) * 50), 0, 0, 0], c, nd, oi: tossing ? 0.6 : 0.1, fp: done ? 1 + (i % 4) : 0, ft: done ? 30 + i : 0 });
  }
  return { t: Math.round(t * 60), tm: t, cap: 180, geo: [0.30, 0.44, 0.10, 65, 0.6158, 0.24], pn, ev: [] };
}

export function synthGlide(t, n = 12) {
  return { t: Math.round(t * 60), tm: t, r: 6, v: 9, dz: t * 9, g: Array.from({ length: n }, (_, i) => { const l = Math.max(0, 3 - Math.floor((t + i * 4) / 20)); return { id: 100 + i, x: 0, y: 0, z: 0, rl: 0, pt: 0, l, s: l === 0 ? 3 : 0 }; }), sw: [], ev: [] };
}
export function synthTrapdoor(t, n = 12) {
  return { t: Math.round(t * 60), ri: 2, ro: 9, w: 1 + Math.floor(t / 10), wn: 6, ph: 'sweep', cd: 0, a: t, av: 5, aa: 0, k: 1, sw: Math.PI / 2, do: 0, fa: 0, pl: Array.from({ length: n }, (_, i) => ({ id: 100 + i, x: 3, y: 0, z: 0, r: 0, s: i % 4 === 3 && t > 10 ? 3 : 0 })), ev: [] };
}
export function synthBumper(t, n = 12) {
  return { t: Math.round(t * 60), r: 8, tm: t, b: Array.from({ length: n }, (_, i) => ({ id: 100 + i, x: 0, y: 0, z: 0, vx: 0, vz: 0, s: i % 3 === 2 && t > 8 ? 3 : 0, d: 1, c: 0, wx: 0, wy: 0, wz: 0 })), ev: [] };
}
