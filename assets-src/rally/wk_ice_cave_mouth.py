"""Static ice vault facing -Y. The entire 14 by 7 m swept road stays clear."""
from math import pi, cos, sin, asin
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_ice_cave_mouth"
BUDGET = 14800
TEX_RES = 1024
MANIFEST = {
    "size": [22, 12.5, 8],
    "attach": "Road centre, snowy entrance at Y=-4, open exit at Y=+4.",
    "animated": {},
    "notes": "14 x 7 m clear rectangular bore. Arched roof rises above the clearance box.",
}

RX, RZ, SPRING = 9.24, 7.46, 2.68
ANGLES = [j*pi/48 for j in range(-24, 25)]


def arch(a, y, offset=0):
    """Nested elliptical section. The central throat is slightly tighter."""
    return ((RX+offset)*sin(a), y, SPRING+(RZ+offset)*cos(a))


def vault(m):
    # Sweep through the opening. The darker core recedes behind the two
    # clear rims, and the inner contour narrows halfway down the tunnel.
    rows, front, back = [], [], []
    for a in ANGLES:
        wave = .114*sin(13*a)+.073*cos(21*a)
        reach = .19*cos(12*a)+.087*sin(17*a)
        shell = 1.31+.23*sin(5*a)+wave
        rows.append([arch(a, y, r) for y, r in (
            (-3.09+reach, .224), (-2.83+reach, .052), (-1.52, .064+wave*.33),
            (-.12, -.079), (1.72, .057-wave*.36), (3.13, .108),
            (3.46, .36), (3.23, shell-.194), (1.53, shell+.08),
            (-1.47, shell+.028), (-2.955+reach, shell-.12))])
        for end, rings in ((-1, front), (1, back)):
            y = 3.22+end*reach
            rings.append([arch(a, end*(y+v), r) for v, r in (
                (-.61, .142), (-.26, -.018), (.16, -.081+wave*.25),
                (.398, .183), (.472, shell*.53), (.29, shell),
                (-.068, shell+.125), (-.61, shell-.135))])
    m.stack(rows, "DeepIce")
    m.stack(front, "CascadeIce")
    m.stack(back, "IceGlass")

    # Nested cyan faults reveal the soffit even from a low approach angle.
    for j, y in enumerate((-2.64, -.09, 2.59)):
        curve = [arch(a, y+.048*sin(a*16+j), (-.117 if j==1 else .026)+.019*cos(10*a+j)) for a in ANGLES]
        d.tube(m, curve, .094 if j!=1 else .121, "Aurora", 6)
    for i in range(-10, 11):
        a = i*.137
        d.strip(m, [[arch(a+v, y, r) for v in (.012, -.012)] for y, r in
                    ((-2.59, .018), (-1.52, -.032), (-.12, -.101), (1.72, -.036), (2.614, .013))],
                "IceVein")


def blanket(m):
    # Rounded, wind-loaded snow rolls over the arch and pinches away
    # at both shoulders. Cross sections close underneath the ice.
    rows = []
    for j in range(-30, 31):
        a = j*.046
        taper = .14+.86*max(0, 1-(abs(a)/1.38)**8)**.5
        r = 1.281+.225*sin(5*a)+.109*sin(13*a)
        row = []
        for y, h in ((-3.164, -.398), (-3.626, -.527), (-3.853, -.337),
                     (-3.92, .039), (-3.735, .417), (-3.24, .642),
                     (-2.3, .836), (-1.14, .934), (.21, 1.023), (1.54, .881),
                     (2.79, .756), (3.49, .534), (3.842, .231), (3.936, -.104),
                     (3.692, -.422), (3.124, -.316)):
            wave = .169*sin(9*a+y)+.104*cos(19*a-y*1.72)+.057*sin(27*a+3*y)
            row.append(arch(a, y*(.78+.22*taper)+.39*wave, r+(h+wave)*taper))
        rows.append(row)
    m.stack(rows, "Powder")
    for j in range(-9, 10):
        a = .13*j
        p = arch(a, -3.52+.081*sin(j), 1.38+.184*sin(5*a))
        k.puff(m, p, (1.13-.436*abs(sin(a)), .62, .532+.201*sin(j*2.25)**2),
               j, 11, .83, pitch=-.817*sin(a))


def lip(m, end):
    # Each tooth is rooted in the ice ring, with long fangs at the haunches.
    count = 42 if end<0 else 28
    for j in range(count+1):
        a = (j/count-.5)*2.52
        x, _, z = arch(a, 0, .418)
        y = end*(3.39+end*(.19*cos(12*a)+.087*sin(17*a)))
        height = .63+1.64*cos(2.116*j+end)**4+.334*sin(1.9*j)**2
        h = min(height, z-7.08 if abs(x)<7.46 else z-.586)
        k.fang(m, (x, y, z), h, .159+.142*cos(j*5.24)**2, j,
               ("MilkIce", "IceGlass", "IceVein", "CascadeIce")[j%4])
    if end>0:
        return
    # Five attachment points follow the brow. Warm light in front of the ice.
    anchors = []
    for i in range(-2, 3):
        x = i*4.023
        a = asin(x/(RX+.733))
        p = arch(a, -4.17, .733)
        anchors.append(p)
        m.rod(arch(a, -2.63, .733), p, .079, "Brass", 6)
        d.bow(m, p, .529)
        if abs(i)==2:
            m.rod(p, (x, p[1], p[2]-1.367), .041, "Brass", 6)
            d.star(m, (x, p[1], p[2]-1.677), .67, angle=0)
    for a, b in zip(anchors, anchors[1:]):
        k.festoon(m, a, b, .601, 9, .134, warm=True)


def shoulder(m, s):
    # The feet splay away from the lane. Each grows directly into the
    # springing of the vault, backed by snow-laden slate and loose scree.
    for i in range(6):
        y = (i-2.5)*1.13
        x = s*(9.857+.142*cos(i))
        m.stack([[(x+s*u*r, y+v*.884, z) for u, v in c.circle(9)]
                 for z, r in ((0, 1.594), (1.1, 1.323), (2.66, .964),
                              (3.519, .982), (4.342, .682))],
                "BlueIce" if i%2 else "DeepIce")
        k.puff(m, (x, y, 4.177), (1.084, 1.127, .736), i+s, 10)
        m.rod((8.261*s, y, .47), (9.111*s, y, 3.014), .081, "Aurora", 6, .039)
    for i, (x, y, w, h) in enumerate(((10.71, 2.22, 1.533, 2.21),
            (11.248, .018, 1.52, 3.693), (10.92, -1.924, 1.433, 2.52),
            (9.57, -2.881, 1.47, 1.95), (8.263, -3.254, .979, 1.107),
            (11.54, -3.236, .887, 1.231), (8.181, 2.691, .967, .807))):
        k.crag(m, (s*x, y, 0), (w, 1.126, h), i+s, 8)
    for j in range(8):
        x = 8.221+.426*j
        y = -3.691+.316*cos(j*3.71)
        h = 1.817+2.514*sin(j*2.032+s)**2
        d.crystal(m, (s*x, y, .43), h, s*(j-3)*.064,
                  ("MilkIce", "IceGlass", "IceVein")[j%3])
        k.puff(m, (s*x, y, .493), (.672, .633, .456), j, 9)
        d.glint(m, (s*(x+.04*h*(j-3)), y-.134*h, .74*h+.43), .158)


def build():
    m = k.Mesh()
    vault(m)
    blanket(m)
    for s in (-1, 1):
        shoulder(m, s)
        lip(m, s)
    # Keep the road rectangle unchanged. Compress only the outlying talus
    # and extra snow at the crown to the documented placement dimensions.
    xs, ys, zs = zip(*m.verts)
    extent = {-1: -min(xs), 1: max(xs)}
    low, high, top = min(ys), max(ys), max(zs)
    def margin(t, bound, target):
        return t if t<=7 else 7+(t-7)*(target-7)/(bound-7)
    m.verts = [(s*margin(abs(x), extent[s], 11), 8*(y-low)/(high-low)-4, margin(z, top, 12.5))
               for x, y, z in m.verts for s in [1 if x>=0 else -1]]
    for face in m.faces:
        x, _, z = zip(*(m.verts[i] for i in face))
        if min(z)<7 and min(x)<7 and max(x)>-7:
            raise ValueError("Ice cave clearance breach at %s" % (m.verts[face[0]],))
    m.emit("RimeAndCrystalVault", c.new_root(ASSET))
