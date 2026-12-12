"""Three parcels. Keep PAPER tintable and the open bows inside the 1 m depth."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_maze_wall_gift"
BUDGET = 700
PACKS = [(-.904, 0, 2.192, 1.317, "Tinsel"), (-.904, 1.317, 2.192, 1.683, "Satin"),
         (1.096, 0, 1.808, 3, "GlobeMarine")]
DEPTH = 1
c.define("GlobeOrchidSatin", "E21263", rough=.33, metal=.24, coat=.61)


def bow(m, x, z, s, mat):
    for d in (-1, 1):
        # Rolled strip, returning from the back of the loop to the knot.
        g.strip(m, [((x+d*u, s*depth, z+h), (x+d*v, s*(depth-.026), z+k))
                    for u, h, v, k, depth in (
                        (.048, .046, .113, .004, .425), (.316, .336, .365, .196, .472),
                        (.582, .375, .485, .236, .486), (.675, .159, .549, .125, .493),
                        (.527, -.061, .471, .071, .481), (.242, -.072, .265, .045, .468),
                        (.042, -.037, .092, .026, .457))], mat)
        g.decal(m, (x, s*.421, z), [(d*u, v) for u, v in (
                (.012, .017), (.19, .033), (.421, -.442), (.259, -.381), (.191, -.535))],
                mat, 'Y', s)
    m.ball((x, s*.435, z), (.19, (DEPTH/2-.435)/.75, .153), "GoldMetal", 6, 2)


def build():
    root = c.new_root(ASSET)
    paper, trims = c.Mesh(), c.Mesh()
    for i, (x, z, w, h, ribbon) in enumerate(PACKS):
        middle = z+h*.5
        tie = z+h*.557
        paper.box((x, 0, middle), (w, .771, h), "Paper", .056, .079)
        trims.box((x, 0, middle), (.278, .798, h-.005), ribbon, 0, .02)
        trims.box((x, 0, tie), (w-.007, .824, .227), ribbon, 0, .035)
        for s in (-1, 1):
            bow(trims, x, tie, s, "GlobeOrchidSatin" if i == 2 else ribbon)
            for d in (-1, 1):
                levels = (.19, .82) if i == 2 else (.19 if d < 0 else .82,)
                for v in levels:
                    g.star(trims, (x+d*w*.372, s*.388, z+v*h), .117,
                           "Cream" if v < .5 else "Tinsel", 'Y', s)
                g.decal(trims, (x+d*.101, s*.401, middle),
                        c.rounded(.025, h-.092, 0), "GoldMetal", 'Y', s)
    paper.emit("Trim_Parcels", root)
    trims.emit("Trim_Ribbons", root)
