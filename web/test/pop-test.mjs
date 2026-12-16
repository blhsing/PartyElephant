// Unit tests for the Jingle Pop phone logic (no browser needed):
//   node web/test/pop-test.mjs [--report]     (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers the view parser, the interpolated rivals with balloons, the radar list, the C# parity of the arena model and kart port
// (against web/test/pop-vectors.json made by tools/pop-phone), the static mesh sizes, and the predictor's miss under simulated latency,
// jitter and loss (direct hotspot and a 120 ms lossy relay), including the snap fallback.
import assert from 'node:assert/strict';
import { PopModel, PopDyn } from '../play/js/popmodel.js';
import { SURF } from '../play/js/rallytrack.js';
import { PopKartSim } from '../play/js/popkart.js';
import { parsePopView, boxDown, PopOthers, makePopPredictor, applyWorld, radarAlive, itemKey, talentKey, TY, slotButtons, popTalent } from '../play/js/popdrive.js';
import { buildArenaGeo } from '../play/js/pop3d.js';
import { popFxEvents, sootBlobs, PopScreenFx } from '../play/js/popfx.js';
import { popOutline, popOutlineSeed, OUTLINE_ZONE_K, zoneContains } from '../play/js/popmodel.js';
import { V, ARENA, F, CAR, modelProbeError, elementProbeError, runScenario, modelOf } from './pop-parity.mjs';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg || ''} ${a} vs ${b} (eps ${eps})`);
const r2 = (v) => Math.round(v * 100) / 100;

console.log('view parsing');
const me0 = { x: 1, y: 0.4, z: -2, h: 0.5, vx: 3, vy: 0, vz: -4, om: 0, gr: 1, dr: 0, bo: 0, sf: 0, s: 0, b: 3, iv: 0, gh: 0, it: [2, 3, 0, -1, 0, 0], zr: 34, zt: 12.5, zw: -1, sk: 0, tg: 4, tal: 2, tc: 0, sh: 0, mi: 0, ho: 0, lv: 0, so: 0, wn: 0, inf: 0, pl: 5, al: 12, left: 150, or: 3, st: 0, gc: 1 };
test('item slots: slot 1 sends C (only with a ready item), slot 2 sends E, a gremlin dashes with either', () => {
  const it = [2, 3, 0, 7, 1, 0];
  assert.deepEqual(slotButtons(true, false, it, false), { item: true, item2: false });
  assert.deepEqual(slotButtons(false, true, it, false), { item: false, item2: true });
  assert.deepEqual(slotButtons(true, true, it, false), { item: true, item2: true });
  assert.deepEqual(slotButtons(true, false, [-1, 0, 0, 7, 1, 0], false), { item: false, item2: false });   // empty slot 1: no fall back to slot 2
  assert.deepEqual(slotButtons(true, false, [2, 1, 30, -1, 0, 0], false), { item: false, item2: false });  // slot 1 still in its roulette
  assert.deepEqual(slotButtons(false, true, null, true), { item: true, item2: false });
  assert.deepEqual(slotButtons(false, false, it, false), { item: false, item2: false });
});
test('talent button: a dial while it recharges, ready when full, hidden without a talent (a gremlin has none)', () => {
  assert.deepEqual(popTalent({ s: 0, tal: 2, tc: 0 }), { id: 2, ready: true, frac: 1 });
  assert.deepEqual(popTalent({ s: 2, tal: 0, tc: 0.03 }), { id: 0, ready: true, frac: 1 });
  const c = popTalent({ s: 0, tal: 2, tc: 30 });                    // recharging: shown, not ready, a quarter of the 40 s done
  assert.equal(c.ready, false); assert.ok(Math.abs(c.frac - 0.25) < 1e-9);
  assert.equal(popTalent({ s: 0, tal: 2, tc: 40 }).frac, 0);
  assert.equal(popTalent({ s: 3, tal: 1, tc: 5 }).ready, false);     // falling: still shown
  assert.equal(popTalent({ s: 7, tal: 2, tc: 0 }), null);           // a gremlin
  assert.equal(popTalent({ s: 5, tal: 2, tc: 0 }), null);           // knocked out
  assert.equal(popTalent({ s: 0, tal: -1, tc: 0 }), null);          // no talent
  assert.equal(popTalent(null), null);
});
test('full view: arena, tl, sd, pc, lists', () => {
  const v = parsePopView({ k: 77, me: me0, near: [{ id: 3, x: 5, y: 0, z: 6, h: 1, sp: 9, s: 0, b: 2, car: 1, iv: 1.2, sh: 0, ho: 0 }], far: [{ id: 9, x: 40, z: 40, b: 1, s: 0 }], pj: [{ ty: 9, o: 3, x: 1, y: 0, z: 1, a: 0.2, x2: 0, z2: 0 }],
    arena: 'snow-globe', tl: 210, sd: 99, pc: 12, bd: [5], br: [2], sg: [4, 5], gs: [0] });
  assert.equal(v.k, 77); assert.equal(v.me.b, 3); assert.deepEqual(v.me.it, [2, 3, 0, -1, 0, 0]); assert.equal(v.me.zt, 12.5); assert.equal(v.me.gc, 1);
  assert.deepEqual(v.full, { arena: 'snow-globe', tl: 210, sd: 99, pc: 12 }); assert.equal(v.near[0].iv, 1.2); assert.equal(v.far[0].b, 1);
  assert.deepEqual(v.br, [2]); assert.deepEqual(v.sg, [4, 5]); assert.deepEqual(v.gs, [0]); assert.equal(v.pj[0].ty, TY.rink);
  assert.ok(boxDown(v.bd, 0) && !boxDown(v.bd, 1) && boxDown(v.bd, 2) && !boxDown(null, 0));
});
test('partial view has no full block; junk is rejected; missing fields default', () => {
  const v = parsePopView({ k: 5, me: { x: 0, y: 0, z: 0 }, near: [], pj: [] });
  assert.equal(v.full, null); assert.equal(v.me.b, 3); assert.equal(v.me.zt, -1); assert.deepEqual(v.me.it, [-1, 0, 0, -1, 0, 0]); assert.equal(v.bd, null);
  assert.equal(parsePopView(null), null); assert.equal(parsePopView({ k: 1 }), null); assert.equal(parsePopView({ k: 1, me: { x: 'a' } }), null);
});
test('names exist for all 16 items and 6 talents', () => {
  for (let i = 0; i < 17; i++) assert.ok(itemKey(i).startsWith('pop.item.')); assert.equal(itemKey(17), ''); assert.equal(itemKey(-1), '');
  assert.equal(itemKey(2), 'pop.item.tripleSnowball'); assert.equal(itemKey(16), 'pop.item.snowball');   // the wire ids of the Core's PopItems
  for (let i = 0; i < 6; i++) assert.ok(talentKey(i).startsWith('pop.talent.'));
});

console.log('item and talent cues on the own screen');
{
  const base = { s: 0, b: 3, sh: 0, mi: 0, ho: 0, lv: 0, so: 0, fx: 0, tc: 0, tal: 4 };
  const ev = (me, prev) => popFxEvents({ ...base, ...me }, { ...base, ...prev });
  test('cues: a balloon lost is a hit; soot, hug and the tow hook start their cues once', () => {
    assert.deepEqual(ev({ b: 2 }, {}), ['hit']);
    assert.deepEqual(ev({ so: 2.9 }, {}), ['soot']);
    assert.deepEqual(ev({ so: 2.5 }, { so: 2.9 }), []);                        // still sooted: no new cue
    assert.deepEqual(ev({ lv: 2 }, {}), ['love']);
    assert.deepEqual(ev({ fx: 4096 }, {}), ['towed']);
    assert.deepEqual(ev({ fx: 4096 }, { fx: 4096 }), []);
    assert.deepEqual(ev({ tc: 40 }, { tc: 0 }), ['talent']);
  });
  test('cues: a shield that vanishes with time left broke (no balloon lost); one that ran out did not', () => {
    assert.deepEqual(ev({ sh: 8 }, {}), ['shieldOn']);
    assert.deepEqual(ev({ sh: 0 }, { sh: 5.2 }), ['shieldBreak']);
    assert.deepEqual(ev({ sh: 0 }, { sh: 0.03 }), []);
    assert.deepEqual(ev({ sh: 0, b: 2 }, { sh: 5 }), ['hit']);                   // a pop took it (no shield break shown on top)
  });
  test('cues: none while out or a gremlin, apart from the hit that put the kart out', () => {
    assert.deepEqual(ev({ s: 7, so: 3, lv: 2 }, { s: 7 }), []);
    assert.deepEqual(ev({ s: 5, b: 0 }, { s: 0, b: 1 }), ['hit']);
    assert.deepEqual(popFxEvents(null, base), []);
  });
  test('cues: the soot smudges are the same every frame of a cloud and stay on the screen', () => {
    const a = sootBlobs(17, 2.1), b = sootBlobs(17, 2.1);
    assert.deepEqual(a, b);
    assert.equal(a.length, 14);
    for (const q of a) { assert.ok(q.x >= 0 && q.x <= 2.1 && q.y >= 0 && q.y <= 1 && q.r > 0, JSON.stringify(q)); }
  });
  test('cues: the soot and the hug last as long as the view says, then fade', () => {
    const fx = new PopScreenFx();
    fx.feed({ ...base, so: 3 }, base, 1000);
    assert.ok(fx.live(1000));
    fx.feed({ ...base, so: 0 }, { ...base, so: 0.02 }, 4100);
    const ctx = { save() {}, restore() {}, createRadialGradient: () => ({ addColorStop() {} }), fillRect() {}, beginPath() {}, arc() {}, fill() {}, set fillStyle(v) {}, set globalAlpha(v) {} };
    for (let i = 0; i < 60; i++) fx.draw(ctx, 800, 400, 4100 + i * 33, 1 / 30);
    assert.ok(!fx.live(6200), 'gone two seconds after');
  });
}

console.log('rivals and the radar');
test('others keep balloons, everyone() merges near and far, knocked-out karts leave the radar', () => {
  const o = new PopOthers();
  const mk = (k, x) => parsePopView({ k, me: me0, near: [{ id: 3, x, y: 0, z: 0, h: 0, sp: 5, s: 0, b: 2, iv: 0.5 }, { id: 4, x: 0, y: 0, z: 9, h: 0, sp: 0, s: 5, b: 0 }], far: k === 1 ? [{ id: 8, x: 60, z: 0, b: 3, s: 0 }, { id: 9, x: 50, z: 0, b: 1, s: 6 }] : null, pj: [] });
  o.feed(mk(1, 0), 0); o.feed(mk(3, 2), 33);
  const s = o.sample(100, 0);
  assert.equal(s.get(3).b, 2); near(s.get(3).iv, 0.5, 1e-9);
  const all = o.everyone();
  assert.deepEqual(all.map((a) => a.id).sort(), [3, 4, 8, 9]);
  assert.deepEqual(all.filter((a) => radarAlive(a.s)).map((a) => a.id).sort(), [3, 8]);
});
test('applyWorld: broken plates, smashed solids, shut gates and the others\' ice rinks reach the sim', () => {
  const m = new PopModel(ARENA, 12), dyn = new PopDyn(m), pr = makePopPredictor(m, dyn);
  const v = parsePopView({ k: 1, me: me0, near: [], pj: [{ ty: 9, o: 4, x: 3, y: 0, z: 3, a: 0 }, { ty: 9, o: 7, x: 9, y: 0, z: 9, a: 0 }, { ty: 1, o: 4, x: 0, y: 0, z: 0, a: 0 }], br: [1], sg: [m.solids.findIndex((s) => s.breakable)], gs: [0] });
  applyWorld(dyn, pr, v, 7);
  assert.ok(dyn.plateBroken[1] && !dyn.plateBroken[2]); assert.ok(dyn.gateShut[0]); assert.ok(dyn.solidGone.some(Boolean));
  assert.equal(pr.kart.rinks.length, 1); assert.equal(pr.kart.rinks[0].owner, 4); assert.equal(pr.shadow.rinks.length, 1);
  const g = m.groundAt(m.elements[1].x, m.elements[1].z, 5, dyn); assert.equal(g.has, true, 'a broken plate is never a hole'); assert.equal(g.surface, SURF.ice, 'a broken plate is cracked ice');
});

console.log('C# parity of the arena model and the kart port');
for (const suite of V.suites) {
  test(`${suite.name}: ground, surface, blocked-below, element and solid probes match`, () => {
    const mp = modelProbeError(suite), ep = elementProbeError(suite);
    assert.equal(mp.bad, 0); assert.ok(mp.dy < 1e-4, 'dy ' + mp.dy); assert.ok(mp.elements && mp.solids && mp.boxes);
    assert.equal(ep.bad, 0);
  });
  test(`${suite.name}: scenarios, mean of means under 0.1 m, no scenario mean over 1.5 m`, () => {
    const model = modelOf(suite); let sum = 0, worst = 0, name = '';
    for (const sc of suite.scenarios) { const r = runScenario(suite, sc, model); sum += r.mean; if (r.mean > worst) { worst = r.mean; name = r.name; } }
    console.log(`        ${suite.scenarios.length} scenarios, mean of means ${(sum / suite.scenarios.length).toFixed(3)} m, worst ${worst.toFixed(2)} m (${name})`);
    assert.ok(sum / suite.scenarios.length < 0.1); assert.ok(worst < 1.5, name + ' ' + worst);
  });
}

console.log('static mesh');
for (const pc of [1, 12, 36]) {
  test(`${pc} players: the arena builds and stays light (vertices, triangles)`, () => {
    const g = buildArenaGeo(new PopModel(ARENA, pc), 1), verts = g.main.count + g.props.count, tris = (g.main.idx.length + g.props.idx.length) / 3;
    console.log(`        ${verts} vertices, ${tris} triangles (main ${g.main.count}, props ${g.props.count})`);
    assert.ok(verts > 500 && verts < 60000); assert.ok(g.main.idx.every((i) => i < g.main.count));
  });
}
for (const pc of [9, 12, 21, 36]) {
  test(`${pc} players: nothing reaches into the train's swept envelope (props, landmarks, floors; the railway lies below it)`, () => {
    const m = new PopModel(ARENA, pc), train = m.elements.find((e) => e.data.kind === 'train');
    assert.ok(train, 'the train runs from 9 players');
    const v = train.data.values, R = v.radius ?? 58, len = v.carLength ?? 7;
    // the car's half width, its overhang on the curve, a clearance margin (PopTrainClearance.cs); from above the rails to above the roof
    const hw = ((v.width ?? 5) - 0.8) / 2 + (len / 2) ** 2 / (2 * R) + 0.75, y0 = 0.6, y1 = 6;
    const g = buildArenaGeo(m, 1), hits = [];
    for (const [name, geo] of [['main', g.main], ['props', g.props]]) {
      for (let i = 0; i < geo.pos.length; i += 3) {
        const x = geo.pos[i], y = geo.pos[i + 1], z = geo.pos[i + 2];
        if (y > y0 && y < y1 && Math.abs(Math.hypot(x, z) - R) < hw) hits.push(`${name} (${x.toFixed(1)}, ${y.toFixed(1)}, ${z.toFixed(1)})`);
      }
    }
    assert.equal(hits.length, 0, `${hits.length} vertices inside r ${R} +- ${hw.toFixed(2)}, e.g. ${hits.slice(0, 6).join(', ')}`);
  });
}

console.log('prediction under latency');
const SUITE = V.suites.find((s) => s.name === 'p12'), MODEL = modelOf(SUITE);
/** Phone predictor vs the server's truth kart (fed the same inputs `up` ticks late); the view goes out every `every` ticks, arrives `down` (+ jitter) ticks later, a share is lost. */
export function simulate(scName, { up, down, every = 2, jitter = 0, loss = 0, seed = 1, glitch = null }) {
  const sc = SUITE.scenarios.find((s) => s.name === scName);
  const row0 = Object.fromEntries(F.map((k, i) => [k, sc.rows[0][i]])), ci = CAR.indexOf(sc.car);
  const inputs = []; for (const [n, st, b] of sc.runs) for (let i = 0; i < n; i++) inputs.push([st, b & 1, b & 2, b & 4]);
  const dynS = new PopDyn(MODEL), dynP = new PopDyn(MODEL);
  const server = new PopKartSim(MODEL, dynS, ci); server.load({ ...row0, car: ci, s: 0 }); server.clock = sc.clock0;
  const pred = makePopPredictor(MODEL, dynP);
  pred.rttMs = (up + down) * (1000 / 60);
  pred.onServer({ ...row0, car: ci, s: 0 }, sc.clock0, 0);
  pred.kart.clock = pred.shadow.clock = sc.clock0;
  let rnd = seed; const rand = () => (rnd = (rnd * 1664525 + 1013904223) >>> 0) / 4294967296;
  const inflight = [], errs = [], srvAt = [], predAt = []; let lastK = -1;
  for (let t = 0; t < inputs.length; t++) {
    const now = (t + 1) * (1000 / 60), inp = inputs[t];
    server.tick(...inputs[Math.max(0, t - up)]);
    if (t % every === 0 && rand() >= loss) {
      const v = server.view();
      const me = { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, st: v.st, b: 3, iv: 0, gh: 0, sk: 0, sh: 0, gc: server.giftCount, car: ci };
      if (glitch && t === glitch.at) { me.x += glitch.dx; me.z += glitch.dz; }
      inflight.push({ k: sc.clock0 + t + 1, at: t + down + Math.floor(rand() * (jitter + 1)), me });
    }
    pred.advance(now, () => ({ steer: inp[0], accel: inp[1], brake: inp[2], item: inp[3] }));
    inflight.sort((a, b) => a.at - b.at || a.k - b.k);
    while (inflight.length && inflight[0].at <= t) { const pk = inflight.shift(); if (pk.k <= lastK) continue; lastK = pk.k; pred.onServer(pk.me, pk.k, now); }
    srvAt.push([server.x, server.z]); predAt.push([pred.kart.x, pred.kart.z]);
  }
  for (let t = 0; t < predAt.length; t++) { const s = srvAt[Math.min(t + up, srvAt.length - 1)]; errs.push(Math.hypot(predAt[t][0] - s[0], predAt[t][1] - s[1])); }
  errs.sort((a, b) => a - b);
  return { mean: errs.reduce((a, b) => a + b, 0) / errs.length, p95: errs[Math.floor(errs.length * 0.95)], max: errs[errs.length - 1], miss: pred.errorStats(), n: errs.length, pred };
}
const net = { 'direct hotspot (rtt 24 ms)': { up: 1, down: 1 }, 'relay (rtt 120 ms, jitter, 5% loss)': { up: 4, down: 3, jitter: 3, loss: 0.05 } };
const report = [], means = {};
for (const [label, cfg] of Object.entries(net)) {
  for (const sc of ['steer_left', 'drift_left', 'ramp_slopeHillWest', 'zone_iceE_Ice', 'el_rotatingDisc_0']) {
    const r = simulate(sc, { every: 2, ...cfg });
    report.push([label, sc, r]); (means[label] ||= []).push(r.mean);
    test(`${label} ${sc}: shown vs server truth mean ${r.mean.toFixed(3)} p95 ${r.p95.toFixed(3)} max ${r.max.toFixed(3)} m, snaps ${r.miss.snaps}`, () => {
      assert.ok(r.p95 < 1.5, 'p95 ' + r.p95); assert.ok(r.max < 4.5, 'max ' + r.max);
    });
  }
}
for (const [label, a] of Object.entries(means)) console.log(`  mean error over the scenarios, ${label}: ${(a.reduce((x, y) => x + y, 0) / a.length).toFixed(3)} m`);
test('snap fallback: a 20 m miss snaps to the server and the kart then stays with it', () => {
  const r = simulate('steer_left', { up: 1, down: 1, glitch: { at: 100, dx: 20, dz: 0 } });
  assert.ok(r.miss.snaps >= 1, 'snaps ' + r.miss.snaps);
  const k = r.pred.kart; assert.ok(Number.isFinite(k.x) && Number.isFinite(k.z));
});
test('a kart the server owns (carried back, knocked out) is loaded as is; a gremlin is predicted', () => {
  const dyn = new PopDyn(MODEL), pr = makePopPredictor(MODEL, dyn);
  pr.onServer({ ...me0, s: 4, x: 5, z: 5 }, 10, 0); assert.ok(pr.serverOwned);
  pr.onServer({ ...me0, s: 0, x: 5, z: 5 }, 12, 20); assert.ok(!pr.serverOwned);
  pr.onServer({ ...me0, s: 5, x: 5, z: 5 }, 13, 30); assert.ok(pr.serverOwned);
  pr.onServer({ ...me0, s: 7, x: 5, z: 5 }, 14, 40); assert.ok(!pr.serverOwned); assert.equal(pr.kart.state, 'gremlin');
  pr.onServer({ ...me0, s: 5, x: 5, z: 5 }, 16, 60); assert.ok(pr.serverOwned);
});
test('the natural ice outline matches the C# PopOutline (golden values of PopOutlineTests) and stays within 9 % of the disc', () => {
  const s = popOutlineSeed(21, 0); near(s, 4.133, 1e-9);
  near(popOutline(s, 0), 0.949113, 1e-5); near(popOutline(s, 1), 1.033572, 1e-5); near(popOutline(s, 2.5), 0.953183, 1e-5); near(popOutline(s, 4), 1.020827, 1e-5);
  near(popOutline(7.3, 1), 0.986636, 1e-5); near(popOutline(3.1, 5), 0.964624, 1e-5);
  for (let i = 0; i < 360; i++) assert.ok(Math.abs(popOutline(s, i * Math.PI / 180) - 1) <= 0.09);
  // the ice zones are lobed in the sim (PopOutline.ZoneContains): a lobe and a bay of iceE
  near(popOutline(s, 73 * Math.PI / 180, OUTLINE_ZONE_K), 1.145736, 1e-5); near(popOutline(s, 156 * Math.PI / 180, OUTLINE_ZONE_K), 0.820436, 1e-5);
  const iceE = MODEL.zones.find((z) => z.id === 'iceE'), at = (deg, d) => [iceE.x + Math.sin(deg * Math.PI / 180) * d, iceE.z - Math.cos(deg * Math.PI / 180) * d];
  assert.ok(zoneContains(iceE, ...at(73, iceE.r * 1.1)) && !zoneContains(iceE, ...at(156, iceE.r * 0.9)));
});
if (process.argv.includes('--report')) for (const [l, s, r] of report) console.log(JSON.stringify({ net: l, scenario: s, shownVsServer: { mean: +r.mean.toFixed(3), p95: +r.p95.toFixed(3), max: +r.max.toFixed(3) }, replayMiss: r.miss }));

// ---- the latex balloons on Standard and High (popballoons.js): the TV's mesh (PopBalloonMeshes.Balloon) and size
const { balloonProfile, latheMesh, BALLOON_SCALE, BALLOON_STRING, FAR } = await import('../play/js/popballoons.js');
const { readFileSync } = await import('node:fs');
test('balloons: the TV profile (knot at the origin, 1.0 wide, about 1.4 tall), a smooth closed lathe, the TV size and string', () => {
  const p = balloonProfile(14);
  assert.equal(p[0][0], 0); assert.ok(Math.abs(p[0][1] + 0.02) < 1e-9, 'the knot tip just under the origin');
  for (let i = 1; i < p.length; i++) assert.ok(p[i][1] > p[i - 1][1], 'rising profile');
  const w = Math.max(...p.map((q) => q[0])) * 2, h = p[p.length - 1][1] - p[0][1];
  assert.ok(w > 0.95 && w < 1.05, 'width ' + w); assert.ok(h > 1.35 && h < 1.45, 'height ' + h);
  assert.equal(p[p.length - 1][0], 0, 'closed at the top');
  const m = latheMesh(p, 16);
  assert.equal(m.pos.length, p.length * 17 * 3); assert.equal(m.idx.length, (p.length - 1) * 16 * 6);
  for (let i = 0; i < m.nrm.length; i += 3) assert.ok(Math.abs(Math.hypot(m.nrm[i], m.nrm[i + 1], m.nrm[i + 2]) - 1) < 1e-6, 'unit normals');
  const tv = readFileSync(new URL('../../game/src/Minigames/Pop/PopKartRig.cs', import.meta.url), 'utf8');
  assert.ok(tv.includes('BalloonScale = ' + BALLOON_SCALE + 'f, BalloonString = ' + BALLOON_STRING + 'f'), 'the TV rig size');
  assert.ok(FAR >= 40 && FAR <= 90);
  assert.ok(latheMesh(balloonProfile(6), 8).idx.length < m.idx.length / 3, 'the far mesh is much lighter');
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
