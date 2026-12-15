"""A horizontal evergreen garland. Centre pivot at the level of the woven stem."""
from math import cos, sin, tau
from mathutils import Vector
from popkit_items import Geo, empty, Z, O
from popkit_status import leaf

ASSET = "pop_holly_wreath"
BUDGET = 3600
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.hoop("pine",O,Z,1.335,.046,48,7)
    for i in range(12):
        t = tau*i/12
        a = Vector((cos(t),sin(t),0))
        b = Vector((-sin(t),cos(t),0))
        p = a*1.335
        for j,(out,along,w) in enumerate(((.279,.33,.134),(-.33,.274,.135),
                                          (.104,.616,.153),(-.245,.525,.13))):
            base = p+b*(.063*j)+Vector((0,0,.01))
            tip = p+a*out+b*along+Vector((0,0,.041+.054*sin(i*5+j)))
            leaf(g,base,tip,w,Vector(Z)+a*(.38*cos(i+j)))
        for k in range(3):
            angle = tau*k/3+1.31*i
            c = p+(a*cos(angle)+b*sin(angle))*.079+Vector((0,0,.109+.019*k))
            g.oval("ruby",c,(.082,.082,.077),8,5)
            g.oval("plum",c+Vector((0,0,.074)),(.016,.016,.008),5,3)
    g.finish(root,"Holly")
    return root
