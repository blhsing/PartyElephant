"""Clockwork express. Wheel pairs run front to rear, +X first in each pair."""
import rally_common as c

ASSET = "prop_locomotive"
BUDGET = 1800
TRACK_X = 1.235
AXLES = (-2.338, -.329, 2.245)
RADII = (.598, .707, .707)
PAINT = "Enamel"
BOILER = (0, 0, 1.746)
STACK_Y = -2.449


def build():
    root = c.new_root(ASSET)
    wheels = c.Mesh()
    for i, (y, r) in enumerate(zip(AXLES, RADII)):
        wheels.profile((0, y, r), [(-TRACK_X, .134), (TRACK_X, .134)], "Plum", 8, 'X')
        for j, s in enumerate((1, -1)):
            wheel = c.Mesh()
            wheel.profile((0, 0, 0), [(s*d, k*r) for d, k in (
                (-.177, .87), (-.131, 1), (.122, 1), (.184, .848),
                (.221, .658), (.224, .272), (.281, .181))],
                ["Midnight", "Midnight", "Midnight", PAINT, PAINT, "Gold"], 12, 'X')
            # Asymmetric crank pin gives a visible spin cue at race speed.
            wheel.profile((0, 0, r*.464), [(s*.204, .078), (s*.251, .068)], "Gold", 6, 'X')
            wheel.emit("Wheel_"+str(2*i+j+1), root, pos=(s*TRACK_X, y, r))
    wheels.box((0, .052, .801), (2.038, 7.418, .423), "Midnight", .103)
    wheels.box((0, .036, 1.033), (2.042, 7.31, .133), "Gold", .042)
    wheels.emit("Trim_Underframe", root)

    boiler = c.Mesh()
    boiler.profile(BOILER, [(-3.428, .644), (-3.362, .805), (-3.12, .805),
                   (-3.08, .819), (-2.924, .819), (-.472, .819), (-.331, .819),
                   (.861, .819)], ["Gold", "Midnight", "Gold", "Gold", PAINT, "Gold", PAINT],
                   12, 'Y')
    boiler.emit("Trim_Boiler", root, c.PROP_INK)
    fittings = c.Mesh()
    fittings.profile(BOILER, [(-3.561, .368), (-3.488, .553), (-3.403, .574)],
                     ["Midnight", "Gold"], 12, 'Y')
    fittings.star((0, -3.563, 1.746), .323, .076)
    fittings.profile((0, STACK_Y, 0), [(2.392, .394), (2.578, .292), (2.868, .292),
                     (3.094, .506), (3.189, .506), (3.214, .376), (3.019, .244)],
                     ["Gold", "Midnight", "Midnight", "Gold", "Gold", "Plum"], 12)
    c.empty("Exhaust", root, (0, STACK_Y, 3.214))
    fittings.ball((0, -1.179, 2.495), (.394, .394, .409), "Gold", 10, 4)
    for s in (-1, 1):
        fittings.profile((s*.736, 0, 1.11), [(-3.978, .224), (-3.86, .251),
                         (-3.747, .127), (-3.494, .128)], ["Gold", "Midnight", "Midnight"], 8, 'Y')
    fittings.box((0, -3.641, .741), (2.296, .344, .45), PAINT, .075)
    fittings.box((0, 3.781, .782), (2.183, .376, .373), PAINT, .076)
    fittings.emit("Trim_Brass", root)

    cab = c.Mesh()
    cab.box((0, 2.164, 1.394), (2.073, 2.877, .724), PAINT, .111)
    cab.box((0, 2.164, 1.77), (2.192, 3.019, .139), "Gold", .048)
    for s in (-1, 1):
        for y in (.929, 3.406):
            cab.box((s*.868, y, 2.388), (.277, .348, 1.274), PAINT, 0, .072)
    cab.box((0, 2.154, 2.965), (2.332, 3.24, .227), "Gold", .083)
    cab.emit("Trim_Cab", root)
    roof = c.Mesh()
    roof.box((0, 2.154, 3.133), (2.573, 3.501, .264), PAINT, .104, .225, 2)
    roof.emit("Trim_CabRoof", root, c.PROP_INK)
