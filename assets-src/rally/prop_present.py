"""Foil-blocked gift with a tied tag. Both paper finishes retain the PAPER slot."""
import rally_common as c
from rally_props_kit import Mesh

ASSET = "prop_present"
BUDGET = 1200
SIZE = 3.0
HEIGHT = 3.86
STRAP = .49
BOW = 1.19
METALLIC_PAPER = True


def wrapping(root):
    # Set only the exported PBR factors on this asset's recolourable material.
    paper = c.material("Paper")
    if METALLIC_PAPER:
        bsdf = next(n for n in paper.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        paper.metallic = bsdf.inputs["Metallic"].default_value = .52
        paper.roughness = bsdf.inputs["Roughness"].default_value = .31
    m = Mesh()
    m.box((0, 0, (HEIGHT-.32)/2), (SIZE, SIZE, HEIGHT-.32), "Paper", .058, .11, 2)
    m.box((0, 0, HEIGHT-.18), (SIZE+.1, SIZE+.1, .36), "Paper", .046, .12, 2)
    for z, w, h in ((.125, SIZE+.013, .047), (.216, SIZE+.013, .017),
                    (HEIGHT-.309, SIZE+.112, .058), (HEIGHT-.07, SIZE+.112, .025)):
        m.box((0, 0, z), (w, w, h), "GoldMetal", 0, .106, 2)
    for axis in "XY":
        for sign in (-1, 1):
            for i in range(6):
                for side in (-1, 1):
                    u = side*(.57 if i % 2 else 1.056)
                    p = c.axial((0, 0, 0), axis, sign*(SIZE/2+.004), u, .49+.535*i)
                    m.glint(p, .134 if i % 2 else .092, "Tinsel", axis, height=.14)
    m.emit("Trim_Wrapping", root)


def build():
    root = c.new_root(ASSET)
    wrapping(root)
    m = Mesh()
    for i in range(2):
        # Follow the step under the lid, then turn over the top.
        side = [(SIZE/2-.086, .026), (SIZE/2+.024, .107),
                (SIZE/2+.024, HEIGHT-.43), (SIZE/2+.079, HEIGHT-.335),
                (SIZE/2+.079, HEIGHT-.058), (SIZE/2-.024, HEIGHT+.027+i*.044)]
        path = [(s*x, 0, z) for s in (-1, 1)
                for x, z in (side[::-1] if s < 0 else side)]
        start = len(m.verts)
        m.sweep(path, c.rounded(.034, STRAP, 0), "RubySilk", loop=True)
        for edge in (-1, 1):
            m.sweep([(x, edge*(STRAP/2-.038), z) for x, _, z in path],
                    [(a*.023, b*.019) for a, b in c.circle(3)], "GiltSilk", loop=True)
        if i == 0:
            m.verts[start:] = [(y, -x, z) for x, y, z in m.verts[start:]]
    m.emit("Trim_Ribbon", root)

    trim = Mesh()
    trim.bow((0, 0, HEIGHT+.252), BOW, tails=False)
    for s in (-1, 1):
        # Flared bias-cut tails drape over the front corners.
        rows = []
        for x, y, h in ((.04, 0, .21), (.55, -.57, .075), (.94, -1.42, .066),
                        (1.02, -1.62, -.066), (1.08, -1.67, -.49),
                        (1.15, -1.74, -.78 if s < 0 else -.54)):
            rows.append([(s*(x+u), y-v, HEIGHT+h+v+(u*.29 if h < 0 else 0))
                         for u, v in c.rounded(.38, .056, 0)])
        trim.stack(rows, "RubySilk")
    trim.emit("Trim_Bow", root)

    tag = Mesh()
    tag.sweep([(0, -.2, HEIGHT+.17), (.36, -1.49, HEIGHT+.09),
               (.43, -1.615, HEIGHT-.02), (.53, -1.64, HEIGHT-.5)],
              [(a*.018, b*.018) for a, b in c.circle(5)], "GoldMetal")
    tag.prism([(.32, 3.24), (.445, 3.45), (.635, 3.41), (.73, 3.14),
               (.58, 2.59), (.145, 2.71)], -1.663, -1.624, "Cream")
    tag.ring((.53, -1.666, 3.344), .045, .016, "Brass", n=8, sides=4)
    tag.glint((.44, -1.67, 2.968), .172, "ClaretTin", points=5)
    tag.emit("Trim_GiftTag", root)
