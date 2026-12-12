"""Twin-post wreath with a satin light binding and clustered holly."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_wreath_big"
BUDGET = 1500
Z = 1.67
RADIUS = 1.085
BUNDLES = 17
SATIN = "VermilionSilk"
c.define("WreathGold", "FFBD32", rough=.127, metal=.83, coat=1)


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
    # A continuous overlapping chain of dark bundles carries two staggered
    # rows of lighter sprays. Vary the curl on the inside and outside edges.
    for i in range(BUNDLES):
        a = (i+.063*sin(i*3.89))*c.TAU/BUNDLES
        def core(j, u, v):
            half = (.309, .377, .287)[j]
            return point(a+(-.35, -.003, .315)[j], RADIUS+u*half, .038+v*half)
        d.rounded_spray(m, core, "FirDark")
        for s in (-1, 1):
            offset = .058*sin(i*3.21+s)
            def tuft(j, u, v):
                t = (-.286, .041, .329)[j]+s*.082+v*.042
                r = (.061, .177, .269+offset)[j]
                w = (.193, .258, .126)[j]
                y = (-.059, -.174, -.229)[j]+offset*.63
                return point(a+t, RADIUS+s*r+w*u, y+w*v)
            d.rounded_spray(m, tuft, "PineTips" if (i+s) % 3 == 0 else "Fir")
    for i, a in enumerate((-.145, .948, 2.626, 3.762, 5.481)):
        d.bauble(m, point(a, 1.013+.048*sin(i), -.432), .189, "WreathGold", 8, False)
    for a in (.625, 4.305):
        d.cone(m, point(a, 1.167, -.403), .118)
    for a in (.282, 2.155, 3.215, 4.88):
        for u, v in c.circle(3):
            m.ball(point(a+.082*u, 1.208+.082*v, -.429), (.085, .085, .089), "Berry", 6, 2)
    binding = []
    for i in range(33):
        a = c.TAU*i/32
        r = RADIUS+.201*sin(6*a)
        binding.append([point(a, r+s*.048, -.406+.035*s*cos(6*a)) for s in (-1, 1)])
        if i % 2 == 1:
            d.bead(m, point(a, r, -.439), .068, d.BRIGHTS[(i//2) % 4])
    d.strip(m, binding, "Tinsel")
    tie(m)
    m.emit("BoundEvergreen", c.new_root(ASSET))
