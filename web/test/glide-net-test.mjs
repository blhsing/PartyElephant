// Glide Academy online, end to end over a real-ish network (web/test/glide-net-harness.mjs): the phone's own-glider prediction and
// stream playback against a stand-in server with the sim's hit rule, at 0 / 150 / 250 ms round trip with jitter, and with 1-3 s
// stalls that end in a burst (the Azure link).
//   1. hits agree with the picture: every hit was drawn in contact (within 5 cm) and every drawn contact was a hit (outside the
//      invulnerable blink), with the server judging the own glider on the phone's reported picture (GlideAcademy.ReportView);
//      the old rule (the server's own glider, `judgeDrawn: false`) is measured alongside for comparison;
//   2. the other gliders never step back and the playback clock never goes back (playclock.js).
//   node web/test/glide-net-test.mjs [--verbose]
import assert from 'node:assert/strict';
import { runGlideNet, hitSummary } from './glide-net-harness.mjs';

const verbose = process.argv.includes('--verbose');
let failures = 0;
const check = (name, fn) => { try { fn(); console.log('ok   ' + name); } catch (e) { failures++; console.log('FAIL ' + name + '\n     ' + (e && e.message)); } };
const STALLS = [[8000, 1000], [18000, 2000], [30000, 3000]];
const NETS = [
  { rtt: 0, jitter: 0, stalls: [] }, { rtt: 150, jitter: 30, stalls: [] }, { rtt: 250, jitter: 60, stalls: [] },
  { rtt: 150, jitter: 30, stalls: STALLS }, { rtt: 250, jitter: 60, stalls: STALLS },
];
const rows = [];
function measure(judgeDrawn, net) {
  const agg = { judged: [], cue: [] };
  let rem = { backSteps: 0, backCm: 0, clockBack: 0, clockJumps: 0 };
  for (const seed of [3, 4]) {
    const r = runGlideNet({ ...net, judgeDrawn, ms: 42000, seed, swarmEvery: 0.9 });
    agg.judged.push(...r.judged); agg.cue.push(...r.cue);
    rem = { backSteps: rem.backSteps + r.remote.backSteps, backCm: Math.max(rem.backCm, r.remote.backCm), clockBack: rem.clockBack + r.remote.clockBack, clockJumps: rem.clockJumps + r.remote.clockJumps };
  }
  const s = hitSummary(agg);
  rows.push({ rule: judgeDrawn ? 'picture' : 'server pos', rtt: net.rtt, jitter: net.jitter, stalls: net.stalls.length ? '1-3 s' : '', ...s, ...rem });
  if (verbose) for (const j of agg.judged) if ((j.hit && j.mPh > 0.05) || (!j.hit && !j.inv && j.mPh < -0.05)) console.log('     ', j.hit ? 'unfair' : 'lucky', j.T, j.mPh.toFixed(2));
  return { s, rem };
}
for (const net of NETS) {
  const label = `${net.rtt} ms ±${net.jitter}${net.stalls.length ? ', 1-3 s stalls' : ''}`;
  measure(false, net);
  const { s, rem } = measure(true, net);
  check(`${label}: hits only where the phone drew contact, and every drawn contact hits`, () => {
    assert.ok(s.judged > 50 && s.hits > 5, `judged ${s.judged}, hits ${s.hits}`);
    assert.equal(s.unfair, 0, `hits drawn clear (largest ${s.unfairMaxCm} cm)`);
    assert.equal(s.lucky, 0, 'drawn contacts not hit');
  });
  check(`${label}: other gliders never step back, the playback clock never goes back`, () => {
    assert.equal(rem.clockBack, 0, 'clock steps back');
    assert.ok(rem.backCm < 1, `largest backward step ${rem.backCm} cm (${rem.backSteps} frames)`);
  });
}
console.log('\nown glider at the judged tick (cm: drawn vs the server\'s position), hits drawn clear (unfair) / contacts not hit (lucky),');
console.log('the hit cue after the drawn contact (arrive: the sample with it reaches the phone; playback: the stream event), remote gliders:');
console.table(rows);
if (failures) { console.log(`${failures} failed`); process.exit(1); }
console.log('all passed');
