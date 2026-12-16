# Full 3D models on the phone

The phone's Rally and Pop 3D views (`web/play/js/rally3d.js`, `pop3d.js`) draw the TV's GLB models, with every player's avatar driving their kart, on every phone with WebGL2. A weak or slow phone gets the same models in a reduced form (the Low level), never the procedural box karts and blob drivers: those are only drawn when the player picks Basic in the settings sheet, or when the phone has no WebGL2.

## Levels

| Level | Cars | Drivers | Textures | Shader | Pixel ratio | Picked by |
|---|---|---|---|---|---|---|
| High | `car_*.glb` (~6.5k triangles) | the avatar glb, posed on the CPU (~7k triangles) | 1024 px originals | full PBR | ≤ 2 | auto (fast GPU, ≥ 8 GB) or the player |
| Standard | same | same | 512 px copies | full PBR | ≤ 2 | auto or the player |
| Low | the TV's far LOD `car_*_lod.glb` (~2.2k) | `characters/lod/<id>.glb` (~2k, pre-posed) | none: flat mean colours (the avatar keeps its 256 px face atlas) | lite | ≤ 1.5 | auto (any failed check, slow benchmark, slow while playing) or the player |
| Basic (`light`) | procedural boxes | procedural blob | none | toon | ≤ 2 | the player only; automatically only without WebGL2 |

In the settings sheet the choices are Auto, High, Standard, Low and Basic (zh-TW: 自動, 高, 標準, 低, 簡易). The stored value of Basic is still `light`, so a player who picked the old Light keeps the box karts.

On High and Standard, rival karts beyond `KART_FULL_RANGE` (55 m, in the fog) use the Low variant of the car and the driver, so far karts are never boxes either. While a model loads, the other variant is drawn if it is already on the GPU. The procedural mesh only fills the first seconds before either variant has loaded, or a model that fails to load in both variants.

## Pieces

- `web/play/js/glb.js` is a GLB loader and PBR renderer for WebGL2 with no libraries. It handles:
  - meshes and materials (metallic-roughness, normal, occlusion and emissive maps, clearcoat, emissive strength), with KHR_texture_transform baked into the UVs
  - node TRS animation (the sleigh's `fly_loop`)
  - a static skin pose (`skinPose: { clip, t }`): a skinned mesh is posed once on the CPU (linear blend skinning, four influences) and then drawn like any rigid part. The avatars use this with `hold_loop` at t = 0, the TV's hands-on-the-wheel pose.
  - slot paint that mirrors the TV's `pop_kart_tex.gdshader`

  Primitives are merged per material across the whole model. Each vertex carries a part index into a per-draw matrix palette, which gives rigid skinning for animated nodes and wheels. A car is about 10 draws and the sleigh with its 9 reindeer is 9. Textures are external and shared between models (`textures/lib/`), decoded with `createImageBitmap` and uploaded one per task. KTX2 is not used.
- `web/play/js/models3d.js` holds `MODEL_SPECS`: which GLB, fit size, anchor, yaw and clip for each model, all copied from the TV's ModelRegistry. It also has the hookup used by the views:
  - `fit()` for props
  - `kart()` for cars: wheel spin and steer through the shared WheelTracker, plus the DriverSeat socket
  - per-frame light and fog taken from the view
  - `avatar()` for drivers: on every level but Basic (`opts.avatars: false` turns it off), each kart's DriverSeat holds the player's real avatar at `AVATAR_SEAT` (scale 0.85, lift -0.15; larger than the TV's 0.5 so the head shows above the seat back in the chase camera). High and Standard load `game/assets/characters/<id>.glb` (about 6.8k triangles, one draw). Low and far karts load `game/assets/characters/lod/<id>.glb`. The views get the avatar id from the player list through `opts.avatarOf`. Bots have avatars too. A player with no avatar id keeps the procedural driver figure.
  - two variants per model key: the full one, and the low one (key suffix `@low`). The low variant uses the TV's far LOD glb where there is one (cars, sleigh) and the avatar LOD. It is loaded with `flat`: glb.js replaces each shared library texture by its mean (`textures/flat_colors.json`): base colour × factor, roughness and metalness scaled by the ORM means, and an emissive mean. Normal and occlusion maps are dropped, and nothing from `textures/lib*` is fetched. Embedded maps (the avatar face atlas) and the base maps of cut-out MASK / BLEND cards stay textured. An untextured model merges into one draw per alpha mode, so a Low car is 1 draw instead of about 10. The low variant is drawn with `glbRenderer(gl, { lite: true })`, a cheaper fragment shader: no normal mapping, Blinn-Phong instead of GGX with the split-sum environment, and no clear-coat lobe.

  Models load lazily, one at a time, when first drawn. Until a GLB is ready, the other variant is shown if it is loaded, and otherwise the procedural mesh. The train is generic: `trainLoco` and `trainWagon` take any GLB, and a spec with a `null` url (the wagon for now) falls back to the procedural mesh. The gift chute is `prop_gift_chute.glb`. Jingle Pop's gingerbread house in the hill crest (`hillHouse`) is the phone LOD `pop_hill_house_lod.glb` (about 4.7k triangles, its roof the drivable summit), drawn in place of the light house mesh, which `pop3d.js` keeps as its own mesh for the light level and while the GLB loads. On Standard and Low the sleigh uses the TV's far LOD, `sky_santa_sleigh_lod.glb` (on Low untextured).
- `web/play/js/gpucaps.js` decides the mode with no prompt.

## Decision (gpucaps.js)

0. The player's own choice (`pe.gfx`: auto, high, standard, low, light) wins over steps 2 to 4. FrameWatch then only shows a hint.
1. `?models=full|low|light` forces a mode, and `?models=auto` clears the stored decision. `?tex=512|1024` forces the texture size.
2. Static checks. No WebGL2 means Basic (light), the one automatic way there, because the GLB renderer needs WebGL2. Any other failure means Low:
   - WebGL2 without a major performance caveat (this one: Basic)
   - `MAX_TEXTURE_SIZE` ≥ 4096
   - `deviceMemory` ≥ 4 GB (when the browser reports it)
   - `hardwareConcurrency` ≥ 4
   - the unmasked renderer is not on the `WEAK_GPUS` list (software renderers, old Mali / Adreno / PowerVR / Intel HD, Vivante, VideoCore, old Tegra)
3. Join-time benchmark (`probeModels`, run 1.5 s after the phone page boots). On a 512² canvas it renders one full-screen pass and 160 quads with a PBR-like shader, then times 4 frames synced by readPixels. Standard or High need ≤ 12 ms per frame, and a slower or failed benchmark means Low. The Radeon 8060S takes 0.5 ms. The result is stored in `localStorage` (`pe.models`, version 3: `mode` is `full` or `low`) per GPU string and re-tested after 14 days. Version 2 records, which could say `light`, are ignored, so the benchmark runs again.
4. While playing, `FrameWatch` switches an automatic High or Standard to Low if the game runs under 30 fps for 5 s. It skips the first 4 s and the moments around a model load. The view swaps in place: each full model stays until its low variant is on the GPU, and the pixel-ratio cap drops to 1.5. The demotion is stored and retried after 3, 6, 12 … (at most 30) days. Low is never demoted further. When Low (or a manual choice) is still slow, the view shows the "lower Graphics?" hint, which leads to the settings sheet.
5. Texture size: the 512 px copies (`textures/lib_512/`, written by `tools/godot/phone_textures.gd`) are the default. The 1024 px originals go only to phones with ≥ 8 GB memory (or memory not reported) and a benchmark ≤ 4 ms.

`weakDevice()` (memory ≤ 3 GB or ≤ 4 cores) is the older Sizzle heuristic, now shared from the same module. Sizzle has no GLB models; its Low is a 1.25 pixel-ratio cap.

## Scenery (Rally, Standard and High)

On Standard and High the Rally view also draws the TV's scenery (`web/play/js/rallyscenery.js`); Low and Basic keep the flat vertex-coloured world. A live demotion to Low keeps the scenery meshes but drops the texturing and the sky. `?scenery=0` turns it off for comparisons.

- **Ground**: the TV's CC0 surface sets (`RallySurfaces`: snow, packed snow, ice, planks, cobbles, steel, gingerbread, asphalt, rock, dirt, gravel) as one WebGL2 texture array. Standard uses 256 px albedo (145 KB). High uses 512 px albedo plus an RG normal map (1.4 MB). A vertex picks its layer through its colour alpha (2 + layer). As on the TV, the texture modulates the vertex colour around the layer's mean, triplanar, and fades out between 45 and 140 m. Asphalt and packed snow also get the TV's worn-road pass (patchy wear, grit, salt flecks). Tunnel bores and mouths take layers by their palette colour.
- **Terrain**: a port of the TV's height field (`web/play/js/rallyterrain.js`, `RallyTerrainField.cs`, same seed and noise). It has rolling snow, a cornice drop past every verge, embankments under raised roads, ravines under gaps, frozen lakes and mountains at the rim. It replaces the flat ground plane. The near grid uses 6 m cells on High and 8 m on Standard, and the far grid out to the rim uses 24 or 32 m cells. Its fog thins with height, so the mountains show above the valley haze. The view's far plane reaches 750 m.
- **Sky**: a dome drawn as one full-screen triangle, using the TV's dome colours by time of day, the sun's glow and stars at night. It meets the fog colour at the horizon.
- **Props**: `game/assets/minigames/rally/phone/rally_phone_props.glb`, built by `assets-src/rally/phone_props_pack.py` in Blender. It holds 23 phone LODs of the TV's roadside art: six firs with snow (700–1,600 triangles each), their impostor cards, snowman, lamp post, lantern, banner, presents, candy-cane tree, rocks, snow mound, snowbank, cottage, and the trail fence, marker and stones. They share one baked 1024 px atlas plus a normal atlas. Each piece stands on the server's obstacles, or is scattered beyond the verges on the terrain. Upright pieces get a snow mound at the foot. `glb.js bakeStatic` merges them per 40 m chunk, giving one draw per material. Within 80 m the full models are drawn; beyond that, the firs are drawn as their impostor cards (scaled to the fir's height) and props under 2.4 m are dropped.
- **Look**: `web/play/js/rallylook.js` sets the layer, colour and tiling of each surface, the sky key points, the scatter mix per level, the obstacle mapping and the mounds.

Rebuild:
- Ground textures: `tools/phone_surface_textures.py`, with any Python that has Pillow. It writes `phone/surf_*.jpg` and `surf_means.json` from the TV's `surf_*.webp`, `trail_*.webp` and `rock_*.jpg`.
- Prop pack: `blender -b --factory-startup --python assets-src/rally/phone_props_pack.py -- outdir=<dir> sheet=<png>`. The script also renders a QA sheet. Remotely, use `.local/aiml/blender_remote.ps1 -Inputs game/assets/minigames/rally`.

Tested by `web/test/rallyscenery-test.mjs`: the terrain stays under every road, and the props are deterministic and clear of the roads.

Toyland Circuit, 6 karts, DPR 2.625, 4× CPU throttling on the Radeon 8060S. The table gives the frame cost in ms (mean, three runs on a loaded machine) with the scenery off → on:

| | Standard | High |
|---|---|---|
| ms | 12.7–21.8 → 14.0–19.7 | 14.4–23.9 → 16.4–23.4 |
| drawn scenery | terrain ~2k tris, props ~31k tris in 16 draws | terrain ~3.6k tris, props ~37k tris in 17 draws |
| download added | 145 KB ground + 1.6 MB props (GLB 760 KB brotli, atlas 510 KB, normal atlas 315 KB) | 1.4 MB ground + 1.6 MB props |
| GPU memory added | 3.7 MB ground arrays + props | 22 MB ground arrays + props |

## Bumper Bash (online play, landscape)

In online play (`S.online`, or `?land3d=1` for tests) Bumper Bash runs as a landscape screen (`web/play/js/bumperscreen.js`) that redraws the TV's
shared rink (`BumperView.cs`) in `web/play/js/bumper3d.js`, under the semi-transparent stick and charge-dash of `controlleroverlay.js`. The party
laptop keeps the portrait controller. The server sends every ball at 15 Hz (`BumperBash.PhoneView`, docs/PROTOCOL.md); `bumperstream.js` plays
the samples back about 125 ms late, interpolated (a popped ball flies its arc between samples). `createBumper3D({ spectator: true })` is the same
view for the browser TV view (`BumperBash.SpectatorView`).

| Level | Avatars in the balls | Shore props | Ice and snow | Rim posts | Pixel ratio |
|---|---|---|---|---|---|
| High | the TV's avatar glbs | the Pop phone kit (firs, candy canes, snowmen, gift boxes, presents), 1024 px atlas | the TV's procedural ice and snow with the CC0 `ice_d` / `snow_d` photos at 1024 px | `bumper/phone/bumper_phone_props.glb` (when built) | ≤ 2 |
| Standard | same | same, 512 px atlas | same, 512 px | same | ≤ 2 |
| Low | the avatar LODs | the kit, flat colours, lite shader | procedural only | procedural | ≤ 1.5 |
| Basic | a blob in the slot colour | procedural pines, canes, gifts, snowmen | procedural only | procedural | ≤ 2 |

The capsule shells, the slot rings, shadows, charge halos, the ice's breaking band, shards, splashes, ripples, string lights and particles are
the TV's shaders ported to WebGL2 on every level; Standard and High add a clear-plastic reflection to the shells. `bumperlook.js` holds the
colours and texture choices (astra's spec: `assets-src/bumper_phone/LOOK.md`). Screenshots and timing: `node web/test/bumper-shots.mjs`
(with `web/test/models-serve.mjs` running; the page is `web/test/bumper-view.html`, fed by the stand-in sim `web/test/bumper-fake.mjs`).

## Building the Low assets

- Avatar LODs: `powershell -ExecutionPolicy Bypass -Command "& .\tools\run_blender.ps1 -A @('-b','--factory-startup','--python','assets-src\characters\phone_lod.py','--')"` (options after `--`: `ids=a,b target=2000 tex=256`). For each of the 72 avatars, Blender poses the skinned chibi in the first frame of `hold_loop` (the pose the phone bakes for the full model), applies the armature, decimates it (collapse) to about 2,000 triangles from about 7,000, scales the face atlas to 256 px and exports a static GLB (no skin, no animation) to `game/assets/characters/lod/`. That folder has a `.gdignore`, so the TV never imports it. The LODs are about 66–77 KB each (54 KB brotli) against 370–500 KB (147 KB brotli). Together they add 5.0 MB to the repo. Re-run after the avatars are rebuilt.
- Car LODs: the TV's own `car_*_lod.glb` (same `Wheel_*` and `DriverSeat` nodes), now published to the phones too.
- Flat colours: `"C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" -I tools\phone_texture_means.py` (Pillow) writes `game/assets/minigames/rally/textures/flat_colors.json`: the mean linear RGBA of each base-colour map and the mean of each ORM map (8 KB, 2.4 KB brotli). Re-run after `textures/lib` changes. Its name is outside `/textures/lib` on purpose, so it is not cached as immutable.

## Serving

The GLBs and textures are served at `/models/` by:
- the cloud host: published into `play/models/rally` by `PartyElephant.Cloud.csproj` and `deploy/deploy-azure.ps1`
- the dev phone transport: straight from `game/assets/minigames`

The avatars are served at `/models/characters/` (GLBs only) from `game/assets/characters`, and their low variants at `/models/characters/lod/`, by both hosts.

GLBs are brotli/gzip compressed. Textures have content-hashed names and are cached immutable. GLBs are `no-cache`, so a re-export is picked up.

Per minigame download, measured by the harness below with 6 karts and 6 avatars (raw bytes the loader fetched, GLBs uncompressed): High about 28.7 MB, Standard about 8.9 MB (now including about 2.5 MB of avatars, 0.9 MB brotli), Low about 2.3 MB. Over the wire with brotli GLBs, the 6 Low cars are 196 KB (522 KB full) and the 6 Low avatars are 325 KB (879 KB full). Low fetches no texture library at all.

When a minigame gets a new model, add it to `MODEL_SPECS` and to the GLB lists in the csproj and deploy script. If the TV has a far LOD of it, set the spec's `lite` URL so Low uses it.

## Testing

`node web/test/models-serve.mjs` starts a static server on port 47820. `node web/test/models-shots.mjs .local/shots` then takes real-GPU headless Chrome screenshots and frame times for `rally-full rally-light pop-full pop-light`, plus `rally-high rally-standard rally-low` and the same for `pop`. A `+close` suffix (`rally-low+close`) turns two rivals toward the camera so the drivers' faces can be checked. `THROTTLE=4` adds DevTools CPU throttling and `DPR=2.625` sets a phone-like pixel ratio. The `rally-auto` case also runs the join-time benchmark. Under `THROTTLE=40` it also exercises the live demotion to Low.

Frame cost (JS plus GPU wait, mean / p95 ms) on the Radeon 8060S with 6 karts, DPR 2.625 and 4× CPU throttling:

| | High | Standard | Low | Basic |
|---|---|---|---|---|
| Rally | 6.0 / 9.0 | 6.1 / 9.2 | 4.4 / 6.2 | 2.6 / 3.1 |
| Pop | 6.6 / 8.5 | 5.7 / 7.4 | 4.4 / 6.1 | 2.9 / 3.4 |
| draws (rally) | 100 | 85 | 16 | – |
| triangles (rally) | 388k | 151k | 94k (45k of it the sleigh LOD) | – |

Low also renders 44 % fewer pixels than Standard at its 1.5 pixel-ratio cap.
