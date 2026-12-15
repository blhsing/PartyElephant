"""Double-loop clockwork key. Centred vertically, stem down, rotates around local Z."""
from math import cos, sin, tau
from popkit_items import Geo, empty, O, Y, Z

ASSET = "pop_windup_key"
BUDGET = 2600
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.turn("brass",O,[(-.603,.127),(-.582,.141),(-.384,.141),(-.363,.122),
                      (-.346,.086),(.033,.086),(.059,.147),(.109,.151),(.142,.115)],Z,20)
    for h,r in ((-.556,.141),(-.392,.141),(-.293,.089),(-.011,.089),(.072,.147)):
        g.hoop("brass",(0,0,h),Z,r,.015,20)
    g.rod("navy",(0,0,-.262),(0,0,-.041),.088,20)
    g.box("eye",(0,0,-.602),(.142,.142,.009),.003)
    for s in (-1,1):
        # Rolled lips on both sides of two broad, pierced, cast lobes.
        c = (s*.231,0,.329)
        g.turn("brass",c,[(-.049,.159),(-.064,.174),(-.064,.246),(-.041,.268),
                          (.041,.268),(.064,.246),(.064,.174),(.049,.159),(-.049,.159)],
               Y,28,False)
        for sign in (-1,1):
            g.hoop("brass",(c[0],sign*.064,c[2]),Y,.225,.009,24,5)
        g.oval("brass",(s*.093,0,.163),(.173,.061,.064),12,6,(.53*s,0,1),(.88,0,-.53*s))
    g.oval("brass",(0,0,.242),(.132,.09,.194),14,7)
    for s in (-1,1):
        g.hoop("brass",(0,.084*s,.236),Y,.078,.013,16)
        g.oval("ruby",(0,.088*s,.236),(.074,.074,.032),12,6,Y)
    g.finish(root,"Key")
    return root
