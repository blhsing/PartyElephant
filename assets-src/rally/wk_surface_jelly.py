"""Ribbon jelly. Jelly wobbles around the road centre with opposite XY
scales of .97 to 1.03. Keep Z fixed, including the raised sugar ridges.
"""
from math import sin, cos, tau
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, film

ASSET = "wk_surface_jelly"
BUDGET = 3150
MANIFEST = {
    "size": [8, .04, 8],
    "attach": "Centre of jelly zone on mill route or u109..110, fit root XY to zone.",
    "animated": {"Jelly": "Pivot (0,0,0). Wobble mesh XY scale 0.97..1.03 in counterphase, Z fixed."},
    "notes": "Translucent fluted cherry domes with smaller mint jelly drops. Keep the 4 cm road envelope."
}
c.define("WKJellyWash", "EB0032", .098, coat=1, alpha=.52)
c.define("WKJellyLip", "A70428", .085, coat=1, alpha=.81)
c.define("WKJellyRidge", "FF3658", .075, coat=1, alpha=.82)
c.define("WKMintGlaze", "57FFBD", .083, coat=1, alpha=.86)
c.define("WKMintRidge", "BCFFD5", .06, coat=1, alpha=.74)
c.define("WKCandyFlash", "FFF8E8", .06, coat=1)


def dome(m, x, y, rx, ry, seed, mint=False):
    # Inset foot, two rolled ribs, then a round, off-centre crest. Droop
    # alternate flutes down the sides and fade them out towards the top.
    n = 16 if mint else 30
    ribs = n//4
    base = .008 if mint else .006
    height = .039 if mint else .04
    rows = []
    for w, h in ((.82, 0), (1, .13), (.964, .286), (.901, .344), (.935, .431),
                 (.87, .572), (.772, .635), (.787, .714), (.64, .858), (.408, .966), (.161, 1)):
        row = []
        for j, (u, v) in enumerate(c.circle(n)):
            a = tau*j/n
            k = w*(1+w*(.089*cos(ribs*a+seed)+.04*sin(3*a+seed)))
            row.append((x+rx*(k*u-.076*h), y+ry*(k*v+.06*h),
                        base+(height-base)*h))
        rows.append(row)
    body = "WKMintGlaze" if mint else "WKCherry"
    edge = "WKMintRidge" if mint else "WKJellyRidge"
    foot = "WKGooseberry" if mint else "WKJellyLip"
    m.stack(rows, [foot, foot, body, edge, body, body, edge, body, body, body])
    # A tapered highlight follows the crest of the fluted shoulder.
    # Vary its length with each dome to break up the repeating reflections.
    arc = []
    count = n//4+int(seed > 1)
    for i in range(count):
        j = i+n//4
        a, b = rows[9][j], rows[8][j]
        width = .065+.308*sin(i*c.PI/(count-1))
        arc.append([tuple(u+(v-u)*t+(.0006 if axis == 2 else 0)
                          for axis, (u, v) in enumerate(zip(a, b)))
                    for t in (.48-width, .48+width)])
    d.strip(m, arc, "WKCandyFlash")
    m.bead((x+.393*rx, y+.465*ry, height-.003), .067*rx, "WKCandyFlash", depth=.003)


def build():
    m = Mesh()
    film(m, 5.26, "WKJellyWash", .009, .12)
    for i, p in enumerate(((-.93, -.693, 1.809, 1.644), (1.66, .359, 1.304, 1.586),
                           (-.538, 1.968, 1.401, 1.042))):
        dome(m, *p, i*1.429)
    for i, p in enumerate(((-1.984, .68, .589, .635), (.556, -1.958, .735, .583),
                           (1.245, 1.911, .438, .405), (1.995, -1.383, .347, .485))):
        dome(m, *p, i*1.13, True)
    m.emit("Jelly", c.new_root(ASSET))
