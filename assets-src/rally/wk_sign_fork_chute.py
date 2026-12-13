"""Oven Express verge marker. Static, lettering faces -Y."""
import wkkit_buildings as k

ASSET = "wk_sign_fork_chute"
BUDGET = 3000
MANIFEST = {
    "size": [4, 5, .5],
    "attach": "Main u106, left verge outside pavement. Aim -Y at approaching drivers.",
    "animated": {},
    "notes": "Oven Express / 烤箱快線. Route chute, green chute variant.",
}


def build():
    k.sign(ASSET, "chute", ("OVEN", "EXPRESS"), "WkMint", -1)
