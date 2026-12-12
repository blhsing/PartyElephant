# Jingle Rally / Jingle Pop Blender kit

Six karts, 18 Toyland Circuit props and 14 Snow Globe kit pieces, each one a parametric, deterministic Blender Python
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
