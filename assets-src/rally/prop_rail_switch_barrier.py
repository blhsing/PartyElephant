"""Crossing signal. Rotate Arm about Z from +X towards +Y to clear the road."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_rail_switch_barrier"
BUDGET = 1400
PIVOT = (0, 0, 1.19)
REACH = 6.0
STRIPES = 11
PAINT = ("SignalPaint", "Snow")
LAMPS = (1.194, 3.482, 5.766)


def gearbox(root):
    m = Mesh()
    m.box((0, 0, .115), (1.246, 1.246, .23), "Gunmetal", .052, .164)
    m.box((0, 0, .538), (.813, .805, .696), "SignalPaint", .067)
    m.box((0, -.408, .538), (.631, .074, .48), "Steel", .026)
    for i in range(4):
        m.box((0, -.45, .43+i*.071), (.35, .037, .034), "Gunmetal", 0)
    for s in (-1, 1):
        for t in (-1, 1):
            m.rod((s*.489, t*.489, .201), (s*.489, t*.489, .292), .081, "Silver")
            m.bead((s*.251, -.453, .538+t*.181), .033, "Brass")
    m.profile((0, 0, 0), [(.798, .386), (.862, .483), (.917, .483),
              (.937, .329), (1.123, .264)], ["Gunmetal", "Brass", "Brass", "Steel"], 14)
    m.emit("Trim_Pedestal", root)


def signal(parent):
    m = Mesh()
    # The crossbuck is part of the rotating cap, clear of the swept tail.
    m.profile((0, 0, 0), [(.176, .313), (.25, .381), (.333, .381), (.38, .243),
              (.436, .212), (.482, .212)], ["Gunmetal", "Brass", "Brass",
              "Gunmetal", "GoldMetal"], 12)
    m.rod((0, 0, .449), (0, 0, 1.453), .088, "Steel", 8)
    for s in (-1, 1):
        for w, h, d, key in ((.695, .117, .059, "SignalPaint"), (.584, .067, .072, "Snow")):
            m.prism([(x*.819-s*z*.574, 1.052+s*x*.574+z*.819)
                     for x, z in c.rounded(2*w, 2*h, 0)], s*.061-d, s*.061+d, key)
    m.profile((0, 0, 0), [(1.395, .163), (1.472, .168), (1.621, .137),
              (1.666, .078)], ["Gunmetal", "Honey", "Honey"], 10)
    for x in LAMPS:
        # Back-to-back glass lenses set into a blackened metal bezel.
        m.profile((x, 0, 0), [(-.314, .087), (-.283, .151), (-.247, .194),
                  (.247, .194), (.283, .151), (.314, .087)],
                  ["SignalRed", "Brass", "Gunmetal", "Brass", "SignalRed"], 10, 'Y')
    m.emit("Trim_Hinge", parent)


def build():
    root = c.new_root(ASSET)
    c.define("SignalPaint", "D51226", rough=.28, metal=.29, coat=.9)
    gearbox(root)
    m = Mesh()
    rows = []
    for i in range(STRIPES+1):
        x = -.566+(REACH+.566)*i/STRIPES
        rows.append([(x+(.75*z if 0 < i < STRIPES else 0), y, z)
                     for y, z in c.rounded(.349, .423, .048)])
    m.stack(rows, [PAINT[i % 2] for i in range(STRIPES)])
    m.box((-.856, 0, .067), (.784, .583, .566), "Gunmetal", .068)
    for x in (-1.082, -.654):
        m.box((x, 0, .067), (.089, .609, .582), "Brass", 0, .037)
    for s in (-1, 1):
        m.box((2.974, 0, s*.213), (6.073, .235, .044), "Silver", 0, .022)
        m.profile((0, s*.144, 0), [(s*d, r) for d, r in
                  ((0, .239), (.089, .234), (.127, .154), (.164, .107))],
                  ["Gunmetal", "Steel", "Brass"], 10, 'Y')
        for x in (.45, 1.84, 2.88, 4.2, 5.266):
            m.bead((x, s*.176, .127), .035, "Steel")
    pivot = m.emit("Arm", root, pos=PIVOT)
    signal(pivot)
