"""Five-point double-sided bevelled looking glass in a gilded setting."""
from math import cos, sin, tau
from popkit_items import Geo, empty, Y
import popkit_status

ASSET = "pop_mirror_star"
BUDGET = 2100
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    def ring(scale,depth):
        row = []
        for i in range(10):
            a = tau*i/10
            r = scale*(.522 if i%2==0 else .246)
            row.append(g.vert((r*sin(a),depth,r*cos(a))))
        return row

    def panel(ids,key):
        g.face(ids,[(.5+g.points[i][0]*.91,.5+g.points[i][2]*.91) for i in ids],key,False)

    for s in (-1,1):
        # Each surface has its own sharp reflection normal.
        rows = [ring(f,s*d) for f,d in ((1,0),(.981,.032),(.913,.037),(.841,.058))]
        for k,(outer,inner) in enumerate(zip(rows,rows[1:])):
            for i in range(10):
                j = (i+1)%10
                ids = [outer[i],outer[j],inner[j],inner[i]]
                if k==0:
                    g.face(ids[::s],[(0,0),(1,0),(1,1),(0,1)],"brass",False)
                else:
                    panel(ids[::s],"brass" if k==1 else "mirror")
        tip = g.vert((0,s*.165,0))
        for i in range(10):
            panel([rows[-1][i],rows[-1][(i+1)%10],tip][::s],"mirror")
        g.hoop("brass",(0,s*.149,0),Y,.066,.009,16)
        g.oval("ruby",(0,s*.156,0),(.057,.057,.027),12,6,Y)
    g.finish(root,"Star")
    return root
