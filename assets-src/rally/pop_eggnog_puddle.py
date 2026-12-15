"""Ground-level eggnog spill. One pooled surface and a scatter of lens-shaped drops."""
from math import cos, sin, tau, exp, atan2
from popkit_items import Geo, empty
import popkit_cream

ASSET = "pop_eggnog_puddle"
BUDGET = 3500
TEXTURES = False


COUNT = 224
# Broad lobes with round ends, measured in turns, radians, relative reach.
FINGERS = ((.032,.156,.75),(.14,.166,.44),(.302,.188,.75),(.365,.098,.58),
           (.478,.136,.38),(.607,.137,.93),(.746,.185,.68),(.91,.107,.55))


def outline():
    samples = []
    for i in range(COUNT):
        t = tau*i/COUNT
        r = .148*sin(3*t-.51)+.084*sin(5*t+.36)+.046*cos(11*t)+.018*sin(19*t)
        for angle,width,length in FINGERS:
            dt = t-tau*angle
            r += .65*length*exp(-(atan2(sin(dt),cos(dt))/width)**2)
        samples.append(r)
    avg = sum(samples)/COUNT
    return [2.4+.55*(r-avg)/(max(samples)-avg) for r in samples]


def build():
    root = empty(ASSET)
    g = Geo()
    edge = outline()

    def pool(x,y,radii,profile):
        count = len(radii)
        prev = [g.vert((x,y,profile[0][1]))]
        for f,z in profile[1:]:
            row = []
            for i, radius in enumerate(radii):
                t = tau*i/count
                r = f*radius
                row.append(g.vert((x+r*cos(t),y+r*sin(t),z)))
            for i in range(count):
                j = (i+1)%count
                ids = [prev[0],row[i],row[j]] if len(prev)==1 else [prev[i],row[i],row[j],prev[j]]
                # One 6 m swatch with no tiling across the pool.
                g.face(ids,[(.5+g.points[k][0]/6,.5+g.points[k][1]/6) for k in ids],"custard")
            prev = row

    # A shallow convex centre and rolled meniscus. The shader can recover
    # thickness from local height on the main surface and the detached drops.
    pool(0,0,edge,[(0,.054),(.31,.053),(.68,.05),(.84,.046),(.895,.043),
                   (.931,.042),(.953,.045),(.969,.049),(.98,.044),
                   (.989,.033),(.995,.019),(1,.004)])
    for i,r,gap in ((20,.106,.15),(23,.055,.26),(54,.072,.14),(90,.048,.1),
                    (119,.126,.18),(123,.052,.25),(151,.096,.19),(180,.064,.10),
                    (184,.104,.23),(213,.055,.14)):
        t = tau*i/COUNT
        dist = min(2.935-r,edge[i]+gap+r)
        if dist < max(edge[i-1:i+2])+r+.018:
            continue
        pool(dist*cos(t),dist*sin(t),[r]*14,
             [(0,.049),(.45,.045),(.76,.034),(.91,.021),(1,.004)])
    g.finish(root,"Puddle")
    return root
