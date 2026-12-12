"""Comet Sled | needle nose, swept fins and a single bell rocket."""
import rally_common as c

ASSET = "car_comet_sled"
BUDGET = 2500
FRONT = (-.635, .485, .177, .128)
REAR = (.70, .485, .196, .136)
HIP = (.012, .441)
NOSE = [
    (-1.278, .48, .077, .084, .028), (-1.176, .456, .208, .198, .06),
    (-.647, .43, .644, .327, .109), (-.38, .457, .865, .409, .122),
    (-.278, .453, .846, .37, .102),
]
RUNNER = [(-1.097, .45), (-1.026, .257), (-.87, .147), (-.69, .115),
          (.85, .115), (1.064, .177)]
ENGINE = [(.371, .168), (.46, .279), (.55, .31), (.88, .31),
          (.96, .264), (1.015, .204), (1.188, .276), (1.244, .276),
          (1.244, .214), (1.105, .14)]


def build():
    root = c.new_root(ASSET)
    c.wheels(root, FRONT, REAR, "Ice", sides=12)
    c.cockpit(root, HIP, (1.252, .595), "Ice", .322)
    keel = c.Mesh()
    keel.loft([(-.99, .35, .18, .106, .04), (-.49, .265, .76, .144, .05),
               (.748, .265, .818, .149, .05), (1.015, .345, .467, .12, .04)], "Plum")
    keel.emit("Trim_Keel", root, .017)
    body = c.Mesh().loft(NOSE, "Slot", 2)
    fins = c.Mesh()
    rails = c.Mesh()
    for s in (-1, 1):
        # Outboard ski blades sweep up ahead of the partly hidden wheels.
        ski = c.Mesh()
        ski.sweep([(y, 0, z) for y, z in RUNNER], c.rounded(.124, .11, .022), "Gold")
        ski.verts = [(s*(.669+x), y, z) for y, x, z in ski.verts]
        # Swap of axes in the profile space changes handedness on one side.
        if s > 0:
            ski.faces = [f[::-1] for f in ski.faces]
        ski.emit("Trim_Runner_" + ("L" if s > 0 else "R"), root, .017)
        for y in (-.364, .404):
            rails.box((s*.514, y, .253), (.348, .083, .199), "Red", 0, .023)

        body.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .048)]
                    for y, x, z, w, h in (
                        (-.586, .278, .40, .112, .167), (-.29, .426, .455, .208, .233),
                        (.277, .464, .496, .281, .246), (.823, .508, .593, .36, .291),
                        (1.038, .578, .667, .29, .203), (1.17, .635, .754, .144, .078))],
                   "Slot")
        fins.stack([[(s*(x+u), y, z+v) for u, v in c.rounded(w, h, .022)]
                    for y, x, z, w, h in (
                        (.447, .459, .58, .081, .072), (.837, .533, .74, .099, .342),
                        (1.105, .615, .882, .062, .394), (1.14, .627, 1.046, .05, .08))],
                   "Red")
    rails.emit("Trim_Struts", root)
    body.emit("Body", root, c.CAR_INK)
    fins.emit("Trim_Tailfins", root, .018)

    tube = c.Mesh()
    tube.stack([[(r*a, y, .595+r*b) for a, b in c.circle(12)] for y, r in ENGINE],
               ["Ice", "Gold", "Frost", "Ice", "Midnight", "Caramel",
                "Gold", "Gold", "Midnight"])
    tube.emit("Trim_Rocket", root, .019)
    hot = c.Mesh()
    hot.cyl((0, 1.111, .595), .142, .023, "Glow", 'Y', 12)
    hot.emit("Trim_Ignition", root)
