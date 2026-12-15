from itkit_items import *

ASSET = "it_curling_stone"
BUDGET = 2900
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Undercut base with a narrow running annulus, frosted striking band, hollowed crown.
    profile = [(.16,.056),(.303,.03),(.326,.004),(.332,0),(.38,0),(.397,.023),
               (.567,.048),(.684,.098),(.782,.185),(.832,.274),(.849,.324),
               (.85,.335),(.85,.436),(.844,.45),(.81,.52),(.744,.592),
               (.64,.65),(.56,.67),(.478,.663),(.405,.627),(.383,.59),(.16,.574)]
    travel = [0.]
    for p,q in zip(profile,profile[1:]):
        travel.append(travel[-1]+(V(p)-V(q)).length)
    g.turn(lambda j,i: "strike" if j in (3,11) else "granite",profile,48,repeat=(5,1),v=travel)
    g.turn("lacquer",[(.36,.584),(.439,.638),(.456,.662),(.445,.686),(.389,.703),
                      (.232,.72),(.148,.755),(.086,.776)],32)
    g.ring("chrome",(0,0,.693),X*.412,Y*.412,.009,32,5)
    # Moulded offset gooseneck with a rolled grip end.
    path = [(0,.213,.70),(0,.245,.755),(0,.25,.85),(0,.223,.913),(0,.16,.954),
            (0,.08,.966),(0,-.24,.966),(0,-.36,.96),(0,-.397,.955),(0,-.413,.95)]
    g.tube("lacquer",path,[(.143,.123),(.134,.116),(.111,.091),(.102,.086),
                          (.092,.087),(.084,.082),(.085,.082),(.096,.091),(.08,.075),(.05,.046)],16,X)
    g.turn("chrome",[(.076,.762),(.076,.784),(.065,.793)],16)
    g.turn("chrome",[(.052,.788),(.052,.816),(.045,.824)],6,smooth=False)
    g.turn("ink",[(.022,.824),(.022,.825)],6)
    return finish(ASSET,g)
