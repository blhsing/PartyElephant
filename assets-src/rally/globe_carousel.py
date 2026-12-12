"""Six carved gallopers. Rotate Platform on Z. Canopy hides the entire roof."""
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_carousel"
BUDGET = 2200
SIDES = 24
POLES = 6
RADIUS = 8
PITCH = 5.97
DECK = 1
EAVE = 6.16
HORSE_SCALE = (1.48, 1.48, 1.375)
c.define("GlobeScarletSilk", "FA072D", rough=.36, metal=.08, coat=.46)
c.define("GlobeIvorySilk", "FFF5CB", rough=.43, coat=.49)
COATS = ("Cream", "GlobeMaple", "Frost", "GlobeCherryWood", "Cream", "GlobeMaple")
SADDLES = ("GlobeHollyRed", "GlobeMarine", "GlobeSpruce")


def galloper(m, i):
    # Rounded rump, rising neck and projecting nose, in the tangent plane.
    start = len(m.verts)
    z = 2.61 if i % 2 else 2.88
    coat, saddle = COATS[i], SADDLES[i % len(SADDLES)]
    m.stack([[(a*w*.5, y, z+b*d*.56) for a, b in c.circle(6)]
             for y, w, d in ((-.99, .44, .53), (-.64, .81, .95),
                             (.53, .76, .82), (.88, .52, .67))], coat)
    m.prism([(y, z+h) for y, h in ((.22, .18), (.52, 1.09), (.65, 1.616),
             (.85, 1.35), (1.12, 1.29), (1.62, .864), (1.54, .563),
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
                     for y, h, r in ((.55, .1, .266), (.66+reach, .54, .17),
                                     (.39+reach*1.47, .99-reach*.42, .112),
                                     (.37+reach*1.47, 1.16-reach*.42, .145))],
                    [coat, coat, "GlobeGunmetal"])
        g.decal(m, (s*.276, 1.046, z+1.093), [(a*.074, b*.082) for a, b in c.circle(6)], "Rubber", 'X', s)
        g.decal(m, (s*.274, 1.064, z+.95), [(-.17, .384), (-.08, .36),
                (.12, -.299), (.014, -.24)], saddle, 'X', s)
        # Contrasting embroidery follows the point of the blanket.
        g.decal(m, (s*.466, -.084, z-.257), [(-.378, .174), (0, -.109), (.366, .165),
                (.369, .072), (0, -.214), (-.377, .071)], "Tinsel", 'X', s)
    m.prism([(-.564, z+.45), (-.513, z-.175), (-.084, z-.512),
             (.36, z-.18), (.358, z+.464)], -.46, .46, saddle, 'X')
    m.prism([(-.528, z+.567), (-.218, z+.452), (.338, z+.562),
             (.259, z+.318), (-.461, z+.326)], -.433, .433, "GlobeHeartwood", 'X')
    sx, sy, sz = HORSE_SCALE
    m.verts[start:] = [(x*sx, y*sy, z+(h-z)*sz) for x, y, h in m.verts[start:]]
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
    posts.profile((0, 0, 0), [(.96, 1.13), (1.3, 1.13), (1.53, .942),
                  (5.38, .942), (5.76, 1.31), (EAVE, 1.31)],
                  ["GoldMetal", "GoldMetal", "Chrome", "GoldMetal", "GoldMetal"], 12)
    for i, (x, y) in enumerate(c.circle(POLES)):
        posts.profile((x*PITCH, y*PITCH, 0), [(.998, .29), (1.3, .128),
                      (EAVE-.69, .128), (EAVE, .334)], "GoldMetal", 6)
        galloper(horses, i)
    posts.emit("Trim_Poles", platform)
    horses.emit("Trim_Gallopers", platform)

    roof = c.Mesh()
    roof.stack([[(x*r, y*r, z-(.405 if row == 1 and j % 2 else 0))
                 for j, (x, y) in enumerate(c.circle(SIDES))]
                for row, (r, z) in enumerate(((7.57, EAVE-.116), (7.767, EAVE-.264),
                    (7.925, EAVE+.071), (7.84, EAVE+.307), (5.1, 6.712), (.8, 7.423)))],
               ["GoldMetal", "GlobeMarine", "GoldMetal", "GlobeScarletSilk", "GlobeScarletSilk"])
    for i in range(3*SIDES, 5*SIDES):
        if i//2 % 2:
            roof.colors[i] = "GlobeIvorySilk"
    roof.colors[-2] = "GlobeCherryWood"
    # Gilded lower piping follows the scallops, alternating clear and jewel bulbs.
    path = [(7.764*x, 7.764*y, EAVE-.259-.405*(i % 2))
            for i, (x, y) in enumerate(c.circle(SIDES))]
    roof.stack([[(x*(1+u/7.764), y*(1+u/7.764), z+v)
                 for u, v in ((-.088, .021), (.096, -.071), (.089, .091))]
                for x, y, z in path], "GoldMetal", loop=True)
    for i, (x, y, z) in enumerate(path):
        roof.ball((x, y, z-.114), (.228, .228, .266), g.LIGHTS[i % 4], 5, 1)
    canopy = roof.emit("Canopy", platform)
    crown = c.Mesh()
    crown.profile((0, 0, 0), [(7.29, 1.19), (7.484, .86), (7.74, .36)], "GoldMetal", 10)
    crown.star((0, 0, 7.96), 1.04, .389, "GoldMetal")
    for s in (-1, 1):
        g.star(crown, (0, s*.198, 7.96), .701, "Glow", 'Y', s, 5)
    crown.emit("Trim_Finial", canopy)
