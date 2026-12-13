"""20 m intake cassette. Belt scrolls along local -Y at the surface centre.
Wrap the repeating cleats every 1.5 m, keeping displacement within +/-0.75 m.
The extra half metre per cassette separates the tread runs at each join.
"""
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_conveyor"
BUDGET = 4350
MANIFEST = {
    "size": [9, .3, 20],
    "attach": "Road centre at z=0. Tile 20 m along local -Y with phases matched.",
    "animated": {"Belt": "Surface centre. Local Y = .75 - ((speed*t + .75) % 1.5) metres."},
    "notes": "Gold cleats at 1.5 m pitch, 0.16 m above the rubber. For a 30 m run use two modules at .75 depth and divide local scrolling speed by .75.",
}
c.define("DriveRubber", "1C2531", rough=.74, coat=.045)
c.define("RaisedRubberTread", "303F4B", rough=.67, coat=.065)
c.define("ChevronGold", "FFB31F", rough=.31, metal=.31, coat=.77, glow=.32)


def sprocket(m, x, y):
    # Right-angle chain drives in the end cheeks. The toothed faces point up.
    start = len(m.verts)
    k.gear(m, (0, 0, 0), .495, 10, "ChevronGold")
    for i in range(start, len(m.verts)):
        u, v, h = m.verts[i]
        m.verts[i] = x+u, y+h, -.027-.163*v


def build():
    root = c.new_root(ASSET)
    bed, belt = k.Mesh(), k.Mesh()
    # A single unbroken rubber loop fills the carrier right up to the drums.
    # The tread bases are embedded into this skin throughout the scroll.
    bed.box((0, 0, -.26), (8.898, 19.975, .08), "Steel", .019, .166)
    bed.box((0, 0, -.219), (7.693, 20, .12), "DriveRubber", 0, .044)
    for t in (-1, 1):
        bed.box((0, t*9.941, -.204), (6.834, .118, .138), "DriveRubber", .019)
    for s in (-1, 1):
        x = s*4.031
        bed.box((x, 0, -.152), (.938, 20, .257), "CaneRed", .022, .079)
        bed.box((s*3.953, 0, -.177), (1.062, 19.936, .079), "Gunmetal", 0, .124)
        bed.box((s*3.324, 0, -.119), (.111, 20, .201), "Chrome", 0, .028)
        k.bias(bed, x, 0, -.018, .86, 17.815, 14)
        bed.box((s*4.437, 0, -.143), (.121, 20, .228), "WorksGold", .019)
        # Open bearing cutouts show the drums and their flared brass collars.
        for j in range(12):
            y = 1.5*j-8.25
            start = len(bed.verts)
            bed.profile((s*3.621, y, -.151),
                        [(s*u, v) for u, v in ((-.273, .119), (-.214, .149),
                         (.172, .149), (.233, .126))], "Silver", 8, 'X')
            bed.profile((s*3.521, y, -.15), [(-.074, .15), (.074, .15)], "Brass", 8, 'X')
            bed.profile((s*4.433, y, -.137), [(-.061, .137), (.061, .137)], "WorksGold", 8, 'X')
            for i in range(start, len(bed.verts)):
                u, v, h = bed.verts[i]
                bed.verts[i] = u, y+(1.279 if abs(u) > 4 else 2.577)*(v-y), h
            bed.bead((x, y, -.033), .179, d.BRIGHTS[(j+s) % 4], 7, depth=.033)
        for t in (-1, 1):
            sprocket(bed, s*3.969, t*9.428)
            start = len(bed.verts)
            for u in (-1, 1):
                d.patch(bed, [(u*a, .018, b) for a, b in ((.044, 0), (.368, -.201),
                         (.337, -.074), (.479, -.025), (.312, .036), (.37, .149))], "PineTips")
            d.bow(bed, (0, 0, 0), .452, "RubySilk", tails=False)
            bed.bead((0, -.126, -.007), .097, "GiltSilk")
            for j in range(start, len(bed.verts)):
                u, v, h = bed.verts[j]
                bed.verts[j] = s*3.946-t*u, t*(8.82-h), -.022-.084*v
        bed.box((s*3.214, 0, -.145), (.094, 20, .047), "GiltSilk", 0, .023)
    for j in range(13):
        y = 1.5*(j-6)
        # Raised two-step casting with ivory face and a broad gold return.
        k.arrow(belt, 0, y-.692, -.067, 6.397, .681, .777, "RaisedRubberTread", .112)
        k.arrow(belt, 0, y-.608, -.005, 6.218, .669, .632, "ChevronGold", .16)
        k.arrow(belt, 0, y-.512, 0, 4.205, .452, .139, "CaneIvory", .012)
        for s in (-1, 1):
            belt.box((s*2.187, y-.422, -.137), (1.812, .181, .086), "RaisedRubberTread", 0, .027)
            belt.profile((s*2.803, y+.303, 0), [(-.021, .123), (0, .11)], "Brass", 5)
    bed.emit("RollersAndBed", root)
    belt.emit("Belt", root)
