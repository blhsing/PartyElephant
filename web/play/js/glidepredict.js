// Party Elephant phone page: Glide Academy's own-glider prediction (no DOM; node-tested by web/test/predict-test.mjs). Glues the generic
// predictor (ownpredict.js) to the glider physics port (glidephys.js), the server's `view` messages (GlidePhoneView: `ak`, `an`, `mv`)
// and the 3D view's own-avatar hook (glide3d.js setOwn):
//   const own = glideOwnPredictor({ running: () => bool, practice: () => bool });
//   own.input(seq, packet)   every `in` sent;   own.view(msg, now)   every server view;   glide3d: setOwn(own)
// The own glider flies at once on the player's tilt; the server's samples correct it (blended, see ownpredict.js). While the glider is
// falling or out (state 2 / 3) the server owns it: the view shows the server's glider, eased in from where the predicted one was.
// The swarms are drawn on the predicted glider's clock (clock()), so the glider passes them where the server will have it.
import { OwnPredictor, Ease } from './ownpredict.js';
import { glideStep, radiusAt, rollOf, pitchOf } from './glidephys.js';

export function glideOwnPredictor(opts = {}) {
  const running = opts.running || (() => true);
  const practice = opts.practice || (() => false);
  let r0 = null, rNow = 4, lastS = 0, last = null;
  const radius = (tick) => (r0 != null ? radiusAt(r0, tick, practice()) : rNow);
  const pred = new OwnPredictor({
    step: (s, inp, tick) => glideStep(s, inp, radius(tick)),
    pos: (s) => [s.x, s.y], vis: ['x', 'y', 'vx', 'vy'],
    snapDist: opts.snapDist ?? 1.5, blendMs: opts.blendMs ?? 150,
  });
  const ease = new Ease(150, 3);
  return {
    pred,
    input(seq, pkt) { pred.input(seq, pkt); },
    /** A server `view` (GlidePhoneView, the raw message). */
    view(m, now) {
      if (!m) return;
      if (typeof m.r0 === 'number') r0 = m.r0 / 100;
      if (typeof m.r === 'number') rNow = m.r / 100;
      const tk = typeof m.tk === 'number' ? m.tk : m.k | 0;
      if (pred.lastTk >= 0 && tk < pred.lastTk - 30) pred.reset();          // a new round (practice -> game)
      if (typeof m.me !== 'number' || m.me < 0 || typeof m.ak !== 'number' || !Array.isArray(m.g)) return;
      const G = m.g;
      let o = -1;
      for (let i = 0; i + 7 < G.length; i += 8) if (G[i] === m.me) { o = i; break; }
      if (o < 0) return;
      lastS = G[o + 7];
      if (lastS <= 1) {
        const mv = Array.isArray(m.mv) ? m.mv : [0, 0];
        const st = { x: G[o + 1] / 100, y: G[o + 2] / 100, vx: mv[0] / 100, vy: mv[1] / 100 };
        pred.server(st, m.ak, m.an | 0, tk, now, !pred.have && last ? { shownBefore: last } : {});
      } else if (pred.have) {                                                // falling / out: the server's glider from now on
        ease.from(last, ['x', 'y'], now);
        pred.reset(); pred.lastTk = tk;
      }
    },
    /** glide3d hook: the own glider to draw (null = the stream's as it is). */
    own(now, streamMe) {
      pred.setFrozen(!running());
      pred.advance(now);
      const s = pred.shown();
      if (s) { last = { x: s.x, y: s.y, vx: s.vx, vy: s.vy }; return { x: s.x, y: s.y, z: 0, rl: rollOf(s.vx), pt: pitchOf(s.vy), s: lastS }; }
      if (!streamMe) return null;
      const e = ease.apply({ x: streamMe.x, y: streamMe.y, z: streamMe.z || 0 }, now);
      last = { x: e.x, y: e.y };
      return { x: e.x, y: e.y };
    },
    /** glide3d hook: the server tick to draw the swarms at (the predicted glider's), null when not predicting. */
    clock(now) { pred.setFrozen(!running()); pred.advance(now); return pred.have ? pred.serverTick() : null; },
    stats() { return pred.errorStats(); },
  };
}
