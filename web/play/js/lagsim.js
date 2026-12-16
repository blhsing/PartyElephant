// Party Elephant phone page: simulated network lag for feeling the own-avatar prediction (ownpredict.js) on a fast link.
//   ?lag=250            round trip of 250 ms added (half each way) to the `in` packets going up and to every message coming down
//   ?lag=250&jitter=60  plus up to ±60 ms of random jitter per message (the order is kept, as on a WebSocket)
// Off without `lag` (the default): nothing is wrapped. Used by app.js only.
export function lagSim(qs, rnd = Math.random) {
  const rtt = qs ? +qs.get('lag') : 0;
  if (!(rtt > 0)) return null;
  const jit = Math.max(0, +(qs.get('jitter') || 0));
  const lane = () => {
    let lastAt = 0;
    return (fn) => {
      const now = performance.now();
      const at = Math.max(lastAt, now + rtt / 2 + (rnd() * 2 - 1) * jit);
      lastAt = at;
      setTimeout(fn, Math.max(0, at - now));
    };
  };
  const up = lane(), down = lane();
  console.info(`lag simulation: ${rtt} ms round trip, ±${jit} ms jitter each way`);
  return {
    rtt, jit,
    /** Wraps a message handler: every message arrives half a round trip (± jitter) later. */
    inbound: (fn) => (m) => down(() => fn(m)),
    /** Sends an `in` packet half a round trip (± jitter) later; reports it as taken now. */
    send: (sendFn, pkt) => { up(() => sendFn(pkt)); return true; },
  };
}
