"""Wafer lift bridge. Leaf raises 0 to -65 degrees on local X about
(0,6.85,-.4). ChainL/R pivot on local X at (+/-6.24,6.85,5.2).
Aim local -Y at the respective Leaf lug and scale local Y by current
distance / closed length as the chain reels in. The wheel teeth and towers
are fixed. The red and white edge trim is entirely below the road.
"""
from math import atan2, cos, sin, hypot, pi
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, hinge, alert, lights, chevron, inlay, stripes, powder

ASSET = "wk_drawbridge"
BUDGET = 7600
RUN, DROP = 11.65, 5.48
LENGTH = hypot(RUN, DROP)
MANIFEST = {
    "size": [15.075, 7.869, 16],
    "attach": "Road centre of wafer gap u104..105. Approach from +Y. Leaf 12 x 0.8 x 14, top Z=0.",
    "animated": {"Leaf": "Local X at (0,6.85,-0.4), 0 to -65 degrees.",
                 **{"Chain"+side: f"Pivot ({x},6.85,5.2). Aim local -Y at Leaf-local ({x},-11.65,0.12). "
                    f"Set local X to atan2(-dz,-dy), local Y scale to distance/{LENGTH:.5f}."
                    for side, x in (("L", 6.24), ("R", -6.24))}},
    "notes": "Includes outboard clock towers and below-grade abutments. Chain deltas are target minus pivot in root space."
}
c.define("WKBiscuit", "D77B32", .67, coat=.14)
c.define("WKSteelWireRope", "86949B", .34, .87, .19)
c.define("WKToast", "AC501C", .61, coat=.21)


c.define("WKAmberOakPlank", "E49A4D", .49, coat=.32)
c.define("WKToffeeOakPlank", "BC632D", .48, coat=.29)


def wafer(m):
    m.box((0, 0, -.512), (11.901, 13.972, .576), "WKTeak", .046)
    # Sandwich grain, sugar filling and darker toasted edges.
    for z, mat in ((-.674, "WKToast"), (-.545, "Cream"), (-.408, "WKBiscuit"),
                   (-.278, "Icing")):
        m.box((0, 0, z), (12, 14, .117), mat, 0, .074)
    for i in range(14):
        y = (i-6.5)*.997
        m.box((0, y, -.13), (11.991, .969, .24),
              "WKToffeeOakPlank" if i % 3 == 0 else "WKAmberOakPlank", .047)
    for s in (-1, 1):
        for i in range(26):
            y = -6.63+i*.522
            # Fold the candy stripe down over the cut end of the oak.
            d.strip(m, [[(s*x, y+v, h) for v in ((.484, -.034) if s > 0 else (-.034, .484))]
                        for x, h in ((5.947, -.006), (6, -.054), (6, -.209))],
                    "CaneRed" if i % 2 else "CaneIvory")
            inlay(m, [(s*x, y+v) for x, v in
                      ((5.42, -.263), (5.947, -.034), (5.947, .484), (5.42, .255))],
                  -.006, "CaneRed" if i % 2 else "CaneIvory")
        for i in range(17):
            m.bead((s*5.15, -6.24+i*.78, -.015), .139, d.LIGHTS[i % 4], depth=.015)
        for y in (-4.8, 6.85):
            m.cyl((s*5.911, y, -.4), .274, .726, "Gunmetal", 'X', 10, .043)
            m.cyl((s*6.266, y, -.4), .21, .121, "GoldMetal", 'X', 10, .032)
        for y in (-5.45, 5.45):
            inlay(m, [(s*x, y+v) for x, v in ((.86, 0), (1.6, -.184), (4.92, 0),
                                               (1.6, .184))], -.005, "Icing")
        # Large iced diamond lattice down both shoulders.
        for j in range(5):
            y = (j-2)*1.95
            for t in (-1, 1):
                d.strip(m, [[(s*x, y+t*v+dy, -.004) for dy in (s*.082, -s*.082)]
                            for x, v in ((2.45, 0), (3.58, .97), (4.71, 0))], "Icing")
            m.glint((s*3.58, y, -.01), .494, "CaneRed", 'Z', 4, .018)
    for y in (-6.36, 6.36):
        stripes(m, 0, y, 10.16, .742, -.003, 15)
    for y in (-2.63, 0, 2.63):
        chevron(m, y, 4.473, 2.05, -.004, "WKTeak")
        chevron(m, y, 3.907, 1.45, 0, "Lamp")


def tower(m, s):
    x, y = s*6.891, 6.85
    m.box((x, y, 2.46), (.847, 1.326, 5.48), "WKTeak", .061)
    m.box((x, y, .239), (1.218, 1.927, .58), "Gunmetal", .065)
    for t in (-1, 1):
        m.box((x, y+t*.679, 2.88), (.605, .087, 4.79), "ClaretTin", 0, .04)
        for i in range(6):
            z = .731+.61*i
            d.patch(m, [(x+u, y+t*.729, z+v) for u, v in
                        ((-.302, -.288), (.302, .038), (.302, .289), (-.302, -.037))], "Icing")
        m.rod((x, y+t*.641, 1.73), (x, y+t*1.043, .372), .102, "Brass")
    for z in (.59, 3.91, 5.41):
        m.box((x, y, z), (.99, 1.565, .192), "Brass", 0, .064)
    m.box((x, y, 5.586), (1.118, 1.752, .213), "Bottle", .051)
    powder(m, (x, y, 5.766), (.644, 1.051, .389), s*.83, 14, 6)
    alert(m, (x, y, 5.996), .414)
    d.wreath(m, (x, y-.78, 4.579), .516, 10)
    start = len(m.verts)
    d.wreath(m, (0, 0, 0), .516, 10)
    d.turned(m, start, (x, y+.78, 4.579), pi)
    lights(m, [(x+s*.462, y+.51*sin(i*1.08), .72+.266*i)
               for i in range(13)], .096)
    # Spur wheel pressed onto the winding shaft, with an outboard nut.
    m.cyl((s*6.78, y, 5.2), .187, 1.388, "Steel", 'X', 10, .023)
    rim = []
    for i, (u, v) in enumerate(c.circle(40)):
        r = 1.096 if i % 4 in (1, 2) else .873
        rim.append((y+r*u, 5.2+r*v))
    m.prism(rim, s*6.346, s*6.474, "Brass", 'X')
    m.smooth[-2:] = [False, False]
    m.cyl((s*6.333, y, 5.2), .702, .071, "Gunmetal", 'X', 16, .026)
    m.glint((s*6.295, y, 5.2), .611, "WKFoil", 'X', 6)
    # Flanged winding drum, cable turns, and a capped nut on its axle.
    m.profile((0, y, 5.2), [(s*a, r) for a, r in
              ((5.891, .208), (5.944, .449), (6.023, .449), (6.05, .266),
               (6.201, .266), (6.218, .452), (6.289, .452))], "Brass", 14, 'X')
    for i in range(3):
        m.ring((s*(6.048+.073*i), y, 5.2), .281, .04, "WKSteelWireRope", 'X', 12, 4)
    m.cyl((s*5.89, y, 5.2), .176, .121, "Silver", 'X', 6, .029)
    m.cyl((s*6.52, y, -.4), .308, 1.628, "Brass", 'X', 12, .05)


def chain(root, s):
    m = Mesh()
    # Alternating planes of rolled oval stock, in local -Y along the haul.
    pitch = LENGTH/17
    for j in range(17):
        a = pi/2*(j % 2)+.26
        rows = []
        for u, v in c.circle(8):
            row = []
            for f, g in c.circle(4):
                w = u*(.206+.065*f)
                row.append((w*cos(a)-.065*g*sin(a), -(j+.5)*pitch+v*(.515+.065*f),
                            w*sin(a)+.065*g*cos(a)))
            rows.append(row)
        m.stack(rows, "Brass" if j % 4 == 1 else "Steel", loop=True)
    obj = m.emit("ChainL" if s > 0 else "ChainR", root, pos=(s*6.24, 6.85, 5.2))
    obj.rotation_euler[0] = atan2(DROP, RUN)


def build():
    root = c.new_root(ASSET)
    fixed, leaf = Mesh(), Mesh()
    wafer(leaf)
    hinge(leaf, "Leaf", root, (0, 6.85, -.4))
    for s in (-1, 1):
        fixed.box((0, s*7.666, -.594), (15, .668, 1.158), "WKTeak", .055)
        fixed.box((0, s*7.669, -.146), (14.95, .661, .278), "Bottle", .024)
        stripes(fixed, 0, s*7.666, 11.95, .612, -.003, 18)
        # Fixed bearing blocks below the winding towers.
        fixed.box((s*6.892, 6.874, -.598), (1.156, 1.815, 1.132), "WKLacquerOak", .058)
        for t in (-1, 1):
            fixed.cyl((s*7.458, 6.874+t*.583, -.501), .101, .081,
                      "GoldMetal", 'X', 8, .018)
        tower(fixed, s)
        chain(root, s)
    fixed.emit("AbutmentsAndClockwork", root)
