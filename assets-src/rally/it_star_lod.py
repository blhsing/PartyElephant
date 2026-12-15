from itkit_items import *

ASSET = "it_star_lod"
BUDGET = 149
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    star(g,True)
    return finish(ASSET,g)
