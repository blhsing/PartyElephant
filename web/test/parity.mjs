// Parity of the JS kart port with the C# sim: replays the scripted and autopilot drives of web/test/rally-vectors.json (made by
// tools/rally-phone) and reports the position error against the server's own-kart view, tick by tick. The vectors come in suites:
// one per built-in track plus a "lab" (Santa's Workshop Run with mud and slush added) and "lab-strips" (Toyland Circuit with one-way-against
// and two-way speed strips). Strip scenarios carry the sim's `strip` events (`ev`: [tick, code]) for the timing.
// node web/test/parity.mjs [--verbose]
import fs from 'node:fs';
import { TrackModel, wrapAngle } from '../play/js/rallytrack.js';
import { KartSim, CARS } from '../play/js/rallykart.js';
import { parseSanta } from '../play/js/santa.js';
import { buildElement, deckDown, trapOpen, platformCentre, platformVelocity, armEnd, ball, icicleState } from '../play/js/rallyelements.js';

const root = new URL('.', import.meta.url);
export const V = JSON.parse(fs.readFileSync(new URL('rally-vectors.json', root), 'utf8'));
export const F = ['x', 'y', 'z', 'h', 'vx', 'vy', 'vz', 'om', 'gr', 'dr', 'bo', 'sf', 's', 'd', 'rt', 's_', 'ce', 'st', 'pt', 'rl', 'yk', 'tb'];
export const CAR = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking'];
const row = (r) => Object.fromEntries(F.map((k, i) => [k, r[i]]));
/** The exact start state of a drive (x0: x, y, z, psi, vx, vy, vz, om as the sim holds them; the rows are rounded to 1 cm), over its first row. */
export const startOf = (sc) => { const r = row(sc.rows[0]), x = sc.x0; return x ? { ...r, x: x[0], y: x[1], z: x[2], h: x[3], vx: x[4], vy: x[5], vz: x[6], om: x[7] } : r; };

const models = {};
/** The track JSON of a suite: the shipped data file (the lab embeds its own). */
export function trackOf(suite) {
  return suite.track || JSON.parse(fs.readFileSync(new URL(`../play/data/rally/${suite.name}.json`, root), 'utf8'));
}
export function modelOf(suite) { return models[suite.name] || (models[suite.name] = new TrackModel(trackOf(suite))); }
export const suiteByName = (n) => V.suites.find((s) => s.name === n);

export function modelProbeError(suite) {
  const model = modelOf(suite);
  let ds = 0, dd = 0, dg = 0, bad = 0, badG = 0, dsl = 0, n = 0;
  for (const p of suite.probes) {
    const pc = model.pieces[p.piece];
    const tp = pc.project(p.x, p.z, -1, p.y == null ? NaN : p.y);
    ds = Math.max(ds, Math.abs(tp.s - p.s)); dd = Math.max(dd, Math.abs(tp.d - p.d)); n++;
    if (pc.surfaceAt(tp) !== p.sf || pc.hasGround(tp) !== p.hg || tp.section !== p.sec || pc.ceilingAt(tp) !== p.ce) bad++;
    if (p.hg) dg = Math.max(dg, Math.abs(pc.groundHeight(tp) - p.gh));
    dsl = Math.max(dsl, Math.abs(pc.slope(tp) - p.sl), Math.abs(pc.roadSlope(tp) - p.rsl));
    [0.5, 2.2, 5.1, 9.4].forEach((t, i) => { if (pc.hasGroundAt(tp, t) !== p.hgt[i]) badG++; });
    if (Math.abs(pc.platformVelocityAt(tp, 2.2) - p.pv) > 0.01) badG++;
  }
  return { suite: suite.name, n, ds, dd, dg, dsl, bad, badG, lengthErr: Math.abs(model.length - suite.length), pieces: model.pieces.length };
}

/** Element positions and motion (decks, trapdoors, platforms, blades, balls, icicles) against the C# functions. */
export function elementProbeError(suite) {
  const model = modelOf(suite);
  let pos = 0, mot = 0, bad = 0;
  for (const ep of suite.elemProbes) {
    const e = model.pieces[ep.piece].elements.find((x) => x.index === ep.idx);
    if (!e) { bad++; continue; }
    pos = Math.max(pos, Math.abs(e.s0 - ep.s0), Math.abs(e.s1 - ep.s1), Math.abs(e.cx - ep.cx), Math.abs(e.cy - ep.cy), Math.abs(e.cz - ep.cz), Math.abs(e.half - ep.half), Math.abs(e.reach - ep.reach));
    if (e.arms !== ep.arms) bad++;
    if (ep.mult != null && (Math.abs(e.mult - ep.mult) > 1e-6 || e.dir !== ep.dir || Math.abs(e.latMin - ep.latMin) > 1e-6 || Math.abs(e.latMax - ep.latMax) > 1e-6)) bad++;   // strip numbers
    for (const a of ep.at) {
      if (deckDown(e, a.t) !== a.dd || trapOpen(e, a.t) !== a.to) bad++;
      mot = Math.max(mot, Math.abs(platformCentre(e, a.t) - a.pc), Math.abs(platformVelocity(e, a.t) - a.pv));
      const [ex, ez] = armEnd(e, a.t, 0); mot = Math.max(mot, Math.abs(ex - a.ax), Math.abs(ez - a.az));
      const b = ball(e, a.t); if (!!b !== a.ball) bad++; else if (b) mot = Math.max(mot, Math.abs(b.x - a.bx), Math.abs(b.z - a.bz));
      const [ic] = icicleState(e, a.t); if (ic !== a.ic) bad++;
    }
  }
  return { suite: suite.name, n: suite.elemProbes.length, pos, mot, bad };
}

export function runScenarios(suite, verbose = false) {
  const model = modelOf(suite), out = [];
  for (const sc of suite.scenarios) {
    const stride = sc.stride || 1, rows = sc.rows.map(row), ci = CAR.indexOf(sc.car);
    const kart = new KartSim(model, ci); kart.seed = 4; kart.playerId = 100;
    if (sc.noObs) kart.noObstacles = true;                     // a drive the server ran without the roadside props
    kart.load({ ...startOf(sc), car: ci, s: 0 });
    if (sc.santa) kart.santa = parseSanta({ i: 0, t0: 0, t1: 0, p: null, g: sc.santa }).g;   // Santa's gifts on the road from tick 0
    let santaTaken = 0;
    const inputs = []; for (const [n, st, b] of sc.runs) for (let t = 0; t < n; t++) inputs.push([st, b & 1, b & 2]);
    let max = 0, sum = 0, n = 0, endErr = 0, firstBad = -1, maxH = 0, vergeTicks = 0, grBad = 0, rtBad = 0, sfBad = 0, maxBo = 0, maxS = 0, trick = 0, hits = 0, pads = 0, roofs = 0, routes = 0, maxAir = 0, ticks = 0;
    let stBad = 0, stOn = 0, stSrv = 0, maxSpd = 0;
    let poseSum = 0, poseN = 0, poseMax = 0;                    // body pitch + roll against the server (rad)
    const portEv = [];                                          // [tick, code] of the port's strip events
    for (let i = 1; i <= inputs.length; i++) {
      kart.tick(...inputs[i - 1]); ticks = i;
      for (const e of kart.events) { if (e === 'strip') portEv.push([i, kart.stripCode()]); if (e === 'trick') trick++; else if (e === 'hit') hits++; else if (e === 'pad') pads++; else if (e === 'roof') roofs++; else if (e === 'route') routes++; else if (e === 'santaGift') santaTaken++; }
      kart.events.length = 0;
      if (kart.state !== 'racing') break;
      if (kart.surface === 6) vergeTicks++;
      if (i % stride) continue;
      const r = rows[i / stride];
      if (!r) break;
      if (r.s >= 3) {                                             // the server's kart is falling or carried: not comparable any more
        // a fall a tick or two apart is still the same fall: run the port on (same inputs) to see when it goes
        for (let j = i + 1; j <= Math.min(inputs.length, i + 4) && kart.state === 'racing'; j++) { kart.tick(...inputs[j - 1]); kart.events.length = 0; ticks = j; }
        break;
      }
      const v = kart.view();
      const e = Math.hypot(kart.x - r.x, kart.z - r.z);
      max = Math.max(max, e); sum += e; n++; endErr = e;
      maxH = Math.max(maxH, Math.abs(kart.y - r.y));
      if (r.pt != null && r.tb !== 1) { const pe = Math.abs(kart.body.pitch - r.pt) + Math.abs(kart.body.roll - r.rl); poseSum += pe; poseN++; poseMax = Math.max(poseMax, pe); }
      if (e > 0.5 && firstBad < 0) firstBad = i;
      if (v.gr !== r.gr) grBad++;
      if (v.rt !== r.rt) rtBad++;
      if (v.sf !== r.sf) sfBad++;
      if (r.st != null) { if (v.st !== r.st) stBad++; if (v.st) stOn++; if (r.st) stSrv++; }
      maxSpd = Math.max(maxSpd, Math.abs(Math.hypot(kart.vx, kart.vz) - Math.hypot(r.vx, r.vz)));
      maxBo = Math.max(maxBo, Math.abs(v.bo - r.bo));
      maxS = Math.max(maxS, Math.abs(model.pieces[v.rt].masterS(kart.tp.s) - r.s_));
      if (!kart.grounded) maxAir = Math.max(maxAir, kart.y);
    }
    // the tick the server's kart starts to fall (state 3) against the tick the port leaves 'racing'
    const si = rows.findIndex((r) => r.s >= 3), srvFall = si < 0 ? -1 : si * stride;
    const portFall = kart.state !== 'racing' ? ticks : -1;
    // strip event timing: each server event against the nearest port event (ticks apart, null = none); and the count of each
    const evDt = (sc.ev || []).filter((e) => e[0] <= ticks).map(([tk, code]) => {
      let best = null; for (const [pt, pc] of portEv) if (pc === code && (best == null || Math.abs(pt - tk) < Math.abs(best))) best = pt - tk;
      return best;
    });
    out.push({ name: sc.name, ticks, stBad, stOn, stSrv, maxSpd, evSrv: (sc.ev || []).filter((e) => e[0] <= ticks).length, evPort: portEv.length, evDt, maxErr: max, meanErr: n ? sum / n : 0, endErr, maxYErr: maxH, firstOver50cm: firstBad, vergeTicks, srvFall, portFall, grBad, rtBad, sfBad, maxBo, maxS, trick, hits, pads, roofs, routes, santaTaken, srvTaken: sc.santaTaken ? sc.santaTaken.length : 0, samples: n, rtEnd: rows[rows.length - 1].rt, poseMean: poseN ? poseSum / poseN : 0, poseMax });
  }
  return out;
}

/** Two-kart drives (kart-to-kart contact): our kart on its inputs, the rival replayed from the C# sim's own path. */
export function runDuels(suite, withBumps = true) {
  const model = modelOf(suite), out = [];
  for (const sc of suite.duels || []) {
    const rows = sc.rows.map(row), rr = sc.rrows.map(row);
    const kart = new KartSim(model, CAR.indexOf(sc.car)); kart.seed = 4; kart.playerId = 100;
    kart.load({ ...startOf(sc), car: CAR.indexOf(sc.car), s: 0 });
    const rc = CAR.indexOf(sc.rcar), mass = CARS[rc].mass;
    let t = 0, bumps = 0;
    // sc.rx: the rival exactly as each substep's Collide met it on the server (after both karts stepped, before the solve; two per tick)
    if (withBumps && sc.rx) kart.rivals = (sub) => {
      const [x, y, z, h, vx, vz, w] = sc.rx[2 * t + sub];
      return [{ x, y, z, h, w, vx, vz, car: rc, mass }];
    };
    else if (withBumps) kart.rivals = (sub) => {
      // the rival as it was before this substep's contact: the C# step moves both, then separates them (its velocity: the tick's start for the
      // first substep, the tick's end for the second, which follows the first substep's contact)
      const a = rr[t], b = rr[Math.min(t + 1, rr.length - 1)], d = 1 / 120, v = sub === 0 ? a : b;
      const x = sub === 0 ? a.x + a.vx * d : b.x, z = sub === 0 ? a.z + a.vz * d : b.z, h = sub === 0 ? a.h + (a.om + (a.yk || 0)) * d : b.h;
      return [{ x, y: a.y, z, h, w: v.om + (v.yk || 0), vx: v.vx, vz: v.vz, car: rc, mass }];
    };
    let max = 0, sum = 0, n = 0, endErr = 0, srvMin = Infinity;
    const T = rows.length - 1;
    const at = (rs, k) => { let c = 0; for (const r of rs) { c += r[0]; if (k < c) return r; } return [0, 0, 0]; };
    for (t = 0; t < T; t++) {
      const [, steer, btn] = at(sc.runs, t);
      kart.tick(steer, btn & 1, btn & 2);
      bumps += kart.events.filter((e) => e === 'bump').length; kart.events.length = 0;
      if (kart.state !== 'racing') break;
      const r = rows[t + 1];
      if (r.s >= 3) break;      // the server owns the kart now (fell, or out of bounds and carried back): nothing to predict
      const e = Math.hypot(kart.x - r.x, kart.z - r.z);
      max = Math.max(max, e); sum += e; n++; endErr = e;
      srvMin = Math.min(srvMin, Math.hypot(r.x - rr[t + 1].x, r.z - rr[t + 1].z));
    }
    out.push({ name: sc.name, ticks: t, maxErr: max, meanErr: n ? sum / n : 0, endErr, bumps, closest: srvMin });
  }
  return out;
}

if (process.argv[1] && process.argv[1].endsWith('parity.mjs')) {
  const verbose = process.argv.includes('--verbose');
  for (const suite of V.suites) {
    console.log(`== ${suite.name}`);
    console.log('model', modelProbeError(suite), 'elements', elementProbeError(suite));
    if (suite.duels.length) for (const bm of [false, true]) { console.log(bm ? 'duels with bumps' : 'duels without bumps'); for (const r of runDuels(suite, bm)) console.log(' ', r.name.padEnd(18), `max ${r.maxErr.toFixed(3)} m mean ${r.meanErr.toFixed(3)} m end ${r.endErr.toFixed(3)} m bumps ${r.bumps} closest ${r.closest.toFixed(2)}`); }
    for (const r of runScenarios(suite)) console.log((r.srvFall >= 0 || r.portFall >= 0 ? `[fall srv ${r.srvFall} port ${r.portFall}] ` : '') + r.name.padEnd(22), `ticks ${r.ticks}`.padEnd(11), `max ${r.maxErr.toFixed(3)} m  mean ${r.meanErr.toFixed(3)} m  end ${r.endErr.toFixed(3)} m  maxY ${r.maxYErr.toFixed(3)}  >0.5m at ${r.firstOver50cm}  gr ${r.grBad} rt ${r.rtBad} sf ${r.sfBad}  bo ${r.maxBo.toFixed(2)}  s_ ${r.maxS.toFixed(2)}${r.evSrv || r.evPort || r.stSrv ? `  st ${r.stBad}/${r.samples} ev ${r.evSrv}/${r.evPort} dt ${JSON.stringify(r.evDt)}` : ''}${verbose ? `  trick ${r.trick} hit ${r.hits} pad ${r.pads} roof ${r.roofs} route ${r.routes}` : ''}`);
  }
}
