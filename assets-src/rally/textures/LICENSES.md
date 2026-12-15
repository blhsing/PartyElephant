# Texture sources and licences

All textures in this folder are derived (greyscale detail albedo, repacked roughness/metal, normal strength scaling) from **ambientCG** PBR sets.
ambientCG publishes every asset under **Creative Commons CC0 1.0 Universal** (public domain, no attribution needed): https://docs.ambientcg.com/license/
Authors on ambientCG: Lennart Demes (most scans) and contributors; the licence text is the same for every asset. Downloaded 2026-12-13 from
`https://ambientcg.com/get?file=<ID>_1K-JPG.zip` (page `https://ambientcg.com/view?id=<ID>`). Raw downloads are NOT in the repo (kept outside, re-downloadable).
No AI-generated imagery is used. The repacked outputs are produced by `build_textures.py`.

| Class | ambientCG ID |
|---|---|
| snow | Snow015 |
| brick | Bricks105 |
| wood | WoodFloor043 |
| fabric | Fabric085 |
| felt | Fabric034 |
| knit | Carpet016 |
| leather | Leather037 |
| metal | Metal051A |
| rust | Metal064 |
| paint | PaintedMetal016 |
| rubber | Rubber004 |
| paper | Paper006 |
| cardboard | Cardboard002 |
| ice | Ice002 |
| plaster | PaintedPlaster017 |
| ginger | Plaster007 |
| bark | Bark016 |
| stone | Concrete034 |
| plate | DiamondPlate009 |
| wicker | Wicker013 |

## Realism pass 3 (`textures/real/`, built by `build_real_textures.py`)

All CC0 1.0 (public domain). Downloaded 2026-12-13; raw downloads are kept outside the repo. No AI-generated imagery.

| Set in `real/` | Source | Licence |
|---|---|---|
| `snowpack` | ambientCG Snow006 | CC0 1.0 |
| `powder` | ambientCG Snow010A | CC0 1.0 |
| `knit` (greyscale, tinted per material) | ambientCG Fabric068 | CC0 1.0 |
| `nylon` (greyscale) | ambientCG Fabric032 | CC0 1.0 |
| `fleece` (greyscale) | ambientCG Fabric084 | CC0 1.0 |
| `bark_fir` | Poly Haven `fir_tree_01` bark textures (https://polyhaven.com/a/fir_tree_01) | CC0 1.0 |
| `spruce_card`, `spruce_card_snow` | Blender Cycles render of sprigs cut from the Poly Haven `fir_tree_01` twig atlas, procedural metaball snow | CC0 1.0 source |
| `imp_fir_*` | Blender Cycles renders of our own fir models (impostor LODs) | ours |
| `candy`, `carrot` | drawn procedurally by the build script (numpy) | ours |

## Jingle Pop steam train (`textures/real/train_*`, built by `build_train_textures.py`)

All CC0 1.0 (public domain). Downloaded 2026-12-13 (1K-JPG); raw downloads are kept outside the repo. No AI-generated imagery.

| Set in `real/` | Source | Licence |
|---|---|---|
| `train_paint` (greyscale worn enamel with chips, tinted per material) | ambientCG PaintedMetal004 | CC0 1.0 |
| `train_metal` (greyscale iron/steel/brass, tinted per material) | ambientCG Metal027 | CC0 1.0 |
| `train_planks` (gift wagon sides and deck) | ambientCG Planks037A | CC0 1.0 |

## Jingle Pop Gingerbread Hill house (`textures/real/house_*`, built by `build_house_textures.py`)

All CC0 1.0 (public domain). Downloaded 2026-12-16; raw downloads are kept outside the repo. No AI-generated imagery.

| Set in `real/` | Source | Licence |
|---|---|---|
| `house_cookie` (baked crust: a seamless crop of the scan's texture atlas, recoloured to gingerbread) | ambientCG 3DBread011 (HQ 2K) | CC0 1.0 |
| `house_icing` (royal icing, lifted to a warm sugar white) | ambientCG Plaster007 | CC0 1.0 |
| `house_candy` (red and white peppermint) | ambientCG Candy001 | CC0 1.0 |

## Santa flyover (passes 4 and 5: `textures/real/`, built by `build_santa_textures.py` and baked by `rally_real_santa.py`)

No AI-generated imagery.

| Set in `real/` | Source | Licence |
|---|---|---|
| `deerfur`, `furtrim`, `beard`, `velvet` | Blender Cycles renders of our own particle-hair swatches (periodic 3 x 3 tiling, low-frequency drift removed so repeats show no seam) | ours |
| `furcard`, `beardcard`, `trimcard` | Blender Cycles renders of our own particle-hair strips, side-on with alpha (hair cards) | ours |
| `lacquer` | ambientCG Wood066 grain under a procedural red lacquer | CC0 1.0 source |
| `harness` | ambientCG Leather037 (the library `leather` set) with procedural stitching | CC0 1.0 source |
| `goldleaf`, `burlap`, `silk` | drawn procedurally by the build script (numpy) | ours |
| `santa_deer*`, `santa_body*` | Cycles bakes of our sculpted reindeer and Santa from the sets above | ours |

Santa's present (`prop_santa_present`) uses the library sets `wrap_plaid_red`, `wrap_kraft` (gift tag), `fabric` (twine) and `silk` above.

## Track critters (`critter_*`, built by `rally_real_critters.py`)

No AI-generated imagery; no new downloads (every set derives from the CC0 or own sets above).

| Set in `real/` | Source | Licence |
|---|---|---|
| `critter_deer*`, `critter_penguin*`, `critter_elf_*`, `critter_yeti_*` | Cycles bakes of our sculpted critters (fur from `deerfur`, skin and feathers procedural) | ours |
| `paintwood` | ambientCG Wood066 grain (the `lacquer` set) with the colour neutralised, for tinted nutcracker paint | CC0 1.0 source |
| `wafer` | drawn procedurally inside Blender (numpy waffle grid with toasting) | ours |

## Rally items, talents and item boxes (`it_*`, `tl_*`, `rally_itembox_*`, built by `build_item_textures.py` and `itkit_items.py`)

Designed by the art model (astra) in Blender; no AI-generated imagery; no new downloads.

| Set | Source | Licence |
|---|---|---|
| `real/item_*` (brass, gilt, chrome, enamel, granite, glacier ice, snow, sugar, cake, custard, cocoa, cream, cloth, satin, feather, down, holly, berry, coal...) | ambientCG Metal032, Rock030, Snow006, Ice002 and Fabric030 (unmodified JPG sets under `.local/tex*`), recoloured and re-derived (colour, tangent normal, packed ORM) by numpy inside Blender, with procedural patterns | CC0 1.0 source |
| `itembox/itembox_midnight_d` (the risky box wrap) | the existing `itembox_risky_d` question-mark plate re-inked in navy and gold over the library `paper_d` fibre scan | as its sources |

## Effect sheets (`game/assets/minigames/fx/`: `items_atlas`, `bauble_glass`, `frost_glaze`, `frost_glaze_n`, `boost_fx`, `speedlines`; phone `web/play/img/rally_speedlines.webp`)

Cycles renders of our own Blender geometry and shaders (`assets-src/fx/fx_particles.py`, `fx_shells.py`, `fx_boost.py`), no photographs: ours.
