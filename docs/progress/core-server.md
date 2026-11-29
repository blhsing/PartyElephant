# Progress — core + server

Owner files: `src/PartyElephant.Core/**` except `Minigames/**`; `src/PartyElephant.Server/**` except `Transport/**`
and `Portal/**`; `tests/PartyElephant.Tests/Core*.cs`, `Server*.cs`; `docs/PROTOCOL.md` §1–3; this file.

## Done (built and tested)

Core (`PartyElephant.Core`, no ASP.NET):
- `Session` (partial: `Session.cs`, `.Players.cs`, `.Flow.cs`, `.Settings.cs`, `.WhiteElephant.cs`, `.Views.cs`):
  phases Lobby → Practice → Countdown → Playing → RoundResults → … → Podium → WhiteElephant → Finished, 60 Hz
  `Tick()`, bots via `IMinigame.BotInput`, pause reasons + 3-s resume countdown, time limit (abort/finish, paused
  time excluded), settings change rules, WE rules, save/restore, history, events (`DrainEvents`).
- `SessionState` (the save graph), `SessionSave`, `GameSettings`, `NameRules` (NFKC + trim + case fold),
  `Scoring` (points/ranking), `MinigameOrder` (passes, no back-to-back), `CoreJson` (shared JSON options),
  view DTOs in `Views/Views.cs` (`SessionView`, `PlayerView`, `WhiteElephantView`, `GiftView`, `HistoryRecord`, …).
- `SessionOptions` lets tests inject minigames and short timings.
- White elephant jump-in countdown (PLAN §5): `GameSettings.JumpInSeconds` (default 5, 0 = off),
  `WeTurnState.JumpWindow`, `Session.WeJump` (first request wins; reasons `taken`/`notEligible`/`notOpen`),
  `WeSkipCountdown`, view fields `nextInLineId`/`jumpSecondsLeft`/`jumpEligible`/`jumpedBy`/`jumpedOver`, events
  `weJumpWindow`/`weJumped`; server sends `weJump` replies and the `yourChance` haptic, host cmd `weSkipCountdown`.
  No window when a robbed player goes next or when nobody ranks higher than the next player; restored saves restart
  the countdown; pause freezes it. Tests: `CoreJumpInTests`, `ServerJumpInTests`.

Server (`PartyElephant.Server`):
- `Game/GameHost` (BackgroundService + `IPhoneLinkSink`): dedicated loop thread, fixed 60 Hz step, action queue;
  phone protocol (§2), display protocol (§3), haptics (one-shot, 66 ms rate limit, vibration pref), photo upload
  assembly + `photoAck`, photo download chunks, autosave (≤1/s and on phase change), history on finish,
  settings.json on every change, captive-portal marking (webrtc + 192.168.137.0/24, never the provider).
- `Display/DisplayEndpoints`: `/display` WebSocket, `/photos/{giftId}.jpg?size=`, `/health` (port 47800 only).
- `DevLink/`: `DevPhoneTransport` ("dev", `ws://localhost:47801/ws`), static `web/play` (found upward or `--web`),
  built-in test phone `/__dev`; only with `--dev`.
- `Persistence/`: `DataStore` (atomic writes; settings, autosave, saves, history), `PhotoStore` (SkiaSharp, MIT:
  full ≤1600 px, thumb ≤320 px, EXIF orientation).
- `Hosting/`: `ServerOptions` (`--dev --bots N --data <dir> --no-network --fresh --display-port --dev-port --web`),
  `IServerModule` discovery, `PlatformWiring` (transports, dev `/api/play`, cloud room code, captive clients,
  `SetupMaxClients = 36`), `NullNetworkControl`, file logger (`logs\server-yyyyMMdd.log`), `WsPipe`.
- `Program.cs`: `NetworkSetupCli.TryRun` first; Kestrel on localhost:47800 (+47801 with `--dev`).

Tests: 60+ Core/Server tests in `tests/PartyElephant.Tests` (all 204 tests of the project pass, incl. the minigame
engineer's): scoring/tie-breaks, late joiners, names/avatars, settings rules, order shuffle, white elephant (per
owner / per gift limits, no immediate steal-back, quitters skipped, retake), save/restore, 36-bot whole game with
`CoreFakeMinigame`, the four real minigames with 12 bots, GameHost over fake transport/display (haptics, photos,
save/load/history/kick, autosave, portal marking).

Manual: ran the private build with `--dev --bots 4 --no-network` and `--dev --bots 2` (env
`Transport__EnableCloud=false`); a PowerShell WebSocket script drove display + dev phone through practice into a real
`trapdoor` round (frames, fb haptics `tap`/`go`). Verified that `--dev` binds only 127.0.0.1/::1 :47800/:47801 and
leaves the network module off.

Transport wiring (after the transport engineer finished): `GameHost.Cloud` = `CloudHostLink` — `SetRoom(saved
code)` at startup and on every change; its `Status`/`PhoneUrl()` go into the display `net` message (also on
`StatusChanged`). The sink only posts to the loop thread (thread-safe, non-blocking); a stale disconnect after a
relay → direct switch is ignored (test `ServerLinkSwitchTests`). Dev port serves `web/play` at the root (found
upward from the exe, the working folder, or the source folder); `/__dev` test phone is shown at `/` until
`web/play/index.html` exists (it did not yet on 2026-11-29).

Shutdown: at `ApplicationStopping` (and in `GameHost.StopAsync`) every display and phone socket is closed and new
ones are refused (`CloseAllConnections`); Kestrel shutdown timeout capped at 3 s. Test
`ServerShutdownAndDevTests` (unit level; exit time with a live client not measured end-to-end).
`devWe` (godot-spine's dev-only host command) kept and extended: stub photos for bot unwraps, `jump`, `photo`;
outside `--dev` it answers `devOnly`. Failed autosave writes are retried.

Away phones (rule): pause rules apply only once a game runs, and only to players actually in it.
- `newGame` keeps connected players and bots only; a disconnected phone that comes back rejoins the new lobby by
  its playerKey with its name/avatar if still free.
- At `start`, registered phones that are not connected become late (wait for the next minigame) and never pause;
  they stay late while away, join the next round once back, and join the white elephant if they return during it.
- Server restart: an autosave in the lobby is not restored (fresh lobby; phones rejoin by hello); only a started,
  unfinished game is restored. Tests `CoreAwayPlayerTests`, `ServerRestartTests`.

Bots (PLAN §3 "Bots", `Session.Bots.cs`): `GameSettings.TotalPlayers` / `BotSkill`; lobby fill/unfill
(`SyncBots`), mid-game raise (late bots) / lower or off (`TrimBotsAtRoundBreak`, `TrimBotsToZero`), per-bot
`BotSkillOverride` (`botSkill` host cmd), `IMinigame.BotInput(id, rng, skill)`, humans win avatar/name clashes
(`botAvatarChanged`/`botRenamed`), original bilingual bot names (`Session.BotNames`), bots excluded from the white
elephant (needs ≥ 2 humans), demo mode (`State.Demo`, practice skipped, podium auto after
`SessionOptions.DemoPodiumSeconds`, loops, phone joining → lobby at the next round break, `stopDemo`, no history),
`demo` on SessionView / `state` / `welcome`. `--bots N` → `TotalPlayers = N` (persisted in that data dir's
settings.json). `addBots`/`removeBot` change the total. Tests `CoreBotTests`, `ServerBotTests`.

Auto-crop (PLAN §5, docs/MODELS.md): IS-Net general-use ONNX (Apache-2.0) via `Microsoft.ML.OnnxRuntime.DirectML`
1.24.4 (DirectML, CPU fallback) in `Server/Photos/` (`SaliencyModel`, `CropMath`, `GiftCropper` worker thread).
Gift `Crop`/`Cropped` in state, views and history; `Session.SetAutoCrop` / `UseGiftCrop`; host cmd `giftCrop`;
events `giftCropped`, `photoProblem` (once, when the model is missing/fails); `/photos?crop=`; phone `getPhoto.crop`.
`tools/fetch-models.ps1` (pinned SHA-256) → `models/` (git-ignored); `tools/build.ps1` (installer module) calls it
and copies `models/` into `build\server\models` (small additive edit). Measured: DirectML ≈ 0.19 s, CPU ≈ 0.42 s per
1600×1200 photo; server log shows the model loading on DirectML in ≈ 1.2 s. Tests `ServerCropMathTests`,
`ServerAutoCropTests` (the real-model test returns early with a note when the model file is absent).
`giftCrop` also edits history gifts (`gameId` optional) and rewrites `history/<gameId>.json`; crops finishing after the
game ended (or after `newGame`) are written into that history record.
Not verified: real phone photos (quality of the crops on cluttered scenes), the installer build with models.

Name length (PLAN §3): `NameRules.Width` / `Budget` (8.0) replace the 16-character cap (Clean keeps a 32-element
safety cap); reject `nameTooLong`; `welcome` carries `nameBudget`, `nameWidth`, `nameUnits`. Five English bot names
shortened (Cogs, Ticktock, Batty, Fanfan, Powerbot). Tests `CoreNameWidthTests`.

## Not done / not verified

- Not tested with the Godot game, the real phone page (`web/play` did not exist yet), WebRTC/relay transports or
  real phones.
- `perOwner` steal limit is an interpretation ("a player robbed N times keeps what they hold"); confirm with the lead.
- Time limit "abort" discards the round in progress (not scored). RoundResults auto-advances after 10 s; the podium
  waits for host `next`.
- Hotspot start at launch: `GameHost` calls `StartHotspotAsync` when not `--no-network` (null object in dev).

## How to resume

- Build: `dotnet build src/PartyElephant.Server -o %TEMP%\pe_core`; tests: `dotnet test tests/PartyElephant.Tests`.
- Run: `%TEMP%\pe_core\PartyElephant.Server.exe --dev --bots 12 --no-network --data %TEMP%\pe_core_data`
  (set `Transport__EnableCloud=false` to keep the Azure link idle), open `http://localhost:47801/__dev`.
