"""A hanging forked mistletoe spray with wax-white berries, a velvet bow and a gilt bell."""
from mathutils import Vector
from popkit_items import Geo, empty, Y, Z
from popkit_status import leaf, bow

ASSET = "pop_mistletoe"
BUDGET = 2600
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.hoop("brass",(0,0,.249),Y,.052,.009,16)
    for i in (-1,0,1):
        branch = Vector((.129*i,.008+.022*abs(i),-.098+.051*abs(i)))
        g.tube("pine",[(0,0,.209),(.019*i,0,.11),(.067*i,.01,.028),branch],.009,6)
        for j in (-1,1):
            off = Vector((.093*j+.041*i,.012*j,-.037))
            tip = branch+off
            g.tube("pine",[branch,tip],.007,6)
            for k in (-1,1):
                end = tip+Vector((.056*k+.036*j,.041*k,-.135+.023*j*k))
                leaf(g,tip,end,.038,(.17*k,-1,.21),False)
            for k in range(3):
                p = branch+off*(.26+.31*k)+Vector((j*.012,-.023,.019*(k%2)))
                g.oval("ivory",p,(.026,)*3,9,5)
                g.oval("nut",p+Vector((0,-.024,0)),(.005,)*3,6,3)
    bow(g,(0,-.026,.151),1.15)
    g.turn("brass",(0,-.06,.033),[(-.041,.045),(-.032,.044),(-.009,.031),
                                   (.018,.025),(.026,.011)],Z,14)
    g.oval("brass",(0,-.06,-.015),(.014,)*3,8,4)
    g.finish(root,"Sprig")
    return root
