"""Quarter drift with rolled shoulders, exposed slate and a nominal 5 m inner radius."""
import wkkit_terrain as k

ASSET = "deco_snowbank_corner"
BUDGET = 3000
INNER_RADIUS = 5.0
MANIFEST = {
    "size": [7.042, 1, 7.042],
    "attach": "Footprint centre. Ends tangent to X and Y.",
    "animated": {},
    "notes": "Quarter drift with rolled shoulders, exposed slate and a nominal 5 m inner radius.",
}


def build():
    k.drift(ASSET, inner=INNER_RADIUS)
