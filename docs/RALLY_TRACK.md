# Jingle Rally track format

How to write a track for Jingle Rally (叮噹飆車) as a JSON file. The loader is `RallyTrackLoader.Load(json)` in
`src/PartyElephant.Core/Minigames/Rally/RallyTrack.cs`; it parses, then runs the validator and throws a
`RallyTrackException` that lists **every** problem found. `RallyTrackLoader.TryLoad(json, out track, out errors)`
returns the list instead. Feed a track to the game with `new JingleRally { Options = new RallyOptions { Track = track } }`.
The built-in grey-box track is `ToylandCircuit.Create()` (`ToylandCircuit.cs`); `RallyTrackLoader.ToJson(...)` writes
any track back out, which is the quickest way to see a complete real file.

## Conventions

- Metres and radians. The ground plane is XZ, Y is up. Seen from above on the TV: +X is right, **-Z is up (north)**.
- Heading 0 points north (-Z) and turns clockwise: forward = (sin h, -cos h). A kart's right-hand side is (-fz, fx).
- A **lateral offset** `d` is measured from the centreline and is positive to the **right** of the direction of travel.
  `lateral` fields of respawns, item boxes and surface zones are fractions of the half width: -1 = left edge, +1 = right edge.
- **`u`** is a position along the centreline in control-point units: `u = 3` is `points[3]`, `u = 3.5` is halfway to
  `points[4]`. The loop wraps: `u = points.length` is `points[0]` again. The cars drive in the direction of rising `u`.
- JSON: camelCase names, enums as camelCase strings (`"ice"`), `//` comments and trailing commas are allowed, **unknown
  members are errors** (a typo is never silently ignored). Missing members take the defaults shown below.

## Members

| member | meaning |
|---|---|
| `version` | always `1` |
| `id`, `nameZh`, `nameEn` | `id`: letters, digits, `-`, `_`. Names are for the UI |
| `points[]` | the centreline: `x`, `y` (height, default 0), `z`, `w` (full road width, default 12), `bank` (radians, positive raises the right edge; the TV tilts the road with it, the physics ignores it) |
| `vergeMaxDistance` | distance from the centreline (m) where every verge ends (default 18, 8 to 40); beyond it the land (`RallyLand`, to about 20 m beside the road, or a snow bank; baked, not data), past that the kart is out of bounds and carried back |
| `sections[]` | consecutive pieces of the lap: `id`, `nameZh`, `nameEn`, `u0`, `u1`, `surface` (default `road`), `leftEdge`, `rightEdge` (**`verge` default**, `open`, and the old `wall`, `shoulder`), `vergeLimit` (m from the centreline; overrides `vergeMaxDistance` for the section), `vergeGround` (`snow` default, `grass`, `frozen`, `rock`: for the renderer), `dressing[]` (scenery hints, below), `shoulderWidth` (default 6 m, only for the old `shoulder` edge) |
| `surfaceZones[]` | patches that override the section surface: `u0`, `u1`, `surface`, `latMin`, `latMax` (default -1..1); none may close the whole road (rule 27) |
| `startU`, `grid` | the start/finish line, and the grid behind it: `columns` (1..4, default 3), `rowSpacing` (7.5), `columnSpacing` (5.5), `firstRowGap` (6) |
| `checkpoints[]` | `u`; a lap counts only when every checkpoint was passed (no shortcut by teleport or wrong way) |
| `respawns[]` | `u`, `lateral` (-0.8..0.8): where a fallen kart is put back, the last one passed |
| `itemBoxes[]` | `u`, `lateral`, `risky` (a box on a shortcut); data only until the item step |
| `ramps[]` | `u0`, `u1`, `pitch` (radians): the road climbs at `pitch` from `u0` to `u1` and then ends in a cliff of that height |
| `gaps[]` | `u0`, `u1` (whole control points): no road at all (a ravine); the kart must fly over it |

Surfaces: `road` (full grip), `snow` (0.72 grip, speed cap 0.8), `deepSnow` (0.62, cap 0.5; the car's off-road stat
softens both), `ice` (0.28 grip), `icing` (0.4 grip, a slick puddle; cap 0.95), `boost` (a pad: boost for 0.9 s).
**Edges (no guard rails).** The default edge is the **verge**: nothing is solid. Past the road edge the kart drives on a soft snow or
grass verge up to `vergeLimit` (or `vergeMaxDistance`) metres from the centreline, never less than 6 m beyond the road edge. The
verge has the surface `verge` (grip 0.55, top speed 0.62 of the road, extra drag 0.6 per second; the car's off-road stat gives back half
of the loss), so a kart that leaves the road settles at about 12 m/s (a Dasher) instead of stopping, and cutting a corner across it is
always slower than the road line. Beyond the verge the land (`RallyLand`) goes on where the scenery is open snow; past the verge and its land the kart is out of bounds (event `fell`, V = 1): the elf picks it up at once and carries it back to the
last respawn (no fall first), with no crash. Ravines (`gaps[]`) span the whole width including the verge. An
`open` edge is a real drop right at the road edge (Avalanche Pass keeps one on its right). The old edges still work: a `wall` edge is
solid at the road edge, a `shoulder` edge is deep snow for `shoulderWidth` metres and then a wall (Toyland no longer uses them).
Ramps, gaps and the surface of each section belong to the **centreline**: a gap spans the whole road width.

## Verge and dressing data for the TV

The renderer needs no new frame fields: it builds the scene from the track JSON (`trk` in the frame). What it reads for the sides of the road:

- `vergeMaxDistance`, and per section `leftEdge`, `rightEdge`, `vergeLimit`, `vergeGround`: where the drivable ground ends on each side.
  `RallyTrackModel.GroundExtent(pos)` gives the same numbers in code (metres from the centreline, left negative; +-infinity for an `open` edge) and
  `RallyTrackModel.VergeLimit(section, half)` the verge limit at a road half width. The verge is the same ground as the road, only softer: texture it
  as snow, grass, frozen shore or rock (`vergeGround`) and blend it into the road with a soft edge, never a kerb or a rail. Where the ground ends
  (the limit, or a gap, or an `open` edge) there is a real drop: a cliff, a ravine, a branch tip, the lake ice thinning to water.
- `dressing[]` of each section: optional scenery hints, one record per band: `kind` (free text; known kinds: `treeLine`, `lights`, `snowBank`,
  `lampPosts`, `lanterns`, `cottages`, `giftStacks`, `candyCanes`, `rocks`, `iceShore`, `bunting`, `flags`, `snowmen`, `bushes`, `crowd`, `boughs`,
  `garland`, `cliffLip`), `side` (`left`, `right`, `both`), `offset` (m from the road edge to the start of the band), `depth` (m), `density`
  (0..1), `spacing` (m between single props, 0 = scattered), `heightMin`/`heightMax` (m, 0 = art decides), `from`/`to` (the part of the section,
  0..1), `clearMargin` (m: nothing taller than a small bush closer to the road edge than this) and `note`. The sim ignores all of it. Bots and
  karts never collide with scenery: keep the band beside the road edge clear (`clearMargin`) so the verge reads as drivable and the racing line stays open.
- `Mirrored()` swaps `left` and `right` in every `dressing` side along with the edges.

The road between control points is a smooth spline (positions use chord-length Hermite, heights are flat across a gap), so
space points evenly (about 10 to 40 m apart) and put more of them in tight corners. Width and bank interpolate
smoothly between points. Put a ramp and its gap next to each other: ramp `u1` = gap `u0`, with a gap length that a car can
clear at full speed (the Toyland ski jump is a 12 m ramp at pitch 0.34 followed by a 16 m gap, landing at the same height).

## Validator rules

Each failed rule gives a message that names the member (`points[3].w: ...`). The rules, in the order they are checked:

1. `version` is 1. `id` is set and only letters, digits, `-`, `_`.
2. 8 to 400 control points; every number finite; `w` 6 to 40 m; `bank` within +-0.6 rad.
3. Neighbouring points 3 to 120 m apart, and no point is more than 3.5 times farther from one neighbour than the other.
4. Sections: at least one, unique non-empty ids, and they **tile 0 to N** without a hole or overlap (the first starts at 0,
   each starts where the previous ends, the last ends at N = number of points); `shoulderWidth` 0 to 30.
5. Surface zones: `0 <= u0 < u1 <= N` and `-1 <= latMin < latMax <= 1`.
6. `startU` in 0..N. Grid: 1 to 4 columns, `rowSpacing` 5 to 20, `columnSpacing` 3.5 to 12, `firstRowGap` 2 to 40.
7. Ramps: `pitch` 0.08 to 0.6, at least 6 m long, a lip at most 9 m high (length x tan(pitch)), no two overlap, and none overlaps a gap
   (a ramp must end where its gap starts).
8. Gaps: whole-number `u0`/`u1`, at most 80 m long, not overlapping each other.
9. Checkpoints: at least 3, strictly rising `u`, the first at least 8 m after the start line and the last at least 8 m before it,
   and never more than 260 m apart (measured around the lap, from the line).
10. Respawns: at least 1, `lateral` within +-0.8, the first within 40 m after the start line, never more than 220 m apart,
    none inside a gap. Item boxes: `lateral` -1..1, none inside a gap.
11. Lap length 300 to 4000 m.
12. The start grid (room for 36 karts: rows = ceil(36 / columns), length `firstRowGap + rows * rowSpacing` behind the line): solid ground
    (no gap), no open edge, road at least `(columns - 1) * columnSpacing + 5` m wide, flat to within 1.5 m, and straight (radius at least 120 m).
13. No self-overlap: two parts of the road more than 70 m apart along the lap must stay at least (half widths + 4 m) apart in plan, or at
    least 6 m apart in height (a bridge).
14. Verges: `vergeMaxDistance` and `vergeLimit` 8 to 40 m; `vergeGround` set; every `dressing` record has a `kind`, `side` left/right/both, `offset` 0 to 60,
    `depth` above 0 to 80, `density` 0 to 1, `spacing` 0 or more, `0 <= heightMin <= heightMax`, `0 <= from < to <= 1`, `clearMargin` 0 to 20.
    A verge may not reach the centre of a bend: on the inside of a bend the verge limit must be at least 1 m short of the radius of curvature.
15. A verge may not reach a different stretch of road: two parts of the lap more than 70 m apart must have centrelines at least
    (verge limit of one + half width of the other + 1 m) apart, unless they are 6 m or more apart in height.
16. Corner cuts: take any two points of the racing line up to 260 m apart and the straight chord between them. If the whole chord is ground
    (road or verge, no gap, no open edge) and is driven at the verge speed cap (0.62 of the road speed) off the road, it may not save more than
    3 m of road driving over the racing line (`RallyVerge.CutMarginMetres`, about 0.1 s). `RallyTrackValidator.MaxVergeCutGain` returns the best
    chord. On a circular bend the chord is never shorter than 0.637 of the arc, so any single bend passes; the rule catches S-bends and other
    places where two curves of the road nearly touch. The sim test `RallyVergeTests` also drives deliberate corner cuts and measures time.

A track that passes is also one the bots can drive: the racing-line planner keeps them 2.6 m inside the road edge (4.8 m from an open edge), so they stay on the road and never use the verge on purpose.

## Example

A 1.4 km rectangle with a slippery patch (the same file is loaded by a unit test, so it stays valid). It keeps a `wall` and a `shoulder` edge to show the old modes; leave `leftEdge`/`rightEdge` out to get verges:

```json
{
  "version": 1,
  "id": "example-rectangle",
  "nameZh": "範例長方形", "nameEn": "Example Rectangle",
  "points": [
    { "x": 0,     "z": 0,      "w": 20 }, { "x": 0,     "z": -40,    "w": 20 }, { "x": 0,     "z": -80,    "w": 20 },
    { "x": 0,     "z": -120,   "w": 16 }, { "x": 0,     "z": -160,   "w": 16 },
    { "x": 6.1,   "z": -190.6, "w": 16 }, { "x": 23.4,  "z": -216.6, "w": 16 }, { "x": 49.4,  "z": -233.9, "w": 16 },
    { "x": 80,    "z": -240,   "w": 16 }, { "x": 120,   "z": -240,   "w": 16 }, { "x": 160,   "z": -240,   "w": 16 },
    { "x": 200,   "z": -240,   "w": 16 }, { "x": 240,   "z": -240,   "w": 16 },
    { "x": 270.6, "z": -233.9, "w": 16 }, { "x": 296.6, "z": -216.6, "w": 16 }, { "x": 313.9, "z": -190.6, "w": 16 },
    { "x": 320,   "z": -160,   "w": 16 }, { "x": 320,   "z": -120,   "w": 16 }, { "x": 320,   "z": -80,    "w": 16 },
    { "x": 320,   "z": -40,    "w": 16 }, { "x": 320,   "z": 0,      "w": 16 }, { "x": 320,   "z": 40,     "w": 16 },
    { "x": 320,   "z": 80,     "w": 16 }, { "x": 320,   "z": 120,    "w": 16 },
    { "x": 313.9, "z": 150.6,  "w": 16 }, { "x": 296.6, "z": 176.6,  "w": 16 }, { "x": 270.6, "z": 193.9,  "w": 16 },
    { "x": 240,   "z": 200,    "w": 16 }, { "x": 200,   "z": 200,    "w": 16 }, { "x": 160,   "z": 200,    "w": 16 },
    { "x": 120,   "z": 200,    "w": 16 }, { "x": 80,    "z": 200,    "w": 16 },
    { "x": 49.4,  "z": 193.9,  "w": 16 }, { "x": 23.4,  "z": 176.6,  "w": 18 }, { "x": 6.1,   "z": 150.6,  "w": 20 },
    { "x": 0,     "z": 120,    "w": 20 }, { "x": 0,     "z": 80,     "w": 20 }, { "x": 0,     "z": 40,     "w": 20 }
  ],
  "sections": [
    { "id": "start", "nameZh": "起跑", "nameEn": "Start", "u0": 0, "u1": 8, "leftEdge": "wall", "rightEdge": "wall" },
    { "id": "loop", "nameZh": "繞圈", "nameEn": "Loop", "u0": 8, "u1": 38, "leftEdge": "shoulder", "rightEdge": "wall", "shoulderWidth": 5 }
  ],
  "surfaceZones": [ { "u0": 9, "u1": 11, "surface": "ice", "latMin": -1, "latMax": 0 } ],
  "startU": 0,
  "grid": { "columns": 3, "rowSpacing": 7.5, "columnSpacing": 5.5, "firstRowGap": 6 },
  "checkpoints": [ { "u": 3 }, { "u": 6 }, { "u": 9 }, { "u": 12 }, { "u": 15 }, { "u": 18 }, { "u": 21 }, { "u": 24 }, { "u": 27 }, { "u": 30 }, { "u": 33 } ],
  "respawns": [ { "u": 0.5, "lateral": 0 }, { "u": 4, "lateral": 0 }, { "u": 8, "lateral": 0 }, { "u": 12, "lateral": 0 }, { "u": 16, "lateral": 0 },
                { "u": 20, "lateral": 0 }, { "u": 24, "lateral": 0 }, { "u": 28, "lateral": 0 }, { "u": 32, "lateral": 0 }, { "u": 36, "lateral": 0 } ],
  "itemBoxes": [ { "u": 6, "lateral": -0.5 }, { "u": 6, "lateral": 0.5 } ]
}
```

## How Toyland Circuit is made

`ToylandCircuit.Create()` is a deterministic generator (the grey-box track used by the default `JingleRally` options and some tests; `Create(walled: true)` gives the old walled edges, which tests use for the wall and shoulder physics; the shipped hand-authored track is `Data/toyland_circuit.json`, see TOYLAND_CIRCUIT.md), not a hand-typed list. It lays the lap out as a turtle of straights and
arcs (section 1 to 8 of the plan: Gift Wrap, Gingerbread Lane, Candy Cane Curves, Frozen Lake, Toy Train Crossing, Ski Jump,
Avalanche Pass, the Great Tree), then solves the lengths of one free straight and the radius of the Great Tree spiral so that the
lap closes exactly. It writes the control points, the sections and the surfaces (icing puddles in Gingerbread Lane, a snow patch,
a boost pad on the lake exit), 13 checkpoints, 15 respawns, the item boxes, one ramp and two gaps (ski jump and
star jump). Use `RallyTrackLoader.ToJson(ToylandCircuit.Create())` as a starting point for your own track.

## Shortcuts (routes), multi-story roads, slopes, tunnels, elements

The track is **one clearly main road** (a closed loop, `points[]`, full width, smooth: what everyone sees as the lap) plus a **few optional
shortcuts**: narrower, riskier roads that leave the main road at one place and rejoin it further on. A shortcut saves time only when it is driven
well; a failed attempt (a missed jump, a hazard, a wait) costs more than the main road. Everything below is tuned and checked by
the validator, measured by `tools/rally_check`, and ported by the phone as listed in `RALLY.md` "Port notes".

### `routes[]` (shortcuts)

A route is an **open spline** with its own `points[]` (4 to 200, width at least 5 m), `sections[]` (tile `0..n-1` where `n` is its point count), `surfaceZones[]`,
`ramps[]`, `gaps[]`, `checkpoints[]`, `respawns[]`, `itemBoxes[]` (all in the route's own control-point units `0..n-1`; `elements[]` stay in the track list with `route` set).
Members: `id`, `nameZh`, `nameEn`, `kind` (free text: jump, tunnel, cave, mud, narrow, lake, alley ...), `sign` (text of the signpost the TV draws before the fork),
`fromU`, `toU` (main-loop control-point units: where it leaves and rejoins; `fromU < toU`, never across the start line), `risk` 0..1 (skill the shortcut asks for;
bots of lower skill rarely take it), `gainMin`, `gainMax` (seconds a skilled driver saves, within 0.8 to 6).

- The first point lies on the main road at `fromU` (within 0.8 of the half width of the centreline, heading within 35 deg, height within 0.8 m); the last point lies on the main road at `toU`.
- **Fair progress.** A kart on a route has its progress mapped onto the stretch of the main road the route replaces (`fromU..toU`), evenly along the route's length. A short route therefore
  gains no progress per metre; a lap is the same length of "progress" on every road. The route's length must be 0.45 to 2.6 times the stretch it replaces.
- **Gate checkpoints** are the track's `checkpoints[]`: they must lie **outside** every fork's stretch, so every route passes the same ones. Each route has its **own** checkpoints (at least 1, 8 m from the ends, at most
  200 m apart) and respawns (at least 1, the first within 60 m of the fork, at most 180 m apart). A kart that falls on a route is put back on the route (or before the fork if it had no respawn yet).
- **Mouths.** The first and last 46 m of a route overlap the main road. A kart is projected on the road whose surface it is on; in the mouths it changes road when it is clearly on the other one. Keep hazards, timed ground and gaps out of the mouths (validator).
- Elsewhere the route must keep clear of every other road: centrelines at least `verge reach of one + half width of the other + 1 m` apart (use `vergeLimit` to shrink verges where roads run side by side), or 6 m apart in height.
- **Time saving.** The validator estimates the lap time on the main stretch and on the route (the bots' speed profile, hills, boosts, waits at bridges and trapdoors, the cost of moving hazards) for a skilled and a sloppy driver:
  the skilled saving must lie in `gainMin..gainMax` (and in 0.8..6 s), and a sloppy driver (slower, plus `risk x 4.5 s` of failed attempts) must save at most 1 s and at most 0.6 of the skilled saving.
  `tools/rally_check routes` then measures it with forced-route bots.
- Mirrored tracks mirror the routes, their zones, respawns, elements and landmarks.

### Multi-story roads, slopes, banks

- Roads may cross above and below each other (`points[].y`): the main road crosses itself or a route with at least **6 m** of height between the roads (timber trestle or stone arch bridge over a glen, a tunnel under a hill, a spiral carved round a hill: terrain carries the road, never decks and pillars). The sim keeps a kart on the road piece it was on (so a kart under a bridge is never "on the bridge") and
  projects a kart that has just been put back (respawn, landing) onto the road at its own height. A kart that flies lands on whatever road it comes down on, a shortcut or the main road or the road below.
- **Slopes pull on the kart.** Along the road the kart gets `22 x 0.6 x slope` m/s^2 of gravity: 10 % uphill is -1.3 m/s^2 (measured by test `Slopes_pull_on_the_kart_...`: after 4 s with the gas held a Dasher reaches 24.5 m/s on a 10 % climb against 25.9 m/s flat, i.e. about 95 %), a downhill lets it run 1.3 s^-1 over its top speed (26.9 m/s, +4 %, at 10 % downhill) and
  coasting is faster (bots brake for corners at the bottom). Ramps do not count as slope. Keep sustained grades within +-15 %; steeper than 25 % is rejected.
- **Banks matter a little.** `points[].bank` (positive raises the right edge): turning into a road that rises on the outside gives up to +25 % lateral grip, the other way up to -20 %.

### Tunnels (sections)

`sections[].ceiling` = height of the roof above the road in metres (0 = open sky; otherwise 3.5 to 30; a kart is 1.3 m tall). `sections[].lights` = a hint for the renderers: `""`, `warm`, `cool`, `strobe`, `dark`.
A kart that jumps under a roof bumps it (event `roof`). The TV builds the tunnel (a tube or a hall, with lamps by `lights`), the phone may render darker. Tunnel rules: a ramp inside a tunnel needs a roof above its arc, a launch pad needs its apex + 3 m,
a boost ring `height + radius + 0.5` m, blades and arms at least 3.5 m.
`edges` in a tunnel section are normally `wall` (the tunnel wall) for a shortcut, `verge` is allowed.

### Surfaces (new)

`mud` (grip 0.55, speed cap 0.58, drag 0.55 /s), `slush` (0.5, 0.72, 0.3), `oil` (0.18, cap 1.0: an oil or jelly-bean spill, nearly ice), `jelly` (0.45, cap 0.5, drag 0.9: sticky jelly). The car's off-road stat softens mud, slush and jelly
(half of the cap loss, a quarter of the grip loss at 5), `oil` obeys the car's ice grip. Phone surface codes: 0 road, 1 snow, 2 deepSnow (also the verge), 3 ice, 4 icing, 5 boost, 7 mud, 8 slush, 9 oil, 10 jelly, 11 trail.

`trail` (grip 0.86, speed cap 0.95, no drag; the off-road stat softens it like mud): the unpaved surface of a hidden shortcut, a path
nobody would expect to be drivable. A section with surface `trail` names its look in `trail`: `dirt` (a rutted woodcutters' track,
puddles, logs and stones, a broken fence; its tunnels are timber-propped adits), `gravel` (a gravel track with a low fence), `snowmobile`
(packed snow with sled tracks and orange marker poles), `creek` (a frozen creek bed: a ribbon of clear ice between stony banks, reeds;
its tunnels are ice caves). No paint, kerbs, lamp posts or string lights; the edges fade raggedly into the snow. The first and last 46 m
of a route (its mouths, on top of the main road) count as `road`, so the surface never depends on which piece a kart is counted on.
A good line through a trail shortcut is still faster than the main road (rule 20).

### `elements[]`

One record per element: `kind`, `id`, `route` ("" = main road), `u0` (and `u1` for the kinds that span a stretch: *zone* kinds), `latMin`, `latMax` (-1..1, fractions of the half width: the lateral range of a zone, the position of a point element is the middle), `note`, `values`.
**All motion is a pure function of the clock `t` in seconds (`tick / 60`)**; `cycle(t, period, phase) = frac(t / period + phase)`. The C# functions are in `RallyElements.cs` and are what the TV and the phone port.

| kind | spans | values (default) | effect |
|---|---|---|---|
| `launchPad` | zone | `vy` 6..18 (10) m/s up, `boost` 0..1 (0.5), `boostSec` (0.8) | a grounded kart in the zone is thrown up at `vy` and boosted; event `pad`. A pad before a gap is a planned jump (validated like a ramp, approach 22 x (1 + 0.15 boost) m/s) |
| `boostRing` | point | `height` 1..14 (3) m above the road, `radius` 2..6 (3), `boost` (0.9), `boostSec` (1.2) | a kart within `radius` of the ring centre when it passes `u0` is boosted; event `ring`. Santa's aurora ring (12 m, radius 5.5, after the liftoff pad) is flown through by every class at every bot skill; karts cross 0.5 m below to 1.7 m above its centre at 38..57 m/s (test `RallyBoostRingTests`) |
| `conveyor` | zone | `speed` -14..14 (6) m/s along the road (negative = against), `cross` -6..6 (0) m/s to the right | carries a grounded kart: its position moves with the belt |
| `rotatingDisc` | point | `radius` 4..14 (7), `omega` +-0.15..1.3 (0.5) rad/s, clockwise seen from above when positive | carries a grounded kart tangentially (a turntable). It is part of the road |
| `movingPlatform` | zone = a gap | `length` 8..40 (10) m, `period` 3..20, `phase` | a platform slides back and forth in the gap (`gaps[]` must hold the same `u0`/`u1`): ground only under the platform; the kart rides along. Bots wait for the platform at the near edge |
| `drawbridge` | zone = a gap | `period` 4..24, `down` 0.3..0.85 (0.6) share of the cycle with the deck down, `phase` | the deck of the gap (`gaps[]` same `u0`/`u1`, at most 40 m) is down while `cycle < down`, else it is a ravine; the TV flashes warning lights for the last 1.2 s |
| `trapdoor` | zone | `period` 3..16, `open` 0.15..0.5 (0.35), `warn` >= 0.6 (1), `phase` | ground disappears while `cycle < open` (the floor swings open), lateral range at least 0.4 of the width |
| `spinBlade` | point | `length` 3..14 (5) m, `omega` +-0.8..4 (2.2) rad/s, `arms` 1..4 (2), `thick` (0.6), `baseAngle`, `phase`, `clear` (1.6) | candy-cane blades around a pivot at the element position: arm `a` ends at heading `roadHeading + baseAngle + omega t + 2pi phase + a 2pi / arms`; a grounded kart within `thick + 0.85` m of an arm is spun out (0.9 s, speed x 0.55), event `hit`, 1.25 s immunity. A kart higher than `clear` above the road passes over |
| `swingArm` | point | `length` 4..18 (5), `amp` 0.4..2 (1) rad, `period` 2..9 (3), `baseAngle` (+-pi/2 = across the road), `thick` (1.1), `phase`, `clear` | a pendulum arm (Santa's waving arm): angle `baseAngle + amp sin(2 pi (t / period + phase))`; same hit rule. Put the pivot on the road edge (`latMin` = `latMax` = -1 or 1) |
| `snowballCannon` | point | `side` +-1 (1: fires from the right), `period` 1.6..10 (3), `phase`, `speed` 8..30 (16) m/s, `life` (1.6) s, `radius` (0.9) | every `period` s a snowball flies across the road from the muzzle (`half + 1.6` m out) at `speed` for `life` s (at most one in flight); a kart it touches is spun out |
| `icicle` | point | `period` 2..12 (3), `warn` 0.8..period-0.4 (1.2), `radius` 1..4 (2.2), `phase` | for `warn` s a shadow grows on the road, then the icicle falls for 0.3 s (hits a kart in the circle), then rests |
| `giftBox` | point | `radius` 0.8..2.5 (1.3), `respawn` 0.5..30 (1) s | an item hazard on the road: a kart that touches it gets a seeded surprise: 40 % a boost (1.4 s), 30 % a spin-out, 30 % sticky tape (speed cap x 0.55 for 2.2 s); event `gift` (V = 1, 2, 3); the box is gone for `respawn` s (`JingleRally.GiftRespawnSeconds` 1 when not given), and a kart that opened one opens no other for 2 s (`GiftKartCooldownTicks`), so one left standing on it is not surprised every second |
| `boostStrip` | zone | `mult` 1.15..1.45 (1.3), `dir` +1 / -1 / 0 (1) | a speed-up strip (chevrons): while a grounded kart is on it (and the direction matches) its top speed becomes `mult` x the normal top speed and it is pushed up to it at once, throttle or not; it keeps the effect 0.5 s after leaving (afterglow). Event `strip` (V = 1), haptic `boost` 0.4. See "Speed strips" in RALLY.md |
| `slowStrip` | zone | `mult` 0.45..0.85 (0.65), `dir` (1) | syrup, slush or sticky tape: the top speed becomes `mult` x normal and speed above it bleeds off (5.5 /s); afterglow 0.3 s; a slow strip wins over a boost strip. Event `strip` (V = 2), haptic `bump` 0.3 |

Placement rules the validator checks: a hazard or trapdoor stands at least 22 m after any respawn of its road (a kart put back is not hit at once); no hazard or timed ground in a route mouth; blades and arms no longer than the road is wide + 6 m;
a snowball must cross the road (`life x speed >= width + 2`); a disc is no wider than the road; belts faster than 12 m/s no longer than 40 m; elements may not stand in a gap (except bridges and platforms, which need the matching gap).
Hazards are **timing puzzles**: bots of skill 0.45 and up slow down to slip through when their own forecast says they would be hit; weaker bots drive on and get hit sometimes.

#### Critters (`RallyCritters.cs`)

Living hazards: point elements (`u0`, `latMin` = `latMax` = 0 unless noted) whose beings are pure functions of the clock like every other element. Each has a telegraph of `warn` s before it acts; a kart it touches is spun out (the yeti's snow slows instead). Events: `critter` (telegraph starts, V = kind code), `hazard` (a kart is hit, V = kind code), `dodge` (a kart came within 1.5 m of touching a being and passed it untouched at speed), `roar` (the yeti). The phone runs the same functions (`web/play/js/rallycritters.js`).

| kind | values (default) | behaviour |
|---|---|---|
| `reindeerCrossing` | `count` 1..5 (3), `period` 6..30 (11), `speed` 2..9 (5.5) m/s, `warn` 0.8..3 (1.6), `phase` | a herd gathers at the left verge, then walks across the road in a file and rests on the far side; crossing lamps blink while it gathers |
| `penguinParade` | `count` 2..8 (5), `period` 8..40 (17), `speed` 1.2..4 (2.4), `warn` 0.8..3 (1.5) | the same, a waddling file of penguins |
| `toySoldiers` | `count` 2..8 (6), `period` 8..40 (16), `speed` 1.5..5 (2.8), `warn` 0.8..3 (1.6) | the same, a marching file (drum roll as the telegraph) |
| `snowmanRoller` | `side` +-1, `period` 3..14 (5.5), `warn` 0.6..3 (1.3), `speed` 5..16 (10), `radius` 0.8..1.6 (1.1), `slant` -0.6..0.6 (0.25) | the snowman on the verge winds up, then pushes a snowball that rolls across (growing to `radius`), slanted along the road by `slant` |
| `elfThrower` | `side` +-1, `period` 2..10 (3.4), `warn` 0.8..3 (1.25), `radius` 0.8..2 (1.3) | an elf on the verge lobs a present at a spot on the road (marked by a ring for `warn` s); it bursts there and hits a kart within `radius` |
| `yeti` | `side` +-1, `period` 6..30 (13), `warn` 1..3 (1.7), `hold` 1..8 (3.2) s, `cover` 0.2..0.7 (0.55), `u1` | the yeti roars, then snow slides across `cover` of the width over `u0..u1` for `hold` s and melts back; a kart in it is slowed like deep snow |
| `pendulumGate` | `period` 2.5..8 (3.6), `amp` 0.4..1.2 (0.95) rad, `length` 4..9 (7.6), `height` 7..12 (9.2), `radius` 0.8..1.8 (1.3) | a gate over the road swings a bauble across it; it must clear the road by 0.15 m and rise over a kart at the ends of its swing |

Validator (rule 23): value ranges as above; a herd's period leaves time to gather, cross and rest; a snowball's period leaves its wind-up and roll; the yeti's snow leaves a clear lane of at least 3 m; the bauble misses its posts; critters stand at least 30 m apart (one puzzle at a time) and on solid road (no gap within 10 m). Trees and props keep out of each critter's footprint (`RallyCritters.Footprint`, used by `RallyObstacles` and the TV dressing). Bots see the beings ahead and pick an offset clear of them, with a reaction lag and a hit test that grow worse with lower skill, so Easy bots get hit more than twice as often as Expert ones. The route fairness estimate counts a critter's expected wait (`RallyCritters.ExpectedCost`).

**Physics (JingleRally.CritterPhysics.cs).** Every being walks its scripted route until something knocks it: a kart (by its car's mass and speed), an item in play, or another knocked being of its critter (skittles). The contact gives an impulse by the two masses (`PhysOf`: reindeer 1.8, yeti 4, snowman 0.9, elf 0.4, soldier 0.35, penguin 0.25, a kart about 1); the being carries a displacement from its route, flies (lift), tumbles about a horizontal axis, lands and slides on the snow, then after its reaction time gets up and walks back onto its route, where it is calm again and costs nothing. A knocked being never leaves the ground it may stand on (across the road no farther than the verge's end or its own queue, 14 m along it). The kart's own hit (spin or slow) is unchanged. Every contact is two-sided: the kart and the being are moved out of each other by their masses
and the kart takes its side of the impulse, so no critter can be driven through (unless it is knocked flat). The snowman (mass 6) and the yeti (8)
barely move: a kart is thrown back or turned round them, and a hard hit still sets off the snowman's reaction (its head pops off). `PushCritters(x, z, y, r, vx, vz, mass)` is the shared contact hook for anything else that moves (logs, loose props). The knocked beings go out as `Cr` (`RallyCritKnock`: piece, element, slot, dx, dz, dy, tumble angle and axis, seconds since the hit, walking back, variant) in the TV frame and the phone view (critters within 160 m); event `knock` (V = kind). There are no crossing warnings any more (no painted crossings, signs, lamps or target rings): the critters simply cross; the `critter` event still marks the telegraph for the broadcast. Tests: `RallyCritterPhysicsTests`.

### `landmarks[]` (for the TV art step)

`id`, `kind` (`santa`, `nutcrackerBridge`, `snowGlobe`, `rocketSleigh`, `reindeerTeam`, `toyTrain`, `workshop`, `gingerbreadVillage`, `lakeLodge` ...), `x`, `y`, `z` (ground position of the figure's base), `heading` (the way its front faces), `height` (m), `note`, `values`.
Placement data only: the road through and around it is ordinary data (sections, ramps, gaps, tunnels, elements) and the art step builds the giant to match. `docs/RALLY_PROPS.md` lists what each landmark needs.

## Validator rules 17 and up (shortcuts, elements, jumps)

17. Routes: id unique; 4 to 200 points, width 5 to 40 m, spacing as rule 3; sections tile `0..n-1`; zones, ramps (pitch 0.08..0.6), gaps (whole numbers) inside `0..n-1`; checkpoints and respawns rising, in range;
    `fromU < toU <= N` and the stretch does not contain `startU`; two routes' stretches are at least 1 control point apart; `0.8 <= gainMin <= gainMax <= 6`.
18. Route geometry: its ends lie on the main road (within 0.8 of the half width, heading within 35 deg, height within 0.8 m); length 40 m or more and 0.45 to 2.6 times the main stretch; no hazard, timed ground or gap in the mouths; gates lie outside the stretch.
19. Route clearance: roads keep (verge reach + half width + 1 m) apart except in the mouths and where they pass 6 m above or below each other.
20. Route fairness: skilled saving within the stated band and 0.8..6 s; sloppy saving at most 1 s and at most 0.6 of the skilled one.
21. Jumps: for every gap (and launch pad): a kart at 22 m/s (the slowest car; 22 x (1 + 0.15 boost) after a pad) clears the gap plus 1.2 m with the ramp pitch, the road slope at the lip and the drop to the landing taken into account (`RallyJump.Distance`: ballistic flight, gravity 22, air drag 8 %/s);
    a kart at 36 m/s (top speed with boost) must not overshoot the road after the gap (at least 12 m of solid landing road, overshoot at most landing - 5 m).
22. Tunnels: ceiling 0 or 3.5..30 m; roof above ramps, pads and rings inside (see "Tunnels").
23. Elements: known kind, value ranges and placement as in the table; drawbridge and platform match a gap; no element in a gap.
24. Landmarks: finite numbers, height 0..200.
25. Slopes: no grade steeper than 25 % over 8 m of road (ramps and gaps excluded).
26. Speed strips (`boostStrip`, `slowStrip`): `mult` in the band of the kind, `dir` one of -1, 0, 1; 6 to 120 m long; no gap under any part of it; two strips may not overlap (same stretch and lateral range);
    a boost strip ends at least 10 m before the lip of a ramp, gap or launch pad ahead of it, and is at most 1.25 within 60 m before one (jumps are planned for 36 m/s);
    a slow strip across the whole width of the main road is at most 40 m long and never covers a checkpoint (leave a clear lane, or put the trap on a shortcut). The route fairness estimate counts boost strips as time saved
    (length / 22 m/s x (1 - 1/mult), scaled by the width share; half of it for a sloppy driver) and slow strips as time lost (full width: all of it; partial width: 10 % + 0.1 s skilled, 70 % sloppy), so shortcut savings stay in their band.
    `latMin`/`latMax` mirror with the track; `dir` is relative to the road and never changes. Placed in Toyland Circuit (5 strips). Recommended placement for any track (Santa Workshop Run gets its own when it is re-layered): boost strips of 12-20 m on straights, partial width (about 3 m of a 12 m road, a choice), at most 1.25 within 60 m before a jump; slow strips (syrup, sticky tape) partial width on the main loop and on shortcuts, never on a checkpoint; about 1 strip per 100 m of road.
27. Clear lane: at every point of every piece, the widest stretch of plain road side by side (surface `road`, `trail` or `verge`; no boost or
    slow surface, no grip hazard, no boost or slow strip) is at least 3.0 m (a kart width, 1.7 m, plus 1.3 m). A boost pad, an ice sheet,
    a mud or slush patch, a strip or two of them side by side may never close the whole road: each is a line to take or a thing to
    drive around. In practice a patch in the road takes 25..60 % of the width (drifts at the verge less), placed so the choice
    matters: a boost on the inside of a corner against the faster outside line, a slow patch that clips the racing line, patches on
    alternating sides, a boost behind a hazard. Bots take each boost and avoid each slow patch (deep snow, mud, slush, jelly) on a
    coin of their own per lap, weighted by skill.
28. No ghost prop (`RallyLooseProps.Ghosts`, docs/RALLY.md "Loose props"): every trail prop (`RallyTrailProps`) on ground a kart can reach is a collider,
    a loose body or soft vegetation (reeds), and no loose prop rests inside a fixed solid (trunks, posts, fences, tunnel rock). The critters' fixed
    parts the TV draws (the bauble gate's posts, the yeti's boulder, the elf's present pile: `RallyObstacles.CritterFixtures`, kind `CritterFixture`)
    are colliders wherever a kart can reach them, and every critter being is a body (`JingleRally.PhysOf`). The TV's decor dressing of a solid
    kind (snowmen, present stacks, cottages, candy canes, trees...) is drawn only `RallyObstacles.DrawClear(kind)` beyond the ground a kart can
    reach (a kart's reach plus the prop's drawn radius); closer spots are the sim's solid props or stay empty.
