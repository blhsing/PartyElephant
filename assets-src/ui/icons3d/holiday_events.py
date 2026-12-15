"""Jingle Pop and Rally ticker miniatures, using the common Christmas studio.

All glyphs are actual raised surfaces. Local -Y faces the viewer. The facing()
groups are used for details whose openings must stay readable at 24 pixels.
"""
from math import asin, cos, sin, pi

from mathutils import Vector as V

from studio import (Part, X, Y, Z, O, UP, EYE, circle, emit, glb, part, fit, pose,
                    material, place)
from itkit_items import block
from ornaments import facing, balloon
from events import burst, kart


def sparkle(g, p, r):
    """Four-point cut crystal with a wide white centre and a gold return."""
    p = V(p)
    rim = [p+(X*sin(a)+Z*cos(a))*r*(.36 if i%2 else 1)
           for i,a in enumerate(circle(8))]
    for i,v in enumerate(rim):
        edge = (v,rim[(i+1)%8])
        g.panel([p-Y*r*.4,*edge],"rime" if i%2 else "ivory",-Y)
        g.panel([p+Y*r*.22,*edge],"gilt",Y)


def dome(parent, radius, center, base=-1):
    """Thin icy shell with a rolled blue edge and broad reflected strip lights."""
    glass = material("glaze").copy()
    bs = next(n for n in glass.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    bs.inputs['Alpha'].default_value = .105
    glass.use_backface_culling = True
    for n in glass.node_tree.nodes:
        if n.type == 'NORMAL_MAP':
            n.inputs['Strength'].default_value = .04
    g = Part("Blown glass")
    c = V(center)
    # An open lower edge seats the snow globe on the painted foot.
    start = asin(max(-.9999,base))
    angles = [start+(pi/2-.004-start)*i/42 for i in range(43)]
    g.turn(glass,[(radius*cos(a),radius*sin(a)) for a in angles],64,c,caps=False)
    def arc(r,depth,a,b):
        return [c+radius*V((r*sin(t),-depth,r*cos(t)))
                for t in [a+(b-a)*i/48 for i in range(49)]]
    span = pi/2-start
    g.tube(material("paint","47BBF2",True),arc(.978,.135,-span,span),
           .054*radius,10,Y)
    g.tube("glaze",arc(.987,.186,-1.92,1.68),.032*radius,10,Y)
    for a,b in [(-1.28,-.45),(.50,.80),(1.08,1.30)]:
        g.tube("rime",arc(.838,.56,a,b),
               [radius*(.012+.039*sin(pi*j/48)) for j in range(49)],8,Y)
    emit(g,parent)


def safe(root):
    holder = facing(root,"Shield")
    dome(holder,1,O)
    balloon(root,"FE385C",0,.06,0,1.08,-13)
    g = Part("Shield glints")
    sparkle(g,(.689,-.87,.653),.296)
    sparkle(g,(-.753,-.88,-.526),.184)
    emit(g,holder)


def tied_balloon(root, color, x, z, size, tilt):
    knot = balloon(root,color,x,z,0,size,tilt)
    return knot.matrix_basis @ (-Z*.68*size)


def respawn(root):
    # The Pop rescue balloon is always red. A blue body separates its load.
    knot = tied_balloon(root,"F2364B",-.105,.60,.97,9)
    g = Part("Rescue sling")
    for s in (-1,1):
        g.tube("gilt",[knot,place(s*.22,-.18,-.09),place(s*.53,-.55,-.14)],
               .049,12)
    g.egg("gilt",knot,(.093,)*3,16,8)
    emit(g,root)
    kart(root,.037,-.596,.27,1.65,57,-5,True)


def wrong_way(root):
    # A red enamel road roundel with a continuous white, raised U-turn.
    g = Part("Wrong way")
    g.turn("steel",[(.118,-1.26),(.118,-.6)],16,(0,.105,0))
    g.turn("gilt",[(.151,-1.235),(.151,-1.157)],20,(0,.105,0))
    g.turn("iron",[(.84,-.1),(.916,-.075),(.925,.028),(.884,.064)],
           64,axis=-Y)
    g.turn("lacquer",[(.862,.053),(.872,.079),(.842,.115)],64,axis=-Y)
    g.ring("ivory",(0,-.103,0),X*.815,Z*.815,.045,64,10)
    path = [(.328,-.151,-.418),(.328,-.151,.123)]
    path += [(.328*cos(i*pi/24),-.151,.123+.328*sin(i*pi/24)) for i in range(1,25)]
    path += [(-.328,-.151,-.092)]
    g.tube("rime",path,(.058,.119),12,Y)
    g.skin([[(-.328+x*s,y,-.085+z*s) for x,z in
             [(-.31,.049),(0,-.463),(.31,.049)]]
            for y,s in [(-.12,.95),(-.145,1),(-.19,1),(-.213,.92)]],
           "rime",smooth=False)
    emit(g,root,pose(-13,-21,5))


def santa(root):
    # The team is 17 m long. Keep the waving arm and the sack, leave the entire
    # animated team and its reins out of both camera fit and Cycles visibility.
    flight = glb("sky_santa_sleigh",root,pose(46,-18,14))
    keep = {"Santa","WaveArm","Sack","Sleigh"}
    for ob in flight.children_recursive:
        if ob.type == 'MESH':
            ob.hide_render = ob.name.partition('.')[0] not in keep
    fit(flight,2,(.035,.20,0))
    fit(glb("rally_itembox_1",root,pose(-25,-6,-24)),.585,(-.423,-.66,.82))
    fit(glb("rally_itembox_0",root,pose(24,-4,19)),.385,(.139,-.90,.69))


def lights_on(root):
    # Preserve the globe, roof, wreath, crooks and hanging canes of the real
    # street lamp. Collapse the long unadorned middle of the post for the HUD.
    lamp = glb("deco_lamp_post",root,pose(10,-16,-4))
    for name in ("FlutedStandard","CoachLight"):
        mesh = part(lamp,name).data
        for v in mesh.vertices:
            p = v.co
            if p.z >= 3.13:
                p.x *= 1.65
                p.y *= 1.65
                p.z = 3.13+(p.z-3.13)*1.22
            elif p.z < 1.81:
                p.z = 1.81+(p.z-1.81)*.24
        mesh.update()
    g = Part("Amber rays")
    for s in (-1,1):
        for a in (-.54,.04,.62):
            n = V((s*cos(a),0,sin(a)))
            c = V((0,0,3.784))
            g.tube("gilt",[c+.766*n,c+.903*n,c+1.248*n],[.056,.090,.027],10,Y)
    emit(g,lamp)


def last_lap(root):
    # A tall handbell with a turned handle. The pickup bell has a bow and loop.
    g = Part("Lap bell")
    wood = material("wood","A6381D")
    g.turn(wood,[(.12,.25),(.185,.36),(.132,.49),(.107,.6),(.143,.92),
                 (.184,1),(.182,1.07),(.132,1.126),(.046,1.15)],32)
    for r,z in ((.174,.39),(.123,.547),(.163,.966)):
        g.ring("gilt",(0,0,z),X*r,Y*r,.027,32,8)
    g.turn(lambda j,i: "brass" if j<4 else "gilt",
           [(.081,.144),(.265,.049),(.374,-.425),(.651,-.705),(.753,-.758),
            (.806,-.724),(.803,-.665),(.67,-.598),(.521,-.416),(.424,.024),
            (.353,.18),(.246,.254),(.174,.317),(.047,.329)],56,repeat=(3,1))
    g.turn("iron",[(.046,-.762),(.046,.171)],12)
    g.egg("brass",(0,0,-.765),(.19,)*3,22,12)
    g.turn("lacquer",[(.515,-.355),(.473,-.171)],52,caps=False)
    for z,r in ((-.355,.514),(-.171,.475),(-.662,.789)):
        g.ring("gilt",(0,0,z),X*r,Y*r,.018,52,8)
    # Inlaid ivory numeral on the red band, flanked by the ringing strokes.
    block(g,"ivory",(0,-.508,-.263),(.053,.039,.164),.008)
    block(g,"ivory",(0,-.519,-.329),(.126,.027,.035),.006)
    g.tube("ivory",[(-.069,-.501,-.232),(0,-.503,-.188)],.021,8)
    for s in (-1,1):
        g.tube("gilt",[(s*(.743+.098*cos(t)),0,.037+.308*sin(t))
                       for t in [-1.18+i*.1475 for i in range(17)]],
               [.025+.039*sin(i*pi/16) for i in range(17)],10,Y)
    emit(g,root,pose(5,-41,-15))


def gremlin(root):
    g = Part("Gremlin")
    green = material("felt","73D536")
    apple = material("felt","A4EA51")
    fur = material("knit","FFF6DF")
    g.egg(green,(0,0,-.11),(.69,.502,.592),40,22)
    for s in (-1,1):
        # Upturned ears with a recessed lining and a curled, thick outer rim.
        shell = [(s*x,y,z) for x,y,z in
                 [(.43,-.04,-.105),(.68,-.02,-.004),(.905,0,.185),(1.146,.03,.35)]]
        g.tube(green,shell,[(.186,.224),(.136,.254),(.094,.16),(.018,.026)],16,Y)
        g.tube(material("felt","EE9561"),[(x,y-.122,z) for x,y,z in shell[1:]],
               [(.052,.134),(.024,.089),(.004,.009)],12,Y)
        g.egg(apple,(s*.341,-.36,-.242),(.232,.083,.162),18,10)
        g.egg("ivory",(s*.255,-.43,-.022),(.19,.104,.196),24,14)
        g.egg("ink",(s*.217,-.519,-.032),(.088,.041,.112),16,10)
        g.egg("rime",(s*.217-.022,-.554,.011),(.031,)*3,10,6)
        g.tube("pine",[(s*.061,-.54,.048),(s*.208,-.54,.127),
                       (s*.375,-.487,.18),(s*.5,-.349,.188)],
               [.04,.076,.071,.014],12,Y)
    g.egg(green,(0,-.522,-.159),(.127,.101,.086),20,10)
    # Crooked crescent grin, with two ivory teeth.
    smile = [V((x,-.523+.68*x*x,-.365+.67*x*x+.12*x))
             for x in [-.366+.732*i/20 for i in range(21)]]
    g.tube("ink",smile,[(.025,.012+.084*sin(pi*i/20)) for i in range(21)],12,Y)
    for p in (smile[5],smile[15]):
        g.turn("ivory",[(.006,-.063),(.061,.07)],12,p-Y*.039)
    # Segmented shearling band, floppy velvet crown and a weighty pompom.
    g.tube("velvet",[(0,0,.311),(0,0,.493),(.054,0,.71),(.267,0,.855),
                     (.468,-.04,.823),(.61,-.124,.649),(.65,-.156,.517)],
           [(.441,.623),(.389,.522),(.322,.334),(.232,.218),(.161,.159),
            (.102,.113),(.044,.052)],32,Y)
    g.ring(fur,(0,0,.307),X*.572,Y*.388,.127,44,14)
    for a in circle(18):
        g.egg(fur,(.57*cos(a),.389*sin(a),.31+.036*cos(a)),(.141,.14,.147),14,9)
    g.egg(fur,(.692,-.189,.453),(.192,)*3,24,15)
    emit(g,root,pose(-9,-23,6))


def shake(root):
    # Tilt the globe and plinth as a unit. Snow and gold motion marks cross
    # its silhouette so this can't be mistaken for the balloon shield.
    tilt = 19
    holder = facing(root,"Shaken globe",roll=tilt)
    dome(holder,.805,(0,0,.157),-.724)
    g = Part("Music box base")
    g.turn("lacquer",[(.68,-.829),(.73,-.802),(.729,-.739),(.626,-.558),
                      (.592,-.43),(.536,-.391)],52)
    for r,z in ((.705,-.782),(.618,-.544),(.587,-.432)):
        g.ring("gilt",(0,0,z),X*r,Y*r,.042,48,9)
    g.egg("packed",(0,0,-.388),(.58,.552,.097),36,14)
    for x,y,z,r in [(-.603,-.278,.23,.079),(.398,-.378,.486,.072),
                    (-.334,-.34,.533,.051),(.526,-.306,-.118,.095),
                    (-.375,-.468,-.163,.061),(.154,-.528,.112,.049),
                    (-.811,0,.722,.081),(-.583,0,.957,.054),(.822,0,.69,.079)]:
        g.egg("rime",(x,y,z),(r,)*3,12,7)
    for s in (-1,1):
        g.tube("gilt",[(s*.932,0,.472),(s*1.032,0,.202),(s*1.007,0,-.102)],
               [.023,.069,.021],10,Y)
    emit(g,holder)
    tree = glb("deco_fir_small",root,pose(23,-21,tilt))
    fit(tree,1.106,(-.073,.203,.024))


def zone_warn(root):
    g = Part("Overflowing hot chocolate")
    copper = material("metal","EB7332")
    g.turn(copper,[(.483,-.688),(.592,-.643),(.7,-.461),(.735,.083),
                   (.789,.139),(.769,.195),(.694,.214),(.655,.166)],52)
    for r,z in ((.618,-.592),(.739,.064),(.767,.161)):
        g.ring("gilt",(0,0,z),X*r,Y*r,.032,52,10)
    for s in (-1,1):
        g.tube("iron",[(s*x,0,z) for x,z in [(.681,-.32),(.896,-.31),
               (1.031,-.186),(1.025,-.045),(.896,.025),(.681,-.021)]],.087,12,Y)
    # Thick meniscus and lobed runnels hugging the outside of the saucepan.
    g.egg("cocoa",(0,0,.201),(.77,.75,.164),44,17)
    for a,h,w in ((-.728,.429,.099),(-.19,.771,.145),(.184,.392,.096),(.695,.535,.113)):
        n = X*sin(a)-Y*cos(a)
        path = [n*r+Z*z for r,z in ((.42,.257),(.632,.25),(.752,.221),
                                    (.788,.13),(.77,.026),(.756,.189-h))]
        path[-1] -= n*(.091*h)
        g.tube("cocoa",path,[w*1.36,w*1.25,w,w*.85,w*.72,w*.81],16,X)
        g.egg("cocoa",path[-1],(w*.87,w*.87,w),16,9)
    for x,y,z,r in [(-.53,-.03,.32,.177),(-.056,.091,.405,.263),(.471,.041,.319,.203),
                    (-.279,-.334,.293,.176),(.276,-.339,.304,.147),(-.394,0,.746,.088),
                    (.503,0,.697,.113),(.034,.05,.895,.072)]:
        g.egg("cocoa",(x,y,z),(r,r,1.11*r),20,13)
        g.egg("custard",(x-.38*r,y-.72*r,z+.617*r),(.202*r,.091*r,.163*r),10,6)
    for x,y,z in ((-.277,.34,.344),(.366,-.26,.386)):
        g.turn("mallows",[(.094,-.111),(.133,-.091),(.131,.084),(.105,.111)],
               18,(x,y,z),(x,-.27,1))
    emit(g,root,pose(-5,-7,-7))


def jump(root):
    ramp = glb("wk_log_ramp",root,pose(74,-12,5))
    # Keep the plank and binding detail, narrow the four-lane ramp to a wedge.
    ramp.scale = (.39,1,1.29)
    fit(ramp,1.249,(-.58,-.503,-.39))
    kart(root,.31,.369,.297,1.72,61,31)
    g = Part("Takeoff streaks")
    for i in range(2):
        p = V((-.815-.11*i,0,.182+.238*i))
        g.tube("gilt",[p-X*.309-Z*.086,p,p+X*.239+Z*.071],[.012,.057,.033],10,Y)
    emit(g,facing(root,"Lift",depth=-.11))


def shortcut(root):
    # A single oversize arrow pointing into a pair of snow-loaded evergreens.
    for x,z,h,yaw in ((.264,.184,1.62,25),(.786,-.041,1.153,-7)):
        fit(glb("deco_fir_small",root,pose(yaw,-12)),h,(x,z,-.683))
    g = Part("Shortcut fingerboard")
    oak = material("wood","D99A54")
    post = material("bark","9E6034")
    g.turn(post,[(.134,-.869),(.115,.541),(.092,.59)],12,(-.537,0,0))
    g.egg("packed",(-.543,0,.56),(.137,.155,.079),16,8)
    for x,z,size,mat in ((-.24,0,1,oak),(-.245,0,.77,"lacquer"),(-.249,0,.583,"ivory")):
        depth = 0 if mat==oak else -.087 if mat=="lacquer" else -.121
        outline = [(-.82,-.285),(.231,-.285),(.231,-.44),(.872,0),
                   (.231,.44),(.231,.285),(-.82,.285)]
        g.skin([[(x+size*u*k,depth+y-.155,z+size*v*k) for u,v in outline]
                for y,k in ((.07,.96),(.049,1),(-.047,1),(-.073,.961))],
               mat,smooth=False)
    g.tube("packed",[(-1.03,-.166,.266),(-.69,-.176,.275),(-.197,-.168,.278),
                     (-.015,-.174,.278)],[.044,.085,.072,.025],12,Y)
    for x in (-.623,-.451):
        g.egg("iron",(x,-.355,0),(.042,)*3,12,6)
    g.egg("packed",(-.521,0,-.824),(.413,.26,.111),24,10)
    emit(g,root,pose(-10,-18,8))


def item_box(root):
    glb("rally_itembox_0",root,pose(-28,-3,6))


def photo_finish(root):
    g = Part("Press camera")
    leather = material("leather","3B2833")
    block(g,"steel",O,(1.777,.669,1.119),.113)
    block(g,leather,(0,-.014,-.058),(1.793,.692,.774),.072)
    block(g,"chrome",(0,0,.43),(1.788,.706,.247),.077)
    block(g,"iron",(.157,0,.6),(.518,.511,.256),.047)
    block(g,"glacier",(.157,-.256,.601),(.346,.089,.15),.033)
    g.turn("lacquer",[(.137,.51),(.138,.623),(.11,.652)],20,(.638,0,0))
    # Enamel checks across the upper fascia. They remain broad at phone size.
    for j in range(2):
        for i in range(12):
            block(g,"ink" if (i+j)%2 else "ivory",
                  ((i-5.5)*.131,-.36,.382+.108*j),(.131,.028,.108),.004)
    c = V((.1,-.321,-.084))
    g.turn("iron",[(.436,0),(.481,.048),(.463,.11),(.417,.14),
                   (.428,.334),(.442,.351),(.429,.397)],40,c,-Y)
    for r,d,m in ((.459,.078,"gilt"),(.429,.245,"steel"),(.413,.39,"chrome"),
                  (.352,.408,"brass")):
        g.ring(m,c-Y*d,X*r,Z*r,.026,40,9)
    g.egg(material("paint","124984",True),c-Y*.386,(.337,.337,.114),36,16,axis=-Y)
    g.egg("glaze",c+V((-.104,-.48,.131)),(.085,.032,.074),18,9)
    g.egg("rime",c+V((.048,-.5,.084)),(.041,)*3,14,8)
    g.turn("steel",[(.098,.49),(.097,.91)],16,(-.627,0,0))
    g.turn("chrome",[(.12,-.09),(.24,-.017),(.369,.131),(.373,.188)],
           32,(-.627,0,.912),-Y)
    emit(g,root,pose(17,-12,-7))
    # Attach to the rotated flash cup rather than to its unposed coordinates.
    p = pose(17,-12,-7) @ V((-.627,-.211,.912))
    burst(root,p.x,p.dot(UP),p.dot(EYE)+.124,.542,9)


def steal(root):
    knot = tied_balloon(root,"15C7DB",-.37,.415,1.13,23)
    line = Part("Taut gold cord")
    line.tube("gilt",[knot,place(.161,-.32,.026),place(.409,-.516,.067),
                      place(.222,-.745,.124),place(.095,-.714,.136)],.045,12,Y)
    emit(line,root)
    glove = Part("Santa mitten")
    red = material("knit","D61736")
    fur = material("felt","FFF4DC")
    glove.egg(red,(0,0,0),(.351,.234,.386),30,16)
    for i in range(3):
        glove.egg(red,(-.213,-.11,.219-.168*i),(.182,.149,.127),18,11)
    glove.tube(red,[(.192,-.037,.096),(.155,-.187,.206),(.033,-.236,.265),
                    (-.131,-.24,.208)],[.149,.147,.123,.097],16,Y)
    glove.egg(red,(-.131,-.24,.208),(.102,)*3,16,8)
    glove.turn(fur,[(.244,-.534),(.335,-.505),(.359,-.334),(.321,-.287)],26)
    for a in circle(14):
        glove.egg(fur,(.297*cos(a),.298*sin(a),-.412),(.087,.087,.122),12,8)
    sparkle(glove,(.053,-.252,-.083),.124)
    emit(glove,facing(root,"Pull",.438,-.39,.11,49))


HOLIDAY_EVENTS = {
    "safe": safe, "respawn": respawn, "wrongWay": wrong_way, "santa": santa,
    "lightsOn": lights_on, "lastLap": last_lap, "gremlin": gremlin, "shake": shake,
    "zoneWarn": zone_warn, "jump": jump, "shortcut": shortcut, "itemBox": item_box,
    "photoFinish": photo_finish, "steal": steal,
}
