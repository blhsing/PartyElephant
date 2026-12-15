# Jingle Pop: props and materials (Snow Globe)

Art is made in Blender (no AI images) and textured with CC0 photo-scanned or baked-Blender PBR textures (albedo, normal, roughness, metal, height where useful; 2K for landmarks, 1K for props). Sizes in metres (w x h x d). The arena data (`snow_globe.json`) carries the same material name on every object; the first table is the material list.

The look is a toy world seen as a real object: a glass dome with frost on a polished mantelpiece in a living room. Levels are natural terrain (hills, rock, ice, snow); raised ground grows out of the ground, it is never on pillars.

## Materials

| Hint in the data | Realistic PBR look |
|---|---|
| `plowedAsphalt`, `plowedAsphaltHill`, `plowedAsphaltSlope` | dark plowed asphalt (CC0 ambientCG Asphalt031), worn and patched tones, damp glossy patches, painted ring, dashed lane and yellow edge lines, a snow dusting at the edges |
| `packedSnowGround`, `packedSnowGroundHill`, `packedSnowSlope` | compacted snow with sled ruts, glitter specular, blue shadows; slope version with footprints and pine twigs |
| `powderSnowDrift` | soft fluffy snow, high sub-surface, wind-carved ripples |
| `clearGlazeIce`, `frozenPondIcePlate` | clear glossy ice patches on the asphalt (dark road showing through, frosted rims, clear-coat); plates a little whiter with cracks |
| `glacierBlueIce`, `frozenWaterfallIce` | blue translucent ice with vertical flow lines and icicles, strong refraction |
| `frostedGlass` | glass dome: clear, fingerprints, scratches, frost pattern on the lower rim, living-room reflections |
| `polishedWalnutWood` | polished wooden mantelpiece, deep grain, lace runner on top |
| `gingerbreadBakedBoard`, `gingerbreadRoofIcing`, `gingerbreadWithIcing` | baked biscuit, porous brown, sugar glaze; white royal icing piped over it, gumdrop gloss |
| `giftBoxStackWrapped`, `wrappingPaperBox`, `giftWrapRibbonRamp` | wrapping paper (satin and matte, folded creases, tape seams), satin ribbon |
| `cardboardCorrugated` | brown corrugated cardboard, torn edges |
| `paintedTinToyPlatform`, `paintedTinCannon`, `paintedTinTrain` | painted tin toy: chipped lacquer in red, green, gold; embossed rivets; rust at chips |
| `paintedToyDrumSkin` | red lacquer shell, taut white parchment skin |
| `paintedWoodPlatform`, `paintedWoodNutcracker`, `paintedWoodSleigh` | painted wood, brush marks, gold leaf trim, worn corners |
| `paintedBrassPole` | brass with red twist paint |
| `candyCaneStripedPaint`, `candyStripedWoodGate`, `candyCaneBridgeDeck` | glossy red and white stripes on sugar or wood |
| `weatheredLogPlanks` | split logs, bark edge, rope lashings, snow cap |
| `mossyGraniteBoulder`, `mossyGraniteSnow` | granite with lichen and moss, snow on top ledges |
| `brushedSteelPress`, `brushedSteelChute`, `rubberConveyorBelt`, `yellowPressurePlate` | brushed steel with hazard stripes and wear; black ribbed rubber belt; yellow enamel plate |
| `clearGlassIcicle` | clear glass-ice spike, refractive, drips |
| `redJellySpill`, `maplesyrupPuddle`, `machineOilPuddle`, `grayWetSlush`, `stickyTapeRoll` | red jelly (translucent, wobble), amber syrup, dark oil with rainbow sheen, grey slush, brown parcel tape |
| `chevronBoostDecal` | emissive chevrons on the floor, animated |
| `pineNeedlesFlockedSnow`, `pineNeedlesAndGlassBaubles`, `pineTrunkBark` | dark conifer needles dusted with snow, glass baubles; rough bark |
| `weatheredPlankSnowBrick`, `woodenTrapdoorHatch` | grey plank walls under snow and soot-stained brick; planked hatch with iron hinges |
| `paperLanternWarm`, `glassBulbWarmWhite`, `mirrorGlassBauble` | warm paper lanterns, glass bulbs, mirrored baubles |
| `softSkin` | the giant hand outside the dome |

## Landmarks

| Prop | Size | Notes |
|---|---|---|
| Christmas tree (carousel centre) | 4 x 24 x 4 | lit tree, glass baubles, star; trunk is the 1.8 m solid |
| Carousel | 18 x 5 x 18 | turning deck r9 at 0.4 m, 6 brass poles, horses hanging from the tree, canopy-less so karts are visible |
| Gingerbread house and hill | hill 24 x 4.5 x 18, house r 6.5 x 4.5, roof deck 9 m | a landform with the house built into its crest (`pop_hill_house.glb`, `assets-src/pop/build_hill_house.py`): a 16-sided gingerbread rotunda whose walls go down under the spiral path, glowing sugar-glass windows, a candy-cane doorway toward the arena, the drivable roof an iced shingle-cookie deck (the `hillSummit` disc), the chimney on the north ridge rock with smoke; pine stands on the brow. Phone: `pop_hill_house_lod.glb` |
| Gift mound | 12 x 4.5 x 12 | giant presents half buried in a drift, ribbon top |
| Log bridge | 6 x 0.8 x 28 | between hill and mound, no props beneath |
| Frozen waterfall and cave | 20 x 8 x 6 | east shelf at 4.5 m, a cave behind the ice curtain |
| Glacier ledges | 12 x 3 x 10 | two ice shelves at 5 m grown from the dome wall, icicles beneath |
| Sleigh lift | 9 x 1.5 x 9 car | red lacquer sleigh with brass runners hung on a cable; carries karts 4.5 m |
| Elf workshop | 14 x 12 x 8 | plank walls under snow, smoking brick chimney, steam pipes; belts and presses at its doors |
| Rock tunnel mouths (2) | 10 x 8 x 6 | where the toy train enters the crags |
| Mantelpiece, dome, giant hand | dome r88+, 40 m high | outside the arena: polished wood, frosted glass, the hand during the Shake |

## Props

| Prop | Size | Notes |
|---|---|---|
| Item box | 1.6 cube | gift with a "?" bow, gold trim, spins, glows when ready |
| Spinning blade (candy cane) | arm 6-7 m, 2.4 x 3.2 | striped cane arms on a lollipop post |
| Nutcracker with swing arm | 4 x 6 x 3, arm 3.3 | painted wood soldier, drum stick |
| Snowball cannon | 3 x 2 x 3 | tin toy cannon, snow-white shells |
| Icicle | r2.2 shadow, 6 m long | glass spike, shadow grows first |
| Toy train | cars 7 x 3 x 3.5, 6 cars | tin red loco, green and gold wagons, ring r58 |
| Ice plates | r4 | slightly lighter plates in the middle of the core ice patches, crack decals, break and sink |
| Trapdoor | 5 x 4 | wooden hatch |
| Press | 6 x 5 x 6 | steel stamping head, hazard stripes, warning lamp |
| Conveyor | 6 x 20 | rubber belt with moving chevrons |
| Drum | r3.2, 1.5 high | toy drum, bounces |
| Launch chute | 6 x 8 | steel chute |
| Switch plate | r2.2 | yellow plate with an arrow, the gate swings shut |
| Gift box surprise | r1.4 | suspicious gift, opens with a spring |
| Boost / slow strips | as data | see `docs/RALLY_PROPS.md` "Speed strips" |
| Balloons | r0.55 | 3 to 4 above each kart in the player colour, glossy latex with a knot and string; pop with confetti |
| Gremlin | 1 x 1 x 1 | clockwork toy with a winding key, tin body |
| Projectiles | per `Ty` | snowball, robin, bomb (present with a fuse), slick (eggnog puddle), fruitcake, firecracker string, cannon ball, frost trail, ice rink |

Dressing hints in the arena file (`dressing[]`): snow drifts on the rim, fir trees on the outer floor, hanging lanterns in the branches, rock outcrops, snow knolls (visual undulation up to 2 m, karts do not collide with them), frozen waterfall, pine stands on the hill, gift stacks, snowmen, candy-cane markers at the ice patch edges (never a barrier line), baubles on the carousel, fairy lights on the hill.
