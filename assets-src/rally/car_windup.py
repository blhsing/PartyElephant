"""Wind-Up. Brass clock grille and a rotating butterfly key above the motor.

Wheel_FL/FR/RL/RR roll continuously about hub-local X. Steer_FL/FR
turn +/-20 degrees about local Z at the front hubs. Key turns freely
about local Z at the vertical bearing (0, .782, .682).
"""
from math import pi, cos, sin
import rally_common as c
import rally_deco_kit as deco
import wkkit_cars_b as k

ASSET = "car_windup"
BUDGET = 5000
KEY = (0, .782, .682)
EXHAUST = (0, 1.201, .444)
MANIFEST = k.manifest([1.554, 1.309, 2.395], EXHAUST,
                      "No. 10. Animate Key independently of the road wheels.", rim=.695, key=KEY)
BONNET = [(-1.068, .46, .468, .436, .108), (-.978, .46, .568, .508, .112),
          (-.694, .468, .678, .544, .126), (-.456, .452, .817, .478, .103),
          (-.404, .441, .808, .418, .114)]


def winding_key(root, m, low):
    m.profile(KEY, [(-.173, .134), (.048, .133), (.093, .093)], k.METAL, 8)
    m.profile(KEY, [(.058, .124), (.082, .12)], k.GOLD, 8)
    key = k.Mesh()
    # Pear-shaped forged loops with open centres and a shared flattened tang.
    n = 9 if low else 12
    for s in k.SIDES:
        rows = []
        for a, b in c.circle(n):
            x, z = .204+.182*a, .421+.157*b+.038*a
            rows.append([(s*(x+.049*a*u), .042*v, z+.049*b*u)
                         for u, v in c.circle(4 if low else 6)])
        key.stack(rows, "ClockBrass", loop=True)
    key.profile((0, 0, 0), [(.064, .052), (.298, .052), (.382, .084),
                (.456, .047)], "ClockBrass", 6 if low else 8)
    if not low:
        key.profile((0, 0, 0), [(.163, .058), (.214, .058)], k.RED, 8)
        for s in k.SIDES:
            key.dome([(.049*a, s*.071, .376+.049*b) for a, b in c.circle(10)],
                     (0, s*.106, .376), k.RED, s > 0)
        for s in k.SIDES:
            deco.bead(m, (s*.116, .722, .722), .033, "RubyGlass")
    # A three-quarter rest angle leaves the openings legible from the side.
    # Rotate only the forging. The bearing and animation axes stay vertical.
    deco.turned(key, 0, (0, 0, 0), pi/7)
    key.emit("Key", root, pos=KEY)


def chronometer(m, low):
    z = .471
    n = 12 if low else 16
    m.profile((0, 0, z), [(-1.05, .218), (-1.108, .213), (-1.121, .189)],
              k.GOLD, n, 'Y')
    m.panel([(.174*a, -1.125, z+.174*b) for a, b in c.circle(n)], k.BLUE)
    for i, (a, b) in enumerate(c.circle(12)):
        if not low or i % 3 == 0:
            m.panel([(a*r-b*w, -1.13, z+b*r+a*w)
                     for r, w in ((.125, -.008), (.159, -.014), (.159, .014), (.125, .008))],
                    k.GOLD if i % 3 else k.WHITE)
    for a, b in ((.115, .079), (-.079, .052)):
        m.panel([(0, -1.135, z-.023), (a, -1.135, z+b), (0, -1.135, z+.019)],
                k.WHITE, a < 0)
    if not low:
        # Sweep second hand with a counterweight and a jewelled centre pin.
        m.panel([(-.033, -1.14, z+.024), (.084, -1.14, z-.135),
                 (.006, -1.14, z+.006)], k.RED)
        for a, b in c.circle(4, pi/4):
            m.dome([(.188*a+u, -1.12, z+.188*b+v) for u, v in c.rounded(.018, .018, 0)],
                   (.188*a, -1.133, z+.188*b), "Chrome")
    deco.bead(m, (0, -1.143, z), .024, k.RED, 6)


def gear(m, s, low):
    # Cant the spring drums outwards and towards the nose beside the seat.
    # The star pins the inner coil. Teeth project beyond the spring barrel.
    def mount(u, v, depth):
        return s*(.439+.50*u+.866*depth), .566+.866*u-.50*depth, .739+v

    m.stack([[mount(r*a, r*b, d) for a, b in c.circle(10)]
             for d, r in ((-.149, .096), (0, .127))], k.BLUE)
    gear_edge = [(r*a, r*b) for i, (a, b) in enumerate(c.circle(24 if low else 32))
                 for r in [.15 if i % 4 in (1, 2) else .124]]
    if low:
        m.panel([mount(a, b, .021) for a, b in gear_edge], "ClockBrass", s < 0)
    else:
        m.stack([[mount(a, b, d) for a, b in gear_edge]
                 for d in (-.006, .021)], "ClockBrass")
    m.panel([mount(.103*a, .103*b, .023) for a, b in c.circle(12)], k.BLUE, s < 0)
    if low:
        return
    m.strip([[mount(r*cos(t), r*sin(t), .028) for r in (.012+i*.004, .032+i*.004)]
             for i in range(18) for t in [i*pi/4]], "GoldMetal", reverse=s < 0)
    m.dome([mount(r*a, r*b, .031) for i, (a, b) in enumerate(c.circle(10, pi/2))
            for r in [.024 if i % 2 else .046]], mount(0, 0, .05), "Chrome", s < 0)


def build_car(asset, low):
    c.define("ClockBrass", "FFC04F", .245, .92, .23)
    root, body, m = k.start(asset, "FFC400", low, EXHAUST, "10", k.BLUE,
                            k.GOLD, "SeatLeather", .631)
    body.loft(BONNET, "Slot", 1 if low else 2)
    body.loft([(.399, .454, .864, .471, .13), (.49, .459, .861, .493, .144),
               (.939, .447, .298, .273, .075)], "Slot")
    k.motor(m, low, k.RED, EXHAUST)
    chronometer(m, low)
    winding_key(root, m, low)
    m.block((0, -1.004, .426), (.892, .065, .051), k.METAL)
    for s in k.SIDES:
        k.lamp(m, (s*.36, -1.049, .517), .092, low)
        gear(m, s, low)
        # Crown the cycle wings above the steering sweep and taper both tips.
        for y, track, r, width in (k.FRONT, k.REAR):
            count = 4 if low else 6
            section = [(-1, .042), (0, .084), (1, .042)] if low else [
                (-1, .042), (-.61, .077), (.59, .079), (1, .049), (.86, .036)]
            rows = []
            for i in range(count+1):
                u = 2*i/count-1
                t = .97*u-.04
                span = (.5*width+.016)*(1-.23*u**4)
                rows.append([(s*(track+span*x), y+sin(t)*(r+d), r+cos(t)*(r+d))
                             for x, d in section])
            body.stack(rows, "Slot")
            if not low:
                k.arch_crust(m, s, (y, track, r, width), -.67, 1.23)
                # Enamel stripe follows the crown between rolled edges.
                m.strip([[(s*(track+u), y+sin(t)*(r+.082), r+cos(t)*(r+.082))
                          for u in (-.022, .022)]
                         for i in range(count+1) for t in [i*1.94/count-1.01]],
                        k.BLUE, reverse=s < 0)
            m.tube([(s*.307, y, .358), (s*.464, y, 2*r+.048),
                    (s*.61, y, 2*r+.056)], .023, "Chrome", 'Y', 4)
        m.strip([[(s*(.108+u), y, z+h/2+.004) for u in (-.038, .038)]
                 for y, z, _, h, _ in BONNET], k.BLUE, reverse=s < 0)
        # Checker tape across the sill above the competition plate.
        m.panel([(s*.554, .009+u, .513+v) for u, v in c.rounded(.576, .112, 0)],
                k.BLUE, s < 0)
        for i in range(6):
            m.panel([(s*.556, -.231+.096*i+u, .485+.056*(i % 2)+v)
                     for u, v in c.rounded(.096, .056, 0)], k.WHITE, s < 0)
        if not low:
            deco.bead(m, (s*.422, -1.039, .45), .035, "AmberMarker")
            m.tube([(s*.337, -.398, .655), (s*.337, -.252, .663),
                    (s*.337, .172, .685), (s*.337, .301, .729),
                    (s*.337, .425, .733)], .022, k.GOLD, n=4)
            for i in range(4):
                y = -.916+.055*i
                m.panel([(s*(.289+.194*(y+u+.17*v+.978)), y+u+.17*v, .49+v)
                         for u, v in c.rounded(.024, .164, 0)], k.DARK, s < 0)
            for i in range(3):
                y = -.249+.039*i
                m.panel([(s*.56, y+u+.23*v, .371+v) for u, v in
                         c.rounded(.031, .098, 0)], k.RED, s < 0)
            m.badge((s*.559, .217, .372), .068, k.GOLD, field=k.BLUE)
    m.badge((0, -.822, .733), .111, k.WHITE, 'Z', .092, k.RED)
    if not low:
        deco.bow(m, (0, -1.084, .683), .117, tails=False)
        # Leather bonnet catches hook over the divide in the yellow panels.
        for s in k.SIDES:
            m.tube([(s*.346, -.662, .487), (s*.353, -.662, .611),
                    (s*.317, -.662, .7), (s*.218, -.662, .735)],
                   .018, "SaddleLeather", 'Y', 4)
            m.block((s*.355, -.662, .569), (.016, .06, .04), k.GOLD)
    k.finish(root, body, m)


def build():
    build_car(ASSET, False)
