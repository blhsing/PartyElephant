"""Left powder slope, three illuminated firs and sixteen recessed boot prints."""
import wkkit_terrain as k

ASSET = "wk_embankment_snow"
BUDGET = 8800
TEX_RES = 1024
MANIFEST = {
    "size": [7.63, 4.879, 8],
    "attach": "Road centre. Left bank rises toward +X from x=9. Repeat every 8 m, mirror X for right.",
    "animated": {},
    "notes": "Left powder slope, three illuminated firs and sixteen recessed boot prints.",
}


def build():
    k.embankment(ASSET)
