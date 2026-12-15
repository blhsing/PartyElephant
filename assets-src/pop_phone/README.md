# Jingle Pop phone scenery

These offline Blender 5.2 builds derive the phone scenery from the TV assets in this checkout. They need Pillow with WebP support and NumPy in Blender's Python. No extra mesh or baking add-ons are needed. Use the same Blender, NumPy, Pillow and libwebp versions for reproducible builds. The layout, sampling order, vegetation seed and Cycles seed are fixed.

## Build

Run from the repository root. Use separate background processes so each job starts with clean Blender data. The exit code option makes a Python exception visible to a batch runner.

```sh
blender -b --factory-startup --python-exit-code 1 --python assets-src/pop_phone/build_kit.py --
blender -b --factory-startup --python-exit-code 1 --python assets-src/pop_phone/build_ground.py --
blender -b --factory-startup --python-exit-code 1 --python assets-src/pop_phone/build_backdrop.py --
```

Each script accepts `--root <repo>` and `--out <directory>` after the separator. The root defaults to two levels above this folder. Each output override is the exact directory for that job. Defaults are under `game/assets/minigames/pop/phone/`.

| Script | Output directory | Contents |
| --- | --- | --- |
| build_kit.py | phone/ | 24 GLBs, shared WebPs at two sizes, kit.json |
| build_ground.py | phone/ground/ | 9 pairs of WebPs at two sizes, ground.json |
| build_backdrop.py | phone/backdrop/ | Two RGBA panoramas and backdrop.json |

For a quick test in an empty directory or a geometry rebuild against an existing atlas, use for example

```sh
blender -b --factory-startup --python-exit-code 1 --python assets-src/pop_phone/build_kit.py -- --only firTree,snowman,cottage,trainLoco --out game/assets/minigames/pop/phone-test
```

Use a comma-separated list of IDs, aliases or TV stems. A first partial build makes a subset atlas. With an existing kit.json, the builder reuses the saved atlas rectangles and only rewrites selected meshes and the manifest. A new material requires a full build. Run without `--only` after editing a source photo, changing UV tiling, adding models or editing the packing algorithm. Deploy a full build's GLBs and sheets together. The panorama accepts `--samples 2` for a preview, default 6. It uses Cycles and stages its camera PNG in a temporary child of its output directory.

## Mesh and texture contract

Serve the kit under `/models/pop/phone/`. Read `kit.json.props` by ID. Each entry includes a TV source, alias, GLB path, local metre bounds, target and measured triangles, raw and gzip byte counts, and placement. Use the same mesh cache for both heights of present. The aliases for individual train cars follow their TV stem suffixes. Keep the TV placement yaw, assuming the TV source faces local −Z. The conversion keeps the source axes and bakes node transforms. Check the locomotive nose and the tunnel mouth against the path before instancing.

For a height H use uniform scale H divided by bounds height. A fit array gives X, Y, Z extents in metres. A null height retains proportions, with the geometric mean of the horizontal scale factors. Keep the supplied vertex colours white-modulated. Apply directional light and fog once.

| GLB suffix | Alias | Placement |
| --- | --- | --- |
| firLargeB, firLargeC | firTree | Alternate at 8.4 m height, vary yaw |
| firMediumC, firMediumB | pine | Alternate at 5.4 m |
| smallFir | smallFir | 2.6 m |
| candyCane | candyCane | 3.4 m, pond edge |
| snowman | snowman | 3.4 m, face inwards |
| present | present, giftStack | 2.4 m or 2.5 m for the stack |
| giftBoxA, giftBoxB, giftBoxC | same as ID | Fit each to its TV gift mound box |
| giftWall | giftWall | Fit cell length × 3 × 1 m. Rotate alternating cells by π |
| cardboardWall | cardboardWall | Fit cell length × 3 × 0.5 m. Add a corrugated lid and glossy tape |
| boulder | boulder | Fit 2.1 × 1.45 × 2 m. Rotate and overlap for rock rows |
| cottage | cottage | 6.8 × 5.5 m footprint, face the ring |
| bakery | bakery | Half native scale once, about 10.5 × 7.5 m |
| christmasTree | christmasTree | 24.5 m, central pivot |
| trainTunnel | trainTunnel | Native size over the track |
| workshop | workshop | 6.6 m, turn windows toward play |
| trainLoco, trainTender, trainGifts, trainCoach | same as ID | Use TV train scale. Put wheel contact on rail heads |
| lantern | lantern | Native scale, subtract scaled height from suspension point |

The importer reads static, dense, uncompressed glTF triangle primitives and their active scene. It uses the TV library convention of aligned base, normal and ORM UVs. It applies the primary texture transform. The Blender reduction keeps corner attributes through welding, planar cleanup and collapse. Small feature materials get a separate budget. For disconnected foliage it samples connected cards by area and spatial coverage. Very long UV spans are compressed uniformly within a material on that mesh to fit three repeats. Materials without a base photo receive subtle real Pop photo grain beneath the TV tint.

The atlas bake filters colour in linear light, normalises tangent normals, applies ORM factors, dilates cutout colours and extrudes 16 texels on every side at High and 8 at half size. A material region can be shared by many disconnected faces. Keep mip levels within these borders when sampling far away. Prefer the existing TV impostors for distant firs. Use a common GPU texture cache keyed by resolved URL, including across GLBs.

* High uses 2048² `atlas_{d,n,orm,e}.webp` and 1024² `cards_{d,n}.webp`. Use the emissive map on the entire opaque batch with factor one. Non-emitting regions are black. Share the same ORM image between occlusion and metallic/roughness. Treat D and E as sRGB and N and ORM as linear. Derive tangents in the phone loader.
* Standard substitutes `_512.webp` for `.webp` on all six URIs. Actual sides are 1024 and 512. Low uses these same half-size resources with the cheap lighting path. Keep D, vertex colour, card alpha and preferably E. N and ORM fetches may be skipped. Basic retains current light meshes.
* Cards use two-sided MASK at 0.5, depth writes on. Each file has at most one primitive per sheet family. WebP is referenced directly via the image URI for glb.js. Generic glTF viewers that require an extension declaration for WebP may need adaptation.

The printed totals cover one of each mesh plus the active texture tier. The gzip estimate assumes the server compresses GLB responses. WebPs are already compressed. The output contains regular GLBs and no gzip sidecars. Ground, backdrop, manifests and existing impostors are separate. Read `kit.json.totals` and each job's manifest for actual byte counts. Compare the browser transfer column with the estimate.

## Ground and horizon

For High use 512² ground images. For Standard and textured Low use 256². The colour map is untinted sRGB. Apply the specified linear tint once after decoding. The linear packed map contains OpenGL normal XY in RG and final roughness in B. Reconstruct positive Z and renormalise. Use world X, −Z on horizontal faces, with a corresponding tangent basis on ramps. Use the metres per repeat from `ground.json`. The manifest includes dampness, paint, bank, frost, deep ice and worn steel settings. Blend perturbed normals before normalisation. Keep the bank above the paint. Continue the same ice UVs over raised and broken plates.

Use `backdrop_4096.webp` at High and `backdrop_2048.webp` at Standard or Low. Draw behind opaque geometry, over the gradient sky. The band already includes haze. Sample a unit view direction with top-left image coordinates. Repeat horizontally across north and clamp vertically. Above +14° use the sky alone. Extend the bottom texel below −2° until the arena hides it.

```glsl
float u = fract(atan(dir.x, -dir.z) / 6.28318530718);
float v = (14.0 - degrees(asin(clamp(dir.y, -1.0, 1.0)))) / 16.0;
```

The panorama uses sixteen overlapping rectilinear Cycles views, resampled in premultiplied linear light and delivered as straight alpha. Sky colours and the sun direction are in `backdrop.json`. Check the north wrap, transparent skyline, village at −0.62 radians and low sun at atan2(−0.83, 0.49). Check small-screen readability of the snowman's nose, bows, wheels and warm window islands in both texture tiers before shipping.

## Provenance

The models, alpha cards, impostors, TV colours and material assignments come from Party Elephant's existing astra-made GLBs in `game/assets/minigames/rally/`. The exact prop stems are in the builder's MODELS table. The background reuses wk_fir_medium_lod, wk_fir_large_lod, deco_cottage_lit and wk_lake_lodge. Keep the project's original model rights and notices with the derived assets.

The photo maps are from the project's CC0 ambientCG and Poly Haven libraries under `game/assets/minigames/rally/textures/lib/` and the Pop ambientCG set in `game/assets/minigames/pop/textures/`. See the latter's LICENSES.md and the existing rally texture notices. The ground uses asphalt031, snow006, snow010a, ice002, rock030, wood035, gravel022, rust009 and cardboard002. The landscape uses rock030 and snow006. Fallback surface grain can also use metal032 and bark014. CC0 applies to the source photos. All inputs are local.
