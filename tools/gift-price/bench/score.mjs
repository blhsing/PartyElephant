// Scores a benchmark run (docs/GIFT_PRICE_PLAN.md §3.3 and §3.4).
//   node score.mjs <run dir>        reads <run dir>/results.jsonl, ../../items.csv (truth) and <run dir>/marks.json
// marks.json is the human marking of every answer: { "A:8": [ {"p": 0, "id": true}, {"p": null}, ... ] } with one
// entry per TRUE product of the gift (items.csv order): p = index of the matching entry in the model's raw item list
// (kept or dropped) or null when the product was missed; id = the right kind of product (and brand when visible).
// Writes <run dir>/summary.md and prints it.
import fs from "node:fs";
import path from "node:path";
import { validate, postCheck } from "../price.mjs";

// node score.mjs <run dir> [<run dir> ...] [--base A]: several run dirs are pooled (summary goes to the last one);
// --base is the current default arm the others are compared with (decision rule §3.4).
const argv = process.argv.slice(2);
const bi = argv.indexOf("--base");
const BASE = bi >= 0 ? argv[bi + 1] : "A";
const dirs = argv.filter((x, i) => !x.startsWith("--") && !(i > 0 && argv[i - 1] === "--base")).map((d) => path.resolve(d));
const dir = dirs.at(-1);
const here = import.meta.dirname;
const csv = fs.readFileSync(path.join(here, "items.csv"), "utf8").trim().split(/\r?\n/);
const head = csv.shift().split(",");
const truth = {};
for (const line of csv) {
  const cells = line.match(/("([^"]|"")*"|[^,]*)(,|$)/g).map((c) => c.replace(/,$/, "").replace(/^"|"$/g, "").replace(/""/g, '"'));
  const row = Object.fromEntries(head.map((h, i) => [h, cells[i]]));
  (truth[row.gift] ??= []).push({ ...row, quantity: Number(row.quantity), median: Number(row.medianTwd) });
}
const trueTotal = (g) => truth[g].reduce((s, t) => s + t.quantity * t.median, 0);

// last line per cell wins; attempts counted
const cells = {};
for (const line of dirs.flatMap((d) => fs.readFileSync(path.join(d, "results.jsonl"), "utf8").trim().split(/\r?\n/))) {
  let r = JSON.parse(line);
  // price.mjs before b493d3f9 treated a transient "Reconnecting... n/5" stream error as a failure even when the
  // turn completed with an answer: re-derive those from the stored answer (same post-check, no new call)
  if (!r.ok && r.kind === "exec" && r.raw && r.usage && /Reconnecting/.test(r.error)) {
    try { const o = JSON.parse(r.raw); if (!validate(o)) r = { ...r, ok: true, kind: undefined, ...postCheck(o.items), warnings: [r.error], error: undefined, rederived: true }; } catch {}
  }
  const k = `${r.arm}:${r.gift}`;
  cells[k] = { ...r, attempts: (cells[k]?.attempts ?? 0) + 1, earlier: [...(cells[k]?.earlier ?? []), ...(cells[k] ? [cells[k].kind ?? "ok"] : [])] };
}
const marks = Object.assign({}, ...dirs.map((d) => fs.existsSync(path.join(d, "marks.json")) ? JSON.parse(fs.readFileSync(path.join(d, "marks.json"), "utf8")) : {}));
const med = (a) => { if (!a.length) return NaN; const s = [...a].sort((x, y) => x - y); const m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
const gifts = Object.keys(truth).map(Number).sort((a, b) => a - b);
const multi = gifts.filter((g) => truth[g].length > 1 || truth[g].some((t) => t.quantity > 1));
const arms = [...new Set(Object.values(cells).map((c) => c.arm))].sort();

const per = {}, rows = [];
for (const arm of arms) {
  const s = { n: 0, fail: 0, ms: [], start: [], turn: [], totalHit: 0, logErr: [], itemHit: 0, itemN: 0, idOk: 0, idN: 0, countExact: 0, countExactMulti: 0, countErr: [], countErrMulti: [], tok: { in: [], cached: [], out: [], reason: [] }, attempts: 0 };
  for (const g of gifts) {
    const c = cells[`${arm}:${g}`];
    if (!c) continue;
    s.n++; s.attempts += c.attempts;
    const T = truth[g], tt = trueTotal(g);
    const raw = c.ok ? JSON.parse(c.raw).items : [];
    const row = { arm, gift: g, ok: c.ok, kind: c.kind, ms: c.ms, attempts: c.attempts, trueTotal: tt, totalLow: c.totalLow, totalHigh: c.totalHigh, count: raw.length, trueCount: T.length };
    if (c.ms != null && c.ok) { s.ms.push(c.ms); if (c.startMs != null) s.start.push(c.startMs); if (c.turnMs != null) s.turn.push(c.turnMs); }
    if (c.usage) { s.tok.in.push(c.usage.input_tokens); s.tok.cached.push(c.usage.cached_input_tokens ?? 0); s.tok.out.push(c.usage.output_tokens); s.tok.reason.push(c.usage.reasoning_output_tokens ?? 0); }
    if (!c.ok || c.empty) { s.fail++; row.fail = c.ok ? "empty" : c.kind; }
    if (c.ok && !c.empty) {
      row.hit = c.totalLow <= tt && tt <= c.totalHigh; if (row.hit) s.totalHit++;
      row.logErr = Math.abs(Math.log((c.totalLow + c.totalHigh) / 2 / tt)); s.logErr.push(row.logErr);
    }
    // item-level, from the human marks
    const m = marks[`${arm}:${g}`] ?? [];
    let qtyOk = true;
    T.forEach((t, i) => {
      s.idN++;
      const mk = m[i];
      if (!mk || mk.p == null) { qtyOk = false; return; }
      const p = raw[mk.p];
      if (p.quantity !== t.quantity && t.quantity > 1) qtyOk = false;
      if (!mk.id) return; // a wrong product (e.g. Switch Lite for a Switch 2) counts for the item count, not for ID or item hit
      s.idOk++;
      s.itemN++;
      if (p.lowTwd <= t.median && t.median <= p.highTwd) s.itemHit++;
    });
    row.countExact = c.ok && raw.length === T.length && qtyOk && m.length === T.length;
    const err = c.ok ? Math.abs(raw.length - T.length) : T.length;
    s.countErr.push(err);
    if (row.countExact) s.countExact++;
    if (multi.includes(g)) { s.countErrMulti.push(err); if (row.countExact) s.countExactMulti++; }
    rows.push(row);
  }
  per[arm] = s;
}

const mean = (a) => a.length ? a.reduce((x, y) => x + y, 0) / a.length : NaN;
const f1 = (x) => Number.isFinite(x) ? x.toFixed(1) : "–";
const f2 = (x) => Number.isFinite(x) ? x.toFixed(2) : "–";
const sec = (x) => Number.isFinite(x) ? (x / 1000).toFixed(1) + " s" : "–";
const label = { A: "A luna low", B: "B luna medium", C: "C terra low", D: "D sol low", E: "E haiku 5.5 low" };
let md = `| Metric | ${arms.map((a) => label[a] ?? a).join(" | ")} |\n|---|${arms.map(() => "---|").join("")}\n`;
const line = (name, fn) => { md += `| ${name} | ${arms.map((a) => fn(per[a])).join(" | ")} |\n`; };
line("Calls scored (attempts)", (s) => `${s.n} (${s.attempts})`);
line("Failures (timeout, capacity, schema, empty)", (s) => s.fail);
line("Latency median / max (ok calls)", (s) => `${sec(med(s.ms))} / ${sec(Math.max(...s.ms))}`);
line("… exec start median / model turn median", (s) => `${sec(med(s.start))} / ${sec(med(s.turn))}`);
line("Total hit (range contains true total)", (s) => `${s.totalHit}/${s.n}`);
line("Midpoint log error, median", (s) => f2(med(s.logErr)));
line("Item hit (matched items)", (s) => `${s.itemHit}/${s.itemN}`);
line("Item ID (true products found)", (s) => `${s.idOk}/${s.idN}`);
line("Item count exact, all gifts", (s) => `${s.countExact}/${s.n}`);
line(`Item count exact, multi-item gifts (${multi.join(", ")})`, (s) => `${s.countExactMulti}/${multi.length}`);
line("Mean abs count error, all / multi", (s) => `${f2(mean(s.countErr))} / ${f2(mean(s.countErrMulti))}`);
line("Tokens per call: input (cached) / output (reasoning)", (s) => `${Math.round(mean(s.tok.in))} (${Math.round(mean(s.tok.cached))}) / ${Math.round(mean(s.tok.out))} (${Math.round(mean(s.tok.reason))})`);

md += `\n| Gift | true total | ${arms.map((a) => label[a] ?? a).join(" | ")} |\n|---|---|${arms.map(() => "---|").join("")}\n`;
for (const g of gifts) {
  md += `| ${g} | ${trueTotal(g).toLocaleString("en-US")} | ` + arms.map((a) => {
    const r = rows.find((x) => x.arm === a && x.gift === g);
    if (!r) return "–";
    if (r.fail) return `**${r.fail}** (${sec(r.ms)})`;
    return `${r.totalLow.toLocaleString("en-US")}–${r.totalHigh.toLocaleString("en-US")} ${r.hit ? "✓" : "✗"}, ${r.count} item${r.count > 1 ? "s" : ""}${r.countExact ? "" : " (count ✗)"}, ${sec(r.ms)}`;
  }).join(" | ") + " |\n";
}

// decision rule §3.4
const elig = (s) => s.fail <= 1 && med(s.ms) <= 20000 && Math.max(...s.ms) <= 60000 && s.totalHit >= 5 && s.countExactMulti >= 2;
const tokCost = (s) => mean(s.tok.in) - mean(s.tok.cached) + mean(s.tok.cached) * 0.1 + 4 * mean(s.tok.out);
md += `\nEligibility (≤ 1 failure, median ≤ 20 s, max ≤ 60 s, total hit ≥ 5/10, count exact ≥ 2 of 3 multi): ${arms.map((a) => `${a} ${elig(per[a]) ? "yes" : "no"}`).join(", ")}.\n`;
let pick = BASE;
const A = per[BASE];
const others = arms.filter((x) => x !== BASE);
for (const a of others) {
  const s = per[a];
  if (!elig(s) || !A) continue;
  const winTotal = s.totalHit - A.totalHit, winCount = s.countExact - A.countExact;
  const ok = (winTotal >= 2 && winCount >= -1) || (winCount >= 2 && winTotal >= -1);
  if (ok && elig(A) && tokCost(s) <= 3 * tokCost(A)) pick = a;
}
if (A && !elig(A)) { const alt = others.find((x) => per[x] && elig(per[x])); pick = alt ?? "none (ship off)"; }
md += `Decision (rule §3.4 against the default ${BASE}, small sample): **${pick}**.\n`;
fs.writeFileSync(path.join(dir, "summary.md"), md);
console.log(md);
