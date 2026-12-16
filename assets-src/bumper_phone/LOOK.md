# Bumper Bash phone look

This is the compact shader and art direction sheet for the landscape WebGL2
phone recreation.  All dimensions are metres and all colours are sRGB hex.

## Ice rink

- Use ice texture **set A** (`ice_d_5186e147`, `ice_n_45da2ee2`,
  `ice_orm_a46b694a`). Tile every 2.2 m in world space. Keep the photograph
  at 42% strength over the stylised base, with very soft concentric ice bands
  in `#DDF3FF` and `#BFE6FF`.
- Add thin white skate arcs at 65% opacity and an 8% opacity snowflake emblem
  centred on the rink.  Keep small glossy sparkle points rare, about one per
  5 m², in `#FFFFFF`.
- The outer rim is frosted white `#F7FCFF`, with a 2 px-equivalent plum ink
  line `#3A2348` just inside the edge.
- The next breaking band gets a peach wash `#FFC79E` at 32% opacity. Draw crack
  lines in `#F2364B` at 85% opacity and pulse the exposed edge orange
  `#FF8A1F` from 0.8 to 1.0 at 2.2 Hz.  The break animation lasts 1.1 s.
- Use a clear-coat/specular response around 0.78, roughness 0.20 on clean ice,
  and sheen 0.18.  The frosted rim raises roughness to 0.55 and removes the
  clear coat.

## Shore snow and lake

- Use snow texture **set A** (`snow_d_5a9f7522`, `snow_n_2cf184f4`,
  `snow_orm_5749a41b`). Tile at 3.0 m. Tint the photo toward `#F4F7FC` with
  75% texture strength and a cool `#EAF3FF` ambient lift.
- Lake water is `#5D9CC6` near the rink and grades to `#214C73` at the far
  edge. Add two scrolling ripple normals, sparkle flecks in `#BFE6FF`, and
  lower brightness to 55% directly beneath the ice edge.  Water roughness is
  0.16 near the camera and 0.28 at the far shore.

## Sky and atmosphere

- Use a vertical gradient from `#19365B` at the top to `#B7D9EE` at the
  horizon.  The sun is above camera-left, direction `(-0.55, -0.35, 0.76)`,
  colour `#FFF1CF`, intensity 2.2.
- Ambient fill is `#A9C7E3` at 0.42.  Use blue-grey fog `#91B4CE`, linear
  start 18 m and end 48 m for cameras 10–30 m from the rink.  Keep the plum
  ink line readable through the fog.

## Player balls

- Keep the TV shell idea.  The plastic shell is about 25% opaque in the slot
  colour, with an equatorial band and the second/third tone as dots or short
  stripes.  Preserve the white glossy highlight and plum silhouette line
  `#3A2348`.
- Add real clear-plastic reflections from the sky and rink, a thin rim light
  in the slot colour, and a darker contact shadow under each ball.  Blend
  reflection strength from 0.35 at the centre to 0.70 at the grazing angle.
  The shell stays readable over the ice and never becomes fully opaque.

## Graphics levels

- **High** keeps the GLB models, 1024 px photo textures, normal and ORM maps,
  clear-coat/transmission, animated cracks, ripples, fog, and sparkle passes.
- **Standard** uses the same GLB models and full shader layout with 512 px
  textures, one ripple layer, reduced sparkle count, and half-resolution fog.
- **Low** drops all photo textures and normal/ORM maps.  Use flat mean colours,
  cheap Lambert plus a single specular term, static cracks, and no refraction.
- **Basic** drops the GLB models.  Use procedural cylinders, wedges, slabs,
  bulbs, and poles with flat mean colours, one directional light, and no
  ripple, fog, transmission, or sparkle pass.

The build script writes `bumper_phone_props.glb`, `bumper_phone_props.json`,
and `qa_sheet.png` beside this file's configured output.  It chooses ice set A
and snow set A.  Run Blender 5.2 headless with
`blender -b --factory-startup --python-exit-code 1 --python assets-src/bumper_phone/build_bumper_props.py -- [--out DIR]`.
Set `PE_OUT` to override the output directory.  The output directory is made
automatically, and a failed headless QA render prints a warning while leaving
the GLB and JSON intact.
