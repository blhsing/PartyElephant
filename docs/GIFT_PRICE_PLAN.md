# Gift price estimate: plan

Status: **plan only, nothing built** (written 2026-12-16, party 2026-12-18 17:00, freeze 2026-12-18 12:00).

Goal: when a gift is unwrapped in the white elephant, look up its price range in the Taiwanese market (NT$) with
gpt-6-luna at low effort through the Codex SDK harness, and show it on the TV and the phones. Before shipping,
benchmark luna low against luna medium and terra low and pick by the rule in §3.4.

## 1. The flow today

| Step | Code | What happens |
|---|---|---|
| Choose | `web/play/js/screens-we.js` `buildStatus()` | the current player taps **Unwrap** (`{t:'we', act:'unwrap'}`) or Steal |
| Unwrap | `src/PartyElephant.Core/Session/Session.WhiteElephant.cs` `WeUnwrap()` | turn becomes `AwaitingPhoto`, emits `photoRequest`; the player's phone opens the camera at once (`photos.js` `openCapture`); any phone may take it |
| Upload | `src/PartyElephant.Server/Game/GameHost.Phone.cs` `HandlePhotoChunk()` / `CompletePhoto()` | 48 K-char base64 chunks; `PhotoStore.Prepare()` makes a ≤ 1600 px JPEG and a 320 px thumb (`photos/{giftId}.jpg`, `.thumb.jpg`) |
| Accept | `Session.AcceptPhoto()` | creates the `GiftState` (`SessionState.cs`), emits `unwrap` + `photoAdded`, and **calls `NextTurn()` immediately** |
| Auto-crop | `src/PartyElephant.Server/Photos/GiftCropper.cs` (saliency model, own worker thread) → `GameHost.OnCropDone()` → `Session.SetAutoCrop()` | writes `.crop.jpg`, emits `giftCropped` |
| TV | `game/src/Screens/WhiteElephantScreen.cs` `Reveal()` | the photo pops up big with "X unwrapped gift #n", then drops into the owner's `GiftFrame` (`game/src/Ui/GiftFrame.cs`) after **2.9 s**; hovering a frame opens the large side preview (`_previewCaption`) |
| Phones | `screens-we.js` `giftGrid()`, `photos.js` `openViewer()` | the gallery tile (photo, `#n`, owner, steal dots) and a full-screen viewer on tap |

**The gift is identified only by its photo.** There is no typed name or description anywhere (`GiftState`,
`GiftView`, `HistoryGift` in `src/PartyElephant.Core/Views/Views.cs` carry only ids, owner, steals, photo version
and crop). Adding a text field to the phone would add friction to every turn, so the plan uses the photo.

**Timing budget.** After `photoAdded` the reveal card is up for 2.9 s, then the next turn starts: a 5 s jump-in
countdown (`GameSettings.JumpInSeconds`, default 5) and the next player's choice (typically 10 to 40 s). A price
cannot realistically land on the reveal card (see the smoke timing in §2.5), so it lands **on the gift's frame**
while the next turn runs. Targets: **p50 ≤ 12 s, p95 ≤ 20 s** from photo saved to price shown; a hard cut-off at
**30 s**, after which the lookup is dropped and nothing is shown. A fast next unwrap can overlap, so the pricer
runs up to 2 jobs at once.

## 2. The caller (Codex SDK harness)

### 2.1 What the harness supports (checked)

- `tools/codex-driver/driver.mjs` drives `@openai/codex-sdk` (`Codex().startThread({model, modelReasoningEffort,
  sandboxMode, approvalPolicy, workingDirectory, skipGitRepoCheck})`), run with the portable Node through
  `tools/codex-driver/run.ps1`. It goes through the user's `~/.codex` profile (ChatGPT login, loopback gateway
  `openai_base_url = http://127.0.0.1:18080/v1`).
- SDK types (`node_modules/@openai/codex-sdk/dist/index.d.ts`): `ModelReasoningEffort` = minimal … persistent;
  `ThreadOptions.webSearchMode` = `disabled | cached | indexed | live`, `networkAccessEnabled`; `TurnOptions.outputSchema`
  (JSON schema → the final `agent_message` is JSON); input `local_image` by path; `turn.completed.usage` gives
  input / cached / output / reasoning tokens; `CodexOptions.config` overrides any `config.toml` key per process.
- Model catalog (`~/.codex/models_cache.json`): **`gpt-6-luna`** (efforts low … max, default medium) and
  **`gpt-6.1-terra`** (low … ultra, default low; "excels at visual understanding"). **There is no `gpt-6-terra`**;
  the plan uses `gpt-6.1-terra`. Both have `web_search_tool_type: text_and_image` and `supports_image_detail_original`.

### 2.2 Smoke calls made while planning (2, tiny)

| Call | Result |
|---|---|
| `gpt-6-luna` low, "reply OK", stock driver | OK. CLI start to `thread.started` 3.4 s, turn 7.1 s, 11 769 input tokens (the Codex agent prompt, uncached), 5 output |
| `gpt-6.1-terra` low, same | name accepted, then `Reconnecting… 1/5 (Selected model is at capacity. Please try a different model.)`; killed at 120 s |

Both runs also logged `codex_login … Failed to refresh token: 401` (luna still answered through the gateway).
**Before the party the Codex login must be refreshed and re-tested on the party laptop.** Terra being at capacity
on a weekday afternoon is a real risk for a live feature; the benchmark records capacity errors as failures.

### 2.3 New caller: `tools/gift-price/`

- `price.mjs`: one function `priceGift({ image, text?, model, effort, search })` → JSON. Shared by the service and
  the benchmark so both measure the same code.
- `service.mjs`: a long-lived sidecar started by the LAN server (portable Node path from `ServerOptions`), JSON
  lines on stdin/stdout: `{id, image, photoVersion}` in, `{id, ok, price | error, ms, usage}` out. Node starts once;
  each lookup is one `thread.run()` (the SDK spawns one `codex exec` per turn).
- Thread options: `model: "gpt-6-luna"`, `modelReasoningEffort: "low"`, `sandboxMode: "read-only"`,
  `approvalPolicy: "never"`, `webSearchMode: "disabled"` (see 2.4), `skipGitRepoCheck: true`, `workingDirectory`
  = an empty folder `.local/gift-price/work` (the agent must not see the repo).
- `CodexOptions.config` overrides to cut latency and tokens: no MCP servers and plugins (the profile enables
  `node_repl`, computer-use, browser, `codex_apps`…), `model_verbosity = "low"` (profile says high), no notify hook.
  Measure the token and time drop in the benchmark's first run.
- Input: `[{type:'text', text: PROMPT}, {type:'local_image', path}]`. The image is the **auto-crop** when it is
  ready within 2 s of the photo (`photos/{giftId}.crop.jpg`), else the full photo; either is downscaled to 768 px
  long side into the work folder and deleted after the call.
- Prompt (fixed, English, no player or company data): identify the main gift item; estimate the usual retail price
  range of a new one in Taiwan (PChome 24h, momo, Shopee TW, brand stores) in TWD; give names in zh-TW (Taiwan
  wording) and English; say `identifiable: false` when the item is unclear or wrapped.
- `outputSchema`:

```json
{ "type": "object", "additionalProperties": false,
  "required": ["identifiable", "nameZh", "nameEn", "lowTwd", "highTwd", "confidence", "sources"],
  "properties": {
    "identifiable": { "type": "boolean" },
    "nameZh": { "type": "string", "maxLength": 24 }, "nameEn": { "type": "string", "maxLength": 40 },
    "lowTwd": { "type": "integer" }, "highTwd": { "type": "integer" },
    "confidence": { "type": "number", "minimum": 0, "maximum": 1 },
    "sources": { "type": "array", "maxItems": 3, "items": { "type": "object", "additionalProperties": false,
      "required": ["site", "url"], "properties": { "site": { "type": "string" }, "url": { "type": "string" } } } } } }
```

- Post-check in `price.mjs`: parse failure, `!identifiable`, `confidence < 0.5`, `low < 50`, `high > 30000`,
  `high < low` → **no price**. Widen ranges narrower than ±15 %, cap `high/low` at 3, round to NT$50 under 1 000
  and NT$100 above. `sources` is empty when search is off.

### 2.4 Web search

The SDK and both models support live search, but the 2026-12-07 research evaluation measured **luna low with web
search at 45 to 56 s** (`docs/KART_BROADCAST_PLAN.md` §4.2), far past the 20 s budget. Live path: **search off**,
model knowledge only. The benchmark adds a small luna-low + `webSearchMode: "live"` arm (15 items) to see whether
search buys accuracy worth a later, slower "refined" price; it is not on the party path.

### 2.5 Where it runs, failure, caching

- **Where**: the party laptop, inside the LAN server process tree (the server already runs there and has the
  upstream link, `docs/ARCHITECTURE.md`, `docs/NETWORK.md`). It needs the Codex login and `tools/codex-driver/node_modules`
  (or a copy under `tools/gift-price/`) on that laptop.
- **Privacy**: only the downscaled image and the fixed prompt leave the laptop. No names, room code, game id or
  company name. Codex keeps session logs in `~/.codex/sessions` (they include the image): the service deletes its
  own session files after each call, or the host clears them after the party.
- **Timeouts**: `AbortController` at 30 s per call; one retry only on capacity / 5xx and only if ≥ 15 s remain.
- **Fallback**: the gift shows nothing at first; a small "pricing…" shimmer on the frame after 3 s; on success the
  tag pops in; on failure or cut-off the shimmer just fades. The game never waits for the price.
- **Off switch**: the server runs a 1-call self-test when the white elephant starts; if it fails, pricing is off for
  that game (a host-only note in the side panel).
- **Cache**: key = SHA-256 of the uploaded bytes + model + effort, file `prices/{hash}.json` in the data dir
  (`Persistence/DataStore.cs`). A retake (new `PhotoVersion`) triggers a new lookup; the crop toggle does not.

## 3. Benchmark and eval

### 3.1 Configurations

| Arm | Model | Effort | Search | Items |
|---|---|---|---|---|
| A (default) | `gpt-6-luna` | low | off | all |
| B | `gpt-6-luna` | medium | off | all |
| C | `gpt-6.1-terra` | low | off | all |
| D (side) | `gpt-6-luna` | low | live | 15-item subset |
| E (control, optional) | `gpt-6-luna` low via the Responses API at the loopback gateway (`OpenAiResponsesModel` in `src/PartyElephant.Core/Broadcast/TextModels.cs`) | low | off | 15-item subset, to measure the harness overhead |

### 3.2 Test set (40 items, `tools/gift-price/bench/items.csv`)

- Typical office gift-exchange items NT$300 to 1 500: mugs, thermos bottles (Thermos, Tiger, Zojirushi), scented
  candles, plush toys, board / card games, Bluetooth speakers, desk lamps, power banks, hand cream sets, tea and
  coffee gift boxes, cosmetics, blankets, umbrellas, mini humidifiers, LEGO small sets, Starbucks cards / tumblers,
  kitchen gadgets. About 10 branded and 30 generic; 5 cheap outliers (≤ NT$200) and 5 dear ones (≥ NT$2 000) to
  test the range rule.
- **Photos**: 25 CC0 photos found through Openverse with the method of `docs/media/CREDITS.md` (record author,
  link, SHA-256); 15 shot by us on a phone in party conditions (on a table, wrapping paper and a hand in frame, mixed
  light), run through `PhotoStore.Prepare` and the `GiftCropper` so the input matches the live path. Each item also
  has a one-line text description, used only for a text-only check (arm A, text input) in case photos must not be sent.
- **Ground truth, by hand** (about 2 h): for each item search PChome 24h, momo and Shopee TW on the same day; take
  up to 10 new-item listings (no bundles, no used, shipping excluded); truth = the median, band = p25 to p75; generic
  items use the first 10 listings matching the description. Record URLs and the date in `items.csv`. A scraper is not
  worth it (anti-bot pages, two days left).

### 3.3 Metrics (`score.mjs`)

| Metric | Definition |
|---|---|
| Latency p50 / p95 | wall time of `priceGift()` (includes the `codex exec` start), and the model turn alone |
| Hit rate | predicted [low, high] contains the truth median; also reported: overlaps the truth band |
| Log-ratio error | mean and median of \|ln(pred midpoint / truth median)\|; share within ln 1.5 |
| Item ID accuracy | `nameEn`/`nameZh` names the right kind of item (and brand when it is visible); a judge pass (Opus at low effort) pre-marks, a human checks the disagreements |
| Format failure | timeout, capacity error, schema-invalid JSON, or post-check rejection of an identifiable item |
| Cost per call | tokens from `turn.completed.usage` × the model's list price (input, cached, output, reasoning); the ChatGPT login bills plan usage, so this is an equivalent |

Runs: each item once per arm, plus 3 repeats on a 15-item subset for stable p95 (about 40 × 3 + 15 × 2 × 3 + 30 ≈
240 calls, ≈ 3 M input tokens with the stock prompt, less after the 2.3 overrides). Arms are interleaved per item,
2 calls in flight (like the party), on the party laptop's network.

### 3.4 Decision rule

1. Eligible: p95 ≤ 20 s, format failure ≤ 5 %, item ID ≥ 85 %, hit rate (contains median) ≥ 60 %.
2. Pick A (luna low) unless B or C is eligible **and** beats A by ≥ 10 points of hit rate or ≥ 20 % lower mean
   log-ratio error, at ≤ 3× A's cost per call. Ties go to the cheaper and faster arm.
3. If nothing is eligible, the feature stays **off** for the party.
4. D only informs a possible later "refined price"; E decides whether to keep the Codex harness or drop to the
   direct call if the harness overhead alone breaks the p95.

### 3.5 Layout and report

```
tools/gift-price/
  price.mjs  service.mjs  prompt.md  schema.json  package.json (codex-sdk, or reuse ../codex-driver/node_modules)
  bench/items.csv  bench/photos/ (CC0 + ours; CREDITS.md beside them)  bench/run.mjs  bench/score.mjs
.local/gift-price/bench/<date-time>/  results.jsonl (one line per call: arm, item, ms, usage, raw, parsed, error)
                                      summary.md   (table per arm: p50, p95, hit, overlap, log error, ID, fail, cost)
```

`run.mjs --arms A,B,C --items all --repeat 1 --concurrency 2`; `score.mjs <run dir>` writes `summary.md` and the
decision line. The chosen arm is set in `GameSettings` (below), not hard-coded.

## 4. TV and phone UI

- **Tag**: a small paper price tag tied to the photo's corner, two lines: `約 NT$400–600` / `≈ NT$400–600` (current
  language first, `I18n`), the item name under it (`保溫瓶 · Thermos bottle`, short), and a tiny `AI 估價 · AI estimate`.
  Ranges only, never one figure.
- **TV**: on the gift's `GiftFrame` (corner sticker, pops with `Kit.Pop`, no new SFX), in the hover preview caption
  (`_previewCaption` → second line), and on the `Reveal()` card only if the price is already known (retakes). Host
  side panel: a **Hide price** button per gift next to Retake / Crop (`WhiteElephantScreen.cs` actions).
- **Phones**: a compact tag on the gallery tile (`screens-we.js` `giftGrid`, inside `.gift`), the full tag in the
  viewer footer (`photos.js` `openViewer`). **No sound and no vibration** (phones only play sound in Sizzle Cube;
  `fx.js` `soundAllowed()` already enforces it; the price code calls neither `play()` nor `vibrate()`).
- **Art and design**: the tag's look (shape, string, colour from `docs/DESIGN.md` palette, type sizes, the pricing
  shimmer) goes to **astra** via `tools/codex-driver` (`run.ps1 driver.mjs --name price-tag --prompt …` with a
  screenshot of the WE screen and the phone gallery). It is drawn in code (`PanelBox` / CSS), so no textures; if a
  3D tag were wanted it would be Blender + CC0 only. No AI images.
- Strings in `game/i18n/zh-TW.json`, `game/i18n/en.json` and the phone strings.

## 5. Code changes (outline)

| Area | File | Change |
|---|---|---|
| Core | `Session/SessionState.cs` | `GiftState.Price` (`GiftPrice(Low, High, NameZh, NameEn, Hidden)`), `PricePending` |
| Core | `Session/Session.WhiteElephant.cs` | `SetGiftPrice(giftId, photoVersion, price)` like `SetAutoCrop` (ignored if the photo changed), `HideGiftPrice()`; events `giftPriced`, `giftPriceHidden` |
| Core | `Views/Views.cs`, `Session/Session.Views.cs` | `GiftView.Price`, `HistoryGift.Price` |
| Core | `Settings/GameSettings.cs` | `GiftPrices` (bool), `GiftPriceModel`, `GiftPriceEffort` |
| Server | new `Photos/GiftPricer.cs` (`IGiftPricer`, like `IGiftCropper`) | owns the Node sidecar, cache, 30 s cut-off, self-test |
| Server | `Game/GameHost.cs`, `GameHost.Phone.cs`, `GameHost.Display.cs` | enqueue after `CompletePhoto` / `StubPhoto` (wait ≤ 2 s for the crop), post results to the game loop, host `giftPriceHide` message |
| TV | `Screens/WhiteElephantScreen.cs`, `Ui/GiftFrame.cs`, `Screens/SettingsPanel.cs` | tag, shimmer, preview line, Hide button, settings toggle beside the white elephant rows |
| Phone | `web/play/js/screens-we.js`, `photos.js`, CSS, strings | tile tag, viewer tag |
| Tests | `tests/PartyElephant.Tests` | Core: stale-version ignore, hide, view; server: fake pricer, timeout, cache; autoplay screenshot `we_reveal` with a fake price |

## 6. Risks

| Risk | Mitigation |
|---|---|
| Photos show people (faces, badges) | send the auto-crop; if there is no crop (`Crop == null`), send a centre 60 % crop; the prompt asks only about the item; option to send nothing without a crop (decision 3) |
| Wrong or embarrassing price (a cheap gift, a joke gift, a guess off by 3×) | range only, coarse rounding, confidence gate, "AI estimate" note, host Hide per gift, global toggle; decision 4 on cheap gifts |
| Changes the game (people steal the "dearest" gift) | that is the point or not: decision 1 |
| Venue network / gateway / Codex login fails | self-test, 30 s cut-off, show nothing; the game never waits |
| Terra at capacity (seen today) | counts against C in the benchmark; no live fallback to terra |
| Laptop load (Godot TV + server + Node + `codex exec`) | 2 jobs max, `BelowNormal` priority, measure CPU during the bench |
| Deadline | stage gates below; default off until the gates pass |

## 7. Work items and estimates

| # | Item | Estimate |
|---|---|---|
| 1 | Test set: 25 CC0 photos + 15 own shots, ground truth on PChome / momo / Shopee | 2.5 h (mostly by hand) |
| 2 | `price.mjs` + schema + config overrides + latency check | 1.5 h |
| 3 | `run.mjs`, `score.mjs`, run arms A to E, review | 2.5 h |
| 4 | Gate 1 (end of 12-16 / morning of 12-17): pick the arm or stop | — |
| 5 | Core state, views, settings, tests | 2 h |
| 6 | Server `GiftPricer`, sidecar, cache, self-test, tests | 3 h |
| 7 | Astra tag design brief and review | 1 h (parallel) |
| 8 | TV tag, preview, Hide button, settings | 2 h |
| 9 | Phone tag, viewer, strings | 1.5 h |
| 10 | Autoplay run, real-phone run on the party laptop's hotspot, Codex re-login there | 1.5 h |
| 11 | Gate 2 (12-17 22:00): merged and green, or the feature ships off | — |

Total about 17 h over roughly 1.5 working days. **Recommendation**: worth trying only behind the two gates and with
`GiftPrices` **off by default**, turned on by the host after the 12-18 morning check. Everything fails to "no tag",
so the party flow cannot break; the real cost is the time taken away from real-phone reliability work before the
12:00 freeze. If time is short, do items 1 to 4 only and decide from the numbers.

## 8. Decisions for the user

1. Show prices at all during the exchange (it changes steal choices), or only on the final gallery / podium?
2. Default for the party: off until the morning check (recommended), or on.
3. Privacy: auto-crop or centre crop is enough, or send nothing when there is no clean crop?
4. Cheap gifts: always show the range, or hide when the high end is below the party's budget floor (what is the floor)?
5. "gpt-6-terra" does not exist in the catalog: OK to benchmark `gpt-6.1-terra`?
6. Is the party laptop this one (with the `~/.codex` login), and may it spend plan usage (≈ 240 benchmark calls plus
   ≈ 40 at the party)?
7. Accept the 20 s p95 / 30 s cut-off budget, i.e. the tag lands during the next turn, not on the reveal card?
