"""Trailside kit for the unpaved shortcuts of Santa's Workshop Run: weathered timber, bark, field stone, frozen reeds.
Local Z is up, -Y faces the approaching drivers, all dimensions in metres. Materials are named so rally_texture.py gives them
CC0 photo textures (timber/plank -> wood, bark -> bark, stone -> stone, powder -> snow); paint and reflector stay flat."""
from math import cos, sin, pi, tau
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k
from rally_props_kit import Mesh

c.define("PostTimber", "6B5440", .86, coat=.02)
c.define("RailTimber", "7A6049", .84, coat=.02)
c.define("SignPlank", "9A7D5E", .8, coat=.04)
c.define("OldPlankTimber", "5E4A39", .88, coat=.02)
c.define("LogBark", "4B3A2E", .92, coat=0)
c.define("LogHeartwood", "C79D6A", .78, coat=.03)
c.define("TrailStone", "6C6A6E", .86, coat=.03)
c.define("MossStone", "676A61", .9, coat=0)
c.define("ArrowRed", "B3261E", .62, coat=.1)
c.define("ArrowCream", "EDE2C8", .66, coat=.08)
c.define("LetterSoot", "2A2522", .7, coat=0)
c.define("MarkerOrange", "FF6A13", .32, coat=.6)
c.define("MarkerReflect", "F2F4F8", .18, coat=.9, glow=.18)
c.define("ReedStraw", "B49A6A", .82, coat=0)
c.define("ReedDry", "8E7650", .86, coat=0)
c.define("CattailBrown", "5A3B26", .9, coat=0)
c.define("RootSoil", "3F3127", .95, coat=0)
c.define("RopeHemp", "B89A6B", .9, coat=0)


def bent_post(m, base, height, radius, lean=(0, 0), mat="PostTimber", n=8, seed=0):
    """A rough split post: slightly out of round, leaning, the top cut at a slant."""
    x, y, z = base
    lx, ly = lean
    rows = []
    for t in (0, .3, .7, 1):
        r = radius*(1-.08*t)
        row = []
        for i, (u, v) in enumerate(c.circle(n, seed)):
            w = r*(1+.09*sin(i*2.7+seed+t*3))
            top = .05*u if t == 1 else 0
            row.append((x+lx*t*height+u*w, y+ly*t*height+v*w, z+t*height+top))
        rows.append(row)
    m.stack(rows, mat, smooth=False)
    return (x+lx*height, y+ly*height, z+height)


def snow_line(m, a, b, width, depth, count, seed):
    """A continuous load of powder along a rail or board top from a to b: overlapping, flattened pillows."""
    n = max(count, min(3*count, int(((b[0]-a[0])**2+(b[1]-a[1])**2)**.5/(width*1.6))+1))
    for i in range(n):
        f = (i+.5)/n
        p = [u+(v-u)*f for u, v in zip(a, b)]
        k.puff(m, (p[0], p[1], p[2]-depth*.35), (width*(1.05+.2*sin(i*2.3+seed)), width*.6, depth*(.75+.25*cos(i*1.7+seed))), seed+i, 8)


def foot_drift(m, x, y, r, seed):
    k.puff(m, (x, y, -.07), (r, r*.85, r*.2), seed, 10)


def stone(m, p, radii, seed=0, n=10, mat="TrailStone", dust=.5):
    """A half-buried field stone (broken planes, pitched top) with a thin, partial dusting of powder on the windward side."""
    x, y, z = p
    w, b, h = radii
    slope = .14*sin(3.2*seed+.43)
    rows = []
    for scale, level in ((.85, 0), (1, .33), (.91, .746), (.64, .94), (.25, 1.0)):
        row = []
        for i, (u, v) in enumerate(c.circle(n, seed)):
            r = scale*(1+.12*sin(i*3.81+seed))
            dx = w*(k.soft(u, .8)*r+level*.112)
            dz = level*(h*(1+.07*cos(i*5+seed))+slope*dx*h/w)
            row.append((x+dx, y+b*(r*v-.073*level), z+dz))
        rows.append(row)
    m.stack(rows, mat, smooth=False)
    if dust > 0:
        k.puff(m, (x-.22*w, y+.15*b, z+.9*h), (.62*w*dust+.2*w, .55*b, .09*h+.01), seed, 9, .75, slope*h/w)


def log(m, x0, x1, z, r, seed, roots=True):
    """A fallen spruce log along X: barked trunk, a sawn heartwood face at +X, a torn root plate at -X, branch stubs, snow along the top."""
    rows = []
    n = 12
    for i in range(7):
        t = i/6
        x = x0+(x1-x0)*t
        rr = r*(1.08-.16*t)*(1+.03*sin(t*9+seed))
        sag = .04*sin(t*pi)
        rows.append([(x, rr*u, z-sag+rr*v) for u, v in c.circle(n, seed)])
    m.stack(rows, "LogBark")
    # sawn face with rings
    rr = r*.92
    m.cyl((x1+.01, 0, z), rr*.98, .03, "LogHeartwood", 'X', n)
    m.ring((x1+.03, 0, z), rr*.55, .015, "OldPlankTimber", 'X', n, 4)
    if roots:
        # root plate: a torn, lumpy wad of frozen soil and roots standing on edge
        stone(m, (x0-.12, 0, -.15), (.22, r*2.0, r*2.7), seed, 11, "RootSoil", dust=.6)
        for i in range(9):
            a = i*tau/9+seed
            ln = r*(1.6+.7*sin(i*3.1+seed))
            m.rod((x0-.1, 0, z+.1), (x0-.25-.25*cos(i), ln*cos(a), max(.02, z+.1+ln*sin(a))), .05+.025*cos(i*2), "LogBark", 5)
    for i, (t, a, ln) in enumerate(((.25, .9, .5), (.5, 2.4, .35), (.72, -.6, .42), (.4, -2.2, .3))):
        x = x0+(x1-x0)*t
        m.rod((x, r*.8*cos(a), z+r*.8*sin(a)), (x+.12, (r+ln)*cos(a), z+(r+ln)*sin(a)), .045, "LogBark", 5)
    snow_line(m, (x0+.3, 0, z+r*.92), (x1-.15, 0, z+r*.8), r*.75, r*.45, 6, seed)
