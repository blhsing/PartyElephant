"""Sled-fort ascent. Travel -Y from z=0 at +4 to z=2 at -4."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_ramp"
BUDGET = 600
HALF = 4
RISE = 2
STEPS = 7


def level(y):
    return RISE*(HALF-y)/(2*HALF)


def paint(m, shape, mat, lift=.002):
    g.sheet(m, [(x, y, level(y)+lift) for x, y in shape], mat)


def build():
    root = c.new_root(ASSET)
    ramp, tread = c.Mesh(), c.Mesh()
    ramp.stack([[(x, y, z) for y, z in ((-HALF, 0), (HALF, 0), (-HALF, RISE))]
                for x in (-1.99, 1.99)], "GlobeCherryWood", smooth=False)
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
            if i < STEPS:
                g.decal(ramp, (s*2, y, level(y)/2),
                        [(-.127, .081), (0, .168), (.127, -.081), (0, -.168)],
                        "Brass", 'X', s)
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
    for s in (-1, 1):
        g.sheet(ramp, [(s*1.994, y, level(y)-d) for y, d in
                ((-4, .038), (2.8, .038), (2.8, .274), (-4, .274))], "GlobeSpruce", 'X', s)
        depths = (.063, .122, .078, .104, .053)
        g.snow_lip(ramp, s, [(y, level(y)+.006, drop)
                             for y, drop in zip((-3.91, -2, 0, 2, 3.68), depths)], 1.926, 1.999)
        for y in (-3, -1, .12):
            g.star(ramp, (s*2, y, .25), .159, "Glow", 'X', s, 5)
        for y in (-3.42, -2.65, -1.6, -.6, .35, 1.4):
            g.decal(ramp, (s*1.997, y, level(y)-.158), c.rounded(.283, .066, .025),
                    "Lamp", 'X', s)
        for y in (-2.97, -.98, 1.01):
            g.decal(ramp, (s*1.996, y, level(y)*.39),
                    [(-.46, .014), (-.18, .042), (.316, -.02), (.09, -.013)],
                    "GlobeHeartwood", 'X', s)
    ramp.emit("Trim_Ramp", root)
    tread.emit("Trim_Treads", root)
