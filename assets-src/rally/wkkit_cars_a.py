"""Running gear and fittings for the open Jingle Rally cars. Metres, front -Y.

Wheel_FL/FR/RL/RR spin freely around local X at their hubs. Steer_FL/FR
turn around local Z at the front hubs, recommended travel +/- 22 degrees.
Calipers follow the uprights, never the spinning wheels.
"""
from math import cos, sin, pi, tau
import rally_common as c
import rally_cars_kit as cars
import rally_deco_kit as deco
from rally_props_kit import Mesh as Details

SIDES = (-1, 1)
DARK = "CarbonFabric"
METAL = "AnodisedMetal"
WHITE = "PaintIvory"
GOLD = "ChampagneMetal"
RED = "PaintCrimson"
GREEN = "PaintSpruce"
# Height of the painted side pod at the driver's hip, relative to the cushion.
RIM_RISE = .210


class Mesh(cars.Mesh, Details):
    """Use the car kit's open foil and tubing with the prop kit's fittings."""


def finishes(color):
    c.SPECIAL["Slot"] = ("SLOT_BODY", color, .30, 0, .38, 1.)
    c.set_slot(color)
    c.define(DARK, "17202B", .54, .14, .12)
    c.define(METAL, "394353", .36, .78, .15)
    c.define(GOLD, "EFAC42", .28, .84, .22)
    c.define(WHITE, "FFF1CD", .32, .18, .72)
    c.define(RED, "C90924", .29, .30, .78)
    c.define(GREEN, "00634A", .31, .29, .71)
    c.define("BrakeMetal", "A3A9B2", .42, .68, 0)
    c.define("RimMetal", "515E70", .31, .78, .09)
    c.define("CaliperPaint", "FF2810", .3, .19, .62)
    c.define("TreadLead", "404044", .86, coat=0)
    c.define("TyreWall", "191C21", .76, coat=0)
    c.define("TrimDirtStone", "B29C82", .89, coat=0)
    c.define("WetDirtStone", "6D5B4F", .58, coat=.08)
    c.define("SaltStone", "C3BCAB", .9, coat=0)
    c.define("SeatLeather", "2C2022", .56, coat=.12)
    c.define("SaddleLeather", "AE4C27", .50, coat=.15)
    c.define("WebFabric", "EF1632", .69, coat=.05)
    c.define("ClearLamp", "FFF4CF", .15, glow=2)
    c.define("StopLens", "FF0821", .13, glow=2.7)
    c.define("AmberLens", "FF870D", .12, glow=2.8)


def grip(hip):
    y, h = hip
    return (0, y-.328, h+.277)


def manifest(size, hip, outlet, notes):
    nodes = {"DriverSeat": [0, *hip], "Seat": [0, *hip],
             "SteeringGrip": [round(i, 4) for i in grip(hip)], "Exhaust": list(outlet)}
    animation = {"Wheel_"+end: "Spin freely on local X at hub."
                 for end in ("FL", "FR", "RL", "RR")}
    for side in ("FL", "FR"):
        animation["Steer_"+side] = "Steer about hub on local Z, +/-22 degrees."
    rim = round(hip[1]+RIM_RISE, 3)
    return {"size": size, "attach": "Footprint centre on road, forward -Y, up Z.",
            "animated": animation, "nodes": nodes, "seat_height": hip[1],
            "cockpit_rim_height": rim, "avatar_scale": 1.0,
            "notes": f"{notes} Sockets in Blender XYZ metres. Seat = DriverSeat at "
                     f"{hip[1]} m. SteeringGrip = {nodes['SteeringGrip']}. "
                     f"Painted cockpit rim beside the hips is {rim} m above the road "
                     f"({RIM_RISE} m above the cushion), excluding applied trim. "
                     "Align seated hips here at scale 1.0, facing -Y. "
                     "Place the foot origin at DriverSeat minus the seated hip offset. "
                     "Hands flank SteeringGrip by 0.15 m. Exhaust faces +Y."}


def wheel(s, radius, width, alloy, low):
    """Section dimensions are fractions of tread width and rolling radius.

    The disc runs at -0.13 widths, the caliper ends at +0.025, and the
    spokes start at +0.08. The outer flange stands proud at +0.59.
    """
    m = Mesh()
    n = 12 if low else 16

    def p(d, r, a):
        return s*d*width, radius*r*cos(a), radius*r*sin(a)

    def circle(d, r, count=n):
        return [p(d, r, tau*i/count) for i in range(count)]

    if low:
        m.stack([circle(-.44, 1), circle(.36, 1), circle(.50, .83)], "TyreWall")
        m.strip([[p(.59, .565, a), p(.51, .69, a)]
                 for a in (i*tau/n for i in range(n))], "Silver", True, s < 0)
        m.panel([p(.556, .59 if i%3 else .17, i*tau/15)
                 for i in range(15)], alloy, s < 0)
        m.dome(circle(.557, .173, 8), p(.609, 0, 0), METAL, s < 0)
        return m

    # The barrel meets the inboard cap. Leave the outboard mouth open
    # behind the protective bead, so no tyre face masks the brake rotor.
    section = [(-.46, .83), (-.332, .957), (.323, .957), (.449, .899),
               (.532, .833), (.512, .738), (.55, .696)]
    m.stack([circle(d, r) for d, r in section], "TyreWall")
    for attr in (m.faces, m.colors, m.smooth):
        attr.pop()
    # Stagger the shoulders. Every other block turns further down the side,
    # with a deep transverse groove before the next block. ICE stays clear.
    for i in range(12):
        a = tau*i/12+.107
        shoulder = (.467, .547, .874) if i%2 else (.409, .516, .891)
        crown, edge, drop = shoulder
        m.stack([[p(d, r, a+b+t) for d, r, b in
                  ((-.443, .846, -.064), (-.355, 1, -.064),
                   (crown, 1, .064), (edge, drop, .09))]
                 for t in (-.171, .171)], "TreadLead")
    glyphs = [[(.25, 0), (1.5, 0), (1.5, 4), (.25, 4)],
              [(0, 0), (3, 0), (3, 1), (1, 1), (1, 3), (3, 3), (3, 4), (0, 4)],
              [(0, 0), (3, 0), (3, .85), (1, .85), (1, 1.6), (2.6, 1.6),
               (2.6, 2.4), (1, 2.4), (1, 3.15), (3, 3.15), (3, 4), (0, 4)]]
    for start, outline in zip((-5, -2, 2), glyphs):
        m.panel([p(.542, .743+.027*v, pi/2-s*.058*(start+u))
                 for u, v in outline], WHITE)

    # Separate machined flange and darker inner barrel give a hard highlight
    # at the mouth. Sweep from the back towards the viewer along the bore.
    angles = [i*tau/n for i in range(n)]
    m.strip([[p(-.46, .55, a), p(.59, .573, a)] for a in angles],
            "RimMetal", True, s < 0)
    m.strip([[p(.59, .573, a), p(.55, .696, a)] for a in angles],
            "Silver", True, s < 0)
    for i in range(10):
        a = tau*i/10
        m.dome([p(.576, r, a+b) for r, b in
                ((.602, 0), (.635, -.054), (.668, 0), (.635, .054))],
               p(.609, .635, a), METAL, s < 0)
    m.panel(circle(-.13, .489), "BrakeMetal", s < 0)
    m.panel(circle(-.115, .289, 8), METAL, s < 0)
    for i in range(5):
        # The root dives towards the axle, exposing the barrel between arms.
        a = tau*(i+.5)/5
        m.stack([[p(depth+d, r, a+b*span+twist) for d, b in
                  ((0, 0), (.112, -.86), (.112, .86))]
                 for depth, r, span, twist in ((.08, .116, .47, 0),
                                               (.306, .585, .113, .123))], alloy)
    m.dome(circle(.208, .177, 10), p(.268, 0, 0), METAL, s < 0)
    m.panel(circle(.277, .083, 6), "Chrome", s < 0)
    return m


def running_gear(root, axles, alloy, low):
    frame = Mesh()
    for end, (y, x, r, w) in zip("FR", axles):
        frame.profile((0, y, r), [(-x, .035), (x, .035)], METAL, 4, 'X')
        for s, side in ((1, "L"), (-1, "R")):
            suffix = end + side
            parent, hub = root, (s*x, y, r)
            if end == "F":
                parent = c.empty("Steer_"+suffix, root, hub)
                hub = (0, 0, 0)
            wheel(s, r, w, alloy, low).emit("Wheel_"+suffix, parent, pos=hub)
            if not low:
                brake = Mesh()
                # Match each disc diameter and stop just short of the spoke backs.
                brake.prism([(r*a, r*b) for a, b in ((.265, .182), (.282, -.134),
                             (.463, -.162), (.525, .018), (.465, .227), (.344, .262))],
                            -s*w*.19, s*w*.025, "CaliperPaint", 'X')
                brake.emit("Trim_Caliper_"+suffix, parent, pos=hub)
                frame.tube([(s*.252, y-.174, .181), (s*(x-w*.51), y, r),
                            (s*.252, y+.174, .181)], .024, "Silver", 'Z', 4)
    frame.emit("Trim_Suspension", root)


def cockpit(root, hip, hide, low):
    y, h = hip
    for name in ("Seat", "DriverSeat"):
        c.empty(name, root, (0, y, h))
    c.empty("SteeringGrip", root, grip(hip))
    m = Mesh()
    # A raked shell wraps the ribs, narrowing at the headrest. Coordinate
    # origin is on the cushion, so both avatar sockets work with either LOD.
    m.stack([[(x, cy+dy, z) for x, dy in c.rounded(w, .11, .04)]
             for z, cy, w in ((-.074, .179, .50), (.264, .227, .555),
                              (.395, .247, .419), (.444, .255, .304))], hide)
    m.box((0, -.027, -.047), (.492, .453, .094), hide, 0, .078)
    if not low:
        m.block((0, 0, -.118), (.417, .329, .067), METAL)
    # Cowl ties the nose to both sills. Gauges face back towards the driver.
    m.stack([[(u, d, .095+v) for u, v in c.rounded(w, .234, .044)]
             for d, w in ((-.504, .672), (-.397, .699))], DARK)
    for s in SIDES:
        m.stack([[(s*x, cy, z) for x, z in ((.18, -.05), (.27, -.05),
                  (.269, top), (.212, top+.032))] for cy, top in
                 ((-.215, .01), (.118, .123), (.19, .265))], hide)
        m.strip([[(s*(x+u), d, z) for u in (-.031, .031)] for x, d, z in (
            (.118, .223, .405), (.122, .18, .389), (.135, .159, .234),
            (.097, .112, .019), (.031, -.054, .014))], "WebFabric", reverse=s > 0)
        # Lap webbing meets the shoulder straps under the quick release.
        m.strip([[(s*x, d+v, z) for v in (-.026, .026)] for x, d, z in (
            (.027, -.061, .009), (.175, -.031, .009), (.227, -.024, .08))],
            "WebFabric", reverse=s > 0)
        if not low:
            m.block((s*.133, .164, .286), (.084, .021, .047), METAL)
            m.panel([(s*.133+u, .146, .286+v)
                     for u, v in c.rounded(.06, .015, 0)], "Silver", True)
            for j in range(5):
                z = .072+.059*j
                m.panel([(s*(.176+u), .126+.148*(z+v), z+v)
                         for u, v in c.rounded(.009, .025, 0)], WHITE, s < 0)
            m.rod((s*.13, -.452, -.16), (s*.13, -.41, .007), .016, "Silver", 3)
            m.block((s*.13, -.398, -.047), (.091, .032, .078), "BrakeMetal")
            for j in range(2):
                m.panel([(s*.13+u, -.379, -.064+j*.032+v)
                         for u, v in c.rounded(.078, .012, 0)], "Rubber", True)
    m.profile((0, -.059, .024), [(-.014, .06), (.017, .049)], "Silver", 6)
    m.panel([(.034*u, -.059+.034*v, .043) for u, v in c.circle(6)], RED)
    m.rod((0, -.53, -.112), (0, -.328, .277), .026, METAL, 4)
    # Tilted three-spoke wheel with rubber grips and a top centre marker.
    def rim(x, z, d=0):
        return x, -.328-.6*z+.8*d, .277+.8*z+.6*d
    n = 10 if low else 16
    if low:
        m.strip([[rim(a*r, b*r) for r in (.135, .18)]
                 for a, b in c.circle(n)], "Rubber", True, True)
    else:
        # Thicker thumb rests at 3 and 9, a centre stripe at 12.
        m.stack([[rim(a*(.157+u*r), b*(.157+u*r), v*r)
                  for u, v in c.circle(4)] for a, b in c.circle(n)
                 for r in [.019+.014*a**6]],
                ["SeatLeather" if i%8 in (2, 3, 4, 5) else "Rubber"
                 for i in range(n)], loop=True)
        m.panel([rim(x, z+.156, .026) for x, z in c.rounded(.024, .041, 0)], GOLD, True)
        # Splined quick-release collar on the column side of the spoke plate.
        m.stack([[rim(r*u, r*v, d) for u, v in c.circle(6)]
                 for d, r in ((-.061, .035), (-.018, .061), (.009, .058))], GOLD)
    for a in (.16, pi-.16, 1.5*pi):
        m.panel([rim(r*cos(a)-t*sin(a), r*sin(a)+t*cos(a))
                 for r, t in ((.019, -.034), (.155, -.019), (.155, .019), (.019, .034))],
                "Silver", True)
    m.dome([rim(.047*a, .047*b, .012) for a, b in c.circle(8)],
           rim(0, 0, .034), RED, True)
    if not low:
        # Recessed, bright-edged instruments and three shift lights.
        for s in SIDES:
            for d, r, mat in ((-.394, .061, "Silver"), (-.391, .051, METAL)):
                m.panel([(s*.206+r*u, d, .115+r*v)
                         for u, v in c.circle(8)], mat, True)
            m.panel([(s*(.206+u), -.388, .115+v) for u, v in
                     ((-.009, -.003), (.006, -.008), (.027, .034))], "Bulb", s > 0)
        for i, mat in enumerate(("BulbGreen", "Bulb", "BulbRed")):
            m.bead(((i-1)*.039, -.393, .18), .012, mat, 4)
    m.emit("Trim_Cockpit", root, pos=(0, y, h))


def number(m, side, x, y, z, number, low):
    """Italic racing numerals over a contrasting enamel field."""
    def decal(points, relief, mat):
        m.panel([(side*(x+relief), y+side*u, z+v) for u, v in points], mat)
    if not low:
        decal(c.rounded(.346, .237, .057, 2), 0, DARK)
    decal(c.rounded(.316, .21, .045), .006, WHITE)
    for i, digit in enumerate(number):
        centre = (i-(len(number)-1)/2)*.089
        def stamp(shape, d, mat):
            decal([(centre+u+.18*v, v) for u, v in shape], d, mat)
        if digit == "1":
            stamp([(-.019, -.077), (.024, -.077), (.024, .077), (-.008, .077),
                   (-.048, .049), (-.046, .014), (-.019, .029)], .009, DARK)
        else:
            width = .087 if digit == "0" else .123
            stamp(c.rounded(width, .156, .019), .009, DARK)
            for v in ((0,) if digit == "0" else (-.035, .035)):
                stamp([(a, b+v) for a, b in c.rounded(width-.064,
                       .088 if digit == "0" else .034, 0)], .012, WHITE)


def paint_panels(body, low):
    """Keep each broad, planar sheet on a single box-projection axis.

    Curved returns, small fillets and compound bends retain shared normals.
    The area cutoff also leaves the slender cycle wings smoothly shaded.
    """
    for i, face in enumerate(body.faces):
        if len(face) != 4:
            continue
        a, b, c0, d = (body.verts[j] for j in face)
        ab, ac, ad = [tuple(t-u for t, u in zip(p, a)) for p in (b, c0, d)]
        n = cars.cross(ab, ad)
        area = sum(q*q for q in n)**.5
        if area < (.09 if low else .058):
            continue
        # Aprons facing the ground and the inner faces of the frame are
        # in shadow. Reserve hard-edge splits for the visible skin.
        if n[2] < -.4*area or (a[0]+b[0]+c0[0]+d[0])*n[0] < -.001*area:
            continue
        # Allow at most one millimetre of twist across a whole panel.
        if abs(sum(x*y for x, y in zip(n, ac))) <= .001*area:
            body.smooth[i] = False


def bonnet(body, m, sections, low, steps=2):
    """Separate the removable hood from the scuttle with a recessed gasket."""
    if low:
        body.loft(sections, "Slot")
        return
    y, z, w, h, r = sections[-2]
    body.loft([*sections[:-2], (y-.006, z, w, h, r)], "Slot", steps)
    body.smooth[-1] = False
    body.loft([(y+.006, z, w, h, r), sections[-1]], "Slot", steps)
    body.smooth[-2] = False
    m.strip([[(u, y+d, z+v) for d in (-.006, .006)]
             for u, v in c.rounded(w-.009, h-.009, r-.004, steps)],
            DARK, True)


def spray(m, point, width, height, count, reverse=False):
    """Wet lower edge and overlapping, swept-back fans of lighter road grit."""
    wet = []
    for i in range(count):
        t = i/(count-1)
        x = (t-.5)*width
        r = width*.77/(count-1)
        # Strongest at the wheel returns, with the centre below the race plate.
        h = height*((1, .64, .5, .61, .47, .83)[i] if count == 6 else
                    (.87, .61, 1)[i])
        wet.append([point(x*1.16, v, .006) for v in (0, h*.61)])
        m.panel([point(x+r*(u+.39*v), h*(.49+.5*v), .003+.001*(i%2))
                 for u, v in c.circle(6, pi/6)], "TrimDirtStone", reverse)
        if count == 6 and i in (0, 1, 4):
            m.panel([point(x+r*(.32*u+.41), h+.013*v, .007)
                     for u, v in c.circle(4)], "SaltStone", reverse)
    m.strip(wet, "WetDirtStone", reverse=not reverse)


def sill_snow(m, s, width, y, base):
    """A thin, scalloped roll caught on the lower chassis rail."""
    rows = []
    for i, r in enumerate((.007, .028, .019, .022, .014, .03, .008)):
        x = s*(width+.019+.005*i)
        z = base+.004*cos(i*3)
        rows.append([(x+r*u, y-.266+.084*i, z+.85*r*v)
                     for u, v in c.circle(5)])
    m.stack(rows, "Powder")


def splash_guards(m, axles):
    """Short swept rubber flaps behind the wheels with an inboard fixing tab."""
    for y, track, r, w in axles:
        for s in SIDES:
            def at(x, z, relief=0):
                return s*x, y+r+.04-.16*z+relief, r+z

            # Keep the rubber behind the tyre throughout the steering sweep.
            m.panel([at(x, z) for x, z in
                     ((.299, .135), (track+.54*w, .135), (track+.49*w, -.139),
                      (track-.47*w, -.139), (track-.51*w, .091), (.299, .091))],
                    "Rubber", s < 0)
            for u, z, a, b, d, color in (
                    (-.12, -.048, .34, .077, .003, "TrimDirtStone"),
                    (.21, -.075, .29, .061, .006, "WetDirtStone")):
                m.panel([at(track+w*(u+a*(p+.21*q)), z+b*q, d)
                         for p, q in c.circle(6, pi/6)], color, s > 0)


def holly(m, y, z, size):
    """Enamel leaves against the radiator, with three domed berries."""
    for s in SIDES:
        m.panel([(s*a*size, y, z+b*size) for a, b in
                 ((0, 0), (.52, -.04), (.45, .1), (.83, .14), (.74, .25),
                  (1, .54), (.54, .45), (.48, .6), (.24, .34), (.19, .45))],
                GREEN, s < 0)
    for a, b in ((-.14, 0), (.14, 0), (0, .22)):
        m.dome([((a+.164*u)*size, y-.002, z+(b+.164*v)*size)
                for u, v in c.circle(6)], (a*size, y-.026, z+b*size), RED)


def crust(m, path, scale=1):
    """A thick, irregular roll along a wet wheel-opening return, ends tucked in."""
    rows = []
    for (x, y, z), r in zip(path, (.009, .032, .025, .037, .008)):
        rows.append([(x+scale*r*u, y, z+scale*r*v) for u, v in c.circle(6)])
    m.stack(rows, "Powder")
    m.strip([[(x+scale*(.014 if x > 0 else -.014), y, z+scale*d)
              for d in (-.029-.008*sin(4*i), -.011)]
             for i, (x, y, z) in enumerate(path)],
            "TrimDirtStone", reverse=path[0][0] > 0)


def pods(body, m, hip, width, number_text, accent, low, step_height):
    y, h = hip
    z = h+.031
    rim = RIM_RISE-.031
    for s in SIDES:
        stations = [(-.428, .363, .223), (-.298, width, rim),
                    (.25, width, rim), (.394, .402, .255)]
        body.stack([[(s*x, y+t, height) for x, height in
                     ((.314, h-.151), (w, h-.151), (w, z+d-.04),
                      (w-.037, z+d), (.314, z+d))]
                    for t, w, d in stations], "Slot")
        number(m, s, width+.003, y-.02, z, number_text, low)
        m.strip([[(s*(w+.003), y+t, z+j) for j in (.111, .137)]
                 for t, w, d in stations], accent, reverse=s > 0)
        m.tube([(s*.289, y-.418, h-.168), (s*width, y-.265, h-.161),
                (s*(width+.029), y+.238, h-.161), (s*.285, y+.41, h-.168)],
               .038, METAL, 'Z', 4)
        if low:
            continue
        # Recessed inlet, sponsor star and two trailing speed flashes.
        m.panel([(s*(width+.006), y-.233+u, z+v)
                 for u, v in c.rounded(.092, .186, .023)], DARK, s < 0)
        for i in (-1, 1):
            m.panel([(s*(width+.009), y-.233+u, z+.033*i+v)
                     for u, v in c.rounded(.078, .013, 0)], METAL, s < 0)
        m.glint((s*(width+.008), y+.196, z+.039), .05, GOLD, 'X', 5)
        for i in range(2):
            m.panel([(s*(width+.011), y+.193+u, z-.04-.041*i+v+.28*u)
                     for u, v in c.rounded(.082, .021, 0)], accent, s < 0)
        for t in (-.29, .242):
            # Return the panel shut line over the bevel and onto the top.
            m.strip([[(s*x, y+t+v, z+a) for v in (-.005, .005)]
                     for x, a in ((width+.002, -.173), (width+.002, .141),
                                  (width-.036, .181), (.317, .181))],
                    DARK, reverse=s < 0)
            x = s*(width-.071)
            cy = y+t*.86
            m.dome([(x+u*.019, cy+v*.019, z+.181) for u, v in c.circle(6)],
                   (x, cy, z+.189), "Chrome")
            m.panel([(x+u, cy+v+.36*u, z+.1895)
                     for u, v in c.rounded(.026, .005, 0)], DARK)
        spray(m, lambda u, v, d: (s*(width+d), y-.028+u, z-.172+v),
              .407, .154, 6, s < 0)
        sill_snow(m, s, width, y, max(h-.133, step_height+.006))
    if not low:
        # Flush filler neck on the right-hand tank and a folding pull tab.
        p = (-.407, y+.066, z+.18)
        m.profile(p, [(0, .051), (.013, .045)], "Chrome", 8)
        m.block((p[0], p[1], p[2]+.017), (.062, .014, .012), METAL)


def chassis(root, hip, axles, outlet, low):
    m = Mesh()
    y, h = hip
    front, rear = axles[0][0], axles[1][0]
    m.block((0, y-.034, h-.167), (.72, 1.036, .055), "DiamondPlate")
    for s in SIDES:
        m.tube([(s*.21, front-.227, .192), (s*.295, front, .17),
                (s*.317, y+.23, .157), (s*.287, rear, .195),
                (s*.344, 1.114, .169)], .042, METAL, n=4)
    # Bumper returns bolt to the rails inboard of the rear contact patches.
    m.tube([(-.325, 1.026, .169), (-.445, 1.089, .16), (-.426, 1.143, .16),
            (.426, 1.143, .16), (.445, 1.089, .16), (.325, 1.026, .169)],
           .05, "Silver", 'Z', 4 if low else 5)
    if not low:
        for s in SIDES:
            m.rod((s*.31, y-.24, .16), (s*.31, y+.17, h-.141), .023, GOLD, 5)
    m.emit("Trim_Chassis", root)
    c.empty("Exhaust", root, outlet)


def powertrain(m, hip, outlet, low):
    """Air cooled single, finned head, air cleaner, curved header and silencer."""
    start = hip[0]+.39
    y = (start+1.02)/2
    m.block((0, y, .308), (.64, 1.05-start, .273), METAL)
    m.block((-.059, y, .476), (.361, .32, .228), DARK)
    m.box((-.059, y, .609), (.369, .304, .076), RED, 0, .061)
    if not low:
        # Four raised louvre blades over dark intake slots.
        for j in range(4):
            cy = y-.096+.064*j
            m.strip([[(x, cy+d, z) for x in (-.146, .028)]
                     for d, z in ((-.024, .649), (.01, .669), (.016, .649))],
                    METAL)
            m.panel([(-.059+u, cy+.018+v, .65)
                     for u, v in c.rounded(.17, .018, 0)], DARK)
        for i in range(3):
            m.block((-.059, y, .449+.052*i), (.399, .359, .018), "BrakeMetal")
        for x in (-.18, .062):
            for dy in (-.095, .095):
                m.dome([(x+u*.018, y+dy+v*.018, .647) for u, v in c.circle(5)],
                       (x, y+dy, .659), "Chrome")
        m.profile((.253, y, .496), [(-.152, .085), (.093, .118), (.154, .099)],
                  "Rubber", 8, 'Y')
        m.profile((.253, y, .496), [(.072, .119), (.105, .119)], GOLD, 8, 'Y')
        m.tube([(-.24, y, .548), (-.336, y+.024, .502), (-.345, .963, .407),
                (-.216, 1.002, .34), (0, .98, .318)], .046, "Chrome", 'Z', 5)
    if low:
        # Keep the bright lip and dark bore in the rear chase view.
        m.profile(outlet, [(-.305, .08), (0, .06), (.0005, .044)], "Chrome", 7, 'Y')
        m.panel([(.045*u, outlet[1]+.001, outlet[2]+.045*v)
                 for u, v in c.circle(7)], DARK, True)
        return
    m.profile(outlet, [(-.305, .074), (-.103, .09), (-.038, .056),
                       (0, .059), (.001, .046), (-.041, .043)],
              [METAL, METAL, "Chrome", "Chrome", DARK], 10, 'Y')


def tail(m, x, y, z, number_text, low):
    m.block((0, y-.042, z), (2*x+.159, .082, .145), DARK)
    for s in SIDES:
        m.dome([(s*x+u, y+.003, z+v) for u, v in c.rounded(.158, .083, .021)],
               (s*x, y+.031, z), "StopLens", True)
    if not low:
        cars.plate(m, y+.004, z, number_text)
        for s in SIDES:
            spray(m, lambda u, v, d: (s*(x-.042+u), y+d, z-.071+v),
                  .145, .064, 3, s > 0)
        # A forged recovery eye exits the rear cross tube beside the silencer.
        m.rod((-.236, 1.14, .16), (-.236, 1.168, .208), .022, METAL, 4)
        m.ring((-.236, 1.168, .25), .048, .015, RED, 'Y', 8, 3)


def lamps(m, x, y, z, r, low):
    for s in SIDES:
        n = 8 if low else 12
        m.profile((s*x, y, z), [(-.004, r), (r*1.1, r*.62)], "Chrome", n, 'Y')
        m.dome([(s*x+r*.855*a, y-.007, z+r*.855*b) for a, b in c.circle(n)],
               (s*x, y-.032, z), "ClearLamp")


def lights(m, path, low):
    """A wired string of alternating jewel lamps along a chassis rail."""
    if low:
        path = path[::2]
    deco.wire(m, path, .015, GREEN, 3)
    for i, p in enumerate(path):
        deco.bead(m, p, .032, deco.LIGHTS[i % len(deco.LIGHTS)], 5)


def assemble(name, paint, axles, hip, outlet, number_text, width, alloy,
             accent, hide, coachwork, low, step_height=0):
    finishes(paint)
    c.define("DiamondPlate", "626D78", .47, .48, .08)
    c.define("Tread", "15161B", .86, coat=0)
    c.define("Marine", "142338", .49, coat=.2)
    root = c.new_root(name)
    running_gear(root, axles, alloy, low)
    cockpit(root, hip, hide, low)
    chassis(root, hip, axles, outlet, low)
    body, trim = Mesh(), Mesh()
    pods(body, trim, hip, width, number_text, accent, low, step_height)
    if not low:
        splash_guards(trim, axles)
    coachwork(body, trim, low)
    paint_panels(body, low)
    body.emit("Body", root)
    trim.emit("Trim_Coachwork", root)
