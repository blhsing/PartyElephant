"""Intact 4 x 3 m shipping carton. Tape remains independently replaceable."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_maze_wall_cardboard"
BUDGET = 625
WIDTH = 4
HEIGHT = 3
FLUTES = 22
c.define("GlobeKraft", "CD904F", rough=.93, coat=0)
c.define("GlobeFluting", "9F602E", rough=.96, coat=0)
c.define("GlobeGumTape", "EDB969", rough=.31, coat=.44)
c.define("GlobeParcelTag", "FFF4CB", rough=.88, coat=0)


def labels(m, s):
    # A skewed mailing label, printed with sorting bars and an express stripe.
    def print_on(x, z, w, h, mat, depth=.239):
        g.decal(m, (1.231+x, s*depth, 1.39+z+x*.139),
                [(u, v+u*.139) for u, v in c.rounded(w, h, 0)], mat, 'Y', s)

    print_on(0, 0, .998, .761, "GlobeParcelTag", .235)
    print_on(0, .266, .998, .123, "GlobeCandy")
    print_on(-.125, .086, .589, .053, "GlobeHeartwood")
    for i, w in enumerate((.033, .077, .024, .045, .058, .027, .084, .036)):
        print_on((i-3.5)*.101, -.168, w, .238, "Rubber")
    g.decal(m, (-1.383, s*.235, .851), c.rounded(.794, .834, .042), "GlobeHollyRed", 'Y', s)
    for x in (-1.54, -1.22):
        g.decal(m, (x, s*.239, .894), [(-.061, -.21), (.061, -.21), (.061, .058),
                (.144, .058), (0, .268), (-.144, .058), (-.061, .058)], "Cream", 'Y', s)
    g.decal(m, (-1.38, s*.24, .606), c.rounded(.61, .059, 0), "Cream", 'Y', s)

    # Fragile glass pictogram on a scarlet sticker.
    g.decal(m, (-1.321, s*.234, 2.023), c.rounded(.803, .911, .059), "GlobeCandy", 'Y', s)
    g.decal(m, (-1.321, s*.239, 2.023), [(-.225, .313), (.225, .313), (.171, .017),
            (.048, -.062), (.048, -.252), (.178, -.278), (.178, -.326), (-.178, -.326),
            (-.178, -.278), (-.048, -.252), (-.048, -.062), (-.171, .017)], "Cream", 'Y', s)
    g.decal(m, (-1.321, s*.242, 2.023), [(-.08, .319), (.01, .177), (-.06, .17),
            (.09, .026), (.021, .134), (.091, .141), (-.019, .319)], "GlobeCandy", 'Y', s)

    # A spruce export stamp in two inks, with scuffed corners.
    center = (.204, s*.233, 1.474)
    g.decal(m, center, [(.535*u, .535*v) for u, v in c.circle(14)], "GlobeHeartwood", 'Y', s)
    g.decal(m, (.204, s*.236, 1.474), [(.47*u, .47*v) for u, v in c.circle(14)],
            "GlobeKraft", 'Y', s)
    g.decal(m, (.204, s*.238, 1.474), [(0, .384), (.218, .069), (.119, .069),
            (.335, -.23), (.054, -.23), (.054, -.35), (-.054, -.35), (-.054, -.23),
            (-.335, -.23), (-.119, .069), (-.218, .069)], "Fir", 'Y', s)
    for x, z, w in ((1.551, .581, .385), (1.41, .534, .256),
                    (-1.68, 2.748, .346), (.834, 2.099, .255)):
        g.grain(m, (x, s*.232, z), w, "GlobeFluting", 'Y', s, .023)


def build():
    root = c.new_root(ASSET)
    wall, tape = c.Mesh(), c.Mesh()
    # Flat liners and end returns enclose the flute channel. All folds end level.
    wall.stack([[(u, v, z) for u, v in c.rounded(WIDTH-.018, .399, 0)]
                for z in (0, HEIGHT-.176)], "GlobeFluting", smooth=False)
    for s in (-1, 1):
        wall.stack([[(x, s*y, z+(HEIGHT-.003)/2) for x, z in c.rounded(WIDTH-.006, HEIGHT-.003, 0)]
                    for y in (.192, .229)], "GlobeKraft", smooth=False)
        wall.prism([(s*x, z) for x, z in ((1.96, 2.802), (2, 2.802), (2, HEIGHT-.001),
                    (1.96, HEIGHT-.001))], -.192, .192, "GlobeKraft")
    rows = []
    for i in range(FLUTES+1):
        x = (WIDTH-.05)*(i/FLUTES-.5)
        y = .184 if i % 2 else -.184
        rows.append([(x, y+v, z) for v, z in
                     ((-.012, 2.812), (.012, 2.812), (.012, HEIGHT-.004), (-.012, HEIGHT-.004))])
    first = len(wall.colors)
    wall.stack(rows, "GlobeFluting")
    for i in range(FLUTES):
        wall.colors[first+4*i+2] = "Tan"
    for s in (-1, 1):
        labels(wall, s)
        for x in (-.701, .867):
            # Narrow tape wraps from the front over the corrugations to the back.
            g.decal(tape, (x, s*.244, 2.649), [(-.133, .351), (.133, .351),
                    (.133, -.316), (.034, -.296), (-.041, -.351), (-.133, -.326)],
                    "GlobeGumTape", 'Y', s)
        g.decal(tape, (0, s*.246, .245), c.rounded(WIDTH, .241, 0), "GlobeGumTape", 'Y', s)
        g.decal(tape, (s*2, 0, .245), c.rounded(.492, .241, 0), "GlobeGumTape", 'X', s)
        for z in (.158, .332):
            g.decal(tape, (0, s*.253, z), c.rounded(WIDTH, .017, 0), "Tan", 'Y', s)
    for x in (-.701, .867):
        g.decal(tape, (x, 0, HEIGHT), c.rounded(.266, .488, 0), "GlobeGumTape")
    wall.emit("Trim_Corrugated", root)
    tape.emit("Tape", root)
