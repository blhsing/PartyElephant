# Progress — minigame simulations

Owner: minigame-sims. Files: `src/PartyElephant.Core/Minigames/**`, `tests/PartyElephant.Tests/Minigame*.cs`,
section "Minigame frames" in `docs/PROTOCOL.md`.

## Done
- `Minigames.RegisterAll()` registers `sizzle`, `glide`, `trapdoor`, `bumper` (also runs automatically through a
  `[ModuleInitializer]` when Core loads). Inside a `PartyElephant.Core.*` namespace call it fully qualified
  (`PartyElephant.Core.Minigames.Minigames.RegisterAll()`), because `Minigames` resolves to the namespace there.
- `Common/SimBase.cs`: shared base (players, seeded RNG, tick counter, quit handling, elimination batches → ties,
  event log, haptics one-shot per tick + Vibrate fallback, input edge detection, ranking helper, spatial hash).
- `SizzleCube`, `GlideAcademy`, `TrapdoorTwirl`, `BumperBash`: deterministic 60 Hz sims, 1–36 players,
  practice mode (never finishes, respawn after 2 s, nothing scored), `Eliminate`, results with ties, compact
  snapshots, `PhoneFeedback` with named haptics (PLAN §4 "Vibration"), bots.
- Tests `tests/PartyElephant.Tests/MinigameSimTests.cs` (48 cases): bot games end at 2/8/36 players over 3 seeds
  with valid placements; single player; practice never ends and players respawn; Eliminate order and
  last-one-standing; snapshot JSON < 8 KB at 36; same seed → same game; phone feedback; haptics present and
  one-shot; bots produce different winners; ranking ties.

## Verification status
- `dotnet build src/PartyElephant.Core -o %TEMP%\pe_sims` succeeds.
- The real test project could not be built at the time (Server project mid-edit: SkiaSharp / SIPSorcery not
  restored). The same test file was run green (48/48) in a private scratch project at
  `%TEMP%\pe_sims_scratch` that compiles `Core/Contracts`, `Core/Minigames` and the test file. To resume:
  `dotnet test tests/PartyElephant.Tests --filter "FullyQualifiedName~MinigameSimTests"` once Server builds.

## Bot game lengths (simulated, seeds 1–3)
- sizzle: 12–14 s (ends when the first player cooks all six faces).
- glide: 70–90 s with 2, ~100–110 s with 8, ~125–135 s with 36.
- trapdoor: 30–90 s (8-wave cap ≈ 90 s); with 36 bots 6–12 survivors tie at the cap.
- bumper: 20–55 s with 2–8, ~63 s with 36.

## Not done / open
- No playtesting with real phones; all tuning constants (public consts at the top of each class) are first guesses.
- Glider-to-glider bumps are soft position pushes only (no lives lost).
- Sizzle ends at the first finisher; others rank by faces cooked (ties share).
