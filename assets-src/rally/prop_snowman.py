"""Hand-packed snow, fringed wool and a pair of mittened twig arms."""
import math
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_snowman"
BUDGET = 1350
SNOWBALLS = ((0, .651, .912, .797, 16, (-53, -34, -15, 5, 24, 43, 57)),
             (0, 1.488, .629, .59, 12, (-48, -30, -10, 11, 31, 51)),
             (-.041, 2.254, .51, .473, 14, (-46, -25, -6, 15, 36, 57)))
SCARF = "Fabric"
HAT = "HatFelt"
COAL = "Anthracite"


def scarf(root):
    m = Mesh()
    m.profile((0, -.018, 0), [(1.797, .448), (1.843, .55), (1.89, .563),
              (1.927, .559), (2.001, .534), (2.049, .462)],
              [SCARF, SCARF, "OatWool", "PineWool", SCARF], 12)
    for x, y, z, w, dz in ((.19, -.48, 1.923, 1.07, .17),
                           (.18, -.458, 1.875, .744, -.195)):
        m.sweep([(x, y, z), (.33, -.6, 1.685), (.51, -.555, 1.524+dz*.51),
                 (w-.134, -.471, 1.451+dz), (w-.081, -.44, 1.46+dz),
                 (w, -.425, 1.495+dz)], c.rounded(.196, .088, 0),
                [SCARF, SCARF, SCARF, "OatWool", "PineWool"])
        for i in (-1, 1):
            h = 1.495+dz+i*.062
            m.rod((w-i*.024, -.425, h), (w+.104-i*.024, -.401, h+.041),
                  .022, SCARF, 4)
    m.ball((.26, -.492, 1.911), (.158, .104, .152), SCARF, 7, 2)
    # Two knitted parcels above the emerald and ivory hems.
    for x, y, z in ((.766, -.564, 1.60), (.512, -.608, 1.405)):
        m.prism([(x+u, z+v) for u, v in c.rounded(.118, .095, 0)], y, y+.064, "OatWool")
        m.prism([(x+u, z+v) for u, v in c.rounded(.023, .103, 0)], y-.006, y+.01, "GiltSilk")
        m.bead((x, y, z+.061), .031, "GiltSilk", 4)
    m.emit("Trim_Scarf", root)


def build():
    c.define(HAT, "171C31", rough=.77, coat=.04)
    c.define(COAL, "211B23", rough=.41, metal=.13, coat=.16)
    c.define("OatWool", "FFEDC8", rough=.98, coat=0)
    c.define("PineWool", "007453", rough=.93, coat=0)
    c.define("RoseDust", "FF8681", rough=.84, coat=0)
    root = c.new_root(ASSET)
    snow = Mesh()
    for index, (y, z, radius, h, n, angles) in enumerate(SNOWBALLS):
        rows = []
        for j, degrees in enumerate(angles):
            a = math.radians(degrees)
            height = 0 if index == j == 0 else z+h*math.sin(a)
            row = []
            for i, (u, v) in enumerate(c.circle(n)):
                r = radius*math.cos(a)*(1+.024*math.sin(2.7*i+1.5*j))
                row.append((r*u, y+r*v, height*(1+.004*math.sin(4*i-j))))
            rows.append(row)
        snow.stack(rows, "Powder")
    # A wide snow bank gives the prints clear space in front of the belly.
    sides = 16
    snow.profile((0, 0, 0), [(0, 1.453), (.149, 1.328), (.345, .686)], "Powder", sides)

    def surface(x, y):
        # Height on the sloping polygonal bank, including the flat facets.
        a = (math.floor(math.atan2(y, x)*sides/c.TAU)+.5)*c.TAU/sides
        r = (x*math.cos(a)+y*math.sin(a))/math.cos(math.pi/sides)
        return .149+.196*(1.328-r)/.642

    for x, y in ((1.047, -.422), (-.74, -.816), (.91, .687)):
        snow.glint((x, y, surface(x, y)+.016), .114, "Sparkle", 'Z')
    c.define("SnowPrint", "83A6D4", rough=1, coat=0)
    for x, y in ((-.108, -1.147), (.308, -1.067), (.651, -.91)):
        for d, width, length in ((.073, .095, .123), (-.109, .074, .047)):
            start = len(snow.verts)
            snow.ball((x-.47*d, y+.883*d, 0), (width, length, .019), "SnowPrint", 5, 2)
            for i in range(start, len(snow.verts)):
                u, v, h = snow.verts[i]
                snow.verts[i] = u, v, h+surface(u, v)+.004
    snow.emit("Trim_Snow", root)
    scarf(root)

    hat = Mesh()
    hat.profile((0, -.041, 0), [(2.558, .525), (2.586, .592), (2.645, .586),
                (2.654, .379), (2.79, .39), (3.142, .44), (3.182, .413)],
                [HAT, HAT, HAT, "RubySilk", HAT, HAT], 13)
    hat.holly((.181, -.442, 2.727), .324)
    hat.emit("Trim_TopHat", root)

    face = Mesh()
    for s in (-1, 1):
        face.ball((s*.172, -.493, 2.364), (.066, .061, .079), COAL, 7, 2)
        face.ball((s*.254, -.467, 2.225), (.075, .036, .057), "RoseDust", 6, 2)
        face.bead((s*.172-.013, -.55, 2.388), .017, "Snow", 4)
    face.stack([[(u*r, y, z+v*r) for u, v in c.circle(8)]
                for y, r, z in ((-.96, .017, 2.307), (-.79, .062, 2.264),
                                (-.607, .094, 2.253), (-.49, .097, 2.251))], "Orange")
    for z, y, key in ((1.644, -.603, "ClaretTin"), (1.35, -.618, "GoldMetal"),
                      (.925, -.841, "Bottle")):
        face.ball((0, y, z), (.102, .094, .103), key, 7, 2)
    for i in range(-3, 4):
        x, z = .076*i, 2.081+.0098*i*i
        y = -.041-.51*math.sqrt(1-(x/.51)**2-((z-2.254)/.473)**2)
        face.bead((x, y-.007, z), .044, COAL, 5, 'Y', .052)
    face.emit("Trim_Coal", root)

    arms = Mesh()
    for s in (-1, 1):
        elbow = (s*.94, .053, 1.624)
        arms.rod((s*.46, 0, 1.478), elbow, .066, "Bark", end=.046)
        arms.rod(elbow, (s*1.233, 0, 2.052), .052, "Bark", end=.032)
        for x, z in ((.945, 1.929), (1.372, 1.832)):
            arms.rod((s*1.046, .032, 1.78), (s*x, .056, z), .031, "Bark", 5, .012)
        arms.ball((s*1.25, 0, 2.135), (.151, .133, .21), SCARF, 7, 3)
        arms.ball((s*1.105, -.06, 2.12), (.076, .087, .116), SCARF, 6, 2)
        arms.rod((s*1.146, 0, 1.914), (s*1.208, 0, 2.002), .137, "OatWool", 8)
    arms.peppermint([(1.198, 1.827), (1.226, 2.036), (1.257, 2.252),
                     (1.29, 2.459), (1.346, 2.624), (1.504, 2.701),
                     (1.655, 2.634), (1.695, 2.478)], .071)
    arms.emit("Trim_Mittens", root)
