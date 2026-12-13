"""Gingersnap | No. 101, caramel buggy with a wafer aerofoil and candy roll hoop.

Wheel_FL/FR/RL/RR spin freely about local X at their hubs.
DriverSeat (0, .057, .284), SteeringGrip (0, -.271, .561) in Blender XYZ metres.
Steer_FL/FR pivot about local Z at the front hubs through +/-22 degrees.
"""
import rally_common as c
import wkkit_cars_a as k

ASSET = "car_gingersnap"
BUDGET = 5000
PAINT = "BA5A18"
AXLES = ((-.68, .634, .238, .207), (.728, .632, .26, .236))
HIP = (.057, .284)
OUTLET = (0, 1.194, .287)
MANIFEST = k.manifest([1.551, .942, 2.402], HIP, OUTLET,
                      "Caramel sprint buggy with a peppermint roll hoop behind the seat.")
BONNET = [(-1.117, .255, .925, .157, .043), (-1.012, .302, .897, .231, .057),
          (-.878, .34, .776, .287, .063), (-.503, .373, .793, .383, .079),
          (-.428, .361, .85, .36, .078)]


def cookie(m, low):
    # A white oval with a gingerbread runner, mapped to the bonnet incline.
    def stamp(points, h, color):
        m.panel([(x, -.69+y, .528+.216*y+h) for x, y in points], color)
    stamp([(.178*a, .173*b) for a, b in c.circle(12 if low else 20)], 0, k.WHITE)
    half = [(0, .145), (.04, .13), (.057, .086), (.041, .05), (.118, .065),
            (.139, .031), (.06, -.012), (.103, -.104), (.056, -.131), (0, -.07)]
    stamp(half+[(-x, y) for x, y in half[-2:0:-1]], .004, "GingerCookie")
    if not low:
        for x, y in ((-.021, .093), (.021, .093), (0, .015), (0, -.028)):
            stamp([(x+.012*u, y+.012*v) for u, v in c.circle(5)], .008, k.RED)


def wing(body, m, low):
    for s in k.SIDES:
        body.prism([(.828, .331), (.937, .294), (1.083, .775), (1.005, .767)],
                   s*.32, s*.382, "Slot", 'X')
        m.prism([(.9, .688), (1.178, .719), (1.174, .9), (.98, .866)],
                s*.551, s*.588, "GingerCookie", 'X')
        m.glint((s*.589, 1.054, .79), .078, k.WHITE, 'X', 5)
    # Honey wafer with a white filling layer and diamond press marks.
    def point(x, y, z):
        return x, 1.037+y, .78+.23*y+z
    for w, d, h, mat in ((.559, .122, .055, "WaferBiscuit"), (.562, .125, .015, k.WHITE)):
        m.stack([[point(x, y, z) for y, z in c.rounded(2*d, 2*h, 0)]
                 for x in (-w, w)], mat)
    if not low:
        # Dark biscuit edge and guard strip on the leading edge of the foil.
        m.strip([[point(x, -.126, z) for z in (.021, .044)]
                 for x in (-.55, .55)], "GingerCookie", reverse=True)
        for s in k.SIDES:
            for i in range(-4, 5):
                m.panel([point(i*.108+u+.71*s*v, v, .058+s*.001)
                         for u, v in c.rounded(.017, .221, 0)], "GingerCookie")
    k.lights(m, [(i*.105, 1.171, .786+.002*i*i) for i in range(-5, 6)], low)


def gumdrops(m, low):
    """Ribbed candy-red bezel, pale lemon lens and a hot centre."""
    n = 8 if low else 12
    for s in k.SIDES:
        x = s*.361
        m.profile((x, -1.116, .311), [(-.032, .099), (.056, .089)], k.RED, n, 'Y')
        if low:
            m.dome([(x+.082*a, -1.15, .311+.082*b) for a, b in c.circle(n)],
                   (x, -1.2, .311), "GumdropLamp")
            continue
        m.stack([[(x+r*u, y, .311+r*v) for u, v in c.circle(n)]
                 for y, r in ((-1.146, .086), (-1.178, .078), (-1.197, .051))],
                "GumdropLamp")
        m.dome([(x+.045*u, -1.198, .311+.045*v) for u, v in c.circle(n)],
               (x, -1.2, .311), "ClearLamp")
        for u, v in c.circle(8):
            m.panel([(x+.092*u+.008*a, -1.15, .311+.092*v+.008*b)
                     for a, b in c.circle(4)], k.WHITE)


def peppermint_tip(m, low):
    # Spiral red and cream stoving enamel around a hollow stainless outlet.
    x, y, z = OUTLET
    n = 8 if low else 12
    stations = [(-.091, .084), (0, .067)] if low else [
        (-.106, .094), (-.052, .084), (0, .069)]
    for i in range(n):
        m.strip([[(x+r*k.cos(a), y+d, z+r*k.sin(a))
                  for a in (k.tau*i/n+9*d, k.tau*(i+1)/n+9*d)]
                 for d, r in stations], k.RED if i%2 else k.WHITE, reverse=True)
    m.strip([[(x+u*r, y+.001, z+v*r) for r in (.046, stations[-1][1])]
             for u, v in c.circle(n)], "Chrome", True, True)


def coachwork(body, m, low):
    k.bonnet(body, m, BONNET, low)
    m.loft([(-1.201, .147, 1.13, .068, .022), (-1.102, .152, 1.348, .087, .026),
            (-1.0, .174, 1.228, .093, .023)], k.DARK)
    m.panel([(x, -1.121, .261+v) for x, v in c.rounded(.536, .092, .03)], k.DARK)
    gumdrops(m, low)
    k.cars.stripe(m, [(y, z+h/2) for y, z, w, h, r in BONNET], .247, .055, k.WHITE)
    cookie(m, low)
    # Candy-striped hoop ends in chassis sockets behind the bolsters.
    path = [(-.302, .25), (-.302, .502), (-.302, .62), (-.302, .766), (-.261, .859),
            (-.191, .895), (-.102, .895), (0, .895), (.102, .895), (.191, .895),
            (.261, .859), (.302, .766), (.302, .62), (.302, .502), (.302, .25)]
    start = len(m.verts)
    m.peppermint(path, .047, sides=4 if low else 5)
    k.deco.turned(m, start, (0, .411, 0), 0)
    for s in k.SIDES:
        m.rod((s*.297, .407, .756), (s*.328, .861, .34), .028, k.METAL, 5)
        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .035)]
                    for y, x, z, w, h in ((.32, .368, .349, .178, .32),
                                      (.47, .416, .389, .173, .355),
                                      (.77, .437, .317, .115, .173),
                                      (1.029, .333, .345, .18, .224))], "Slot")
        # Piped scallops run over the pods, away from the number field.
        m.tube([(s*.487, -.198+.029*i, .504+.026*k.cos(i*k.pi/2))
                for i in range(17)], .024, k.WHITE, n=3 if low else 4)
        for p, color in (((s*.31, -.856, .505), k.RED), ((s*.401, 1.047, .836), k.GREEN)):
            m.ball(p, (.064, .069, .066), color, 6, 1 if low else 2)
        if not low:
            # Short rear splash wings keep the buggy's front wheels exposed.
            arc = [(s*.73, .728+.316*k.sin(t), .26+.316*k.cos(t))
                   for t in (-.94, -.68, -.41, -.17, .08)]
            m.strip([[(s*x, y, z) for x in (.423, .738)] for _, y, z in arc],
                    "GingerCookie", reverse=s < 0)
            m.rod((s*.417, .496, .449), arc[1], .017, k.METAL, 4)
            k.crust(m, arc)
            m.tube([(s*.377, -.44, .468), (s*.491, -.24, .439),
                    (s*.54, -.14, .31)], .037, k.GOLD, 'Z', 5)
    if not low:
        # Recessed intake and two quick-release bonnet pins.
        for i in range(-4, 5):
            m.panel([(.054*i+u, -1.124, .268+v) for u, v in
                     c.rounded(.011, .062, 0)], k.GOLD)
        for s in k.SIDES:
            m.profile((s*.309, -.555, .552), [(-.009, .027), (.011, .021)],
                      "Chrome", 8)
            m.rod((s*.309, -.576, .565), (s*.309, -.529, .571), .007, k.DARK, 4)
        m.tube([(i*.067, -1.131, .218+.022*k.cos(i*k.pi/2))
                for i in range(-7, 8)], .02, k.WHITE, 'Y', 4)
        m.tube([(i*.048, -.464, .563-.024*k.cos(i*k.pi/2))
                for i in range(-8, 9)], .021, k.WHITE, 'Y', 4)
    k.powertrain(m, HIP, OUTLET, low)
    peppermint_tip(m, low)
    k.tail(m, .328, 1.095, .42, "101", low)
    wing(body, m, low)


def make(name, low):
    c.define("GumdropLamp", "FFBE32", .12, coat=1, glow=1.35)
    c.define("GingerCookie", "903C13", .74, coat=.09)
    c.define("WaferBiscuit", "FFA641", .68, coat=.18)
    k.assemble(name, PAINT, AXLES, HIP, OUTLET, "101", .567, k.GOLD,
               k.WHITE, "SeatLeather", coachwork, low)


def build():
    make(ASSET, False)
