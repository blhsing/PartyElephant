"""Six carved gallopers. Rotate Platform on Z. Canopy hides the entire roof."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_carousel"
BUDGET = 2000
SIDES = 24
POLES = 6
RADIUS = 8
PITCH = 5.46
DECK = 1
EAVE = 5.24
COATS = ("Cream", "GlobeMaple", "Frost", "GlobeCherryWood", "Cream", "GlobeMaple")
SADDLES = ("GlobeHollyRed", "GlobeMarine", "GlobeSpruce")


def galloper(m, i):
    # Rounded rump, rising neck and projecting nose, in the tangent plane.
    start = len(m.verts)
    z = 2.43 if i % 2 else 2.84
    coat, saddle = COATS[i], SADDLES[i % len(SADDLES)]
    m.stack([[(a*w*.5, y, z+b*d*.56) for a, b in c.circle(6)]
             for y, w, d in ((-.99, .44, .53), (-.64, .81, .95),
                             (.53, .76, .82), (.88, .52, .67))], coat)
    m.prism([(y, z+h) for y, h in ((.22, .18), (.52, 1.09), (.67, 1.62),
             (.85, 1.35), (1.12, 1.29), (1.58, .86), (1.53, .63),
             (1.28, .56), (.99, .74), (.84, -.07))], -.271, .271, coat, 'X')
    m.prism([(y, z+h) for y, h in ((.69, 1.36), (.36, 1.2), (.09, .76),
             (.21, .81), (.01, .39), (.39, .31))], -.29, .29, "GlobeHeartwood", 'X')
    m.prism([(y, z+h) for y, h in ((-.73, .26), (-1.22, .16), (-1.56, -.38),
             (-1.83, -.52), (-1.26, -.61), (-.87, -.12))], -.19, .19, "GlobeHeartwood", 'X')
    # Opposite pairs reach and tuck. The dark last band forms the hoof.
    for s in (-1, 1):
        for fore in (-1, 1):
            reach = .64 if fore == s else .16
            m.stack([[(s*.215+r*x, fore*y+r*v, z-h) for x, v in c.circle(3)]
                     for y, h, r in ((.55, .1, .245), (.66+reach, .54, .17),
                                     (.39+reach*1.47, .99-reach*.42, .112),
                                     (.37+reach*1.47, 1.16-reach*.42, .145))],
                    [coat, coat, "GlobeGunmetal"])
        g.decal(m, (s*.276, 1.046, z+1.093), [(a*.074, b*.082) for a, b in c.circle(6)], "Rubber", 'X', s)
        g.decal(m, (s*.274, 1.064, z+.95), [(-.17, .384), (-.08, .36),
                (.12, -.299), (.014, -.24)], saddle, 'X', s)
    m.prism([(-.50, z+.37), (-.39, z-.08), (-.1, z-.28),
             (.26, z-.05), (.29, z+.47)], -.422, .422, saddle, 'X')
    g.polar(m, start, c.TAU*i/POLES, PITCH)


def build():
    root = c.new_root(ASSET)
    floor = c.Mesh()
    floor.profile((0, 0, 0), [(0, 7.79), (.12, RADIUS), (.68, RADIUS),
                  (.86, RADIUS), (DECK, 7.84), (DECK, 7.24)],
                  ["GlobeHollyRed", "GlobeHollyRed", "GoldMetal", "GoldMetal", "GlobeSpruce"], SIDES)
    floor.colors[-1] = "GlobeMaple"
    platform = floor.emit("Platform", root)
    posts, horses = c.Mesh(), c.Mesh()
    posts.profile((0, 0, 0), [(.96, 1.13), (1.3, 1.13), (1.53, .74),
                  (4.48, .74), (4.88, 1.24), (5.32, 1.24)],
                  ["GoldMetal", "GoldMetal", "GlobeSpruce", "GoldMetal", "GoldMetal"], 9)
    for i, (x, y) in enumerate(c.circle(POLES)):
        posts.profile((x*PITCH, y*PITCH, 0), [(.998, .29), (1.3, .112),
                      (4.75, .112), (5.23, .29)], "GoldMetal", 6)
        galloper(horses, i)
    posts.emit("Trim_Poles", platform)
    horses.emit("Trim_Gallopers", platform)

    roof = c.Mesh()
    roof.stack([[(x*r, y*r, z-(.36 if row == 1 and j % 2 else 0))
                 for j, (x, y) in enumerate(c.circle(SIDES))]
                for row, (r, z) in enumerate(((7.57, EAVE-.16), (7.83, EAVE-.23),
                    (7.91, EAVE+.08), (7.84, EAVE+.28), (5.1, 6.06), (.8, 7.55)))],
               ["GoldMetal", "GlobeMarine", "GoldMetal", "GlobeHollyRed", "GlobeHollyRed"])
    for i in range(3*SIDES, 5*SIDES):
        if i//2 % 2:
            roof.colors[i] = "Cream"
    roof.colors[-2] = "GlobeCherryWood"
    # Gilded lower piping follows the scallops, alternating clear and jewel bulbs.
    path = [(7.82*x, 7.82*y, EAVE-.17-.36*(i % 2))
            for i, (x, y) in enumerate(c.circle(SIDES))]
    roof.stack([[(x*(1+u/7.82), y*(1+u/7.82), z+v)
                 for u, v in ((-.06, .021), (.046, -.064), (.046, .032))]
                for x, y, z in path], "Brass", loop=True)
    for i, (x, y, z) in enumerate(path):
        roof.ball((x, y, z-.088), (.15, .15, .187), g.LIGHTS[i % 4], 5, 1)
    canopy = roof.emit("Canopy", platform)
    crown = c.Mesh()
    crown.profile((0, 0, 0), [(7.34, 1.19), (7.62, .89), (7.94, .32)], "GoldMetal", 10)
    crown.star((0, 0, 8.23), .77, .32, "GoldMetal")
    crown.emit("Trim_Finial", canopy)
