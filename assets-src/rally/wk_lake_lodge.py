"""Bell chalet. Clapper pivots at (0, -3.01, 11.83) about local Y, +/-24 degrees."""
from math import pi, sin
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_lake_lodge"
BUDGET = 11650
TEX_RES = 1024
MANIFEST = {
    "size": [17, 14, 12],
    "attach": "chalet (408.956, 9, -268), heading -1.571. Porch faces -Y.",
    "animated": {"Clapper": "Swing about local Y, +/-24 degrees from vertical at (0, -3.01, 11.83)."},
    "notes": "Outer lake shore. Silver gable bells and a brass tower bell.",
}


def wall(m, p, angle, width, windows, gable=False):
    start = len(m.verts)
    for j in range(12):
        k.panel(m, 0, -.011, .72+.42*j, width, .394,
                "WkOakPlank" if j % 4 == 2 else "WkChestnut")
    for x in windows:
        k.plaque(m, (x, -.084, 2.55), 1.91, .21, 2.73, "Bark")
        k.panel(m, x, -.197, 2.58, 1.61, 2.37, "WkLamplight", .08)
        k.panel(m, x, -.211, 2.55, .093, 2.45, "Cream")
        for s in (-1, 1):
            k.panel(m, x, -.218, 2.55+s*.402, 1.68, .082, "Cream")
            sx = x+s*1.225
            m.box((sx, -.106, 2.56), (.465, .196, 2.5), "WkFirShutter", 0, .046)
            for t in (-1, 1):
                k.panel(m, sx, -.214, 2.56+t*.89, .448, .105, "Brass")
            m.glint((sx, -.224, 2.56), .192, "StarGold")
        m.box((x, -.192, 1.198), (2.21, .46, .19), "Bark", 0, .044)
        k.powder(m, (x, -.327, 1.321), (2.308, .516, .368), x, steps=1)
    if gable:
        m.box((0, -.066, 5.52), (15, .235, .285), "WkEspresso", 0)
        for i in range(-4, 5):
            x = i*1.568
            h = 3.69-abs(x)*.492
            m.box((x, -.062, 5.55+h/2), (.182, .16, h), "Bark", 0, .036)
        for s in (-1, 1):
            x = s*3.2
            m.cyl((x, -.178, 6.615), .89, .177, "WkFirShutter", "Y", 16)
            m.cyl((x, -.288, 6.615), .741, .103, "WkLamplight", "Y", 16)
            k.panel(m, x, -.352, 6.615, .08, 1.54, "Bark")
            k.panel(m, x, -.357, 6.615, 1.54, .08, "Bark")
        # Silver bells hang under the apex on both gables.
        m.profile((0, -.386, 7.4), [(0, .52), (.078, .554), (.22, .394),
                  (.73, .291), (.804, .13)], "Silver", 12)
        m.bead((0, -.386, 7.31), .154, "GoldMetal")
        d.bow(m, (0, -.5, 8.23), .444)
    d.turned(m, start, p, angle)


def belfry(root):
    m = Mesh()
    centre = (0, -3.01, 0)
    m.box((0, -3.01, 9.23), (3.08, 2.9, 1.3), "WkChestnut", .062)
    m.box((0, -3.01, 9.83), (3.78, 3.28, .32), "Bark", .082)
    # Leave an open well above the deck for the full clapper swing.
    for s in (-1, 1):
        k.powder(m, (0, -3.01+s*1.427, 10.045), (3.891, .602, .492), s, steps=1)
        k.powder(m, (s*1.654, -3.01, 10.036), (.627, 2.904, .426), s+2, steps=1)
    for x in (-1.484, 1.484):
        for y in (-4.26, -1.76):
            m.box((x, y, 11.183), (.255, .27, 2.46), "WkFirShutter", 0, .05)
            for h in (10.25, 12.046):
                m.box((x, y, h), (.338, .351, .167), "Brass", 0, .028)
    m.box((0, -3.01, 12.29), (3.77, 3.27, .307), "WkEspresso", .074)
    m.stack([[(u*w, -3.01+v*w*.88, z+.074*w*sin(2.23*i))
              for i, (u, v) in enumerate(c.rounded(2, 2, .37, 3))]
             for w, z in ((1.793, 12.321), (2.008, 12.267), (2.139, 12.394),
                          (2.096, 12.68), (1.829, 12.841), (1.052, 13.178),
                          (.616, 13.453), (.286, 13.588))], "Powder")
    d.star(m, (0, -3.01, 13.602), .398, angle=0)
    m.cyl((0, -3.01, 12.026), .173, .55, "CastIron", n=10)
    # Turn the mouth back on itself to leave a real hollow under the skirt.
    bell = [(10.48, 1.065), (10.48, 1.232), (10.59, 1.251),
            (10.72, 1.093), (10.92, .948), (11.56, .812), (11.81, .61),
            (11.922, .263), (11.74, .192), (11.61, .55), (10.89, .839)]
    m.profile(centre, bell, "Brass", 24, loop=True)
    for h, r in ((10.623, 1.207), (10.89, .975), (11.548, .821)):
        m.ring((0, -3.01, h), r, .047, "GoldMetal", "Z", 20, 5)
    m.glint((0, -3.941, 11.21), .32, "StarGold", points=5)
    k.swag(m, (0, -4.663, 12.373), 3.36, .306, .111, 10)
    m.emit("Belfry", root)
    pendulum = Mesh()
    pendulum.cyl((0, 0, -.687), .082, 1.419, "CastIron", n=8)
    pendulum.ball((0, 0, -1.433), (.263, .263, .283), "GoldMetal", 12, 5)
    pendulum.emit("Clapper", root, pos=(0, -3.01, 11.83))


def porch(m):
    m.box((0, -4.496, .255), (12.88, 2.209, .51), "WkChestnut", .075)
    m.box((0, -5.594, .13), (3.351, .812, .26), "SlateRock", .056)
    m.box((0, -3.563, 2.218), (2.61, .24, 3.51), "WkFirShutter", .066)
    for i in range(7):
        k.panel(m, (i-3)*.34, -3.698, 2.211, .307, 3.25, "Bottle")
    for z in (.924, 3.463):
        k.panel(m, -.739, -3.713, z, .968, .131, "CastIron")
    m.ball((.92, -3.804, 1.922), (.129,)*3, "GoldMetal", 8, 3)
    d.wreath(m, (0, -3.823, 2.691), .837, 14)
    for x in (-6, -2, 2, 6):
        m.box((x, -5.133, 2.442), (.311, .347, 4), "Bark", 0, .045)
        for z in (.82, 4):
            m.box((x, -5.133, z), (.43, .46, .187), "Brass", 0, .053)
        if abs(x) == 2:
            m.box((x, -5.37, 2.295), (.57, .75, .16), "WkChestnut", .04)
            d.lantern(m, (x, -5.568, 2.374), .87, "WkLantern")
    for x in (-4, 0, 4):
        k.swag(m, (x, -5.553, 4.311), 4, .438, .14, 9)
    m.prism([(-5.65, 4.283), (-3.34, 5.004), (-3.34, 5.283), (-5.65, 4.563)],
            -6.58, 6.58, "WkOakPlank", "X")
    k.powder(m, (0, -4.517, 4.964), (13.443, 2.549, .665), .261, .311)
    for i in range(-4, 5):
        m.ball((1.413*i, -5.47, 4.693), (.932, .419, .338+.089*sin(2.19*i)),
               "Powder", 8, 3)
    # A little parked cutter in the right-hand porch bay.
    for y in (-4.98, -4.067):
        path = [(4.999, y, .62), (3.13, y, .62), (2.829, y, .79),
                (2.794, y, 1.041), (2.929, y, 1.152), (3.094, y, 1.079)]
        d.tube(m, path, .089, "Brass", 6)
        for x in (3.47, 4.59):
            m.rod((x-.13, y, .62), (x, y, 1.112), .061, "CastIron")
    m.box((4.029, -4.524, 1.129), (1.843, 1.156, .351), "ClaretTin", .113)
    m.box((4.828, -4.524, 1.497), (.307, 1.19, .824), "Satin", .12)
    k.powder(m, (4.828, -4.524, 1.891), (.472, 1.317, .259), 1.46, steps=1)
    d.bow(m, (4.068, -5.131, 1.298), .337, "GiltSilk")


def winter(m):
    # Stack the splits on the dry porch opposite the cutter, cut ends forward.
    for row in range(4):
        for j in range(5-row):
            x = -4.153+.433*(j+.5*row-2)
            z = .754+.367*row
            y = -5.474+.099*sin(row*7.14+j)
            m.profile((x, y, z), [(0, .192), (.038, .227), (1.328, .213)],
                      "Bark", 7, "Y")
            d.patch(m, [(x+u*.169, y-.007, z+v*.169) for u, v in c.circle(7)],
                    "Tan" if j%2 else "WkOakPlank")
    for s in (-1, 1):
        for j in range(4):
            h = .433+.139*sin(4*j+s)
            m.ball((s*7.625, -2.522+2.171*j, h), (.857, 1.596, h),
                   "Powder", 8, 3)
        m.ball((s*7.009, -3.934, .421), (1.327, .716, .421), "Powder", 9, 3)
        m.ball((s*5.859, -5.371, .275), (.949, .566, .275), "Powder", 8, 3)
        for j in range(12):
            x = 2.084+j*.531
            z = 9.408-.505*x
            m.profile((s*x, -4.11, z), [(-.63-.258*sin(4*j+s), .009),
                      (-.102, .087), (.157, .138)], "IceGlass", 5)
    # A pull rope over the forward sheave ends in a brass ring and red tassel.
    m.rod((.609, -4.743, 12.126), (.307, -3.012, 11.839), .068, "Tan")
    m.cyl((1.069, -4.084, 11.915), .131, 1.511, "Brass", "Y", 8)
    m.cyl((1.078, -4.739, 11.924), .247, .223, "GoldMetal", "Y", 10, .032)
    d.tube(m, [(.609, -4.743, 12.126), (1.084, -4.743, 12.153),
               (1.281, -4.743, 12.061), (1.324, -4.743, 11.852),
               (1.302, -4.762, 9.024), (1.191, -4.763, 7.015)],
           .073, "Tan", 6)
    m.ring((1.191, -4.763, 6.782), .238, .061, "GoldMetal", n=12, sides=5)
    m.profile((1.191, -4.763, 6.56), [(-.411, .19), (-.099, .081), (0, .123)],
              "RubySilk", 7)


def build():
    c.define("WkSmokePuff", "C4CCD8", .91, coat=0)
    c.define("WkLodgeBrick", "A74329", .85, coat=.04)
    c.define("WkUmberBrick", "783223", .85, coat=.04)
    c.define("WkLamplight", "FFA633", .24, glow=3.45)
    root = c.new_root(ASSET)
    m = Mesh()
    m.prism([(-7.48, .31), (7.48, .31), (7.48, 5.68), (0, 9.47),
             (-7.48, 5.68)], -3.46, 5.06, "WkEspresso")
    m.smooth[-2:] = [False, False]
    m.box((0, .8, .312), (15.43, 8.967, .624), "SlateRock", .097)
    for s in (-1, 1):
        wall(m, (7.48*s, .8, 0), s*pi/2, 8.52, (-1.962, 1.962))
        for y in (-3.46, 5.06):
            m.box((7.43*s, y, 3.032), (.368, .368, 5.154), "Bark", 0, .04)
    wall(m, (0, -3.46, 0), 0, 14.96, (-4, 4), True)
    wall(m, (0, 5.06, 0), pi, 14.96, (-5.43, -1.816, 1.816, 5.43), True)
    m.emit("CedarAndWindows", root)
    m = Mesh()
    k.gable(m, 8.5, -4.201, 5.9, 5.21, 4.28, "Bark")
    for s in (-1, 1):
        for j in range(16):
            y = -3.72+.59*j
            h = .34+.241*(1+sin(j*4.7))
            m.cyl((8.296*s, y, 5.21-h/2), .012, h+.24, "IceGlass", n=4, end=.108)
        k.swag(m, (s*6.285, -3.64, 5.576), 2.221, .416, .116, 6)
    m.box((4.912, 2.45, 8.056), (1.52, 1.48, 3.94), "SlateRock", .068)
    for i in range(6):
        m.box((4.912, 2.45, 7.606+i*.448), (1.646, 1.581, .408),
              "WkLodgeBrick" if i%2 else "WkUmberBrick", 0, .065)
    k.powder(m, (4.912, 2.45, 10.196), (2.088, 2.006, .553), .718)
    m.cyl((4.912, 2.45, 10.293), .53, .313, "CastIron", n=10)
    for i in range(4):
        r = .323+i*.15
        m.ball((4.912+.212*i*i, 2.45, 10.535+.631*i), (r, r, r*1.21), "WkSmokePuff", 8, 3)
    m.emit("SnowAndChimney", root)
    m = Mesh()
    porch(m)
    m.emit("LanternPorch", root)
    belfry(root)
    m = Mesh()
    winter(m)
    m.emit("WoodpileDriftsAndBellPull", root)
