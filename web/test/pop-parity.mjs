// Parity of the JS Jingle Pop kart port (web/play/js/popmodel.js, popkart.js) with the C# sim: replays the scripted drives of web/test/pop-vectors.json
// (made by tools/pop-phone) and reports the position error against the server's own-kart view, plus the model probes (GroundAt, SurfaceAt,
// BlockedBelow, solids, element motion) and the tick of every pad, drum, strip, hazard, smash and gift event.
// node web/test/pop-parity.mjs [--verbose] [--suite p12]
import fs from 'node:fs';
import { PopModel, PopDyn, trainCarAngles } from '../play/js/popmodel.js';
import { PopKartSim } from '../play/js/popkart.js';
import { ball, icicleState } from '../play/js/rallyelements.js';
import { armEndOf } from '../play/js/popmodel.js';

const root = new URL('.', import.meta.url);
export const V = JSON.parse(fs.readFileSync(new URL('pop-vectors.json', root), 'utf8'));
export const ARENA = JSON.parse(fs.readFileSync(new URL('../play/data/pop/snow-globe.json', root), 'utf8'));
export const F = ['x', 'y', 'z', 'h', 'vx', 'vy', 'vz', 'om', 'gr', 'dr', 'bo', 'sf', 's', 'b', 'iv', 'st', 'sk', 'gc', 'gh', 'pt', 'rl', 'yk', 'tb'];
export const CAR = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking'];
const row = (r) => Object.fromEntries(F.map((k, i) => [k, r[i]]));
export const modelOf = (suite) => new PopModel(ARENA, suite.players);

export function modelProbeError(suite) {
  const m = modelOf(suite), dyn = new PopDyn(m);
  let dy = 0, bad = 0;
  for (const p of suite.probes) {
    dyn.t = p.t;
    const g = m.groundAt(p.x, p.z, p.yq, dyn);
    if (g.has !== p.has) { bad++; continue; }
    if (g.has) { dy = Math.max(dy, Math.abs(g.y - p.y)); if (g.kind !== p.kind || g.index !== p.idx || m.surfaceAt(p.x, p.z, g.y, g) !== p.sf) bad++; }
    if (m.blockedBelow(p.x, p.z, p.yq) !== p.bb) bad++;
  }
  return { suite: suite.name, n: suite.probes.length, dy, bad, elements: m.elements.length === suite.elements, solids: m.solids.length === suite.solids, boxes: m.boxes.length === suite.boxes };
}
export function elementProbeError(suite) {
  const m = modelOf(suite);
  let pos = 0, mot = 0, bad = 0;
  for (const ep of suite.elemProbes) {
    const e = m.elements[ep.idx];
    if (!e || e.kind !== ep.kind) { bad++; continue; }
    pos = Math.max(pos, Math.abs(e.y - ep.y), Math.abs(e.reach - ep.reach));
    if (e.arms !== ep.arms) bad++;
    for (const a of ep.at) {
      const [ex, ez] = armEndOf(e, a.t, 0); mot = Math.max(mot, Math.abs(ex - a.ax), Math.abs(ez - a.az));
      const b = ball(e, a.t); if (!!b !== a.ball) bad++; else if (b) mot = Math.max(mot, Math.abs(b.x - a.bx), Math.abs(b.z - a.bz));
      if (icicleState(e, a.t)[0] !== a.ic) bad++;
      if (e.kind === 'train') { const c = trainCarAngles(e.data, a.t); c.forEach((v, i) => { mot = Math.max(mot, Math.abs(v - a.cars[i])); }); }
    }
  }
  for (const sp of suite.solidProbes) {
    const s = m.solids[sp.i];
    for (const a of sp.p) { const [x, z, h] = m.solidPose(s, a.t); mot = Math.max(mot, Math.abs(x - a.x), Math.abs(z - a.z), Math.abs(h - a.h)); }
  }
  return { suite: suite.name, n: suite.elemProbes.length, pos, mot, bad };
}

const EVN = new Set(['pad', 'drum', 'strip', 'hazard', 'smash', 'gift', 'train']);
export function runScenario(suite, sc, model = modelOf(suite)) {
  const dyn = new PopDyn(model), rows = sc.rows.map(row), ci = CAR.indexOf(sc.car), stride = sc.stride || 1;
  const kart = new PopKartSim(model, dyn, ci); kart.seed = 4; kart.playerId = 100;
  kart.load({ ...rows[0], car: ci }); kart.clock = sc.clock0;
  const inputs = []; for (const [n, st, b] of sc.runs) for (let t = 0; t < n; t++) inputs.push([st, b & 1, b & 2, b & 4]);
  const shakeAt = sc.ev.filter((e) => e.k === 'shake').map((e) => e.t), dynAt = new Map(sc.dyn.map((d) => [d.t, d]));
  let max = 0, sum = 0, n = 0, endErr = 0, firstBad = -1, ticks = 0, maxY = 0, grBad = 0, sfBad = 0, poseSum = 0, poseMax = 0;
  const portEv = [];
  const d0 = dynAt.get(0); if (d0) dyn.setLists(d0.br, d0.sg, d0.gs);
  for (let i = 1; i <= inputs.length; i++) {
    const d = dynAt.get(i - 1); if (d && i > 1) dyn.setLists(d.br, d.sg, d.gs);
    if (shakeAt.includes(i)) kart.shakeTicks = 301;
    kart.tick(...inputs[i - 1]); ticks = i;
    for (const e of kart.events) if (EVN.has(e)) portEv.push({ t: i, k: e });
    kart.events.length = 0;
    if (kart.state === 'lost') break;
    if (i % stride) continue;
    const r = rows[i / stride];
    if (!r || r.s >= 3 && r.s !== 7) break;
    const e = Math.hypot(kart.x - r.x, kart.z - r.z);
    max = Math.max(max, e); sum += e; n++; endErr = e; maxY = Math.max(maxY, Math.abs(kart.y - r.y));
    if (e > 0.5 && firstBad < 0) firstBad = i;
    const v = kart.view();
    if (v.gr !== r.gr) grBad++;
    if (v.sf !== r.sf && r.gr) sfBad++;
    if (r.pt != null && r.tb !== 1) { const pe = Math.abs(kart.body.pitch - r.pt) + Math.abs(kart.body.roll - r.rl); poseSum += pe; poseMax = Math.max(poseMax, pe); }
  }
  const srvFall = (() => { const i = rows.findIndex((r) => r.s >= 3 && r.s !== 7); return i < 0 ? -1 : i * stride; })();
  const sev = sc.ev.filter((e) => EVN.has(e.k) && e.t <= ticks);
  const dts = sev.map((e) => { let best = null; for (const p of portEv) if (p.k === e.k && (best == null || Math.abs(p.t - e.t) < Math.abs(best))) best = p.t - e.t; return best; });
  return { name: sc.name, ticks, max, mean: n ? sum / n : 0, endErr, maxY, firstBad, grBad, sfBad, srvFall, portFall: kart.state === 'lost' ? ticks : -1, evSrv: sev.length, evPort: portEv.length, evDt: dts, poseMean: n ? poseSum / n : 0, poseMax };
}

if (process.argv[1] && process.argv[1].endsWith('pop-parity.mjs')) {
  const verbose = process.argv.includes('--verbose'), only = process.argv.includes('--suite') ? process.argv[process.argv.indexOf('--suite') + 1] : null;
  for (const suite of V.suites) {
    if (only && suite.name !== only) continue;
    console.log(`== ${suite.name} (${suite.players} players)`);
    console.log('model', modelProbeError(suite), 'elements', elementProbeError(suite));
    const model = modelOf(suite); let sumMean = 0, k = 0, worst = 0, worstName = '';
    for (const sc of suite.scenarios) {
      const r = runScenario(suite, sc, model);
      sumMean += r.mean; k++; if (r.mean > worst) { worst = r.mean; worstName = r.name; }
      if (verbose || r.mean > 0.15 || r.max > 1 || r.evDt.some((d) => d == null || d !== 0)) console.log((r.srvFall >= 0 || r.portFall >= 0 ? `[fall srv ${r.srvFall} port ${r.portFall}] ` : '') + r.name.padEnd(30), `ticks ${r.ticks}`.padEnd(11), `max ${r.max.toFixed(3)} mean ${r.mean.toFixed(3)} end ${r.endErr.toFixed(3)} y ${r.maxY.toFixed(2)} >0.5m at ${r.firstBad} gr ${r.grBad} sf ${r.sfBad}${r.evSrv || r.evPort ? ` ev ${r.evSrv}/${r.evPort} dt ${JSON.stringify(r.evDt)}` : ''}`);
    }
    console.log(`${suite.scenarios.length} scenarios, mean of means ${(sumMean / k).toFixed(3)} m, worst mean ${worst.toFixed(3)} m (${worstName})`);
  }
}
