"""Eight-metre evergreen festoon hung from a pair of coach lights."""
from math import cos, cosh, sin
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_garland_lights"
BUDGET = 1500
SPAN = 8.0
HEIGHT = 2.28
SEGMENTS = 18
CORE_RADIUS = .135
c.define("LanternAmber", "FFD16D", rough=.16, coat=.78, glow=3.36, alpha=.81)


def centre(t):
    return (SPAN*(t-.5), 0, HEIGHT-.16+8*(cosh((t-.5)*.925)-cosh(.4625)))


def standard(m, x):
    d.timber_foot(m, x, HEIGHT, .158)
    p = (x, 0, HEIGHT)
    m.profile(p, [(-.105, .159), (.022, .21), (.066, .183)], "Brass", 6)
    m.profile(p, [(.048, .163), (.473, .217)], "LanternAmber", 6)
    for a, b in c.circle(6):
        m.stack([[(x+r*a+.022*u, r*b+.022*v, HEIGHT+z) for u, v in c.circle(3)]
                 for z, r in ((.041, .165), (.479, .217))], "CastIron")
    m.profile(p, [(.456, .267), (.516, .267), (.693, .054)], "CastIron", 6)
    m.profile(p, [(.528, .243), (.572, .251), (.724, .052)], "Powder", 6)
    d.bead(m, (x, 0, HEIGHT+.74), .061, "GoldMetal")


def build():
    m = c.Mesh()
    for s in (-1, 1):
        standard(m, s*SPAN/2)
    path = [centre(i/SEGMENTS) for i in range(SEGMENTS+1)]
    d.tube(m, path, CORE_RADIUS, "FirDark", 6)
    for i in range(SEGMENTS):
        for s in (-1, 1):
            def oval(t, lift, r):
                x, _, z = centre((i+t)/SEGMENTS)
                return [(x, -.042+r*u, z+s*lift+r*v) for u, v in c.circle(4)]
            x, _, z = centre((i+1.21)/SEGMENTS)
            d.plume(m, centre((i-.34)/SEGMENTS), oval(.28, .068, .181),
                    oval(.918, .126, .116), (x, -.091, z+s*(.21+.046*cos(i))),
                    "PineTips" if (i+s) % 3 == 0 else "Fir")
    for i in range(5):
        x, _, z = centre(i/4)
        d.bow(m, (x, -.262, z+.043), .298)
        if i < 4:
            x, _, z = centre((i+.5)/4)
            d.bauble(m, (x, -.088, z-.314), .145, d.JEWELS[i], 6)
    cable = []
    for i in range(20):
        x, _, z = centre((i+.5)/20)
        p = (x, -.222, z-.076+.115*sin(i*1.27))
        cable.append(p)
        m.ball(p, (.068, .068, .086), d.BRIGHTS[i % 4], 6, 1)
    d.tube(m, cable, .018, "Brass", 3)
    m.emit("RoadsideFestoon", c.new_root(ASSET))
