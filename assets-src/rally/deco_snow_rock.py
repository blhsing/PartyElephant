"""Three frost-split stones with wind-packed crowns and an icicle fringe."""
from math import cos, sin
import rally_common as c
import rally_deco_kit as d

ASSET = "deco_snow_rock"
BUDGET = 1500
STONES = (((-.36, .22, 0), (.753, .674, 1.013)),
          ((.532, .136, 0), (.563, .58, .674)),
          ((.056, -.473, 0), (.516, .388, .418)))


def build():
    m = c.Mesh()
    for i, (p, size) in enumerate(STONES):
        d.boulder(m, p, size, i+.29, 13, extra_snow=.129)
        x, y, z = p
        w, depth, h = size
        for j in range(7):
            a = -2.281+j*.326
            # Packed snow scallops project beyond the stone shoulder.
            px = x+w*(.164+.82*cos(a))
            py = y+depth*(-.067+.82*sin(a))
            pz = z+h*(.936+.044*sin(4*j))
            m.ball((px, py, pz), (.224*w, .252*depth, .168*h), "Powder", 7, 2)
            if i < 2:
                qx, qy = px+.1*w*cos(a), py+.11*depth*sin(a)
                length = h*(.232+.136*sin(5*j+i))
                d.jewel(m, (qx, qy, pz-length),
                        [(qx+.043*u, qy+.043*v, pz-.043) for u, v in c.circle(5)],
                        (qx, qy, pz+.03), "IceGlass", j % 3 != 1)
    # Closely spaced meltwater daggers under the exposed front stone.
    (x, y, z), (w, depth, h) = STONES[2]
    for j, length in enumerate((.115, .189, .267, .149, .207)):
        a = -1.49+.194*j
        px = x+w*(.164+.964*cos(a))
        py = y+depth*(-.067+.988*sin(a))
        pz = z+h*.931
        radius = .027+.056*length
        m.stack([[(px+u*r, py+v*r, pz-drop) for u, v in c.circle(6)]
                 for drop, r in ((length, .003), (.081, radius*.853),
                                  (.037, radius), (0, .82*radius))], "IceGlass")
    for i, (x, y) in enumerate(((-.975, -.174), (-.642, -.526), (.564, -.498),
                                (.986, -.189), (.413, .631))):
        d.rushes(m, (x, y, 0), .302+.138*cos(i*2.04), i)
        m.ball((x, y, .057), (.229, .164, .057), "Powder", 8, 2)
    m.emit("FrostedOutcrop", c.new_root(ASSET))
