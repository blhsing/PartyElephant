from itkit_items import *

ASSET = "tl_sugar"
BUDGET = 1900
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Peppermint wheel in gathered, crimped foil.
    g.turn(lambda j,i: "peppermint" if 1<=j<=3 else "ivory",
           [(.078,-.048),(.099,-.037),(.108,-.023),(.108,.023),
            (.099,.037),(.078,.048)],28,axis=Y,repeat=(3,.66))
    for s in (-1,1):
        for k in range(12):
            a = tau*k/12
            g.panel([(r*sin(a+t),s*.049,r*cos(a+t)) for r,t in
                     [(.006,0),(.04,.134),(.08,.383),(.08,.622),(.04,.374),(.006,.24)]],
                    "lacquer",s*Y)
        rows = []
        # Gather into the waist before the gold tie. Fold back a thin rim so
        # the side view sees a hollow pleated cone with a serrated edge.
        profile = [(.088,.036,0),(.105,.032,.15),(.116,.022,.34),(.127,.018,.62),
                   (.137,.021,.89),(.15,.032,1.02),(.179,.051,1.15),(.199,.059,1.24),
                   (.199,.056,1.24),(.179,.048,1.15),(.15,.029,1.02),(.137,.018,.89)]
        for j,(x,r,twist) in enumerate(profile):
            row = []
            for a in circle(24):
                t = s*a+twist
                size = r*(1+.168*sin(6*a)+.036*sin(3*a))
                fold = .004*cos(12*a) if j in (7,8) else 0.
                row.append((s*(x+fold),size*cos(t),.83*size*sin(t)))
            rows.append(row)
        g.skin(rows,lambda j,i: "gilt" if j in (2,3) else "lacquer")
    return finish(ASSET,g)
