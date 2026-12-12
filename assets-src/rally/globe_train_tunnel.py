"""Two snowbound stone portals, lanterns and a dark open bore. 8 x 4 m."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_train_tunnel"
BUDGET = 1500
SPRING = 2.752
RADIUS = 2.46
ARCH = 11
SHOULDER = [(3.977, 3.885), (3.509, 4.78), (2.349, 5.51), (1.021, 5.78)]


def arc(t, r):
    return -r*math.cos(t), SPRING+r*math.sin(t)


def lantern(m, x, s):
    y = s*1.715
    m.prism([(x+u, 2.636+v) for u, v in c.rounded(.527, .864, 0)],
            s*1.405, s*1.558, "GlobeHollyRed")
    m.profile((x, y, 0), [(2.143, .135), (2.241, .269), (2.321, .204),
              (2.92, .247), (2.944, .285), (3.154, .083)],
              ["GlobeGunmetal", "Brass", "Window", "Brass", "GlobeSpruce"], 6)
    m.ball((x, y, 3.103), (.171, .17, .109), "Powder", 5, 1)
    for d in (-1, 1):
        m.prism([(x+d*u, z) for u, z in ((.13, 2.28), (.17, 2.28),
                 (.204, 2.94), (.161, 2.94))], s*1.815, s*1.884, "Brass")


def build():
    root = c.new_root(ASSET)
    hill = c.Mesh()
    path = [(-RADIUS, 0)]+[arc(i*c.PI/ARCH, RADIUS) for i in range(ARCH+1)]+[(RADIUS, 0)]
    ridge = SHOULDER+[(-x, z) for x, z in SHOULDER[::-1]]
    face = path+[(3.977, 0)]+ridge+[(-3.977, 0)]
    hill.stack([[(x, y, z) for x, z in face] for y in (-1.403, 1.403)],
               "GlobeGranite", caps=False)
    hill.colors[:len(path)-1] = ["GlobeGunmetal"]*(len(path)-1)
    hill.emit("Trim_Hillside", root)
    liner = c.Mesh()
    section = [(-.249, -1.955), (.048, -1.955), (.048, -1.802),
               (.048, 1.802), (.048, 1.955), (-.249, 1.955)]
    liner.sweep([(x, 0, z) for x, z in path], section, "Brass")
    for i in range(len(path)-1):
        liner.colors[6*i+2] = "GlobeMarine"
        liner.colors[6*i+5] = "GlobeGunmetal"
    liner.emit("Trim_Lining", root)

    trim = c.Mesh()
    for i in range(ARCH):
        key = i == ARCH//2
        a, b = i*c.PI/ARCH+.008, (i+1)*c.PI/ARCH-.008
        inner, outer = (2.323, 3.213) if key else (2.688, 3.092)
        depth = 1.937 if key else 1.797+.054*(i % 2)
        # Projecting dressed voussoirs with chamfers around both mouths.
        trim.stack([[(x, y, z) for x, z in (arc(a+k, inner+k*3), arc(b-k, inner+k*3),
                     arc(b-k, outer-k*3), arc(a+k, outer-k*3))]
                    for k, y in ((.016, -depth), (0, .07-depth),
                                 (0, depth-.07), (.016, depth))],
                   "GlobeHollyRed" if key else ("GlobeAshlar" if i % 2 else "GlobeLimestone"), caps=False)
    for s in (-1, 1):
        for j in range(3):
            x, z = s*2.911, SPRING*(j+.5)/3
            trim.prism([(x+u, z+v) for u, v in c.rounded(.456, SPRING/3-.041, .044)],
                       -1.837, 1.837, "GlobeLimestone" if j % 2 else "GlobeAshlar")
        trim.box((s*3.27, 0, .331), (1.46, 3.794, .662), "GlobeMarine", 0, .088)
        for j in range(4):
            trim.prism([(s*3.584+u, 1.015+j*.693+v) for u, v in c.rounded(.794, .662, 0)],
                       -1.429, 1.429, "GlobeGranite" if j % 2 else "GlobeAshlar")
    trim.emit("Trim_Masonry", root)
    snow = c.Mesh()
    snow.stack([[(x, y, z+dz) for y, dz in ((-1.61, -.106), (-1.676, .032),
                 (-1.52, .22), (1.52, .22), (1.676, .032), (1.61, -.106))]
                for x, z in ridge], "Powder")
    for s in (-1, 1):
        for d in (-1, 1):
            lantern(snow, d*3.543, s)
            for i in range(5):
                x, z = arc((i+.5)*c.PI/ARCH, 2.867)
                y = s*(1.805+.054*(i % 2))
                snow.ball((x*d, y, z), (.091, .08, .102), g.LIGHTS[i % 4], 5, 1)
        snow.star((0, s*1.958, 5.495), .302, .074, "GoldMetal")
        g.star(snow, (0, s*2, 5.495), .198, "Glow", 'Y', s, 5)
        # A recessed marker on each reveal remains visible from the opposite portal.
        for depth, w, h, key in ((2.405, .706, .414, "Brass"), (2.401, .565, .298, "Lamp")):
            g.decal(snow, (s*depth, 0, 2.188), c.rounded(w, h, .069), key, 'X', -s)
        # Flush caged light at the crown, above the lowest point of the keystone.
        snow.box((0, s*.814, 5.176), (.648, .836, .137), "Brass", 0, .091)
        snow.box((0, s*.814, 5.093), (.544, .722, .064), "Bulb", 0, .068)
        for t in (-1, 1):
            snow.prism([(x, s*.814+t*.18+y) for x, y in c.rounded(.592, .048, 0)],
                       5.057, 5.12, "GlobeGunmetal", 'Z')
    snow.emit("Trim_Lanterns", root)
