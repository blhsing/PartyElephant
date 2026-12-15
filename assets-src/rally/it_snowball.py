from itkit_items import *

ASSET = "it_snowball"
BUDGET = 1490
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    rng = Random(652)
    # Intersect a packed core with palm and finger planes. Soft ridges hold rime.
    planes = [(V((rng.uniform(-1,1),rng.uniform(-1,1),rng.uniform(-1,1))).normalized(),
               rng.uniform(.477,.541)) for _ in range(17)]

    def crust(x,y,z):
        p = V((x,y,z))
        r = .551 + .019*sin(6*x+3*y)*cos(7*z-2*y)+.011*cos(11*y-5*x+4*z)
        for normal,h in planes:
            r = min(r,h/max(.1,normal.dot(p)))
        return p*(r+rng.uniform(-.014,.014))

    g.egg("packed", O, (1,1,1), 28, 17, warp=crust)
    for k in range(10):
        u = rng.uniform(0,tau)
        v = rng.uniform(-1,1)
        p = V((cos(u)*cos(v),sin(u)*cos(v),sin(v)))
        c = crust(*p)-p*.011
        for j in range(3):
            r = rng.uniform(.033,.06)*(1-.2*j)
            q = c + p.cross(V((rng.uniform(-.05,.05),rng.uniform(-.05,.05),rng.uniform(-.05,.05))))*j*.62
            if j == 0:
                g.egg("rime", q, (r*1.15,r,.72*r), 6, 3, p)
            else:
                g.turn("packed" if j == 1 else "rime", [(r,-.026),(.6*r,r*.58)], 4, q,p,
                       smooth=False)
    return finish(ASSET,g)
