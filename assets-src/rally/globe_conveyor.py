"""Eight-metre conveyor. Belt carries the -Y tread and markings at a 2 m pitch."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_conveyor"
BUDGET = 1125
PITCH = 2
LENGTH = 8
BELT = "Rubber"
ROLLER = .273
AXLE_Y = LENGTH/2-ROLLER
AXLE_Z = 1-ROLLER


def roller(frame, y):
    # Only the span between the two bearing housings is exposed.
    profile = [(-1.604, .217), (-1.532, ROLLER), (-1.306, ROLLER), (-1.268, .265)]
    profile += [(-x, r) for x, r in reversed(profile)]
    frame.profile((0, y, AXLE_Z), profile, ["Brass", "Rubber", "Rubber", "Silver",
                  "Rubber", "Rubber", "Brass"], 12, 'X')


def build():
    root = c.new_root(ASSET)
    frame = c.Mesh()
    g.board(frame, (0, 0, .285), (3.93, LENGTH-.927, .57), "GlobeGunmetal", 'Y', .1)
    for s in (-1, 1):
        g.board(frame, (s*1.785, 0, .805), (.396, LENGTH, .757), "GlobeHollyRed", 'Y', .084)
        g.board(frame, (s*1.801, 0, 1.18), (.344, LENGTH, .13), "Brass", 'Y')
        for j, y in enumerate((-AXLE_Y, -1.84, 0, 1.84, AXLE_Y)):
            # Recessed bearing plates with a keyed shaft end.
            frame.profile((0, y, AXLE_Z), [(s*1.955, .254), (s*1.997, .218)], "Steel", 8, 'X')
            g.decal(frame, (s*2, y, AXLE_Z), [(u*.125, v*.125) for u, v in c.circle(6)],
                    "GlobeGunmetal", 'X', s)
            g.decal(frame, (s*1.801, y*.926, 1.247), c.rounded(.178, .74, .065),
                    "BulbRed" if j in (0, 4) else "Glow")
        for y in (-2.52, -.84, .84, 2.52):
            for k in (-1, 0, 1):
                g.decal(frame, (s*1.998, y+k*.208, .757),
                        [(-.15, .195), (-.045, .195), (.15, -.195), (.045, -.195)],
                        "Cream", 'X', s)
    for s in (-1, 1):
        roller(frame, s*AXLE_Y)
    frame.emit("Trim_Rails", root)

    belt = c.Mesh()
    # Terminate the moving run on the inboard shoulders of the rollers.
    end = AXLE_Y-.128
    belt.prism([(-end+.17, .069), (end-.17, .069), (end, .404), (end, .495),
                (-end, .495), (-end, .404)], -1.61, 1.61, BELT, 'X')
    belt.smooth[3] = False
    for j in range(4):
        y = (j-1.5)*PITCH
        for t in range(-3, 4):
            if abs(y+t*.25) < end-.033:
                g.decal(belt, (0, y+t*.25, .496), c.rounded(3.125, .055, 0), "Charcoal")
        for shift, depth, mat in ((-.55, .385, "GlobeSignal"), (-.084, .123, "Lamp")):
            g.decal(belt, (0, y+shift, .500), [(-1.14, .53), (0, 0), (1.14, .53),
                    (1.14, .53+depth), (0, depth), (-1.14, .53+depth)], mat)
        lo, hi = max(-end+.025, y-.865), min(end-.025, y+.865)
        for s in (-1, 1):
            g.decal(belt, (s*1.42, (lo+hi)/2, .499), c.rounded(.095, hi-lo, .04), "GlobeSignal")
    belt.emit("Belt", root, pos=(0, 0, .5))
