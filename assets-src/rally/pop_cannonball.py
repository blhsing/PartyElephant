"""Winter foundry shot. A broken cap of rime over a riveted iron casting."""
from math import cos, sin, tau, sqrt
from mathutils import Vector
from popkit_items import Geo, empty, frame, O

ASSET = "pop_cannonball"
BUDGET = 3500
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    w = Vector((.23,.11,1)).normalized()
    a,b,_ = frame(w)
    g.oval("iron", O, (.477,)*3, 32, 19, w)
    g.turn("navy", O, [(-.066,.47),(-.06,.486),(.06,.486),(.066,.47)], w, 32, False)
    for s in (-1,1):
        g.hoop("steel", w*(s*.055), w, .483,.009,32)
    for i in range(10):
        t = tau*i/10
        d = a*cos(t)+b*sin(t)
        g.oval("brass",d*.484,(.034,.034,.016),8,4,d)
    # Two nested broken shorelines show the blue-ice layer below the snow.
    for key,height,radius in (("ice",.153,.488),("snowpack",.216,.498)):
        for k in range(10):
            row = []
            for i in range(32 if k<9 else 1):
                t = tau*i/32
                edge = height+.044*sin(5*t)+.032*cos(9*t)+.016*sin(13*t)
                h = edge+(radius-edge)*max(0,(k-1)/8)**.86
                r = radius-(.036 if k==0 else 0)
                h = min(r,h)
                row.append(g.vert(w*h+(a*cos(t)+b*sin(t))*sqrt(max(0,r*r-h*h))))
            if k:
                g.join(prev,row,key,(k-1)/9,k/9,2)
            prev = row
    for i in range(9):
        t = tau*i/9
        d = ((a*cos(t)+b*sin(t))-.39*w).normalized()
        g.oval("ice" if i%3 else "snowpack",d*.471,(.054,.031,.022),8,4,d)
    g.finish(root,"Shot")
    return root
