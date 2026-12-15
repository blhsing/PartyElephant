# Jingle Rally / Jingle Pop Blender kit

Six karts, 12 Toyland Circuit props, 15 trackside deco pieces and 14 Snow Globe kit pieces, each one a parametric, deterministic Blender Python
script (primitives, hand-built meshes, flat Principled materials, no textures, no AI imagery). The scripts were written by
gpt-6.3-astra through the Codex driver (`tools\codex-driver`) from the brief in `.local\astra\moodboard.md` and plan sections
1.2 and 3.8; this README and the runner are ours. Nothing here is copied into `game\assets` yet.

## Rebuild everything (about 10 seconds of Blender)

    powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\rally\build.ps1 car_dasher.py prop_snowman.py   (some)

Outputs: `_build\<asset>.blend` + `_build\<asset>.glb` (git-ignorable, rebuildable) and previews in
`.local\astra\rally_previews\` (`<asset>_front|side|top|3q.png` and `<asset>_sheet.png`). Blender only ever runs through
`tools\run_blender.ps1` (max 2 processes). The last line per asset is `RESULT {json}` with vertex counts and bounds.
Review helper: `rally_lineup.py` (phone-size silhouette line-up of the six cars, run through the same wrapper).

| File | Role |
|---|---|
| `rally_pipeline.py` | Blender-side runner: empty scene, `build()`, checks root, exports .blend/.glb (modifiers applied), counts vertices, renders previews (Workbench, studio light, plum outline) |
| `build.ps1` | wrapper call for the runner |
| `rally_common.py` | palette, materials, mesh builder, outline hulls, wheels, cockpit, bows; its docstring holds the conventions |
| `car_*.py` | dasher, gingersnap, snowplow, comet_sled, windup, big_stocking |
| `prop_*.py` | present, ribbon_arch, candy_cane_tree, boost_ring, snowman, bauble, cottage, walker, rail_switch_barrier, ice_plate, locomotive, avalanche_bell |
| `globe_*.py` | carousel, fort_wall, fort_tower, fort_ramp, fort_bridge, maze_wall_gift, maze_wall_cardboard, drum, conveyor, press, train_tunnel, track_straight, dome_segment, pond_tile |

## Contract of an asset script
`ASSET` (name), `BUDGET` (vertices), `build()`; everything under one root Empty called `ASSET`.

## Conventions
- 1 unit = 1 m, Z up, Blender -Y is the front / direction of travel (glTF +Z). Seen from the driver, LEFT is +X
  (`_FL`, `_RL`), RIGHT is -X (`_FR`, `_RR`). Mirror-symmetric in X.
- Origin on the ground (z = 0) at the footprint centre. Exceptions: boost ring (centre of hoop), swinging bauble and
  avalanche bell (top pivot, hang down -Z), dome segment (globe centre, 15 degree wedge, rotate 24 around Z).
- Cars (about 2.4 x 1.5 m, 1.2 m high excluding driver): `Body` holds the single material `SLOT_BODY` (light grey, the game
  tints it, one object); fixed trim is `Trim_*` with `TRIM_*` materials; `OUTLINE` (plum `#3A2348`) inverted-hull shells
  are `*_Outline` children. Empties `Seat` (driver hip), `Exhaust`. Wheels: `Wheel_FL/FR/RL/RR`, origin at hub,
  height = radius, spin about local X; front wheels are parented to `Steer_FL/FR` empties (steer about Z). Wind-Up has
  `Key` (spins about local Z).
- Animatable parts are separate objects with the origin at the pivot: `Door` (cottage), `Arm_*`/`Leg_*` (walker),
  `Arm` (barrier), `Shard_1..4` (ice plate), `Wheel_1..n` + `Exhaust` (locomotive), `Clapper` (bell), `Swing`
  (bauble), `Platform` (carousel), `Skin` (drum), `Belt` (conveyor), `Head` (press). Materials `PAPER` and `EMIT_WINDOW` are meant to be
  recoloured / lit by the game.
- Kit pieces snap to a 4 m grid, footprints in multiples of 4 m, top surfaces at whole metres. The pond tile is a 0.2 m
  slab: place its root at z = 0.8 for a 1 m driving surface.
- Colours are the DESIGN.md palette (sRGB hex converted to linear in `rally_common`).

## Budgets (measured by the runner; both must be under budget)
Evaluated vertices are the budget from the brief; the glb count is what the GPU gets (flat-shaded faces split on
export). All 32 assets pass both; see the RESULT lines. Cars are about 1850 to 2130 evaluated and 2010 to 2260 glb
(budget 2500).

## Polish pass (2026-12-13): realistic, decorated, glossy

The first pass was flat grey toy plastic. The user asked for **highly realistic with lots of pretty decorations**, so every asset
was redone (by gpt-6.3-astra through the Codex driver, steered over four to five render-critique rounds) with PBR materials, real
detail and Christmas decoration. Details that matter for the game:

- **Livery and team colour.** The `Body` object carries `SLOT_BODY` (glossy clear-coated metallic paint). Its default colour is the
  car's signature colour (`rally_common.set_slot`): Dasher candy red, Gingersnap caramel, Snowplow orange, Comet Sled cyan, Wind-Up
  yellow, Big Stocking pine green. The game replaces that one material colour with the player slot colour (36 colours, DESIGN.md
  section 6). All fixed livery (stripes, icing, hazard chevrons, checker band, chrome, brass, number roundels, knit band) is separate
  `TRIM_*` materials in `Trim_*` objects, in white, cream, gold, chrome, charcoal and one fixed accent per car, so it reads on any hue.
  `sheet_cars_pack.png` (six cars in six slot colours) is the check.
- **Materials that survive glTF**: base colour, roughness, metallic, emissive, alpha (BLEND) and clear coat (`KHR_materials_clearcoat`).
  No textures and no shader nodes. Vertex colours are not exported (livery is per-face material and thin geometry). New keys can be
  defined with `rally_common.define(key, hex, rough, metal, coat, glow, alpha)`. Emissive keys: `Lamp`, `Glow`, `Bulb*`, `Flame`, `Sparkle`,
  `EMIT_WINDOW`. Glass, ice and the ice-blue slabs use alpha.
- **Characters in the cars**: `Trim_Driver` (about 200 vertices, removable) with a different festive hat per car; `Seat`, `Exhaust`,
  `Wheel_*`, `Steer_*`, `Key` as before.
- **No guard rails.** The track has open edges. `prop_rail_switch_barrier` is a moving crossing arm (a hazard on the road), not an
  edge wall. The `globe_*` walls belong to the Snow Globe minigame arena, not to the rally road.
- **Trackside decoration kit** `deco_*.py` (15 assets): three firs (small/medium/large), lamp post, big wreath, light garland, lit
  cottage, present pile, two snowbanks (long, 90 degree corner), frozen pond, banner pole with bunting, candle cluster, ice sculpture, snow rock.

### Render, review and validation tools
- `rally_render.py`: Cycles (CPU, 40-48 samples, OIDN denoise) studio: soft key softbox front-left, cool rim behind, warm fill, top
  light, neutral floor that fades out, Khronos PBR Neutral view transform (colours as they will look in Godot). Views `hero` (front-left
  three-quarter), `rear`, `side`, `front`, `top`. Outline hulls are hidden unless `-Outline`.
- `build.ps1` switches: `-Previews DIR -Views hero,rear -Samples N -Res 960x720 -Tint RRGGBB -Suffix s -Tints a,b,c -Outline -NoRender`.
  Beauty renders default to `hero,rear,side,front` for cars and `hero,rear` for everything else.
- `sheets.ps1 [previewsDir] [outDir]`: contact sheets `sheet_cars`, `sheet_cars_views`, `sheet_cars_pack`, `sheet_props`, `sheet_deco`,
  `sheet_globe`, `sheet_all` (Pillow inside Blender's Python).
- The runner now also reports `glb_ok`, `missing_materials` and `valid` per asset (evaluated and glb vertices under budget, every face has a material).
- **Budgets were raised on purpose** from the draft numbers (props up to 2.5x, globe pieces up to 2.5x, cars unchanged at 2500, deco
  1500 to 3500+) to pay for the realistic detail; the table of measured counts is in the final report of the polish pass.
- **Getting the assets into the game** is NOT done by the pipeline (it still stops at `_build\*.glb`). The step is a later, deliberate
  one: copy `assets-src\rally\_build\*.glb` to `game\assets\rally\` once approved, and let Godot import them (the importer reads the
  clear coat and emissive factors; set the `SLOT_BODY` material colour at runtime per player).

## Texture and realism pass (2026-12-13)

Supersedes the "no textures" and "Characters in the cars" notes above.

- **Photo textures.** `rally_texture.py` runs inside the pipeline (skip with `--no-textures` / `build.ps1 -NoTextures`). It box-projects UVs
  (1 UV unit = 1 m per class tile), picks a CC0 PBR class by material name (snow, brick, wood, fabric, felt, knit, leather, metal, rust, paint,
  rubber, paper, cardboard, ice, plaster, ginger, bark, stone, plate, wicker) and wires base colour, normal and ORM maps into the Principled BSDF so
  they survive glTF export. Emissive and alpha materials stay flat. Fir needles use an alpha-clipped needle card; gift paper uses printed patterns.
  Library: `textures\{1024,512}\<class>_{d,n,orm}.jpg`, rebuilt by `textures\build_textures.ps1`; sources and licences (all CC0, ambientCG) in
  `textures\LICENSES.md`. Default 512; 1024 for cars, Santa pieces, toys and the big tree (`TEX_RES` / `TEXTURES = False` per script override).
  Built GLBs embed their textures in `_build`, but `install_glbs.ps1` (`share_textures.mjs`) rewrites them for the game: every unique image is written once to `game\assets\minigames\rally\textures\lib\` and the GLBs reference it by relative URI (`textures/lib/<name>_<hash>.jpg`). 123 GLBs = 25.9 MB, 158 library images = 17 MB, 44 MB total (was 230 MB). Verified in Godot 4.7.2: the importer resolves the shared images and `SLOT_BODY` keeps its albedo texture with the tint as `albedo_color`.
- **Team tint.** The base-colour texture goes through a Multiply node named `TintMix`; `SLOT_BODY` tint is its colour input (index 7).
  glTF has no such node, so in Godot set `albedo_color` of the `SLOT_BODY` material (the glTF base colour factor still multiplies the texture).
- **Cars** are realistic karts (4450 to 4900 vertices, `_lod` about 1500). NO baked driver: empties `DriverSeat` (hip point, forward = car
  forward, same as `Seat`) and `SteeringGrip` (wheel centre); the avatar is about 1 unit tall, seat height and cockpit rim height are in
  `props_manifest.json`. Each wheel (tyre, rim, hub, brake disc) is `Wheel_FL/FR/RL/RR` with its origin at the axle centre, spinning about local X;
  `Steer_FL/FR` are the kingpin pivots; calipers stay on the body. Wheel radius per car is in the manifest (`wheel_radius`, `wheels`). The Comet Sled
  rolls on wheels (no runners); its rear jet is the rocket bell at the `Exhaust` socket (not a separate spinning part).
- **New scripts.** `wk_*.py` (70 props for Santa's Workshop Run, built from the shared kits `wkkit_*.py`), `rally_texture.py`,
  `make_manifest.mjs` (writes `props_manifest.json` from `_build\*.manifest.json`), `install_glbs.ps1` (runs `share_textures.mjs`: writes GLBs with shared external textures to
  `game\assets\minigames\rally\`, `-NewOnly` for `wk_*`; needs node), `rally_scene.py` + `scene.ps1` (composite hero renders: `santa`, `pack`, `roadside`).
- Prop list and status: `docs\RALLY_PROPS.md`.

## Realism pass 3 (2026-12-13): firs, snowman, candy tree, crowd, lanterns, tunnel garland, Santa sleigh

- **Kit.** `rally_real.py` (materials from `textures\real` then `textures\512`, the `Geo` builder with custom normals, lathe / sweep / blob,
  spruce builder with branch cards, snow pillows, decorations, impostor LODs), `rally_real_props.py` (snowman, candy cane tree, snow mound, post
  and wall lanterns, tunnel garland and bow), `rally_real_crowd.py` (six chibi spectators, `VARIANTS` a..f) and `rally_real_santa.py` (the sky sleigh).
  Every script of this pass sets `TEXTURES = False`: its materials are hand-wired and the box-projection pass would replace them.
- **Textures.** `textures\build_real_textures.py` builds `textures\real\`: CC0 photo sets repacked to `_d/_n/_orm` (snowpack, powder, knit, nylon,
  fleece, fir bark), drawn sets (candy stripes, carrot rings) and the Cycles-rendered spruce branch cards (`spruce_card[_snow]_d.png`, 1024 x 512,
  sprigs cut from the Poly Haven fir twig atlas with metaball snow, AO-baked). Sources and licences: `textures\LICENSES.md`.
  Run with Blender (through `tools\run_blender.ps1`): `--python textures\build_real_textures.py -- <downloads root> [photo|cards|carrot]`.
- **Alpha cards must be MASK.** The game flattens glTF materials (`RallyGlb.cs`); a BLEND material loses its texture and draws as a solid quad
  (the old "blob" firs). Cards feed `alpha > 0.5` (a Math GREATER_THAN node) into the BSDF alpha, which the exporter writes as `alphaMode MASK`.
- **Fir LODs** (`wk_fir_*_lod`) are impostors: three crossed planes (12 vertices) with an albedo x AO map and a camera-space normal map rendered
  from the `_c` tree of the same size (`textures\real\imp_fir_<size>_{d,n}`).
- **Crowd.** `crowd_person`, `crowd_person_b..f` (about 2.5k triangles) and `_lod` (about 0.8k); the game picks a variant at random
  (`RallyProps.CrowdVariants`) and tints it lightly.
- **Animated assets.** A script with `ANIMATED = True` is exported with its scene animation as ONE clip named after the scene (`CLIP`, default
  `fly_loop`; the `_loop` suffix makes Godot import it looping). `sky_santa_sleigh` (about 48k vertices) and `sky_santa_sleigh_lod` (about 9k,
  same node names and clip): nine reindeer (`Deer1..8`, `Rudolph`; parts `Body_*` > `Head_*`, `Leg??_*` > `Shin??_*`), `Sleigh`, `Sack`, `Santa`,
  `WaveArm`, `Harness`, and the empty `Trail` behind the sleigh (0, 0.55, -1.85 in glTF axes). 0.8 s gallop, 21 sampled frames; root motion zero.
  Forward is glTF +Z, the sleigh floor centre is the origin, the team reaches 15.8 m ahead. Not wired into the game yet.

## Track critters (2026-12-15): `critter_*.py`

**Rebuilt cast (2026-12-15, astra):** the game's `critter_*` GLBs (reindeer, penguin, toy_soldier, snowman, snowball, elf, present, bauble, gate_post, yeti, each with `_lod`) now come from `build_critter_cast.py` (geometry from `web/play/js/rallycritters.mjs`, shared with the phone; one baked photo-PBR atlas per model from the CC0 library; rigid parts with pivots and logical chains in `critter_anims.json`). Build: `tools\run_blender.ps1 -A @('-b','--factory-startup','--python','assets-src\rally\build_critter_cast.py','--','--out','<dir>','--node','<node.exe>')`, rename `<kind>.glb` to `critter_<kind>.glb` (soldier: `critter_toy_soldier`), `share_textures.mjs <dir> game\assets\minigames\rally`, copy `critter_anims.json` to `game\assets\minigames\rally\` and `web\play\`, then `tools\godot\import.ps1 -NoBuild`. The older `rally_real_critters.py` kit below still builds the windmill.

- **Kit.** `rally_real_critters.py` holds every critter builder (reindeer, snowman, snowball, penguin, toy soldier, elf, gate post, bauble,
  windmill, yeti) plus shared helpers: `as_part` (moves a part's origin to its pivot and parents it to the root), jingle bells, holly sprigs,
  ribbon bows, eye catch-lights, `flat_uv` (one UV for untextured materials, so box-projection seams do not inflate the GLB vertex count).
  The `critter_<name>.py` scripts are three-line wrappers (`TEXTURES = False`). Herd critters have a `_lod` twin (about 25 % of the vertices,
  same part names and pivots).
- **Parts.** Every animated part is a direct child of the root, named exactly, origin at its pivot, in rest pose; the rest is `Body` (or a
  single static object for the gate post, bauble and snowball). Front faces Blender -Y (glTF +Z); origin on the ground at the footprint centre,
  except the snowball (ball centre) and the bauble (top of the hook, centre 1.6 m below).
- **Fur and skin** are metaball sculpts with per-vertex colour zones baked by `rally_real_santa.bake` into `textures\real\critter_*_{d,n,orm}.jpg`
  (from the own `deerfur` hair swatch). Hair cards use `card_mat` (alpha MASK, per-material tint, since the game ignores vertex colours).
- **Pose check.** `posecheck_critters.py` appends the built `_build\critter_*.blend` files side by side and rotates each part (env `CRITTERS`
  selects). Render it with `build.ps1 -Previews <dir> posecheck_critters.py`, then delete `_build\posecheck_critters.*` (junk).
- **Install.** Copy only the `critter_*.glb` files to a temp folder and run `share_textures.mjs <temp> game\assets\minigames\rally`, then
  `tools\godot\import.ps1 -NoBuild`.
