"""Big Stocking. Gathered fur cuff, curled red toe and a parcel on the heel rack.

Wheel_FL/FR/RL/RR spin continuously on local X at their hub centres.
Steer_FL/FR turn +/-20 degrees about local Z through the front hubs.
"""
from math import cos, atan2, hypot, pi
import rally_common as c
import rally_deco_kit as deco
from rally_props_kit import Mesh as PropMesh
import wkkit_cars_b as k

ASSET = "car_big_stocking"
BUDGET = 5000
EXHAUST = (0, 1.237, .444)
MANIFEST = k.manifest([1.554, 1.179, 2.46], EXHAUST,
                      "No. 01. The open cuff rises behind the seat to 0.55 m above the cushion.",
                      rim=.748)
MANIFEST["cuff_peak_height"] = .871
TOE = [(-1.181, .594, .268, .128, .058), (-1.144, .534, .487, .297, .144),
       (-1.074, .452, .674, .416, .178), (-.926, .412, .739, .389, .156),
       (-.805, .401, .748, .349, .114)]
FOOT = [TOE[-1], (-.694, .405, .759, .354, .11), (-.554, .438, .793, .413, .127),
        (-.433, .449, .848, .471, .122), (-.401, .442, .831, .438, .12)]


def cuff(m, low):
    """Low, scooped front and sides, rising to a 0.55 m bolster behind the hips."""
    rows = []
    for a, b in c.circle(24 if low else 48):
        # Push the ring out over the side pods. A nearly square opening keeps
        # the inner edge off the steering wheel, shoulder belts and seat back.
        length = (abs(a)**4+abs(b)**4)**.25
        x, y = .467*a/length, -.024+.502*b/length
        nx, ny = a**3/.467, b**3/.502
        d = hypot(nx, ny)
        angle = atan2(b, a)
        puff = .5+.5*cos(12*angle+.34*cos(6*angle)*a)
        r = .068+.021*puff
        # The pillow gathers on the outside. Scoop the inner quadrant down
        # so the upper harness stays visible over the nearer wall.
        rise = max(0, b)**2
        top = .739+.027*min(0, b)+.110*rise+.022*puff
        thick = .067+.015*puff+.008*rise
        rows.append([(x+nx*r*u/d, y+ny*r*u/d,
                      top+thick*(v-1)-.022*max(0, -u))
                     for u, v in c.circle(5 if low else 8, pi/2)])
    m.stack(rows, "IvoryFurKnit", loop=True)


def rollbar(m, low):
    # One bent tube, with diagonal colour breaks following the bend.
    path = [(-.355, .528), (-.355, .799), (-.355, .896), (-.318, .988),
            (-.23, 1.025), (-.115, 1.025), (0, 1.025), (.115, 1.025),
            (.23, 1.025), (.318, .988), (.355, .896), (.355, .799), (.355, .528)]
    if low:
        path = path[:1]+path[2:-2]+path[-1:]
    start = len(m.verts)
    PropMesh.peppermint(m, path, .043, sides=3 if low else 5, slant=.75)
    deco.turned(m, start, (0, .485, 0), 0)


def cargo(m, low):
    # Gather the wool around the neck of the sack beneath the parcel.
    m.stack([[(rx*a, y+ry*b, z) for a, b in c.circle(8 if low else 12)]
             for y, z, rx, ry in ((.735, .62, .207, .137), (.723, .788, .283, .161),
                                  (.735, .907, .219, .152), (.724, .959, .131, .092),
                                  (.723, 1.024, .213, .133))], "RedWool")
    m.profile((0, .723, .964), [(-.025, .148), (.015, .144)], k.GOLD, 8)
    m.block((0, .73, 1.047), (.251, .167, .148), "GiftPaint")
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
    c.define("IvoryFurKnit", "FFF9E7", .94, coat=0)
    c.define("RedWool", "CD0724", .82, coat=.06)
    c.define("GiftPaint", "FFB71C", .32, .23, .87)
    c.define("EmeraldRibbon", "007349", .49, coat=.14)
    root, body, m = k.start(asset, "008349", low, EXHAUST, "01", k.RED,
                            "Silver", "SaddleLeather", .668, spokes=4, scoop=True)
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
    rollbar(m, low)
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
        # Bells at the rollbar bends, braced down to the parcel rack.
        m.tube([(s*.355, .485, .894), (s*.326, .794, .863),
                (s*.248, 1.018, .799)], .027, k.RED)
        m.ball((s*.348, .481, .951), (.059, .06, .064), k.GOLD, 6 if low else 8, 2 if low else 3)
        if low:
            continue
        m.panel([(s*.348+u, .421, .941+v) for u, v in c.rounded(.075, .011, 0)], k.DARK)
        for i in range(3):
            y = -.245+i*.043
            m.panel([(s*.557, y+u+.165*v, .379+v) for u, v in
                     c.rounded(.025, .107, 0)], k.WHITE, s < 0)
        m.tube([(s*.38, -.802, .397), (s*.384, -.806, .477),
                (s*.339, -.805, .543), (s*.25, -.805, .577), (0, -.805, .58)],
               .013, k.WHITE, 'Y', 4)
    m.badge((0, -.625, .617), .068, k.GOLD, 'Z', .411, k.RED)
    if low:
        for s in k.SIDES:
            m.panel([(s*x, -1.206, z) for x, z in
                     ((0, .618), (.15, .61), (.145, .698), (.083, .68))],
                    "VermilionSilk", s < 0)
        deco.bead(m, (0, -1.202, .626), .028, "VermilionSilk", 4)
    else:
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
            # A return over the trailing edge catches powder thrown by the tyre.
            m.strip([[(s*(.611+u), y, z) for u in (-.112, .112)]
                     for y, z in ((.894, .535), (.98, .466), (1.019, .348))], k.DARK,
                    reverse=s < 0)
            k.arch_crust(m, s, k.REAR, .62, .59)
            for i in range(4):
                x = .542+.047*i
                m.panel([(s*(x+u), 1.067-.165*(z-.084)+i*.001, z)
                         for u, z in ((-.034, .149), (.03, .15), (.028, .21),
                                      (-.043, .262+.033*cos(i*3)), (-.024, .208))],
                        "TrimDirtStone" if i % 2 else "WheelMudStone", s > 0)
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
