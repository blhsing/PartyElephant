# Progress — godot-spine

Owner files: `game/project.godot`, `game/PartyElephant.Game.csproj`, `game/PartyElephant.Game.sln`, `game/.gitignore`,
`game/export_presets.cfg`, `game/src/Spine/**`, `game/src/Net/**`, `game/src/Log.cs`, `game/src/Debug/**`,
`tools/godot/**`, `docs/ARCHITECTURE.md` §5, this file. API for the designers: `docs/ARCHITECTURE.md` §5.

## Done

- Godot 4.7.2 .NET project (`net10.0`, references `src/PartyElephant.Core`), main scene `src/Spine/Main.tscn`,
  autoloads `App` + `GameClient`, 1920×1080 canvas_items/expand, borderless fullscreen by default, `--win`, `--mute`.
- Server child process (`ServerProcess`): installed `server\` exe / `PE_SERVER_EXE` / `dotnet run`, attach to a running
  server, pass-through switches, Job Object (KILL_ON_JOB_CLOSE), start timeout, error screen with Retry. Single
  instance (named mutex).
- `GameClient`: display WebSocket with reconnect, `hello/session/frame/event/net/reply`, Core DTOs via
  `CoreJson.Options`, request/reply correlation with timeout, typed host-command helpers; `Photos` HTTP helper.
- `ScreenRouter` + `ScreenRegistry` (attributes `[Screen]`, `[MinigameView]`, priorities, `--screens=debug`),
  `ScreenBase`, `MinigameHost` (one view per sim run, practice vs play, frame filtering), `MinigameViewBase`,
  `FrameEventTracker`, `SplitScreenGrid` (shared World3D, up to 6×6), `Notify` toasts.
- Host input: Esc (back / host menu, auto pause), F11, focus loss → `focus{false}` / regain → `focus{true}`;
  PrtSc low-level hook → clipboard (CF_DIB + PNG), flash, shutter sound; harness switches.
- `I18n` (zh-TW/en, OS default, server-persisted, runtime switch), `AudioService` (manifest ids, Music/SFX buses from
  settings, tolerant of missing files).
- Debug screens for every key (lobby + settings, practice, countdown, playing HUD, round results, podium, white
  elephant with photos, finished, pause with kick, host menu with game/settings/saves/history/network, announcer,
  connecting, server error) and debug 3D renderers for sizzle (split grid), glide, trapdoor, bumper, plus `*`.
- `--autoplay`: drives a whole game (settings, start, force start, pause/kick/resume, host menu, next, white elephant
  choices through the dev host command `devWe`, gift photos from a scripted camera phone on the dev transport, quit).
- Tools: `tools/godot/check.ps1`, `import.ps1`, `run.ps1`.

## Verification (2026-11-29, windowed 1600×900, debug screens)

- `run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=…"`: a whole game in 349 s, 0 errors —
  lobby → settings (4 rounds, all minigames) → bumper, glide, trapdoor, sizzle (practice → countdown → playing →
  results each) → podium → white elephant (7 gifts unwrapped with photos from the camera phone, 8 steals) →
  finished → quit; server pid gone afterwards. Pause/resume in rounds 1–2, kick of a bot while paused (round 2), host
  menu open/close during results (auto pause/resume). 45 screenshots inspected (split grid 7 cells / 3×3 with centred
  last row, all four renderers, pause overlay, host menu, podium, gift photos in WE and finished screens).
- zh-TW run (`--lang=zh-TW`, 3 bots, 1 round): Chinese texts render; `--blur-at/--focus-at` → server pause reason
  `hostUnfocused` shown, resume countdown after refocus; `--prtsc-at` → hook path, 1600×900 bitmap on the clipboard,
  flash + toast.
- WM_CLOSE posted to the game window from another process: game closes its socket, Ctrl+C to the server, server
  logs "Application is shutting down…", exits code 0 within 0.03 s; game gone 0.46 s after WM_CLOSE, no dialog.
- Second instance: exits with code 3 ("already running"), starts no server; the first keeps running.
- Missing server (`run.ps1` from a snapshot without `PE_SERVER_EXE`): `serverError` screen.
- Clean checkout import: reproduced the "autoload … is not compiling" errors when C# is not built yet; gone when
  `dotnet build game\PartyElephant.Game.csproj` runs before `--import` (what `import.ps1` does).

## Not done / open

- Not tested by hand: a real Alt-Tab / Win key / minimize (test runs ignore real focus; `--blur-at/--focus-at`
  exercise the same path), a real PrtSc key press with the Snipping Tool setting on (the hook is the Ashen Abyss
  pattern; `--prtsc-at` sets the same flag), fullscreen on a 4K TV, 36 players.
- No export run by me: the installer engineer's `tools\build.ps1` exports the "Windows Desktop" preset.
- `devWe` is a small additive dev-only change in the server's `GameHost.Display.cs` (+ a row in PROTOCOL §3),
  reported to the server owner.
- Practice with only bots lasts ~2 s (bots ready up at once), so the practice overlay is only briefly visible in
  autoplay runs.

## How to resume

- Compile check: `powershell -NoProfile -ExecutionPolicy Bypass -File tools\godot\check.ps1`.
- After asset changes: `tools\godot\import.ps1`.
- Whole game with bots: `tools\godot\run.ps1 -GameArgs "--win --mute --dev --bots 8 --autoplay --shot-dir=%TEMP%\pe_shots\auto" -Timeout 900`
  then look at the PNGs in the shot folder.
