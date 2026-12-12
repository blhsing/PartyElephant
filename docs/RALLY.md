# Jingle Rally (叮噹飆車) - driving core

Kart step 1 of `KART_BROADCAST_PLAN.md`: the sim, the track format and the bots. Core only; there is no TV or phone code yet.
Minigame id `rally`, `ControlScheme.Drive`, 1 to 36 players, shared screen. It is **registered** (`MinigameRegistry.Create("rally")`
works) but **not** in `MinigameRegistry.Builtin`, so it is not in the menu until the later steps are ready.

## What exists

| file (`src/PartyElephant.Core/Minigames/Rally/`) | content |
|---|---|
| `RallyTrack.cs` | track records, JSON loader, validator (`docs/RALLY_TRACK.md`) |
| `RallyTrackModel.cs` | baked track: projection, off-track test, surfaces, ground height, grid slots, racing line, speed profile |
| `ToylandCircuit.cs` | the deterministic grey-box track, 8 sections, lap about 1057 m; verges everywhere (`Create(walled: true)` = the old walls, for tests) |
| `ToylandCircuitData.cs`, `Data/toyland_circuit.json` | the hand-authored Toyland Circuit (docs/TOYLAND_CIRCUIT.md) |
| `RallyCars.cs` | the six cars as stats 1..5 plus the tables that turn stats into physics numbers |
| `JingleRally.cs` | the sim (`SimBase`): physics, laps, positions, events, snapshot, phone view, feedback |
| `JingleRallyBots.cs` | `BotInput` for all four `BotSkill` levels |

Tests: `tests/PartyElephant.Tests/MinigameRallyTests.cs`, `RallyToylandCircuitTests.cs`, `RallyVergeTests.cs` (verge physics, corner-cut margin, respawn distance, bots); `RallyHarness.cs` is the opt-in bot race report.

Contract additions: `ControlScheme.Drive`, `Buttons.C` (item, 4) and `Buttons.D` (talent, 8), `Haptics.Boost/Drift/Bell`,
`GameSettings.RallyLaps` (2..5, default 3). The wire shapes are in `PROTOCOL.md` ("rally - RallyFrame").

## Controls (phone)

Tilt (or stick) steers, A accelerates, B brakes and reverses at a standstill, **A + B while steering = drift** (starts above 10 m/s,
direction = steering side). Releasing either button ends the drift and pays the boost. C and D are read as edges and call the virtual hooks
`OnItemPressed(i)` / `OnTalentPressed(i)` (empty in this step).

## Rules as built

- **Laps and progress.** Progress is a continuous distance `Tot` along the centreline, negative on the grid. A lap counts when `Tot` passes
  `(lapsDone + 1) * length` and every checkpoint has been passed. The finish time is interpolated to the millisecond.
- **Finish.** The first finisher starts a 30 s countdown (`RallyOptions.FinishCountdownSeconds`, event `lastCall`); the race ends when
  everyone has finished or quit, when it runs out, or at the 900 s cap. Results: finishers by time (equal millisecond = shared place), then
  the rest by distance covered, quitters last (`JingleRally.ResultKey`). Finished karts drive on by autopilot and become ghosts.
- **Practice** never finishes and never ends: laps count, falls respawn, nothing is scored or called (no overtakes, no finish, no ghost start).
- **Ghost.** Karts pass through each other for the first 5 s of a race (`GhostSeconds`) and for 1.5 s after a respawn.
- **No guard rails (verge).** Nothing at the side of the road is solid. Beyond the road edge the kart drives on a soft verge: grip x0.55, top speed x0.62 (the car's off-road stat gives back half of the loss), drag 0.6 per second, so a Dasher that leaves the road settles at about 12 m/s (road 26) and is never stopped. Cutting a corner over the verge loses time (measured 1.3 to 7.8 s per corner against the road line, `RallyVergeTests`). The verge ends `vergeLimit` metres (default 18) from the centreline: past that the ground ends, the kart falls and is carried back (below), no crash. Ravines and the open edge in Avalanche Pass are the only other drops. Kart against kart collisions stay. Progress is the projection onto the centreline, so a corner cut earns no extra distance, and a projection that jumps along the lap (a verge reaching another stretch of road) is ignored (`PostKart`); the validator forbids such tracks. The old `wall` and `shoulder` edges still exist for other tracks and tests.
- **Falls.** Off an open edge, past the end of a verge or into a ravine: 0.83 s of falling, then the elf carries the kart to the last respawn point (2.5 s in total).
  A kart that makes no progress for 12 s is rescued the same way (bots only).
- **Positions** follow `Tot`, finishers first (by time), quitters last. An overtake is reported only when the new place is held for 0.75 s
  (3 s cooldown per kart).

## Parameters (in `JingleRally.cs` and `RallyCars.cs`)

| parameter | value | effect |
|---|---|---|
| `Gravity` | 22 m/s² | arcade jumps; air time of the ski jump about 1.1 s |
| `TyreGrip` | 18 m/s² | lateral grip of a grip-1 car on road; lower = slower corners, longer laps |
| `BrakeDecel` | 24 m/s² | braking |
| `DriftTierSeconds` | 0.8 / 1.6 / 2.6 s | drift charge for tier 1 (blue), 2 (gold), 3 (red); scaled by the car's drift rate and by how hard you steer into the drift |
| `DriftBoostSeconds`, `DriftBoostStrength` | 0.55 / 1.0 / 1.6 s at 0.7 / 0.85 / 1.0 | boost by tier; strength 1 = +30 % top speed (`BoostTopFactor`) and `BoostAccel` 22 |
| `DriftMinSpeed` / `DriftEndSpeed` | 10 / 7 m/s | drift can start / ends below |
| `FallTicks` / `CarryTicks` / `RespawnGhostTicks` | 50 / 100 / 90 | fall and respawn timing |
| `BumpRestitution` | 0.35 | kart-kart bounce; the heavier car loses less speed (mass 0.7 to 1.6) |
| car tables | see `RallyCar.TopSpeed` etc. | top speed 22 to 30 m/s, acceleration 9.5 to 18.5, yaw rate 1.9 to 2.7, grip x0.84 to x1.18, mass, drift rate 0.6 to 2.2, share of the snow penalty ignored 0 to 1 |

Car stats are the table of plan 1.2 (Dasher 3/3/3/3/3/3, Gingersnap 3/5/4/1/3/2, Snowplow 2/2/2/5/2/5, Comet Sled 5/2/2/2/2/1 with weak ice grip,
Wind-Up 2/4/5/2/5/2, Big Stocking 3/3/2/4/3/4 with +15 % jump lift). People get the Dasher unless `RallyOptions.Cars` says otherwise; bots get a seeded car.

## Tuning

- **Lap time.** The target is 45 to 55 s for a normal player. An Expert bot lays down about 42 s, Normal 44 s, Easy 56 s (all on the Dasher).
  Raise or lower `TyreGrip` and the `TopSpeed` table first; the bots re-plan from the same numbers.
- **Car balance.** Per-car lap times (Expert bot): Comet Sled 38.5, Gingersnap 40.7, Dasher 41.6, Big Stocking 41.8, Wind-Up 42.8, Snowplow 44.2 s. The spread is 15 %,
  the plan wants about 3 %; balancing is a later step and means editing one row of a table in `RallyCars.cs`.
- **Jumps.** Ramp `pitch` and gap length are track data. Both jumps need roughly 20 m/s or more (Easy bots at 19 m/s fell short, which is why the floor exists); the bots never drop below
  `JumpFloor` (23.5 m/s or 97 % of the top speed) on the approach, whatever their skill.
- **Bots.** `BotSkill` changes the share of top speed (Easy 78-88 %, Normal 86-98 %, Hard 97 %, Expert 100 %), the grip share they dare to
  use in corners, steering noise, lapses of attention (Easy, Normal) and whether they drift (not Easy). They follow a smoothed racing line
  planned from the track model, brake for corners using a speed profile, reverse out when wedged, and get a mild catch-up (+-2 %) by place. They keep 2.6 m inside the road edge and never use the verge on purpose; a bot that ends up on it (a bump, a spin) looks closer ahead (about 11 m instead of 15 m at 26 m/s), steers back onto the line and is not slowed further by its own braking logic. Scenery (`dressing`) is never a collider and the bots do not know about it.
- **Tests.** `Thirty_six_karts_tick_in_well_under_a_millisecond_each_on_average` prints the measured tick time.

## Events for the director (`RallyFrame.ev`)

| kind | value | suggested significance for `EventFeed` |
|---|---|---|
| `lastCall` | - | high: the first kart is over the line, the countdown runs |
| `finish` | place | high for place 1 to 3, low after |
| `lastLap` | lap number | medium |
| `lap` | laps done | low, medium for the leader |
| `overtake` | the new place | medium, high for the lead and for places 1 to 3 |
| `crash` | impact m/s (at least 9) | medium, high at 14+ |
| `bump` | closing speed (at least 3.5); `p` = the lighter kart | low |
| `boost` | drift tier 1..3, 0 = pad or landing | low, medium at tier 3 |
| `jump`, `landHard` | air seconds, impact | low (high when it is the leader at the ski jump) |
| `fell`, `respawn` | - | high when the kart was in the top 3, medium otherwise |

`Broadcast/EventFeed.cs` and `TemplateLines.cs` are **not** edited in this step (they are being changed by the broadcast work). They need
these kinds wired in and the significance above is a suggestion.

## Hooks for items and talents (step 4 and later)

`ApplyBoost(playerId, seconds, strength)`, `ApplySpin(playerId, ...)`, the virtual `OnItemPressed` / `OnTalentPressed`, the public read-out
`GetKart(playerId)` (position, velocity, place, state), `Model` (the baked track: item boxes are in `Model.Data.ItemBoxes`), and the
`Buttons.C/D` edges. Items and talents themselves are not implemented.

## Deviations from the plan

- The lap is about 1057 m (plan 900); the Great Tree is a 180 degree spiral (not 270) rising 4 m with a 7 m star-jump drop; the circuit is a stadium shape.
- Banking is visual only.
- The brief said "do not confine the track with guardrails": all walls and shoulders are gone from the circuit (verge edges), the `crash` event no longer happens there. The phone view reports the verge as surface 2 (deepSnow).
- Grid order is an option (`RallyOptions.GridOrder`, pole first); the session does not yet pass the reverse overall ranking.
- `Session.CreateGame` sets `Laps = settings.RallyLaps` and `RandomVariant = true` (mirrored and night variants chosen from the seed).
- Auto-accelerate and touch-steer fallbacks belong to the phone and are not in the sim.
