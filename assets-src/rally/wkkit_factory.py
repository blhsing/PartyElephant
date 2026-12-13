"""North Pole Works hardware and paint. Dimensions in Blender metres."""
from math import cos, sin, pi, tau
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

c.define("WorksGreen", "064C46", rough=.26, metal=.38, coat=.84)
c.define("WorksPort", "750F27", rough=.28, metal=.32, coat=.91)
c.define("WorksBlue", "152D40", rough=.38, metal=.62, coat=.28)
c.define("DriveMat", "293447", rough=.68, coat=.05)
c.define("Cleat", "4E6272", rough=.48, metal=.19, coat=.18)
c.define("Beech", "CB7740", rough=.48, coat=.35)
c.define("WorksGold", "F6AE37", rough=.24, metal=.76, coat=.49)
c.define("Pilot", "FF982E", rough=.18, coat=.5, glow=3.3)
c.define("ArcMint", "62FFE1", rough=.19, coat=.39, glow=3)


def bias(m, x, y, z, width, length, count, angle=0):
    """Flush candy paint. Clip the end stripes square to the module seam."""
    start = len(m.verts)
    w, h = width/2, length/2
    step = length/count
    d.patch(m, [(-w, -h, 0), (w, -h, 0), (w, h, 0), (-w, h, 0)], "CaneRed")
    for j in range(count):
        a = -h+j*step
        d.patch(m, [(-w, a, .004), (w, a+step*.47, .004),
                    (w, a+step*.98, .004), (-w, a+step*.51, .004)], "CaneIvory")
    d.turned(m, start, (x, y, z), angle)


def arrow(m, x, y, z, span, reach, band, key, height=.015):
    """Solid V-shaped cleat pointing along -Y. y is the nose."""
    m.prism([(x+u*span/2, y+v) for u, v in (
        (-1, reach), (0, 0), (1, reach), (1, reach+band),
        (0, band), (-1, reach+band))], z-height, z, key, 'Z')


def stud(m, x, y, z, radius=.088):
    m.profile((x, y, z), [(-.034, radius), (-.006, radius), (0, .78*radius)],
              "WorksGold", 6)


def lens(m, x, y, z, radius, key, height=.06):
    """Flush signal with a flared brass bezel. z is the crown."""
    m.profile((x, y, z), [(-height, radius), (-height*.36, radius),
              (-height*.33, radius*.8), (0, radius*.62)],
              ["Brass", "WorksGold", key], 8)


def gift(m, p, w, h, paper, ribbon, angle=0, bow=True):
    start = len(m.verts)
    m.box((0, 0, h*.46), (w*.96, w*.86, h*.92), paper, 0, .04*w)
    m.box((0, 0, h*.91), (w, w*.90, h*.18), paper, 0, .035*w)
    m.box((0, 0, .505*h), (w*.19, w*.91, h*1.01), ribbon, 0, .012*w)
    m.box((0, 0, .502*h), (w*1.012, w*.17, h*1.004), ribbon, 0, .012*w)
    if bow:
        d.bow(m, (0, 0, h*1.015), w*.36, ribbon, tails=False)
    d.turned(m, start, p, angle)


def gear(m, p, r, teeth=12, key="WorksGold"):
    """Stamped gear, turned boss and pierced-look dark relief, facing -Y."""
    x, y, z = p
    points = []
    for i in range(teeth):
        for da, k in ((-.34, .802), (-.19, 1), (.19, 1), (.34, .802)):
            a = tau*(i+da)/teeth
            points.append((x+r*k*cos(a), z+r*k*sin(a)))
    m.prism(points, y-r*.13, y+r*.13, key)
    m.profile(p, [(-.26*r, .20*r), (-.22*r, .32*r), (-.12*r, .34*r)], "Brass", 10, 'Y')
    m.cyl((x, y-.275*r, z), .164*r, .08*r, "Silver", 'Y', 6)
    for u, v in c.circle(5):
        d.patch(m, [(x+(.56*u+.136*a)*r, y-.134*r, z+(.56*v+.136*b)*r)
                    for a, b in c.circle(7)], "WorksBlue")


def gauge(m, p, r):
    x, y, z = p
    m.profile(p, [(-.28*r, .86*r), (-.21*r, r), (.02*r, r)], "WorksGold", 16, 'Y')
    m.cyl((x, y-.29*r, z), r*.805, .04*r, "Lamp", 'Y', 16)
    for j in range(9):
        t = j*pi/6-pi/6
        m.rod((x+.54*r*cos(t), y-.32*r, z+.54*r*sin(t)),
              (x+.73*r*cos(t), y-.32*r, z+.73*r*sin(t)),
              .04*r, "Red" if j < 3 else "WorksBlue", 4)
    m.rod((x-.13*r, y-.37*r, z-.15*r), (x+.41*r, y-.37*r, z+.48*r),
          .084*r, "Berry", 5, .018*r)
    m.bead((x, y-.38*r, z), .113*r, "WorksBlue")


def swag(m, p, span, sag, count, flags=False, angle=0):
    """Evergreen festoon with alternating lamps and optional silk pennants."""
    start = len(m.verts)
    path = []
    for i in range(count+1):
        t = i/count
        x, z = span*(t-.5), -4*sag*t*(1-t)
        path.append((x, 0, z))
        if i < count:
            d.bead(m, (x, -.145*sag, z-.14*sag), .15*sag, d.LIGHTS[i % 4], 5)
            if flags:
                w = span/count
                d.patch(m, [(x, 0, z), (x+w*.5, -.11, z-.94*sag),
                            (x+w, 0, -4*sag*(t+1/count)*(1-t-1/count))],
                        ("RubySilk", "GiltSilk", "Bottle")[i % 3])
    d.wire(m, path, sag*.157, "Fir", 5)
    d.turned(m, start, p, angle)
