"""Filter the Pop CC0 surfaces for the phone's two-sampler ground shader."""
import argparse
import io
import json
from pathlib import Path
import sys

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
POP = Path("game/assets/minigames/pop")
WHITE = [1, 1, 1]
# Texture stem, period in metres, linear multiplier, output roughness endpoints, notes.
SURFACES = {
    "asphalt": ("asphalt031", 3.8, [.36, .37, .40], [.48, .89],
                "Wet low spots use a second, slow sample of the roughness, never a uniform gloss."),
    "snow": ("snow006", 3.2, WHITE, [.62, .94], "Compacted track and dirty inner edge of the bank."),
    "powder": ("snow010a", 2.1, WHITE, [.78, .99], "Soft outer bank, snowy skirts and frost."),
    "ice": ("ice002", 4.0, [.56, .84, .92], [.075, .26], "Thin clear centre over deep blue shadow."),
    "rock": ("rock030", 2.4, WHITE, [.58, .95], "Use dominant-axis or triplanar UVs on cliffs."),
    "wood": ("wood035", 2.5, WHITE, [.42, .83], "Orient grain along bridge planks and sleepers."),
    "gravel": ("gravel022", 2.0, WHITE, [.65, .98], "Ballast under sleepers."),
    "rust": ("rust009", 1.4, WHITE, [.46, .88], "Rail sides. Blend to bright rubbed steel on top."),
    "cardboard": ("cardboard002", 1.6, WHITE, [.62, .92], "Lid and folded edges. Gloss only on tape."),
}


def srgb(a):
    a = np.clip(a, 0, 1)
    return np.where(a <= .0031308, 12.92*a, 1.055*a**(1/2.4)-.055)


def linear(a):
    return np.where(a <= .04045, a/12.92, ((a+.055)/1.055)**2.4)


def pixels(a):
    return np.rint(np.clip(a, 0, 1)*255).astype(np.uint8)


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1.e-7)


def resize(a, w, h):
    if a.ndim == 3:
        return np.stack([resize(c, w, h) for c in a.transpose(2, 0, 1)], axis=-1)
    return np.asarray(Image.fromarray(a.astype("f")).resize((w, h), Image.Resampling.LANCZOS))


def encode(data, quality, lossless=False):
    stream = io.BytesIO()
    Image.fromarray(data).save(stream, "WEBP", quality=quality, method=6,
                               lossless=lossless, exact=True)
    return stream.getvalue()


def read_maps(folder, stem):
    def read(suffix, mode):
        with Image.open(folder / f"{stem}_{suffix}.jpg") as im:
            return np.asarray(im.convert(mode), "f") / 255
    return linear(read("color", "RGB")), read("normal", "RGB")*2-1, read("rough", "L")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
    pop = args.root / POP
    out = args.out or pop / "phone/ground"
    out.mkdir(exist_ok=True, parents=True)
    spec = {
        "encoding": {
            "d": "sRGB, untinted. Decode once and multiply by tint in linear space.",
            "p": "Linear RGB. xy=2*rg-1, z=sqrt(max(0,1-dot(xy,xy))). OpenGL +Y. B is final roughness.",
            "sampling": "REPEAT, mipmaps. Floor uv=(world.x,-world.z)/tile_m, T=+X B=-Z N=+Y.",
            "levels": {"High": 512, "Standard": 256, "Low": 256},
        },
        "shader": {
            "glass": "d = metres inside glass. Add 0.42*(powder.r-0.5) plus broad 0.25 m drift noise. "
                     "Mix road to packed with 1-smoothstep(0.45,2.5,d), then to powder with "
                     "1-smoothstep(0.05,1.1,d). Use powder on skirts. Cover paint with the same bank.",
            "damp": "w=1-smoothstep(0.26,0.57,sample asphalt P.b at uv*0.23 remapped from its range "
                    "to 0..1). Multiply linear albedo by 1-0.19*w. Mix roughness toward 0.23 by w.",
            "ice": "Mix linear deepIce to tinted ice by 0.57, add sky specular. "
                   "f=1-smoothstep(0.04,0.46,metres inside edge + 0.14*(powder.r-0.5)). "
                   "Mix in powder by 0.88*f, roughness to 0.76. Repeat at 0.12 m on split lips.",
            "deepIce": [.024, .083, .128],
            "paintLinear": {"white": [.86, .87, .85], "yellow": [.92, .70, .16]},
            "paint": "Apply over damp asphalt with 0.9 coverage and retain road normal. Roughness 0.48.",
            "railTop": {"linear": [.49, .51, .54], "metallic": .91, "roughness": .24},
        },
        "materials": {},
    }
    totals = {512: 0, 256: 0}
    for name, (source, period, tint, limits, notes) in SURFACES.items():
        d, n, r = read_maps(pop / "textures", source)
        lo, hi = np.percentile(r, [1, 99])
        r = np.clip((r-lo)/(hi-lo), 0, 1) if hi-lo > 1/255 else np.full_like(r, .5)
        entry = spec["materials"][name] = dict(source=source, tile_m=period, tint=tint,
                                               roughness=limits, notes=notes, files={})
        for size in totals:
            rgb = srgb(resize(d, size, size))
            normal = unit(resize(n, size, size))
            rough = limits[0] + (limits[1]-limits[0])*np.clip(resize(r, size, size), 0, 1)
            packed = np.dstack((normal[..., :2]*.5+.5, rough))
            files = entry["files"][str(size)] = {}
            for kind, data, q in [("d", rgb, 84), ("p", packed, 90)]:
                filename = f"{name}_{kind}_{size}.webp"
                blob = encode(pixels(data), q)
                (out / filename).write_bytes(blob)
                totals[size] += len(blob)
                files[kind] = filename
                files[kind+"_bytes"] = len(blob)
                print(filename, "0 tris", len(blob), "bytes")
        del d, n, r
    spec["bytes"] = totals
    payload = (json.dumps(spec, indent=2)+"\n").encode()
    (out / "ground.json").write_bytes(payload)
    print("ground.json 0 tris", len(payload), "bytes. Textures", totals)


if __name__ == "__main__":
    main()
