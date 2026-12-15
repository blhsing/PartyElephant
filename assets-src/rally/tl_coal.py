from itkit_items import *

ASSET = "tl_coal"
BUDGET = 1550
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    rng = Random(13)
    for i,(p,r) in enumerate([((-.054,.013,.012),.09),((.064,.02,-.021),.062),((.05,-.06,.04),.046)]):
        def fracture(x,y,z):
            return V((x+.32*z,.83*y,z*.84))*rng.uniform(.84,1.19)
        g.egg("coal",p,(r,)*3,10,6,axis=(.52*i,.48,1),warp=fracture)
    # Keep individual cleats and fracture planes visible.
    g.shading = [(slot,False) for slot,_ in g.shading]
    return finish(ASSET,g)
