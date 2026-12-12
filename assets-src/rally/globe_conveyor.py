"""Eight-metre conveyor. Belt carries the -Y tread and markings at a 2 m pitch."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_conveyor"
BUDGET = 900
PITCH = 2
LENGTH = 8
BELT = "Rubber"


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    g.board(frame, (0, 0, .285), (3.93, LENGTH, .57), "GlobeGunmetal", 'Y', .1)
    for s in (-1, 1):
        g.board(frame, (s*1.785, 0, .805), (.396, LENGTH, .757), "GlobeHollyRed", 'Y', .084)
        g.board(frame, (s*1.801, 0, 1.18), (.344, LENGTH, .13), "Brass", 'Y')
        for j, y in enumerate((-3.36, -1.68, 0, 1.68, 3.36)):
            # Recessed bearing plates with a keyed shaft end.
            frame.profile((0, y, .712), [(s*1.955, .254), (s*1.997, .218)], "Steel", 8, 'X')
            g.decal(frame, (s*2, y, .712), [(u*.125, v*.125) for u, v in c.circle(6)],
                    "GlobeGunmetal", 'X', s)
            g.decal(frame, (s*1.801, y, 1.247), c.rounded(.178, .74, .065),
                    "BulbRed" if j in (0, 4) else "Glow")
        for y in (-2.52, -.84, .84, 2.52):
            for k in (-1, 0, 1):
                g.decal(frame, (s*1.998, y+k*.208, .757),
                        [(-.15, .195), (-.045, .195), (.15, -.195), (.045, -.195)],
                        "Cream", 'X', s)
    frame.emit("Trim_Rails", root)

    belt = c.Mesh()
    belt.prism([(-4, .218), (-3.91, .061), (3.91, .061), (4, .218),
                (4, .41), (3.952, .495), (-3.952, .495), (-4, .41)], -1.635, 1.635, BELT, 'X')
    belt.smooth[5] = False  # Keep the long rubber run optically flat.
    for j in range(4):
        y = (j-1.5)*PITCH
        for t in range(-3, 4):
            g.decal(belt, (0, y+t*.25, .496), c.rounded(3.125, .055, 0), "Charcoal")
        for shift, depth, mat in ((-.61, .435, "GlobeSignal"), (.018, .155, "Lamp")):
            g.decal(belt, (0, y+shift, .500), [(-1.14, .731), (0, 0), (1.14, .731),
                    (1.14, .731+depth), (0, depth), (-1.14, .731+depth)], mat)
        for s in (-1, 1):
            g.decal(belt, (s*1.42, y, .499), c.rounded(.095, 1.73, .04), "GlobeSignal")
    belt.emit("Belt", root, pos=(0, 0, .5))
