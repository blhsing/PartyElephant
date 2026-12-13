"""High powder slope with a rolled cornice, hanging ice and recessed footprints."""
import wkkit_terrain as k

ASSET = "wk_embankment_snow_tall"
BUDGET = 9200
TEX_RES = 1024
MANIFEST = {
    "size": [7.63, 9.533, 8],
    "attach": "Road centre. Left bank rises toward +X from x=9. Repeat every 8 m, mirror X for right.",
    "animated": {},
    "notes": "High powder slope with a rolled cornice, hanging ice and recessed footprints.",
}


def build():
    k.embankment(ASSET, tall=True)
