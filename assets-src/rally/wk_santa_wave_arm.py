"""Welcoming mitten. Arm pivots at the east shoulder (11.8,-3,27.5).
Rock about local X between -0.29 and +0.29 rad. Positive pitches the palm north.
"""
from math import sin, cos
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_wave_arm"
BUDGET = 4500
SHOULDER = (11.8, -3, 27.5)
MANIFEST = {
    "size": [15.22, 20.09, 12.59], "attach": k.ANCHOR,
    "animated": {"Arm": "Rock local X ±0.29 rad at shoulder (11.8,-3,27.5), e.g. 0.29*sin(3*t)."},
    "notes": "Driver's left/east. Entire arm and trim follow the shoulder. Positive angle waves towards the lake."
}


def elbow(m):
    # The centreline climbs immediately from the shoulder socket. Compress
    # cloth at the inside elbow and flare it back out above each crease.
    rows = []
    for x, y, z, r, t in (
            (-.5, .22, -.17, 2.18, .29), (1.76, -.95, .56, 1.93, .29),
            (2.89, -1.69, .95, 1.82, .33), (3.09, -1.81, 1.04, 1.65, .34),
            (3.31, -1.93, 1.19, 2.06, .36), (4.56, -2.63, 1.77, 2.01, .48),
            (5.36, -3.13, 2.31, 1.99, .66), (5.79, -3.49, 2.77, 2.32, .84),
            (6.33, -3.98, 3.49, 2.26, 1.01), (6.66, -4.33, 4.11, 1.96, 1.14),
            (6.81, -4.45, 4.43, 2.24, 1.21), (7.08, -4.62, 5.24, 2.28, 1.34),
            (7.22, -4.72, 5.87, 2.06, 1.41), (7.33, -4.77, 6.19, 2.31, 1.48),
            (7.36, -4.8, 7.32, 2.28, 1.57)):
        rows.append([(x-r*v*sin(t), y+r*u, z+r*v*cos(t)) for u,v in c.circle(16)])
    fabrics = ["NickScarletFabric","NickScarletFabric","NickCrimsonFabric","NickFoldFabric","NickScarletFabric",
                   "NickCrimsonFabric","NickFoldFabric","NickScarletFabric","NickCrimsonFabric","NickFoldFabric",
                   "NickScarletFabric","NickCrimsonFabric","NickFoldFabric","NickScarletFabric"]
    gathered = [rows[0]]
    bands = []
    for j, row in enumerate(rows[1:]):
        if j in (4,7,10,13):
            for t, scale, mat in ((.32,1.12,"NickScarletFabric"),(.64,1.07,"NickCrimsonFabric"),
                                  (.75,.893,"NickFoldFabric")):
                ring = []
                for i,(p,q) in enumerate(zip(rows[j],row)):
                    f = t+.051*sin(j+i*.63)
                    ring.append(tuple(a+(b-a)*f for a,b in zip(p,q)))
                centre = [sum(coord)/len(ring) for coord in zip(*ring)]
                gathered.append([tuple(a+(b-a)*scale for a,b in zip(centre,p)) for p in ring])
                bands.append(mat)
        gathered.append(row)
        bands.append(fabrics[j])
    m.stack(gathered,bands)
    path = [row[8] for row in rows]
    d.tube(m, path, .09, "GiltSilk", 5)
    for j in (2, 5, 8, 11):
        x, y, z = path[j]
        m.ball((x, y, z), (.37, .235, .37), "NickGilt", 10, 4)
        m.glint((x, y-.22, z), .24, "Glow")
    start = len(m.verts)
    k.oval(m, [(7.36, -4.8, z, r, r) for z, r in (
        (3.43, 2.52), (3.54, 2.88), (3.85, 2.94), (4.07, 2.81),
        (4.11, 3.07), (5.68, 3.02), (6.12, 2.43))],
        ["NickFoldFabric", "NickGilt", "NickFoldFabric", "NickWool", "NickWool", "NickWool"], 24)
    k.fur(m, (7.36, -4.8, 5.06), 2.56, 2.61, 1.162, 16, mat="NickIvoryFur")
    for i,(u,v) in enumerate(c.circle(8)):
        k.powder(m,(7.36+2.56*u,-4.8+2.63*v,5.87), (1.28,1.24,.791), i, 7)
    k.lights(m, [(7.36+3.68*u, -4.8+3.72*v, 4.92+.31*sin(i*1.24))
                 for i, (u, v) in enumerate(c.circle(20))], .164, True)
    m.bow((7.34, -8.34, 4.75), 1.24)
    k.bell(m, (7.36, -8.46, 4.38), .56)
    for i in range(start, len(m.verts)):
        x, y, z = m.verts[i]
        m.verts[i] = 7.36+.89*(x-7.36), -4.8+.89*(y+4.8), z+2.89


def mitten(m):
    k.oval(m, [(x, -4.86, z, w, h) for z, x, w, h in (
        (5.1, 7.36, 1.86, 1.66), (6.24, 7.4, 2.27, 1.78), (6.65, 7.4, 2.12, 1.71),
        (7.53, 7.5, 2.61, 1.88), (8.96, 7.61, 2.98, 2.05),
        (10.32, 7.82, 3.17, 2.03), (11.5, 7.92, 3.05, 1.62),
        (12.08, 7.97, 2.68, 1.12), (12.38, 7.98, 1.73, .66))], "NickPineKnit", 22)
    # Four padded fingers spread out from a single knitted palm.
    for i, (x, lean, h, w) in enumerate(((5.92,-1.05,3.89,.906), (7.35,-.24,4.49,.922),
                                          (8.83,.56,4.08,.877), (10.22,1.25,3.17,.798))):
        k.oval(m, [(x+lean*t, -4.9-.34*t*t, 11.12+h*t, w*r, w*r*1.22)
                   for t, r in ((0,.82),(.22,1.09),(.48,1.02),(.73,.99),
                                (.87,.87),(.96,.57),(1,.19))], "NickPineKnit", 12)
        k.powder(m,(x+lean,-5.19,10.81+h), (.79*w,.88*w,.47), i, 8)
    k.oval(m, [(x, y, z, r, r*.95) for x, y, z, r in (
        (6.21, -5.11, 6.52, .47), (5.49, -5.19, 7.21, 1.1),
        (4.46, -5.21, 7.93, 1.36), (3.69, -5.28, 8.88, 1.28),
        (3.35, -5.32, 9.85, 1.01), (3.51, -5.29, 10.49, .47),
        (3.59, -5.3, 10.61, .16))], "NickPineKnit", 16)
    k.powder(m,(3.45,-5.33,10.32),(.79,.84,.56),1,8)
    # Bend the embroidery onto both padded faces.
    for s in (-1, 1):
        start = len(m.verts)
        k.snowflake(m, (7.78, 0, 10.05), 2.13)
        for i in range(12):
            t = i*c.TAU/12
            m.bead((7.78+2.36*cos(t), 0, 10.05+2.36*sin(t)), .114, "GiltSilk")
        for i in range(start, len(m.verts)):
            x, y, z = m.verts[i]
            w = 1-((x-7.78-.166*(z-10.05))/3.08)**2-((z-10.05)/4.53)**2
            m.verts[i] = x, -4.86+s*(2.06*max(.09, w)**.5+y), z
    for z in (6.52, 7.08):
        d.wire(m, [(7.48+(2.22+(z-6.52)*.55)*u, -4.86+(1.78+(z-6.52)*.18)*v, z)
                   for u, v in c.circle(20)], .098, "NickLinenCord", 5, True)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    elbow(m)
    start = len(m.verts)
    mitten(m)
    for i in range(start, len(m.verts)):
        x, y, z = m.verts[i]
        m.verts[i] = x, y, 8.15+.91*(z-5.26)
    # Scale about the socket in mesh space so the animation pivot stays put.
    m.verts = [(1.15*x, 1.15*y, 1.15*.875*z) for x,y,z in m.verts]
    m.emit("Arm", root, pos=SHOULDER)
