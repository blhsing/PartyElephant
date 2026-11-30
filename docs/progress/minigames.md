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
- **Bumper spin & pop-ups**: per-ball angular velocity; hollow balls (I = ⅔mr²); ice friction μ 0.05 (dashes skid), ball–ball Coulomb friction μ 0.5 with tangential restitution 0.7; pops above 1.0 m/s upward (physics decides), then an arcade lift curve (bounded, max 7.5 m/s) and airborne g = 9.0: typical hit ≈ 0.56 m / 0.72 s, full charge on a rival rolling in ≈ 2.3 m / 1.45 s; damped landing, landing off the rim = out; frames carry `wx,wy,wz`, `s` 4 airborne, events `pop`/`land` with `v`. Bots: Hard/Expert release charges on rivals rolling at them (pop set-up), skilled bots sidestep charging rivals, tacticians stalk rivals further out. `DebugSetBall`/`DebugBall`/`DebugEnergy` are dev/test hooks.
- **Sizzle round rule**: the round runs until every player has cooked all six faces (cap 180 s). Places follow the finishing order; at the cap, unfinished players rank by faces, then by the face on the pan. Frame `fp` (finish place) and `ft` (finish time); `win` haptic for the first finisher(s), `go` for later ones. Easy bots wobble and fling less (otherwise they never finished).
- **Lively bots**: Trapdoor bots jog in loops, hesitate, tag along behind neighbours, trail the zone, shuffle nervously near their spot, sometimes dash late (Easy run the wrong way; Experts calmer), with per-bot personalities from the seed (`SimBase.Trait`). Bumper skilled bots patrol their own orbit (Experts closer in), keep spacing, hunt rivals further out with feints and charged dashes from ~3–5 m, and burst out of clumps.
- **Trapdoor hinged flaps** (double doors, matching the original TV look): each open quarter is two wedge flaps hinged on its radial side edges, meeting at the centre seam (a 270° trap = 3 quarter-doors = 6 flaps). Sliding runs along the ring toward the seam; a hop from a closing flap launches at most 5 m/s. They open in 0.25 s at the freeze, stay open through `drop`, and close in 0.7 s at the start of `rest`. Players slide on tilted flaps (μ 0.35, stick at 35 %) and drop past the free edge or beyond 70°. Walking or being pushed onto open doors drops you. A closing flap carries you and flings you into a hop above 2.5 m/s. Everyone who drops in the same go ties (`MarkOutGroup`). Frame `do`, `fa`; player `s` 4 sliding / 5 airborne; events `flung`, `land`. Bots avoid open flaps (lookahead by skill; Easy blunder on 15 % of drops) and scramble uphill off a tilting flap. Measured: late falls (more than 0.3 s after the freeze) are 3.7 % of falls in mixed 8-bot games (Easy 17, Normal 8, Hard and Expert 0 over 150 games) and 1.9 % with 36 Normal bots; bots never got flung. Survivors at 36 average 10.2; places 6.21/4.16/2.76/1.51.
- **Bumper endgame**: the platform cracks away from 0.7 m (95 s) to 0 (110 s). With 3 or fewer left, or the platform under 3 m, skilled bots duel: they hold about 3 m off and circle, wind up a charge, strike aimed at the rival, use pop set-ups, and counter-dash rushers. Bot-only games reaching the cap: 0 at every skill (2/8 players × 40 seeds, 36 × 10). Before: 2/40 Expert duels and 1/40 8-Expert games, all ending in tied wins. Last-two duel 4–13 s median (max 40 s); Expert and Hard two-bot games median 36 s (max 61–64 s). Places 6.42/4.59/3.67/3.31.
- **Trapdoor shove** (controls now StickDash): A lunges 0.2 s at +3 m/s; a hit knocks the target ≈ 1 m (3.6 m/s × alignment, decay 3.5 /s), slight recoil, cooldown 2 s, not on a tilted flap or in the air. Events `shove`/`shoved`, phone progress = shove readiness, `bump` haptic when shoved. Bots shove a neighbour into the predicted stop (last 1.3 s) or onto open doors, keep clear of neighbours at the safety edge, and Easy bots shove at random. Before → after: places 6.31/4.18/2.54/1.43 → 6.27/4.09/2.73/1.29; 36-bot survivors 10.8 → 10.8 (5–16); late falls 3.8 % → 2.6 % (8) and 0.4 % → 1.6 % (36); shoves 0.7/go (8), 1.5/go (36); ≈ 3 % of falls follow a shove.
- Tests (all in `tests/PartyElephant.Tests/Minigame*.cs`): sims, glide motion/reachability/stages/determinism,
  bot skill ordering, trapdoor roulette (monotonic slow-down, exact stop, fairness, worst-case escape by simulation, six goes and ties). `dotnet test tests/PartyElephant.Tests --filter "FullyQualifiedName~Minigame"` → 80 passed.

## Measured (bots)
- Mixed-skill 8-bot games, average place Easy / Normal / Hard / Expert (16 seeds): sizzle 6.9/2.4/2.0/1.7,
  glide 7.3/4.8/3.1/2.7, trapdoor 6.2/4.5/2.8/1.3 (six goes), bumper 6.1/4.6/3.9/3.3 (150 seeds). Expert is sole winner in about half
  of all mixed games.
- Lengths: sizzle (all must finish; median / p90 over 20 seeds): Hard/Expert 14–17 s at any size; Normal 15/23 s (2), 18/37 s (8), 38/65 s (36); Easy 32/62 s (2), 60/84 s (8), 82/104 s (36); mixed 16/31 s (2), 34/58 s (8), 58/138 s (36, 1 in 20 hit the cap); glide 60–135 s; trapdoor 20–68 s (six goes); bumper 26–104 s (≈ 88 s avg with 8).
- Largest frames at 36: sizzle 6.0 KB, glide ≈ 5.7 KB (long run), bumper 4.8 KB, trapdoor 2.4 KB.

## Bumper pops in bot games (150 mixed 8-bot games)
- ≈ 28 pops per game; apex p10/p50/p90/max 0.10/0.56/1.75/3.1 m; ≈ 16/game above 0.5 m, 3.7 above 1.5 m, 2.1 above
  2 m; airtime p10/p50/p90 0.28/0.70/1.32 s. About half of all knock-outs (3.3 of ≈ 6.8 per game) happen in the air
  (popped over the rim), many of them balls that were being shoved off anyway. Skill order Easy 6.09 / Normal 4.61 /
  Hard 3.88 / Expert 3.33.

## Liveliness (before → after)
- Trapdoor (8 mixed bots): sweep-phase speed 0.37 → 1.8 m/s, standing still 46 % → 17 %; places E/N/H/X 6.24/4.33/2.90/1.46 → 6.07/4.23/3.04/1.50; 36 Normal bots survivors mean 10.6 → 9.9 (range 3–19 → 4–18).
- Bumper (8 bots, first 30 s): Hard speed 1.31 → 2.06 m/s, spacing 2.70 → 3.45 m, still clump 61 % → 11 % of the time; Expert 1.39 → 2.01 m/s, 2.72 → 3.18 m, 58 % → 13 %; Normal 2.66 → 2.82 m/s. Places (150 seeds) 6.41/4.58/3.78/3.13 → 6.42/4.65/3.72/3.21, Expert wins 65 %; games ≈ 58–63 s (were 69–95 s).

## Not done / open
- No playtesting with real phones; all tuning constants (public consts at the top of each class) are first guesses.
- Glider-to-glider bumps are soft position pushes only (no lives lost).
- Sizzle with Easy bots at 36 players: rounds take 1.5–2 min; mixed rounds occasionally reach the 180 s cap.
- Trapdoor with 36 bots: 5–15 survive all six goes and tie for first (rounds ≈ 64–68 s); bots read a faster wheel less accurately.
