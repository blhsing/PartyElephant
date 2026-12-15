"""Jingle Rally item box, wrapping style 7 (see rally_itembox_kit.py). Sits on the road: origin at the footprint centre, z = 0."""
from rally_itembox_kit import build_box

ASSET = "rally_itembox_risky"
BUDGET = 4000
TEXTURES = False
MANIFEST = {"size": [0.92, 0.92, 1.1], "attach": "Seated on the road at the item box spot, tilted to the road normal.", "notes": "Item box of Jingle Rally (RallyTrackScene / phone rally3d)."}


def build():
    return build_box(ASSET, 7)
