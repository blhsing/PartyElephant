from itkit_items import *

ASSET = "it_cocoa_mug"
BUDGET = 3400
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Rolled enamel rim, raised foot and strap handle.
    profile = [(.119,0),(.145,0),(.153,.012),(.157,.031),(.174,.057),(.193,.291),
               (.197,.306),(.192,.319),(.18,.323),(.172,.315),(.17,.303),(.164,.26),(.132,.038)]
    g.turn(lambda j,i:"ivory" if j>=6 else "lacquer",profile,28)
    g.tube("lacquer",[(.17,0,.254),(.202,0,.267),(.226,0,.273),(.255,0,.273),
                      (.28,0,.264),(.301,0,.248),(.314,0,.224),(.318,0,.199),
                      (.311,0,.172),(.292,0,.143),(.267,0,.117),(.237,0,.097),
                      (.2,0,.087),(.164,0,.08)],
           (.036,.027),12,Y)
    g.turn("cocoa",[(.17,.279),(.171,.288),(.164,.294)],26)
    for i in range(8):
        a = tau*i/8
        c = V((.184*sin(a),-.184*cos(a),.18))
        u = V((cos(a),sin(a),0))
        v = V((.076*sin(a),-.076*cos(a),1))
        g.panel([c+(.046 if k%2==0 else .019)*(sin(t)*u+cos(t)*v) for k,t in enumerate(circle(12))],
                "ivory",c)
    cane(g,(-.076,.064,.423),.178,-X,Z,10)
    g.egg("cream",(.015,0,.319),(.133,.13,.065),14,5)
    path,radii = [],[]
    for i in range(58):
        t = i/57
        a = 5.6*pi*t
        r = .114*(1-t)**.87
        path.append((.017+r*cos(a),r*sin(a),.309+.16*t+.058*t**12))
        radii.append(.048*(1-.42*t-.55*t**11))
    g.tube("cream",path,radii,10,Z,twist=4*pi)
    for x,y,z in [(-.087,-.081,.355),(.115,.055,.357),(.049,-.106,.379)]:
        g.turn("mallows",[(.032,-.038),(.041,-.03),(.041,.034),(.034,.04)],10,
               (x,y,z),(.45,y*3,1))
    rng = Random(13)
    for j in range(39):
        k = rng.randrange(7,53)
        a = rng.uniform(-1.2,1.2)
        t = 5.6*pi*k/57
        p = V(path[k])+.927*radii[k]*V((cos(t)*cos(a),sin(t)*cos(a),sin(a)))
        r = rng.uniform(.002,.006)
        g.egg("dust",p,(r,r,.75*r),4,2)
    return finish(ASSET,g)
