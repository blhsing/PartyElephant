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
- Every player-visible string exists in **zh-TW and en**. Phone: `web/play/i18n/{zh-TW,en}.json`; Godot:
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
