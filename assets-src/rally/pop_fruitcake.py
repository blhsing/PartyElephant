"""Rolling Christmas cake. X axle through the centre. Each cut end is individually garnished."""
from math import sin, cos, tau
from random import Random
from popkit_items import Geo, empty, O, X

ASSET = "pop_fruitcake"
BUDGET = 3900
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    rng = Random(1225)

    def crust(k,t,h,r):
        wobble = .008*sin(8*t+.7*k)+.006*cos(13*t-.4*k)+.006*cos(5*t)
        return h,r+wobble

    g.turn("cake",O,[(-.407,.66),(-.393,.704),(-.34,.727),(-.18,.726),
                     (0,.727),(.18,.726),(.34,.727),(.393,.704),(.407,.66)],
           X,36,repeat=4,deform=crust)
    # Folded forest-green belly band with narrow gilded edges.
    g.turn("band",O,[(-.15,.75),(.15,.75)],X,36,False,repeat=4)
    for s in (-1,1):
        axis = (s,0,0)
        g.turn("brass",O,[(.15,.75),(.164,.75),(.165,.72)],axis,36,False)
        # Glazed icing scallops wrap from the face around the rolling edge.
        def glaze(k,t,h,r):
            drip = (.5+.5*cos(9*t+s))**4*(.09+.047*sin(5*t))
            return (h-drip if k<2 else h), r+.008*sin(11*t+.33*k)
        g.turn("ivory",O,[(.349,.71),(.356,.739),(.393,.735),(.422,.696),
                          (.428,.642),(.415,.607),(.4,.596)],axis,40,False,deform=glaze)
        g.hoop("ivory",(.409*s,0,0),X,.313,.019,24,5)
        # Glacé cherries and toasted almonds form a wreath on both ends.
        for i in range(12):
            t = tau*i/12+.17*s
            a,b = cos(t),sin(t)
            r = .477+rng.uniform(-.021,.021)
            fruit = ("ruby","nut","lime","nut")[i%4]
            g.oval(fruit,(s*.409,a*r,b*r),(.079 if fruit=="nut" else .069,
                   .04 if fruit=="nut" else .064,.041),8,4,axis,(0,a,b))
        g.oval("ruby",(.408*s,0,0),(.109,.109,.042),10,5,axis)
        for i in range(5):
            t = tau*i/5
            a,b = cos(t),sin(t)
            g.oval("nut",(.412*s,.197*a,.197*b),(.081,.039,.028),8,4,axis,(0,a,b))
    for i in range(18):
        t = tau*(i+rng.uniform(-.28,.28))/18
        a,b = cos(t),sin(t)
        g.oval(rng.choice(("ruby","plum","ember","nut","lime")),
               ((1 if i%2 else -1)*rng.uniform(.211,.305),.719*a,.719*b),
               (.041,.057,.029),6,3,(0,a,b),X)
    g.finish(root,"Cake")
    return root
