// Parity of the JS kart port with the C# sim: replays the scripted drives of web/test/rally-vectors.json (made by
// tools/rally-phone) and reports the position error against the server's own-kart view, tick by tick.
// node web/test/parity.mjs [--verbose]
import fs from 'node:fs';
import { TrackModel } from '../play/js/rallytrack.js';
import { KartSim, CARS } from '../play/js/rallykart.js';

const root = new URL('.', import.meta.url);
const track = JSON.parse(fs.readFileSync(new URL('../play/data/rally/toyland.json', root), 'utf8'));
const V = JSON.parse(fs.readFileSync(new URL('rally-vectors.json', root), 'utf8'));
const model = new TrackModel(track);
const F = ['x', 'y', 'z', 'h', 'vx', 'vy', 'vz', 'om', 'gr', 'dr', 'bo', 'sf', 's', 'd'];
const row = (r) => Object.fromEntries(F.map((k, i) => [k, r[i]]));
const CAR = ['dasher', 'gingersnap', 'snowplow', 'cometsled', 'windup', 'bigstocking'];

export function modelProbeError() {
  let ds = 0, dd = 0, dg = 0, bad = 0;
  for (const p of V.probes) {
    const tp = model.project(p.x, p.z, -1);
    ds = Math.max(ds, Math.abs(tp.s - p.s)); dd = Math.max(dd, Math.abs(tp.d - p.d));
    if (model.surfaceAt(tp) !== p.sf || model.hasGround(tp) !== p.hg) bad++;
    if (p.hg) dg = Math.max(dg, Math.abs(model.groundHeight(tp) - p.gh));
  }
  return { ds, dd, dg, bad, lengthErr: Math.abs(model.length - V.length) };
}

export function runScenarios(verbose = false) {
  const out = [];
  for (const sc of V.scenarios) {
    const rows = sc.rows.map(row);
    const kart = new KartSim(model, CAR.indexOf(sc.car));
    kart.load({ ...rows[0], car: CAR.indexOf(sc.car), s: 0 });
    let i = 0, max = 0, sum = 0, n = 0, endErr = 0, firstBad = -1, maxH = 0;
    let stop = rows.length, vergeTicks = 0;
    for (const [ticks, steer, btn] of sc.runs) {
      for (let t = 0; t < ticks; t++) {
        kart.tick(steer, btn & 1, btn & 2);
        i++;
        if (kart.state !== 'racing') { stop = Math.min(stop, i); break; }
        const r = rows[i];
        if (kart.surface === 6) vergeTicks++;
        const e = Math.hypot(kart.x - r.x, kart.z - r.z);
        max = Math.max(max, e); sum += e; n++; endErr = e;
        maxH = Math.max(maxH, Math.abs(kart.y - r.y));
        if (e > 0.5 && firstBad < 0) firstBad = i;
      }
      if (kart.state !== 'racing') break;
    }
    // the tick the server's kart starts to fall (state 3) against the tick the port leaves 'racing'
    const srvFall = rows.findIndex((r) => r.s >= 3);
    out.push({ name: sc.name, ticks: i, maxErr: max, meanErr: n ? sum / n : 0, endErr, maxYErr: maxH, firstOver50cm: firstBad, vergeTicks, srvFall, portFall: kart.state !== 'racing' ? i : -1 });
  }
  return out;
}

/** Two-kart drives (kart-to-kart contact): our kart on its inputs, the rival replayed from the C# sim's own path. */
export function runDuels(withBumps = true) {
  const out = [];
  for (const sc of V.duels || []) {
    const rows = sc.rows.map(row), rr = sc.rrows.map(row);
    const kart = new KartSim(model, CAR.indexOf(sc.car));
    kart.load({ ...rows[0], car: CAR.indexOf(sc.car), s: 0 });
    const mass = CARS[CAR.indexOf(sc.rcar)].mass;
    let t = 0, bumps = 0;
    if (withBumps) kart.rivals = (sub) => {
      // the rival as it was before this tick's contact: the C# step moves both, then separates them
      const a = rr[t], b = rr[Math.min(t + 1, rr.length - 1)], f = (sub + 1) / 2;
      return [{ x: a.x + (b.x - a.x) * f, y: a.y, z: a.z + (b.z - a.z) * f, vx: a.vx, vz: a.vz, mass }];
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
      const e = Math.hypot(kart.x - r.x, kart.z - r.z);
      max = Math.max(max, e); sum += e; n++; endErr = e;
      srvMin = Math.min(srvMin, Math.hypot(r.x - rr[t + 1].x, r.z - rr[t + 1].z));
    }
    out.push({ name: sc.name, ticks: t, maxErr: max, meanErr: n ? sum / n : 0, endErr, bumps, closest: srvMin });
  }
  return out;
}

if (process.argv[1] && process.argv[1].endsWith('parity.mjs')) {
  console.log('model', modelProbeError());
  for (const bm of [false, true]) { console.log(bm ? 'duels with bumps' : 'duels without bumps'); for (const r of runDuels(bm)) console.log(' ', r.name.padEnd(18), `max ${r.maxErr.toFixed(3)} m mean ${r.meanErr.toFixed(3)} m end ${r.endErr.toFixed(3)} m bumps ${r.bumps} closest ${r.closest.toFixed(2)}`); }
  for (const r of runScenarios()) console.log((r.srvFall >= 0 || r.portFall >= 0 ? `[fall srv ${r.srvFall} port ${r.portFall}] ` : '') + r.name.padEnd(14), `ticks ${r.ticks}`.padEnd(11), `max ${r.maxErr.toFixed(3)} m  mean ${r.meanErr.toFixed(3)} m  end ${r.endErr.toFixed(3)} m  maxY ${r.maxYErr.toFixed(3)}  >0.5m at ${r.firstOver50cm}`);
}
