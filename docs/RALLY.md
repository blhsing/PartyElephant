# Jingle Rally (叮噹飆車) - driving core

Kart step 1 of `KART_BROADCAST_PLAN.md`: the sim, the track format and the bots. Step 3 added the TV side (see "TV side" at the end); the phone side is still missing.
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

Contract additions: `ControlScheme.Drive`, `Buttons.C` (item slot 1, 4), `Buttons.D` (talent, 8) and `Buttons.E` (item slot 2, 16), `Haptics.Boost/Drift/Bell`,
`GameSettings.RallyLaps` (1..5, default 3; a 1-lap race has no "final lap" call, it starts on its last lap). The wire shapes are in `PROTOCOL.md` ("rally - RallyFrame").

## Controls (phone)

Tilt (or stick) steers, A accelerates, B brakes and reverses at a standstill, **A + B while steering = drift** (starts above 10 m/s,
direction = steering side). Releasing either button ends the drift and pays the boost. C, E and D are read as edges and call the virtual hooks
`OnItemPressed(i, 0)` (C, slot 1), `OnItemPressed(i, 1)` (E, slot 2) / `OnTalentPressed(i)` (the talent, see "Talents"). How the phone makes
these is in "Phone controls" below.

## Phone controls (both drive games: `web/play/js/drivepad.js`)

The user's control scheme, the same in Jingle Rally and Jingle Pop:

1. **Landscape on every phone, held either way.** No orientation lock: the screen's root is turned 0, 90, -90 or 180 degrees
   (`rallydrive.js UiPose`, `uiTransform`) so its top edge is the phone's upper long edge, from gravity: a portrait page (rotation
   lock, sign-in popup) is turned 90 one way or the other, a landscape page the browser turned the wrong way round is turned 180. The
   choice flips only after the phone is turned past 107 degrees for 250 ms, so steering never flips it; without sensors 90 / 0 as before.
   Sheets and the pause card follow (`html.rot90 / rot270 / rot180`). The "turn your phone sideways" card appears when the phone is held
   upright (wheel angle beyond 55 degrees; without sensors: a portrait page).
2. **Steering wheel.** The wheel angle is the angle of gravity in the plane of the landscape UI (device vector -> viewport by
   `screen.orientation.angle` -> UI by its CSS turn, `deviceToUi`); level is straight ahead, so there is no calibration tap and no
   re-centre button. `deviceorientation` (beta, gamma) is the source (one sign convention on every platform); the accelerometer is the
   fallback, its sign learnt from deviceorientation while both arrive (`GravitySource`). Dead zone 2 degrees, full lock 35 / 25 / 20
   degrees (Driving settings: sensitivity; 45 / 35 / 28 until 2026-12-16: at the original pace the kart answered a usual 15-20 degree tilt
   slowly, a Dasher at top speed took 1.6 s to turn 45 degrees on a 20 degree tilt, 1.2 s now; the sim's turn rate is unchanged). **Stable horizon:** the 3D views roll the camera by exactly the wheel angle (`rally3d.js`,
   `pop3d.js`; up to +-180 degrees), the 2D fallbacks turn their canvas by it about the screen centre (`rally2d.js`, `pop2d.js`), so a
   phone turned 20 degrees clockwise shows the scene turned 20 degrees counter-clockwise and the horizon stays level with the real one.
   Only the world view turns: the HUD, the kart tags' overlay positions and the touch areas stay put. The renderers size their canvas from
   the layout size (`clientWidth`), so a turned UI is not stretched.
3. **Gas and brake.** Hold the right half of the screen for gas (A), the left half for brake (B; at a standstill it keeps reversing), both
   while steering for the drift (A + B). Multi-touch through touch events: each finger counts on the area it went down on (`holdArea`), so
   gas can be held with one thumb while the other taps an item; mouse and pen use pointer events (desktop tests).
4. **Items.** Two item slots in the top-left corner (`makeItemCluster`; the right thumb holds the gas, so the tap targets are for the left
   thumb, December 2026): slot 1 sends C, slot 2 sends E (`Buttons.E` = 16); slot 2 sits at the edge, slot 1 next to it. A touch on a
   slot (or on the talent) is never gas or brake. The place, the lap and the settings gear sit top right; both sides keep clear of the safe
   area (a notch, the Android 3-button navigation bar) through `--ul` / `--ur` / `--ut`, the insets in the UI's own axes (`makeLandscape`). In Rally the slots show the held items (glyph, name, charges, the roulette
   spinning: `rallyitems.js slotLook`; see "Items on the phone" under "Phone side"). The **talent** (D) is a smaller button right of the slots (toward the middle), mode-agnostic (`talentDial`: the view's
   `tal` / `tc`): hidden (no gap) when there is no talent (a Pop gremlin or knocked-out kart), otherwise shown with the talent's icon and name;
   while it recharges it is dimmed, taps are ignored and its border fills clockwise from 12 o'clock like a dial; a full ring is ready.
5. **Removed:** the bottom ITEM / TALENT buttons, the calibration card and Re-centre button, the "Keep the horizon level" and
   "Touch steering" settings. **Kept:** the keyboard dev controls (arrows / WASD, Shift drift, Z slot 1, C slot 2, X talent),
   auto-accelerate (setting), the sensitivity setting, and the touch-steer fallback (slide the first gas thumb) only when the phone has no
   usable motion sensors (none, denied, or not yet allowed on iOS).
6. **Screen off and on** (`drivepad.js resumeWatch`; fixed December 2026: the kart "stuck, moving back and forth, shaking, with the gas
   pressed" after the phone's screen was turned off and on). When the page comes back (hidden then visible, shown from the back/forward
   cache, or a frame more than 1 s after the last), every hold is let go (fingers on the screen when it went off never send their touchend;
   a thumb still on the gas is held again on its next move) and the prediction starts over from the server's newest kart
   (`Predictor.resume`: the views that piled up in the socket come in a burst, the last one wins). The predictor also resumes by itself when
   a view arrives more than 1 s after the last frame (the backlog often comes before the page's visibilitychange; its last views passed the
   stale-view check and snapped the kart to an old place); a stalled tunnel keeps the frames running, so the stale check handles that. The connection no longer takes a ping
   sent before the page came back (or any round trip over 3 s) for the link's round trip (`connection.js _rttSample`): such a "round trip"
   was the freeze, seconds long, and the prediction ran its shadow kart that far behind the server's, so every view missed by metres (snap,
   replay, snap back). The predictor also caps the round trip it believes at 600 ms. The server drops a hidden phone's last input
   (`Session.SetVisible`): online play does not pause for a hidden page, and the kart no longer drives on with the gas the screen went off
   with. Tests: `web/test/drive-resume-test.mjs`.

## Rules as built

- **Laps and progress.** Progress is a continuous distance `Tot` along the centreline, negative on the grid. A lap counts when `Tot` passes
  `(lapsDone + 1) * length` and every checkpoint has been passed. The finish time is interpolated to the millisecond.
- **Finish.** The first finisher starts a 30 s countdown (`RallyOptions.FinishCountdownSeconds`, event `lastCall`); the race ends when
  everyone has finished or quit, when it runs out, or at the 900 s cap. Once every kart but one (of two or more) is over the line, the
  last one gets 10 s (`LastKartSeconds`, event `lastKart`; the countdown is cut, never lengthened) and is then placed by its distance. Results: finishers by time (equal millisecond = shared place), then
  the rest by distance covered, quitters last (`JingleRally.ResultKey`). Finished karts drive on by autopilot and become ghosts.
- **Practice** never finishes and never ends: laps count, falls respawn, nothing is scored or called (no overtakes, no finish, no ghost start).
- **Ghost.** Karts pass through each other for the first 5 s of a race (`GhostSeconds`) and for 1.5 s after a respawn.
- **No guard rails (verge).** No rail at the side of the road; the trees, posts and props standing on the verge are solid ("Solid props and arms" below). Beyond the road edge the kart drives on a soft verge: grip x0.55, top speed x0.62 (the car's off-road stat gives back half of the loss), drag 0.6 per second, so a Dasher that leaves the road settles at about 12 m/s (road 26) and is never stopped. Cutting a corner over the verge loses time (measured 1.3 to 7.8 s per corner against the road line, `RallyVergeTests`). The verge ends `vergeLimit` metres (default 18) from the centreline. Beyond it the drivable ground goes on as **land** (`RallyLand`, on the main loop and the shortcuts, both sides, insides of bends too): to about 20 m beside the road edge. Past a frozen shore's verge it is ice (not on the inside of a bend, where full speed over ice would beat the road). Where something is in the way (another road's ground, the middle between two stretches, a bend's centre, a tunnel, a landmark) the land narrows gradually and ends at a **snow bank**, drawn on TV and phone and solid (`WallLimits`): it leads the kart along itself (`LeadAlong`; the rock beside a tunnel's mouth leads it to the road). At a shortcut's mouth the other road's ground takes over. The renderers draw the strip, the bank and the terrain's cornice to the same edge (`GroundLimitAt`), and the ravine under a gap is as wide as the ground beside it. Past the verge and its land the kart is **out of bounds**: the elf picks it up where it is and carries it back at once (event `fell` with V = 1, no fall through the snow first), no crash. The user: "going off the track is like falling off the cliff when there's clearly land" (`RallyLandTests`). Ravines and the open edge in Avalanche Pass are the only other drops. Kart against kart collisions stay (rigid bodies, below). Progress is the projection onto the centreline, so a corner cut earns no extra distance, and a projection that jumps along the lap (a verge reaching another stretch of road) is ignored (`PostKart`); the validator forbids such tracks. The old `wall` and `shoulder` edges still exist for other tracks and tests.
- **Falls.** Off an open edge or into a ravine (out of bounds past a verge is no fall, above): 0.83 s of falling, then the elf carries the kart to the last respawn point (2.5 s in total). A kart that hits the far wall of a gap below its lip drops down the wall (it never slides on under the road beyond: `UnderARoad`), and the elf holds the kart level during the carry. The phone shows the server's fall dropping on between views (a frozen relay never leaves it hanging at the lip), and a fall the phone predicted but the server never had is dropped once the server's views from after it say the kart is still racing (`Predictor`, web/test/rally-fall-test.mjs; `RallyGapFallTests` drives into every gap and off every open edge of both tracks).
  A kart that makes no progress for 12 s is rescued the same way (bots only).
- **Positions** follow `Tot`, finishers first (by time), quitters last. An overtake is reported only when the new place is held for 0.75 s
  (3 s cooldown per kart).

## Kart contact and kart bodies (shared with Jingle Pop)

- **Contact** (`Common/KartContact.cs`, phone `web/play/js/kartbody.js`): each kart is a rounded box of its car's footprint (corner radius 0.3 m) with mass and yaw inertia. Pairs from a broad-phase grid (3.1 m cells) and a height check (1.5 m), then 6 sequential impulse passes (restitution 0.38 above 1 m/s, Coulomb friction 0.45, spin from off-centre hits) and 8 position passes: no overlap (36-kart grid start 0.3 cm, race 1.5 cm; before: up to 1.1 m), momentum kept (the heavier or faster kart shoves further), no damage. Ghosts pass through; the wall re-clamp runs after a push; a hit above 8 m/s ends a drift; `bump` above 3.5 m/s. Below `SpinMinClosing` 2.5 m/s a contact gives no spin (resting pushes in a pack). A light kart hit hard by a heavier one can ride up (`RideUpSpeed` 18 m/s).
- **Bodies** (`Common/KartBody.cs`): four wheels sample the ground, a spring-damper suspension follows them with a little lean; a mount taken at an angle climbs one wheel at a time. A sideways shove, a fast step lip or a bad landing lifts two wheels; past the tip angle (57 to 59 degrees) the kart rolls over and tumbles as a rigid box, then rights itself (`flip`, `righting`, `upright`; `Tb` 1 while tumbling: the phone leaves it to the server). Cornering alone cannot roll a car; a nose-to-tail tap never does; a T-bone by a heavier car rolls a light one. Wire: `Pt` / `Rl` (pitch, roll), own kart also `Pv`, `Rv`, `Yk`; the TV poses the karts Ry(-H) Rx(Pt) Rz(-Rl). A switch to another road piece is not a lip (`GroundChanged`). Bots over 100 s: 0 flips in 12- and 36-kart races (21 and 175 bumps).

## Kart fit (tyres on the road, drivers in the seat; Rally and Pop, TV and phone)

- **Tyres.** The car glbs are right: every tyre's lowest point is the kart's origin (all 12 near and LOD files). The pose was not: the TV turns the
  whole car about its origin by the sim's pitch and roll (which include the suspension's lean: nose up under throttle, body rolled out of a corner)
  through a tilt spring, then the body bounce, and the wheels went with it; so did a wheel "bob" of up to 1.4 cm. At 0.05 rad of squat the Wind-Up's
  rear tyre was 3.7 cm under the road; replays posed no roll at all, the phone's own kart had a fake roll of 0.12 rad. Now every wheel is moved up or
  down like a suspension (`KartFit.WheelLift`, phone `kartfx.js` `wheelLift`; travel 0.75 m): the drawn ground is sampled under each hub
  (`RallyView.DrawnGround`: the sim's ground on the kart's own road piece, plus the 3.5 cm a shortcut road and the -2 cm a verge are drawn at; Pop:
  `PopView.DrawnGround`), its normal fitted through the four (`KartFit.GroundNormal`), and the tyre, a cylinder of its radius reaching
  `KartFit.SideReach` from the hub along the axle, is put on it. Only for grounded karts (states 0, 1, 5) within 90 m of the camera (phone 40 m);
  airborne wheels hang at their modelled place. Replays carry the roll (`HlKartState.Rl`).
- **Drivers.** The players' chibi avatars are about 1 m tall (hips 0.26, chest 0.40, neck 0.50, a big head to 1.0). They sat at scale 0.5 with the
  feet under the seat, the head top about 0.72 m up, i.e. under the 0.68 to 0.79 m cockpit rims: invisible. Now scale `KartFit.DriverScale` 1.0
  (phone `DRIVER_SCALE`) with the feet at `KartFit.DriverFeet(car)` = rim + 0.05 - 0.45 (shoulders 5 cm above the rim; feet 0.32, 0.28, 0.38,
  0.33, 0.34, 0.39 m for Dasher, Gingersnap, Snowplow, Comet Sled, Wind-Up, Big Stocking): head and shoulders stand clear, the legs stay in the cab.
  Same in Pop (`PopKartRig`) and on the phone (`models3d.js` `DRIVER_RIM`, `driverFeet`).
- **Santa's belt ramp.** `wk_santa_belt_ramp.glb` was modelled on the first layout of Santa's Workshop Run (`wkkit_santa.road`, a 4 m to 19.45 m
  profile); the landmark has moved and turned since, so the deck stood up to 2.3 m above the ramp the karts drive on and 3.6 m below the run-up:
  karts were drawn buried in it. `SantaBeltDrape` re-heights each vertex at load onto the sim's ground (both directions of the track); the
  Blender script got rings every metre up the incline (every half metre at its foot), more seams across the worn centre and flush inlays (the
  buckle castings, crossbar and tongues stood up to 28 cm on the drive line). The belt ramp, the chimney and the sack tunnel are now re-laid in
  Blender on the current road (`assets-src/rally/santa_road_local.json`, checked by `fitcheck_santa.py`): the welted edge stays off the road and
  the walls stand clear of its edges. On the mirrored track the Santa pieces are drawn mirrored (`RallyMirrorMesh`: x negated, winding and
  tangents flipped; the arm's pivot too), so they fit the mirrored road the same way.
- **Checks.** `GameKartGroundContactTests`: tyre bottoms on the origin (12 files); 3240 poses per car (slopes, banks, lean, bounce at its limits,
  steering, spin) never under the ground, at most 2.5 cm over it at the limits; a driver seat check per car (rim measured from the glb against the
  table, 72 LOD avatars: head top 0.4 m over the rim, shoulders over it, nothing wider than the bodywork below it); the road over every ramp is the
  sim's ground (both tracks, mirrored); the belt deck within 5.5 cm over the sim's ground (relief and inlays) and never under it.
  `web/test/kart-fit-test.mjs`: the phone's tables match `KartFit.cs`, `wheelLift` and `groundNormal` on sloped, banked ground.
- **Overlapping decks.** Where a shortcut runs beside the main road at the same level for its first spans (Santa's Silver Veil), a kart on
  the verge of its road that is over the other road's deck, within a step above it, switches to that road (`OntoHigherPiece`, phone
  `_ontoHigherPiece`) instead of driving under it. In a shortcut's entry mouth a kart still heading along the shortcut stays on it until it
  leaves its road, and a bot that slid into a shortcut it did not choose takes it once it is nearer its line than the main road's
  (`RallyOverlapGroundTests`).
- **Shots.** `--rally-car-shots=DIR` (with `--autoplay-humans=0`: no split screen) saves a chase, road-level side and three-quarter front view
  of each car look in a race, then side and chase views of a kart on each jump ramp; `--kart-fit-old` draws the old fit for before/after shots.

## Parameters (in `JingleRally.cs` and `RallyCars.cs`)

| parameter | value | effect |
|---|---|---|
| `Gravity` | 22 m/s² | arcade jumps; air time of the ski jump about 1.1 s |
| `TyreGrip` | 18 m/s² | lateral grip of a grip-1 car on road; lower = slower corners, longer laps |
| `TurnGrip` | 1.3 | the tyres hold this much more in a steered turn (as fast as the nose can turn), so a full-lock corner on ordinary ground does not slide and ends when the wheel is straight; fades out below surface grip 0.55 (ice stays slippery), not while spinning out. `CornerScrub` keeps the speed a hard corner costs. Same in Jingle Pop. |
| `TrunkTurnStep`, `TrunkTurnSpeed`, `PinTicks` | 0.03 rad, 4 m/s, 30 | a kart pressed against a trunk on the gas (slower than 4 m/s) turns its nose around it, to the side it is steered to, or toward the road where the tree stands at the snow bank; walls and tunnel rock lead a slow kart along themselves the same way. Without it a kart that met a tree square on stood there until it was reversed. |
| `BrakeDecel` | 24 m/s² | braking |
| `DriftTierSeconds` | 0.8 / 1.6 / 2.6 s | drift charge for tier 1 (blue), 2 (gold), 3 (red); scaled by the car's drift rate and by how hard you steer into the drift |
| `DriftBoostSeconds`, `DriftBoostStrength` | 0.55 / 1.0 / 1.6 s at 0.7 / 0.85 / 1.0 | boost by tier; strength 1 = +30 % top speed (`BoostTopFactor`) and `BoostAccel` 22 |
| `DriftMinSpeed` / `DriftEndSpeed` | 10 / 7 m/s | drift can start / ends below |
| `FallTicks` / `CarryTicks` / `RespawnGhostTicks` | 50 / 100 / 90 | fall and respawn timing |
| `KartContact.Restitution` | 0.38 | kart-kart bounce (rigid bodies); the heavier car loses less speed (mass 0.7 to 1.6) |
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
| `win` | celebration seconds; `p` = the winner | high: the race is decided (countdown out or everyone home), every kart cruises its victory lap on autopilot, results follow after `RallyOptions.CelebrateSeconds` (default 6; frames carry `W`, `Cel`, the phone view `w`, `cel`) |
| `lastLap` | lap number | medium |
| `lap` | laps done | low, medium for the leader |
| `lightsOn` | the leader's lap; `p` = leader | medium (0.6): sunset run only, once, the lamps come on (host line `rally.lightsOn`) |
| `overtake` | the new place | medium, high for the lead and for places 1 to 3 |
| `crash` | impact m/s (at least 9) | medium, high at 14+ |
| `bump` | closing speed (at least 3.5); `p` = the lighter kart | low |
| `boost` | drift tier 1..3, 0 = pad or landing | low, medium at tier 3 |
| `jump`, `landHard` | air seconds, impact | low (high when it is the leader at the ski jump) |
| `fell`, `respawn` | - | high when the kart was in the top 3, medium otherwise |
| `strip` | 1 boost strip, 2 slow strip | low (0.1) |
| `critter` | element kind; `p` = the nearest kart coming | low (0.3): a critter's telegraph starts (herd gathers, snowman winds up, elf aims, drums roll) |
| `hazard` | element kind | medium (0.45): a critter hit the kart (spin) or the yeti's snow caught it (slow) |
| `dodge` | element kind | low (0.3): the kart passed a critter within a hair at speed |
| `roar` | element kind; `p` = the nearest kart coming | medium (0.5): the yeti roars, the snow slides (TV: a small shake) |
| `talent` | talent index (`KartTalents.Ids`); `p` = the user | judged by `PlayJudge` (a talent followed by a pass is a good play) |
| `switch` | -; `p` = the user, `q` = the kart it swapped with | medium (0.55, host line `rally.switch`) |
| `tow` | -; `p` = the tower, `q` = the hooked kart | medium (0.4, `rally.tow`) |
| `slingshot` | -; `p` = the tower on release | not called |
| `shove` | closing speed; `p` = the kart shoved, `q` = the Sugar Rush kart | 0.3 (`rally.shove`) |
| `hugBump` | -; `p`, `q` = two karts of one Group Hug that met | not called |
| `prop` | closing speed (4 m/s or more); `p` = the kart that shoved a loose prop | not called (the TV's knock) |

`Broadcast/EventFeed.cs` scores these kinds; host lines are `rally.*` in `TemplateLines.cs`.

## Talents (`JingleRally.Talents.cs`, shared definitions in `Minigames/Common/KartTalents.cs`)

Every kart has one of Jingle Pop's six talents (the same ids, `KartTalents.Ids`; picked before practice, see "Kart pick"; without a pick a
seeded one). Button D uses it; it then recharges for **40 s** (`KartTalents.CooldownSeconds`, as in Pop). Only a racing kart on its wheels
can use it; a press while it rolls over, falls or is carried back is kept for 1 s (`TalentQueueTicks`) and used once it can. A charged talent
**always fires**: the Tow Hook and the Switcheroo with nobody in range ahead (the leader, the next kart too far) dash the kart forward instead
(a user pressed 大風吹 as the leader and nothing happened: the sim refused it and the button stayed full). `RallyOptions.NoTalents`
turns them off (the driving-quality tests use it: the talents knock karts about on purpose).

| Talent | Rally effect |
|---|---|
| Sugar Rush | A 1.6 s turbo (`Boost`, strength 1). Any kart it drives into (at 2 m/s or more into it) is **shoved** 7 m/s along the hit and wobbles for a moment; event `shove`. |
| Group Hug | Every rival within 14 m (same level, not ghosts) steers for 2 s toward the **nearest other** kart of the same hug; the user is never a target. A rival alone in the hug wobbles instead. Two hugged karts that meet bump apart (3 m/s each way, a short wobble; event `hugBump`). The pull takes 60 % of the wheel (`HugPull`) and lets go within 2.5 m of a road edge or when the kart would reach it within a second (`HugEdgeMargin`, `HugLookAhead`), so it never steers anyone off a bridge. |
| Ice Rink | Drops an ice patch 5 m behind the kart (radius 4.5 m, 8 s). Other karts on it keep a quarter of their grip (`RinkGrip`); its owner is unaffected. Wire: `ri` in the frame and the phone view. |
| Tow Hook | Hooks the kart directly ahead (smallest lead on the road, at most **60 m**; event `tow`). For 1.2 s that kart is held to **75 %** of its speed (on the ground only, and never below the speed that clears a jump it is running up to) while the tower is pulled forward along its own heading. On release (time out, or the tower draws level) the tower gets a **slingshot** boost (0.8 s; event `slingshot`). TV: a tether between the two karts. With nobody to hook (none ahead within 60 m, or it is already hooked) the slingshot comes at once. |
| Soot Cloud | Every rival within 12 m is covered in soot for 3 s: the TV shows the cloud, the phone darkens the view (`so` in the own-kart view, bit 8 of `fx`). |
| Switcheroo | Swaps places with the kart **directly ahead, within 30 m** of road (position, heading, motion, road piece and race progress; nothing else). Event `switch`. With nobody there (the leader, or the next kart further than 30 m) a 1 s dash forward instead (`SwitchDashSeconds`, strength 0.9). |

Bots (not Easy) use the talent by a simple rule: Sugar Rush on a straight, Group Hug and Soot Cloud with two or more rivals close, Ice Rink
with a kart 2-16 m behind, Tow Hook and Switcheroo when a kart ahead is in range (and not right alongside). Read-outs for tests and tools:
`TalentInfo(playerId)`, `Rinks`, `DebugSetTalent`, `DebugTalentCooldown`, `DebugUseTalent`, `DebugFall`. Tests: `MinigameRallyTalentTests`.

Wire (`PROTOCOL.md`): every frame kart has `pa` (paint), `tal` (talent index), `tc` (recharge seconds left), `fx` (status bits:
4 hugged, 8 sooty, 16 towing, 128 Sugar Rush ram, 4096 held by a Tow Hook) and `tw` (the towed kart while towing); the frame and the phone view
carry `ri` (ice rinks); the phone's own kart has `tal`, `tc`, `lv` (hug seconds left), `so` (soot seconds left) and `fx`, the near karts `fx`.

## Kart pick (Rally and Pop)

Before the practice of a kart game the session runs the phase **`pick`** (`Session.Pick.cs`): every participant chooses a kart colour (one
of the 36 player colours, unique in the round; taken ones are shown as unavailable) and a talent on the phone (`web/play/js/pickscreen.js`),
and taps Ready; the TV shows everyone's colour, talent and ready state (`game/src/Screens/PickScreen.cs`). Everyone holds a free colour and a
talent from the start (the last pick, else the own slot colour and a seeded talent), so nobody blocks: practice starts when everyone is
ready, after `SessionOptions.PickSeconds` (40 s), or on the host's force start. Bots are ready after `BotReadySeconds`; the demo (all bots)
skips the phase. The picks go into `RallyOptions.Talents` / `Paints` (and `PopOptions.Talents` / `Paints`) and are kept for the next round.
Tests: `SessionPickTests`.

## Hooks for items and talents

`ApplyBoost(playerId, seconds, strength)`, `ApplySpin(playerId, ...)`, the virtual `OnItemPressed` / `OnTalentPressed`, the public read-out
`GetKart(playerId)` (position, velocity, place, state), `Model` (the baked track: item boxes are in `Model.Data.ItemBoxes`), and the
`Buttons.C/D/E` edges. Items: below (C slot 1, E slot 2); talents (D): `JingleRally.Talents.cs` and `KartTalents.cs`.

## Items

Code: `Core/Minigames/Rally/JingleRally.Items.cs` (`RallyItems` table, boxes, use, projectiles, hits, wire) and
`JingleRallyBots.Items.cs` (bots' item use, wrapped around `BotDrive`). On by default; `RallyOptions.Items = false` leaves them out
(old physics tests). Deterministic: no RNG, every draw is `Trait(kart, sequence)`; fixed 60 Hz.

- **Boxes**: every `itemBoxes` entry of every piece (main loop first, then each route piece: the order of `RallyFrame.Ib`). Taken only
  when the kart's body touches it (`KartTouch.Footprint` within `BoxTouchRadius` 0.5 m), and gives an item when a slot is free (event
  `item`, p kart, v item); back after 1 s. Santa's Workshop Run has rows of four to six across the road (docs/SANTA_WORKSHOP_RUN.md). The slot spins a 1-s roulette (`RouletteTicks` 60)
  before the item can be used. C uses slot 1, E slot 2; slot 2 moves up when slot 1 empties. Triple Cocoa and the Snowball Trio have 3 charges.
- **Odds** by place (`RallyItems.Odds`, columns front / second / third / back quarter of the racing field; weights):

| Item | Front | 2nd | 3rd | Back | Effect |
|---|---|---|---|---|---|
| snowball | 16 | 14 | 9 | 5 | thrown at v+32 m/s, 1.8 s, mild homing; spin 0.9 s, keeps 70 % speed |
| curlingStone | 8 | 10 | 8 | 5 | slides 5 s, bounces off the road edges up to 6 times; spin 1.0 s, 65 % |
| snowballTrio | 6 | 8 | 7 | 4 | 3 snowballs orbit (each blocks a hit), thrown one by one |
| robin | 0 | 7 | 10 | 10 | homes on the kart one place ahead (within 200 m); with none in reach (the leader's, or a rival far ahead) it still flies, along the road, and homes on the first rival it sees within 45 m; spin 1.1 s, 60 % |
| snowOwl | 0 | 0 | 2 | 4 | never to places 1 to 4 or fields under 5; flies the main loop at 62 m/s knocking karts in its path, dives on the leader (spin 1.6 s, 40 %, launched); event `owlDive`. Thrown by the leader itself, it dives back on the best placed rival |
| candyCane | 6 | 8 | 8 | 6 | boomerang: out 0.8 s, back to the owner, hits up to 3 karts; event `catch` |
| cocoaTurbo | 10 | 12 | 10 | 8 | boost 1.6 s |
| tripleCocoa | 0 | 5 | 10 | 12 | 3 boosts of 1.0 s |
| eggnogSlick | 16 | 10 | 5 | 2 | dropped 3 m behind, r 2.3 m, up to 3 hits; spin 0.9 s, 80 % |
| prankPresent | 12 | 8 | 4 | 2 | decoy box dropped behind; spin 1.0 s, 60 %, launched 3.5 |
| jackInBox | 10 | 7 | 4 | 2 | spring trap dropped behind; launched 10 |
| puddingSplat | 0 | 4 | 7 | 7 | splats every kart ahead within 300 m for 4 s (phone overlay; bots wobble); event `splat` |
| blizzard | 0 | 0 | 3 | 5 | every other kart frosted 1.8 s (sticky) and a short dizzy spin; event `frost` |
| shootingStar | 0 | 0 | 4 | 11 | 5 s autopilot on the racing line, invincible, shoves karts aside |
| goldenBell | 0 | 0 | 4 | 8 | 6 s invincible with a boost, shoves karts aside |
| giftSwap | 0 | 0 | 2 | 3 | swaps places with a kart 1 to 3 places ahead within 90 m; event `swap`. With none in reach (the leader, the next karts too far) a 1 s dash forward instead |
| mistletoe | 0 | 4 | 8 | 8 | tows toward the kart one place ahead for up to 2.4 s, then a slingshot boost; event `slingshot`. With nobody within 90 m ahead (or already alongside) the slingshot comes at once |
| baubleShield | 14 | 8 | 3 | 2 | blocks one hit for 12 s; event `block` |

  The robin, swap and mistletoe never go to the leader; one held from an earlier place is still used, never kept in the slot. Measured share (8 karts): defence 59 % for 1st, 12 % for last; catch-up 0 % for 1st, 65 % for last.
- **Hits**: spin and speed loss as above, then 1.25 s of item immunity (`InvulnTicks` 75 after the spin) and a short dizzy phase in which
  the kart is kept on the road and its heading eased back down the road. A kart in the air or within 110 m before a jump is only slowed
  (keeps 96 %, no spin, no launch), and the frost thaws within 220 m of a jump, so items never knock anyone into a ravine.
- **Events**: `itemUse` (p user, q target or null, v item, r range m) and `itemHit` (p victim, q attacker, v item, r range m), plus
  `item`, `owlDive`, `swap`, `block`, `frost`, `splat`, `catch`, `slingshot`. `FrameEvent.R` is new (omitted when null).
- **Wire**: `RallyFrame.ib` (down boxes, 30-bit words), `pj` (projectiles and traps `{ty, o, x, y, z, h, a, tg?}`), per kart `ix`
  (item bits, apart from the talent bits in `fx`: 1 shield, 2 bell, 4 star, 8 frost, 16 splat, 32 tow, 64 immune, 128 dizzy, 1024 launched, 2048 item boost, orbit count in bits
  8 and 9), `it` (slot-1 item), `tg` (tow target). Phone `me.it` = [item, charges, roulette ticks] x 2, `ix`, `sx` (splat s), `wn`
  (warning: 1 robin, 2 owl, 4 star or bell near), `tg`; `near[].ix/tg`; `pj` within 90 m; `ib`.
- **Boxes on the phone** (`rallyboxes.js BoxPredict`, December 2026; "gift boxes don't disappear after my kart touches them" online):
  the server's `ib` comes a round trip after the shown kart drove through a box, and the online link stalls for up to ~0.9 s now and then,
  while a taken box is back after 1 s, so the box often stayed in place. The phone takes a box the moment the shown kart touches it (the
  sim's footprint test) and keeps it gone until the server has shown it down and then up again; a take the server never confirms comes back
  after 1.6 s. Test: `web/test/online-boxes-test.mjs` (the real online service, 75 ms round trip and stalls).
- **Bots** use an item after a patience of (9 + 5 trait) s times their reaction (Easy 2.2, Normal 1.3, Hard and Expert 0.9) or earlier when
  it fits: throws with a target in range, boosts on a straight, traps with a rival close behind (never before a jump), the shield when
  something is incoming. 8 bots in 90 s: about 58 pickups, 57 uses, 38 hits. A bot with a free slot lines up for the next row of boxes
  (`BoxAimPlan`, `BoxNudge`): within 45 m it bends its planned line (lane, pass and strips included) through the box nearest it that will be
  back when it arrives, avoiding boxes in a slow patch or out by the edge, and eases back after the row.
- **Broadcast**: `EventFeed` scores `itemHit` (owl 0.75, swap 0.55, jack/prank/star/bell 0.45, else 0.35), `itemUse` (big items 0.4),
  `owlDive`, `swap`, `block`; host lines in `TemplateLines` (`rally.itemHit`, `rally.itemUse`, `rally.owlDive`, `rally.swap`, `rally.block`).
  `PlayJudge` judges Rally item plays from `itemHit` (a hit on the leader, from 25 m or more, or on two karts at once), saves (`block` just
  after a shield) and wasted throws; `PlayNames` has the Rally names.
- **TV**: `RallyItemsLayer` (projectiles and traps), `RallyKartFx` (auras, shield, star, bell, frost, tow line), `RallyItemArt`,
  `RallyView.Items.cs`, highlight and sound mapping in `Logic/RallyItemMap.cs` (tests `GameRallyItemTvTests`); dev shots
  `--rally-itemshots=DIR`, `--rally-itemfollow=DIR`.
- Tests: `RallyItemsTests` (every item, odds, bots, determinism, wire size, races with items finish without long stalls).

## Deviations from the plan

- The lap is about 1057 m (plan 900); the Great Tree is a 180 degree spiral (not 270) rising 4 m with a 7 m star-jump drop; the circuit is a stadium shape.
- Banking is visual only.
- Grid order is an option (`RallyOptions.GridOrder`, pole first). `Session.CreateGame` passes the reverse of the overall ranking (last place on pole; the first race keeps the seeded order); test `RallySessionWiringTests`.
- The brief said "do not confine the track with guardrails": all walls and shoulders are gone from the circuit (verge edges), the `crash` event no longer happens there. The phone view reports the verge as surface 2 (deepSnow).
- `Session.CreateGame` sets `Laps = settings.RallyLaps` and `RandomVariant = true` (mirrored 50/50 from the seed) and `TimeOfDay = settings.RallyTimeOfDay` (Random = day, sunset run or night with equal odds from the seed; see "Time of day").
- Auto-accelerate and the touch-steer fallback (phones without motion sensors) belong to the phone and are not in the sim.

## Phone side (Jingle Rally drive screen)

Files: `web/play/js/rallyscreen.js` (screen, HUD), `drivepad.js` (the controls both drive screens share, see "Phone controls"), `rallydrive.js` (steering, landscape pose, buttons, `view` parsing, predictor),
`rallykart.js` + `rallytrack.js` (JS port of the kart sim and track queries), `rally3d.js` (WebGL chase camera on the
shared `gl3d.js`, extracted from `sizzle3d.js`), `rally2d.js` (2D top-down fallback, diag line `rally.view2d`).

Track geometry: the `view` message carries only a track id, so the phone loads `data/rally/<id>.json` (a static file,
mirrored on the phone when `mir` is set). Regenerate it and the parity vectors with
`cd tools/rally-phone && dotnet run -- ../..` after any track change.

There is no minimap on the phone drive screen (decision): the HUD is place, lap, speed/boost meter, drift sparks, wrong-way
and respawn messages, the two item slots top left and the talent button (the kart's talent from the view's `tal` / `tc`); the other racers show only as the nearest 12 in the 3D view (kart tags with
slot colour, shape and number). The TV broadcast keeps its minimap.

Items on the phone: `rallyitems.js` (no DOM: item ids and i18n keys `rally.items.<id>`, slot glyphs and colours, the wire `me.it` / `fx` /
`sx` / `wn` and `pj`, `slotLook`, `itemEvents`, the Mistletoe's tow target, the pudding splat painter; tests `web/test/rallyitems-test.mjs`),
`rallyitems3d.js` (the items in play and the kart effects in the 3D view, hooked into `rally3d.js` with a few lines; Pop's item meshes
are shared through `itemgeo.js`), dots in `rally2d.js`. The slots show the held item, its charges (×3) and the roulette (glyphs cycling,
slowing toward the end); haptics and flashes come from what changed between two views (used: `itemUse`; hit: `hit` and a small
camera shake; pudding, frost, the robin / owl warning, own Star / Bell). While spun out, launched or on the Shooting Star's autopilot
(`fx` bits 128, 1024, 4) the phone shows the server's kart instead of predicting it (`ap` in `parseView`). The pudding is drawn over the
overlay canvas while `me.sx` > 0 and fades out in its last second. The robin / owl warning (`wn` 1 / 2) is a red pill and a pulsing red
screen edge; `wn` 4 (a Star / Bell kart near) an orange pill. The phone view has no tow target id: the tow line goes to the nearest kart
ahead within 90 m (the sim's target is the kart one place ahead). Screenshots: `node web/test/rally-items-shots.mjs`.

Try it (desktop browser, real sim, bots):
`dotnet run --project src/PartyElephant.Server -- --dev --no-network --fresh --data <dir> --dev-port 47811 --display-port 47810 --web web/play`,
open `http://localhost:47811/?room=DEV&hud`, join, then
`node web/test/drive-host.mjs 47810 newgame rally bots35 start force` (portable Node in `.local/tools`). Keys: arrows or WASD
steer/gas/brake, Shift drift, Z item slot 1, C item slot 2, X talent. `?no3d` forces the 2D fallback. Tests: `node web/test/rally-test.mjs`.

Prediction (choice): the phone runs the JS kart sim on its own inputs at 60 Hz, plus a shadow kart fed the same inputs
delayed by the up-trip. Each server sample is compared with the shadow state at its own time (tick alignment search,
jitter excess from a min-arrival stream clock) and only the real difference is blended in (alpha 0.3); a miss over 4 m
snaps. After each sample the shadow is replayed forward by the up-trip inputs and the shown kart is pulled 40 % toward
that when it is more than 0.35 m away (without this a kart that scraped something the server's did not drifted 40 m and
more in a 36-kart pack). Three snaps inside 1.5 s (pinned in a pile) switch the phone to following the server until the
kart moves freely again.

Kart-to-kart bumps are predicted: the shadow (and the replay) collide with the rivals of the `near` list, interpolated
at the server tick they belong to (extrapolated with the last measured velocity beyond the newest sample), with the sim's
own response (RallyCar mass, restitution 0.35, drift ends above 8 m/s closing) and the ghost flag (`gh`, no contact). Only
impacts closing faster than 8 m/s are predicted (slower contacts are resting contact against estimated positions and
made it worse); the shown kart itself has no rivals, it follows the shadow replay. `?nobump` turns it off. Rivals show
their real car (`car` in `near`).

Verge (no walls): the JS port has the verge surface (grip 0.55, speed cap 0.62, drag 0.6/s, the car's off-road stat gives
back half), the track's `vergeMaxDistance` and per-section `vergeLimit` / `vergeGround`, ground ends at the limit (the
kart falls and the server carries it back: the port stops at the fall, same tick as the sim +-1). Wall handling is
`TrackModel.wallLimits` (the verge side is unbounded) and the renderer draws a ground strip to the limit with a drop at
the end (colour by `vergeGround`); a wall edge still draws the candy wall.

Measured: JS vs C# sim 0.007 to 0.15 m per scripted scenario (chaotic: ice drift 1.7 m, open edge fall 1.2 m); verge
scenarios (enter, graze, drift, fall at the limit) 0.01 to 0.03 m, fall tick equal to the sim's within 1; kart-to-kart duels
(rear-end, offset rear-end, two side swipes, brake into a kart) mean 0.007 to 0.2 m with bump prediction against 0.005 to
10 m without it. Shown kart vs server truth with simulated latency (slalom, drift, jump): mean 0.18 to 0.34 m, direct and
relay. In a 36-kart pack (35 sim bots, `node web/test/pileup.mjs`, drives made by `tools/rally-phone -- . --pileup 2400
<up> 1 [ram]`) shown vs truth, bump prediction off then on: racing direct mean 0.28 then 0.26 m (p95 0.41 then 0.35),
racing relay 0.46 then 0.65 (p95 0.98 then 1.07), ramming into the pack direct 0.64 then 0.63, ramming relay 1.18 then
0.84 m (p95 1.77 then 1.35); 0 snaps in all of them. Honest summary: the win is for real hits (duels, ramming over a
relay); in gentle packs it is within noise.

Port status (Santa's Workshop Run and Toyland Circuit): the JS sim now has road pieces with master-S progress, height-aware projection, slopes, banks, tricks, ceilings (roof clamp), the element functions (`rallyelements.js`: pads, rings, conveyor, disc, moving platform, trapdoor, drawbridge, blades, arms, cannon, icicle) and the mud, slush, oil and jelly surfaces. Elements run on the server clock: the predictor keeps `clockOff` (server tick minus local tick) and shows elements at `elementClock()`. `tools/rally-phone` writes one `web/play/data/rally/<id>.json` per track (the server's id `santa_workshop_run` maps to `santa-workshop-run`) and `web/test/rally-vectors.json` (suites `santa-workshop-run`, `toyland-circuit`, `lab`). Parity vs the C# sim (own kart): Santa 110 scenarios, mean of means 0.11 m; Toyland 38, 0.012 m; lab (mud and slush) worst 0.05 m; model and element probes 0 mismatches; hazard hits on the same tick. Known differences: gift box outcomes are not predicted (the server decides, corrections follow), spin state is lost on a snap, and chaotic entries (a heavy kart into a narrow route, a comet sled on oil) diverge until corrected (`route_chute_heavy` 39 m, `zone_oil_comet` 3.8 m). The renderer draws every piece, tunnel roofs and element/landmark placeholders (`rallyworld.js`); the camera ducks under a roof (`ce`).

Speed strips (ported): `rallyelements.js` has the `boostStrip` / `slowStrip` kinds (`mult`, `dir`, lat range) and the functions of `SpeedStrips.cs` (`stripTouch`, `stripStepSpeed`, `stripDirMatches`, `stripCode`); `rallykart.js` keeps `stripMult`, `stripTicks`, `stripCd` (flat fields, so `copyFrom` does not share them), counts them down once per tick before the elements, raises `topNow`, lets a boost strip push without the throttle (not against the brake) and applies `StepSpeed` in the straight and the drift step exactly where the C# does; falls clear it, `load()` follows the server's `st`, `view()` has `st` (0/1/2) and a new effect pushes the local event `strip`. The renderer draws a flat band with chevrons (`rallyworld.js`, 202 triangles for Toyland's five strips; boost blue, pointing the way it pushes, slow syrup pink pointing back), the 2D view fills the patch. `tools/rally-phone` records `St` in every row (`st` column) and adds per strip (Toyland Circuit, plus a `lab-strips` suite: Toyland with `candyRun` and `syrupAvalanche` set to dir -1 and `trainRun` to dir 0) a drive through it, coasting and braking on a boost strip, a drift across it, a slow strip from above its cap and with the heavy car, a drive against the road, a creep start forwards and backwards from rest (a kart below 1 m/s always matches) and a hop that lands on it, each with the sim's `strip` events. Measured (JS vs C#): Toyland 39 strip drives, mean of means 0.011 m, worst mean 0.058 m, worst max 0.22 m (a drift across `trainRun`); lab-strips 23 drives, 0.012 m, same worst; the strip code `st` equal in every sample and all 48 `strip` events on the same tick (0 ticks off), the hop's effect starts on its landing tick. The old automatic element drives over the strips: `el_boostStrip` max 0.27 m, `el_slowStrip` 0.02 m, `el_boostStrip_1` 0.69 m (the centre-line autopilot grazes `trainRun`'s edge at lat 0: a centimetre decides 2 ticks of push, limit 0.8 m). Regenerating moved six older Toyland drives (`zone_snow`, `slope_up`, `bank_turn`, `bank_turn_windup`, `jump_trick`, `jump_notrick`: they now cross strips) and dropped `slope_down` / `slope_down_coast` there (the steepest downhill now overlaps a strip; Santa keeps both); Santa and the lab drives are unchanged (same numbers, plus the new `st` column; the element probes gain the strip fields). Open: `rallydrive.js` (`parseView`, the predictor's discrete-state sync) does not pass `st` through yet; a `load()` with `st` already follows it.

Track mesh culling: `rally3d.js` uploads the static track (road, verge, tunnels, element bases, landmarks, trees) with `gl3d.chunkGeo` in 40 m cells (`TRACK_CELL`) and draws only the chunks inside the view frustum whose nearest point is within the fog end (`fogFar`, 190 m at detail 1; past it everything is fog colour); the moving element parts and item boxes are tested against the same frustum, the ground box stays one draw. `stats()` reports `chunks/chunksTotal`, `tris/trisTotal`, `verts/vertsTotal`; `?nocull` (or `opts.noCull`) draws everything. Measured at detail 1 (headless node with the real camera matrices at every 10 m of every piece; 30/40/50/60 m cells drew 20/22/25/27 % of Santa's triangles in 33/21/15/12 draws, so 40 m): Santa's Workshop Run 53,264 triangles / 95,868 vertices (98,007 in chunks: shared edges are duplicated) in 112 chunks, drawn per frame avg 11,900 triangles (22 %), min 2,900, max 24,200, avg 21 chunks (7 to 38); Toyland Circuit 21,378 triangles in 91 chunks, avg 7,400 (34 %), min 2,600, max 11,600, avg 28 chunks (7 to 44). In a browser (headless Edge, ANGLE D3D11 on the laptop's Radeon 8060S, 844x390 canvas, 150 Santa and 69 Toyland camera spots, forwards and backwards, with roll) the same: Santa avg 11,600 triangles, 21 chunks; `drawMs` (CPU submit) 0.18 ms against 0.38 ms unculled (with `gl.finish` 0.22 against 0.42 ms; the timer has 0.1 ms steps). Output against `?nocull`: frustum culling alone is pixel-identical in all 219 frames; the fog distance cut leaves at most 4 single pixels per frame in 11 of 219 frames, each within 15/255 of the fog colour (multisampling evaluates the fog of a far triangle's edge pixel with an extrapolated distance); `opts.cullMargin` 40 m would bring that to one pixel in 3 frames at 15 % more triangles. Not measured on a phone.

Untested on hardware: tilt feel and axis signs on real iOS and Android (the absolute wheel angle relies on `screen.orientation.angle`
being the phone's counter-clockwise turn, as Android's `Surface.ROTATION_*` and iOS's `window.orientation` define it), the iOS motion permission flow, the captive
portal sign-in popup, performance and heat with 36 racers on a real phone, haptic feel.

## TV side (kart step 3)

- `game/src/Minigames/Rally/`: `RallyView` (`[MinigameView("rally")]`), `RallyTrackScene` (road ribbon, walls, ravines, gantry, scenery and item boxes built from the same `RallyTrackModel` the sim drives on; the ground is `rally_ground.gdshader`, which cuts the ravine holes), `RallyKartModels` (the six Blender cars from `game/assets/minigames/rally/car_*.glb`, flattened once into one body mesh with vertex colours plus one outline hull, so a kart costs 2 draws; falls back to primitive karts, force it with `--rally-primitive-karts`), `RallyHud` (lap pill, standings tower, minimap, ticker, per-cell HUD) and `Logic/RallyShotLogic.cs` (the Godot-free shot director, tested in `GameRallyShotTests`).
- Broadcast cut: grid sweep, leader chase, closest battle, helicopter overview (only for a pack: at least two karts still racing within 40 m of progress of each other, `RallyShotDirector.Pack`; never a lone kart or the finishers on their victory lap; a high oblique view about 36 degrees down from behind and beside the pack, aimed well ahead so the road, the scenery and a strip of horizon show; the highlight layer's Heli rig follows the same rule with a second kart within 40 m, `HighlightDirector.PackMate`), crash (static camera), finish line, winner orbit; a shot lasts at least 3.5 s unless a crash or the finish line is urgent.
- Split screen: `rallySplitScreen` (default on) and 1 to 4 humans give each human a chase camera in a `SplitScreenGrid` with their own HUD; 5+ humans, bots and the setting off give the director cut.
- Rules: `rallyLaps` stepper and split-screen toggle in the settings panel; rally is on by default like every minigame (`MinigameRegistry.All`; the kart games are `MinigameRegistry.OptIn`). `Session.RallyGarage` (player id to car id) is the hook for the later car choice: it feeds `RallyOptions.Cars`; empty means the default car.
- Events reach the broadcast feed (`EventFeed`, `TemplateLines` kinds `overtake crash boost lap lastLap finish lastCall fell`, zh-TW and en).

## TV highlight layer (broadcast)

On top of the broadcast cut the TV has a live highlight layer (`RallyView.Highlights.cs`, `game/src/Broadcast/HighlightOverlay.cs`, Godot-free logic in `game/src/Broadcast/Logic/Highlight*.cs` and `ReplayLogic.cs`, tests `GameHighlightTests`, `CoreReplayCommentaryTests`). Full description: `docs/BROADCAST_HIGHLIGHTS.md`.

- Sim events that drive it (`RallyFrame.ev`): `overtake` (leader change becomes a lower third, last lap lead change gets its own call), `crash`, `bump` (big hit when v >= 9), `jump` (on landing; the view also detects take-off to cut to a long lens), `fell`, `respawn`, `boost` (3 in 8 s is a boost chain), `finish` (photo finish when the gap is small). Item events (`item`, `itemUse`, `itemHit`, `owlDive`, `swap`, `block`) are mapped in `Logic/RallyItemMap.cs`; forward compatible kinds the sim does not send yet: `pickup shortcut pop elim steal`.
- The race never waits for a replay. Replays are played from a 20 s ring buffer of kart poses, with kart copies on their own 3D layer, while the live race continues in a corner inset.
- Split screen (1 to 4 humans): no highlight shots, replays, inset or reel; the players need their own view.
- `IMinigame.ExtraFinaleSeconds` (JingleRally: 11 s when not practice) lengthens the finale so the reel plays before the results.

## Speed strips

Element kinds `boostStrip` and `slowStrip` (RALLY_TRACK.md table, rule 26), shared with Jingle Pop through `Minigames/Common/SpeedStrips.cs`.

- **Effect.** A grounded kart on a strip whose `dir` test passes (`dir` 0 = always; +1 = velocity along the road tangent (dot >= 0); -1 = against; a kart slower than 1 m/s always matches) gets `Strip.Touch(mult)`: `Mult` = the strip's multiplier (a slow strip beats a boost strip while it lasts; of two of a kind the stronger wins) and `Ticks` = afterglow + 1 (boost 30, slow 18 ticks at 60 Hz). `Tick()` runs once per tick in `ReadInput`, before the elements are tested.
- **Speed.** `topNow = topBase x Cap` (Cap = Mult while Ticks > 0). After the normal longitudinal step `vf = StepSpeed(effect, vf, topBase, dt)`: boost: `vf += 26 x ((mult-1)/0.3) x (1 - 0.35 x clamp(vf/cap, 0..1)) x dt` up to `cap = topBase x mult`; slow: `vf -= (vf - cap) x min(1, 5.5 x dt)` when `vf > cap`. The throttle is not needed on a boost strip (unless the brake is held). In a drift the same call runs on `v` with `topBase x 0.97`. Falls and respawns clear the effect.
- **Events and codes.** Frame event `strip` (V 1 boost, 2 slow) once per new effect (60 tick cooldown); haptics `boost` 0.4 / `bump` 0.3. `RallyOwn.St` and `RallyKart.St`: 0 none, 1 boost strip, 2 slow strip (afterglow included).
- **Bots.** From skill 0.45 (not Easy) they bend the racing line toward a boost strip or boost pad when the lateral shift is at most 1.2 m per 25 m of road, away from a slow strip on their line to the nearer clear side, and just past the edge of a slow surface zone (deep snow, mud, slush, jelly; not light snow or the slippery ones, where swinging around measured slower) that their line runs over (eased in over 60 m, out over 30 m). Each call is a coin per bot, patch and lap (seeded by the bot's slot; boosts taken with 0.35 + 0.6 x skill, slow patches avoided with 0.45 + 0.55 x skill), so the field splits between lines. They raise the speed target by the multiplier while on a boost strip (only as far as the braking envelope for the corners ahead allows), and coast off the surplus afterwards instead of braking. No raise within the jump floor distance.
- **Numbers.** Bot lap time (2-lap average, seed 3, Dasher, one bot) before and after the strips: (Toyland Circuit only: the Santa track is being re-layered by another helper, who adds its strips; an earlier trial with 11 strips on the old Santa layout changed the bot lap by less than 1.1 s and cost nothing in fairness, so the same density is a fair target.)

| track | Easy | Normal | Hard | Expert |
|---|---|---|---|---|
| santa-workshop-run, before | 96.42 | 81.71 | 81.97 | 81.14 |
| santa-workshop-run, with strips | 95.39 | 81.32 | 82.17 | 81.05 |
| toyland-circuit, before | 52.56 | 44.36 | 44.19 | 43.74 |
| toyland-circuit, with strips | 50.87 | 43.45 | 43.37 | 42.91 |

### Port notes for `web/play` (speed strips)

Done (see "Phone side": points 1, 2, 3 and 5; point 4 has the chevron strip and the `strip` event, the haptics still come from the server).

1. Track data: accept the element kinds `boostStrip`, `slowStrip` (zone kinds, `values.mult`, `values.dir`; lat range `latMin..latMax`; they act on the piece they belong to).
2. Kart state: `{ mult, ticks, eventCd }`. Each tick (before elements): `ticks--` (clear `mult` to 1 at 0). Touch when grounded, `InZone(s, d, half)` and dir matches: glow = 30 (boost) / 18 (slow); `fresh = ticks <= 0 || (mult > 1) != (new > 1)`; if `ticks > 0 && mult < 1 && new > 1` ignore; if fresh or stronger (`new > mult` for boost, `new < mult` for slow) `mult = new`; `ticks = glow + 1`.
3. `cap = mult` while `ticks > 0` else 1. `topNow = topBase x cap`; `stripBoost = mult > 1 && ticks > 0 && !brake` makes the throttle branch run; apply `StepSpeed` right after the slope pull and before the over-cap decay (non-drift), and after the 1.2 drag in the drift step (with `topBase x 0.97`). Clear on fall and carry.
4. Display: use the `St` field of the own record (and the TV `k[].St`) for the effect; phone haptics from the `strip` event (or its own prediction) and a visual hint (chevron glow, syrup drag).
5. Parity: add strip scenarios to `tools/rally-phone` (entry, afterglow end, slow bleed, dir -1, airborne over a strip).


## Solid props and arms

- **Roadside props** (`RallyObstacles.cs`): every tree trunk (firs, small firs, candy-cane trees), lamp post, lantern, banner pole, snowman and present pile that stands on drivable ground (on a verge, within its limit) is placed in Core from the track's dressing hints plus the ambient layer, deterministically (seeded per piece, section, hint and side), so the sim, the TV (`RallyDressing.PlaceObstacles`) and the phone (`obstacles` in the track JSON, `rallytrack.js Obstacles`, drawn by `rally3d.js addObstacles`) use the same list; a mirrored track uses the plain list with x and yaw negated. Colliders: a circle (fir trunk 0.035 x height + 0.1, 0.3 to 0.6 m; small fir 0.3; candy cane 0.3 to 0.5; lamp post 0.3; lantern 0.25; banner pole 0.3; snowman 0.36 x height; presents 0.62 to 0.66 x height) up to a top (fir trunks 4 m at most: a kart jumping over a canopy passes). Placement keeps 2.2 m from every road edge (racing line 4.8 m, grid slots, respawns and item boxes 4.6 m), off gaps, landmarks and elements, and 2.4 m of free gap between colliders so a kart is never wedged. Santa's Workshop Run has 239 (plus the giant Christmas tree's trunk), Toyland Circuit 124. Props the TV draws beyond the drivable ground stay visual (no kart reaches them); crowd and string-light poles are not solid. `RallyOptions.NoObstacles` leaves them out (tests), the loose props too. The single presents of those spots are loose bodies now (`RallyObstacles.Presents`, "Loose props" below); present piles stay fixed. The trail's split-rail fences (five 0.3 m circles 1 m apart along each bay: a kart cannot slip between them; kind `TrailFence`) and marker poles (`TrailMarker`, 0.2 m) are fixed colliders too, placed with the trail props (`RallyTrailProps`).
- **Contact** (`JingleRally.TrunkCollide`): the kart's footprint (rounded box) against the circle; pushed out along the contact normal and bounced like off a wall (`WallResponse`: restitution 0.2, speed scrubbed along it, the nose swung by `0.125 sin(2a)` so no angle is a knife edge, a drift ends above 5 m/s, `crash` from 9 m/s with the hit haptic, a bump haptic from 2.5 m/s). Measured: a kart driven head on into a trunk at 9 to 24 m/s stops against it, a glancing hit deflects it, never more than the contact slop inside (`RallyObstacleTests`).
- **Loose props**: see the next section.
- **Tunnel rock** (`RallyTunnelRock.cs`): rock that looks solid is solid. Built in Core from the numbers the TV builds the tunnels with (`RallyTunnels.cs`, `wkkit_tunnel.py`), so a kart meets the rock where it sees it:
  - **Bores.** Inside a bore (`Bores`: piece, s range) the road edges are walls from both sides (`WallCollide`). A kart inside stays in. A kart that was outside (beside a mouth, or on a shortcut leaving through the side of one) is kept out.
  - **Masonry mouths.** The headwall, its face 0.62 m in front of the mouth, reaching from the bore's edge to `WallHalf`. The wing walls, 8.2 m at 35 degrees, only where the TV places them. The hill's rock end and the skirt sloping out over the ground, measured at kart height (0.3 m) against the TV's ground under a verge (road - 1.3 m).
  - **Natural mouths.** The rock face (or frozen fall) down to the ground beside an ice cave or adit, and the adit's timber posts.
  - **Hill flanks.** Only where some road's drivable ground reaches them. A hill cut back by a neighbouring road ends in a face across the slope. Flanks keep 15 cm clear of a bore's edge.

  Each face is a polyline turned into boxes 3 m deep (`Items`, corners 2 cm). They are hit like the trunks (`RockCollide`, up to 3 passes for corners; also after a conveyor carries the kart). A block that would cover a road surface (a bore's included) is split, or dropped where a road crosses it: the roads win. Santa's Workshop Run has 190 blocks and 4 bores; Toyland Circuit has none. The phone gets them as `rocks` [x, z, psi, halfLength, halfWidth, y0, top] and `bores` [piece, s0, s1] in the track JSON (`rallytrack.js TunnelRock`, `rallykart.js _rocks` and `_wall`). A mirrored track uses the plain rock with x and psi negated.

  Measured (`RallyTunnelRockTests`):
  - Karts driven, steered and slid into every mouth of Santa's Workshop Run at 16 to 24 m/s bounce off, less than 3 cm inside a block.
  - A kart driven through every bore near either edge never touches the mouths.

  No road may run through a tunnel's rock. This is the validator rule "tunnel rock" (`RallyTunnelRock.Conflicts`, `RallyTunnelRockTests`), and it fails on:
  - a mouth block (headwall, wing wall, natural face, adit posts, or the hill's end face) over another road's surface, or over the tunnel's own road away from that mouth;
  - a hill cut back by a neighbouring road to less than 0.5 m beside its bore (`MinHillBeside`), where the TV would draw the rock face inside the tunnel.

  Two layout rules follow from it:
  - A road beside a tunnel keeps about 20 m from the tunnel's centreline at the mouth: the headwall's half width (12/7 of the bore's half width) plus the road's own half width.
  - A second tunnel near a first must not point the end face of its mouth across the first bore. A hill over two bores is one hill, and its end face runs across both.

  On Santa's Workshop Run:
  - The Silver Veil forks at u21, 35 m before the falls tunnel, and passes 22 m clear of its left headwall. Its short ice cave sits on the return leg (veil u6 to u8, heading south-east), so the cave's ends face away from the falls bore.
  - Floe Hop rejoins at u88, 17 m before the sack's mouth.
- **Bots** look ahead along their aim and their motion (`TrunkAhead`, 5 to 18 m) and steer past the nearest trunk in the way on a side they keep (hysteresis), braking when it is close.
- **Arms** (`JingleRally.ArmCollide`): every arm of a blade (`spinBlade`) or a swinging arm (`swingArm`) is a solid capsule at its drawn size (`ArmRadius` 0.6 x thick for the cane, 0.85 x thick for the sleeve; `ArmLength` to the cane's hook or the mitten's fingers) turning at `ArmRate`. A kart it touches (below `clear`) is pushed out along the normal every tick and takes the arm's velocity at the contact (no bounce on top: `ArmRestitution` 0, so the result does not depend on the substep of first contact), a little spin and a bump haptic; the hazard penalty (spin 0.9 s, speed x0.55, `hit`) comes on contact, once per 75-tick cooldown. The hub post is solid too (an `ElementPost` obstacle, radius thick + 0.5). The phone draws the arms at the capsule size. Measured: a kart parked in each arm's sweep is shoved 1.9 to 6 m by every pass, with no overlap left after a tick (`RallyArmTests`).
- **Smooth ground** (`RallyTrackModel.Search`): the projection is the exact inverse of `PositionAt` (the centre point plus the offset along the normal of the interpolated tangent): the owning segment is the one with `(P - A).T_A >= 0 >= (P - B).T_B`, and `(P - C(t)).T(t) = 0` is solved on it (a quadratic). The old polyline projection jumped forward (inside a bend) or stalled (outside it) at every 2 m sample when the kart was off the centre line, and the ground height read with it stepped by 1 to 3 cm: 7 % of grounded ticks on Santa's Workshop Run had a height second difference over 1 cm (rms 5 mm). Now 0.16 % (rms 2.4 mm), the rest being the real kinks (a ramp's foot, the step where a shortcut joins); up/down reversals 0.03 per kart-second (`RallySmoothGroundTests`). The TV camera already low-passes the subject's height (`StabilizeY`).

## Loose props (logs, stones, presents)

A fallen log lay across the Sugar lane's verge where the karts drive, and they drove through it: the trail props (logs, field stones, fences,
marker poles, reeds) were the TV's dressing only. Now the sim knows them, and the loose ones move.

- **Placement** (`RallyTrailProps.cs`): the TV's old trail layout moved to Core with the same random streams, so nothing moved on screen: dirt lanes
  get fallen logs, stone clusters and a broken split-rail fence; gravel lanes a fence and stones; the snowmobile run marker poles and stones; the
  creek frozen reeds and stones. Two fixes: a fence bay or a stone cluster is no longer placed through a log or a stone cluster placed before it
  (the old layout ran a fence through the log), and a loose prop's spot is eased out of any fixed solid it reached into (the log lay 0.34 m inside
  the Sugar adit's hill). A mirrored track gets the plain list mirrored (x negated, the axis turned: `MirrorYaw`). The TV draws the trail props from
  this list, the phone from the track JSON (`loose`, and the fence and marker colliders in `obstacles`).
- **What is what** (Santa's Workshop Run: 1 log, 11 stone clusters, 10 presents loose; 3 fence bays, 3 marker poles fixed; 16 reed clumps soft.
  Toyland Circuit: 4 presents loose):

| prop | sim | collider | mass (kart units: a Dasher is 1) |
|---|---|---|---|
| fallen log (`wk_trail_log`) | loose | capsule along the trunk, 4.7 m x 0.8 m (x scale), 0.75 m tall | 3 x scale^3 (the Sugar log: 2.2) |
| field stones (`wk_trail_stones`) | loose | rounded box 1.8 x 1.3 m (x scale), 0.5 m tall | 1 x scale^3 (0.1 to 1.7) |
| single present (`prop_present`, the `giftStacks` spots) | loose | box 1.2 x height square, its height tall | 0.25 |
| present pile, snowman, trees, posts, lamps, banners | fixed | circles (`RallyObstacles`) | - |
| split-rail fence bay, marker pole | fixed | five circles / one circle | - |
| frozen reeds | soft (no collider) | - | - |
| tunnel rock, landmarks | fixed | boxes (`RallyTunnelRock`) | - |

- **Physics** (`JingleRally.Props.cs`). Each loose prop is a rigid body in the ground plane, a rounded box (`KartContact.Body`, a log a capsule)
  with its mass and yaw inertia. Karts meet the props in the kart contact solver, in the same pass as kart against kart (`Collide`): the impulses
  share the momentum by the masses, so a heavy log moves little and the kart loses speed by the mass ratio (it is not stopped dead), a light
  present flies; a hit off the centre turns the body (its inertia); restitution 0.12 (logs, stones), 0.25 (presents) through `Body.E`. Critters
  (reindeer, the rolling snowball, the bauble, penguins, toy soldiers, the elf's present) and props shove each other both ways (`PropsCritters`):
  each being where it really is (its route plus its knock) meets the props as two bodies by their masses (the critter physics' `PhysOf`) through
  `KartContact.ResolvePair`; the prop keeps its side, the being's side goes through the critter physics' own hook `PushCritters` at the contact
  point (a rolling log bowls penguins over; a present only nudges a reindeer). Thrown items (snowball 0.05, curling stone 0.35,
  the rest 0.1) hit a prop as they hit a trunk and give it their momentum. Every substep an awake prop moves, then slows by ground friction:
  `GroundFriction(surface)` x `Gravity` x the kind's factor along / across its axis: asphalt 0.55, packed snow 0.45, the soft verge and deep snow
  0.8 (ploughing), trail 0.6, mud 0.9, ice, icing and oil 0.1; a log 1.0 along its length and 0.3 across it (it rolls: about three times as far
  across as along, and its drawn roll follows), stones 1.3, presents 0.9; its spin slows the same way. Props are kept out of the fixed solids
  (trunks, posts, fences, tunnel rock) and ride the ground of their road piece; one pushed off the ground (over a verge's end, into a ravine) is
  back on its spot at once. Below 0.2 m/s and 0.08 rad/s for 0.35 s a prop sleeps: a sleeping prop costs a grid lookup per kart and nothing else
  (`RallyLooseProps.Near`, 8 m cells listing the props whose spot is within 20 m). 36 karts: 0.49 ms a tick (Toyland, the timing test).
- **Reset policy** (`PropsTick`): a moved prop goes back to its spot, at rest, once it has lain still
  - 3 s (`PropBlockSeconds`) when any part of it lies on a road's surface (inside a road's edges, any piece): a lane is never left blocked;
  - 6 s (`PropQuietSeconds`) with no racing kart within 30 m of it or of its spot (nobody sees it go);
  - 25 s (`PropMaxAwaySeconds`) in any case, or at once when it strayed more than 20 m (`RallyLooseProps.Reach`);
  but never while a kart is on its spot or on it (bound + 2.5 m). A prop nudged back within 5 cm and 0.02 rad of its spot is simply home. The TV
  puts a puff of snow at both places. Measured (`RallyLoosePropTests`): a log left across a lane is home after 3.0 s; with 12 bots racing the Sugar
  lane and the log rolled square across it every 20 s, the longest it stayed on the road was the 3 s, and every bot got through.
- **Bots** see the props where they lie (`TrunkAhead`: up to three circles along a log) and steer round them as round a trunk.
- **Wire**: `RallyFrame.Lp` and `RallyView.Lp` (PROTOCOL.md "Loose props"): only the props away from their spots, six integers each (offsets in cm,
  yaw change in mrad, a log's roll in crad); absent when all are home. Event `prop` (p kart, v closing speed from 4 m/s) for the TV's knock.
- **TV** (`RallyLooseLayer.cs`, `RallyView.Loose.cs`): one MultiMesh per kind, every prop at its spot until `Lp` moves it, eased between the two
  frames round the render tick (position, yaw, the log's roll about its trunk's axis); a put-back snaps home with a puff at both places; a hard
  shove a puff and a knock. Shots: `--rally-propshots=DIR --rally-propshots-at=S` (the TV passes `--rally-propshow S` to the server, which drives the
  lightest kart into the log's free half at S seconds into the race; dev only, through `RALLY_PROP_SHOW`): a fixed lens beyond the log's free end,
  16 pictures 0.2 s apart from 0.5 s before; `--rally-propshots-quit` quits after them.
- **Phone** (`rallyloose.js`): the track JSON's `loose` rows, the view's `lp` eased over one view interval (a put-back snaps), drawn as a log, a
  stone cluster and a present (`rally3d.js`); the trail fences and marker poles from `obstacles` (kinds 11, 12). The kart predictor meets the logs
  and stones where the server last had them (`rallykart.js _loose`: pushed out, the speed into it cut by the mass ratio) and lets presents fly (the
  server corrects). The parity vectors run without loose props (`NoLooseProps`).
- **Validator rule "no ghost prop"** (`RallyLooseProps.Ghosts`, test `No_trail_prop_on_drivable_ground_is_a_ghost`): every trail prop on ground a
  kart can reach is a collider (fences, marker poles), a loose body (logs, stones) or soft (reeds), and no loose prop rests inside a fixed solid.
- **Determinism**: fixed order everywhere (props by index, pairs after the kart pairs, awake props kept sorted), no RNG, the same float order; two
  runs of a race with bots and shoves give bit-identical frames (`Repeated_runs_are_bit_identical`).
- **Shared module** (`Common/LooseBodies.cs`, for Rally and Jingle Pop): the bodies themselves (`LooseShape`: collider, mass, friction along /
  across, bounce, rolls; `LooseBodies`: spots, states, the sorted awake list, `Step` with the game's ground callback, `Body` / `Take` for the
  game's contact solver, `Touch` for any other body, `PushOut`, `Home`, `Wire`, a grid of the spots). Rally keeps only its own: the ground of its
  road pieces, the fixed solids, the reset policy, critters, items, bots and the showcase.
- **Shared contact** (`KartContact.ResolvePair`): one contact between two bodies with the solver's impulses (mass, yaw inertia, friction,
  restitution) and projection, for anything outside the kart solver; `JingleRally.PropsTouchBody(ref body, y, bottom, top)` resolves any body
  against the loose props round it (the critters use it; a dynamic critter can keep its own side of the contact).

## Port notes (shortcuts, heights, elements: what `web/play` must port)

The sim now drives on a set of road pieces (the main loop plus one open road per shortcut). The phone JS (`rallykart.js`, `rallytrack.js`)
and its parity vectors (`tools/rally-phone`) still model the old single flat loop, so a phone cannot drive the new default track until
this is ported. Nothing under `web/play` was touched. In porting order:

1. **Track data**: the loader must accept the new JSON fields (`routes[]`, `elements[]`, `landmarks[]`, `open`, section `ceiling` and `lights`)
   and the surfaces `mud`, `slush`, `oil`, `jelly`. Surface codes in the phone view: 0 road, 1 snow, 2 deep snow (also the verge), 3 ice,
   4 icing, 5 boost, 7 mud, 8 slush, 9 oil, 10 jelly. Track ids: `santa-workshop-run` (default) and `toyland-circuit`, both with a `-mirror` form.
   Regenerate `data/rally/<id>.json` with `tools/rally-phone` (or `rally_check json <id> out.json`).
2. **Pieces**: `RallyTrackModel` bakes the main loop plus one open child per route (`Pieces`, `Routes`). A kart has a current piece `M`.
   `Project(x, z, hint, y)` is height aware: of the candidate road points it takes the one whose road height is closest to the kart's y
   (multi-story roads cross). Progress on a route maps onto the main span it replaces: `MasterS = FromS + local / Length * (ToS - FromS)`;
   `Kart.PrevS` and every public `S` are in master S. The phone view gains `rt` (route id, "" = main) and `ce` (ceiling above the kart, 0 = none).
3. **Switching pieces** (`JingleRallyElements.UpdatePiece/Consider`): only inside the fork and rejoin mouths (46 m), normalised lateral hysteresis (switch
   when the kart is off the current road, or the other road is closer by 0.25 of its half width, and the other road is at most `StepUp` 0.42 m above the kart: a kart never snaps up a taller step).
   Landing from the air picks the road below (`TryLandOnOtherPiece`), or another road at most `StepUp` above the kart. The validator checks that each
   rejoin mouth meets the main road within `StepUp` across the lane (banked roads included).
4. **Physics**: slope gravity `pull = Gravity * 0.6 * RoadSlope` along the heading (downhill overspeed decays slower: 1.3 against 2.4), bank
   factor on lateral grip (clamped -0.2 .. +0.25, `BankGrip` 1.1), tunnel ceiling clamp (the kart's top meets `Ceiling`, event `roof`), air trick (hold brake
   in the air: `TrickCharge`; a flat landing with at least 0.35 s boosts 1.1 s at 0.85, event `trick`), surface grip/cap/drag for the four new surfaces
   (`SurfaceGrip/Cap/Drag`), hazard hit = spin 0.9 s, speed x 0.55, 75 tick cooldown (event `hit`).
5. **Elements**: `RallyElementRt` has pure functions of the clock `t = tick * Dt`; port them verbatim (`DeckDown`, `TrapOpen`, `PlatformCentre`,
   `ArmAngle/ArmEnd/ArmHits`, `Muzzle/Ball`, `IcicleState`, `DiscVelocity`, `InZone`, launch pad, boost ring, conveyor). The phone needs `ElementClock` (= tick time), which
   it already has from the frame tick. Gift boxes use `Trait` hashes (40 % boost, 30 % spin, 30 % sticky) and must stay deterministic.
6. **Events** new to the feed: `hit`, `pad`, `ring`, `trick`, `gift`, `roof`, `route`.
7. **Vectors**: add scenarios on `demo-oval` (a small track with one shortcut, jump and boost zone) for parity: main road, shortcut entry, the jump, landing.
   `rally_check` (`tools/rally_check`) prints lap times and can dump the track JSON.

TV side (done): `RallyView` builds the scene from `RallyTracks.ForFrame(f.Trk, f.Mir)`; the dressed scene is described in "TV scene (dressed)" below.
Track choice: setting `rallyTrack` (`santa-workshop-run` default, `toyland-circuit`), no settings-screen control yet.

## TV scene (dressed)

The TV draws the track as a lit PBR scene (Forward+; `DirectionalLight3D` sun, `WorldEnvironment` set through `Camera3D.Environment`, filmic tonemap, light fog,
modest bloom on the HDR parts), not as unlit toon. Files in `game/src/Minigames/Rally/`:

| File | What it does |
|---|---|
| `RallyTrackScene.cs` | road ribbon with surfaces, verge, rounded cornice, gingerbread slab (icing band), start gantry, grid, gates, item boxes, bridge trestles; static geometry is merged into 112 m chunks by layer |
| `RallyTerrain.cs` (height field in `Logic/RallyTerrainField.cs`, Godot-free and unit tested) | the ground heightfield (4 m cells, 128 m chunks): hills, mountains at the rim, lakes, ravines under gaps, **embankments** (the ground climbs to every raised road in a rounded 1:1.6 slope, so a road sits on snow, not on legs), and the snow relief (1 m undulations, wind drifts with crests, lumps, a bank along the road edge) |
| `RallyDressing.cs` | the `dressing[]` hints as `MultiMeshInstance3D` per prop per 96 m cell (near model plus far proxy, visibility ranges), deterministic by seed, honours `clearMargin`, clamps roadside kinds onto the verge, string lights between posts, a snow drift under every upright prop, real warm light sites (a pool of 8 omni lights hops to the nearest) |
| `RallyLandmarks.cs` | giant Santa, fir, workshop, sleigh, chalet, bakery from primitives; a glb of the registry name takes over |
| `RallyElementViews.cs` | animated elements (pads, rings, conveyor, disc, platform, drawbridge, trapdoor, blades, arms, cannon, icicle, gift box), each a pure function of `Clock.RenderTick / 60` like the sim |
| `RallyTrackExtras.cs` | tunnels (roof, walls, ribs, glow strips, lamps, portals), fork signs |
| `RallyAtmosphere.cs` | sun (a low sun, so drifts cast long shadows), sky, fog, glow, day, night and sunset-run looks (`RallyAtmosphere.Look` presets blended by `SetDusk`), three snowfall layers that follow the camera (dust, fluffy clumps, near bokeh flakes) |
| `RallyProps.cs` / `RallyGlb.cs` | the prop registry (below) and the glb flattener |
| `RallySurfaces.cs` + `rally_surf.gdshaderinc` | the tiled PBR surface arrays (8 layers) used triplanar by `rally_world` and `rally_snow` |
| `RallyPerf.cs`, `RallyView.Tour.cs` | `--rally-perf` logger and the screenshot tour |

**Prop registry.** `RallyProps.Get(name)` loads `res://assets/minigames/rally/{name}.glb`; if it is missing it builds a coloured primitive from a table, else a box of the
nominal size. Dropping a glb of that name into the folder is all a new model needs. A glb is flattened into one surface (vertex colour = linear albedo, UV =
(roughness, metal), UV2 = (emission, clearcoat)) and drawn by `rally_prop` (bulb twinkle) and `rally_prop_alpha` (glass, ice). Image-textured materials in a glb are kept as
their own surfaces. Karts use `rally_kart` (instance uniforms `color`, `color2`, `pattern`, `flash`; vertex alpha 1 = body paint takes the player colour; clearcoat), one body draw and one hull draw per kart.
Names the registry knows: the 47 installed glb (`car_*`, `prop_*`, `deco_*`, `globe_*`) and, still primitives, `landmark_santa|factory|tree|sleigh|lodge|bakery`,
`elem_launch_pad|conveyor|disc|platform|drawbridge|trapdoor|blade_arm|swing_arm|cannon|icicle|gift_hazard`, `sign_fork`, `portal_tunnel`, `lip_ramp`, `crowd_person`, `deco_bush`,
`deco_lantern`, `deco_spruce_bough`, `deco_pylon`, `fx_snow_mound`. The log lists each prop and whether it is a glb or a stand-in.

**Surfaces.** `textures/surf_{albedo,normal,orm}.png` (4 x 2 atlas of 1024 px, imported as BPTC `CompressedTexture2DArray` with mipmaps; about 32 MiB of VRAM) are baked from CC0 ambientCG sets by
`tools/godot/bake_rally_surfaces.gd` (licences in `textures/LICENSES.md`). Layers: snow, packed snow, ice, planks, cobbles, steel plate, gingerbread (cork), asphalt. Vertex UV.x >= 10 selects a layer; detail fades with distance (45 to 140 m).

**Snow.** `rally_snow` is wrap-lit (soft, slightly blue shadow side), two scales of the snow texture, a glitter of crystals, ambient occlusion in hollows from the mesh; the terrain chunks cast and receive shadows.

**No snow over a road.** The flat verge strip of each piece is drawn only as far as `RallyVergeDraw` (Core) allows: it stops 1 m short of any other road (kerb included) or lower verge that lies less than 5 m below it (a deck higher than that is a crossing and stays). The sim's verge is unchanged; the phone gets the same cuts as `vergeDraw` [piece, sample, side, metres] in its track JSON (`rallytrack.js drawnVerge`, mirrored with the side). The validator's mouth rule: wherever a shortcut lies over the main road's lane near its fork or rejoin it is flush with it (within `StepUp` 0.42 m) or a bridge. Before this the Floe Hop and Sugar exits came down onto the main road 1.7 to 1.9 m above its kerb (the Silver Veil's 1.0 m), with their 11 m verges flat across the main lane: the "slab of snow" the karts drove under in the user's night replay (the Sugar rejoin, main road s 1840..1860, mirrored variant; the Floe Hop one at s 1490..1505 was the same). Tests `RallySnowOverRoadTests` (drawn verges, the terrain mesh against every road point, both tracks and mirrored). `--rally-tour-at=s:d[:route],...` shoots a chase, a kart's-eye and a side view at chosen spots (`--rally-tour-air` adds the old top-down helicopter view).

**No slit under a raised edge.** Where the drawn terrain (the 4 m mesh) lies below a verge's slab (1.15 m under the road), as along Yeti Ridge whose embankment falls away from the road, the cornice continues down as a snow skirt to 0.7 m under the lowest terrain sampled along the segment (`RallyTerrainField.SkirtEdge`; drops deeper than 8 m are bridges and ravine lips and keep their deck edge). Before, the gingerbread slab and a slit of sky showed between the road's edge and the snow. The surface-zone painter draws its whole 4 x 4 cell blocks as fans through every rim grid point (no T-junctions with the clipped cells beside them, whose hairline cracks showed the road through the snow zones). Tests `RallyRoadEdgeSkirtTests`.

**Critter shots.** `--rally-critter-shots=DIR` (with `--autoplay-humans=0`, `--rally-critter-shots-only=reindeer,...`): each critter at its telegraph and with its beings on the road, from a chase camera 20, 45 and 75 m before it and a split-screen cell camera at 45 m. `--rally-knock-shots=DIR` (`--rally-knock-shots-max=N`): when a kart knocks a critter, a side view every 0.25 s for 2.75 s (the hit reaction). The critter models are built by `assets-src/rally/build_critter_cast.py` (geometry shared with the phone, `web/play/js/rallycritters.mjs`; rigs and clips `critter_anims.json`, copied to `game/assets/minigames/rally/` and `web/play/`); a model that fails to load is logged as an error and drawn as a red stand-in capsule (a stale import cache: run `tools\godot\import.ps1`).

**Pillars.** Raised roads sit on embankments. Columns exist only where a road really spans open air (a crossing or a span, deck more than 3.4 m above the ground): a bent every 20 m.
Count of columns, `--rally-old-supports` (the earlier rules) against now: Toyland Circuit 14 and 4; Santa's Workshop Run (current layout, being redesigned) 250 and 44. The log line is `N bridge columns`.

**Audit.** `RallyTrackScene.AuditMaterials()` logs every mesh that would draw with Godot's default white material; it reports 0 on both tracks.

Switches: `--rally-perf` (draws, primitives, CPU/GPU ms every 2 s), `--rally-tour` with `--rally-tour-dir=`, `--rally-tour-sec=`, `--rally-tour-only=a,b`, `--rally-tour-nohud` (screenshots at every section,
landmark, route and an aerial, plus `snow_close`, `snow_bank`, `snowfall`), `--rally-night=0|1`, `--rally-dusk=0..1` (freeze a sunset run's light), `--rally-dusk-shots=DIR` (a sunset run's lap 1, golden hour and night), `--rally-view-track=toyland|santa_workshop_run` (the view draws another track than the sim), `--rally-no-shadow`, `--rally-no-snow`,
`--rally-no-surf`, `--rally-old-supports`, `--rally-moment-shots=DIR` (a bot race: side views of karts flying through a boost ring, `hoop_<n>_<k>.png`,
and chase views of karts driving into a landed Santa gift, `gift_<n>_<k>.png`; `--rally-moment-shots-max=N` moments of each, default 4; run with
`--autoplay --autoplay-humans=0 --hl-off`).

Numbers (36 karts, 1600x900 window, integrated GPU, vsync on): 60 fps, frame 16.7 ms; Santa 340 to 580 draws and 0.4 to 1.6 M primitives depending on the view, Toyland about 340 draws and 0.1 to 0.3 M; render GPU time 2 to 6 ms. Scene build 2 to 4 s (Santa), 0.7 s (Toyland).

**Drivers.** Each kart carries its player's own avatar (`MgChibi`, scale 0.5, at the glb `Seat`), seated in the "hold" pose, leaning into turns, with the Dizzy, Cheer, Celebrate and Sad reactions mapped from the kart state. Beyond 50 m the animation is frozen, beyond 110 m the driver is hidden; `--rally-no-drivers` switches them off.

**Name tags.** Every kart within 78 m of the lens (and the event's karts) has its tag, live and in a replay (before, a replay tagged only the event's actor and other kart, so a third kart in the shot or the one ahead in a tunnel drove without a name). The tag sits 1.3 m over the kart's floor plus 6 px (`RallyView.TagAnchor`; the cars are 0.7 to 1.2 m tall): at the old 2.3 m a close lens (side by side, orbit) showed it a metre of sky above its kart, nearer the kart behind. A shortcut kart's progress (standings gap, the director's packs) is measured along its route, mapped between fork and rejoin, not projected onto the nearest main-loop stretch. `--hl-replay-shots=N` and `--rally-aerial-shots=N` (with `--hl-shot-dir`) save pictures of the first replays and aerial shots.

**Snow ruts.** `RallyView.Spray.cs` lays two fading rut strips behind the rear wheels in snow and mud, one every 1.5 m (`RallySprayFx.Rut`, a pooled MultiMesh, the snow tint pale blue). A rut starts afresh when a kart leaves the 80 m spray range, goes down, flies or respawns, and a step longer than 4 m (`RutMaxGap`) is never laid as one strip. Before, a kart that came back into range kept its last rut point, and the next strip ran from there in a straight line: a long, noisy, pale blue streak across the asphalt (34 m in one test run), half buried in the road and staying for its 8 to 16 s life. A front wheel spraying in a drift also reset the rear ruts (both used index `w % 2`). Test switches: `--rally-leader-cam` keeps the live picture on the "Leader" chase rig behind the race leader; with `--rally-leader-shots=DIR` it saves `leader_NNN.png` every 0.5 s from 8 s in (240 at most; run with `--autoplay-humans=0 --hl-off`).

**Camera occlusion.** `rally_occlude.gdshaderinc` (global uniforms `rally_cam`, `rally_subject`, set by `RallyOcclusion`) dissolves props, decor and landmarks between the TV camera and its subject, and anything within 8 m of the lens, in a screen-door dither (not the road, not in shadow passes, not in split screen). The ground (terrain `rally_snow`, the road layer: decks and verges; `occlude_ground`) never dissolves below the sight line, only where it rises above the line from the lens to the subject (a crest, a drift, another road's deck), and then to semi-transparent at most (0.28), like the tunnel hills. The director camera is also kept 1.5 m above the terrain and out of a tunnel's hill, and so are the replay and inset cameras (`AboveGround`; before, a replay rig only kept 1.2 m over the track's lowest point). A replay sets the two uniforms from its own lens and the replayed kart (before, it kept the live lens's, so a fir beside a side-by-side replay camera stayed solid and filled the picture). No blown-out glare on ice: the huge white blob a lens looking down at the right angle (the helicopter) saw on glossy ice was the sun's (the moon's at night) direct GGX highlight on near-mirror surfaces (roughness about 0.1); an A/B with the light's specular at 0 removed it, while the lamps, the headlights and the reflection sky's disc made no difference. Fix: `rally_world` floors non-metal roughness at 0.22 and the sun/moon's `light_specular` is 0.2 (a glint remains). The sun is also light only (`SkyMode.LightOnly`, no disc in the reflection sky; the sky on screen is the `mg_sky` dome). Test switches: `--rally-sun-spec=X`, `--rally-sky-disc`, `--rally-no-headlights`. `--rally-occ-check` logs the share of frames in which the ground hides the subject (0.0 % on Toyland) and the subject height per shot type.

**Framing.** Chase 6 to 8 m behind and 2.4 to 3 m up (fov 55), battle cams about 8 m back and 3 m up (fov 50), crash and orbit cams closer, the helicopter (live and highlight) 12 to 34 m up and 16 to 45 m back and to the side, about 37 degrees down, fov 56, rail and long-lens cams zoom to keep the kart about a fifth of the frame.

**Generic festive layer.** `RallyDressing.Ambient` adds lamp posts, string lights, two bands of firs (near rows and a forest), boughs, cottages, presents, snowmen, candy canes, bushes, rocks, flags and (section 0) a crowd to every section that does not already hint that kind.

Not done yet (see the report):

## Art assets

The kart, prop, trackside-decoration and Snow Globe models are Blender scripts under `assets-src/rally/` (see its README): six realistic
festive cars with a tintable `SLOT_BODY` paint and fixed livery, 12 Toyland props, 15 `deco_*` roadside pieces, 14 Snow Globe pieces.
The track has no guard rails or walls; its edges are open and are dressed with snowbanks, firs, lamp posts, garlands and the other deco pieces.
Cars stay under 2500 vertices; other budgets are set per script. The models are not yet in `game\assets`.

### Santa's Workshop Run v2 (terrain-layered) and the phone

The default track was re-laid out (no factory decks: the road climbs and crosses over itself on terrain, a timber trestle and a stone arch). Phone data (`web/play/data/rally/`) and `web/test/rally-vectors.json` were regenerated with `tools/rally-phone`. `node web/test/rally-test.mjs` still reports parity failures on the main strip merge, which are not caused by the track: the JS port has no `boostStrip`/`slowStrip` yet (Toyland, untouched, fails the same way), and the JS physics lags the strip changes in the C# kart. Also `route_sugar` and `zone_jelly_slide` diverge on this track; re-check them once the strips are ported.

## Phone camera and kart effects

- The chase camera never sits inside the road behind it (`groundUnder` lifts it to 1.1 m over the highest road at or below the kart's
  head height) and stays under the roof in tunnels (`ce`). Trees, presents and landmarks are a separate chunked mesh
  (`meshes.props`) drawn with a screen-door dither fade (`uFade`, fully gone inside 2.5 m of the camera, opaque from 6.5 m), so a close
  prop never blocks the view; the road, kerbs and elements are not faded.
- Wheels (`kartfx.js` `WheelTracker`): four separate wheel draws per kart, spun by the speed along the kart's heading (rivals: from the
  change in position) and the front pair steered from the yaw rate (own kart the same way). Hub bar and tread stripe make the spin visible.
- Snow spray (`SnowSpray`): one pooled point-sprite draw call (160 particles at most), emitted per rear wheel pair by speed, surface
  (snow 1, deep snow 1.4, road 0.3, ice 0.3, oil/jelly 0) and slip (drift or hard steering), own kart plus the 4 nearest rivals within 60 m.
  Cost is one `bufferSubData` and one `drawArrays` per frame whatever the field size.
- Measured under load (another session was running play tests on the machine; headless Edge, SwiftShader or iGPU as available): the HUD
  line showed `draw 0.4 to 0.6 ms` JS time per frame for Santa with 12 karts. Draw counts and vertices are in `renderer.stats()`
  (`chunks`, `propChunks`, `tris`, `verts`, `spray`). No timing-based test was changed.

**Built assets (status from the art pass):**

Cars are realistic karts of about 4500 to 4900 vertices (LOD about 1500); other budgets are set per script. All assets are photo-textured (CC0 PBR) and the GLBs are in `game/assets/minigames/rally/` with shared external textures in `textures/lib/` (44 MB total).

Santa's Workshop Run props (70 `wk_*` pieces: Santa landmark parts, workshop, factory machines, hazards, buildings, signs, portals, layered terrain such as embankments, cliffs, ice cave, trestle and arch bridges, firs with LODs) are listed with status in `docs/RALLY_PROPS.md`; the name registry is `assets-src/rally/props_manifest.json`.
Cars carry NO baked driver: place the player avatar (about 1 unit tall) with its hip at the `DriverSeat` empty and hands on `SteeringGrip`. Wheels are separate `Wheel_FL/FR/RL/RR` objects (origin at the axle, spin about local X; radius per car in the manifest) with `Steer_FL/FR` pivots. The body tint is the `TintMix` colour on the `SLOT_BODY` material.

## Rally TV dressing notes (rally-tv-3)

- Karts: textured near body plus four `Wheel_*` meshes (spin and steer from `KartRig`), flat `_lod` body beyond 38 m, team tint on the SLOT_BODY paint map. Drivers sit on `DriverSeat`.
- Props: `RallyProps.Alias` maps the sim's names to the `wk_*` art set; Santa is seven pieces on one origin; firs have `_b/_c/_lit` variants and `_lod` far models (near range 26-44 m by height).
- Surfaces: eight ambientCG layers in `surf_*.webp` (lossy sources, VRAM-compressed on import) plus Rock030 as three single textures (layer 8, `RallySurfaces.Rock`). Licences: `textures/LICENSES.md`.
- Tunnels and galleries: outer faces are Rock030 strata with snow ledges (`RockSkin`), interiors are brick courses; no flat painted walls.
- Item boxes (`RallyItemBoxes.cs`, phone `rallyboxes.js`): Blender presents `rally_itembox_0..6` (seven wrapping papers) and `rally_itembox_risky` (red and white, shortcuts), built by `assets-src/rally/rally_itembox_kit.py` (bevelled carton, overlapping lid, satin ribbons with thickness, looped bow, script-drawn paper prints with the CC0 paper and silk maps), installed by `install_itemboxes.ps1`. Every box (main loop, then each shortcut, the order of `RallyFrame.Ib`) sits on the road at its spot, tilted to the road normal, with a soft contact shadow; it only turns slowly about the normal. Down boxes come from the sim (`Ib`): a taken box bulges and shrinks with sparkles, a returning one pops in with an overshoot. One MultiMesh per style; dev close-ups: `--rally-boxshots=DIR`.
- Debug switches: `--rally-hide=<node path part>`, `--rally-dump-big`, `--rally-tour-only=a,b`, `--rally-night=0|1`, `--rally-dusk=0..1`, `--rally-track=<id>`; server: `--rally-time=day|sunset|night` (also passed on by the TV).
- Scenery screenshots: `--rally-spots=DIR` places fixed cameras on the off-road trails, the ice patches and the tunnel mouths and shoots (HUD hidden) when a kart drives through; `--rally-spots-only=a,b` filters by label, `--rally-spots-max=N` (default 3) caps shots per spot. Labels: `crit_<kind>_bank` and `crit_<kind>_ahead` for each critter (shot while a kart is near it), `overview_bells|ridge|workshop` for high views over the new stretch, `tun…` for the tunnel mouths. With `--seed=N` the same moments repeat in each language.

## Time of day (day, sunset run, night)

Host setting `rallyTimeOfDay` (TV settings, Rally section, under laps): **Random** (default; day, sunset run or night with equal odds from the
seed), **Day**, **Sunset run**, **Night**. `--rally-time=day|sunset|night` on the server (or the TV) sets it; the old `--rally-night` still
forces plain day or night in the view, and `RallyOptions.Night` still decides when `RandomVariant` is off and `TimeOfDay` is Random. The
mirrored track keeps its own 50/50. Pick: `JingleRally.PickVariant` (`JingleRally.Dusk.cs`), `Random(seed ^ 0x5DEECE6)`: mirror first, then
day/sunset/night.

**Sunset run.** The light follows the race distance evenly, the same for 1 to 5 laps: the start is the afternoon, half distance golden hour
(low warm sun, long shadows, orange and pink sky, warmer fog), and the last quarter night (dark sky, stars, track lamps, lanterns and kart
headlights). The sim computes it from the leader's share of the race distance f = metres / (laps x lap length) (`DuskTarget`, smooth and
monotonic): (f / 0.72)², i.e. about 0.12 at a quarter, 0.48 at half distance, the lamps from about 61 % and full night at 72 % (`DuskNightAt`);
only f matters, never the lap. `DuskStep` follows the target at most 0.06 per second (the curve asks at most 2.8 per race duration, so this only bites on races under about 46 s and on a leader's jumps) and never goes back,
so a leader who falls behind or respawns never turns the clock back. The lamps fade in between 0.72 and 0.92 (`LampLevel`); at 0.72 the sim
emits `lightsOn` once (not in practice) and the hosts say a line. Wire: `dk` byte 0..255 on the TV frame (every frame) and the phone view
(full messages, 20 ticks after a change of 2 or more, 3 ticks in every 60), sunset runs only.

- **TV** (`RallyAtmosphere`, `RallyView.Dusk.cs`, `RallyHeadlights`): four looks (day, golden hour, blue hour, night; the day and night ends
  are exactly the plain variants) blended for sun direction, colour and energy, procedural sky, the dome shader (`mg_sky` `sun_glow`: sun disc
  and a warm band toward it; off by default for other games), fog, ambient, glow, snow colours and flake tint. The shown value eases toward
  `dk` at 0.12/s and never goes back. Night lights reuse the night variant's: the omni pool (no shadows, no new shadow-casting lights) is
  scaled by the lamp level and hidden below 0.01, the shared prop materials' `emission_boost` and the glow strips' energy follow it.
  Headlights (night and sunset runs from 0.6..0.82): one MultiMesh of additive billboard flares plus one of additive ground pools, two draws.
  Sky updates are incremental and at most every 0.02 of the blend.
- **Phone** (`rallydusk.js`, `rally3d.js`): the same four looks for fog, sun, sun tint (`uSunC`), ambient, ground and spray; lamps and
  headlights are additive point sprites (`LampGlow`, one draw), also in the night variant. `models-view.html?golden`, `?dusknight`, `?dusk=X`.
- **Readability.** Karts keep their paint lit by the sun tint (never below the night look), headlights mark each kart at night, name tags are
  unchanged (unlit UI).
- **Cost** (laptop, Radeon 8060S iGPU, Toyland, 8 bots, director cut, 1600x900, `--rally-perf` GPU ms averaged over a race): day 3.5 ms,
  night 3.5 ms, sunset run 3.1 ms (another run: afternoon 4.5, golden hour 3.9, night 5.0 ms); 58..60 fps in all (capped at 60). The
  4-second samples swing 1.2..7 ms with the camera shot, so the variants are within noise of each other. The phone (headless Edge, ANGLE
  D3D11, Toyland, full models), frame cost mean / p95: day 4.9 / 9.9 ms, golden hour 5.5 / 9.6 ms, sunset run at night 6.7 / 10.6 ms, night variant 5.9 / 11.0 ms.
- Tests: `tests/PartyElephant.Tests/RallyTimeOfDayTests.cs`, `web/test/rally-test.mjs` (dk parsing, looks, easing).

## Santa's flyover (Rally and Pop)

Two or three times a race (Jingle Pop: about once a minute) Santa's sleigh flies a seeded path across the sky and drops presents. Never in
practice. Code: `SantaSky` (`src/PartyElephant.Core/Minigames/Common/SantaSky.cs`), `JingleRally.Santa.cs`, `JinglePop.Santa.cs`; phones
`web/play/js/santa.js` (+ `santa3d.js`); TV `game/src/Minigames/Shared/SantaFlyover.cs`.

- **Schedule.** Rally: 2 or 3 passes (seeded), the first 15..30 s after the start, the rest spread over the estimated race (laps x lap / 21 m/s)
  with a little jitter. A pass is skipped when the leader has less than 350 m to the flag or less than 20 s of the finish countdown is left.
  Pass 1 flies ahead of the middle of the field, pass 2 ahead of the leader, pass 3 ahead of the last kart. Pop: first pass 20..45 s in, then
  every 45..60 s, none in the last 18 s. Tests and tools: `RallyOptions.SantaAt` / `PopOptions.SantaAt` (seconds; also in practice), `Santa = false` turns it off.
- **Path.** Rally: the main loop's centreline from 40 m behind to 440 m ahead of the reference kart, sampled every 10 m, 24 m above the highest
  road within 20 m, its plan averaged over ±50 m (wide turns; a hairpin is cut across), one control point every 40 m on the wire (13), flown at
  32 m/s. The flown curve is `SantaCurve` (JS `santa.js`): the control points rounded off by four passes of Chaikin corner cutting
  (`SantaPath.Smooth`), arc-length parametrised, running on straight past either end; about 13 degrees of turn per 5 m at most on both tracks
  (test `Rally_santa_path_has_no_sharp_turns`). Drops are timed on that curve. Pop: a chord through the dome at a seeded angle, a little off centre, from 0.85 R to
  0.85 R, 13 m above the highest floor (+4 m in the middle), at least 8 s.
- **Presents.** 6 + players / 6 (6..12) per pass. Rally: spread over 180..400 m ahead of the reference kart in golden-ratio lanes; a spot is
  kept only on plain road for the present's whole life: ground at and 3 m either side, inside the road edge, no roof, no jump ramp, no element
  (strips allowed) within its reach + 4 m, timed ground (trapdoor, bridge) solid for its life, no other road above. Pop: along the chord with a
  lateral spread; topmost surface a plain floor (no lift, trapdoor, ice plate, element footprint, solid, carousel ring, item box within 3 m), inside
  the open zone at landing and at expiry minus 3 m. A present leaves the sleigh when it is nearest the landing spot, falls 1.5..2.5 s (seeded) and
  waits 20 s on the ground. The sleigh flies 44 m/s, faster than any kart, so at race pace (test
  `Rally_gifts_land_ahead_of_the_kart_the_pass_flies_for_at_race_pace`, 6 bots, Easy to Expert) the gifts land ahead of the kart its pass
  flies for and that kart reaches them before they expire.
- **Taking one.** Radius 1.9 m, height 1.8 m, after the landing tick; one per kart per 3 s (so one kart cannot sweep a drop). Rally: the gift
  box boost (1.4 s at 0.9) and haptic `boost`; Pop: an item exactly like an item box (a free slot needed). Everyone gets haptic `bell` (no buzz) when
  a pass starts.
- **Events.** `santaStart` (v = pass), `giftDrop` (v = present id), `santaEnd` (v = pass), `santaGift` (p = the taker, v = present id).
  Broadcast significance 0.7 / 0.3 with host lines `rally.santaStart`, `rally.santaGift`, `pop.santaStart`, `pop.santaGift`.
- **Wire.** `Sa` = `SantaWire {i, t0, t1, p, g}` on the TV frame (every frame; null = empty sky and road) and on the phone view: `i` pass in the
  sky (0 = none), `t0`/`t1` its ticks, `p` path x y z triples (control points of the flown curve, constant speed, `SantaCurve`), `g` 7 numbers per present that left the sleigh:
  id, x, y, z (landing), drop tick, land tick, expire tick. Phones get it on full messages, every 12th message and for 20 ticks after any change
  (absent = unchanged; an empty one = clear); Rally sends presents within 140 m only.
- **Phone.** `KartSim` picks presents up as the server does (after the substeps, same cooldown) so the boost is predicted; parity scenarios
  `santa_gifts*` in `rally-vectors.json` (`tools/rally-phone`). Banner `rally.santa` / `pop.santa`, `rally.santaGift`; the sleigh, falling presents
  under a ribbon parachute and landed ones are drawn in the 3D and 2D views.
- **Team as a chain** (TV and phone). The sleigh sits on the curve at its distance flown; every reindeer pair and Rudolph sit on the same curve
  their own distance further on (the glb's `Deer1..8` / `Rudolph` empties at 4.3, 6.8, 9.3, 11.8, 14.3 m x scale), each turned to the curve there
  (tangent over ±3 m, pitch, a bank into the turn), so the lead turns first and the others follow it one by one. The glb's static `Harness` is
  hidden; the gangline, traces and reins are drawn per frame between the posed groups (TV: leather tubes and brass bells with the glb's
  materials, `SantaFlyover.GlbTeam`; phone: stretched boxes, `santa3d.js GLB_TEAM` / `LIGHT_TEAM`, the full model through `models3d.fitTeam`).
- **TV.** `SantaFlyover` flies `sky_santa_sleigh.glb` (rally assets: origin at the sleigh, team 15.8 m ahead along glTF +Z, turned half a turn like the other art;
  clip `fly_loop` looped, sparkles from its `Trail` empty; `sky_santa_sleigh_lod.glb` beyond 120 m x the view's scale by visibility ranges) or a
  procedural sleigh with Santa, sack and five reindeer (Rudolph's nose glows); sparkle trail, presents (the gift box `wk_gift_box_boost`) tumbling under a ribbon parachute, snow puff and
  ring on landing, confetti when taken; presents fade (dithered transparency, the OcclusionMath rule) by a lens or on a camera's sight line,
  and `KeepOut` moves the broadcast and split cameras out of them; `santa_bells` loop on the sleigh (3D), `santa_hohoho` at the start and half way, a 3.4 s sky shot
  0.7 s after the start (a running replay, not the end reel, is cut short for it; never in split screen or after the end; kart tags hidden
  meanwhile), callout `mgScenes.*.santa`. `--santa-snap=DIR` saves the window during the sky shot and once two landed presents are in the live
  picture (`--autoplay --autoplay-humans=0` gives the broadcast director rather than split screen); with `--santa-follow` the sky shot holds the
  whole pass (over replays too) with the camera high above the team, and `santa_<game>_turn<n>_<tick>.png` are saved while it bends round a turn. Sounds are synthesized by `tools/audio` (`dotnet run -- sfx santa_hohoho santa_bells`).
