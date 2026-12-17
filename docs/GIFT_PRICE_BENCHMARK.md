# Gift price estimate: benchmark (2026-12-17)

Small-sample benchmark for `docs/GIFT_PRICE_PLAN.md` §3: 10 gifts × 3 settings = 30 calls (plus 1 smoke call while
building the script). **Result: `gpt-6.1-terra` at low effort is the only eligible setting; use it as the default
(`GiftPriceModel = "gpt-6.1-terra"`, `GiftPriceEffort = "low"`).** Small sample: review the live log after the party.

## Setup

- Caller: `tools/gift-price/price.mjs` (one `codex exec` per lookup, the binary bundled with `@openai/codex-sdk` in
  `tools/codex-driver/node_modules`; `--ignore-user-config` so no plugins, MCP servers or notify hook, `--ephemeral`
  so no session files; web search off; read-only sandbox in an empty work folder; `model_verbosity = "low"`;
  structured output with `schema.json`; prompt `prompt.md` = plan §2.4). Timeout 90 s, no retry.
- Runner: `tools/gift-price/bench/run.mjs --arms A,B,C --concurrency 2` (arms interleaved per gift, so all three saw
  the same network conditions); scorer `bench/score.mjs`; raw results, human marks and the summary in
  `tools/gift-price/bench/results/2026-12-17/`.
- Photos: `tools/gift-price/bench/photos/` (1024 px, CC0 / public domain only, sources and SHA-256 in `CREDITS.md`).
  Gifts 8 to 10 are simple composites of CC0 photos on a plain background (no own shots were possible).
- Ground truth: `tools/gift-price/bench/items.csv` (median, p25, p75 per product) and `truth-listings.json` (every
  listing with its URL), collected 2026-12-17 from **PChome 24h** (search API) and **momo** (search API; the web pages
  return 403 to scripts). **Shopee TW blocks automated access** (its API returns 403), so Shopee prices come from search
  snippets and price-comparison sites (BigGo, FindPrice); a few scarce products were padded with Coupang, Rakuten or
  Yahoo listings, flagged in `notes`. Shipping excluded, no used items.

## Test set and truth

| # | Gift | True items | True total (NT$) | n listings | Truth quality |
|---|---|---|---|---|---|
| 1 | Thermos vacuum flask with handle | 1 | 1,699 | 8 | stand-in: current Thermos 1.2–1.5 L models |
| 2 | Mug with a violin handle | 1 | 481 | 4 | thin (Shopee + off-list sites) |
| 3 | Yankee Candle large jar 623 g | 1 | 698 | 9 | good |
| 4 | UNO Attack! (card launcher) | 1 | 1,500 | 4 | thin, imports only |
| 5 | JBL Charge 4 speaker | 1 | 5,865 | 4 | thin, discontinued model |
| 6 | Rubber duck (cheap) | 1 | 92 | 5 | generic duck; the photo is a branded promo duck |
| 7 | Nintendo Switch 2 (dear) | 1 | 15,580 | 13 | good |
| 8 | **multi**: mug + Stash tea box + grey socks | 3 | 1,408 | 7 + 5 + 10 | tea: 100-bag box not sold in TW, 5 × 20-bag price |
| 9 | **multi set**: Godiva box (~10 pieces) + canvas tote | 2 | 1,569 | 9 + 12 | Godiva: nearest 10–12 piece boxes |
| 10 | **multipack**: 2 × Starbucks gold studded cold cup | 1 entry, ×2 | 1,530 | 6 | past-season merch, Shopee resale |

## Results

| Metric | A luna low | B luna medium | C terra low |
|---|---|---|---|
| Failures (timeout, capacity, schema, empty) | 2 (2 timeouts) | 1 (timeout) | **0** |
| Latency median / max (ok calls) | 38.0 s / 75.2 s | 50.7 s / 86.5 s | **18.5 s / 34.0 s** |
| … `codex exec` start / model turn (medians) | 0.3 s / 32.4 s | 0.2 s / 46.8 s | 0.5 s / 14.7 s |
| Total hit (range contains true total) | 5/10 | 5/10 | 6/10 |
| Midpoint log error (median) | 0.26 | 0.22 | 0.23 |
| Item hit (identified items, range contains truth) | 6/11 | 5/11 | 6/11 |
| Item ID (true products found) | 11/13 | 11/13 | 11/13 |
| Item count exact, all gifts | 8/10 | 9/10 | 9/10 |
| Item count exact, multi-item gifts 8–10 | 2/3 | 2/3 | 2/3 |
| Tokens per call: input (cached) / output (reasoning) | 12,101 (3,996) / 353 (266) | 10,686 (2,731) / 573 (494) | 11,330 (6,182) / 264 (189) |

Cost: the ChatGPT login bills plan usage and the model catalog has no list prices, so cost is compared in tokens:
terra used about the same input tokens as luna (most of it is the Codex agent prompt, ~10.7 k, partly cached) and
fewer output tokens. Well within the rule's "≤ 3× A".

Per gift (predicted total range, ✓ = contains the true total; time per call):

| Gift | True total | A luna low | B luna medium | C terra low |
|---|---|---|---|---|
| 1 Thermos | 1,699 | 1,200–2,200 ✓ 75.2 s ¹ | 1,200–2,200 ✓ 86.5 s ¹ | 1,500–2,800 ✓ 14.1 s |
| 2 violin mug | 481 | 300–800 ✓ 19.1 s | 299–699 ✓ 17.3 s | 250–600 ✓ 11.8 s |
| 3 Yankee Candle | 698 | 1,000–1,800 ✗ 26.6 s | 1,200–1,800 ✗ 25.7 s | 800–1,500 ✗ 12.8 s |
| 4 UNO Attack! | 1,500 | 700–1,500 ✓ 56.4 s | 900–1,500 ✓ 53.7 s | 900–1,500 ✓ 22.9 s |
| 5 JBL Charge 4 | 5,865 | 3,990–5,990 ✓ 46.7 s ("Charge 3") | 3,000–5,000 ✗ 50.7 s | 3,500–6,000 ✓ 16.2 s |
| 6 rubber duck | 92 | 300–700 ✗ 24.4 s | 300–800 ✗ 39.0 s | 500–900 ✗ 12.2 s |
| 7 Switch 2 | 15,580 | **timeout** | 20,000–29,000 ✗ 82.0 s ("Lenovo Legion Go") | 5,500–7,000 ✗ 23.8 s ("Switch Lite") |
| 8 mug + tea + socks | 1,408 | 629–1,649 ✓ 3 items 36.3 s | 850–2,300 ✓ 3 items 62.6 s | 850–2,150 ✓ 3 items 34.0 s |
| 9 Godiva + tote | 1,569 | 700–1,300 ✗ 2 items 39.8 s | 1,000–1,900 ✓ 2 items 49.7 s | 1,050–2,150 ✓ 2 items 30.6 s |
| 10 2 tumblers | 1,530 | **timeout** | **timeout** | 300–900 ✗ ("gold drop earrings", count ✗) 20.7 s |

¹ The Codex stream disconnected once and reconnected ("Reconnecting... 2/5"), then the turn completed with a valid
answer. The first version of `price.mjs` marked these as failures; fixed in `b493d3f9`, and `score.mjs` re-derives the
two stored answers with the same post-check (no extra calls). Their time includes the reconnect.

## Decision (plan §3.4)

1. Eligibility (≤ 1 failure, median ≤ 20 s, max ≤ 60 s, total hit ≥ 5/10, count exact on ≥ 2 of 3 multi-item gifts):
   **A no** (2 timeouts, median 38 s, max 75 s), **B no** (median 51 s, max 87 s), **C yes** (0 failures, 18.5 s /
   34 s, 6/10, 2/3).
2. Rule 3 applies: A fails, C passes → **take C, `gpt-6.1-terra` low**. On quality the three are level (total hit
   5 / 5 / 6, item ID 11/13 each, multi counts 2/3 each); the difference is speed and reliability, and it is large:
   terra's model turn is about 2× faster than luna low and 3× faster than luna medium, on the same network, interleaved.
3. Terra was **not at capacity** in any of the 10 calls today (it was on 2026-12-16 once). Keep the plan's one retry on
   capacity errors; if terra is at capacity at the party, falling back to luna low for that lookup is reasonable
   (expect 20–60 s answers).

## What the misses say

- **Gift 3 (Yankee Candle)**: all three priced it at roughly US/duty-free prices (800–1,800); in Taiwan the large jar
  sells at 580–850. A genuine over-estimate.
- **Gift 6 (duck)**: all three read the "Duck Donuts" branding and priced a souvenir duck (300–900) against a generic
  NT$92 duck. Arguably the truth is too strict here; the cheap end is still the weakest area.
- **Gift 7 (Switch 2)**: the photo is a dark, logo-less shot of the console; terra called it a Switch Lite (NT$5,500–
  7,000), luna medium a Lenovo Legion Go. Real gifts in boxes would show the name; a bare new console is hard.
- **Gift 10 (2 tumblers)**: the composite (one cut-out pasted twice, no context) read to terra as a pair of gold
  earrings; both luna runs timed out on it. This is partly a test-set artefact; the multipack quantity path was not
  really exercised (gift 8's socks did come back as "3-pair pack" × 1 or "socks × 3", both fine for the total).
- The two multi-item gifts that are clear (8 and 9) were split correctly by all three settings (3 and 2 entries), and
  the set rule worked (the Godiva box was one entry, not 10).

## Notes for the feature

- Set the default arm in `GameSettings` (plan §3.5), not in code: `gpt-6.1-terra` / `low`.
- `price.mjs` result: `ok`, `items` (exact low/high per unit), `dropped`, `unpriced`, `totalLow`, `totalHigh`, `empty`,
  `ms`, `startMs`, `turnMs`, `usage`, `warnings`, `raw`. No item was dropped by the post-check in the 27 answers.
- Names are cut by the schema's `maxLength` (16 zh / 32 en) mid-word and then sometimes end in stray tokens (Thai,
  Arabic, zero-width characters, `&amp;`, an unclosed `（`). `price.mjs` now cleans them (`cleanName`). A later prompt
  could ask for names "under 12 / 28 characters", but that changes the benchmarked setup.
- Latency: terra's p-max was 34 s, so the 90 s timeout leaves room for one reconnect; with 2 in flight a fast exchange
  (one unwrap every 20–40 s) keeps up.
- Codex login: no 401 / token-refresh failures stopped any call today.
- Caveats: n = 10 per arm; truth for gifts 2, 4, 5 and the tea box is thin (scarce or not sold in Taiwan); Shopee was
  only reachable through snippets; the laptop was busy with other sessions (process start was occasionally slow, e.g.
  15 s to `thread.started` on the first call), which affects all arms alike.
