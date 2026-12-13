"""Double-sided wrapped parcels for the Snow Globe maze, spanning one 4 m cell."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_gifts as g

ASSET = "globe_maze_wall_gift"
BUDGET = 1800
MANIFEST = {
    "size": [4, 3, 1],
    "attach": "Snap base centre to a Snow Globe maze cell. Span along X.",
    "animated": {},
    "notes": "Three parcels with six face bows. PAPER is the tintable selvage.",
}

# X, base, width, height, wrap, satin. Allow for strap thickness and top dusting.
PACKS = ((-.904, 0, 2.17813, 1.302, "WrapStripeRed", "SatinChampagne"),
         (-.904, 1.313, 2.17813, 1.58292, "WrapDotsGreen", "SatinRuby"),
         (1.096, 0, 1.79413, 2.89592, "WrapSnowNavy", "SatinPearl"))


def face_bow(m, z, size, silk):
    """Cant the two ears up from the face and fan the tails down the package."""
    start = len(m.verts)
    g.bow(m, (0, 0, 0), size, silk)
    peak = max(h for x, y, h in m.verts[start:])
    m.verts[start:] = [(x, -.388-.112*h/peak, z+.78*y+.92*h-.11*size)
                       for x, y, h in m.verts[start:]]


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    for i, (x, z, w, h, paper, silk) in enumerate(PACKS):
        first = len(m.verts)
        g.parcel(m, (w, .79, h), paper, silk, width=.296, compact=True)
        waist = h*.515
        g.hem(m, w-.025, .782, waist-.125, .25, silk, .036)
        # Weave the recolourable selvage across the visible faces only.
        for side in (-1, 1):
            for s in (-1, 1):
                d.patch(m, [(u, side*.394, waist+.097*s+v)
                            for u, v in c.rounded(w-.097, .023, 0)][::-side], "Paper")
        for j in range(2):
            start = len(m.verts)
            face_bow(m, waist, (.57, .646, .682)[i], silk)
            # Foil seal pins the gathered centre to the sash on either face.
            m.glint((0, -.463, waist+.019), .088 if i else .074, "GoldMetal",
                    points=5, height=.23)
            d.turned(m, start, (0, 0, 0), c.PI*j)
        if i == 2:
            # Small folded card threaded between the falling ivory tails.
            g.tag(m, (.069, -.422, waist-.35), .384,
                  [(0, -.438, waist), (.027, -.43, waist-.21)], .183)
        if i:
            for sign in (-1, 1):
                g.powder(m, (sign*.273*w, sign*.161, h+.006),
                         (.428*w, .476, .165), sign*i, 9)
        d.turned(m, first, (x, 0, z), 0)
    m.emit("Trim_Parcels", root)
