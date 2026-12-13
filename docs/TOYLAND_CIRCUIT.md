# Toyland Circuit 玩具國賽道

The lap runs from the presents under the tree to the star on top. The village asks for two precise turns. Let the second one unwind into a fast left through the forest, then sweep right and brake for the lake. From the dry apron to the ski jump, there’s room to pass at speed. The ledge brings everyone back into line before the final climb.

[Track JSON](../src/PartyElephant.Core/Minigames/Rally/Data/toyland_circuit.json) · [Map renderer](../tools/rally_map/render_map.py)

## Driving the lap

Distances below match the harness event locations, with zero at the finish stripe. The harness section header measures from the star landing, 96 m earlier.

1. **Gift Wrap Straight · 993–1,089 m and 0–36 m.** Fly north between present grandstands onto a flat 20 m deck with a soft snow verge on each side (to 18 m from the centreline, then the ground ends). Two full-width pads keep the finish close. The rearmost of 36 staggered grid slots sits 23.3 m beyond the far lip of the gap. Four gifts under the first bow and three under the second give the pack two chances to arm up.
2. **Gingerbread Village · 36–141 m.** The S now has 105 m to play out. Clip the right, change sides over a 17 m diagonal and tuck left. Both turns have a 42 m radius and 15 m of road. The icing pools sit wide of the apexes. Two gifts on the diagonal reward a clean transition between walker crossings. Boost through the bakery or risk a shut door.
3. **Candy Cane Forest · 141–269 m.** Take the first row and launch off the pad as the village left opens into an 81 m radius sweeper. Watch the switch arrow between the striped trunks, then turn right on a 90 m radius. Snow stays on the verges. The second row leaves time for the roulette before the lake.
4. **Frozen Lake · 269–388 m.** Start wide, hold the right drift through 174° and aim for the dry apron. The inside ice strip cuts through packed snow to a boost. The planned chord across the lake risks breaking through. Three regular gifts sit off the strip. The bowl now holds its full 24 m width through the exit with deep snow beyond it.
5. **Toy Train Crossing · 388–563 m.** Four gifts lead into the first crossing. Follow the 112 m radius right, take three more gifts between the rails and use the pad if the second arm is clear. The road eases from 24 to 13 m over 105 m before the 70 m straight. The tunnel rejoins at the inside pad. Get the timing wrong and the locomotive flattens you. The 6 m squeeze between snow verges is on the straight. The validator sets a 6 m minimum under rule 2.
6. **Ski Jump Ravine · 563–668 m.** Take the three approach boxes, centre on the pad and line up both gold rings. The 12 m ramp at 0.34 rad and the 16 m gap are unchanged. The downhill deck runs straight for another 42 m. Look for the shadows of snowballs rolling from the ridge.
7. **Avalanche Pass · 668–779 m.** Collect a gift before the bell. Hold the ploughed line near the left cliff through the 99 m and 95 m radius bends. Between them, 24 m of packed snow narrows to 9 m. The right edge stays open. A bell strike gives three seconds of warning before the sweep. The next row waits for the road to widen.
8. **The Great Tree · 779–993 m.** Choose one of two gifts on the lower tier and drift right under the swinging baubles. Hop between branches to skip the middle pendulum or hold the full 219° climb. The radius grows from 40.3 to 46.3 m. Unwind onto 34 m of straight deck before the star.

### Tree elevation

The centreline climbs 4.6 m. Negative bank raises the outside left edge on this right turn. The 14 m star gap spans **979–993 m from the stripe** (u80 to u0). From the landing there are 96 m to the stripe and 132 m to the first bend.

| Location | Height | Bank |
|---|---:|---:|
| u64 lower tier | 2.40 m | 0 |
| u71 between tiers | 4.85 m | −0.24 rad |
| u75 upper tier | 6.45 m | −0.19 rad |
| u77 summit | 7.00 m | −0.12 rad |
| u79–80 level launch | 7.00 m | 0 |
| u0 landing | 0 m | 0 |

## Features and variants

The sim drives the spline, surfaces, pads, ramp and gaps. The 25 feature records describe future interactions. Each shortcut has a risky box on its accessible approach or strip, linked by `values.boxU`. Dashed green chords on the map show planned branches. Savings and risk scores are design estimates.

| Feature | Position in u | Intended behaviour |
|---|---|---|
| Grandstands and ribbon arches | 0.6–5.35, 5.65, 7.1 | Paired present terraces and two bouncing bows |
| Bakery | 8.05–11.95 | Boost required, 0.65 s saved at 0.45 risk |
| Walkers | 10.7, 14.85 | Spin on contact, crumble and return next lap |
| Rail switch | 18.75–20.85 | Inside plate flips the gate for the following pack |
| Thin ice | 26.3–34.7 | Weight stat ≤2 or speed ≥23 m/s, 1.8 s at 0.82 risk |
| Ice plates | 27, 29, 32.5, 33.8 | Break after 9, 5, 7 and 6 passes respectively, refreeze on lap 3 |
| Train tunnel | 37.3–44.05 | Need 3.3 s clear, 0.85 s at 0.78 risk |
| Train crossings | 38.1, 43.1 | 9 s open every 12 s, phased 6 s apart, 1.5 s flatten |
| Rings and snowmen | 50.27, 50.81, 51.15–53.7 | Two aerial targets, then a rolling snowball every 6 s |
| Bell | 56 | Sweep from cliff to drop across u58–63.8 after 3 s |
| Baubles | 65.8, 71.3, 75.5 | Three staggered swings with 4–4.6 m amplitudes |
| Tier hop | 68.8–72.8 | Jack-in-the-Box or red drift boost, 0.8 s at 0.88 risk |

**Mirror.** Reflect X and keep lap order. Banking, edges and lateral bounds swap. The bell must push toward the left drop in mirror mode. Its signed sweep numbers remain in the original frame because `Mirrored()` copies the values dictionary unchanged.

**Night.** Keep the cream driving surface bright against a midnight sky. Light the cottage windows, hoops and garlands. Use white edge paint on the cliff, dark gaps in the ice and moving shadows under snowballs and baubles. Keep decorative lights away from the train signals.

## Round 2 measurements

The Hermite spline measures 1,088.5 m, rounded to 1,089 m by RallyHarness. The 15 checkpoints are at most 116 m apart. All 14 respawns are on solid ground, about 61–92 m apart.

Local three-lap races used one seed per field size (101, 112, 136). Times are mean seconds on laps two and three, standard / mirrored.

| Skill | Solo | 12 karts | 36 karts |
|---|---:|---:|---:|
| Easy | 51.9 / 52.3 | 51.1 / 51.0 | 51.4 / 51.3 |
| Normal | 44.1 / 44.0 | 42.7 / 42.5 | 43.9 / 43.8 |
| Hard | 43.5 / 43.4 | 41.4 / 41.4 | 41.6 / 41.5 |
| Expert | 42.8 / 42.8 | 41.0 / 41.0 | 41.2 / 41.1 |

Solo Normal gained 4.7 s over round 1 on the standard layout. Easy took 21.3% longer than Expert. All 392 kart entries finished across 24 races. In 1,176 kart-laps the harness recorded 2,352 landed jumps, zero falls, zero stalls of at least 1 s and zero wall impacts at or above 9 m/s.

## No guard rails: verges and dressing

The brief is a track that is not confined: no wall, rail or fence anywhere. Every section now has `leftEdge`/`rightEdge` = `verge` (the loader default), except the right
side of Avalanche Pass, which stays `open` (a real drop). `vergeMaxDistance` is 18 m from the centreline; sections override it with `vergeLimit`:

| Section | Verge ends (m from the centreline) | Ground | Why |
|---|---|---|---|
| Gift Wrap Straight, Gingerbread Village, Candy Cane Forest | 18 | snow | default; 8 m of verge beside a 20 m deck, more beside the narrower roads |
| Frozen Lake | 24 | frozen | the shelf is wide; beside the 24 m bowl the verge is 12 m |
| Toy Train Crossing | 15 | grass | keeps the verge off the Candy Cane road 26 m away (validator rule 15) |
| Ski Jump Ravine, Avalanche Pass left, The Great Tree | 14 | snow, snow, rock | ravine walls, a cliff shelf, branch tips: the verge is at least 6 m wide, then the drop |

The ravines and the star jump span the whole width, verge included. Past the verge the kart falls and the elf carries it back (the existing fall and respawn flow).
Every section carries `dressing[]` hints for the art step (tree lines, string lights, snow banks, lamp posts, cottages, candy canes, rocks, ice shore, boughs and
garlands, a cliff lip on the open side). They are data only, nothing is solid, and each band keeps `clearMargin` of the road edge empty.

**Driving it.** On the verge a Dasher settles at about 12.7 m/s (road 26), a Snowplow at 15.1 and a Comet Sled at 11.7. The bots still stay on the road line, so lap times
are within 0.3 s of the walled circuit. Deliberate corner cuts hugging the end of the verge lose 1.3 to 7.8 s per corner and 38 s over two laps (`RallyVergeTests`).

| 3-lap solo bot, mean of laps 2 and 3 | Easy | Normal | Hard | Expert |
|---|---:|---:|---:|---:|
| Walls and shoulders (before), standard / mirrored | 51.9 / 52.3 | 44.1 / 44.0 | 43.5 / 43.4 | 42.8 / 42.8 |
| Verges (after), standard / mirrored | 51.9 / 52.3 | 43.8 / 44.0 | 43.5 / 43.4 | 43.0 / 43.0 |

## Speed strips

Five strips sit in `elements[]`: `candyRun`, `trainRun`, `jumpRun` (mild, 1.2, ends 10+ m before the ramp) and `treeRun` are boost strips on partial width; `syrupAvalanche` is a 0.65 slow strip on the right half of the Avalanche Pass. See RALLY.md "Speed strips".
