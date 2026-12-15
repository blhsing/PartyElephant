from itkit_items import *

ASSET = "tl_ice"
BUDGET = 1700
MANIFEST = {}
TEXTURES = False
TEX_RES = 512


def build():
    g = Part()
    rng = Random(492)
    # A chipped block split along a leaning fault, with one broad glass face.
    # The rime only clings to the upper shoulder and a broken corner.
    outline = [(.18,-.156),(.229,-.083),(.215,.074),(.138,.183),
               (.086,.201),(-.117,.188),(-.194,.111),(-.228,.068),
               (-.207,-.145),(-.15,-.201),(-.015,-.212),(.118,-.192)]
    heights = [.16,.145,.124,.192,.211,.21,.168,.141,.108,.079,.124,.138]
    rows = []
    for j,r in enumerate([.72,.931,1,.94,.91,.755,.334]):
        row = []
        for i,(x,y) in enumerate(outline):
            h = heights[i]
            z = [-.195,-.159,-.04,h-.027,h,h+.023,.185][j]
            if j in (1,2):
                z += rng.uniform(-.053,.043)
            offset = rng.uniform(-.016,.016)
            row.append((x*r+.17*z+offset,y*r-.101*z+.56*offset,z))
        rows.append(row)
    def frost(j,i):
        if j==4 and i in (2,3,4,5,6,9):
            return "rime"
        if j==0 or j==5 or i in (2,5,7,8):
            return "glaze"
        return "glacier"
    g.skin(rows,frost,smooth=False)
    # Smaller splinters at the fracture, picked out against the darker core.
    for i in (0,1,2,7,8,9):
        x,y = outline[i]
        r = rng.uniform(.036,.066)
        g.turn("glaze" if i%2 else "glacier",
               [(r*.68,-.077),(r,0),(r*.76,.028),(r*.18,r*1.71)],5,
               (x*.92,y*.91,-.09),(.82*x,.93*y,1),smooth=False)
    # Asymmetric rim of granular frost, leaving blue exposed from overhead.
    for _ in range(13):
        k = rng.choice([3,4,5,6])
        p = V(rows[5][k]).lerp(V(rows[5][k+1]),rng.random())
        r = rng.uniform(.014,.033)
        g.egg("rime",p,(r,r*.94,r*.58),6,3)
    return finish(ASSET,g)
