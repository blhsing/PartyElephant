"""Paper cracker with crimped foil rims. X axis through the centre of the paper tube."""
from popkit_items import Geo, empty, wick, O, X

ASSET = "pop_firecracker"
BUDGET = 1600
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.turn("cracker", O, [(-.267,.088),(.267,.088)], X,20, ends="red")
    for s in (-1,1):
        g.turn("brass",O,[(.245,.086),(.25,.09),(.269,.09),(.275,.082),(.275,.073),(.264,.07)],
               (s,0,0),20,False)
        g.rod("red",(.264*s,0,0),(.271*s,0,0),.072,16)
        g.hoop("brass",(.183*s,0,0),X,.088,.002,16,5)
    g.rod("coal",(.27,0,0),(.283,0,0),.028,12,.003)
    wick(g,[(.277,0,0),(.308,0,0),(.338,-.006,.012),(.36,-.012,.043),(.365,-.019,.078)],.011)
    g.finish(root,"Cracker")
    return root
