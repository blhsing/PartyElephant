"""Paired static boots on the ground, toes north. L is the driver's left (east)."""
from math import cos, sin
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k
from wkkit_santa import Mesh

ASSET = "wk_santa_boots"
BUDGET = 7400
MANIFEST = {
    "size": [30.91, 13.67, 19.59], "attach": k.ANCHOR, "animated": {},
    "notes": "Boot_L east and Boot_R west are separate static meshes, outside the u88..89 flight path."
}
c.define("NickWelt", "69352D", .56, coat=.18)


c.define("NickMudClay", "664534", .65, coat=.21)


def last(m):
    # Custom cobbler's last. Keep the toe round and draw the waist in at the heel.
    outline = [(3.13, -6.08), (3.24, -3.32), (3.05, -.9), (2.88, 2.46),
               (2.96, 5.82), (2.61, 7.3), (1.75, 8.29), (.76, 8.61)]
    outline += [(-x, y) for x, y in outline[::-1]]
    outline += [(-3.02, -7.96), (-2.47, -9.24), (-1.62, -10), (-.62, -10.26),
                (.62, -10.26), (1.62, -10), (2.47, -9.24), (3.02, -7.96)]
    rows = []
    for h, w, length, heel in ((.49, .93, .977, 0), (.63, 1, 1, 0),
                              (.97, 1, 1, 0), (1.06, .99, .998, 0),
                              (1.15, .99, .998, 0), (1.26, .96, .99, 0),
                              (1.36, .91, .976, 0), (1.88, .97, .972, .19),
                              (2.72, .96, .951, .42), (3.48, .88, .902, .76),
                              (4.04, .72, .822, 1.09), (4.42, .32, .692, 1.45)):
        rows.append([(x*w, y*length, h+heel*max(0, min(1, (y+6)/7))) for x, y in outline])
    m.stack(rows, ["Rubber", "Rubber", "NickWelt", "GiltSilk", "NickWelt",
                   "NickWelt"]+["NickPatent"]*5)
    for y, w in ((-8.58, 4.17), (-7.12, 5.47), (-5.66, 5.94), (-4.2, 5.96),
                 (-2.74, 5.87), (-1.28, 5.49), (2.88, 5.28), (4.34, 5.46),
                 (5.8, 5.35), (7.26, 4.22)):
        m.box((0, y, .362), (w+.63, 1.12, .724), "Rubber", .09, .29)
    # Wet slush gathers on the welt. The little spatters climb the vamp.
    for s in (-1,1):
        for i in range(6):
            x,y = outline[23-i] if s>0 else outline[16+i]
            w = .29+.129*cos(i*1.78+s)
            m.ball((x*.997,y*.99,.88+.27*sin(i*2.03+s)),
                   (w*1.14,w*1.29,w), "Powder" if i%3 else "NickMudClay",6,2)
            m.bead((x*.953,y*.956,1.55+.19*cos(i*3)),.146,"NickMudClay",5)
    # Snow hugs the domed toe and curls down one side.
    k.powder(m,(-.39,-6.42,4.07),(2.21,2.05,1.24),.46,12)
    k.powder(m,(1.12,-6.98,3.99),(1.51,1.92,.939),2.78)
    for i in range(5):
        k.powder(m,(.96*i-1.88,-8.24+.29*cos(i*4),3.89-.14*abs(i-2)),
                 (.96,1.31,.83+.19*sin(i*3)),i,8)
    d.tube(m, [(-2.98, -5.64, 2.41), (-2.67, -5.61, 3.49), (-1.92, -5.49, 4.14),
               (0, -5.44, 4.43), (1.92, -5.49, 4.14), (2.67, -5.61, 3.49),
               (2.98, -5.64, 2.41)], .072, "NickWelt", 5)


def shaft(m):
    k.oval(m, [(0, y, z, w, h) for y, z, w, h in (
        (2.12, 2.91, 2.68, 6.16), (2.44, 4.21, 2.86, 5.85),
        (2.67, 4.92, 2.89, 5.55), (2.82, 5.37, 2.67, 5.14),
        (2.97, 5.83, 2.79, 5), (3.14, 6.23, 2.65, 4.87),
        (3.28, 6.83, 2.63, 4.81), (3.48, 8.1, 2.73, 4.76),
        (3.61, 9.85, 2.92, 4.88), (3.63, 11, 2.91, 4.82))],
        "NickPatent", 24, .025)
    k.oval(m, [(0, 3.58, z, w, a) for z, w, a in (
        (9.82, 2.86, 4.86), (10.19, 3.23, 5.21), (11.51, 3.22, 5.24),
        (11.91, 2.71, 4.79))], "NickWool", 24, .04)
    k.fur(m, (0, 3.58, 10.89), 2.52, 4.44, .89, 18)
    k.lights(m, [(3.32*u, 3.58+5.32*v, 10.72+.26*cos(i*1.15))
                 for i, (u, v) in enumerate(c.circle(20))], .147, True)
    # Skew the upper row around the leg so the white stripes spiral.
    rows = []
    for z,phase,w,h in ((11.26,0,2.99,5.31),(13.45,.66,3.18,6.63),
                         (13.67,.71,3.11,6.52)):
        rows.append([(w*u, 2.19+h*v, z) for u,v in c.circle(24,phase)])
    start = len(m.faces)
    m.stack(rows, ["CaneRed","NickWool"])
    for i in range(0,24,2):
        m.colors[start+i] = "CaneIvory"
    # The leather strap wraps the full ankle, with a cast frame and central tongue.
    k.oval(m, [(0, 3.42, z, w, a) for z, w, a in (
        (8.09, 2.78, 4.92), (8.21, 2.93, 5.02), (9.56, 3.03, 5.08),
        (9.68, 2.97, 4.93))], "NickWelt", 24)
    path = [(x, -1.79+.16*x*x, 8.89+z) for x, z in c.rounded(3.77, 1.99, .38, 3)]
    m.sweep(path, c.rounded(.34, .37, .08), "NickGilt", True)
    m.rod((0, -2.02, 7.86), (0, -2.02, 9.93), .145, "Brass", 8)
    m.rod((0, -2.08, 8.9), (1.77, -1.56, 8.9), .123, "Tinsel", 8)
    m.holly((-1.65, -1.63, 9.64), 1.07)
    for i in range(4):
        z = 4.93+.797*i
        y = (-2.67, -1.96, -1.54, -1.16)[i]
        for s in (-1, 1):
            a = (s*1.12, y, z)
            m.ring(a, .265, .079, "NickGilt", n=9, sides=4)
            if i < 3:
                b = (-s*1.12, (-1.96, -1.54, -1.16)[i], z+.797)
                d.tube(m, [a, (s*.57, y-.43, z+.21), (0, y-.48-.13*s, z+.39),
                           (-s*.59, b[1]-.42, z+.62), b], .132, "NickLinenCord", 6)
    d.bow(m, (0, -1.92, 7.49), 1.14)


def build():
    root = c.new_root(ASSET)
    for s, side in ((1, "L"), (-1, "R")):
        m = Mesh()
        last(m)
        shaft(m)
        d.turned(m, 0, (s*11.79, 0, 0), s*.038)
        m.emit("Boot_"+side, root)
