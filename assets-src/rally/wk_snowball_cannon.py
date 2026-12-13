"""Snowmaker on a painted toy carriage. Barrel pitches about the two
cheek bearings at (0,0,1.1), local X from 0 to -12 degrees, facing -Y.
"""
import rally_common as c
import rally_deco_kit as d
from wkkit_hazards import Mesh, lights, powder

ASSET = "wk_snowball_cannon"
BUDGET = 4600
MANIFEST = {
    "size": [4.25, 2.12, 3],
    "attach": "Ground at carriage centre on volley side -1, u56. Aim local -Y across the road.",
    "animated": {"Barrel": "Local X at (0,0,1.1), 0 to -12 degrees."},
    "notes": "Mouth centre is (0,-1.5,0) in Barrel space. Carriage width 2.6 m. Leave room on +X for the parcel of snowballs."
}


def parcel(m):
    # A separate festive bundle on the verge, with broad crossed webbing
    # following the rounded triangle of a four-ball pyramid.
    x, y = 2.165, -.15
    m.box((x, y, .099), (1.523, 1.531, .198), "WKHoneyOak", .045)
    m.box((x, y, .176), (1.542, 1.548, .076), "Brass", 0, .055)
    for dx, dy, z in ((-.361, -.361, .565), (.361, -.361, .565),
                      (0, .321, .565), (0, -.127, 1.131)):
        m.ball((x+dx, y+dy, z), (.372,)*3, "Powder", 10, 5)
    for s in (-1, 1):
        d.strip(m, [[(x+s*a, y-.133+v, z) for v in (-.109, .109)]
                    for a, z in ((.763, .026), (.764, .577), (.677, .835), (.287, 1.414),
                                 (.164, 1.487), (0, 1.517))], "RubySilk")
        d.strip(m, [[(x+u, y+v*s-.076, z) for u in (-.102, .102)]
                    for v, z in ((.701, .014), (.71, .614), (.561, 1.04), (.23, 1.433),
                                 (0, 1.531))], "GiltSilk")
    d.bow(m, (x, y-.153, 1.542), .483, "RubySilk", tails=False)
    # Short pennant yard visible above the bundle and clear of the moving toy.
    m.profile((1.502, .832, 0), [(0, .122), (.18, .126), (.241, .058),
              (1.986, .042)], "WKTeak", 8)
    m.bead((1.502, .832, 2.029), .091, "GoldMetal")
    m.rod((1.452, .832, 1.934), (2.95, .832, 1.934), .034, "Brass")
    for i, color in enumerate(("RubySilk", "GiltSilk", "WKFirBunting")):
        a = 1.803+.455*i
        m.prism([(a-.212, 1.935), (a+.212, 1.935), (a+.086, 1.433)],
                .799, .844, color)
        m.glint((a, .793, 1.794), .095, "Lamp", points=5)


c.define("WKFirBunting", "008354", .6, coat=.18)


def build():
    root = c.new_root(ASSET)
    m = Mesh()
    for s in (-1, 1):
        m.box((s*.762, .16, .276), (.336, 2.36, .23), "WKTeak", .065)
        m.box((s*.762, .16, .397), (.353, 2.34, .07), "Brass", .024)
    m.box((0, -.244, .237), (1.51, .365, .163), "WKTeak", .035)
    for y in (-.69, .97):
        m.cyl((0, y, .23), .07, 1.66, "Steel", 'X', 8)
        for s in (-1, 1):
            p = (s*1.068, y, .43)
            m.cyl((s*.966, y, .43), .107, .357, "Steel", 'X', 8)
            m.profile(p, [(-.115, .32), (-.106, .406), (-.075, .43), (.075, .43),
                          (.106, .406), (.115, .32)], "Gunmetal", 12, 'X')
            m.cyl((s*1.182, y, .43), .332, .055, "ClaretTin", 'X', 14, .02)
            m.ring((s*1.212, y, .43), .284, .026, "WKFoil", 'X', 14, 4)
            m.glint((s*1.214, y, .43), .268, "GiltSilk", 'X', 6)
            m.bead((s*1.231, y, .43), .099, "Silver", axis='X', depth=.069)
    for s in (-1, 1):
        m.prism([(-.94, .394), (-.79, .658), (-.46, .85), (-.31, 1.278),
                 (-.16, 1.397), (.19, 1.397), (.41, 1.19), (.53, .87),
                 (1.249, .591), (1.31, .394)], s*.693, s*.922, "Bottle", 'X')
        m.smooth[-2:] = [False, False]
        m.cyl((s*.815, 0, 1.1), .231, .509, "Brass", 'X', 12, .035)
        m.cyl((s*1.08, 0, 1.1), .156, .089, "Steel", 'X', 8, .02)
        m.glint((s*1.124, 0, 1.1), .13, "Lamp", 'X', 5)
        m.rod((s*.928, -.67, .49), (s*.928, -.21, 1.097), .045, "WKFoil")
        powder(m, (s*.797, .014, 1.38), (.173, .293, .158), s, 8, 2)
        powder(m, (s*.788, .953, .68), (.174, .25, .17), s*.75, 8, 2)
    # Swag of swallowtail pennants and bulbs on the trailing board.
    m.box((0, 1.32, .459), (1.826, .143, .309), "ClaretTin", .035)
    for i in range(5):
        x = (i-2)*.333
        m.prism([(x-.154, .574), (x+.154, .574), (x+.118, .241), (x, .338),
                 (x-.118, .241)], 1.392, 1.407, ("GiltSilk", "Bottle")[i % 2])
    lights(m, [(.265*i, 1.4587, .525+.011*i*i) for i in range(-3, 4)], .055)
    m.emit("Carriage", root)
    pile = Mesh()
    parcel(pile)
    pile.emit("SnowballBundle", root)

    b = Mesh()
    # Rolled lip, inset dark throat, deep enamel flutes and domed back.
    b.profile((0, 0, 0), [(-1.5, .566), (-1.5, .632), (-1.45, .675),
              (-1.277, .675), (-1.208, .567), (-.984, .515), (-.66, .512),
              (.366, .616), (.77, .608), (1.066, .497), (1.263, .29),
              (1.311, .078), (1.29, .033), (-.72, .033), (-.79, .389),
              (-1.421, .546)], ["GoldMetal", "GoldMetal", "Brass", "GoldMetal",
              "ClaretTin", "ClaretTin", "ClaretTin", "ClaretTin", "ClaretTin",
              "ClaretTin", "ClaretTin", "Brass", "Gunmetal", "Gunmetal",
              "Gunmetal", "Brass"], 24, 'Y', True)
    b.cyl((0, -.73, 0), .37, .04, "Gunmetal", 'Y', 16)
    for y, r in ((-1.08, .568), (-.53, .559), (.473, .649), (.801, .635)):
        b.profile((0, y, 0), [(-.043, r-.048), (-.037, r), (.037, r),
                               (.043, r-.048)], "GoldMetal", 18, 'Y', True)
    for i, (u, v) in enumerate(c.circle(16)):
        b.bead((u*.67, -1.36, v*.67), .03, d.LIGHTS[i % 4])
    b.cyl((0, .638, 0), .632, .205, "RubySilk", 'Y', 20, .02)
    start = len(b.verts)
    b.bow((0, 0, 0), .508)
    d.turned(b, start, (0, 1.267, .255), c.PI)
    for s in (-1, 1):
        for j in range(3):
            b.glint((s*.502, -.686, .047+(j-1)*.194), .101, "WKFoil", 'X', 5)
    b.holly((0, -1.122, .493), .331)
    powder(b, (0, -.075, .557), (.39, .453, .223), 1.3, 12, 4)
    b.emit("Barrel", root, pos=(0, 0, 1.1))
