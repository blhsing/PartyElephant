"""Sack incline and split buckle. Local +Y is south, toward the landing."""
from math import pi
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_belt_ramp"
BUDGET = 12150
MANIFEST = {
    "size": [19.63, 17.16, 123], "attach": k.ANCHOR, "animated": {},
    "notes": "Replaces 16 m road u83..91. Top begins at +4, reaches +15 at u87, lip +19.454 at u88. "
             "Void Y=0..13 (u88..89), landing +15. Gold and stitches are surface inlays."
}
c.define("NickBridle", "5C3225", .58, coat=.19)
c.define("NickWornLeather", "B26635", .51, coat=.23)
c.define("NickLeatherRib", "99522F", .61, coat=.14)


c.define("NickCreamLinen","FFEDBE",.66,coat=.09)


def applique(m, poly, mat, lift=.024):
    # Keep top normals pointing up on both sides of the centre.
    if sum(a*d-b*f for (a, b), (f, d) in zip(poly, poly[1:]+poly[:1])) < 0:
        poly = poly[::-1]
    d.patch(m, [(x, y, k.road(y)+lift) for x, y in poly], mat, False)


def band(m, x, w, ys, mat, h=.016):
    d.strip(m, [[(x+a*w, y, k.road(y)+h) for a in (-.5, .5)] for y in ys], mat)


def deck(m, a, b):
    ys = sorted(set(list(range(a, b+1, 2))+[b]+([k.LIP_START] if a < 0 else [])))
    # The two constant-grade intervals only need one ring every 4 m.
    ys = [y for y in ys if not ((-62<y<-32 or 13<y<29) and (y-a)%4)]
    # Section from the worn centre across the saddle-stitched welt to the
    # rolled sugar bevel. Each colour follows a longitudinal panel.
    right = [(4.91, 0), (6.12, 0), (6.29, .083), (6.44, .118),
             (7.45, .118), (7.52, .101), (8.32, -.39), (8.34, -.76),
             (7.81, -1.24), (7.52, -1.58)]
    outline = [(-x, z) for x, z in right[::-1]]+right
    start = len(m.faces)
    m.stack([[(x, y, k.road(y)+z) for x, z in outline] for y in ys],
            "NickHide", caps=False)
    for i in range(len(ys)-1):
        for j in range(19):
            m.colors[start+20*i+j] = {0:"NickWornLeather", 1:"NickBridle", 4:"NickBridle",
                                      6:"CaneIvory", 8:"NickFoldFabric", 9:"NickScarletFabric"}.get(abs(j-9),"NickHide")
    for s in (-1, 1):
        for i in range(a,b):
            y = i+.5
            # Twin lines of warm thread, saddle punched along the raised lip.
            for x in (6.49, 7.37):
                applique(m, [(s*(x+u), y+t) for u,t in
                         ((-.078,-.389),(.078,-.327),(.078,.389),(-.078,.327))], "NickCreamLinen", .147)
            # Shared five-sided head, embossed centre. No hidden underside.
            x = s*6.93
            h = k.road(y)+.138
            j = len(m.verts)
            m.verts.extend((x+.207*u, y+.207*v, k.road(y+.207*v)+.126)
                           for u,v in c.circle(5))
            m.verts.append((x, y, h+.109))
            for n in range(5):
                m.faces.append((j+n,j+(n+1)%5,j+5))
                m.colors.append("NickGilt")
                m.smooth.append(True)
        for i in range(a,b-1,2):
            d.patch(m, [(s*x,y,k.road(y)+z) for x,y,z in (
                (7.51,i+.73,.124), (8.345,i+.01,-.363), (8.345,i+1.18,-.363),
                (7.51,i+1.9,.124))], "CaneRed")
            m.bead((s*8.34,i+1,k.road(i+1)-.54), .192,
                   d.LIGHTS[((i-a)//2+(s+1)//2)%4], 5)
        for i in range(a,b-1,2):
            if -11 < i < 24:
                continue
            # Matched herringbone ribs across the lighter, burnished middle.
            applique(m, [(s*x,i+t) for x,t in ((.04,1.65),(4.94,.05),
                         (4.94,.29),(.04,1.89))], "NickLeatherRib", .018)


def edge_lamps(m):
    # A 12 m pitch from the mouth of the sack. Omit the station in the gap.
    # At the east pivot a longer shoe carries the lantern clear of the sweep.
    for y in range(-76,45,12):
        if 0 < y < 13:
            continue
        h = k.road(y)
        for side in (-1,1):
            x = side*(10.26 if side==1 and y==-40 else 8.62)
            m.rod((8.11*side,y,h-.618),(x,y,h-.618),.156,"Brass",4)
            m.profile((x,y,h),[(-.748,.155),(.39,.102),(.474,.239),
                      (.554,.196),(.994,.29),(1.073,.354),(1.21,.174)],
                      ["CastIron","Brass","Brass","Window","CastIron","CastIron"],5)
            # Round off the lantern roof with a thick snow lip.
            m.stack([[(x+r*u,y+r*v,h+z+.024*u) for u,v in c.circle(5)]
                     for z,r in ((1.063,.267),(1.137,.368),(1.269,.299),
                                 (1.362,.134))],"Powder")


def buckle(m, edge, sign):
    """U-shaped castings. Recess the vertical metal into the lip and landing fascia."""
    far = edge+sign*9
    for s in (-1, 1):
        for x, w, mat, h in ((5.12, 2.02, "Brass", .063), (5.12, 1.84, "NickGilt", .082),
                             (4.42, .18, "Glow", .101)):
            band(m, s*x, w, sorted(edge+sign*i for i in range(10)), mat, h)
        for i in (1.05, 4, 7.48):
            y = edge+sign*i
            start = len(m.verts)
            m.cyl((s*5.22, y, .087), .547, .046, "NickHide", n=8)
            m.ring((s*5.22, y, .097), .546, .091, "Tinsel", "Z", 8, 4)
            for j in range(start, len(m.verts)):
                x, t, z = m.verts[j]
                m.verts[j] = x, t, k.road(t)+z
    # Crossbar and pivot pin are inlaid into the belt, flush to the grade.
    for offset, w, mat, h in ((0, 3.24, "NickGilt", .098), (1.328, .21, "Glow", .112),
                              (-1.328, .19, "Gold", .109)):
        a = far+sign*offset
        applique(m, [(-6.12, a-w/2), (6.12, a-w/2), (6.12, a+w/2), (-6.12, a+w/2)], mat, h)
    # Two cast tongues with rolled shoulders and nickel pivot caps. Keep
    # the relief low over the drive line and match every ring to the grade.
    for side in (-1,1):
        x = .586*side
        m.stack([[(x+u,far-sign*t,k.road(far-sign*t)+z+v)
                  for u,v in c.rounded(w,h,.049)]
                 for t,z,w,h in ((-.31,.121,.86,.094),(.29,.155,.91,.124),
                                  (3.58,.128,.869,.148),(4.28,.113,.708,.153),
                                  (4.74,.084,.356,.133),(4.81,.053,.184,.091))],
                "Tinsel")
        m.cyl((x,far,k.road(far)+.19),.268,.095,"Brass",n=8,rim=.032)
    for s in (-1, 1):
        for i in range(3):
            y = edge+sign*(1.25+2*i)
            applique(m, [(s*x, y+u) for x, u in ((1.19, -.8), (2.73, .1), (4.27, -.8),
                         (4.27, .04), (2.73, .96), (1.19, .04))], "Glow", .047)
    z = k.road(edge)
    if sign < 0:
        band(m, 0, 12.28, [-1.08,-.51,0], "StarGold", .079)
        band(m, 0, 12.28, [-.37,0], "Glow", .107)
    m.box((0, edge+sign*.85, z-2.09), (17.13, 1.35, 3.26), "Brass", .21)
    m.box((0, edge+sign*.59, z-2.39), (15.61, .88, 2.23), "NickPatent", .185)
    path = [(x,edge+sign*.39,z-2.46+h) for x,h in c.rounded(16.22,2.19,.73,3)]
    m.sweep(path,c.rounded(.49,.46,.117),"NickGilt",True)
    for s in (-1, 1):
        for i in range(3):
            y = edge+sign*.35
            x = s*(2.05+1.75*i)
            m.glint((x, y-sign*.18, z-2.51), .49, "Glow", points=5)
        for x in (7.72, .61):
            m.cyl((s*x, edge+sign*.2, z-2.51), .35, .28, "Brass", "Y", 8, .059)
            m.cyl((s*x, edge+sign*.2, z-2.51), .23, .38, "Tinsel", "Y", 5, .05)
        # Garlands hang from the sides, below the running surface.
        y = edge+sign*5.32
        start = len(m.verts)
        k.swag(m, (s*8.09, y, -1.17), 8.36, .94, .31, 6, s*pi/2)
        d.bow(m, (s*8.39, y, -2.13), 1.53, angle=s*pi/2)
        for j in range(start, len(m.verts)):
            x, t, h = m.verts[j]
            m.verts[j] = (x, t, k.road(t)+h)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    deck(m, -78, 0)
    deck(m, 13, 45)
    m.emit("CantedLeatherAndCandy", root)
    m = Mesh()
    buckle(m, 0, -1)
    buckle(m, 13, 1)
    m.emit("SplitGiltBuckle", root)
    m = Mesh()
    edge_lamps(m)
    m.emit("BrassVergeLamps",root)
