"""Snowy ravine cut. Road plane Z=0, drop face at -Y."""
from wkkit_hazards import lip

ASSET = "wk_cliff_lip"
BUDGET = 3900
MANIFEST = {
    "size": [12, 2, 3],
    "attach": "Centre 1.5 m before chasm, align nose -Y to rim. Mirror placement for landing.",
    "animated": {}, "notes": "Static snow cornice. No rising side trim."
}


def build():
    lip(ASSET, True)
