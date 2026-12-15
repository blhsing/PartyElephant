from itkit_items import *

ASSET = "tl_heart"
BUDGET = 1700
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Inflated heart pressed from two shells with a fine gold seam.
    def edge(a):
        return V((.174*sin(a)**3,0,.0104*(13*cos(a)-5*cos(2*a)-2*cos(3*a)-cos(4*a))+.026))
    rows = []
    for j in range(15):
        t = pi*(j-7)/15
        row = []
        for a in circle(40):
            p = edge(a)
            p.y = 0
            p *= cos(t)
            p.y = .086*sin(t)*(1+.126*cos(a)*cos(t))
            row.append(p)
        rows.append(row)
    g.skin(rows,"ruby")
    g.tube("gilt",[edge(a) for a in circle(42)+[tau]],.0039,5,Y,caps=False)
    g.ring("gilt",(0,0,.107),X*.021,Z*.03,.006,12,6)
    return finish(ASSET,g)
