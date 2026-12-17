// Benchmark runner (docs/GIFT_PRICE_PLAN.md §3). One priceGift() call per (arm, gift), arms interleaved per gift.
//   node run.mjs [--arms A,B,C] [--gifts 1-10 | 3,7] [--concurrency 2] [--out DIR]
// Appends one JSON line per call to DIR/results.jsonl (default tools/gift-price/bench/results/<date>/).
// Re-running for a failed cell (e.g. terra "at capacity") appends a new line; score.mjs uses the LAST line per cell
// and counts how many attempts each cell took.
import fs from "node:fs";
import path from "node:path";
import { priceGift as priceCodex } from "../price.mjs";
// arm E needs `npm install` in tools/gift-price (Claude Agent SDK) and a Claude login; loaded only when used
const callers = { codex: async () => priceCodex, claude: async () => (await import("../price-claude.mjs")).priceGift };

export const ARMS = {
  A: { model: "gpt-6-luna", effort: "low" },
  B: { model: "gpt-6-luna", effort: "medium" },
  C: { model: "gpt-6.1-terra", effort: "low" },
  D: { model: "gpt-6.2-sol", effort: "low" },
  E: { model: "claude-haiku-5-5", effort: "low", caller: "claude" },
};

const a = process.argv.slice(2);
const opt = (k, d) => { const i = a.indexOf("--" + k); return i >= 0 ? a[i + 1] : d; };
const arms = opt("arms", "A,B,C").split(",");
const giftSpec = opt("gifts", "1-10");
const gifts = giftSpec.includes("-") ? (([x, y]) => Array.from({ length: y - x + 1 }, (_, i) => x + i))(giftSpec.split("-").map(Number)) : giftSpec.split(",").map(Number);
const conc = Number(opt("concurrency", "2"));
const here = import.meta.dirname;
const out = path.resolve(opt("out", path.join(here, "results", new Date().toISOString().slice(0, 10))));
fs.mkdirSync(out, { recursive: true });
const photo = (g) => path.join(here, "photos", `gift${String(g).padStart(2, "0")}.jpg`);

const jobs = gifts.flatMap((g) => arms.map((arm) => ({ g, arm })));
let next = 0;
async function worker() {
  while (next < jobs.length) {
    const { g, arm } = jobs[next++];
    const at = new Date().toISOString();
    const { caller = "codex", ...setting } = ARMS[arm];
    const r = await (await callers[caller]())({ image: photo(g), ...setting, timeoutMs: 90_000 });
    const line = { arm, gift: g, at, ...r };
    fs.appendFileSync(path.join(out, "results.jsonl"), JSON.stringify(line) + "\n");
    console.log(`${arm} gift${g} ${r.ok ? "ok" : "FAIL " + r.kind} ${r.ms} ms ${r.ok ? `${r.items.length}+${r.unpriced} items NT$${r.totalLow}-${r.totalHigh}` : r.error.slice(0, 160)}`);
  }
}
await Promise.all(Array.from({ length: conc }, worker));
console.log("results:", path.join(out, "results.jsonl"));
