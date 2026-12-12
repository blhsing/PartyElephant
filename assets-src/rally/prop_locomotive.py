"""The midnight express. Wheel pairs run front to rear, +X first in each pair."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_locomotive"
BUDGET = 3500
TRACK_X = 1.235
AXLES = (-2.338, -.329, 2.245)
RADII = (.598, .707, .707)
PAINT = "Bottle"
BOILER = (0, 0, 1.746)
STACK_Y = -2.449
SIDES = 16


def running_gear(root):
    frame = Mesh()
    for i, (y, r) in enumerate(zip(AXLES, RADII)):
        frame.rod((-TRACK_X, y, r), (TRACK_X, y, r), .127, "Gunmetal", 8)
        for j, s in enumerate((1, -1)):
            w = Mesh()
            w.profile((0, 0, 0), [(s*d, k*r) for d, k in (
                (-.16, .873), (-.125, 1), (.104, 1), (.151, .9), (.133, .779),
                (-.146, .779))], "Steel", SIDES, 'X', loop=True)
            # Radial crank webs and counterweight turn behind a stationary
            # axle bearing. No constraints or baked animation needed in GLB.
            for u, v in c.circle(4, c.PI/8):
                w.rod((0, -.84*u*r, -.84*v*r), (0, .84*u*r, .84*v*r),
                      .066, "ClaretTin", 5)
            w.profile((0, 0, 0), [(-s*.123, .212), (s*.138, .212),
                      (s*.193, .162)], "ClaretTin", 10, 'X')
            w.rod((s*.087, 0, 0), (s*.087, .434*r, .434*r), .087, "GoldMetal", 6)
            w.rod((s*.051, .434*r, .434*r), (s*.18, .434*r, .434*r),
                  .101, "Brass", 7)
            w.emit("Wheel_"+str(2*i+j+1), root, pos=(s*TRACK_X, y, r))
    frame.box((0, .052, .813), (2.038, 7.418, .397), "Gunmetal", .091)
    frame.box((0, .036, 1.033), (2.042, 7.31, .133), "GoldMetal", 0, .049)
    for s in (-1, 1):
        x = s*(TRACK_X+.226)
        start = len(frame.verts)
        frame.sweep([(y, 0, r) for y, r in zip(AXLES, RADII)],
                    c.rounded(.136, .094, 0), "Silver")
        # Turn the planar sweep to run down the side of the locomotive.
        frame.verts[start:] = [(x-v, u, z) for u, v, z in frame.verts[start:]]
        for y, r in zip(AXLES, RADII):
            frame.profile((x, y, r), [(s*d, w) for d, w in
                          ((-.084, .142), (.077, .142), (.102, .092))], "GoldMetal", 8, 'X')
        # Steam chest, bright piston and guide bar above the leading axle.
        frame.profile((s*1.219, 0, 1.399), [(-3.319, .155), (-3.254, .219),
                      (-2.911, .219), (-2.863, .132)], ["Brass", PAINT, "Brass"], 10, 'Y')
        frame.rod((s*.886, -3.103, 1.359), (s*1.226, -3.103, 1.359), .134, "Gunmetal")
        frame.rod((s*1.219, -2.896, 1.399), (s*1.219, -1.768, 1.399), .057, "Chrome", 8)
        frame.box((s*1.287, -1.806, 1.399), (.281, .256, .203), "Brass", .033)
        frame.rod((x, -1.806, 1.399), (x, AXLES[1], RADII[1]), .064, "Steel")
    frame.emit("Trim_Underframe", root)


def engine(root):
    m = Mesh()
    m.profile(BOILER, [(-3.428, .644), (-3.362, .805), (-3.04, .815),
              (-2.9, .83), (-1.936, .83), (-1.818, .83), (-.479, .83),
              (-.351, .83), (.861, .83)], ["Gunmetal", "Gunmetal", "GoldMetal", PAINT,
              "GoldMetal", PAINT, "GoldMetal", PAINT], 20, 'Y')
    m.profile(BOILER, [(-3.679, .239), (-3.648, .33), (-3.579, .352),
              (-3.542, .567), (-3.401, .637)], ["Bulb", "GoldMetal", "Gunmetal", "Brass"],
              16, 'Y')
    for u, v in c.circle(10):
        m.bead((u*.485, -3.571, BOILER[2]+v*.485), .05, "Chrome", 6)
    m.profile((0, STACK_Y, 0), [(2.392, .394), (2.578, .292), (2.868, .292),
              (3.094, .506), (3.189, .506), (3.214, .376), (3.019, .244)],
              ["Brass", "Gunmetal", "Gunmetal", "GoldMetal", "GoldMetal", "Gunmetal"], 14)
    c.empty("Exhaust", root, (0, STACK_Y, 3.214))
    m.profile((0, -1.179, 0), [(2.421, .418), (2.55, .405), (2.619, .335),
              (2.815, .32), (2.92, .217)], "GoldMetal", 12)
    for s in (-1, 1):
        m.rod((s*.853, -3.138, 1.814), (s*.853, .841, 1.814), .044, "Brass", 7)
        for y in (-3.12, -1.86, -.407, .679):
            m.rod((s*.736, y, 1.814), (s*.911, y, 1.814), .071, "GoldMetal")
    m.emit("Trim_Boiler", root)


def pilot(root):
    m = Mesh()
    m.box((0, -3.598, .889), (2.397, .36, .412), "ClaretTin", .055)
    m.box((0, 3.781, .782), (2.246, .381, .389), "ClaretTin", .057)
    for s in (-1, 1):
        m.profile((s*.781, 0, 1.01), [(-4.044, .232), (-3.957, .252),
                  (-3.897, .123), (-3.73, .128)], ["Brass", "Gunmetal", "Gunmetal"], 10, 'Y')
        m.rod((0, -4.249, .196), (s*1.214, -3.839, .196), .086, "ClaretTin")
        for i in range(1, 6):
            t = i/5
            m.rod((s*t, -3.68, .776), (s*1.18*t, -4.249+.41*t, .197),
                  .053, "Brass" if i % 2 else "Gunmetal", 5)
        m.bead((s*.87, 3.958, .805), .114, "SignalRed", 8)
    m.rod((0, -3.68, .776), (0, -4.249, .196), .066, "GoldMetal")
    m.emit("Trim_Buffers", root)


def cab(root):
    m = Mesh()
    m.box((0, 2.164, 1.394), (2.073, 2.877, .724), PAINT, .081)
    m.box((0, 2.164, 1.77), (2.192, 3.019, .139), "GoldMetal", 0, .055)
    m.box((0, 2.164, 2.394), (1.896, 2.689, 1.157), "CarriageGlass", .065)
    for s in (-1, 1):
        for y in (.929, 3.406):
            m.box((s*.888, y, 2.388), (.289, .348, 1.274), PAINT, 0, .064)
        m.box((s*.97, 2.164, 2.385), (.137, .129, 1.209), "Brass", 0)
        m.box((0, 2.164+s*1.376, 2.385), (.137, .104, 1.209), "Brass", 0)
        m.glint((s*1.052, 2.164, 1.421), .263, "GoldMetal", 'X', 5)
    m.box((0, 2.154, 2.965), (2.332, 3.24, .161), "GoldMetal", 0, .066)
    # A fir wreath on the rear panel, below the illuminated cab.
    m.ring((0, 3.64, 1.379), .271, .077, "Fir", n=16, sides=5)
    for i, (u, v) in enumerate(c.circle(10)):
        m.bead((u*.273, 3.702, 1.379+v*.273), .051, "Berry" if i % 2 else "GoldMetal")
    m.emit("Trim_Cab", root)

    roof = Mesh()
    roof.sweep([(x, 2.154, 3.217-.14*x*x) for x in (-1.314, -.97, -.59, 0, .59, .97, 1.314)],
               c.rounded(.225, 3.589, .065), "ClaretTin")
    roof.emit("Trim_CabRoof", root)


def build():
    c.define("CarriageGlass", "FFB554", rough=.122, metal=.24, coat=1, glow=.66)
    root = c.new_root(ASSET)
    running_gear(root)
    engine(root)
    pilot(root)
    cab(root)
    # A drifting plume with its origin at the exhaust socket.
    c.define("ExpressSteam", "F7FBFF", rough=.98, coat=0, alpha=.64)
    plume = Mesh()
    for x, y, z, r in ((0, 0, .137, .206), (.037, .087, .413, .257),
                       (-.122, .195, .674, .286), (.149, .277, .729, .217),
                       (.021, .543, .942, .368), (-.093, .931, 1.092, .324)):
        plume.ball((x, y, z), (r, r*1.12, r), "ExpressSteam", 8, 3)
    plume.emit("Smoke", root, pos=(0, STACK_Y, 3.214))
