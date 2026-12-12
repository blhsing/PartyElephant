"""Swallowtail standard with a sewn snowflake and two pennant swags."""
from math import cos, sin, cosh
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_banner_pole"
BUDGET = 1500
MAST = 4.78
ARM = 2.18
SILKS = ("Red", "Gold", "Forest", "Sky", "Purple", "Teal")
c.define("Claret", "B4062D", rough=.69, coat=.14)


def cloth(x, t, extra=0):
    z = MAST-.35-t*(2.25+.40*abs(x)/.62)
    return (x+.095*t*t, -.198+.076*sin(9*x+2*t)*t-.105*t*t+extra, z)


def banner(m):
    # The two tails share a central notch. Sew the piping to the same folds.
    for i in range(12):
        d.strip(m, [[cloth(.62*(j/6-1), k/10) for j in (i, i+1)]
                    for k in range(11)], "Claret")
    for s in (-1, 1):
        d.strip(m, [[cloth(s*u, k/10, -.009) for u in (.555, .596)]
                    for k in range(11)], "Tinsel")
        d.strip(m, [[cloth(s*.62*k/6, t, -.009) for t in (.947, .969)]
                    for k in range(7)], "Tinsel")
    for k in range(6):
        a = k*c.TAU/6
        def stitch(u, v):
            x = u*cos(a)-v*sin(a)
            z = u*sin(a)+v*cos(a)
            return cloth(x, (1.143-z)/(2.25+.4*abs(x)/.62), -.019)
        d.strip(m, [[stitch(r, s*.028) for s in (-1, 1)] for r in (.015, .16, .31, .45)], "Cream")
        for s in (-1, 1):
            d.patch(m, [stitch(u, s*v) for u, v in
                    ((.225, .015), (.295, .015), (.401, .146), (.342, .146))], "Cream")
    d.bead(m, cloth(0, .508, -.04), .093, "GoldMetal", 8)


def build():
    m = c.Mesh()
    d.post(m, 0, MAST, .143)
    m.profile((0, 0, 0), [(0, .353), (.108, .36), (.304, .266), (.367, .235),
              (.416, .247), (.47, .146)], "CastIron", 12)
    m.ball((.098, -.237, .081), (.38, .258, .081), "Powder", 10, 3)
    d.star(m, (0, 0, MAST+.356), .39)
    d.tube(m, [(-ARM, -.158, MAST-.37), (ARM, -.158, MAST-.37)], .058, "Brass", 8)
    for s in (-1, 1):
        d.bead(m, (s*ARM, -.158, MAST-.37), .107, "GoldMetal", 8)
        d.tube(m, [(0, .02, 3.46), (s*1.39, -.125, MAST-.372)], .041, "CastIron")
        path = []
        for i in range(19):
            t = i/18
            path.append((s*(.605+t*(ARM-.605)), -.22,
                         MAST-.38+.92*(cosh((t-.5)*1.685)-cosh(.8425))))
        d.tube(m, path, .018, "Tinsel", 4)
        for i in range(6):
            a, b = path[3*i], path[3*i+3]
            x, y, z = path[3*i+1]
            color = SILKS[i if s == 1 else 5-i]
            tip = (x+.065*s, y-.098-.053*cos(i), z-.451)
            d.patch(m, [a, (x, y-.05, z-.05), tip], color)
            d.patch(m, [(x, y-.05, z-.05), b, tip], color)
        d.bow(m, (s*.594, -.247, MAST-.37), .198)
    banner(m)
    m.emit("SnowflakeStandard", c.new_root(ASSET))
