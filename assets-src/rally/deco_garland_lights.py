"""Low eight-metre evergreen festoon for the verge."""
from math import cos, cosh, sin
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_garland_lights"
BUDGET = 1500
SPAN = 8.0
HEIGHT = 2.19
SEGMENTS = 36


def centre(t):
    return (SPAN*(t-.5), 0, HEIGHT-.16+8*(cosh((t-.5)*.925)-cosh(.4625)))


def build():
    m = c.Mesh()
    for s in (-1, 1):
        d.post(m, s*SPAN/2, HEIGHT, .101)
        d.bow(m, (s*SPAN/2, -.169, HEIGHT-.18), .349)
    path = [centre(i/SEGMENTS) for i in range(SEGMENTS+1)]
    d.tube(m, path, .127, "FirDark", 5)
    for i, (x, y, z) in enumerate(path[:-1]):
        for s in (-1, 1):
            skew = .072*cos(9*i)
            d.jewel(m, (x-.09, y, z),
                    [(x+.082, y+.117*u-.057, z+.114*v+s*.066)
                     for u, v in c.circle(4)],
                    (x+.308, y+skew, z+.222*s+skew),
                    "PineTips" if (i+s) % 3 == 0 else "Fir")
        if i % 5 == 2:
            d.bauble(m, (x, -.044, z-.228), .124, d.JEWELS[(i//5) % 5], 6)
    cable = []
    for i in range(24):
        x, _, z = centre(i/23)
        p = (x, -.158, z-.053+.094*sin(i*1.64))
        cable.append(p)
        d.bead(m, p, .063, d.LIGHTS[i % 4])
    d.tube(m, cable, .016, "CastIron", 3)
    m.emit("RoadsideFestoon", c.new_root(ASSET))
