"""Gathered velvet sack at the start of the climb. Through bore follows the belt."""
from math import sin, cos, pi
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_sack_tunnel"
BUDGET = 14400
MANIFEST = {
    "size": [30.84, 20.15, 32.36], "attach": k.ANCHOR, "animated": {},
    "notes": "Mouth Y=-78 (u89.1), exit Y=-55 (u90.7). Modelled on the first layout (wkkit_santa.road) and re-laid onto the current "
             "road by wkkit_santa.relay: bore walls 1.7 m outside each road edge, lining 9.5 m over the road (section ceiling 9 m)."
}
c.define("NickVelvet", "AD0C37", .87, coat=0)
c.define("NickHessian", "B8723F", .95, coat=0)
c.define("NickLining", "541930", .86, coat=0)
c.define("NickFeltBear", "D78A4E", .95, coat=0)

# Re-layout onto the current road: bore and lights clear of the road edges, the lining over the sack section's 9 m ceiling.
PAD = .5
STRETCH = 9.5/7.36


def body(root):
    m = Mesh()
    # A single horseshoe, with an inner lining and closed feet. Pinch the
    # throat behind the overturned lip, then let the loaded bag swell out.
    rows = []
    for y, w, h, fold in (
            (-78, 10.64, 11.21, .63), (-77.21, 11, 11.6, .71),
            (-76.61, 10.39, 11.08, .74), (-75.38, 9.22, 9.32, .33),
            (-74.42, 9.02, 9.19, .31), (-73.7, 9.41, 9.36, .36),
            (-72.4, 10.63, 10.56, .67), (-70, 12.61, 12.26, .49),
            (-66.2, 13.34, 12.9, .28), (-62, 13.16, 12.1, .3),
            (-59, 12.27, 10.45, .47), (-56, 10.63, 9.45, .4), (-55, 9.63, 8.52, .21)):
        base = k.road(y)
        row = [(-w*.82, y, .09), (-w, y, 1.44), (-w*1.04, y, base+1)]
        for i in range(33):
            a = pi*(1-i/32)
            r = fold*(.77*cos(i*2.64+y*.19)+.23*sin(i*1.31))
            if -73 < y < -55:
                r += .54*cos(i*1.83+.13*y)*sin(pi*(-55-y)/18)
            row.append(((w+r)*cos(a), y, base+3.9+(h-3.9+r)*sin(a)))
        bore = 7.82 if -73 <= y <= -59 else 7.36
        row.extend([(w*1.04, y, base+1), (w, y, 1.44), (w*.82, y, .09),
                    (bore, y, .09), (bore, y, base+7.36),
                    (-bore, y, base+7.36), (-bore, y, .09)])
        rows.append(row)
    m.stack(rows, ["NickHessian", "NickHessian", "NickVelvet", "NickVelvet",
                   "NickVelvet", "NickVelvet", "NickVelvet", "NickVelvet",
                   "NickVelvet", "NickVelvet", "NickVelvet", "NickHessian"], caps=False)
    n = len(rows[0])
    for j in range(len(rows)-1):
        for i in (39, 40, 41):
            m.colors[j*n+i] = "NickLining"
            m.smooth[j*n+i] = False
    # Quilted folds travel up the sides and converge on the rope.
    for s in (-1,1):
        for j in (6,7,8,9,10,11):
            edge = rows[j][36 if s>0 else 2]
            x,y,z = edge
            k.oval(m, [(x*a,y+b,z*f,r,w) for a,b,f,r,w in (
                (.923, .31,.08,.24,.46), (.987,.23,.37,.64,.97),
                (1.004,0,.84,.68,1.22), (.965,-.28,1.27,.63,1.08),
                (.877,-.66,1.59,.46,.69), (.729,-.98,1.83,.14,.26))],
                "NickFoldFabric" if j%3==0 else "NickVelvet", 8)
        # Patch the two visible flanks with whipstitched hessian.
        j = 8 if s>0 else 9
        x,y,z = rows[j][36 if s>0 else 2]
        x += s*.64
        z -= .98
        m.box((x,y,z),(.18,3.75,3.17),"NickHessian",.078)
        for i in range(6):
            for t in (-1,1):
                m.rod((x+s*.139,y+1.72*t,z-1.31+i*.51),
                      (x+s*.139,y+1.98*t,z-1.21+i*.51),.064,"NickLinenCord",4)
                m.rod((x+s*.139,y-1.57+i*.61,z+1.47*t),
                      (x+s*.139,y-1.47+i*.61,z+1.71*t),.064,"NickLinenCord",4)
        m.glint((x+s*.14,y,z),1.2,"NickScarletFabric","X",5)
        d.wire(m,[(a+s*.13,b,h+.08) for a,b,h in
                  (row[30 if s>0 else 8] for row in rows)], .128,"NickLinenCord",5)
    # Folded welt, double drawstring and actual hanging knot.
    for y, w, h, r, mat in ((-78.17, 7.51, 7.59, .46, "NickLinenCord"),
                           (-75.34, 9.45, 9.51, .29, "Brass"),
                           (-74.74, 9.38, 9.47, .31, "NickLinenCord"),
                           (-74.12, 9.52, 9.54, .29, "GiltSilk")):
        z = k.road(y)
        if y < -78:
            path = [(x, y, z+t) for x, t in ((-w, -2), (-w, 5.97), (-w, 7.17),
                    (-7.25, h), (7.25, h), (w, 7.17), (w, 5.97), (w, -2))]
        else:
            path = [(-w, y, .33)]+[(w*cos(i*pi/24), y, z+3.9+(h-3.9)*sin(i*pi/24))
                                    for i in range(24, -1, -1)]+[(w, y, .33)]
        d.tube(m, path, r, mat, 8)
    m.bow((0, -78.58, 13.59), 2.48, "NickPineKnit", "NickGilt")
    for s in (-1, 1):
        d.tube(m, [(s*7.26, -75, 12.2), (s*5.1, -76.5, 14.28),
                   (s*3.5, -77.64, 14.61), (s*1.45, -78.57, 14.05),
                   (0, -78.58, 13.59)], .18, "NickLinenCord", 6)
        d.tube(m, [(10.16*s, -75, 8.49), (11.1*s, -75.44, 7.58),
                   (11.42*s, -76.67, 6.87), (11.22*s, -77.1, 6.14)], .23, "NickLinenCord", 6)
        k.bell(m, (11.22*s, -77.1, 5.9), .76)
    m.bow((0,-74.78,14.27),3.16,"GiltSilk","RubySilk")
    snow_start = len(m.verts)
    # Build the snow from overlapping loads along the actual gathered ridges.
    # The broad rolls catch the fabric between them, their edges curl under.
    for j,lo,hi in ((1,10,26),(6,12,24),(7,9,27),(8,10,29),
                    (9,10,26),(10,13,27),(11,11,23)):
        for i in range(lo,hi,3):
            x,y,z = rows[j][i]
            w = 2.42+.33*cos(i*2.35+j)
            depth = 1.48 if j==1 else 2.61+.41*sin(i*.77)
            k.powder(m,(x,y,z-.14),(w,depth,1.39+.33*cos(i*4+j)),i+j,9)
            if (i+j)%4==1:
                k.powder(m,(x+.78,y-.42*depth,z-.44),(1.33,1.39,1.21),i,8)
    # Follow the sloping liner under the cornice. Keep the road envelope
    # clear even at the downhill edge of a mound or at the exit.
    for i in range(snow_start,len(m.verts)):
        x,y,z = m.verts[i]
        if abs(x)<8.2:
            floor = k.road(y)+7.44
            if z < floor+.4:
                m.verts[i] = x,y,floor+.4/(1+(floor+.4-z)*2.5)
    k.relay(m, PAD, STRETCH)
    m.emit("GatheredVelvet", root)


def trim(root):
    m = Mesh()
    for s in (-1, 1):
        k.swag(m, (s*4.04, -78.58, 13.42), 6.53, .78, .295, 9)
        d.lantern(m, (s*8.33, -81.6, 7.2), 2.32, "NickPane")
        m.rod((s*8.33, -81.6, 10.21), (s*8.33, -77.77, 10.65), .14, "CastIron")
        m.holly((s*8.33, -81.77, 10.76), 1.31)
        y = -66+s*3.6
        d.lantern(m,(s*7.63,y,k.road(y)+3.15),1.31,"NickPane")
        for h in (2.14, 5.82):
            path = [((7.67 if -73<=y<=-59 else 7.39)*s, y, k.road(y)+h+.38*cos(i*pi/4))
                    for i in range(18) for y in [-77.9+i*1.33]]
            # A backing braid anchors each bulb along the tunnel lining.
            d.wire(m, path, .27, "NickGilt", 5)
            k.lights(m, [((x-.16*s), y, z) for x, y, z in path], .209, phase=int(h))
    for j in range(4):
        y = -76+6.42*j
        z = k.road(y)+7.27
        m.box((0, y, z), (13.98, .47, .255), "Brass", .074)
        k.lights(m, [(i*1.28, y, z-.058) for i in range(-5, 6)], .16, phase=j)
    k.relay(m, PAD, STRETCH)
    m.emit("LanternsAndFairyCanopy", root)


c.define("NickFirPaper","007159",.38,coat=.37)
c.define("NickRubyPaper","CB1335",.37,coat=.42)
c.define("NickTealPaper","009CA6",.36,coat=.4)
c.define("NickGoldPaper","FFB938",.34,coat=.39)


def parcel(m, p, w, angle, paper, silk):
    start = len(m.verts)
    m.box((0, 0, .46*w), (w, w, .92*w), paper, w*.052)
    m.box((0, 0, .89*w), (1.04*w, 1.04*w, .19*w), paper, .048*w)
    for a, b in ((.18, 1.056), (1.056, .18)):
        m.box((0, 0, .5*w), (a*w, b*w, w), silk, .019*w)
    d.bow(m, (0, 0, 1.03*w), .39*w, silk, False)
    k.powder(m,(-.29*w,.26*w,.99*w),(.257*w,.322*w,.154*w),angle,8)
    d.turned(m, start, p, angle)


def toys(root):
    m = Mesh()
    for s in (-1, 1):
        parcel(m, (s*11.21, -79.18, .04), 4.58, .06*s, "NickFirPaper", "GiltSilk")
        parcel(m, (s*13.33, -81.22, .01), 3.21, -.35*s, "NickRubyPaper", "NickIvoryFur")
        parcel(m, (s*9.44, -82.38, .05), 2.36, .27*s, "NickTealPaper", "RubySilk")
        d.cane(m, (s*13.52, -78.9, 2), .32, 7.78, pi if s > 0 else 0, 7)
    parcel(m, (11.04, -79.2, 4.62), 3.14, -.314, "NickGoldPaper", "RubySilk")
    # Stuffed bear, button eyes and a contrasting embroidered muzzle.
    m.ball((-10.59, -79.23, 6.13), (1.64, 1.23, 1.79), "NickFeltBear", 12, 6)
    m.ball((-10.59, -79.23, 8.27), (1.85, 1.52, 1.61), "NickFeltBear", 14, 7)
    for s in (-1, 1):
        x = -10.59+1.37*s
        m.ball((x, -79.33, 9.44), (.75, .48, .74), "NickFeltBear", 9, 4)
        m.ball((x, -79.73, 9.44), (.49, .21, .51), "Tan", 8, 3)
        m.ball((x, -80.32, 5.28), (.72, 1, .69), "NickFeltBear", 9, 4)
        m.ball((x+.21*s, -79.91, 6.45), (.58, .64, .89), "NickFeltBear", 9, 4)
        x = -10.59+.73*s
        m.ball((x, -80.63, 8.52), (.19, .15, .235), "NickPatent", 8, 3)
        m.bead((x-.06, -80.77, 8.61), .059, "Snow")
    m.ball((-10.59, -80.62, 7.96), (.79, .42, .58), "Cream", 10, 4)
    m.ball((-10.59, -81, 8.12), (.29, .19, .18), "NickHide", 8, 3)
    m.bow((-10.59, -80.6, 6.91), .99)
    # A little wind-up locomotive across the parcels, complete with brass hubs.
    start = len(m.verts)
    m.box((0,0,.62),(4.43,1.45,.43),"RubyGlass",.09)
    m.box((-1.19,0,1.48),(1.63,1.42,1.92),"Bottle",.07)
    m.box((-1.19,0,2.48),(1.96,1.7,.23),"NickGilt",.067)
    m.cyl((.81,0,1.31),.71,2.56,"PeacockGlass","X",10,.079)
    m.cyl((1.12,0,2.21),.24,.83,"NickPatent",n=8,end=.42)
    m.cyl((1.12,0,2.65),.46,.19,"NickGilt",n=8)
    for s in (-1,1):
        m.box((-1.19,s*.723,1.81),(.89,.047,.77),"Window",0)
        for x in (-1.44,0,1.47):
            m.cyl((x,s*.729,.53),.526,.24,"RubySilk","Y",9,.063)
            m.cyl((x,s*.861,.53),.209,.087,"Brass","Y",6)
    d.turned(m,start,(11.07,-79.63,7.78),-.29)
    for s in (-1,1):
        x,y = 12.14*s,-84.02
        m.profile((x,y,0),[(.02,1.07),(.23,1.16),(.31,1.06),(1.87,1.06),
                  (1.97,1.16),(2.13,1.16),(2.14,1.05)],
                  ["NickGilt","NickGilt","RubySilk","NickGilt","NickGilt","Icing"],14)
        pts = [(x+1.13*u,y+1.13*v,1.93 if i%2 else .21)
               for i,(u,v) in enumerate(c.circle(12))]
        for i,p in enumerate(pts):
            m.rod(p,pts[i-1],.068,"NickLinenCord",4)
    k.relay(m, PAD, heights=False)          # standing on the ground beside the road
    m.emit("TeddyAndParcels", root)


def build():
    root = c.new_root(ASSET)
    body(root)
    trim(root)
    toys(root)
