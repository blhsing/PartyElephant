"""Through-rod hydraulic press. Head slides 3 m onto the steel bed."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_press"
BUDGET = 1375
TOP = 4.21
BED = .20
STROKE = 3
BANDS = 5
SOLE = BED+STROKE-TOP
c.define("GlobeWarning", "FF9500", rough=.16, coat=.65, glow=3.6)
c.define("GlobeRust", "C9520C", rough=.76, metal=.22, coat=0)
c.define("GlobeHazard", "FFCD00", rough=.39, coat=.42)
c.define("GlobeBlack", "11131A", rough=.46, coat=.26)


def spring(m, x):
    # Fixed helical return springs flanking the central stop.
    rows = []
    for i in range(19):
        a = i*c.TAU/6
        rows.append([(x+(.166+u*.043)*math.cos(a), (.166+u*.043)*math.sin(a),
                      4.034+.025*i+v*.052) for u, v in c.circle(3)])
    m.stack(rows, "Silver")


def danger(m, s):
    m.prism([(-.46, 4.302), (.46, 4.302), (0, 4.996)], s*.651, s*.732, "GlobeBlack")
    g.decal(m, (0, s*.736, 4.526), [(-.36, -.17), (.36, -.17), (0, .375)],
            "GlobeHazard", 'Y', s)
    g.decal(m, (0, s*.74, 4.601), [(-.047, .109), (.047, .109),
            (.029, -.116), (-.029, -.116)], "GlobeBlack", 'Y', s)
    g.decal(m, (0, s*.74, 4.424), c.rounded(.066, .066, 0), "GlobeBlack", 'Y', s)


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    frame.prism([(-2, 0), (2, 0), (1.68, BED-.06), (-1.68, BED-.06)], -2, 2, "GlobeGunmetal", 'X')
    for face in (1, 3):
        frame.colors[face] = "GlobeBlack"
        frame.smooth[face] = False
    frame.box((0, 0, BED-.044), (2.966, 2.578, .088), "Steel", .036)
    for s in (-1, 1):
        g.board(frame, (s*1.832, 0, 2.407), (.321, 1.205, 4.51), "GlobeHollyRed", 'Z', .075)
        frame.box((s*1.75, 0, .277), (.50, 1.784, .326), "GlobeGunmetal", .067)
        frame.profile((s*1.536, 0, 0), [(.137, .123), (4.63, .123)], "Chrome", 10)
        for z in (.335, 4.354):
            frame.box((s*1.72, 0, z), (.552, 1.368, .192), "Brass", 0, .065)
        for t in (-1, 1):
            for z in (1.135, 3.978, 4.566):
                frame.profile((s*1.805, 0, z), [(t*.586, .102), (t*.724, .088)], "Silver", 5, 'Y')
            g.decal(frame, (s*1.795, t*.606, 2.55), c.rounded(.11, 2.223, .05),
                    "BulbRed", 'Y', t)
            for z in (1.828, 3.178):
                g.decal(frame, (s*1.908, t*.61, z),
                        [(-.042, .096), (.051, .037), (.012, -.074), (-.015, -.021)],
                        "GlobeRust", 'Y', t)
        # Outboard amber lamps, recessed into the shoulders of the crossbeam.
        frame.profile((s*1.397, 0, 0), [(4.69, .253), (4.774, .253), (4.794, .217),
                      (4.952, .217), (5, .162)], ["GlobeBlack", "GlobeBlack",
                      "GlobeWarning", "GlobeWarning"], 8)
        spring(frame, s*.79)
        frame.profile((s*.79, 0, 0), [(4.321, .22), (4.388, .243)], "Brass", 7)
        # Warning paint follows both sloped approaches to the bed.
        for i in range(-3, 4):
            g.sheet(frame, [(i*.493+u, s*y, (2-y)*.4375+.004) for u, y in
                    ((-.235, 1.97), (0, 1.858), (.235, 1.97), (.235, 1.836),
                     (0, 1.719), (-.235, 1.836))], "GlobeHazard")
        danger(frame, s)
        for d in (-1, 1):
            g.holly(frame, d*.858, s*.705, 4.524, s, .233)
            g.decal(frame, (d*1.317, s*.702, 4.569),
                    [(-.094, .062), (.106, .037), (.046, -.024), (-.023, .005)],
                    "GlobeRust", 'Y', s)
    frame.box((0, 0, 4.541), (4, 1.392, .366), "GlobeHollyRed", .073)
    # A chrome bumper between the spring seats meets the raised hammer.
    frame.profile((0, 0, 0), [(4.031, .239), (4.294, .239), (4.296, .401),
                  (4.44, .401)], ["Chrome", "GlobeGunmetal", "Brass"], 10)
    frame.emit("Trim_Gantry", root)

    head = c.Mesh()
    head.box((0, 0, -.218), (2.616, 1.785, .087), "GlobeHollyRed", .064)
    head.box((0, 0, SOLE+.129), (2.875, 2.354, .258), "Steel", .048)
    head.box((0, 0, -.506), (2.748, 2.21, .634), "GlobeBlack", .048)
    stamp = head.emit("Head", root, pos=(0, 0, TOP))
    band = c.Mesh()
    for s in (-1, 1):
        for i in range(BANDS):
            x = (i-(BANDS-1)/2)*.517
            g.decal(band, (x, s*1.11, -.506), [(-.236, .26), (0, .043),
                    (.236, .26), (.236, -.043), (0, -.26), (-.236, -.043)], "GlobeHazard", 'Y', s)
        for d in (-1, 1):
            band.profile((d*1.313, 0, SOLE+.129), [(s*1.163, .074), (s*1.201, .068)],
                         "GlobeGunmetal", 6, 'Y')
        g.decal(band, (0, s*1.182, SOLE+.126), c.rounded(2.484, .082, .031),
                "BulbRed", 'Y', s)
    band.emit("Trim_Warning", stamp)
    shoes = c.Mesh()
    for s in (-1, 1):
        # Sliding cylinder bodies ride the fixed polished piston rods throughout the stroke.
        shoes.profile((s*1.536, 0, 0), [(-.767, .13), (-.705, .137),
                      (-.318, .137), (-.199, .13)], ["Brass", "GlobeGunmetal", "Brass"], 8)
        shoes.prism([(s*x, z) for x, z in ((1.309, -.746), (1.486, -.746),
                     (1.486, -.246), (1.309, -.246))], -.085, .085, "Steel")
    shoes.emit("Trim_Slides", stamp)
