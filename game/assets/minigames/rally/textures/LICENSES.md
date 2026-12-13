# Rally surface textures

The tiled PBR surfaces of the rally world (`surf_albedo.res`, `surf_normal.res`, `surf_orm.res`: three BPTC-compressed,
mipmapped Texture2DArray resources, 8 layers of 1024 x 1024) are baked from the ambientCG sets below by
`tools/godot/bake_rally_surfaces.gd`. All sets are licensed **CC0 1.0** (public domain, https://docs.ambientcg.com/license/).
No AI-generated imagery is used.

| Layer | Used for | ambientCG set | Licence |
|---|---|---|---|
| 0 | fresh snow (ground, verge) | Snow006 | CC0 1.0 |
| 1 | packed snow (snow and slush road surfaces) | Snow013 | CC0 1.0 |
| 2 | ice (frozen lake, ice road) | Ice002 | CC0 1.0 |
| 3 | wood planks (bridges) | WoodFloor043 | CC0 1.0 |
| 4 | cobbles / paving (village, rock verge, mud) | PavingStones152 | CC0 1.0 |
| 5 | steel plate (factory) | DiamondPlate008A | CC0 1.0 |
| 6 | gingerbread (slab sides, pylons) | Cork003 | CC0 1.0 |
| 7 | asphalt (road) | Asphalt033 | CC0 1.0 |

Source: https://ambientcg.com (download `<id>_1K-JPG.zip`). Colour, NormalGL, Roughness, AmbientOcclusion and Metalness maps are
packed as albedo (sRGB), normal (OpenGL), ORM (R = AO, G = roughness, B = metal).

## Rock (surface layer 8)

| Files | Used for | ambientCG set | Licence |
|---|---|---|---|
| `rock_d.jpg`, `rock_n.jpg`, `rock_orm.jpg` (packed by `tools/godot/pack_rally_rock.gd`) | tunnel and gallery outer faces, cliff strata | Rock030 | CC0 1.0 |

## Trail (surface layers 9 and 10)

The unpaved shortcuts (section `trail`) use a second 2-layer Texture2DArray (`trail_albedo.webp`, `trail_normal.webp`, `trail_orm.webp`, 2 x 1
slices of 1024 x 1024), packed by `tools/godot/bake_rally_trail.gd` the same way as the surfaces above.

| Layer | Used for | ambientCG set | Licence |
|---|---|---|---|
| 9 | rutted dirt (woodcutters' track, creek banks, mud) | Ground048 | CC0 1.0 |
| 10 | gravel (gravel track, creek bed) | Gravel022 | CC0 1.0 |
