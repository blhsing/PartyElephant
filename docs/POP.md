# Jingle Pop 叮噹爆爆樂 (id `pop`)

Balloon battle on the shared kart (same cars and physics as Jingle Rally, see `docs/RALLY.md`). On by default like every minigame (`MinigameRegistry.All`; the kart games are `MinigameRegistry.OptIn = ["rally", "pop"]`),
1 to 36 players, shared TV screen, `ControlScheme.Drive`: tilt steers, A gas, B brake/reverse, A+B while steering drift, C item slot 1, E item slot 2, D talent
(the phone controls are the same as Jingle Rally's: docs/RALLY.md "Phone controls").
Code: `src/PartyElephant.Core/Minigames/Pop/` (`JinglePop.cs` core and wire records, `JinglePopItems.cs`, `JinglePopWorld.cs`, `JinglePopBots.cs`, `PopArena*.cs`, `PopNav.cs`).
Arena data: `docs/POP_ARENA.md`. Props and PBR materials: `docs/POP_PROPS.md`. Wire format: `docs/PROTOCOL.md` ("Jingle Pop").

## Rules as built

- **Balloons.** 3 each, at most 4. A pop costs one balloon, then 1.5 s (90 ticks) of invulnerability (blinking) and a 0.5 s pop spin. Start grace: 4 s of ghost (nobody can hit or be hit, karts pass through each other).
- **Falls and the closing zone ignore invulnerability and guards.** A fall costs a balloon, then the kart is carried back (about 2.5 s) with 1.5 s invulnerability and 1.5 s ghost.
- **Steal.** A ram steals when the rammer has the ram flag (Cocoa Turbo, Triple Cocoa, top-tier drift boost, Sugar Rush) and closes at more than 3.5 m/s: the victim loses one, the rammer gains one (up to 4; the victim still loses one at 4). A stomp (airborne, Vy below -2, at least 14 ticks of air, 0.25..3.4 m above, a hop or a drop of 1.2 m, closer than 1.9 m horizontally) steals the same way and bounces the stomper. Plain bumps steal nothing. A Tow Hook that reels its rival in steals when the two meet, whatever the closing speed (the guards and invulnerability still apply).
- **Guards.** Orbiting snowballs (one hit each, from the Triple Snowball item), the Bauble Shield (one hit, 8 s) block projectiles, bombs, gremlins and rams. The Mirror Star (6 s) sends projectile-type attacks back to the sender; a ram is not reflected. Holly Wreath (6 s): a kart that touches you pops, a gremlin that touches you is destroyed.
- **Knock-out.** The last balloon gone: 2 s knocked, then the kart is a **gremlin**: small (0.5 m), top 27 m/s, auto-accelerates, A/B/C dash (30 ticks, 3 s cooldown). On touching a living kart it bursts and pops one balloon (once per touch) and rests 4 s. A ram, an item hit or Holly destroys it (6 s out). Wound Up Key winds all gremlins down for 4 s. The bots keep at most 3 gremlins on one victim.
- **Ranking.** Survivors by balloons, then pops; knocked-out karts by the order they went out (later is better; same tick = ties broken by player index). Points through `Scoring.RoundPoints` (the party table).
- **End.** One kart left, or the time limit (arena 210 s; setting `popMinutes` 2..5 gives 120..300 s; `0` = arena default), hard cap 900 s. With one player the match ends when he is knocked out or the time runs out.
- **Closing zones.** Stages at fractions of the time limit (Snow Globe: r28 at 40 % for up to 8 players, r62 at 30 % for 21+, r34 at 50 % for 9+ (gates), r22 at 70 %, r14 at 88 %). A kart outside the open radius loses a balloon every 3 s (a warning bit and `Zw` count it down). Stages that would not shrink the arena are skipped.
- **The Shake.** At 20 % and 60 % of the match, 5 s: gravity x0.35, grip x0.5, a pull of 2.5 m/s2 to the centre, every item box resets and stays empty. On the TV it is a blizzard whirlwind out of the hills: a turning vortex of blown snow over the arena, swirling snowfall, a whitened sky and thicker air (the phone says "BLIZZARD!").
- **Practice.** No closings or Shake; knocked-out karts come back after 2 s with full balloons; the match never ends.
- **Quick reverse.** Brake from a standstill spins the kart 180 degrees (24 ticks).
- **Strips.** Boost and slow strips are the shared elements of `docs/RALLY.md` ("Speed strips"); in Pop the strip direction is the element's heading and there are 3 boost, 2 slow in the Snow Globe. Event `strip`, state `St`.
- **Kart contact (no damage).** Karts are rigid bodies (`KartContact`, shared with Rally): a rounded box of the car's footprint, mass and yaw inertia, restitution 0.38, Coulomb friction 0.45, sequential impulses plus position projection, so karts never overlap (measured: 36-kart pack worst 0.35 cm) and the heavier or faster kart shoves the other further (a heavy car into a light one: 14.4 against 6.3 m/s). Bumps pop nothing; only a ram with the ram flag steals (above). Ghosts pass through; karts more than 1.5 m apart in height do not meet. A hit above 8 m/s ends a drift; `bump` above 3.5 m/s closing. Gremlins are a small circle (0.5 m, mass 0.4) in the same solve.
- **Kart bodies.** Pitch, roll, two-wheel lift, flights and roll-overs (`KartBody`, docs/RALLY.md "Kart contact and kart bodies"): a T-bone by a heavier kart rolls a light one, a fast hit on a step lip (0.4 m at 26 m/s, at an angle) can too; a rolled kart tumbles as a rigid box and rights itself after 1 s at rest (`flip`, `righting`, `upright`; state `Tb`); no balloon is lost. A kart rolled into a pit falls as usual.
- **The train is solid, not a hazard.** Each car is a kinematic box on its track (infinite mass): it shoves, spins and can roll a kart (side hit at 10 m/s: about 9.9 m/s and 3.9 rad/s), never pops a balloon (event `train` above 2.5 m/s). A kart pinched between a car and a wall or another car is moved to the nearest free spot. Gremlins are shoved too (no event). Before: a touch was `HazardHit` (a balloon, speed x0.55, a spin stun and a 6 m/s launch).
- **The arms are solid.** Each arm of a spinning blade and the nutcracker's swinging arm is a kinematic capsule (`JinglePop.ArmCapsules`): from the pivot to the arm's end, radius `ArmRadius` = max(0.25, 0.7 x `thick`) (the arena's blades 0.49 m, the nutcracker 0.63 m), the round end reaching past the tip like the drawn knob, moving with the arm (`ArmRate`: the blade's `omega`, the swing's derivative). A kart or a gremlin in its height range (below `clear`) is pushed out along the contact normal and given the arm's speed at the contact point every tick it touches (a shove with a little spin and a bump haptic); the hazard penalty (`HazardHit`: a balloon or a 20-tick stun when protected) still comes once per `HazardCd`, on contact or within the old `ArmHits` reach; gremlins get the shove only. The train and the arms are projected last, so a kart never stays inside one; a kart pinched between one and the scenery is carried to the nearest free spot (at the arm's speed where the kart is). Measured (`PopArmTests`, the arena's three arms at their real size, a parked kart and a parked gremlin, across and along the arm): shoved 4 to 11 m at 5 to 16 m/s on every pass, worst overlap after a tick 0.19 cm. The TV draws the blade arms (`BladeArms`) and the nutcracker's arm (`NutcrackerArm`, a sleeve and glove at world scale, pivot 1 m up as the blades) at exactly the capsule's thickness; the phone (`pop3d.js`) the same width with the round end. Presses, icicles and cannon balls stay penalties only (they come down from above or fly through: nothing to push out of sideways); the carousel and other turning solids were already solid scenery that turns (`PopScenery`, spin velocity).
- **Wedged karts.** A kart turned across the gap between two pieces of scenery (two rim fir trunks about 2 m apart) cannot be pushed out by the translation-only projection; `JinglePop.Unwedge` (and `popkart.js _unwedge`) then moves it to the nearest free spot inside the rim, back out along the summed contact normals first.
- **Solid world.** `PopScenery` (built from the arena data, mirrored in `popmodel.js`) makes everything with a footprint solid for karts and gremlins, with the same contact (slide or bounce, no damage): solids (trees, poles, maze walls, boulders), raised ground that is too high to step onto (`StepUp` 0.42 m, judged where the kart touches it: on a ramp the kart's own slope counts, so a ramp leads onto its hill: hill and plateau sides, block floors, the sides of ramps and the spiral, with a 0.7 m skirt where the TV terrain blends the step), the gift-mound banks around stacked floors, the landmarks (tunnel jambs, the elf workshop) and the dressing. A kart on the ramp or on top drives on; the train's cutting stays open. Smashable solids still break to a ram or boost. Spawns, respawns and gremlins are placed only where `PopScenery.Blocked` is false (a start slot covered by a hill or a prop slides along the ring; gremlins come back 6 m in from the rim, inside the band of dressing). Measured: a kart driven at 25 m/s into the hill side stops 1.2 m off its face and bounces back at 9.6 m/s (overlap 0.1 cm); 16 bots and their gremlins for 90 s, worst overlap 0.8 cm; placements 0 to 0.8 cm.
- **Dressing.** `PopDecor` (Core) places the arena dressing from the arena model, deterministically per player-count band (the old TV scatter, `Random(77)` included, moved into the sim): the rim firs (a lantern in some), boulders, gift stacks and snowmen, the cottages and the bakery at the rim of the 88 m ring, the pines behind the hill and the decorated trees at the pond shore. Each is a `PopScenery` item, so karts, gremlins, bots (`Blocked`, `PopNav`) and placements meet it like any solid: a tree by its trunk only (a disc of 0.3 to 0.56 m, scaled with the tree, up to 85 % of its height; the canopy is not solid), a snowman by its bottom ball (0.94 m), a gift stack (1.78 x 1.87 m), a boulder (its fitted box less the rounded flanks) and a house (cottage 6.8 x 5.5 m, bakery 10.5 x 7.5 m) by their footprints. Placement keeps off raised or hard ground, ramps and their 10 m run-up, the spiral, the lane 20 m past a boost strip, elements, item boxes (2.5 m), the TV camera spots' near cones, and the train's corridor (`PopDecor.NearTrack`, the TV's rule: the track bed's half width and 0.4 m, 3 m more, and the prop's own reach, 2.4 m x scale for a fir's canopy and 1.6 m x scale for the rest; the hill pines go back past it, or are dropped at the glass). The TV leaves nothing the sim meets out of the scene (a solid it did not draw would be an invisible wall): the solids, the gift mound's bank and the dressing keep out of the train's envelope themselves (`PopScenery.TrainEnvelopeHalf`, 3.3 m either side of the track's centre line, 0.6 to 6.4 m up; `PopTrainClearanceTests`), the TV draws the ridge rocks within their solid and leaves out only presents beyond the mound's bank, and the review's train check (`--pop-train-check`) fails when the art's envelope outgrows the sim's or anything drawn reaches into it. In the 62 m ring the track runs 4 m inside the glass and the corridor covers the whole rim, so that ring has no dressing. A prop that would leave a slot narrower than a kart (2.4 m) against other scenery is left out. Counts: 34 m ring 23 props (13 firs, 2 boulders, 5 gift stacks, 3 snowmen), 62 m ring none, 88 m ring 145 (85 firs, 22 boulders, 13 gift stacks, 11 snowmen, 8 cottages, 6 pines). The TV draws exactly this list (`PopLandmarks.BuildDressing`, `BuildRimHouses`; only the height comes from its terrain); the phone gets it in the arena JSON (`decor`: per band of `minPlayers`, written by `tools/pop-phone`), collides with it in `popmodel.js` and draws it in `pop3d.js`.
- **Slopes, steps and ledges.** A grounded kart steps onto a surface at most `StepUp` 0.42 m above it (the carousel deck, 0.40 m, is the tallest deliberate step) and never onto a ramp or spiral steeper than `MaxClimbGrade` 0.78 (38 degrees) along its move: those are walls (`PopArenaModel.Blocks`, `JinglePop.WallStop`: the kart is put back, slides along the face and bounces off it losing speed, a bump haptic above 2.5 m/s). Uphill gravity slows a kart and downhill speeds it (`SlopePull` 0.6, as in Rally). A kart whose ground falls away by more than `DropOff` 0.35 m leaves it and falls (airborne), and an airborne kart lands only on a surface at most `LandReach` 0.3 m above it. Bots plan only links a kart can drive (`PopNav`), and their lines and the gremlins avoid steep faces. The TV draws a grounded kart on the terrain mesh only where the mesh is no steeper than the climb limit (`PopTerrain.RideMaxGrade`), so a kart against a hill is never drawn riding up its face. Tests: `PopSlopeTests`.

### Items (two slots: button C uses slot 1, E slot 2; box respawn 2 s; roulette 1 s)

Item boxes stand in short rows of 3 (4 in the outer ring), 4 m apart, laid across the main lanes (radially: the karts mostly circle the bowl), so
a kart driving through a row takes one box: a box is taken only when the kart's body touches it (its footprint turned with it, within
`JinglePop.BoxTouchRadius` 0.8 m of the box centre: the drawn 1.5 m carton's half size; the Mistletoe Magnet still pulls from 14 m), so a kart driving
between two boxes takes neither; the carousel's three and the raised or risky boxes (hill, summit, gift mound, ice ledges, falls shelf,
the maze) stay single. 21 boxes for 1 to 8 players, 40 for 9 to 20, 73 for 21 to 36. A taken box is back after 2 s (`JinglePop.BoxRespawnTicks`).

**Throwing is the everyday way to pop a balloon.** The Snowball (one charge) is about a third of all draws. C throws it forward at 38 m/s plus
0.3 of the kart's own speed along the throw, for 40 m (`SnowballSpeed`, `SnowballRange`; about 1 s); while the kart brakes (B held without A) it
is thrown **backward**, at a chaser. Aim assist: the nearest standing rival inside 12 degrees of the throw and within 40 m (`SnowballAssist`) pulls
the throw onto where it will be (leading it; the turn is capped at 1.5 times the cone). The ball bounces once off a wall (the glass rim, a solid,
or anything else that stops a kart: raised ground, landmarks, the dressing; mirrored about the wall's normal), and the next wall ends it; it
follows the ground up a ramp, flies level off a ledge and is gone after a third of a second over the void. The first kart it touches (swept along
its path, so a fast closing chaser is not skipped; never its thrower) is hit (cause 1): the guards apply as for every projectile (Mirror Star
sends it back, an orbiting snowball or the Bauble Shield blocks it, invulnerability and ghosts ignore it), a pop only, no steal. A gremlin it
touches is destroyed. The Triple Snowball's C fires one of its three orbiting balls the same way. The phone's ringed target (`Tg`) is the aim
assist's pick while a snowball is ready.

`C` uses slot 1 when it holds a ready item, otherwise slot 2 (the bots, the item test and old phones press only C); `E` uses slot 2 only and does
nothing while it is empty or in its roulette. After slot 1 is used up, slot 2 moves into slot 1 (as before). A gremlin dashes with A, B, C or E.
The phone shows both slots top left (for the left thumb: the right one holds the gas) and sends C only while slot 1 holds a ready item (`popdrive.js slotButtons`).

Odds are weights, columns = balloons 3 to 4 / 2 / 1 (trailing karts get defence and comeback items). Wind-up Key only exists while a gremlin is out.
Column totals 148 / 180 / 218 without the key (152 / 185 / 224 with it): the Snowball is 33.8 / 33.3 / 33.0 % of the draws (32.9 / 32.4 / 32.1 %
with a gremlin out), the Triple Snowball 9.5 / 5.6 / 2.8 % (`MinigamePopSnowballTests`).

| id | item | 3-4 | 2 | 1 | Effect |
|---|---|---|---|---|---|
| 16 | Snowball | 50 | 60 | 72 | one throw (backward while braking), 38 m/s, 40 m, 12 degree assist, bounces once off a wall, pops what it hits |
| 0 | Cocoa Turbo | 14 | 12 | 8 | 1.2 s boost with the ram flag |
| 1 | Triple Cocoa | 4 | 8 | 12 | three charges of 0.8 s ram boost |
| 2 | Triple Snowball | 14 | 10 | 6 | 3 orbit and block; C throws one as a Snowball |
| 3 | Robin | 6 | 10 | 14 | homing bird (turns 3.4 rad/s, 5 s); a hop dodges it |
| 4 | Present Bomb | 10 | 10 | 8 | dropped behind; goes off after 2 s or when stepped on; 6 m blast |
| 5 | Eggnog Slick | 10 | 8 | 6 | puddle (10 s): spin-out, grip loss |
| 6 | Fruitcake | 8 | 6 | 4 | rolling heavy, pops what it touches, passes through |
| 7 | Bauble Shield | 3 | 8 | 16 | absorbs one hit (8 s) |
| 8 | Mirror Star | 2 | 5 | 12 | reflects projectile attacks (6 s) |
| 9 | Jack-in-the-Box | 8 | 8 | 10 | trap armed after 1 s, springs on a kart, pops it |
| 10 | Holly Wreath | 5 | 8 | 12 | touch-pop aura (6 s) |
| 11 | Spare Balloon | 0 | 6 | 10 | inflate 3 s (slowed to 0.6), restarted by any hit |
| 12 | Firecrackers | 6 | 8 | 8 | a 16 m string goes off after 0.5 s and pops all along it |
| 13 | Mistletoe Magnet | 5 | 6 | 8 | item boxes pull in from 14 m (8 s) |
| 14 | Wind-Up Key | 4 | 5 | 6 | winds all gremlins down 4 s (only rolled while one is out; with none left it winds the user's own kart: a 1 s dash) |
| 15 | Snow Cannon | 3 | 7 | 12 | three charges, fast heavy ball, short range |

Item pick is deterministic: `Trait(kart, 0x17E3 + pickupSeq * 977)`.

### Talents (button D, recharge 40 s)

The six talents are shared with Jingle Rally (`Common/KartTalents.cs`; each player picks one before practice, docs/PROTOCOL.md "pick"; Rally's versions: docs/RALLY.md "Talents").

| talent | effect in Pop |
|---|---|
| Sugar Rush | 1.6 s boost at full strength with the ram flag (a ram steals). |
| Group Hug | The rivals within 14 m (not the caster, not ghosts) steer for 2 s toward the nearest **other** rival caught in the same hug, so they clump and bump into each other; the caster is never a target and stays free. A hug that caught one rival only makes it wobble. Two of them that touch closing faster than 1 m/s are shoved apart (3 m/s each) and wobble for 0.4 s (event `hugBump`); a plain bump, no steal. |
| Ice Rink | A 7.5 m patch of ice for 6 s at the kart (grip x0.25) that does not hurt its owner. |
| Tow Hook | An attack: the aimed rival (cone 0.5 rad, 40 m) is reeled in toward the tower for 1.1 s (45 m/s2 along the line up to a closing speed of 16 m/s, `TowReelMax`; the rope damps its sideways drift so it meets the tower), the tower keeps full control. When the two meet it counts as a ram by the tower: a steal under the normal rules (guards, invulnerability) whatever the closing speed. A ghost or invulnerable rival is still pulled but loses nothing. TV frame `tw` = the hooked rival, Fx 4096 on the rival. |
| Soot Cloud | Rivals within 12 m are sooted for 3 s (a smudge on the TV and on their phone; no effect on the physics). |
| Switcheroo | Instant swap of position, heading and motion with the aimed rival (cone 0.6 rad, 35 m); with none aimed, the nearest rival anywhere on the floor; no steal, no slowdown. With no rival standing at all (alone in practice) a 1 s dash forward (`TalentDashSeconds`). |

The talent recharges in 40 s. A charged talent **always fires** (a user pressed 大風吹 with nobody in its cone and nothing happened: the sim refused it and the button stayed full): the Tow Hook with nobody aimed takes the nearest rival within 40 m in any direction, else slings the kart on (a 1 s dash); the Switcheroo as above. Pressed while the kart is falling or carried back, the press is kept for 1 s (`TalentQueueTicks`) and used once it is back. Bots (not Easy) use them by simple rules: Group Hug and Soot Cloud with two rivals near, Tow Hook on a rival 12 to 40 m ahead in the cone.

### Scaling decision (36 players)

Rings: core r34 for 1 to 8 players, middle r62 for 9 to 20, full globe r88 for 21 to 36. More objects and 73 item boxes (in rows; 21 / 40 / 73 by ring) switch on with the rings (the box count is at least a third of the players). Gremlins are capped by the bots at 3 per victim, a pop gives 1.5 s of peace and a start grace of 4 s keeps the first seconds fair. Per-arena lobby splitting is not done; if play tests disagree the plan says to split into two globes with a final.

## Loose objects

The small physical things an item leaves on the floor are bodies (`JinglePop.Loose.cs` on the shared `Common/LooseBodies.cs`, the same module
as Rally's logs and presents, docs/RALLY.md "Loose props"): karts, the other bodies and thrown items shove them by the masses in the kart
contact solver; floor friction by surface (`RallyLooseProps.GroundFriction`: the cracked ice plates hardly hold anything); they sleep at rest.

- **Eggnog Slick bottle**: a light capsule (2.8 m x 0.62 m as drawn, mass 0.08 kart units) that skids and rolls away (0.15 of its sliding
  friction across its length); it starts where the TV used to draw it beside the spill (`BottleOffX/Z`, turned with the spill). The spill
  stays where it was dropped. Gone with the spill, or at once when it is pushed off the floor.
- **Present Bomb and Jack-in-the-Box**: boxes (mass 0.4 and 0.5) while they sit unarmed (the bomb for 0.6 s, the jack for 1 s): a kart
  or a snowball can shove them; once armed they stay where they lie (their trigger follows the body until then). One pushed off the floor:
  the bomb blows where it fell, the jack is lost.
- **Fixed**: everything else (dressing, solids, the gift-mound bank, elements); item boxes, gift boxes and Santa's presents stay pickups.
- **Scenery**: a body is held by the scenery as a kart is; a very light one (under 0.3) caught against it squirts out instead of pinning a
  kart. Snowballs (0.05), cannon balls (1) and the fruitcake (0.6) shove the bodies they run into.
- **Wire**: `PopProj` gains `bx by bz ba br` (the bottle's collider centre, art yaw and roll) and `ba` for an unarmed bomb or jack (its x, z
  are where the body lies); absent = no body. TV `PopProjectiles` (eased toward the pose), phone `pop3d.js` (`eggnogBottleGeo`).
- **Pool**: 32 slots (`LooseCapacity`), taken in order; deterministic. Tests: `PopLooseTests`.

## Bots

`BotInput` for all skill levels, nav grid `PopNav` (3 m cells, one node per level, BFS distance fields re-planned about every half second, hazards avoided, open edges kept 1.5 m away): hunt the weakest visible rival (balloons, invulnerability, shield and holly weigh in), flee when down to one balloon and a threat is within 32 m, fetch an item box while a slot is free, stay inside the next closing zone, use items by simple rules (aim cone, bomb when someone is behind; a Snowball is thrown at a rival in the 12 degree assist cone up to 36 m ahead, or backward (B on the throw tick) at a chaser within 22 m behind, and now and then at anyone roughly ahead; a Triple Snowball only on a good shot, 30 m ahead or 14 m behind; 1.2 to 2.5 s between two throws), use talents (not Easy), drive gremlins at the rival with the fewest gremlins on him. Easy lapses and noise more and uses items a third of the time; Expert has no noise.

Numbers (seed 3, Hard bots): 1 player 210 s (time limit); 12 players ended after 108 s with 38 pops (21 per minute); 36 players ended after 87 s with 118 pops (81 per minute), 35 knock-outs, 12 steals.
Item use (8 Hard bots, seeds 3 / 11 / 21 / 42, 90 s or the end): 75 / 48 / 60 / 48 uses, one use per 4.1 to 4.6 s of a living bot, an item held about 3 s before it is used (before the Snowball and the 3 s box rows: 24 / 23 / 32 / 51 uses, one per 6.8 to 13.6 s); test `Bots_use_their_items_often_in_an_eight_bot_match`.
Tick cost at 36 karts: 0.11 to 0.27 ms average (test budget 0.3 ms); bots about 0.3 ms for all 36.

## Events (frame `ev`, `q` = the other player)

`pop` (v = cause code), `elim` (v = cause), `steal` (v 1 ram, 2 stomp; p = thief, q = victim), `fall` (v cause), `respawn`, `block`, `shield`, `reflect`, `smash`, `boost`, `jump`, `landHard`, `item` (v item id, q = slot... see PROTOCOL), `itemUse`, `itemHit`, `bang`, `hazard`, `zoneWarn`, `zone`, `shake`, `shakeEnd`, `gate`, `gateShut`, `gateOpen`, `plateCrack`, `plateBreak`, `gift`, `pad`, `drum`, `strip`, `gremlin`, `gremlinBack`, `gremFell`, `gremKill`, `burst`, `ramGremlin`, `wound`, `inflate`, `talent` (v = talent index), `switch`, `tow` (p tower, q towed), `hugBump` (two Group Hug victims knocked into each other), `throw` (a snowball thrown: p thrower, q the aim assist's target or none, v 1 backward, 0 forward), `snowBounce` (p thrower, v projectile id: it bounced off a wall), `snowSplat` (p thrower, v projectile id: ended on its second wall), `snowHit` (p victim, q thrower, v bits 1 thrown backward, 2 after a bounce: a thrown snowball popped a balloon; comes with `itemHit` and `pop` cause 1), `end`, `bump` (closing speed; also a hit on the scenery), `train` (a train car shoved the kart), `flip`, `righting`, `upright` (roll-over, hop back, on its wheels), and Santa's flyover: `santaStart`, `giftDrop`, `santaEnd`, `santaGift` (a present taken: an item as from a box; docs/RALLY.md "Santa's flyover"), and `win` (p = the winner, v = seconds of the celebration: the result is decided, the winner cruises a clear circle on autopilot (a circle beyond a wall, as from a pocket of maze walls, only when a 1 m local grid finds the way round to it, which it then follows; a stall is its nose against something, not a wall beside it), nothing can pop, gremlins coast, then the match finishes; `PopOptions.CelebrateSeconds`, default 7, 0 = finish at once; frames carry `W` winner and `Cel` seconds left, the phone view `w`, `cel` and `me.ap` = server-driven autopilot).

Cause codes (`PopCause`): 1 snowball, 2 robin, 3 bomb, 4 firecracker, 5 holly, 6 fruitcake, 7 hazard, 8 zone, 9 fall, 10 gremlin, 11 ram, 12 stomp, 13 cannon.

Highlight mapping (`docs/BROADCAST_HIGHLIGHTS.md`): `pop` Pop, `elim` Elim, `steal` Steal, `itemUse` ItemUse, `itemHit` ItemHit (a snowball's through `snowHit` instead: weighted plain < long shot < backward or bank < both; the TV adds bit 4 for a throw of 25 m or more; callouts `snowBack`, `snowBank`, `snowTrick`, `snowLong` in `mgScenes.pop`), a bomb, cannon or stomp pop BigHit, `fall` Fall. The single Snowball's `itemUse` feeds no item camera; its `throw` does when it is backward or aimed at a rival (`PopView.Snowball.cs`). `EventFeed` scores them by cause (`PopSignificance`); template keys `pop.*` in `TemplateLines`. Good use of items and talents (a long-range or leader hit, a save, a reflect, a talent that pays off, an escape; a wasted throw for teasing) is judged from these events by `PlayJudge` (docs/BROADCAST_HIGHLIGHTS.md "Good plays").

## What the phone and TV helpers need

- Phone: `PopView` (docs/PROTOCOL.md): own kart in full, 12 nearest, far list every 12th message; item slots `It`, talent `Tal`/`Tc`, warnings `Wn`, zone `Zr/Zt/Zw`, strip `St`. The own-kart physics is the Rally predictor with `PopArenaModel.GroundAt` and the solids; the elements run on the element clock `Ck`.
- TV: `PopFrame`; arena from the embedded JSON (`PopArenas.GlobeJson()`), the clock `Ck` animates every moving part from the arena data (blades, arms, train, carousel, lifts, trapdoors). Broken plates `Br`, smashed solids `Sg`, shut gates `Gs`, projectiles `Pj`.
- Settings: `popMinutes` (0 or 2..5) and `popArena` (`snow-globe`); no settings-screen control yet.


## Phone side (built)

Files in `web/play/js`: `popscreen.js` (drive screen: the shared drive controls of `drivepad.js` with the two item slots (C, E) and the talent (D), HUD, radar ring, haptics), `popdrive.js` (view parser, `PopOthers`, predictor factory), `popmodel.js` and `popkart.js` (JS port of `PopArenaModel`/`PopGeom` and of the own-kart physics), `pop3d.js` (chase camera on `gl3d.js`), `pop2d.js` (fallback, also `?no3d`). The arena data is `web/play/data/pop/snow-globe.json`, written by `tools/pop-phone` (defaults filled, notes and materials stripped).

- **Screen.** Routed from `screens-game.js` and `controllers.js` for `pop` with the drive scheme. Controls: docs/RALLY.md "Phone controls" (turn the phone to steer with a level horizon, right half gas, left half brake, the two item slots and the smaller talent button top left). HUD: balloons (big, slot colour, flashing on the last), place and alive count and the settings gear top right, time left and the zone timer (under the slots), both item slots with their item, charges and name (slot 1 is the dash for a gremlin, slot 2 then empty), the talent (shown while the kart has one: dimmed with its border filling clockwise like a dial while it recharges, normal when ready; hidden for a gremlin or a knocked-out kart), status chips (shield, mirror, holly, orbit, hug, soot, invulnerable), spare-balloon progress, the closing-zone timer and the arrow to the centre, the Shake and zone and robin warnings, the knock-out and placement overlay, gremlin mode (auto gas, either slot dashes, no talent button). A radar ring of dots round the middle of the screen shows the rivals' bearing from your heading and their balloon count; there is no minimap. Kart tags are badge + name (the badge alone with `labelStyle` badge), as on the TV. What lands on the own kart is drawn over the picture (`popfx.js` `PopScreenFx`): soot darkens it with smudges, a group hug glows pink with hearts, a hit flashes red, a tow streaks gold, a shield going up glows blue and breaking cracks white; `pop3d.js` adds bursts (hearts, soot, hook, shield shards) and ground marks under rivals a talent caught. Haptics come from view changes: pop, steal, hit, last balloon (three pulses), item use, Shake, zone warning, knock-out (patterns in `fx.js`). Strings are `pop.*` and `mg.pop.*` in `en.json` and `zh-TW.json`.
- **Prediction.** The Rally `Predictor` with `PopKartSim`: the server owns states 3, 4, 5, 6, 8 and 9 (fall, carried, knocked out, gone, gremlin out, wound), the phone predicts 0 to 2 and the gremlin (7). The server's world lists (`br`, `sg`, `gs`) and other players' ice rinks (`pj` type 9) are applied on every view. The sim shows the Shake, the rim, strips, pads, drums, conveyors, discs, hazards (blades, arms, cannons, icicles, trains, presses), gift boxes and smashable solids; hits by rivals and items, falls and the ice plate counter come from the server (snap or blend).
- **Parity** (`node web/test/pop-parity.mjs`, vectors from `tools/pop-phone`: `cd tools/pop-phone && dotnet run -c Release -- ../..`): ground, surface and element probes are exact (about 5e-6 m); mean position error over 65 / 111 / 142 scripted drives (1 / 12 / 36 players) is 0.068 / 0.047 / 0.042 m. Worst: the spinning poles (a 1 mm graze decides contact, float against double, about 1.2 m mean), long drifts and the spiral exit (2.7 to 4.6 m max). Hazard events land on the same tick within one.
- **Prediction under latency** (`node web/test/pop-test.mjs --report`, simulated server): shown kart against the server's truth, mean over five scenarios 0.16 m on a direct hotspot (rtt 24 ms) and 0.36 m on a relay (rtt 120 ms, jitter, 5 percent loss), p95 under 1.3 m; a 20 m miss snaps. Live against the dev server with bots the replay miss is 0.14 to 0.23 m.
- **Renderer numbers** (headless Edge, 844x390 at 2x, measured under load: another session was running on the machine): 12 players, 126 draws, 21.9 k vertices, JS 0.4 to 1.6 ms a frame; 36 players, 182 to 213 draws, 29 to 33 k vertices, JS 0.6 to 0.8 ms. The static arena is 6.0 k / 13.6 k / 23.3 k vertices for 1 / 12 / 36 players in 33 / 64 / 101 chunks (40 m cells, frustum and fog culled).
- **Core quirks copied for parity** (decisions for the TV and Core owners): `PopArenaModel.MakeRt` sets `Kind` and `Open` as `RallyElementRt.Build` does, so the nutcracker's arm swings and the trapdoor opens (the phone tests `armKind` the same way). The view has no ram flag, spin state or gremlin dash cooldown: the phone approximates them locally and the server corrects.

## TV side

Built as `PopView`; see `docs/POP_TV.md` (cameras, highlights, test hooks, music). The broadcast cameras keep the 24 m centre tree out of the shot (mount side, orbit round the kart, down under the branches, moving on, trackside spots) and the part of the tree that still stands between the camera and the filmed karts turns semi-transparent (a dithered window in its own shaders); see "The centre tree" there.

## Item play-test

A repeatable check that every item and talent reads on the TV and on the phone. `PopOptions.ItemTest` (server flag `--pop-itemtest`,
passed on by the TV; `JinglePop.ItemTest.cs`) turns a bot match into a script: every 5.5 s it picks a kart that has a use for the next item
(a target ahead for throws, a rival behind for traps, rivals near for group hug and soot, a gremlin for the wind-up key), gives it the item
or talent, announces it (`itemTest` event: p kart, v item or 100 + talent) and presses it a second later; bots use nothing else, karts have
4 balloons and the closings and the Shake are off so the match outlasts the 24 steps (the Snowball first, then step code 90 `snowballBack`: a Snowball thrown backward at a rival behind, the tester braking; `JinglePop.ItemTestName`) (`itemTestRepick`, `itemTestSkip` when no kart fits).

- TV: `tools/godot/run.ps1 -Tag it -GameArgs "--win --mute --dev --bots 12 --autoplay --autoplay-humans=0 --autoplay-games=pop --rounds 1 --pop-itemtest --it-shots=C:\tmp\it\run --quit-at=235"`.
  The director features the tester from the announcement to 3.4 s after the use (item camera; it looks back over the shoulder for a bomb,
  slick or jack-in-the-box) and the kart an item hit for 2 s; replays wait. `it<step>_<name>_<a|b|c>.png` are taken 0.25, 0.9 and 1.8 s after the
  use, `..._r<n><event>.png` 0.15 s after a result; each step logs an `[itemtest]` line (results, % of 3 s in frame). `--it-nofollow` leaves the
  director alone and only logs.
- Phone: `dotnet run --project tools/pop-itemtest -c Release -- .local/itemtest` runs the same script headless and records the phone views of the
  tester (and of a rival behind it and of the victims) around each use; with `node web/test/models-serve.mjs` running,
  `node web/test/pop-items-shots.mjs .local/itemtest/phone` replays them through `pop3d.js` in headless Chrome (`web/test/pop-items.html`)
  and writes one PNG per capture plus an `index.html`.

## Open questions

Ice Rink radius 7.5 m (the plan says only "a patch"); firecracker string can hit its owner only if he stays on it; the glass rim is a wall only at ground level (upper ledges are open edges); the "gates" closing stage is damage-only (the gate solids are separate); the second arena (toy factory) is not built.
