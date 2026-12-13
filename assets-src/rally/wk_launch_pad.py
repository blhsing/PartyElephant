"""Spring-loaded takeoff. Pad pivots at the entry hinge (0,5,0) on local X.
Use 0 to -2 degrees for a firing kick. Rest lip rises 0.24 m towards -Y.
"""
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_launch_pad"
BUDGET = 3900
c.define("SledRed", "FF1428", rough=.243, coat=.98, glow=.21)
c.define("SledYellow", "FFE16A", rough=.174, metal=.08, coat=.497, glow=4.65)
c.define("LipGold", "FFF5B1", rough=.171, coat=.333, glow=5.15)
MANIFEST = {
    "size": [9, .4, 10],
    "attach": "Entry flush at road height, lip towards local -Y. Centre on launch zone.",
    "animated": {"Pad": "Local X from 0 to -2 degrees about entry (0,5,0), return to 0."},
    "notes": "Resting top ramps from 0 to +0.24 m. Visual kick only, launch impulse comes from data.",
}


def build():
    root = c.new_root(ASSET)
    base, pad = k.Mesh(), k.Mesh()
    base.box((0, 0, -.125), (8.96, 10, .07), "SledRed", .022, .65, 2)
    for s in (-1, 1):
        base.cyl((s*2.75, 4.93, -.091), .069, 2.46, "Brass", 'X', 10)
        for j in range(3):
            x = s*(1.1+j*1.25)
            base.profile((x, -4.35, -.028), [(-.099, .297), (.099, .297)], "WorksPort", 10)
            base.profile((x, -4.35, .10), [(-.055, .187), (.055, .187)], "Chrome", 10)
            for z in (-.058, .045):
                base.profile((x, -4.35, z), [(-.017, .328), (.017, .328)], "WorksGold", 10)
        base.prism([(-4.91, -.103), (-1.43, -.103), (-4.91, .112)],
                   s*3.82, s*4.02, "Brass", 'X')

    pad.box((0, 0, -.06), (9, 10, .082), "CaneRed", .018, .658, 3)
    pad.box((0, 0, -.036), (8.83, 9.84, .044), "CaneIvory", 0, .59, 3)
    pad.box((0, 0, -.026), (8.162, 9.215, .037), "SledRed", 0, .51, 3)
    # A racetrack-shaped ring of bulbs leaves the jet arrows unbroken.
    for i, (x, y) in enumerate(c.rounded(7.777, 8.514, 1.48, 4)):
        k.lens(pad, x, y, 0, .33, d.LIGHTS[i % 4])
    for s in (-1, 1):
        for j in range(5):
            t = j-2
            k.lens(pad, s*3.902, t*.91, 0, .31, ("Pilot", "HotCore")[j % 2])
            k.lens(pad, t*.791, s*4.259, 0, .288, ("ArcMint", "Bulb")[j % 2])
        k.bias(pad, s*3.289, 0, -.006, .499, 5.47, 7, 0 if s < 0 else c.PI)
        for y in (-3.53, 3.53):
            pad.glint((s*2.94, y, -.005), .41, "StarGold", 'Z', 5, .012)
    for j in range(3):
        y = -3.63+2.45*j
        k.arrow(pad, 0, y-.12, -.005, 5.98, 1.09, 1.057, "CaneIvory")
        k.arrow(pad, 0, y, -.003, 5.71, 1.034, .839, "Flame")
        k.arrow(pad, 0, y+.11, 0, 5.441, .981, .636, "SledYellow")
        k.arrow(pad, 0, y+1.124, -.002, 4.04, .74, .182, "LipGold")
    pad.box((0, -4.777, -.022), (7.635, .427, .044), "LipGold", 0, .046)
    # Keeper screws and a row of exposed thrust nozzles in the nose.
    for s in (-1, 1):
        for y in (-3.83, -2.276, 0, 2.276, 3.83):
            k.stud(pad, s*(3.488 if abs(y) > 3 else 4.334), y, 0, .084)
        for j in range(3):
            x = s*(1.1+1.25*j)
            base.profile((x, -4.744, .014), [(-.162, .113), (-.009, .076),
                         (.171, .076)], "WorksGold", 8, 'Y')
            base.cyl((x, -4.915, .014), .081, .033, "Pilot", 'Y', 8)
    base.emit("Catapult", root)
    # Warp the entire assembled sled together, including its enamel inlays.
    pad.verts = [(x, y-5, z+.024*(5-y)) for x, y, z in pad.verts]
    pad.emit("Pad", root, pos=(0, 5, 0))
