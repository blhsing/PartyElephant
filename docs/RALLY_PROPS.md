# Jingle Rally: new props needed (Santa's Workshop Run)

The TV scene (`RallyTrackScene` + `RallyTrackExtras.cs`) draws the road, shortcut ribbons, tunnel roofs and PLACEHOLDER boxes for every element.
This is the list of real props to model in Blender (no AI images). Sizes are metres, x = across the road, y = up, z = along the road, origin at the
road surface centre. Element data (position, size, timing) lives in `santa_workshop_run.json`; the numbers below are the footprints to match.
Landmark positions are in `landmarks[]` (x, y, z, heading); see `docs/SANTA_WORKSHOP_RUN.md` for the map.

## Landmarks (huge, one each)

| Prop | Size (w x h x d) | Notes |
|---|---|---|
| Giant Santa, seated/standing facing north at (376, 6, -128) | 30 x 43 x 26 | Open sack (the tunnel, 7 m ceiling at the road, 14 m opening), striped belt/leg ramp, red coat, gold buckle split by the belly gap, boots flanking the 13 m void, beard, hat, long right sleeve ending in a mitten at the east-edge pivot (the swingArm); chimney (brick flue) the road passes through afterwards |
| Three-storey toy factory (glass) around the tree | 90 x 36 x 90 | Cut-away facade, decks at y 12/24/36, hanging ribbon reels, sorting disc (16 m dia), reject bin, 6.5 m hall ceiling with lights |
| Christmas tree (illuminated fir, spiral road wraps it) | 24 dia x 49 | Baubles, star, light strings on the spiral |
| Rocket sleigh launcher | 14 x 6 x 22 | Exhaust plume, ring lights; the launch pad is in front of it |
| Lake lodge (bell chalet) | 17 x 14 x 12 | On the outer shore of the frozen lake |
| Gingerbread bakery | 21 x 14 x 15 | Faces the candy canal, drawbridge beside it |

## Elements (placeholders exist as boxes)

| Element | Footprint | Needs |
|---|---|---|
| Launch pad | 9 x 0.4 x 10 | Glowing chevrons, ramp lip |
| Boost ring | 6 dia x 0.6 torus, 4-6 m above the road | Ring light, particle sparkle |
| Conveyor belt | 9 x 0.3 x 20..40 | Animated tread (direction/speed in data), side rollers |
| Rotating disc | 16 dia x 0.4 | Sorting-disc look with ribs, motor hub |
| Moving platform | 9 x 0.6 x 10 | Rail underneath, hazard stripes |
| Drawbridge | 12 x 0.8 x 14 leaf | Hinged wafer/wood leaf, chains, warning lamps; lifts on cycle |
| Trapdoor | 9 x 0.4 x 8 | Two hinged leaves, hatch frame, warning lamp |
| Spinning blade (candy cane) | 2.4 x 3.2 x 12 arm | Striped cane arm on a post, 1-3 arms |
| Swinging arm (Santa's sleeve) | 2 x 2 x 14 | Mitten end; pivots at the road edge |
| Snowball cannon | 2.6 x 1.8 x 3 | Barrel on a wheeled mount beside the road; snowball 1.2 dia |
| Falling icicle | 1.4 dia x 3.2 | Lens/cracks warning before it falls, shatter effect |
| Gift box hazard | 2.2 cube | Bow lid that pops open, 3 variants (boost/spin/sticky) |
| Surfaces | decals | Mud, slush, oil, jelly (wobble), icing, thin ice |

## Dressing and signs

| Prop | Size | Notes |
|---|---|---|
| Shortcut fork sign (one per cut: "Floe Hop", "Molasses Mill", "Oven Express", plus chute) | 4 x 5 x 0.5 on two posts | Arrow, name in zh/en, colour keyed to the cut; also a ground arrow decal across the mouth |
| Tunnel portal (flue, workshop hall, mill door, oven door) | 14 x 8 x 4 | Lit lamps, bunting |
| Ramp lip / cliff lip | 12 x 2 x 3 | Hazard stripes, the edge of a ravine |
| Verge props | as listed in `dressing[]` | Crowds, flags, bunting, lamp posts, lanterns, boughs, garlands, snow banks, firs, snowmen, gift stacks, rocks, ice shore, cottages, bushes, candy canes; kept 7 m off the pavement; no rails |
| Pit under gaps | n/a | Dark void, snow slope, falling-snow particles |

All placeholder boxes are static today; animate from `RallyElementRt` functions (same maths as the sim, clock = `ElementClock`).

## Speed strips (both tracks)

| Prop | Size | Notes |
|---|---|---|
| Boost strip decal (`boostStrip`) | strip length x lateral range (typically 12 x 3 m) | Glowing chevrons `>>>` pointing along `dir`, running light animation, brighter with `mult`; sparkle trail on kart; clear 0.3 m emissive edge |
| Syrup strip decal (`slowStrip`, mult 0.5..0.7) | strip size | Glossy amber puddle with drips and bubbles; kart sinks slightly, sticky strings behind the wheels |
| Sticky tape / slush strip decal | strip size | Tape: parallel brown/orange tape strips with a hazard stripe edge; slush: grey-white churned snow; both with a "wavy" warning chevron `<<<` pointing back |
