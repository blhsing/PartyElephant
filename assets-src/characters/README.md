# Chibi avatar pipeline

| File | Role |
|---|---|
| `chibi_defs.py` | the 72 avatars as data (`av(...)` lines): names, colours, face, hair, outfit, accessories |
| `face_tex.py` | draws the 512×512 atlas per avatar with Pillow: anime face (eyes, brows, mouth, blush, marks) on top, colour strips and cells below |
| `build_chibi.py` | Blender: builds the single skinned mesh + 17-bone rig + 10 animations, exports the glb, renders portrait / full body / animation frames |
| `build.ps1` | runs `build_chibi.py` through `tools\run_blender.ps1` (options without dashes: `ids=a,b no-glb no-render no-full anims size=512 outdir=...`) |
| `face_expr.py` | Pillow: expression sheets `game/assets/characters/faces/` (per-avatar eyes, shared mouths / brows / overlays / emotes, `faces.json`) and 2D previews |
| `gestures.py` | the shared gesture clips as pose data; `build.ps1 lib` exports `anim_lib.glb`; `build.ps1 ids=<id> no-glb no-full anims gest` renders frames for `animsheet.py <id> out.png gest` |
| `post.py` | Pillow: portrait tiles (webp), full-body stickers, `data/avatars.json`, contact sheets in `assets-src/_review` |
| `animsheet.py`, `sheet.py`, `glbinfo.py` | review helpers |

Rebuild everything (about 1 minute of Blender + 3 minutes of Pillow):

    powershell -NoProfile -ExecutionPolicy Bypass -File assets-src\characters\build.ps1
    "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" -I assets-src\characters\post.py

Pillow comes from `C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs` (cp313 build, so it runs under Blender's
bundled Python 3.13, not the standalone CPython 3.12). `_build/` holds intermediate renders and can be deleted.

Vocabulary (see the dictionaries in the scripts for parameters):
- eyes `round tare tsuri sharp half big happy`; pupils `round slit star heart`; mouths `smile bigsmile flat pout o
  cat open fang tongue laugh smirk grin wavy tooth`; brows `soft flat angry worried arch smug`; face extras
  `freckles mole bandaid scar whiskers star heart tear stripes eyepatch glasses roundglasses`
- hair: bangs `jagged parted side short up m emo sweep center straight wispy`, sides `short ear cover lock bob
  long`, backs `nape short under full spiky`, parts `curtain twintails ponytail buns braids sidelocks ahoge spikes
  tuft`
- outfit kinds `top_pants top_shorts overalls dress top_skirt coat robe`; sleeves `long short puff mid wide none`;
  extras `scarf bowtie ribbon tie collar buttons fur_collar pom cape wings tail hood pocket bell gem apron backpack`
- accessories `santa_hat beanie cap witch_hat crown cat_ears bunny_ears bear_ears horns halo bow headband flower
  star_clip headphones antlers tophat goggles elf_hat tiara mask bandana snowflake holly`
- strip patterns `flat stripes thin grad hem chest fairisle dots split plaid flame`

Conventions: Blender −Y is the front (glTF/Godot +Z), 1 unit tall, origin between the feet. Animation names with
the `_loop` suffix import into Godot as looping clips named without the suffix.
