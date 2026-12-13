"""Molasses Mill verge marker. Static, lettering faces -Y."""
import wkkit_buildings as k

ASSET = "wk_sign_fork_molasses_mill"
BUDGET = 3000
MANIFEST = {
    "size": [4, 5, .5],
    "attach": "Main u92, right verge outside pavement. Aim -Y at approaching drivers.",
    "animated": {},
    "notes": "Molasses Mill / 糖蜜水車. Optional Chinese overlay.",
}


def build():
    k.sign(ASSET, "mill", ("MOLASSES", "MILL"), "WkAmber", 1)
