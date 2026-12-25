// The phone's prediction through a fall (rallydrive.js Predictor), at an online round trip (~80 ms) with relay freezes (no views for up to
// 0.86 s). The user, live online: "my kart just fell off a gap after a cliff and it started drive underground and then pushed in the mid-air
// face down unable to move". The shown kart must follow the server's fall and carry promptly, never hang in the air while views are held up,
// and never stay unable to move: also when the port fell where the server's kart did not (it came down on the lip a hair away).
//   node web/test/rally-fall-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
import assert from 'node:assert/strict';
import { KartSim, HZ } from '../play/js/rallykart.js';
import { Predictor } from '../play/js/rallydrive.js';
import { Obstacles } from '../play/js/rallytrack.js';
import { modelOf } from './parity.mjs';
import fs from 'node:fs';

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + (e.stack || e.message)); } };
const SANTA = JSON.parse(fs.readFileSync(new URL('./rally-vectors.json', import.meta.url), 'utf8')).suites.find((s) => s.name === 'santa-workshop-run');
const model = modelOf(SANTA);
model.obstacles = new Obstacles([]);      // the kart runs hands off the wheel: no tree beside the road in its way
const DT = 1000 / HZ, UP = 3, DOWN = 2;
const r2 = (v) => Math.round(v * 100) / 100;
const viewOf = (k) => { const v = k.view(); return { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: v.h, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: v.bo, sf: v.sf, s: v.s, rt: v.rt, car: 0 }; };

/** A straight run on the main loop: the "server" is a kart port on the same inputs `UP` ticks late; its views reach the phone `DOWN` ticks
 *  later, except while `frozen(t)` (held up, then all at once). `script(t, server)` may replace the view (the server's fall and carry). */
function run(ticks, { frozen = () => false, script = null, onTick = null }) {
  const p0 = model.positionAt(model.startS + SANTA.straightRel, 0);
  const start = { x: p0.x, y: p0.y, z: p0.z, h: Math.atan2(p0.tx, -p0.tz), vx: p0.tx * 18, vy: 0, vz: p0.tz * 18, om: 0, gr: 1, s: 0, car: 0 };
  const server = new KartSim(model, 0); server.load(start);
  const pred = new Predictor(model); pred.rttMs = (UP + DOWN) * DT; pred.onServer(start, 0, 0);
  const held = [], out = [];
  for (let t = 0; t < ticks; t++) {
    const now = (t + 1) * DT;
    server.tick(0, true, false);
    const me = script ? script(t, server) : viewOf(server);
    held.push({ k: t + 1, at: t + DOWN, me });
    pred.advance(now, () => ({ steer: 0, accel: true, brake: false }));
    if (!frozen(t)) while (held.length && held[0].at <= t) { const v = held.shift(); pred.onServer(v.me, v.k, now); }
    onTick?.(t, pred, server);
    out.push({ t, x: pred.kart.x, y: pred.kart.y, z: pred.kart.z, state: pred.kart.state, owned: pred.serverOwned });
  }
  return out;
}

test('a port fall the server never had (a hair off the lip): the server\'s racing kart is taken back within a round trip, even after a freeze, and drives on', () => {
  let lostAt = -1;
  const rows = run(400, {
    frozen: (t) => t >= 70 && t < 120,               // a 0.83 s freeze right after the port's fall
    onTick: (t, pred) => { if (t === 60) { pred.kart._fall(); lostAt = t; } },
  });
  const back = rows.findIndex((r) => r.t > lostAt && r.state === 'racing');
  assert.ok(back > 0, 'the kart is racing again');
  assert.ok(back <= 120 + UP + DOWN + 12, `back at tick ${back} (the freeze ends at 120)`);
  const a = rows[back + 5], b = rows[back + 65];
  assert.ok(Math.hypot(b.x - a.x, b.z - a.z) > 10, 'and it drives on');
});

test('the server\'s fall: the shown kart drops through a frozen relay (never hangs at the lip), follows the carry, and drives on from the respawn', () => {
  const FALL = 60, CARRY = FALL + 50, BACK = CARRY + 100;
  let fallY = 0, fallX = 0, fallZ = 0, vy = 0, resp = null;
  const script = (t, server) => {
    if (t < FALL) return viewOf(server);
    if (t === FALL) { const v = viewOf(server); fallX = v.x; fallY = v.y; fallZ = v.z; }
    if (t < CARRY) { vy -= 22 / HZ; fallY += vy / HZ; return { ...viewOf(server), x: fallX, z: fallZ, y: r2(fallY), vy: r2(vy), vx: 0, vz: 0, gr: 0, s: 3 }; }
    if (t < BACK) { const f = (t - CARRY) / 100; return { ...viewOf(server), x: fallX, z: fallZ, y: r2(fallY + (30 - fallY) * f + 3.5 * Math.sin(Math.PI * f)), vx: 0, vy: 0, vz: 0, gr: 0, s: 4 }; }
    if (!resp) { const p = model.positionAt(model.startS + SANTA.straightRel - 40, 0); resp = { x: p.x, y: p.y, z: p.z, h: Math.atan2(p.tx, -p.tz), vx: 0, vy: 0, vz: 0, om: 0, gr: 1, s: 0, car: 0 }; server.load(resp); }
    return viewOf(server);
  };
  const rows = run(BACK + 160, {
    frozen: (t) => t >= FALL + 6 && t < FALL + 46,    // 0.67 s with no views, early in the fall
    script,
    onTick: (t, pred) => { if (t === FALL + 2) pred.kart._fall(); },   // the port found the gap too
  });
  // during the freeze the kart keeps dropping
  const y0 = rows[FALL + 8].y, y1 = rows[FALL + 44].y;
  assert.ok(y1 < y0 - 2, `dropped ${(y0 - y1).toFixed(2)} m through the freeze`);
  // the carry: owned by the server
  assert.ok(rows.slice(CARRY + 10, BACK - 5).every((r) => r.owned), 'the server owns the kart through the carry');
  // back on the road: predicted again within a few ticks of the respawn view and moving
  const back = rows.findIndex((r) => r.t > BACK && !r.owned && r.state === 'racing');
  assert.ok(back > 0 && back <= BACK + DOWN + 4, `predicting again at ${back}`);
  const a = rows[back + 2], b = rows[back + 120];
  assert.ok(Math.hypot(b.x - a.x, b.z - a.z) > 8, 'and it drives on from the respawn');
});

console.log(`\n${passed} passed, ${failed} failed`);
process.exit(failed ? 1 : 0);
