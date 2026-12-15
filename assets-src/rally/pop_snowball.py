"""Hand-compressed snowball. Centre pivot, 0.52 m outer radius."""
from math import cos, sin, tau, sqrt
from random import Random
from mathutils import Vector
from popkit_items import Geo, empty, O

ASSET = "pop_snowball"
BUDGET = 3000
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    rng = Random(238)
    planes = []
    for i in range(17):
        h = (i+.5)*2/17-1
        a = i*2.39996
        planes.append((Vector((sqrt(1-h*h)*cos(a),sqrt(1-h*h)*sin(a),h)),rng.uniform(.462,.493)))

    def pack(x,y,z):
        d = Vector((x,y,z))
        r = .501+.012*sin(9*x+3*y)*cos(14*z)+rng.uniform(-.008,.008)
        for normal, dist in planes:
            r = min(r, dist/max(.1,d.dot(normal)))
        return d*r

    g.oval("snowpack", O, (1,1,1), 36, 23, shape=pack)
    # Compressed flakes stand proud of the thumb planes in broken clusters.
    for normal, dist in planes:
        for _ in range(rng.randint(2,4)):
            axis = (normal+Vector([rng.uniform(-.19,.19) for j in range(3)])).normalized()
            w = rng.uniform(.025,.083)
            g.oval("snowpack", axis*(dist-.012), (w,.69*w,.46*w), 7, 4, axis,
                   shape=lambda x,y,z: (x,y,z*rng.uniform(.77,1.22)))
    scale = .52/max(Vector(p).length for p in g.points)
    g.points = [Vector(p)*scale for p in g.points]
    g.finish(root,"Snow")
    return root
