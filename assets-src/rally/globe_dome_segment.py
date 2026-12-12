"""Low glass rim centred on +Y. Rotate 24 coincident roots around globe Z."""
import math
import rally_common as c
import rally_globe_kit as g

ASSET = "globe_dome_segment"
BUDGET = 1250
SECTORS = 24
STEPS = 8
OUTER = 40
# Each finish belongs to the edge from its station to the next one.
BASE = [(36, 0, "GlobeMarine"), (39.77, 0, "GlobeMarine"), (OUTER, .17, "Brass"),
        (OUTER, .38, "GoldMetal"), (39.84, .476, "GlobeHollyRed"),
        (39.84, 1.225, "Brass"), (OUTER, 1.33, "GoldMetal"),
        (OUTER, 1.58, "GlobeSnowShade"), (39.81, 1.91, "Powder"),
        (39.467, 2, "Powder"), (36.81, 2, "Powder"), (36.205, 1.858, "Powder"),
        (36, 1.627, "Brass"), (36, 1.458, "GoldMetal"),
        (36.14, 1.39, "GlobeSpruce"), (36.14, .489, "GoldMetal"),
        (36, .395, "Brass"), (36, .198, "GlobeMarine")]
PANE = [(38.317, 1.97), (38.69, 1.97), (38.719, 2.243),
        (38.69, 2.841), (38.602, 3.429), (38.32, 3.429),
        (38.398, 2.827), (38.413, 2.231)]


def point(angle, r, z):
    return math.sin(angle)*r, math.cos(angle)*r, z


def sector(m, profile, mat):
    angles = [(j/STEPS-.5)*c.TAU/SECTORS for j in range(STEPS+1)]
    m.stack([[point(a, r, z) for r, z in profile] for a in angles], mat, caps=False)


def snowflake(m, angle, z, size):
    # Six forked cuts on the arena-facing glass. Match its axial profile.
    for co, si in c.circle(6, c.PI/2):
        arm = []
        for u, v in ((.05, -.057), (.494, -.057), (.73, -.319), (.832, -.273),
                     (.646, -.052), (.985, -.046), (1.05, 0), (.985, .046),
                     (.646, .052), (.832, .273), (.73, .319), (.494, .057), (.05, .057)):
            dx, dz = (co*u-si*v)*size, (si*u+co*v)*size
            h = z+dz
            slope = .015/.596 if h < 2.827 else .078/.602
            radius = 38.398-(h-2.827)*slope-.014
            arm.append(point(angle+dx/radius, radius, h))
        g.sheet(m, arm, "Frost", 'Y', -1)


def build():
    root = c.new_root(ASSET)
    base = c.Mesh()
    sector(base, [(r, z) for r, z, _ in BASE], "Brass")
    base.colors[:-2] = [mat for _, _, mat in BASE]*STEPS
    base.emit("Trim_Base", root)
    pane = c.Mesh()
    sector(pane, PANE, "GlassClear")
    pane.emit("Trim_GlassLip", root)

    frame = c.Mesh()
    for radius, z, w, h in ((38.49, 2.074, .631, .216), (38.462, 3.413, .526, .174)):
        sector(frame, [(radius+u, z+v) for u, v in c.rounded(w, h, .057)], "GoldMetal")
    for s in (-1, 1):
        angle = s*c.PI/SECTORS
        frame.stack([[point(angle-s*t/38.5, r+u, z)
                      for t, u in ((0, -.266), (.101, -.266), (.101, .266), (0, .266))]
                     for r, z in ((38.51, 2.11), (38.566, 2.817), (38.46, 3.43))], "Brass")
    frame.emit("Trim_Frame", root)

    inlay = c.Mesh()
    # Two swags follow the inner radius. Snow crystals are etched into the glass.
    for s in (-1, 1):
        path = [point(s*(.64+i*.757)/36, 36.024, 1.482-.64*math.sin(c.PI*i/5))
                for i in range(6)]
        g.festoon(inlay, path, .097, n=5)
        g.holly(inlay, s*.749, 35.961, 1.484, -1, .269)
        snowflake(inlay, s*.079, 2.749, .394)
    snowflake(inlay, 0, 2.765, .462)
    inlay.profile((0, 0, .963), [(35.952, .559), (36.178, .615)], "GoldMetal", 14, 'Y')
    inlay.profile((0, 0, .963), [(35.933, .48), (35.966, .5)], "GlobeHollyRed", 14, 'Y')
    inlay.star((0, 35.899, .969), .432, .103, "Lamp")
    inlay.emit("Trim_Inlay", root)
