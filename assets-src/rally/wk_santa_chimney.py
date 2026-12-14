"""Chimney Express. Soot-black flue over a refrigerated brick viaduct, u91..95."""
from math import sin, cos, pi, tan
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_chimney"
BUDGET = 20500
MANIFEST = {
    "size": [28.53, 62.96, 77.83], "attach": k.ANCHOR, "animated": {},
    "notes": "Y=41..119 (u97.3..100.4). Modelled on the first layout (wkkit_santa.road) and re-laid onto the current road by "
             "wkkit_santa.relay: walls and piers 2.5 m or more outside each road edge, roof 7 m above the road. West side open up to Y=91. "
             "Does not include falling hazard frost (u93.5)."
}
BRICKS = ("NickBrick", "NickBrick", "NickBrickClay", "NickBrick", "NickCinderBrick")
c.define("NickBrick", "AB3D2C", .86, coat=.02)
c.define("NickBrickClay", "D25C38", .83, coat=.03)
c.define("NickCinderBrick", "803132", .87, coat=0)
c.define("NickMortar", "643540", .88, coat=0)
c.define("NickSoot", "231F30", 1, coat=0)
c.define("NickVaultStone", "203962", .56, coat=.2)
c.define("NickBlue", "76D9FF", .27, glow=2.9)
c.define("NickStone", "EBC794", .82, coat=0)


c.define("NickSmoke", "DCE5ED", 1, coat=0, alpha=.29)
c.define("NickHearth", "FF8126", .51, glow=3.9)

# Re-layout onto the current road. The flue stack is one rigid block: it moves with the road at its middle (no shear).
PAD = .3
FLUE_Y = 52.5


def bond(m, p, angle, width, height, rows, columns, seed):
    """Running bond in shallow relief, half bricks at alternate quoins."""
    start = len(m.verts)
    for i in range(rows):
        h = height/rows
        cuts = [0]+[(j+.5*(i % 2)) for j in range(1-i % 2, columns)]+[columns]
        for j, (a, b) in enumerate(zip(cuts, cuts[1:])):
            x = width*((a+b)/columns-1)/2
            w = width*(b-a)/columns-.081
            z = h*(i+.5)
            mat = BRICKS[(j*13+i*7+j*i+seed) % 5]
            d.patch(m, [(x+u*w, -.078, z+v*(h-.082)) for u, v in
                    ((-.5, -.5), (.5, -.5), (.5, .5), (-.5, .5))], mat, False)
    d.turned(m, start, p, angle)


def pier(m, x, y, depth, height, seed, w=2.89):
    z = k.road(y)
    m.box((x, y, z+height/2-1.1), (w, depth, height+2.2), "NickMortar", .078)
    for s in (-1, 1):
        bond(m, (x, y+s*depth/2, z-1.2), pi if s > 0 else 0, w, height+1.2, 4, 2, seed)
        bond(m, (x+s*w/2, y, z-1.2), s*pi/2, depth, height+1.2, 4,
             max(1, round(depth/2)), seed+1)
    for h, width, mat in ((-.17, 1.16, "NickStone"), (.28, .26, "Brass"),
                           (height-.67, .74, "NickStone"), (height-.23, .24, "Brass")):
        m.box((x, y, z+h), (w+.38, depth+.24, width), mat, 0, .16)


def stocking(m, x, y, z, s):
    start = len(m.verts)
    # Felt foot with turned-up contrasting toe and heel.
    mat = "NickPineKnit" if s > 0 else "NickScarletFabric"
    k.oval(m, [(a, 0, h, w, r) for a, h, w, r in (
        (0, -2.83, .69, .52), (0, -2.2, .73, .54), (.1, -.89, .78, .56),
        (0, -.45, .8, .59), (0, -.16, .73, .58))], mat, 12)
    k.oval(m, [(a, 0, h, w, r) for a, h, w, r in (
        (-.78, -2.73, .26, .23), (-.59, -2.73, .46, .54),
        (-.14, -2.71, .57, .76), (.47, -2.64, .58, .75),
        (1.28, -2.48, .53, .66), (1.81, -2.31, .44, .55),
        (2.07, -2.22, .18, .19))], ["NickWool", "NickWool", mat, mat,
                                   "NickWool", "NickWool"], 10, axis="X")
    m.box((0, 0, -.32), (1.92, 1.32, .84), "NickWool", .18, .38)
    m.ring((-.52, 0, .23), .31, .093, "NickGilt", n=10, sides=5)
    m.glint((.03, -.561, -1.53), .56, "Gold", points=5)
    for i in range(start, len(m.verts)):
        a, b, h = m.verts[i]
        m.verts[i] = x-s*a, y+b, z+h
    if s > 0:
        for j in range(len(m.faces)-1, -1, -1):
            if m.faces[j][0] < start:
                break
            m.faces[j] = m.faces[j][::-1]


def flue(root):
    m = Mesh()
    # Black recessed throat, sandstone shoulders and a hollow rolled cap.
    m.box((0, 52.5, 27.61), (22.9, 15, 9.98), "NickMortar", .12)
    # Corbel the level flue into the descending roof.
    m.stack([[(x, y, z) for x, z in ((-11.41, k.road(y)+8.22),
             (11.41, k.road(y)+8.22), (11.41, 23.55), (-11.41, 23.55))]
             for y in (45, 48, 52, 56, 60)], "NickCinderBrick", smooth=False)
    for s in (-1, 1):
        bond(m, (0, 52.5+7.5*s, 22.65), pi if s > 0 else 0, 22.86, 9.88, 8, 9, 0)
        bond(m, (s*11.45, 52.5, 22.65), s*pi/2, 15, 9.88, 8, 6, 2)
    for z, w, a, h, mat in ((23.1, 23.68, 15.7, .88, "NickStone"),
                             (23.64, 23.35, 15.52, .18, "Brass"),
                             (32.18, 23.5, 15.7, .65, "NickCinderBrick"),
                             (32.62, 24.3, 16.4, .37, "NickStone")):
        m.box((0, 52.5, z), (w, a, h), mat, .092, .27)
    # Rusticated shoulders step back to a narrower, much taller shaft.
    m.stack([[(x,52.5+y,z) for x,y in c.rounded(w,a,.27)]
             for z,w,a in ((32.65,23.88,16.24),(33.09,23.42,15.68),
                           (34.59,17.54,12.28),(35.14,17.54,12.28))],
            ["NickCinderBrick","NickStone","NickCinderBrick"])
    m.box((0,52.5,41.66), (16.62,11.72,13.26), "NickMortar", .08)
    for s in (-1,1):
        bond(m,(0,52.5+s*5.86,35.05),pi if s>0 else 0,16.6,13.22,10,6,1)
        bond(m,(s*8.31,52.5,35.05),s*pi/2,11.68,13.22,10,4,3)
    for z,w,a,mat in ((35.21,17.22,12.16,"NickCinderBrick"),(46.85,17.14,12.13,"NickStone"),
                      (47.46,18.38,12.85,"NickCinderBrick"),(48.07,19.51,13.43,"NickBrick")):
        m.box((0,52.5,z), (w,a,.63), mat, .084)
    start = len(m.verts)
    m.stack([[(x, 52.5+y, z) for x, y in c.rounded(w, a, .62, 2)]
             for z, w, a in ((32.69, 24, 16.2), (33.17, 25.14, 17.46),
                             (34.67, 25.14, 17.46), (34.9, 24.73, 17.21),
                             (34.9, 18.92, 11), (34.23, 18.47, 10.55),
                             (32.69, 18.47, 10.55))],
            ["NickCinderBrick", "NickBrick", "NickBrick", "NickSoot", "NickSoot",
             "NickSoot", "NickSoot"], loop=True)
    m.box((0, 52.5, 32.83), (18.78, 10.97, .14), "NickSoot", 0)
    rim = c.rounded(22.54, 14.64, .97, 3)
    # Uneven snow saddles around the open stack, with black scorch drips.
    rows = []
    for x, y in rim:
        length = max(abs(x)/11.27, abs(y)/7.32)
        rows.append([(x*(1+a/11.27/length), 52.5+y*(1+a/7.32/length), z)
                     for a, z in ((-1.13, 34.72), (1.29, 34.41), (1.61, 34.96),
                                  (1.27, 35.54), (.48, 35.79), (-.73, 35.58),
                                  (-1.32, 35.02))])
    m.stack(rows, "Powder", loop=True)
    for s in (-1, 1):
        for i in range(11):
            x = (i-5)*2.2
            k.powder(m,(x,52.5+s*7.96,35.07),(1.94,1.52,1.19+.31*sin(i*4)),i,8)
            y = 52.5+s*8.74
            d.jewel(m, (x, y, 34.64-1.15*abs(sin(i*2.34))),
                    [(x+u*.31, y+v*.29, 34.73) for u, v in c.circle(5)],
                    (x, y, 35.27), "IceGlass", False)
            x += .19
            d.patch(m, [(x-.61, y, 34.74), (x+.33, y, 34.74),
                        (x+.24, y, 34.13), (x, y, 33.33+.51*cos(i)),
                        (x-.14, y, 33.95)], "NickSoot")
    for s in (-1,1):
        for i in range(4):
            k.powder(m,(s*11.56,47.5+3.43*i,35.08),(1.78,2.56,1.25+.27*cos(i)),i,8)
    for j in range(start,len(m.verts)):
        x,y,z = m.verts[j]
        m.verts[j] = (.846*x,52.5+.867*(y-52.5),z+15.57)
    k.relay(m, PAD, yref=FLUE_Y)
    m.emit("RunningBondAndSnowCap", root)
    smoke = Mesh()
    for i,(x,y,z,r) in enumerate(((0,52,50.56,3.74),(-1,52.46,54.47,3.08),
            (-3.8,53.65,56.86,3.26),(-7.14,54.07,58.63,2.87),
            (-10.84,55.44,59.86,2.18),(-14.28,56.64,61.78,1.23))):
        smoke.ball((x,y,z),(r*1.19,r,r*.96),"NickSmoke",9,4)
        if i<4:
            smoke.ball((x+r*.68,y-.46*r,z+.36*r),(.79*r,.84*r,.67*r),"NickSmoke",8,3)
    k.relay(smoke, PAD, yref=FLUE_Y)
    smoke.emit("HearthSmoke",root)

    m = Mesh()
    # Voussoirs on a projecting elliptical entry. Spring above the piers
    # and keep at least seven metres over the full driving width.
    for i in range(19):
        a,b = (i+.023)*pi/19,(i+.977)*pi/19
        height = 6.29 if i==9 else 5.88
        m.stack([[(w*cos(t),y,20.99+h*sin(t)) for w,h,t in
                 ((8.69,4.31,a),(10.9,height,a),(10.9,height,b),(8.69,4.31,b))]
                 for y in (41.76 if i==9 else 42.07,45.16)],
                "NickStone" if i==9 else BRICKS[i%5],caps=False)
    for w,h,r,mat in ((8.69,4.24,.175,"NickGilt"),(10.95,5.92,.235,"NickStone")):
        d.tube(m,[(w*cos(i*pi/24),42.03,20.99+h*sin(i*pi/24))
                 for i in range(25)],r,mat,6)
    for s in (-1, 1):
        m.box((s*10.04,43.55,17.18),(2.79,3.11,7.84),"NickBrick",.167)
        m.box((s*10.04,43.58,20.84),(3.37,3.53,.65),"NickStone",.145)
        for i in range(3):
            k.powder(m,(s*(9.93-i*1.35),42.64,23.39+1.13*i),(1.57,1.08,.88),i,8)
        pier(m, s*10, 47.63, 5.21, 8.39, 1)
        # Massive chimney breasts down to grade, terminating before the mill.
        m.box((s*10.02,52.52,6.56),(3.02,14.91,13.12),"NickCinderBrick",.14)
        m.box((s*10.32,55.13,17.58),(2.34,9.82,10.65),"NickMortar",.08)
        bond(m,(s*11.49,55.13,12.34),s*pi/2,9.82,10.55,8,4,2)
        bond(m,(s*10.02,45.06,0),0,2.98,12.86,8,1,2)
        m.box((s*10.02,52.52,12.52),(3.33,15.25,.77),"NickStone",.12)
        d.lantern(m, (s*10.04, 40.39, 15.76), 3.63, "NickPane")
        k.powder(m,(s*10.04,40.39,19.24),(1.51,1.47,.84),s)
        m.box((s*10.04, 41.24, 15.51), (2.5, 3.4, .56), "CastIron", .078)
        m.holly((s*10.04, 41.63, 20.91), 1.21)
        k.swag(m, (s*5.82, 44.36, 31.46), 10.62, 1.98, .41, 9)
        for i, x in enumerate((4.34, 8.67)):
            z = 28.76+.43*i
            m.rod((s*x, 44.96, z+.27), (s*x, 43.64, z+.27), .147, "Brass")
            stocking(m, s*x, 44.06, z, s*(-1)**i)
    m.box((0,44.16,29.44),(23.27,1.87,.47),"NickStone",.12)
    d.wreath(m, (0, 42.25, 29.38), 3.04, 16)
    d.star(m, (0, 41.94, 29.43), 1.91, angle=0)
    m.rod((0,42.49,29.36),(0,44.96,29.36),.24,"Brass")
    k.relay(m, PAD, yref=FLUE_Y)
    m.emit("MantelAndStockings", root)


# Block capitals on a 6 by 9 grid. P and R have open bowls joined to a
# separate stem so the counters stay cut through without curves or fonts.
GLYPHS = {
    "C": [(6,9),(1,9),(0,8),(0,1),(1,0),(6,0),(6,1.6),(1.6,1.6),
          (1.6,7.4),(6,7.4)],
    "H": [(0,0),(1.6,0),(1.6,3.8),(4.4,3.8),(4.4,0),(6,0),(6,9),
          (4.4,9),(4.4,5.4),(1.6,5.4),(1.6,9),(0,9)],
    "I": [(0,0),(4,0),(4,1.5),(2.8,1.5),(2.8,7.5),(4,7.5),(4,9),
          (0,9),(0,7.5),(1.2,7.5),(1.2,1.5),(0,1.5)],
    "M": [(0,0),(1.6,0),(1.6,5.9),(3.1,2.7),(3.9,2.7),(5.4,5.9),
          (5.4,0),(7,0),(7,9),(5.2,9),(3.5,5.4),(1.8,9),(0,9)],
    "N": [(0,0),(1.6,0),(1.6,5.53),(4.5,0),(6,0),(6,9),(4.4,9),
          (4.4,3.46),(1.5,9),(0,9)],
    "E": [(0,0),(6,0),(6,1.6),(1.6,1.6),(1.6,3.8),(5.3,3.8),
          (5.3,5.3),(1.6,5.3),(1.6,7.4),(6,7.4),(6,9),(0,9)],
    "Y": [(0,9),(1.8,9),(3.15,5.66),(4.5,9),(6.3,9),(3.95,3.81),
          (3.95,0),(2.35,0),(2.35,3.81)],
    "X": [(0,0),(1.85,0),(3.05,2.99),(4.34,0),(6.2,0),(4.04,4.53),
          (6.12,9),(4.32,9),(3.08,6.11),(1.84,9),(0,9),(2.13,4.53)],
    "P": [(1.6,9),(5,9),(6,8),(6,4.6),(5,3.6),(1.6,3.6),
          (1.6,5.2),(4.4,5.2),(4.4,7.4),(1.6,7.4)],
    "R": [(1.6,9),(5,9),(6,8),(6,4.6),(4.51,3.6),(6.31,0),(4.49,0),
          (2.72,3.6),(1.6,3.6),(1.6,5.2),(4.4,5.2),(4.4,7.4),(1.6,7.4)],
    "S": [(6,9),(1,9),(0,8),(0,4.84),(1,3.84),(4.4,3.84),(4.4,1.6),
          (0,1.6),(0,0),(5,0),(6,1),(6,4.39),(5,5.39),(1.6,5.39),
          (1.6,7.4),(6,7.4)]
}


def nameplate(root):
    m = Mesh()
    c.define("NickSignEnamel","063A39",.27,metal=.26,coat=.84)
    c.define("NickSignLamp","FFF0B8",.29,glow=1.76)
    # Slightly proud of the stone cornice, above the wreath and mantel.
    for x in (-7.71,7.71):
        m.box((x,44.98,34.02),(.62,4.24,2.64),"CastIron",.114)
    for y,w,h,mat in ((43.14,22.16,3.59,"NickGilt"),
                      (42.91,21.72,3.16,"NickSignEnamel")):
        m.stack([[(a,b,34.25+z) for a,z in c.rounded(w,h,.58,3)]
                 for b in (y+.32,y-.31)],mat,caps=False)
    word = "CHIMNEY EXPRESS"
    step = .174
    widths = [max(p[0] for p in GLYPHS[ch]) if ch!=" " else 4.1 for ch in word]
    left = -.5*step*(sum(widths)+1.47*(len(word)-1))
    for ch,width in zip(word,widths):
        if ch!=" ":
            shapes = [GLYPHS[ch]]
            if ch in "PR":
                shapes.append([(0,0),(1.6,0),(1.6,9),(0,9)])
            for poly in shapes:
                m.stack([[(left+step*x,y,33.31+.21*z) for x,z in poly]
                         for y in (42.43,42.65)],"NickSignLamp",caps=False)
        left += step*(width+1.47)
    for side in (-1,1):
        m.glint((10.11*side,42.51,34.25),.49,"Glow",points=5)
    for i in range(11):
        k.powder(m,((i-5)*1.92,43.02,35.94+.09*sin(i*4)),
                 (1.43,.83,.54+.24*cos(i*2)),i,8)
    k.relay(m, PAD, yref=FLUE_Y)
    m.emit("ChimneyExpress",root)


def passage(root):
    m = Mesh()
    # Recessed fire basket on the upstream jamb of the mill opening.
    m.box((-10.22,54.76,17.12),(2.46,2.29,5.84),"NickSoot",.17)
    m.box((-8.96,54.62,16.94),(.19,2.78,4.51),"NickHearth",.063)
    for i in range(5):
        y = 53.69+.47*i
        d.flame(m,(-8.76,y,15.07),2.19+.77*sin(i*4.4))
        m.rod((-8.32,y,14.7),(-8.32,y,16.31),.077,"CastIron",5)
    m.box((-8.38,54.7,16.22),(.227,2.92,.14),"Brass",.026)
    # Broad open bays along the tunnel, with the entire fork exposed.
    # One continuous solid brick wall (no pillar rows) on the east side the whole way, west side only once past the fork.
    step = 10.0
    for s, y0, y1 in ((1, 58.0, 119.0), (-1, 91.0, 119.0)):
        n = int(round((y1-y0)/step))
        for i in range(n):
            y = y0+step*(i+.5)
            pier(m, s*10.2, y, step, 8.27, int(y)+i, 3.74)
            z = k.road(y)
            m.box((s*10.2,y,(z-1.17)/2),(3.74,step+.1,z-1.17),"NickBrick",.14)
            if i % 2 == 0:
                path = [(s*(10.2-1.9),y+v,z+.94+i*.0) for v in (-step/2+.8, 0, step/2-.8)]
                for j, p in enumerate(path):
                    m.bead(p, .233, d.LIGHTS[(j+i) % 4], 6)
    k.relay(m, PAD)
    m.emit("FluePiers", root)

    m = Mesh()
    ys = sorted(set([45+2*i for i in range(36)]+[60, 78.667, 97.333, 116]))
    # A curved snow-covered roof with exposed eaves and recessed blue lining.
    for profile, mat in (
            (((-11.52,5.93),(-8.49,7.19),(8.49,7.19),(11.52,5.93),
              (11.52,8.37),(8.03,10.16),(4.13,11.17),(0,11.43),
              (-4.13,11.17),(-8.03,10.16),(-11.52,8.37)), "NickCinderBrick"),
            (((-8.71,7.12),(8.71,7.12),(8.71,7.41),(-8.71,7.41)), "NickVaultStone")):
        m.stack([[(x,y,z) for x,z in profile] for y in ys],mat,caps=False)
    # Rolled eaves with a curled-under lip. Deep, irregular pillows
    # settle against the crown and slouch down beside the icicles.
    section = [(0,11.17),(8.11,9.71),(10.96,7.97),(11.52,7.51),
               (12.03,7.82),(12.31,8.44),(12.14,9.19),(11.54,9.83),
               (8.56,11.26),(4.12,12.46),(0,12.85)]
    roof = section+[(-x,z) for x,z in section[-2:0:-1]]
    loads = []
    for y in ys:
        if y<59:
            continue
        loads.append([(x*(1+.023*sin(.63*y+.19*x)),y,
                       z+.293*sin(y*.53+x*.35)+.118*sin(y*.96-.76*x))
                      for x,z in roof])
    m.stack(loads,"Powder")
    for s in (-1,1):
        for i in range(9):
            k.powder(m,(s*10.87,62.5+6.17*i,9.46+.26*sin(i)),
                     (1.86,4.16,1.36+.48*cos(i*3.7+s)),i,8)
    for i in range(6):
        k.powder(m,(3.71*sin(i*4),65+9.06*i,12.21),
                 (4.18,6.28,1.53+.46*cos(i*7)),i,9)
    for s in (-1,1):
        for y in (49,56,62,69,76,84,92,99,106,113):
            if s<0 and 55<y<89:
                continue
            section = [(s*x,z) for x,z in ((8.43,7.07),(8.68,6.31),(9.03,4.66),
                       (10.01,4.66),(11.48,6.56),(11.48,8.04),(8.43,7.91))]
            m.prism(section,y-.53,y+.53,"NickStone")
            m.rod((s*8.49,y,7.09),(s*9.02,y,4.84),.134,"NickBlue",5)
    for s in (-1, 1):
        for x in (3.9, 7.74):
            d.strip(m, [[(s*x+a, y, 7.066) for a in (-.135, .135)] for y in ys], "NickBlue")
        d.wire(m, [(s*11.41, y, 6.12) for y in ys], .34, "Brass", 6)
        for i in range(27):
            y = 46.6+i*2.56
            x = s*(11.49+.28*sin(i*3))
            h = .82+1.05*abs(sin(7*i))
            d.jewel(m, (x+.126, y, 6.18-h), [(x+u*.257, y+v*.298, 6.11)
                    for u, v in c.circle(5)], (x, y, 6.54), "IceGlass")
    for i in range(12):
        y = 46.5+6.18*i
        m.box((0, y, 7.24), (17.57, .88, .46), "CastIron", .05)
        for x in (-5.83, 0, 5.83):
            d.patch(m, [(x+u, y+v, 7.001) for u, v in
                     ((-1.43, .19), (1.43, .19), (1.43, -.19), (-1.43, -.19))],
                    "NickBlue" if (i+round(x/5.83)) % 3 else "Lamp")
    # (The first layout banked this stretch; the current road under the roof is level across, so the roof is too.)
    for i, (x, y, z) in enumerate(m.verts):
        m.verts[i] = x, y, z+k.road(y)
    k.relay(m, PAD)
    m.emit("BlueSoffitAndIce", root)


def build():
    root = c.new_root(ASSET)
    flue(root)
    nameplate(root)
    passage(root)
