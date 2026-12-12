"""Small closed meshes for the Toyland props. All dimensions are in metres."""
import math
import rally_common as c

c.define("RubySilk", "CE092B", rough=.29, metal=.24, coat=.42)
c.define("GiltSilk", "FFBD45", rough=.32, metal=.63, coat=.3)
c.define("ClaretTin", "930F29", rough=.2, metal=.42, coat=1)
c.define("Bottle", "00634C", rough=.24, metal=.38, coat=.94)
c.define("Gunmetal", "262838", rough=.32, metal=.72, coat=.24)
c.define("SignalRed", "FF1626", rough=.14, coat=1, glow=4)
c.define("Honey", "FFAF25", rough=.16, coat=.9, glow=3.4)

LIGHTS = ("Bulb", "BulbRed", "Bulb", "BulbGreen", "BulbBlue")


c.define("CaneRed", "CA001D", rough=.19, coat=1)
c.define("CaneIvory", "FFF8DE", rough=.21, coat=.86)


class Mesh(c.Mesh):
    def peppermint(self, path, radius, angle=0, sides=5, bands=None, slant=.49):
        """Sweep a solid sugar stick in a radial plane with bias-cut stripes."""
        rows = []
        a, b = math.cos(angle), math.sin(angle)
        for i, (x, z) in enumerate(path):
            p, q = path[max(0, i-1)], path[min(i+1, len(path)-1)]
            dx, dz = [(v-u)/math.dist(p, q) for u, v in zip(p, q)]
            row = []
            for u, v in c.circle(sides):
                # Slant the colour seams along the tangent, keeping the round
                # section fixed through the bend so every stripe wraps around.
                bias = slant*v if 0 < i < len(path)-1 else 0
                d = x+radius*(bias*dx-u*dz)
                h = z+radius*(bias*dz+u*dx)
                row.append((a*d-b*radius*v, b*d+a*radius*v, h))
            rows.append(row)
        if bands is None:
            bands = [("CaneRed", "CaneIvory")[i % 2] for i in range(len(path)-1)]
        self.stack(rows, bands)

    def rod(self, a, b, r, color, n=6, end=None):
        """Turn a tapered shaft between two points, including axial rods."""
        length = math.dist(a, b)
        x, y, z = [(v-u)/length for u, v in zip(a, b)]
        d = math.hypot(x, y)
        u, v = (-y/d, x/d) if d else (1, 0)
        self.stack([[(p[0]+w*(i*u-j*z*v), p[1]+w*(i*v+j*z*u),
                      p[2]+w*j*(x*v-y*u)) for i, j in c.circle(n)]
                    for p, w in ((a, r), (b, r if end is None else end))], color)

    def bead(self, pos, r, color, n=6, axis='Z', depth=None):
        self.ball(pos, tuple((depth if depth is not None and axis == a else r)
                             for a in "XYZ"), color, n, 1)

    def glint(self, pos, r, color="Sparkle", axis='Y', points=4, height=.32):
        """Raised star pressed to a point on both sides."""
        count = 2*points
        verts = [c.axial(pos, axis, 0, x*w, y*w)
                 for i, (x, y) in enumerate(c.circle(count, c.PI/2))
                 for w in [r if not i % 2 else r*(.46 if points == 5 else .31)]]
        verts.extend(c.axial(pos, axis, s*r*height, 0, 0) for s in (-1, 1))
        faces = []
        for i in range(count):
            j = (i+1) % count
            faces.extend(((count, j, i), (count+1, i, j)))
        self.solid(verts, faces, [color]*len(faces), [True]*len(faces))

    def holly(self, pos, size):
        x, y, z = pos
        for s in (-1, 1):
            leaf = [(0, 0), (.48, -.04), (.42, .09), (.78, .14), (.73, .24),
                    (1, .53), (.61, .46), (.57, .6), (.29, .35), (.22, .45)]
            self.prism([(x+s*a*size, z+b*size) for a, b in leaf],
                       y-.044*size, y+.06*size, "Forest")
        for a, b in ((-.14, 0), (.14, 0), (0, .22)):
            self.ball((x+a*size, y-.1*size, z+b*size), (.164*size,)*3, "Berry", 6, 2)

    def bow(self, pos, scale, silk="RubySilk", knot="GiltSilk", tails=True):
        """Open, pinched loops. The fabric widens and rolls back at the ears."""
        x, y, z = pos
        for s in (-1, 1):
            path = [(x+s*a*scale, y+b*scale, z+d*scale) for a, b, d in (
                (.09, 0, .02), (.34, .03, .32), (.64, .06, .52), (.86, .08, .54),
                (1, .06, .38), (.99, 0, .15), (.83, -.04, -.025),
                (.56, -.055, -.09), (.28, -.045, -.055))]
            start = len(self.verts)
            self.sweep(path, c.rounded(.09*scale, .48*scale, 0), silk, loop=True)
            for i in range(start, len(self.verts)):
                a, b, d = self.verts[i]
                mid = path[(i-start)//4][1]
                width = abs(a-x)/scale
                self.verts[i] = a, mid+(b-mid)*(.46+.64*width), d+(b-mid)*(.58-width)
            if tails:
                fork = [(.015, 0), (.22, .06), (.53, -.32), (.82, -.61),
                        (.55, -.58), (.51, -.84), (.28, -.51)]
                self.prism([(x+s*a*scale, z+b*scale) for a, b in fork],
                           y+.012*scale, y+.103*scale, silk)
        self.box((x, y-.087*scale, z+.044*scale),
                 (.39*scale, .55*scale, .39*scale), knot, .102*scale)
