"""Ribbon parachute for Santa's presents: a billowing silk canopy of twelve gores (satin-weave silk, textures/real/silk, alternating
cranberry red and ivory with a gold ribbon hem band), a spill vent at the crown, scalloped hem pulled in at each cord, twelve twisted
cords gathered at a brass ring. The attach point (the ring, where the cords meet) is the origin; the canopy is above it (+Z, glTF +Y),
about 2.4 m across, its crown 2.7 m up. Double-sided silk. SantaFlyover.MakeGift puts the origin on the lid of the present."""
import math
import bpy
from mathutils import Vector
import rally_real as rr
from rally_real import Geo, lathe, sweep, tex, flat

ASSET = "prop_gift_chute"
BUDGET = 6000
TEXTURES = False

GORES = 12
HEM_R, HEM_Z, CROWN_Z, VENT_R = 1.2, 2.0, 2.72, .12


def silk(name, hexcol):
    m = tex(name, "silk", tint=rr.srgb(hexcol), tile=.25, nstr=.7)
    m.use_backface_culling = False
    return m


def build():
    root = rr.root(ASSET)
    red = silk("SilkCranberry", "A3142A")
    ivory = silk("SilkIvory", "F2E9D8")
    hem = silk("SilkGoldHem", "D9A441")
    cord = tex("ChuteCord", "fabric", tint=rr.srgb("EDE4D2"), tile=.05)
    brass = flat("ChuteRing", "C89B3C", rough=.25, metal=1.0)
    g = Geo()
    rows, cols = 12, 8                # per gore: rows from vent to hem, columns across the gore

    def canopy(t, a):
        """Point on the canopy: t 0 (vent) .. 1 (hem), a = angle. Gores billow out between the cords; the hem is pulled in at them."""
        r = VENT_R + (HEM_R - VENT_R) * math.sin(t * math.pi / 2) ** .9
        z = CROWN_Z - (CROWN_Z - HEM_Z) * t ** 1.6
        bil = abs(math.sin(a * GORES / 2))                      # 0 on a cord, 1 mid-gore
        r *= 1 + .07 * bil * math.sin(t * math.pi * .9)
        z += .05 * bil * 4 * t * (1 - t)
        if t > .85:
            r *= 1 - .06 * (1 - bil) * (t - .85) / .15
        # silk wrinkles: fine folds radiating from the cords toward the hem
        r *= 1 + .012 * math.sin(a * GORES * 3 + t * 5) * t * (1 - bil * .5)
        return Vector((math.cos(a) * r, math.sin(a) * r, z))

    for k in range(GORES):
        a0 = 2 * math.pi * k / GORES
        mat = red if k % 2 == 0 else ivory
        grid = [[g.vert(canopy(i / rows, a0 + 2 * math.pi / GORES * j / cols)) for j in range(cols + 1)] for i in range(rows + 1)]
        for i in range(rows):
            for j in range(cols):
                uv = [(j / cols, i / rows * 2), ((j + 1) / cols, i / rows * 2), ((j + 1) / cols, (i + 1) / rows * 2), (j / cols, (i + 1) / rows * 2)]
                m = hem if i == rows - 1 else mat
                g.face((grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j]), m, uv)
        # seam tape along the cord line
        sweep(g, [canopy(i / rows, a0) * 1.004 for i in range(1, rows + 1)], [.012] * rows, hem, sides=4, cap=False)
        # the cord: from the hem at the seam down to the ring, a little slack
        top = canopy(1.0, a0)
        mid = top.lerp(Vector((0, 0, .05)), .5) + Vector((math.cos(a0), math.sin(a0), 0)) * .04
        sweep(g, [top, mid, Vector((0, 0, .06))], [.011, .01, .009], cord, sides=5, cap=False, twist=.6)
    # the vent rim
    sweep(g, [canopy(0, 2 * math.pi * k / 24) for k in range(25)], [.02] * 25, hem, sides=6, cap=False)
    lathe(g, [(.0, -.03), (.06, -.03), (.07, .0), (.06, .03), (.0, .03)], brass, n=14, c=(0, 0, .04))
    g.emit("Chute", root)
