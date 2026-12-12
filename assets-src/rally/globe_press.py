"""Two-column drop press. Head descends 3 m to the 20 cm steel bed."""
import rally_common as c

ASSET = "globe_press"
BUDGET = 550
TOP = 4.21
BED = .20
STROKE = 3
BANDS = 7
SOLE = BED+STROKE-TOP


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    # A shallow drive-on platen with rolled approaches at both ends.
    frame.prism([(-2, 0), (2, 0), (1.68, BED-.059), (-1.68, BED-.059)], -2, 2, "Midnight", 'X')
    frame.box((0, 0, BED-.045), (2.966, 2.578, .09), "Frost", 0, .104)
    for s in (-1, 1):
        frame.box((s*1.752, 0, 2.367), (.481, 1.187, 4.51), "Red", .064)
        frame.box((s*1.754, 0, .462), (.492, 1.746, .69), "Plum", 0, .078)
        frame.box((s*1.529, 0, 2.421), (.128, .57, 4.246), "Gold", 0, .036)
        frame.box((s*1.747, 0, 4.428), (.506, 1.416, .384), "Gold", 0, .064)
    frame.box((0, 0, 4.743), (4, 1.38, .514), "Red", .09)
    frame.profile((0, 0, 0), [(4.117, .352), (4.359, .352), (4.366, .609),
                  (4.576, .609)], ["Frost", "Midnight", "Midnight"], 10)
    frame.emit("Trim_Gantry", root)

    head = c.Mesh()
    head.box((0, 0, -.145), (2.593, 1.713, .29), "Red", .057)
    head.box((0, 0, SOLE+.129), (2.884, 2.354, .258), "Midnight", .047)
    band = c.Mesh()
    rows = []
    for i in range(BANDS+1):
        row = []
        for y, z in c.rounded(2.212, .634, .056):
            shift = z*.729 if 0 < i < BANDS else 0
            row.append(((i/BANDS-.5)*2.743+shift, y, z-.506))
        rows.append(row)
    band.stack(rows, ["Gold" if i % 2 == 0 else "Plum" for i in range(BANDS)])
    stamp = head.emit("Head", root, .013, (0, 0, TOP), floor=SOLE)
    band.emit("Trim_Warning", stamp)
    shoes = c.Mesh()
    for s in (-1, 1):
        shoes.box((s*1.38, 0, -.492), (.17, .752, .629), "Midnight", 0, .049)
    shoes.emit("Trim_Slides", stamp)
