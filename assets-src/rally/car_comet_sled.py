"""Comet Sled. Twin flared runners, a swept tail and a recessed hot turbine.

Wheel_FL/FR/RL/RR roll continuously about local X at their hubs.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
"""
from math import sin, cos
import rally_common as c
import rally_deco_kit as deco
import wkkit_cars_b as k

ASSET = "car_comet_sled"
BUDGET = 5000
EXHAUST = (0, 1.253, .593)
MANIFEST = k.manifest([1.541, 1.234, 2.493], EXHAUST,
                      "No. 11. Keep the boost emitter centred inside the rocket bell.", rim=.639)
NOSE = [(-1.246, .394, .083, .091, .037), (-1.16, .36, .256, .181, .064),
        (-.918, .341, .49, .284, .101), (-.59, .377, .718, .398, .117),
        (-.428, .409, .811, .434, .128), (-.384, .404, .812, .397, .126)]
SKI = [(-1.215, .313), (-1.146, .199), (-1.015, .107), (-.815, .065),
       (-.514, .056), (.716, .056), (.972, .097), (1.092, .167)]


def runners(body, m, low):
    y, x, r, _ = k.FRONT
    for s in k.SIDES:
        # Low, flared slipper tips beneath the bumper. The ski is a separate
        # structure from the broad, painted wing over the front wheel.
        m.stack([[(s*(.394+u*w), station, z+.032*v)
                  for u, v in c.rounded(2, 2, 0 if low else .46)]
                 for i, (station, z) in enumerate(SKI)
                 for w in [.088 if i < 3 else .061]], "Chrome")
        for station in (-.376, .424):
            m.tube([(s*.309, station, .244), (s*.395, station, .071)], .032, k.GOLD)
        # Rolled outer lip, forward cutaway and a long trailing skirt.
        count = 5 if low else 10
        section = [(-1, .058), (0, .096), (1, .04)] if low else [
            (-1, .049), (-.77, .083), (.44, .096), (.91, .076), (1, .037), (.84, .034)]
        rows, stripe = [], []
        for i in range(count+1):
            u = 2*i/count-1
            t = 1.18*u+.081
            w = .136-.035*u**4
            rows.append([(s*(x+w*a), y+(r+h)*sin(t), r+(r+h)*cos(t))
                         for a, h in section])
            stripe.append([(s*(x+w*a), y+(r+.097)*sin(t), r+(r+.097)*cos(t))
                           for a in (.04, .37)])
        body.stack(rows, "Slot")
        m.strip(stripe, k.WHITE, reverse=s < 0)
        m.tube([(s*.283, y, .365), (s*.432, y, .518),
                (s*.583, y, .556)], .028, k.BLUE, 'Y', 4)
        if low:
            continue
        k.arch_crust(m, s, k.FRONT, .14, 1.02)
        m.strip([[(s*(.394+u), station, z+.034) for u in (-.021, .021)]
                 for station, z in SKI], k.GOLD, reverse=s < 0)
        for station in (-.513, .52):
            m.stack([[(s*.394+.069*a, station+u, .056+.039*b)
                      for a, b in c.circle(6)] for u in (-.025, .025)], k.GOLD)
        m.tube([row[3] for row in rows], .01, k.BLUE, n=4)


def turbine(m, low):
    z = EXHAUST[2]
    n = 12 if low else 20
    m.profile((0, 0, z), [(.407, .203), (.585, .277), (.801, .269),
              (.975, .178), (1.192, .284), (1.239, .287), (1.247, .244), (.995, .138)],
              [k.BLUE, k.BLUE, k.METAL, "CometLiner", "Chrome", "Chrome", "CometLiner"], n, 'Y')
    m.dome([(.152*a, 1.032, z+.152*b) for a, b in c.circle(n)],
           (0, 1.073, z), "CometHeat", True)
    m.dome([(r*a, 1.077, z+r*b) for i, (a, b) in enumerate(c.circle(12))
            for r in [.125 if i % 2 else .072]], (0, 1.126, z), "HotCore", True)
    if low:
        return
    for a, b in c.circle(12):
        m.panel([(a*r-b*u, y, z+b*r+a*u) for r, y, u in
                 ((.146, 1.049, -.008), (.228, 1.235, -.018),
                  (.228, 1.235, .018), (.146, 1.049, .008))], k.GOLD)
    # Clamping rings at the compressor and waist, followed by the overlapping
    # dark petals of the variable nozzle. Keep the brass liner visible within.
    for i, (a, b) in enumerate(c.circle(12)):
        m.panel([(a*r-b*u, y, z+b*r+a*u) for r, y, u in
                 ((.189, .99, -.038), (.287, 1.192, -.061),
                  (.287, 1.192, .061), (.189, .99, .038))],
                k.METAL if i % 2 else "Silver", True)
    for y, r in ((.61, .28), (.984, .195)):
        m.profile((0, y, z), [(-.018, r), (.016, r)], "Silver", 14, 'Y')
    for s in k.SIDES:
        for i in range(2):
            x = s*(.213+.028*i)
            m.tube([(x, .511+.08*i, .457), (s*.304, .609+.086*i, .399),
                    (s*.27, .803+.06*i, .369), (s*.096, .975, .502)],
                   .026, "Chrome", 'Z', 5)


def build_car(asset, low):
    c.define("CometHeat", "FF5905", .16, glow=4.1)
    c.define("CometLiner", "372937", .43, .78, .1)
    root, body, m = k.start(asset, "04C4DC", low, EXHAUST, "11", k.BLUE,
                            "Silver", "SaddleLeather", .567, spokes=6)
    body.loft(NOSE, "Slot", 1 if low else 2)
    runners(body, m, low)
    turbine(m, low)
    m.loft([(-1.134, .256, .17, .131, .042), (-.82, .183, .411, .112, .045),
            (.805, .233, .569, .221, .065), (1.112, .305, .366, .239, .05)], k.BLUE)
    # Low forked fuselage either side of the turbine and a swept vertical stabiliser.
    body.prism([(.524, .795), (1.06, 1.201), (1.191, 1.226), (1.105, .75),
                (.76, .688)], -.036, .036, "Slot", 'X')
    for s in k.SIDES:
        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .056)]
                    for y, x, z, w, h in ((.276, .387, .455, .122, .208),
                        (.463, .343, .535, .228, .319), (.807, .317, .629, .276, .269),
                        (1.104, .302, .701, .145, .126))], "Slot")
        m.badge((s*.038, .978, .958), .141, k.GOLD, field=k.BLUE)
        m.tube([(s*x, y, z) for x, y, z in
                ((.079, -1.191, .397), (.229, -.918, .421), (.347, -.59, .479),
                 (.4, -.398, .515), (.491, -.272, .568), (.49, .292, .568),
                 (.449, .476, .615), (.455, .807, .679), (.369, 1.089, .718))],
               .016, k.GOLD, n=3 if low else 5)
        # Deep blue lamp nacelles, mounting arms and rear marker jewels.
        m.tube([(s*.217, -.909, .426), (s*.289, -.732, .402),
                (s*.322, -.529, .361)], .084, k.BLUE, n=5 if low else 9)
        k.lamp(m, (s*.218, -.936, .439), .075, low)
        deco.bead(m, (s*.3, 1.104, .702), .048, "BrakeLamp")
        if not low:
            for shift in (-.033, .013, .059):
                m.panel([(s*.041, y, z+shift) for y, z in
                         ((.648, .806), (.86, .886), (.861, .914))], k.GOLD, s < 0)
            m.tube([(s*.034, .556, .815), (s*.034, 1.06, 1.202),
                    (s*.034, 1.187, 1.224)], .014, k.GOLD)
            for i in range(3):
                y = .164+i*.041
                m.panel([(s*.557, y+u+.29*v, .371+v) for u, v in
                         c.rounded(.029, .111, 0)], k.BLUE, s < 0)
            m.badge((s*.557, -.214, .383), .071, k.WHITE, field=k.BLUE)
            m.tube([(s*.342, -.339, .588), (s*.34, .172, .62),
                    (s*.34, .30, .659), (s*.34, .465, .689)],
                   .026, "SaddleLeather", n=6)
            # Contrails along the aft nacelles, curving with the gold trim.
            m.strip([[(s*x, y, z+v) for v in (-.023, .023)] for x, y, z in
                     ((.459, .463, .543), (.457, .807, .604),
                      (.377, 1.104, .691))], k.WHITE, reverse=s > 0)
    m.strip([[(s*w*.11, y, z+h/2+.004) for s in k.SIDES]
             for y, z, w, h, _ in NOSE], k.WHITE)
    m.badge((0, -.744, .54), .117, k.GOLD, 'Z', .284, k.BLUE)
    if not low:
        # Warm brass fasteners and low air intake under the nose stripe.
        m.loft([(-.593, .58, .243, .072, .021),
                (-.416, .61, .314, .078, .029)], k.BLUE)
        m.panel([(x, -.595, .594+v) for x, v in c.rounded(.193, .03, .009)], k.DARK)
        for s in k.SIDES:
            deco.bead(m, (s*.097, -.561, .62), .015, k.GOLD)
    k.finish(root, body, m)


def build():
    build_car(ASSET, False)
