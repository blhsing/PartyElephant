"""Twin-post wreath with a spiralling binding of lights."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_wreath_big"
BUDGET = 1500
Z = 1.67
RADIUS = 1.085
BUNDLES = 28


def wreath_point(a, r, y):
    return (r*cos(a), y, Z+r*sin(a))


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    for s in (-1, 1):
        d.post(m, .72*s, .94, .121)
    m.ring((0, 0, Z), RADIUS, .338, "FirDark", n=BUNDLES, sides=6)
    for i in range(BUNDLES):
        a = i*c.TAU/BUNDLES
        for s in (-1, 1):
            r = RADIUS+s*.168
            d.jewel(m, wreath_point(a-.23, RADIUS, -.031),
                    [wreath_point(a, r+.226*u, -.124+.217*v) for u, v in c.circle(4)],
                    wreath_point(a+.265, r+s*.254, -.162+.109*cos(i)),
                    "Fir" if (i+s) % 3 else "PineTips")
        if i % 4 == 0:
            d.bauble(m, wreath_point(a, RADIUS+.15*cos(i), -.311), .142,
                     d.JEWELS[i % 5], 6, False)
        elif i in (2, 13, 21):
            d.cone(m, wreath_point(a, 1.075, -.339), .124)
        elif i % 4 == 2:
            for j in range(3):
                d.bead(m, wreath_point(a+.087*cos(j*2.09), 1.12+.086*sin(j*2.09), -.344),
                       .067, "Berry", 5)
    path = []
    for i in range(24):
        a = c.TAU*(i+.5)/24
        p = wreath_point(a, RADIUS+.18*sin(6*a), -.348)
        path.append(p)
        d.bead(m, p, .058, d.LIGHTS[i % 4], 5)
    d.tube(m, path, .016, "Brass", 3, True)
    d.bow(m, (0, -.424, Z+RADIUS-.064), .621)
    m.emit("BoundEvergreen", root)
