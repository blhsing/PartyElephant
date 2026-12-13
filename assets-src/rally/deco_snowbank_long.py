"""Wind-loaded crests, exposed slate, winterberries and a sparkling powder rim."""
import wkkit_terrain as k

ASSET = "deco_snowbank_long"
BUDGET = 3000
LENGTH = 6.0
MANIFEST = {
    "size": [6, 1, 2.2],
    "attach": "Footprint centre, long axis X.",
    "animated": {},
    "notes": "Wind-loaded crests, exposed slate, winterberries and a sparkling powder rim.",
}


def build():
    k.drift(ASSET, length=LENGTH)
