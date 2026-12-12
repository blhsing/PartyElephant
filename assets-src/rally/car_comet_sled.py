"""Comet Sled | polished runners under a needle-nosed rocket sleigh."""
import rally_common as c
import rally_cars_kit as k

ASSET = "car_comet_sled"
BUDGET = 2500
PAINT = "03BECC"
FRONT = (-.651, .468, .149, .116)
REAR = (.757, .461, .163, .124)
HIP = (.047, .306)
NOSE = [(-1.374, .414, .052, .062, .018), (-1.281, .362, .178, .131, .05),
        (-1.053, .32, .343, .212, .074), (-.617, .332, .697, .341, .109),
        (-.445, .379, .862, .409, .116), (-.369, .369, .886, .387, .114)]
RUNNER = [(-1.081, .551), (-1.165, .52), (-1.19, .431),
          (-1.141, .301), (-1.04, .168), (-.896, .094),
          (-.701, .064), (.816, .064), (1.061, .108), (1.181, .186)]
ENGINE = [(.399, .224), (.622, .321), (.911, .32), (1.027, .271),
          (1.11, .193), (1.292, .269), (1.353, .269), (1.356, .213), (1.186, .129)]


def build():
    k.paint(PAINT)
    c.define("Walnut", "84371A", .39, coat=.62)
    c.define("Jet", "76EFFF", .18, glow=4.8)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "runner")
    k.cockpit(root, HIP, "Claret", "Enamel", "Cream", "Hide")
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
        trim.tube([(s*.581, y, z+.049) for y, z in RUNNER[4:]], .014, "GoldMetal")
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
    k.bells(trim, .581, -1.089, .568, .069)
    # Swept dorsal fin, with a gold shooting star on both faces.
    body.prism([(.503, .721), (.832, .91), (1.255, 1.164),
                (1.309, 1.152), (1.132, .619), (.888, .563)], -.047, .047, "Slot", 'X')
    for s in k.SIDES:
        trim.badge((s*.048, 1.087, .902), .115, "GoldMetal", field="Marine")
        trim.panel([(s*.052, y, z) for y, z in ((.658, .741), (.988, .846),
                    (1.02, .914))], "Cream", s < 0)
    trim.profile((0, 0, .489), ENGINE,
                 ["Marine", "Marine", "Silver", "Rotor", "Chrome", "GoldMetal",
                  "GoldMetal", "Rotor"], 12, 'Y')
    trim.profile((0, 1.213, .489), [(-.025, .137), (.023, .139)], "Jet", 12, 'Y')
    c.empty("Exhaust", root, (0, 1.362, .489))
    trim.block((0, .934, .763), (.394, .062, .063), "Chrome")
    for s in k.SIDES:
        trim.tube([(s*.283, -.777, .374), (s*.452, -.572, .37),
                   (s*.482, -.24, .31)], .042, "Marine")
    k.lamps(trim, (.302, -.813, .397), (.319, 1.221, .631), .074, brake=(.97, .775))
    k.finish(root, body, trim)
