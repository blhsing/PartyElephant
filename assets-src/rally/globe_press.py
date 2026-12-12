"""Drop forge. Head rides the chrome guides down 3 m onto the steel bed."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_press"
BUDGET = 1100
TOP = 4.21
BED = .20
STROKE = 3
BANDS = 7
SOLE = BED+STROKE-TOP


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    frame.prism([(-2, 0), (2, 0), (1.68, BED-.06), (-1.68, BED-.06)], -2, 2, "GlobeGunmetal", 'X')
    frame.box((0, 0, BED-.044), (2.966, 2.578, .088), "Steel", .036)
    for s in (-1, 1):
        g.board(frame, (s*1.805, 0, 2.407), (.372, 1.205, 4.51), "GlobeHollyRed", 'Z', .075)
        frame.box((s*1.75, 0, .277), (.50, 1.784, .326), "GlobeGunmetal", .067)
        frame.profile((s*1.536, 0, 0), [(.137, .092), (4.63, .092)], "Chrome", 10)
        for z in (.335, 4.354):
            frame.box((s*1.72, 0, z), (.552, 1.368, .192), "Brass", 0, .065)
        for t in (-1, 1):
            for z in (1.135, 3.978, 4.742):
                frame.profile((s*1.805, 0, z), [(t*.586, .102), (t*.724, .088)], "Silver", 6, 'Y')
            g.decal(frame, (s*1.795, t*.606, 2.55), c.rounded(.11, 2.223, .05),
                    "BulbRed", 'Y', t)
            g.decal(frame, (s*1.13, t*.701, 4.727), c.rounded(.648, .109, .041),
                    "Lamp", 'Y', t)
    frame.box((0, 0, 4.74), (4, 1.392, .52), "GlobeHollyRed", .086)
    # Magnetic pickup on the crossbeam. The hammer drops freely on its guides.
    frame.profile((0, 0, 0), [(4.207, .417), (4.374, .417), (4.397, .635),
                  (4.574, .635)], ["Chrome", "GlobeGunmetal", "Brass"], 12)
    for t in (-1, 1):
        g.star(frame, (0, t*.704, 4.73), .232, "GoldMetal", 'Y', t, 5)
        for d in (-1, 1):
            g.holly(frame, d*.525, t*.705, 4.737, t, .224)
    # Paired limit switches and the brass stops for the hammer.
    for x in (-.71, .71):
        frame.profile((x, 0, 0), [(4.204, .116), (4.316, .116),
                      (4.356, .171), (4.55, .171)], ["Rubber", "Brass", "Brass"], 7)
    frame.emit("Trim_Gantry", root)

    head = c.Mesh()
    head.box((0, 0, -.137), (2.616, 1.785, .274), "GlobeHollyRed", .064)
    head.box((0, 0, SOLE+.129), (2.875, 2.354, .258), "Steel", .048)
    head.box((0, 0, -.506), (2.748, 2.21, .634), "Rubber", .048)
    stamp = head.emit("Head", root, pos=(0, 0, TOP))
    band = c.Mesh()
    for s in (-1, 1):
        for i in range(BANDS):
            x = (i-(BANDS-1)/2)*.364
            g.decal(band, (x, s*1.11, -.506), [(-.157, .26), (0, .053),
                    (.157, .26), (.157, -.05), (0, -.26), (-.157, -.05)], "GlobeSignal", 'Y', s)
        g.decal(band, (0, s*1.182, SOLE+.126), c.rounded(2.484, .082, .031),
                "BulbRed", 'Y', s)
    band.emit("Trim_Warning", stamp)
    shoes = c.Mesh()
    for s in (-1, 1):
        shoes.box((s*1.45, 0, -.493), (.31, .775, .568), "GlobeGunmetal", 0, .063)
        for z in (-.315, -.676):
            shoes.box((s*1.455, 0, z), (.318, .784, .079), "GoldMetal", 0, .055)
    shoes.emit("Trim_Slides", stamp)
