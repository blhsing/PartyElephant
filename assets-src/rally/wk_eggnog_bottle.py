"""Jingle Pop's Eggnog Slick source: a big glass eggnog bottle knocked over on its side, eggnog pouring out of the neck.

Lies along X with the mouth at -X; the pour tongue runs from the lower lip down to the ground at x of about -0.42 and
spreads into a thin sheet there (the game draws the spilled puddle itself, PopEggnog.cs, and places this root at the
puddle centre). Decorated: red paper label with gold pinstripes and a cream medallion with a gold star, a satin bow and
a holly sprig tied round the neck, the gold foil cap rolled away, two cinnamon sticks dropped in the spill.
"""
from math import sin, cos, pi, atan2
import rally_common as c
from rally_props_kit import Mesh

ASSET = "wk_eggnog_bottle"
BUDGET = 3200
MANIFEST = {
    "size": [2.0, 1.1, .45],
    "attach": "Jingle Pop eggnog slick (projectile type 4, PopEggnog.cs): on the ground near the puddle centre, scaled 1.4.",
    "animated": {}, "notes": "Tipped glass bottle, mouth at -X, eggnog tongue to the ground."
}

# eggnog: thick custard cream; a faint glow keeps it out of the texture pass (it must stay a smooth liquid)
c.define("EggnogCream", "F3E6C4", .07, coat=1, glow=.26)
c.define("EggnogGlass", "E9F6FF", .02, coat=1, alpha=.28)
c.define("LabelPaper", "B3162C", .55, coat=.2)
c.define("LabelCream", "FFF3DA", .6, coat=.15)
c.define("RibbonSatin", "C8102E", .32, coat=.4)
c.define("CinnamonBark", "8A4522", .85)

R = .21          # body radius
AX = R           # axis height (the bottle rests on its body)
X0 = -.62        # mouth end (lip) x
X1 = .78         # base x


def rows_along_x(stations, n, z=AX, shape=None):
    """Rings around the X axis: stations (x, radius). shape(u, v) -> (u, v) bends the unit circle."""
    rows = []
    for x, r in stations:
        row = []
        for u, v in c.circle(n):
            if shape:
                u, v = shape(u, v)
            row.append((x, u*r, z+v*r))
        rows.append(row)
    return rows


def bottle(m):
    # thick milk-bottle glass: base, straight body, round shoulder, neck, rolled lip
    st = [(X1, 0), (X1, R*.82), (X1-.025, R*.98), (X1-.06, R), (X0+.62, R), (X0+.52, R*.95), (X0+.43, R*.78),
          (X0+.33, R*.52), (X0+.22, R*.4), (X0+.06, R*.38), (X0+.045, R*.47), (X0+.012, R*.47), (X0, R*.4), (X0, 0)]
    m.stack(rows_along_x(st, 28), "EggnogGlass")
    # the eggnog inside: the lower part of the bottle (a lying bottle's liquid has a flat level top), running out of the neck
    lvl = AX+R*.05

    def fill(rad):
        pts = []
        top = max(-1.0, min(1.0, (lvl-AX)/max(rad, 1e-3)))
        a0 = atan2(top, (1-top*top)**.5)       # angle of the level line
        a1 = pi-a0
        k = 14
        for i in range(k+1):
            a = a1+(2*pi-(a1-a0))*i/k            # the arc under the level
            pts.append((cos(a)*rad, AX+sin(a)*rad))
        return pts

    rows = []
    for x, r in [(X1-.03, R*.9), (X1-.06, R*.93), (X0+.62, R*.93), (X0+.52, R*.88), (X0+.43, R*.7), (X0+.33, R*.44), (X0+.22, R*.33),
                 (X0+.03, R*.31)]:
        rows.append([(x, u, v) for u, v in fill(r)])
    m.stack(rows, "EggnogCream")


def label(m):
    # paper band round the body, gold pinstripes either side
    xa, xb = X0+.78, X0+1.2
    m.stack(rows_along_x([(xa, R+.004), (xa, R+.008), (xb, R+.008), (xb, R+.004)], 28), "LabelPaper")
    for x in (xa+.018, xb-.018):
        m.ring((x, 0, AX), R+.009, .006, "GoldMetal", axis='X', n=28, sides=4)
    # cream medallion on the upper side (curved with the glass), a gold star on it
    xm, half, ang = (xa+xb)/2, .13, .55
    rows = []
    for k, rr in ((1, R+.009), (.7, R+.012), (.0, R+.013)):
        row = []
        for u, v in c.circle(20):
            a = pi/2+v*ang*k
            row.append((xm+u*half*k, cos(a)*rr, AX+sin(a)*rr))
        rows.append(row)
    m.stack(rows, "LabelCream")
    m.star((xm, 0, AX+R+.016), .07, .012, "GoldMetal", axis='Z')
    for s in (-1, 1):
        m.ring((xm+s*.075, 0, AX), R+.013, .003, "GoldMetal", axis='X', n=28, sides=3)


def rotate(m, start, pivot, angle, axis='X'):
    """Turn the vertices added since start about pivot."""
    px, py, pz = pivot
    ca, sa = cos(angle), sin(angle)
    for i in range(start, len(m.verts)):
        x, y, z = m.verts[i]
        if axis == 'X':
            y, z = y-py, z-pz
            m.verts[i] = (x, py+y*ca-z*sa, pz+y*sa+z*ca)
        else:
            x, y = x-px, y-py
            m.verts[i] = (px+x*ca-y*sa, py+x*sa+y*ca, z)


def neck_trim(m):
    xn = X0+.14
    m.ring((xn, 0, AX), R*.4+.008, .016, "RibbonSatin", axis='X', n=20, sides=5)
    # the bow and the holly sprig sit on top of the neck facing up (built upright facing -Y, then tipped back)
    s0 = len(m.verts)
    m.bow((xn, 0, AX), .2, silk="RibbonSatin", knot="GoldMetal")
    rotate(m, s0, (xn, 0, AX), -pi/2)
    for i in range(s0, len(m.verts)):
        x, y, z = m.verts[i]
        m.verts[i] = (x, y, z+R*.4+.02)
    s1 = len(m.verts)
    m.holly((xn+.13, 0, AX), .2)
    rotate(m, s1, (xn+.13, 0, AX), -pi/2)
    for i in range(s1, len(m.verts)):
        x, y, z = m.verts[i]
        m.verts[i] = (x, y, z+R*.4+.04)


def pour(m):
    """Eggnog sheeting out of the lower lip: a thick tongue curling down to the ground, spreading into a flat fan."""
    path = [(X0+.03, AX-R*.3, .1, .03), (X0-.005, AX-R*.36, .13, .035), (X0-.04, AX-R*.5, .15, .036), (X0-.07, AX-R*.75, .17, .034),
            (X0-.09, .06, .2, .03), (X0-.12, .028, .26, .024), (X0-.18, .016, .36, .016), (X0-.28, .012, .46, .012)]
    rows = []
    for i, (x, z, w, th) in enumerate(path):
        a = path[max(0, i-1)]; b = path[min(len(path)-1, i+1)]
        dx, dz = b[0]-a[0], b[1]-a[1]
        ln = (dx*dx+dz*dz)**.5
        nx, nz = -dz/ln, dx/ln
        if nz < 0:
            nx, nz = -nx, -nz
        row = []
        for u, v in c.circle(14):
            # a lens section: flat under, domed on top, wider than thick
            vv = v if v > 0 else v*.35
            row.append((x+nx*vv*th, u*w/2, max(.004, z+nz*vv*th)))
        rows.append(row)
    m.stack(rows, "EggnogCream")
    # a fat drip hanging off the lip
    m.ball((X0-.02, -.07, AX-R*.42), (.025, .025, .04), "EggnogCream", 8, 4)


def extras(m):
    # the gold foil cap, rolled away on its side
    m.cyl((X0-.3, .5, .07), .075, .06, "GoldMetal", axis='Y', n=18, rim=.01)
    m.ring((X0-.3, .47, .07), .075, .006, "GoldMetal", axis='Y', n=18, sides=4)
    # two cinnamon sticks dropped in the spill (rolled bark quills)
    for (x, y, ang) in ((-1.0, -.42, .5), (-.95, -.3, .2)):
        s0 = len(m.verts)
        m.cyl((0, 0, .028), .026, .44, "CinnamonBark", axis='X', n=10, rim=.006)
        m.ring((.2, 0, .028), .02, .006, "CinnamonBark", axis='X', n=10, sides=4)
        m.ring((-.2, 0, .028), .02, .006, "CinnamonBark", axis='X', n=10, sides=4)
        rotate(m, s0, (0, 0, 0), ang, axis='Z')
        for i in range(s0, len(m.verts)):
            px, py, pz = m.verts[i]
            m.verts[i] = (px+x, py+y, pz)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    bottle(m)
    label(m)
    neck_trim(m)
    pour(m)
    extras(m)
    m.emit("EggnogBottle", root)
