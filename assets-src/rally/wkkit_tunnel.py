"""Tunnel portals: a masonry headwall with a dressed voussoir arch, keystone, quoins, string course, parapet, date stone, snow and icicles,
and the flared wing walls that retain the hillside beside it. Metres, Z up, -Y is the face toward the approach road (glTF +Z).

Reference bore (the game scales X by half / 7 and Z by ceiling / 8, Y is never scaled): clear width 14 m, straight jambs to the springing at
z = 4, then a half ellipse to the crown at z = 8 (the profile of the procedural bore in RallyTrackExtras.cs). The headwall is 3 m deep
(Y -0.5 .. 2.5) so the mouth shows its full thickness from any angle; the face masonry stands on Y < 0, the bore lining of the game starts at
Y = 0. The core behind Y = 0 keeps 0.8 m clear of the bore so the game's recessed bays never meet it.
"""
from math import pi, sin, cos, sqrt, atan2
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_terrain as k
import wkkit_buildings as b

HALF, SPRING, RISE = 7.0, 4.0, 4.0           # opening half width, springing height, arch rise (crown at 8)
W = 12.0                                     # half width of the headwall face
TOP = 10.75                                  # top of the face (parapet starts)
FRONT, BACK = -0.5, 2.5                      # face plane and back of the core
RING = 1.1                                   # voussoir depth (radial)
COURSE = (SPRING-.36)/5                      # ashlar course height (five courses up to the impost)
JOINT = .028                                 # mortar joint
CHAMFER = .045                               # arris chamfer of a dressed stone

STYLES = {
    "stone": dict(face=("GraniteGrey", "GraniteBlue", "GraniteWarm", "GraniteDark", "GraniteGrey"),
                  ring=("LimestoneDressed", "LimestonePale", "LimestoneDressed"), key="KeyLimestone",
                  mortar="MortarStone", quoin=("LimestonePale", "LimestoneDressed"), coping="LimestoneCoping", brick=False),
    "brick": dict(face=("BrickRed", "BrickDeep", "BrickRed", "BrickBrown"),
                  ring=("SandstoneDressed", "SandstonePale", "SandstoneDressed"), key="KeyLimestone",
                  mortar="MortarStone", quoin=("SandstonePale", "SandstoneDressed"), coping="SandstoneCoping", brick=True),
}
for key, rgb, rough in (("GraniteGrey", "8C8F96", .86), ("GraniteBlue", "7D8493", .84), ("GraniteWarm", "978E86", .87),
                        ("GraniteDark", "6C7079", .88), ("MortarStone", "4E4D52", .95), ("LimestoneDressed", "C7BEAE", .8),
                        ("LimestonePale", "D5CDBF", .78), ("LimestoneCoping", "BDB6AA", .82), ("DateLimestone", "E4DCCB", .74),
                        ("SandstoneDressed", "C4A47E", .82), ("SandstonePale", "D3B990", .8), ("SandstoneCoping", "B89C78", .84),
                        ("BrickRed", "8E3B2B", .88), ("BrickDeep", "77332A", .9), ("BrickBrown", "70402F", .9)):
    c.define(key, rgb, rough, coat=.03)
c.define("CastIron", "2A2A30", .55, .7, .1)
c.define("LampAmber", "FFB346", .14, coat=.89, glow=2.1, alpha=.57)


def ellipse(theta, grow=0.0):
    """Point of the arch at angle theta (0 = right springing, pi = left), pushed out along the normal by grow."""
    x, z = HALF*cos(theta), SPRING+RISE*sin(theta)
    nx, nz = cos(theta)/HALF, sin(theta)/RISE
    n = sqrt(nx*nx+nz*nz)
    return x+grow*nx/n, z+grow*nz/n


def extrados_x(z, grow):
    """Half width of the ring's outer edge at height z (0 when above it)."""
    a, bb = HALF+grow, RISE+grow
    t = (z-SPRING)/bb
    return a*sqrt(max(0.0, 1-t*t)) if t < 1 else 0.0


def prism(m, poly, y0, y1, mat):
    m.prism(poly, y0, y1, mat, 'Y')


def run_blocks(m, x0, x1, z0, z1, y0, y1, mats, seed, left_edge=None, right_edge=None, solid=False, back_face=False):
    """Fills one course from x0 to x1 with stones of random length (one stone when solid). left_edge / right_edge: optional (xa, xb) giving the
    x of a sloping end at z0 and z1 (for blocks that meet the arch or a slope)."""
    if x1-x0 < .15:
        return
    xs = [x0]
    if not solid:
        x, i = x0, 0
        while True:
            ln = 1.05+.85*abs(sin(seed*7.13+i*2.71+x0*.37))
            if x+ln > x1-.5:
                break
            x += ln
            xs.append(x)
            i += 1
    xs.append(x1)
    for j, (a, bx) in enumerate(zip(xs, xs[1:])):
        a0 = a1 = a+JOINT/2
        b0 = b1 = bx-JOINT/2
        if j == 0 and left_edge:
            a0, a1 = left_edge[0]+JOINT/2, left_edge[1]+JOINT/2
        if j == len(xs)-2 and right_edge:
            b0, b1 = right_edge[0]-JOINT/2, right_edge[1]-JOINT/2
        if b0-a0 < .12 or b1-a1 < .12:
            continue
        if solid:
            # brickwork: one continuous panel per course (the brick texture draws the bricks), no stone joints between courses
            prism(m, [(a0, z0), (b0, z0), (b1, z1), (a1, z1)], y0, y1, mats[0])
            continue
        lift = .012*sin(seed*3.1+j*1.7)
        poly = [(a0, z0+JOINT/2), (b0, z0+JOINT/2), (b1, z1-JOINT/2), (a1, z1-JOINT/2)]
        mat = mats[int(abs(seed*5.3+j*3.7)) % len(mats)]
        # a dressed stone: the face is chamfered back to the joint, so every block catches the light on its arrises
        cx, cz = sum(p[0] for p in poly)/4, sum(p[1] for p in poly)/4
        ch = CHAMFER

        def inset(p):
            dx, dz = cx-p[0], cz-p[1]
            return (p[0]+ch*(1 if dx > 0 else -1), p[1]+ch*(1 if dz > 0 else -1))
        if back_face:      # the dressed face looks +Y
            rows = [[(x, y0, z) for x, z in poly], [(x, y1-ch, z) for x, z in poly], [(x, y1+lift, z) for x, z in map(inset, poly)]]
        else:
            rows = [[(x, y1, z) for x, z in poly], [(x, y0+ch, z) for x, z in poly], [(x, y0-lift, z) for x, z in map(inset, poly)]]
        m.stack(rows, mat, smooth=False)


def snow_roll(m, x0, x1, y0, y1, z, h, seed, n=24, ends=True):
    """A soft wind-rounded pillow of snow lying on a ledge from x0 to x1 (depth y0..y1, base z, height h)."""
    rows = []
    for i in range(n+1):
        t = i/n
        x = x0+(x1-x0)*t
        taper = min(1.0, 6*t, 6*(1-t)) if ends else 1.0
        wob = .12*sin(seed+i*1.93)+.07*cos(seed*2+i*3.1)
        hh = h*(.75+.25*taper)*(1+wob)
        yc, yr = (y0+y1)/2, (y1-y0)/2*(1.06+.05*sin(i*2.3+seed))
        sec = []
        for a in (pi, .8*pi, .62*pi, .5*pi, .38*pi, .2*pi, 0):
            sec.append((x, yc+yr*cos(a), z-.03+hh*sin(a)**.8))
        rows.append(sec)
    m.stack(rows, "Powder")


def icicles(m, pts, seed, scale=1.0):
    for i, (x, y, z) in enumerate(pts):
        f = abs(sin(seed+i*2.37))
        k.fang(m, (x, y, z), scale*(.22+.75*f*f), scale*(.045+.04*f), seed+i)


def festoon_arch(m, grow, y, a0, a1, n, r=.17):
    """Fir rope with bulbs following the arch ring (front face), from angle a0 to a1."""
    path = []
    for i in range(n+1):
        th = a0+(a1-a0)*i/n
        x, z = ellipse(th, grow)
        path.append((x, y, z))
    d.wire(m, path, r*.55, "FirDark", 5)
    for i in range(1, len(path)):
        px, py, pz = path[i-1]
        x, yy, z = path[i]
        mx, my, mz = (x+px)/2, (yy+py)/2, (z+pz)/2
        d.jewel(m, (mx, my+r*.4, mz-r), [(mx+u*r*1.5, my-r*.25, mz+v*r*1.5) for u, v in c.circle(5, i)],
                (mx, my-r*.9, mz+r*.3), "Fir" if i % 2 else "PineTips")
        if i % 2 == 0:
            m.ball((x, yy-r*.85, z-r*.4), (r*.42, r*.42, r*.5), d.BRIGHTS[(i//2) % 4], 6, 2)


def headwall(asset, style):
    st = STYLES[style]
    root = c.new_root(asset)
    m = Mesh()
    face, ring, mortar = st["face"], st["ring"], st["mortar"]

    # ---- the core: a U-shaped slab around the opening (front part hugs the opening, back part stands 0.8 m clear of the bore)
    def contour(grow, n_arch=28):
        inner, outer = [], []
        for z in (0, 1.3, 2.7, SPRING):
            inner.append((HALF+grow, z)); outer.append((W, z))
        for i in range(1, n_arch):
            th = pi*i/n_arch
            x, z = ellipse(th, grow)
            phi = atan2(z-SPRING, x)
            # where the ray from the springing centre meets the face rectangle (a side, or the top)
            sp, cp = sin(phi), cos(phi)
            if abs(cp) > 1e-6 and W*sp/abs(cp) <= TOP-SPRING:
                ox, oz = W*(1 if cp > 0 else -1), SPRING+W*sp/abs(cp)
            else:
                ox, oz = (TOP-SPRING)*cp/sp, TOP
            inner.append((x, z)); outer.append((ox, min(oz, TOP)))
        for z in (SPRING, 2.7, 1.3, 0):
            inner.append((-HALF-grow, z)); outer.append((-W, z))
        return inner, outer

    for grow, y0, y1 in ((0.0, FRONT, 0.0), (0.8, 0.0, BACK)):
        inner, outer = contour(grow)
        rows = [[(xi, y0, zi), (xo, y0, zo), (xo, y1, zo), (xi, y1, zi)] for (xi, zi), (xo, zo) in zip(inner, outer)]
        m.stack(rows, mortar, smooth=False)
    # the top of the core between the front slab and the back (the walk behind the parapet), and the two flank walls
    m.box((0, (FRONT+BACK)/2, TOP-.15), (2*W, BACK-FRONT, .3), mortar, 0)

    # ---- voussoirs (19, keystone in the middle) and a continuous soffit just inside them
    N = 19
    for j in range(N):
        key = j == N//2
        g = .0045
        ta, tb = pi*j/N+g, pi*(j+1)/N-g
        depth = RING+(.5 if key else .06*((j % 2)*2-1))
        yf = -.95 if key else -.72-.03*(j % 2)
        rows = []
        for y in (yf, -.02):
            ia, ib = ellipse(ta, -.03), ellipse(tb, -.03)
            oa, ob = ellipse(ta, depth), ellipse(tb, depth)
            if key:      # the keystone flares: wider at the top
                oa, ob = ellipse(ta-.025, depth), ellipse(tb+.025, depth)
            rows.append([(ia[0], y, ia[1]), (ib[0], y, ib[1]), (ob[0], y, ob[1]), (oa[0], y, oa[1])])
        m.stack(rows, st["key"] if key else ring[j % len(ring)], smooth=False)
    # impost blocks at the springing, projecting
    for s in (-1, 1):
        m.box((s*(HALF+.75), -.45, SPRING-.18), (1.7, .7, .36), st["coping"], .03)
    # quoins: alternating long and short dressed stones up both jambs
    z, i = 0.0, 0
    jamb = []
    while z < SPRING-.36-.01:
        z1 = min(SPRING-.36, z+COURSE)
        wq = 1.45 if i % 2 == 0 else .95
        for s in (-1, 1):
            xa, xb = HALF-.03, HALF+wq
            poly = [(s*xa, z+JOINT/2), (s*xb, z+JOINT/2), (s*xb, z1-JOINT/2), (s*xa, z1-JOINT/2)]
            prism(m, poly if s > 0 else poly[::-1], -.68, -.02, st["quoin"][i % 2])
        jamb.append((z, z1, HALF+wq))
        z, i = z1, i+1

    # ---- face masonry
    zc, row = 0.0, 0
    while zc < TOP-.05:
        z0, z1 = zc, min(TOP, zc+COURSE)
        seed = row*1.618+(3 if style == "brick" else 0)
        y0, y1 = FRONT-.12, FRONT+.02
        if z1 <= SPRING-.36+1e-3:
            xin = next(w for a, bz, w in jamb if a <= z0+1e-3 < bz+1e-3)
            for s in (-1, 1):
                if s > 0:
                    run_blocks(m, xin+.02, W-.02, z0, z1, y0, y1, face, seed, solid=st["brick"])
                else:
                    run_blocks(m, -W+.02, -xin-.02, z0, z1, y0, y1, face, seed+11, solid=st["brick"])
        else:
            ea, eb = extrados_x(z0, RING+.09), extrados_x(z1, RING+.09)
            if z0 < SPRING+.02:            # the course behind the impost
                ea = eb = HALF+1.62
            if ea > .05 or eb > .05:
                for s in (-1, 1):
                    if s > 0:
                        run_blocks(m, max(ea, eb), W-.02, z0, z1, y0, y1, face, seed, left_edge=(ea, eb), solid=st["brick"])
                    else:
                        run_blocks(m, -W+.02, -max(ea, eb), z0, z1, y0, y1, face, seed+11, right_edge=(-ea, -eb), solid=st["brick"])
            else:
                # above the arch: leave room for the keystone head and the date stone
                gap = 1.95 if z1 > 9.0 else 0.0
                if gap:
                    run_blocks(m, gap, W-.02, z0, z1, y0, y1, face, seed, solid=st["brick"])
                    run_blocks(m, -W+.02, -gap, z0, z1, y0, y1, face, seed+11, solid=st["brick"])
                else:
                    run_blocks(m, -W+.02, W-.02, z0, z1, y0, y1, face, seed, solid=st["brick"])
        zc, row = z1, row+1

    # ---- pilasters at both ends: big quoined piers 1 m proud of the face, running back the full depth (the flank of the wall)
    z, i = 0.0, 0
    while z < TOP-.05:
        z1 = min(TOP, z+COURSE)
        for s in (-1, 1):
            wq = 1.3 if i % 2 == 0 else .9
            x0, x1 = (W-wq, W+.55) if s > 0 else (-W-.55, -W+wq)
            prism(m, [(x0, z+JOINT/2), (x1, z+JOINT/2), (x1, z1-JOINT/2), (x0, z1-JOINT/2)], FRONT-.55, BACK, st["quoin"][(i+1) % 2])
        z, i = z1, i+1
    # plinth along the foot
    for s in (-1, 1):
        m.box((s*(W+HALF+1.5)/2, FRONT-.35, .25), (W-HALF-1.5+.65, .9, .5), st["coping"], .04)

    # ---- string course, date stone, parapet and coping
    m.box((0, FRONT-.22, TOP-.12), (2*W+1.6, .7, .26), st["coping"], .04)
    m.box((0, FRONT-.08, 10.02), (3.7, .2, .78), "DateLimestone", .05)
    b._GLYPHS.setdefault("C", ("4536160501103041",))
    b._GLYPHS.setdefault("D", ("00063645413000",))
    b.lettering(m, "MDCCCXC", (0, FRONT-.2, 10.02), 3.0, .5, "CastIron")
    PAR0, PAR1 = TOP, TOP+.5
    m.box((0, FRONT+.3, (PAR0+PAR1)/2), (2*W+.9, .75, PAR1-PAR0), face[0], .03)
    # parapet facing stones (the face of the parapet reads as masonry too)
    run_blocks(m, -W-.4, W+.4, PAR0, PAR1, FRONT-.17, FRONT-.06, face, 9.1, solid=st["brick"])
    m.box((0, FRONT+.3, PAR1+.1), (2*W+1.5, 1.05, .2), st["coping"], .05)
    # snow: on the coping, the string course, the imposts and the keystone; then icicles under the arch, the string course and the coping
    snow_roll(m, -W-.75, W+.75, FRONT-.25, FRONT+.85, PAR1+.2, .32, 1.0, 34)
    snow_roll(m, -W-.75, -1.9, FRONT-.58, FRONT+.0, TOP+.01, .12, 2.0, 16)
    snow_roll(m, 1.9, W+.75, FRONT-.58, FRONT+.0, TOP+.01, .12, 3.0, 16)
    snow_roll(m, -1.85, 1.85, FRONT-.2, FRONT+.02, 10.41, .1, 4.0, 8)
    kx, kz = ellipse(pi/2, RING+.5)
    k.puff(m, (0, -.55, kz), (.55, .45, .14), 1.5, 9)
    for s in (-1, 1):
        snow_roll(m, s*(HALF+.75)-.85, s*(HALF+.75)+.85, -.8, -.1, SPRING, .1, 5.0+s, 6)
        k.puff(m, (s*(W+.0), FRONT-.25, TOP+.0), (.75, .55, .16), 2+s, 9)
    arch_pts = []
    for i in range(25):
        th = pi*(.17+.66*i/24)
        x, z = ellipse(th, -.04)
        arch_pts.append((x, -.78, z))
    icicles(m, arch_pts, 3.0, 1.0)
    icicles(m, [(-W+.4+(2*W-.8)*i/31, FRONT-.55, TOP-.26) for i in range(32)], 7.0, .7)
    icicles(m, [(-W-.6+(2*W+1.2)*i/33, FRONT-.25, PAR1-.02) for i in range(34)], 11.0, .8)

    # ---- festive dressing: a wreath on the keystone, a lit fir garland along the ring, two coach lanterns on iron brackets
    d.wreath(m, (0, -1.08, kz-.85), .5)
    festoon_arch(m, RING+.22, -.86, .08*pi, .92*pi, 30)
    for s in (-1, 1):
        x = s*(HALF+2.35)
        m.rod((x, FRONT-.12, 6.55), (x, FRONT-.95, 6.55), .045, "CastIron", 6)
        m.rod((x, FRONT-.12, 5.95), (x, FRONT-.95, 6.5), .035, "CastIron", 6)
        m.box((x, FRONT-.95, 5.08), (.42, .42, .06), "CastIron", .01)
        k.lantern(m, (x, FRONT-.95, 5.1), 1.15)
    m.emit(asset, root)


def wing(asset, style):
    """A retaining wall that runs out from the corner of the headwall along +X (length 8 m), its coping falling from 10 m to 1.8 m; both faces
    are dressed (the game turns it to either side of the road). Origin at the high end, on the ground, wall centred on Y = 0."""
    st = STYLES[style]
    root = c.new_root(asset)
    m = Mesh()
    L, H0, H1, T = 8.0, 10.0, 1.8, .55
    face, mortar = st["face"], st["mortar"]
    m.prism([(0, 0), (L, 0), (L, H1), (0, H0)], -T+.1, T-.1, mortar)

    def xmax(z):
        return (H0-z)*L/(H0-H1)
    zc, row = .5, 0
    while zc < H0-.1:
        z0, z1 = zc, min(H0, zc+COURSE)
        e0, e1 = min(L-.6, xmax(z0)), min(L-.6, xmax(z1))
        if e1 > .3:
            for sd, (y0, y1) in ((0, (-T, -T+.12)), (1, (T-.12, T))):
                run_blocks(m, .02, max(e0, e1), z0, z1, y0, y1, face, row*2.3+sd*5, right_edge=(e0, e1), solid=st["brick"], back_face=sd == 1)
        zc, row = z1, row+1
    # sloping coping, the pier at the low end, the plinth
    m.prism([(-.1, H0-.05), (L, H1-.05), (L, H1+.28), (-.1, H0+.28)], -T-.14, T+.14, st["coping"])
    z, i = 0.0, 0
    while z < H1+.7-.05:
        z1 = min(H1+.7, z+COURSE)
        m.box((L-.35, 0, (z+z1)/2), (1.15 if i % 2 == 0 else 1.0, 2*T+.35, z1-z-JOINT), st["quoin"][i % 2], .03)
        z, i = z1, i+1
    m.box((L-.35, 0, H1+.78), (1.35, 2*T+.55, .18), st["coping"], .04)
    k.puff(m, (L-.35, 0, H1+.85), (.75, .55, .2), 4.0, 9)
    m.box((L/2-.1, 0, .25), (L+.4, 2*T+.3, .5), st["coping"], .04)
    # snow along the sloping coping and icicles under its edges
    rows = []
    n = 16
    for i in range(n+1):
        t = i/n
        x = -.1+(L-.1+.1)*t
        z = H0+.27+(H1-H0)*t
        wob = .1*sin(i*1.7)+.06*cos(i*2.9)
        h = .3*(1+wob)
        rows.append([(x, .75*cos(a)*(T+.18), z-.03+h*sin(a)**.8) for a in (pi, .8*pi, .62*pi, .5*pi, .38*pi, .2*pi, 0)])
    m.stack(rows, "Powder")
    for sd in (-1, 1):
        pts = [(.3+(L-.9)*i/13, sd*(T+.12), H0+(H1-H0)*(.3+(L-.9)*i/13)/L-.08) for i in range(14)]
        icicles(m, pts, 5.0+sd, .75)
    m.emit(asset, root)
