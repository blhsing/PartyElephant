"""Road runs along Y. The frozen creek crosses along X through both long faces."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_stone_arch_bridge"
BUDGET = 16400
TEX_RES = 1024
MANIFEST = {
    "size": [17.391, 11.292, 24],
    "attach": "Road centre, top z=0. Open 12 m deck, landings at y=+/-12.",
    "animated": {},
    "notes": "Road along Y. One 15 m span opens through both long sides (X = +/-6). Ice extends along X.",
}


R = 7.5
SPRING = -9.38
COUNT = 29
# Darker than the deck, with a pale dressed ring to pick out the opening.
STONE = ("QuarryStone", "UmberGranite", "HearthStoneGrey", "SableStone", "UmberGranite")
for key, tone in zip(STONE[:4], ("615953", "58514D", "74685E", "4D4746")):
    c.define(key, tone, .89, coat=.025)
c.define("CutLimestone", "BCA58F", .81, coat=.037)
c.define("WeatheredStone", "9B897B", .87, coat=.035)
END = 11.16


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
        # The recessed returns carry a stepped bearing under each landing.
        m.box((0, s*(END+R)/2, -4.851), (11.74, END-R, 9.129), "DuskSlate", 0)
        m.box((0, s*9.35, -10.104), (11.96, 3.98, 1.792), "SableStone", 0)
        m.box((0, s*11.474, -.661), (11.94, .967, .536), "UmberGranite", 0)
        for x in (-5.23, -3.14, -1.05, 1.05, 3.14, 5.23):
            m.prism([(s*a, z) for a, z in ((11.09, -1.72), (11.304, -1.72),
                     (11.793, -.906), (11.09, -.906))], x-.413, x+.413, "QuarryStone", "X")
            m.smooth[-2:] = [False, False]
        # Continue the courses around the return, flush with the end of the deck.
        for row in range(10):
            joints = [-5.87]+([-4.409, -1.47, 1.47, 4.409] if row%2 else [-2.94, 0, 2.94])+[5.87]
            for j, (a, b) in enumerate(zip(joints, joints[1:])):
                d.patch(m, [((a+b)/2-s*u, s*(END+.014), -8.777+.878*row+v)
                            for u, v in c.rounded(b-a-.036, .841, 0)], STONE[(j+2*row)%5], False)
    for j in range(COUNT):
        key = j == COUNT//2
        mat = "KeyLimestone" if key else ("WeatheredStone", "CutLimestone", "CutLimestone")[j%3]
        rings = []
        edge = 6.21 if key else 6
        crown = R+1.02+.265*key
        for a in ((j+.021)*pi/COUNT, (j+.979)*pi/COUNT):
            rings.append([(x, r*cos(a), SPRING+r*sin(a)) for x, r in
                          ((-edge, R), (edge, R), (edge, crown), (-edge, crown))])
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
            n = max(2, round((END-start)/1.62))
            cuts = [start]+[start+(END-start)*(i+.21*(-1)**j)/n for i in range(1, n)]+[END]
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
        y = s*9.947
        for j in range(9):
            m.box((side*5.938, y, -8.892+.974*j), (.425, 1.81, .957),
                  "SableStone" if j%2 else "QuarryStone", 0)
        for z in (-9.39, -4.129, -.843):
            m.box((side*5.983, y, z), (.708, 2.354, .414), "WeatheredStone", 0)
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
    # A wreath hangs from the projecting key on each long elevation.
    m.cyl((side*6.241, 0, -.692), .172, .372, "Brass", "X", 8)
    start = len(m.verts)
    d.wreath(m, (0, 0, 0), .928, 18)
    d.turned(m, start, (side*6.359, 0, -1.415), side*pi/2)
    d.star(m, (side*6.427, 0, -1.344), .417, angle=side*pi/2)
    for s in (-1, 1):
        k.puff(m, (side*6.314, s*.354, -.687), (.309, .484, .196), s+side, 9)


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
        m.box((s*6.091, 0, -.296), (.726, 24, .396), "KeyLimestone", 0)
        for j in range(16):
            y = -11.25+1.5*j
            d.patch(m, [(s*5.282+u, y+v, .003) for u, v in c.rounded(.44, 1.472, 0)],
                    "RiverStone" if j%2 else "KeyLimestone", False)
        for j in range(9):
            y = (j-4)*2.646
            k.puff(m, (s*6.378, y, -.077), (.336, 1.334, .272+.097*sin(j*4+s)), j, 10)
    m.emit("FlagstoneDeck", root)
    m = k.Mesh()
    # Carry the stream well past the long deck edges. The sinuous banks
    # and lines of trapped air share the same cross-sections along X.
    sections = []
    banks = []
    for i in range(29):
        x = (i-14)*.62
        shift = .208*sin(.68*x)+.132*cos(1.13*x)
        half = 6.72+.452*cos(.89*x)+.121*sin(1.74*x)
        banks.append((x, shift, half))
        sections.append([(x, shift+u*half, z) for u, z in
                        ((-.991, -11), (1, -11), (1, -10.791), (.969, -10.706),
                         (-.962, -10.706), (-1, -10.803))])
    m.stack(sections, "BlueIce", caps=False)
    for j in range(7):
        path = [(x, dy+(j-3)*half*.257+.16*sin(.974*x+j*1.84), -10.69)
                for x, dy, half in banks[::2]]
        d.wire(m, path, .036 if j%2 else .052, "IceVein", 4)
    for s in (-1, 1):
        for j, (x, dy, half) in enumerate(banks[2::4]):
            k.puff(m, (x, dy+s*half, -10.504), (1.163, .886, .39+.067*sin(j)), j+s, 10)
        for j in (-1, 1):
            k.crag(m, (s*7.533, j*5.889, -10.778), (.739, .786, .877), s+j*.43, 7)
    m.emit("FrozenCreek", root)
