"""Longitudinal freight shuttle. Platform slides on local Y at its top
centre, +/-0.375 m for the 16.25 m gap and 15.5 m in-game platform.
"""
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_moving_platform"
BUDGET = 4450
c.define("AmberBeacon", "FF910F", rough=.16, glow=4.4, coat=1)
MANIFEST = {
    "size": [9, 2.4, 10],
    "attach": "Centre root in the gap at road height. Rails run along Y.",
    "animated": {"Platform": "Top centre, translate local Y by Smid - PlatformCentre(t), +/-0.375 m for shuttle."},
    "notes": "10 m deck with 0.6 m fascia, rails down to -1.1 m and beacons to +1.3 m. For u47-48 scale Platform depth to 1.55 and Rails to the gap depth / 10. Period 3.3 s, phase 0.5.",
}


def build():
    root = c.new_root(ASSET)
    rail, deck = k.Mesh(), k.Mesh()
    for s in (-1, 1):
        x = s*2.789
        # Three flanges, a travelling bearing saddle and a bright piston rod.
        for z, w, h, key in ((-1.016, .916, .168, "WorksGreen"), (-.849, .33, .367, "Steel"),
                             (-.653, .824, .145, "Brass")):
            rail.box((x, 0, z), (w, 10, h), key, 0, .028)
        rail.cyl((s*3.897, 0, -.809), .173, 10, "Chrome", 'Y', 12)
        for end in (-1, 1):
            rail.profile((s*3.897, end*4.09, -.809),
                         [(-.91, .238), (-.819, .271), (.819, .271), (.91, .238)],
                         "ClaretTin", 12, 'Y')
            for t in (-1, 1):
                rail.profile((s*3.897, end*4.09+t*.737, -.809),
                             [(-.084, .289), (.084, .289)], "WorksGold", 10, 'Y')
            deck.box((s*3.371, end*2.014, -.593), (1.399, .674, .474), "Bottle", .063)
            deck.cyl((s*3.897, end*2.014, -.809), .257, .732, "WorksGold", 'Y', 10)
    for y in (-4.38, 0, 4.38):
        rail.box((0, y, -.991), (8.123, .47, .197), "WorksBlue", 0, .072)
        for x in (-.864, .864):
            rail.cyl((x, y, -.869), .157, .069, "Brass", n=6)
    rail.emit("Rails", root)

    deck.box((0, 0, -.35), (9, 10, .50), "WorksPort", .043, .37, 2)
    deck.box((0, 0, -.113), (8.95, 9.94, .126), "WorksGold", .024, .34)
    deck.box((0, 0, -.073), (8.8, 9.84, .095), "WorksGreen", 0, .32)
    for i in range(11):
        deck.box(((i-5)*.636, 0, -.041), (.614, 8.05, .066),
                 "Beech" if i % 3 else "Ginger", .012)
    for s in (-1, 1):
        k.bias(deck, s*3.939, 0, -.018, .63, 8.1, 9, 0 if s > 0 else c.PI)
        k.bias(deck, 0, s*4.481, -.018, .59, 7.09, 8, s*c.PI/2)
        for j in range(7):
            k.stud(deck, s*3.31, (j-3)*1.204, 0, .165)
        for t in (-1, 1):
            x, y = s*3.934, t*4.421
            deck.box((x, y, -.069), (.85, .84, .099), "WorksBlue", .026, .15)
            if s == t:
                deck.profile((x, y, 0), [(-.076, .367), (.104, .367), (.191, .206),
                             (.646, .161), (.738, .332), (.82, .332)], "WorksGold", 12)
                deck.cyl((x, y, .437), .218, .393, "WorksPort", n=10)
                deck.profile((x, y, 0), [(.796, .272), (1.113, .292), (1.244, .21),
                             (1.3, .093)], "AmberBeacon", 14)
                deck.ring((x, y, .852), .287, .034, "WorksBlue", 'Z', 12, 4)
            else:
                k.lens(deck, x, y, 0, .319, "SignalRed")
            # Snow collects on the outboard corners of the bolted warning plates.
            deck.ball((x+.223*s, y+.244*t, -.021), (.161, .135, .021), "Powder", 7, 3)
            for u in (-1, 1):
                k.stud(deck, x+u*.303, y-t*.317, 0, .093)
            # Red enamel truss gussets and brass nut plates on the side fascia.
            for j in range(3):
                a = t*(.87+1.49*j)
                deck.cyl((s*4.469, a, -.359), .159, .062, "Brass", 'X', 6)
                deck.rod((s*4.479, a-.46, -.542), (s*4.479, a+.46, -.184),
                         .021, "GoldMetal", 4)
        start = len(deck.verts)
        for y in (-3.31, -2.52):
            k.arrow(deck, 0, y, -.001, 3.85, .54, .278, "CaneIvory")
        d.turned(deck, start, (0, 0, 0), c.PI if s < 0 else 0)
    deck.cyl((0, 0, -.024), 1.69, .039, "Brass", n=32)
    deck.cyl((0, 0, -.018), 1.52, .031, "WorksPort", n=32)
    deck.star((0, 0, -.006), 1.35, .012, "GiltSilk", 'Z')
    for i, (u, v) in enumerate(c.circle(12)):
        k.lens(deck, 1.89*u, 1.89*v, 0, .126, d.LIGHTS[i % 4], .045)
    for s in (-1, 1):
        for t in (-1, 1):
            deck.glint((s*2.674, t*2.966, -.006), .384, "WorksPort", 'Z', 5, .015)
            for j in range(3):
                deck.glint((s*(2.372+j*.293), t*2.213, -.006), .113,
                           "GiltSilk", 'Z', height=.048)
    deck.emit("Platform", root)
