"""Open launch truss. Pitch the entire root with the ramp tangent."""
from wkkit_hazards import lip

ASSET = "wk_ramp_lip"
BUDGET = 2950
MANIFEST = {
    "size": [12, 2, 3],
    "attach": "Centre 1.5 m back from ramp nose along slope. Align local -Y uphill.",
    "animated": {}, "notes": "Flat local Z=0 top. Use track pitch, e.g. 0.32 rad at the buckle lip."
}


def build():
    lip(ASSET, False)
