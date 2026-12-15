from itkit_items import *

ASSET = "it_bauble_cap"
BUDGET = 2200
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Stamped scalloped skirt with a pinched waist between rolled beads.
    rows = []
    for r,z,flute in [(.293,0,.019),(.285,.045,.015),(.265,.133,.014),(.266,.158,.002),
                      (.284,.172,0),(.284,.191,0),(.27,.205,0),(.16,.214,0),(.07,.21,0)]:
        rows.append([((r+flute*cos(16*t))*cos(t),(r+flute*cos(16*t))*sin(t),
                      z+(.019*(1-cos(16*t)) if z == 0 else 0)) for t in circle(64)])
    g.skin(rows,"gilt")
    g.ring("brass",(0,0,.156),X*.264,Y*.264,.009,36,5)
    path = [(.073,0,.194),(.073,0,.249),(.079,0,.267)]
    for i in range(35):
        a = -.962+(pi+1.924)*i/34
        path.append((.141*cos(a),0,.386+.14*sin(a)))
    path.extend([(-.079,0,.267),(-.073,0,.249),(-.073,0,.194)])
    g.tube("gilt",path,.017,10,Y)
    for s in (-1,1):
        g.turn("brass",[(.035,.21),(.032,.225),(.019,.233)],12,(s*.073,0,0))
    return finish(ASSET,g)
