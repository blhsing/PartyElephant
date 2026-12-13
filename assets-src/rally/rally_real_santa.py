"""Flying Santa sleigh team for the skies over Jingle Rally and the Jingle Pop arena (realism pass 3).

Santa (red velvet suit with white fur trim, beard, black belt with a gold buckle, boots, a sack of presents) in a carved, gilded red
sleigh, pulled by nine reindeer (four harnessed pairs and a red-nosed leader) on a gangline, with harness, bells and reins.
Animated in Blender as one glTF animation 'fly_loop' (0.8 s, seamless): gallop of every reindeer (upper and lower legs, body bob, head
bob, each pair a little out of phase) and Santa waving. Root motion is zero: the team flies in place around the origin, which is the centre
of the sleigh's floor; the game moves the root along its sky path. Forward = Blender -Y (glTF +Z). 'Trail' (empty) sits behind the sleigh
for the sparkle trail. The far LOD (sky_santa_sleigh_lod) has the same part names and animation with much lighter meshes.

Textures: CC0 sets of the library (ambientCG Fabric084 fleece as fur and velvet, PaintedMetal016 lacquer, Leather037, Fabric085 burlap,
gift wraps) and textures/real; trim, bells and runners are flat gold PBR.
"""
import math, random
import bpy
from mathutils import Vector, Matrix
import rally_real as rr
from rally_real import Geo, lathe, sweep, blob, icos, sphere_prof, flat, tex

FPS = 25
FRAMES = 20                      # one loop = 20 frames = 0.8 s
W = 2 * math.pi / FRAMES


def lin(h):
    return rr.srgb(h)


def empty(name, parent, loc):
    o = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(o)
    o.parent = parent
    o.location = loc
    return o


def part(g, name, parent, pivot, parent_pivot=(0, 0, 0)):
    """Emit g as an object whose origin is the pivot (g is in the parent's frame before the shift)."""
    pv = Vector(pivot)
    g.v = [tuple(Vector(p) - pv) for p in g.v]
    return g.emit(name, parent, loc=tuple(pv - Vector(parent_pivot)))


# ---------------------------------------------------------------------------- materials

def mats():
    return dict(
        fur=tex("ReindeerFur", "fleece", tint=lin("6B4A31"), tile=.35, nstr=1.2),
        furlight=tex("ReindeerFurLight", "fleece", tint=lin("D8C3A0"), tile=.3),
        antler=tex("Antler", "bark_fir", tint=(.85, .72, .58), tile=.25),
        hoof=flat("Hoof", "1E1814", rough=.5),
        nose=flat("DeerNose", "1A1416", rough=.3, coat=.6),
        rudolph=flat("RudolphNose", "FF2020", rough=.2, coat=.8, emit=5.0),
        eye=flat("DeerEye", "0E0A0C", rough=.08, coat=1.0),
        strap=tex("HarnessLeather", "leather", tint=lin("8E1620"), tile=.3),
        gold=flat("Gold", "D9A93A", rough=.22, metal=1.0, coat=.3),
        bell=flat("BellGold", "E6B84A", rough=.18, metal=1.0),
        rope=tex("Rope", "fabric", tint=lin("C8A060"), tile=.15),
        lacquer=tex("SleighLacquer", "paint", tint=lin("A3101C"), tile=.8, coat=.9),
        velvet=tex("SeatVelvet", "fleece", tint=lin("5A0710"), tile=.25),
        suit=tex("SantaVelvet", "fleece", tint=lin("B0121E"), tile=.3, nstr=1.0),
        trim=tex("SantaFur", "fleece", tint=lin("F7F4EE"), tile=.2, nstr=1.5),
        belt=tex("SantaBelt", "leather", tint=lin("161214"), tile=.3),
        boot=tex("SantaBoot", "leather", tint=lin("1C1618"), tile=.3),
        glove=tex("SantaGlove", "leather", tint=lin("F2EEE6"), tile=.2),
        skin=flat("SantaSkin", "F2C3A4", rough=.55),
        cheek=flat("SantaCheek", "E98E86", rough=.6),
        beard=tex("SantaBeard", "fleece", tint=lin("FBFAF7"), tile=.15, nstr=1.8),
        burlap=tex("Sack", "fabric", tint=lin("A88660"), tile=.4),
        wrap1=tex("WrapRed", "wrap_dots_red", tile=.4),
        wrap2=tex("WrapGreen", "wrap_dots_green", tile=.4),
        wrap3=tex("WrapGold", "wrap_foil_gold", tile=.4),
        ribbon=flat("GiftRibbon", "E8C04A", rough=.3, metal=.6),
    )


# ---------------------------------------------------------------------------- reindeer

def spline(pts, radii, steps=3):
    """Catmull-Rom resampling of a polyline and its radii (steps sub-segments per segment), for smooth organic tubes."""
    P = [Vector(p) for p in pts]
    P2 = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    R2 = [radii[0]] + list(radii) + [radii[-1]]
    out, rr_ = [], []
    for i in range(1, len(P2) - 2):
        p0, p1, p2, p3 = P2[i - 1], P2[i], P2[i + 1], P2[i + 2]
        r0, r1, r2, r3 = R2[i - 1], R2[i], R2[i + 1], R2[i + 2]
        for k in range(steps):
            t = k / steps
            t2, t3 = t * t, t * t * t
            f = lambda a, b, c, d: .5 * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t2 + (-a + 3 * b - 3 * c + d) * t3)
            out.append(f(p0, p1, p2, p3))
            rr_.append(max(.0, f(r0, r1, r2, r3)))
    out.append(P[-1]); rr_.append(radii[-1])
    return out, rr_


def tube(g, pts, radii, mat, sides, steps=3, **kw):
    a, b = spline(pts, radii, steps)
    sweep(g, a, b, mat, sides=sides, **kw)


def reindeer(parent, name, at, M, lod, leader=False, phase=0.0):
    """One reindeer, origin at 'at' (ground below its belly), facing -Y. Parts: Body (pivot mid-torso) > Head, Leg_FL.. (upper, pivot at
    shoulder / hip) > Shin_FL.. (pivot at the knee / hock)."""
    root = empty(name, parent, at)
    sd = 7 if lod else 14
    st = 1 if lod else 3
    body_p = Vector((0, 0, 1.12))
    # torso along the spine (deep chest, tucked belly, round rump), shoulder and haunch masses, harness band
    g = Geo()
    spine = [Vector((0, .8, 1.22)), Vector((0, .62, 1.25)), Vector((0, .3, 1.2)), Vector((0, -.1, 1.15)), Vector((0, -.45, 1.17)), Vector((0, -.66, 1.28))]
    tube(g, spine, [.05, .26, .32, .33, .34, .2], M['fur'], sd, st, flat_y=1.12)
    blob(g, (0, .84, 1.28), (.07, .05, .1), M['furlight'], subdiv=1 if lod else 2, amp=.2, seed=3)                       # white tail
    if not lod:
        blob(g, (0, -.05, .9), (.2, .45, .08), M['furlight'], subdiv=3, amp=.05, seed=4)                  # pale belly
        for sx in (-1, 1):
            blob(g, (sx * .13, .5, 1.15), (.15, .26, .24), M['fur'], subdiv=3, amp=.04, seed=5 + sx)       # haunches
            blob(g, (sx * .14, -.42, 1.1), (.13, .2, .24), M['fur'], subdiv=3, amp=.04, seed=7 + sx)       # shoulders
    band = [(math.cos(2 * math.pi * i / 14) * .36, -.08, 1.15 + math.sin(2 * math.pi * i / 14) * .37) for i in range(15)]
    sweep(g, [Vector(p) for p in band], [.035] * 15, M['strap'], sides=4 if lod else 6, cap=False, flat_y=.35)
    if not lod:
        sweep(g, [Vector((-.37, -.15, 1.15)), Vector((-.37, -.01, 1.15))], [.03, .03], M['gold'], sides=5)
        sweep(g, [Vector((.37, -.15, 1.15)), Vector((.37, -.01, 1.15))], [.03, .03], M['gold'], sides=5)
    body = part(g, "Body_" + name, root, body_p)
    # neck and head (pivot at the base of the neck): thick neck with the pale throat mane, rounded skull, long muzzle
    neck_p = Vector((0, -.6, 1.32))
    h = Geo()
    tube(h, [Vector((0, -.5, 1.22)), Vector((0, -.66, 1.42)), Vector((0, -.78, 1.64)), Vector((0, -.86, 1.8))], [.25, .2, .15, .12], M['fur'], sd, st, flat_y=.85)
    if not lod:
        blob(h, (0, -.76, 1.42), (.12, .14, .22), M['furlight'], subdiv=3, amp=.25, seed=12)              # throat mane
    blob(h, (0, -.9, 1.86), (.115, .13, .115), M['fur'], subdiv=1 if lod else 3, amp=.02, seed=13)         # skull
    tube(h, [Vector((0, -.92, 1.88)), Vector((0, -1.02, 1.83)), Vector((0, -1.13, 1.75)), Vector((0, -1.21, 1.69))], [.1, .09, .07, .052], M['fur'], sd, st, flat_y=.95)
    if not lod:
        blob(h, (0, -1.1, 1.72), (.06, .1, .04), M['furlight'], subdiv=1 if lod else 2, amp=.1, seed=14)                # pale chin
    blob(h, (0, -1.23, 1.69), (.05, .04, .045), M['rudolph'] if leader else M['nose'], subdiv=1 if lod else 3, amp=0, seed=1)
    for sx in (-1, 1):
        sweep(h, [Vector((sx * .07, -.86, 1.93)), Vector((sx * .17, -.82, 1.98)), Vector((sx * .24, -.8, 1.96))], [.035, .03, .005], M['fur'], sides=4 if lod else 6, flat_y=.35)
        if not lod:
            icos(h, (sx * .085, -1.0, 1.88), .021, M['eye'], 1)
        # antlers: main beam up and back, three tines
        b0 = Vector((sx * .06, -.86, 1.95))
        beam = [b0, b0 + Vector((sx * .08, .02, .16)), b0 + Vector((sx * .2, .1, .3)), b0 + Vector((sx * .26, .24, .44)), b0 + Vector((sx * .24, .34, .55))]
        sweep(h, beam, [.03, .026, .022, .016, .006], M['antler'], sides=4 if lod else 6)
        if not lod:
            for k, off in ((1, Vector((sx * .02, -.14, .1))), (2, Vector((sx * .1, -.08, .16))), (3, Vector((-sx * .02, -.06, .18)))):
                sweep(h, [beam[k], beam[k] + off * .6, beam[k] + off], [.016, .011, .003], M['antler'], sides=5)
    # collar with bells
    collar = [(math.cos(2 * math.pi * i / 14) * .24, -.62 + math.sin(2 * math.pi * i / 14) * .1, 1.38 + math.sin(2 * math.pi * i / 14) * .2) for i in range(15)]
    sweep(h, [Vector(p) for p in collar], [.04] * 15, M['strap'], sides=4 if lod else 6, cap=False, flat_y=.4)
    if not lod:
        for k in range(5):
            a = math.pi * (1.15 + .17 * k)
            icos(h, (math.cos(a) * .26, -.62 + math.sin(a) * .11 - .02, 1.38 + math.sin(a) * .21 - .03), .035, M['bell'], 1)
    head = part(h, "Head_" + name, body, neck_p, body_p)
    legs = {}
    for key, (x, y, front) in {"FL": (.16, -.45, True), "FR": (-.16, -.45, True), "HL": (.15, .52, False), "HR": (-.15, .52, False)}.items():
        top = Vector((x, y, 1.05)); knee = Vector((x, y + (.02 if front else .1), .6))
        u = Geo()
        mid = top.lerp(knee, .5) + Vector((0, (.0 if front else -.04), 0))
        tube(u, [top + Vector((0, 0, .12)), mid, knee], [.13 if front else .15, .085, .052], M['fur'], sd - 4, st)
        leg = part(u, "Leg%s_%s" % (key, name), body, top, body_p)
        lo = Geo()
        foot = knee + Vector((0, -.02 if front else .04, -.48))
        tube(lo, [knee, knee.lerp(foot, .55), foot], [.05, .036, .04], M['fur'], sd - 6 if not lod else sd - 2, st)
        if not lod:
            blob(lo, foot + Vector((0, 0, .06)), (.05, .05, .05), M['furlight'], subdiv=1 if lod else 2, amp=.2, seed=15)  # pale fetlock
        lathe(lo, [(.0, -.06), (.055, -.06), (.05, .02), (.04, .05)], M['hoof'], n=sd - 2 if lod else 8, c=foot + Vector((0, -.01, 0)))
        shin = part(lo, "Shin%s_%s" % (key, name), leg, knee, top)
        legs[key] = (leg, shin, front)
    return dict(root=root, body=body, head=head, legs=legs, phase=phase)


# ---------------------------------------------------------------------------- sleigh

SIDE = [(1.3, .35), (.4, .3), (-.6, .3), (-1.1, .38), (-1.38, .55), (-1.52, .82), (-1.48, 1.08), (-1.32, 1.2), (-1.17, 1.12), (-1.15, .98),
        (-.95, .92), (-.4, .86), (.3, .9), (.85, 1.12), (1.2, 1.36), (1.38, 1.3), (1.4, .9)]


def sleigh(parent, M, lod):
    g = Geo()
    hw = .72
    # side panels (outer, inner), rim between them, the hull ribbon along the bottom and front, and the back board
    for sx in (-1, 1):
        outer = [g.vert((sx * hw, y, z)) for y, z in SIDE]
        inner = [g.vert((sx * (hw - .06), y, z)) for y, z in SIDE]
        g.face(outer if sx > 0 else list(reversed(outer)), M['lacquer'])
        g.face(list(reversed(inner)) if sx > 0 else inner, M['lacquer'])
        n = len(SIDE)
        for i in range(n):
            j = (i + 1) % n
            g.face((outer[i], outer[j], inner[j], inner[i]) if sx > 0 else (outer[j], outer[i], inner[i], inner[j]), M['lacquer'])
    # hull between the sides: bottom and the front sweep (indices 0..8 of SIDE)
    hull = list(range(0, 9))
    L = [g.vert((hw - .03, SIDE[i][0], SIDE[i][1])) for i in hull]
    R = [g.vert((-hw + .03, SIDE[i][0], SIDE[i][1])) for i in hull]
    for i in range(len(hull) - 1):
        g.face((L[i], R[i], R[i + 1], L[i + 1]), M['lacquer'])
    bk = [g.vert((hw - .03, 1.4, .9)), g.vert((-hw + .03, 1.4, .9)), g.vert((-hw + .03, 1.3, .35)), g.vert((hw - .03, 1.3, .35))]
    g.face(bk, M['lacquer'])
    hb = [g.vert((hw - .03, 1.38, 1.3)), g.vert((-hw + .03, 1.38, 1.3)), g.vert((-hw + .03, 1.4, .9)), g.vert((hw - .03, 1.4, .9))]
    g.face(hb, M['lacquer'])
    # gilded trim along the outline of both sides, and filigree scrolls
    for sx in (-1, 1):
        edge = [Vector((sx * (hw + .01), y, z)) for y, z in SIDE[9:] + SIDE[:1]]
        sweep(g, edge, [.025] * len(edge), M['gold'], sides=4 if lod else 6)
        if not lod:
            bottom = [Vector((sx * (hw + .01), y, z + .04)) for y, z in SIDE[:6]]
            sweep(g, bottom, [.02] * len(bottom), M['gold'], sides=5)
            for cy, cz, r0 in ((.35, .62, .16), (-.45, .58, .14)):
                pts = []
                for k in range(16):
                    t = k / 15
                    a = t * 2.6 * math.pi
                    r = r0 * (1 - .8 * t)
                    pts.append(Vector((sx * (hw + .012), cy + math.cos(a) * r * 1.6, cz + math.sin(a) * r)))
                sweep(g, pts, [.012] * 16, M['gold'], sides=4)
            # the front scroll curl
            pts = [Vector((sx * (hw + .012), -1.3 + .12 * math.cos(a), 1.0 + .1 * math.sin(a))) for a in [k * .5 for k in range(12)]]
            sweep(g, pts, [.018] * len(pts), M['gold'], sides=4)
    # runners with struts
    for sx in (-1, 1):
        x = sx * .62
        run = [Vector((x, 1.55, .1)), Vector((x, 1.0, .02)), Vector((x, 0, 0)), Vector((x, -1.0, .02)), Vector((x, -1.55, .12)), Vector((x, -1.85, .35)),
               Vector((x, -1.9, .6)), Vector((x, -1.78, .72)), Vector((x, -1.66, .62))]
        sweep(g, run, [.035] * len(run), M['gold'], sides=5 if lod else 8)
        for y in (-.8, 0, .9):
            sweep(g, [Vector((x, y, .02)), Vector((x * 1.1, y, .32))], [.025, .025], M['gold'], sides=4 if lod else 6)
    # seat cushion and backrest
    blob(g, (0, .45, .72), (.62, .42, .12), M['velvet'], subdiv=1 if lod else 3, amp=.04, seed=2)
    blob(g, (0, .95, 1.0), (.6, .14, .3), M['velvet'], subdiv=1 if lod else 3, amp=.04, seed=3)
    return g.emit("Sleigh", parent)


def sack(parent, M, lod):
    g = Geo()
    blob(g, (0, 1.05, 1.35), (.55, .4, .55), M['burlap'], subdiv=2 if lod else 3, amp=.12, seed=5)
    sweep(g, [Vector((-.15, 1.0, 1.82)), Vector((0, 1.05, 1.92)), Vector((.15, 1.0, 1.82))], [.025, .025, .025], M['rope'], sides=5)
    if not lod:
        rng = random.Random(4)
        for k, (x, y, z, s, m) in enumerate(((-.2, 1.0, 1.95, .32, 'wrap1'), (.2, 1.1, 1.9, .28, 'wrap2'), (0, .95, 2.12, .22, 'wrap3'), (.35, .9, 1.75, .2, 'wrap1'))):
            from rally_real_props import box
            box(g, (x, y, z), (s, s, s), M[m])
            sweep(g, [Vector((x - s / 2 - .005, y, z + s / 2 + .005)), Vector((x + s / 2 + .005, y, z + s / 2 + .005))], [.02, .02], M['ribbon'], sides=4, flat_y=.3)
            sweep(g, [Vector((x, y - s / 2 - .005, z + s / 2 + .005)), Vector((x, y + s / 2 + .005, z + s / 2 + .005))], [.02, .02], M['ribbon'], sides=4, flat_y=.3)
            blob(g, (x, y, z + s / 2 + .04), (.06, .05, .04), M['ribbon'], subdiv=1 if lod else 2, amp=.2, seed=k)
    return g.emit("Sack", parent)


def santa(parent, M, lod):
    sd = 8 if lod else 14
    g = Geo()
    # seated body: big belly, shoulders, suit hem, legs forward and down, boots
    tube(g, [Vector((0, .5, .72)), Vector((0, .42, .9)), Vector((0, .4, 1.1)), Vector((0, .44, 1.32)), Vector((0, .48, 1.48)), Vector((0, .5, 1.56))],
          [.36, .44, .47, .4, .3, .17], M['suit'], sides=sd, steps=1 if lod else 3, flat_y=.85)
    sweep(g, [Vector((-.32, .45, .78)), Vector((.32, .45, .78))], [.05, .05], M['trim'], sides=6)
    sweep(g, [Vector((0, .04, .82)), Vector((0, .02, 1.05)), Vector((0, .07, 1.3)), Vector((0, .16, 1.5))], [.045] * 4, M['trim'], sides=6, flat_y=.5)
    belt = [(math.cos(2 * math.pi * i / 16) * .47, .41 + math.sin(2 * math.pi * i / 16) * .41, 1.0) for i in range(17)]
    sweep(g, [Vector(p) for p in belt], [.055] * 17, M['belt'], sides=4, cap=False, flat_y=.25)
    from rally_real_props import box
    box(g, (0, -.015, 1.0), (.18, .03, .14), M['gold'])
    if not lod:
        box(g, (0, -.03, 1.0), (.1, .02, .07), M['belt'])
    for sx in (-1, 1):
        hip = Vector((sx * .18, .35, .72)); knee = Vector((sx * .2, -.2, .76)); ank = Vector((sx * .2, -.28, .4))
        tube(g, [hip, hip.lerp(knee, .5), knee, ank], [.17, .16, .14, .11], M['suit'], sides=sd - 4, steps=1 if lod else 3)
        lathe(g, [(.0, 0), (.13, 0), (.14, .1), (.12, .3), (.13, .36), (.0, .37)], M['boot'], n=sd - 4, c=ank + Vector((0, -.06, -.36)), scale=(1, 1.35))
        if not lod:
            sweep(g, [ank + Vector((-.13, 0, 0)), ank + Vector((.13, 0, 0))], [.035, .035], M['trim'], sides=5)
    # left arm holds the reins forward
    sh = Vector((.42, .45, 1.42)); el = Vector((.48, .15, 1.15)); hd = Vector((.22, -.18, 1.18))
    tube(g, [sh, el, hd], [.13, .11, .09], M['suit'], sides=sd - 4, steps=1 if lod else 3)
    sweep(g, [hd + Vector((.03, .04, 0)), hd], [.1, .1], M['trim'], sides=8)
    blob(g, hd + Vector((-.03, -.07, 0)), (.08, .07, .07), M['glove'], subdiv=1 if lod else 2, amp=.05, seed=6)
    # head, beard, hat
    hc = Vector((0, .42, 1.78))
    lathe(g, sphere_prof(.19, 8 if lod else 12), M['skin'], n=sd, c=hc)
    blob(g, hc + Vector((0, -.18, -.01)), (.045, .04, .04), M['cheek'], subdiv=1 if lod else 2, amp=0, seed=1)
    if not lod:
        for sx in (-1, 1):
            icos(g, hc + Vector((sx * .07, -.17, .04)), .017, M['eye'], 1)
            blob(g, hc + Vector((sx * .08, -.165, .08)), (.045, .02, .018), M['beard'], subdiv=1 if lod else 2, amp=.2, seed=sx + 3)
            blob(g, hc + Vector((sx * .1, -.155, -.02)), (.04, .02, .03), M['cheek'], subdiv=1 if lod else 2, amp=0, seed=2)
    blob(g, hc + Vector((0, -.09, -.2)), (.2, .14, .24), M['beard'], subdiv=2 if lod else 3, amp=.18, seed=8)
    blob(g, hc + Vector((0, -.17, -.05)), (.13, .05, .04), M['beard'], subdiv=1 if lod else 3, amp=.2, seed=9)
    lathe(g, [(.0, .0), (.2, .0), (.2, .06), (.0, .06)], M['trim'], n=sd, c=hc + Vector((0, .01, .1)), scale=(1.05, 1.05))
    hat = [hc + Vector((0, .02, .16)), hc + Vector((0, .06, .32)), hc + Vector((0, .2, .4)), hc + Vector((0, .34, .3))]
    sweep(g, hat, [.19, .14, .08, .02], M['suit'], sides=sd)
    blob(g, hat[-1] + Vector((0, .02, -.05)), (.07, .07, .07), M['trim'], subdiv=1 if lod else 3, amp=.2, seed=11)
    g.emit("Santa", parent)
    # the waving right arm (Santa's right = -X), its own part with the pivot at the shoulder
    a = Geo()
    sh = Vector((-.42, .45, 1.42)); el = Vector((-.6, .4, 1.68)); hd = Vector((-.62, .36, 1.98))
    tube(a, [sh, el, hd], [.13, .11, .09], M['suit'], sides=sd - 4, steps=1 if lod else 3)
    sweep(a, [hd - Vector((0, 0, .04)), hd], [.1, .1], M['trim'], sides=8)
    blob(a, hd + Vector((0, 0, .08)), (.07, .05, .09), M['glove'], subdiv=1 if lod else 2, amp=.05, seed=7)
    blob(a, hd + Vector((.06, -.01, .06)), (.025, .025, .04), M['glove'], subdiv=1 if lod else 2, amp=.05, seed=8)
    return part(a, "WaveArm", parent, sh)


# ---------------------------------------------------------------------------- the whole team

PAIRS = [-4.3, -6.8, -9.3, -11.8]
LEAD = -14.3


def team(name, lod=False):
    rr.reset_cache()
    sc = bpy.context.scene
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 1, FRAMES + 1
    root = rr.root(name)
    M = mats()
    sleigh(root, M, lod)
    sack(root, M, lod)
    arm = santa(root, M, lod)
    deer = []
    k = 0
    for y in PAIRS:
        for x in (-.75, .75):
            deer.append(reindeer(root, "Deer%d" % (k + 1), (x, y, -.35), M, lod, phase=.45 * (k // 2) + (.25 if x > 0 else 0)))
            k += 1
    deer.append(reindeer(root, "Rudolph", (0, LEAD, -.35), M, lod, leader=True, phase=.45 * 4 + .1))
    # gangline, traces and reins (static)
    g = Geo()
    sides = 3 if lod else 5
    line = [Vector((0, -1.75, .62)), Vector((0, LEAD + .2, .95))]
    sweep(g, line, [.022, .022], M['strap'], sides=sides)
    for y in PAIRS:
        for x in (-.75, .75):
            sweep(g, [Vector((0, y + .8, .78)), Vector((x * .9, y + .15, .82)), Vector((x, y - .45, 1.05))], [.016] * 3, M['strap'], sides=sides)
    for x in (-.75, .75):
        sweep(g, [Vector((.2, -.25, 1.18)), Vector((x * .5, -2.5, 1.2)), Vector((x, PAIRS[0] - .9, 1.5))], [.012] * 3, M['strap'], sides=sides)
    g.emit("Harness", root)
    empty("Trail", root, (0, 1.85, .55))
    animate(deer, arm)
    return root


def key(obj, frame, rot=None, loc=None):
    if rot is not None:
        obj.rotation_euler = rot
        obj.keyframe_insert("rotation_euler", frame=frame)
    if loc is not None:
        obj.location = loc
        obj.keyframe_insert("location", frame=frame)


def animate(deer, arm):
    for f in range(FRAMES + 1):
        t = f * W
        fr = f + 1
        for d in deer:
            p = d['phase'] * 2 * math.pi / 1.8
            b = d['body']
            key(b, fr, rot=(.07 * math.sin(t + p + .6), 0, 0), loc=(b.location.x, b.location.y, 1.12 + .06 * math.sin(2 * t + p)))
            key(d['head'], fr, rot=(.14 * math.sin(t + p + 1.2), 0, 0))
            for k, (leg, shin, front) in d['legs'].items():
                side = .22 if k.endswith("L") else 0
                if front:
                    up = -.45 + .6 * math.sin(t + p + side)
                    lo = .55 + .55 * math.sin(t + p + side + 1.4)
                else:
                    up = .3 + .6 * math.sin(t + p + side + 2.7)
                    lo = -.45 - .45 * math.sin(t + p + side + 2.7 + 1.4)
                key(leg, fr, rot=(up, 0, 0))
                key(shin, fr, rot=(lo, 0, 0))
        key(arm, fr, rot=(0, .38 * math.sin(t), 0))
    for a in bpy.data.actions:
        for fc in _fcurves(a):
            for kp in fc.keyframe_points:
                kp.interpolation = 'LINEAR'


def _fcurves(action):
    if hasattr(action, "fcurves") and action.fcurves is not None:
        try:
            return list(action.fcurves)
        except Exception:
            pass
    out = []
    for layer in getattr(action, "layers", []):
        for strip in layer.strips:
            for bag in getattr(strip, "channelbags", []):
                out += list(bag.fcurves)
    return out
