"""Six-metre crossing arm. Closed along +X, positive Z rotation opens towards +Y."""
import rally_common as c

ASSET = "prop_rail_switch_barrier"
BUDGET = 560
PIVOT = (0, 0, 1.19)
REACH = 6.0
STRIPES = 9
PAINT = ("Red", "Snow")


def build():
    root = c.new_root(ASSET)
    base = c.Mesh()
    base.box((0, 0, .19), (1.202, 1.202, .38), "Midnight", .091, .212)
    base.box((0, 0, .629), (.806, .806, .633), "Red", .08, .154)
    base.profile((0, 0, 0), [(.859, .351), (.902, .495), (.968, .495),
                 (1.003, .29), (1.438, .188)], ["Gold", "Gold", "Midnight", "Midnight"], 10)
    base.emit("Trim_Pedestal", root)
    arm = c.Mesh()
    rows = []
    for i in range(STRIPES+1):
        row = []
        for y, z in c.rounded(.369, .431, .075):
            pitch = .631*z if 0 < i < STRIPES else 0
            x = -.655+(REACH+.655)*i/STRIPES
            row.append((x+pitch, y, z))
        rows.append(row)
    arm.stack(rows, [PAINT[i % 2] for i in range(STRIPES)])
    arm.box((-.676, 0, 0), (.378, .56, .445), "Midnight", 0, .069)
    pivot = arm.emit("Arm", root, .017, PIVOT)
    fittings = c.Mesh()
    fittings.profile((0, 0, 0), [(.186, .317), (.26, .369), (.328, .369),
                     (.38, .288), (.448, .207), (.481, .207)],
                     ["Gold", "Gold", "Gold", "Plum", "Gold"], 8)
    for s in (-1, 1):
        fittings.profile((5.657, s*.179, 0), [(s*d, r) for d, r in
                         ((-.023, .202), (.045, .212), (.074, .157), (.089, .132))],
                         ["Midnight", "Gold", "Lamp"], 6, 'Y')
    fittings.emit("Trim_Hinge", pivot)
