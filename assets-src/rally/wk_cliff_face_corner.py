"""Convex snowy ledges. The 16 m midline follows a quarter circle of radius 32/pi."""
import wkkit_terrain as k

ASSET = "wk_cliff_face_corner"
BUDGET = 15000
TEX_RES = 1024
MANIFEST = {
    "size": [16.84, 12, 7.177],
    "attach": "Base centre. Convex face centred on -Y, turning 45 degrees to either side.",
    "animated": {},
    "notes": "Convex snowy ledges. The 16 m midline follows a quarter circle of radius 32/pi.",
}


def build():
    k.cliff(ASSET, corner=True)
