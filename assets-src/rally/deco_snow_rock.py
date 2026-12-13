"""Three slate outcrops under sagging powder, with holly, frosted oats and meltwater icicles."""
from math import cos, sin
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "deco_snow_rock"
BUDGET = 3000
MANIFEST = {
    "size": [2.357, 1.307, 1.795],
    "attach": "Ground centre. Icicles face -Y.",
    "animated": {},
    "notes": "Three slate outcrops under sagging powder, with holly, frosted oats and meltwater icicles.",
}


STONES = (((-.36, .22, 0), (.753, .674, 1.013)),
          ((.532, .136, 0), (.563, .58, .674)),
          ((.056, -.473, 0), (.516, .388, .418)))


def build():
    m = k.Mesh()
    for i, (p, radii) in enumerate(STONES):
        crown = k.crag(m, p, radii, i+.29, 12)
        k.wind_mark(m, crown[4:6], 8, 7, .008)
        x, y, _ = p
        w, b, h = radii
        # Trail the snow down into the hollows between the stones. Keep the
        # middle of the dark face visible below a broken fringe of icicles.
        for j, index in enumerate((8, 10, 12, 14)):
            u, v, z = crown[2][index]
            reach = .216+.102*cos(j*2.75+i)
            k.puff(m, (u, v, z+.045*h), (.345*w, .269*b, reach*h), i+j, 8)
            k.fang(m, (u, v-.149*b, z), h*(.314+.142*sin(5*j+i)), .069*w, j)
            a, t, height = crown[5][index]
            d.glint(m, (a, t, height+.018), .049+.025*cos(3*j+i))
    for x, y, size in ((-.54, -.35, .34), (.59, -.42, .26), (.19, .56, .25)):
        k.puff(m, (x, y, .166), (size, .261, .172), x, 8)
    for i, (x, y) in enumerate(((-.975, -.174), (-.642, -.526), (.564, -.498),
                                (.986, -.189), (.413, .631))):
        d.rushes(m, (x, y, .052), .344+.103*cos(i*2.04), i, 6)
        k.puff(m, (x, y, .105), (.252, .196, .116), i, 8)
    d.sprig(m, (-.56, -.719, .143), .466, -.45)
    m.holly((-.482, -.779, .209), .229)
    k.fit(m, (-1.1785, -.8975, 0), (1.1785, .8975, 1.307))
    m.emit("FrostedOutcrop", c.new_root(ASSET))
