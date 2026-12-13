"""Comet Sled. Twin curled runners, a swept tail and a recessed hot turbine.

Wheel_FL/FR/RL/RR roll continuously about local X at their hubs.
Steer_FL/FR pivot +/-20 degrees about local Z at the front hubs.
"""
import rally_common as c
import rally_deco_kit as deco
import wkkit_cars_b as k

ASSET = "car_comet_sled"
BUDGET = 5000
EXHAUST = (0, 1.253, .593)
MANIFEST = k.manifest([1.526, 1.234, 2.505], EXHAUST,
                      "No. 11. Keep the boost emitter centred inside the rocket bell.")
NOSE = [(-1.246, .394, .083, .091, .037), (-1.16, .36, .256, .181, .064),
        (-.918, .341, .49, .284, .101), (-.59, .377, .718, .398, .117),
        (-.428, .409, .811, .434, .128), (-.384, .404, .812, .397, .126)]
SKI = [(-1.074, .551), (-1.041, .623), (-1.091, .684), (-1.173, .669),
       (-1.214, .581), (-1.186, .413), (-1.088, .248), (-.969, .126),
       (-.815, .067), (-.514, .056), (.716, .056), (.972, .097), (1.092, .167)]


def runners(m, low):
    for s in k.SIDES:
        # Skis inside the tyre tracks. Mount the bells on little red bridles.
        path = [(s*.394, y, z) for y, z in SKI]
        # Broaden the contact shoe along the straight. Keep a narrow rolled
        # edge around the curl to leave daylight around the bell.
        start = len(m.verts)
        sides = 6 if low else 7
        m.tube(path, .044, "Chrome", n=sides)
        for i in range(start, len(m.verts)):
            x, y, z = m.verts[i]
            width = 1.54 if (i-start)//sides >= 7 else .89
            m.verts[i] = (s*.394+width*(x-s*.394), y, z)
        m.tube([(s*.394, -1.145, .663), (s*.394, -1.104, .526)], .019, k.RED)
        m.ball((s*.394, -1.104, .5), (.063, .064, .072), k.GOLD,
               6 if low else 8, 2 if low else 3)
        for y in (-.376, .424):
            m.tube([(s*.309, y, .244), (s*.395, y, .071)], .032, k.GOLD)
        if low:
            continue
        m.panel([(s*.394+u, -1.168, .484+v) for u, v in c.rounded(.077, .013, 0)], k.DARK)
        m.strip([[(s*(.394+u), y, z+.045) for u in (-.018, .018)]
                 for y, z in SKI[8:]], k.GOLD, reverse=s < 0)
        for y in (-.513, .52):
            m.stack([[(s*.394+.071*a, y+u, .056+.051*b)
                      for a, b in c.circle(8)] for u in (-.025, .025)], k.GOLD)
        deco.bow(m, (s*.394, -1.166, .632), .097, tails=False)


def turbine(m, low):
    z = EXHAUST[2]
    n = 12 if low else 20
    m.profile((0, 0, z), [(.407, .203), (.585, .277), (.801, .269),
              (.975, .156), (1.198, .24), (1.243, .24), (1.247, .205), (1.06, .118)],
              [k.BLUE, k.BLUE, k.METAL, "CometLiner", "Chrome", "Chrome", "CometLiner"], n, 'Y')
    m.dome([(.127*a, 1.081, z+.127*b) for a, b in c.circle(n)],
           (0, 1.11, z), "CometHeat", True)
    m.dome([(r*a, 1.119, z+r*b) for i, (a, b) in enumerate(c.circle(12))
            for r in [.093 if i % 2 else .042]], (0, 1.174, z), "HotCore", True)
    if low:
        return
    for a, b in c.circle(12):
        m.panel([(a*r-b*u, y, z+b*r+a*u) for r, y, u in
                 ((.121, 1.093, -.009), (.196, 1.238, -.024),
                  (.196, 1.238, .024), (.121, 1.093, .009))], k.GOLD)
    # Clamping rings at the compressor and waist, followed by the overlapping
    # dark petals of the variable nozzle. Keep the brass liner visible within.
    for i, (a, b) in enumerate(c.circle(12)):
        m.panel([(a*r-b*u, y, z+b*r+a*u) for r, y, u in
                 ((.164, .99, -.036), (.239, 1.192, -.054),
                  (.239, 1.192, .054), (.164, .99, .036))],
                k.METAL if i % 2 else "Silver", True)
    for y, r in ((.61, .28), (.763, .277), (.984, .17)):
        m.profile((0, y, z), [(-.018, r), (.016, r)], "Silver", 14, 'Y')
    for s in k.SIDES:
        for i in range(2):
            x = s*(.213+.028*i)
            m.tube([(x, .511+.08*i, .457), (s*.304, .609+.086*i, .399),
                    (s*.27, .803+.06*i, .369), (s*.096, .975, .502)],
                   .026, "Chrome", 'Z', 5)


def build_car(asset, low):
    c.define("CometHeat", "FF6207", .16, glow=2.7)
    c.define("CometLiner", "372937", .43, .78, .1)
    root, body, m = k.start(asset, "04C4DC", low, EXHAUST, "11", k.BLUE,
                            "Silver", "SaddleLeather", .567, spokes=6)
    body.loft(NOSE, "Slot", 1 if low else 2)
    runners(m, low)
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
