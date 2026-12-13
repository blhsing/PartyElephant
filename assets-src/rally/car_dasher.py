"""Dasher | No. 1, candy red roadster with cycle wings and a star radiator cap.

Wheel_FL/FR/RL/RR spin freely about local X at their hubs.
DriverSeat (0, .140, .321), SteeringGrip (0, -.188, .598) in Blender XYZ metres.
Steer_FL/FR pivot about local Z at the front hubs through +/-22 degrees.
"""
import rally_common as c
import wkkit_cars_a as k

ASSET = "car_dasher"
BUDGET = 5000
PAINT = "D30421"
AXLES = ((-.695, .606, .242, .187), (.764, .627, .262, .213))
HIP = (.14, .321)
OUTLET = (0, 1.205, .292)
MANIFEST = k.manifest([1.605, .801, 2.412], HIP, OUTLET,
                      "Open roadster with exposed rear single and separate wings.")
HOOD = [(-1.106, .397, .418, .386, .065), (-1.028, .419, .497, .442, .081),
        (-.738, .445, .569, .45, .103), (-.39, .431, .738, .468, .113),
        (-.343, .405, .759, .436, .096)]


def wings(body, m, low):
    for y, x, r, w in AXLES:
        for s in k.SIDES:
            rows = []
            front = y < 0
            n = 4 if low else 9
            for i in range(n+1):
                u = i*2/n-1
                if front:
                    # Close-fitting pressed cycle wing. The thin rolled edge
                    # ends high on the shoulder to expose the tread and wheel.
                    angle = 1.01*u+.195
                    width = (w/2+.003)*(1-.23*u**4)
                    reach = r+.031
                    section = [(-1, 0), (0, .014), (1, 0)] if low else [
                        (-1, 0), (-.68, .012), (.68, .012), (1, 0)]
                else:
                    angle = u*1.19
                    width = (w/2+.036)*(1-.3*u**4)
                    reach = r+.04
                    section = [(-1, 0), (0, .035), (1, 0)] if low else [
                        (-1, 0), (-.68, .032), (.5, .042), (.96, .022), (1, 0)]
                rows.append([(s*(x+width*dx), y+(reach+h)*k.sin(angle),
                              r+(reach+h)*k.cos(angle)) for dx, h in section])
            body.stack(rows, "Slot")
            m.tube([(s*.258, y, .369), (s*(x-.183), y, 2*r+.018),
                    (s*(x-.042), y, 2*r+(.035 if front else .068))],
                   .016 if front else .024, "Chrome", 'Y', 4)
            if not low:
                m.tube([row[-1] for row in rows], .006 if front else .009, k.GOLD, n=3)
                k.crust(m, [(a, b, h+.006) for a, b, h in
                            [row[-1] for row in rows[4:9]]], .61 if front else 1)


def spare(m, low):
    """Compact spare on a tilted rack behind the finned cylinder head."""
    def place(x, v, d):
        return x, 1.057+.66*v+.7513*d, .651-.7513*v+.66*d

    n = 12 if low else 16
    profile = [(-.05, .159), (.03, .173), (.055, .145)]
    if not low:
        profile.insert(1, (-.032, .177))
    m.stack([[place(r*a, r*b, d) for a, b in c.circle(n)]
             for d, r in profile], "TyreWall")
    m.panel([place(.109*a, .109*b, .058) for a, b in c.circle(n)], k.METAL)
    m.panel([place(r*a, r*b, .061) for i, (a, b) in enumerate(c.circle(15))
             for r in [.033 if i%3 == 0 else .107]], "Silver")
    m.dome([place(.035*a, .035*b, .064) for a, b in c.circle(8)],
           place(0, 0, .089), k.GOLD)
    for s in k.SIDES:
        m.rod((s*.301, 1.024, .469), place(s*.065, 0, -.035), .019, k.METAL, 4)
    if not low:
        m.strip([[place(r*a, r*b, .057) for r in (.111, .127)]
                 for a, b in c.circle(n)], k.WHITE, True)


def coachwork(body, m, low):
    k.bonnet(body, m, HOOD, low)
    stations = [(y, z+h/2) for y, z, w, h, r in HOOD]
    k.cars.stripe(m, stations, .079, .082, k.WHITE)
    k.cars.grille(m, -1.119, .401, .408, .394, "Chrome", 5 if low else 11)
    # Straight chrome crossbar with equal return bends and bolted overriders.
    m.tube([(-.536, -1.038, .192), (-.505, -1.129, .192), (-.446, -1.163, .192),
            (.446, -1.163, .192), (.505, -1.129, .192), (.536, -1.038, .192)],
           .043, "Chrome", 'Z', 6)
    for s in k.SIDES:
        x = s*.351
        m.block((x, -1.158, .207), (.064, .078, .148), k.METAL)
        n = 7 if low else 12
        m.profile((x, -1.175, .303), [(-.019, .073), (0, .079), (.053, .059)],
                  k.GOLD, n, 'Y')
        m.dome([(x+.056*u, -1.195, .303+.056*v) for u, v in c.circle(n)],
               (x, -1.206, .303), "ClearLamp")
    m.block((0, -1.038, .424), (.773, .069, .057), k.METAL)
    k.lamps(m, .348, -1.107, .466, .114, low)
    wings(body, m, low)
    # Dropped cockpit rails rise into the twin tapered rear shoulders.
    for s in k.SIDES:
        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .044)]
                    for y, x, z, w, h in ((.39, .382, .382, .152, .345),
                                      (.59, .398, .451, .165, .454),
                                      (.88, .408, .411, .131, .383),
                                      (1.068, .332, .36, .147, .241))], "Slot")
        m.tube([(s*.336, -.358, .586), (s*.359, -.23, .524),
                (s*.356, .349, .528), (s*.39, .615, .67)],
               .023, k.GOLD, n=4)
        if not low:
            for i in range(6):
                y = -.68+.046*i
                m.panel([(s*(.288+.243*(y+.738+u)), y+u, .459+v+.31*u)
                         for u, v in c.rounded(.023, .165, 0)], k.DARK, s < 0)
            m.tube([(s*(w/2+.001), y, z-.065) for y, z, w, h, r in HOOD],
                   .012, k.GOLD, n=4)
    m.glint((0, -1.138, .647), .105, k.GOLD, points=5)
    m.block((0, -1.108, .583), (.068, .075, .058), k.GOLD)
    if not low:
        for s in k.SIDES:
            m.rod((s*.221, -.901, .192), (s*.295, -1.16, .191), .031, k.METAL, 5)
            m.bead((s*.442, -1.077, .394), .037, "AmberLens")
        k.holly(m, -1.175, .393, .147)
        # Bonnet hold-down, buckle and centre hinge.
        m.tube([(-.286, -.76, .407), (-.273, -.76, .572), (-.182, -.76, .67),
                (.182, -.76, .67), (.273, -.76, .572), (.286, -.76, .407)],
               .021, "SaddleLeather", 'Y', 5)
        m.block((0, -.76, .692), (.083, .051, .013), k.GOLD)
        m.strip([[(u, y, z+.006) for u in (-.01, .01)] for y, z in stations], "Chrome")
    k.cars.screen(m, -.388, .61, .687, .346, .026)
    spare(m, low)
    k.powertrain(m, HIP, OUTLET, low)
    k.tail(m, .314, 1.107, .447, "1", low)
    k.lights(m, [(i*.077, -1.175, .229+.002*i*i) for i in range(-3, 4)], low)


def make(name, low):
    c.define("Screen", "ABD7ED", .1, coat=.72, alpha=.27)
    k.assemble(name, PAINT, AXLES, HIP, OUTLET, "1", .493, "Silver",
               k.GOLD, "SaddleLeather", coachwork, low)


def build():
    make(ASSET, False)
