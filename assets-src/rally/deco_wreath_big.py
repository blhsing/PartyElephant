"""Twin-post wreath with a satin light binding and clustered holly."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_wreath_big"
BUDGET = 1500
Z = 1.67
RADIUS = 1.085
BUNDLES = 20
SATIN = "VermilionSilk"


def point(a, r, y):
    return (r*cos(a), y, Z+r*sin(a))


def tie(m):
    z = Z+RADIUS-.076
    for s in (-1, 1):
        loops = []
        for x, y, h, w in ((.05, 0, .036, .061), (.27, .042, .211, .105),
                           (.53, .026, .282, .156), (.65, -.07, .191, .171),
                           (.638, -.129, .021, .178), (.458, -.168, -.072, .155),
                           (.23, -.127, -.035, .109), (.04, -.093, 0, .088)):
            loops.append([(s*x, y-.46+w*u, z+h+.049*v+.043*u) for u, v in c.circle(5)])
        m.stack(loops, SATIN)
        # A soft fold and a fishtail cut at the free end.
        for k in (-1, 1):
            ribbon = []
            for x, y, drop in ((.036, -.49, 0), (.218, -.57, .279),
                               (.24, -.462, .558), (.346, -.432, .841),
                               (.479, -.56, 1.014)):
                ribbon.append([(s*(x+u*.136), y+.037*u*u,
                               z-drop-(.134*abs(u) if drop > 1 else 0)) for u in (0, k)])
            d.strip(m, ribbon, SATIN)
    m.ball((0, -.56, z), (.163, .182, .146), SATIN, 8, 3)


def build():
    m = c.Mesh()
    for s in (-1, 1):
        d.timber_foot(m, .72*s, .975, .127)
    m.ring((0, 0, Z), RADIUS, .329, "FirDark", n=BUNDLES, sides=6)
    for i in range(BUNDLES):
        a = i*c.TAU/BUNDLES
        for s in (-1, 1):
            def oval(t, offset, y, width, depth):
                return [point(a+t, RADIUS+s*offset+width*u, y+depth*v)
                        for u, v in c.circle(5)]
            d.plume(m, point(a-.31, RADIUS, -.052),
                    oval(-.064, .144, -.108, .253, .278),
                    oval(.172, .231, -.156, .158, .174),
                    point(a+.321, RADIUS+s*(.308+.027*cos(i)), -.203),
                    "Fir" if (i+s) % 3 else "PineTips")
    for i in range(5):
        a = -.135+i*c.TAU/5
        d.bauble(m, point(a, 1.019+.052*sin(i), -.376), .141, "GoldMetal", 7, False)
    for a in (.625, 4.305):
        d.cone(m, point(a, 1.167, -.346), .118)
    for a in (.282, 2.155, 3.215, 4.88):
        for u, v in c.circle(3):
            m.ball(point(a+.079*u, 1.208+.079*v, -.383), (.076, .076, .081), "Berry", 6, 2)
    binding = []
    for i in range(33):
        a = c.TAU*i/32
        r = RADIUS+.201*sin(6*a)
        binding.append([point(a, r+s*.048, -.362+.035*s*cos(6*a)) for s in (-1, 1)])
        if i % 2 == 1:
            d.bead(m, point(a, r, -.394), .068, d.BRIGHTS[(i//2) % 4])
    d.strip(m, binding, "Tinsel")
    tie(m)
    m.emit("BoundEvergreen", c.new_root(ASSET))
