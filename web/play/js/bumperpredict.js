// Party Elephant phone page: Bumper Bash's own-ball prediction (no DOM; node-tested by web/test/predict-test.mjs). Glues the generic
// predictor (ownpredict.js) to the movement port (bumperphys.js), the server's `view` messages (BumperView: `tk`, `ak`, `an`, `mx`) and the
// 3D view's hook (bumper3d.js setPredict):
//   const own = bumperOwnPredictor({ running: () => bool });
//   own.input(seq, packet)   every `in` sent;   own.view(msg, now)   every server view;   bumper3d: setPredict(own)
// The ball rolls, charges and dashes at once on the stick and the dash button; the server's samples correct it. Collisions with other
// balls are the server's: a bump shows when its sample arrives (blended, or snapped when it moved the ball more than 1.5 m). Popped up,
// falling or out (states 4 / 2 / 3) the server owns the ball: the view shows the server's ball, eased in from the predicted one; a fall
// off the ice is never shown before the server's (the predicted ball just rolls on over the rim until the server says it fell).
import { OwnPredictor, Ease } from './ownpredict.js';
import { bumperStep, chargeLevel } from './bumperphys.js';

export function bumperOwnPredictor(opts = {}) {
  const running = opts.running || (() => true);
  let meId = opts.meId ?? null, lastS = 0, last = null;
  const pred = new OwnPredictor({
    step: (s, inp) => bumperStep(s, inp),
    pos: (s) => [s.x, s.z], vis: ['x', 'z', 'vx', 'vz'],
    snapDist: opts.snapDist ?? 1.5, blendMs: opts.blendMs ?? 150,
  });
  const ease = new Ease(150, 3);
  return {
    pred,
    setMe(id) { meId = id; },
    input(seq, pkt) { pred.input(seq, pkt); },
    /** A server `view` (BumperView, the raw message). */
    view(m, now) {
      if (!m || !Array.isArray(m.b)) return;
      const tk = typeof m.tk === 'number' ? m.tk : typeof m.k === 'number' ? m.k : null;
      if (tk == null) return;
      if (pred.lastTk >= 0 && tk < pred.lastTk - 120) pred.reset();          // a new round or a restarted sim
      if (meId == null || typeof m.ak !== 'number' || !Array.isArray(m.mx)) return;
      const row = m.b.find((a) => Array.isArray(a) && a[0] === meId);
      if (!row) return;
      lastS = row[1] | 0;
      const X = m.mx;
      if (lastS <= 1) {
        const st = { x: X[0] / 1000, z: X[1] / 1000, vx: X[2] / 1000, vz: X[3] / 1000, wx: X[4] / 100, wy: X[5] / 100, wz: X[6] / 100,
          cd: X[7], cdLen: X[8], act: X[9], charge: X[10], held: !!X[11], since: X[12], seen: m.ak };
        pred.server(st, m.ak, m.an | 0, tk, now, !pred.have && last ? { shownBefore: last } : {});
      } else if (pred.have) {                                                 // popped, falling, out: the server's from now on
        ease.from(last, ['x', 'z'], now);
        pred.reset(); pred.lastTk = tk;
      }
    },
    /** bumper3d hook: the own ball to draw, in the view's axes (z = -sim z); null = the stream's as it is. */
    own(now, streamMe) {
      pred.setFrozen(!running());
      pred.advance(now);
      const s = pred.shown();
      if (s) {
        last = { x: s.x, z: s.z, vx: s.vx, vz: s.vz };
        const c = pred.cur;
        return { x: s.x, y: 0.6, z: -s.z, vx: s.vx, vz: -s.vz, s: c.act > 0 ? 1 : 0, d: 1 - c.cd / Math.max(1, c.cdLen), c: chargeLevel(c.charge) };
      }
      if (!streamMe || streamMe.x == null) return null;
      const e = ease.apply({ x: streamMe.x, z: -streamMe.z }, now, (a, b) => Math.hypot(a.x - b.x, a.z - b.z));
      last = { x: e.x, z: e.z };
      return { x: e.x, z: -e.z };
    },
    stats() { return pred.errorStats(); },
  };
}
