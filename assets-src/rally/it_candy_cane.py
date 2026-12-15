from itkit_items import *

ASSET = "it_candy_cane"
BUDGET = 2200
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    cane(g,O,1)
    return finish(ASSET,g)
