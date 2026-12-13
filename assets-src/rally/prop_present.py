"""A tall tartan parcel with a double bow and gilded, recolourable PAPER hems."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_gifts as g

ASSET = "prop_present"
BUDGET = 2990
MANIFEST = {
    "size": [3.171, 4.897, 3.357],
    "attach": "Static present centred at ground level. Tag faces -Y.",
    "animated": {},
    "notes": "Printed tartan with PAPER accent bands and a four-loop satin bow.",
}


def drape(m, sign):
    """An asymmetric ribbon cascade rolls outward and turns up at its cut edge."""
    rows = []
    path = (
            (.01, -.12, 4.05, .12, 0, .021), (.34, -.48, 3.958, .16, .048, -.038),
            (.62, -.925, 4.026, .216, .054, .061), (.81, -1.28, 3.913, .232, .06, .021),
            (.96, -1.521, 3.896, .236, .041, -.022), (1.04, -1.62, 3.778, .224, .012, -.083),
            (1.103, -1.611, 3.546, .20, -.044, -.094),
            (1.091, -1.577, 3.284, .21, -.062, -.051),
            (1.034, -1.573, 3.053, .218, -.04, .019),
            (.948, -1.67, 2.934, .231, .018, .09),
            (.91, -1.692, 2.965, .238, .035, .127))
    for x, y, z, width, dy, dz in g.curve(path, 16):
        drop = .245*max(0, 3.76-z) if sign > 0 else 0
        rows.append([(sign*(x+u*width), y+dy*u-t, z+dz*u+t-drop)
                     for u, t in ((-1, 0), (1, 0), (1, .029), (-1, .029))])
    m.stack(rows, "SatinRuby")
    for j in (2, 3):
        d.tube(m, [row[j] for row in rows], .012, "Tinsel", 3)


def jingle_bells(m):
    """Two tiny slotted sleigh bells on a loop below the holly."""
    for s in (-1, 1):
        x, y, z = s*.142, -.574, 4.077+.040*s
        d.tube(m, [(s*.024, -.354, 4.251), (s*.107, -.514, 4.221),
                   (x, y, z+.105)], .017, "FabricTwine", 5)
        m.profile((x, y, z), [(-.117, .04), (-.083, .096), (-.013, .121),
                               (.004, .133), (.02, .119), (.086, .089), (.117, .039)],
                  "GoldMetal", 10)
        # The blackened sound slit follows the lower hemisphere.
        d.strip(m, [[(x+u, y+r, z+h) for u in (-.009, .009)]
                    for r, h in ((-.122, -.024), (-.100, -.083), (-.043, -.118))], "GiftInk")
        d.patch(m, [(x+.026*u, y-.124, z-.038+.026*v) for u, v in c.circle(8)], "GiftInk")


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    g.parcel(m, (3.10, 3.10, 3.86), "WrapPlaidGreen", "SatinRuby", fine=True, width=.514)
    for level, span in ((.14, 2.903), (3.705, 3.111)):
        g.hem(m, span, span, level, .092, "Paper", .115)
        for dz in (-.017, .092):
            g.hem(m, span+.004, span+.004, level+dz, .017, "GoldMetal", .116)
    for j in range(4):
        start = len(m.verts)
        for s in (-1, 1):
            # Stagger foil stars between the folds of the tartan.
            for u, z, r in ((1.045, .685, .127), (.701, 2.022+.34*s, .163)):
                m.glint((s*u, -1.45, z), r, "GoldMetal", points=5, height=.17)
        d.turned(m, start, (0, 0, 0), j*c.PI/2)
    m.emit("Trim_Wrapping", root)
    m = Mesh()
    # Smaller oblique under-bow and a wide, forward-facing upper pair.
    g.bow(m, (0, 0, 3.914), 1.026, "SatinRuby", 1.18, tails=False, knot=False)
    start = len(m.verts)
    g.bow(m, (0, -.042, 3.934), 1.267, "SatinRuby", -.123, fine=True, tails=False)
    # Pull the upper loops upright, leaving a deep opening above the return.
    m.verts[start:] = [(x, y, 3.934+1.268*(z-3.934)) for x, y, z in m.verts[start:]]
    for sign in (-1, 1):
        drape(m, sign)
    # Back the knot with a short evergreen pick. Two sprigs fan out behind
    # the upper loops so the parcel has a dressed side facing either lane.
    back = len(m.verts)
    for side in (-1, 1):
        d.sprig(m, (side*.074, -.281, 4.143), .553, .34 if side > 0 else c.PI-.34)
    for x, z in ((-.075, 4.224), (.078, 4.253), (.009, 4.348)):
        m.ball((x, -.422, z), (.087,)*3, "RubyGlass", 7, 3)
    d.turned(m, back, (0, 0, 0), c.PI)
    m.holly((0, -.419, 4.169), .42)
    jingle_bells(m)
    m.emit("Trim_Bow", root)
    m = Mesh()
    g.tag(m, (.476, -1.625, 3.555), .873,
          [(0, -.29, 4.146), (.38, -1.487, 3.953), (.429, -1.603, 3.874)],
          -.273, ornate=True)
    m.emit("Trim_GiftTag", root)
    m = Mesh()
    # Thin, continuous veils on the windward rim and two long side rolls.
    for side in (-1, 1):
        g.drift(m, (side*.82, 1.543, 3.86), 1.374, .646, .179, .56*side, steps=10)
        g.drift(m, (side*1.545, .09, 3.86), 2.89, .455, .154, 2*side,
                -side*c.PI/2, 13)
    m.emit("FreshPowder", root)
