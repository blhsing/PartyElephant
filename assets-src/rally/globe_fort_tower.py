"""Four-way watchtower with lantern windows and a spiral peppermint spire."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_tower"
BUDGET = 1400
SIDES = 16
CROWN = 5.443
STRIPES = ("Cream", "GlobeCandy")


def foundation(m):
    m.profile((0, 0, 0), [(0, 1.841), (.17, 1.954), (.285, 1.954),
              (.314, 1.779), (1.5, 1.779)], ["GlobeMarine", "GlobeMarine", "Brass", "GlobeGranite"], SIDES)
    for course in range(3):
        z = .32+.382*course
        for j in range(8):
            a = c.TAU*(j+.5*(course % 2))/8
            r = 1.93-.026*course
            block = [(radius*math.cos(a+t), radius*math.sin(a+t))
                     for t, radius in ((-.382, 1.676), (-.382, r), (0, r+.026),
                                       (.382, r), (.382, 1.676))]
            m.prism(block, z, z+.355, ("GlobeAshlar", "GlobeLimestone", "GlobeAshlar")[(course+j) % 3], 'Z')


def window(m, angle):
    start = len(m.verts)
    for x, w, z, mat in ((1.743, .482, 3.69, "GoldMetal"), (1.774, .373, 3.791, "Window")):
        arch = [(-w, z), (w, z)]+[(w*math.cos(t*c.PI/8), 4.444+w*math.sin(t*c.PI/8))
                                for t in range(9)]
        m.prism(arch, x-.135, x, mat, 'X')
    for x, w, h in ((1.78, .079, 1.017), (1.783, .749, .073)):
        g.decal(m, (x, 0, 4.286), c.rounded(w, h, 0), "GlobeMarine", 'X')
    m.box((1.734, 0, 3.691), (.337, 1.134, .134), "Powder", 0, .06)
    g.polar(m, start, angle)


def build():
    root = c.new_root(ASSET)
    tower = c.Mesh()
    foundation(tower)
    first = len(tower.faces)
    tower.profile((0, 0, 0), [(1.39, 1.876), (1.535, 1.876), (1.68, 1.677),
                  (3.215, 1.677), (3.382, 1.781), (3.573, 1.781),
                  (3.62, 1.718), (4.961, 1.718), (5.204, 1.946), (CROWN, 1.946)],
                  ["Brass", "GlobeHollyRed", "GlobeSpruce", "GlobeHollyRed", "GoldMetal",
                   "Powder", "GlobeMarine", "GlobeHollyRed", "Powder"], SIDES)
    for j in range(SIDES):
        if j % 2:
            tower.colors[first+2*SIDES+j] = "Forest"
        a = c.TAU*(j+.5)/SIDES
        start = len(tower.verts)
        if j % 2:
            g.star(tower, (1.65, 0, 2.418), .276, "Tinsel", 'X')
        tower.ball((1.891, 0, 5.15), (.096, .104, .119), g.LIGHTS[j % 4], 6, 1)
        g.polar(tower, start, a)
    tower.emit("Trim_Tower", root)
    lights = c.Mesh()
    for j in range(4):
        window(lights, j*c.PI/2)
    lights.emit("Trim_Lancets", root)
    roof = c.Mesh()
    roof.stack([[(x*r, y*r, z) for x, y in c.circle(SIDES, phase)]
                for r, z, phase in ((1.84, 5.387, 0), (2, 5.538, 0), (2, 5.705, 0),
                                    (1.713, 5.91, .056), (1.083, 6.571, .34),
                                    (.26, 7.532, .682))], "GoldMetal")
    for i in range(2*SIDES, 5*SIDES):
        roof.colors[i] = STRIPES[i//2 % 2]
    roof.profile((0, 0, 0), [(7.257, .53), (7.552, .329), (7.74, .17)], "Powder", 10)
    roof.ball((0, 0, 7.724), (.278, .278, .276), "GoldMetal", 8, 3)
    roof.emit("Trim_Turret", root)
