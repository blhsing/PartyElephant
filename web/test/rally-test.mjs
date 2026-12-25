globalThis.__noprobe = !!process.env.NP; if (process.env.DBGP) globalThis.__dbgp = [];
// Unit tests for the Jingle Rally phone logic (no browser needed):
//   node web/test/rally-test.mjs          (portable node: .local/tools/node-v26.15.0-win-x64/node.exe)
// Covers steering from the gravity vector, button packing, view parsing, the interpolated stream, the C# parity of the
// kart port, and the predictor's correction error under simulated latency, jitter and loss.
import fs from 'node:fs';
import assert from 'node:assert/strict';
import { TrackModel, mirrorTrack, wrapAngle } from '../play/js/rallytrack.js';
import { KartSim, K } from '../play/js/rallykart.js';
import { stripTouch, stripStepSpeed, stripDirMatches, stripCode, STRIP } from '../play/js/rallyelements.js';
import { Steering, TouchSteer, steerFromDegrees, planeFromOrientation, packButtons, BTN, parseView, OthersStream, Predictor, UiPose, GravitySource, rotVec, deviceToUi, uiTransform, uiXOf, G, talentDial, KnockStream } from '../play/js/rallydrive.js';
import { critterPhase, critterBeings, critterBodies, snowCover, present, snowball, elfTarget } from '../play/js/rallycritters.js';
import { duskLook, lampLevel, headLevel, DuskEase, LIGHTS_ON } from '../play/js/rallydusk.js';
import { hex as hexC } from '../play/js/gl3d.js';
import { V, F, CAR, modelProbeError, elementProbeError, runScenarios, runDuels, suiteByName, modelOf, startOf } from './parity.mjs';

/** The critter probes of tools/rally-phone (RallyCritters.cs at 48 clocks per critter) against rallycritters.js: positions (m), angles (rad),
 *  other numbers, and `bad` for a different count, state, phase or harm (float32 against float64 may only move a boundary by microseconds). */
function critterProbeError(suite) {
  const model = modelOf(suite);
  let n = 0, pos = 0, ang = 0, num = 0, bad = 0, samples = 0;
  const why = [];
  for (const ep of suite.elemProbes) {
    if (!ep.crit) continue;
    n++;
    const e = model.pieces[ep.piece].elements.find((x) => x.index === ep.idx), c = e && e.critter;
    if (!c) { bad++; why.push(ep.id + ' not built'); continue; }
    const k = ep.crit;
    pos = Math.max(pos, Math.abs(c.ox - k.ox), Math.abs(c.oz - k.oz), Math.abs(c.half - k.half), Math.abs(c.wait - k.wait));
    if (c.side !== k.side || Math.abs(c.period - k.period) > 1e-6) { bad++; why.push(ep.id + ' numbers'); }
    for (const a of k.at) {
      samples++;
      const [ph, into] = critterPhase(c, a.t);
      if (ph !== a.ph) { bad++; why.push(`${ep.id} t ${a.t} phase ${ph}/${a.ph}`); continue; }
      num = Math.max(num, Math.abs(into - a.into), Math.abs(snowCover(c, a.t) - a.cov));
      const be = critterBeings(c, a.t);
      if (be.length !== a.be.length) { bad++; why.push(`${ep.id} t ${a.t} beings ${be.length}/${a.be.length}`); continue; }
      be.forEach((b, i) => {
        const w = a.be[i];
        pos = Math.max(pos, Math.abs(b.x - w[0]), Math.abs(b.z - w[1]), Math.abs(b.lat - w[5]), Math.abs(b.along - w[6]), Math.abs(b.height - w[7]));
        ang = Math.max(ang, Math.abs(wrapAngle(b.heading - w[2])));
        num = Math.max(num, Math.abs(b.gait - w[4]));
        if (b.state !== w[3]) { bad++; why.push(`${ep.id} t ${a.t} being ${i} state`); }
      });
      const bo = critterBodies(c, a.t);
      if (bo.length !== a.bo.length) { bad++; why.push(`${ep.id} t ${a.t} bodies ${bo.length}/${a.bo.length}`); continue; }
      bo.forEach((b, i) => {
        const w = a.bo[i];
        pos = Math.max(pos, Math.abs(b.x - w[0]), Math.abs(b.z - w[1]), Math.abs(b.r - w[2]), Math.abs(b.bottom - w[3]), Math.abs(b.top - w[4]));
        num = Math.max(num, Math.abs(b.vx - w[6]) / 10, Math.abs(b.vz - w[7]) / 10);
        if (b.harm !== w[5]) { bad++; why.push(`${ep.id} t ${a.t} harm`); }
      });
      const p = present(c, a.t);
      if (p.state !== a.pr[0]) { bad++; why.push(`${ep.id} t ${a.t} present ${p.state}/${a.pr[0]}`); }
      pos = Math.max(pos, Math.abs(p.lat - a.pr[1]), Math.abs(p.along - a.pr[2])); num = Math.max(num, Math.abs(p.f - a.pr[3]));
      const sb = snowball(c, a.t);
      if (!!sb !== !!a.sb) { bad++; why.push(`${ep.id} t ${a.t} snowball`); }
      else if (sb) pos = Math.max(pos, Math.abs(sb.lat - a.sb[0]), Math.abs(sb.along - a.sb[1]), Math.abs(sb.rolled - a.sb[2]));
    }
  }
  return { n, samples, pos, ang, num, bad, why: why.slice(0, 6) };
}

let passed = 0, failed = 0;
const test = (name, fn) => { try { fn(); passed++; console.log('  ok  ' + name); } catch (e) { failed++; console.log('FAIL  ' + name + '\n      ' + e.message); } };
const near = (a, b, eps, msg) => assert.ok(Math.abs(a - b) <= eps, `${msg || ''} ${a} vs ${b} (eps ${eps})`);
const DEG = Math.PI / 180;

console.log('steering');
test('dead zone, linear, full lock', () => {
  assert.equal(steerFromDegrees(1.9), 0);
  assert.equal(steerFromDegrees(-2), 0);
  near(steerFromDegrees(13.5, 1), 0.5, 1e-9);
  assert.equal(steerFromDegrees(25, 1), 1); assert.equal(steerFromDegrees(35, 0), 1);
  assert.equal(steerFromDegrees(-80, 1), -1);
  assert.ok(steerFromDegrees(20, 2) > steerFromDegrees(20, 1) && steerFromDegrees(20, 1) > steerFromDegrees(20, 0));
});
test('clockwise phone turn steers right, any starting pose', () => {
  for (const start of [0, 25, 90, 170]) for (const sign of [1, -1]) {   // sign: Android (+) or iOS (-) gravity convention
    const s = new Steering();
    const pose = (deg) => { const a = (start + deg) * DEG; return [sign * Math.cos(a), sign * Math.sin(a)]; };
    s.feed(...pose(0)); s.calibrate();
    s.feed(...pose(20)); near(s.degrees(), 20, 1e-6, 'start ' + start);
    s.feed(...pose(-15)); near(s.degrees(), -15, 1e-6);
  }
});
test('deviceorientation: turning the phone like a wheel gives the same sign as the gravity vector', () => {
  // phone upright (beta 90): gamma stays ~0 and the vector is (0, 1). Roll it clockwise by 20 deg about the screen normal:
  // up vector in device coords becomes (-sin 20, cos 20).
  const [x, y] = planeFromOrientation(90, 0); near(x, 0, 1e-9); near(y, 1, 1e-9);
  const s = new Steering(); s.feed(0, 1); s.calibrate(); s.feed(-Math.sin(20 * DEG), Math.cos(20 * DEG));
  near(s.degrees(), 20, 1e-6);
});
test('flat phone keeps the last angle (no jitter near flat)', () => {
  const s = new Steering(); s.feed(0, 1); s.calibrate(); s.feed(-0.3, 0.9); const d = s.degrees(); s.feed(0.01, 0.02);
  near(s.degrees(), d, 1e-9);
});
test('smoothing reaches the target within about 100 ms', () => {
  const s = new Steering(); s.feed(0, 1); s.calibrate(); s.feed(-Math.sin(35 * DEG), Math.cos(35 * DEG));
  let t = 0, v = 0; for (let i = 0; i < 6; i++) { t += 16.7; v = s.read(t); }
  assert.ok(v > 0.9, 'v=' + v);
});
test('touch steering: slide right of the touch-down point', () => {
  const t = new TouchSteer(72); t.down(100); t.move(102); assert.equal(t.out, 0); t.move(172); assert.equal(t.out, 1); t.move(0); assert.equal(t.out, -1); t.up(); assert.equal(t.out, 0);
});
test('buttons: auto-accelerate drops A while braking', () => {
  assert.equal(packButtons({ accel: true }), BTN.A);
  assert.equal(packButtons({ accel: true, brake: true }), BTN.A | BTN.B);
  assert.equal(packButtons({ auto: true }), BTN.A);
  assert.equal(packButtons({ auto: true, brake: true }), BTN.B);
  assert.equal(packButtons({ item: true, talent: true }), BTN.C | BTN.D);
  assert.equal(packButtons({ item2: true }), BTN.E);
  assert.equal(BTN.E, 16);
  assert.equal(packButtons({ accel: true, item: true, item2: true }), BTN.A | BTN.C | BTN.E);   // gas held with one thumb, both slots
});

console.log('landscape wheel (absolute: level = straight ahead, the horizon turns back by the same angle)');
// device up vector of a phone held in landscape with its right edge up (turned 90 deg counter-clockwise from portrait), then
// turned like a wheel by `wheel` deg clockwise: world up seen from the phone turns counter-clockwise
const landscapeUp = (wheel, rightEdgeUp = true) => { const a = (rightEdgeUp ? 0 : 180) + wheel; return [Math.cos(a * DEG), Math.sin(a * DEG)]; };
test('no calibration: the UI held level is straight ahead', () => {
  const s = new Steering(); s.feed(0, 1); near(s.degrees(), 0, 1e-9);
  s.feed(-Math.sin(20 * DEG), Math.cos(20 * DEG)); near(s.degrees(), 20, 1e-6);
  s.feed(Math.sin(15 * DEG), Math.cos(15 * DEG)); near(s.degrees(), -15, 1e-6);
});
test('every way of holding the phone sideways: browser turned or not, either long edge up', () => {
  for (const rightEdgeUp of [true, false]) for (const wheel of [0, 20, -33]) {
    const [dx, dy] = landscapeUp(wheel, rightEdgeUp);
    // the browser followed the phone (landscape viewport): angle 90 (right edge up) or 270; the UI is not turned
    const browser = rightEdgeUp ? 90 : 270;
    const pose = new UiPose(); const up = rotVec(dx, dy, browser); const rot = pose.pick(false, up, 0);
    assert.equal(rot, 0, 'landscape viewport, UI upright');
    const u = deviceToUi(dx, dy, browser, rot); const s = new Steering(); s.feed(...u); near(s.degrees(), wheel, 1e-6, `browser ${browser}`);
    // rotation lock: the viewport stays portrait (angle 0) and the UI is turned 90 / -90 by gravity
    const pose2 = new UiPose(); const rot2 = pose2.pick(true, [dx, dy], 0);
    assert.equal(rot2, rightEdgeUp ? 90 : -90);
    const u2 = deviceToUi(dx, dy, 0, rot2); const s2 = new Steering(); s2.feed(...u2); near(s2.degrees(), wheel, 1e-6, `locked ${rot2}`);
    // a landscape viewport the browser did not turn the right way round (upside down): the UI turns 180
    const pose3 = new UiPose(); const rot3 = pose3.pick(false, rotVec(dx, dy, rightEdgeUp ? 270 : 90), 0);
    assert.equal(rot3, 180);
    const s3 = new Steering(); s3.feed(...deviceToUi(dx, dy, rightEdgeUp ? 270 : 90, rot3)); near(s3.degrees(), wheel, 1e-6, 'upside down');
  }
});
test('the UI never flips while steering; it flips once the phone is turned round (past 107 deg for 250 ms)', () => {
  const pose = new UiPose();
  assert.equal(pose.pick(true, landscapeUp(0, true), 0), 90);
  for (let t = 0; t <= 2000; t += 16) assert.equal(pose.pick(true, landscapeUp(80 * Math.sin(t / 300), true), t), 90);
  assert.equal(pose.pick(true, landscapeUp(0, false), 3000), 90);            // just turned round: not yet
  assert.equal(pose.pick(true, landscapeUp(0, false), 3200), 90);
  assert.equal(pose.pick(true, landscapeUp(0, false), 3260), -90);
  assert.equal(pose.pick(true, [0, 0.05], 5000), -90);                        // lying flat: kept
  assert.equal(new UiPose().pick(true, null, 0), 90);                         // no sensors: the old 90 degree turn
  assert.equal(new UiPose().pick(false, null, 0), 0);
});
test('talent dial: none in a Rally view yet (hidden); from tal / tc once a view carries them', () => {
  assert.equal(talentDial(parseView({ k: 1, me: { x: 0 } }).me), null);
  assert.deepEqual(talentDial(parseView({ k: 1, me: { x: 0, tal: 3, tc: 10 } }).me, 40), { id: 3, ready: false, frac: 0.75 });
  assert.deepEqual(talentDial({ tal: 0, tc: 0 }), { id: 0, ready: true, frac: 1 });
});
test('UI transforms keep the UI landscape inside the viewport', () => {
  assert.deepEqual(uiTransform(0, 844, 390), { width: 844, height: 390, transform: '' });
  assert.deepEqual(uiTransform(90, 390, 844), { width: 844, height: 390, transform: 'translateX(390px) rotate(90deg)' });
  assert.deepEqual(uiTransform(-90, 390, 844), { width: 844, height: 390, transform: 'translateY(844px) rotate(-90deg)' });
  assert.equal(uiTransform(180, 844, 390).transform, 'translate(844px, 390px) rotate(180deg)');
  assert.equal(uiXOf(0, 5, 7), 5); assert.equal(uiXOf(90, 5, 7), 7); assert.equal(uiXOf(-90, 5, 7), -7); assert.equal(uiXOf(180, 5, 7), -5);
});
test('gravity source: deviceorientation first; the accelerometer sign is learnt from it (iOS reports gravity, Android its reaction)', () => {
  const g = new GravitySource(false);
  const o = planeFromOrientation(10, -80);                                    // landscape, a little tilted back
  const up = g.read([10, -80], null); near(up[0], o[0], 1e-9); near(up[1], o[1], 1e-9); assert.equal(g.src, 'ori');
  g.read([10, -80], [-o[0] * G, -o[1] * G, 3]);                              // iOS-like: the accelerometer points down
  assert.equal(g.accSign, -1);
  const a = g.read(null, [-o[0] * G, -o[1] * G, 3]); near(a[0], o[0], 1e-6); near(a[1], o[1], 1e-6); assert.equal(g.src, 'acc');
  assert.equal(new GravitySource(true).accSign, -1); assert.equal(new GravitySource(false).accSign, 1);
  assert.equal(g.read(null, null), null);
});

console.log('view stream');
const mkView = (k, near = [], extra = {}) => ({ t: 'view', k, me: { x: 1, y: 0, z: 2, h: 0.5, vx: 0, vy: 0, vz: -5, om: 0, gr: 1, dr: 0, bo: 0, sf: 0, s: 0, lp: 1, pl: 3, s_: 12, d: 0.5, hf: 6, car: 0, wr: 0 }, near, ...extra });
test('parseView', () => {
  assert.equal(parseView({ t: 'view' }), null);
  const v = parseView(mkView(5, [{ id: 7, x: 1, y: 0, z: 1, h: 0, sp: 3, s: 0 }], { trk: 'toyland', laps: 3, night: true, mir: false }));
  assert.equal(v.near[0].id, 7); assert.equal(v.full.laps, 3); assert.equal(v.full.night, true); assert.equal(v.far, null);
  assert.equal(parseView(mkView(6)).full, null);
});
test('parseView: the knocked critter beings cr (RallyCritKnock, camelCase on the wire), sanitised; null when none', () => {
  assert.equal(parseView(mkView(5)).cr, null);
  assert.equal(parseView(mkView(5, [], { cr: [] })).cr, null);
  assert.equal(parseView(mkView(5, [], { cr: 'x' })).cr, null);
  const v = parseView(mkView(5, [], { cr: [{ p: 1, e: 12, b: 3, dx: 1.25, dz: -0.5, dy: 0.3, ta: 1.2, th: -2.1, s: 0.42, bk: 0, v: 2 }, null, { p: 1, b: 0 },
    { p: 0, e: 4, b: 0, dx: 'x', dz: NaN, dy: Infinity, ta: 0.1, th: 0, s: -1, bk: 1, v: 0 }] }));
  assert.equal(v.cr.length, 2);
  assert.deepEqual(v.cr[0], { p: 1, e: 12, b: 3, dx: 1.25, dz: -0.5, dy: 0.3, ta: 1.2, th: -2.1, s: 0.42, bk: 0, v: 2 });
  assert.deepEqual(v.cr[1], { p: 0, e: 4, b: 0, dx: 0, dz: 0, dy: 0, ta: 0.1, th: 0, s: 0, bk: 1, v: 0 });
  // the renderer's key (rally3d.js) and rallyworld.js critterDraws' lookup
  assert.equal(`${v.cr[0].p}:${v.cr[0].e}:${v.cr[0].b}`, '1:12:3');
});
test('KnockStream: knocked beings eased between views, the clip time running on, gone with the view', () => {
  const ks = new KnockStream();
  assert.equal(ks.at(0), null);
  const rec = (dx, s, extra = {}) => ({ p: 0, e: 9, b: 2, dx, dz: 0, dy: 0, ta: dx, th: 0.5, s, bk: 0, v: 0, ...extra });
  ks.feed([rec(1, 0.1)], 600, 1000);                             // a fresh knock eases out of the route position
  near(ks.at(1000)[0].dx, 0, 1e-9); near(ks.at(1025)[0].dx, 0.5, 1e-9);
  ks.feed([rec(2, 0.15)], 603, 1050);                            // 3 ticks = 50 ms later: from where it was drawn to the new record
  near(ks.span, 50, 1e-9);
  near(ks.at(1050)[0].dx, 1, 1e-9); near(ks.at(1075)[0].dx, 1.5, 1e-9); near(ks.at(1100)[0].dx, 2, 1e-9); near(ks.at(1200)[0].dx, 2, 1e-9);
  // the clip time: one span behind the record, continuous across views, capped 0.15 s past it
  near(ks.at(1050)[0].s, 0.1, 1e-9); near(ks.at(1075)[0].s, 0.125, 1e-9); near(ks.at(1400)[0].s, 0.3, 1e-9);
  const a = ks.at(1075)[0]; assert.equal(`${a.p}:${a.e}:${a.b}`, '0:9:2'); near(a.th, 0.5, 1e-9);
  ks.feed([rec(2.2, 0.03)], 606, 1100);                          // hit again: the clip restarts, the place stays continuous
  near(ks.at(1100)[0].dx, 2, 1e-9); near(ks.at(1100)[0].s, 0, 1e-9);
  ks.feed(null, 609, 1150); assert.equal(ks.at(1150), null);    // back on its route
  // the heading eases the short way round
  const k2 = new KnockStream(); k2.feed([rec(0, 0.2, { th: 3.1 })], 10, 0); k2.feed([rec(0, 0.25, { th: -3.1 })], 13, 50);
  near(Math.abs(k2.at(75)[0].th), Math.PI, 0.05);
});
test('parseView: the sunset run light dk (full marks the run, partial = unchanged when absent)', () => {
  const f = parseView(mkView(5, [], { trk: 'toyland', laps: 3, night: false, mir: false, dk: 0 }));
  assert.equal(f.full.sunset, true); assert.equal(f.full.night, false); assert.equal(f.dk, 0);
  assert.equal(parseView(mkView(5, [], { trk: 'toyland', laps: 3, night: true })).full.sunset, false);
  near(parseView(mkView(6, [], { dk: 128 })).dk, 128 / 255, 1e-9);
  assert.equal(parseView(mkView(7, [], { dk: 255 })).dk, 1);
  assert.equal(parseView(mkView(7, [], { dk: 999 })).dk, 1);
  assert.equal(parseView(mkView(7, [], { dk: -4 })).dk, 0);
  assert.equal(parseView(mkView(8)).dk, null);
  assert.equal(parseView(mkView(8, [], { dk: 'x' })).dk, null);
});
test('time of day: the looks match the day and night variants at the ends, lamps come on late, the ease never goes back', () => {
  const day = duskLook(0), night = duskLook(1), gold = duskLook(0.5);
  for (const [a, b] of [[day.fog, hexC('CFE6FF')], [night.fog, hexC('1B1840')]]) for (let i = 0; i < 3; i++) near(a[i], b[i], 1e-9);
  near(day.amb, 0.6, 1e-9); near(night.amb, 0.5, 1e-9);
  assert.deepEqual(day.tint, [1, 1, 1]); assert.deepEqual(night.tint, [1, 1, 1]);
  assert.ok(gold.fog[0] > gold.fog[2], 'golden hour sky is warm'); assert.ok(gold.light[1] < day.light[1], 'golden hour sun is low');
  assert.equal(lampLevel(0.5), 0); assert.equal(lampLevel(LIGHTS_ON), 0); assert.equal(lampLevel(1), 1); assert.equal(headLevel(0), 0); assert.equal(headLevel(1), 1);
  assert.ok(headLevel(LIGHTS_ON) > lampLevel(LIGHTS_ON), 'headlights first');
  const e = new DuskEase();
  assert.equal(e.step(0.3, 0.016), 0.3);                       // the first value is taken at once
  assert.equal(e.step(0.1, 0.016), 0.3);                       // never back
  near(e.step(0.5, 1), 0.42, 1e-9);                            // eased (0.12 a second)
  assert.equal(e.step(null, 0.016), 0.42);                     // no value: keep
  assert.equal(e.step(0.9, 0.016), 0.9);                       // a big jump (joined late) at once
});
test('others are interpolated and a late packet is ignored', () => {
  const o = new OthersStream();
  const at = (k) => (k * 1000) / 60;
  assert.ok(o.feed(parseView(mkView(60, [{ id: 7, x: 0, y: 0, z: 0, h: 0, sp: 10, s: 0 }])), at(60)));
  assert.ok(o.feed(parseView(mkView(66, [{ id: 7, x: 6, y: 0, z: 0, h: 0, sp: 10, s: 0 }])), at(66)));
  assert.ok(!o.feed(parseView(mkView(63, [{ id: 7, x: 3, y: 0, z: 0, h: 0, sp: 10, s: 0 }])), at(66)));
  const m = o.sample(at(66) + 100 - (3 * 1000) / 60, 100);       // render tick 63
  near(m.get(7).x, 3, 0.01);
});

test('parseView reads the rivals car and ghost flag, and your own ghost flag', () => {
  const v = parseView(mkView(5, [{ id: 7, x: 1, y: 0, z: 1, h: 0, sp: 3, s: 0, car: 4, gh: 1 }, { id: 8, x: 1, y: 0, z: 1, h: 0, sp: 3, s: 0 }]));
  assert.equal(v.near[0].car, 4); assert.equal(v.near[0].gh, 1); assert.equal(v.near[1].car, 0); assert.equal(v.near[1].gh, 0); assert.equal(v.me.gh, 0);
  assert.equal(parseView(mkView(5, [], { me: { ...mkView(5).me, gh: 1 } })).me.gh, 1);
  assert.equal(o2sample().get(7).car, 4);
  function o2sample() { const o = new OthersStream(); const at = (k) => (k * 1000) / 60; o.feed(v, at(5)); return o.sample(at(5) + 1000, 100); }
});
test('contactAt: interpolates, extrapolates with the last velocity, leaves out ghosts and fallen karts, mass from the car', () => {
  const o = new OthersStream(); const at = (k) => (k * 1000) / 60;
  const nr = (x, extra = {}) => [{ id: 7, x, y: 0, z: 0, h: 0, sp: 6, s: 0, car: 2, ...extra }, { id: 8, x: 50, y: 0, z: 0, h: 0, sp: 0, s: 0, car: 0, gh: 1 }, { id: 9, x: 60, y: 0, z: 0, h: 0, sp: 0, s: 3, car: 0 }];
  o.feed(parseView(mkView(60, nr(0))), at(60)); o.feed(parseView(mkView(66, nr(6))), at(66));
  const mid = o.contactAt(63); assert.equal(mid.length, 1); near(mid[0].x, 3, 1e-6); near(mid[0].mass, 1.6, 1e-9);
  const ahead = o.contactAt(66 + 12); near(ahead[0].x, 18, 1e-6); near(ahead[0].vx, 60, 1e-6);
  assert.equal(o.contactAt(null).length, 0);
});

console.log('kart-to-kart contact against the C# sim');
const SANTA = suiteByName('santa-workshop-run');
const duelsOff = runDuels(SANTA, false), duelsOn = runDuels(SANTA, true);
for (const r of duelsOn) test('duel ' + r.name + ' (mean ' + r.meanErr.toFixed(3) + ' m, max ' + r.maxErr.toFixed(3) + ' m; without bumps mean ' + duelsOff.find((x) => x.name === r.name).meanErr.toFixed(3) + ')', () => {
  assert.ok(r.meanErr < 0.6 && r.maxErr < 1.5, JSON.stringify(r));
});
test('bump prediction beats no bump prediction in the head-on cases', () => {
  for (const n of ['rear_end', 'side_swipe', 'brake_into']) { const a = duelsOn.find((x) => x.name === n), b = duelsOff.find((x) => x.name === n); assert.ok(a.meanErr < b.meanErr, n); }
});

console.log('track model and kart port against the C# sim');
const parBy = {};
for (const suite of V.suites) {
  test(`model probes match (${suite.name}: project with and without a height, surface, ground, ceiling, slope, timed ground)`, () => {
    const r = modelProbeError(suite);
    assert.ok(r.bad <= 3 && r.badG === 0, JSON.stringify(r));      // a probe on a section boundary may land either side (float32)
    assert.ok(r.dd < 0.01 && r.dg < 0.1 && r.ds < 1 && r.lengthErr < 0.01, JSON.stringify(r));
  });
  test(`element baking and motion match (${suite.name}: ${suite.elemProbes.length} elements; decks, trapdoors, platforms, blades, balls, icicles)`, () => {
    const r = elementProbeError(suite);
    assert.ok(r.bad === 0 && r.pos < 0.05 && r.mot < 0.05, JSON.stringify(r));
  });
  if (suite.elemProbes.some((ep) => ep.crit)) test(`critters match RallyCritters.cs (${suite.name}: beings, bodies, phase, snow slide, present, snowball over 3.5 periods)`, () => {
    const r = critterProbeError(suite);
    assert.ok(r.n >= 7 && r.bad === 0 && r.pos < 0.02 && r.ang < 1e-3 && r.num < 1e-3, JSON.stringify(r));
  });
  parBy[suite.name] = runScenarios(suite);
}
// chaotic ones (heavy kart entering a narrow route, comet sled on oil): the first half-metre error has to come late
// el_boostStrip_1: the centre-line autopilot grazes the edge of trainRun (latMin 0) at d = 0: a centimetre decides two ticks of the strip
// The Santa v2 routes (veil, floe, sugar) rejoin the main loop at a crossing where the road under the kart switches between two decks
// (a step of at most StepUp 0.42 m since piece switching was capped; it used to be up to 1.6 m), and the sugar route ends beside a zone edge: the first centimetre decides which road wins and a drive can
// diverge by metres afterwards, in the C# float32 sim as much as here. They are bounded, not exact. The shortcuts are unpaved trails (grip
// 0.86) that begin where the mouth ends: the heavy kart on the veil crosses that edge with a tick of float32 doubt.
// strip_trainRun_drift: a long drift that runs onto the verge (drifts are chaotic; the sub-millimetre model differences of the float32 sim
// grow to some 30 cm by the end).
const lim = { zone_oil_comet: 5, route_chute: 1.0, route_mill: 1.2, route_chute_heavy: 100, zone_boost: 0.6, el_swingArm_p6: 0.45, el_boostStrip_1: 0.8, strip_trainRun_drift: 0.4,
  route_veil: 0.4, route_veil_heavy: 0.5, route_veil_placed: 0.4, route_floe: 3, route_floe_heavy: 3, route_floe_placed: 3, route_floe_late: 5, route_sugar: 2.5, route_sugar_heavy: 50, route_sugar_placed: 0.7, route_sugar_late: 3 };
const loose = new Set(['zone_oil_comet', 'route_chute', 'route_mill', 'route_chute_heavy', 'route_floe', 'route_floe_heavy', 'route_floe_placed', 'route_floe_late', 'route_sugar', 'route_sugar_heavy', 'route_sugar_late']);
// critter drives that end in a hit: the hit lands on the same tick (critter test below), but a spin-out turns the centimetres before it into
// decimetres by the end of the drive, as after a blade or an arm
const CRITTER_RUN = /^el_(reindeerCrossing|penguinParade|snowmanRoller|yeti|pendulumGate|toySoldiers|elfThrower)/;
const limOf = (n) => lim[n] ?? (CRITTER_RUN.test(n) && /_o\d+$/.test(n) ? 1.0 : 0.3);
for (const [sn, par] of Object.entries(parBy)) {
  for (const r of par) test(`parity ${sn} ${r.name} (max ${r.maxErr.toFixed(3)} m)`, () => {
    assert.ok(r.maxErr < limOf(r.name), `max error ${r.maxErr}`);
    if (r.name === 'route_chute_heavy') assert.ok(r.firstOver50cm > 300 || r.firstOver50cm < 0, 'first over 50 cm at ' + r.firstOver50cm);
    else { if (!loose.has(r.name)) assert.ok(r.grBad <= 2 && r.sfBad <= 6 && r.rtBad <= 8, `gr ${r.grBad} sf ${r.sfBad} rt ${r.rtBad}`); if (!loose.has(r.name)) assert.ok(r.maxBo < 0.3, 'boost differs by ' + r.maxBo); }
    if ((r.srvFall >= 0 || r.portFall >= 0) && !loose.has(r.name)) { if (r.name !== 'straight') assert.ok(r.srvFall >= 0 && r.portFall >= 0 && Math.abs(r.srvFall - r.portFall) <= 2, `fall srv ${r.srvFall} port ${r.portFall}`); }
  });
}
const par = parBy['santa-workshop-run'], pl = parBy.lab, pt = parBy['toyland-circuit'];
test('Santa gifts: the port takes the same gifts as the server (one, the 3 s cooldown, another, a miss beside the line)', () => {
  for (const [sn, list] of Object.entries(parBy)) for (const r of list.filter((x) => x.name.startsWith('santa_gifts'))) {
    assert.equal(r.santaTaken, r.srvTaken, `${sn} ${r.name}: port ${r.santaTaken} server ${r.srvTaken}`);
    if (r.name === 'santa_gifts') assert.equal(r.srvTaken, 2, `${sn}: the server took ${r.srvTaken}`);
  }
});
test('Santa sky: parse, path at constant speed, sleigh and falling gifts, new pass, clear', async () => {
  const { parseSanta, pathAt, pathLength, SantaState, touching } = await import('../play/js/santa.js');
  assert.equal(parseSanta(undefined), undefined);
  const sa = parseSanta({ i: 2, t0: 100, t1: 400, p: [0, 20, 0, 30, 20, 0, 30, 20, 10], g: [7, 30, 0, 5, 250, 340, 1540] });
  near(pathLength(sa.p), 40, 1e-6); near(pathAt(sa.p, 0.5)[0], 20, 1e-6); near(pathAt(sa.p, 0.875)[2], 5, 1e-6);
  const s = new SantaState();
  assert.ok(s.feed(sa, 100)); assert.ok(!s.feed(sa, 101)); assert.equal(s.pass, 2);
  assert.ok(s.sleigh(250) && !s.sleigh(800));
  assert.equal(s.giftsAt(249).length, 0); const f = s.giftsAt(300)[0]; assert.ok(!f.landed && f.y > 0 && f.y < 20);
  assert.ok(s.giftsAt(400)[0].landed); assert.equal(s.giftsAt(1540).length, 0);
  assert.ok(touching(s.gifts, 400, 30.5, 0.3, 5.5, {})); assert.equal(touching(s.gifts, 339, 30, 0, 5, {}), null); assert.equal(touching(s.gifts, 400, 30, 0, 5, { 7: 1 }), null);
  s.feed(parseSanta({ i: 0, t0: 0, t1: 0, g: [] }), 500); assert.equal(s.giftsAt(600).length, 0); assert.equal(s.sleigh(300), null);
});
const nm = (list, p) => list.filter((r) => r.name.startsWith(p));
test('shortcuts: entry, the road kept, exit to the main loop, and the fork passed (rt field and piece events)', () => {
  for (const id of ['veil', 'floe', 'sugar']) {
    const r = par.find((x) => x.name === 'route_' + id + '_placed'); assert.ok(r.routes >= 1, id + ' exit event');
    assert.equal(r.rtEnd, 0, id + ' back on the main loop at the end');
  }
  for (const id of ['veil', 'floe', 'sugar']) { const r = par.find((x) => x.name === 'route_' + id); assert.ok(r.routes >= 2, id + ' entered and left: ' + r.routes); }
  assert.ok(par.find((x) => x.name === 'route_veil').rtBad <= 8);
  for (const id of ['veil', 'floe', 'sugar']) assert.equal(par.find((x) => x.name === 'fork_pass_' + id).routes, 0);
});
test('multi-story crossing: a projection with a height picks the deck the kart is on, all along the figure-8 loop', () => {
  const m = modelOf(SANTA).pieces[0];
  let n = 0, off = 0, offNoY = 0;
  for (let k = 0; k < m.count; k++) {
    n++;
    const a = m.project(m.X[k], m.Z[k], -1, m.Y[k] + 0.4), b = m.project(m.X[k], m.Z[k], -1);
    if (Math.abs(a.s - m.S[k]) > 3) off++;
    if (Math.abs(b.s - m.S[k]) > 3) offNoY++;
  }
  assert.ok(n > 150 && off <= 2, `${off} of ${n} samples on the wrong deck`);
  assert.ok(offNoY > 0, 'the loop really has crossings (without a height some samples project on another deck)');
});
test('tunnels: the section roof is read (ceiling), and a jump under it bumps the roof like the C# sim', () => {
  const m = modelOf(SANTA).pieces[0];
  assert.ok(m.data.sections.some((x) => x.ceiling > 0));
  const roofed = m.data.sections.filter((x) => x.ceiling > 0).map((x) => x.id);
  assert.ok(roofed.length >= 2, 'roofed sections ' + roofed);
  for (const id of roofed) { const r = par.find((x) => x.name === 'tunnel_' + id + '_jump'); assert.ok(r.roofs >= 1, id + ' roof bumps ' + r.roofs); assert.ok(par.find((x) => x.name === 'tunnel_' + id).maxErr < 0.15, id); }
});
test('slopes and banks: uphill, downhill and coasting match the C# sim', () => {
  for (const n of ['slope_up', 'slope_up_coast', 'slope_down', 'slope_down_coast', 'bank_turn', 'bank_turn_windup']) assert.ok(par.find((x) => x.name === n).maxErr < 0.15, n);
});
test('tricks: brake held in the air earns the same landing boost; no brake, no boost', () => {
  for (const sets of [par, pt]) {
    assert.ok(sets.find((x) => x.name === 'trick_hop').trick >= 1); assert.equal(sets.find((x) => x.name === 'hop_notrick').trick, 0);
    assert.ok(sets.find((x) => x.name === 'trick_hop').maxBo < 0.1);
  }
});
test('hazards: blades, arms, snowballs and icicles hit on the same tick as the server (spin, speed loss)', () => {
  const hits = (p) => [...nm(par, p), ...nm(pt, p)].reduce((a, r) => a + r.hits, 0);     // Santa v2's one icicle sits out of the autopilot's reach: Toyland's count too
  assert.ok(hits('el_spinBlade') >= 2 && hits('el_swingArm') >= 4, 'blades ' + hits('el_spinBlade') + ' arms ' + hits('el_swingArm'));
  assert.ok(hits('el_snowballCannon') >= 2, 'cannon ' + hits('el_snowballCannon') + ' icicle ' + hits('el_icicle'));
  for (const r of [...par, ...pt].filter((x) => /^el_(spinBlade|swingArm|snowballCannon|icicle)/.test(x.name))) assert.ok(r.maxErr < 0.45, r.name + ' ' + r.maxErr);
});
test('critters: the port is hit (spin or wobble) exactly when the server is, by every kind; the yeti\'s snow slows it like a slow strip, on the same ticks', () => {
  const sc = SANTA.scenarios.filter((s) => CRITTER_RUN.test(s.name)), byName = Object.fromEntries(par.map((r) => [r.name, r]));
  assert.ok(sc.length >= 30, 'critter drives ' + sc.length);
  const kinds = new Set();
  for (const s of sc) {
    // the server's hits: a sample more than 15 % slower than the one before (braking alone takes 6 % in a stride of 3 ticks), the first after
    // the hazard cooldown (the spin-out that follows a hit slows the kart too)
    const st = s.stride || 1, sp = s.rows.map((w) => Math.hypot(w[4], w[6])), srv = [];
    for (let i = 1; i < sp.length; i++) if (sp[i] < 0.85 * sp[i - 1] && sp[i - 1] > 4 && (!srv.length || i * st - srv[srv.length - 1] > K.hazardCooldown)) srv.push(i * st);
    // the port's hits, tick by tick (the same replay as runScenarios)
    const ci = CAR.indexOf(s.car), kart = new KartSim(modelOf(SANTA), ci), port = [];
    kart.load({ ...startOf(s), car: ci, s: 0 });
    let tick = 0;
    for (const [n, steer, b] of s.runs) for (let j = 0; j < n && kart.state === 'racing'; j++) { kart.tick(steer, b & 1, b & 2); tick++; if (kart.events.includes('hit')) port.push(tick); kart.events.length = 0; }
    assert.equal(port.length, srv.length, `${s.name}: port hits at ${port}, server at ${srv}`);
    port.forEach((p, i) => assert.ok(p <= srv[i] && p > srv[i] - st, `${s.name}: port hit at tick ${p}, server in (${srv[i] - st}, ${srv[i]}]`));
    const r = byName[s.name];
    if (srv.length) kinds.add(s.name.split('_')[1]);
    if (/_snow\d+$/.test(s.name)) assert.ok(r.stBad <= 1, `${s.name}: snow strip code differs in ${r.stBad} samples`);
  }
  assert.ok(kinds.size >= 6, 'kinds that hit: ' + [...kinds]);        // the yeti only snows
  assert.ok(sc.filter((s) => /_snow\d+$/.test(s.name)).some((s) => byName[s.name].stSrv > 0), 'a drive through the snow slide');
});
test('belts, discs, platforms, pads, rings, trapdoors and the drawbridge (timed in all phases)', () => {
  // Santa v2 has its belts on the shortcuts only (covered by the route drives above); the other kinds come from either track
  // Mirrorbell Lake's trapdoor lies in a black-ice patch and its drives now reach it at full speed (the syrup strip before it moved to the other
  // side of the road): on ice float32 against float64 drifts a little further
  const elLim = (n) => (n.startsWith('el_trapdoor') ? 0.3 : 0.2);
  for (const p of ['el_launchPad', 'el_boostRing', 'el_trapdoor']) { const l = nm(par, p); assert.ok(l.length >= 1, p); for (const r of l) assert.ok(r.maxErr < elLim(r.name), r.name + ' ' + r.maxErr); }
  for (const p of ['el_conveyor', 'el_rotatingDisc', 'el_movingPlatform', 'el_drawbridge']) for (const r of [...nm(par, p), ...nm(pt, p)]) assert.ok(r.maxErr < 0.2, r.name + ' ' + r.maxErr);
  assert.ok(nm(par, 'el_launchPad').every((r) => r.pads >= 1));
});
test('mud, slush, oil, jelly: grip, speed cap and drag as in the C# sim', () => {
  for (const r of [...nm(pl, 'zone_'), ...nm(par, 'zone_oil'), ...nm(par, 'zone_jelly')]) if (r.name !== 'zone_oil_comet') assert.ok(r.maxErr < 0.2, r.name + ' ' + r.maxErr);
  assert.ok(nm(pl, 'zone_mud').length >= 3 && nm(pl, 'zone_slush').length >= 3);
});
test('verge: driven on, and the fall at the end of it happens on the same tick as in the C# sim', () => {
  const vs = par.filter((r) => r.name.startsWith('verge_'));
  assert.ok(vs.length >= 6);
  for (const r of vs) {
    assert.ok(r.vergeTicks >= 15, r.name + ' verge ticks ' + r.vergeTicks);
    if (r.srvFall >= 0 || r.portFall >= 0) assert.ok(Math.abs(r.srvFall - r.portFall) <= 1, r.name + ' fall srv ' + r.srvFall + ' port ' + r.portFall);
  }
  assert.ok(vs.filter((r) => r.srvFall >= 0).length >= 2, 'several of the verge drives end in the fall at the limit');
});
test('verge model: ground ends at the limit, never narrower than 6 m past the road edge; walls stay available', () => {
  const base = JSON.parse(fs.readFileSync(new URL('../play/data/rally/santa-workshop-run.json', import.meta.url), 'utf8'));
  const m = new TrackModel({ ...base, land: [], vergeMaxDistance: 18, sections: base.sections.map((s, i) => (i === 0 ? { ...s, leftEdge: 'verge', rightEdge: 'wall', vergeLimit: 8 } : s)) });   // the verge alone (no land)
  const p = { section: 0, half: 11, d: 15, u: 1, seg: 0, t: 0 };
  assert.equal(m.vergeLimit(0, 11), 17);                    // 8 is below the road edge plus 6
  assert.equal(m.hasGround({ ...p, d: -16 }), true); assert.equal(m.hasGround({ ...p, d: -18 }), false);
  assert.equal(m.outOfBounds({ ...p, d: -18 }), true); assert.equal(m.outOfBounds({ ...p, d: -16 }), false);
  assert.equal(m.surfaceAt({ ...p, d: -12, u: 1 }), 6); assert.equal(m.surfaceAt({ ...p, d: 12 }), 2);   // wall side: deep snow beyond the road
  const ext = m.groundExtent(p); assert.equal(ext[0], -17); assert.equal(ext[1], 11);
  assert.deepEqual(m.wallLimits(p), [-Infinity, 11]);
});
test('land beyond the verge (RallyLand): the track JSON carries it, the ground reaches past the verge limit to its end, out of bounds past that', () => {
  for (const id of ['santa-workshop-run', 'toyland-circuit']) {
    const json = JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${id}.json`, import.meta.url), 'utf8'));
    assert.ok(json.land.length > 100, id + ' has land');
    for (const mir of [false, true]) {
      const m = new TrackModel(mir ? mirrorTrack(json) : json);
      let checked = 0;
      for (const [piece, k, sgn0, w, fl] of json.land) {
        const sgn = mir ? -sgn0 : sgn0;
        assert.equal(m.pieces[piece].landAt(k, sgn), w); assert.equal(m.pieces[piece].landFlags(k, sgn), fl);
        if (piece !== 0 || k % 7 || w < 2 || [-3, -1, 1, 3].some((j) => json.gaps.some((g) => { const u = m.U[(k + j + m.count) % m.count]; return u > g.u0 && u < g.u1; }))) continue;
        const v = m.vergeLimit(m.section[k], m.Half[k]), sec = m.data.sections[m.section[k]];
        if ((sgn < 0 ? sec.leftEdge : sec.rightEdge) !== 'verge') continue;
        const at = (d) => { const q = m.positionAt(m.S[k], sgn * d); return m.project(q.x, q.z, k); };
        assert.ok(m.hasGround(at(v + w * 0.5)), `${id} ${mir} sample ${k}: ground on the land`);
        assert.ok(!m.outOfBounds(at(v + w * 0.5)));
        assert.ok(m.outOfBounds(at(v + w + 1.5)), `${id} ${mir} sample ${k}: out of bounds past the land`);
        const [lo, hi] = m.wallLimits(at(v + w - 1)), face = sgn < 0 ? -lo : hi;      // the snow bank's face, or no wall
        if (m.landFlags(k - 1, sgn) !== fl || m.landFlags(k + 1, sgn) !== fl) { checked++; continue; }      // where a bank or the ice starts
        if (fl & 1) near(face, v + w - 1.2, 0.8); else assert.equal(face, Infinity);
        assert.equal(m.surfaceAt(at(v + 0.7)), fl & 2 ? 3 : 6);
        checked++;
      }
      assert.ok(checked > 20);
    }
  }
});
test('mirrored tracks bake with the same length, routes, elements and landmarks', () => {
  for (const id of ['santa-workshop-run', 'toyland-circuit']) {
    const t = JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${id}.json`, import.meta.url), 'utf8'));
    const a = new TrackModel(t), b = new TrackModel(mirrorTrack(t));
    near(b.length, a.length, 0.05); assert.equal(b.pieces.length, a.pieces.length);
    for (let i = 0; i < a.pieces.length; i++) { near(b.pieces[i].length, a.pieces[i].length, 0.05); assert.equal(b.pieces[i].elements.length, a.pieces[i].elements.length); }
    assert.equal(mirrorTrack(t).landmarks.length, (t.landmarks || []).length);
  }
  const t = JSON.parse(fs.readFileSync(new URL('../play/data/rally/santa-workshop-run.json', import.meta.url), 'utf8'));
  const sb = t.elements.findIndex((e) => e.kind === 'spinBlade'), mt = mirrorTrack(t);
  near(mt.elements[sb].values.omega, -t.elements[sb].values.omega, 1e-9);
  const ea = new TrackModel(t).pieces[0].elements.find((e) => e.index === sb), eb = new TrackModel(mt).pieces[0].elements.find((e) => e.index === sb);
  near(eb.cx, -ea.cx, 0.05); near(eb.cz, ea.cz, 0.05);
});

console.log('speed strips (boostStrip, slowStrip) against the C# sim');
test('strip rules (SpeedStrips.cs): afterglow, slow beats boost, the stronger of a kind wins, event cooldown, direction', () => {
  const k = { stripMult: 1, stripTicks: 0, stripCd: 0 };
  const tick = () => { if (k.stripTicks > 0) { k.stripTicks--; if (k.stripTicks === 0) k.stripMult = 1; } if (k.stripCd > 0) k.stripCd--; };
  assert.equal(stripTouch(k, 1.3), true); assert.equal(k.stripTicks, STRIP.boostGlow + 1); k.stripCd = STRIP.eventCd;
  for (let i = 0; i < STRIP.boostGlow; i++) tick();
  assert.equal(stripCode(k), 1); tick(); assert.equal(stripCode(k), 0); assert.equal(k.stripMult, 1);
  stripTouch(k, 1.2); stripTouch(k, 1.4); assert.equal(k.stripMult, 1.4); stripTouch(k, 1.2); assert.equal(k.stripMult, 1.4);
  assert.equal(stripTouch(k, 0.65), false, 'cooldown: no second event within 60 ticks'); assert.equal(k.stripMult, 0.65); assert.equal(k.stripTicks, STRIP.slowGlow + 1);
  assert.equal(stripTouch(k, 1.3), false); assert.equal(k.stripMult, 0.65, 'slow beats boost while it lasts');
  stripTouch(k, 0.5); assert.equal(k.stripMult, 0.5); stripTouch(k, 0.8); assert.equal(k.stripMult, 0.5);
  assert.ok(stripDirMatches(1, 5, 0, 1, 0) && !stripDirMatches(1, -5, 0, 1, 0) && stripDirMatches(-1, -5, 0, 1, 0) && stripDirMatches(-1, 0.5, 0.5, 1, 0) && stripDirMatches(0, -5, 0, 1, 0));
  const b = { stripMult: 1.3, stripTicks: 5 }; near(stripStepSpeed(b, 20, 24, 1 / 120), 20 + 26 * (1 - 0.35 * 20 / 31.2) / 120, 1e-9);
  near(stripStepSpeed(b, 31.1, 24, 0.5), 31.2, 1e-9);
  const sl = { stripMult: 0.5, stripTicks: 5 }; near(stripStepSpeed(sl, 20, 24, 1 / 120), 20 - 8 * 5.5 / 120, 1e-9); assert.equal(stripStepSpeed(sl, 10, 24, 1 / 120), 10);
});
const stripRuns = Object.entries(parBy).flatMap(([sn, par]) => par.filter((r) => /^strip_/.test(r.name)).map((r) => ({ sn, ...r })));
for (const r of stripRuns) test(`strip ${r.sn} ${r.name} (mean ${r.meanErr.toFixed(3)} m, max ${r.maxErr.toFixed(3)} m; st ${r.stBad} off of ${r.samples}; events ${r.evSrv}/${r.evPort} at dt ${JSON.stringify(r.evDt)})`, () => {
  assert.ok(r.meanErr < 0.1 && r.maxErr < (r.name === 'strip_trainRun_drift' ? 0.4 : 0.3), 'error ' + r.meanErr + ' ' + r.maxErr);
  assert.ok(r.stBad <= 1, 'st differs in ' + r.stBad + ' samples');
  assert.equal(r.evPort, r.evSrv, 'strip event count');
  assert.ok(r.evDt.every((d) => Math.abs(d) <= (/_plow$/.test(r.name) ? 1 : 0)), 'event ticks ' + JSON.stringify(r.evDt));   // a heavy kart's edge contact can land one tick apart
});
test('strips: every strip of Toyland Circuit is hit by its drives; directions (+1 against the road: none; -1: only against; 0: both); creep starts; no effect in the air', () => {
  const tl = parBy['toyland-circuit'], lab = parBy['lab-strips'], by = (l, n) => l.find((x) => x.name === n);
  const ids = [...new Set(tl.filter((r) => /^strip_/.test(r.name)).map((r) => r.name.split('_')[1]))];
  assert.ok(ids.length >= 5, 'strips ' + ids);
  for (const id of ids) {
    for (const v of ['', '_creep', '_creep_back', '_air']) assert.ok(by(tl, 'strip_' + id + v).evSrv === 1, id + v + ' gets the effect');
    assert.equal(by(tl, 'strip_' + id + '_against').stSrv, 0, id + ' against a one-way strip: no effect');
  }
  for (const id of ['candyRun', 'syrupAvalanche']) {          // dir -1
    assert.equal(by(lab, 'strip_' + id).stSrv, 0, id + ' forward over a dir -1 strip'); assert.equal(by(lab, 'strip_' + id).evPort, 0);
    assert.ok(by(lab, 'strip_' + id + '_against').evSrv === 1 && by(lab, 'strip_' + id + '_creep').evSrv === 1, id + ' against / creep');
  }
  for (const v of ['', '_against']) assert.equal(by(lab, 'strip_trainRun' + v).evSrv, 1, 'dir 0 ' + v);
  // the hop: the effect starts on the landing tick, never in the air
  const sTl = V.suites.find((x) => x.name === 'toyland-circuit');
  for (const id of ids) {
    const sc = sTl.scenarios.find((x) => x.name === 'strip_' + id + '_air'), gi = F.indexOf('gr'), si = F.indexOf('st');
    const firstSt = sc.rows.findIndex((r) => r[si] !== 0), firstGr = sc.rows.findIndex((r, i) => i > 0 && r[gi] === 1);
    assert.ok(sc.rows[1][gi] === 0 && firstGr > 0 && firstSt >= firstGr, id + ' air: grounded at ' + firstGr + ', effect at ' + firstSt);
  }
  // the slow strip bleeds a kart above its cap; a boost strip pushes a coasting kart past its own top speed
  const fast = sTl.scenarios.find((x) => x.name === 'strip_syrupAvalanche_fast'), sp = (r) => Math.hypot(r[4], r[6]);
  assert.ok(Math.min(...fast.rows.filter((r) => r[17] === 2).map(sp)) < 0.8 * sp(fast.rows[0]), 'bleed');
});
test('mirrored track: strips swap sides and keep mult and dir', () => {
  const t = JSON.parse(fs.readFileSync(new URL('../play/data/rally/toyland-circuit.json', import.meta.url), 'utf8')), mt = mirrorTrack(t);
  const i = t.elements.findIndex((e) => e.kind === 'slowStrip');
  near(mt.elements[i].latMin, -t.elements[i].latMax, 1e-9); near(mt.elements[i].latMax, -t.elements[i].latMin, 1e-9);
  const a = new TrackModel(t).pieces[0].elements.find((e) => e.index === i), b = new TrackModel(mt).pieces[0].elements.find((e) => e.index === i);
  assert.equal(b.mult, a.mult); assert.equal(b.dir, a.dir); near(b.cx, -a.cx, 0.05);
});

console.log('prediction under latency');
const model = modelOf(SANTA);
const r2 = (v) => Math.round(v * 100) / 100;

/** Phone predictor vs an ideal zero-latency kart, with a simulated server: inputs arrive `up` ticks late, the view goes out
 *  every `every` ticks and arrives `down` ticks (+ jitter) later, a share is lost. Returns miss statistics in metres. */
export function simulate(scName, { up, down, every = 2, jitter = 0, loss = 0, seed = 1 }) {
  const sc = SANTA.scenarios.find((s) => s.name === scName);
  const row0 = Object.fromEntries(F.map((k, i) => [k, sc.rows[0][i]]));
  const ci = CAR.indexOf(sc.car);
  const inputs = []; for (const [n, st, b] of sc.runs) for (let i = 0; i < n; i++) inputs.push([st, b & 1, b & 2]);
  const mkKart = () => { const k = new KartSim(model, ci); k.load({ ...row0, car: ci, s: 0 }); return k; };
  const ideal = mkKart(), server = mkKart();
  const pred = new Predictor(model);
  pred.rttMs = (up + down) * (1000 / 60);
  pred.onServer({ ...row0, car: ci, s: 0 });
  let rnd = seed; const rand = () => (rnd = (rnd * 1664525 + 1013904223) >>> 0) / 4294967296;
  const inflight = []; const errs = []; let lastK = -1; const srvAt = [], predAt = [];
  for (let t = 0; t < inputs.length; t++) {
    const now = (t + 1) * (1000 / 60);
    const inp = inputs[t];
    ideal.tick(...inp);
    const sIn = inputs[Math.max(0, t - up)];
    server.tick(...sIn);
    if (t % every === 0 && rand() >= loss) {
      const v = server.view();
      inflight.push({ k: t + 1, at: t + down + Math.floor(rand() * (jitter + 1)), me: { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, rt: v.rt, car: ci } });
    }
    pred.advance(now, () => ({ steer: inp[0], accel: inp[1], brake: inp[2] }));
    inflight.sort((a, b) => a.at - b.at || a.k - b.k);
    while (inflight.length && inflight[0].at <= t) { const pk = inflight.shift(); if (pk.k <= lastK) continue; lastK = pk.k; pred.onServer(pk.me, pk.k, now); }
    srvAt.push([server.x, server.z]); predAt.push([pred.kart.x, pred.kart.z]);
  }
  // the shown kart at phone tick t should be where the server's kart is once it has consumed tick t's input (up ticks later)
  // (only while the server has run that far: the last `up` phone ticks have no server truth yet, and comparing them with the server's final
  // position measured the drive's speed, ~0.4 m per tick of shortfall, not the predictor)
  for (let t = 0; t + up < srvAt.length; t++) { const s = srvAt[t + up]; errs.push(Math.hypot(predAt[t][0] - s[0], predAt[t][1] - s[1])); }
  void ideal;
  errs.sort((a, b) => a - b);
  return { mean: errs.reduce((a, b) => a + b, 0) / errs.length, p95: errs[Math.floor(errs.length * 0.95)], max: errs[errs.length - 1], miss: pred.errorStats(), n: errs.length };
}
const net = { 'direct hotspot (rtt 24 ms)': { up: 1, down: 1 }, 'relay (rtt 120 ms, jitter, 5% loss)': { up: 4, down: 3, jitter: 3, loss: 0.05 }, 'bad relay (rtt 250 ms, 10% loss)': { up: 8, down: 7, jitter: 4, loss: 0.1 } };
const report = [];
for (const [label, cfg] of Object.entries(net)) {
  for (const sc of ['slalom', 'drift', 'jump_trick']) {
    const r = simulate(sc, { every: 2, ...cfg });
    report.push([label, sc, r]);
    test(`${label} ${sc}: shown vs server truth mean ${r.mean.toFixed(3)} p95 ${r.p95.toFixed(3)} max ${r.max.toFixed(3)} m, snaps ${r.miss.snaps}`, () => {
      assert.ok(r.p95 < 1.0, 'p95 ' + r.p95); assert.ok(r.max < 4.5, 'max ' + r.max);
    });
  }
}

// ---------------------------------------------------------------- a paused game (a phone in its settings sheet, the 3-2-1)
console.log('prediction through a pause');
test('frozen: no prediction ticks, server views remembered, resume starts from the newest server state', () => {
  const sc = SANTA.scenarios.find((s) => s.name === 'slalom');
  const row0 = Object.fromEntries(F.map((k, i) => [k, sc.rows[0][i]]));
  const ci = CAR.indexOf(sc.car);
  const pred = new Predictor(model);
  pred.onServer({ ...row0, car: ci, s: 0, vx: 0, vz: -20 }, 10, 0);
  for (let i = 1; i <= 20; i++) pred.advance(i * 1000 / 60, () => ({ steer: 0, accel: true, brake: false }));
  pred.setFrozen(true, 21 * 1000 / 60);
  const at = [pred.kart.x, pred.kart.z], ticks = pred.ticks;
  for (let i = 22; i <= 200; i++) {
    assert.equal(pred.advance(i * 1000 / 60, () => ({ steer: 1, accel: true, brake: false })), 0);
    if (i % 2 === 0) pred.onServer({ ...row0, car: ci, s: 0, x: row0.x + 3, vx: 0, vz: 0 }, 30, i * 1000 / 60);   // the server sits still
  }
  assert.deepEqual([pred.kart.x, pred.kart.z], at);
  assert.equal(pred.ticks, ticks);
  pred.setFrozen(false, 201 * 1000 / 60);
  assert.ok(pred.have);
  near(pred.kart.x, row0.x + 3, 0.01, 'resumed from the server state');
  assert.equal(pred.clockOff, 30 - pred.ticks);
  assert.equal(pred.advance(202 * 1000 / 60, () => ({ steer: 0, accel: true, brake: false })), 1);   // and runs again
});

/** simulate() with a pause: the server stops ticking for `len` ticks at `at`; the phone learns of it (and of the resume) `down` ticks
 *  later through the state message. Measures the shown kart against the server truth after the resume (from `settle` ticks on). */
function simulatePause(scName, { up, down, every = 2, at = 150, len = 240, settle = 45 }) {
  const sc = SANTA.scenarios.find((s) => s.name === scName);
  const row0 = Object.fromEntries(F.map((k, i) => [k, sc.rows[0][i]]));
  const ci = CAR.indexOf(sc.car);
  const inputs = []; for (const [n, st, b] of sc.runs) for (let i = 0; i < n; i++) inputs.push([st, b & 1, b & 2]);
  const server = new KartSim(model, ci); server.load({ ...row0, car: ci, s: 0 });
  const pred = new Predictor(model);
  pred.rttMs = (up + down) * (1000 / 60);
  pred.onServer({ ...row0, car: ci, s: 0 });
  const sent = [], inflight = [], srvAt = [[server.x, server.z]], shown = [];
  let st = 0, pp = 0, lastK = -1, latest = [0, 0, 0];
  const frozenServer = (t) => t >= at && t < at + len, frozenPhone = (t) => t >= at + down && t < at + len + down;
  for (let t = 0; st < inputs.length - up - 2 && t < inputs.length + len + 50; t++) {
    const now = (t + 1) * (1000 / 60);
    // the phone: one input per predicted tick (nothing is sent while it knows the game is paused)
    pred.setFrozen(frozenPhone(t), now);
    if (!frozenPhone(t)) { const inp = inputs[Math.min(pp, inputs.length - 1)]; sent.push({ at: t + up, inp }); pp++; }
    const n = pred.advance(now, () => { const inp = inputs[Math.min(pp - 1, inputs.length - 1)]; return { steer: inp[0], accel: inp[1], brake: inp[2] }; });
    // the server: the newest input that has arrived, one tick unless paused
    while (sent.length && sent[0].at <= t) latest = sent.shift().inp;
    if (!frozenServer(t)) { server.tick(...latest); st++; srvAt.push([server.x, server.z]); }
    if (t % every === 0) {
      const v = server.view();
      inflight.push({ k: st, at: t + down, me: { x: r2(v.x), y: r2(v.y), z: r2(v.z), h: Math.round(v.h * 1000) / 1000, vx: r2(v.vx), vy: r2(v.vy), vz: r2(v.vz), om: r2(v.om), gr: v.gr, dr: v.dr, bo: r2(v.bo), sf: v.sf, s: v.s, rt: v.rt, car: ci } });
    }
    while (inflight.length && inflight[0].at <= t) { const pk = inflight.shift(); if (pk.k < lastK) continue; lastK = pk.k; pred.onServer(pk.me, pk.k, now); }
    if (n > 0 || !frozenPhone(t)) shown.push({ t, st, x: pred.kart.x, z: pred.kart.z });
  }
  // after the resume has settled, the shown kart is the server's kart `up` server ticks later (as without a pause)
  const errs = [];
  for (const s of shown) if (s.t >= at + len + down + settle && s.st + up < srvAt.length) { const v = srvAt[s.st + up]; errs.push(Math.hypot(s.x - v[0], s.z - v[1])); }
  errs.sort((a, b) => a - b);
  return { n: errs.length, mean: errs.reduce((a, b) => a + b, 0) / Math.max(1, errs.length), p95: errs[Math.floor(errs.length * 0.95)] ?? 0, max: errs[errs.length - 1] ?? 0 };
}
for (const [label, cfg] of Object.entries({ 'direct (rtt 24 ms)': { up: 1, down: 1 }, 'relay (rtt 120 ms)': { up: 4, down: 3 } })) {
  for (const sc of ['slalom', 'drift']) {
    const r = simulatePause(sc, cfg);
    test(`pause and resume, ${label} ${sc}: shown vs server truth after the resume mean ${r.mean.toFixed(3)} p95 ${r.p95.toFixed(3)} m (${r.n} ticks)`, () => {
      assert.ok(r.n > 60, 'samples ' + r.n); assert.ok(r.p95 < 1.0, 'p95 ' + r.p95); assert.ok(r.max < 4.5, 'max ' + r.max);
    });
  }
}

if (process.argv.includes('--report')) for (const [l, s, r] of report) console.log(JSON.stringify({ net: l, scenario: s, shownVsIdeal: { mean: +r.mean.toFixed(3), p95: +r.p95.toFixed(3), max: +r.max.toFixed(3) }, replayMiss: r.miss }));

console.log(`\n${passed} passed, ${failed} failed`);
if (globalThis.__dbgp) { const a = globalThis.__dbgp; console.log("probe samples", a.length); for (let i = 0; i < a.length; i += Math.floor(a.length / 25)) console.log(a[i].map((v) => +v.toFixed(2)).join(" ")); }
process.exit(failed ? 1 : 0);
