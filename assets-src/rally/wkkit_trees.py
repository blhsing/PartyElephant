"""Spruce whorls, from the saplings to the dispatch tree. Metres, Z up.

All positions stay in tree space. For wind, sway weight = normalised local
height, game bends in the vertex shader. No pivot animation or vertex colours.
"""
from math import asin, copysign, cos, sin, tan, pi, tau
from random import Random

import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh

# The sprig already has dark green needles. These are multiplicative tints.
DEEP, MID, TIP = "NeedleDeep", "NeedleMid", "NeedleTip"
c.define(DEEP, "85A8AC", .88, coat=0)
c.define(MID, "E1FFE3", .85, coat=0)
c.define(TIP, "E9FFFF", .83, coat=0)
# Opaque inner growth must not trigger the needle-card texture rule.
c.define("SpruceShadow", "07291E", .86, coat=0)
c.define("SpruceInterior", "154B31", .86, coat=0)
c.define("SpruceBough", "135435", .85, coat=0)
c.define("SpruceBud", "1D6541", .85, coat=0)
c.define("BarkSpruce", "623829", .91, coat=0)
c.define("SpruceSplitWood", "DBA86E", .89, coat=0)
c.define("BarkSnag", "976344", .95, coat=0)
c.define("AmberFairy", "FFAB37", .18, glow=3.9)
c.define("CopperFairy", "FF7C29", .18, glow=3.4)
c.define("PearlFairy", "FFF2C7", .19, glow=4.2)

SWAY = "sway weight = normalised local height, game bends in the vertex shader"
SIZES = ((2.5, .735, 7), (4.5, 1.265, 10), (8.0, 2.16, 13))


def manifest(size, note):
    return {"size": size, "attach": "Ground at trunk centre in treeLine dressing, "
            "keep at least 7 m off pavement.", "animated": {}, "notes": note + ". " + SWAY}


def card(m, root, tip, half, angle, mat, roll=0, flare=1):
    """One planar sprig, root-left to root-right to tip-right to tip-left.

    Use patch because signed-volume correction in solid can reverse a card.
    The texture pass reads these four loops directly, with +V along the twig.
    """
    # Ease the lowest pendants towards horizontal before a tilted corner
    # can touch the ground. Preserve a common side vector at both ends.
    clearance = .85*min(root[2], tip[2]/flare)
    if half*abs(sin(roll)) > clearance:
        roll = copysign(asin(max(0, clearance)/half), roll)
    side = (-sin(angle)*cos(roll)*half, cos(angle)*cos(roll)*half, sin(roll)*half)

    def edge(p, s):
        return tuple(x+s*y for x, y in zip(p, side))

    d.patch(m, [edge(root, 1), edge(root, -1), edge(tip, -flare), edge(tip, flare)], mat)


def core(m, levels, centre, seed, sides, hollow=False, foliage="SpruceShadow"):
    """Closed, fluted shadow behind the sprays. Levels are (height, radius).

    The giant's inner return follows the bark outside its bore. No end cap
    crosses the hollow trunk. Other trees have a brown underside at the skirt.
    """
    low, radius = levels[0]
    skirt = 1.43 if hollow else .23*radius
    rings = []
    for j, (z, r) in enumerate([(low+.045*radius, skirt)] + levels):
        x, y = centre(z)
        row = []
        for i in range(sides):
            a = tau*i/sides
            ripple = sin(5*a+seed+1.67*j)
            spread = r if j == 0 else r*(1+.074*ripple+.045*cos(3*a-j))
            lift = 0 if j == 0 else .026*r*sin(3*a+2.17*j)
            row.append((x+spread*cos(a), y+spread*sin(a), z+lift))
        rings.append(row)
    if hollow:
        rings.extend([d.radial(i*tau/sides, r, z) for i in range(sides)]
                     for r, z in ((.34, 38), (1.33, 8)))
    m.stack(rings, ["BarkSpruce"]+[foliage]*(len(rings)-1), loop=hollow)


def snow_loads(angles, seed):
    """Reserve 60% of the forks for snow, favouring the crown and windward face.

    Rank over the entire tree so neighbouring tiers can catch very different
    loads. Use a separate random stream to keep the twig positions stable.
    """
    rng = Random(seed+4621)
    wind = rng.uniform(-2.8, -.4)
    scores = []
    for j, row in enumerate(angles):
        altitude = j/(len(angles)-1)
        gust = rng.uniform(-.15, .15)
        for i, angle in enumerate(row):
            exposure = .5+.5*cos(angle-wind)
            score = rng.random()+.33*exposure+.31*altitude+gust
            depth = (.76+.49*altitude+.38*exposure)*rng.uniform(.85, 1.13)
            scores.append((score, j, i, depth))
    chosen = sorted(scores, reverse=True)[:round(.60*len(scores))]
    return {(j, i): depth for _, j, i, depth in chosen}


def drape(m, point, width, depth, seed, detail, thin=False):
    """Asymmetric powder saddle with a round heel and a slumping outer lip."""
    heel = .18+.18*(.5+.5*sin(3.8*seed))
    end = .91+.085*cos(2.71*seed)
    drift = .26*sin(seed)
    sides = (6, 7, 8, 9)[detail]
    # Vary the shoulder and the lip independently. Place a small dip between
    # them on long loads, then roll the lower edge into the green support.
    stations = [(.09, .59, .71), (.32, 1, 1.08), (.69, .87, .88), (.93, .51, .54)]
    if detail >= 1:
        stations.insert(2, (.51, .94, .94+.13*cos(4*seed)))
    if detail == 3:
        stations.insert(-1, (.83, .75, .79))

    def cushion(t, u, v, span, thick):
        w = span*u*(1+.115*sin(8*t+seed+2*u)) + drift*t
        lift = thick*(.64+.98*v-.43*u*u+.21*u*sin(seed+6*t))-.31*t*t
        return point(heel+(end-heel)*t, width*w, depth*lift)

    verts = [cushion(0, 0, 0, 0, .63)]
    for t, span, thick in stations:
        verts.extend(cushion(t, u, v, span, thick) for u, v in c.circle(sides, pi/2))
    verts.append(cushion(1, 0, 0, 0, .28))
    faces = []
    last = 1+(len(stations)-1)*sides
    for i in range(sides):
        j = (i+1) % sides
        faces.append((0, j+1, i+1))
        for k in range(1, last, sides):
            faces.append((k+i, k+j, k+j+sides, k+i+sides))
        faces.append((last+i, last+j, len(verts)-1))
    m.solid(verts, faces, ["Powder"]*len(faces), [True]*len(faces))

    if not thin and cos(seed*4.21) > .37:
        # A smaller accumulation rolls over one fork, breaking up the rim.
        side = 1 if drift > 0 else -1

        def lobe(t, u, v):
            return point(heel+(end-heel)*t, side*width*(.58+.26*t+.48*u),
                         depth*(.51+.76*v-.64*t))

        d.plume(m, lobe(.21, 0, 0),
                [lobe(.40, u, v) for u, v in c.circle(6)],
                [lobe(.67, .86*u, .84*v) for u, v in c.circle(6)],
                lobe(.82, 0, 0), "Powder")


def forest_fan(m, rng, point, angle, length, width, thick, frost, gaps):
    """Six overlapping sprigs. The outside pair reach towards adjacent limbs."""
    # The outer pair start close to the trunk, where the sprig is widest.
    # Let the staggered inner pairs carry the eye past the end of the wood.
    for i, (root, end, yaw, sag, roll) in enumerate((
            (.14, .766, .54, 1.63, .51),
            (.235, .954, .29, 1.29, .74),
            (.318, 1.078, .09, .82, .26))):
        for s in (-1, 1):
            # Scale the V to the actual angular gap on this side, including
            # the wrap from the final branch back to the first one.
            gap = gaps[0] if s < 0 else gaps[1]
            turn = s*yaw*gap/(pi/4)+rng.uniform(-.055, .055)
            t = root+rng.uniform(-.033, .033)
            reach = end+rng.uniform(-.046, .046)
            across = length*(reach-t)*tan(turn)
            tip = point(reach, across, -thick*(sag+rng.uniform(-.26, .26)))
            start = point(t, 0, -thick*(.39+.22*i))
            mat = DEEP if i == 0 else TIP if frost and i == 2 else MID
            card(m, start, tip, width*rng.uniform(.68, .79), angle+turn, mat,
                 -s*(roll+rng.uniform(-.155, .155)), 1.03-.09*i)


def hanging_fans(m, rng, base, angles, span, drop, step, extra):
    """Four-card hanging fans in the widest gaps between main branches."""
    x, y, z = base
    gaps = []
    for i, a in enumerate(angles):
        gap = (angles[(i+1) % len(angles)]-a) % tau
        gaps.append((gap, a+.5*gap))
    # Cover all three sectors, even where several large gaps are clustered.
    n = len(gaps)
    sectors = [gaps[i*n//3:(i+1)*n//3] for i in range(3)]
    picked = [max(group) for group in sectors]
    if extra:
        picked.append(max(g for g in gaps if g not in picked))
    # The younger shoots trail down from the collar into the next whorl.
    fall = min(.73*z, drop+step)
    for _, a in picked:
        start = (x+.22*span*cos(a), y+.22*span*sin(a), z-.21*fall)
        reach = span*rng.uniform(.74, .89)
        for s in (-1, 1):
            for j in (0, 1):
                yaw = a+s*(.14+.27*j)+rng.uniform(-.077, .077)
                length = reach*(1-.13*j)
                dz = fall*rng.uniform(.86, 1.08)
                tip = (x+length*cos(yaw), y+length*sin(yaw), z-dz)
                half = max(span*(.30-.03*j), min(.40*span, .34*step))
                card(m, start, tip, half, yaw, MID if not j else DEEP,
                     s*rng.uniform(.25, .70), 1.08)


def bough(m, rng, base, angle, length, drop, detail, load, frost,
          fan_rng=None, gaps=None):
    """Solid shaded growth carrying a forest fan or a decorated tip."""
    x, y, z = base
    ca, sa = cos(angle), sin(angle)
    seed = rng.random()*tau
    bend = rng.uniform(-.09, .09)
    width = length*rng.uniform(.32, .392)
    thickness = length*rng.uniform(.087, .116)
    rise = length*rng.uniform(.038, .078)

    def point(t, across=0, up=0):
        turn = max(0, (t-.83)/.17)
        lateral = across+length*bend*t*t
        height = z-drop*min(1, t/.83)+rise*turn
        return (x+ca*length*t-sa*lateral, y+sa*length*t+ca*lateral, height+up)

    # The solid growth overlaps the shadow cone and carries the snow.
    # The drooping underside ends short of the projecting green brush.
    n = (4, 5, 6, 9)[detail]

    def ring(t, span, thick):
        return [point(t, width*span*u, thickness*thick*(v-.94-.36*u*u))
                for u, v in c.circle(n, pi/2)]

    d.plume(m, point(.13, 0, -.38*thickness), ring(.49, .94, 1),
            ring(.78, .53, .79), point(.998),
            "SpruceBud" if frost else "SpruceBough")
    if gaps is not None:
        forest_fan(m, fan_rng, point, angle, length, width, thickness, frost, gaps)
        if load:
            drape(m, point, width*(.87+.09*cos(5*seed)), length*.083*load,
                  seed, detail, thin=True)
        return point(.984)

    # The fan shares a narrow root. Its lower sprays hang down at different
    # angles on either side of a longer, brighter terminal shoot.
    rim = detail == 3 and length > 8
    for s in (-1, 1):
        stagger = s*sin(seed)
        reach = (1.005 if rim else 1.078)+.039*stagger
        across = s*width*(.73+.16*cos(seed+2*s))
        sag = thickness*(1.53+.53*stagger)
        tip = point(reach, across, -sag)
        card(m, point(.17+.03*s, 0, -.62*thickness), tip,
             width*(.52+.05*stagger), angle+s*.31, DEEP if stagger < 0 else MID,
             -s*(.59+.19*cos(seed)), .86)
    brush = point(1.075 if rim else 1.15, .15*width*sin(seed), -.74*thickness)
    card(m, point(.235), brush, width*.56, angle, TIP if frost else MID,
         .27*sin(seed), .79)
    if load:
        # Keep depth proportional to the limb, with extra volume aloft.
        drape(m, point, width*(.91+.12*cos(5*seed)), length*.122*load, seed, detail)
    return point(.984)


def leader(m, base, tip, radius):
    """Narrow upright feathered leader, with a tuft of new growth."""
    z = base[2]
    start = tuple(.46*b+.54*t for b, t in zip(base, tip))
    for i in range(3):
        a = pi*i/3
        card(m, base, tip, radius, a, (MID, TIP, DEEP)[i], flare=.46)
        card(m, base, (tip[0]+radius*cos(2*a), tip[1]+radius*sin(2*a),
                       z+.68*(tip[2]-z)), radius*.58, 2*a, MID)
        card(m, start, (tip[0]+.64*radius*cos(2*a+.83), tip[1]+.64*radius*sin(2*a+.83),
                        z+.84*(tip[2]-z)), radius*.39, 2*a+.83, TIP)


def snapped_leader(m, centre, h):
    """A torn crown with exposed heartwood and a surviving lateral fork."""
    x, y, z = centre(.958)
    # The front of the break is lower, exposing the pale split wood.
    end = []
    for i, (u, v) in enumerate(c.circle(8)):
        lift = (.014, .019, .042, .021, .029, -.006, .008, .003)[i]
        end.append((x+h*(.012*u+.24*lift), y+h*.012*v, z+h*lift))
    m.stack([[(a+h*r*u, b+h*r*v, c_z) for u, v in c.circle(8)]
             for t, r in ((.835, .019), (.919, .015))
             for a, b, c_z in [centre(t)]]+[end],
            ["BarkSnag", "BarkSnag", "SpruceSplitWood"])
    butt = centre(.894)
    tip = (x-.083*h, y-.017*h, .962*h)
    m.rod(butt, tip, .009*h, "BarkSnag", 5, .002*h)
    for k in range(3):
        a = 2.6+k*.49
        card(m, butt, (tip[0]+.024*h*cos(a), tip[1]+.024*h*sin(a),
                       tip[2]-.026*h*abs(k-1)), .022*h, a, (MID, TIP, DEEP)[k],
             (k-1)*.77, .62)


def foot(m, h, radius, centre, seed, broken):
    # Flared, fluted buttresses peter out before the live crown.
    rings = []
    for t, r in ((0, .059), (.08, .051), (.17, .033), (.52, .024),
                 (.79, .012), (.904 if broken else .979, .003)):
        x, y, z = centre(t)
        row = []
        for i, (u, v) in enumerate(c.circle(8, .23*t)):
            rib = .19*cos(3*i+seed)*max(0, 1-4*t)
            w = h*r*(1+rib)
            row.append((x+w*u, y+w*v, z))
        rings.append(row)
    m.stack(rings, "BarkSpruce")
    m.stack([[(radius*u*w*(1+.1*sin(i*4+seed)), radius*v*w, h*z*(1+.12*v+.09*sin(i*2.29+seed)))
              for i, (u, v) in enumerate(c.circle(11))]
             for w, z in ((.40, 0), (.49, .016), (.44, .038), (.29, .056), (.10, .069))],
            "Powder")
    for i in range(3):
        x, y, _ = d.radial(seed+2.1*i, radius*.356, 0)
        m.ball((x, y, .027*h), (.176*radius, .14*radius, .027*h), "Powder", 7, 3)
    # Broken lower whorl, including forks where the tips have snapped off.
    for i in range(5):
        a = i*tau/5+seed+.12*sin(i*3.8)
        p = d.radial(a, radius*(.38+.14*sin(3*a)), h*(.091+.015*cos(a)))
        butt = centre(.143+.016*sin(2*a))
        m.rod(butt, p, .009*h, "BarkSnag", 4, .002*h)
        q = tuple(.4*u+.6*v for u, v in zip(butt, p))
        m.rod(q, d.radial(a+.31, .32*radius, .124*h), .004*h, "BarkSnag", 3, .001*h)


def trim(root, tiers, style, h, top):
    """Hang each ornament and bulb directly from a terminal shoot."""
    m = Mesh()
    if style == "bow":
        a, p = min(tiers[3], key=lambda item: sin(item[0]))
        d.bow(m, p, h*.088, angle=a+pi/2)
        d.bead(m, (p[0]+.026*h*cos(a), p[1]+.026*h*sin(a), p[2]),
               h*.018, "GoldMetal", 7)
    elif style in ("tinsel", "lights"):
        # Only the original decorated trees have star finials. Leave a
        # feathered, uncut leader above the warm woodland strings.
        x, y, z = top
        r = h*.078
        m.profile((x, y, z), [(-.061*h, .013*h), (0, .014*h),
                               (.011*h, .019*h), (.023*h, .011*h)], "Brass", 7)
        d.star(m, (x, y, h-r), r, angle=-.38)

    colors = ("Bulb", "AmberFairy", "PearlFairy", "CopperFairy") if style == "lit" else d.BRIGHTS
    bulbs = pendants = 0
    for j, row in enumerate(tiers[:-1]):
        # Stagger the pendants, leaving a clear brush below the leader.
        hangers = set()
        if j < len(tiers)-2 and (j % 3 != 1 or style == "tinsel"):
            hangers.add((3*j+1) % len(row))
            if j < 3:
                hangers.add((3*j+1+len(row)//2) % len(row))
        for i, (_, p) in enumerate(row):
            x, y, z = p
            if i in hangers:
                r = h*(.028-.012*j/len(tiers))
                d.bauble(m, (x, y, z-1.48*r), r, d.JEWELS[pendants % len(d.JEWELS)], 7)
                pendants += 1
                m.rod((x, y, z-.31*r), p, r*.083, "Brass", 3)
            elif style in ("lights", "lit"):
                r = h*(.012-.0041*j/len(tiers))
                # Recess the socket end into the shoot. No freestanding cable.
                m.bead((x, y, z-.85*r), r, colors[bulbs % 4], 5, depth=1.28*r)
                bulbs += 1
        if style == "tinsel" and j in (1, 5):
            path = []
            for i, (_, p) in enumerate(row):
                q = row[(i+1) % len(row)][1]
                path.append(p)
                path.append(((p[0]+q[0])/2, (p[1]+q[1])/2, (p[2]+q[2])/2-.024*h))
            d.wire(m, path, .004*h, "Tinsel", loop=True)
    m.emit("FestiveTrim", root)


def spruce(asset, size, variant, style=None):
    """Woodland spruce, slim B, leaning storm-broken C or warm lit."""
    height, radius, count = SIZES[size]
    h = height*.9 if style in ("tinsel", "lights") else height
    seed = 317*size+(71, 103, 283, 61)[variant]
    rng = Random(seed)
    lean = (.018, -.013, .145, -.021)[variant]
    first = (.244, .201, .251, .246)[variant]
    exponent = (.94, 1.05, .83, .91)[variant]
    radius *= (1, .775, 1.055, 1)[variant]

    def centre(t):
        return (h*(lean*t*t+.008*sin(6*t)*t), .29*h*lean*t, h*t)

    root = c.new_root(asset)
    trunk, crown = Mesh(), Mesh()
    # Keep extra foliage independent of the branch and snow random streams.
    forest = variant in (1, 2)
    fan_rng = Random(seed+8917) if forest else None
    broken = variant == 2
    foot(trunk, h, radius, centre, seed, broken)
    trunk.emit("WinterTrunk", root)
    angles = []
    for j in range(count):
        n = 7+j % 2 if size == 0 else (9, 8, 7)[j % 3]
        phase = seed+2.4*j+rng.uniform(-.31, .31)
        angles.append([phase+tau*(i+rng.uniform(-.112, .112))/n for i in range(n)])
    loads = snow_loads(angles, seed)
    tiers, levels = [], []
    last = .872 if broken else .929
    for j in range(count):
        f = j/(count-1)
        level = first+(last-first)*(f+.13*f*(1-f))
        span = radius*(1-(.816 if broken else .889)*f)**exponent
        droop = .205+.286*span/radius
        # Shorter trees have more space between skirts. Recess the solid
        # core there to let the pendant sprays overlap its outside edge.
        inner = span*(.499+.043*size)
        if forest:
            inner *= .72
        levels.append((h*level-.83*span*droop, inner))
        levels.append((h*level-.83*span*droop+.018*h, .88*inner))
        row = []
        for i, a in enumerate(angles[j]):
            # Keep a small opening towards the camera for the flared bark.
            window = max(0, -sin(a))**8 if j == 0 else 0
            wind = 1+.13*cos(a) if broken else 1
            length = span*wind*rng.uniform(.879, 1.056)*(1-.21*window)
            if i == (2*j+1) % len(angles[j]) and j % 2:
                length *= .89 if forest else .79
            base = centre(level+rng.uniform(-.022, .022))
            drop = min(length*droop*rng.uniform(.85, 1.15), base[2]-(.092+.048*window)*h)
            load = loads.get((j, i))
            gaps = None
            if forest:
                ring = angles[j]
                gaps = ((a-ring[i-1]) % tau, (ring[(i+1) % len(ring)]-a) % tau)
                # Compensate for the short span on the upright B. Keep
                # the snow well above the hanging underside on every size.
                if load and not broken:
                    load *= (1.19, 1, 1.11)[size]
            hook = bough(crown, rng, base, a, length, drop, size,
                         load, (i+2*j) % 6 == 0, fan_rng, gaps)
            row.append((a, hook))
            if style is None and j < 3 and i == 2:
                r = h*(.017-.001*j)
                d.cone(crown, (hook[0], hook[1], hook[2]-r), r, compact=True)
        if forest:
            step = h*(last-first)/(count-1)
            extra = j % (6 if broken else 3) == 1
            hanging_fans(crown, fan_rng, centre(level-.012), angles[j], span,
                        span*droop, step, extra)
        tiers.append(row)
    levels.append(((.91 if broken else .99)*h, .005*h))
    core(crown, levels, lambda z: centre(z/h)[:2], seed, 10+size*2,
         foliage="SpruceInterior" if forest else "SpruceShadow")
    if broken:
        snapped_leader(crown, centre, h)
    else:
        leader(crown, centre(.865), centre(1), h*.034)
    crown.emit("SnowLadenBoughs", root)
    if style:
        trim(root, tiers, style, height, centre(1))


def distant(asset, size):
    """Three crossed full-height sprigs over a low-cost, opaque skirt."""
    h, r, _ = SIZES[size]
    root = c.new_root(asset)
    m = Mesh()
    m.profile((0, 0, 0), [(0, .056*h), (.081*h, .047*h), (.26*h, .031*h)],
              "BarkSpruce", 6)
    m.stack([[(r*(u*w+.041*z/.074), r*v*w, h*z*(1+.17*u-.11*v))
              for u, v in c.circle(6)]
             for w, z in ((.39, 0), (.47, .018), (.41, .043), (.26, .062), (.09, .074))],
            "Powder")
    levels = [(t*h, .73*span*r) for t, span in
              ((.112, .89), (.22, .8), (.32, .77), (.49, .53),
               (.55, .54), (.72, .29), (.82, .22), (.989, .015))]
    core(m, levels, lambda z: (.018*z*z/h, 0), size+1, 7)
    for i in range(3):
        card(m, (0, 0, .088*h), (.018*h, 0, h), 1.08*r, i*pi/3+.13*size,
             (DEEP, MID, MID)[i], flare=.64)
    # Stagger the windward patches across the opaque crown.
    rng = Random(101+size)
    for i in range(12):
        t = .207+.057*i+rng.uniform(-.016, .016)
        a = 2.38*i+.34*size+rng.uniform(-.29, .29)
        span = r*(1-t)/.84
        deep = h*(.042-.018*t)*(1-.21*sin(a))
        sweep = rng.uniform(-.24, .24)

        def patch(u, v=0, w=0):
            reach = span*(.45+.58*u)
            across = span*(sweep*u+.46*v)
            return (.018*t*t*h+reach*cos(a)-across*sin(a),
                    reach*sin(a)+across*cos(a),
                    t*h-.38*span*u+deep*(w-.33*v*v))

        d.plume(m, patch(0), [patch(.35, u, .94*v) for u, v in c.circle(6)],
                [patch(.77, .80*u, .77*v) for u, v in c.circle(6)],
                patch(1), "Powder")
    m.emit("DistantSpruce", root)
