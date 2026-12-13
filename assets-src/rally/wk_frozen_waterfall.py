"""A plunge frozen in mid-fall. Static rock, ice and suspended Christmas lights."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_frozen_waterfall"
BUDGET = 14500
TEX_RES = 1024
MANIFEST = {
    "size": [12, 20, 8],
    "attach": "Ground centre. Face -Y. Pool at front, 12 m across X, rock backing to +Y.",
    "animated": {},
    "notes": "Frozen flumes over white ice cores, underlit plunge pool and two tiers of suspended lights.",
}


c.define("PolarGlow", "008BEA", .24, glow=1.62)
c.define("SpringGlow", "20CCFF", .19, glow=1.34)


def flume(m, x, y, top, foot, r, seed, short=False):
    """Curl the head over the lip. Alternate milky, glassy and lit flutes."""
    length = top-foot
    path = [(0, .86, .68), (.028, .28, 1), (.082, 0, 1.06),
            (.21, -.09, .92), (.5, -.18, .74), (.78, -.27, .82),
            (.927, -.41, .98), (1, -.72, 1.36)]
    if short:
        path[-3:] = [(.73, -.19, .61), (.89, -.26, .31), (1, -.33, .045)]
    rows, vein = [], []
    for i, (t, offset, width) in enumerate(path):
        cx = x*(.881+.123*t+.178*t**6)+r*(.376*sin(t*5+seed)+.149*sin(i*2.1+seed))
        cy = y+offset
        z = top-t*length
        w = r*width
        rows.append([(cx+u*w, cy+v*w*.87, z) for u, v in c.circle(8)])
        vein.append([(cx+u*w, cy-w*.885, z) for u in (-.13, .13)])
    # Light travels down a pale spine through the clear flumes.
    if seed%4 in (1, 3) and not short:
        core = []
        for row in rows:
            x0, y0, z = [(a+b)*.5 for a, b in zip(row[0], row[4])]
            core.append([(x0+.47*(a-x0), y0+.47*(b-y0), z) for a, b, _ in row[::2]])
        m.stack(core, "SpringGlow" if seed%4==1 else "MilkIce")
    m.stack(rows, ("MilkIce", "CascadeIce", "BlueIce", "IceGlass")[seed % 4])
    d.strip(m, vein[::-1], "Aurora" if seed % 5 == 1 else "IceVein")
    return rows


def escarpment(m):
    # Taper the rock behind the fall. The shoulders end well below the crest,
    # so the water and its frozen white curl form the high point.
    rim = [(-.98, 2.52), (-1, .73), (-.69, -.17), (-.14, -.29),
           (.64, -.38), (1, .96), (.81, 2.49), (.17, 3.36), (-.47, 3.12)]
    m.stack([[(x*w+lean, y+shift, z) for x, y in rim] for z, w, lean, shift in
             ((0, 5.23, 0, 0), (6.51, 4.032, .16, -.07), (11.9, 4.55, -.26, .02),
              (15.68, 3.69, .31, .04), (18.52, 3.23, .027, .103))],
            "DuskSlate", smooth=False)
    for s in (-1, 1):
        for i, (x, y, w, low, high) in enumerate((
                (4.77, -.04, 1.75, 0, 3.21), (4.926, .67, 1.51, 2.47, 6.79),
                (4.27, -.12, 1.52, 5.46, 8.63), (4.73, .482, 1.51, 7.38, 12.61),
                (4.174, .957, 1.43, 11.29, 14.61), (3.477, 1.13, 1.264, 13.38, 17.28))):
            seed = i*4.28+s
            cap = k.buttress(m, s*x, y, low, w, 1.78+.33*sin(seed),
                             high-low+.763*cos(seed), seed, k.SLATE[(i+s)%5],
                             .597+.163*sin(seed), -.396*s)
            for j in range(3):
                k.fang(m, cap[2][8+j], 1.31+.75*sin(j*4+i), .167+.069*cos(j+i), i+j)
    k.puff(m, (0, 1.79, 18.62), (3.79, 1.984, 1.034), 1, 24, .57)
    for i in range(7):
        x = (i-3)*1.08
        k.puff(m, (x, .19, 19.1-.137*x*x+.247*sin(4*i)),
               (1.335, 1.231, .816+.21*cos(i*4)), i, 13)


def pool(m):
    m.profile((0, -1.19, 0), [(0, 2.44), (.17, 2.71), (.33, 2.63)],
              "BlueIce", 36)
    m.verts = [(x*2.05, y*1.24, z) for x, y, z in m.verts]
    # Trapped ripples around the impact hollow, fractured along one radius.
    for j in range(3):
        path = [(r*cos(a), -1.56+.747*r*sin(a), .35) for i in range(23)
                for a in [pi+.136*i] for r in [2.27+j*.66+.094*sin(i*2.4)]]
        d.wire(m, path, .042, "Aurora" if j == 0 else "MilkIce", 4)
    for u in (-1, 1):
        # Forking frost fractures radiate across the exposed pool apron.
        for branch in range(3):
            point = u*(.62+branch*.612)
            path = [(point, -2.72), (point+.314*u, -3.34), (point+.277*u, -3.593),
                    (point+.528*u, -3.811), (point+.614*u, -4.13+.102*branch)]
            d.strip(m, [[(x+s*(.039-.008*i), y, .343) for s in (1, -1)]
                        for i, (x, y) in enumerate(path)], "MilkIce")
            x, y = path[2]
            d.patch(m, [(x-.03, y, .344), (x-u*.235, y-.293, .344),
                        (x+.03, y, .344)], "IceVein")
    for i in range(12):
        x = (i-5.5)*.73
        y = -2.4+.38*cos(i*3.8)
        h = .96+.43*cos(i*2.54)
        k.puff(m, (x, y, .33+.827*h), (.987, .829, h), i, 11)
        k.puff(m, (x+.22, y-.639, .578), (.861, .567, .503), i+.34, 9)
        d.crystal(m, (x, y-.35, .35), 1.943+.741*cos(i*2.12),
                  x*.154, "IceGlass" if i%2 else "IceVein")
        d.glint(m, (x, y-.47, h+.43), .144)
    for s in (-1, 1):
        k.crag(m, (s*4.79, -1.74, 0), (1.13, 1.31, 1.49), 1+s)


def build():
    m = k.Mesh()
    pool(m)
    escarpment(m)
    # Opaque continuous scalloped back sheet stops dark rock showing through.
    m.stack([[(x*(1.19-.017*z), y, z-.083*x*x*(z/19)**5) for y, z in
              ((.76, .32), (-1.864+q, .32), (-1.238+q, 4.73), (-.817+q, 12),
               (-.574+q, 17.46), (.12, 18.91), (.76, 18.91))]
             for j in range(23) for x in [(j-11)*.365] for q in [.17*sin(j*4)]],
            ["PolarGlow" if 3<i<18 else "BlueIce" for i in range(22)])
    for i in range(17):
        x = (i-8)*.475
        crest = 19.018-.103*x*x+.266*cos(i*2)
        flume(m, x, -1.036+.243*sin(i*3.8), crest, .36,
              .584+.16*sin(i*2.2), i)
        spray = flume(m, x+.17, -1.714+.24*cos(i*1.48), crest-.22, 8.54+5.3*cos(4.75*i),
                      .38+.107*sin(i), i+21, True)
        k.fang(m, spray[2][6], 2.64+1.23*sin(i*4.2), .187, i, "MilkIce")
        if i%2==0:
            k.fang(m, spray[3][7], 1.71+1.36*sin(i*1.7)**2, .192, i, "IceGlass")
        d.glint(m, spray[3+i%3][6], .13+.09*cos(i*3.26))
    for i in range(9):
        x = (i-4)*.91
        # A broken line of underlit ice at the foot of the plunge.
        h = 1.264+.46*cos(4.94*i)
        m.ball((x, -2.281, .418+h*.684), (.559, .58, h*.808), "Aurora", 7, 3)
        # Low sprays curl out of the foot of the flume into the foam.
        # Each path starts inside a flute and buries its end in a snow mound.
        for side in (-1, 1):
            high = .49+.27*cos(i*2+side)
            # Rotate the sections with the spray as it crests.
            arc = ((0, -1.824, .689, .286, 0),
                         (.172, -2.367, 1.494, .261, .81), (.316, -2.656, 1.691, .168, 1),
                         (.423, -2.902, 1.277, .113, .64), (.509, -3.004, .679, .069, 0))
            m.stack([[(x+side*dx+r*u, y+r*v*cos(j*pi/4), z+f*high+r*v*sin(j*pi/4))
                      for u, v in c.circle(6)] for j, (dx, y, z, r, f) in enumerate(arc)],
                    "CascadeIce" if side<0 else "IceVein")
    for row, (height, sag) in enumerate(((15.317, 2.04), (9.895, 1.643))):
        posts = [(-4.17-row*.55, -2.93, height), (.98-row*2, -2.984, height-1.28),
                 (4.013+row*.78, -2.93, height+.49)]
        for a, b in zip(posts, posts[1:]):
            k.festoon(m, a, b, sag, 10, .133, warm=row == 0)
        for x, y, z in posts:
            m.rod((x, .72, z), (x, y, z), .086, "SledIron")
            d.bow(m, (x, y-.06, z), .513)
            m.rod((x, y-.127, z), (x, y-.127, z-.475), .045, "Brass", 5)
            d.star(m, (x, y-.13, z-.75), .428, angle=0)
    k.fit(m, (-6, -4, 0), (6, 4, 20))
    m.emit("GlacierAndPlungePool", c.new_root(ASSET))
