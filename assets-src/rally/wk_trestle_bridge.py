"""Open 12 m plank deck over five bents. Lamps sit on outboard corbels."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_trestle_bridge"
BUDGET = 14000
TEX_RES = 1024
MANIFEST = {
    "size": [14.037, 12.71, 30],
    "attach": "Deck centre at z=0. Ends at y=+/-15, foundations at z=-10.",
    "animated": {},
    "notes": "Open 12 m plank deck. Five timber bents at 6 m centres. Lamps and swags sit outboard.",
}


BENTS = (-12, -6, 0, 6, 12)
SWAGS = (-15, -9, -3, 3, 9, 15)


def bent(m, y):
    face = -1 if y < 0 else 1
    t = y
    m.box((0, t, -1.12), (13.32, .55, .556), "SpicedOak", 0)
    # The paired king posts bear on a continuous stone sill.
    m.box((0, t, -9.817), (8.861, .812, .366), 'RiverStone', 0)
    m.box((0, t, -6.48), (10.7, .386, .426), "PitchTimber", 0)
    for s in (-1, 1):
        k.puff(m, (s*2.687, t, -9.624), (1.648, .436, .193), t+s, 7)
        m.box((s*4.932, t, -9.68), (1.518, 1.063, .64), "RiverStone", .066)
        k.puff(m, (s*4.932, t, -9.353), (.855, .61, .259), t, 7)
        m.rod((s*4.932, t, -9.46), (s*2.95, t, -1.201), .422, "HoneyPlank", 8, .34)
        m.rod((s*1.181, t, -9.714), (s*1.181, t, -1.21), .28, "PitchTimber", 7)
        m.rod((s*3.578, t, -3.941), (s*5.745, t, -1.36), .25, "SpicedOak", 6)
        # Crossed timbers on opposite sides of each bent.
        offset = t+s*.411
        m.rod((s*4.837, offset, -8.972), (-s*3.108, offset, -1.557),
              .231, "SpicedOak", 6)
        for x, z in ((4.81, -8.92), (4.211, -6.48), (3.046, -1.568)):
            m.box((s*x, t, z), (.886, .923, .47), "SledIron", 0, .089)
            m.rod((s*x, t-.623, z), (s*x, t+.623, z), .137, "Brass", 6)
        m.box((s*5.589, t, -1.117), (.317, .598, .61), "SledIron", 0)
        m.bead((s*5.59, t+face*.325, -1.12), .12, "GoldMetal")
        k.puff(m, (s*6.275, t, -.845), (.428, .398, .254), s+t, 8)


def deck(m):
    m.box((0, 0, -.132), (11.988, 30, .252), "PitchTimber", 0)
    for i in range(60):
        y = (i-29.5)*.5
        wood = ("FirPlank", "HoneyPlank", "WornPlank", "FirPlank", "HoneyPlank")[i%5]
        # Individual tops and end grain. The dark bed below is continuous
        # through all the shadow joints, so omit buried sides and bottoms.
        d.patch(m, [(x, y+v, 0) for x, v in c.rounded(12, .491, 0)], wood, False)
        for s in (-1, 1):
            d.patch(m, [(s*6, y+s*v, h) for v, h in
                        ((-.245, -.25), (.245, -.25), (.245, 0), (-.245, 0))], wood, False)
        if i in (0, 59):
            s = 1 if i else -1
            d.patch(m, [(x*s, y+s*.245, h) for x, h in
                        ((6, -.248), (-6, -.248), (-6, 0), (6, 0))], wood, False)
        for s in (-1, 1):
            # Painted peppermint stripes run through the board ends in pairs.
            if i%6 in (0, 1, 3, 4):
                d.patch(m, [(s*(5.329+u), y+s*v-.32*u, .002)
                            for u, v in c.rounded(.379, .332, 0)],
                        "CranberryWood" if i%6<2 else "Cream", False)
            d.patch(m, [(s*5.611+.071*u, y+.071*v, .003)
                        for u, v in c.circle(4, pi/4)], "SledIron")
    for x in (-5.602, -2.956, 0, 2.956, 5.602):
        m.box((x, 0, -.556), (.503, 30, .607), "PitchTimber" if x else "SpicedOak", 0)
    for s in (-1, 1):
        m.box((s*6.136, 0, -.281), (.634, 30, .288), "CranberryWood", 0)
        for y in BENTS[:-1]:
            for side in (-1, 1):
                a, b = (y+.093, y+5.907) if side < 0 else (y+5.907, y+.093)
                m.rod((s*(4.37+side*.193), a, -7.003), (s*(3.27+side*.193), b, -2.119), .226,
                      "HoneyPlank" if side > 0 else "SpicedOak", 6)
        for y in SWAGS[:-1]:
            for j in range(2):
                t = y+1.51+2.98*j
                k.puff(m, (s*6.378, t, -.113), (.327, 1.441, .293+.103*sin(j*4+y)), t, 10)
                k.fang(m, (s*6.538, t+.094, -.197), .527+.259*cos(j+2*y), .092, j)


def lamps(m):
    for s in (-1, 1):
        for y in (-12, 12):
            x = s*6.548
            m.box((s*5.93, y, -.683), (1.678, .479, .408), "SpicedOak", 0)
            m.rod((s*5.603, y, -.839), (x, y, -.193), .143, "SledIron")
            # Barber-pole paint between the cast ferrules.
            m.stack([[(x+.188*u, y+.188*v, -.756+1.974*j/9+.093*v*(0<j<9))
                      for u, v in c.circle(8)] for j in range(10)],
                    ["CranberryWood" if j%2==0 else "Cream" for j in range(9)])
            for z in (-.312, .903, 1.18):
                m.cyl((x, y, z), .238, .141, "Brass", n=8)
            k.puff(m, (x, y, -.447), (.403, .318, .198), s+y, 8)
            k.lantern(m, (x, y, 1.236), 1.108)
            d.bow(m, (x, y+.183, .807), .459, angle=pi)
            d.sprig(m, (x, y+.148, .811), .539, .37 if s>0 else pi-.37)
        for i, y in enumerate(SWAGS[:-1]):
            a, b = max(-14.35, y), min(14.35, y+6)
            x = s*6.312
            k.festoon(m, (x, a, -.619), (x, b, -.619), 1.26, 7, .134, fir=True)
            for t in ((a, b) if i==4 else (a,)):
                m.rod((s*5.648, t, -.641), (x, t, -.619), .096, "SledIron")
                d.bow(m, (x, t, -.64), .472, angle=s*pi/2)


def build():
    root = c.new_root(ASSET)
    m = k.Mesh()
    deck(m)
    m.emit("PlankDeck", root)
    m = k.Mesh()
    for y in BENTS:
        bent(m, y)
    m.emit("TimberBents", root)
    m = k.Mesh()
    lamps(m)
    m.emit("CoachLightsAndSwags", root)
