"""Right-hand reject hopper. Lid opens 0 to -104 degrees about local X
at the rear pintle (0, 1.43, 3.1). The front discharge chute stays fixed.
"""
import rally_common as c
import rally_deco_kit as d
import wkkit_factory as k

ASSET = "wk_reject_bin"
BUDGET = 4000
HINGE = (0, 1.43, 3.1)
MANIFEST = {
    "size": [5.19, 4.44, 5.92],
    "attach": "Foot on first deck to driver's right beside rejects u7.75-8.2. Mouth faces -Y.",
    "animated": {"Lid": "Rear hinge (0,1.43,3.1), local X 0 closed to -104 degrees open."},
    "notes": "Place beside the trapdoor. Leave 6.35 m clear for the opening lid.",
}


def build():
    root = c.new_root(ASSET)
    m, lid = k.Mesh(), k.Mesh()
    for s in (-1, 1):
        m.box((s*1.367, .07, .171), (.578, 3.25, .342), "WorksBlue", .066)
        for t in (-1, 1):
            m.cyl((s*1.367, t*1.327, .352), .154, .088, "WorksGold", n=6)
            m.rod((s*1.367, t*1.041, .333), (s*1.884, t*1.319, 2.901),
                  .127, "Brass", 8)
        m.cyl((s*1.75, .26, 1.624), .782, .165, "WorksGreen", 'X', 12)
        m.glint((s*1.853, .26, 1.624), .57, "GiltSilk", 'X', 5, .145)
        m.cyl((s*1.631, 1.43, 3.1), .164, .527, "WorksGold", 'X', 10)
        lid.cyl((s*1.095, 0, 0), .152, .452, "Bottle", 'X', 10)
        lid.box((s*1.095, -.523, .147), (.215, 1.112, .131), "Brass", .024)
        for y in (-.397, -.884):
            k.stud(lid, s*1.095, y, .239)
    m.cyl(HINGE, .084, 4.2, "Steel", 'X', 10)
    # Return the outer shell down the inside to an actual recessed floor.
    m.stack([[(x, y, z) for x, y in c.rounded(w, h, .139)] for z, w, h in (
        (.31, 2.97, 2.18), (.611, 3.16, 2.411), (2.79, 3.919, 2.96),
        (3, 4.16, 3.06), (3, 3.66, 2.617), (.64, 2.72, 2.02))],
        ["WorksBlue", "WorksPort", "WorksGold", "Brass", "DriveMat"])
    m.box((0, -1.464, 1.52), (2.56, .39, 1.474), "WorksGold", .076)
    m.box((0, -1.641, 1.52), (2.218, .121, 1.209), "WorksBlue", .043)
    for j in range(6):
        m.box(((j-2.5)*.33, -1.721, 1.854), (.31, .054, .427),
              "CaneIvory" if j % 2 else "CaneRed", 0, .028)
    m.prism([(-2.957, .411), (-1.511, .897), (-1.511, 1.021), (-2.957, .553)],
            -1.15, 1.15, "Steel", 'X')
    for s in (-1, 1):
        m.prism([(-2.96, .39), (-1.546, .877), (-1.55, 1.463), (-2.96, .747)],
                s*1.075, s*1.216, "WorksGreen", 'X')
        m.rod((s*1.143, -2.93, .741), (s*1.143, -1.572, 1.438), .061, "Brass")
    m.bow((0, -1.569, 2.59), .646)
    # Outboard alarm mast stays beyond the rotating cover.
    m.box((2.017, .693, 1.81), (.555, .506, 1.126), "Bottle", .076)
    m.profile((2.281, .693, 0), [(2.06, .109), (3.788, .109), (3.87, .312),
              (3.993, .312)], "Brass", 10)
    m.profile((2.281, .693, 4), [(-.036, .264), (.242, .264), (.38, .198),
              (.437, .086)], "SignalRed", 12)
    m.ring((2.281, .693, 4.01), .259, .025, "WorksBlue", 'Z', 12, 4)
    # Rear drive and offset reducer. The return duct sits below the pintle.
    m.box((0, 2.031, 1.373), (3.223, 1.858, 1.889), "WorksGreen", .149, .271, 2)
    m.box((0, 2.126, 2.326), (3.392, 1.568, .144), "WorksGold", .064)
    for j in range(7):
        m.box(((j-3)*.358, 2.178, 2.42), (.172, 1.066, .104), "CastIron", 0, .038)
    m.box((-1.986, .471, 1.479), (1.149, 1.548, 1.238), "Bottle", .092)
    m.cyl((-2.056, -.307, 1.541), .537, .224, "WorksBlue", 'Y', 16)
    k.gear(m, (-2.056, -.471, 1.541), .537)
    k.gauge(m, (-2.036, -.339, 2.354), .427)
    m.rod((-2.036, -.218, 1.875), (-2.036, -.218, 2.429), .147, "Brass")
    for s in (-1, 1):
        m.rod((s*1.979, 1.383, 3.05), (s*1.979, 1.915, 1.602), .078, "Chrome", 8)
        m.rod((s*1.979, 1.722, 2.126), (s*1.979, 2.254, .677), .174, "ClaretTin", 8)
        m.cyl((s*1.697, 2.249, .693), .206, .857, "Brass", 'X', 8)
        m.rod((s*1.251, -1.228, .628), (s*1.104, -2.738, .448), .073, "Brass")
        m.rod((s*1.237, -1.453, .173), (s*1.093, -2.605, .488), .087, "Bottle")
        for j in range(5):
            m.bead((s*1.129, -1.675, 1.044+.224*j), .081, d.LIGHTS[j % 4], 7)
    # Warning beacon cage with a chased brass crown and a red inner globe.
    for u, v in c.circle(6):
        m.rod((2.281+.268*u, .693+.268*v, 4.01),
              (2.281+.205*u, .693+.205*v, 4.368), .022, "Brass", 4)
    m.ring((2.281, .693, 4.369), .199, .028, "Brass", 'Z', 12, 4)
    for s in (-1, 1):
        for j in range(4):
            d.bauble(m, (s*(.774+.215*j), -1.612, 2.68+.049*j), .082,
                     d.JEWELS[(j+1) % 5], 6, False)
    m.holly((1.294, -1.47, 2.547), .477)
    m.holly((-1.294, -1.47, 2.547), .477)
    m.emit("RejectChute", root)

    lid.box((0, -1.489, .013), (4.106, 3.01, .212), "WorksGreen", .066, .155)
    lid.box((0, -1.507, .087), (3.918, 2.824, .148), "WorksPort", .04, .118)
    for s in (-1, 1):
        k.bias(lid, s*1.641, -1.53, .167, .405, 2.66, 5)
        start = len(lid.verts)
        lid.box((0, 0, .207), (2.533, .35, .102), "CaneIvory", .021)
        d.turned(lid, start, (0, -1.609, .003*s), s*.778)
    for x in (-.49, .49):
        lid.cyl((x, -2.673, .257), .102, .224, "Brass", n=8)
    lid.cyl((0, -2.673, .367), .099, 1.139, "WorksGold", 'X', 10)
    for j, (x, y) in enumerate(c.circle(16)):
        k.lens(lid, x*1.313, -1.608+y*.947, .197, .084,
               ("Pilot", "SignalRed")[j % 2], .044)
    lid.emit("Lid", root, pos=HINGE)
