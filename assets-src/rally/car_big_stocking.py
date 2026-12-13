"""Big Stocking. Ribbed wool cuff, curled red toe and a parcel on the heel rack.

Wheel_FL/FR/RL/RR spin continuously on local X at their hub centres.
Steer_FL/FR turn +/-20 degrees about local Z through the front hubs.
"""
from math import cos, atan2, hypot, pi
import rally_common as c
import rally_deco_kit as deco
import wkkit_cars_b as k

ASSET = "car_big_stocking"
BUDGET = 5000
EXHAUST = (0, 1.237, .444)
MANIFEST = k.manifest([1.526, 1.179, 2.46], EXHAUST,
                      "No. 01. The cuff surrounds the seat. The parcel rides behind it.")
TOE = [(-1.181, .594, .268, .128, .058), (-1.144, .534, .487, .297, .144),
       (-1.074, .452, .674, .416, .178), (-.926, .412, .739, .389, .156),
       (-.805, .401, .748, .349, .114)]
FOOT = [TOE[-1], (-.694, .405, .759, .354, .11), (-.554, .438, .793, .413, .127),
        (-.433, .449, .848, .471, .122), (-.401, .442, .831, .438, .12)]


def cuff(m, low):
    """A continuous rolled collar with gathered ribs and a dip at the dash."""
    rows = []
    for a, b in c.circle(24 if low else 40):
        angle = atan2(b, a)
        length = (abs(a)**3.6+abs(b)**3.6)**(1/3.6)
        x, y = .421*a/length, .011+.443*b/length-.032*min(1, max(0, -b))
        nx, ny = a*abs(a)**1.6, b*abs(b)**1.6
        d = hypot(nx, ny)
        puff = .5-.5*cos(10*angle)
        r = .089+.017*puff
        z = .710+.054*b+.009*puff
        rows.append([(x+nx*r*u/d, y+ny*r*u/d, z+1.04*r*v)
                     for u, v in c.circle(5 if low else 8)])
    m.stack(rows, "CreamFleece", loop=True)


def cargo(m, low):
    # Gather the wool around the neck of the sack beneath the parcel.
    m.stack([[(rx*a, y+ry*b, z) for a, b in c.circle(8 if low else 12)]
             for y, z, rx, ry in ((.735, .62, .207, .137), (.723, .788, .283, .161),
                                  (.735, .907, .219, .152), (.724, .959, .131, .092),
                                  (.723, 1.024, .213, .133))], "RedWool")
    m.profile((0, .723, .964), [(-.025, .148), (.015, .144)], k.GOLD, 8)
    m.box((0, .73, 1.047), (.251, .167, .148), "GiftPaint", 0, .016)
    m.block((0, .73, 1.05), (.058, .175, .155), "PinePaint")
    m.block((0, .73, 1.05), (.256, .039, .152), "PinePaint")
    if low:
        # Retain the parcel's ribbon silhouette against the sky.
        for s in k.SIDES:
            m.panel([(s*x, .73, z) for x, z in
                     ((0, 1.123), (.092, 1.117), (.085, 1.179), (.042, 1.164))],
                    "EmeraldRibbon", s < 0)
    else:
        deco.bow(m, (0, .731, 1.123), .097, "EmeraldRibbon", tails=False)
        deco.bow(m, (0, .844, .956), .116, angle=pi)


def build_car(asset, low):
    c.define("CreamFleece", "FFF9E7", .94, coat=0)
    c.define("RedWool", "CD0724", .82, coat=.06)
    c.define("GiftPaint", "FFB71C", .32, .23, .87)
    c.define("EmeraldRibbon", "007349", .49, coat=.14)
    root, body, m = k.start(asset, "008349", low, EXHAUST, "01", k.RED,
                            "Silver", "SaddleLeather", .668, spokes=4)
    steps = 1 if low else 2
    # Continue the red toe into the green foot without coincident end caps.
    m.loft(TOE, "RedWool", steps)
    for values in (m.faces, m.colors, m.smooth):
        values.pop()
    m.loft([(-1.149, .284, .428, .155, .063), (-.805, .216, .568, .111, .037),
            (-.47, .206, .64, .108, .039)], k.DARK)
    body.loft(FOOT, "Slot", steps)
    for values in (body.faces, body.colors, body.smooth):
        values.pop(-2)
    body.loft([(.39, .458, .821, .479, .12), (.492, .47, .849, .512, .132),
               (.632, .44, .733, .435, .134)], "Slot")
    k.motor(m, low, "PinePaint", EXHAUST)
    m.loft([(.563, .608, .385, .265, .12), (.811, .633, .419, .324, .149),
            (.937, .686, .759, .312, .139), (1.051, .668, .737, .281, .13),
            (1.126, .641, .54, .196, .091)], "RedWool", steps)
    cuff(m, low)
    cargo(m, low)
    for s in k.SIDES:
        # Fair Isle diamonds between cream welts, with a star sponsor patch.
        for i in range(-3, 4):
            y = .008+.077*i
            m.panel([(s*.556, y+u, .548+v) for u, v in
                     ((0, -.039), (.032, 0), (0, .039), (-.032, 0))],
                    k.WHITE if i % 2 else k.RED, s < 0)
        for h in (.498, .597):
            m.panel([(s*.556, y+.008, h+v) for y, v in c.rounded(.571, .014, 0)],
                    k.WHITE, s < 0)
        if not low:
            m.badge((s*.557, .222, .374), .068, k.WHITE, field=k.RED)
        m.tube([(s*.287, -1.007, .358), (s*.391, -1.066, .44)], .047, k.METAL)
        k.lamp(m, (s*.371, -1.11, .464), .088, low)
        m.tube([(s*.287, .482, .667), (s*.379, .557, .903),
                (s*.339, .789, .884), (s*.248, 1.018, .799)], .033, k.RED)
        m.ball((s*.363, .571, .926), (.062, .061, .067), k.GOLD, 6 if low else 8, 2 if low else 3)
        if low:
            continue
        # Candy stripes follow the sloping rack tubes on both sides of the parcel.
        for t in (.23, .51, .79):
            m.tube([(s*(.379-.04*u), .557+.232*u, .903-.019*u)
                    for u in (t-.083, t+.083)], .036, k.WHITE, n=6)
        m.tube([(s*.339, .789, .884), (s*.335, .82, .657)], .021, k.GOLD, n=5)
        m.panel([(s*.363+u, .51, .913+v) for u, v in c.rounded(.075, .011, 0)], k.DARK)
        for i in range(3):
            y = -.245+i*.043
            m.panel([(s*.557, y+u+.165*v, .379+v) for u, v in
                     c.rounded(.025, .107, 0)], k.WHITE, s < 0)
        m.tube([(s*.38, -.802, .397), (s*.384, -.806, .477),
                (s*.339, -.805, .543), (s*.25, -.805, .577), (0, -.805, .58)],
               .013, k.WHITE, 'Y', 4)
    m.badge((0, -.625, .617), .068, k.GOLD, 'Z', .411, k.RED)
    deco.bow(m, (0, -1.167, .626), .157)
    # Face the back of the reinforced heel with a ribbed red mud flap
    # on each side. The height keeps the rear number plate exposed.
    for s in k.SIDES:
        m.panel([(s*(.61+u), y, z) for u, y, z in
                 ((-.117, 1.019, .35), (.117, 1.019, .35),
                  (.105, 1.063, .084), (-.105, 1.063, .084))], k.RED, s < 0)
        m.tube([(s*.33, .976, .315), (s*.512, 1.02, .344),
                (s*.722, 1.02, .344)], .023, k.METAL, 'Z')
        if not low:
            for z in (.113, .14):
                m.panel([(s*(.61+u), 1.068-.165*(z+v-.084), z+v)
                         for u, v in c.rounded(.186, .013, 0)], k.WHITE, s > 0)
    if not low:
        deco.bow(m, (0, 1.115, .692), .168, "EmeraldRibbon", angle=pi)
        for i in range(-3, 4):
            deco.bead(m, (i*.075, 1.125, .616+.026*abs(i)), .022, deco.LIGHTS[i % 4])
    k.finish(root, body, m)


def build():
    build_car(ASSET, False)
