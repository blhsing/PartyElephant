"""Two pairs of boosters, 10 m jets. Keep liftoff u69.86 to u70 clear for the separate pad."""
from math import pi, sin
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_rocket_sleigh"
BUDGET = 11900
TEX_RES = 1024
MANIFEST = {
    "size": [14, 6, 22],
    "attach": "sled (208.956, 10, -323), heading 1.571. Nose toward -Y.",
    "animated": {},
    "notes": "Two pairs of boosters, 10 m jets. Keep liftoff u69.86 to u70 clear for the separate pad.",
}


def booster(m, jet, x, z, upper):
    """One of a vertical pair of pods held by the same two steel saddles."""
    p = (x, 0, z)
    s = 1 if x > 0 else -1
    # Brass nose fairings, enamel cylinders, turned shoulders and flared bells.
    m.profile(p, [(-8.96, .051), (-8.289, .701), (-7.674, .977), (-7.136, 1.129)],
              "GoldMetal", 14, "Y")
    m.profile(p, [(-7.23, 1.084), (-6.719, 1.186), (-1.303, 1.186),
                  (-.773, 1.06), (-.197, .786)], "Enamel" if upper else "ClaretTin", 14, "Y")
    for y, r, w, mat in ((-7.041, 1.177, .153, "Lamp"), (-5.927, 1.239, .311, "Brass"),
                         (-2.351, 1.239, .311, "Brass"), (-1.409, 1.221, .135, "Honey")):
        m.profile(p, [(y-w/2, r), (y+w/2, r)], mat, 14, "Y")
    m.profile(p, [(-.507, .843), (-.137, .744), (.908, 1.168), (1.089, 1.164),
                  (1.089, 1.016), (.104, .691)], "Gunmetal", 14, "Y", True)
    m.ring((x, .836, z), 1.159, .069, "Brass", "Y", 14, 5)
    m.ring((x, 1.069, z), 1.102, .082, "Flame", "Y", 16, 5)
    for i, (a, b) in enumerate(c.circle(10)):
        m.bead((x+a*1.107, 1.139, z+b*1.107), .111, d.LIGHTS[i%4])
        m.rod((x+.799*a, -.097, z+.799*b),
              (x+1.144*a, .764, z+1.144*b), .051, "Silver", 4)
    for y in (-4.819, -4.121, -3.423):
        d.patch(m, [(x+s*1.193, y+a, z+b) for a, b in
                    ((-.352, 0), (.059, -.334), (.302, -.334),
                     (-.068, 0), (.302, .334), (.059, .334))][::s], "Lamp")
    if upper:
        # Three interlocking snow pillows roll down the shoulders of each tank.
        for i in (-1, 0, 1):
            m.ball((x+.076*i, -4.164+i*1.706, z+1.072),
                   (.713, 1.29, .389-.054*abs(i)), "Powder", 9, 4)
    # Rounded, nested plumes. The broad white root shows through two warmer
    # jackets, with a long orange tail beyond the luminous yellow shoulder.
    for mat, length, radius in (("WkCore", 5.741, .843), ("WkFire", 8.182, 1.128),
                                ("WkJet", 10, 1.446)):
        rows = []
        for t, r in ((0, .594), (.049, .747), (.128, .928), (.239, 1),
                     (.383, .947), (.542, .8), (.695, .596), (.831, .342),
                     (.928, .132), (.981, .071), (1, .028)):
            u = t*length/10
            # A shared centreline keeps the shells nested on both banks.
            cx = x+s*(.437*u+.154*sin(pi*u))
            cz = z+(.355 if upper else -.452)*u*u
            rows.append([(cx+a*r*radius, 1+length*t, cz+b*r*radius*.94)
                         for a, b in c.circle(10)])
        jet.stack(rows, mat)


def cradle(m):
    # A flared tongue merges into the eight-metre steel launch deck. Carry
    # the stripes over the leading edge so they read from a low camera too.
    stations = [(-11, 5.011), (-8.469, 4.334), (-6.39, 3.955), (5.274, 3.955)]
    m.stack([[(u*w, max(y, -10.988), 1.098-.024*(y+11)+v) for u, v in
              ((-1, -.481), (1, -.481), (1, -.012), (-1, -.012))]
             for y, w in stations], "WkDeckSteel", smooth=False)
    for i in range(9):
        mat = "WkScarletDeck" if i%2==0 else "WkIvoryDeck"
        pts = []
        for y, w in stations:
            pts.append([((2*j/9-1)*w, y, 1.098-.024*(y+11)) for j in (i, i+1)])
        d.strip(m, pts, mat)
        a, b = pts[0]
        d.patch(m, [a, (a[0], -11, .617), (b[0], -11, .617), b], mat)
    for s in (-1, 1):
        # Run a brass light chase down the actual outside edge of the tongue.
        d.wire(m, [(s*(w-.139), y+.098 if y==-11 else y, 1.116-.024*(y+11))
                   for y, w in stations], .081, "Brass", 6)
    for y in (-10.636, -6.143, -1.538, 3.043, 4.853):
        z = .781-.024*(y+11)
        m.box((0, y, z), (7.949, .34, .226), "Steel", 0, .054)
    for y, z in ((-10.827, 1.113), (5.176, .731)):
        m.cyl((0, y, z), .079, 7.772, "CastIron", "X", 8)
    for s in (-1, 1):
        x = s*3.831
        m.rod((x, -10.784, .928), (x, 5.153, .547), .175, "Gunmetal", 6)
        m.box((x, -2.817, .122), (.426, 16.298, .244), "CastIron", 0, .039)
        for i in range(7):
            y = -10.761+2.244*i
            for a in (y, y+2.244):
                m.rod((x, a, .129), (x, y+1.122, .931-.054*i), .113, "Steel", 4)
        # Two A frames per side share the load under each pair of boosters.
        for y in (-5.927, -2.351):
            for t in (-1, 1):
                foot = s*(5.156+t*1.553)
                m.box((foot, y, .116), (.582, .792, .232), "CastIron", 0, .063)
                m.rod((foot, y, .185), (s*5.156, y, 1.269), .18, "Steel", 6)
                m.cyl((foot, y, .232), .231, .181, "Brass", n=6)
            m.box((s*5.156, y, .956), (1.954, .542, .26), "CastIron", .048)
            m.box((s*3.868, y, 3.107), (.332, .391, 3.21), "Steel", 0, .048)
            for h in (2.049, 4.53):
                m.cyl((s*3.918, y, h), .184, .467, "GoldMetal", "Y", 8)
        # Festoon of lights around the cradle perimeter.
        for i in range(18):
            y = -10.591+i*.907
            edge = 3.815+max(0, -6.39-y)*.191+max(0, -8.469-y)*.076
            m.ball((s*edge, y, 1.198-.024*(y+11)), (.189, .189, .198),
                   d.LIGHTS[i%4], 7, 2)
        for y, z in ((-10.827, 1.186), (5.176, .804)):
            for i in range(6):
                m.ball((s*(.324+.598*i), y, z), (.213, .166, .195), d.LIGHTS[i%4], 7, 2)
        d.bow(m, (x, -10.746, .753), .554)
        # Curled gilded runners in a vertical YZ plane, with two forged stays.
        start = len(m.verts)
        d.tube(m, [(y, 0, z) for y, z in (
            (5.28, 1.395), (4.989, 1.089), (3.536, .862), (-5.307, 1.101),
            (-6.892, 1.298), (-7.924, 1.926), (-8.369, 2.846), (-8.201, 3.654),
            (-7.565, 4.174), (-6.815, 4.133), (-6.401, 3.613), (-6.598, 3.073),
            (-7.039, 3.037), (-7.174, 3.375))], .182, "GoldMetal", 8)
        d.turned(m, start, (s*2.897, 0, 0), pi/2)
        m.bead((s*2.897, -7.174, 3.375), .274, "RubyGlass")
        for y in (-4.536, 2.663):
            for t in (-1, 1):
                m.rod((s*2.897, y, 1.034), (s*2.728, y+t*.918, 2.18), .145, "Brass")
        k.powder(m, (s*2.897, -7.188, 4.273), (.527, 1.276, .492), s, steps=1)
        # The traces and tug rings terminate at an empty whiffletree.
        m.rod((s*2.596, -6.167, 2.666), (s*2.264, -9.91, 2.259), .119, "WkHarnessLeather", 7)
        m.ring((s*2.264, -9.986, 2.221), .271, .069, "Brass", "Y", 12, 5)
        m.bead((s*3.513, -9.958, 2.286), .211, "GoldMetal")
    m.cyl((0, -9.958, 2.286), .126, 7.079, "WkChestnut", "X", 10)
    k.swag(m, (0, -10.042, 2.21), 4.531, .478, .138, 10)
    for j in range(3):
        for x in (-2.779, 0, 2.779):
            d.strip(m, [[(x+u, y, 1.12-.024*(y+11)) for y in
                         (-10.694+j*1.062+abs(u)*.51, -10.396+j*1.062+abs(u)*.51)]
                        for u in (-.68, 0, .68)], "Lamp")


def cutter(m):
    # The sheer drops at the seat, then kicks up at the cargo end. Fold the
    # profile back through the lip and down the cockpit to form a hollow shell.
    stations = [(-6.367, 2.969, 4.344), (-5.997, 3.324, 4.633),
                (-5.356, 3.548, 4.528), (-4.22, 3.679, 3.634),
                (-2.611, 3.737, 3.392), (-1.173, 3.78, 3.619),
                (.581, 3.797, 4.365), (2.113, 3.739, 4.793),
                (3.769, 3.626, 4.938), (4.477, 3.414, 4.734)]
    rows = []
    for y, w, h in stations:
        side = [(w-.69, 1.938), (w-.217, 2.138), (w, h-.244),
                (w, h), (w-.379, h), (w-.41, h-.267), (w-.595, 2.444)]
        rows.append([(x, y, z) for x, z in side]+[(-x, y, z) for x, z in reversed(side)])
    m.stack(rows, "Enamel", caps=False)
    for s in (-1, 1):
        d.wire(m, [(s*(w-.116), y, h) for y, w, h in stations], .163, "GoldMetal", 7)
        d.wire(m, [(s*(w-.158), y, h+.145) for y, w, h in stations[5:]], .122, "Powder", 6)
        for i, (y, w, h) in enumerate(stations):
            m.bead((s*w, y, h-.208), .132, d.LIGHTS[i % 4])
        for y in (-5.927, -2.351):
            m.box((s*3.806, y, 2.931), (1.817, .635, .423), "Gunmetal", .085)
    for y, w, h in (stations[0], stations[-1]):
        m.box((0, y, (h+2.101)/2), (2*w-.147, .593, h-2.044), "ClaretTin", .163)
        m.cyl((0, y, h), .161, w*2, "GoldMetal", "X", 12, .041)
        k.powder(m, (0, y, h+.13), (w*2, .77, .472), y)
    m.box((0, -2.098, 2.835), (5.977, 1.653, .857), "WkPineLeather", .251)
    m.box((0, -1.479, 3.43), (6.058, .637, 1.975), "WkPineLeather", .217)
    for j in range(-3, 4):
        m.bead((j*.788, -1.808, 3.896), .107, "Brass")
    k.swag(m, (0, -6.761, 4.216), 5.251, .65, .214, 14)
    m.bow((0, -6.946, 3.424), 1.416)
    for s in (-1, 1):
        d.star(m, (s*2.079, -6.728, 3.051), .538, angle=0)
    k.swag(m, (0, 4.824, 4.574), 6.244, .694, .193, 14)
    d.bow(m, (0, 4.995, 3.79), 1.112, "GiltSilk", angle=pi)


def freight(m):
    # Raised cargo trays bridge the space behind the padded seat.
    for y, z, width in ((.029, 3.701, 6.089), (3.23, 3.76, 1.741)):
        m.box((0, y, z-.092), (width, 1.54, .213), "WkOakPlank", .059)
        for s in (-1, 1):
            m.box((s*width*.415, y, (z+2.286)/2), (.212, 1.317, z-2.286),
                  "WkChestnut", 0, .048)

    for x, y, scale, mat in ((-1.579, 1.767, 1, "WkRedFabric"),
                             (1.478, 2.289, .874, "WkPineFabric")):
        rows = []
        for r, h in ((1.022, 0), (1.594, .844), (1.641, 1.693), (1.197, 2.417),
                     (.417, 2.815), (.349, 2.954), (.824, 3.421), (.412, 3.269)):
            rows.append([(x+scale*(a*r*(1+.094*sin(j*4.38))+.114*h),
                          y+scale*b*r, 2.391+scale*(h+.146*sin(j*2.3)*r))
                         for j, (a, b) in enumerate(c.circle(16))])
        m.stack(rows, mat)
        m.ring((x+.331*scale, y, 2.391+2.916*scale), .441*scale, .117,
               "GoldMetal", "Z", 14, 6)
        d.bow(m, (x+.33, y-.481, 2.391+2.943*scale), .554, "GiltSilk")
    # A star-shaped gift tag fixed to the taller sack.
    m.rod((-1.259, 1.381, 5.337), (-1.091, 1.098, 5.727), .04, "Brass")
    d.star(m, (-1.091, 1.098, 5.716), .284, angle=0)
    for x, y, z, mat in ((.04, 3.212, 4.896, "Teal"), (2.351, .16, 4.859, "Red"),
                         (-2.321, -.081, 4.831, "Aqua"), (.002, .095, 4.822, "Purple")):
        m.box((x, y, z-.546), (1.42, 1.367, 1.136), "WkPaper"+mat, .068)
        m.box((x, y, z+.091), (1.528, 1.468, .264), "WkPaper"+mat, .051)
        m.box((x, y, z-.439), (.244, 1.489, 1.342), "GiltSilk", 0, .028)
        m.box((x, y, z-.437), (1.541, .262, 1.351), "GiltSilk", 0, .031)
        d.bow(m, (x, y, z+.261), .506, "GiltSilk", False)


def build():
    root = c.new_root(ASSET)
    c.define("WkVapour", "B7BDCD", .98, coat=0)
    c.define("WkJet", "FF6300", .42, coat=0, glow=1.53, alpha=.344)
    c.define("WkFire", "FFE000", .39, coat=0, glow=2.55, alpha=.523)
    c.define("WkCore", "FFFADD", .35, coat=0, glow=5.36, alpha=.937)
    c.define("WkDeckSteel", "424758", .55, .61, .12)
    c.define("WkScarletDeck", "DB102A", .33, .22, .68)
    c.define("WkIvoryDeck", "FFF2CF", .28, .19, .58)
    c.define("WkHarnessLeather", "572D20", .54, coat=.22)
    c.define("WkPineLeather", "055848", .39, coat=.42)
    c.define("WkPineFabric", "00634D", .69, coat=.07)
    c.define("WkRedFabric", "B5122F", .74, coat=.15)
    for color, rgb in zip(("Teal", "Red", "Aqua", "Purple"),
                          ("12C2B0", "F2364B", "38B6FF", "8B4DFF")):
        c.define("WkPaper"+color, rgb, .39, coat=.41)
    for name, model in (("LaunchCradle", cradle), ("GildedCutter", cutter),
                        ("ParcelLoad", freight)):
        m = Mesh()
        model(m)
        m.emit(name, root)
    m, jet = Mesh(), Mesh()
    for s in (-1, 1):
        for upper in (False, True):
            booster(m, jet, s*5.156, 4.53 if upper else 2.049, upper)
        # Cooled exhaust rolls into the snow cloud at the end of the pad.
        for i, (x, y, r) in enumerate(((5.827, 5.9, .816), (5.041, 7.179, 1.033),
                                        (5.823, 8.409, 1.166), (4.44, 9.146, 1.255),
                                        (5.831, 9.918, .987), (6.23, 7.498, .756))):
            m.ball((s*x, y, r*.772), (r, r, r*.772),
                   "Powder", 8, 3)
        for i in range(5):
            r = .638+.081*i
            m.ball((s*(3.476+.426*i), 8.134+.436*i, 1.227+.319*i), (r, r, r*1.079),
                   "WkVapour", 8, 3)
    m.emit("TwinBoosters", root)
    jet.emit("LayeredExhaust", root)
