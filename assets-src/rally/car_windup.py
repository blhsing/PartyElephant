"""Wind-Up | a pressed oval tin with a butterfly key and brass clock dial."""
import math
import rally_common as c

ASSET = "car_windup"
BUDGET = 2500
FRONT = (-.528, .578, .257, .196)
REAR = (.52, .602, .295, .212)
HIP = (.012, .639)
KEY_PIVOT = (0, .80, .813)
BRASS = "Gold"
KEY_RADIUS = .207
KEY_RAKE = math.radians(30)
KEY_TURN = math.radians(43)
SEGMENTS = 20


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR, "Caramel")
    c.cockpit(root, HIP, (1.014, .406), BRASS, .299, .22)
    case = c.Mesh()
    case.stack([c.well(w, d, 0, z, SEGMENTS, .78) for w, d, z in (
        (.816, 1.68, .264), (.928, 1.864, .325), (.944, 1.895, .437),
        (.972, 1.92, .48), (.993, 1.914, .516))],
        ["Midnight", "Midnight", BRASS, BRASS])
    case.cyl((0, .929, .406), .092, .17, "Plum", 'Y', 8)
    case.emit("Trim_Baseplate", root, .021)

    # One deep-drawn shell with an uninterrupted oval shoulder and rolled lip.
    body = c.Mesh()
    body.stack([c.well(w, d, y, z, SEGMENTS, p) for w, d, y, z, p in (
        (1.015, 1.865, 0, .484, .78), (1.098, 1.971, 0, .607, .81),
        (1.091, 1.945, 0, .699, .83), (1.044, 1.831, 0, .812, .86),
        (.948, 1.665, 0, .88, .89), (.868, 1.474, 0, .913, .91),
        (.739, .782, HIP[0], .901, .47), (.692, .676, HIP[0], .847, .38),
        (.686, .678, HIP[0], .485, .38))], "Slot", loop=True)
    body.emit("Body", root, c.CAR_INK)

    clock = c.Mesh()
    clock.cyl((0, -.595, .902), .212, .112, BRASS, n=12, rim=.022)
    clock.cyl((0, -.595, .958), .166, .013, "Midnight", n=12)
    for s, length in ((-1, .105), (1, .14)):
        clock.stack([[(s*(t*.86-v*.50), -.595-(t*.50+v*.86), .973+z)
                      for v, z in c.rounded(.038, .021, 0)] for t in (0, length)],
                    "Cream")
    clock.cyl((0, -.595, .987), .034, .025, "Red", n=6)
    for s in (-1, 1):
        clock.ball((s*.216, -.886, .669), (.095, .089, .095), "Lamp", 8, 3)
    clock.cyl((0, KEY_PIVOT[1], .866), .129, .144, "Caramel", n=10, rim=.021)
    clock.emit("Trim_Clock", root)

    # Park partway through a turn for a readable double loop from either axis.
    # Only the mesh is turned. The animation object retains identity rotation.
    key = c.Mesh()
    for s in (-1, 1):
        key.ring((s*.241, 0, 0), KEY_RADIUS, .059, BRASS, n=12, sides=6)
    ca, sa = math.cos(KEY_TURN), math.sin(KEY_TURN)
    cr, sr = math.cos(KEY_RAKE), math.sin(KEY_RAKE)
    key.verts = [(ca*x-sa*(y*cr+z*sr), sa*x+ca*(y*cr+z*sr), .582+z*cr-y*sr)
                 for x, y, z in key.verts]
    key.cyl((0, 0, .294), .066, .588, BRASS, n=8)
    key.ball((0, 0, .577), (.098, .091, .099), "Caramel", 8, 3)
    key.emit("Key", root, .021, KEY_PIVOT)
