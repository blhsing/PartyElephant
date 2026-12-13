"""Quarter turn with three illuminated firs. Both radial cuts match the low straight."""
import wkkit_terrain as k

ASSET = "wk_embankment_snow_corner"
BUDGET = 7200
TEX_RES = 1024
MANIFEST = {
    "size": [8, 4.609, 8],
    "attach": "Left bank rises toward +X at entry. Toe curves from (9,0) about (17,0) to (17,-8). Mirror X for right.",
    "animated": {},
    "notes": "Three lit firs, sixteen recessed tracks and a feathered verge. Both cuts match the low straight.",
}


def build():
    k.embankment(ASSET, corner=True)
