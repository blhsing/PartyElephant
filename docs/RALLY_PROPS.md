# Jingle Rally: new props needed (Santa's Workshop Run)

The TV scene (`RallyTrackScene` + `RallyTrackExtras.cs`) draws the road, shortcut ribbons, tunnel roofs and PLACEHOLDER boxes for every element.
This is the list of real props to model in Blender (no AI images). Sizes are metres, x = across the road, y = up, z = along the road, origin at the
road surface centre. Element data (position, size, timing) lives in `santa_workshop_run.json`; the numbers below are the footprints to match.
Landmark positions are in `landmarks[]` (x, y, z, heading); see `docs/SANTA_WORKSHOP_RUN.md` for the map.

## Landmarks (huge, one each)

| Prop | Size (w x h x d) | Notes |
|---|---|---|
| Giant Santa at (302, -2, 59), facing back toward the incoming karts | 30 x 43 x 26 | Open sack (the 9 m roofed tunnel the road enters), striped belt ramp, red coat, split gold buckle over the belly gap, boots flanking the void, beard, hat, long sleeve ending in a mitten at the swingArm pivot. Sits on a snow hill the road climbs: embankment, never a deck |
| Christmas tree (illuminated fir crowning the carved-ramp hill) | 24 dia x 61 | Baubles, star, light strings; the hill is snow-covered rock with the spiral carved into it |
| Frozen waterfall | 34 high | Blue ice curtain over the Silver Veil cave and the Behind the Falls gallery, lit from behind |
| Reindeer herd | 6 m group | On the snowbank above Reindeer Saddle |
| Rocket sleigh launcher | 14 x 6 x 22 | On the north rock bank of the ravine; exhaust plume, ring lights; the launch pad is in front of it |
| Lake lodge (bell chalet) | 17 x 14 x 12 | On the outer shore of the frozen lake |
| Gingerbread village (bakery) | 21 x 14 x 15 | Gumdrop roofs and clock tower beside the Gingerbread Crescent |

## Terrain pieces (what carries the road: no concrete decks, no pillar forests)

Raised road is always carried by terrain. Every section's `dressing[]` starts with a support record (`embankment`, `hillside`, `cliffShelf`, `iceLedge`, `trestleBridge`, `stoneArchBridge`) that says how.

| Piece | Size | Notes |
|---|---|---|
| Embankment (packed snow ramp, soft lip) | road width + 2 x 12, any length | Gentle slope down to the meadow or glen; scalloped outer face, drifted snow, small firs; the default way to hold a raised road |
| Hillside cut | as embankment | Road cut into a slope: hill wall on the uphill side (rock, firs on terraces), embankment downhill |
| Cliff shelf and cliff faces | 6 to 30 m high | Rock and blue-ice strata, icicle fringe; the road sits on a shelf with a real drop only where the section has an `open` edge or a gap |
| Ice ledge | 3 m deep lip | Blue ice edge of a shelf, slippery look only (the surface zones carry the physics) |
| Timber trestle bridge (Bellrope Trestle) | 22 wide x 75 long, deck 17 m over the glen | One bridge: timber truss between rock shoulders, short bents only at the abutments, garlands under the stringers, low fence posts at the ends. NOT a guardrail |
| Stone arch bridge (Starstone Arch) | 22 wide x 58 long, deck 19 m over the notch | Single stone arch, springings beyond the lower road's verges, frosted spandrels, string lights |
| Ice cave mouth | 14 x 8 x 4 | Blue ice lintel with icicles and bunting; pair of mouths per cave (Silver Veil, Behind the Falls) |
| Tunnel portal (hill bore, Santa's sack and chimney, Sugar Hill) | 14 x 8 x 4 | Rock or brick face with snow cap, lamps, wreath; the hill above is real terrain |
| Frozen waterfall | up to 34 x 12 | Layered ice curtain, back-lit, spray particles |
| Ramp lip and cliff lip | 12 x 2 x 3 | Hazard stripes, the natural rock rim of a ravine or the frozen lake gap |

## Elements (placeholders exist as boxes)

| Element | Footprint | Needs |
|---|---|---|
| Launch pad | 9 x 0.4 x 10 | Glowing chevrons, ramp lip |
| Boost ring | 6 dia x 0.6 torus, 4-6 m above the road | Ring light, particle sparkle |
| Conveyor (a wind gust here) | 9 x 0.3 x 20..40 | Outdoors the belts are gusts: animated snow and ribbon streams over snow or ice, no machinery |
| Moving platform | 9 x 0.6 x 10 | Ice raft on dark water, rope marks |
| Drawbridge | 12 x 0.8 x 14 leaf | Hinged wafer/wood leaf, chains, warning lamps; lifts on cycle |
| Trapdoor (cracking ice pan on Mirrorbell Lake) | 9 x 0.4 x 8 | Blue fissures that glow before the pan drops open, no hatch or lamp frame |
| Spinning blade (candy cane) | 2.4 x 3.2 x 12 arm | Striped cane arm on a post, 1-3 arms |
| Swinging arm (Santa's sleeve) | 2 x 2 x 14 | Mitten end; pivots at the road edge |
| Snowball cannon | 2.6 x 1.8 x 3 | Barrel on a wheeled mount beside the road; snowball 1.2 dia |
| Falling icicle | 1.4 dia x 3.2 | Lens/cracks warning before it falls, shatter effect |
| Gift box hazard | 2.2 cube | Bow lid that pops open, 3 variants (boost/spin/sticky) |
| Surfaces | decals | Mud, slush, oil, jelly (wobble), icing, thin ice |

| Speed strip (boostStrip / slowStrip) | 12 x 0.05 x road share | Chevrons (boost) or syrup / slush / sticky tape (slow); 13 on this track |

## Dressing and signs

| Prop | Size | Notes |
|---|---|---|
| Shortcut fork sign (one per cut: "Silver Veil", "Floe Hop", "Sugar Snow Alley") | 4 x 5 x 0.5 on two posts | Arrow, name in zh/en, colour keyed to the cut; also a ground arrow decal across the mouth |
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
