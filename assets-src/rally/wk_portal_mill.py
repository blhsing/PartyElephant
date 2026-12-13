"""Spin turns 360 degrees about local X on the mill axle at (7.81, .18, 2.54)."""
import rally_common as c
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_portal_mill"
BUDGET = 7950
MANIFEST = {
    "size": [16, 10.697, 4],
    "attach": "Mill shortcut entrance at main u92. Road centre at grade, decorated face -Y upstream.",
    "animated": {"Spin": "Continuous local X rotation at (7.81, 0.18, 2.54), 0 to 360 degrees."},
    "notes": "14 x 7 m clear. Paddle wheel outboard on +X, axle fixed to pier.",
}


def build():
    root = c.new_root(ASSET)
    c.define("WkCreamBurlap", "F1DAAE", .84, coat=.04)
    c.define("WkFlourHessian", "D4A868", .87, coat=.03)
    k.portal(root, "WkChestnut", "WkEspresso", "WkOakPlank", "Honey", kind="mill")
    m = Mesh()
    k.blocks(m, ("WkOakPlank", "WkChestnut", "WkEspresso"), 22)
    for i in range(1, 24, 2):
        x, y, h = k.arch_point(i, -1.806, .53)
        m.cyl((x, y, h), .112, .12, "Brass", "Y", 6)
    # Oak staves, iron ties and a pitched launder over the rotating paddles.
    for y in (-1.351, -.366, .674, 1.679):
        m.box((-7.933, y, 4.879), (.121, .149, 3.313), "WkOakPlank", 0, .037)
        for z in (3.575, 6.122):
            m.cyl((-7.953, y, z), .116, .089, "CastIron", "X", 6)
    for x in (7.632, 7.954):
        m.prism([(-1.583, 4.494), (1.902, 5.51), (1.902, 5.994), (-1.583, 4.98)],
                x-.044, x+.044, "WkOakPlank", "X")
    for h, mat in ((4.56, "WkChestnut"), (4.824, "Glacier")):
        m.prism([(-1.58, h), (1.896, h+1.01), (1.896, h+1.099), (-1.58, h+.089)],
                7.584, 7.967, mat, "X")
    for i in range(7):
        y = -1.426+i*.418
        h = 5.011+i*.121
        m.ball((7.864, y, h), (.135, .347, .189+.041*k.sin(5*i)), "Powder", 8, 3)
        m.profile((7.903, y, h), [(-.582-.099*(i%3), .01), (-.119, .096)],
                  "IceGlass", 6)
    # Flour bags in the lee of the timber foot, with gathered necks and mill seals.
    for i, (y, z) in enumerate(((-1.066, .194), (-.013, .194), (1.041, .194),
                                (-.495, 1.158), (.554, 1.158), (.027, 2.126))):
        m.stack([[(-7.843+a*r*.28, y+b*r, z+h) for a, b in c.circle(8)]
                 for r, h in ((.394, 0), (.552, .257), (.472, .828), (.141, 1.002),
                              (.199, 1.177))], "WkCreamBurlap" if i%2 else "WkFlourHessian")
        m.cyl((-7.843, y, z+1.006), .142, .088, "RubySilk", n=7)
        m.glint((-7.992, y, z+.533), .209, "WkAmber", "X", 5, .033)
    k.plaque(m, (0, -1.721, 8.713), 6.981, .297, 1.969, "Brass", .49)
    k.panel(m, 0, -1.876, 8.713, 6.755, 1.791, "WkEspresso", .413)
    k.lettering(m, "MOLASSES", (0, -1.89, 9.084), 5.801, .698)
    k.lettering(m, "MILL", (0, -1.89, 8.279), 2.952, .766, "StarGold")
    for s in (-1, 1):
        k.emblem(m, "mill", (s*2.474, -1.882, 8.299), .364)
    shaft = (7.81, .18, 2.54)
    m.cyl((7.484, .18, 2.54), .157, .948, "Gunmetal", 'X', 10)
    m.cyl((7.626, .18, 2.54), .42, .073, "Brass", 'X', 12)
    m.emit("OakAndAxle", root)
    m = Mesh()
    for t in (-.092, .092):
        m.profile((t, 0, 0), [(-.034, 1.27), (-.034, 1.46), (.034, 1.46),
                               (.034, 1.27)], "WkChestnut", 24, "X", loop=True)
        m.ring((t, 0, 0), 1.465, .037, "Brass", "X", 24, 4)
    for i, (a, b) in enumerate(c.circle(12)):
        m.rod((0, a*.22, b*.22), (0, a*1.37, b*1.37), .102, "WkOakPlank", 6)
        m.prism([(a*r-b*t, b*r+a*t) for r, t in
                 ((1.32, -.064), (1.698, .052), (1.698, .176), (1.32, .083))],
                -.144, .144, "WkOakPlank" if i % 2 else "WkEspresso", "X")
        m.bead((.139, 1.36*a, 1.36*b), .051, "GoldMetal")
    m.cyl((0, 0, 0), .32, .286, "CastIron", "X", 12, rim=.04)
    m.cyl((.135, 0, 0), .243, .078, "GoldMetal", "X", 8)
    m.emit("Spin", root, pos=shaft)
