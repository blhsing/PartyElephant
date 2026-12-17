# Gift price estimate: plan

Status: **built** (game integration 2026-12-17, see §8; the benchmark picks the default model). Plan written 2026-12-16, updated the same day with the user's decisions; party
2026-12-18 17:00, freeze 2026-12-18 12:00.

Goal: when a gift is unwrapped in the white elephant, identify **every item** in the photo, estimate each one's price
range in the Taiwanese market (NT$) with gpt-6-luna at low effort through the Codex SDK harness, and show the item
prices and the total on the TV and the phones, **asynchronously, whenever the answer arrives**. Before shipping, a
small benchmark compares luna low with luna medium and `gpt-6.1-terra` low (§3).

### Decisions (user, 2026-12-16)

1. Show prices during the exchange, asynchronously: the tag lands on the gift's TV frame and the phone tile and
   viewer whenever it is ready, even several turns later. The game never waits.
2. The setting is **on by default**; the host can switch it off.
3. A cropped photo is acceptable for privacy.
4. No price floor: cheap gifts show their price too.
5. Benchmark `gpt-6.1-terra` low (there is no `gpt-6-terra`).
6. Benchmark size: 10 gifts × 3 settings ≈ 30 calls; the extra arms are dropped.
7. A gift can hold several items: one entry per item plus a total.
8. Exact figures: the model's low and high prices are shown as returned (to the dollar), with no rounding, widening or
   capping; the total is their exact sum.

## 1. The flow today

| Step | Code | What happens |
|---|---|---|
| Choose | `web/play/js/screens-we.js` `buildStatus()` | the current player taps **Unwrap** (`{t:'we', act:'unwrap'}`) or Steal |
| Unwrap | `src/PartyElephant.Core/Session/Session.WhiteElephant.cs` `WeUnwrap()` | turn becomes `AwaitingPhoto`, emits `photoRequest`; the player's phone opens the camera at once (`photos.js` `openCapture`); any phone may take it |
| Upload | `src/PartyElephant.Server/Game/GameHost.Phone.cs` `HandlePhotoChunk()` / `CompletePhoto()` | 48 K-char base64 chunks; `PhotoStore.Prepare()` makes a ≤ 1600 px JPEG and a 320 px thumb (`photos/{giftId}.jpg`, `.thumb.jpg`) |
| Accept | `Session.AcceptPhoto()` | creates the `GiftState` (`SessionState.cs`), emits `unwrap` + `photoAdded`, and **calls `NextTurn()` immediately** |
| Auto-crop | `src/PartyElephant.Server/Photos/GiftCropper.cs` (saliency model, own worker thread) → `GameHost.OnCropDone()` → `Session.SetAutoCrop()` | writes `.crop.jpg`, emits `giftCropped` |
| TV | `game/src/Screens/WhiteElephantScreen.cs` `Reveal()` | the photo pops up big, then drops into the owner's `GiftFrame` (`game/src/Ui/GiftFrame.cs`) after **2.9 s**; hovering a frame opens the large side preview (`_previewCaption`) |
| Phones | `screens-we.js` `giftGrid()`, `photos.js` `openViewer()` | the gallery tile (photo, `#n`, owner, steal dots) and a full-screen viewer on tap |
| After the game | `GameHost.UpdateHistoryGift()`, `HistoryGift` | late results (like a late crop) are written into the saved history |

**The gift is identified only by its photo**; there is no typed description (`GiftState`, `GiftView`, `HistoryGift`
in `src/PartyElephant.Core/Views/Views.cs`). The plan uses the photo.

**Timing.** The reveal card is up for 2.9 s and the next turn starts at once, so the price arrives later and lands on
the gift wherever it is shown (frame, preview, tile, viewer), including after it has been stolen or after the
exchange ended (history). There is no display deadline; the limits only keep the queue moving:
per-call timeout **90 s**, one retry on capacity or 5xx errors, 2 calls in flight, jobs in unwrap order. To keep up with a fast
exchange (one unwrap every 20 to 40 s), the median should stay under about 20 s.

## 2. The caller (Codex SDK harness)

### 2.1 What the harness supports (checked)

- `tools/codex-driver/driver.mjs` drives `@openai/codex-sdk` (`Codex().startThread({model, modelReasoningEffort,
  sandboxMode, approvalPolicy, workingDirectory, skipGitRepoCheck})`), run with the portable Node through
  `tools/codex-driver/run.ps1`, through the user's `~/.codex` profile (ChatGPT login, loopback gateway
  `openai_base_url = http://127.0.0.1:18080/v1`).
- SDK (`node_modules/@openai/codex-sdk/dist/index.d.ts`): `ModelReasoningEffort` minimal … persistent;
  `ThreadOptions.webSearchMode` `disabled | cached | indexed | live`; `TurnOptions.outputSchema` (the final
  `agent_message` is JSON); input `local_image` by path; `turn.completed.usage` (input / cached / output / reasoning
  tokens); `CodexOptions.config` overrides any `config.toml` key per process.
- Model catalog (`~/.codex/models_cache.json`): **`gpt-6-luna`** (low … max) and **`gpt-6.1-terra`** (low … ultra,
  "excels at visual understanding"). Both support image input at original detail and web search.

### 2.2 Smoke calls made while planning (2, tiny)

| Call | Result |
|---|---|
| `gpt-6-luna` low, "reply OK", stock driver | OK. CLI start to `thread.started` 3.4 s, turn 7.1 s, 11 769 input tokens (the Codex agent prompt, uncached) |
| `gpt-6.1-terra` low, same | name accepted, then `Selected model is at capacity. Please try a different model.`; killed at 120 s |

Both logged `codex_login … Failed to refresh token: 401` (luna still answered through the gateway): **re-login and
re-test Codex on the party laptop before the party.**

### 2.3 New caller: `tools/gift-price/`

- `price.mjs`: `priceGift({ image, model, effort })` → validated JSON. Shared by the service and the benchmark.
- `service.mjs`: a long-lived sidecar started by the LAN server (portable Node path from `ServerOptions`), JSON lines
  on stdin/stdout: `{id, image, photoVersion}` in, `{id, ok, result | error, ms, usage}` out. Each lookup is one
  `thread.run()` on a fresh thread (the SDK spawns one `codex exec` per turn).
- Thread options: model and effort from settings (default `gpt-6-luna`, `low`), `sandboxMode: "read-only"`,
  `approvalPolicy: "never"`, `webSearchMode: "disabled"`, `skipGitRepoCheck: true`, `workingDirectory` = an empty
  folder `.local/gift-price/work` (the agent never sees the repo).
- `CodexOptions.config` overrides to cut latency and tokens: no MCP servers and plugins (the profile enables
  `node_repl`, computer-use, browser, `codex_apps`…), `model_verbosity = "low"`, no notify hook.
- Input: `[{type:'text', text: PROMPT}, {type:'local_image', path}]`. The image is the **auto-crop** if it is ready
  within 2 s (`photos/{giftId}.crop.jpg`), else a centre 80 % crop of the full photo; downscaled to 1024 px long side
  (several small items need detail), deleted after the call.

### 2.4 Prompt (fixed, English, no player or company data)

> The photo shows what came out of one wrapped gift at an office gift exchange in Taiwan. List every distinct
> product in it and estimate the usual retail price range of each one when new in Taiwan (PChome 24h, momo, Shopee
> TW, brand stores), in TWD. Rules:
> - One entry per product that is **sold on its own**.
> - A **set or gift box sold as one product** (a hand-cream trio in its box, a tea gift box, a LEGO set) is one entry
>   priced as the set.
> - A **multipack of identical products** is one entry with `quantity` and the price **per unit**.
> - **Accessories that come in the product's box** (cable, case, manual, spare parts) are part of that product, not
>   entries.
> - Ignore wrapping paper, ribbons, gift bags, cards, receipts, boxes the gift was packed in, people, hands and the
>   background.
> - A gift card or voucher is priced at its face value if readable.
> - Names: short zh-TW (Taiwan wording) and English, with the brand only if it is visible.
> - If nothing is recognisable (still wrapped, blurry), return an empty `items` list.

### 2.5 Structured output (`outputSchema`)

```json
{ "type": "object", "additionalProperties": false, "required": ["items"],
  "properties": { "items": { "type": "array", "maxItems": 12, "items": {
    "type": "object", "additionalProperties": false,
    "required": ["nameZh", "nameEn", "quantity", "lowTwd", "highTwd", "confidence"],
    "properties": {
      "nameZh": { "type": "string", "maxLength": 16 }, "nameEn": { "type": "string", "maxLength": 32 },
      "quantity": { "type": "integer", "minimum": 1, "maximum": 20 },
      "lowTwd": { "type": "integer" }, "highTwd": { "type": "integer" },
      "confidence": { "type": "number", "minimum": 0, "maximum": 1 } } } } } }
```

Post-check in `price.mjs` (the model never computes the total):

- Drop an item if `confidence < 0.5`, `lowTwd < 10`, `highTwd > 30000` or `highTwd < lowTwd`; keep the count of
  dropped items.
- Prices are shown exactly as returned (whole NT$, thousands separators only): no rounding, widening or capping.
  When `lowTwd == highTwd` a single price is shown instead of a range.
- **Total** = Σ `quantity × low` to Σ `quantity × high` over the kept items, exact.
- **Zero kept items → no tag** (nothing shown, not an error). Dropped items alongside kept ones → the total is shown
  as "≥ NT$…" for the low end and the list gets a line "+ N 項未估價 / + N not priced".
- `sources` is gone: search is off (luna low with web search took 45 to 56 s in the 2026-12-07 research evaluation,
  `docs/KART_BROADCAST_PLAN.md` §4.2).

Result stored per gift: `GiftPrice(Items[], TotalLow, TotalHigh, Unpriced, Model)`.

### 2.6 Where it runs, failure, caching

- **Where**: the party laptop, beside the LAN server, which has the upstream link (`docs/ARCHITECTURE.md`,
  `docs/NETWORK.md`). It needs the Codex login and the `@openai/codex-sdk` node_modules there.
- **Privacy**: only the cropped, downscaled image and the fixed prompt leave the laptop; no names, room code, game id
  or company. The service deletes its Codex session files (`~/.codex/sessions`, they contain the image) after each call.
- **Failure**: a "pricing…" shimmer on the TV frame and phone tile while the job is queued or running; on failure the
  shimmer fades and nothing else is shown. A retake (new `PhotoVersion`) cancels the old job and queues a new one.
- **Self-test**: one tiny call when the white elephant starts; if it fails, pricing is off for that game, with a
  host-only note in the side panel. The host can turn it back on to retry.
- **Cache**: key = SHA-256 of the image sent + model + effort, `prices/{hash}.json` in the data dir
  (`Persistence/DataStore.cs`); the crop toggle does not re-run a lookup.

## 3. Benchmark and eval (≈ 30 calls)

### 3.1 Settings

| Arm | Model | Effort | Calls |
|---|---|---|---|
| A (default) | `gpt-6-luna` | low | 10 |
| B | `gpt-6-luna` | medium | 10 |
| C | `gpt-6.1-terra` | low | 10 |

The web-search arm and the direct-call comparison are dropped. The harness overhead is still visible: every result
logs the `codex exec` start time apart from the model turn. Live party calls are logged too (§3.5) and give a second,
larger sample afterwards.

### 3.2 Test set (10 gifts, `tools/gift-price/bench/items.csv`)

| # | Gift | Items |
|---|---|---|
| 1 | branded thermos bottle (Thermos / Tiger) | 1 |
| 2 | ceramic mug | 1 |
| 3 | scented candle | 1 |
| 4 | small board / card game | 1 |
| 5 | Bluetooth speaker or power bank | 1 |
| 6 | cheap novelty item (≤ NT$200) | 1 |
| 7 | dear item (≥ NT$2 000, e.g. small appliance) | 1 |
| 8 | **multi**: mug + drip-coffee pack + pair of socks wrapped together | 3 |
| 9 | **multi set**: hand-cream gift box of 3 (one set) + a tote bag | 2 |
| 10 | **multipack**: 2 identical tumblers | 1 entry, quantity 2 |

- **Photos**: gifts 1 to 5 from CC0 photos through Openverse, with the method of `docs/media/CREDITS.md` (author,
  link, SHA-256); gifts 6 to 10 (all multi-item ones) shot by us on a phone in party conditions (table, wrapping
  paper, a hand in frame), passed through `PhotoStore.Prepare` and `GiftCropper` like the live path.
- **Ground truth, by hand** (≈ 1 h): per product, up to 10 new listings on PChome 24h, momo and Shopee TW on the
  same day (no bundles, no used, shipping excluded); truth = median, band = p25 to p75; the gift's true total =
  Σ quantity × median. URLs and date go in `items.csv`, with the true item list and count.

### 3.3 Metrics (`score.mjs`)

| Metric | Definition |
|---|---|
| Latency | median and max (n = 10: no p95), split into `codex exec` start and model turn |
| Total hit | the predicted total range contains the true total (per gift) |
| Item hit | per matched item, the range contains the truth median |
| Log-ratio error | \|ln(predicted total midpoint / true total)\|, median over gifts |
| Item ID | matched products / true products (the right kind, and brand when visible); a human marks all 30 answers |
| **Item count** | exact count match per gift (multipack = 1 entry with the right quantity), plus mean \|count error\|; reported apart for gifts 8 to 10 |
| Format failure | timeout, capacity error, schema-invalid JSON, or an empty list for a recognisable gift |
| Cost per call | tokens from `turn.completed.usage` × list price (the ChatGPT login bills plan usage; this is an equivalent) |

### 3.4 Decision rule (n = 10)

With 10 gifts, a 1-gift difference is noise (6/10 has a 95 % interval of about 30 % to 85 %), so the rule looks for
clear gaps only:

1. **Eligible**: at most 1 failure, median latency ≤ 20 s, max ≤ 60 s, total hit ≥ 5/10, item count exact on ≥ 2 of
   the 3 multi-item gifts.
2. Keep **A (luna low)** unless B or C is eligible **and** beats A by **≥ 2 gifts** on total hit or on exact item
   count, loses no more than 1 gift on the other, and costs ≤ 3× A per call.
3. If A fails eligibility but B or C passes, take the one that passes (cheaper first).
4. If nothing is eligible, the feature ships **off** (this overrides the default-on decision), and the host can try it
   at the party anyway.
5. The result is labelled "small sample"; the live log (§3.5) is reviewed after the party before it is used again.

### 3.5 Layout and report

```
tools/gift-price/
  price.mjs  service.mjs  prompt.md  schema.json  package.json (codex-sdk, or reuse ../codex-driver/node_modules)
  bench/items.csv  bench/photos/ (CC0 + ours; CREDITS.md beside them)  bench/run.mjs  bench/score.mjs
.local/gift-price/bench/<date-time>/  results.jsonl (arm, gift, ms, usage, raw, parsed, error per call)
                                      summary.md (table per arm + the decision line)
.local/gift-price/live/<gameId>.jsonl  every party call (same fields), for review after the party
```

`run.mjs --arms A,B,C --concurrency 2` (arms interleaved per gift); `score.mjs <run dir>`. The chosen arm goes into
`GameSettings`, not code.

## 4. TV and phone UI

- **Wording**: ranges only, never one figure: `約 NT$400–600` / `≈ NT$400–600` (current language first, `I18n`), a
  tiny `AI 估價 · AI estimate` note.
- **TV frame** (`GiftFrame.cs`): a small paper tag on the photo's corner with the **total** only; with several items
  a count chip ("3 件 / 3 items"). Pops in with `Kit.Pop` whenever it arrives; no new SFX.
- **TV hover preview** (`WhiteElephantScreen.cs`, under `_previewCaption`): the item list, one line each
  (`保溫瓶 · Thermos bottle  NT$800–1,200`, `×2` for multipacks), at most 4 lines, then "+N 項 / +N more", then the
  total line. A single item shows one line and no separate total.
- **Reveal card**: only if the price is already known (cache hit or retake).
- **Host**: the settings toggle (`SettingsPanel.cs`, beside the white elephant rows; default on) and a per-gift
  **Hide price** button next to Retake / Crop in the side panel.
- **Phone tile** (`screens-we.js` `giftGrid`): the total and the count chip, compact.
- **Phone viewer** (`photos.js` `openViewer` footer): the item list, at most 6 lines then "+N", and the total.
- **No sound and no vibration** on phones (sound only in Sizzle Cube; `fx.js` `soundAllowed()` already enforces it;
  the price code calls neither `play()` nor `vibrate()`).
- **Art and design** → **astra** via `tools/codex-driver` (`run.ps1 driver.mjs --name price-tag --prompt …` with
  screenshots of the WE screen and the phone gallery): the tag shape, colours from `docs/DESIGN.md`, the list layout,
  the count chip and the shimmer. Drawn in code (`PanelBox` / CSS); a 3D tag would be Blender + CC0 only; no AI images.
- Strings: `game/i18n/zh-TW.json`, `game/i18n/en.json`, the phone strings.

## 5. Code changes (outline)

| Area | File | Change |
|---|---|---|
| Core | `Session/SessionState.cs` | `GiftState.Price` (`GiftPrice(Items, TotalLow, TotalHigh, Unpriced, Hidden)`, `PriceItem(NameZh, NameEn, Quantity, Low, High)`), `PriceStatus` (none / pending / ready / failed) |
| Core | `Session/Session.WhiteElephant.cs` | `SetGiftPrice(giftId, photoVersion, price)` like `SetAutoCrop` (ignored when the photo changed; works in any phase), `HideGiftPrice()`; events `giftPriced`, `giftPriceHidden` |
| Core | `Views/Views.cs`, `Session/Session.Views.cs` | `GiftView.Price`, `HistoryGift.Price` |
| Core | `Settings/GameSettings.cs` | `GiftPrices = true`, `GiftPriceModel`, `GiftPriceEffort` |
| Server | new `Photos/GiftPricer.cs` (`IGiftPricer`, like `IGiftCropper`) | Node sidecar, queue, 90 s timeout, retry, cache, self-test, live log |
| Server | `Game/GameHost.cs`, `GameHost.Phone.cs`, `GameHost.Display.cs` | enqueue after `CompletePhoto` / `StubPhoto`, post results to the game loop, late results into history via `UpdateHistoryGift`, host `giftPriceHide` and toggle messages |
| TV | `Ui/GiftFrame.cs`, `Screens/WhiteElephantScreen.cs`, `Screens/SettingsPanel.cs` | tag + count chip, shimmer, preview list with "+N", Hide button, toggle |
| Phone | `web/play/js/screens-we.js`, `photos.js`, CSS, strings | tile total, viewer list with "+N" |
| Tests | `tests/PartyElephant.Tests` | exact totals and formatting, dropped items, empty list → no tag, truncation, stale version, late result after a steal and after the game, hide; fake pricer for the server; autoplay screenshot with a fake 3-item price |

## 6. Risks

| Risk | Mitigation |
|---|---|
| Photos show people | auto-crop or centre crop, downscaled; the prompt ignores people (decision 3) |
| Wrong or embarrassing price | ranges, confidence gate, "AI estimate" note, per-gift Hide, global toggle |
| Wrong item split (a set counted as 3, wrapping counted as an item) | the set / multipack / accessory rules in the prompt; item count metric; the total still makes sense when a set is split |
| On by default but broken at the venue (network, gateway, Codex login) | self-test at the start, shimmer fades on failure, the game never waits |
| Queue falls behind on a fast exchange | 2 in flight, results land late by design; median ≤ 20 s in the eligibility rule |
| Terra at capacity (seen today) | counts as failures for C |
| Laptop load (Godot TV + server + Node + `codex exec`) | 2 jobs max, below-normal priority, CPU watched during the bench |
| Deadline | gates below; if gate 2 is missed the code is not merged |

## 7. Work items, estimates and timeline

| # | Item | Estimate | When |
|---|---|---|---|
| 1 | Test set: 5 CC0 photos, 5 own shots (3 multi-item), ground truth | 1.5 h | 12-16 evening |
| 2 | `price.mjs`, prompt, schema, post-check, totals, config overrides | 2 h | 12-16 evening |
| 3 | `run.mjs`, `score.mjs`, 30 calls, review | 1.5 h | 12-16 late / 12-17 09:00 |
| — | **Gate 1** (12-17 10:00): pick the arm, or the feature ships off | — | |
| 4 | Core: price state with items, views, settings, history, tests | 2.5 h | 12-17 |
| 5 | Server: `GiftPricer`, sidecar, queue, cache, self-test, live log, tests | 3 h | 12-17 |
| 6 | Astra: tag, list and chip design brief and review | 1 h (parallel) | 12-17 morning |
| 7 | TV: frame tag + count chip, preview list, shimmer, Hide, toggle | 2.5 h | 12-17 |
| 8 | Phone: tile total, viewer list, strings | 2 h | 12-17 |
| — | **Gate 2** (12-17 22:00): merged and green, or not merged | — | |
| 9 | Party laptop: Codex re-login, autoplay run, real-phone run on the hotspot with a few real gifts | 1.5 h | 12-18 morning, before 12:00 |

Total ≈ 17.5 h (16.5 h on the critical path). **Recommendation**: go, behind the two gates. Every failure ends as "no
tag", so the exchange cannot break; the cost is time taken from real-phone reliability work, which item 9 partly
covers.

## 8. As built (game integration, 2026-12-17)

- **Core**: `GiftState.PriceShot` (photo take: 1, +1 per retake; a crop does not change it), `PriceStatus`, `Price`,
  `PriceHidden`; `WhiteElephantState.PriceOff` ("selfTest"). `GiftPricing` (`Session/GiftPricing.cs`) holds the post-check, the
  exact totals and the wording; `web/play/js/price.js` mirrors the wording. Names show in the current language only
  (docs/DESIGN.md §3), so a list line is `Thermos bottle  NT$800–1,200`, not both names.
- **Server**: `Photos/GiftPricer.cs` (`IGiftPricer`, `NodeGiftPricer`, `FakeGiftPricer`, `GiftPriceQueue`) and
  `Game/GameHost.Prices.cs`. Image: the auto-crop if it appears within 2 s, else a centre 80 % crop, ≤ 1024 px. Cache and live
  log under `<data>\gift-price\` (`cache\`, `live\<gameId>.jsonl`; images in `img\` are deleted after each call; Codex runs in
  `work\`). The self-test is a file check (Node, price.mjs, codex.exe, `~\.codex\auth.json`), no model call.
- **Installed app**: `tools\build.ps1` copies the portable Node, `tools\gift-price\{price.mjs,prompt.md,schema.json}` and the
  `@openai/codex-win32-x64` vendor folder (codex.exe) into `server\gift-price\` with the repo layout mirrored (about 545 MB
  unpacked; `-NoGiftPrice` leaves it out). It uses the Windows user's Codex login (`~\.codex`): log in on the party laptop.
- **Model**: default `gpt-6.1-terra` at low effort (docs/GIFT_PRICE_BENCHMARK.md: the only setting that passed); luna and
  the effort stay selectable (`giftPriceModel`, `giftPriceEffort` in settings.json, kept per laptop).
- **Dev**: `--fake-prices` (server; the game passes it on) answers a fixed 3-item estimate after 3 s.

## 9. Open question

1. Is the party laptop this one (with the `~/.codex` login)? If not, Codex needs a login on that laptop (item 9).
