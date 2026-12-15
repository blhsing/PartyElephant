"""A plump velvet heart with golden cord piping. Front -Y, centred, width 0.5 m."""
from math import sin, cos, tau
from popkit_items import Geo, empty
import popkit_status

ASSET = "pop_heart"
BUDGET = 2100
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    outline = []
    for i in range(48):
        t = tau*i/48
        z = 13*cos(t)-5*cos(2*t)-2*cos(3*t)-cos(4*t)
        outline.append((.244*sin(t)**3,.01525*(z+2.55)))
    seam = [g.vert((x,0,z)) for x,z in outline]
    for s in (-1,1):
        prev = seam
        for f,h in ((.978,.032),(.88,.068),(.69,.092),(.45,.108),(.22,.114),(0,.116)):
            row = ([g.vert((f*x,h*s,f*z)) for x,z in outline] if f else [g.vert((0,s*h,0))])
            for i in range(48):
                j = (i+1)%48
                ids = ([prev[i],prev[j],row[j],row[i]] if f else [prev[i],prev[j],row[0]])[::s]
                g.face(ids,[(.5+1.82*g.points[k][0],.5+1.82*g.points[k][2]) for k in ids],"velour")
            prev = row
        g.tube("brass",[(.852*x,.076*s,.852*z) for x,z in outline],.0052,6,True,(0,1,0))
    g.finish(root,"Heart")
    return root
