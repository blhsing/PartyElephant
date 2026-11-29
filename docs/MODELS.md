# Party Elephant — ML models

Model files are large and are **not committed**. `tools\fetch-models.ps1` downloads the pinned files into
`models\` (git-ignored) and verifies their SHA-256; `tools\build.ps1` runs it and ships `models\` as
`server\models\` in the installer. The server looks for `models\<file>` next to its exe, then upward from it (a repo
checkout). Downloads are treated as untrusted data: fresh temp folder, size + SHA-256 checked, never executed.

## Gift photo auto-crop (PLAN §5 "Auto-crop")

| | |
|---|---|
| Model | **IS-Net general-use** (DIS, "Highly Accurate Dichotomous Image Segmentation"), ONNX export |
| File | `models/isnet-general-use.onnx` — 178,648,008 bytes |
| SHA-256 | `60920e99c45464f2ba57bee2ad08c919a52bbf852739e96947fbb4358c0d964a` |
| Download | https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx (rembg's model mirror; rembg is MIT) |
| Original | https://github.com/xuebinqin/DIS (weights `isnet-general-use.pth`) |
| License | Apache License 2.0 (DIS) |
| Input / output | 1×3×1024×1024 float RGB, `x/255 − 0.5`; output 1×1×1024×1024 saliency, min–max normalized |
| Runtime | `Microsoft.ML.OnnxRuntime.DirectML` 1.24.4 (MIT; includes the redistributable `DirectML.dll`), DirectML on the GPU, CPU fallback |

Measured on this laptop (Ryzen AI Max+ 395, Radeon 8060S), 1600×1200 photo, mask + crop, warm:

| Model | DirectML | CPU | First DirectML run | Size |
|---|---|---|---|---|
| **IS-Net general-use (chosen)** | **≈ 0.17–0.19 s** | **≈ 0.40–0.50 s** | ≈ 0.2 s; load ≈ 0.7–1.2 s | 179 MB |
| BiRefNet-general-lite (swin-v1-tiny, MIT) | ≈ 0.78 s | ≈ 3.3–4.0 s | ≈ 15.6 s | 224 MB |

IS-Net meets the < 2 s target on both providers (BiRefNet-lite's CPU fallback does not, and its first DirectML run
takes 15 s), and for a bounding-box crop of one gift its mask quality is ample. Not used: RMBG-1.4/2.0
(non-commercial licence). Timings come from `ServerAutoCropTests.Real_model_crops_a_gift_on_a_plain_background`
and a scratch benchmark (2026-11-29); real phone photos are not measured yet.

Crop rules (`Server/Photos/CropMath.cs`): mask ≥ 0.5, largest 4-connected component, mean confidence ≥ 0.75 and
≥ 1 % of the image, else no crop; object box > 85 % of the image → no crop; 7 % margin (of the box's longer side);
the shorter side grows to the nearest of 1:1, 4:3, 3:4, 3:2, 2:3, 16:9, 9:16; shifted/clipped into the image; a
final crop > 85 % of the image → no crop.
