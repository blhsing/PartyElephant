"""Realism pass 3 props built on rally_real: packed-snow snowman, decorated candy-cane Christmas tree, powder mound, iron-and-glass
lanterns (standing and wall bracket), tunnel fir garland segment and velvet bow."""
import math, random
from mathutils import Vector, Matrix, noise
import rally_real as rr
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex


def coal():
    return tex("Coal", "stone", tint=(.075, .07, .075), rough=.55, tile=.25, nstr=1.5)


def knit(name, tint):
    return tex(name, "knit", tint=tint, tile=.22, nstr=1.3)


def felt(name, tint):
    return tex(name, "felt", tint=tint, tile=.3)


def twig_bark():
    return tex("Twig", "bark_fir", tint=(.62, .5, .4), tile=.25)


def iron():
    return tex("Iron", "rust", tint=(.055, .052, .05), tile=.4)


def displace(g, start, centre, r, seed, amp=.035, freq=2.6, flat_below=None):
    c = Vector(centre)
    off = Vector((seed * 3.1, seed * 1.7, seed * 2.3))
    for i in range(start, len(g.v)):
        p = Vector(g.v[i])
        d = (p - c)
        if d.length < 1e-6:
            continue
        dn = d.normalized()
        k = amp * noise.fractal(dn * freq + off, .55, 2.1, 4) + .5 * amp * noise.noise(dn * freq * 4 + off)
        q = p + dn * r * k
        if flat_below is not None and q.z < flat_below:
            q.z = flat_below
        g.v[i] = tuple(q)


def snowball(g, c, r, mat, seed, squash=1.0, bottom=-1.0):
    s = len(g.v)
    lathe(g, sphere_prof(r, 14, squash, bottom=bottom), mat, n=22, c=c, phase=seed)
    displace(g, s, c, r, seed, amp=.045)
    return s


def path_droop(a, b, n=6, sag=0.0, wobble=0.0, seed=0):
    rng = random.Random(seed)
    a, b = Vector(a), Vector(b)
    out = []
    for i in range(n):
        t = i / (n - 1)
        p = a.lerp(b, t) + Vector((0, 0, -sag * 4 * t * (1 - t)))
        if 0 < i < n - 1:
            p += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * wobble
        out.append(p)
    return out


# ---------------------------------------------------------------------------- snowman

def snowman(parent):
    rr.reset_cache()
    rng = random.Random(5)
    g = Geo()
    snow = rr.snowpack(); pw = rr.powder()
    # a skirt of powder banked round the foot
    s = len(g.v)
    lathe(g, [(1.55, -.04), (1.35, .05), (1.1, .14), (.85, .2), (.6, .22)], pw, n=24)
    displace(g, s, (0, 0, -.6), .8, 9, amp=.08)
    balls = [((0, 0, .78), .9, 1), ((0, -.02, 1.86), .64, 2), ((0, -.03, 2.62), .46, 3)]
    for c, r, sd in balls:
        snowball(g, c, r, snow, sd, squash=.95)
    # packing ridges where the balls were pressed together: a collar of snow at each joint
    for z, r in ((1.38, .5), (2.3, .34)):
        s = len(g.v)
        lathe(g, [(r * .7, z - .1), (r, z - .03), (r * 1.02, z + .02), (r * .72, z + .1)], snow, n=18)
        displace(g, s, (0, 0, z), r, int(z * 10), amp=.12)
    g.emit("Snow", parent)
    # coal: eyes, mouth, buttons
    c = Geo()
    cm = coal()
    hc = Vector(balls[2][0]); hr = balls[2][1]

    def on_head(az, el, rad):
        d = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
        return hc + d * (hr * 1.01)
    for sx in (-1, 1):
        blob(c, on_head(sx * .32, .22, hr), (.05, .04, .055), cm, subdiv=1, amp=.25, seed=sx + 4)
    for k in range(7):
        t = (k - 3) / 3
        blob(c, on_head(t * .45, -.22 - .1 * (1 - t * t), hr), (.028, .022, .026), cm, subdiv=1, amp=.3, seed=k + 10)
    mc = Vector(balls[1][0]); mr = balls[1][1]
    for k, el in enumerate((.35, .05, -.25)):
        d = Vector((0, -math.cos(el), math.sin(el)))
        blob(c, mc + d * mr * 1.0, (.06, .045, .06), cm, subdiv=1, amp=.25, seed=20 + k)
    bc = Vector(balls[0][0]); br = balls[0][1]
    for k, el in enumerate((.3, .02)):
        d = Vector((0, -math.cos(el), math.sin(el)))
        blob(c, bc + d * br * 1.0, (.07, .05, .07), cm, subdiv=1, amp=.25, seed=30 + k)
    c.emit("Coal", parent)
    # carrot nose: a ringed, slightly bent taper pointing forward (-Y) and a little down
    n = Geo()
    s = len(n.v)
    lathe(n, [(.075, 0), (.07, .08), (.058, .18), (.042, .29), (.026, .38), (.012, .45), (.002, .5)], tex("Carrot", "carrot", tile=.12), n=10, cap=True)
    for i in range(s, len(n.v)):
        x, y, z = n.v[i]
        n.v[i] = (x, y - .06 * (z / .5) ** 2, z)        # bend
    n.transform(Matrix.Translation(on_head(0, .02, hr) + Vector((0, .06, 0))) @ Matrix.Rotation(math.radians(98), 4, 'X'), s)
    n.emit("Carrot", parent)
    # knitted scarf: a wrap round the neck and a tail over the chest, fringed
    k = Geo()
    red = knit("ScarfKnit", (.62, .05, .06)); cream = knit("ScarfStripe", (.85, .8, .7))
    ring = []
    for i in range(25):
        a = 2 * math.pi * i / 24
        ring.append((math.cos(a) * .5, math.sin(a) * .49 - .02, 2.3 + .035 * math.sin(a * 2)))
    sweep(k, ring, [.085] * 25, red, sides=8, cap=False, flat_y=.55)
    def chest(x, z, lift=.065):
        q = mr * mr - x * x - (z - mc.z) ** 2
        return (x, mc.y - math.sqrt(max(q, 0.0)) - lift, z)
    tail = [(.2, -.44, 2.3), chest(.28, 2.12), chest(.33, 1.95), chest(.37, 1.78), chest(.4, 1.62), chest(.42, 1.5)]
    sweep(k, tail, [.1] * len(tail), red, sides=8, flat_y=.25)
    for z0 in (1.66, 1.58):
        sweep(k, [chest(.395, z0 + .03, .068), chest(.405, z0 - .03, .068)], [.104, .104], cream, sides=8, flat_y=.27)
    for f in range(6):
        x = .36 + f * .028
        sweep(k, [chest(x, 1.47, .07), chest(x + .01, 1.37, .08)], [.012, .008], red, sides=4)
    k.emit("Scarf", parent)
    # top hat with a red band and a holly sprig, tilted a little
    h = Geo()
    hf = felt("HatFelt", (.05, .05, .06)); band = rr.flat("HatBand", "A3121C", rough=.5, coat=.3)
    s = len(h.v)
    lathe(h, [(.0, .0), (.42, .0), (.44, .02), (.42, .045), (.27, .05), (.27, .1)], hf, n=24)
    lathe(h, [(.272, .1), (.272, .19)], band, n=24)
    lathe(h, [(.27, .19), (.28, .48), (.0, .48)], hf, n=24)
    leaf = rr.flat("Holly", "1C5A2A", rough=.35, coat=.5); berry = rr.flat("HollyBerry", "C0141E", rough=.25, coat=.8)
    for a in (-.35, .35):
        L = Geo()
        L.face([L.vert((0, 0, 0)), L.vert((.05, -.01, .03)), L.vert((.12, 0, .02)), L.vert((.05, .01, -.02))], leaf, smooth=False)
        L.transform(Matrix.Translation((.08, -.27, .15)) @ Matrix.Rotation(a + math.pi, 4, 'Y') @ Matrix.Rotation(-.2, 4, 'Z'))
        h.extend(L)
    for b in range(3):
        icos(h, (.05 + .025 * b, -.285, .17 + .02 * (b % 2)), .022, berry, 1)
    h.transform(Matrix.Translation(hc + Vector((.02, .02, hr * .9))) @ Matrix.Rotation(math.radians(-9), 4, 'Y') @ Matrix.Rotation(math.radians(6), 4, 'X'), s)
    h.emit("Hat", parent)
    # twig arms with forks, raised in a wave
    t = Geo()
    tb = twig_bark()
    for sx in (-1, 1):
        base = Vector((sx * .55, -.02, 1.98))
        main = [base, base + Vector((sx * .35, -.02, .18)), base + Vector((sx * .62, .02, .42 if sx > 0 else .2)), base + Vector((sx * .86, -.03, .7 if sx > 0 else .32))]
        sweep(t, main, [.035, .03, .022, .008], tb, sides=6)
        for fi, (a, b) in enumerate(((1, Vector((sx * .14, -.03, .16))), (2, Vector((sx * .12, .02, -.08))), (2, Vector((sx * .05, -.04, .17))))):
            p0 = main[a]
            sweep(t, [p0, p0 + b * .5 + Vector((0, 0, .01)), p0 + b], [.016, .011, .004], tb, sides=5)
    t.emit("Arms", parent)


# ---------------------------------------------------------------------------- candy-cane Christmas tree

def candy_cane(g, top, length, hook_r, rad, mat, yaw, rng):
    """A J cane hanging from a branch: hook at the top, long straight stem below."""
    pts = []
    n_hook = 8
    for i in range(n_hook + 1):
        a = math.pi * (1.0 - 1.15 * i / n_hook)
        pts.append(Vector((hook_r + hook_r * math.cos(a), 0, hook_r * math.sin(a))))
    pts = list(reversed(pts))
    for i in range(1, 5):
        pts.append(Vector((0, 0, -length * i / 4)))
    pts = list(reversed(pts))
    M = Matrix.Translation(top) @ Matrix.Rotation(yaw, 4, 'Z')
    s = len(g.v)
    sweep(g, pts, [rad] * len(pts), mat, sides=7, cap=True)
    g.transform(M, s)


def star(g, c, r, depth, mat):
    pts = []
    for i in range(10):
        a = math.pi / 2 + 2 * math.pi * i / 10
        rr_ = r if i % 2 == 0 else r * .45
        pts.append((math.cos(a) * rr_, math.sin(a) * rr_))
    c = Vector(c)
    ring = [g.vert(c + Vector((x, 0, z))) for x, z in pts]
    fz = g.vert(c + Vector((0, -depth, 0))); bz = g.vert(c + Vector((0, depth, 0)))
    for i in range(10):
        a, b = ring[i], ring[(i + 1) % 10]
        g.face((a, b, fz), mat, smooth=False); g.face((b, a, bz), mat, smooth=False)


def candy_tree(parent):
    rr.reset_cache()
    rng = random.Random(77)
    H, R = 8.6, 3.0
    rr.spruce(parent, H=H, R=R, seed=77, snow=.28, whorl_gap=.42, per=(8, 9), lit=False, inner=True, trunk_r=.16)
    hb = H * .06

    def rad(h):
        x = max(0.0, (h - hb) / (H - hb))
        return R * (1 - x) ** .92 + .05
    rr.decorate(parent, H, rad, hb, 77, lit=True, deco={'baubles': 30, 'bauble_r': .13, 'colours': ["B3121E", "D4A62A", "E9ECEF", "B3121E", "2E7D4F", "D4A62A"]})
    g = Geo()
    cane = tex("CandyCane", "candy", rough=.18, tile=.21, coat=.8)
    for i in range(18):
        h = hb + .5 + (H * .8 - hb - .5) * (i + rng.random()) / 18
        a = i * 2.39996 + rng.uniform(-.2, .2)
        r = rad(h) * .86
        candy_cane(g, Vector((math.cos(a) * r, math.sin(a) * r, h)), rng.uniform(.5, .65), .09, .034, cane, a + math.pi / 2, rng)
    # a satin ribbon garland spiralling down the tree
    rib = rr.flat("Ribbon", "B0101C", rough=.28, coat=.6)
    pts = []; rad_ = []
    for i in range(90):
        t = i / 89
        h = H * .82 - (H * .82 - hb - .3) * t
        a = t * 3.2 * 2 * math.pi + 1.0
        r = rad(h) * .93 + .06
        pts.append((math.cos(a) * r, math.sin(a) * r, h - .1 * math.sin(t * 40)))
        rad_.append(.045)
    sweep(g, pts, rad_, rib, sides=4, flat_y=.12, cap=False)
    gold = rr.flat("StarGold", "E3B23C", rough=.22, metal=1.0, emit=1.2)
    star(g, (0, 0, H + .32), .42, .1, gold)
    # snow skirt round the foot
    s = len(g.v)
    lathe(g, [(1.7, -.04), (1.3, .1), (.8, .18), (.3, .2)], rr.powder(), n=20)
    displace(g, s, (0, 0, -.6), .9, 4, amp=.1)
    g.emit("Decor", parent)


# ---------------------------------------------------------------------------- powder mound (unit radius)

def snow_mound(parent):
    rr.reset_cache()
    g = Geo()
    pw = rr.powder()
    rings, segs = 7, 20
    rows = []
    for i in range(rings + 1):
        t = i / rings
        row = []
        for j in range(segs + 1):
            a = 2 * math.pi * j / segs
            rad = 1.0 * (1 - t) ** .9 + 1e-3
            d = Vector((math.cos(a), math.sin(a), 0))
            lump = noise.fractal(d * 1.7 + Vector((0, 0, t * 2)), .5, 2, 3)
            rad *= 1 + .18 * lump
            h = .4 * math.sin(math.pi / 2 * t) ** .8 * (1 + .25 * lump) - .06 * (1 - t) ** 4
            row.append(g.vert((d.x * rad, d.y * rad, h)))
        rows.append(row)
    for i in range(rings):
        for j in range(segs):
            g.face((rows[i][j], rows[i][j + 1], rows[i + 1][j + 1], rows[i + 1][j]), pw)
    # two smaller pillows banked against it (the drift is made of rounded clumps, not a disc)
    for k, (x, y, s) in enumerate(((.55, .35, .55), (-.5, -.45, .5), (.4, -.55, .4), (-.6, .4, .38))):
        blob(g, (x, y, -.04), (s, s * .9, s * .42), pw, subdiv=2, amp=.18, seed=k + 3, flatten_below=-.06)
    g.emit("Mound", parent)


# ---------------------------------------------------------------------------- lanterns

def box(g, c, size, mat):
    c = Vector(c); hx, hy, hz = (x / 2 for x in size)
    P = [g.vert(c + Vector((sx * hx, sy * hy, sz * hz))) for sx in (-1, 1) for sy in (-1, 1) for sz in (-1, 1)]
    for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        g.face([P[i] for i in f], mat, smooth=False)


def lantern_head(g, c, s, glass_hex="FFC46B"):
    """A four-sided carriage lantern (cast iron frame, glowing glass panes, candle), centred at c, scale s (1 = 0.5 m tall)."""
    c = Vector(c)
    ir = iron()
    gl = rr.flat("LanternGlass", glass_hex, rough=.15, emit=3.2)
    w = .16 * s; hgt = .3 * s
    # base plate and stepped foot
    lathe(g, [(.0, 0), (w * 1.05, 0), (w * 1.15, .03 * s), (w * 1.0, .05 * s), (w * .9, .06 * s)], ir, n=4, c=c, phase=math.pi / 4, scale=(1.41, 1.41))
    z0, z1 = c.z + .06 * s, c.z + .06 * s + hgt
    # glass panes (glowing) slightly inset, then the four corner posts
    for i in range(4):
        a = math.pi / 2 * i
        ca, sa = math.cos(a), math.sin(a)
        out = Vector((ca, sa, 0)); side = Vector((-sa, ca, 0))
        p0 = Vector((c.x, c.y, 0)) + out * w * .92
        vs = [g.vert(p0 - side * w * .92 + Vector((0, 0, z0))), g.vert(p0 + side * w * .92 + Vector((0, 0, z0))),
              g.vert(p0 + side * w * .8 + Vector((0, 0, z1))), g.vert(p0 - side * w * .8 + Vector((0, 0, z1)))]
        g.face(vs, gl, smooth=False)
        # mullion cross on each pane
        mid = p0 + out * .006 * s
        sweep(g, [mid + Vector((0, 0, z0)), mid + Vector((0, 0, z1))], [.008 * s, .008 * s], ir, sides=4)
    for i in range(4):
        a = math.pi / 4 + math.pi / 2 * i
        d = Vector((math.cos(a), math.sin(a), 0)) * w * 1.3
        dd = Vector((math.cos(a), math.sin(a), 0)) * w * 1.13
        sweep(g, [Vector((c.x, c.y, z0)) + d, Vector((c.x, c.y, z1)) + dd], [.014 * s, .012 * s], ir, sides=5)
    # roof: flared cap, pyramid, finial ring
    lathe(g, [(w * 1.0, z1 - c.z), (w * 1.35, z1 - c.z + .02 * s), (w * 1.3, z1 - c.z + .045 * s), (w * .6, z1 - c.z + .14 * s), (w * .22, z1 - c.z + .18 * s), (w * .1, z1 - c.z + .2 * s)], ir, n=4, c=c, phase=math.pi / 4, scale=(1.41, 1.41))
    lathe(g, sphere_prof(.025 * s, 4), ir, n=6, c=c + Vector((0, 0, z1 - c.z + .225 * s)))
    # candle inside
    lathe(g, [(.0, .06 * s), (.035 * s, .06 * s), (.035 * s, .2 * s), (.0, .2 * s)], rr.flat("Wax", "F3E6C8", rough=.4), n=8, c=c)
    lathe(g, sphere_prof(.018 * s, 4, 1.8), rr.flat("Flame", "FFB040", emit=6.0), n=6, c=c + Vector((0, 0, .235 * s)))
    return z1 + .2 * s


def lantern_post(parent):
    """deco_lantern: a cast-iron post lantern 1.8 m tall standing in the snow."""
    rr.reset_cache()
    g = Geo()
    ir = iron()
    lathe(g, [(.0, 0), (.17, 0), (.17, .06), (.13, .1), (.12, .22), (.08, .28), (.06, .32)], ir, n=8)
    lathe(g, [(.045, .32), (.04, 1.2), (.05, 1.24), (.035, 1.3)], ir, n=8)
    lathe(g, [(.06, 1.3), (.09, 1.36), (.1, 1.4), (.0, 1.42)], ir, n=8)
    # scrolls under the head
    for sx in (-1, 1):
        pts = [Vector((sx * .03, 0, 1.18)), Vector((sx * .1, 0, 1.24)), Vector((sx * .13, 0, 1.32)), Vector((sx * .1, 0, 1.38)), Vector((sx * .07, 0, 1.35))]
        sweep(g, pts, [.012] * 5, ir, sides=4)
    lantern_head(g, (0, 0, 1.4), 1.0)
    # a sprig of fir and a red bow tied to the post
    rib = rr.flat("BowVelvet", "A4101B", rough=.6)
    for sx in (-1, 1):
        sweep(g, [Vector((0, -.05, 1.05)), Vector((sx * .07, -.08, 1.1)), Vector((sx * .1, -.07, 1.04)), Vector((0, -.05, 1.05))], [.02, .03, .03, .02], rib, sides=5, flat_y=.4)
        sweep(g, [Vector((0, -.05, 1.04)), Vector((sx * .05, -.07, .92)), Vector((sx * .06, -.06, .84))], [.018, .016, .012], rib, sides=4, flat_y=.3)
    rng = random.Random(3)
    nd = rr.needles(False)
    for k in range(3):
        rr.branch_card(g, (0, -.03, 1.1), -math.pi / 2 + (k - 1) * .7, .45, math.radians(-25), .1, .26, nd, rng, centre=(0, 0, 1.1))
    s = len(g.v)
    blob(g, (0, 0, .02), (.32, .32, .12), rr.powder(), subdiv=2, amp=.2, seed=2, flatten_below=-.02)
    g.emit("Lantern", parent)


def lantern_wall(parent):
    """deco_lantern_wall: a tunnel wall lantern. Origin = the wall mount, the bracket runs out along -Y (glTF +Z, toward the road)."""
    rr.reset_cache()
    g = Geo()
    ir = iron()
    # wall plate
    box(g, (0, -.015, 0), (.14, .03, .3), ir)
    # bracket arm with a curl
    arm = [Vector((0, -.02, .04)), Vector((0, -.2, .07)), Vector((0, -.42, .08)), Vector((0, -.55, .06))]
    sweep(g, arm, [.022, .02, .018, .016], ir, sides=6)
    curl = [Vector((0, -.04, -.08)), Vector((0, -.14, -.05)), Vector((0, -.26, .02)), Vector((0, -.32, .07))]
    sweep(g, curl, [.014, .013, .012, .011], ir, sides=5)
    # hanging hook and chain links
    for k in range(3):
        c = Vector((0, -.55, .02 - k * .05))
        lathe(g, [(.012, -.02), (.016, 0), (.012, .02)], ir, n=6, c=c)
    lantern_head(g, (0, -.55, -.48), .9)
    g.emit("Lantern", parent)


# ---------------------------------------------------------------------------- tunnel garland and bow

def garland_segment(parent):
    """deco_tunnel_garland: one metre of fir rope along -Y (glTF +Z) centred on the origin, warm bulbs on it; the game strings segments
    end to end over the tunnel vault (scaled along the rope to each segment's length)."""
    rr.reset_cache()
    rng = random.Random(9)
    g = Geo()
    nd = rr.needles(False); nds = rr.needles(True)
    # rope core (hidden mostly)
    sweep(g, [Vector((0, .5, 0)), Vector((0, -.5, 0))], [.025, .025], twig_bark(), sides=5, cap=False)
    k = 0
    for i in range(9):
        y = .5 - (i + .5) / 9
        for j in range(6):
            a = 2 * math.pi * (j / 6) + i * .9 + rng.uniform(-.25, .25)
            d = Vector((math.cos(a), 0, math.sin(a)))
            base = Vector((0, y + .08, 0)) + d * .03
            # a sprig card leaning back along the rope and outward
            L = rng.uniform(.32, .42); w = L * .6
            out = (d * .75 + Vector((0, -.6, 0))).normalized()
            side = out.cross(d).normalized()
            vs = []
            for t in (0, 1):
                for sgn in (-1, 1):
                    p = base + out * L * t + side * sgn * w * .5 + d * (.02 * t)
                    vs.append(g.vert(p, (d * .8 + Vector((0, 0, .5))).normalized()))
            g.face((vs[0], vs[2], vs[3], vs[1]), nds if (math.sin(a) > .5 and rng.random() < .5) else nd, [(0, 0), (1, 0), (1, 1), (0, 1)])
            k += 1
    # bulbs and a pine cone
    for i, y in enumerate((.32, -.02, -.34)):
        col = ("FFD27A", "FF6A3D", "FFE6B0")[i]
        a = rng.uniform(math.pi * 1.2, math.pi * 1.8)
        icos(g, (math.cos(a) * .16, y, math.sin(a) * .16), .04, rr.flat("Bulb_" + col, col, rough=.3, emit=4.0), 1)
    cone = tex("Cone", "bark_fir", tint=(.55, .38, .25), tile=.1)
    s = len(g.v)
    lathe(g, [(0, 0), (.03, .015), (.035, .05), (.025, .08), (0, .1)], cone, n=8, c=(0, 0, 0))
    g.transform(Matrix.Translation((.06, .12, -.14)) @ Matrix.Rotation(math.radians(160), 4, 'X'), s)
    g.emit("Garland", parent)


def velvet_bow(parent, scale=1.0):
    """deco_tunnel_bow: a red velvet bow with tails and a gold bell, facing -Y (glTF +Z); origin at the knot's back."""
    rr.reset_cache()
    g = Geo()
    vel = tex("Velvet", "fleece", tint=(.3, .012, .025), tile=.25)
    for sx in (-1, 1):
        loop = []
        for i in range(17):
            a = 2 * math.pi * i / 16
            loop.append(Vector((sx * (.06 + .2 * (1 - math.cos(a)) * .5 * 2), -.05 - .03 * math.sin(a), .1 * math.sin(a) * (1 + .3 * (1 - math.cos(a))))))
        sweep(g, loop, [.035 + .04 * math.sin(math.pi * i / 16) for i in range(17)], vel, sides=8, flat_y=.32, cap=False)
        tail = [Vector((sx * .03, -.06, -.04)), Vector((sx * .1, -.07, -.2)), Vector((sx * .14, -.05, -.38)), Vector((sx * .2, -.06, -.52))]
        sweep(g, tail, [.05, .055, .06, .065], vel, sides=6, flat_y=.18)
    lathe(g, sphere_prof(.055, 6), vel, n=10, c=(0, -.07, 0), scale=(1, .7))
    gold = rr.flat("BellGold", "D9A93A", rough=.25, metal=1.0, coat=.4)
    lathe(g, [(.0, -.2), (.03, -.19), (.045, -.15), (.035, -.1), (.012, -.07), (.0, -.06)], gold, n=10, c=(0, -.08, 0))
    g.transform(Matrix.Scale(scale, 4))
    g.emit("Bow", parent)
