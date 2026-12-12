"""Gabled alpine chalet. The decorated door swings about its left jamb."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_cottage_lit"
BUDGET = 3500
HALF_X, HALF_Y = 2.8, 2.22
EAVE, RIDGE = 2.78, 4.67
ROOF_X, ROOF_Y = 3.24, 2.64
SLOPE = (RIDGE-EAVE)/HALF_X
HINGE = (-.565, -HALF_Y-.10, .19)
c.define("Cedar", "99512D", rough=.76, coat=.11)
c.define("Larch", "B66938", rough=.72, coat=.12)
c.define("PineShutter", "104E49", rough=.52, coat=.22)
c.define("Hearth", "FFB13D", rough=.39, glow=4.25)
c.define("FlueSmoke", "C7CCDA", rough=1, coat=0, alpha=.28)
c.define("Fieldstone", "85766E", rough=.94, coat=0)


def panel(m, x, y, z, w, h, color):
    d.patch(m, [(x+a*w/2, y, z+b*h/2) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))], color)


def facade(m, p, angle, width, windows, gable=False):
    start = len(m.verts)
    # Narrow shadow joints between the courses expose the darker backing.
    for i in range(1, 12):
        panel(m, 0, -.012, (i+.5)*EAVE/12, width, EAVE/12-.016,
              "Larch" if i % 4 == 1 else "Cedar")
    for x in windows:
        z = 1.49
        m.stack([[(x+u, y, z+v) for u, v in c.rounded(w, h, 0)]
                 for y, w, h in ((0, 1.19, 1.51), (-.079, 1.09, 1.41),
                                 (-.102, .93, 1.25))], ["Bark", "Tan"])
        panel(m, x, -.103, z, .927, 1.246, "Hearth")
        panel(m, x, -.105, z, .062, 1.32, "Cream")
        for s in (-1, 1):
            panel(m, x, -.108, z+s*.206, .97, .054, "Cream")
            sx = x+s*.746
            d.strip(m, [[(sx+u, v, z+k*.685) for k in (-1, 1)]
                        for u, v in ((-.143, -.014), (-.143, -.12), (.143, -.12),
                                     (.143, -.014))], "PineShutter")
            for sign in (-1, 1):
                panel(m, sx, -.122, z+sign*.463, .266, .066, "Brass")
        m.box((x, -.144, .761), (1.34, .30, .12), "Bark", 0, .025)
        m.ball((x-.06, -.196, .836), (.66, .15, .075), "Powder", 7, 2)
        m.stack([[(x+u, y, 2.246+v) for u, v in c.rounded(1.38, .114, 0)]
                 for y in (0, -.134)], "Bark")
    if gable:
        m.box((0, -.069, EAVE), (width, .15, .16), "Bark", 0)
        for s in (-1, 1):
            for i in range(1, 4):
                x = s*i*.68
                h = RIDGE-EAVE-SLOPE*abs(x)
                m.box((x, -.05, EAVE+h/2), (.105, .124, h), "Bark", 0, .015)
        m.profile((0, 0, 3.55), [(-.16, .43), (-.12, .52), (.05, .52)], "Larch", 14, "Y")
        m.cyl((0, -.173, 3.55), .396, .048, "Hearth", "Y", 14)
        for a in (0, c.PI/2):
            d.tube(m, [(s*.424*cos(a), -.21, 3.55+s*.424*sin(a)) for s in (-1, 1)],
                   .033, "Bark", 5)
    d.turned(m, start, p, angle)


def roof(m):
    edge = RIDGE-SLOPE*ROOF_X
    section = [(-ROOF_X, edge-.065), (0, RIDGE-.065), (ROOF_X, edge-.065),
               (ROOF_X, edge+.17), (0, RIDGE+.17), (-ROOF_X, edge+.17)]
    m.stack([[(x, y, z) for x, z in section] for y in (-ROOF_Y, ROOF_Y)],
            "Bark", smooth=False)
    # Cross sections roll over the ridge and curl down at the eaves.
    rows = []
    for i in range(17):
        y = ROOF_Y*(i/8-1)
        w = ROOF_X+.085+.042*sin(i*2.34)
        drop = .094*sin(i*4.2)+.033*cos(i)
        rows.append([(x, y*1.035, z) for x, z in
                     ((-w, edge+.103+drop), (-.01, RIDGE+.09), (w, edge+.09-drop),
                      (w+.04, edge+.258), (w-.15, edge+.46), (.16, RIDGE+.397),
                      (0, RIDGE+.45), (-.16, RIDGE+.397), (-w+.15, edge+.46),
                      (-w-.04, edge+.26))])
    m.stack(rows, "Powder", caps=False)
    for s in (-1, 1):
        for i in range(18):
            y = (i/17-.5)*5.09
            h = .19+.37*(.5+.5*sin(i*11))
            d.jewel(m, (s*3.249, y, edge-h),
                    [(s*3.249+.059*u, y+.059*v, edge+.013) for u, v in c.circle(5)],
                    (s*3.249, y, edge+.20), "IceGlass")
        path = []
        for i in range(25):
            x = (i/12-1)*3.19
            z = RIDGE-SLOPE*abs(x)-.077-.092*abs(sin(i*c.PI/6))
            p = (x, s*2.65, z)
            path.append(p)
            d.bead(m, p, .063, d.LIGHTS[i % 4], 5)
        d.tube(m, path, .017, "CastIron", 3)


def chimney(m):
    x, y = 1.71, .79
    m.box((x, y, 4.12), (.65, .72, 2.23), "SlateRock", 0, .06)
    for i in range(6):
        m.box((x+.017*sin(i*2), y, 3.76+.253*i), (.71, .79, .23),
              ("Fieldstone", "SteelGreyStone", "Fieldstone")[i % 3], 0, .065)
    m.box((x, y, 5.264), (.91, .94, .163), "Bark", .04)
    m.box((x, y, 5.37), (.91, .93, .142), "Powder", .068)
    m.profile((x, y, 5.35), [(0, .27), (.18, .25), (.18, .18), (0, .17)], "CastIron", 9, loop=True)
    for i in range(4):
        w = .164+i*.056
        m.ball((x-.095*i-.024*i*i, y+.087*sin(i), 5.56+i*.272),
               (w, w*.86, w*1.34), "FlueSmoke", 8, 3)


def build():
    c.define("SteelGreyStone", "615C60", rough=.9, coat=0)
    root = c.new_root(ASSET)
    m = c.Mesh()
    m.prism([(-HALF_X, .08), (HALF_X, .08), (HALF_X, EAVE), (0, RIDGE),
             (-HALF_X, EAVE)], -HALF_Y, HALF_Y, "Bark")
    m.smooth[-2:] = [False, False]
    m.box((0, 0, .145), (5.78, 4.60, .29), "SlateRock", .044)
    for s in (-1, 1):
        for t in (-1, 1):
            m.box((s*2.769, t*2.19, 1.54), (.235, .235, 2.62), "Bark", 0, .027)
        facade(m, (0, s*HALF_Y, 0), 0 if s < 0 else c.PI, 5.6,
               (-1.69, 1.69) if s < 0 else (0,), True)
        facade(m, (s*HALF_X, 0, 0), s*c.PI/2, 4.44, (-1.02, 1.02))
    m.box((0, -2.43, .095), (1.66, .74, .19), "Fieldstone", .031)
    m.box((0, -2.292, 1.283), (1.32, .13, 2.24), "Bark", 0, .027)
    m.box((0, -2.38, 2.44), (1.57, .36, .168), "Larch", .034)
    d.lantern(m, (.702, -2.493, 1.896), .412)
    m.emit("TimberAndGlazing", root)
    door = c.Mesh()
    door.box((.565, -.072, 1.07), (1.13, .117, 2.14), "PineShutter", 0, .036)
    for i in range(1, 6):
        panel(door, 1.13*i/6, -.134, 1.07, .014, 2.05, "FirDark")
    for z in (.33, 1.81):
        panel(door, .25, -.139, z, .455, .086, "CastIron")
    d.bauble(door, (.96, -.183, .91), .074, "Brass", cap=False)
    d.wreath(door, (.565, -.196, 1.409), .378, 12)
    door.emit("Door", root, pos=HINGE)
    top = c.Mesh()
    roof(top)
    chimney(top)
    top.emit("EavesAndChimney", root)
