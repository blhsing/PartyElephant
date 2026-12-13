"""Quarter turn with two illuminated firs. Both radial cuts match the low straight."""
import wkkit_terrain as k

ASSET = "wk_embankment_snow_corner"
BUDGET = 6300
TEX_RES = 1024
MANIFEST = {
    "size": [8, 4.227, 8],
    "attach": "Left bank rises toward +X at entry. Toe curves from (9,0) about (17,0) to (17,-8). Mirror X for right.",
    "animated": {},
    "notes": "Quarter turn with two illuminated firs. Both radial cuts match the low straight.",
}


def build():
    k.embankment(ASSET, corner=True)
