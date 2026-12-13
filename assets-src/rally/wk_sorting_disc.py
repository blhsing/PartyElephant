"""Peppermint indexing table. Spin turns continuously about local Z at
(0,0,0), the centre of the running surface. The motor bed stays fixed.
"""
from math import tau
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_sorting_disc"
BUDGET = 4000
MANIFEST = {
    "size": [16, .4, 16],
    "attach": "Surface centre at sorter u23, bank with road. Scale X and Y to .75 for a 6 m physical radius.",
    "animated": {"Spin": "Continuous local Z about (0,0,0). Use -omega in Blender radians/s for clockwise-positive sim."},
    "notes": "8 m art radius includes the lamp apron. The JSON effect radius is 6 m.",
}


def build():
    root = c.new_root(ASSET)
    bed, table = k.Mesh(), k.Mesh()
    bed.profile((0, 0, 0), [(-.4, 7.57), (-.36, 7.914), (-.25, 8), (-.207, 7.971),
                (-.207, 7.58), (-.149, 7.58)], "WorksBlue", 64)
    bed.profile((0, 0, 0), [(-.344, 7.945), (-.289, 7.994)], "Brass", 64)
    bed.emit("Stator", root)
    table.profile((0, 0, 0), [(-.201, 7.806), (-.154, 7.982), (-.101, 7.982),
                  (-.061, 7.883), (-.052, 7.731)], "WorksGreen", 64)
    for radius in (7.722, 6.734, 2.153):
        table.profile((0, 0, -.053), [(-.012, radius+.066), (.029, radius+.066),
                      (.029, radius-.066), (-.012, radius-.066)], "WorksGold", 48, loop=True)
    # Each pressed rib follows the same spiral as the two-tone routing marks.
    for j in range(12):
        a = j*tau/12
        rows = []
        for i in range(6):
            t = i/5
            r = 1.91+4.71*t
            b = a+.32*t*t
            rows.append([d.radial(b+q, r, -.039) for q in (.369, .042)])
        d.strip(table, rows, "CaneIvory" if j % 2 else "CaneRed")
        table.stack([[d.radial(a+.32*t*t+s/r, r, h) for s, h in
                      ((-.076, -.062), (.076, -.062), (.058, -.006), (-.058, -.006))]
                     for t in (0, .25, .5, .75, 1) for r in [2.23+4.4*t]], "Brass")
        for i in range(2):
            x, y, _ = d.radial(a+i*tau/24, 7.229, 0)
            k.lens(table, x, y, 0, .314, d.LIGHTS[(2*j+i) % 4], .084)
        k.stud(table, *d.radial(a, 1.748, -.003), .124)
    table.profile((0, 0, 0), [(-.078, 2.077), (-.026, 2.04), (-.018, 1.93)], "WorksPort", 32)
    table.profile((0, 0, 0), [(-.036, 1.461), (-.011, 1.391)], "GoldMetal", 32)
    table.cyl((0, 0, -.018), 1.266, .025, "WorksBlue", n=32)
    table.star((0, 0, -.008), 1.16, .008, "Pilot", 'Z')
    # Exposed drive nut and shadowed indexing marks around the hub.
    table.cyl((0, 0, -.009), .421, .016, "Brass", n=6)
    table.cyl((0, 0, -.004), .287, .008, "WorksBlue", n=6)
    for j in range(12):
        start = len(table.verts)
        table.prism([(5.17, .37), (5.544, 0), (5.17, -.37),
                     (5.342, 0)], -.051, -.028, "GiltSilk", 'Z')
        d.turned(table, start, (0, 0, 0), j*tau/12+.36)
    table.emit("Spin", root)
