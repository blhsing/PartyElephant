"""Comet Sled | polished runners under a needle-nosed rocket sleigh."""
import rally_common as c
import rally_cars_kit as k

ASSET = "car_comet_sled"
BUDGET = 2500
PAINT = "0EC4D6"
FRONT = (-.651, .468, .149, .116)
REAR = (.757, .461, .163, .124)
HIP = (.047, .306)
NOSE = [(-1.374, .414, .052, .062, .018), (-1.281, .362, .178, .131, .05),
        (-1.053, .32, .343, .212, .074), (-.617, .332, .697, .341, .109),
        (-.445, .379, .862, .409, .116), (-.369, .369, .886, .387, .114)]
RUNNER = [(-1.022, .615), (-1.038, .698), (-1.118, .741),
          (-1.206, .721), (-1.256, .636), (-1.237, .467),
          (-1.141, .301), (-1.04, .168), (-.896, .094),
          (-.701, .064), (.816, .064), (1.061, .108), (1.181, .186)]
ENGINE = [(.399, .224), (.622, .321), (.911, .32), (1.027, .271),
          (1.11, .193), (1.292, .269), (1.353, .269), (1.356, .213), (1.186, .129)]


def build():
    k.paint(PAINT)
    c.define("Walnut", "84371A", .39, coat=.62)
    c.define("Jet", "12DCFF", .18, glow=3.6)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "runner")
    k.cockpit(root, HIP, "Claret", "ace", "Cream", "Hide")
    body, trim = k.Mesh(), k.Mesh()
    body.loft(NOSE, "Slot", 2)
    k.sills(body, trim, [(-.396, .436, .544), (-.206, .446, .477),
                         (.214, .446, .456), (.466, .434, .632)], .189, "Walnut")
    k.screen(trim, -.419, .562, .756, .316, .161, "GoldMetal")
    trim.loft([(-1.031, .241, .21, .084, .029), (-.406, .177, .744, .119, .046),
               (.783, .193, .747, .142, .055), (1.074, .311, .321, .103, .041)],
              "Marine")
    trim.badge((0, -.764, .483), .113, "GoldMetal", 'Z', .175, "Marine")
    for s in k.SIDES:
        # Rolled ski tips and two brass-bound stays, just outboard of the tyres.
        trim.tube([(s*.581, y, z) for y, z in RUNNER], .054, "Chrome", n=6)
        trim.tube([(s*.581, y, z+.049) for y, z in RUNNER[7:]], .014, "GoldMetal")
        for y in (-.351, .463):
            trim.tube([(s*.339, y, .278), (s*.581, y, .079)], .048, "GoldMetal")
        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .059)]
                    for y, x, z, w, h in (
                        (.239, .391, .342, .113, .142), (.419, .369, .413, .214, .314),
                        (.715, .333, .496, .302, .322), (.973, .34, .551, .277, .247),
                        (1.164, .353, .604, .194, .164), (1.227, .335, .638, .121, .081))],
                   "Slot")
        trim.tube([(s*x, y, z) for y, x, z in ((-1.304, .071, .388), (-1.046, .167, .384),
                   (-.61, .346, .423), (-.379, .444, .457), (.203, .45, .39),
                   (.447, .475, .448), (.739, .489, .531), (1.153, .454, .61))],
                  .02, "GoldMetal")
        trim.badge((s*.45, -.006, .316), .092, "Cream", field="Marine")
        trim.tube([(s*.399, -.175, .465), (s*.389, .245, .445),
                   (s*.389, .407, .602), (s*.367, .578, .646)], .036, "Walnut")
        for y, z in ((-.158, .466), (.211, .448)):
            trim.profile((s*.398, y, z), [(-.021, .043), (.021, .043)], "GoldMetal", 6, 'Y')
        # Twin satin loops hold bells inside the curl.
        trim.tube([(s*.581, -1.166, .71), (s*.581, -1.129, .532),
                   (s*.581, -1.069, .697)], .025, "Berry")
        trim.tube([(s*.58, -1.133, .589), (s*.58, -1.022, .47),
                   (s*.58, -1.028, .407)], .023, "Enamel")
    k.bells(trim, .581, -1.13, .519, .084)
    # Swept dorsal fin, with a gold shooting star on both faces.
    body.prism([(.426, .632), (.661, .869), (1.167, 1.358), (1.299, 1.396),
                (1.337, 1.351), (1.141, .608), (.831, .543)], -.051, .051, "Slot", 'X')
    for s in k.SIDES:
        trim.badge((s*.053, 1.089, 1.049), .158, "GoldMetal", field="Marine")
        for dy, dz in ((-.042, .042), (0, 0), (.044, -.044)):
            trim.panel([(s*.055, y+dy, z+dz) for y, z in
                        ((.579, .669), (.996, .922), (.974, .968))], "GoldMetal", s < 0)
        trim.tube([(s*.055, .694, .895), (s*.055, 1.174, 1.35),
                   (s*.055, 1.272, 1.373)], .017, "GoldMetal")
    trim.profile((0, 0, .489), ENGINE,
                 ["Marine", "Marine", "Silver", "Rotor", "Chrome", "GoldMetal",
                  "GoldMetal", "Rotor"], 16, 'Y')
    trim.dome([(.199*a, 1.335, .489+.199*b) for a, b in c.circle(16)],
              (0, 1.354, .489), "Jet", True)
    trim.panel([(.107*a, 1.355, .489+.107*b) for a, b in c.circle(16)], "Sparkle", True)
    c.empty("Exhaust", root, (0, 1.362, .489))
    trim.block((0, .934, .763), (.394, .062, .063), "Chrome")
    for s in k.SIDES:
        # Outboard headlamp pods clear the swept nose and front stays.
        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .033)]
                    for x, y, z, w, h in ((.223, -.954, .473, .141, .138),
                                          (.306, -.655, .449, .183, .157),
                                          (.384, -.488, .427, .106, .101))], "Slot")
        trim.tube([(s*.303, -.784, .409), (s*.452, -.572, .37),
                   (s*.482, -.24, .31)], .042, "Marine")
    k.lamps(trim, (.223, -.987, .483), (.319, 1.221, .631), .074, brake=(.97, .775))
    k.finish(root, body, trim)
