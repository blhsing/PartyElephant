"""Clockwork Christmas fool. Floor origin. Lid opens towards +Y around its X hinge."""
from math import sin, cos, tau
from popkit_items import Geo, empty, X, Y, Z

ASSET = "pop_jack_box"
BUDGET = 4000
TEXTURES = False


HINGE = (0,.442,.64)
ANCHOR = (0,0,.125)


def case(g):
    # Folded hem and deep dark lining, open all the way down to the spring seat.
    profile = [(.415,.012),(.449,.027),(.449,.066),(.435,.078),
               (.435,.589),(.449,.604),(.449,.637),(.409,.637),(.403,.615),(.403,.086)]
    paints = ["brass","navy","brass","tin","brass","red","brass","navy","navy"]
    for k,(r,z) in enumerate(profile):
        d = r-.024
        row = [g.vert((x,y,z)) for x,y in ((-d,-r),(d,-r),(r,-d),(r,d),
                                          (d,r),(-d,r),(-r,d),(-r,-d))]
        if k:
            for i in range(8):
                j = (i+1)%8
                key = "brass" if i%2 and k==4 else paints[k-1]
                g.face([prev[i],prev[j],row[j],row[i]],[(0,0),(1,0),(1,1),(0,1)],key,False)
        else:
            g.face(row[::-1],[(.5+x,.5+y) for x,y,_ in [g.points[i] for i in row[::-1]]],"navy",False)
        prev = row
    g.face(row,[(.5+g.points[i][0],.5+g.points[i][1]) for i in row],"navy",False)
    g.rod("brass",(0,0,.085),ANCHOR,.208,16,.008)
    # Side crank on an enamel rosette. The grip clears the side wall.
    g.rod("brass",(.43,0,.332),(.481,0,.332),.116,16,.013)
    g.rod("navy",(.475,0,.332),(.504,0,.332),.082,14)
    g.tube("brass",[(.49,0,.332),(.545,0,.332),(.56,-.01,.348),
                    (.56,-.128,.483),(.58,-.142,.495),(.655,-.142,.495)],.023,8)
    g.oval("red",(.65,-.142,.495),(.052,.052,.083),10,6,X)
    for x in (-.275,.275):
        g.rod("brass",(x-.084,.442,.64),(x+.084,.442,.64),.026,10)
    g.box("brass",(0,-.447,.566),(.124,.022,.129),.009)
    g.oval("ruby",(0,-.467,.556),(.041,.022,.041),10,5)


def clown(g):
    # Short straight leads keep both ends of the helix seated at full extension.
    pts = [(0,0,.114),(.113,0,.128)]
    for i in range(61):
        t = tau*i/15
        pts.append((.144*cos(t),.144*sin(t),.148+i*.748/60))
    pts.extend([(.097,0,.914),(0,0,.922)])
    g.tube("steel",pts,.027,7)
    g.rod("navy",(0,0,.867),(0,0,1.035),.098,12)
    for i in range(10):
        t = tau*i/10
        g.oval("red" if i%2 else "brass",(.148*cos(t),.148*sin(t),.939),
               (.126,.061,.053),8,4,Z,(cos(t),sin(t),0))
    g.oval("ivory",(0,-.012,1.177),(.251,.226,.246),20,12)
    for s in (-1,1):
        for i in range(3):
            g.oval("cuff" if i!=1 else "red",(s*(.22+.026*(i%2)),.025,1.133+.083*i),
                   (.079,.109,.083),9,5)
        g.oval("eye",(s*.089,-.219,1.213),(.027,.023,.052),9,6)
        g.oval("ivory",(s*.089-.006,-.238,1.232),(.008,)*3,6,4)
        g.oval("pink",(s*.148,-.187,1.136),(.049,.019,.041),8,5,
               (s*.57,-.82,0))
        g.tube("navy",[(s*.052,-.205,1.274),(s*.083,-.191,1.292),
                       (s*.122,-.179,1.279)], [.006,.012,.005],6)
    g.oval("ruby",(0,-.25,1.159),(.063,.061,.063),12,7)
    g.tube("red",[(i*.026,-.216+.0021*i*i,1.066+.003*i*i)
                  for i in range(-4,5)],.011,6)
    g.hoop("brass",(0,0,1.338),Z,.192,.023,18)
    for s in (-1,1):
        g.tube("pine" if s<0 else "red",
               [(s*.072,0,1.331),(s*.099,0,1.423),(s*.172,0,1.509),
                (s*.251,0,1.542),(s*.308,0,1.514),(s*.329,0,1.464)],
               [.132,.128,.091,.06,.038,.012],10)
        g.oval("brass",(s*.33,0,1.445),(.049,)*3,9,5)


def build():
    root = empty(ASSET)
    box, lid, head = Geo(), Geo(), Geo()
    case(box)
    box.finish(root,"Box")
    lid.box("brass",(0,0,.656),(.90,.90,.032),.011)
    lid.box("tin",(0,0,.682),(.873,.873,.036),.012)
    lid.box("red",(0,-.453,.629),(.073,.022,.086),.008)
    lid.finish(root,"Lid",HINGE)
    clown(head)
    head.finish(root,"Head",ANCHOR)
    return root
