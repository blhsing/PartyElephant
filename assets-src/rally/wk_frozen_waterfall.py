"""A plunge frozen in mid-fall. Static rock, ice and suspended Christmas lights."""
from math import pi, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_frozen_waterfall"
BUDGET = 12800
TEX_RES = 1024
MANIFEST = {
    "size": [12, 20, 8],
    "attach": "Ground centre. Face -Y. Pool at front, 12 m across X, rock backing to +Y.",
    "animated": {},
    "notes": "Frozen flumes over white ice cores, underlit plunge pool and two tiers of suspended lights.",
}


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
        cx = x+r*(.32*sin(t*5+seed)+.14*sin(i*2.1+seed))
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
        m.stack(core, "MilkIce")
    m.stack(rows, ("MilkIce", "CascadeIce", "BlueIce", "IceGlass")[seed % 4])
    d.strip(m, vein[::-1], "Aurora" if seed % 5 == 1 else "IceVein")
    return rows


def escarpment(m):
    # Polygonal rear buttress and alternating shale shelves, exposed at both sides.
    rim = [(-5.82, 3.8), (-5.85, 1), (-4.5, -.47), (-2.8, -.19),
           (-.34, .14), (2.6, -.06), (4, -.71), (5.9, .68), (5.77, 3.8)]
    m.stack([[(x*f, y+shift, z) for x, y in rim] for z, f, shift in
             ((0, 1, 0), (8, .96, .05), (14, .99, 0), (18.68, .91, .12))],
            "DuskSlate", smooth=False)
    for s in (-1, 1):
        for i in range(6):
            z = 3.02*i
            x = s*(4.57+.17*sin(i*4+s))
            y = .25+.58*cos(i*2.35+s)
            w = 1.32+.14*cos(i*3.2)
            h = 3.44+.42*sin(4.2*i+s)
            m.stack([[(x+w*f*k.soft(u, .68)+.24*sin(i+t), y+1.62*f*k.soft(v, .63),
                       z+t*h+(.22*sin(j*3.7+i) if t else 0))
                      for j, (u, v) in enumerate(c.circle(9, .19*i))]
                     for f, t in ((.93, 0), (1, .71), (.77, 1))],
                    k.SLATE[(i+s) % 5], smooth=False)
            k.puff(m, (x, y-.56, z+h), (w, 1.52, .57), i+s, 12)
            for j in range(3):
                k.fang(m, (x+.39*(j-1), y-1.88, z+h-.04),
                       1.57+.64*sin(j*4+i), .16+.07*cos(j+i), i+j)
    k.puff(m, (0, 1.94, 18.83), (5.62, 2.16, 1.14), 1, 24, .52)
    for i in range(8):
        k.puff(m, ((i-3.5)*1.28, .03, 18.9+.22*sin(4*i)),
               (1.37, 1.09, .79+.21*cos(i*4)), i, 12)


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
        h = .62+.32*cos(i*2.54)
        k.puff(m, (x, y, .32+.38*h), (.88, .63, h), i, 10)
        d.crystal(m, (x, y-.35, .35), 1.34+.58*cos(i*2.12),
                  x*.154, "IceGlass" if i%2 else "IceVein")
        d.glint(m, (x, y-.47, h+.43), .144)
    for s in (-1, 1):
        k.crag(m, (s*4.79, -1.74, 0), (1.13, 1.31, 1.49), 1+s)


def build():
    m = k.Mesh()
    pool(m)
    escarpment(m)
    # Opaque continuous scalloped back sheet stops dark rock showing through.
    m.stack([[(x, y, z) for y, z in ((.76, .32), (-1.68+q, .32),
              (-1.05+q, 4.73), (-.69+q, 12), (-.48+q, 17.46),
              (.12, 18.91), (.76, 18.91))]
             for j in range(23) for x in [(j-11)*.365] for q in [.17*sin(j*4)]],
            "DeepIce")
    for i in range(17):
        x = (i-8)*.475
        flume(m, x, -.94+.21*sin(i*3.8), 18.91+.26*cos(i*2), .36,
              .48+.094*sin(i*2.2), i)
        spray = flume(m, x+.17, -1.49+.19*cos(i*1.48), 18.84, 8.54+5.3*cos(4.75*i),
                      .304+.084*sin(i), i+21, True)
        k.fang(m, spray[2][6], 2.64+1.23*sin(i*4.2), .187, i, "MilkIce")
        if i%2==0:
            k.fang(m, spray[3][7], 1.71+1.36*sin(i*1.7)**2, .192, i, "IceGlass")
        d.glint(m, spray[3+i%3][6], .13+.09*cos(i*3.26))
    for i in range(9):
        x = (i-4)*.91
        # A broken line of underlit ice at the foot of the plunge.
        h = 1.264+.46*cos(4.94*i)
        m.ball((x, -2.137, .298+h*.5), (.548, .39, h*.582), "Aurora", 7, 3)
    for row, (height, sag) in enumerate(((16.78, 2.06), (10.23, 1.46))):
        posts = [(-5.01, -2.673, height), (.98-row*2, -2.748, height-1.74),
                 (5.01, -2.673, height+.55)]
        for a, b in zip(posts, posts[1:]):
            k.festoon(m, a, b, sag, 10, .133, warm=row == 0)
        for x, y, z in posts:
            m.rod((x, .72, z), (x, y, z), .086, "SledIron")
            d.bow(m, (x, y-.06, z), .513)
            m.rod((x, y-.127, z), (x, y-.127, z-.475), .045, "Brass", 5)
            d.star(m, (x, y-.13, z-.75), .428, angle=0)
    k.fit(m, (-6, -4, 0), (6, 4, 20))
    m.emit("GlacierAndPlungePool", c.new_root(ASSET))
