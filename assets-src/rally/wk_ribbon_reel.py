"""Ceiling clevis with a brocade spool. Reel_1 freely turns on local X
through (0,0,-0.87). Tail hangs from the fixed take-off guide.
"""
from math import pi, sin
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_ribbon_reel"
BUDGET = 2500
MANIFEST = {
    "size": [1.22, 2.7, 1.14],
    "attach": "Top shoe against hall ceiling, off the racing line. Hangs along -Z.",
    "animated": {"Reel_1": "Continuous local X rotation at (0,0,-0.87), either direction."},
    "notes": "1 m flanges. Stationary striped tail threads over the front guide.",
}


def build():
    root = c.new_root(ASSET)
    iron, roll = k.Mesh(), k.Mesh()
    iron.box((0, 0, -.052), (1.22, .476, .104), "WorksGreen", .019)
    iron.box((0, 0, -.115), (.769, .506, .077), "WorksGold", .016)
    iron.cyl((0, 0, -.87), .071, 1.21, "Steel", 'X', 12)
    for s in (-1, 1):
        x = s*.532
        iron.prism([(-.148, -.081), (.148, -.081), (.079, -.883), (-.08, -.883)],
                   x-.035, x+.035, "WorksGreen", 'X')
        iron.rod((x, 0, -.87), (x, -.53, -.984), .046, "Brass", 7)
        iron.cyl((x, 0, -.87), .132, .098, "WorksGold", 'X', 12, .012)
        iron.cyl((s*.589, 0, -.87), .069, .042, "ClaretTin", 'X', 6)
        iron.cyl((x, -.53, -.984), .088, .099, "Bottle", 'X', 10)
        for t in (-1, 1):
            iron.cyl((s*.46, t*.136, -.12), .052, .054, "Brass", n=6)
        roll.profile((s*.382, 0, 0), [(s*a, r) for a, r in (
                     (-.038, .464), (-.017, .5), (.024, .5), (.045, .454))],
                     "WorksGold", 24, 'X')
        roll.cyl((s*.43, 0, 0), .41, .024, "WorksPort", 'X', 24)
        roll.star((s*.45, 0, 0), .352, .021, "GiltSilk", 'X')
        for i, (u, v) in enumerate(c.circle(10, pi/10)):
            roll.bead((s*.457, .371*u, .371*v), .026, d.LIGHTS[i % 4], 6)
    roll.profile((0, 0, 0), [(-.358, .397), (-.33, .435), (.33, .435),
                 (.358, .397)], "RubySilk", 28, 'X')
    for x in (-.263, .263):
        roll.profile((x, 0, 0), [(-.018, .439), (.018, .439)], "Tinsel", 28, 'X')
    iron.cyl((0, -.53, -.984), .083, 1.11, "WorksGold", 'X', 12)
    # V-cut hem, curled face and gold selvedges, sampled on the same folds.
    sections = [(-.429, -.79), (-.471, -.86), (-.588, -.907), (-.621, -.997),
                (-.598, -1.21), (-.479, -1.44), (-.463, -1.64), (-.552, -1.93),
                (-.604, -2.16), (-.557, -2.37), (-.434, -2.7)]

    def edge(i, u, offset=0):
        y, z = sections[i]
        return (.319*u+.087*sin(i*.78), y+.039*u*sin(i*.91)-offset,
                z+(.256*(1-abs(u)) if i == len(sections)-1 else 0))

    for s in (-1, 1):
        d.strip(iron, [[edge(i, a) for a in (0, s)] for i in range(len(sections))], "RubySilk")
        d.strip(iron, [[edge(i, a*s, .005) for a in (.77, .88)]
                       for i in range(len(sections))], "GiltSilk")
    iron.bow((0, -.263, -.133), .188)
    for j in (4, 6, 8):
        x, y, z = edge(j, 0, .008)
        iron.glint((x, y, z), .143 if j == 6 else .104, "GiltSilk", 'Y', 5, .18)
    iron.holly((0, -.155, -.484), .282)
    iron.box((0, -.035, -.312), (.176, .179, .449), "Bottle", .026)
    for s in (-1, 1):
        iron.cyl((s*.531, -.063, -.323), .069, .179, "Brass", 'Y', 8)
        iron.bead((s*.531, -.148, -.323), .057, "BulbRed")
        for a, b in c.circle(5, pi/2):
            roll.bead((s*.466, .286*a, .286*b), .033, "Brass", 6)
        roll.ring((s*.442, 0, 0), .409, .014, "Tinsel", 'X', 24, 4)
    for x in (-.368, .368):
        iron.rod((x, -.129, -.067), (x*.32, -.073, -.389), .028, "Brass")
        iron.cyl((x, -.248, -.093), .045, .034, "Brass", 'Y', 6)
    for i in range(10):
        d.bead(roll, (0, .439*sin(i*pi/5), .439*sin(i*pi/5+pi/2)),
               .031, "GiltSilk", 5)
    iron.emit("ClevisAndStreamer", root)
    roll.emit("Reel_1", root, pos=(0, 0, -.87))
