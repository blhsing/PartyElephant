"""Fort ascent. Travel -Y from z=0 at +4 to z=2 at -4."""
import rally_common as c

ASSET = "globe_fort_ramp"
BUDGET = 300
HALF = 4
RISE = 2
STEPS = 7


def build():
    root = c.new_root(ASSET)
    ramp = c.Mesh()
    ramp.prism([(-HALF, 0), (HALF, 0), (-HALF, RISE)], -2, 2, "Caramel", 'X')
    # Side rails follow the pitch, including a rolled icing bead.
    for s in (-1, 1):
        for h, z, w, mat in ((.35, .175, .287, "Red"), (.111, .334, .303, "Cream")):
            ramp.stack([[(s*1.842+u, y, z+v+alt) for u, v in c.rounded(w, h, .046)]
                        for y, alt in ((HALF, 0), (-HALF, RISE))], mat)
    ramp.emit("Trim_Ramp", root)
    tread = c.Mesh()
    for j in range(1, STEPS+1):
        y = HALF-2*HALF*j/(STEPS+1)
        tread.stack([[(x, y+u, RISE*(HALF-y-u)/(2*HALF)+v)
                      for u, v in c.rounded(.132, .031, .008)]
                     for x in (-1.762, 1.762)], "Cream", caps=True)
    tread.emit("Trim_Treads", root)
