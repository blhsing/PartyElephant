# Full 3D models on the phone

The phone's Rally and Pop 3D views (`web/play/js/rally3d.js`, `pop3d.js`) draw the TV's GLB models when the phone can handle them. Phones that can't keep the light procedural meshes, which are unchanged.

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
  - `avatar()` for drivers: on the 1024 px tier (or `opts.avatars`), each kart's DriverSeat holds the player's real avatar (`game/assets/characters/<id>.glb`, about 6.8k triangles and one draw each) at `AVATAR_SEAT` (scale 0.85, lift -0.15; larger than the TV's 0.5 so the head shows above the seat back in the chase camera). The views get the avatar id from the player list through `opts.avatarOf`. The 512 px tier and light mode keep the procedural driver figure.

  Models load lazily, one at a time, when first drawn. The light mesh is shown until the GLB is ready. The train is generic: `trainLoco` and `trainWagon` take any GLB, and a spec with a `null` url (the wagon for now) falls back to the procedural mesh. The gift chute is `prop_gift_chute.glb`. On the 512 px tier the sleigh uses the TV's far LOD, `sky_santa_sleigh_lod.glb`.
- `web/play/js/gpucaps.js` decides the mode with no prompt.

## Decision (gpucaps.js)

1. `?models=full|light` forces a mode, and `?models=auto` clears the stored decision. `?tex=512|1024` forces the texture size.
2. Static checks. Any failure means light:
   - WebGL2 without a major performance caveat
   - `MAX_TEXTURE_SIZE` ≥ 4096
   - `deviceMemory` ≥ 4 GB (when the browser reports it)
   - `hardwareConcurrency` ≥ 4
   - the unmasked renderer is not on the `WEAK_GPUS` list (software renderers, old Mali / Adreno / PowerVR / Intel HD, Vivante, VideoCore, old Tegra)
3. Join-time benchmark (`probeModels`, run 1.5 s after the phone page boots). On a 512² canvas it renders one full-screen pass and 160 quads with a PBR-like shader, then times 4 frames synced by readPixels. Full mode needs ≤ 12 ms per frame. The Radeon 8060S takes 0.5 ms. The result is stored in `localStorage` (`pe.models`) per GPU string and re-tested after 14 days.
4. While playing, `FrameWatch` drops to light if the game runs under 45 fps for 5 s. It skips the first 4 s and the moments around a model load. A demotion is stored and retried after 3, 6, 12 … (at most 30) days.
5. Texture size: the 512 px copies (`textures/lib_512/`, written by `tools/godot/phone_textures.gd`) are the default. The 1024 px originals go only to phones with ≥ 8 GB memory (or memory not reported) and a benchmark ≤ 4 ms.

`weakDevice()` (memory ≤ 3 GB or ≤ 4 cores) is the older Sizzle heuristic, now shared from the same module.

## Serving

The GLBs and textures are served at `/models/` by:
- the cloud host: published into `play/models/rally` by `PartyElephant.Cloud.csproj` and `deploy/deploy-azure.ps1`
- the dev phone transport: straight from `game/assets/minigames`

The avatars are served at `/models/characters/` (GLBs only) from `game/assets/characters`, by both hosts.

GLBs are brotli/gzip compressed. Textures have content-hashed names and are cached immutable. GLBs are `no-cache`, so a re-export is picked up.

Per minigame download (512 px textures, brotli GLBs, the sleigh LOD): about 4.8 MB for Rally and 4.9 MB for Pop. The 1024 px tier (originals and the full sleigh) is about 14 MB.

When a minigame gets a new model, add it to `MODEL_SPECS` and to the GLB lists in the csproj and deploy script.

## Testing

`node web/test/models-serve.mjs` starts a static server on port 47820. `node web/test/models-shots.mjs .local/shots` then takes real-GPU headless Chrome screenshots and frame times for `rally-full rally-light pop-full pop-light`, plus `rally-high pop-high` (1024 px tier with avatars) and `rally-standard pop-standard`. On the Radeon 8060S, Pop with 12 avatars renders in about 4.2 ms per frame (p95 5.5 ms) against 2.5 ms on Standard. The `rally-auto` case also runs the join-time benchmark.
