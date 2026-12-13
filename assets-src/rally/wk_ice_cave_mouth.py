"""Static glacial arch. Keep |X| <= 7 clear to Z=7 including all pendants."""
from math import pi, cos, sin
import rally_common as c
import rally_deco_kit as d
import wkkit_terrain as k

ASSET = "wk_ice_cave_mouth"
BUDGET = 13800
TEX_RES = 1024
MANIFEST = {
    "size": [19.6, 8, 8],
    "attach": "Road centre, Y=-4 to +4. Twin open lips, travel -Y.",
    "animated": {},
    "notes": "Clear bore 14 m wide by 7 m high. Outer ice and powder reach X = +/-9.8 m.",
}


def roof(m):
    # Flared shoulders and a shallow central vault, behind a translucent lip.
    for shell in (False, True):
        rows = []
        for j in range(37):
            x = (j-18)*.475
            f = x/8.55
            low = 7.385-.266*f*f-.81*max(0, abs(x)-7.125)**2
            low += .055*cos(4*x)+.044*sin(5*x)
            y = 3.5+.126*sin(x*2.51)+.075*cos(x*5)
            brow = min(7.58, low+.31)
            if shell:
                section = [(-y-.172, brow), (-y-.077, low-.011), (-2.5, low-.066),
                           (2.5, low-.066), (y+.077, low-.011), (y+.172, brow),
                           (y-.18, 7.67), (-y+.18, 7.67)]
            else:
                section = [(-y+.1, brow-.012), (-y+.25, low+.084),
                           (y-.25, low+.084), (y-.1, brow-.012),
                           (y-.27, 7.645), (-y+.27, 7.645)]
            rows.append([(x, v, z) for v, z in section])
        m.stack(rows, "CascadeIce" if shell else "BlueIce")
    # Roll the snow blanket over both lips. Station sections close underneath.
    rows = []
    for j in range(53):
        x = (j-26)*.347
        fade = max(.1, 1-(abs(x)/9.08)**12)**.5
        row = []
        for a, b in ((-.83, -.45), (-.973, -.69), (-1, -.33), (-.991, .13),
                     (-.956, .47), (-.87, .66), (-.62, .86), (-.31, .95),
                     (0, 1), (.32, .92), (.61, .86), (.87, .68), (.958, .5),
                     (.995, .12), (1, -.43), (.965, -.69), (.81, -.43)):
            wave = .043*sin(2*x+4*a)+.061*cos(3*x-2*a)+.029*sin(6*x+7*a)
            row.append((x, a*(3.84+wave)*fade, 7.638+fade*(.282*b+wave)))
        rows.append(row)
    m.stack(rows, "Powder")
    for y in (-2.86, -.02, 2.84):
        # Curl each luminous fault down into the pilasters, outside the bore.
        path = [(i*.5, y, 7.218-.129*(i/14)**2) for i in range(-14, 15)]
        for sign in (-1, 1):
            tail = [(sign*x, y, z) for x, z in
                    ((7.206, 7.048), (7.269, 6.743), (7.33, 5.974), (7.59, 5.288))]
            path = tail[::-1]+path if sign < 0 else path+tail
        d.tube(m, path, .056, "Aurora", 6)


def shoulder(m, s):
    # Sloping, fluted abutments. The tightest inside wall stays outside x=7.
    for i in range(6):
        y = (i-2.5)*1.19
        x = s*(8.41+.08*sin(3*i+s))
        rows = []
        for z, r in ((0, 1.22), (.83, 1.13), (3.96, .79), (5.73, .91),
                     (6.86, 1.19), (7.31, 1.16), (7.64, .65)):
            rows.append([(x+s*u*r, y+v*.88, z+.072*cos(3*i+5*u) if z else 0)
                         for u, v in c.circle(9)])
        m.stack(rows, "BlueIce" if i%2 else "DeepIce")
        m.stack([[(s*(7.48+offset+u*r), y+v*r*1.52, z)
                  for u, v in c.circle(8)] for z, r, offset in
                 ((0, .439, .07), (1.12, .35, 0), (4.1, .275, .31),
                  (5.74, .32, .194), (6.92, .342, -.08), (7.46, .286, -.16))],
                "CascadeIce" if i%3 else "MilkIce")
        # Flutes of blue glass wrap the outside of each milk-ice rib.
        # Give the silhouette a narrower waist and a flared, frosted crown.
        m.stack([[(x+s*r*(.809+.446*u), y+.711*v, z)
                  for u, v in c.circle(7, i*.33)] for z, r in
                 ((.26, 1.22), (1.61, 1), (4.337, .751), (5.932, .946),
                  (6.98, 1.147), (7.45, 1.039))], "CascadeIce")
        k.puff(m, (x, y, 7.412), (1.18, .94, .447), i, 10)
        k.puff(m, (x, y, .32), (1.23, .97, .56+.18*cos(i)), i+s, 10)
        m.rod((s*7.283, y, .46), (s*7.636, y, 5.45), .064, "Aurora", 5, .022)
    for end in (-1, 1):
        for i in range(5):
            x = s*(7.767+.354*i)
            y = end*(3.717+.068*sin(i))
            z = 7.51-.192*cos(i*2.21)
            k.fang(m, (x, y, z), 1.39+2.26*cos(i*3.74+s)**2, .315, i,
                   "IceGlass" if i%2 else "MilkIce")
            h = 1.33+1.87*sin(3.79*i+s)**2
            d.crystal(m, (x, y, .24), h, s*(i-2)*.036,
                      "IceVein" if i%2 else "IceGlass")
            d.glint(m, (x, y+end*.248, h*.76+.26), .149)


def lip(m, end):
    for j in range(33):
        x = (j-16)*.436
        h = .335+.296*cos(j*2.69+end)**2
        k.fang(m, (x, end*3.781, 7.647), h, .148+.065*sin(j*3.7)**2,
               j, "IceGlass" if j%3 else "MilkIce")
        if j%3 == 1:
            k.puff(m, (x, end*3.567, 7.644), (.91, .397, .252), j, 8)
    for j in range(4):
        x = (j-2)*3.84
        k.festoon(m, (x, end*4.063, 7.607), (x+3.84, end*4.063, 7.607),
                  .302, 7, .104, warm=True)
    for i in (-2, -1, 0, 1, 2):
        x = i*3.84
        m.rod((x, end*3.26, 7.66), (x, end*4.08, 7.609), .055, "Brass", 5)
        d.bow(m, (x, end*4.088, 7.614), .461, angle=pi if end>0 else 0)
        if abs(i)==2:
            # Ice-blue starburst behind the gilded pendant.
            for j in range(6):
                a = j*pi/3
                for side in (-1, 1):
                    tip = a+side*.821
                    u, z = x+.417*cos(a), 6.044+.417*sin(a)
                    m.rod((u, end*4.094, z), (u+.181*cos(tip), end*4.094,
                                               z+.181*sin(tip)), .041, "MilkIce", 4, .021)
                m.rod((x, end*4.094, 6.044),
                      (x+.579*cos(a), end*4.094, 6.044+.579*sin(a)),
                      .079, "Aurora", 5, .024)
            m.rod((x, end*4.098, 7.47), (x, end*4.098, 6.42), .042, "Brass")
            d.star(m, (x, end*4.102, 6.044), .513, angle=pi if end>0 else 0)


def build():
    m = k.Mesh()
    roof(m)
    for s in (-1, 1):
        shoulder(m, s)
        lip(m, s)
    # Preserve the bore while fitting the outer snow and crystal envelope.
    xs, ys, zs = zip(*m.verts)
    extent = {-1: -min(xs), 1: max(xs)}
    ymax, zmax = max(map(abs, ys)), max(zs)
    def outside(v, extent, limit):
        return v if abs(v) <= 7 else (7+(abs(v)-7)*(limit-7)/(extent-7))*(1 if v>0 else -1)
    m.verts = [(outside(x, extent[1 if x>0 else -1], 9.8), y*4/ymax, max(0, outside(z, zmax, 8)))
               for x, y, z in m.verts]
    # A whole face must be on one side of the rectangular swept clearance.
    for face in m.faces:
        pts = [m.verts[i] for i in face]
        if (min(p[2] for p in pts) < 7 and min(p[0] for p in pts) < 7
                and max(p[0] for p in pts) > -7):
            raise ValueError("Ice arch intrudes into the 14 x 7 m opening")
    m.emit("RimeAndCrystalVault", c.new_root(ASSET))
