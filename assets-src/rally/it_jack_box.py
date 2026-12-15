from itkit_items import *

ASSET = "it_jack_box"
BUDGET = 3500
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    lid = Part("Lid",(0,.65,1.20))
    crank = Part("Crank",(.65,0,.66))
    spring = Part("Spring",(0,0,.1))
    head = Part("Head",(0,0,1.91))
    # Hollow sheet-metal case. Each wall has an inset field and pinstriped star.
    block(g,"brass",(0,0,.05),(1.31,1.31,.1))
    for s in (-1,1):
        block(g,"teal",(s*.615,0,.646),(.07,1.2,1.108))
        block(g,"lacquer",(0,s*.615,.646),(1.3,.07,1.108))
        for k in (-1,1):
            g.turn("gilt",[(.055,.065),(.055,1.21)],8,(k*.614,s*.614,0))
        for normal in (s*Y,s*X):
            u = Z.cross(normal)
            c = normal*.651+Z*.65
            def print_panel(coords,ink,depth):
                g.panel([c+u*x+Z*z+depth*normal for x,z in coords],ink,normal)
            for k in (-1,1):
                print_panel([(-.56,k*.44),(.56,k*.44),(.56,k*.49),(-.56,k*.49)],"gilt",.003)
                print_panel([(k*.43,-.43),(k*.5,-.43),(k*.39,.43),(k*.32,.43)],"ivory",.004)
            if normal != X:
                for r,m,d in [(.409,"navy",.005),(.36,"gilt",.009),(.268,"ivory",.012)]:
                    print_panel([(r*sin(t)*(1 if i%2==0 else .49),r*cos(t)*(1 if i%2==0 else .49))
                                 for i,t in enumerate(circle(10))],m,d)
    block(lid,"lacquer",(0,0,1.256),(1.34,1.34,.112),.028)
    block(lid,"gilt",(0,0,1.314),(1.18,1.18,.023))
    for k in (-1,1):
        lid.tube("brass",[(k*.19,.65,1.2),(k*.52,.65,1.2)],.05,8)
    for r,m,z in [(.523,"navy",1.328),(.41,"ivory",1.331)]:
        lid.panel([(r*cos(t)*(1 if i%2==0 else .46),r*sin(t)*(1 if i%2==0 else .46),z)
                   for i,t in enumerate(circle(10))],m,Z)
    crank.turn("brass",[(.151,0),(.151,.038),(.074,.075)],12,crank.pivot,X,Z)
    crank.tube("chrome",[(.7,0,.66),(.779,0,.66),(.812,0,.626),(.812,0,.369),(.91,0,.356)],.038,7)
    crank.egg("lacquer",(.966,0,.356),(.079,.079,.137),10,5,X,Z)
    spring.tube("chrome",[(.196*cos(t),.196*sin(t),.132+1.773*t/(tau*5))
                          for t in [tau*j/13 for j in range(66)]],.042,6,Z)
    # Fluted collar, painted cheeks and twin velvet points with brass bells.
    head.skin([[((r+.029*sin(12*a))*cos(a),(r+.029*sin(12*a))*sin(a),
                 z+.048*cos(12*a)) for a in circle(36)]
               for r,z in [(.149,1.87),(.452,1.823),(.453,1.888),(.15,1.973)]],"ivory")
    head.egg("shell",(0,0,2.207),(.369,.336,.375),17,10)
    head.egg("lacquer",(0,-.354,2.191),(.094,.093,.087),9,5)
    head.tube("berry",[(x,-.321+.86*x*x,2.034+2.85*x*x)
                       for x in (-.18,-.126,-.067,0,.067,.126,.18)],.023,6)
    for s in (-1,1):
        head.egg("ink",(s*.135,-.303,2.283),(.035,.031,.066),8,4)
        head.egg("ivory",(s*.135-.009,-.332,2.305),(.011,)*3,5,3)
        head.tube("ink",[(s*.078,-.284,2.371),(s*.119,-.268,2.398),(s*.174,-.246,2.378)],
                  [.008,.017,.006],5)
        head.egg("rose",(s*.223,-.26,2.17),(.066,.036,.053),8,4)
        head.tube("velvet" if s<0 else "teal",[(s*.101,0,2.435),(s*.128,0,2.565),
                  (s*.251,.01,2.749),(s*.393,0,2.758),(s*.495,-.014,2.6)],
                  [(.216,.308),(.196,.257),(.141,.172),(.089,.113),(.014,.017)],10,Y)
        head.egg("gilt",(s*.495,-.014,2.575),(.071,)*3,8,4)
    head.turn("velvet",[(.323,2.397),(.337,2.435),(.313,2.483),
                        (.254,2.548),(.147,2.583)],20)
    head.ring("gilt",(0,0,2.435),X*.334,Y*.325,.026,24,5)
    return finish(ASSET,g,lid,crank,spring,head)
