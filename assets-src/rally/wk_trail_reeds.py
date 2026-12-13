"""A clump of frozen reeds and cattails on a creek bank, rime on the tips, powder at the foot."""
from math import cos, sin, tau
import rally_common as c
import rally_deco_kit as d
import wkkit_trail as t
import wkkit_terrain as k

ASSET = "wk_trail_reeds"
BUDGET = 3200
TEX_RES = 512
MANIFEST = {"size": [1.1, 1.6, 1.1], "attach": "Ground centre.", "animated": {}, "notes": "Frozen reeds."}


def build():
    m = t.Mesh()
    for i in range(17):
        a = i*2.39996
        r = .08+.33*((i*.618) % 1)
        x, y = r*cos(a), r*sin(a)
        h = 1.0+.55*sin(i*1.7)**2
        lean = .1+.08*cos(i*2.1)
        tip = (x+lean*cos(a+.4), y+lean*sin(a+.4), h)
        m.rod((x, y, 0), tip, .013, "ReedStraw" if i % 3 else "ReedDry", 4)
        if i % 3 == 0:
            mid = (x+lean*.82*cos(a+.4), y+lean*.82*sin(a+.4), h*.83)
            m.cyl(mid, .036, .19, "CattailBrown", 'Z', 7)
            m.bead((tip[0], tip[1], tip[2]+.01), .012, "Frost", 4)
    for i in range(5):
        a = i*tau/5+.3
        d.rushes(m, (.22*cos(a), .22*sin(a), 0), .45, i, 4)
    t.foot_drift(m, 0, 0, .42, 2)
    m.emit("FrozenReeds", c.new_root(ASSET))
