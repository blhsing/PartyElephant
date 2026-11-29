# Progress — art direction + characters (updated 2026-11-29)

## Done
- `tools/run_blender.ps1` (copy of the Ashen Abyss wrapper, same semaphore `Local\AshenAbyssBlender`).
- `docs/DESIGN.md` (palette, type, framing, icons, 36 player slots, motion, minigame cameras, phone, branding).
- Fonts chosen and installed: `game/assets/fonts/` (jf open 粉圓 2.1, Fredoka variable, OFL texts). Owner from now:
  host screens.
- Characters: 72 avatars built; `game/assets/characters/<id>.glb`, `chibi_toon.gdshader`, `chibi_outline.gdshader`,
  `portraits/<id>.webp`; `web/play/avatars/<id>.webp` + `full/<id>.webp`; `data/avatars.json`.
- Branding: `game/assets/branding/{app.ico,app_icon_256.png,logo.png,logo_mark.png}`, sources `assets-src/branding`.
- App icon (2026-11-29): app.ico has 16,20,24,30,32,36,40,48,64,72,80,96 as a flat pixel-hinted redraw of the mascot
  head (`icon_small.py`, Pillow, 8x supersample + box filter, hard edges at 16-20) and 128/256 as the detailed tile
  art (256 PNG-compressed, others 32-bit BMP with alpha). `compose.py` calls it. Sheet `assets-src/_review/icon_sizes.png`.
  The game window sets its icons itself (`game/src/Spine/WinIcon.cs`): Godot's `windows_native_icon` stretches the
  16 px entry to the small-icon size. This laptop is 3840x2160 at 125 % (title bar 20 px, big icon 40 px, taskbar 30 px).
- Review sheets: `assets-src/_review/`.
- Godot check (headless, scratch project): glbs import, 10 clips, loop flags correct, 17 bones, 1 surface.

## Not done / not verified
- The two `.gdshader` files load in headless Godot but were never rendered (no window allowed): look unverified.
- No facial animation (faces are painted textures); no cloth/hair physics bones.
- glb size is 370-505 KB each (31 MB total); meshes are not shared between avatars.
- Icons, UI textures, minigame props are specified in DESIGN.md only (other designers build them).

## Resume
See `assets-src/characters/README.md`. Edit `chibi_defs.py`, run `build.ps1 ids=<id> no-glb` and `sheet.py` to
preview, then the full build + `post.py`. Branding: `build_mark.py` (Blender) then `compose.py`.

## Avatar expressions and gestures (added 2026-11-29)

Done
- Expression sheets: `game/assets/characters/faces/` (72 per-avatar sheets, `_shared.webp`, `faces.json`; 7.6 MB),
  generator `assets-src/characters/face_expr.py` (about 8 minutes for all; `face_expr.py <ids>` for a few).
- Gesture library: `game/assets/characters/anim_lib.glb` (32 clips, 378 KB), data in `gestures.py`,
  `build.ps1 lib`. The 72 avatar glbs were NOT re-exported (they still contain the 10 base clips and the baked face).
- Godot: `chibi_toon.gdshader` (face layers), `game/src/Characters/` (`AvatarActor`, `AvatarPortrait`, `AvatarFaces`,
  enums, `AvatarTest` review scene). API: `docs/ARCHITECTURE.md` §6.
- Verified in a real Godot window (run.ps1 -Without Screens,Ui,Minigames, AvatarTest scene): toon shader + outline,
  15 expressions on 6 avatars through `AvatarPortrait`, all 32 clips in 3D, 36 avatars reacting. Screenshots:
  `assets-src/_review/godot_*.png`; 2D previews `expressions_2d_*.png`; Blender gesture frames
  `gestures_f-cute-01.png` (rendered before the last pose tweaks).

Not done / notes
- Arms are short next to the big head: "hands on head / eyes / cheeks" poses read as hands beside the face.
- No lip-sync or eye tracking. Expression change is an instant swap.
- `MgChibi` (minigames) and `Avatar3D` / `Kit.AvatarId` (UI) still exist; their owners switch to `AvatarActor`.
- The run.ps1 snapshot (`-Without ...`) keeps its own import cache: after adding assets copy
  `game\.godot\imported\*` into `%TEMP%\pe_godot_snap\game\.godot\imported`, or the new files fail to load.
