"""Sled-fort ascent. Travel -Y from z=0 at +4 to z=2 at -4."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_ramp"
BUDGET = 750
HALF = 4
RISE = 2
STEPS = 7


def level(y):
    return RISE*(HALF-y)/(2*HALF)


def paint(m, shape, mat, lift=.002):
    g.sheet(m, [(x, y, level(y)+lift) for x, y in shape], mat)


def trestle(m, s):
    # Two open bays. The crossed timbers sit in separate planes behind the posts.
    for y in (-3.82, -1.69, .39):
        h = level(y)-.172
        m.prism([(y+u, h/2+v) for u, v in c.rounded(.298, h, 0)],
                s*1.339, s*1.927, "GlobeSpruce", 'X')
        for z in (.28, h-.101):
            g.decal(m, (s*(1.997 if y > 0 else 1.933), y, z), [(a*.083, b*.083) for a, b in c.circle(4)],
                    "GoldMetal", 'X', s)
    for a, b in ((-3.81, -1.69), (-1.69, .391)):
        g.brace(m, (a, .114), (b, level(b)-.228), .177, s*1.641, s*1.798, "GlobeMaple")
        g.brace(m, (a, level(a)-.228), (b, .114), .17, s*1.488, s*1.633, "GlobeCherryWood")
    # Flush planks close the solid toe where the truss runs out of headroom.
    boards = [(.467, .98), (1.52, 2.037), (2.579, 3.071)]
    for a, b in boards:
        g.sheet(m, [(s*1.995, y, z) for y, z in
                 ((a, 0), (b, 0), (b, level(b)-.211), (a, level(a)-.211))],
                "GlobeMaple", 'X', s)
    # Dusting of powder over the feet and the lower ends of the planks.
    g.decal(m, (s*1.998, 0, 0), [(-4, 0), (2.226, 0), (.484, .182), (-.115, .093),
            (-1.528, .173), (-2.91, .079), (-3.78, .215), (-4, .166)],
            "Powder", 'X', s)
    # Striped fascia and the dark cord follow the slope.
    for y, v, h, mat in ((3.09, .034, .203, "GlobeCandy"), (2.93, .14, .181, "FirDark")):
        g.sheet(m, [(s*(1.991 if mat == "GlobeCandy" else 1.994), u, level(u)-d)
                    for u, d in ((-4, v), (y, v), (y, h), (-4, h))], mat, 'X', s)
    for i in range(8):
        y = -3.59+i*.874
        g.sheet(m, [(s*1.993, y+u, level(y+u)-v) for u, v in
                 ((-.054, .036), (.219, .036), (.068, .202), (-.204, .202))], "Cream", 'X', s)
        g.decal(m, (s*2, y, level(y)-.197), [(a*.105, b*.105) for a, b in c.circle(4)],
                g.LIGHTS[i % 4], 'X', s)
    # Retain the snow line at both landing edges.
    depths = (.063, .122, .078, .104, .053)
    g.snow_lip(m, s, [(y, level(y)+.006, drop)
                      for y, drop in zip((-3.91, -2, 0, 2, 3.68), depths)],
               1.926, 1.999)


def build():
    root = c.new_root(ASSET)
    ramp, tread = c.Mesh(), c.Mesh()
    # Identical upper plane and landings. Keep the low approach solid.
    ramp.stack([[(x, y, z) for y, z in ((-HALF, RISE-.212), (.46, level(.46)-.212),
                 (.46, 0), (HALF, 0), (-HALF, RISE))]
                for x in (-1.99, 1.99)], "GlobeCherryWood", smooth=False)
    for i in range(3):
        z = .302+.594*i
        ramp.prism([(u, z+v) for u, v in c.rounded(3.307, .569, 0)],
                   -3.891, -3.732, "GlobeMaple" if i % 2 else "GlobeCherryWood")
        g.grain(ramp, (0, -3.896, z), 2.69, "GlobeHeartwood", 'Y', -1)
    for s in (-1, 1):
        trestle(ramp, s)
        g.brace(ramp, (s*1.56, .117), (-s*1.56, 1.694), .157,
                -3.988 if s == 1 else -3.94, -3.904, "GlobeSpruce", 'Y')
    pitch = HALF*2/(STEPS+1)
    for i in range(STEPS+1):
        y = -HALF+(i+.5)*pitch
        for s in (-1, 1):
            # Candy edge blocks and saw-cut boards sit flush with the incline.
            paint(tread, [(s*x, y+u*(pitch-.021)) for x, u in
                  ((1.655, -.5), (1.971, -.5), (1.971, .5), (1.655, .5))],
                  "Powder" if i % 2 else "GlobeCandy")
            paint(tread, [(s*x, y+v) for x, v in ((.07, .18), (.69, .229),
                  (1.53, .176), (.8, .17))], "GlobeHeartwood", .006)
        if i % 2:
            paint(tread, [(x, y+v) for x, v in c.rounded(3.30, pitch-.03, 0)], "GlobeMaple")
    for j in range(1, STEPS+1):
        y = HALF-pitch*j
        tread.stack([[(x, y+u, level(y+u)+v)
                      for u, v in c.rounded(.138, .034, .011)]
                     for x in (-1.663, 1.663)], "Brass")
    for y in (-1.5, .5, 2.5):
        paint(tread, [(x, y+v) for x, v in ((-1.05, .158), (0, -.391), (1.05, .158),
              (1.05, .376), (0, -.125), (-1.05, .376))], "Lamp", .009)
    ramp.emit("Trim_Ramp", root)
    tread.emit("Trim_Treads", root)
