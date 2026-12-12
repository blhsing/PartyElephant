"""The Star Bakery. The left-hinged door swings out with negative Z rotation."""
import math
import rally_common as c
from rally_props_kit import Mesh, LIGHTS

ASSET = "prop_cottage"
BUDGET = 3500
FRONT = -1.96
EAVES = 2.99
RIDGE = 4.82
LEAF = 1.48
HINGE = (-LEAF/2, FRONT-.069, .026)
SLOPE = .65
WALL = "Ginger"
CRUST = "Molasses"
SCALLOPS = 6


def arch(radius, spring, bottom):
    return [(-radius, bottom), (radius, bottom)] + [
        (radius*math.cos(i*c.PI/10), spring+radius*math.sin(i*c.PI/10))
        for i in range(11)]


def walls(root):
    house = Mesh()
    for s in (-1, 1):
        house.box((s*1.745, 0, 1.49), (1.93, 3.92, 2.98), WALL, .058, .11)
    house.box((0, 1.812, 1.482), (1.788, .28, 2.964), WALL, .042)
    lintel = arch(.78, 1.72, 0)[2:] + [(-.78, EAVES), (.78, EAVES)]
    house.prism(lintel, FRONT, 1.92, WALL)
    house.smooth[-2:] = [False, False]
    house.prism([(-2.71, 2.88), (2.71, 2.88), (0, RIDGE)], FRONT+.01, 1.95, WALL)
    house.smooth[-2:] = [False, False]
    house.prism(arch(.845, 1.72, .012), -1.538, -1.476, "Midnight")
    for s in (-1, 1):
        for t in (-1, 1):
            house.profile((s*2.632, t*1.897, 0), [(i*.283, .129) for i in range(11)],
                          ["Icing", "Berry"]*5, 5)
    house.emit("Trim_Bakehouse", root)


def roof(root):
    m = Mesh()
    for top, depth, span, run, key in ((4.997, .321, 3.132, 2.31, CRUST),
                                       (5.183, .224, 3.184, 2.367, "Powder")):
        edge = top-span*SLOPE
        m.stack([[(x, y, z) for x, z in ((-span, edge-depth), (0, top-depth),
                 (span, edge-depth), (span, edge), (0, top), (-span, edge))]
                 for y in (-run, run)], key, smooth=False)
    m.emit("Trim_SugarRoof", root)

    icing = Mesh()
    lights = Mesh()
    for s in (-1, 1):
        hem = [(-2.362, 3.108), (2.362, 3.108)]
        for i in range(6*SCALLOPS, -1, -1):
            drop = .238*math.sin(c.PI*(i % 6)/6)
            hem.append((-2.362+4.724*i/(6*SCALLOPS), 2.952-drop))
        icing.prism(hem, s*3.066, s*3.203, "Icing", 'X')
        icing.smooth[-1] = False
        icing.rod((s*3.119, -2.367, 3.058), (s*3.119, 2.367, 3.058),
                  .104, "Powder", 10)
        # Piped front and back gables, with licorice cords just below.
        pipe = [(x, s*2.35, 5.041-abs(x)*SLOPE) for x in (-3.12, -1.55, 0, 1.55, 3.12)]
        icing.sweep(pipe, [(u*.151, v*.142) for u, v in c.circle(8)], "Icing")
        wire = []
        for i in range(17):
            x = (i-8)*.379
            z = 4.864-abs(x)*SLOPE-.117*math.sin(c.PI*(i % 4)/4)
            wire.append((x, s*2.384, z))
            lights.ball((x, s*2.413, z-.079), (.093, .093, .124), LIGHTS[i % 5], 6, 2)
        lights.sweep(wire, c.rounded(.042, .045, 0), "FirDark")
        for i in range(5):
            x = s*(.827+1.26*(i % 2))
            icing.ball((x, (i-2)*.882, 5.206-.65*abs(x)), (.18, .189, .188),
                       ("ClaretTin", "GoldMetal", "Bottle")[i % 3], 7, 2)
    icing.emit("Trim_Icing", root)
    lights.emit("Trim_EaveLights", root)


def entrance(root):
    m = Mesh()
    for r, y, color in ((LEAF/2, .008, CRUST), (.634, -.071, "Bottle")):
        m.prism([(x+LEAF/2, z) for x, z in arch(r, 1.69, .106 if y < 0 else 0)],
                y-.062, y+.062, color)
        m.smooth[-2:] = [False, False]
    for z in (.404, 1.491):
        m.box((.254, -.151, z), (.456, .054, .072), "Brass", 0, .018)
    m.ball((1.183, -.166, .902), (.099, .114, .101), "GoldMetal", 8, 3)
    m.ring((.74, -.188, 1.56), .339, .102, "Fir", n=16, sides=6)
    for i, (x, z) in enumerate(c.circle(12)):
        m.bead((.74+.34*x, -.277, 1.56+.34*z), .056, "GoldMetal" if i % 3 else "Berry")
    m.bow((.74, -.294, 1.286), .249)
    m.emit("Door", root, pos=HINGE)


def windows(root):
    # Preserve the EMIT_WINDOW material name for the game's lighting control.
    window = c.material("Window")
    bsdf = next(n for n in window.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bsdf.inputs["Emission Strength"].default_value = 3.85
    m = Mesh()
    for axis, span, offset in (('Y', -FRONT, 1.746), ('X', 2.71, .901)):
        for s in (-1, 1):
            for u in (-offset, offset):
                for d, w, h, depth, key in ((.027, 1.279, 1.501, .117, "Icing"),
                        (.099, 1.081, 1.287, .076, "Window"),
                        (.151, .092, 1.317, .064, "ClaretTin"),
                        (.155, 1.123, .094, .062, "ClaretTin")):
                    r = .189 if min(w, h) > .9 else 0
                    m.prism([(u+x, 1.521+z) for x, z in c.rounded(w, h, r)],
                            s*(span+d-depth/2), s*(span+d+depth/2), key, axis)
                m.prism([(u+x, .752+z) for x, z in c.rounded(1.425, .156, .053)],
                        s*(span-.023), s*(span+.253), "Powder", axis)
    for s in (-1, 1):
        m.profile((0, s*1.923, 3.515), [(s*t, r) for t, r in
                  ((0, .537), (.117, .53), (.164, .402), (.181, .362))],
                  ["Bottle", "Icing", "Window"], 16, 'Y')
        m.glint((0, s*2.134, 3.515), .352, "GoldMetal", points=5)
    m.emit("Trim_Bakery", root)


def build():
    c.define(CRUST, "70341F", rough=.76, coat=.06)
    c.define("Steam", "E4E8FF", rough=.97, alpha=.31, coat=0)
    root = c.new_root(ASSET)
    walls(root)
    roof(root)
    entrance(root)
    windows(root)
    m = Mesh()
    m.box((1.753, 1.014, 4.418), (.673, .699, 1.341), CRUST, .061)
    m.box((1.753, 1.014, 5.11), (.831, .85, .217), "Powder", .081)
    m.box((1.753, 1.014, 5.218), (.52, .524, .017), "Bark", 0, .064)
    for i, (dx, z, r) in enumerate(((0, 5.36, .181), (.084, 5.634, .215),
                                    (.323, 5.903, .237), (.627, 6.216, .267))):
        m.ball((1.753+dx, 1.014+.117*i, z), (r, r, 1.14*r), "Steam", 8, 3)
    m.emit("Trim_Chimney", root)
    gum = Mesh()
    for s in (-1, 1):
        for i, (x, y, r) in enumerate(((1.45, -2.14, .282), (2.083, -2.202, .405),
                                       (2.632, -2.155, .322), (2.924, -1.705, .336),
                                       (2.94, 1.749, .392), (2.411, 2.027, .336))):
            gum.profile((s*x, y, 0), [(0, r), (.887*r, .918*r), (1.34*r, .566*r)],
                        ("Bottle", "Enamel", "Forest")[i % 3], 8)
    gum.emit("Trim_Gumdrops", root)
