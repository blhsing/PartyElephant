# Party Elephant — architecture contract

Read `docs/PLAN.md` first (what the game is). This file is the contract between modules built in parallel.
If you own a module, implement the public API listed for it exactly; you may add members, never rename or remove
listed ones. Message formats are in `docs/PROTOCOL.md`.

## 0. Ground rules for every agent

- Repo root `C:\source\PartyElephant`. Public GitHub repo `blhsing/PartyElephant`; **only the lead commits/pushes**.
- .NET 10 everywhere (`net10.0`, Windows-specific projects `net10.0-windows10.0.22621.0`), C# `LangVersion latest`,
  nullable enabled, namespace = project name (`PartyElephant.Core`, …). Godot project namespace `PartyElephant.Game`.
- **Original content only.** Minigames follow the *mechanics* of Super Mario Party games; never use Nintendo names,
  characters, art, music, sounds, level layouts or look.
- Every player-visible string exists in **zh-TW and en**, but only the selected language is ever shown — never
  both side by side (the logo artwork is the one exception). Phone: `web/play/i18n/{zh-TW,en}.json`; Godot:
  `game/i18n/{zh-TW,en}.json` (key → text). Default language = zh-TW when the OS/browser language is a Chinese
  variant (`zh*`), else en; user can switch; choice persists.
- **File ownership is strict.** Edit only files of your module (§2). For a change in someone else's file, write it
  under `INTEGRATION NOTES` in your final report (or make the smallest additive change and report it).
- Keep your files compiling. Compile-check only your own project(s) into a private output folder
  (`dotnet build <proj> -o %TEMP%\pe_<you>`), never `dotnet build` the whole solution while others are writing.
- Machine safety (laptop, Ryzen AI Max+ 395, Radeon 8060S, shared with other projects):
  - Blender only through `tools\run_blender.ps1` (max 2 Blender processes machine-wide, shared with Ashen Abyss),
    always background mode; never open application windows on the user's desktop.
  - Never kill processes you did not start; kill only by your own PID. Never change system settings, drivers,
    proxy, power. Never reboot. Hotspot/firewall/network changes only in the network module and only as briefed.
  - Never touch `Y:\` (Ashen Abyss) except reading its tools and docs for reference.
- Logging: `Microsoft.Extensions.Logging` in .NET hosts; Godot uses `Log` (game/src/Log.cs). Logs go to
  `%LOCALAPPDATA%\PartyElephant\logs\`.
- Keep a progress file `docs/progress/<your-module>.md` (what is done, what is not, how to resume).
- Report facts: say plainly what you did not build, test or verify.

## 1. Processes

```
 TV ◀── Godot game  game/ (PartyElephant.exe) ── starts ──▶ PartyElephant.Server (child process)
            │  ws://127.0.0.1:47800/display  (JSON, PROTOCOL §3)            │
            └───────────────────────────────────────────────────────────────┘
                                                                             │ authoritative game
 Phone browser ── HTTPS ──▶ Azure  /PartyElephant  (PartyElephant.Cloud)      │
     │ page + signaling + fallback relay     ▲ wss /PartyElephant/api/host    │
     │                                       └──────────── laptop server ─────┘
     └──── WebRTC data channel over the hotspot (direct, preferred) ─────────▶ laptop server

 Phone on hotspot ── captive probe ──▶ laptop :80 (Server/Portal) ── 302 ──▶ Azure page ?room=CODE
```

- **PartyElephant.Server** is the single authority: session, rules, minigame simulation (60 Hz fixed step),
  persistence, phone connections. Runs headless; also runnable on its own for development:
  `dotnet run --project src/PartyElephant.Server -- --dev --bots 12`.
- **Godot game** is the TV display and the host's input (mouse/keyboard). It renders what the server sends and
  sends host commands. It never decides game outcomes. It also owns PrtSc capture and Alt-Tab/focus pause.
- **PartyElephant.Cloud** (Azure App Service, virtual application `/PartyElephant`) serves `web/play` over HTTPS,
  brokers WebRTC signaling between phones and the laptop, and relays messages when WebRTC is unavailable. Stateless:
  stores nothing.
- **PartyElephant.Net** (library used by the Server, plus a one-time elevated setup mode) controls the Windows
  Mobile Hotspot, the upstream internet connection, `hosts.ics` captive-probe entries and firewall rules.

Ports: `127.0.0.1:47800` display/host API; `0.0.0.0:80` captive portal (hotspot interface only answers probes);
`127.0.0.1:47801` dev-only plain WebSocket phone endpoint that also serves `web/play` (for desktop browser testing
without Azure: `http://localhost:47801/?room=DEV`).

Install layout (installer module): `%ProgramFiles%\PartyElephant\PartyElephant.exe` (Godot export, +`.pck`, data
folder), `%ProgramFiles%\PartyElephant\server\PartyElephant.Server.exe` (self-contained publish, includes
`wwwroot` dev page if any). The game starts the server from `<game dir>\server\` when present, otherwise (editor/
dev) from `src/PartyElephant.Server` via `dotnet run` or a path in env `PE_SERVER_EXE`. Builds go to `build/`
(git-ignored); the installer goes to `dist/`.

Data: `%LOCALAPPDATA%\PartyElephant\` → `settings.json`, `saves\<name>.json`, `autosave.json`,
`history\<gameId>.json`, `photos\<giftId>.jpg`, `logs\`.

## 2. Modules and ownership

| Module | Owner | Files |
|---|---|---|
| core | Opus | `src/PartyElephant.Core/**` except `Minigames/**`; `tests/PartyElephant.Tests/Core*` |
| minigame-sims | Opus | `src/PartyElephant.Core/Minigames/**`; `tests/PartyElephant.Tests/Minigame*` |
| server | Opus | `src/PartyElephant.Server/**` except `Transport/**`, `Portal/**`; `tests/…/Server*` |
| transport + cloud | Opus | `src/PartyElephant.Cloud/**`, `src/PartyElephant.Server/Transport/**`, `web/play/js/net/**`, `deploy/**` |
| network | Opus | `src/PartyElephant.Net/**`, `src/PartyElephant.Server/Portal/**`, `docs/NETWORK.md` |
| godot-spine | Opus | `game/project.godot`, `game/*.csproj`, `game/src/Spine/**`, `game/src/Net/**`, `game/src/Log.cs` |
| art direction + characters | Fable | `docs/DESIGN.md`, `assets-src/**`, `game/assets/characters/**`, `web/play/avatars/**`, `data/avatars.json`, `tools/run_blender.ps1` |
| audio | Fable | `game/assets/audio/**`, `web/play/audio/**`, `tools/audio/**`, `docs/AUDIO.md` |
| host screens | Fable | `game/src/Screens/**`, `game/src/Ui/**`, `game/assets/ui/**`, `game/assets/fonts/**`, `game/i18n/**` |
| minigame scenes | Fable | `game/src/Minigames/**`, `game/assets/minigames/**` |
| avatar expressions | Fable (art director) | `game/src/Characters/**` (shared `AvatarActor` component: load avatar, set expression, play gesture), new clips/face sets under `game/assets/characters/**` |
| phone UI | Fable | `web/play/**` except `web/play/js/net/**`, `web/play/avatars/**`, `web/play/audio/**` |

`docs/PROTOCOL.md`: each module owns its own section; add, don't rewrite others'.

## 3. Core contracts (`src/PartyElephant.Core/Contracts/*.cs`, written by the lead — do not change signatures)

See the source files; summary:

- `PlayerInput` — one phone's latest controls: stick, buttons, calibrated tilt, flick impulse, sequence number.
- `IMinigame` — deterministic fixed-step simulation. `Start(players, seed, practice)`, `Tick(inputs)` at 60 Hz,
  `IsFinished`, `Results` (placement per player, ties share a place), `Snapshot()` (display frame object),
  `PhoneFeedback(playerId)` (per-phone cues such as "flip now"), `BotInput(playerId)` (simple AI for bots and
  tests), `Eliminate(playerId)` (quit mid-game).
- `MinigameInfo` — id, zh/en names, `ScreenLayout` (`Split` or `Shared`), `ControlScheme` (`Stick`, `StickDash`,
  `Tilt`, `PanFlick`), min/max players, needs-motion flag.
- `MinigameRegistry` — id → factory; the four ids are `sizzle`, `glide`, `trapdoor`, `bumper`.
- `Placement` — `(int PlayerId, int Place)`; place 1 is best; tied players share the place.

Points per round = number of participants with a strictly worse place (computed by core, not by minigames).

## 4. Godot conventions

- Godot 4.7.2 .NET at `C:\Users\blhsi\AppData\Local\Programs\Godot_4.7.2_mono\Godot_v4.7.2-stable_mono_win64\`
  (`…_console.exe` for headless). Project `game/` (= `res://`), C# in `game/src/**`, `net10.0`.
- The game references `PartyElephant.Core` (shared DTOs and snapshot types).
- One Godot-derived class per file, file name = class name, `partial`.
- Scenes may be `.tscn` or built in code; screens register with `ScreenRouter` (spine) by phase name.
- `GameClient` (autoload, spine) exposes the latest `SessionView`, raises `SessionChanged`, `FrameReceived(gameId,
  JsonElement frame)`, `Event(name, JsonElement)`, and `Send(hostCommand)`. Screens never open sockets themselves.
- Design resolution 1920×1080, `stretch mode = canvas_items`, `aspect = expand`; must look right at 4K TVs.
- Minigame scenes implement `IMinigameView` (spine): `Begin(MinigameInfo, SessionView)`, `ApplyFrame(JsonElement)`,
  `End()`; registered by minigame id. Split-screen layouts use one `SubViewport` per player in a grid
  (1×1 … 6×6 = ceil(sqrt(n))) sharing one World3D.

## 5. Godot spine API

Owner: godot-spine (`game/project.godot`, `game/*.csproj`, `game/*.sln`, `game/export_presets.cfg`, `game/src/Spine/**`,
`game/src/Net/**`, `game/src/Log.cs`, `game/src/Debug/**`, `tools/godot/**`). Namespace `PartyElephant.Game`
(debug screens: `PartyElephant.Game.Debug`). Designers never edit these files: everything below is reached through
attributes and public members. Progress and how to resume: `docs/progress/godot-spine.md`.

### 5.1 Boot and processes

- Autoloads, in this order: `App` (`/root/App`, `src/Spine/App.cs`), then `GameClient` (`/root/GameClient`,
  `src/Net/GameClient.cs`). The main scene `res://src/Spine/Main.tscn` creates the `ScreenRouter`.
- `App` boots: `Log`, single instance (named mutex; a second launch says "already running" and quits), window
  (borderless fullscreen; `--win` = 1600×900 window; F11 toggles and is remembered in `settings.display["fullscreen"]`),
  `I18n`, `AudioService`, `Screenshot` (PrtSc hook), `HostInput`, test `Harness`, `Autoplay` (`--autoplay`), and the
  server child process `App.Instance.Server` (`ServerProcess`). Quit with `App.Instance.Quit()`; closing the window
  (WM_CLOSE, also sent by the installer/uninstaller) does the same, never with a confirmation dialog: the game closes
  its display socket, sends Ctrl+C to the server's own console (ASP.NET Core shuts down cleanly and the network
  module restores the user's hotspot settings), waits up to 12 s (`App.ServerStopSeconds`), kills the server only if
  it is still running, then exits. The server is started with Ctrl+C processing re-enabled (the "ignore Ctrl+C"
  console flag is inherited), so the installer's own Ctrl+C step also works on it.
- Server: `--server=<exe>` or env `PE_SERVER_EXE` (`none` = attach to a running server), else
  `<game dir>\server\PartyElephant.Server.exe` (installed), else `dotnet run --project <repo>/src/PartyElephant.Server`.
  `--attach` starts nothing; a server already answering `/health` on :47800 is attached to instead of starting a
  second one. The child goes into a Windows Job Object with KILL_ON_JOB_CLOSE, so it dies with the game, also on a
  crash. Pass-through switches: `--dev --bots N --data DIR --fresh --no-network`. Start failure (the process exits, or
  no display connection within 40 s; 180 s for `dotnet run`) → screen `serverError` (Retry =
  `App.Instance.Server.RestartAsync()`).
- Logs: `%LOCALAPPDATA%\PartyElephant\logs\game_yyyyMMdd_HHmmss.log` (or `<--data>\logs`), newest 20 kept.
  `Log.Info/Warn/Error/Debug(category, text)`, `Log.Guard(category, action)`. Engine log: `user://logs/engine.log`
  (= `%APPDATA%\PartyElephant\logs`).

Game switches (user args after `--` with the Godot executable; the exported `PartyElephant.exe` takes them directly):
`--win`, `--mute`, `--dev`, `--bots N`, `--data DIR`, `--fresh`, `--no-network`, `--server=EXE`, `--attach`,
`--display-port N`, `--lang=en|zh-TW` (forced for this run; also written once to the session language so bot names match), `--screens=debug` (debug screens win everywhere),
`--verbose`, `--ignore-focus`; harness: `--shot=PNG --shot-at=S[,S…]`, `--quit-at=S`, `--prtsc-at=S`,
`--hostmenu-at=S`, `--blur-at=S`, `--focus-at=S`; pipeline warm-up (§5.6): `--warmup` (warm every minigame's pipelines, no server,
then quit), `--warmup-force` (ignore the marker), `--no-warmup` (no lobby warm-up), `--warmup-lobby` (lobby warm-up also in harness
runs, which skip it otherwise); `--autoplay` (with `--rounds N`, `--autoplay-games=a,b`,
`--shot-dir=DIR`, `--autoplay-stay`, `--autoplay-humans=N`, `--autoplay-demo`, `--autoplay-results-hold=S` keeps the results from round 2 on up for S s instead of 4, for screenshots); `--lang=zh-TW|en`;
`--label-style=name|badge` (passed to the server as `--label-style`: sets the host setting `labelStyle` at start, for screenshots of both looks; it is saved like any setting change);
`--seed=N` (dev only: passed to the server as `--seed N` for a fixed session seed, and seeds the broadcast director, so
an autoplay match repeats run to run and across languages; timed TV camera choices can still drift late in a match);
screenshot helpers from the screen modules: `--mg-end-shot=DIR`, `--menu-tab=…`, `--history-open`, `--we-hover=N`,
`--ui-click=…`, `--net-wifi`, `--net-wifi-demo`, `--dev-names` (TV shows worst-case player names for layout checks).
Live broadcast (docs/KART_BROADCAST_PLAN.md 4.5, 4.9; code in `game/src/Broadcast`): `--broadcast-url=URL` (overrides the settings address for this run),
`--broadcast-sample-at=S[,S…]` (speaks a voice sample), `--broadcast-cancel-at=S` (cancels it), `--broadcast-caption-at=S` (shows a long caption),
`--commentary-stats` (logs the hosts' airtime per phase: each minigame round, its ranking screen, the framing before a round, the podium, the gift exchange: talk time, silence share, longest silence, canned lines against banter, each host's time and line count, and what became of the events; `[commentary] stats ...` lines, `CommentaryStats`),
the crowd: `--crowd-event-at=S[,S…]` (fires the next of eight feed events through the crowd: overtake, crash, fell, steal, done, hit, steal, winner), `--crowd-voice-at=S[,S…]` (plays a spoken sample on the Commentary bus, so the ducking reacts to its real level),
`--settings-page=game|display|hosts` (host menu settings: opens that page), `--settings-scroll=PX` (host menu settings, 9999 = bottom), `--settings-sample-at=S[,S…]` (presses the Sample buttons), `--settings-pick=pbp|col` (opens a voice picker);
the speech service key, if it needs one, is read from the environment variable `PE_BROADCAST_KEY` (never stored or logged),
or for test runs on the machine that hosts the service from `--broadcast-key-file=PATH` (a `PE_KEY=...` line or the key alone; never logged).
Speech clip cache and prefetch (plan 4.9; `SpeechClipCache`, `ClipKey`, `PrefetchPlanner`, `PrefetchScheduler` in Core, `SpeechCacheService`, `BroadcastClient.Cache.cs`, `PrefetchService` in `game/src/Broadcast`):
clips are PCM files in `<data>\speech_cache` (cap 512 MB, `PE_SPEECH_CACHE_MB` overrides; least recently used go first), keyed by sha256 of voice, level, language, exact text and the voice description version;
`BroadcastClient.Speak` plays a hit from disk without a request and caches every completed live stream; the prefetch renders the planned clips two at a time and stops while a live line uses the server.
Test hooks (they speak on the sample slot): `--prefetch-say-at=S[,S…]` (a planned clip: a hit once it is cached), `--prefetch-live-at=S[,S…]` (an unplanned line, the same one for each pair of times: miss, then hit), `--prefetch-clear-at=S` (empties the cache and replans), `--prefetch-log-at=S[,S…]` (logs counters).

### 5.2 GameClient (`GameClient.Instance`)

- State: `Link` (`Connecting|Connected|Disconnected`), `IsConnected`, `Hello` (`ServerHello`: dev, devUrl, dataDir,
  photoUrl), `Session` (latest `SessionView`), `NetStatus` (JsonElement of `NetworkStatus`), `PortalProblem`,
  `FrameGame`, `FrameTick`, `FramePractice`, `LastFrame`.
- Events, all raised on the main thread: `SessionChanged(SessionView)`, `FrameReceived(string gameId, JsonElement
  data)` (the latest frame per Godot frame), `Event(string name, JsonElement data)`, `NetChanged(JsonElement status,
  string? problem)`, `LinkChanged(LinkState)`, `HelloReceived(ServerHello)`.
- Commands: `Send(cmd, args?)` (fire and forget), `Task<HostReply> Request(cmd, args?)` (never throws: `Ok=false` with
  `Error` = the server's error, `notConnected` or `timeout`; `reply.As<T>()` deserializes `data`). Helpers:
  `StartGame`, `ForceStart`, `Next`, `Pause`, `Resume`, `Kick(id)`, `NewGame`, `Retake(giftId|null)`, `WeCancelTurn`,
  `Save/Load/DeleteSave(name)`, `ListSaves` (→ `List<SaveSummary>`), `History` (→ `List<HistorySummary>`),
  `HistoryGet(id)` (→ `HistoryRecord`), `SetSettings(s)`, `ChangeSettings(s => s with { … })`, `ResetSettings`,
  `AddBots`, `RemoveBot`, `Network(op, extra?)`, `SetHostFocused(bool)`.
- Gift photos: `await Photos.Get(giftId, full: false, photoVersion)` → `Texture2D?` (cached; `Photos.Url(…)`).
- DTOs are the Core records (`SessionView`, `PlayerView`, `WhiteElephantView`, `GiftView`; frames in
  `PartyElephant.Core.Minigames`), deserialized with `CoreJson.Options`.

### 5.3 Screens (`ScreenRouter`, `ScreenRegistry`, `ScreenBase`)

Register a screen with an attribute in your own file; the highest `Priority` wins (debug screens 0, default 100):

```csharp
[Screen(ScreenKeys.Lobby)]                                             // built in code
public partial class LobbyScreen : ScreenBase { … }

[Screen(ScreenKeys.Podium, Scene = "res://src/Screens/Podium.tscn")]   // from a scene whose root is this class
public partial class PodiumScreen : ScreenBase { … }
```

- Keys (`ScreenKeys`): phase screens `lobby practice countdown playing roundResults podium whiteElephant finished`
  (practice, countdown and playing are drawn over the running minigame: keep them transparent where the game
  shows); system `connecting`, `serverError`; overlays `pause` (while `Paused` or `ResumeIn > 0`), `hostMenu` (Esc);
  always-on `announcer` (toasts). Any other key can be registered and opened with
  `ScreenRouter.Instance.PushOverlay(key)` / `PopOverlay(key)`.
- Layers: 3D world + minigame HUD (CanvasLayer 1) < phase (10) < overlays (20: pause, hostMenu, pushed) < system (30)
  < PrtSc flash (100). Screens are added full-rect; a screen that must not block the mouse sets
  `MouseFilter = Ignore`.
- `ScreenBase` callbacks: `OnEnter(SessionView?)`, `OnSession(SessionView)` (also right after enter),
  `OnGameEvent(name, data)`, `OnLanguageChanged()`, `bool OnBack()` (Esc; return true when handled), `OnExit()`;
  `ScreenKey` = the key it was created for. Any `Control` can be registered; only `ScreenBase` gets the callbacks.
- Router: `ScreenRouter.Instance.SetHostMenu(bool)`, `ToggleHostMenu()`, `HostMenuOpen`, `Back()`, `Find(key)`,
  `Rebuild(key)`, events `HostMenuChanged`, `PhaseScreenChanged`. `ScreenRouter.PauseWithHostMenu` (default true):
  opening the host menu outside lobby/finished sends `pause`; closing it sends `resume` when only the manual pause
  holds the game.
- Code registration: `ScreenRegistry.Register(key, () => new X(), priority)`.
- Toasts: `Notify.Show(text, NotifyKind.Info|Success|Warning|Error)`; the `announcer` screen shows them.

### 5.4 Minigame views (`IMinigameView`, `MinigameViewBase`, `MinigameHost`, `SplitScreenGrid`)

```csharp
[MinigameView("bumper", Scene = "res://src/Minigames/Bumper/BumperView.tscn")]
public partial class BumperView : MinigameViewBase
{
    protected override void OnBegin() { /* build the arena for Participants; add a current Camera3D */ }
    protected override void OnFrame(JsonElement frame)
    {
        var f = Frame<BumperFrame>(frame);
        foreach (var e in Events.Take(f.Ev)) { /* every frame event exactly once */ }
    }
    protected override void OnEnd() { }
}
```

- `IMinigameView`: `Begin(MinigameInfo, SessionView)`, `ApplyFrame(JsonElement)`, `End()`, optional
  `SessionChanged(SessionView)` and `GameEvent(name, data)`. Must be a Node. One instance per simulation run: the
  practice sandbox gets one (`Practice == true`), the real round a fresh one (countdown → playing; it stays, frozen,
  behind round results while `MinigameHost.KeepDuringResults`). Frames reach a view only when minigame id and
  practice flag match. Id `"*"` renders any minigame that has no view.
- `MinigameViewBase` (Node3D in the main 3D world): `Info`, `Practice`, `Session`, `Participants` (slot order = order
  of the per-player lists in frames), `SlotOf(id)`, `Player(id)`, `NameOf(id)`, `Events` (`FrameEventTracker`),
  `Hud` (full-screen Control above the 3D world, cleared after each run), `Frame<T>(json)`.
- `SplitScreenGrid` (Control): `Setup(n)` → ceil(√n) columns, up to 6×6, partial last row centred; one `SubViewport`
  per cell, all sharing `World`; 3D content under `WorldRoot`, cameras with `SetCamera(i, cam)`, per-cell 2D in
  `CellOverlay(i)`; `CellRect(i)`, `Gap`, `Background`. Add it to `Hud`. Example: `src/Debug/DebugSizzleView.cs`.
- `RallyView` (Jingle Rally, `src/Minigames/Rally`, see `docs/RALLY.md` "TV side"): the director camera in `Logic/RallyShotLogic.cs`, or per-human chase cameras in a `SplitScreenGrid` (setting `rallySplitScreen`). Extra switch: `--rally-primitive-karts` (primitive karts instead of the glb cars).

### 5.5 Services

- `I18n`: `T(key)`, `T(key, fallback)`, `T(key, ("name", value)…)` ({name} placeholders), `Pick(en, zh)`,
  `MinigameName(info)`, `Language`, `IsZh`, `SetLanguage(lang)` (switches now, persisted through the server
  settings), event `LanguageChanged`. Files `res://i18n/{zh-TW,en}.json` (host-screens designer): flat or nested
  objects (nested keys join with "."). Default zh-TW when the OS locale is `zh*`, else en; once connected,
  `settings.language` rules. Missing key → other language → fallback → the key itself.
- `AudioService`: `AudioService.Sfx(id, volumeDb, pitch)`, `AudioService.Music(id, fade)`,
  `Instance.StopMusic(fade)`, `Instance.PlayLoop(id)` (returns the player; stop and free it),
  `Instance.GetSfxStream(id)` (for `AudioStreamPlayer3D` on bus `"SFX"`), `HasSfx/HasMusic`. Ids and files come
  from `res://assets/audio/manifest.json` (`music.{id}.file/loop/loop_offset/gain_db`, `sfx.{id}.files[]/gain_db`;
  several files = random pick). Buses `Music`, `SFX`, `Commentary` (hosts) and `Crowd` follow `musicOn/musicVolume/sfxOn/sfxVolume/commentaryOn/commentaryVolume/crowdVolume`; `--mute` mutes
  Master. Missing ids or files are logged once and ignored.
- **Live broadcast** (KART_BROADCAST_PLAN part 4; first slice built): `PartyElephant.Core/Broadcast/` holds the pure
  logic with tests: `VoiceCatalogue` (`game/data/voices.json`: 16 voices, 8 per seat, approved flag, defaults
  `pbp_hotblood` and `col_cheery`), `SampleLines` (`sample_lines.json`, the random line a picked voice speaks),
  `EventFeed` (minigame `FrameEvent` → `BroadcastEvent` with a significance score), `TemplateLines` (checked zh-TW and
  English lines per game and event kind), `LineValidator` (no Latin letters or digits in zh-TW lines except roster
  names, length budgets, unkind-word and Hokkien-spelling blocklist) and `Director` (priority, staleness, excitement →
  delivery, dead air, talk budget, repeat memory; time is the caller's clock; one director paces every minigame and the
  framing between them: call tiers key / major / routine with cooldowns and summaries, `Airtime` for the budget, the rest
  after a burst and the host balance (either host calls, the other answers), `BanterPool` exchanges in the quiet stretches
  without a writer; docs/KART_BROADCAST_PLAN.md §4.5); `RankingLines` (the ranking screen's quick exchange, planned by
  estimated speech length to end before its countdown) and `PodiumShow` (build-up, reveal, reaction with a session stat,
  banter and a celebration on the final podium; `PodiumScreen` holds each reveal until its build-up has been said); `PlayJudge` (good use of items and talents from the frame events: `play.*` calls, colour reviews, light teasing of a wasted item; docs/BROADCAST_HIGHLIGHTS.md "Good plays"). The TV game plays the speech, the
  speech comes from `tools/broadcast-service/` (a small HTTP service next to Qwen3-TTS on a GPU server; outside the
  installer). Nothing is generated or sent while `commentaryOn` is false or no `broadcastUrl` is set.
  Banter and moments (built): server `PlayerHistoryStore` (`playerhistory.json`, updated on game end, host commands `playerHistory`/`clearPlayerHistory`);
  `PartySetup` (settings `partyCity`, `partyGroup`, `partyGroupSpelling`, `nameJokes`; feeds allowed terms and the spoken text);
  `EndpointConfig`/`EndpointStore` (`endpoints.json` in the TV data folder, three slots, keys via DPAPI `KeyProtector`, one-time import from
  `%APPDATA%\Rushiamy\openai-model.json`), `TextModels` (OpenAI Responses, Anthropic Messages, `EndpointTester`), `FactsSheet`, `Personas`,
  `BanterWriter` (up to 3 attempts, every line through `LineValidator.CheckBanter`, silent fallback to templates), `StoryTracker`, `Moments`,
  `LineQueue` (play-by-play interrupts banter) and `ResearchGuard` (player names never leave in a query). Game side: `BroadcastController.Banter.cs`,
  `Logic/MomentTracker`, `EndpointService`, `EndpointsDialog`, `PartySetupForm`. Test flags: `--settings-setup`, `--settings-endpoints`, `--settings-endpoints-test`.
  Research sheet, layer C (built): `ResearchWriter` (one web-search request for the host's city, the date and five light topics, answer parsed into
  facts), `ToneFilter` (deaths, disasters, crime, politics, illness, war, hearsay, exact dates, "today"/"tomorrow", Latin letters in zh-TW, ended
  events, sources that are not real https pages or not among the pages the search returned), `ResearchVerifier` (second request that checks every
  fact against its source; no explicit "keep" means dropped; nothing is published when it cannot run), `ResearchService` (background run, single flight,
  `research.json` cache in the data folder with an eight-hour expiry, ten-minute pause after a failure), `EvergreenBank` (`game/data/evergreen.json`, 40 facts
  per language, used when there is no internet, endpoint, city or research slot), `ResearchPicker` (no repeats). The request carries only the city, the
  date and the topics (`ResearchGuard`); the search tool is `web_search_20250305` with thinking off, switching to `web_search_20260209` when it
  is refused or returns no pages. The sheet feeds `FactsSheet` (season, days to Christmas, `local_and_seasonal_notes`), the lobby greeting and
  every other banter; `ResearchRow` (host menu, party setup and model endpoints) has the "Refresh research" button and the "last updated" line.

- **Crowd** (KART_BROADCAST_PLAN 4.10; `game/src/Broadcast/CrowdMixer.cs` + `Logic/CrowdLogic.cs`, samples in `game/assets/audio/crowd/`
  listed by `crowd.json`, sources in AUDIO.md). Runs on the laptop with no model and no speech server: `BroadcastController` owns a
  `CrowdMixer` child and drives it every frame (`DriveCrowd`), also in Fallback and crowd-only mode.
  - *Gate*: `CrowdGate.Enabled(commentaryOn, crowdVolume)` (demo games included). Off means nothing is loaded and no player exists
    (the mixer frees its players and drops the streams; log line `crowd off`); on starts a threaded load of the 3 beds and 37 takes.
    The Crowd bus (`AudioService`) has a hard limiter at -1 dB, volume `crowdVolume`, muted by `commentaryOn = false`.
  - *Beds* (`BedBlender`): murmur, lively and roaring play together as looped WAVs, their levels follow `Director.Excitement(now)`
    (smooth-stepped crossfade, rise 0.7 s, fall 2 s, the murmur never goes below 0.4). Bed phases: countdown, playing, results,
    podium, white elephant (`CrowdGate.BedPhase`); results and podium use fixed levels. The director also gets the feed when the
    hosts are silent (`Director.Observe`: excitement only, no speech request), so the beds follow the action without a server.
  - *One-shots* (`CrowdBrain`): `CrowdMap` maps a feed event kind and significance, a moment kind (`MomentKind`: podium steps,
    round result, gift picker/steal, welcome, sign-off), the countdown phase and the writer's laugh tag to cues (kind, delay, level,
    probability). `TakePicker` never plays the same take of a kind twice in a row. `CrowdRules`: 0.35 s between any two, per-kind
    cooldowns, at most 4 overlapping, at most 5 small reactions per 10 s (roar, applause and chant are exempt, and so are big events of significance 0.8 or more and the moments); a cue more than 1.5 s
    late is dropped. Boos come only from villain kinds (`steal`, the trapdoor `shoved`, the gift steal moment), never from `fell`, `out`, `lost`.
  - *Ducking* (`CrowdDucker`): the peak of the Commentary bus (above -48 dB, held 0.35 s) ducks beds by 9 dB (one-shots by 4.5 dB),
    attack 0.12 s, release 0.6 s; after 0.8 s of silence the crowd swells by 2.5 dB for 4 s. Real speech level, no flag from the speech code.
  - *Laugh tag*: the banter writer may add `"laugh": true` to a line (`BanterLine.Laugh`, `SpeechRequest.Laugh`); when that line has been
    spoken to the end the crowd laughs. Template and moment lines carry no tag.
  - *Cost*: a frame touches 3 bed players and a few counters, independent of the number of players (36 players only mean more feed
    events, which the budget above thins out); files are loaded on a worker thread, a take that is not ready yet is skipped.
- `Screenshot`: PrtSc (low-level keyboard hook, swallowed while the game is in front so the Snipping Tool does not
  open; key-state poll as fallback) copies the frame to the clipboard as CF_DIB + PNG, with a flash and the
  `camera_shutter` sound. Hooks: `Screenshot.ShutterSfx`, `Screenshot.ShowFlash`, event `Screenshot.Taken(bool)`;
  `Screenshot.Instance.CopyToClipboard(false)` for a menu button; `SaveTo(png)` for tests.
- Focus: Alt-Tab / Win key / minimize → host `focus{focused:false}` (server pause reason `hostUnfocused`); focus back
  → `focus{focused:true}`: core clears that reason and, when nothing else holds the game, runs its 3-s resume (phase Playing only)
  countdown. Harness runs ignore real focus changes (`--autoplay`, `--shot`, `--ignore-focus`).

### 5.6 Tools and export

- `tools\godot\check.ps1 [-Files Screens\X.cs] [-Warnings]`: private compile check (temp obj/bin).
- `tools\godot\import.ps1`: C# build, then headless asset import (run after adding assets). Build C# before
  `--import` on a clean checkout: without the assembly, Godot prints "Failed to create an autoload, script … is not
  compiling" for `App.cs`/`GameClient.cs` during the import. That is harmless for an export (the export builds C#
  itself) but noisy.
- `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=C:\tmp\shots" -Timeout 600`:
  builds the server privately (`%TEMP%\pe_godot_server`, passed as `PE_SERVER_EXE`) and the game, runs with a temp
  data folder and `--fresh`, kills after the timeout, checks that the server is gone, summarises the log.
  `-Without Screens,Ui,Minigames` runs a private snapshot without those `game\src` folders (when someone's work in
  progress there does not compile).
- Export: preset "Windows Desktop" → `PartyElephant.exe` + `PartyElephant.pck` + `data_PartyElephant.Game_windows_x86_64\`
  (default path `build/game/`), icon `res://assets/branding/app.ico`:
  `Godot_v4.7.2-stable_mono_win64_console.exe --headless --path game --export-release "Windows Desktop" <abs>\PartyElephant.exe`.
  The installer puts the server publish in `server\` next to the exe. The preset's **shader baker** is on: the engine's and the
  project's shaders go into the `.pck` already compiled. It needs the GPU, so `tools\build.ps1` runs that export with
  `--rendering-driver vulkan` instead of `--headless` (a headless export silently skips the baking).
- **Pipeline warm-up** (`src/Spine/PipelineWarmup.cs`): the driver still builds each pipeline on the first run of a new build or
  after a driver update. While the TV sits in the lobby (4 s after it shows; `--warmup` runs it at once without a server and quits),
  each minigame scene in turn (Sizzle, Glide, Trapdoor, Bumper, Rally: Santa's Workshop by day and by night and Toyland, Pop with
  all six cars and Santa's flyover) is built by its real view on a worker thread outside the tree (`MinigameViewBase.HudOverride`
  takes its HUD), put in a hidden `SubViewport` with its own world and the main view's MSAA, screen-space AA, 3D scaling and shadow
  atlas, left unrendered until Godot's background pipeline compilations stand still, then rendered for a few seconds while a local
  copy of the simulation (Core, bot inputs) feeds it frames. The view and its children process as in a game, between two
  `WarmupQuietGate` nodes (first and last child of the hidden viewport) that open and close `AudioService.Quiet()` in the
  processing order, so no sound, music change or broadcast-host call escapes; a lobby frame slower than 22 ms makes it skip a
  render. `MinigameHost` calls `PipelineWarmup.Suspend` before it builds a real view (an off-tree build in flight is waited for:
  the minigames' static caches are not thread-safe); unfinished scenes resume in the lobby. The marker
  `<data>\pipeline_warmup.json` holds the key (version, `.pck` size and time or the dev assembly's MVID, GPU, driver version,
  renderer, MSAA) and the scenes done; another key runs it again. Log category `warmup`: per scene the build time, pipelines
  compiled, frames rendered and the lobby's fps and worst frame. The Vulkan caches it fills: Godot's
  `%APPDATA%\PartyElephant\vulkan\pipelines.*.cache` and `shader_cache\`, and the AMD driver's own `%LOCALAPPDATA%\AMD\VkCache`.

## 6. Avatar API

Owner: art direction (`game/src/Characters/**`, `game/assets/characters/**`). Namespace
`PartyElephant.Game.Characters`. One component for every place that shows a player in 3D or as a live 2D tile.
The API below is stable: members and enum values are only added.

### 6.1 `AvatarActor` (Node3D)

```csharp
var a = AvatarActor.Create(player.AvatarId);     // or: new AvatarActor(); a.Load(id);
AddChild(a);                                      // faces +Z, ~1 unit tall, origin between the feet
a.React(Situation.RoundWin);                      // expression + gesture for a game situation
a.SetExpression(Expression.Surprised, 0.8f);      // 0.8 s, then back to the last lasting expression
a.SetExpression(Expression.Focused);              // until changed
a.PlayGesture(Gesture.Run, loop: true);           // looping: becomes the ambient clip
a.PlayGesture(Gesture.FistPump);                  // once, then back to the ambient clip
```

- `static AvatarActor Create(string? avatarId, int salt = 0)`, `void Load(string? avatarId, int salt = 0)` (can be
  called again to swap the model), `static string Resolve(string? id, int salt = 0)`: known ids pass, anything else
  (`null`, `"bot:3"`) maps to a stable real avatar (same rule as `Mg.ResolveAvatar`; bots spread over sexes and
  styles). Missing model → grey placeholder, never an exception.
- `void SetExpression(Expression e, float holdSeconds = 0)` — `Expression`: `Neutral Happy Cheering Laughing Effort
  Focused Surprised Nervous Disappointed Crying Pouty Smug Dizzy Sleepy LoveStruck`. Some pop an emote sticker
  above the head (`ShowEmotes`, default true).
- `void PlayGesture(Gesture g, bool loop = false)` — `Gesture`: base `Idle Run Jump Fall Hit Glide Hold Win Lose
  Wave`, gestures `Cheer Clap FistPump VictoryDance Bow Slump HeadInHands EffortLean Fidget ShockJump Sneak RubHands
  Pout DizzyWobble Think Point Taunt IdleLook IdleStretch Sleepy Love Cry`. `loop: true` sets `Ambient`;
  `loop: false` plays once (looping clips about 1.6 s) and returns to `Ambient`.
  `Play(string clip, float speed = 1, float blend = 0.15f, bool restart = false)` exists for code ported from
  `MgChibi` / `Avatar3D` (clip names: `idle run jump fall hit glide hold win lose wave cheer clap fist_pump dance bow
  slump head_in_hands effort fidget shock sneak rub_hands pout dizzy think point taunt idle2 idle3 sleepy love cry`).
- `void React(Situation s)` — picks one of 1-3 expression + gesture variants per situation and starts after a
  0-0.28 s random delay, so 36 avatars do not move in sync. `Situation`: `LobbyJoin Ready Waiting Paused Countdown
  Playing PlayingHard Hit Fall Stunned Eliminated RoundWin RoundGood RoundBad RankUp RankSame RankDown PodiumFirst
  PodiumRunnerUp PodiumOther PodiumLast WeMyTurn WeStealing WeRobbed WeUnwrap WeJumpInCountdown WeWatching Taunt
  Thinking Applaud Bow` (table: `docs/DESIGN.md` §7). `Playing` and `PlayingHard` only change the face, so a
  minigame keeps driving `Run`/`Glide`/`Hold` itself.
- `void ShowEmote(Emote e, float seconds = 1.6f)` — `Anger Sweat Sparkle Heart Zzz Exclaim Question Dizzy Note Tear
  Bulb Gloom Fire Star Dots Steam`.
- Built in: blinking (`AutoBlink`), idle variety (`IdleVariety`: now and then `IdleLook` / `IdleStretch` while the
  ambient clip is `Idle`), per-avatar speed variation of ±6 % and a random start phase (`Desync(phase01)` sets it).
- State: `AvatarId`, `Loaded`, `Info` (names, sex, style, colour), `Expression`, `Ambient`, `CurrentGesture`,
  `Current` (clip name), `IsPlaying`, `SpeedScale`, `Player` (AnimationPlayer), `Skeleton`.
- Rendering: `SetRim(float)`, `SetTint(Color, float amount)`, `SetOutline(float minPixels, float width = 0.0065f)`,
  `SetOutlineColor(Color)`, `FaceTo(Vector3 dir, float lerp = 1)`, `Node3D? Attachment(string bone)` (a
  `BoneAttachment3D` on `hand_L`, `hand_R`, `head`, `chest`, …; survives `Load`).

### 6.2 `AvatarPortrait` (Control): live 2D tiles

`AvatarPortrait.Create(avatarId, pixels = 192, fullBody = false, live = true)`: a transparent picture of the avatar
rendered in its own `SubViewport` (head and shoulders, or the whole figure at 3:4). `portrait.Actor` is an
`AvatarActor`, so `SetExpression` / `PlayGesture` / `React` work the same. `Live = false` re-renders only when the
expression or clip changes (use it for large rosters); `Load(id)` swaps the avatar; `Refresh()` forces a picture.
Plain stills stay available as `res://assets/characters/portraits/<id>.webp`.

### 6.3 `AvatarFaces` (static) and assets

- `AvatarFaces.Ids` (72), `Get(id)` → `Info(Id, Sex, Style, NameZh, NameEn, Color, …)`, `Resolve(id, salt)`,
  `EmoteTexture(Emote)` (256 px sticker for 2D use), `Available`.
- Assets (all generated, see `assets-src/characters/README.md`): `anim_lib.glb` (the 32 clips, shared by all
  avatars: `AvatarActor` swaps it into each avatar's `AnimationPlayer`), `faces/<id>.webp` (the avatar's faceless
  base, 9 eye states and its glasses / eye-patch layer), `faces/_shared.webp` (mouths, brows, special eyes, face
  overlays, emote stickers), `faces/faces.json` (sheet layout, expression table, per-avatar data; included in the
  export by the `*.json` filter). The `faces/*.webp.import` files are part of the asset (mipmaps + BPTC).
- `chibi_toon.gdshader` composes the face from those sheets when `face_on` is set (by `AvatarActor`); with the
  default `face_on = false` it shows the baked neutral face, so `MgChibi` and `Avatar3D` keep working unchanged.
- Review scene: `tools\godot\run.ps1 -EngineArgs "res://src/Characters/AvatarTest.tscn" -GameArgs "--win --mute
  --attach --avatar-test=expr|gest|react --shot=… --shot-at=… --quit-at=…"`.

### 5.7 Broadcast highlight layer (test hooks)

Event-driven shots, instant replay, lower thirds and the moments reel for the racing views. Design and the plug-in list for
Jingle Pop: `docs/BROADCAST_HIGHLIGHTS.md`. Test hooks (times are seconds of view age, i.e. since the race started on the TV):
`--hl-force=kind@S,...` fires a highlight event (kinds: `crash bighit jump overtake leadchange lastlaplead fall itemhit itemuse pickup shortcut boostchain finish photo pop elim steal`),
`--hl-reel-at=S` starts the "top moments" reel, `--hl-shots=name@S,...` with `--hl-shot-dir=DIR` saves screenshots `name_<lang>.png`,
`--hl-rshots=name@offset,...` the same, but the offset is seconds after the first replay started, `--hl-replay-shots=N` two pictures (1.6 s and 4.2 s in) of each of the first N replays, `--hl-stats` logs every highlight event with priority and whether it was shot or replayed, `--sight-off`, `--sight-shots=DIR`, `--sight-every=S`, `--sight-stats` (subject-in-view camera, Rally and Pop: docs/BROADCAST_HIGHLIGHTS.md),
`--hl-off` switches the layer off (baseline for frame time measurements).
Jingle Pop (`docs/POP_TV.md`) uses the same hooks plus `--autoplay-humans=0` (director cameras instead of split screen), `--pop-snap=name@S,...` and `--pop-event-snap=pop,steal,elim,...` (screenshot 1.2 s after the first such event); files land in `.local/screens/pop_tv` as `name_<N>p_<lang>.png`.
