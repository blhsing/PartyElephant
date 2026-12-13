"""Nick straddles the leap. Round belly, coat and beard share the arch above the karts."""
from math import sin, cos, pi
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_body"
BUDGET = 17200
MANIFEST = {
    "size": [31.47, 42.99, 27.87], "attach": k.ANCHOR, "animated": {},
    "notes": "Belly and scenic pit included. SnowBowl has a 16 x 13 m hollow below the jump and is non-drivable. Hat crown at 43 m. Keep belt and buckle separate."
}
c.define("NickPeach", "FFB182", .58, coat=.09)
c.define("NickRose", "FF7467", .51, coat=.14)
c.define("NickNose", "FA6356", .36, coat=.39)
c.define("NickEye", "24152D", .17, coat=1)
c.define("NickLip", "601E32", .54, coat=.08)


c.define("NickLiningFabric", "84213A", .76, coat=.06)
c.define("NickNightSnow", "22436B", .96, coat=0)


def coat(root):
    m = Mesh()
    # Sagittal sections. The front is fullest just above the waist, the back
    # rolls up under the shoulder blades. The bottom rises ONLY over the leap.
    rows = []
    for x, front, rear, low, crown in (
            (0, 12.12, 12.61, 25.58, 32.28), (3.11,12.03,12.43,25.58,32.16),
            (5.97,11.94,12.18,25.45,31.68), (7.71,11.88,11.97,25.24,31.19),
            (8.21,11.88,11.93,25.06,30.96), (8.46,11.89,11.86,24.43,30.81),
            (8.57,11.92,11.81,22.54,30.72), (8.62,11.97,11.77,16.11,30.61),
            (8.91,12.01,11.66,14.78,30.41), (9.48,11.95,11.48,14.21,30.15),
            (10.74,11.56,10.95,13.98,29.46), (11.99,10.58,9.91,13.93,28.21),
            (13.06,8.89,8.47,13.98,26.75), (14.06,6.18,6.37,14.13,24.63),
            (14.72,3.28,3.92,14.65,22.54), (14.94,1.45,2.18,15.26,21.04)):
        row = []
        for a, h in ((-.18,1),(-.39,.986),(-.59,.934),(-.76,.843),(-.91,.705),
                     (-.985,.559),(-1,.445),(-.957,.346),(-.877,.248),
                     (-.871,.155),(-.904,.081),(-.794,.023),(-.62,0),
                     (-.27,0),(.16,0),(.58,.013),(.78,.045),(.89,.119),
                     (.882,.211),(.928,.331),(.991,.487),(1,.612),
                     (.952,.728),(.839,.835),(.674,.911),(.43,.965),(.16,.993)):
            y = a*(front if a < 0 else rear)
            # Shorter arch depth over the road and a forward-leaning yoke.
            blend = min(1,max(0,(low-15)/9))
            y *= 1-blend*(.06+.06*h)
            y -= 1.13*h**4
            z = low+(crown-low)*h
            row.append((x,y,z))
        rows.append(row)
    rows = [[(-x,y,z) for x,y,z in row] for row in rows[:0:-1]]+rows
    m.stack(rows,"NickScarletFabric")
    for i in range(len(rows)-1):
        for j in range(9,18):
            m.colors[i*len(rows[0])+j] = "NickLiningFabric" if 7<=i<=22 else "NickCrimsonFabric"
    # The exposed throat and standing collar support a smaller upright head.
    k.oval(m, [(0, -2, z, w, r) for z, w, r in (
        (30.02, 4.66, 4.23), (31.84, 3.9, 3.96), (34, 3.38, 3.3))], "NickPeach")
    k.oval(m, [(0, -1.9, z, w, r) for z, w, r in (
        (30.08, 6.48, 5.89), (31.34, 6.08, 5.49), (32.25, 5.43, 4.97),
        (32.76, 5.22, 4.54))], ["NickFoldFabric", "NickCrimsonFabric", "NickWool"], 24)
    for s in (-1, 1):
        k.oval(m, [(11.59*s, y, z, w, h) for y, z, w, h in (
            (3, 9.61, 2.34, 4.22), (3, 11.1, 2.57, 4.88), (2, 12.5, 2.85, 5.55),
            (1, 13.02, 2.57, 5.82), (0, 14.87, 2.92, 7.97))], "NickCrimsonFabric", 16, .04)
        # The boot socks cover the front. Continue their knitted turnback
        # across the small exposed triangle of trouser behind the ankle.
        k.oval(m,[(11.59*s,y,z,w,h) for y,z,w,h in (
            (1.57,12.96,2.73,6.28),(.93,13.44,2.91,6.91),
            (.68,13.68,2.98,7.08),(.51,13.96,2.93,7.22),
            (.41,14.29,2.82,7.42))],
            ["NickPineKnit","NickIvoryFur","NickCrimsonFabric","NickIvoryFur"],20)
        # Princess seams follow the convex front instead of a flat overlay.
        for x,scale in ((11.92,10.73),(12.59,9.85)):
            d.strip(m,[[(s*(x+a*w),-scale*f,z) for a in (-1,1)]
                    for z,f,w in ((15,.91,.27),(17,.91,.41),(19,.99,.16),
                                  (21,1.03,.35),(23,.98,.44),(25,.81,.08))],
                    "NickCrimsonFabric")
        lapel = [(s*x, y, z) for x, y, z in (
            (9.15,-9.79,14.55), (9.03,-10.84,16.43), (9.09,-11.21,18.8),
            (9.02,-11.94,21.72), (9.13,-11.54,23.64), (8.73,-10.71,25.51),
            (7.19,-10.05,26.66), (4.95,-9.31,28.47), (3.09,-8.54,30.45))]
        d.tube(m, lapel, .724, "NickWool", 8)
        for j, (a, b) in enumerate(zip(lapel, lapel[1:])):
            for t in (0, .5):
                p = tuple(v+t*(w-v) for v, w in zip(a, b))
                m.ball(p, (.87+.095*sin(4*j+t), .84, 1.03), "NickIvoryFur", 7, 3)
        for i in range(6):
            m.ball((s*(9.21+i*.94), -9.64+.31*i+.126*i*i, 14.54+.18*sin(i*3)),
                   (.91, .96, 1.02), "NickWool", 8, 3)
        # Welted sash bends around the barrel, with cast halves facing the driver.
        belt = [(s*x, y, 18.75) for x, y in (
            (8.32, -11.18), (10.74, -11.12), (13.09, -10.49), (14.26, -8.88),
            (14.89, -5.04), (15.01, .14), (14.84, 6.3), (14.14, 10.32),
            (12.84, 12.03), (8.78, 12.47))]
        stations = []
        stitching = []
        for i,(x,y,z) in enumerate(belt):
            a,b = belt[max(0,i-1)],belt[min(i+1,len(belt)-1)]
            dx,dy = b[0]-a[0], b[1]-a[1]
            length = (dx*dx+dy*dy)**.5
            nx,ny = s*dy/length,-s*dx/length
            stations.append([(x+nx*u,y+ny*u,z+h) for u,h in c.rounded(.52,3.68,.19)])
            stitching.append((x+.26*nx,y+.26*ny,z))
        m.stack(stations,"NickPatent")
        for h in (-1.5, 1.5):
            d.wire(m, [(x,y,z+h) for x,y,z in stitching], .084, "NickLinenCord", 5)
        for j in range(3,9):
            x,y,z = stitching[j]
            m.ball((x,y,z),(.29,.37,.37),"NickGilt",8,3)
        for i in range(16):
            t = -1.36+2.87*i/15
            m.ball((s*(10.01+4.54*cos(t)),9.47*sin(t),14.78+.24*cos(i*2.7)),
                   (1.01,1.47,1.14),"NickIvoryFur",7,3)
        # Shape the waist at the back, finishing both halves against the lining.
        m.box((s*10.68,11.45,18.75),(4.82,.74,3.61),"NickPatent",.29)
        for z in (17.32,20.19):
            m.rod((s*8.54,11.82,z),(s*12.65,11.82,z),.078,"NickLinenCord",5)
        m.box((s*10.66, -10.84, 18.75), (4.82, .93, 3.77), "NickPatent", .21)
        path = [(s*(10.65+x), -11.48, 18.75+z) for x, z in c.rounded(4.25, 3.29, .58, 3)]
        m.sweep(path, c.rounded(.64, .54, .13), "NickGilt", True)
        m.rod((s*8.5, -11.84, 18.75), (s*11.34, -11.84, 18.75), .22, "Tinsel", 8)
        m.ring((s*11.38, -11.54, 18.75), .49, .139, "Brass", n=12, sides=5)
        for x, y, z in ((10.91, -11.52, 22.05), (10.61, -10.91, 24.22),
                        (9.92, -9.83, 26.55), (6.96, -9.46, 28.44)):
            m.ball((s*x, y, z), (.69, .36, .69), "NickGilt", 10, 4)
            m.ring((s*x, y-.25, z), .48, .073, "Brass", n=8, sides=4)
            m.glint((s*x, y-.35, z), .37, "Gold", points=5)
        # Sleeve heads sweep down and out to turned-back fur cuffs.
        k.oval(m,[(s*(x-.97),y,z,w*.93,h) for x,y,z,w,h in (
            (13.67,-2.34,20.86,1.96,2.56),(13.59,-2.57,21.89,2.29,3.12),
            (13.44,-2.72,22.49,2.49,3.33),(13.4,-2.84,22.83,2.76,3.61),
            (13.22,-2.92,23.74,2.86,3.75),(13.11,-2.92,24.06,2.49,3.32),
            (13.02,-2.91,24.41,2.94,3.92),(12.76,-2.91,25.46,3.11,4.26),
            (12.47,-2.87,25.84,2.8,3.92),(12.24,-2.74,26.22,3.36,4.76),
            (11.83,-2.41,27.48,3.55,5.03),(11.37,-2.25,28.7,3.42,4.87),
            (10.43,-2.12,29.87,3.12,4.41),(9.25,-2.09,30.86,2.89,3.52),
            (8.49,-2.11,31.46,1.52,2.14))],
            ["NickWool","NickGilt","NickFoldFabric","NickScarletFabric",
             "NickCrimsonFabric","NickFoldFabric","NickScarletFabric","NickCrimsonFabric",
             "NickFoldFabric"]+["NickScarletFabric"]*5,16,.028)
        k.fur(m,(s*12.62,-2.47,21.6),2.09,2.84,.968,12)
        k.powder(m,(s*9.13,-2.34,30.74),(3.2,4.06,1.35),s,12)
        for i in range(4):
            k.powder(m,(s*(7.5+1.33*i),-5.06+.38*abs(i-1),30.49-.34*abs(i-1)),
                     (1.32,1.63,1.04),i,8)
    m.emit("RoundBellyAndGreatcoat", root)
    m = Mesh()
    path = [(-10.5, -10.26, 20.43), (-9.26, -10.94, 22.94),
            (-8.1, -10.84, 25.1), (-5.64, -10.31, 26.46), (-2.7, -9.88, 27.42),
            (.2, -9.41, 28.54), (3.19, -8.74, 29.37), (6.26, -7.86, 30.35),
            (8.09, -6.84, 31.18), (8.72, -4.51, 31.97)]
    m.sweep(path, c.rounded(1.96, .31, .09), "NickHide")
    for offset in (-.77, .77):
        m.sweep(path, [(u*.05+offset, v*.064-.146) for u, v in c.circle(5)], "NickLinenCord")
    m.ring((-6.31, -10.73, 26.14), .94, .161, "NickGilt", n=16)
    d.star(m, (-6.31, -10.94, 26.14), .83, angle=0)
    # Rear harness crosses the back from the shoulder to the waist.
    back = [(x,y,z) for x,y,z in ((8.6,-3,32.06),(8.38,.1,31.82),(7.11,3.91,31.28),
           (5.4,6.68,30.67),(2.86,8.92,30.02),(.29,10.37,29.33),
           (-3.6,10.94,28.46),(-7.58,11.02,27.35),(-9.33,11.17,25.46),
           (-10.82,11.22,23),(-11.15,10.84,20.13))]
    m.stack([[(x+a,y+b*sin(t),z+b*cos(t)) for a,b in c.rounded(2.23,.34,.08)]
             for (x,y,z),t in zip(back,(0,.15,.36,.76,1,1.26,1.52,1.6,1.62,1.72,1.74))],
            "NickHide")
    m.ring((-8.48,11.37,26.47),1.07,.191,"NickGilt",n=14)
    # Rear lapels fold down the back of the coat, curling in to the belt.
    for side in (-1,1):
        fold = [(side*x,y,z) for x,y,z in (
            (4.19,3.22,31.81),(5.58,5.37,31.23),(6.97,7.79,30.21),
            (7.91,9.84,28.88),(8.65,11.37,27.19),(9.02,11.8,25.55),
            (9.13,11.73,23.67),(9.52,11.51,21.89),(9.56,11.39,20.45))]
        d.tube(m,fold,.818,"NickWool",8)
        for i,(p,q) in enumerate(zip(fold,fold[1:])):
            for t in (0,.5):
                centre = tuple(a+t*(b-a) for a,b in zip(p,q))
                m.ball(centre,(1.02+.089*sin(4*i+t),1.08,1.14),"NickIvoryFur",8,3)
    m.emit("SackHarness", root)
    leap(root)


def leap(root):
    m = Mesh()
    for s in (-1,1):
        # Warm lining and a fur band framing the lit sides of the void.
        m.stack([[(s*x,y,z) for x,z in ((8.36,12.9),(8.29,17.9),(8.39,23.88),
                  (8.79,25.36),(9.46,24.78),(9.58,13.14))]
                 for y in (-7.42,-3.28,1,5.81,9.26)],"NickLiningFabric")
        for z in (14.25,23.91):
            d.wire(m,[(s*8.55,y,z+.19*sin(y)) for y in range(-7,10,2)],
                   .419,"NickIvoryFur",7)
        for i in range(4):
            y = -6.5+i*4.89
            p = (s*8.49,y,20.89+.38*sin(y))
            m.profile(p,[(-.96,.26),(-.78,.44),(-.65,.416),(.56,.42),(.69,.462),
                      (.89,.32),(1.03,.11)],["Brass","NickGilt","Lamp","Brass",
                       "NickGilt","Brass"],6)
            for u,v in c.circle(3):
                m.rod((p[0]+u*.401,y+v*.401,p[2]-.71),
                      (p[0]+u*.406,y+v*.406,p[2]+.67),.051,"Brass",4)
    # Hanging pocket-watch fob, tucked against the lining above the lip.
    p = (-6.78,-6.29,24.78)
    m.rod((-6.78,-6.29,25.49),(-6.78,-6.29,27.66),.153,"NickGilt",7)
    m.cyl(p,1.07,.46,"NickGilt","Y",16,.11)
    m.ring((-6.78,-6.53,24.78),.86,.115,"Tinsel",n=16,sides=5)
    m.glint((-6.78,-6.58,24.78),.75,"Glow",points=5)
    m.emit("LiningAndFob",root)
    m = Mesh()
    # Match the clear opening to the 16 m road and the two edges at Y=0,13.
    # The outer banks feather into the ground under both soles. There is
    # no exposed vertical base around the bowl.
    rows = []
    for w,h,z in ((30.1,17.2,.015),(29.56,16.76,.29),(26.63,16.35,.88),
                  (22.87,15.4,1.76),(19.22,14.31,2.32),(16,13,2.15),
                  (14.32,11.7,1.39),(11.5,9.65,.60),(7.2,6.72,.32)):
        row = []
        for i,(x,y) in enumerate(c.rounded(w,h,1.69,4)):
            # Ease the near rim down so the hollow is visible on approach.
            row.append((x,6.5+y,z*(.65+.35*min(1,abs(x)/8)+.074*sin(1.68*i))))
        rows.append(row)
    m.stack(rows,"NickNightSnow")
    for s in (-1,1):
        for i in range(6):
            k.powder(m,(s*(9.64+.22*sin(i)),.33+2.45*i,2.27),
                     (1.66,2.18,1.02+.29*sin(i*4)),i,8)
        for i in range(3):
            k.powder(m,(s*(11.34+i*1.21),12.71-.29*i,1.34-.34*i),
                     (1.73,2.03,.86-.17*i),i+1,8)
    m.emit("SnowBowl",root)


def fit_head(m):
    # Head height 8.89 m, centred above the collar at 35 m.
    m.verts = [(.793*x, -2.48+.785*y, 35+.73*(z-32.44)) for x, y, z in m.verts]


def expression(root):
    m = Mesh()
    m.ball((0, -3.24, 32.44), (7.42, 6.32, 6.09), "NickPeach", 24, 12)
    for s in (-1, 1):
        m.ball((s*7.04, -3.65, 31.7), (1.44, 1, 1.82), "NickPeach", 12, 6)
        m.ball((s*7.47, -4.41, 31.68), (.78, .38, 1.05), "NickRose", 10, 4)
        m.ball((s*4.23, -8, 31.64), (2.03, 1.09, 1.27), "NickRose", 12, 6)
        for x, z in ((4.64, 31.86), (5.08, 31.67), (4.77, 31.43)):
            m.ball((s*x, -9.03, z), (.11, .09, .095), "NickNose", 6, 2)
        x = s*2.52
        m.ball((x, -9.02, 33.35), (1.03, .48, 1.16), "NickWool", 14, 6)
        m.ball((x-.09*s, -9.36, 33.25), (.765, .37, .96), "NickEye", 14, 6)
        m.ball((x-.29, -9.69, 33.61), (.235, .089, .236), "Sparkle", 8, 3)
        m.ball((x+.15, -9.68, 32.98), (.093, .078, .099), "Snow", 6, 2)
        k.oval(m, [(s*a, b, z, w, h) for a, b, z, w, h in (
            (1.05, -8.94, 34.92, .18, .18), (1.48, -9.04, 35.19, .52, .47),
            (2.32, -8.95, 35.36, .59, .54), (3.32, -8.42, 35.26, .54, .44),
            (4.36, -7.36, 34.79, .18, .11))], "NickWool", 10, axis="X")
    m.ball((0, -10.15, 31.69), (1.77, 1.58, 1.29), "NickNose", 16, 8)
    m.ball((-.49, -11.58, 32.12), (.38, .105, .158), "Blush", 10, 3)
    m.ball((0, -10.65, 29.57), (2.12, .63, 1.31), "NickLip", 16, 7)
    m.ball((0, -11.14, 29.03), (1.12, .26, .51), "NickRose", 12, 4)
    fit_head(m)
    m.emit("TwinkleAndLaugh", root)


def whiskers(root):
    m = Mesh()
    for s in (-1, 1):
        for j in range(2):
            k.oval(m, [(s*x, y+.68*j, z-.72*j, a, b*(1-.15*j)) for x, y, z, a, b in (
                (.05, -10.6, 30.92, .38, .48), (.87, -10.92, 30.86, .99, .92),
                (1.94, -10.94, 30.38, 1.12, 1.04), (3.17, -10.46, 30.04, 1, .97),
                (4.54, -9.83, 29.93, .83, .76), (5.89, -9.34, 30.11, .47, .55),
                (6.54, -9.03, 30.89, .095, .096))],
                "Snow" if not j else "NickFurShade", 12, axis="X")
    fit_head(m)
    k.oval(m, [(0, y, z, w, h) for y, z, w, h in (
        (-10.61, 26.72, .46, .66), (-10.27, 27.91, 2.34, 1.44),
        (-9.4, 29.65, 4.05, 1.85), (-7.55, 31.58, 5.48, 2.34),
        (-6.88, 33.24, 5.05, 1.82))], "NickFurShade", 20, .045)
    for s in (-1, 1):
        for i in range(5):
            x = .62+i*1.21
            z = 25.05+.84*i+.28*cos(i*4)
            y = -11.39+.45*i
            k.oval(m, [(s*(x+1.42*a), y+b, z+(32.96-z)*h, w*1.14, r*1.11) for a,b,h,w,r in (
                (.7, -.54, 0, .12, .15), (.22, -.26, .03, .58, .63),
                (-.29, .03, .16, .94, .86), (-.39, .27, .34, 1.12, 1.06),
                (.13, .36, .52, 1.24, 1.04), (.2, .85, .68, 1.05, .97),
                (-.21, 1.15, .82, .97, .98), (-.38, 1.78, 1, .53, .61))],
                "NickWool" if i%2 else "NickIvoryFur", 10, .056)
        k.oval(m, [(s*x, y, z, a, b) for x,y,z,a,b in (
            (4.16, -8.12, 29.82, .23, .18), (5.22, -7.4, 30, .95, .84),
            (5.11, -6.99, 31.62, 1.32, 1.45), (4.84, -6.84, 33.05, 1.11, 1.23),
            (4.53, -5.89, 35.69, .58, .69))], "NickWool", 12, .08)
    k.lights(m, [(i*.55, -12.63+.08*abs(i)**1.47, 27.29+.254*abs(i)+.22*cos(i))
                 for i in range(-11, 12)], .185)
    m.emit("ForkedBeardAndHandlebars", root)


def hat(root):
    m = Mesh()
    # The crown turns through a right angle into a hanging stocking tip.
    rows = []
    for x, y, z, a, b, t in (
            (0, -2.6, 36.1, 7.62, 6.76, 0), (0, -2.7, 37.68, 7.94, 6.96, 0),
            (-.15, -2.67, 38.48, 7.47, 6.46, 0), (-.28, -2.7, 38.93, 7.53, 6.51, 0),
            (-.86, -2.71, 39.84, 6.52, 5.75, 0), (-1.96, -2.91, 40.74, 5.39, 4.4, .14),
            (-4.05, -3.26, 41.05, 3.49, 3.21, .46), (-6.35, -3.77, 40.51, 2.47, 2.93, 1.36),
            (-8.55, -4.42, 40.09, 2.06, 2.49, 1.92), (-10.41, -5.54, 38.98, 1.68, 1.84, 2.43),
            (-11.66, -6.24, 37.21, 1.19, 1.26, 2.84), (-12.16, -6.46, 34.91, .68, .78, 3)):
        rows.append([(x+a*u*cos(t), y+b*v, z+a*u*sin(t)) for u, v in c.circle(24)])
    m.stack(rows, "NickScarletFabric")
    k.powder(m,(-5.95,-3.86,42.15),(2.16,2.19,.86),1.3)
    tail = len(m.verts)
    k.oval(m, [(0, -2.75, z, w, h) for z, w, h in (
        (35.71, 7.3, 6.48), (36.13, 8.13, 7.07), (37.36, 8.23, 7.21),
        (37.98, 7.6, 6.77))], "NickWool", 32)
    k.fur(m, (0, -2.75, 36.9), 7.39, 6.31, 1.06, 24)
    k.lights(m, [(8.48*u, -2.75+7.43*v, 36.91+.32*cos(i*pi/4))
                 for i, (u, v) in enumerate(c.circle(32))], .243, True)
    m.holly((5.55, -8.95, 37.47), 2.13)
    d.bow(m, (5.4, -9.18, 37.21), 1.28, "GiltSilk")
    tuft = len(m.verts)
    pom = (-12.32, -6.6, 34.52)
    m.ball(pom, (2.49, 2.4, 2.61), "NickIvoryFur", 12, 5)
    k.fur(m, pom, 1.96, 1.94, .928, 13, "Y")
    k.bell(m, (-12.31, -6.74, 31.53), 1.11)
    # Bend the tip over his back, keeping the lit brim and holly to the front.
    for i,(x,y,z) in enumerate(m.verts):
        a = -1.29 if i>=tuft else (-1.29*min(1,max(0,(i//24-3)/7)) if i<tail else 0)
        if 12*24<=i<tail:
            a = -.59
        m.verts[i] = (.84*(x*cos(a)-(y+2.7)*sin(a)),
                      -4.39+.79*((y+2.7)*cos(a)+x*sin(a)),43-.8*(43-z))
    m.emit("NightcapAndJingle", root)


def build():
    root = c.new_root(ASSET)
    coat(root)
    expression(root)
    whiskers(root)
    hat(root)
