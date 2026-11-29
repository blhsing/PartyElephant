# Progress — minigame simulations

Owner: minigame-sims. Files: `src/PartyElephant.Core/Minigames/**`, `tests/PartyElephant.Tests/Minigame*.cs`,
section "Minigame frames" in `docs/PROTOCOL.md`.

## Done
- `Minigames.RegisterAll()` registers `sizzle`, `glide`, `trapdoor`, `bumper` (also runs automatically through a
  `[ModuleInitializer]` when Core loads). Inside a `PartyElephant.Core.*` namespace call it fully qualified
  (`PartyElephant.Core.Minigames.Minigames.RegisterAll()`), because `Minigames` resolves to the namespace there.
- `Common/SimBase.cs`: shared base (players, seeded RNG, tick counter, quit handling, elimination batches → ties,
  event log, haptics one-shot per tick + Vibrate fallback, input edge detection, ranking helper, spatial hash,
  `SkillFor(i, BotSkill)`).
- `SizzleCube`, `GlideAcademy` (+ `GlideMotion.cs`), `TrapdoorTwirl`, `BumperBash`: deterministic 60 Hz sims,
  1–36 players, practice mode (never finishes, respawn after 2 s, nothing scored), `Eliminate`, results with ties,
  compact snapshots, `PhoneFeedback` with named haptics (PLAN §4 "Vibration"), bots.
- **Glide moving obstacles** (`GlideMotion.cs`): 17 analytic patterns (slideH, bobV, diagonal, zigzag, pulse,
  orbit, windmill, pendulum, spiralIn, spiralOut, figure8, swirl, bounce, pincers, split, weave, seek), unlocked
  in stages at 20/35/50/65/80 s (table in `GlideMotion.Unlock` and PROTOCOL), two combined from 50 s, speeds
  scale with time and are capped at 0.75 × glider steering speed. At spawn every flying glider must be able to
  reach a spot that is clear at the arrival tick; otherwise regenerate (attempts 4–5 static), then a fix-up opens a
  gap / removes balls. Snapshot has per-swarm `ag`, `ta`, motion list `m` and unmoved `g0`/`b0` for trail drawing.
  `GlideAcademy.Invincible` (dev/test only) and `SwarmLog` support long-run tests.
- **Bot skill**: `BotInput(id, rng, BotSkill)` in all four games; old overload = Normal (same as before for
  sizzle/glide/trapdoor; bumper Normal now includes the tactical controller for its best bots, skill ≥ 0.75).
  Easy blunders: sizzle flings the cube out (6 % of flicks), bumper random dashes, trapdoor misreads the spin
  (12 % of waves), glide doesn't notice a swarm (8 %). Expert: tighter aim/timing (glide re-plans 20×/s with full
  prediction, trapdoor commits late, bumper tactician with counter-dash).
- **Trapdoor roulette + six goes**: goes 1–2 one quarter, 3–4 two opposite quarters, 5–6 three quarters (one safe
  quarter). Each go spins faster (5.0 → 9.0 rad/s). During the countdown the wheel coasts briefly (longer in later
  goes), then brakes at a constant rate and stops exactly at 0. Frames carry `av` and `aa`. The brake is never
  shorter than 1 s reaction + the worst walk to safety (`WorstEscape`, pillar-aware), so it is fair at every arena
  size. Bots read the stop from v²/2a once they notice the braking (skill-based delay and error). The round ends
  after go 6's drop.
- **Bumper charge-up dash**: hold A to charge (ease-in, full in 1 s), release to dash 5–13 m/s; heavy window 0.2–0.5 s and cooldown 1.0–2.2 s scale with charge; 40 % acceleration/top speed while charging; held state survives repeated/unknown packets, 0.5 s silence cancels. Frame `c`, phone state `charging` (progress = charge), `tick` haptic at full. Bots charge by skill (Expert full charges on rim rivals, Easy taps).
- Tests (all in `tests/PartyElephant.Tests/Minigame*.cs`): sims, glide motion/reachability/stages/determinism,
  bot skill ordering, trapdoor roulette (monotonic slow-down, exact stop, fairness, worst-case escape by simulation, six goes and ties). `dotnet test tests/PartyElephant.Tests --filter "FullyQualifiedName~Minigame"` → 80 passed.

## Measured (bots)
- Mixed-skill 8-bot games, average place Easy / Normal / Hard / Expert (16 seeds): sizzle 6.9/2.4/2.0/1.7,
  glide 7.3/4.8/3.1/2.7, trapdoor 6.2/4.5/2.8/1.3 (six goes), bumper 6.6/4.8/3.4/3.1. Expert is sole winner in about half
  of all mixed games.
- Lengths: sizzle 12–14 s; glide 60–135 s; trapdoor 20–68 s (six goes); bumper 26–99 s.
- Largest frames at 36: sizzle 5.4 KB, glide ≈ 5.7 KB (long run), bumper 3.5 KB, trapdoor 2.4 KB.

## Not done / open
- No playtesting with real phones; all tuning constants (public consts at the top of each class) are first guesses.
- Glider-to-glider bumps are soft position pushes only (no lives lost).
- Sizzle ends at the first finisher; others rank by faces cooked (ties share).
- Trapdoor with 36 bots: 5–15 survive all six goes and tie for first (rounds ≈ 64–68 s); bots read a faster wheel less accurately.
