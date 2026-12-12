"""Five poured pillars with a brass-rimmed hurricane shade."""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_candle_cluster"
BUDGET = 1500
PILLARS = ((-.329, .194, .218, .97), (.139, .231, .222, 1.292),
           (.492, -.081, .19, .854), (.031, -.253, .201, .726),
           (-.436, -.259, .176, .547))
c.define("HoneyWax", "FFCE83", rough=.57, coat=.18)
c.define("CranberryWax", "B70E30", rough=.49, coat=.22)


def pillar(m, i, x, y, r, h):
    wax = ("CranberryWax", "Candle", "HoneyWax", "CranberryWax", "Candle")[i]
    rows = []
    for z, w, amp in ((0, .97, 0), (.038, 1, 0), (h-.068, 1, .65),
                      (h, .98, 1), (h+.008, .8, 1), (h-.045, .56, 0)):
        rows.append([(x+u*r*w, y+v*r*w, z+amp*.019*sin(j*4+i))
                     for j, (u, v) in enumerate(c.circle(12))])
    m.stack(rows, wax)
    for j in range(6):
        a = j*2.399+i
        length = .126+.095*sin(i*9+j*4.4)
        w = .034+.009*cos(j*11)
        m.stack([[(x+r*cos(a)+u*w*k, y+r*sin(a)+v*w*k, z)
                  for u, v in c.circle(5)] for z, k in
                 ((h-.038-length, .38), (h-.01-length, 1), (h-.01, .89))], wax)
    m.profile((x, y, h-.047), [(0, .012), (.086, .009)], "Charcoal", 5)
    d.flame(m, (x, y, h+.008), .225+r*.245)


def build():
    root = c.new_root(ASSET)
    m = c.Mesh()
    for i, spec in enumerate(PILLARS):
        pillar(m, i, *spec)
    x, y, _, _ = PILLARS[4]
    m.stack([[(x+.213*u, y+.213*v, z) for u, v in c.circle(14)]
             for z in (.031, .877)], "GlassClear")
    # Open the shade above the flame and below the brass foot.
    for data in (m.faces, m.smooth, m.colors):
        del data[-2:]
    for z in (.04, .862):
        m.profile((x, y, z), [(-.023, .224), (.014, .224)], "Brass", 12)
    belt = [(-.647, -.26), (-.578, -.423), (-.433, -.485), (.078, -.466),
            (.589, -.266), (.693, -.112), (.617, .105), (.278, .423),
            (.087, .451), (-.395, .412), (-.55, .276), (-.647, -.26)]
    d.strip(m, [[(x, y, z) for z in (.143, .263)] for x, y in belt], "VermilionSilk")
    for s in (-1, 1):
        d.sprig(m, (.013, -.462, .026), .32, -.29 if s > 0 else 3.49)
        for j in range(3):
            d.bead(m, (s*(.21+.05*cos(j*2.09)), -.494, .124+.054*sin(j*2.09)), .049, "Berry")
    d.bow(m, (0, -.5, .236), .198)
    m.emit("AdventPillars", root)
