# Jingle Pop effect and radar art

Run from the repo root in separate factory-startup Blender processes. The two scripts share `pop_render.py` and the photo material recipes in `../rally`. Outputs are straight-alpha sRGB PNGs.

```powershell
blender -b --factory-startup --python-exit-code 1 -P assets-src/pop/build_debris.py
blender -b --factory-startup --python-exit-code 1 -P assets-src/pop/build_radar.py
```

Copy `out/fx/pop_debris.png` to `game/assets/minigames/pop/fx/` and `out/ui/pop_radar_*.png` to `game/assets/minigames/pop/ui/`. The existing `build_decals.py` independently produces the five ground marks in `out/fx/`.

## Gingerbread Hill house

`build_hill_house.py` (astra, standalone) builds the gingerbread house set into the hill crest: `pop_hill_house.glb` (TV) and
`pop_hill_house_lod.glb` (phone), `pop_hill_house.json` (counts, bounds, materials, anchors) and Cycles previews with a mock of the hill.
Textures: the CC0 sets in `assets-src/rally/textures` (`real/house_cookie|icing|candy`, built by `textures/build_house_textures.py`, plus
`real/snowpack`, `real/powder`, `1024/stone`).

    powershell -NoProfile -ExecutionPolicy Bypass -File C:\source\PartyElephant\.local\aiml\blender_remote.ps1 -Script assets-src\pop\build_hill_house.py `
      -Args '--tex','assets-src/rally/textures','--out','C:/tmp/hh/build','--previews','C:/tmp/hh/prev' -Inputs assets-src/rally/textures/real,assets-src/rally/textures/1024 -OutDir C:/tmp/hh

Install: copy the two GLBs to a temp folder, `node assets-src\rally\share_textures.mjs <temp> game\assets\minigames\rally`, then
`textures\phone_lib_512.py` and `tools\phone_texture_means.py` (as `install_pop.ps1` does) and `tools\godot\import.ps1`.

Frame: origin on the plateau at the house centre (world 0, 4.5, -41), front (Blender -Y, glTF +Z) toward the arena. The gameplay shapes it
must fit (the script asserts them): the roof deck is the sim's `hillSummit` disc (r 5.8, flat at 4.52 inside it, flush on the roof entrance
arc where the `summitPath` spiral arrives, phi 318..345 degrees), the walls stand in the summit block's skirt (r 5.8..6.5, decoration to
6.65) and go down under the spiral, the rim trim stays under 0.32 m above the deck, and the `Chimney` stands inside the `ridgeRockN` solid
(smoke from the `SmokeAnchor` empty). TV: `PopLandmarks.BuildGlbHillHouse`; phone: `models3d.js` `hillHouse`, drawn by `pop3d.js`.

## Debris

The atlas is 1024 × 1024 with eight columns and eight rows. For index i, the 128 × 128 source rectangle starts at (128 × (i % 8), 128 × floor(i / 8)) from the top left. Pick one cell per particle at spawn and keep that cell through its lifetime. Use straight alpha with lighting on 0–51 and additive blending on 52–63. Keep modulation white to preserve the photographed material colours.

| Indices | Art in index order | Use |
|---|---|---|
| 0–3 | Flight, mantle, orange bib, cream down | Robin hit, drifting |
| 4–7 | Torn wraps, four different curls | Present burst |
| 8–11 | Dense dark cake crumbs | Fruitcake hit |
| 12–15 | Cherry, lime, citrus, raisin | Fruitcake bounce |
| 16–19 | Cream beads, round to stretched | Eggnog splash |
| 20–23 | Red printed cracker scraps and strips | Firecracker burst |
| 24–25 | Two twisted steel spring fragments | Jack trigger |
| 26–27 | Brass and red toy stars | Jack trigger |
| 28–31 | Pine, ruby, brass, tin confetti | Jack or present |
| 32–35 | Four silvered blue glass shards | Bauble break |
| 36–39 | Four ice chunks with packed caps | Snow Cannon |
| 40–43 | Four white snow clumps | Snowball hit and orbit block |
| 44–45 | Two holly leaves | Wreath block |
| 46–47 | Velvet and rose hearts | Group Hug |
| 48–51 | Four charcoal flecks | Soot over the existing dark puffs |
| 52–55 | Orange sparks of increasing width | Fuse, cracker |
| 56–59 | Four-, six-, four-, eight-point glints | Key, tow, switcheroo |
| 60–63 | Pink, ice blue, lime, red sparkles | Sugar Rush |

## Radar

All rectangles below are in logical panel pixels at 1080p. Double them for the native art. Keep the panel background and the existing initial badges in code.

| File suffix after `pop_radar_` | Native size | Logical destination |
|---|---|---|
| `snow.png` | 720 × 660 | (0, 0, 360, 330) |
| `cocoa.png` | 720 × 660 | Same rectangle. Clip to the flooded region with the game radius. |
| `frame.png` | 720 × 660 | Same rectangle. Includes the glass glints, turned base and top star. |
| `holly.png` | 80 × 80 | (8, 24, 32, 32), (320, 24, 32, 32), (8, 290, 32, 32), (320, 290, 32, 32). Mirror for the other corners. |
| `tree.png`, `house.png`, `tunnel.png`, `workshop.png`, `cannon.png` | 64 × 64 each | Centre a 20 × 20 rectangle on the projected landmark. |
| `gift.png` | 64 × 64 | Centre a 10 × 10 rectangle on the projected item box. |

Use centre (180, 165) and radius 139 for gameplay positions. The snow and cocoa overlap the inner brass lip by one logical pixel. Draw snow, clipped cocoa, course geometry, landmarks and gifts, frame and holly, then player badges. To clip the cocoa with a textured polygon, keep UVs panel-relative, (x / 360, y / 330), so the swirls stay fixed as the flood advances.
