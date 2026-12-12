"""Biscuit hillside with two cut-stone portals and an open, recessed bore."""
import math
import rally_common as c

ASSET = "globe_train_tunnel"
BUDGET = 650
SPRING = 2.752
RADIUS = 2.46
ARCH = 11
SHOULDER = [(3.977, 3.885), (3.509, 4.78), (2.349, 5.51), (1.021, 5.78)]


def arc(t, r):
    return -r*math.cos(t), SPRING+r*math.sin(t)


def build():
    root = c.new_root(ASSET)
    hill = c.Mesh()
    path = [(-RADIUS, 0)]+[arc(i*c.PI/ARCH, RADIUS) for i in range(ARCH+1)]+[(RADIUS, 0)]
    ridge = SHOULDER+[(-x, z) for x, z in SHOULDER[::-1]]
    face = path+[(3.977, 0)]+ridge+[(-3.977, 0)]
    # Split the flat masonry faces from the dark interior of the arch.
    hill.stack([[(x, y, z) for x, z in face] for y in (-1.403, 1.403)],
               "Caramel", caps=False)
    hill.colors[:len(path)-1] = ["Midnight"]*(len(path)-1)
    hill.emit("Trim_Hillside", root, c.PROP_INK, floor=0)

    trim = c.Mesh()
    snow = [(x, z+.22) for x, z in ridge]+[(x, z-.068) for x, z in ridge[::-1]]
    trim.stack([[(x, y, z) for x, z in snow] for y in (-1.551, 1.551)], "Snow", caps=False)
    # A single continuous lining carries the projecting brass lips on both faces.
    liner = c.Mesh()
    section = [(-.249, -1.955), (.048, -1.955), (.048, -1.802),
               (.048, 1.802), (.048, 1.955), (-.249, 1.955)]
    liner.sweep([(x, 0, z) for x, z in path], section, "Gold")
    for i in range(len(path)-1):
        liner.colors[6*i+2] = "Midnight"
        liner.colors[6*i+5] = "Midnight"
    liner.emit("Trim_Lining", root)

    # Through-stones form matching arches with shadow gaps at both ends.
    for i in range(ARCH):
        key = i == ARCH//2
        a, b = i*c.PI/ARCH+.01, (i+1)*c.PI/ARCH-.01
        inner, outer = (2.323, 3.213) if key else (2.69, 3.092)
        block = [arc(a, inner), arc(b, inner), arc(b, outer), arc(a, outer)]
        depth = 2 if key else 1.797+.054*(i % 2)
        trim.stack([[(x, y, z) for x, z in block] for y in (-depth, depth)],
                   "Gold" if key else "Cream", caps=False)
    for s in (-1, 1):
        for j in range(3):
            x = s*2.911
            z = SPRING*(j+.5)/3
            trim.prism([(x+u, z+v) for u, v in c.rounded(.456, SPRING/3-.041, 0)],
                       -1.837, 1.837, "Cream")
        trim.box((s*3.27, 0, .331), (1.46, 3.794, .662), "Plum", 0, .088)
    trim.emit("Trim_Masonry", root)
