# Third-party assets used by the art module

| Asset | Where | Source | Licence |
|---|---|---|---|
| jf open 粉圓 (open huninn) 2.1 | `game/assets/fonts/jf-openhuninn-2.1.ttf` | https://github.com/justfont/open-huninn-font (release v2.1) | SIL Open Font License 1.1 (`OFL-jf-openhuninn.txt`) |
| Fredoka (variable) | `game/assets/fonts/Fredoka-Variable.ttf` | https://github.com/google/fonts/tree/main/ofl/fredoka | SIL Open Font License 1.1 (`OFL-Fredoka.txt`) |

Downloaded 2026-11-29 into `assets-src/_downloads/fonts_20261129/` (kept as the untouched originals).

Everything else from this module (characters, textures, portraits, mascot, logo, icon) is original and generated
by the scripts in `assets-src/` with Blender 5.2 and Pillow. No AI image generation and no third-party meshes or
textures are used. Review sheets label text with Microsoft JhengHei from the local Windows install (review images
only, not shipped).

## Host screens (UI kit)

No third-party assets. The decoration sprites in `game/assets/ui/props/` are rendered in Blender 5.2 from primitives by
`assets-src/ui/build_props.py`; panels, buttons, icons, badges, backgrounds, snow, garland and confetti are drawn by
code and shaders (`game/src/Ui/**`, `game/assets/ui/shaders/**`). Fonts are the two OFL fonts listed above. No AI image
generation and nothing downloaded.

The 3D icons of the kart games (`game/assets/ui/icons3d/**`, their phone copies in `web/play/img/icons3d/**` and the kart pick
fallback sheets in `web/play/img/pick/`) are Blender 5.2 renders by `assets-src/ui/icons3d/build_icons.py` of the game's own models
(`game/assets/minigames/rally/*.glb`) and of models built in that script, textured with the CC0 photo PBR maps already in the repository
(`assets-src/rally/textures/`, ambientCG CC0; see `assets-src/rally/textures/LICENSES.md`). No AI image generation.

## Server: gift photo auto-crop model (core-server module)

| Asset | Where | Source | Licence |
|---|---|---|---|
| IS-Net general-use (ONNX) | `models/isnet-general-use.onnx` (not committed; `tools/fetch-models.ps1`, SHA-256 `60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a`) | https://github.com/xuebinqin/DIS via https://github.com/danielgatis/rembg/releases/tag/v0.0.0 | Apache License 2.0 |
| ONNX Runtime + DirectML | NuGet `Microsoft.ML.OnnxRuntime.DirectML` 1.24.4 (server output) | https://github.com/microsoft/onnxruntime | MIT (DirectML.dll: Microsoft DirectML redistributable licence) |

Details and measurements: `docs/MODELS.md`.
