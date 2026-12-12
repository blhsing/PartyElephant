"""Gingerbread pedestrian. Swing the four local-X joints in opposing pairs."""
import rally_common as c

ASSET = "prop_walker"
BUDGET = 650
SHOULDER = (.251, 0, 1.128)
HIP = (.148, 0, .655)
COOKIE = "Caramel"
FROSTING = "Snow"
# Stations from the pivot down to the rolled tip, local X, Z, half-width.
ARM = [(-.067, .046, .104), (.043, .017, .155), (.333, -.16, .152),
       (.421, -.225, .086)]
LEG = [(-.042, .043, .119), (.012, -.077, .169), (.132, -.512, .169),
       (.143, -.62, .126)]


def build():
    root = c.new_root(ASSET)
    biscuit = c.Mesh()
    biscuit.profile((0, 0, 1.442), [(-.176, .308), (-.123, .379),
                      (.114, .379), (.165, .308)], COOKIE, 16, 'Y')
    biscuit.stack([[(x, y, z) for x, y in c.rounded(w, d, .094)]
                   for z, w, d in ((.514, .414, .225), (.637, .602, .346),
                                   (1.10, .558, .347), (1.228, .391, .269))], COOKIE)
    biscuit.emit("Trim_Cookie", root, .016)
    for s, side in ((1, "L"), (-1, "R")):
        for label, pivot, stations in (("Arm", SHOULDER, ARM), ("Leg", HIP, LEG)):
            arm = label == "Arm"
            limb = c.Mesh()
            rows = []
            for x, z, r in stations:
                dx, dz = (.527, .85) if arm else (.962, .273)
                row = [(s*(x+u*dx), v, z+u*dz) for u, v in c.rounded(2*r, .25, .077)]
                if not arm and z == stations[-1][1]:
                    row = [(a, b, -pivot[2]) for a, b, _ in row]
                rows.append(row)
            limb.stack(rows, COOKIE)
            joint = limb.emit(label+"_"+side, root, .015, (s*pivot[0], 0, pivot[2]), -pivot[2])
            icing = c.Mesh()
            path = [(.157, -.182), (.22, -.153), (.212, -.052), (.297, .013)] if arm else [
                (-.056, -.382), (.041, -.443), (.151, -.402), (.258, -.47)]
            icing.sweep([(s*x, -.126, z) for x, z in path], c.rounded(.049, .036, 0), FROSTING)
            icing.emit("Trim_"+label+"Icing_"+side, joint)
    face = c.Mesh()
    for s in (-1, 1):
        face.ball((s*.134, -.179, 1.502), (.043, .031, .064), FROSTING, 6, 2)
    face.sweep([(x, -.18, z) for x, z in ((-.153, 1.398), (-.093, 1.343),
                (0, 1.321), (.093, 1.343), (.153, 1.398))], c.rounded(.044, .043, 0), FROSTING)
    face.sweep([(x, -.18, z) for x, z in ((-.21, 1.626), (-.094, 1.692),
                (.034, 1.649), (.14, 1.697), (.214, 1.636))], c.rounded(.04, .043, 0), FROSTING)
    for z, color in ((1.048, "Pine"), (.867, "Red"), (.691, "Gold")):
        face.ball((0, -.17, z), (.073, .074, .077), color, 7, 2)
    face.emit("Trim_Gumdrops", root)
