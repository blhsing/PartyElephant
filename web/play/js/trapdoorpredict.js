// Party Elephant phone page: Trapdoor Twirl's own-player prediction (no DOM; node-tested by web/test/predict-test.mjs). Glues the generic
// predictor (ownpredict.js) to the movement port (trapdoorphys.js), the server's `view` messages (TrapdoorView: `ak`, `an`, `mx`) and the
// 3D view's own-avatar hook (trapdoor3d.js setOwn):
//   const own = trapdoorOwnPredictor({ meId, running: () => bool });
//   own.input(seq, packet)   every `in` sent;   own.view(msg, now)   every server view;   trapdoor3d: setOwn(own)
// The player walks and lunges at once on the stick and the shove button; the server's samples correct it (blended). On a tilted flap,
// in the air after a fling, falling or out (states 4 / 5 / 2 / 3) the server owns the player: the view shows the server's player, eased
// in from where the predicted one was (no fall is ever shown before the server's). Pushing and shove hits are the server's too.
import { OwnPredictor, Ease } from './ownpredict.js';
import { trapStep } from './trapdoorphys.js';

export function trapdoorOwnPredictor(opts = {}) {
  const running = opts.running || (() => true);
  let meId = opts.meId ?? null, ids = null, ro = 7, lastS = 0, last = null;
  const env = { ro: 7, fa: 0, a: 0, k: 1, w: Math.PI / 2 };
  const pred = new OwnPredictor({
    step: (s, inp) => trapStep(s, inp, env),
    pos: (s) => [s.x, s.z], vis: ['x', 'z', 'vx', 'vz', 'yaw'], ang: ['yaw'],
    snapDist: opts.snapDist ?? 1.5, blendMs: opts.blendMs ?? 150,
  });
  const ease = new Ease(150, 3);
  return {
    pred,
    setMe(id) { meId = id; },
    input(seq, pkt) { pred.input(seq, pkt); },
    /** A server `view` (TrapdoorView, the raw message). */
    view(m, now) {
      if (!m || !Array.isArray(m.p)) return;
      if (Array.isArray(m.ids)) { ids = m.ids; if (typeof m.ro === 'number') ro = m.ro; }
      const tk = typeof m.n === 'number' ? m.n : m.k | 0;
      if (pred.lastTk >= 0 && tk < pred.lastTk - 30) pred.reset();          // the sim restarted (practice -> the round)
      env.ro = ro; env.fa = (m.fa || 0) / 1000; env.a = (m.a || 0) / 1000; env.k = Math.max(1, m.sk | 0); env.w = (m.sw || 1571) / 1000;
      if (!ids || meId == null || typeof m.ak !== 'number' || !Array.isArray(m.mx)) return;
      const j = ids.indexOf(meId);
      if (j < 0) return;
      const P = m.p, o = j * 5, X = m.mx;
      lastS = P[o + 4];
      if (lastS <= 1) {
        const st = { x: P[o] / 100, z: P[o + 1] / 100, yaw: P[o + 3] / 1000, vx: X[0] / 100, vz: X[1] / 100, kbx: X[2] / 100, kbz: X[3] / 100,
          lunge: X[4], ldx: X[5] / 1000, ldz: X[6] / 1000, cd: X[7], stagger: X[8], pb: X[9] };
        pred.server(st, m.ak, m.an | 0, tk, now, !pred.have && last ? { shownBefore: last } : {});
      } else if (pred.have) {                                                 // the server's from now on (a flap, a fling, a fall)
        ease.from(last, ['x', 'z'], now);
        pred.reset(); pred.lastTk = tk;
      }
    },
    /** trapdoor3d hook: the own player to draw, in the view's axes (z = -sim z); null = the stream's as it is. */
    own(now, streamMe) {
      pred.setFrozen(!running());
      pred.advance(now);
      const s = pred.shown();
      if (s) {
        last = { x: s.x, z: s.z, vx: s.vx, vz: s.vz, yaw: s.yaw };
        return { x: s.x, y: 0, z: -s.z, yaw: s.yaw, s: s.vx * s.vx + s.vz * s.vz > 0.25 ? 1 : 0, jump: false };
      }
      if (!streamMe) return null;
      const e = ease.apply({ x: streamMe.x, z: -streamMe.z }, now, (a, b) => Math.hypot(a.x - b.x, a.z - b.z));
      last = { x: e.x, z: e.z, yaw: streamMe.yaw };
      return { x: e.x, z: -e.z };
    },
    stats() { return pred.errorStats(); },
  };
}
