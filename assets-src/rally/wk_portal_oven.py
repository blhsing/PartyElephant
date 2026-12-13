"""14 x 7 m clear. Hinged iron door fixed open on +X, baking shelves and a glowing vent."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_portal_oven"
BUDGET = 8540
MANIFEST = {
    "size": [16, 13.5, 4],
    "attach": "Chute entrance at main u106. Road centre at grade, decorated face -Y upstream.",
    "animated": {},
    "notes": "14 x 7 m clear. Hinged iron door fixed open on +X, baking shelves and a glowing vent.",
}


def door(m):
    """Iron leaf parked open against the +X cheek, pinned to the front jamb."""
    # Construct in the door's face plane, then turn about the vertical hinge.
    start = len(m.verts)
    for y, r, material in ((0, 1.718, "WkHearthIron"), (-.061, 1.516, "Brass"),
                           (-.097, 1.394, "WkStoveIron")):
        poly = [(-r, 1.963-r), (r, 1.963-r)]
        poly.extend((r*k.cos(i*c.PI/12), 5.36+r*k.sin(i*c.PI/12)) for i in range(13))
        m.stack([[(u, t, z) for u, z in poly] for t in (y, .112)], material, caps=False)
    # Shrunk-on hoops and a vaulted rebate catch light on the open door.
    for r, y, mat in ((1.602, -.029, "Steel"), (1.341, -.124, "WkEmber")):
        outline = [(r, y, .619)]
        outline.extend((r*k.cos(i*c.PI/14), y, 5.36+r*k.sin(i*c.PI/14))
                       for i in range(15))
        outline.append((-r, y, .619))
        d.tube(m, outline, .067 if r > 1.5 else .044, mat, 5)
    for i in range(7):
        u, v = k.cos(i*c.PI/6), k.sin(i*c.PI/6)
        m.bead((1.588*u, -.089, 5.36+1.588*v), .099, "GoldMetal")
    for z in (2.006, 4.841):
        k.plaque(m, (0, -.101, z), 2.391, .078, .269, "WkHearthIron")
    k.emblem(m, "oven", (0, -.148, 5.856), .563)
    for z in (1.338, 4.975):
        m.box((-.494, -.119, z), (2.557, .087, .301), "GoldMetal", .033)
        m.cyl((-1.721, -.06, z), .144, 1.177, "Brass", n=8, rim=.032)
        for i in range(4):
            m.bead((-.982+.464*i, -.171, z), .081, "Gunmetal")
    for x in (-1.607, 1.607):
        for j in range(7):
            m.bead((x, -.052, .846+j*.672), .075, "GoldMetal")
    m.cyl((0, -.116, 3.42), .961, .108, "Gunmetal", "Y", 16)
    m.cyl((0, -.182, 3.42), .783, .057, "WkEmber", "Y", 16)
    m.ring((0, -.182, 3.42), .841, .067, "GoldMetal", n=16, sides=5)
    for j in range(-2, 3):
        m.cyl((j*.274, -.221, 3.42), .052, 1.61-.191*abs(j),
              "CastIron", n=6)
    d.tube(m, [(1.183, -.115, 2.344), (1.183, -.243, 2.528),
               (1.183, -.243, 4.103), (1.183, -.115, 4.291)], .074, "Brass", 6)
    d.turned(m, start, (7.67, .017, 0), c.PI/2)


def mitts(m):
    for i in range(-4, 5):
        x = 1.222*i
        z = 8.006+.034*x*x
        mat = "RubySilk" if i%2 else "WkGreenWool"
        m.prism([(x+a, z+b) for a, b in ((-.231, 0), (.231, 0), (.212, -.218),
                 (.371, -.356), (.332, -.478), (.213, -.461), (.148, -.656),
                 (-.062, -.722), (-.238, -.578), (-.273, -.346))], -1.919, -1.84, mat)
        k.plaque(m, (x, -1.882, z), .588, .193, .196, "Icing", .065)
        m.glint((x, -1.928, z-.351), .152, "Gold", points=5)
    d.tube(m, [(i*1.222, -1.841, 8.049+.034*(i*1.222)**2) for i in range(-4, 5)],
           .052, "Brass", 5)


def build():
    root = c.new_root(ASSET)
    c.define("WkCoal", "FF5605", .53, glow=1.89)
    c.define("WkHearthIron", "925335", .67, metal=.71, coat=.19)
    c.define("WkStoveIron", "535463", .42, metal=.55, coat=.21)
    c.define("WkVentPuff", "C2BCC5", .95, coat=0)
    k.portal(root, "WkChocolateCookie", "WkHearthIron", "Gunmetal", "WkCoal", kind="oven")
    m = Mesh()
    k.blocks(m, ("WkVanillaCookie", "WkCookie", "WkToastedCookie"), 23,
             inner=.133, outer=.896, y=-1.898)
    k.arch_band(m, -1.951, -1.831, .117, .193, "Icing")
    for i in range(1, 24):
        x, _, z = k.arch_point(i, -1.94, .533)
        m.bead((x, -1.928, z), .081, "Brass")
    for s in (-1, 1):
        for i in range(9):
            # A recessed, glowing firebox. Leave the front shelf and road clear.
            y = -1.286+.348*i
            m.ball((s*7.201, y, .934+.056*(i%3)), (.191, .229, .191),
                   "Flame" if i%2 else "WkCoal", 6, 2)
        for j in range(3):
            z = 1.757+1.172*j
            m.box((s*7.192, .054, z), (.378, 2.911, .197), "Steel", 0, .027)
            m.box((s*7.19, .054, z+.133), (.361, 2.834, .096), "Gunmetal", 0, .021)
            for i in range(5):
                m.ball((s*7.171, -.971+.509*i, z+.229), (.157, .225, .121),
                       "WkToastedCookie" if j%2 else "Gold", 6, 2)
        for i in range(8):
            m.box((s*7.905, -1.571, 1.023+i*.697), (.181, .364, .644),
                  "Ginger" if i%2 else "WkCookie", 0, .064)
    # Enamel vent hood with a rolled, snow-covered cap over the flue.
    m.profile((0, .201, 9.619), [(0, 1.106), (.502, .838), (.642, .63),
              (1.34, .63), (1.476, .797)], "Gunmetal", 16)
    for h in (10.266, 10.828):
        m.cyl((0, .201, h), .71, .127, "Brass", n=14, rim=.029)
    m.cyl((0, .201, 11.173), .638, .355, "WkCoal", n=12)
    for a, b in c.circle(8):
        m.rod((a*.714, .201+b*.714, 10.979), (a*.714, .201+b*.714, 11.383), .063, "CastIron", 5)
    m.cyl((0, .201, 11.389), .996, .193, "Gunmetal", n=16, rim=.042)
    k.powder(m, (0, .201, 11.594), (2.067, 2.108, .586), 4.64)
    # Smoke curls out beneath the cowl, lifting away from the snow.
    for x, y, z, r in ((.71, .059, 11.235, .267),
                                     (1.112, .086, 11.51, .361),
                                     (1.32, .116, 11.953, .456),
                                     (1.593, .141, 12.437, .574),
                                     (2.243, .143, 12.829, .671)):
        m.ball((x, y, z), (r*1.14, r, r), "WkVentPuff", 8, 3)
    mitts(m)
    m.emit("KilnAndBakingShelves", root)
    m = Mesh()
    door(m)
    m.emit("OpenIronDoor", root)
