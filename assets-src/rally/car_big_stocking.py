"""Big Stocking | high-clearance monster with rolled cuff and sewn-on toe."""
import rally_common as c

ASSET = "car_big_stocking"
BUDGET = 2500
FRONT = (-.75, .751, .482, .364)
REAR = (.728, .756, .513, .383)
HIP = (.175, .962)
WOOL = "Red"
CUFF = "Snow"


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR, "Gold", chunky=True)
    c.cockpit(root, HIP, (1.232, .647), WOOL, .436)
    frame = c.Mesh()
    frame.box((0, 0, .574), (1.016, 2.205, .255), "Midnight", .07, .186)
    frame.cyl((0, 1.121, .647), .132, .221, "Plum", 'Y')
    frame.emit("Trim_Chassis", root)

    # Red slipper below the paintable knitted panel. Toe kicks up at the nose.
    sock = c.Mesh()
    sock.loft([(-1.262, .926, .537, .262, .108), (-1.195, .916, .87, .513, .196),
               (-1.025, .893, 1.09, .636, .238), (-.934, .853, 1.077, .526, .23),
               (-.844, .777, 1.01, .321, .14)], WOOL, 2)
    sock.box((0, .018, .71), (1.043, 1.967, .247), WOOL, .092, .154)
    sock.loft([(.62, .991, 1.035, .699, .141), (.861, .976, 1.101, .678, .168),
               (1.08, .886, 1.056, .536, .225), (1.166, .855, .748, .322, .141)],
              WOOL, 2)
    sock.emit("Trim_Stocking", root, c.CAR_INK)

    knit = c.Mesh()
    knit.loft([(-1.054, .942, 1.047, .551, .164), (-.807, .929, 1.09, .498, .159),
               (-.319, .953, 1.079, .449, .132), (-.183, 1.037, 1.042, .55, .108)],
              "Slot", 2)
    for s in (-1, 1):
        knit.box((s*.441, .243, 1.014), (.239, .973, .563), "Slot", .066)
    knit.loft([(.607, 1.20, 1.076, .326, .107), (.827, 1.18, 1.102, .326, .103),
               (1.049, 1.082, 1.04, .246, .087)], "Slot")
    knit.emit("Body", root, c.CAR_INK)

    wool = c.Mesh()
    # Wrapped band, open all the way to the seat cushion.
    wool.stack([[(x, y+.183, z) for x, y in c.rounded(w, d, r, 2)]
                for w, d, r, z in (
                    (1.043, .882, .163, 1.227), (1.167, .979, .168, 1.296),
                    (1.157, .972, .165, 1.434), (1.059, .899, .147, 1.494),
                    (.762, .746, .128, 1.494), (.711, .69, .095, 1.424),
                    (.747, .742, .117, 1.227))], CUFF, loop=True)
    wool.emit("Trim_Cuff", root, .021)
    trim = c.Mesh()
    for s in (-1, 1):
        trim.ball((s*.296, -1.224, .955), (.119, .092, .118), "Lamp", 8, 3)
        # Duplicate stitches form three chunky Vs down each side.
        for y in (-.021, .224, .469):
            for direction in (-1, 1):
                trim.stack([[(s*(.563+u), y+direction*(.01+t*.075)+v, .976+t*.103)
                             for u, v in c.rounded(.041, .059, 0)] for t in (0, 1)],
                           CUFF)
    trim.emit("Trim_Stitches", root)
