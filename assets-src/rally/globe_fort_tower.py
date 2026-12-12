"""Four-way watchtower with lantern windows and a spiral peppermint spire."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_fort_tower"
BUDGET = 1700
SIDES = 16
CROWN = 5.443
STRIPES = ("Cream", "GlobeCandy")


def entrance(m):
    # The front arch bridges the projecting stone courses and the timber drum.
    for w, depth, mat in ((.711, 1.963, "GoldMetal"), (.608, 1.976, "GlobeHollyRed")):
        arch = [(-w, .035), (w, .035)]+[(w*math.cos(t*c.PI/10), 1.622+w*math.sin(t*c.PI/10))
                                        for t in range(11)]
        m.stack([[(x, y, z) for x, z in arch] for y in (-1.41, -depth)], mat, caps=False)
    for x in (-.351, -.117, .117, .351):
        g.decal(m, (x, -1.979, .985), c.rounded(.026, 1.869, 0), "Burgundy", 'Y', -1)
    for z in (.414, 1.42):
        g.decal(m, (-.376, -1.984, z), c.rounded(.436, .094, .039), "GlobeGunmetal", 'Y', -1)
    m.ball((.361, -1.978, .978), (.087, .022, .092), "GoldMetal", 8, 2)

    # A warm hexagonal porch lantern tucked beneath a brass rain hood.
    m.box((0, -1.676, 2.755), (.392, .178, .789), "GlobeGunmetal", 0, .035)
    m.profile((0, -1.775, 0), [(2.354, .071), (2.442, .241), (2.503, .199),
              (2.951, .216), (2.974, .258), (3.141, .072)],
              ["Brass", "GlobeGunmetal", "Window", "GlobeGunmetal", "Brass"], 6)
    for s in (-1, 1):
        m.profile((s*.111, -1.95, 0), [(2.462, .021), (2.985, .025)], "Brass", 5)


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
    # Keep EMIT_WINDOW addressable by the game. The runner resets materials per asset.
    glass = c.material("Window")
    shader = next(n for n in glass.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    shader.inputs['Emission Strength'].default_value = 5.5
    lights = c.Mesh()
    entrance(lights)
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
