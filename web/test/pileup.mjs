// Bump-prediction measurement in a 36-kart pack: replays a drive made by the C# sim (tools/rally-phone --pileup, see there) through
// the phone predictor with simulated latency, with kart-to-kart prediction on and off.
//   dotnet run --project tools/rally-phone -- . --pileup 2400 1 1     (and 2400 4 1)      then      node web/test/pileup.mjs
import fs from 'node:fs';
import { TrackModel } from '../play/js/rallytrack.js';
import { Predictor, OthersStream, parseView } from '../play/js/rallydrive.js';

const root = new URL('.', import.meta.url);
const model = new TrackModel(JSON.parse(fs.readFileSync(new URL('../play/data/rally/santa-workshop-run.json', root), 'utf8')));
const MEF = ['x', 'y', 'z', 'h', 'vx', 'vy', 'vz', 'om', 'gr', 'dr', 'bo', 'sf', 's', 'd', 'car', 'gh', 'rt'];
const mkView = (f) => ({ k: f.t, me: Object.fromEntries(MEF.map((k, i) => [k, f.me[i]])), near: f.near.map((a) => ({ id: a[0], x: a[1], y: a[2], z: a[3], h: a[4], sp: a[5], s: a[6], car: a[7], gh: a[8] })) });

export function havePileup(up, v = '') { return fs.existsSync(new URL(`rally-pileup-u${up}${v}.json`, root)); }

/** net: { down (ticks), every, jitter, loss, seed }. Reports shown-vs-server-truth error (m) after the ghost start. */
export function runPileup(up, bumps, { v = '', down = 1, every = 2, jitter = 0, loss = 0, seed = 3, from = 300 } = {}) {
  const D = JSON.parse(fs.readFileSync(new URL(`rally-pileup-u${up}${v}.json`, root), 'utf8'));
  const F = D.frames, pred = new Predictor(model), others = new OthersStream();
  pred.rttMs = (up + down) * (1000 / 60);
  if (bumps) pred.rivals = others;
  let rnd = seed; const rand = () => (rnd = (rnd * 1664525 + 1013904223) >>> 0) / 4294967296;
  const inflight = []; let lastK = -1; const errs = []; let sn0 = 0, fo0 = 0;
  for (let t = 0; t < F.length; t++) {
    const now = (t + 1) * (1000 / 60), f = F[t];
    if (t % every === 0 && rand() >= loss) inflight.push({ at: t + down + Math.floor(rand() * (jitter + 1)), v: parseView(mkView(f)) });
    pred.advance(now, () => ({ steer: f.st, accel: f.btn & 1, brake: (f.btn & 2) !== 0 }));
    inflight.sort((a, b) => a.at - b.at || a.v.k - b.v.k);
    while (inflight.length && inflight[0].at <= t) {
      const pk = inflight.shift(); if (pk.v.k <= lastK) continue; lastK = pk.v.k;
      others.feed(pk.v, now); pred.onServer(pk.v.me, pk.v.k, now);
    }
    if (t === from) { sn0 = pred.stats.snaps; fo0 = pred.stats.follow || 0; }
    if (t >= from && pred.have && !pred.serverOwned) {
      const w = F[Math.min(t + up, F.length - 1)].me;       // the server's own kart when this tick's input has reached it
      errs.push(Math.hypot(pred.kart.x - w[0], pred.kart.z - w[2]));
    }
  }
  errs.sort((a, b) => a - b);
  const mean = errs.reduce((a, b) => a + b, 0) / errs.length;
  return { mean, p50: errs[errs.length >> 1], p95: errs[Math.floor(errs.length * 0.95)], max: errs[errs.length - 1], snaps: pred.stats.snaps - sn0, follow: (pred.stats.follow || 0) - fo0, n: errs.length };
}

if (process.argv[1] && process.argv[1].endsWith('pileup.mjs')) {
  const nets = { 'direct (rtt 33 ms)': [1, { down: 1 }], 'relay (rtt ~120 ms, jitter, 5% loss)': [4, { down: 3, jitter: 3, loss: 0.05 }] };
  for (const v of ['', 'r']) for (const [label, [up, cfg]] of Object.entries(nets)) {
    if (!havePileup(up, v)) { console.log('missing rally-pileup-u' + up + v + '.json'); continue; }
    for (const bumps of [false, true]) { const r = runPileup(up, bumps, { ...cfg, v }); console.log((v ? 'ramming ' : 'racing  ') + label.padEnd(38), bumps ? 'bumps on ' : 'bumps off', `mean ${r.mean.toFixed(2)} p50 ${r.p50.toFixed(2)} p95 ${r.p95.toFixed(2)} max ${r.max.toFixed(2)} m  snaps ${r.snaps}  follow-samples ${r.follow}`); }
  }
}
