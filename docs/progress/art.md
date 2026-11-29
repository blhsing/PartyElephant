# Progress — art direction + characters (updated 2026-11-29)

## Done
- `tools/run_blender.ps1` (copy of the Ashen Abyss wrapper, same semaphore `Local\AshenAbyssBlender`).
- `docs/DESIGN.md` (palette, type, framing, icons, 36 player slots, motion, minigame cameras, phone, branding).
- Fonts chosen and installed: `game/assets/fonts/` (jf open 粉圓 2.1, Fredoka variable, OFL texts). Owner from now:
  host screens.
- Characters: 72 avatars built; `game/assets/characters/<id>.glb`, `chibi_toon.gdshader`, `chibi_outline.gdshader`,
  `portraits/<id>.webp`; `web/play/avatars/<id>.webp` + `full/<id>.webp`; `data/avatars.json`.
- Branding: `game/assets/branding/{app.ico,app_icon_256.png,logo.png,logo_mark.png}`, sources `assets-src/branding`.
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
