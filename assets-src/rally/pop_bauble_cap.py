"""Scalloped brass ornament crown. Origin on the shell at its north pole."""
from math import cos, sin, tau
from popkit_items import Geo, empty, O, Y, Z
from popkit_status import bake_glass, bake_rink

ASSET = "pop_bauble_cap"
BUDGET = 2600
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    def flute(k,t,z,r):
        return (z-.042*(.5+.5*cos(12*t)) if k==0 else z,
                r+(.009*cos(12*t) if k in (0,1,2,3) else 0))
    g.turn("brass",O,[(-.026,.301),(.007,.294),(.076,.261),(.141,.252),
                      (.169,.244),(.181,.212),(.186,.094)],Z,48,deform=flute)
    for z,r in ((.067,.271),(.151,.25),(.183,.161)):
        g.hoop("brass",(0,0,z),Z,r,.011,32,6)
    for i in range(12):
        t = tau*i/12
        d = (cos(t),sin(t),.12)
        g.oval("ruby",(.268*d[0],.268*d[1],.101),(.024,.024,.012),8,4,d)
    g.rod("brass",(0,0,.174),(0,0,.219),.075,16,.01)
    g.hoop("brass",(0,0,.324),Y,.126,.022,24,8)
    # This build also writes the two independent status shader texture sets.
    g.finish(root,"Crown")
    bake_glass()
    bake_rink()
    return root
