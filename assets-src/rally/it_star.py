from itkit_items import *

ASSET = "it_star"
BUDGET = 1700
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    star(g,False)
    return finish(ASSET,g)
