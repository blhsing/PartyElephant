"""Brick wing wall with sandstone coping for the Jingle Rally tunnel mouths (see wkkit_tunnel.py)."""
import wkkit_tunnel as t

ASSET = "wk_tunnel_wing_brick"
BUDGET = 40000
TEX_RES = 1024
MANIFEST = {
    "size": [8.4, 10.6, 1.4],
    "attach": "Origin at the high end on the ground; the wall runs along +X; both faces dressed.",
    "animated": {},
    "notes": "Brick wing wall with sandstone coping. Masonry for the thick tunnel portals.",
}


def build():
    t.wing(ASSET, "brick")
