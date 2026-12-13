"""14 x 7 m clear. Cold lamps, staggered firebrick and hanging ice."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_portal_flue"
BUDGET = 7100
MANIFEST = {
    "size": [16, 11.052, 4],
    "attach": "Chimney entrance u91. Road centre at grade, decorated face -Y upstream.",
    "animated": {},
    "notes": "14 x 7 m clear. Cold lamps, staggered firebrick and hanging ice.",
}


def build():
    root = c.new_root(ASSET)
    c.define("WkFiredBrick", "A83D2D", .85, coat=.04)
    c.define("WkSmokedBrick", "863833", .78, coat=.08)
    c.define("WkKiln", "CA5634", .87, coat=.04)
    c.define("WkBlueGlass", "77DAFF", .15, glow=2, alpha=.58)
    k.portal(root, "WkSoot", "WkSmokedBrick", "Silver", "WkIceLamp",
             "WkBlueGlass", kind="flue")
    m = Mesh()
    bricks = ("WkFiredBrick", "WkKiln", "WkFiredBrick", "WkSmokedBrick")
    k.blocks(m, bricks, 26)
    for s in (-1, 1):
        for j in range(13):
            h = .912+j*.447
            # Staggered bond on the exterior, leaving the inner lining black.
            start = len(m.verts)
            for i in range(4+j%2):
                a = max(0, i-.5*(j%2))
                b = min(4, i+1-.5*(j%2))
                k.panel(m, .45*(a+b)-1.598, 0, h, .9*(b-a)-.036,
                        .408, bricks[(i+j*3) % 4])
            d.turned(m, start, (7.945*s, 0, 0), s*c.PI/2)
            for i in range(1+j%2):
                w = .864/(1+j%2)
                x = s*(7.068+w*(i+.5))
                k.panel(m, x, -1.606, h, w-.032, .411, bricks[(i+j) % 4])
                k.panel(m, x, 2, h, w-.032, .411, bricks[(i+j+1) % 4])
        for h in (2.128, 4.796):
            m.cyl((s*7.047, .059, h), .475, .09, "Silver", "X", 12)
            m.cyl((s*7.032, .059, h), .374, .062, "WkIceLamp", "X", 12)
            for dy in (-.156, .156):
                m.cyl((s*7.026, .059+dy, h), .024, .78, "CastIron", n=5)
    # Three courses of projecting stone at the crown and a powder roll.
    for w, z, h, mat in ((5.43, 9.697, .43, "WkFiredBrick"), (5.991, 9.938, .163, "SlateRock"),
                         (6.28, 10.179, .346, "WkKiln")):
        m.box((0, .029, z), (w, 3.828, h), mat, .084)
    k.powder(m, (0, .012, 10.476), (6.644, 3.945, .896), 3.7, steps=3)
    k.emblem(m, "floe", (0, -1.867, 9.559), .666)
    for i in range(31):
        a = (i-15)*.089
        x, z = 7.053*k.sin(a), 7+2.071*k.cos(a)
        h = min(z-7.02, .42+.71*(.5+.5*k.sin(i*4.1)))
        m.profile((x, -1.814, z), [(-h, .009), (.113, .138)], "IceGlass", 5)
    for s in (-1, 1):
        for i in range(3):
            x = s*(1.448+.794*i)
            z = 7+2.534*(1-(x/7.534)**2)**.5
            sock = [(-.203, 0), (.196, 0), (.196, -.596), (.403, -.682),
                    (.461, -.859), (.346, -.999), (-.058, -.96), (-.211, -.815)]
            m.prism([(x+s*a, z+b) for a, b in sock], -1.965, -1.818,
                    "RubySilk" if i != 1 else "WkGreenWool")
            m.box((x, -1.879, z), (.512, .231, .246), "WkCreamWool", .058)
            m.glint((x, -1.971, z-.362), .122, "Gold", height=.18)
    m.emit("FrostedChimney", root)
