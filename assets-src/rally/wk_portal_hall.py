"""14 x 7 m clear. Workshop banner, strapped beams and illuminated soffit."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_buildings as k

ASSET = "wk_portal_hall"
BUDGET = 6300
MANIFEST = {
    "size": [16, 10.697, 4],
    "attach": "Toy Works entrance u7. Road centre at grade, decorated face -Y upstream.",
    "animated": {},
    "notes": "14 x 7 m clear. Workshop banner, strapped beams and illuminated soffit.",
}


def build():
    root = c.new_root(ASSET)
    k.portal(root, "WkChestnut", "WkFirShutter", "Brass", "Lamp")
    m = Mesh()
    k.blocks(m, ("WkFirShutter", "Bottle"), 18)
    # Cross-braced woodwork visible on the outside of each pier.
    for s in (-1, 1):
        for y in (-1.435, .185, 1.816):
            m.box((s*7.92, y, 3.615), (.148, .259, 6.154), "WkOakPlank", 0, .043)
            for z in (1.146, 3.521, 6.038):
                m.cyl((s*7.953, y, z), .129, .092, "Brass", "X", 6)
        for y in (-1.435, .185):
            for z in (.717, 6.479):
                m.rod((s*7.918, y, z), (s*7.918, y+1.631, 3.52),
                      .079, "WkOakPlank", 5)
    # Scalloped cascade of fairy lights following the inner brass moulding.
    for i in range(-15, 16):
        a = .082*i
        x = 7.098*k.sin(a)
        z = 7+2.098*k.cos(a)
        length = min(z-7.146, .351+.813*(.5+.5*k.cos(i*1.063)))
        m.rod((x, -1.83, z), (x, -1.83, z-length), .026, "Brass", 4)
        for j in range(1, 4):
            m.bead((x, -1.83, z-length*j/3), .112 if j==3 else .076,
                   d.LIGHTS[(i+j) % 4], 5)
    # Three lined swallowtail standards, each with a wrapped gift appliqué.
    for i in (-1, 0, 1):
        x, z = i*2.49, 9.794-abs(i)*.293
        w = 1.15 if i==0 else .869
        h = 2.538 if i==0 else 1.951
        m.cyl((x, -1.885, z), .071, w*2+.415, "Brass", "X", 8)
        for s in (-1, 1):
            m.bead((x+s*(w+.21), -1.883, z), .116, "GoldMetal")
        for border, mat in ((0, "Gold"), (.083, "RubySilk" if i==0 else "WkBannerFabric")):
            b = w-border
            d.patch(m, [(x+u, -1.934-.084*border, z+v) for u, v in
                        ((-b, -h+border*1.6), (0, -h+.437+border),
                         (b, -h+border*1.6), (b, -border), (-b, -border))], mat)
        mid = z-.982*w
        k.panel(m, x, -1.95, mid, w*1.083, w*.819, "WkLetter", .076)
        k.panel(m, x, -1.961, mid+.302*w, w*1.239, w*.22, "Gold")
        k.panel(m, x, -1.971, mid, w*.213, w*.88, "Satin")
        start = len(m.verts)
        d.bow(m, (x, -1.969, mid+.448*w), .516*w, "GiltSilk", False)
        for j in range(start, len(m.verts)):
            u, y, v = m.verts[j]
            m.verts[j] = u, -1.969+(y+1.969)*.117, v
    m.emit("GiftStandardsAndFairyCurtain", root)
