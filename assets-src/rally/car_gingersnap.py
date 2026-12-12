"""Gingersnap | wide-track biscuit sprint coupe with a wafer wing and peppermint roll hoop."""
import math
import rally_common as c
import rally_cars_kit as k

ASSET = "car_gingersnap"
BUDGET = 2500
PAINT = "BA5A18"
FRONT = (-.663, .673, .234, .237)
REAR = (.651, .677, .257, .26)
HIP = (.034, .319)
BONNET = [(-1.072, .281, 1.052, .175, .048), (-.959, .32, 1.141, .3, .074),
          (-.722, .365, 1.043, .39, .103), (-.408, .396, 1.11, .422, .102),
          (-.382, .376, 1.135, .376, .079)]
DECK = [(.36, .405, 1.086, .459, .099), (.637, .433, 1.059, .496, .097),
        (.937, .398, 1.16, .43, .093), (1.019, .365, 1.055, .301, .073)]


def cookie(m):
    # The biscuit faces the nose on the sloping hood.
    def stamp(points, color, h):
        m.panel([(x, -.641-y, .577-y*.20+h) for x, y in points], color, True)
    stamp([(a*.169, b*.169) for a, b in c.circle(16)], "Sugar", 0)
    half = [(0, .144), (.039, .128), (.055, .09), (.042, .051),
            (.113, .062), (.133, .041), (.129, .017), (.058, -.011),
            (.095, -.097), (.078, -.127), (.045, -.132), (0, -.076)]
    stamp(half+[(-x, y) for x, y in half[-2:0:-1]], "Ginger", .004)
    for x, y in ((-.022, .098), (.022, .098), (0, .018), (0, -.026)):
        stamp([(x+.011*u, y+.011*v) for u, v in c.circle(4)], "Sugar", .008)


def wing(m):
    # Shoulder-height hoop with a clear gap to the tail plane.
    path = [(-.296, .42, .59), (-.296, .453, .754), (-.225, .469, .829),
            (.225, .469, .829), (.296, .453, .754), (.296, .42, .59)]
    m.tube(path, .044, "Berry", 'Y', 5)
    for s in k.SIDES:
        m.profile((s*.296, .438, .705), [(-.036, .047), (.036, .047)], "Sugar", 4)
        m.prism([(.943, .448), (1.018, .415), (1.268, .475), (1.136, .478)],
                s*.394, s*.461, "Chrome", 'X')
        m.ball((s*.542, 1.261, .517), (.067, .064, .069), "JellyMint", 10, 3)
    for x in (-.16, 0, .16):
        m.profile((x, .469, .829), [(-.034, .047), (.034, .047)], "Sugar", 4, 'X')
    # Sweep the tips aft, keeping the wafer below the shoulder line.
    def wing_point(x, u, v):
        return x, 1.122+.263*abs(x)+u, .49+.008*abs(x)+v

    for w, d, h, bevel, color in ((.593, .148, .059, .013, "Tan"),
                                  (.595, .152, .018, 0, "Sugar")):
        m.stack([[wing_point(x, u, v) for u, v in c.rounded(d, h, bevel)]
                 for x in (-w, 0, w)], color)
    for s in k.SIDES:
        for i in range(-4, 5):
            m.panel([wing_point(.117*i+s*v*.74+u, v, .032)
                     for u, v in c.rounded(.016, .113, 0)], "Caramel")


def build():
    k.paint(PAINT)
    c.define("Sugar", "FFFCED", .205, coat=.94)
    c.define("JellyMint", "0BDA79", .11, coat=1, glow=.66, alpha=.79)
    c.define("JellyRed", "FF1032", .13, coat=1, glow=.45, alpha=.86)
    root = c.new_root(ASSET)
    k.wheels(root, FRONT, REAR, "slick")
    k.cockpit(root, HIP, "FirSilk", "elf", "Berry", "Claret")
    body, trim = k.Mesh(), k.Mesh()
    for deck in (BONNET, DECK):
        body.loft(deck, "Slot", 2)
    for axle in (FRONT, REAR):
        # Blend the inner edge into the bonnet and return the lip at the sill.
        k.arches(body, axle, .046, 1.848, 12, .012, style="tucked")
    k.sills(body, trim, [(-.407, .565, .585), (-.305, .62, .541),
                         (.295, .62, .535), (.39, .565, .62)], .149, "Chrome")
    k.screen(trim, -.447, .578, .852, .426, .192, "Sugar")
    trim.loft([(-1.103, .171, 1.263, .052, .021), (-1.036, .164, 1.48, .071, .025),
               (-.855, .171, 1.433, .074, .023)], "Rotor")
    trim.panel([(u, -1.076, .272+v) for u, v in c.rounded(.607, .093, .03)], "Claret")
    trim.tube([(.071*i, -1.078, .221-.024*math.cos(i*math.pi/2))
               for i in range(-7, 8)], .021, "Sugar", 'Y', 3)
    k.stripe(trim, [(y, z+h/2) for y, z, w, h, r in BONNET], .246, .064, "Sugar")
    cookie(trim)
    wing(trim)
    trim.tube([(.402*i/8, -.449+.071*(i/8)**2, .611-.025*math.cos(i*math.pi/2))
               for i in range(-8, 9)], .022, "Sugar", 'Z', 3)
    for s in k.SIDES:
        trim.block((s*.573, 0, .166), (.273, .718, .084), "Claret")
        trim.tube([(s*.628, -.332+i*.0415, (.358, .296, .282, .296)[i % 4])
                   for i in range(17)], .029, "Sugar", n=4)
        trim.badge((s*.624, 0, .420), .091, "FirSilk", field="Sugar")
        trim.ball((s*.355, -.818, .528), (.09, .09, .102), "JellyRed", 10, 3)
    trim.block((0, 1.017, .238), (1.085, .083, .072), "Chrome")
    k.lamps(trim, (.414, -1.053, .351), (.395, 1.021, .382), .093)
    k.plate(trim, 1.05, .333, "101")
    k.pipe(root, trim, 1.139, .159)
    k.finish(root, body, trim)
