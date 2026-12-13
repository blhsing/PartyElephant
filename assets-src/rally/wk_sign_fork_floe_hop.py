"""Floe Hop verge marker. Static, lettering faces -Y."""
import wkkit_buildings as k

ASSET = "wk_sign_fork_floe_hop"
BUDGET = 3000
MANIFEST = {
    "size": [4, 5, .5],
    "attach": "Main u73, right verge outside pavement. Aim -Y at approaching drivers.",
    "animated": {},
    "notes": "Floe Hop / 浮冰跳台. Optional Chinese overlay.",
}


def build():
    k.sign(ASSET, "floe", ("FLOE", "HOP"), "WkLake", 1)
