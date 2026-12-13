"""Static split-log jump. Travel -Y from the toe at (+5 Y, 0 Z) to (-5 Y, 3 Z)."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_log_ramp"
BUDGET = 9900
TEX_RES = 1024
MANIFEST = {
    "size": [13.84, 3.257, 10],
    "attach": "Road centre at base elevation. Toe Y=+5, lip Y=-5, travel -Y.",
    "animated": {},
    "notes": "12 m riding width. Drive plane Z = 1.5 - 0.3*Y. Outboard lanterns extend past the deck.",
}


def surface(y):
    return 1.5-.3*y


def split_logs(m):
    # Each barked half-round has a broad adzed face with a 28 mm crown.
    for i in range(20):
        y = -4.75+i*.5
        section = [(-.25, -.025), (-.193, -.004), (0, 0), (.193, -.004),
                   (.25, -.028), (.222, -.16), (.131, -.27), (0, -.311),
                   (-.131, -.27), (-.222, -.16)]
        def point(a, h, f=1):
            v = y+a*f
            z = surface(v)+h*f-.139*(1-f)
            if i == 19:
                z = surface(v)*(1+h*f/.37-.38*(1-f))
            elif i == 18:
                z = surface(v)+(h*f-.139*(1-f))*.47
            if i == 0 and a == -.25 and f == 1:
                z = 3
            return v, z
        # The final wedge has a single edge on the ground.
        outline = [point(a, h) for a, h in section]
        wood = ("HoneyPlank", "FirPlank", "WornPlank", "FirPlank", "SpicedOak")[i%5]
        first = len(m.colors)
        m.stack([[(s*6, v, z) for v, z in outline] for s in (-1, 1)],
                "SplitBark", caps=False)
        # Narrow bark arrises separate adzed tops without ridges in the lane.
        m.colors[first+1:first+3] = [wood]*2
        # A pair of inset, brass-edged red flights point at the takeoff.
        # Follow the two planes of each log independently to retain the seams.
        if i in (3, 4, 8, 9, 13, 14):
            for side in (-1, 1):
                cx = side*4.278
                for sign in (-1, 1):
                    for mat, width, lift in (("Brass", .146, .005), ("CranberryWood", .104, .008)):
                        stripe = []
                        for a in (-.193, 0, .193):
                            v, z = point(a, -.004 if a else 0)
                            stripe.append([(cx+sign*(.313+.43*(i%5-3)+.86*a)+k*width, v, z+lift)
                                           for k in (-1, 1)])
                        d.strip(m, stripe, mat)
        for s in (-1, 1):
            for j, f in enumerate((.834, .534, .351) if i<17 else (.812,)):
                ring = [(s*(6.006+.005*j), *point(a, h, f)) for a, h in section]
                d.patch(m, ring if s < 0 else ring[::-1],
                        ("HeartWood", "SpicedOak", "FirPlank")[j], False)
    for s in (-1, 1):
        # Straps wrap under the sill, with brass carriage bolts through the crown.
        for y, depth in ((-4.66, .276), (-2.25, .218), (.25, .204), (2.25, .197)):
            x = s*5.79
            z = surface(y)
            h = min(.64, z-.12)
            m.stack([[(x+s*u, t, surface(t)+v) for u, v in
                      ((-.18, .019), (.29, .019), (.29, -h), (-.18, -h))]
                     for t in (y-depth/2, y+depth/2)], "SledIron", smooth=False)
            m.cyl((x+s*.296, y, z-.17), .082, .052, "Brass", "X", 6)
            m.bead((x, y, z+.02), .076, "Brass", depth=.034)
        for y in (-3.51, -1.19, 1.33, 3.26):
            for j in range(3):
                t = y+.097*(j-1)
                # Close the lashing around the paired stringer and the deck.
                z = surface(t)
                h = min(.638, z-.11)
                path = [(s*x, t, z+v) for x, v in
                        ((5.51, .024), (6, .024), (6.103, -.059),
                         (6.107, -h+.098), (6, -h), (5.51, -h),
                         (5.43, -h+.08), (5.43, -.061))]
                d.tube(m, path, .052, "HempLinen", 6, True)


def frame(m):
    for x in (-5.76, -2.88, 0, 2.88, 5.76):
        m.rod((x, -4.79, 2.51), (x, 3.39, .164), .243, "SplitBark", 10, .155)
        for y in (-4.46, -1.68, .94):
            h = surface(y)-.462
            m.cyl((x, y, h/2), .223, h, "SplitBark", n=9)
            for z in (.116, h-.12):
                m.cyl((x, y, z), .241, .147, "SledIron", n=9)
        for y in (-4.46, -1.68):
            m.rod((x, y, surface(y)-.6), (x, y+2.71, .18), .156, "SpicedOak", 7)
    # Buried wedge at the shallow end supports the last three half logs.
    m.prism([(3.16, 0), (3.16, .251), (3.98, .127), (4.91, 0)],
            -5.96, 5.96, "PitchTimber", "X")
    m.smooth[-2:] = [False, False]
    for z in (.23, 2.17):
        m.cyl((0, -4.54, z), .215, 12.18, "SplitBark", "X", 10)
    for j in range(4):
        x = (j-2)*2.88
        m.rod((x, -4.714, .242), (x+2.88, -4.714, 2.18), .148, "SpicedOak", 8)
        m.rod((x, -4.295, 2.18), (x+2.88, -4.295, .242), .148, "SpicedOak", 8)
    for i in range(-2, 3):
        for z in (.23, 2.17):
            m.cyl((i*2.88, -4.817, z), .117, .24, "Brass", "Y", 6)


def trim(m, s):
    x, y = 6.49*s, -1.68
    m.box((5.927*s, y, 1.225), (1.66, .422, .28), "SpicedOak", 0)
    m.rod((s*5.767, y, .286), (x, y, 1.205), .137, "PitchTimber")
    m.cyl((x, y, 1.77), .143, .914, "CranberryWood", n=8)
    for z in (1.409, 2.121):
        m.cyl((x, y, z), .19, .12, "Brass", n=8)
    k.lantern(m, (x, y, 2.174), .814)
    for angle in (0, pi):
        d.bow(m, (x, y-.172*cos(angle), 1.95), .43, angle=angle)
    k.puff(m, (x, y, 1.386), (.348, .279, .168), s, 9)
    for t in (-4.66, -2.25, .25, 2.25):
        m.rod((s*6, t, surface(t)-.14), (s*6.184, t, surface(t)-.14),
              .062, "GoldMetal", 6)
    for a, b in ((-4.66, -2.25), (-2.25, .25), (.25, 2.25)):
        k.festoon(m, (s*6.153, a, surface(a)-.14), (s*6.153, b, surface(b)-.14),
                  .306, 6, .091)
    # Let the wind build separate loads between the straps so the rope
    # and bolt heads stay readable from above.
    for i, y in enumerate((-4.105, -2.86, -1.705, -.46, .789, 1.81, 2.763, 3.87)):
        k.puff(m, (5.957*s, y, surface(y)+.016),
               (.282+.077*sin(i*4+s), .452+.071*cos(i), .193+.054*cos(i*2+s)), i+s, 10, grade=-.3)


def build():
    c.define("HempLinen", "F5C682", .84, coat=.03)
    root = c.new_root(ASSET)
    m = k.Mesh()
    split_logs(m)
    m.emit("AdzedLogsAndBindings", root)
    m = k.Mesh()
    frame(m)
    for s in (-1, 1):
        trim(m, s)
    m.emit("BracedSillsAndLanterns", root)
