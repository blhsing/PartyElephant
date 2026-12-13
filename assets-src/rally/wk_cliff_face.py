"""Tilted strata, snow shelves, firs and lantern. The 16 m face runs along X."""
import wkkit_terrain as k

ASSET = "wk_cliff_face"
BUDGET = 16400
TEX_RES = 1024
MANIFEST = {
    "size": [16, 12, 6],
    "attach": "Base centre, front -Y. The rear extends to Y=+3.",
    "animated": {},
    "notes": "Split slate, two snow chutes and lit fir shelves. The 16 m face runs along X.",
}


def build():
    k.cliff(ASSET)
