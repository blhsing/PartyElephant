"""Gingersnap | wide-track biscuit sprint coupe with a wafer targa roof."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_gingersnap"
BUDGET = 2500
PAINT = "B36023"
FRONT = (-.663, .673, .234, .237)
REAR = (.651, .677, .257, .26)
HIP = (.034, .319)
BONNET = [(-1.072, .281, 1.052, .175, .048), (-.959, .32, 1.141, .3, .074),
          (-.722, .365, 1.043, .39, .103), (-.408, .396, 1.11, .422, .102),
          (-.382, .376, 1.135, .376, .079)]
DECK = [(.36, .405, 1.086, .459, .099), (.637, .433, 1.059, .496, .097),
        (.937, .398, 1.16, .43, .093), (1.019, .365, 1.055, .301, .073)]


def build():
    k.paint(PAINT)
    c.define("Sugar", "FFFCED", .205, coat=.94)
    c.define("JellyMint", "0BDA79", .13, coat=1, glow=.45, alpha=.86)
    c.define("JellyRed", "FF1032", .13, coat=1, glow=.45, alpha=.86)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "slick")
    k.cockpit(root, HIP, "FirSilk", "Mint", "Berry", "Claret")
    body, trim = k.Mesh(), k.Mesh()
    for deck in (BONNET, DECK):
        body.loft(deck, "Slot", 2)
    for axle in (FRONT, REAR):
        k.arches(body, axle, .077, 1.65, 8, .069)
    k.sills(body, trim, [(-.407, .565, .585), (-.305, .62, .541),
                         (.295, .62, .535), (.39, .565, .62)], .149, "Chrome")
    k.screen(trim, -.447, .578, .852, .426, .192, "Sugar")
    trim.loft([(-1.103, .171, 1.263, .052, .021), (-1.036, .164, 1.48, .071, .025),
               (-.855, .171, 1.433, .074, .023)], "Rotor")
    trim.panel([(u, -1.076, .272+v) for u, v in c.rounded(.607, .093, .03)], "Claret")
    trim.tube([(.071*i, -1.078, .221-.024*math.cos(i*math.pi/2))
               for i in range(-7, 8)], .021, "Sugar", 'Y', 3)
    k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in BONNET], .246, .064, "Sugar")
    trim.badge((0, -.655, .571), .125, "Berry", 'Z', .2, "Sugar")
    for s in k.SIDES:
        trim.block((s*.573, 0, .166), (.273, .718, .084), "Claret")
        trim.tube([(s*.628, -.332+i*.0415, (.358, .296, .282, .296)[i % 4])
                   for i in range(17)], .029, "Sugar", n=4)
        trim.badge((s*.624, 0, .420), .091, "FirSilk", field="Sugar")
        for y, z, color in ((-.818, .543, "JellyRed"), (.732, .678, "JellyMint")):
            trim.ball((s*.355, y, z), (.077, .077, .085), color, 8, 3)
        # Flying buttresses leave the side windows and avatar opening clear.
        body.stack([[(s*(.374+u), y+v, z) for u, v in c.rounded(.093, d, .03)]
                    for y, z, d in ((.556, .619, .38), (.425, .92, .223),
                                    (.361, 1.14, .168))], "Slot")
        trim.block((s*.421, .858, .724), (.069, .108, .294), "Chrome")
    trim.box((0, .341, 1.155), (.876, .369, .071), "Tan", .031)
    # Crisscross wafer embossing and piped edges.
    for s in k.SIDES:
        trim.tube([(s*.441, .172+i*.043, 1.15-.031*(i % 2)) for i in range(9)],
                  .027, "Sugar")
        for i in range(5):
            x = (i-2)*.149
            trim.panel([(x+s*v*.38+u, .341+v, 1.192)
                        for u, v in c.rounded(.022, .323, 0)], "Caramel")
    trim.stack([[(x, .867+u, .853+v-.19*u) for u, v in c.rounded(.185, .074, .021)]
                for x in (-.777, .777)], "Berry")
    for s in k.SIDES:
        for i in range(3):
            trim.strip([[(s*(.116+.25*i+u*.39+j*.057), .867+u, .853+v-.19*u)
                         for j in k.SIDES] for u, v in ((-.097, -.026), (-.097, .04),
                                                        (.097, .04), (.097, -.026))],
                       "Sugar", reverse=s < 0)
    trim.block((0, 1.017, .238), (1.085, .083, .072), "Chrome")
    k.lamps(trim, (.414, -1.053, .351), (.395, 1.021, .382), .093)
    k.pipe(root, trim, 1.105, .182)
    k.finish(root, body, trim)
