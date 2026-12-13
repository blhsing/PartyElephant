"""Running gear, upholstery and race markings for the three Cars B chassis.

Wheel_FL/FR/RL/RR roll freely about hub-local X. Steer_FL/FR turn the
entire upright through +/-20 degrees about Z at the same hub. Calipers
are on the uprights, never on the spinning rim. All lengths in metres.
"""
from math import cos, sin, pi, tau
import rally_common as c
import rally_deco_kit as deco
from rally_cars_kit import Mesh, SIDES

# (longitudinal station, half track, rolling radius, section width)
FRONT = (-.72, .616, .244, .198)
REAR = (.734, .613, .266, .242)
HIP = (0, .067, .321)
GRIP = (0, -.244, .605)

c.define("CarbonFabric", "202733", .46, .22, .32)
c.define("GraphiteMetal", "414955", .37, .82, .11)
c.define("AnodisedBrass", "F5B544", .29, .81, .36)
c.define("BluePaint", "10314B", .31, .34, .82)
c.define("RubyPaint", "CF0928", .29, .37, .91)
c.define("PinePaint", "006548", .32, .32, .88)
c.define("IvoryPaint", "FFF7DE", .31, .15, .76)
c.define("SeatLeather", "24232D", .59, coat=.14)
c.define("SaddleLeather", "A64D23", .54, coat=.21)
c.define("HarnessFabric", "FA2333", .79, coat=.05)
c.define("FloorPlate", "69717D", .52, .43, .1)
c.define("WinterRubber", "1A1B21", .81, coat=0)
c.define("RubberPrint", "F1E4B8", .68, coat=0)
c.define("TrimDirtStone", "9B8877", .86, coat=0)
c.define("WheelMudStone", "554C44", .61, coat=.09)
c.define("RoadSaltStone", "D3CCB9", .89, coat=0)
# A clear-coated silver finish retains a diffuse highlight in the wheel well.
# Solid metal ORM is reserved for the rotor, barrel and bolt heads.
c.define("BrakeDiscMetal", "B1BAC4", .44, .76, .1)
c.define("RimAnodisedMetal", "8697A9", .31, .73, .26)
c.define("SilverAlloyPaint", "F6FAFF", .245, .37, .91)
c.define("PolishedRimPaint", "FFFFFF", .18, .46, 1.)
c.define("LugMetal", "645743", .27, .77, .27)
c.define("BrakeCaliperPaint", "BA0820", .29, .24, .8)
c.define("BrakeLamp", "FF1025", .14, glow=3.1)
c.define("AmberMarker", "FF780E", .15, glow=2.4)

DARK = "CarbonFabric"
GOLD = "AnodisedBrass"
WHITE = "IvoryPaint"
RED = "RubyPaint"
BLUE = "BluePaint"
METAL = "GraphiteMetal"
TYRE = "WinterRubber"


def manifest(size, exhaust, notes, rim, key=None):
    animated = {}
    for end, (y, x, r, _) in zip("FR", (FRONT, REAR)):
        for side, sign in (("L", 1), ("R", -1)):
            hub = (sign*x, y, r)
            tag = end+side
            animated["Wheel_"+tag] = f"Continuous local X roll at hub {hub}, radius {r} m."
            if end == "F":
                animated["Steer_"+tag] = f"Local Z steering +/-20 degrees at hub {hub}."
    if key:
        animated["Key"] = f"Continuous local Z winding about spindle {key}."
    return {
        "size": size,
        "attach": "Footprint centre on road at Z=0. Forward -Y, driver left +X.",
        "animated": animated,
        "nodes": {"DriverSeat": list(HIP), "Seat": list(HIP),
                  "SteeringGrip": list(GRIP), "Exhaust": list(exhaust)},
        "seat_height": HIP[2], "avatar_scale": 1.0,
        "cockpit_rim_height": rim,
        "cockpit_rim_above_seat": round(rim-HIP[2], 3),
        "notes": notes+" Sockets in Blender XYZ metres. Seat and DriverSeat mark the hips. "
                 "At scale 1.0, offset the avatar's feet origin by its seated hip offset. "
                 "SteeringGrip is the wheel centre. Exhaust points along +Y. "
                 "Rim height is measured above the road beside the hips, including trim."
    }


def lod_manifest(car, size, rim):
    """The distance model shares all sockets but may omit applied piping."""
    return dict(car, detail="LOD", size=size, cockpit_rim_height=rim,
                cockpit_rim_above_seat=round(rim-HIP[2], 3))


def wheel(s, radius, width, alloy, low, spokes):
    m = Mesh()

    def point(depth, r, t):
        return s*depth*width, radius*r*cos(t), radius*r*sin(t)

    n = 12 if low else 16
    profile = [(-.46, 1), (.36, 1), (.5, .83)] if low else [
        (-.43, .941), (.339, .965), (.5, .837), (.5, .631), (-.075, .55)]
    m.stack([[point(d, r, tau*i/n) for i in range(n)] for d, r in profile], TYRE)
    if low:
        m.strip([[point(.519, r, tau*i/12) for r in (.65, .536)]
                 for i in range(12)], "PolishedRimPaint", True, s > 0)
        m.panel([point(.522, .555 if i % 2 else .149, pi*i/spokes)
                 for i in range(2*spokes)], "SilverAlloyPaint", s < 0)
    else:
        # Alternating angled snow lugs. Bury both ends of each root in
        # the tread. The two top edges lie on the rolling circle.
        for i in range(11):
            t = tau*i/11 - pi/2
            skew = 0 if i == 10 else (.074 if i % 2 else -.074)
            m.stack([[point(d*half, r, t+d*skew+edge*arc)
                      for d, edge in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
                     for half, r, arc in ((.371, .916, .179), (.34, 1., .074))], TYRE)
        # Raised JR tyre maker's mark. Reverse reading direction on the far side.
        for origin, poly in ((-.16, [(-3, 5), (3, 5), (3, -3), (1, -5), (-2, -5),
                                     (-4, -3), (-4, -1), (-1, -1), (-1, -2),
                                     (0, -2), (0, 2), (-3, 2)]),
                             (.13, [(-3, -5), (-3, 5), (2, 5), (4, 3), (4, 0),
                                    (2, -1), (5, -5), (1, -5), (-1, -2), (-1, -5)]),
                             (.13, [(-1, 1), (1, 1), (1, 3), (-1, 3)])):
            m.panel([point(.508 if len(poly) > 4 else .513, .747+.015*v,
                           pi/2-s*(origin+.024*u)) for u, v in poly],
                    "RubberPrint" if len(poly) > 4 else TYRE,
                    reverse=(s > 0) == (len(poly) > 4))
        # Open split rim. A polished rolled edge stands proud of the tyre,
        # with a recessed anodised barrel to frame the brakes behind the spider.
        m.stack([[point(d, r, tau*i/n) for i in range(n)]
                 for d, r in ((.46, .648), (.62, .664), (.62, .546))], "PolishedRimPaint")
        # Remove the two temporary end caps so the barrel is open.
        for values in (m.faces, m.colors, m.smooth):
            del values[-2:]
        m.strip([[point(d, .546, tau*i/n) for d in (.62, -.04)]
                 for i in range(n)], "RimAnodisedMetal", True, s > 0)
        for i in range(10):
            t = tau*i/10
            m.dome([point(.621, .599+dr, t+dt) for dr, dt in
                    ((.043, 0), (0, .075), (-.043, 0), (0, -.075))],
                   point(.651, .599, t), "LugMetal", s < 0)

        m.panel([point(.107, .458, tau*i/12) for i in range(12)],
                "BrakeDiscMetal", s < 0)
        # The outer spoke meets the barrel just below the lip. The broad
        # machined face steps back into a deep centre, exposing the rotor
        # between blades even at the oblique broadcast angle.
        sweep = .06 if spokes == 4 else .17
        for i in range(spokes):
            t = tau*(i+.31)/spokes
            m.strip([[point(depth, r, t+a+u) for u in (half, -half)]
                     for depth, r, a, half in ((.34, .135, 0, .49), (.462, .35, .53*sweep, .228),
                                                (.533, .567, sweep, .202))],
                    "SilverAlloyPaint", reverse=s < 0)
            m.panel([point(.112, r, t+u) for r, u in
                     ((.423, .53), (.423, .73), (.353, .62))], TYRE, s < 0)
        m.profile((0, 0, 0), [(s*width*.103, .039), (s*width*.37, .035)], METAL, 5, 'X')
    cap = .54 if low else .37
    m.dome([point(cap, .185, tau*i/8) for i in range(8)],
           (s*(.62 if low else .468)*width, 0, 0),
           GOLD if alloy == GOLD else "PolishedRimPaint", s < 0)
    return m


def wheels(root, frame, alloy, low, spokes):
    for end, (y, x, r, w) in zip("FR", (FRONT, REAR)):
        frame.profile((0, y, r), [(-x, .027), (x, .027)], METAL, 4, 'X')
        for s, side in ((1, "L"), (-1, "R")):
            tag = end+side
            hub = (s*x, y, r)
            parent, pos = root, hub
            if end == "F":
                parent, pos = c.empty("Steer_"+tag, root, hub), (0, 0, 0)
            wheel(s, r, w, alloy, low, spokes).emit("Wheel_"+tag, parent, pos=pos)
            if not low:
                clamp = Mesh()
                # Bridge over the disc edge, leaving clearance under the spokes.
                clamp.stack([[(s*w*d, r*.353+u, .009+v)
                              for u, v in c.rounded(.055, .098, .017)]
                             for d in (.131, .246)], "BrakeCaliperPaint")
                clamp.block((s*.043*w, .052, .015), (.02, .117, .045), METAL)
                clamp.emit("Trim_Caliper_"+tag, parent, pos=pos)
                frame.tube([(s*.285, y-.185, .162), (s*.51, y, r),
                            (s*.292, y+.173, .158)], .019, "Silver", 'Z', 4)


def chassis(m, accent, low):
    m.block((0, -.035, .157), (.742, 1.59, .044), DARK)
    if not low:
        m.panel([(x, y-.13, .182) for x, y in c.rounded(.65, .95, .04)], "FloorPlate")
    for s in SIDES:
        m.tube([(s*x, y, z) for x, y, z in
                ((.299, -1.145, .203), (.294, -.71, .146), (.35, -.33, .13),
                 (.35, .32, .13), (.301, .76, .159), (.299, 1.145, .203))],
               .032, METAL, n=4)
        deco.wire(m, [(s*x, y, .165) for x, y in
                      ((.32, -.347), (.568, -.264), (.59, .221), (.32, .382))],
                  .034, accent, 4 if low else 6)
        # Wraparound bumper ends sit ahead of the steered tyre envelope.
        deco.wire(m, [(x, s*y, .203) for x, y in
                      ((-.605, 1.055), (-.446, 1.138), (.446, 1.138), (.605, 1.055))],
                  .046, DARK, 4 if low else 6)
        if not low:
            for x in (-.317, .317):
                m.profile((x, s*1.138, .203), [(-.039, .05), (.039, .05)], "Silver", 4, 'X')


def cockpit(root, low, leather):
    for name in ("Seat", "DriverSeat"):
        c.empty(name, root, HIP)
    c.empty("SteeringGrip", root, GRIP)
    m = Mesh()
    # Flared wraparound shell, rolled shoulders, separate upholstered cushion.
    m.stack([[(a, y+b, h) for a, b in c.rounded(w, d, .042)]
             for h, y, w, d in ((.182, .224, .546, .216), (.39, .254, .55, .157),
                                (.694, .33, .535, .13), (.81, .35, .394, .095))], DARK)
    m.box((0, .045, .256), (.518, .432, .13), leather, 0 if low else .038, .079)
    m.strip([[(s*w, y, z) for s in (1, -1)] for w, y, z in
             ((.217, .128, .29), (.23, .156, .401), (.203, .246, .692),
              (.162, .291, .793))], leather, reverse=True)
    for s in SIDES:
        if not low:
            m.tube([(s*x, y, z) for x, y, z in
                    ((.219, -.13, .307), (.238, .074, .363), (.221, .165, .487),
                     (.221, .234, .679), (.166, .313, .734))], .056, leather, n=5)
            for i in range(5):
                z = .422+i*.054
                m.panel([(s*.151+u, .153+.309*(z+v-.401), z+v)
                         for u, v in c.rounded(.006, .023, 0)], WHITE)
            m.block((s*.139, -.352, .211), (.081, .105, .061), METAL)
            m.panel([(s*.139+u, -.337-.42*v, .283+v)
                     for u, v in c.rounded(.105, .13, .016)], "FloorPlate", True)
        m.strip([[(s*x+u, y, z) for u in (-.032, .032)] for x, y, z in
                 ((.218, -.047, .32), (.158, .09, .338), (.113, .147, .401),
                  (.094, .237, .693), (.094, .30, .815), (.094, .4, .776))],
                "HarnessFabric")
        if not low:
            m.block((s*.103, .194, .564), (.079, .025, .047), "Silver")
            m.panel([(s*.103+u, .181, .564+v) for u, v in c.rounded(.06, .016, 0)], DARK)
    m.emit("Trim_Bucket", root)
    m = Mesh()
    # Raked wheel, flat bottom, sculpted grips and a dead-centre index tape.
    def local(x, y, z):
        return x, .866*y-.5*z, .5*y+.866*z

    m.tube([local(0, -.34, 0), local(0, 0, 0)], .025, "Silver", n=5)
    if low:
        m.strip([[local(r*a, 0, r*b) for r in (.137, .188)] for a, b in c.circle(12)],
                TYRE, True, True)
    else:
        m.stack([[local(a*(.165+rad*u), rad*v, max(-.142, .165*b)+b*rad*u)
                  for u, v in c.circle(5)] for a, b in c.circle(16)
                 for rad in [.031 if abs(a) > .8 else .023]], TYRE, loop=True)
        m.block(local(0, 0, .165), (.032, .047, .047), RED)
    for t in (0, pi, 1.5*pi):
        m.panel([local(a*cos(t)-b*sin(t), .004, b*cos(t)+a*sin(t))
                 for a, b in ((.015, -.037), (.157, -.02), (.157, .02), (.015, .037))],
                METAL, True)
    m.stack([[local(.049*a, d, .049*b) for a, b in c.circle(8)]
             for d in (-.03, .036)], GOLD)
    m.emit("Trim_Steering", root, pos=GRIP)
    if not low:
        # Instrument binnacle clamps to the column behind the wheel. The dial
        # and telltales face the driver, visible through the open upper half.
        dash = Mesh()
        dash.block((0, -.383, .555), (.308, .062, .135), DARK)
        dash.panel([(u, -.349, .554+v) for u, v in c.rounded(.264, .092, .019)], METAL, True)
        dash.panel([(-.063+.041*a, -.346, .555+.041*b)
                    for a, b in c.circle(12)], TYRE, True)
        dash.panel([(-.07, -.343, .55), (-.041, -.343, .583), (-.056, -.343, .55)], "Bulb")
        for i, color in enumerate(("BulbGreen", "Bulb", "BulbRed")):
            dash.dome([(.021+.039*i+.013*a, -.344, .563+.013*b) for a, b in c.circle(4)],
                      (.021+.039*i, -.333, .563), color, True)
        dash.emit("Trim_Instruments", root)


def pods(body, m, number, accent, low, height, scoop):
    """Flat signwriting faces between the cutbacks for full steering lock."""
    for s in SIDES:
        body.stack([[(s*x, y, z) for x, z in
                     ((.313, .18), (w-.038, .18), (w, .236), (w, h-.06),
                      (w-min(.06, .42*(w-.313)), h), (inner+.024, h+rise), (inner, h+rise-.032))]
                    for y, w, h, rise in ((-.41, .389, height+.034, .012),
                                          (-.282, .552, height, .026),
                                          (.172, .552, height, .05),
                                          (.301, .552, height, .093),
                                          (.431, .398, height+.059, .045))
                    for inner in [.363 if scoop and w > .5 else .313]], "Slot")
        m.strip([[(s*.555, y, z) for y in (-.281, .3)]
                 for z in (.239, .28)], accent, reverse=s < 0)
        # A raked enamel plate with a dark keyline and sign-painted numerals.
        # Reverse the layout as well as the glyphs on the driver's right.
        def decal(outline, depth, ink):
            m.panel([(s*depth, s*u+.20*v, .377+v) for u, v in outline], ink)

        if not low:
            decal(c.rounded(.28, .212, .034), .557, DARK)
        decal(c.rounded(.258, .191, 0 if low else .029), .560, WHITE)
        for i, digit in enumerate(number):
            dx = (i-.5)*.103
            if digit == "1":
                glyph = [(-.039, -.071), (.037, -.071), (.037, -.046),
                         (.018, -.046), (.018, .071), (-.012, .071),
                         (-.044, .045), (-.044, .013), (-.018, .03),
                         (-.018, -.046), (-.039, -.046)]
            else:
                glyph = c.rounded(.091, .142, 0 if low else .021)
                decal([(dx+u, v) for u, v in c.rounded(.031, .086, 0)], .566, WHITE)
            decal([(dx+u, v) for u, v in glyph], .563, BLUE)
        if not low:
            for y in (-.246, .268):
                for z in (.298, height-.088):
                    m.dome([(s*.554, y+.013*a, z+.013*b) for a, b in c.circle(5)],
                           (s*.567, y, z), "Chrome", s < 0)
            # A recessed brake duct in the leading chamfer. The louvres
            # follow its plane, with a dark panel joint along the rear return.
            def vent(t, z, lip):
                return s*(.389+.163*t+lip), -.41+.128*t-lip, z

            m.panel([vent(t, z, .002) for t, z in
                     ((.13, .30), (.8, .267), (.8, .446), (.13, .48))], TYRE, s < 0)
            for i in range(3):
                m.panel([vent(t, .335+i*.044-.05*t+v, .016-.82*v)
                         for t, v in ((.17, 0), (.78, 0), (.78, .015), (.17, .015))],
                        "Silver", s < 0)
            m.panel([(s*.554, .287+u, height/2+.09+v)
                     for u, v in c.rounded(.009, height-.31, 0)],
                    DARK, s < 0)
            # Dzus quarter-turns along the split in the upper return.
            m.strip([[(s*(.544-u), y, height-.048+u) for u in (0, .008)]
                     for y in (-.278, .295)], TYRE, reverse=s > 0)
            for y in (-.206, .214):
                def pin(u, v, lift):
                    return s*(.518+u+lift), y+v, height-.026-u+lift

                m.panel([pin(.014*a, .019*b, .003) for a, b in c.circle(6)],
                        "Chrome", s < 0)
                m.panel([pin(u, v+.58*u, .005) for u, v in c.rounded(.02, .005, 0)],
                        TYRE, s < 0)
            # Wide, swept fans of drying grit behind the tyre. The wet
            # leading band picks up road salt, below the number field.
            for i, (y, h, w) in enumerate(((-.28, .112, .092), (-.226, .071, .101),
                                            (-.17, .05, .106), (-.096, .031, .104),
                                            (-.019, .024, .094), (.057, .035, .139))):
                m.panel([(s*(.557+.00045*i), y+w*u, .237+h*v)
                         for u, v in ((0, .05), (.74, 0), (1.29, .48),
                                      (.98, .53), (1.17, 1), (.19, .64))],
                        "TrimDirtStone", s < 0)
            m.strip([[(s*.56, y, z) for z in (.237, top)]
                     for y, top in ((-.28, .296), (-.197, .263), (-.121, .276),
                                    (.023, .25), (.179, .257), (.252, .24))],
                    "WheelMudStone", reverse=s > 0)
            for y, z, w in ((-.254, .359, .014), (-.207, .328, .011), (.164, .284, .013)):
                m.panel([(s*.562, y+w*(a+.6*b), z+.71*w*b) for a, b in c.circle(4)],
                        "RoadSaltStone", s < 0)
            # Clots of packed powder on the nerf bar.
            m.stack([[(s*(.571+.006*i+r*a), -.269+dy, .193+dz+r*b)
                      for a, b in c.circle(6)] for i, (dy, dz, r) in enumerate((
                          (0, -.003, .012), (.037, .008, .049), (.085, 0, .033),
                          (.126, .004, .041), (.17, -.008, .009)))], "Powder")


def hardware(m):
    # Flush filler in the sloped left rear shoulder of the pod.
    def filler(u, v, d):
        return .475-.763*u+.646*d, .366+.646*u+.763*d, .374+v

    for r, depth, colour in ((.068, .003, TYRE), (.054, .007, "Silver")):
        m.panel([filler(r*a, r*b, depth) for a, b in c.circle(8)], colour)
    m.panel([filler(u, v+.4*u, .01) for u, v in c.rounded(.075, .018, 0)], METAL)

    # Red recovery eye welded to a tab under the rear crash tube.
    m.block((-.197, 1.151, .168), (.046, .075, .066), METAL)
    m.ring((-.197, 1.179, .12), .048, .015, RED, 'Y', 9, 4)
    # A small build-up on the step where the number plate meets the bumper.
    m.stack([[(x, 1.168+r*a, .229+dz+r*b) for a, b in c.circle(6)]
             for x, dz, r in ((.073, 0, .004), (.109, .007, .023), (.142, 0, .015),
                              (.169, 0, .019), (.195, -.006, .005))], "Powder")
    for s in SIDES:
        # Spray hits both bumper returns and fans inward below the lamps.
        for i in range(5):
            x = .387-.046*i
            z = .237+.009*sin(4*i)
            m.panel([(s*(x+u), 1.151+.001*i, z+v) for u, v in
                     ((.01, -.017), (.006, .021), (-.102, .03+.027*cos(i)),
                      (-.069, .007), (-.108, -.011))],
                    "WheelMudStone" if i % 2 else "TrimDirtStone", s > 0)


def arch_crust(m, s, axle, start, span):
    """A pinched roll of churned powder clinging beneath a wheel arch."""
    y, x, r, width = axle
    rows = []
    for i, size in enumerate((.009, .038, .026, .043, .034, .008)):
        t = start+span*i/5
        rows.append([(s*(x+width/2+size*u), y+sin(t)*(r+.053+.84*size*v),
                      r+cos(t)*(r+.053+.84*size*v)) for u, v in c.circle(6)])
    m.stack(rows, "Powder")


def lights(m, low, number):
    m.block((0, 1.101, .284), (.797, .077, .136), METAL)
    for s in SIDES:
        m.dome([(s*.284+u, 1.143, .295+v) for u, v in c.rounded(.176, .068, .016)],
               (s*.284, 1.157, .295), "BrakeLamp", True)
    m.panel([(x, 1.15, .296+z) for x, z in c.rounded(.207, .095, 0)], WHITE, True)
    for i, digit in enumerate(number):
        x = (.5-i)*.065
        m.panel([(x+u, 1.153, .296+v) for u, v in
                 c.rounded(.019 if digit == "1" else .051, .071, 0)], BLUE, True)
        if digit != "1":
            m.panel([(x+u, 1.156, .296+v) for u, v in c.rounded(.019, .042, 0)], WHITE, True)
    if not low:
        for i in range(-3, 4):
            deco.bead(m, (i*.112, -1.181, .212), .021, deco.LIGHTS[i % 4], 5)


def lamp(m, p, r, low, bezel=GOLD):
    x, y, z = p
    n = 6 if low else 10
    m.profile(p, [(-.01, r), (.093, .83*r)], bezel, n, 'Y')
    m.dome([(x+.83*r*a, y-.012, z+.83*r*b) for a, b in c.circle(n)],
           (x, y-.037, z), "Lamp")


def motor(m, low, accent, exhaust):
    """Twin air-cooled heads, crankcase, headers and a shared rolled tailpipe."""
    m.block((0, .688, .335), (.707, .49, .309), METAL)
    for s in SIDES:
        m.block((s*.267, .746, .525), (.26, .314, .284), DARK)
        if low:
            m.block((s*.267, .746, .666), (.273, .322, .081), accent)
        else:
            m.box((s*.267, .746, .666), (.273, .322, .081), accent, 0, .04)
        m.tube([(s*.292, .865, .562), (s*.319, .982, .519),
                (s*.229, 1.055, .445), (0, 1.043, .442)],
               .045, "Chrome", 'Z', 4 if low else 5)
        if not low:
            for i in range(3):
                # Outboard edge and return of each cooling fin.
                m.strip([[(s*x, y, .476+.052*i+v) for v in (.016, 0)]
                         for x, y in ((.21, .601), (.405, .586), (.405, .908),
                                      (.16, .88))], "Silver", reverse=s < 0)
            m.tube([(s*.259, .697, .704), (s*.236, .656, .755),
                    (s*.142, .569, .724), (s*.117, .535, .438)], .018, TYRE)
            m.profile((s*.259, .697, .702), [(-.012, .031), (.035, .028)], WHITE, 6)
    _, outlet, z = exhaust
    m.profile((0, 0, z), [(.88, .058), (1.021, .089), (outlet-.009, .089),
              (outlet-.007, .067), (outlet-.086, .054)], "Chrome", 8 if low else 10, 'Y')
    m.panel([(.06*a, outlet-.057, z+.06*b) for a, b in c.circle(8)], TYRE, True)


def start(asset, paint, low, exhaust, number, accent, alloy, leather, height, spokes=5, scoop=False):
    c.SPECIAL["Slot"] = ("SLOT_BODY", paint, .30, 0, .39, 1.)
    c.set_slot(paint)
    root = c.new_root(asset)
    c.empty("Exhaust", root, exhaust)
    frame, body, trim = Mesh(), Mesh(), Mesh()
    wheels(root, frame, alloy, low, spokes)
    chassis(frame, accent, low)
    frame.emit("Trim_Frame", root)
    cockpit(root, low, leather)
    pods(body, trim, number, accent, low, height, scoop)
    lights(trim, low, number)
    if not low:
        hardware(trim)
    return root, body, trim


def finish(root, body, trim):
    body.emit("Body", root)
    trim.emit("Trim_Coachwork", root)
