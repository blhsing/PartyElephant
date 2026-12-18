# Party Elephant — message protocol

All messages are UTF-8 JSON objects with a type field `t`, camelCase members. Each module owns its section; add,
don't rewrite others'. Binary data (gift photos) is base64 in JSON chunks (§2.6) — simple and good enough.

## 1. Identity

Owner: server (core-server engineer).

- `playerKey`: 128-bit random, base64url, created and kept by the phone (`localStorage`, origin = the Azure page).
  Private: identifies the player to the laptop server. Never shown to other phones or the TV (in no view or
  history). A player may own several keys (portal popup + browser, after a `claim`). Max 128 characters.
- `playerId`: small int assigned by the server per game session; public. Kept across save/restore and `newGame`.
- `room`: 6-character code (A–Z without I/O, 2–9) chosen by the laptop and kept in settings (`roomCode`); shown on
  the TV.
- `giftId`: `<gameId>-<n>` (e.g. `20261224-201500-ab12-3`), globally unique; it is also the photo id
  (`photos\<giftId>.jpg`, `photos\<giftId>.thumb.jpg`).
- JSON everywhere: camelCase members, enums as camelCase strings (`"roundResults"`, `"perOwner"`), null members
  omitted. Use `PartyElephant.Core.CoreJson.Options` (Godot deserializes with the same options).

## 2. Phone ⇄ laptop server (over WebRTC data channel or Azure relay — same messages)

Owner: server (semantics) + transport (delivery). Transport guarantees ordered delivery per phone and tells the
server `connected(connId)` / `disconnected(connId)`. The server hands every message to `IPhoneTransport.Send` as a
pre-serialized `System.Text.Json.JsonElement` (already camelCase); transports write its raw text.
Dev (`--dev`): `http://localhost:47801/` serves `web/play` at the root (`index.html`, `/js/net/connection.js`, …),
and the page connects through the transport module's `/api/play` (same envelopes as Azure, WebRTC included, §5).
A raw socket carrying these messages as one JSON object per text frame is at `ws://localhost:47801/ws` (used by the
page only with `?devws`, and by the bare test phone at `http://localhost:47801/__dev`, which is also served at `/`
until `web/play/index.html` exists).
Connection switches (relay → direct): the new connection's `hello` takes the player over (`bye{replaced}` to the
old one); the old connection's later disconnect is ignored (no disconnect, no pause).

### 2.1 Phone → server
| t | fields | when |
|---|---|---|
| `hello` | `playerKey`, `name?`, `avatarId?`, `lang`, `client` (`portal`\|`browser`), `ua`, `vibration?` (bool), `auth?` (TMC mode: the laptop's sign-in token; ignored with TMC sign-in off) | on every (re)connect; nothing else is accepted before it (except `tmcSignin`) |
| `tmcSignin` | `account` (employee ID or e-mail), `password` | TMC mode only (docs/TMC_LAPTOP_MODE.md), after `tmcNeeded`: the laptop checks it through the online service; answered with `tmcSignin` |
| `claim` | `playerId` | "That's me" after a portal→browser switch (target must be disconnected; the requesting phone must not be registered yet) |
| `setName` | `name` | lobby, waiting late joiner, or before first registering; must fit the width budget (below) |
| `setAvatar` | `avatarId` | same (ids starting `bot:` are reserved for bots) |
| `ready` | `ready` (bool) | practice |
| `pick` | `paint?` (0..35, an index into the 36 player colours), `talent?` (`sugarRush`\|`groupHug`\|`iceRink`\|`towHook`\|`sootCloud`\|`switcheroo`), `car?` (`dasher`\|`gingersnap`\|`snowplow`\|`cometsled`\|`windup`\|`bigstocking`, RallyCars), `ready?` (bool) — any subset | kart pick (phase `pick`, Jingle Rally / Jingle Pop): change your kart colour (must be free: another participant's colour is refused with `toast.pickTaken`), your talent, your car (cars are shared; it stays your car for the next kart rounds of the session), and/or Ready (may be taken back); a bad value or the wrong phase answers `toast.pickInvalid` |
| `in` | `sx`,`sy`,`b`,`tx`,`ty`,`f`,`seq` (= `PlayerInput`; `b` bits: 1 = A, 2 = B, 4 = C item (Drive: item slot 1; the sim falls back to slot 2 when slot 1 has no ready item), 8 = D talent, 16 = E item slot 2 (Drive only, additive); Drive scheme: `tx` = the phone's wheel angle (turned like a steering wheel in the landscape plane, level = 0) steers, A accelerate (right half of the screen), B brake (left half), A+B while steering = drift) | while a minigame runs (≤60/s; may be dropped/unreliable; an older `seq` is ignored) |
| `vis` | `visible` (bool) | page visibility / focus change |
| `quit` | — | player quits (after confirmation on the phone); answered with `bye{reason:"quit"}` |
| `rejoin` | — | a player who quit comes back (also automatic on their next `hello`) |
| `we` | `act`: `unwrap` \| `steal` + `giftId` \| `jump` | white elephant: unwrap/steal on your own turn; `jump` ("I will go next!") during the jump-in countdown — answered with `weJump` |
| `photo` | `upId`, `seq` (0,1,2… in order), `last`, `data` (base64 JPEG chunk ≤ 48 KB) | gift photo upload (any phone; ≤ 12 MB) |
| `getPhoto` | `giftId`, `size` (`thumb`|`full`), `crop?` (bool; default = the variant the game shows) | view a gift photo |
| `uplink` | `ssid`, `password` | provider phone hands its hotspot credentials to the laptop (after `uplinkReq`) |
| `prefs` | `lang?`, `vibration?` (bool) | language / vibration change (the phone also persists both locally) |
| `settings` | `open` (bool) | the settings sheet opened / closed. During `countdown`/`playing` an open sheet pauses the minigame for everyone (reason `phoneSettings`) until closed, 60 s per opening, 120 s per round; ignored for bots. Resent after a reconnect while the sheet is open |
| `skipWait` | | stop waiting for the phones in settings whose wait passed 15 s (`canSkip`); refused with toast `settings.skipNotYet` earlier. The host `resume` command skips at once |
| `gfxAdjust` | | the player changed Graphics or Resolution. While a Jingle Rally or Jingle Pop round (practice, countdown or run) they take part in is paused for any reason, they now hold the game (reason `graphicsAdjust`) until `gfxReady`; the first change of a pause starts a 60-s clock, after which every such hold drops and further changes in the same pause hold nothing. Ignored outside such a pause (the change just applies) and for bots. A disconnect drops the hold. The phone sends it after any change during a kart game; the server decides |
| `gfxReady` | | the player is happy with their graphics: their `graphicsAdjust` hold ends (an open settings sheet of theirs stops holding too). Sent from the Ready card over the frozen game or from the settings sheet |

### 2.2 Server → phone
| t | fields |
|---|---|
| `welcome` | `playerId`, `you` (PlayerView), `registered` (name and avatar set), `canEdit` (may rename / re-pick now), `taken` (avatarIds held by humans; bot-held ones are free to pick), `phase`, `lang`, `room`, `demo`, `nameBudget` (10.0), `nameWidth` (width of your current name), `nameUnits` (the width table, below), `tmc?` (true: a TMC player, whose name is the AD name and is not typed) |
| `tmcNeeded` | `expired?` (true: the token sent was not valid). TMC mode: sign in first (no `welcome` until then) |
| `tmcSignin` | `ok`, `token?` (keep it; send it as `auth` in every `hello`), `name?` (the AD name as shown), `error?` (`badLogin`\|`unreachable`\|`notConfigured`\|`hostKey`\|`throttled`\|`invalid`\|`busy`\|`off`) |
| `tmcOff` | the host turned TMC sign-in off: the phone's waiting `hello` has been let in (a `welcome` follows) |
| `reject` | `reason` (`nameTaken`\|`avatarTaken`\|`kicked`\|`full`\|`locked`\|`invalid`\|`nameTooLong`), `detail?` (`name`\|`avatar`\|`claim`\|`playerKey`). `kicked`/`full` are followed by the connection closing. A `hello` whose name/avatar is taken still gets `welcome` (unregistered) followed by the `reject`s |
| `state` | `phase`, `you`, `registered`, `canEdit`, `labelStyle` (host setting: `name`\|`badge`, what the kart and avatar labels of the drive views show), `playing` (you take part in the current minigame), `players` (PlayerView[]), `minigame?` (MinigameInfo + `rulesKey` = `mg.<id>.rules`), `paused`, `pauseReason?`, `pauseReasons` ([{`reason`, `playerId?`, `secondsLeft?`, `canSkip?`}]; `secondsLeft` for `phoneSettings` and `graphicsAdjust`: seconds until the game goes on by itself; `canSkip` only for `phoneSettings`: whether `skipWait` is allowed yet), `resumeIn?` (whole seconds), `round`, `rounds`, `lastRound`, `phaseEndsIn?` (whole seconds: kart pick, countdown, round results), `lastResults?` (during `roundResults`), `taken`, `room`, `demo` (every player is a bot: the game plays itself). Sent only when changed (≤ 10/s) |
| `fb` | `state?`, `progress?`, `lives?`, `hint?` — the current minigame cue (an `fb` with none of them = clear); `haptic?`, `strength?` (0..1). Cue fields ≤ 20/s, on change. **Haptics are one-shot events**: never coalesced away, at most one per `fb`, at most one per 66 ms per phone (later ones queue), not sent to players with vibration off |
| `sz` | Sizzle Cube live view of **your own pan only** (see "Phone views" under Minigame frames): `k` (tick), `s`, `f`, `q`, `p`, `pa`, `c`, `nd`, `oi` (%), `ev?`, `geo?`; while cooking also `ak`, `an`, `ph` (own-pan prediction); once done or out (not in practice) `fp?`, `w`, `wn` (the pans still cooking, for the split-screen watch view). ~30/s on the direct channel (unreliable `in` channel: drop stale `k`), ~20/s on the relay; the first one per connection and minigame carries `geo` and is sent reliably |
| `we` | `view`: WhiteElephantView (whole, on change) |
| `photo` | `giftId`, `size`, `seq`, `last`, `data` (base64 chunk ≤ 48 KB), `missing?` (true: no such photo) |
| `photoReq` | `giftId?` (null = the gift being unwrapped), `forPlayerId`, `retake` — any phone may take this photo now |
| `photoAck` | `upId`, `ok`, `giftId?`, `retake?`, `error?` (`sequence`\|`tooLarge`\|`notAnImage`\|`notWanted`) |
| `weJump` | `ok`, `reason?` (`taken`: someone else jumped in first \| `notEligible`: you rank lower than the next player, already had your turn, or quit \| `notOpen`: no countdown running, e.g. a robbed player goes next) |
| `toast` | `key`, `args` (`toast.settingsChanged`, `toast.weNotAllowed`, `toast.pickTaken`, `toast.pickInvalid`) |
| `uplinkReq` | — the host chose this phone to provide internet: turn its hotspot on and send `uplink` |
| `bye` | `reason` (`quit`\|`replaced` — another connection took over this player) |

Name width (PLAN §3 "Name length", `NameRules.Width`, budget `NameRules.Budget` = 10.0 units): each text element of
the cleaned name counts — Chinese / full-width (East-Asian Wide) / emoji **2.5**; space **0.5**; `ijlI.,'`!|:;`
**0.5**; `ftr1-()[]/` **0.7**; `mwMW` **1.4**; other capitals **1.15**; other letters, digits and symbols **0.95**
(accented letters count as their base letter). Tiers come from the Fredoka advance widths. So 4 CJK = 10 fits and 5
do not; "Christopher" 9.4, "Alexander" 8.05 fit, "Maximiliano Jr" does not; 8 capitals fit, 10 do not.
A name over the budget is rejected with `nameTooLong` (hello and `setName`); the phone can use `nameUnits` to show
the room left.

Haptic names: minigames use `Contracts.Haptics` (`tap`, `tick`, `go`, `bump`, `hit`, `out`, `win`, `cooking`,
`flipNow`, `land`, `dash`, `warning`, and for Jingle Rally `boost`, `drift` (a drift tier was reached) and `bell` (last lap and the flag; also for
the item and talent steps); `PhoneFeedback.Vibrate` without a name is sent as `tap`). The server adds
`go` (every participant, when a round starts playing), `tap` (ready toggle acknowledged), `win` (round winners),
`yourTurn` (white elephant: your turn, also after being robbed), `stolen` (white elephant: your gift was taken) and
`yourChance` (white elephant: a jump-in countdown opened and you may jump in).

PlayerView: `id`, `name`, `avatarId` (bots get a real, exclusive avatar from `data/avatars.json`, chosen deterministically; `bot:N` only if none is free), `points`, `rank` (1-based and unique; 0 in the lobby),
`connected`, `ready`, `left` (quit or kicked; stays in the ranking), `late` (waits for the next minigame),
`isProvider`, `isBot`, `hidden`, `kicked`, `playing`, `squaredPoints`, `joinSeq`, `slot` (stable 0..35 seat for colours / numbers / split cells: lowest free at registration, kept for the whole game — also while away or after quitting — freed only by leaving in the lobby, re-packed by join order on `newGame`; equals `MinigamePlayer.Slot`, which may therefore have gaps), `roundPoints` (int or null per
round index), `lang`, `vibration`, `botSkill?` (bots: effective skill `easy`|`normal`|`hard`|`expert`), `botSkillOverride?` (bots: per-bot override, null = global), `paint?` (kart colour 0..35 picked for the kart games; from the first kart pick on), `talent?` (kart talent id, likewise), `car?` (the RallyCars id this player races in the current kart round: chosen on the phone, else the Dasher for people and a seeded car for bots; null outside a kart round).

WhiteElephantView: `order` (turn order, worst-ranked first; quitters excluded), `queue` (still to get a fresh turn),
`currentPlayerId?` (null during the jump-in window), `turn` (`jumpWindow`\|`choosing`\|`awaitingPhoto`\|`bonusDraw`\|`done`),
`forbiddenGiftId?` (just taken from the current
player: no immediate steal-back in this chain), `stealable` (giftIds the current player may steal), `canUnwrap`,
`gifts` ([GiftView: `giftId`, `number`, `ownerId`, `unwrappedBy`, `stealCount`, `locked`, `photoVersion` (append
`?v=` to photo URLs to bypass caches after a retake), `ownerHistory`, `cropped` (the auto-crop is shown; photo URLs serve it), `crop?` ({`x`,`y`,`width`,`height`,`imageWidth`,`imageHeight`} on the original; null = no clear object / not computed yet), `priceStatus` (`none`\|`pending`\|`ready`\|`failed`: the AI price estimate, docs/GIFT_PRICE_PLAN.md; `none` while prices are off), `price?` (GiftPrice {`items` [{`nameZh`, `nameEn`, `quantity`, `low`, `high`} whole NT$ per unit, exactly as estimated], `totalLow`, `totalHigh` (exact Σ quantity × low / high), `unpriced` (items listed but not priced: show the total as "≥ NT$totalLow" and a "+N not priced" line), `model`}; null = none yet, nothing recognised (no tag), hidden by the host or prices off), `priceHidden` (the host hid it), `bonus` (a Santa's Bonus Sack gift: never stealable)], `stealLimit`, `stealLimitScope`
(`perOwner`: a player who has been robbed N times keeps whatever they hold now — their gift is locked;
`perGift`: a gift stolen N times is locked), `timesRobbed` ({playerId: n}), `retakeGiftId?`, `wrapped`, `log` (acts `unwrap`, `steal`, `jump`, `bonus`, `bonusUnwrap`),
`jumpInSeconds`, `nextInLineId?`, `jumpSecondsLeft?`, `jumpEligible` (playerIds), `jumpedBy?`, `jumpedOver?`, `bonusRemaining`, `bonusWinners` (playerIds), `bonusWinnerId?`, `bonusPending` (the awaited photo is the bonus gift's), `bonusSecondsLeft?`, `bonusWeights?` ({playerId: weight}, during the reveal), `giftPrices` (AI gift
prices are shown and looked up: the `giftPrices` setting is on and the start-up check passed), `priceOff?` (host-only note: `selfTest` = the
check failed when the exchange started, prices are off for this game; `giftPriceRetry` tries again).

Gift prices (docs/GIFT_PRICE_PLAN.md): every unwrap or retake photo is queued on the laptop for an AI estimate (portable Node +
`tools/gift-price/price.mjs` + `codex exec`; only the cropped photo, ≤ 1024 px, leaves the laptop), in unwrap order, 2 at a time, 90 s
timeout, one retry on capacity / exec errors, cached by image + model + effort. The result lands whenever it is ready (`giftPriced`), also
after a steal, after the exchange (and in the history record) or after a new game (history only). A retake cancels the old lookup. The
setting `giftPrices` (on by default) and `giftPriceModel` / `giftPriceEffort` (`gpt-6.1-terra` / `low`, docs/GIFT_PRICE_BENCHMARK.md; luna stays selectable in settings.json) are in GameSettings. Phones never
play a sound for prices.

Jump-in countdown (PLAN §5): before each fresh turn (including the first) the turn state is `jumpWindow` for
`jumpInSeconds` (paused time does not count). Eligible: players still waiting for their turn, not quit, ranked
higher than `nextInLineId`. The first `we{act:"jump"}` the server receives wins: the jumper takes this turn and
their own later turn is used up; `nextInLineId` stays next and the next hand-off opens a new window. No window when
a robbed player goes next, when the setting is 0, or when nobody is eligible. A save restored mid-window restarts
the countdown.

Bots (PLAN §3): `totalPlayers` set ⇒ in the lobby bots = total − humans, live (a joining human replaces a bot,
a leaving one brings it back; off ⇒ no bots). Once started, bots stay to the end; raising the total adds bots as
late joiners at once; lowering (or turning it off) removes bots — newest first, marked `left`, points kept — at the
next round break; a late human adds to the total. Bots only hold avatars and names no human uses: a human may pick
either and the bot switches (`botAvatarChanged` / `botRenamed`). Bots never take part in the white elephant (one
gift per human; skipped with fewer than two humans). **Demo** (`demo: true`): every player was a bot at `start` —
practice skipped, every phase advances on its own (podium after 8 s), then a new demo game starts; a phone that
joins makes it return to the lobby at the next round break (`stopDemo` does it at once); nothing goes to history.
`--bots N` sets `totalPlayers = N`.

## 3. Godot display ⇄ server (`ws://127.0.0.1:47800/display`)

Owner: server + godot-spine. Several displays may connect; all get the same stream.

Server → display:
| t | fields |
|---|---|
| `hello` | `server`, `protocol` (1), `dev`, `devUrl?`, `dataDir`, `photoUrl` (template) — first message |
| `session` | `view`: full SessionView, on any change (coalesced 50 ms) |
| `frame` | `game` (minigame id), `tick`, `practice`, `final?`, `data` = `IMinigame.Snapshot()` (≈60 Hz during practice/countdown/playing). When a round ends, one last frame with `final: true` (the finishing tick, with its `end` and last elimination events) is sent before the `roundResults` event and session update |
| `event` | `name`, `data` (below) |
| `net` | `status` (NetworkStatus), `portalProblem?` (captive portal i18n key, e.g. `net.problem.portalPort`), `cloud?` (Azure link: {`state`: `idle`\|`connecting`\|`online`\|`offline`\|`rejected`, `room`, `error?`, `since`} — the lobby's internet/cloud warning), `phoneUrl?` (phone page address for the TV) — on connect and on any change |
| `reply` | `cmd`, `id` (echoed), `ok`, `data?`, `error?` — answer to every `host` command |

SessionView: `version`, `gameId`, `phase` (`lobby`\|`pick`\|`practice`\|`countdown`\|`playing`\|`roundResults`\|`podium`\|
`whiteElephant`\|`finished`), `paused`, `pauseReasons` ([{`reason`: `phoneDisconnected`\|`phoneHidden`\|
`hostUnfocused`\|`manual`\|`phoneSettings`\|`graphicsAdjust`, `playerId?`, `secondsLeft?`, `canSkip?`}]), `resumeIn?` (seconds left of the 3-s resume countdown; only while a minigame is played, phase `Playing`), `round`
(1-based), `rounds`, `roundsPlayed`, `minigameOrder`, `minigame?` (MinigameInfo), `rulesKey?`, `phaseEndsIn?`,
`lastRound`, `playSeconds`, `timeLeftSeconds?`, `players` (PlayerView[], join order), `lastResults?` ({`round`,
`minigameId`, `placements`: [{`playerId`, `place`, `points`}]}), `whiteElephant?` (WhiteElephantView, kept in
`finished`), `settings` (GameSettings), `takenAvatars` (human-held), `endedByTimeLimit`, `demo`.

GameSettings: `minigames`, `rounds`, `timeLimitMinutes?`, `timeLimitMode` (`abort`\|`finish`), `whiteElephant`,
`rallyLaps` (1..5, default 3: laps of a Jingle Rally race), `rallyTimeOfDay` (`random`|`day`|`sunset`|`night`, default `random`: the light of a Jingle Rally race; `random` picks day, sunset run or night with equal odds from the match seed, the mirrored track stays its own 50/50; `sunset` = the light follows the race from afternoon to night, docs/RALLY.md "Time of day"), `rallySplitScreen` (default true: with 1 to 4 humans the TV shows their chase cameras in a split screen instead of the director cut; bots never split), `labelStyle` (`name`|`badge`, default `name`: the floating player labels above avatars and karts in the minigames, on the TV and the phones, show the name alone, whole and never folded, overlapping ones simply overlap with the nearest on top; `badge` = the slot badge with the player's tag plus the name, folding to the badge where labels overlap; lists, the minimap, podiums and the lobby keep their badges either way), `stealLimit`, `stealLimitScope`, `jumpInSeconds` (0..60, default 5, 0 = off), `bonusGifts` (0..99, default 0 = off: Santa's Bonus Sack extra gifts, PLAN \u00a75), `bonusMode` (`weighted` default | `lowest`: weighted draw during the exchange, or cheapest exchanged gift first after it), `totalPlayers?` (1..36; null = off: bots fill the places humans do not take, PLAN §3 "Bots"), `botSkill` (`easy`|`normal`|`hard`|`expert`, default `normal`), `language` (`zh-TW`\|`en`), `musicOn`, `musicVolume` (0..1), `sfxOn`, `commentaryOn` (default true), `commentaryVolume` (0..1, default 0.8; the hosts' voices of KART_BROADCAST_PLAN), `crowdVolume` (0..1, default 0.8; crowd noise, separate from the hosts), `duckUnderHosts` (default true: while a host speaks the music steps back 9 dB and the sound effects 6 dB, from the Commentary bus level), `hostVoicePlayByPlay` (default `pbp_hotblood`) and `hostVoiceColour` (default `col_cheery`): voice ids of `game/data/voices.json`, an unknown id falls back to the seat's default, `broadcastUrl?` (address of the broadcast speech service; empty/null = none),
`partyCity?`, `partyGroup?`, `partyGroupSpelling?` (free text, at most 40 characters, one line; city and group are never defaulted, the spelling is what the speech model says instead of the group name), `nameJokes` (default true: gentle name jokes by the hosts), `partySetupDone` (the first-time party-setup step was answered), `sfxVolume`, `hotspotName`, `hotspotPassword`, `roomCode`, `uplink?`, `display` ({string: string}, free-form
window/display preferences owned by the Godot game).

Events (`event.name` → `data`): TMC mode only: `tmcProblem` {kind: `unreachable`\|`hostKey`\|`notConfigured`} (phones cannot sign in), `onlineHistory` {employeeId} (an online record arrived). `phase` {phase, round}, `gameStarted` {order}, `roundStarting` {round, minigame,
restart}, `roundResults` (RoundResultView), `ready` {playerId, ready}, `pick` {playerId, paint, talent, car, ready}, `pickDone` {picks: [{playerId, paint, talent, car}]} (the kart pick ended, practice begins), `playerJoined` {playerId, late},
`playerUpdated`, `playerLeft` {playerId, removed}, `playerReturned`, `playerKicked`, `playerClaimed`,
`playerConnected`, `playerDisconnected`, `eliminated` {playerId, quit}, `paused` {reasons}, `resuming` {seconds},
`resumed`, `gfxAdjusting` {playerId, secondsLeft}, `gfxReady` {playerId}, `gfxTimeout` {playerIds}, `timeLimitAbort` {round}, `settingsChanged` {changes: SettingsChange[], adjusted: setting keys clamped by
the mid-game rules}, `whiteElephantStarted` {order}, `weTurn` {playerId, robbed?, cancelled?}, `weSkipped`,
`unwrap` {playerId, giftId}, `steal` {playerId, giftId, fromPlayerId}, `photoRequest` {giftId?, forPlayerId,
retake?}, `photoAdded` {giftId, retake, photoVersion}, `historyChanged` {gameId, giftId, cropped} (a saved history record was updated), `giftCropped` {giftId, cropped, auto, crop, photoVersion} (auto-crop applied, or the host toggled it), `photoProblem` {problem: `photo.crop.noModel`|`photo.crop.failed`} (once; photos stay uncropped), `giftPriceStatus` {giftId, status} (lookup queued: `pending`, or `failed`), `giftPriced` {giftId, priced (false: nothing recognised), items}, `giftPriceHidden` {giftId, hidden}, `giftPricesOff` {reason: `selfTest`\|null}, `priceProblem` {problem: `price.noRuntime`\|`price.noCodex`\|`price.noLogin`\|`price.off`} (the start-up check failed), `weJumpWindow` {nextPlayerId, eligible, seconds}, `weJumped`
{playerId, overPlayerId}, `bonusDraw` {playerId, remaining}, `whiteElephantDone`, `gameFinished` {gameId}, `newGame`, `botAvatarChanged` {playerId, avatarId} (a human took the bot's avatar), `botRenamed` {playerId, name} (a human took the bot's name),
`restored`, `networkError` {op, error: i18n key — `NetworkOperationException.ProblemKey` (`net.problem.*`/`net.err.*`), else `net.err.cancelled`/`net.err.unexpected`; details only in the log}. A failed host command replies `error` = such a key (`error.unexpected` for non-network failures).

Display → server: `{t:"host", cmd, id?, …}`:
| cmd | arguments | notes |
|---|---|---|
| `start` | — | lobby → first practice (needs ≥ 1 player). Registered phones that are not connected become `late` (join at the next minigame once back; they never pause the game) |
| `forceStart` | — | practice → countdown without waiting for Ready; in the kart pick (`pick`): ends it, practice begins with the picks as they are |
| `next` | — | skip round results; leave the podium (→ white elephant or finished) |
| `pause` / `resume` | — | resume also waives phones that are still away (they pause the game again on their next drop) and skips settings waits; it does not end `graphicsAdjust` holds (those end with the players' `gfxReady` or after 60 s) |
| `focus` | `focused` | Godot window focus (unfocused → auto pause) |
| `kick` | `playerId` | only while paused (`error: "notPaused"`); the phone is banned until the host unblocks it |
| `unkick` | `kickId` | unblock a kicked player (any time; `kickId` from SessionView `kicked[]`): a player kicked mid-game rejoins as themselves on their next hello, one kicked in the lobby joins as new |
| `settings` | `settings` (GameSettings) | reply `data`: {settings (effective), changes, adjusted}; saved to settings.json. Hotspot name/password take effect only with `network{op:"restartHotspot"}` after the host confirms |
| `resetSettings` | — | defaults, keeping hotspot name/password, room code and uplink and the party setup |
| `save` / `load` / `deleteSave` | `name` | `load` restarts a mid-minigame round from practice, manually paused |
| `listSaves` | — | `data`: [{name, savedAt, phase, players, round, rounds}] |
| `history` / `historyGet` | — / `gameId` | `data`: [HistorySummary {gameId, finishedAt, players, rounds, winner}] / HistoryRecord |
| `playerHistory` | `names` (up to 64) | `data`: {players: [PlayerRecord {name, gamesPlayed, wins, podiums, bestRank, bestRankField, bestPoints, avatars, lastSeen}] for the names that have a record (exact match), known: how many players the file holds}. The local file `playerhistory.json` (next to settings.json) is updated when a game ends (bots, kicked players and demo games do not count; a game counts once) |
| `clearPlayerHistory` | - | forgets every player and deletes the file (host menu "clear history") |
| `onlineStatus` | - | TMC mode (docs/TMC_LAPTOP_MODE.md): `data` {keySet, keySource (`env`\|`stored`), url, pending (round results waiting to upload), lastError}. A TMC player's `playerHistory` record also carries `online` (OnlineRecord) |
| `onlineKey` | `key` (empty = remove) | stores the online host key (DPAPI, never shown again); `data` as `onlineStatus` |
| `onlineTest` | - | asks the online service a harmless `players` query with the key; `ok` false with `unreachable` or `notConfigured` |
| `retake` | `giftId` (null cancels) | the next photo from any phone replaces it |
| `giftCrop` | `giftId`, `use` (bool), `gameId?` | host only: show the auto-crop (`true`) or the original (`false`); `error: "noCrop"` when the gift has no crop. A gift of the current game changes live (and its history file, if the game has finished); a gift of an earlier game (`gameId`, or derived from the gift id `<gameId>-<n>`) is changed in `history<gameId>.json` (event `historyChanged` {gameId, giftId, cropped}). Logged (`cropOn`/`cropOff`) and in history (`gifts[].cropped`, `crop`). A crop that finishes after the game ended is written into its history record too |
| `giftPriceHide` | `giftId`, `hide` (bool, default true), `gameId?` | host only: hide or show one gift's AI price everywhere (TV, phones, history). A gift of the current game changes live; an earlier game's in its history file (like `giftCrop`). Logged (`priceHide`/`priceShow`) |
| `giftPriceRetry` | — | host only: run the start-up check again (after `priceOff: selfTest`) and queue every gift without a price; `ok` false while the check still fails (`error: "noExchange"` outside the exchange) |
| `weCancelTurn` | — | awaiting photo → back to choosing; jump-in window → same as `weSkipCountdown`; otherwise skip the current player to the end of the queue |
| `weSkipCountdown` | — | end the jump-in countdown now: the next player in line starts |
| `newGame` | — | fresh lobby with the connected (non-quit) players, bots and settings; disconnected phones rejoin by `hello` |
| `addBots` / `removeBot` | `count` / `playerId` | raise the player total by `count` (bots fill it) / lower it by one and remove that bot (lobby: at once; in a game: marked left) |
| `botSkill` | `playerId`, `skill` (`easy`\|`normal`\|`hard`\|`expert`\|null = follow the global setting) | per-bot skill override |
| `stopDemo` | — | demo running: back to the lobby now |
| `devWe` | `playerId`, `act` (`unwrap`\|`steal`\|`jump`\|`photo`), `giftId?`, `stubPhoto?` | `--dev` only (else `error: "devOnly"`): white elephant choice on behalf of a human player without a phone (bots never take part in the white elephant); used by the game's `--autoplay` (added by godot-spine). A bot's `unwrap` gets a generated stub photo at once (unless `stubPhoto: false`); `photo` supplies a stub photo for any pending unwrap/retake; `jump` errors carry the `weJump` reason |
| `getSession` | — | `data`: SessionView |
| `network` | `op`: `status` \| `startHotspot` \| `stopHotspot` \| `restartHotspot` \| `setup` \| `uninstallSetup` \| `useAuto` \| `adapters` (reply `data` = upstream candidates) \| `useAdapter{adapter, playerId?}` \| `requestUplink{playerId}` (sends `uplinkReq` to that phone) | results of slow operations arrive as `net` updates or `event networkError` |

HistoryRecord (`history\<gameId>.json`): `gameId`, `startedAt`, `finishedAt`, `settings`, `minigameOrder` (played
rounds), `ranking` ([{id, name, avatarId, rank, points, squaredPoints, left, kicked, isBot, joinedAt,
roundPoints}]), `rounds` ([{index, minigameId, placements, finishedAt}]), `settingsChanges` ([{at, round, phase,
key, oldValue, newValue}], raw JSON values, password masked), `gifts` ([{giftId, photoId, number, finalOwnerId,
unwrappedBy, stealCount, ownerHistory, cropped, crop, price?, priceHidden}]; a price that arrives after the game ended is written in), `whiteElephantLog`, `endedByTimeLimit`.

Gift photos for the display: `GET http://127.0.0.1:47800/photos/{giftId}.jpg?size=thumb|full[&crop=1|0][&v=photoVersion]` (thumb ≤ 320 px,
full ≤ 1600 px, JPEG, EXIF orientation applied). Health: `GET /health`.
`&crop=1|0` forces the cropped / original variant (e.g. the history browser, using `gifts[].cropped`); without it,
the variant the current game shows. Auto-crop (PLAN §5): every new photo (unwrap or retake) is cropped off the game
loop by a local IS-Net model (docs/MODELS.md); the original is always kept (`photos\<giftId>.jpg`), the crop is
`photos\<giftId>.crop.jpg` (+ `.crop.thumb.jpg`); a new crop is on by default and bumps `photoVersion`.

## 4. Laptop ⇄ Azure (`wss://test-officialwebsite.azurewebsites.net/PartyElephant/api/host?room=CODE`)

Owner: transport. Implemented by `PartyElephant.Cloud` (Azure) and `Server/Transport/CloudHostLink` (laptop).

The Azure app is stateless and in memory only: rooms exist while their host socket is open. It never logs message
contents (logs show only a masked room code `AB****` and connect/disconnect events).

**Opening a room.** The laptop opens the WebSocket with:
- `room`: 4–12 characters `A–Z 0–9` (case-insensitive; the game uses 6, PROTOCOL §1).
- Header `X-PE-Room-Secret`: a per-laptop random secret (kept in `%LOCALAPPDATA%\PartyElephant\transport.json`).
  A second host for a live room is refused with HTTP **409** unless it sends the same secret, in which case it
  replaces the old socket (closed with 4409; its phones are closed with 4410 and reconnect to the new one). This
  lets a laptop whose connection dropped take its room back before Azure notices the old socket is dead.
- Header `X-PE-Host-Key`: required only when the Azure app has a host key configured (`Cloud:HostKey` in its
  `appsettings.Local.json`); wrong or missing → HTTP **401**. Laptop side: `Transport:HostKey` or env `PE_HOST_KEY`.
  Not configured at present.
- Other refusals before the upgrade: 400 bad room code, 503 too many rooms (500).

**Frames** (UTF-8 JSON text, one object per frame, ≤ 256 KB from the laptop, ≤ 128 KB from phones; `peer` is the
id Azure gives each phone socket, 12 base64url characters):

| Azure → laptop | fields | meaning |
|---|---|---|
| `ready` | `room` | the laptop is now the room's host |
| `open` | `peer`, `ip` (public address as Azure sees it), `ua` (≤ 300 chars) | a phone socket joined |
| `close` | `peer` | that phone socket is gone |
| `link` / `unlink` | `peer` | the phone attaches / detaches its relay path (§5.2) |
| `msg` | `peer`, `m` (a §2.1 message object) | relayed game message |
| `sig` | `peer`, `s` (§5.3) | WebRTC signaling from the phone |
| `pong` | — | answer to `ping` |

| laptop → Azure | fields | meaning |
|---|---|---|
| `msg` | `peer`, `m` (a §2.2 message object) | relay to that phone |
| `sig` | `peer`, `s` | WebRTC signaling to that phone |
| `kick` | `peer`, `reason` (≤ 60 chars) | Azure sends the phone `bye{reason}` and closes it with 4000 (available; the laptop's transports close a relayed connection in-band instead, §5.4) |
| `ping` | — | keepalive; the laptop sends one every 20 s |

Frames to a `peer` that is gone are dropped silently. Limits (per socket, token bucket): laptop 4000 frames/s and
16 MB/s, phone 120 frames/s (burst 240) and 512 KB/s (burst 1 MB); over the limit the socket is closed (4429).
Outgoing queues are bounded (phone 512 frames / 4 MB, laptop 8192 / 32 MB): a socket that cannot keep up is
closed (4503) rather than silently losing frames. Any socket that sends nothing for 75 s is closed (4408).

**Close codes** (both endpoints): 4000 closed by the game (kick: the phone must not reconnect by itself), 4400 bad
room / request, 4401 host key, 4404 no host for this room, 4408 idle, 4409 host replaced / room taken, 4410 the
host left (phones retry), 4413 frame too big, 4429 rate limit, 4503 overloaded / room full (64 phone sockets) /
too many phone sockets from one IP (120; every phone on the hotspot shares the laptop's public IP). 4502 (online
paths only, below): the online service is not reachable through the tunnel; retry later.

**HTTP**: `GET …/PartyElephant/api/health` → `{ok, app, version, rooms, phones}`; `GET …/api/room/{code}` →
`{live}` (whether a laptop hosts it now; lets a page say "game not running" before connecting).

**Party Elephant Online** (`src/PartyElephant.Cloud/Tunnel/TunnelFront.cs`; docs/ONLINE_CONTRACT.md "Cloud routing"): the
same app is the internet front of the online service on aiservices, which keeps InternetTunnel connections open to
`…/PartyElephant/_tunnel/connect` (`X-Tunnel-Key` = `Tunnel:Key`). `…/online/*` (WebSocket `/online/ws`), `…/api/online/*`
and `…/admin/*` are forwarded to it whole (path base included, query unchanged); every other path stays here.
`GET …/_tunnel/status` → `{connected, connections}`. While no tunnel is open (after a wait of `Tunnel:WaitSeconds`,
default 3 s) a forwarded request answers **503** `{"error":"offline"}` (`Retry-After: 10`), and a forwarded WebSocket is
accepted and closed with **4502 `offline`**; an open one is closed with 4502 too when the tunnel or the service goes
away. A WebSocket the service itself refuses with a 4xx is closed with 4000 + that status (e.g. 4401, 4404), reason
`refused`. Close codes the service sends pass through unchanged. Tested by `deploy/tunnel-harness`.

**Laptop behaviour** (`CloudHostLink`): connects when a room is set (`SetRoom`), reconnects with exponential
backoff 1 s → 30 s (±25 % jitter; 30 s after a 401/409), pings every 20 s and reconnects after 65 s without any
frame. `Status`/`StatusChanged`: `Idle` (no room) · `Connecting` · `Online` · `Offline` (with error text) ·
`Rejected` (401/409). When the socket drops, every relayed phone gets `OnDisconnected`; direct WebRTC channels
already open are not affected.

## 5. Phone ⇄ Azure (`wss://…/PartyElephant/api/play?room=CODE`) and `connection.js`

Owner: transport. The phone page never speaks this protocol itself: it uses `web/play/js/net/connection.js`
(§5.1), which carries the §2 messages over the best path and hides switching and reconnects.

### 5.1 `connection.js` API (ES module, no build step)

```js
import { connect, send, sendInput, close, getConnection, STATES } from './js/net/connection.js';

const conn = connect(room, {
  hello: () => ({ t: 'hello', playerKey, name, avatarId, lang, client, ua }),   // required
  onMessage: (msg) => { /* every §2.2 message */ },
  onState: (state, detail) => { /* see below */ },
}, { /* options, all optional */ });

conn.send({ t: 'setName', name });            // reliable, ordered → true (sent or queued) / false
conn.sendInput({ t: 'in', sx, sy, b, tx, ty, f, seq });   // unreliable, latest wins → true / false (dropped)
conn.state;    // 'connecting' | 'direct' | 'relay' | 'offline'
conn.rtt;      // ms, last keepalive round trip on the active path (relay: phone ⇄ Azure only), or null
conn.close();  // stop for good (e.g. after the player quits); conn.reconnect() starts again
```

- `connect(room, handlers, options)` opens the connection and keeps it open; calling it again closes the previous
  one. The module-level `send`, `sendInput`, `close` and `getConnection()` act on the latest connection.
- **`handlers.hello()`** is called on **every new path** (first connect, each reconnect, each relay ⇄ direct switch)
  and its result is sent first on that path, before anything else. Return the full `hello` (§2.1) with the
  current name/avatar/language. The page does not send `hello` itself.
- **`handlers.onMessage(msg)`** gets the server's messages from the active path only. The server answers each
  `hello` with `welcome` + `state`, so after a switch or reconnect the page simply receives a fresh `welcome`
  (treat it as idempotent). Messages from a path being left (for example the server's `bye{reason:"replaced"}` to
  the old path) are dropped by connection.js; a `bye` that reaches `onMessage` is real.
- **`handlers.onState(state, detail)`** fires on every change. `detail` = `{ reason, dev, rtt }`:
  - `connecting` — no path yet or just lost one; retrying (first 8 s).
  - `relay` — connected through Azure (a phone's inputs take an extra internet round trip).
  - `direct` — WebRTC data channel to the laptop (normal on the game Wi-Fi).
  - `offline` — no path for 8 s, or a reason that needs the player/host: `reason` is
    `noHost` (the laptop is not hosting this room: wrong code or game not started; keeps retrying every 3–15 s),
    `hostLeft` / `network` / `busy` (keeps retrying), `full` (room full), `badRoom` (bad code; stopped),
    `closed` (the game closed this phone: kicked, room full, or this player continued on another device; or
    `close()` was called; stopped until `reconnect()`). The server's own `reject`/`bye` usually arrives just before.
- **`send(msg)`**: reliable and ordered on the current path. While no path is up, messages are queued (max 64,
  dropped after 15 s; `in` is never queued) and sent right after the next `hello`. Messages sent just before a
  path switch may arrive after messages sent on the new path; the server's `welcome`/`state` resync covers it.
- **`sendInput(msg)`**: for `in` packets (and anything else droppable). Direct: the unordered, no-retransmit `in`
  channel; dropped when that channel is backed up. Relay: at most 30 per second, latest wins (sent ≤ 33 ms later).
  Not connected: dropped (returns false). Keep sending at your own rate (≤ 60/s); the server ignores older `seq`.
- Options: `base` (URL of the app root, default: two folders above `connection.js`, i.e. `…/PartyElephant/`),
  `direct: false` (relay only), `iceServers` (override the STUN list Azure sends), `dev: true` (raw mode for the
  server's bare dev socket `ws://localhost:47801/ws`, messages unwrapped, no WebRTC; also `?devws` in the page URL).
- Automatic behaviour: reconnects the Azure socket with backoff (0.2 s, then 0.5 s → 10 s; 3 s → 15 s while there
  is no host), retries now when the page becomes visible again or the browser goes back online, keeps a 25 s
  ping on the Azure socket and a 3 s keepalive on the data channel (no answer for 8 s → back to relay), retries the
  direct path after a failure forever (3 s, 6 s, 12 s, 24 s, then every 30 s), and at once on a network change
  (`online`, Network Information `change` on Android, or a new Azure socket). There is no "not on the game Wi-Fi ⇒
  relay only" rule: the internet-provider phone, on mobile data with its own hotspot / USB tether serving the
  laptop, keeps trying and normally gets a direct channel over that link (PLAN §6). Phones without
  `RTCPeerConnection` (some captive-portal mini-browsers) stay on the relay.
- Local development: the dev server (`--dev`, port 47801) maps `/api/play` with these same envelopes
  (`MapPhoneDevEndpoint`, room ignored), so a page served from `http://localhost:47801/` uses relay and direct
  exactly as on Azure. Diagnostics page: `…/PartyElephant/js/net/test.html?room=CODE` (state, RTT, echo and
  input tests; `&nodirect` = relay only; `&base=<url>` = use another Azure/Cloud base).

### 5.2 Wire protocol (what connection.js does; for other clients and debugging)

Phone → Azure frames: `{"t":"link","on":true|false}` attach/detach the relay path (Azure tells the laptop
`link`/`unlink`; a `msg` also implies `link`), `{"t":"msg","m":{…}}` a §2.1 message, `{"t":"sig","s":{…}}` §5.3,
`{"t":"ping","at":<number>}` → `{"t":"pong","at":…}`.

Azure → phone frames: `{"t":"ready","peer":"…","ice":[{"urls":["stun:…"]}]}` first (the room has a live host),
`{"t":"msg","m":{…}}` a §2.2 message, `{"t":"sig","s":{…}}`, `{"t":"pong"}`, and `{"t":"bye","reason":…}` just
before Azure closes the socket (`noHost`, `badRoom`, `full`, `rate`, `tooBig`, `hostBusy`, or the laptop's kick
reason). Close codes as in §4.

Sequence: socket open → `ready` → `link on` → `msg{hello}` (relay path up, the laptop's server sees connection
`relay:cloud:<peer>`) and, in parallel, the WebRTC offer. When the data channel opens: `hello` on it (connection
`webrtc:<n>-<pc>`), and once the first message arrives on it, `link off` (the server sees the relay connection
disconnect after the new one has its `welcome`). If the channel fails: `link on` + `hello` again on the relay.
The Azure socket stays open while direct (signaling for a later re-attempt); if it drops, an open data channel is
not affected and connection.js reconnects the socket in the background.

### 5.3 WebRTC signaling (`s` objects)

The phone offers; the laptop (SIPSorcery) answers. `pc` is a phone-chosen id (≤ 64 chars) for one attempt.

| phone → laptop | laptop → phone |
|---|---|
| `{type:"offer", pc, sdp}` | `{type:"answer", pc, sdp}` |
| `{type:"cand", pc, candidate, sdpMid, sdpMLineIndex}` (trickle; `candidate` starts with `candidate:`) | same |
| `{type:"close", pc}` (attempt abandoned) | `{type:"unavailable", pc?, reason?}` (no `pc`: direct is switched off on the laptop) |

Data channels, both created by the phone before the offer: `msg` (`ordered: true`, reliable) for every §2 message,
and `in` (`ordered: false, maxRetransmits: 0`) for `sendInput` and the server's `SendUnreliable`. Both carry one
JSON object per text message.

Laptop candidates (`CandidatePolicy`): host candidates on **every interface that is up**, re-read after every
address change (SIPSorcery's own process-wide address cache is cleared then), ordered game hotspot
(`192.168.137.0/24`) first, then the upstream link (interfaces with a default gateway, or
`WebRtcPhoneTransport.UpstreamAddress`: the provider phone's Wi-Fi hotspot, e.g. Android 192.168.43.x, iPhone
172.20.10.x, or a USB/Bluetooth tether), then other addresses; plus STUN (server-reflexive) candidates. Dropped:
loopback, link-local, `198.18.0.0/15`, and adapters that are loopback/tunnel/virtual by type or name (Hyper-V,
vEthernet, WSL, Docker, VPNs, tun2socks/DeskFerry …; the hotspot's Wi-Fi Direct virtual adapter is kept).
Interfaces are judged by name and type, not subnet, because the iPhone hotspot range overlaps Hyper-V's.
Phone candidates: browsers usually hide host addresses behind `*.local` names; the laptop keeps them (SIPSorcery
tries mDNS) and in any case learns the phone peer-reflexively from the phone's connectivity checks to the laptop's
host candidate. WebRTC uses UDP ports 47810–47909 on the laptop (one per phone); the network module's firewall
rule allows them inbound from `LocalSubnet` (game hotspot and upstream link) for the server exe.

### 5.4 Transport control messages

Types starting with `_` belong to the transport and never reach the server or the page:
- `{"t":"_ping","n":…}` (phone, every 3 s on the `msg` channel) → `{"t":"_pong","n":…}` (laptop).
- `{"t":"_bye","reason":…}` (laptop → phone, on the data channel, or on the relay inside `msg`): the server
  called `IPhoneTransport.Close` for the connection on that path. connection.js stops (state `offline`, reason
  `closed`, no automatic reconnect) **only if that path is its active one** (kick, room full, another device took
  over this player). The server also closes the path a phone has just left (reason `replaced`, right after the
  phone's `hello` on its new path); that `_bye` arrives on an inactive path and is ignored. The Azure socket is
  not closed for this, since it may be carrying the phone's signaling for the direct path.

## Minigame frames

Owner: minigame-sims (`src/PartyElephant.Core/Minigames/**`). These are the `data` of a display `frame` message
(`IMinigame.Snapshot()`), serialized with System.Text.Json web defaults (camelCase). C# record types live in
`PartyElephant.Core.Minigames` (`SizzleFrame`, `GlideFrame`, `TrapdoorFrame`, `BumperFrame`) so the Godot side can
deserialize into them directly. Units: metres, seconds, radians; floats rounded to 0.01 (angles/quaternions 0.001).
Largest frames measured with 36 bots: sizzle ≈ 6.6 KB, glide ≈ 5.7 KB (with motion descriptors), bumper ≈ 4.8 KB, trapdoor ≈ 2.4 KB.

**Common**
- `t`: simulation tick (60 per second since the minigame started).
- `ev`: recent events `{t, k, p}` = tick, kind, playerId (`-1` = none). An event stays in every frame for 20 ticks
  so a 30 Hz stream never misses one; the renderer plays each event once by remembering the highest `t` it
  handled (several events can share a `t`). An optional `v` (strength) is present on some kinds (e.g. bumper `pop`, `land`) and omitted otherwise. Kinds common to all games: `quit` (player left), `end` (game over).
- Every participant appears in the per-player list in every frame (also when out), in the order passed to `Start`.

**Phone feedback** (`PhoneFeedback`, sent as `fb`): `state`, `progress`, `lives`, `vibrate`, `hint`, `haptic`,
`hapticStrength`. `haptic` is set only on the tick the effect happens (one-shot); `vibrate` stays true for 6 ticks
after a key moment as the generic fallback, so a 20 Hz on-change sender sees it once. Hint keys (i18n, phone UI
owns the texts): `mg.common.watch`, `mg.common.respawning`, `mg.sizzle.hintWait`, `mg.sizzle.hintFlip`,
`mg.sizzle.hintDone`, `mg.sizzle.hintWeak` (flick harder), `mg.sizzle.hintStrong` (flicked too hard),
`mg.sizzle.hintTilt` (the cube was lost from a toss with the pan held well tipped), `mg.glide.hint`, `mg.trapdoor.hint`,
`mg.trapdoor.hintCount`, `mg.bumper.hint`. States: sizzle `cooking|flipNow|air|lost|done|out`; glide
`flying|hit|respawn|out|won`; trapdoor `move|countdown|respawn|out|won` (trapdoor `progress` = shove readiness 0..1 for the cooldown ring; `bump` haptic when shoved); bumper `rolling|dashReady|charging|respawn|out|won` (bumper `progress` = charge 0..1 while `charging`, otherwise dash readiness 0..1 for the cooldown ring);
any game `spectate` for an unknown player id. `level` (sizzle only): cook of the face currently on the pan, 0 raw … 1 done … 2 burnt (capped), `null` while the cube is in the air, lost, all done or the player is out; the server forwards it rounded to 0.05. `detail` (sizzle only): cook 0..2 of the six faces as the phone draws the cube, in the order [down (on the pan), up, front (toward the player / pan handle), right, back, left], taken from the cube's current orientation (also while it is in the air, so the phone can animate the tumble from the `flip` cue); `null` when the cube is lost, all done or the player is out. The server rounds to 0.1 and resends only on change.

**Phone views** (`IMinigame.PhoneView(playerId, full)`, Sizzle Cube as `sz`, Jingle Rally as `view`): a live picture of the player's
own part of the scene, sent only to that player's phone so it can draw it in 3D (the phone shows its own pan, cube
and avatar like its TV cell). Message `sz` = `{ t:"sz", k, …view }`, `k` = the minigame tick (60/s; it restarts at 0
for the real round after practice: a phone resets its buffer when `k` goes back). Rate: every 33 ms on the WebRTC
data channel (sent unreliably on the `in` channel, so a late or out-of-order packet is simply superseded: drop any
`k` ≤ the newest one seen), every 50 ms on the Azure relay and the dev socket (reliable). The first message per
connection and minigame is "full": it adds the constant data (`geo`) and is sent reliably; a reconnecting phone (a
new connection, e.g. relay → direct) gets a full one again. An unchanged view (cube resting with its face cooked to
the 200 % cap, game paused) is resent only every 0.5 s: a phone that sees a jump in `k` should hold the previous
state until just before the new sample instead of interpolating across the gap. Typical size 110–150 bytes, ≈ 250 with the
prediction fields below (≈ 7.3 KB/s per phone at 30/s; 36 phones ≈ 265 KB/s on the game Wi-Fi). The `fb` cue stream (state, hint, sound
level, haptics) is unchanged and still drives sound, haptics and hints.

`sz` fields (a `SizzleView`, same units as the TV frame's pan below): `s`, `f`, `q`, `p`, `pa`, `c`, `nd` as in
`SizzlePan`; `oi` = oil agitation in **percent** (integer 0..100); `ev?` = this player's recent events
`[{t, k, v?}]` (tick, kind, strength; each stays in every message for 20 ticks like the TV frame's, so dedupe by
`t` + `k`); `geo?` = the `geo` array of `SizzleFrame` (full messages only).

Sizzle's **own-pan prediction** (`web/play/js/sizzlepredict.js`, the scheme of "Own-avatar prediction" below): while the player cooks
(a person, not a bot; not once done or out) `sz` also carries `ak`, `an` (as below, from `SimBase.AppliedSeq` / `AppliedRun`;
`an` stops at `SizzleCube.AnCap` = 30: half a second on one packet means the phone is not sending, so an idle pan's view stays
unchanged and is not resent) and `ph`: the pan's whole physics state after tick `k` (`SizzlePhysics.ExportState`), integers × 10000:
- head (always, 13): cube centre X[3], cube orientation Q[4] (x, y, z, w), pan tilt [2] (about X, about Z, rad), corners touching,
  sub-steps in the air, lost (0/1), the sim's rest bookkeeping as raw bits (ticks at rest ≤ 3, 256 resting, 512 airborne since the
  last rest, 1024 a new cube dropping in, 2048 lost, 4096 all done);
- moving block (25 more, only while anything in it is above 0.02 units/s or rad/s, or a toss runs): V[3], W[3], toss snap [2], lift,
  catch shift [2], toss sub-steps (−1 none; 240 per second), toss lift speed, toss snap rate [2], toss catch [2], toss pull [2],
  pan velocity [3], pan angular velocity [3]. The pan's position and orientation follow from tilt, snap, lift and shift.
A still cube's state is kept while it creeps by at most 0.0003 (solver residue), so a resting pan's `sz` stays the same.
The phone runs the same physics (a line-for-line port, parity checked by `web/test/sizzle-test.mjs` on `web/test/sizzle-vectors.json`
from `tools/sizzle-phone`) on the packets it sends, at once: the pan tilts and the cube is tossed, flies, hits and lands on the next
frame. Each `sz` is loaded and the ticks after it replayed; the difference to what was on screen fades out (~150 ms); it snaps on
discrete events (lost, a new cube, all done) and on misses above 30 cm. The flip,
hop, hit and land effects come from the prediction (the stream's copies are dropped); cooking, burning, `cooked`, `done`, `lost`,
`newcube`, the state and the cook levels stay the server's (the phone shows the cube moving at once, but searing, the gauge, a
finished face or a lost cube only when the server says so). While the cube is lost (the stream's `s` = 3, or only the prediction lost it) the pose
drawn is the stream's, the source of the cook levels the cube is painted with: a new cube is raw from its first frame, and a fling the
server did not lose comes back the way the server has it (blended), never from the counter.
**Numbered flicks** (Sizzle's `in`): the phone numbers each flick (`b` = 1..255, wrapping) and sends the number and the strength `f`
in every packet until a `sz` acknowledges one of them (`ak` ≥ the first packet carrying it; with no `ak` from an old server, 4
packets as before). `SizzleCube` tosses once per new number; a numbered flick that arrives while the pan's toss still runs waits for
it (`SizzleCube.HoldFlickTicks` = 30 ticks at most; `sz.hf` = [strength × 100, ticks left] while one waits, for the replay). `b` = 0
(bots, an old phone): a flick counts on the packet that brings it. The phone's replay anchors on a toss: while the server's pan tosses
for a number the phone tossed too, the sample matches the phone's tick of that toss plus the toss's age (`ph` carries the last
number seen in `ph[12]` × 65536). After a server stall (the online instance freezes for 0.2–0.9 s) the queued packets run on the
catch-up ticks with the newest one, so a flick made during the stall would otherwise be dropped, or tossed up to a stall late against
the phone's timeline and the cube pulled back down its arc. Samples older than one already used are ignored; corrections blend
(~150 ms) and snap only on lost / new cube / all done or a miss over 30 cm. Paused or counting down: the prediction holds. `?nopredict` on the phone
page draws the server's stream only. Sizes: a cooking phone's `sz` ≈ 250 B (max ~300 while tossing), ≈ 7.3 KB/s at 30/s.

Sizzle's **split-screen watch view** (`web/play/js/sizzlewatch.js`): once the player is done or out (not in practice), the own pan in
`sz` is frozen as it was at the finish and `sz` adds `fp?` (the finishing place), `wn` (players still cooking) and `w`: the pans
of at most `SizzleCube.WatchMax` = 6 of them, each `[id, s, f, nd, oi %, leader 0/1, q×4, p×3, pa×5, c×6]` in the units of
`SizzlePan`, in player order. The set: everyone still cooking when they fit, else the `WatchLeaders` = 3 leaders (faces done, then
the cook of the face on the pan) plus others taking turns (one non-leader cell changes hands every 6 s); a member stays until it
finishes or quits. `w` is refreshed every `WatchTicks` = 6 ticks, so the view changes ~10×/s and the hosts' "unchanged view" rule
sends it at that rate (no host change). The phone shows 2–4 cells in portrait and 4–6 in landscape by its graphics level, keeps each
cell with its player and prefers the leaders, plays them back interpolated (no prediction), and stays silent (no sizzle of other
pans). Measured at 36 players (`SizzlePhoneViewTests.Bandwidth_with_36_phones`): a finished phone ≈ 540 B per view (max ~700),
10 views/s ≈ 5.3 KB/s; a hotspot with 30 finished and 6 cooking phones ≈ 200 KB/s, all 36 cooking ≈ 265 KB/s (both modes; the laptop
sends it too: the same order as before the change).

Glide Academy `view` (a `GlidePhoneView`; **online mode only**: `GlideAcademy.PhoneViewEnabled` is off by default, so the party
laptop sends none): the whole TV scene for the phone's landscape 3D view (`web/play/js/glide3d.js`), and with `me` = -1 the
spectator view for the browser TV view (`PhoneView(-1, full)` or any id not in the round). Integers: **centimetres** for
positions, radii and speed (cm/s), centiradians for angles, centiseconds for swarm ages. Refreshed every 5 ticks (~12/s): in
between the body is identical, so the unchanged-view skip sends it at that rate. Fields: `tk` (the sim tick of this sample, not `t`: that is the message type; use it,
not `k`, for playback), `me`, `r`, `v`, `dz` (cm flown), `g` (8 ints per glider: id, x, y, z, roll, pitch, lives, state as in
`GlideBird`), `sw` (`[{id, k, z, ag, ta, g, b, m?, g0?, b0?}]` as the TV frame's swarms; `m` and the unmoved `g0` (walls) or `b0`
(balls) only on moving swarms), `cam` ([cx, cy, spread]: the flying flock's centre and spread as the TV frames it), `al` (gliders
still flying), `ev?` (the whole flock's recent events, as the TV frame's), full only: `ro` (`[{id, sl, n, a, b}]`: id, slot, name,
avatar, bot, in the order of `g`) and `r0` (starting radius). About 1–3.2 KB with 36 gliders (the TV frame: up to 5.1 KB).
For own-avatar prediction (below; absent on the spectator view): `ak`, `an` (the input acknowledgement at `tk`) and `mv` (this
player's glider velocity [vx, vy] in cm/s at `tk`, exact: the roll and pitch in `g` are derived from it and rounded).

**Own-avatar prediction** (additive; the online landscape views of Glide Academy, Trapdoor Twirl and Bumper Bash,
`web/play/js/ownpredict.js`): the phone moves its own avatar at once on its own input with a JS port of the sim's movement
(`glidephys.js`, ...; parity with the C# sim: `web/test/predict-test.mjs` replays the scripted runs in `web/test/predict-*.json` that
`PredictionParityTests` makes), and corrects it from the server's samples. No new message and no change to `in`: its `seq` (one more
per packet sent) is the input's identity. Each of these views adds, for the receiving player only:
- `ak`: the `seq` of the `in` packet this player's tick `tk` (the view's sample tick) ran on: the server runs the newest packet that
  has arrived on every tick, so a packet runs on one tick, on several (nothing newer came) or on none (a newer one came in the same
  tick). 0 = no packet yet (an Idle input).
- `an`: on how many ticks in a row, up to and including `tk`, the sim ran on packet `ak` (1 = it arrived for `tk`).
- the avatar's controllable state at `tk` that the view does not already carry exactly (Glide: `mv`; Trapdoor and Bumper: `mx`, see
  their views). Trapdoor's sample tick is `n`; Bumper's own view adds `tk` (its sample tick).

The phone remembers which packet was its newest on each of its own 60 Hz ticks. The sample matches its tick "first tick of packet
`ak`" + `an` − 1: it takes the server's state there and replays its later ticks (the rest of packet `ak`'s ticks, then every newer
packet's); the difference to the avatar on screen fades out over ~150 ms (a correction of more than 1.5 m snaps). The server stays
the authority for everything but the player's own steering: collisions with obstacles and other players, lives, falls, knock-outs.
While the server owns the avatar (Glide: state 2 falling / 3 out; Trapdoor: 2 falling, 3 out, 4 on a tilted flap, 5 flung; Bumper: 2
falling, 3 out, 4 popped up) the phone draws the server's interpolated avatar, eased in from the
predicted one, and never shows a fall or a knock-out before the server sends it. Glide's phone also draws the swarms at the predicted
glider's server tick (`tk` + the ticks replayed since), so the glider meets them where the server will have it; through a stall
they keep flying on that clock (at most 4 s past the newest data). Glide hits are **judged on the phone's picture**: the Glide
landscape screen adds to every `in` what its last frame drew, `gk` (the server tick the swarms stood at, 2 decimals), `gx`, `gy`
(its own glider, cm, sim axes); the online host passes them to `GlideAcademy.ReportView`. For a player whose phone reported in the
last 10 s (`ReportFreshTicks`), a swarm's arrival tick T is judged on the drawn glider at T (interpolated between the reports
around it; across a jump of the phone's clock, the first one after T), once a report at or after T has come; at most
`ReportWaitTicks` = 240 ticks (a stalled link), then on the sim's own position. A drawn position outside the tunnel wall (+0.5 m) is
not believed. So a hit comes exactly when the phone showed contact (the sim's glider, on packets that arrive late, with jitter or
not at all during a stall, may be tens of cm to metres elsewhere: `web/test/glide-net-test.mjs`), and its event can come up to the
wait later than the arrival. Bots, the laptop's phones and a phone without the fields are judged at once on the sim's position, as
before; the hitboxes are unchanged (`HitRadius` 0.4 m round the glider's centre, a gap's rim forgiven by 0.2 m; the drawn plane is
larger: 1.36 m wide). The phone shows its own hit (wobble, flash, shake) when the sample with it arrives, not a playback delay
later. Paused or counting
down (the sim does not tick): the prediction holds and starts over from the next sample. Both hosts send these fields (they come from
the sims: `SimBase.AppliedSeq` / `AppliedRun`); the laptop's phones see the views only in online mode or with the test flags.
`?lag=250&jitter=60` on the phone page adds a simulated round trip (half each way) with jitter to its `in` packets and to every message
it receives (`web/play/js/lagsim.js`), to feel the prediction on a fast link; `?nopredict` draws the server's avatar only.

Bumper Bash `view` (a `BumperView`, online play's landscape view `web/play/js/bumper3d.js`): the **whole rink**, the same picture for
every player (`BumperBash.SpectatorView(full)` gives it to a watcher). Sampled at 15 Hz (`BumperBash.ViewEveryTicks` = 4: between samples
`PhoneView` is null, so a host polling every 33–50 ms sends ≈ 15/s; a full one is never held back). Fields: `r` ice radius (m), `tm` s since
the start, `al` balls still rolling, `b` balls as flat int arrays `[id, s, x, y, z, vx, vz, d, c]` (cm, cm/s, dash readiness and charge in
percent; `s` as `BumperBall.S`; a ball that is out is just `[id, 3]`), `ko?` knocked-out ids first out first (not in practice), `ev?` the
frame's recent events (`hit`, `dash`, `pop`, `land`, `fell`, `spawn`, `quit`, `end`; each stays 20 ticks: dedupe by `t` + `k` + `p`), and in
full messages `r0` (start radius) and `pr` (1 in practice). 36 balls ≈ 1.5–2 KB (≈ 30 KB/s per phone). For own-avatar prediction (a
player's own view only, not `SpectatorView`): `tk` (the sample's sim tick), `ak`, `an` (above) and `mx` = the own ball at `tk`: [x, z, vx, vz]
in **mm** and mm/s (exact; the `b` entry is in cm), spin [wx, wy, wz] (crad/s), dash cooldown ticks left, cooldown length, heavy (dashing)
ticks left, charge ticks, A held (0/1), ticks since the last new packet (the A-held rule).

### sizzle — `SizzleFrame`
```
{ t, tm (s elapsed), cap (s, 180; 0 in practice),
  geo: [cube, floorR, arcR, wallDeg, rimR, depth],
  pn: [ { id, sl (slot = split cell), s, f, q:[4 ints], p:[3 ints], pa:[5 ints], c:[6 ints], nd, oi, fp, ft } ], ev }
```
The cube is a rigid body in a pan with depth, simulated by `SizzlePhysics` (Core, deterministic, 4 sub-steps per
tick). **Space** (per pan, the "stall frame"): units of ≈ 30 cm, origin = centre of the pan floor when the pan rests on
the hob, Y up, **+Z toward the player / the handle** (the TV camera and the phone's "front"), +X to the player's right.
Positions and angles in `q`, `p`, `pa` are **integers = value × 1000** (milli-units, milli-radians) to keep the 36-pan
frame small (≈ 6.6 KB).
- `geo` (constant): cube edge 0.30; pan floor radius 0.44 (flat); fillet radius 0.10 joining a straight wall at 65°;
  rim radius ≈ 0.616 at height 0.24 above the floor. Inner surface height at radius r: 0 for r ≤ floorR, then
  `arcR − sqrt(arcR² − (r − floorR)²)` up to `floorR + arcR·sin(wallDeg)`, then a straight line at `tan(wallDeg)` to
  the rim. The TV draws exactly this profile; the oil film sits 0.012 above the floor.
- `s`: 0 cooking (a face rests flat on the floor), 1 that face is done ("flip now"), 2 moving / in the air (no face
  flat on the pan: nothing cooks), 3 lost (the cube left the pan and is falling onto the hob), 4 all six done, 5 quit.
- `f`: local face index facing the pan floor. Cube-local faces: 0 +X, 1 −X, 2 +Y, 3 −Y, 4 +Z, 5 −Z (a new cube
  starts with face 3 down, `q` ≈ identity, dropped in from 0.3 above).
- `q`: cube orientation quaternion `[x, y, z, w] × 1000`, cube-local → stall frame. Interpolate with slerp.
- `p`: cube centre `[x, y, z] × 1000` (resting flat on a level pan: y = 150). During `s` = 3 it keeps flying/tumbling
  until the new cube.
- `pa`: pan pose `[ax, az, x, y, z] × 1000`: the pan's rotation is the rotation vector `(ax, 0, az)` (axis·angle,
  radians, about the floor centre: tilt from the phone plus the toss snap), then the floor centre moves to `(x, y, z)`
  (y: toss lift, plus the rise of a tilted pan pivoting on the edge of its base; x, z: the sideways toss motion).
  A pan-local point `l` is at `pos + R(ax, az)·l` in the stall frame.
- `c`: cook level per local face in percent: 0 raw, 100 cooked, up to 200 = burnt look (overcooking is harmless).
- `nd`: faces fully cooked. `oi`: oil agitation 0..1 (impacts and tosses; decays in ≈ 0.5 s) for ripples/spits.
- Events: `flip` (a toss started; `v` = flick in g), `hop` (a weak toss, < 1.2 g), `hit` (the cube struck the pan
  hard; `v` = impact speed in units/s; at most every 10 ticks per pan), `land` (settled on a face after a toss; `v` =
  hardest impact of that landing), `cooked` (a face just finished; sizzle cue), `lost`, `newcube`, `done`.
- **Controls → pan**: the phone tilt (`tx`, `ty` −1..1) tilts the pan up to 0.32 rad (low-passed, ≤ 3.5 rad/s); oil
  lets the cube slide above ≈ 7°. A flick (`f`, g above rest, clamped to 4.5) starts a toss: the pan is jerked up
  (1.95 units/s per g) and snapped about its centre (2.9 rad/s per g) so that the **low side** (where the tilt points;
  the far side when the pan is level) rises fastest, pulled back away from it, then follows the cube sideways and
  settles. The cube rolls away from the lifted side: a level flick of ≈ 1.5–2.6 g gives a quarter or half turn
  toward the player; tilting picks the direction; ≳ 3 g, or a strong flick with the pan held well tipped, throws it
  out. A new toss can start 0.38 s after the previous one.
- **Round rule**: the round runs until **every** player still in has cooked all six faces, or 180 s. Places follow
  the finishing order (same-tick finishes tie). At the cap, players not done rank below all finishers: by faces
  cooked, then by the cook (to 1 %) of the face on the pan, ties allowed. Quitters rank last, a later quit ranks
  higher. A finisher who quits keeps the finishing place. Finished pans stay `s` = 4 and take no input.
- `fp`: finishing place (1 = first; same-tick finishers share it), 0 = not finished. `ft`: seconds into the round when
  that player finished (0 = not yet). The TV cell shows DONE + `fp`.
- Haptics: `win` for the first finisher(s) at the moment they finish, `go` (strength 0.6) for each later finisher;
  no extra `win` at the end of the round. Practice: `win` on every full cube, then a new cube after 2 s.

### glide — `GlideFrame`
```
{ t, tm, r (tunnel radius), v (forward speed m/s), dz (distance flown, for scrolling),
  g: [ { id, x, y, z, rl, pt, l, s } ],
  sw: [ { id, k, z, ag, ta, g:[x,y,r, ...], b:[x,y,r, ...], m:[ {p, ph, w, a, b, d, cx, cy} ],
          g0:[...], b0:[...] } ], ev }
```
- Flock flies along +Z at z = 0; tunnel cross-section is the XY circle of radius `r` (Y up). Gliders: `x`, `y`
  position, `z` 0 (drifts back while falling), `rl` bank (+ = right), `pt` pitch (+ = nose up), `l` lives (0..3),
  `s` 0 flying, 1 blinking (just hit, invulnerable), 2 falling, 3 out (hide).
- Swarms: `z` = distance ahead (spawn at 80, pass the flock at 0, dropped below −6); each swarm keeps the speed it
  spawned with. `k` 0 = wall: everything in the tunnel is blocked except the gap circles in `g`; 1 = scatter: balls
  in `b`; 2 = giant: first ball in `b` is the giant, then small ones. `g`/`b` are flat triplets `[x, y, radius]`
  **at this frame** (already moved; interpolate between frames). `ag` = swarm age τ (s), `ta` = age at which it
  reaches the flock (hit test happens at the frame where `ag == ta`).
- **Motion** (for telegraph trails / path glows): `m` lists the motions applied in order (empty = static); `g0`/`b0`
  are the unmoved positions (present only when `m` is not empty). To draw a path, evaluate the formulas below for
  τ from `ag` to `ta` starting from `g0`/`b0`, then clamp each centre into the tunnel (gaps: |p| ≤ R − 0.6·r;
  balls: |p| ≤ R). With θ = `w`·τ + `ph`, dir = (cos `d`, sin `d`), e = smoothstep(clamp(τ/`ta`)), c = (`cx`,`cy`),
  base = the element's `g0`/`b0` position, k = element index, tri(θ) = (2/π)·asin(sin θ):

  | `p` | effect on position p (or radius r) |
  |---|---|
  | `slideH` | p += (a·sin θ, 0) |
  | `bobV` | p += (0, a·sin θ) |
  | `diagonal` | p += dir·a·sin θ |
  | `zigzag` | p += dir·a·tri(θ) |
  | `pulse` | r ×= 1 + a·sin θ (gap/ball breathes) |
  | `orbit` | p += a·(cos θ, sin θ) |
  | `windmill` | p = c + rotate(p − c, θ) (whole wall turns, gaps circle round) |
  | `pendulum` | p = c + rotate(p − c, a·sin θ) (pivot c above the tunnel) |
  | `spiralIn` / `spiralOut` | p = c + rotate(p − c, θ)·(a + (b − a)·e) (scale a → b while approaching) |
  | `figure8` | p += rotate((sin θ, ½·sin 2θ), d)·a |
  | `swirl` | p += a·(cos(θ + 1.7k), sin(θ + 1.7k)) (each element circles its own spot) |
  | `bounce` | p += (a·tri θ, b·tri(1.37θ + 1)) (ricochets inside a box) |
  | `pincers` | p.x += sign(base.x)·a·(1 − e) (two jaws close in as it arrives) |
  | `split` | p += dir·side·a·(½ − ½cos θ), side = sign(base·dir) (halves part and rejoin) |
  | `weave` | giant only: p += (a·sin θ, b·sin(0.7θ + 1)) |
  | `seek` | giant only: p moves from base toward c (flock centroid at spawn) at `w` m/s and stops there |

  On a giant swarm (`k` 2), `weave`/`seek` move only ball 0 and the other motions move only the small balls.
- **Stages** (by elapsed seconds; practice stays at 40 s difficulty): static until 20; `slideH`, `bobV` from 20;
  `diagonal`, `zigzag`, `pulse` from 35; `orbit`, `windmill`, `pendulum` from 50; `spiralIn`, `spiralOut`,
  `figure8`, `swirl`, `bounce` from 65; `pincers`, `split`, `weave`, `seek` from 80. Two motions combined from 50 s
  on, more often over time; motion speed grows with time but no element moves faster than 0.75 × glider steering
  speed (0.45 × when combined).
- Fairness: at spawn the sim checks that every flying glider can reach, from where it is, a spot that is clear at
  the arrival frame (7 m/s × 0.85 × (ta − 0.3 s), 0.15 m clearance); otherwise it regenerates (then static), and as
  a last resort opens a gap / removes balls at that glider.
- Events: `hit` (lost a life), `out` (last life), `bump` (gliders bumped hard), `swarm` (spawned), `spawn`
  (practice respawn).

### trapdoor — `TrapdoorFrame`
```
{ t, ri (pillar radius = inner floor edge), ro (outer floor edge), w (go, 1-based), wn (goes per round = 6),
  ph, cd, a, av, aa, k, sw, do, fa, pl: [ { id, x, y, z, r, s } ], ev }
```
- Ring floor in the XZ plane around the pillar at the origin; angles are `atan2(z, x)`.
- **Six goes per round.** Open trapdoors (danger): goes 1–2 one quarter (`k` 1, `sw` π/2); goes 3–4 two opposite
  quarters (`k` 2, `sw` π/2); goes 5–6 three quarters (`k` 1, `sw` 3π/2), so only one quarter is safe, centred at
  `a` + π. In every go, the danger is `k` sectors of width `sw`, evenly spaced, the first centred at `a`. The round ends
  after go 6's drop, or as soon as one player is left. Survivors tie for first. Everyone who dropped in the same go
  ties. Practice keeps cycling go 1 → 6 with respawns (`w` keeps counting up).
- `ph`: `sweep` (wheel spinning fast at constant speed, no countdown yet; lasts a random 2–5 s), `count`
  (countdown running, `cd` = seconds left 5..0), `drop` (stopped, flaps open, 1.5 s), `rest` (1.5 s: flaps close in
  the first 0.7 s).
- **Roulette spin.** `av` is the angular velocity this frame (rad/s, + counter-clockwise, 0 once stopped) and `aa`
  the angular acceleration. Each go starts faster (|av| = 5.0, 5.8, … 9.0 rad/s for goes 1–6). During `count`
  the wheel may coast at full speed for a moment (later goes coast longer), then brakes at a constant rate
  (`aa` ≠ 0, opposite to `av`) and comes to rest **exactly** at `cd` = 0. While braking, the resting angle is
  `a + sign(av)·av²/(2|aa|)`, so the renderer can show it or extrapolate: `a(t+dt) = a + av·dt + ½·aa·dt²`.
- Fairness: the brake always lasts at least 1 s + 0.15 s + (worst walk from any spot under the stop to a safe spot
  around the pillar) / 4.5 m/s × 1.15. So anyone who reacts within 1 s of the slow-down becoming visible can make it,
  even in the three-quarter goes. The worst walk is computed for the arena size.
- **Double doors.** Each open quarter is a pair of wedge-shaped flaps, each half the quarter wide. They are hinged
  along the quarter's two radial side edges (from `ri` to `ro`) and swing **down** to meet along the quarter's centre
  line (the seam). A trap of width `sw` holds q = round(`sw` / 90°) quarter-doors; a 270° trap is three quarter-doors =
  six flaps. For sector s, quarter j and side ±1, the hinge sits at angle `a` + s·2π/`k` + (j − (q−1)/2)·sub ± sub/2,
  with sub = `sw`/q. `fa` = open angle of every flap (rad, 0 shut … π/2 hanging down) and `do` = `fa`/(π/2).
  Timeline: the flaps swing open over 0.25 s from the freeze and stay open through `drop` (1.5 s). They close over
  0.7 s at the start of `rest` and are shut exactly when `fa` reaches 0 (0.7 s into `rest`). The open quarters are
  live while `fa` > 0.
- On a flap you stand on a slope. You slide **sideways along the ring toward the seam** once the slope beats friction
  (μ 0.35, about 19°), and your stick only works at 35 %. You drop once you are nearer the seam than the flap's free
  edge (its reach from the hinge = flap width·cos `fa`), or when `fa` passes 70°. Walking or being pushed onto open
  doors drops you too. While closing, a flap lifts you and carries you toward the seam. If it rises faster than
  2.5 m/s under you, you are flung into a short ballistic hop (launch capped at 5 m/s, g 9.8, no steering). You land
  on the floor, back on a flap, or drop through a gap. **Everyone who drops in the same go ties**, whenever in that
  go they drop.
- Players: `x`, `z` position, `y` height (negative while falling or standing on a tilted flap, positive in a hop),
  `r` facing yaw `atan2(vz, vx)`, `s` 0 standing, 1 walking, 2 falling, 3 out (hide), 4 on a tilted flap (sliding),
  5 airborne (flung).
- **Shove** (controls `StickDash`: big action button = A). Pressing A lunges 0.2 s along the stick (or the facing
  direction) at +3 m/s. The first player it touches is knocked back along the contact normal at 3.6 m/s × alignment
  (glancing hits push less), decaying quickly (≈ 1.0 m carried), and the shover recoils slightly (0.8 m/s). It's
  enough to push someone into the stopping sector or onto an open door, not across the ring. Cooldown 2 s. There is
  no shove while on a tilted flap or airborne. It's weaker than Bumper's dash.
- Events: `count` (countdown started), `brake` (slow-down starts), `freeze` (stopped, flaps start opening), `shove`
  (`p` = shover), `shoved` (`p` = victim, `v` = knock m/s), `fell`,
  `flung` (thrown up by a closing flap), `land`, `spawn`.
- Haptics: `tap` at countdown start; `tick` in each of the last 3 s for players standing where the sector will stop
  (or under it now, before the slow-down has started); `out` on the drop.
- **Phone view** (`view`, a `TrapdoorView`; for the online landscape view `web/play/js/trapdoor3d.js` and the browser TV view): the
  whole stage, the same for every phone and for a spectator id. Off unless `TrapdoorTwirl.DefaultPhoneViews` (or the instance's
  `PhoneViews`) is on: the online service turns it on; the party laptop's phones keep the portrait controller and get no stream. A new sample at most every 4 ticks (`ViewEveryTicks`: ≈ 15/s at
  the direct channel's 33 ms polls, 10/s on the relay), at once on a phase change or the end; between samples the same body
  comes back, so the host skips it. `n` = the sample's tick (interpolate on `n`, not on the message's `k`), `w` wave, `ph` (0 sweep,
  1 count, 2 drop, 3 rest), `cd` countdown (cs), `a` / `av` / `aa` angle (mrad), angular velocity (mrad/s), acceleration (mrad/s²)
  as `a`, `av`, `aa` of the frame, `sk` sectors, `sw` width (mrad), `fa` flap angle (mrad), `p` five integers per player (x, z, y in
  cm, sim axes; facing yaw mrad; state as `s` above), `ev?` (the frame's events), `win?` (winners' ids once over). Full messages
  add `ids` and `sl` (the order of `p`: player ids and slots), `ri`, `ro` (m), `wn`, `pr` (1 in practice). 36 players ≈ 1.2 KB.
  For own-avatar prediction (a player's own view only, not a spectator's): `ak`, `an` (see "Own-avatar prediction") and `mx` = the
  player's movement at `n`: walking velocity [vx, vz] and knock-back velocity [kbx, kbz] (cm/s), lunge ticks left, lunge direction
  [x, z] (thousandths), shove cooldown ticks, stagger ticks, the buttons of the packet tick `n` ran on (a shove starts on the press).

### bumper — `BumperFrame`
```
{ t, r (platform radius now), tm, b: [ { id, x, y, z, vx, vz, s, d, c, wx, wy, wz } ], ev }
```
- Platform radius `r`: full until 5 s, shrinks to 2.4 m at 65 s and 0.7 m at 95 s, then the last ice cracks away to
  nothing at 110 s (sudden death), so only a genuine simultaneous fall can reach the 120 s cap (survivors tie).
- Round platform in the XZ plane centred on the origin; ball radius 0.6. `x`, `z` position, `y` height (negative
  while falling), `vx`, `vz` velocity (for rolling rotation), `s` 0 rolling, 1 dashing (heavy for 0.2–0.5 s),
  2 falling, 3 out (hide), 4 airborne (popped; `y` > 0), `d` dash readiness 0..1, `c` dash charge 0..1 while the
  player holds A (for the glow). `y` = height of the ball centre above resting: positive in the air, negative falling.
- **Charge-up dash** (no input change: phones keep sending `b` with A set in every packet while it is held). A counts
  as held from the first packet that has it until a packet without it arrives. Repeated packets (same `seq`) and
  ticks with no input keep the state; 0.5 s without any new packet while holding cancels the charge (no dash).
  Holding charges with an ease-in (`c` = (held s / 1.0 s)², full after 1 s; a one-packet tap still dashes).
  Release dashes along the stick (or the current heading) adding 5 m/s (tap) up to 13 m/s (full); the heavy window
  is 0.2–0.5 s and the cooldown 1.0–2.2 s, both growing with the charge. While charging, acceleration and top speed
  drop to 40 %. No charging during the cooldown; a held A starts charging the moment the dash is ready.
- Haptics: `dash` (strength 0.4–1.0 by charge), `tick` once on reaching full charge, `bump` scaled by impact,
  `warning` near the rim moving outward, `out`.
- **Spin and pop-ups.** Balls are hollow rubber spheres (I = ⅔·m·r², r = 0.6, mass 1; 2.2 while dashing). `wx`, `wy`,
  `wz` = angular velocity (rad/s, world axes, right-handed, rounded to 0.1); rolling without slipping is ω = ŷ × v / r,
  so the TV can spin each ball from `w` directly. Steering rolls the ball (it builds rolling spin). A dash pushes at the
  centre, so the ball first **skids** (less spin than rolling) until ice friction (μ = 0.05) catches up. Ball–ball
  hits are rigid-sphere impulses (restitution 0.9 + the minimum bumper kick) plus Coulomb friction at the contact from
  the relative surface velocity (μ = 0.5, capped at μ·Jn, rubber tangential restitution 0.7), acting on both spin and
  velocity. A ball rolling *into* a striker (its front surface moving down) is kicked **up**; a striker with topspin
  presses the struck ball down. Upward ≥ 1.0 m/s pops a ball into the air (`s` = 4, `y` > 0). **Arcade lift**: the
  physics decides *whether* and *which way* a ball pops; the launch speed is then mapped through a bounded lift curve
  (physical → game m/s: 1.0→1.0, 1.25→3.0, 1.6→4.2, 2.3→6.6, 3.5+→7.5) and the ball flies with g = 9.0 (a touch
  floaty). A typical hard hit gives ≈ 0.5–1 m / 0.6–0.9 s, a full-charge hit on a rival rolling into it ≈ 2–3 m /
  1.3–1.6 s, often carrying it over the rim. The lift adds energy by design (≤ ½·7.5² J per pop); otherwise
  collisions never gain energy apart from the minimum bumper kick. Ballistic flight,
  no steering or dash (a charge let go mid-air is lost), still collides in 3D, lands with a 0.35 bounce
  (settles below 1 m/s) and a friction kick (μ 0.4) that trades spin and slide. Landing beyond the rim = out.
- Phone state `airborne` while popped.
- Events: `hit` (`p` = the player knocked harder), `dash`, `pop` (`p` popped, `v` = apex height m), `land`
  (`v` = impact speed m/s), `fell`, `spawn`.

### rally — `RallyFrame` (Jingle Rally, 叮噹飆車; registered and on by default like every minigame: `MinigameRegistry.All` = `Builtin` + `OptIn`)
```
{ t, tm, laps, trk, night, mir, dk?, fc, k: [ { id, x, y, z, h, pt, sp, sl, s, dt, bo, lp, pl, ft, car, gh, rt, tk, st, rl?, tb?, fx?, pa, tw?, tal, tc } ], ev, ri? }
```
- World as elsewhere: X right, Z down on the map (north = −Z), Y up. `h` heading in radians (0 = north, clockwise
  positive), `pt` pitch (nose up positive), `sp` speed m/s, `sl` slip = heading minus travel direction.
- `trk` = track id (the TV builds the road from the track JSON, see `RALLY_TRACK.md`; `mir` mirrors it left-right,
  `night` is a lighting variant; `dk` 0..255 = the sunset run's light, present only in sunset runs, every frame: 0 afternoon, about 128 golden
  hour, 255 night with all lamps and headlights on; it never goes down), `laps` = race length, `fc` = seconds left of the finish countdown (−1 while nobody has
  finished). Karts are in player order, not race order: `pl` is the place now (1 = leading).
- `s` kart state: 0 racing, 1 drifting, 2 airborne, 3 falling, 4 carried back by an elf, 5 finished, 6 gone (quit).
  `dt` drift tier 0..3, negative when drifting left. `bo` 1 while boosting. `lp` current lap (1-based, capped at
  `laps`). `ft` finish time in seconds (0 = not finished). `car` index into the six cars (dasher, gingersnap,
  snowplow, cometsled, windup, bigstocking). `gh` 1 = ghost (passes through karts: the first 5 s, and 1.5 s after a respawn).
- Events (`ev`, `t` tick, `k` kind, `p` player, `v` value; kept in the frame for 20 ticks): `lap` (`v` laps done),
  `lastLap` (final lap begins), `finish` (`v` = finishing place), `lastCall` (first finisher; the countdown starts),
  `overtake` (`v` = the new place; only when held for 0.75 s, 3 s cooldown per kart), `crash` (wall hit; only on tracks that still have walls, `v` impact m/s,
  only ≥ 9), `bump` (kart–kart, `v` closing speed ≥ 3.5, `p` the lighter kart), `boost` (`v` drift tier 1..3, 0 = pad or
  landing), `jump` (`v` air seconds), `landHard` (`v` impact), `fell`, `respawn`, `quit`, `end`, `lightsOn` (sunset run only, once: the lamps come on; `p` the leader, `v` the leader's lap), `strip` (a speed strip took effect: `v` 1 = boost strip, 2 = slow strip; once per entry, 60 tick cooldown).
- **Talents and kart pick** (docs/RALLY.md "Talents", additive): `pa` kart paint (0..35, an index into the 36 player colours: the colour picked before practice, else the slot colour), `tal` talent index (0..5 = sugarRush, groupHug, iceRink, towHook, sootCloud, switcheroo), `tc` recharge seconds left (0 = ready; 40 s after a use), `fx` status bits (absent when 0: 4 group hug, 8 soot, 16 towing, 128 Sugar Rush ram, 4096 held by a Tow Hook), `tw` while towing the player id of the hooked kart. `ri` = the ice rinks on the road (absent when none): `[{o, x, y, z, r, a}]` (`o` owner id, which does not slide on it; centre; radius m; `a` age 0..1). Events: `talent` (`p` user, `v` talent index), `switch` (`p` user, `q` the kart it swapped with), `tow` (`p` tower, `q` hooked kart), `slingshot` (`p` the tower on release), `shove` (`p` the kart shoved, `q` the Sugar Rush kart, `v` closing speed), `hugBump` (`p`, `q` two karts of one Group Hug that met).
- **Santa's flyover**: `sa` on `RallyFrame`/`PopFrame` (every frame, null when empty) and on both phone views (full messages, every 12th, and 20 ticks after a change; absent = unchanged, an empty one = clear): `{i, t0, t1, p?, g}`, `i` pass in the sky (0 none), `p` path x y z triples flown at constant speed from tick `t0` to `t1`, `g` 7 numbers per present that left the sleigh (id, x, y, z, drop tick, land tick, expire tick; Rally: within 140 m). Events `santaStart` (v pass), `giftDrop` (v id), `santaEnd` (v pass), `santaGift` (p taker, v id). Rules: docs/RALLY.md "Santa's flyover".
- **Loose props** (docs/RALLY.md "Loose props", additive): `lp` on the frame and on every phone view = the loose props (the fallen log, field stones, single presents; `RallyLooseProps` order, the track JSON's `loose` rows) away from their spots, six integers each: `[index, dx cm, dz cm, dy cm, art yaw change mrad, log roll crad]` (the collider centre's offset from its spot, the turn of the art about +Y in Godot's sense, a log's roll about its own axis); absent = every prop on its spot, and a prop that leaves the list is back on its spot. Event `prop` (`p` the kart, `v` closing speed, at least 4 m/s, 30 tick cooldown): a kart shoved one (not scored by the broadcast).
- **Speed strips**: `st` on every kart of the frame and `St` in the own record of the phone view (`st`): 0 none, 1 boost strip (top speed x 1.15..1.45 while on it plus 0.5 s), 2 slow strip (x 0.45..0.85, plus 0.3 s). Haptics on entry: `boost` 0.4 (boost strip), `bump` 0.3 (slow strip). Both fields are additive and default 0.
- Haptics: `boost` on a drift release, `drift` at each tier, `hit` on a wall, `bump` on a kart, `land` on a hard landing, `tap` on a respawn, `bell` when the final lap begins and at the flag,
  `win` for the winner. Phone feedback states: `drive`, `drift`, `air`, `fell`, `respawn`, `finished`, `won`, `out`,
  `spectate`; `progress` = race progress 0..1, `level` = speed / top speed, `detail` = [place, lap, laps, signed drift
  tier, boosting 0/1, wrongWay 0/1]. Hint keys: `mg.rally.hint`, `mg.rally.wrongWay`, `mg.common.respawning`,
  `mg.common.watch`.
- **Phone view** (message `view` = `{ t:"view", k, me, near, far?, trk?, laps?, night?, mir?, dk?, ri? }`): `me` = your own kart in
  full (`x y z h vx vy vz om gr dr bo sf s lp pl s_ d hf car wr gh`: world velocity, yaw rate, grounded, signed drift tier,
  boost seconds left, surface 0 road 1 snow 2 deepSnow (also the soft verge beside the road) 3 ice 4 icing 5 boost, state as `s` above, lap, place, `s_`
  distance along the track, `d` lateral offset, `hf` half road width, car, wrong-way 0/1, `gh` 1 while a ghost: no kart-against-kart contact); `near` = the 12 nearest karts
  (`id x y z h sp s car gh`: car index into the six cars, ghost flag) at the full view rate; `far` = everyone else (`id x z`), sent about every 12th message.
  `me` also has `tal` and `tc` (as on the frame; the talent button), `lv` (Group Hug seconds left, absent when none), `so` (soot seconds left: the phone darkens the view) and `fx` (bits as on the frame); `near` karts have `fx`; `ri` (ice rinks, as on the frame) is in every message, absent when none. `trk laps night mir`
  only in the first (full) message of a connection. `dk` (sunset runs only, same scale as on the frame) on the full message, for 20 ticks after it
  changed and on 3 of every 60 ticks; absent = unchanged. A full message carrying `dk` tells the phone it is a sunset run. `sd` (full message only) = the match seed and `gc` in `me` = the gift boxes this kart has opened so far (additive, default 0): together they let the phone reproduce the deterministic gift box surprise `Trait(seed, playerId, 0xA11CE + box * 31 + gc * 7)` (40 % boost, 30 % spin, 30 % sticky).

### Jingle Pop (`pop`, on by default)

Details and rules: `docs/POP.md`; arena: `docs/POP_ARENA.md`. World as Rally (X right, Z down, Y up, heading 0 = north, clockwise). Frame events carry an optional `q` (the second player: the attacker of a `pop`, the victim of a `steal`).

TV frame `PopFrame` (`t` tick, `tm` s, `arena` id, `left` s, `zr` open radius, `zn` next radius, `zt` s to next closing (-1 none), `sk` Shake s left, `al` karts alive, `ck` element clock s):
`k[]` = `{id,x,y,z,h,sp,s,b,car,iv,gh,bo,rm,sh,mi,ho,or,it0,it1,dt,pl,fx?,pa,tw?,tal,tc}` (`pa` kart paint 0..35 (picked before practice, else the slot colour), `tal` talent index, `tc` talent recharge s, `tw` while towing the hooked rival's id, `fx` as in the phone view below plus 4096 = held by a rival's Tow Hook; `s`: 0 drive, 1 drift, 2 air, 3 falling, 4 carried back, 5 knocked out, 6 gone, 7 gremlin, 8 gremlin out, 9 gremlin wound; `b` balloons; `iv` invulnerable; `gh` ghost; `bo` boosting; `rm` ramming; `sh` shield; `mi` mirror; `ho` holly; `or` orbiting snowballs; `it0/it1` item ids or -1; `dt` drift tier signed; `pl` place now), `bx[]` item boxes up (1) or down (0) in arena order for the player count, `pj[]` = `{ty,o,x,y,z,a,x2,z2}` (`ty` 1 snowball, 2 robin, 3 bomb, 4 slick, 5 fruitcake, 6 firecrackers, 7 cannon ball, 9 ice rink, 10 jack-in-the-box; `a` age 0..1), `br[]` broken ice plate element indexes, `sg[]` smashed solids, `gs[]` shut gates, `ev[]` events.

Phone view `PopView` = `{me, near[], far?, pj[], arena?, tl?, sd?, pc?, bd?, br?, sg?, gs?}`; `me` = `{x,y,z,h,vx,vy,vz,om,gr,dr,bo,sf,s,b,iv,gh,it[item0,charges0,roulette0,item1,charges1,roulette1],zr,zt,zw,sk,tg,tal,tc,sh,mi,ho,lv,so,wn,inf,pl,al,left,or,st,gc}`
(`zw` s until your next zone pop, -1 when safe; `tg` player id of the aim target; `tal` talent index 0..5 = sugarRush, groupHug, iceRink, towHook, sootCloud, switcheroo; `tc` talent cooldown s; `wn` bits 1 robin on you, 2 gremlin within 14 m, 4 a ramming rival near, 8 you are in a closing zone; `inf` spare balloon progress 0..1; `st` strip code 0/1/2; `gc` gift boxes this kart opened; `fx` status bits, absent when 0: 1 mistletoe magnet, 2 blowing up a spare balloon, 4 group hug, 8 soot, 16 towing, 32 mirror star, 64 boost, 128 ram, orbiting snowballs × 256 (0..3)). `near[]` = the 12 nearest `{id,x,y,z,h,sp,s,b,car,gh,iv,sh,ho,fx}` (`fx` as above, so the phone draws a rival's boost flame, mirror star, orbit snowballs, magnet, spare balloon, hearts and soot), `far[]` = `{id,x,z,b,s}` every 12th message or when `full`; `arena`, `tl` (time limit s), `sd` (match seed) and `pc` (player count: the phone bakes the arena for it, so box, plate, solid and gate indexes match the server's) on full messages only. The world state the TV frame carries is in every message in compact form, absent (null) when empty: `bd` = item boxes that are down as 30-bit words (box n = bit n % 30 of word n / 30; arena order for the player count), `br` = broken ice plate element indexes, `sg` = smashed solids, `gs` = shut gates (the same lists as `PopFrame.br/sg/gs`). The element clock needs no field: it is the message tick / 60 (`k` of the `view` message). `sa` = Santa's flyover (`SantaWire`, see below), absent = unchanged.

Item ids (`it0`, `it1`, `me.it`, `itemUse` v): as `PopItems.Names` (docs/POP.md "Items"); 2 = `tripleSnowball` (three orbiting snowballs, was `snowball`), 16 = `snowball` (the single throw, the most common item).

Events (`ev`): pop, steal, elim, fall (v = cause code 1 snowball, 2 robin, 3 bomb, 4 firecracker, 5 holly, 6 fruitcake, 7 hazard, 8 zone, 9 fall, 10 gremlin, 11 ram, 12 stomp, 13 cannon; steal v 1 ram, 2 stomp), respawn, block, shield, reflect, smash, boost, jump, landHard, item, itemUse, itemHit, bang, hazard, zoneWarn, zone, shake, shakeEnd, gate, gateShut, gateOpen, plateCrack, plateBreak, gift, pad, drum, strip, gremlin, gremlinBack, gremFell, gremKill, burst, ramGremlin, wound, inflate, talent (v = talent index), switch, tow (p = tower, q = the towed rival), hugBump (p, q: two karts of one Group Hug that met), throw (single Snowball thrown: p thrower, q aim-assist target or -1, v 1 backward / 0 forward), snowBounce (p thrower, v projectile id), snowSplat (p thrower, v projectile id: the ball ended on its second wall), snowHit (p victim, q thrower, v bits 1 backward, 2 after a bounce; only with a real pop), end, win (p winner, v celebration seconds; the view then has `w` = winner id, `cel` = seconds left, `me.ap` = 1 while the server drives the kart). The TV frame's `PopKart.fx` carries bits 1..16 as above. Phone feedback hints: `mg.pop.hint`, `mg.pop.lastBalloon`, `mg.pop.gremlin`, `mg.pop.knocked`.
Settings: `popMinutes` (0 = arena default 210 s, else 2..5) and `popArena` (`snow-globe`).

## Network (owner: network module)

- `net` (server → display) carries `NetworkStatus` (`src/PartyElephant.Net/Contracts/INetworkControl.cs`). `problem`
  is the most important i18n key, `notices` all active ones (list in `docs/NETWORK.md` §6); `source` = `Laptop`
  (alternative A, default when the laptop is online) | `Phone` (B) | `None`; `upstreamBand` (`2.4GHz`|`5GHz`|`6GHz`)
  and `upstreamChannel` when the upstream is Wi-Fi; `upstreamAddress` (CIDR, laptop side of the upstream link) when
  `source = Phone`, for the provider phone's direct channel; `setupDone` false ⇒ offer the one-time setup (UAC).
- Display → server `host{cmd:"network", op, …}` ops (dispatch in GameHost): `status`, `startHotspot`, `stopHotspot`,
  `setup`, `useAdapter{adapter, playerId?}`, `requestUplink{playerId}` (B), and for alternative A:
  - `useLaptop` — share the laptop's own connection (leaves a phone's hotspot, returns the Wi-Fi to its previous
    network; rolls back on failure).
  - `wifiScan` — scan nearby Wi-Fi; result arrives as `event{name:"wifiNetworks", data:{networks: WifiNetwork[]}}`
    with `ssid`, `signalPercent`, `band`, `channel`, `secured`, `auth` (`open`|`wpa2`|`wpa3`|`wpa2/wpa3`|`owe`|
    `enterprise`|`other`), `joinable`, `saved`, `connected`, `needsSignIn` (null = unknown).
  - `wifiJoin{ssid, password?}` — join it with the laptop (the user's saved profile if any, else a temporary one).
    Failure ⇒ previous network restored, `event networkError` and `problem = net.problem.wifiJoinFailed` (or
    `net.err.*` for bad input, `net.problem.dfsChannel` when the hotspot cannot run on that network).
- Phone `uplink{ssid,password}` → `INetworkControl.UsePhoneUplinkAsync`. Validation: SSID 1–32 UTF-8 bytes, password
  8–63 printable ASCII or 64 hex digits. The provider phone must then leave the game Wi-Fi and stay on mobile data
  (relay path), otherwise it shares the laptop's internet back to the laptop (no internet).
- Captive portal redirect (HTTP 302 from `http://<probe host>/…` on the hotspot):
  `https://test-officialwebsite.azurewebsites.net/PartyElephant/?room=CODE`, optionally `&cp=TOKEN` when the server
  enables `CaptivePortalOptions.AppendClientToken`; a page that receives `cp` may send it in `hello` (`cp` field,
  proposal) so the server can call `ICaptiveClients.MarkJoinedByToken(cp)`.
- `hello.client` drives the portal (direct WebRTC from the hotspot only): `browser` ⇒ that phone's probes get the
  online answer; `portal` (or missing) ⇒ its non-Apple probes keep the redirect while it plays, so Android does not
  close the sign-in popup; its last connection closing ⇒ redirected again (NETWORK §4).
