from itkit_items import *

ASSET = "it_mistletoe"
BUDGET = 3200
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    bow(g,(0,-.05,-.166),.91)
    for s in (-1,1):
        for k in range(2):
            p = V((s*.012,.022,-.133))
            q = V((s*(.222-.146*k),.121-.173*k,-.48-.167*k+.032*s))
            fork = p.lerp(q,.59)+Y*.034+X*(s*.023)
            g.tube("sage",[p,fork,q],[.021,.017,.012],7)
            if not k:
                for m in (-1,1):
                    leaf(g,fork,(s*(.115+m*.139),-.086,-.211+m*.043),.062,
                         "sage",(.354*s,-1,.61*m))
            for m in (-1,1):
                d = V((s*(.091+.16*m),.108*m,-.248-.034*k+.055*m))
                leaf(g,q,d,.074,"sage",(s*.18,-1,.34))
            for j in range(3):
                berry = q+V((.066*(j-1),-.037-.048*(j==1),-.034-.076*(j==1)))
                g.egg("pearl",berry,(.062,.063,.067),9,5)
                g.egg("brass",berry+V((0,-.032,-.054)),(.012,.012,.009),5,3)
    return finish(ASSET,g)
