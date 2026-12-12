"""Gold-embroidered velvet standard with tasseled hem and pennant swags."""
from math import cos, sin, cosh
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_banner_pole"
BUDGET = 1500
MAST = 7.38
ARM = 3.97
HALF_WIDTH = 1.24
DROP = 4.50
SILKS = ("Scarlet", "Saffron", "Emerald", "Cobalt", "Violet", "Turquoise")
for key, hue in zip(SILKS, ("ED1037", "FFAD00", "00AF44", "104BE2", "821EE7", "00C2BC")):
    c.define("Pennant"+key, hue, rough=.66, coat=.06)
c.define("Claret", "970B27", rough=.93, coat=.03)
c.define("Bullion", "FFD16A", rough=.33, metal=.61, glow=.22)


def length(x):
    return DROP+.80*abs(x)/HALF_WIDTH


def cloth(x, t, extra=0):
    z = MAST-.43-t*length(x)
    y = -.28+t*(.185*sin(4.7*x+1.93*t)-.204*t)+extra
    return (x+.14*t*t, y, z)


def banner(m):
    # Both pieces of piping and the embroidery follow the folded velvet.
    for i in range(12):
        d.strip(m, [[cloth(HALF_WIDTH*(j/6-1), k/9) for j in (i, i+1)]
                    for k in range(10)], "Claret")
    for s in (-1, 1):
        d.strip(m, [[cloth(s*u, k/9, -.018) for u in (1.105, 1.192)]
                    for k in range(10)], "Bullion")
        d.strip(m, [[cloth(s*HALF_WIDTH*k/6, t, -.021) for t in (.939, .968)]
                    for k in range(7)], "Bullion")
        for j in range(12):
            x = s*HALF_WIDTH*(j+.5)/12
            d.strip(m, [[(a+dx, b+dy, z-dz) for u in (-.041, .041)
                         for a, b, z in [cloth(x+u, 1, -.022)]]
                        for dx, dy, dz in ((0, 0, 0), (.025, -.022, .106),
                                           (.051, .013, .193+.033*sin(3*j)))], "Bullion")
        p = cloth(s*HALF_WIDTH, 1)
        m.profile(p, [(-.47, .124), (-.418, .137), (-.152, .041), (-.093, .067)],
                  "Tinsel", 8)
        d.bead(m, (p[0], p[1], p[2]-.064), .104, "Bullion", 8)
    for k in range(6):
        a = k*c.TAU/6
        def stitch(u, v):
            x = u*cos(a)-v*sin(a)
            z = u*sin(a)+v*cos(a)
            return cloth(x, (2.248-z)/length(x), -.046)
        d.strip(m, [[stitch(r, s*.061) for s in (-1, 1)]
                    for r in (.024, .21, .424, .69, .914)], "Bullion")
        for s in (-1, 1):
            d.patch(m, [stitch(u, s*v) for u, v in
                    ((.438, .041), (.581, .041), (.809, .302), (.677, .302))], "Bullion")
    m.ball(cloth(0, .5, -.08), (.182, .093, .182), "GoldMetal", 8, 3)


def build():
    m = c.Mesh()
    d.post(m, 0, MAST, .197)
    m.profile((0, 0, 0), [(0, .593), (.168, .628), (.224, .562), (.551, .456),
              (.619, .471), (.687, .362)], "SlateRock", 10)
    m.profile((0, 0, 0), [(.575, .461), (.646, .483), (.738, .31)], "Powder", 10)
    m.ball((.126, -.413, .144), (.616, .409, .144), "Powder", 10, 3)
    d.star(m, (0, 0, MAST+.557), .692)
    d.tube(m, [(-ARM, -.217, MAST-.48), (ARM, -.217, MAST-.48)], .097, "Brass", 8)
    for s in (-1, 1):
        d.bead(m, (s*ARM, -.217, MAST-.48), .161, "GoldMetal", 8)
        d.tube(m, [(0, .02, MAST-1.889), (s*2.614, -.18, MAST-.48)], .065, "CastIron")
        path = []
        for i in range(19):
            t = i/18
            path.append((s*(HALF_WIDTH+t*(ARM-HALF_WIDTH)), -.31,
                         MAST-.509+1.373*(cosh((t-.5)*1.685)-cosh(.8425))))
        d.tube(m, path, .026, "Tinsel", 4)
        for i in range(6):
            a, b = path[3*i], path[3*i+3]
            x, y, z = ((u+v)/2 for u, v in zip(a, b))
            color = "Pennant"+SILKS[i if s == 1 else 5-i]
            tip = (x+.044*s, y-.147-.087*cos(i), z-.587)
            d.patch(m, [a, (x, y-.063, z-.035), tip], color)
            d.patch(m, [(x, y-.063, z-.035), b, tip], color)
        d.bow(m, (s*HALF_WIDTH, -.374, MAST-.472), .306)
    banner(m)
    m.emit("SnowflakeStandard", c.new_root(ASSET))
