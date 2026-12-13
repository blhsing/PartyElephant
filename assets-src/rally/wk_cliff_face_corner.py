"""Convex snowy ledges. The 16 m midline follows a quarter circle of radius 32/pi."""
import wkkit_terrain as k

ASSET = "wk_cliff_face_corner"
BUDGET = 16400
TEX_RES = 1024
MANIFEST = {
    "size": [16.773, 12, 7.125],
    "attach": "Base centre. Convex face centred on -Y, turning 45 degrees to either side.",
    "animated": {},
    "notes": "Fractured slate and twin snow chutes on a quarter circle of midline radius 32/pi.",
}


def build():
    k.cliff(ASSET, corner=True)
