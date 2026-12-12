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
| `sections[]` | consecutive pieces of the lap: `id`, `nameZh`, `nameEn`, `u0`, `u1`, `surface` (default `road`), `leftEdge`, `rightEdge` (`wall` default, `open`, `shoulder`), `shoulderWidth` (default 6 m) |
| `surfaceZones[]` | patches that override the section surface: `u0`, `u1`, `surface`, `latMin`, `latMax` (default -1..1) |
| `startU`, `grid` | the start/finish line, and the grid behind it: `columns` (1..4, default 3), `rowSpacing` (7.5), `columnSpacing` (5.5), `firstRowGap` (6) |
| `checkpoints[]` | `u`; a lap counts only when every checkpoint was passed (no shortcut by teleport or wrong way) |
| `respawns[]` | `u`, `lateral` (-0.8..0.8): where a fallen kart is put back, the last one passed |
| `itemBoxes[]` | `u`, `lateral`, `risky` (a box on a shortcut); data only until the item step |
| `ramps[]` | `u0`, `u1`, `pitch` (radians): the road climbs at `pitch` from `u0` to `u1` and then ends in a cliff of that height |
| `gaps[]` | `u0`, `u1` (whole control points): no road at all (a ravine); the kart must fly over it |

Surfaces: `road` (full grip), `snow` (0.72 grip, speed cap 0.8), `deepSnow` (0.62, cap 0.5; the car's off-road stat
softens both), `ice` (0.28 grip), `icing` (0.4 grip, a slick puddle; cap 0.95), `boost` (a pad: boost for 0.9 s).
Off the road (past the half width) a kart is on **deep snow** when the edge is a `shoulder`, and falls when the
edge is `open`. A `wall` edge is solid at the road edge; a `shoulder` edge has a wall `shoulderWidth` metres further out.
Ramps, gaps and the surface of each section belong to the **centreline**: a gap spans the whole road width.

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

A track that passes is also one the bots can drive: the racing-line planner keeps them 2.6 m from walls (4.8 m from an open edge).

## Example

A 1.4 km rectangle with a slippery patch (the same file is loaded by a unit test, so it stays valid):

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
  "surfaceZones": [ { "u0": 9, "u1": 11, "surface": "ice", "latMin": -1, "latMax": 1 } ],
  "startU": 0,
  "grid": { "columns": 3, "rowSpacing": 7.5, "columnSpacing": 5.5, "firstRowGap": 6 },
  "checkpoints": [ { "u": 3 }, { "u": 6 }, { "u": 9 }, { "u": 12 }, { "u": 15 }, { "u": 18 }, { "u": 21 }, { "u": 24 }, { "u": 27 }, { "u": 30 }, { "u": 33 } ],
  "respawns": [ { "u": 0.5, "lateral": 0 }, { "u": 4, "lateral": 0 }, { "u": 8, "lateral": 0 }, { "u": 12, "lateral": 0 }, { "u": 16, "lateral": 0 },
                { "u": 20, "lateral": 0 }, { "u": 24, "lateral": 0 }, { "u": 28, "lateral": 0 }, { "u": 32, "lateral": 0 }, { "u": 36, "lateral": 0 } ],
  "itemBoxes": [ { "u": 6, "lateral": -0.5 }, { "u": 6, "lateral": 0.5 } ]
}
```

## How Toyland Circuit is made

`ToylandCircuit.Create()` is a deterministic generator, not a hand-typed list. It lays the lap out as a turtle of straights and
arcs (section 1 to 8 of the plan: Gift Wrap, Gingerbread Lane, Candy Cane Curves, Frozen Lake, Toy Train Crossing, Ski Jump,
Avalanche Pass, the Great Tree), then solves the lengths of one free straight and the radius of the Great Tree spiral so that the
lap closes exactly. It writes the control points, the sections and the surfaces (icing puddles in Gingerbread Lane, a snow patch,
a boost pad on the lake exit), 13 checkpoints, 15 respawns, the item boxes, one ramp and two gaps (ski jump and
star jump). Use `RallyTrackLoader.ToJson(ToylandCircuit.Create())` as a starting point for your own track.
