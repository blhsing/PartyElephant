# Jingle Pop arena format

One JSON file per arena, embedded like `toyland_circuit.json` (`src/PartyElephant.Core/Minigames/Pop/Data/`, resource `PartyElephant.Core.Pop.<file>`), loaded by `PopArenaLoader` (strict: unknown fields are errors), checked by `PopArenaValidator`, baked per player count by `PopArenaModel` (cached in `PopArenas.Model`). First arena: the Snow Globe (`snow_globe.json`). A second arena is a data-only addition (file, csproj line, id in `PopArenas.Ids`).

World: X right, Z down (north = -Z), Y up, heading 0 = north, clockwise positive.

## The layered landscape rule

Levels are natural terrain: snowy hills and plateaus, ice ledges, rock shelves, a frozen waterfall, log bridges, ramps cut into slopes. The floors are plowed asphalt (road grip) with snow banked at the glass; a few small clear ice patches (about 10 % of the core, four with a breakable ice plate in the middle) are the slippery hazard. An ice `disc` zone is not a circle: the sim, the TV and the phone all use its natural lobed outline (`PopOutline.ZoneContains`, radius 0.8..1.2 x r from a seed of the centre, the same area; popmodel.js `zoneContains`); the ice plates and the rink item stay sim discs and are only drawn with a 9 % wobble and chipped, frosted edges. No stacked floors, parking-garage ramps or pillar-supported platforms. Every raised floor, ramp and spiral has a `support` hint: `terrain`, `rock`, `ice`, `bridge` (a log span between two landforms, at most 2 per arena), `stack` (a pile of giant presents) or `cable` (the sleigh lift). The validator rejects raised ground without it and any id, note or material that mentions pillars, columns, stilts, legs, concrete, garages or lamp posts. Edges are open (karts fall); the only wall is the rim, at ground level. The arena stands outdoors in a winter landscape late in the afternoon (TV `PopEnvironment.cs` and `PopBackdrop.cs`, phone `skyGeo` in `pop3d.js`): a procedural sky with the low sun as the key light and a pale moon, a snow plain running from the rim to the horizon, fir belts, a village with lit windows and chimney smoke north-west of the hill, forested foothills and snowy peaks in fog. All of it is visual only and unreachable.

## Top level

`id, nameZh, nameEn, rings[], rim, spawnInset, spawnY, timeLimit, floors[], ramps[], spirals[], solids[], surfaceZones[], elements[], itemBoxes[], closings[], shakes[], shakeSeconds, landmarks[], dressing[], look{}`.

- `rings`: `{id, r, minPlayers}` ascending; ring 0 needs 1 player. The arena of a game is the largest ring whose `minPlayers` is reached (Snow Globe 34 / 62 / 88 for 1 / 9 / 21 players).
- `rim`: `{kind: wall|open, radius (0 = arena radius), height}`.
- Every object may carry `minPlayers` (and closings `maxPlayers`), `note`, and must carry `material` (a realistic PBR material hint, see POP_PROPS.md).

## Areas (floors, solids, zones, elements)

`shape` disc (`x z r`), rect (`x z hx hz heading`), ring (`x z r0 r1`).

- **floor**: `y`, `surface` (Rally surfaces), `block` (a floor above a lower one: karts below cannot drive into its footprint), `reach` (`ramp` must be reachable by the nav grid; `bounce`, `lift`, `none` are exempt), `level`, `support`, lift (`liftY, liftPeriod, liftPhase, liftDwell`), trap floor (`trapPeriod, trapOpen, trapPhase`).
- **ramp**: starts at `x z` (middle of the low edge), `heading`, `length`, `width`, `y0 y1`, slope at most 0.36, `support`.
- **spiral**: `cx cz radius width a0 sweep y0 y1` (sweep negative = anticlockwise, at most two turns), `support`.
- **solid**: `y0 y1`, `breakable` (a boosting or ramming kart smashes it), `spin` (turns about the arena centre), `gate` (id of a `switchPlate`: solid only while that gate is shut). Rect longest side at most 30 m; nothing may look like a fence or guard rail.
- **surfaceZone**: `surface`, `ymin ymax` (lower ground only, later zones win).
- **element**: `kind`, `y` (omitted: ground height), `values{}`.

Element kinds and values: `rotatingDisc` (omega 0.1..1.3), `icePlate` (r 2..8, breakAfter 3..30 crossings), `spinBlade` (length, omega, arms, thick, clear), `swingArm`, `snowballCannon` (speed, life, period, radius), `icicle` (period, warn, radius), `train` (radius, width, omega, cars, carLength, gap), `switchPlate` (shut, cooldown), `trapdoor` (period, open), `conveyor` (speed, cross), `press` (period, warn), `launchPad` (vy, push, boost), `drum` (vy), `boostStrip`, `slowStrip` (mult, dir; see RALLY.md), `giftBox` (respawn). Moving parts are pure functions of the element clock, so the TV and phone animate them from the data.

`itemBoxes`: `{id, x, z, y, spin, risky, minPlayers}`. `closings`: `{r, at (fraction of the match), warn, minPlayers, maxPlayers, kind cocoa|gates}`. `shakes`: fractions; `shakeSeconds`.
`landmarks`: `{id, kind, x, y, z, heading, height, note, material}`. `dressing`: `{kind, on (floor, zone, ring id or rim), density, spacing, heightMin, heightMax, material, note}`.
`look`: free text hints (sky, ambient, terrain, mood).

## Validator rules (all errors; tests in `PopArenaTests`)

Rings (core 20 m or more, widest at most 110 m); rim; time limit 60..600; closings ordered and shrinking for 1, 8, 9, 20, 21, 36 players, r at least 8; shakes 0.2 apart; unique ids; every object has a material; raised ground has a support hint and no pillar words; lifts, trap floors, ramps and spirals within ranges; solid and gate rules; element value ranges; per player count after baking: ramps lead somewhere, spawn ring on ground and clear of hazards, all `reach: ramp` floors reachable by the nav grid, item boxes reachable (at least a third as many as players), boost strips not aimed into the void, strips not overlapping, no boost or slow strip or slick surface patch filling the whole width of a path, ramp, bridge or corridor (a lane of normal surface one kart plus a margin wide, `ClearLane`, is always left; checked by flood-filling a fine grid round each patch with and without it), element ground present. Not in the validator (needs the built TV scene): nothing may reach into the train's swept envelope, checked by `PopArenaReview --pop-train-check` and the phone test in `web/test/pop-test.mjs`.

## Snow Globe numbers

Rings 34/62/88, 3 height layers (0, 4.5, 9) plus 5 m ice ledges and the 4.5 m frozen-falls shelf; 3 slope ramps, 1 summit path, a sleigh lift, a log bridge; 16 element kinds, 6 icicles, 2 cannons, 2 blades, nutcracker arm, train, 4 ice plates, 2 presses, 2 conveyors, 4 drums, chute, 3 boost and 2 slow strips; 73 item boxes (21 at 1 to 8 players, 40 at 9 to 20, 73 at 21 to 36). On the open driving lanes the boxes stand in short rows laid across the lane, 4 m apart (pickup reach 1.9 m, so a kart driving through takes one): rows of 3 in the core (6) and the middle ring (4), rows of 4 in the outer ring (7), all radial, across karts circling the arena; ids `p1a`, `p1b`, ... from the centre out. The carousel's 3 turning boxes and the boxes on raised ground (hill, summit, gift mound, ice ledges, falls shelf), in the maze, the factory and the drum field stay single.
