"""Right sleeve to east pivot. Arm starts across the track along -X.
Swing local Z in Grade by ArmAngle(t) - pi/2 (about ±1.55 rad).
Pivot is (8,-42.35,11.625) in Nick's ground frame. Grade tips the rotation
plane to follow the road so neither extreme of the sweep buries the hand.
"""
from math import atan, hypot, sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_sleeve_arm"
BUDGET = 6700
PIVOT = (k.PIVOT[0], k.PIVOT[1], k.PIVOT[2]+1.30)
MANIFEST = {
    "size": [26.23, 26.40, 41.92], "attach": k.ANCHOR,
    "animated": {"Arm": "Local Z in Grade at (8,-42.35,11.625). Set yaw to ArmAngle(t)-pi/2, "
                        "i.e. 1.571-pi/2 + 1.55*sin(tau*(t/4.8+0.14)) rad."},
    "notes": "u85.3 east verge. Only Arm swings. Centre reach 6.8 m plus padded end per mitten.thick=0.85. "
             "Grade is pitched +atan(2.75/15.5) about X. Fixed upper sleeve tucks under belt to east pivot."
}


c.define("RallyEmeraldKnit","00CF59",.47,coat=.28)
c.define("RallyCuffRedFabric","FF0624",.46,coat=.19)
c.define("RallyStarThread","FFF9CF",.38,glow=1.52)


def sleeve(root):
    m = Mesh()
    # The elbow curls beneath the raised approach. Use horizontal binormals
    # and a second transverse vector normal to each successive tangent.
    path = [(-10.69, -3.5, 27.03, 3.38), (-11.56, -6.34, 26.42, 3.5),
            (-12.19, -8.43, 25.83, 3.13), (-12.52, -9.65, 25.35, 3.35),
            (-12.77, -11.64, 24.11, 3.16), (-12.84, -13.15, 22.93, 3.01),
            (-12.82, -14.02, 22.11, 3.14), (-12.91, -16.1, 20.44, 2.99),
            (-12.83, -19.23, 17.46, 2.71), (-12.75, -21.41, 15.43, 2.62),
            (-12.61, -22.09, 14.82, 2.77), (-12.57, -23.95, 13.12, 2.52),
            (-12.42, -26.22, 10.77, 2.49), (-12.24, -28.64, 8.41, 2.42),
            (-11.67, -31.14, 6.58, 2.34), (-10.49, -33.82, 5.35, 2.27),
            (-8.2, -36.85, 5, 2.21), (-4.11, -39.51, 5, 2.06),
            (1.6, -41.41, 5.14, 1.88), (5.55, -42.04, 5.52, 1.76),
            (8.15, -42.35, 6.11, 1.64), (9.41, -42.35, 7.38, 1.54),
            (9.77, -42.35, 8.64, 1.41), (9.85, -42.35, 9.65, 1.28)]
    # Slim the long return from the giant shoulder into a tailored wrist.
    path = [(x,y,z,r*scale) for (x,y,z,r),scale in zip(path,(
        .89,.78,.69,.65,.63,.65,.62,.63,.62,.61,.6,.59,.59,.59,.58,.57,
        .58,.62,.65,.69,.73,.75,.78,.81))]
    rows = []
    for i, (x, y, z, r) in enumerate(path):
        a, b = path[max(i-1, 0)], path[min(i+1, len(path)-1)]
        dx, dy, dz = [b[j]-a[j] for j in range(3)]
        h, length = hypot(dx, dy), hypot(dx, dy, dz)
        u, v, t = dx/h, dy/h, dz/length
        rows.append([(x-r*(v*p+u*t*q), y+r*(u*p-v*t*q), z+r*q*h/length)
                     for p, q in c.circle(20)])
    # Four broad rolled bands, each spanning a pair of stations so the
    # white return has a distinct silhouette even at the scale of the whole sleeve.
    pleated, colours = [rows[0]], []
    for j in range(1,len(rows)):
        if j in (4,8,12,16):
            for t,r,mat in ((.12,1.09,"NickFoldFabric"),(.24,1.26,"NickIvoryFur"),
                            (.43,1.35,"NickIvoryFur"),(.7,1.34,"NickIvoryFur"),
                            (.86,1.19,"NickIvoryFur"),(.93,.93,"NickCrimsonFabric")):
                ring = []
                for i,(a,b) in enumerate(zip(rows[j-2],rows[j])):
                    u = t+.049*sin(i*.63+j)
                    mid = [p+(q-p)*u for p,q in zip(path[j-2],path[j])]
                    ring.append(tuple(p+(v+(w-v)*u-p)*r for p,v,w in zip(mid,a,b)))
                pleated.append(ring)
                colours.append(mat)
        if j not in (3,7,11,15):
            pleated.append(rows[j])
            colours.append("NickScarletFabric")
    m.stack(pleated,colours)
    for j in (1,9):
        d.wire(m,[row[j] for row in pleated[:37]],.081,"GiltSilk",5)
    for j in (2,10,18,26,34):
        x,y,z = pleated[j][8]
        m.ball((x,y,z),(.37,.39,.41),"NickGilt",8,3)
    k.lights(m,[row[4+round(1.64*sin(i*.53))] for i,row in enumerate(pleated[:37])],.214)
    warm = [row[11] for row in pleated[:37]]
    d.wire(m,warm,.059,"CastIron",4)
    for i,p in enumerate(warm):
        m.ball(p,(.211,.211,.243),("Bulb","Honey")[i%2],6,2)
    for j in (4,8,12):
        for i in (4,6):
            k.powder(m,rows[j][i],(.86,1.19,.68),j+i,8)
    # Cast motor pod, stepped bearing and warning lamps at the roadside.
    x, y, z = PIVOT
    m.rod((9.84, y, z-2.31), (x, y, z-1.74), .99, "CastIron", 12)
    start = len(m.verts)
    m.profile(PIVOT, [(-2.32, .77), (-2.18, 1.03), (-1.59, 1.03), (-1.44, .91),
              (-1.17, .91), (-1.04, .43), (.88, .43), (.97, .41)],
              ["NickGilt", "CastIron", "CastIron", "NickGilt", "CastIron",
               "Brass", "NickGilt"], 16)
    for u, v in c.circle(8):
        m.cyl((x+.79*u, y+.79*v, z-1.102), .106, .154, "Silver", n=6)
    pitch = atan(2.75/15.5)
    for j in range(start, len(m.verts)):
        a, b, h = m.verts[j]
        m.verts[j] = (a, y+(b-y)*cos(pitch)-(h-z)*sin(pitch),
                      z+(b-y)*sin(pitch)+(h-z)*cos(pitch))
    m.emit("TailoredSleeveAndDrive", root)


def forearm(m):
    # Coaxial turntable, clamped hub, then the tapered red sleeve.
    m.profile((0, 0, 0), [(-.92, .53), (-.83, .81), (-.64, .88), (.63, .88),
              (.78, .84), (.88, .72), (.88, .49), (.68, .46), (-.92, .46)],
              ["Brass", "NickGilt", "ClaretTin", "NickGilt", "Brass", "NickGilt",
               "CastIron", "CastIron", "Brass"], 16, loop=True)
    for i, (u, v) in enumerate(c.circle(10)):
        m.ball((u*.652, v*.652, .883), (.094, .094, .09), "SignalRed" if i % 2 else "Honey", 7, 2)
    # A 2.6 m shoulder tapering to 2 m at the wrist. Keep the padded
    # underside above the inclined deck even at maximum yaw.
    k.oval(m,[(-x,0,.136,r,r*.977) for x,r in (
        (.27,.84),(.58,1.27),(.86,1.30),(1.1,1.24),(1.21,1.04),
        (1.36,1.26),(1.61,1.27),(1.74,1.13),(1.85,1.02),
        (2,1.18),(2.27,1.22),(2.42,1.04),(2.56,1.12),(2.87,1.0))],
        ["NickScarletFabric","NickScarletFabric","NickCrimsonFabric","NickFoldFabric",
         "NickWool","NickIvoryFur","NickCrimsonFabric","NickFoldFabric",
         "NickScarletFabric","NickScarletFabric","NickFoldFabric","NickWool","NickWool"],
        16,.021,"X")
    for j in range(3):
        x = -.81-.69*j
        for s in (-1,1):
            y = s*(1.28-.059*j)
            m.ball((x,y,.13),(.264,.174,.264),"NickGilt",8,3)
            m.glint((x,y+s*.164,.13),.143,"Gold")
    # A diagonal candy band on the sleeve side of a continuous white turnback.
    cuff = []
    for x,r,angle in ((2.13,1.239,0),(2.76,1.26,.38)):
        cuff.append([(-x,r*u,.145+r*v) for u,v in c.circle(18,angle)])
    start = len(m.faces)
    m.stack(cuff,"NickIvoryFur")
    for i in range(0,18,2):
        m.colors[start+i] = "RallyCuffRedFabric"
    for x in (2.11,2.79):
        m.ring((-x,0,.145),1.231,.061,"NickGilt","X",16,5)
    m.cyl((-3.08,0,.215),1.308,.76,"NickIvoryFur","X",16,.177)
    k.fur(m,(-3.07,0,.224),1.026,.935,.464,14,"X","NickIvoryFur")
    for i,(u,v) in enumerate(c.circle(16)):
        m.ball((-3.16,1.402*u,.232+1.245*v),(.13,)*3,d.LIGHTS[i%4],6,2)

    # Lift the palm centre rather than its bottom. The striking edge stays at
    # 6.80 + 0.85 and all of the extra loft is above the driving surface.
    palm = [(3.24,.285,.967,1.097),(3.56,.34,1.21,1.26),
            (3.94,.422,1.405,1.499),(4.54,.538,1.536,1.671),
            (5.33,.62,1.575,1.759),(6.08,.68,1.567,1.786),
            (6.74,.712,1.48,1.696),(7.21,.754,1.206,1.417),
            (7.52,.79,.762,.983),(7.65,.8,.247,.354)]
    k.oval(m,[(-x,0,h,w,r) for x,h,w,r in palm],"RallyEmeraldKnit",20,axis="X")
    k.oval(m,[(-x,-.68,z,w,w*.84) for x,z,w in (
        (5.46,1.14,.59),(5.95,1.88,.874),(6.31,2.39,.805),
        (6.71,2.84,.749),(6.98,3.18,.521),(7.11,3.32,.216))],
        "RallyEmeraldKnit",14)

    def surface(x):
        for a,b in zip(palm,palm[1:]):
            if -x<=b[0]:
                t = (-x-a[0])/(b[0]-a[0])
                return [v+(w-v)*t for v,w in zip(a[1:],b[1:])]
        raise ValueError("embroidery outside the palm")

    for s in (-1,1,0):
        start = len(m.verts)
        k.snowflake(m,(-5.51,0,0),1.37 if s else 1.235,"RallyStarThread")
        for i in range(start,len(m.verts)):
            x,y,z = m.verts[i]
            h,w,r = surface(x)
            if s:
                m.verts[i] = x,s*(w*max(0,1-(z/r)**2)**.5+.05)+y,h+z
            else:
                m.verts[i] = x,z,h+r*max(0,1-(z/w)**2)**.5+.063-y


def build():
    root = c.new_root(ASSET)
    sleeve(root)
    frame = c.empty("Grade", root, PIVOT)
    frame.rotation_euler[0] = atan(2.75/15.5)
    m = Mesh()
    forearm(m)
    m.emit("Arm", frame)
