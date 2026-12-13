"""Granite ashlar headwall for the Jingle Rally tunnel mouths (see wkkit_tunnel.py)."""
import wkkit_tunnel as t

ASSET = "wk_tunnel_headwall"
BUDGET = 40000
TEX_RES = 1024
MANIFEST = {
    "size": [25.1, 11.8, 4.0],
    "attach": "Origin at the road centre of the mouth, on the road. -Y faces the approach. Game scales X by half/7 and Z by ceiling/8.",
    "animated": {},
    "notes": "Granite ashlar headwall. Masonry for the thick tunnel portals.",
}


def build():
    t.headwall(ASSET, "stone")
