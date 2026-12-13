"""Peppermint turnstile. Spin turns freely about Z at (0,0,1.05).
Blade_1..3 share the hub pivot. Hide unused meshes and set their local Z
angles to i*360/count before driving Spin. Zero points along -Y.
"""
from math import pi, tau, cos, sin
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, bell, lights, powder

ASSET = "wk_spin_blade"
BUDGET = 4500
MANIFEST = {
    "size": [20.918, 4.286, 18.278],
    "attach": "Ground at peppermint pivot u31. Nominal reach 12 m, base diameter 2.4 m.",
    "animated": {"Spin": "Free local Z at (0,0,1.05), 1.2 rad/s at u31.",
                 **{f"Blade_{i+1}": "Hub pivot. Hide surplus, space active meshes around Z by 360/count."
                    for i in range(3)}},
    "notes": "Rest bounds with three arms. For u31 set Blade_2 to 180 deg, hide Blade_3 and scale blade local Y by 4.1/12."
}


def arm():
    m = Mesh()
    # The return crook doubles as the hanger for a little suspended bell.
    path = [(.61+9.99*i/12, 0) for i in range(13)]
    path += [(10.6+.88*sin(i*pi/8), .88*(1-cos(i*pi/8))) for i in range(1, 9)]
    path.append((9.831, 1.76))
    m.peppermint(path, .455, sides=10, slant=.73)
    # Flare the confection from the straight run into the return curve.
    for i, (x, y, z) in enumerate(m.verts):
        j = i//10
        u, v = path[j]
        k = 1+.14286*min(1, max(0, (j-8)/4))
        m.verts[i] = (u+k*(x-u), k*y, v+k*(z-v))
    m.profile((0, 0, 0), [(.73, .567), (1.116, .552), (1.191, .472),
                           (1.267, .484)], "Brass", 8, "X")
    m.profile((9.831, 0, 1.76), [(-.126, .36), (-.04, .52),
                                  (.114, .537)], "GoldMetal", 8, "X")
    bell(m, (9.816, 0, .609), .398)
    powder(m, (10.518, 0, 2.218), (.679, .414, .29), .3, 9, 3)
    for s in (-1, 1):
        lights(m, [(1.184+1.247*i, s*.43, -.068-.369*abs(sin(i*pi/3.5)))
                   for i in range(8)], .124, int(s > 0))
    d.bow(m, (8.693, -.457, .193), .987, "WKJade")
    m.holly((8.693, -.584, .301), .478)
    d.turned(m, 0, (0, 0, 0), -pi/2)
    return m


def build():
    root = c.new_root(ASSET)
    post = Mesh()
    post.profile((0, 0, 0), [(0, 1.2), (.14, 1.2), (.24, 1.11), (.28, .83),
                             (.52, .74), (.61, .59), (.81, .56)],
                 ["Gunmetal", "Brass", "WKJade", "WKJade", "Brass", "Steel"], 16)
    for u, v in c.circle(10):
        post.bead((u*.99, v*.99, .255), .088, "GoldMetal")
    post.emit("Pedestal", root)
    hub = Mesh()
    hub.profile((0, 0, 0), [(-.551, .825), (-.474, 1.051), (.47, 1.051), (.54, .964),
                             (.59, 1.063), (.72, 1.063), (.863, .798), (.94, .415)],
                ["Brass", "ClaretTin", "ClaretTin", "Brass", "GoldMetal", "Bottle", "Bottle"], 16)
    powder(hub, (0, 0, .864), (1.023, 1.023, .414), 1, 12, 5)
    hub.profile((0, 0, 1), [(0, .382), (.304, .354), (.377, .261),
                 (.916, .215), (.978, .32), (1.085, .307), (1.194, .12)],
                ["Brass", "GoldMetal", "ClaretTin", "Brass", "GoldMetal", "Bottle"], 12)
    d.star(hub, (0, 0, 2.49), .746, "Glow", angle=-.22)
    spin = hub.emit("Spin", root, pos=(0, 0, 1.05))
    for i in range(3):
        obj = arm().emit(f"Blade_{i+1}", spin)
        obj.rotation_euler[2] = tau*i/3
