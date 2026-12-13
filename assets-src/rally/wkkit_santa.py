"""North-facing Nick. Local Y increases south along the straight from u83 to u95."""
from math import cos, sin, pi, tan
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

ANCHOR = "nick (375.956, 6, -128), heading 0, shared ground origin, face -Y"
LIP_START = -16*(88-87.16)
PIVOT = (8, -47+15.5*.3, 9.5+2.75*.3)

c.define("NickScarletFabric", "D20B28", .74, coat=.08)
c.define("NickFoldFabric", "990F29", .84, coat=0)
c.define("NickWool", "FFF9ED", .93, coat=0)
c.define("NickFurShade", "E0E8F3", .82, coat=.06)
c.define("NickHide", "281A29", .47, coat=.24)
c.define("NickPatent", "151626", .225, coat=.94)
c.define("NickGilt", "FFB831", .245, metal=.72, coat=.34)
c.define("NickLinenCord", "F5CE85", .78, coat=0)
c.define("NickPineKnit", "00554B", .68, coat=.11)
c.define("NickPane", "FFCE64", .15, coat=.92, glow=2.5, alpha=.55)


def road(y):
    """Height wrt nick. Hermite end tangents from RallyTrackModel, then additive lip."""
    if y < -78:
        return 4
    if y < -16:
        t = (y+78)/15.5
        return (4+2.75*t - 1.375*t*max(0, 1-t)**2
                + 1.375*max(0, t-3)**2*(4-t))
    if y <= 0:
        t = (y+16)/16
        return 15+1.375*t*(1-t)**2+max(0, y-LIP_START)*tan(.32)
    if y < 13:
        raise ValueError("u88..89 is the void")
    if y <= 29:
        return 15
    if y <= 45:
        t = (y-29)/16
        return 15+1.162*t*t*(1-t)
    # u91..95, chord lengths and vertical tangents of the chimney descent.
    knots = ((45, 15, -1.162), (60, 12.676, -2.608), (78.667, 9.784, -2.892),
             (97.333, 6.892, -2.892), (116, 4, -1.885))
    for (a, h, p), (b, k, q) in zip(knots, knots[1:]):
        if y <= b:
            t = (y-a)/(b-a)
            return h+(k-h)*t*t*(3-2*t)+t*(1-t)*(p*(1-t)-q*t)
    return 4


def oval(m, stations, color, n=16, folds=0, axis="Z"):
    """Offset elliptical rings (x, y, z, radii in transverse plane)."""
    rows = []
    for j, (x, y, z, a, b) in enumerate(stations):
        row = []
        for i, (u, v) in enumerate(c.circle(n)):
            k = 1+folds*(.72*cos(i*2.37+j*.38)+.28*sin(i*1.51-j*.61))
            row.append(c.axial((x, y, z), axis, 0, u*a*k, v*b*k))
        rows.append(row)
    m.stack(rows, color)


def fur(m, p, rx, ry, r, count=16, axis="Z", mat="NickWool"):
    """Overlapping tufted roll around the opening of a cuff or hat."""
    for i, (u, v) in enumerate(c.circle(count)):
        w = r*(1+.083*cos(i*4))
        pos = c.axial(p, axis, .085*r*sin(i*2), rx*u, ry*v)
        m.ball(pos, tuple(w*1.15 if a == axis else w for a in "XYZ"), mat, 8, 3)


def lights(m, path, r, loop=False, phase=0):
    d.wire(m, path, r*.24, "CastIron", 4, loop)
    for i, p in enumerate(path):
        m.ball(p, (r, r, r*1.18), d.LIGHTS[(i+phase) % 4], 6, 2)


def swag(m, p, width, dip, r=.27, count=12, angle=0):
    """Garland with a dark core, shingled fir tips, ornaments and coloured lamps."""
    start = len(m.verts)
    path = []
    for i in range(count+1):
        t = i/count
        x, z = width*(t-.5), -4*dip*t*(1-t)
        path.append((x, 0, z))
        for s in (-1, 1):
            d.jewel(m, (x-r, 0, z), [(x+.68*r*u, -r*(.55+.52*v), z+s*.65*r)
                    for u, v in c.circle(4)], (x+1.42*r, -.75*r, z+s*1.36*r),
                    "Fir" if (i+s) % 3 else "PineTips")
        m.ball((x, -r, z-.58*r), (.55*r,)*3, d.LIGHTS[i % 4], 6, 2)
        if i % 3 == 1:
            d.bauble(m, (x, -.1*r, z-1.6*r), .82*r, d.JEWELS[i % 5], 6)
    d.tube(m, path, r, "FirDark", 6)
    d.turned(m, start, p, angle)


def bell(m, p, r):
    """Flared rolled brass lip with hollow throat, clapper and suspension loop."""
    m.profile(p, [(z*r, a*r) for z, a in ((.18, .14), (.04, .47), (-.34, .69),
              (-.92, .79), (-1.17, 1), (-1.31, 1), (-1.37, .93), (-1.31, .82),
              (-.48, .54), (-.21, .16))], "NickGilt", 14, loop=True)
    x, y, z = p
    m.ring((x, y, z+.25*r), .24*r, .075*r, "Brass", n=10, sides=4)
    m.ring((x, y, z-.94*r), .80*r, .063*r, "ClaretTin", "Z", 14, 4)
    m.cyl((x, y, z-.74*r), .088*r, 1.46*r, "Brass", n=6)
    m.ball((x, y, z-1.31*r), (.31*r,)*3, "GoldMetal", 8, 3)


def snowflake(m, p, r, mat="Icing"):
    """Raised six-spoke embroidery, in the XZ plane."""
    x, y, z = p
    for u, v in c.circle(6, pi/2):
        def point(a, b=0):
            return x+r*(u*a-v*b), y, z+r*(v*a+u*b)
        m.rod(p, point(1), .068*r, mat, 5)
        for s in (-1, 1):
            m.rod(point(.5), point(.79, s*.235), .055*r, mat, 4)
    m.ball(p, (.17*r,)*3, "NickGilt", 6, 2)

c.define("NickCrimsonFabric", "B3162C", .77, coat=.07)
c.define("NickIvoryFur", "FFFCF6", .91, coat=0)


def powder(m, p, radii, phase=0, n=10):
    """Wind-softened mound. The lip rolls under and droops past the support."""
    x, y, z = p
    w, dpth, height = radii
    rows = []
    for f, h in ((.54,-.57),(.92,-.42),(1,.04),(.85,.59),(.44,.91)):
        row = []
        for i,(a,b) in enumerate(c.circle(n)):
            t = c.TAU*i/n
            wave = sin(3*t+phase)+.42*cos(2*t-1.6*phase)
            r = f*(1+.079*wave)
            sag = .235*max(0, -wave)*(1-h)
            row.append((x+w*(r*a+.09*h), y+dpth*(r*b-.047*h),
                        z+height*(h-sag+.078*cos(t*2+phase))))
        rows.append(row)
    m.stack(rows, "Powder")
