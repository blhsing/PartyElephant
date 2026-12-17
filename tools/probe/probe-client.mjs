// The network probe's test from a computer (docs/AZURE_NETWORK_MEASUREMENTS.md): the same 30 s, 20 pings/s WebSocket test as
// the page at {base}/_probe/, then the HTTP echo test, printed as JSON. Node 22+ (global WebSocket and fetch).
//
//   node tools/probe/probe-client.mjs https://test-officialwebsite.azurewebsites.net/PartyElephant/ [seconds] [--report <network>]
//
// --report posts the result to {base}/_probe/report like the page does (network: "Mobile data", "Home Wi-Fi", "Other").
const args = process.argv.slice(2);
const base = new URL(args[0] ?? "http://127.0.0.1:5197/PartyElephant/");
if (!base.pathname.endsWith("/")) base.pathname += "/";
const seconds = Number(args[1]) > 0 ? Number(args[1]) : 30;
const reportIdx = args.indexOf("--report");
const network = reportIdx >= 0 ? args[reportIdx + 1] ?? "Other" : null;
const DURATION_MS = seconds * 1000, RATE_HZ = 20, STALL_MS = 300, HTTP_TIMEOUT_MS = 5000, HTTP_MAX_IN_FLIGHT = 4;
const probe = new URL("_probe/", base);
const now = () => performance.now();
const r1 = (x) => (x == null ? null : Math.round(x * 10) / 10);
const pct = (s, p) => (s.length ? s[Math.min(s.length - 1, Math.floor(p * s.length))] : null);

function summarise(samples, sent, extra) {
  const rtts = samples.filter((s) => s.rtt != null).map((s) => s.rtt);
  const sorted = [...rtts].sort((a, b) => a - b);
  let stalls = 0, inStall = false;
  for (const s of samples) {
    const slow = s.rtt == null || s.rtt > STALL_MS;
    if (slow && !inStall) stalls++;
    inStall = slow;
  }
  return {
    ...extra, sent, received: rtts.length, lost: sent - rtts.length,
    minMs: r1(sorted[0]), p50Ms: r1(pct(sorted, 0.5)), p90Ms: r1(pct(sorted, 0.9)), p99Ms: r1(pct(sorted, 0.99)), maxMs: r1(sorted.at(-1)),
    stallsOver300ms: stalls, slowPings: rtts.filter((x) => x > STALL_MS).length,
  };
}

function wsTest() {
  return new Promise((resolve) => {
    const url = new URL("ws", probe); url.protocol = url.protocol === "https:" ? "wss:" : "ws:";
    const t0 = now();
    let ws, opened = false, openAt = 0, timer, sent = 0, done = false, close = null;
    const samples = new Map();
    const finish = (extra) => {
      if (done) return; done = true; clearInterval(timer);
      try { ws.close(1000); } catch {}
      resolve(summarise([...samples.values()], sent, { transport: "websocket", upgrade: opened, connectMs: opened ? r1(openAt - t0) : null, close, ...extra }));
    };
    try { ws = new WebSocket(url.href); } catch (e) { resolve({ transport: "websocket", upgrade: false, error: String(e) }); return; }
    const guard = setTimeout(() => { if (!opened) finish({ error: "no upgrade within 10 s" }); }, 10000);
    ws.onopen = () => {
      opened = true; openAt = now(); clearTimeout(guard);
      timer = setInterval(() => {
        const t = now();
        if (t - openAt >= DURATION_MS) { clearInterval(timer); setTimeout(() => finish({}), 2000); return; }
        const seq = sent++;
        samples.set(seq, { at: t, rtt: null });
        ws.send(JSON.stringify({ s: seq, t }));
      }, 1000 / RATE_HZ);
    };
    ws.onmessage = (ev) => {
      const t = now();
      let m; try { m = JSON.parse(ev.data); } catch { return; }
      const s = samples.get(m.s);
      if (s && s.rtt == null) s.rtt = t - s.at;
    };
    ws.onerror = (ev) => { if (!opened) close = { error: String(ev.message ?? ev.error ?? "error") }; };
    ws.onclose = (ev) => {
      close = { ...close, code: ev.code, reason: ev.reason || undefined };
      if (!done) finish(opened ? { error: "closed early" } : { error: "upgrade refused or blocked" });
    };
  });
}

function httpTest() {
  return new Promise((resolve) => {
    const url = new URL("http", probe).href;
    const t0 = now();
    const samples = []; let sent = 0, skipped = 0, inFlight = 0, errors = 0, lastError = null, firstMs = null;
    const timer = setInterval(() => {
      const t = now();
      if (t - t0 >= DURATION_MS) { clearInterval(timer); waitDone(); return; }
      if (inFlight >= HTTP_MAX_IN_FLIGHT) { skipped++; return; }
      const seq = sent++, sample = { at: t, rtt: null };
      samples.push(sample); inFlight++;
      fetch(url, { method: "POST", body: JSON.stringify({ s: seq, t }), signal: AbortSignal.timeout(HTTP_TIMEOUT_MS) })
        .then(async (r) => { await r.text(); if (!r.ok) throw new Error("HTTP " + r.status); })
        .then(() => { sample.rtt = now() - sample.at; firstMs ??= sample.rtt; })
        .catch((e) => { errors++; lastError = String(e?.message ?? e); })
        .finally(() => { inFlight--; });
    }, 1000 / RATE_HZ);
    function waitDone() {
      const until = now() + HTTP_TIMEOUT_MS + 500;
      const w = setInterval(() => {
        if (inFlight === 0 || now() > until) {
          clearInterval(w);
          resolve(summarise(samples, sent, { transport: "http", firstRequestMs: r1(firstMs), skippedBusy: skipped, errors, lastError }));
        }
      }, 100);
    }
  });
}

const startedAt = new Date().toISOString();
const websocket = await wsTest();
const http = await httpTest();
const result = { target: probe.href, startedAt, results: { websocket, http } };
console.log(JSON.stringify(result, null, 1));
if (network) {
  const r = await fetch(new URL("report", probe), { method: "POST", headers: { "Content-Type": "application/json", "User-Agent": "probe-client.mjs (laptop)" }, body: JSON.stringify({ network, results: result.results }) });
  console.error("report: HTTP " + r.status);
}
