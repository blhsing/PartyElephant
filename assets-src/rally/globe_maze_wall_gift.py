"""Double-sided wrapped parcels for the Snow Globe maze, spanning one 4 m cell."""
import rally_common as c
import rally_deco_kit as d
from rally_props_kit import Mesh
import wkkit_gifts as g

ASSET = "globe_maze_wall_gift"
BUDGET = 2070
MANIFEST = {
    "size": [4, 3, 1],
    "attach": "Snap base centre to a Snow Globe maze cell. Span along X.",
    "animated": {},
    "notes": "Two striped parcels with four oversized bows. PAPER tints the sash edges.",
}

# Each side reads as a pair of crossed sashes from the opposite end of the maze.
# Account for the projection of the folded ribbons at the two snap planes.
PACKS = ((-.904, 2.17813, "WrapStripeRed", "SatinChampagne", .914),
         (1.096, 1.79413, "WrapStripeGreen", "SatinRuby", .769))


def face_bow(m, z, size, silk):
    """Cant the two ears up from the face and fan the tails down the package."""
    start = len(m.verts)
    g.bow(m, (0, 0, 0), size, silk, segments=17, knot=False)
    # The gold pin covers the centre. Give it a soft backing inside the
    # shallow wall recess and keep the denser geometry on the exposed ears.
    m.ball((0, -.045*size, .221*size), (.257*size, .324*size, .216*size), silk, 6, 3)
    peak = max(h for x, y, h in m.verts[start:])
    m.verts[start:] = [(x, -.388-.112*h/peak, z+.78*y+.92*h-.11*size)
                       for x, y, h in m.verts[start:]]


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    for i, (x, w, paper, silk, span) in enumerate(PACKS):
        h = 2.89369
        first = len(m.verts)
        g.parcel(m, (w, .79, h), paper, silk, width=.401, compact=True)
        waist = h*(.57 if i else .493)
        g.hem(m, w-.041, .782, waist-.184, .368, silk, .036)
        # Weave the recolourable selvage across the visible faces only.
        for side in (-1, 1):
            for s in (-1, 1):
                d.patch(m, [(u, side*.394, waist+.146*s+v)
                            for u, v in c.rounded(w-.097, .034, 0)][::-side], "Paper")
        for j in range(2):
            start = len(m.verts)
            face_bow(m, waist, span, silk)
            # Foil seal pins the gathered centre to the sash on either face.
            m.glint((0, -.463, waist+.019), .115, "GoldMetal",
                    points=5, height=.23)
            d.turned(m, start, (0, 0, 0), c.PI*j)
        if i:
            # Small folded card threaded between the falling ruby tails.
            g.tag(m, (.069, -.422, waist-.35), .384,
                  [(0, -.438, waist), (.027, -.43, waist-.21)], .183)
        # A single tapered snow roll runs along the exposed rim of each lid.
        g.drift(m, (0, .386 if i else -.386, h), w-.071, .607, .117,
                1.83+i, 0 if i else c.PI, 12)
        d.turned(m, first, (x, 0, 0), 0)
    m.emit("Trim_Parcels", root)
