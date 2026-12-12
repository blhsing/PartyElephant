"""Swinging holiday ornament. The mesh origin is the top of its hanging eye."""
import math
import rally_common as c

ASSET = "prop_bauble"
BUDGET = 460
RADIUS = 1.0
EYE = .212
WIRE = .046
CENTRE = -1.528
SEGMENTS = 16
CAP_SIDES = 10
STRIPES = ["Red", "Red", "Red", "Gold", "Cream", "Cream", "Gold", "Red", "Red", "Red"]


def build():
    root = c.new_root(ASSET)
    ball = c.Mesh()
    ball.ball((0, 0, CENTRE), (RADIUS,)*3, STRIPES, SEGMENTS, 9)
    # Scalloped gilding framing a zigzag cream sash, cut into the same surface.
    for i in range(1, len(ball.verts)-1):
        row, col = divmod(i-1, SEGMENTS)
        if 2 <= row <= 6:
            angle = c.PI*(row+1)/10 + (-1 if col % 2 else 1)*.097
            t = c.TAU*col/SEGMENTS
            r = RADIUS*math.sin(angle)
            ball.verts[i] = (r*math.cos(t), r*math.sin(t), CENTRE-RADIUS*math.cos(angle))
    swing = ball.emit("Swing", root, c.PROP_INK)
    cap = c.Mesh()
    cap.stack([[(x*r, y*r, z+(.056 if i % 2 and j == 0 else 0))
                for i, (x, y) in enumerate(c.circle(CAP_SIDES))]
               for j, (z, r) in enumerate(((-.653, .34),
                                            (-.421, .267), (-.383, .172)))],
              "Gold")
    cap.ring((0, 0, -EYE-WIRE), EYE, WIRE, "Gold", n=12, sides=4)
    cap.emit("Trim_Hanger", swing)
