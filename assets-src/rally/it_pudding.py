from itkit_items import *

ASSET = "it_pudding"
BUDGET = 3300
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    rng = Random(458)
    def point(t,a,offset=0):
        r = (1+.022*sin(7*a+2*t)+.018*cos(13*a-3*t))*cos(t)+offset
        return V((.607*cos(a)*r,.507*sin(a)*r,.032+.346*sin(t)+.31*offset))
    g.skin([[point(t,a) for a in circle(32)] for t in
            (-.089,.14,.38,.58,.798,.993,1.24,1.433)],"pudding",repeat=(3.5,.69))
    for i in range(38):
        a = i*2.4
        t = rng.uniform(.07,.668)
        p = point(t,a,-.018)
        r = rng.uniform(.025,.053)
        g.egg("raisin" if i%5 else "peel",p,(r*.73,r,.59*r),6,3,
              (cos(a)*cos(t),sin(a)*cos(t),sin(t)),ref=(.29,.43,1))
    # Viscous glaze follows the cake in long tapering lobes, with a rolled leading edge.
    rows = []
    for level,offset in [(0,-.009),(.013,.032),(.066,.053),(.19,.05),
                         (.39,.047),(.57,.061),(.74,.066),(.9,.07),(1,.066)]:
        row = []
        for a in circle(96):
            # Blunt rounded ends and a flooded shoulder, with narrow channels
            # of different depths between them. Most of the crown stays level.
            rim = .679+.088*sin(3*a)+.063*sin(5*a+1)
            reach = 0.
            for u,length,width in [(.07,.32,.166),(.82,.51,.22),(1.67,.22,.19),
                                  (2.19,.44,.14),(3.37,.28,.32),(4.03,.48,.17),
                                  (4.59,.19,.14),(5.32,.536,.213),(5.77,.155,.109)]:
                q = 2*(1-cos(a-u))/(width*width)
                reach += length/(1+q**3)
            t = rim+(1.53-rim)*level-reach*(1-level)**4
            p = point(t,a,offset*cos(t))+Z*offset*.52*sin(t)
            row.append(p)
        rows.append(row)
    g.skin(rows,"custard")
    sprig(g,(0,-.014,.401),1.24)
    return finish(ASSET,g)
