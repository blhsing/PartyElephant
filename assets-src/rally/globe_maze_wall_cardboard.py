"""Torn kraft sandwich with exposed flutes, repair tape and shipping labels."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_maze_wall_cardboard"
BUDGET = 500
SEAM = [(.052, 0), (-.169, .742), (.088, 1.276), (-.129, 1.799),
        (.156, 2.141), (.02, 2.376)]
TEARS = [[(-2, 2.811), (-1.584, 2.497), (-1.313, 2.725), (-.901, 2.24),
          (-.664, 2.474), (-.346, 2.159)],
         [(2, 2.385), (1.653, 2.536), (1.228, 2.264), (.919, 2.69),
          (.718, 2.394), (.447, 2.698)]]
TIPS = [2.946, 2.91, 2.814, 2.97, 2.867, 2.652, 2.835, 2.476, 2.653,
        2.859, 2.992, 2.814, 3, 2.777, 2.836, 2.91, 2.664]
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


def build():
    root = c.new_root(ASSET)
    wall, tape = c.Mesh(), c.Mesh()
    for d, tear in zip((-1, 1), TEARS):
        outline = [(d*2, 0)]+tear+[(x+d*.053, z) for x, z in SEAM[::-1]]
        for s in (-1, 1):
            wall.stack([[(x, s*y, z) for x, z in outline] for y in (.185, .229)],
                       "GlobeKraft", caps=False)
            wall.smooth[-2] = True  # Concealed liner back.
    rows = []
    for i, high in enumerate(TIPS):
        x = -2+4*i/(len(TIPS)-1)
        y = .175 if i % 2 else -.175
        rows.append([(x, y+v, z) for v, z in
                     ((-.018, .014), (.018, .014), (.018, high), (-.018, high))])
    first = len(wall.colors)
    wall.stack(rows, "GlobeFluting")
    for i in range(len(rows)-1):
        wall.colors[first+4*i+2] = "Tan"
    for s in (-1, 1):
        labels(wall, s)
        for z, tilt in ((.622, -.193), (1.268, .17), (1.924, -.205)):
            torn = [(-.837, -.133), (.717, -.133), (.631, .019),
                    (.699, .138), (-.794, .138), (-.718, .026)]
            g.decal(tape, (0, s*.25, z), [(x, v+x*tilt) for x, v in torn], "GlobeGumTape", 'Y', s)
            g.decal(tape, (0, s*.253, z), [(x, v+x*tilt) for x, v in
                    c.rounded(1.302, .04, 0)], "Cream", 'Y', s)
    wall.emit("Trim_Corrugated", root)
    tape.emit("Tape", root)
