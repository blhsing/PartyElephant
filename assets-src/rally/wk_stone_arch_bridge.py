"""Single semicircular span over a frozen creek. Lanterns mounted below deck level."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_stone_arch_bridge"
BUDGET = 14000
TEX_RES = 1024
MANIFEST = {
    "size": [14.118, 11.278, 24],
    "attach": "Road centre, top z=0. Open 12 m deck, landings at y=+/-12.",
    "animated": {},
    "notes": "Open 12 m stone deck over a 15 m semicircular span. Creek bed at Z = -11 m.",
}


R = 7.5
SPRING = -9.38
COUNT = 29
STONE = ("ArchStone", "MoonStone", "CairnStone", "RiverStone", "MoonStone")


def arch(m):
    # A continuous recessed vault backs the joints in the wedge stones.
    rows = []
    for j in range(COUNT+1):
        a = j*pi/COUNT
        y, z = (R+.057)*cos(a), SPRING+(R+.057)*sin(a)
        rows.append([(x, y, h) for x, h in
                     ((-5.867, z), (5.867, z), (5.867, -.324), (-5.867, -.324))])
    m.stack(rows, "DuskSlate", caps=False)
    for s in (-1, 1):
        m.box((0, s*9.76, -4.851), (11.74, 4.48, 9.129), "DuskSlate", 0)
        m.box((0, s*9.68, -10.104), (11.96, 4.64, 1.792), "RiverStone", 0)
    for j in range(COUNT):
        key = j == COUNT//2
        mat = "KeyLimestone" if key else ("ArchStone", "KeyLimestone", "MoonStone")[j%3]
        rings = []
        for a in ((j+.013)*pi/COUNT, (j+.987)*pi/COUNT):
            rings.append([(x, r*cos(a), SPRING+r*sin(a)) for x, r in
                          ((-6, R), (6, R), (6, R+1.02+.265*key), (-6, R+1.02+.265*key))])
        m.stack(rings, mat, smooth=False)
    for s in (-1, 1):
        for j in range(15):
            a = .36+j*(pi-.72)/14
            r = R+.076
            k.fang(m, (s*5.739, r*cos(a), SPRING+r*sin(a)),
                   .447+1.26*cos(j*3.96+s)**2, .132+.083*cos(j)**2, j+s)


def masonry(m, side):
    # Clip each bed of ashlar to the outside of the dressed arch ring.
    def line(z):
        return max(0, (R+1.017)**2-(z-SPRING)**2)**.5
    for s in (-1, 1):
        for j in range(11):
            lo = SPRING+.821*j+.011
            hi = lo+.791
            start = line(lo)
            end = line(hi)
            n = max(2, round((12-start)/1.62))
            cuts = [start]+[start+(12-start)*(i+.21*(-1)**j)/n for i in range(1, n)]+[12]
            for i in range(n):
                y, v = cuts[i], cuts[i+1]-.019
                u = end if i == 0 else y
                poly = [(y, lo), (v, lo), (v, hi), (u, hi)]
                if i == 0 and start-end > .14:
                    poly.extend((line(z), z) for z in (hi-.26, hi-.53))
                x = 5.93+.039*sin(i*2.54+j*4+s)
                mat = STONE[(i+2*j+s)%5]
                if i == 0:
                    m.stack([[(side*t, s*a, z) for a, z in poly] for t in (5.798, x)],
                            mat, smooth=False)
                else:
                    # Flush inset stones share a continuous dark mortar bed.
                    face = [(side*5.885, s*a, z) for a, z in poly]
                    d.patch(m, face if side*s>0 else face[::-1], mat, False)
        y = s*10.365
        for j in range(9):
            m.box((side*5.938, y, -8.892+.974*j), (.425, 1.81, .957),
                  "RiverStone" if j%2 else "MoonStone", 0)
        for z in (-9.39, -4.129, -.843):
            m.box((side*5.983, y, z), (.708, 2.354, .414), "KeyLimestone", 0)
            k.puff(m, (side*6.144, y, z+.219), (.352, 1.225, .246), z+s, 10)
        x = side*6.423
        m.box((side*6.252, y, -3.814), (1.29, .858, .223), "SledIron", 0)
        k.puff(m, (side*6.59, y, -3.68), (.399, .517, .189), y, 8)
        m.rod((side*6.13, y, -4.837), (x, y, -3.91), .116, "Brass")
        k.lantern(m, (x, y, -3.71), 1.471)
        start = len(m.verts)
        d.wreath(m, (0, 0, 0), .813, 12)
        d.turned(m, start, (side*6.186, y, -6.227), side*pi/2)
        m.cyl((side*6.245, s*9.98, -.737), .139, .548, 'Brass', 'X', 6)
        k.festoon(m, (side*6.113, s*.11, -.651), (side*6.493, s*9.98, -.737),
                  1.963, 14, .115)
    # A brass pin passes through the keystone and carries both light strings.
    m.cyl((side*6.015, 0, -.662), .161, .318, "Brass", "X", 8)
    m.rod((side*6.092, 0, -.658), (side*6.092, 0, -1.375), .043, "GoldMetal")
    d.bow(m, (side*6.066, 0, -.68), .684, angle=side*pi/2)
    d.star(m, (side*6.092, 0, -1.379), .493, angle=side*pi/2)


def rosette(m, y, r):
    """Eight-point limestone compass, inlaid into a dark stone roundel."""
    for f, z, mat in ((1, .002, "RiverStone"), (.95, .004, "KeyLimestone"),
                      (.891, .006, "DuskSlate")):
        d.patch(m, [(u*r*f, y+v*r*f, z) for u, v in c.circle(32)], mat, False)
    for j, (u, v) in enumerate(c.circle(8)):
        length = .835 if j%2==0 else .644
        for sign in (-1, 1):
            pts = [(0, y, .008), (r*length*u, y+r*length*v, .008),
                   (r*(.223*u-sign*.092*v), y+r*(.223*v+sign*.092*u), .008)]
            d.patch(m, pts[::sign], "KeyLimestone" if sign==1 else "ArchStone", False)


def build():
    root = c.new_root(ASSET)
    m = k.Mesh()
    arch(m)
    for s in (-1, 1):
        masonry(m, s)
    m.emit("VoussoirsAndPierLights", root)
    m = k.Mesh()
    m.box((0, 0, -.218), (12, 24, .427), "RiverStone", 0)
    for i in range(16):
        y = -11.25+1.5*i
        # Running bond with half blocks at alternate ends.
        joints = [-6]+([-4.5, -1.5, 1.5, 4.5] if i%2 else [-3, 0, 3])+[6]
        for j, (a, b) in enumerate(zip(joints, joints[1:])):
            d.patch(m, [((a+b)*.5+u, y+v, 0) for u, v in c.rounded(b-a-.028, 1.472, 0)],
                    ("MoonStone", "CairnStone", "ArchStone")[(i+j*2)%3], False)
    for y in (-8.25, 0, 8.25):
        rosette(m, y, 1.84 if not y else 1.02)
    for s in (-1, 1):
        m.box((s*5.847, 0, -.287), (.328, 24, .407), "KeyLimestone", 0)
        for j in range(16):
            y = -11.25+1.5*j
            d.patch(m, [(s*5.282+u, y+v, .003) for u, v in c.rounded(.44, 1.472, 0)],
                    "RiverStone" if j%2 else "KeyLimestone", False)
        for j in range(9):
            y = (j-4)*2.646
            k.puff(m, (s*5.978, y, -.048), (.336, 1.367, .224+.102*sin(j*4+s)), j, 10)
    m.emit("FlagstoneDeck", root)
    m = k.Mesh()
    m.box((0, 0, -10.866), (12.841, 15.628, .268), "BlueIce", .076)
    for j in range(9):
        y = (j-4)*1.643
        path = [((i-5)*1.256, y+.238*sin(i*1.94+j), -10.72) for i in range(11)]
        d.wire(m, path, .033, "IceVein", 4)
    for s in (-1, 1):
        for j in range(6):
            k.puff(m, ((j-2.5)*2.036, s*7.136, -10.599), (1.42, .923, .368), j+s, 9)
    m.emit("FrozenCreek", root)
