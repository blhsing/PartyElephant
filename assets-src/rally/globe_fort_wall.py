"""Four-metre toy battlement. Half merlons meet at the end seams."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_wall"
BUDGET = 825
WIDTH = 4
CAPS = [(-1.723, .554), (0, 1.108), (1.723, .554)]


def build():
    root = c.new_root(ASSET)
    wall, marks = c.Mesh(), c.Mesh()
    wall.box((0, 0, .913), (WIDTH, .715, 1.826), "GlobeGranite", 0, .046)
    for i in range(3):
        joints = (-2, -1, 0, 1, 2) if i % 2 else (-2, -1.5, -.5, .5, 1.5, 2)
        for j, (lo, hi) in enumerate(zip(joints, joints[1:])):
            mat = ("GlobeAshlar", "GlobeLimestone", "GlobeAshlar", "GlobeSnowShade")[(i+j) % 4]
            wall.prism([(u+(lo+hi)/2, v+.465+i*.463)
                        for u, v in c.rounded(hi-lo-.028, .435, 0)], -.406, .406, mat)
    wall.box((0, 0, .145), (WIDTH, .965, .29), "GlobeSpruce", 0, .058)
    wall.box((0, 0, 1.757), (WIDTH, .875, .274), "GlobeHollyRed", 0, .038)
    g.snow_cap(wall, 0, 0, 2, WIDTH, 1, .197)
    for x, w in CAPS:
        wall.box((x, 0, 2.392), (w, .794, .855), "GlobeSpruce", 0, .046)
        wall.box((x, 0, 2.758), (w, .859, .159), "GlobeCandy", 0, .034)
        g.snow_cap(wall, x, 0, 3, w, .997, .247)
        for s in (-1, 1):
            g.star(marks, (x, s*.402, 2.359), min(w*.39, .31), "GoldMetal", 'Y', s, 5)
    wall.emit("Trim_Battlement", root)
    for s in (-1, 1):
        for i in range(10):
            g.decal(marks, (i*.4-1.8, s*.443, 1.755), [(-.175, -.093),
                    (-.011, -.093), (.175, .093), (.011, .093)], "Cream", 'Y', s)
        g.festoon(marks, [(i*.918, s*.442, 1.65-.554*(1-(i/2)**2))
                          for i in range(-2, 3)], .047, n=4)
    # A swallowtail standard on the centre merlon stays inside the tile in plan.
    marks.profile((-.285, 0, 0), [(2.96, .101), (3.14, .055), (3.91, .055)], "Brass", 8)
    marks.ball((-.285, 0, 3.914), (.086, .086, .086), "GoldMetal", 8, 2)
    g.strip(marks, [((x, y, z), (x, y, z+h)) for x, y, z, h in (
            (-.263, 0, 3.284, .519), (.301, .082, 3.209, .519),
            (.689, -.068, 3.271, .514))], "Satin")
    for s in (-1, 1):
        g.sheet(marks, [(.689, -.068, 3.528), (.689, -.068, 3.528+s*.257),
                        (1.118, .071, 3.48+s*.269)], "Satin", 'Y', s)
        start = len(marks.verts)
        g.star(marks, (0, 0, 3.509), .218, "Tinsel", 'Y', s, 5)
        marks.verts[start:] = [(x, (x+.263)*.082/.564+s*.005, z-.133*x)
                               for x, y, z in marks.verts[start:]]
    marks.emit("Trim_Sugar", root)
