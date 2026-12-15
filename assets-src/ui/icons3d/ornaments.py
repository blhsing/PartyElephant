"""Modelled details for the two badges and the kart items without a full GLB."""
from math import sin, cos, pi, tau
import bmesh
from mathutils import Matrix, Vector as V
from studio import (Part, X, Y, Z, O, bow, circle, group, emit, glb,
                    fit, material, pose, place, part, projected)


def facing(parent, name, x=0, z=0, depth=0, roll=0):
    return group(name, parent, Matrix.Translation(place(x,z,depth)) @ pose(0,-27,roll))


def coin(root, field, accent):
    """Crowned brass edge, dark rebate, raised beading and inlaid enamel."""
    g = Part("Pressed brass setting")
    g.turn("brass", [(.92,-.1),(.975,-.085),(.998,-.055),(1,.015),
                     (.989,.048),(.954,.069),(.90,.07)], 112, axis=-Y)
    g.turn(field, [(.905,.057),(.903,.079),(.874,.103),(.84,.11)],
           112, axis=-Y)
    for r,d,w,m in [(.962,.058,.034,"gilt"),(.908,.079,.032,material("paint",accent)),
                    (.872,.103,.014,"gilt")]:
        g.ring(m, -Y*d, X*r, Z*r, w, 112, 10)
    for a in circle(36):
        g.egg("gilt", (.933*cos(a),-.078,.933*sin(a)), (.014,.013,.014), 8, 5)
    emit(g,facing(root,"Round back",depth=-.94))


def inset(obj, radius=.944):
    """Fit the raised relief inside the circular lip, preserving its pose."""
    r = max((q[:,0]**2+q[:,1]**2).max() for q in projected(obj))**.5
    k = min(1.0, radius/float(r))
    # Scale about the disc centre without moving the relief through the backing.
    depth = obj.matrix_world.translation.dot(place(depth=1))
    obj.matrix_world = (Matrix.Translation(place(depth=depth*(1-k)))
                        @ Matrix.Scale(k,4) @ obj.matrix_world)


def pennant(parent):
    g = Part("Folded finishing flag")
    # Five oversized checks across and three high. Continuous UVs carry
    # the cloth weave over each boundary and both stitched hems.
    checks = [material("fabric","FFFAE9"),material("fabric","151324")]
    def cloth(u,v):
        w = sin(tau*(u-.08))
        return V((-.64+1.32*u, .119*w+.024*sin(pi*v),
                  .205+.735*v+.068*w+.05*u))
    nx, nz = 40, 12
    rows = [[g.vertex(cloth(i/nx,j/nz)) for i in range(nx+1)] for j in range(nz+1)]
    for j,(lo,hi) in enumerate(zip(rows,rows[1:])):
        for i in range(nx):
            g.face([lo[i],lo[i+1],hi[i+1],hi[i]],checks[(i//8+j//4)%2],
                   uv=[(x/nx*1.8,z/nz) for x,z in ((i,j),(i+1,j),(i+1,j+1),(i,j+1))])
    for v in (0,1):
        g.tube("gilt",[cloth(i/nx,v) for i in range(nx+1)],.015,8)
    g.tube("brass",[cloth(0,0)-Z*.54,cloth(0,1)+Z*.055],.042,14)
    g.egg("gilt",cloth(0,1)+Z*.081,(.071,)*3,18,12)
    emit(g,parent)


def rally_badge(root):
    coin(root,"teal","FF8A1F")
    flag = facing(root,"Flag",.02,-.12,-.46,-4)
    pennant(flag)
    inset(flag,.906)
    car = glb("car_dasher",root,pose(47,0,5))
    fit(car,1.91,(.025,-.25,.58))
    inset(car)


def balloon(parent, rgb, x, z, depth, size, roll):
    """Smooth pear profile and a flared, pinched latex knot (PopBalloons.cs)."""
    latex = material("rubber",rgb,True)
    g = Part("Party balloon")
    profile = [(.037,-.75),(.102,-.733),(.098,-.702),(.054,-.663),
               (.044,-.633),(.061,-.6),(.104,-.574)]
    for i in range(1,37):
        a = -pi/2+(i+3)*pi/39.2
        profile.append((.5*cos(a)*(1+.125*sin(a)),.6*sin(a)))
    g.turn(latex,profile,56)
    g.ring(latex,(0,0,-.644),X*.058,Y*.058,.028,24,8)
    holder = facing(parent,"Knot pose",x,z,depth,roll)
    emit(g,holder,Matrix.Scale(size,4))
    return holder


def pop_badge(root):
    coin(root,"navy","FF6FA3")
    root = group("Bouquet",root)
    cord = Part("Champagne ribbon")
    for x,z,depth,size,tilt,rgb in [
            (-.465,.205,-.17,.91,24,"12C7DD"),
            (.476,.198,-.16,.91,-24,"FFAF12"),
            (0,.385,.69,1.04,-4,"FA2245")]:
        ob = balloon(root,rgb,x,z,depth,size,tilt)
        p = ob.matrix_basis @ (-Z*.69*size)
        q = place(0,-.58,.31)
        cord.tube("gilt",[p,p.lerp(q,.52)+X*x*.11,q],.025,10)
    emit(cord,root)
    ribbon = Part("Satin bow")
    bow(ribbon,O,1.08)
    emit(ribbon,facing(root,"Tie",0,-.577,.38,6))
    inset(root)


def bauble(root):
    holder = group("Glass ornament",root,pose(9,-14,-16))
    g = Part("Silvered bauble")
    glass = material("paint","088BCC",True)
    g.egg(glass,O,(.88,)*3,72,44)
    for z in (-.146,.146):
        g.ring("gilt",(0,0,z),X*.866,Y*.866,.023,72,8)
    for a in circle(14):
        n = V((sin(a),-cos(a),0))
        t = Z.cross(n)
        g.panel([n*.884+d for d in (Z*.125,t*.085,-Z*.125,-t*.085)],"ivory",n)
    emit(g,holder)
    glb("it_bauble_cap",holder,Matrix.Translation(Z*.813))


def blizzard(root):
    """Six broad chipped-ice arms with a faceted frozen centre."""
    g = Part("Cut crystal")
    for i in range(6):
        a = tau*i/6
        d = X*sin(a)+Z*cos(a)
        t = Y.cross(d)
        g.turn("glacier",[(.12,.09),(.11,.69),(.121,.86),(.026,1)],
               6,axis=d,ref=Y,smooth=False)
        for s in (-1,1):
            g.tube("glaze",[d*.42,d*.535+t*.137*s,d*.718+t*.331*s,
                            d*.737+t*.35*s],[.076,.09,.084,.053],6,Y,smooth=False)
        g.tube("rime",[d*.21-Y*.107,d*.8-Y*.104],[.039,.022],7)
    g.turn("glaze",[(.206,-.14),(.314,-.083),(.314,.082),(.21,.173),(.068,.19)],
           6,axis=-Y,ref=Z,smooth=False)
    g.ring("chrome", -Y*.119,X*.261,Z*.261,.023,6,8)
    emit(g,root,pose(-14,-17,-9))


def trio(root, mugs):
    for i,(x,z,d) in enumerate([(-.46,.29,-.23),(.46,.29,-.23),(0,-.39,.32)]):
        ob = glb("it_cocoa_mug" if mugs else "it_snowball",root,
                 pose([-161,9,15][i] if mugs else 71*i,0,[10,-10,0][i]))
        fit(ob,[.96,.96,1.1][i],(x,z,d))


def bird(root, owl):
    # Shorten the apparent span and turn the feather fans towards the lens.
    # The face and breast carry the species cue when the image is only 24px.
    ob = glb("it_snow_owl" if owl else "it_robin",root,pose(18 if owl else 25,-12,7))
    for wing,sign in (("WingL",-1),("WingR",1)):
        node = part(ob,wing)
        node.matrix_basis = (node.matrix_basis @ Matrix.Rotation(-sign*.71,4,'Y')
                             @ Matrix.Rotation(.53,4,'X')
                             @ Matrix.Diagonal((.68 if owl else .76,1.12,1.,1.)))


def jack(root):
    ob = glb("it_jack_box",root,pose(-20,-14,-8))
    lid = part(ob,"Lid")
    lid.matrix_basis = lid.matrix_basis @ Matrix.Rotation(-1.95,4,'X')


def prank(root):
    together = group("Trick parcel",root,pose(-18,-12,6))
    glb("rally_itembox_3",together)
    glb("it_prank_face",together)


def exchange(root):
    for i,s in enumerate((-1,1)):
        gift = glb("rally_itembox_"+str((0,1)[i]),root,pose(-s*26,0,-s*9))
        fit(gift,1.19,(s*.435,s*.18,-s*.38))
    arrows = glb("tl_switch",root,pose(0,-27,24))
    fit(arrows,2.03,(0,0,1.16))


def wreath(root):
    ob = glb("deco_wreath_big",root,pose(11,-20,4))
    # The roadside version has two timber supports. Strip only those
    # material islands so the ring hangs free, preserving the holly and tie.
    mesh = part(ob,"BoundEvergreen").data
    bm = bmesh.new()
    bm.from_mesh(mesh)
    supports = {"TRIM_Powder","TRIM_Bark","TRIM_Brass"}
    verts = {v for f in bm.faces if mesh.materials[f.material_index].name in supports
             for v in f.verts}
    bmesh.ops.delete(bm,geom=list(verts),context='VERTS')
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()


def key(root):
    ob = glb("car_windup",root,pose(-11,-19,-29))
    brass = part(ob,"Key")
    for child in ob.children_recursive:
        if child.type == 'MESH' and child != brass:
            child.hide_render = True


def snow_maker(root):
    ob = glb("wk_snowball_cannon",root,pose(44,-5,10))
    part(ob,"SnowballBundle").hide_render = True
    ball = glb("it_snowball",ob,Matrix.Translation((0,-1.475,1.1)))
    ball.scale = (.91,)*3


def cake(root):
    # Pop's rolling fruitcake has a white band around its middle. Leave the
    # end grain exposed so it cannot be mistaken for the iced Rally pudding.
    g = Part("Candied fruit wheel")
    g.turn("pudding",[(.65,-.46),(.74,-.43),(.775,-.37),(.78,.36),
                      (.745,.437),(.68,.46)],48,axis=-Y,repeat=(3,1))
    g.turn("cream",[(.777,-.096),(.798,-.075),(.798,.075),(.777,.096)],
           48,axis=-Y,caps=False)
    fruit = ("ruby","peel","raisin","cream","holly")
    for i in range(23):
        a = i*2.4
        r = .625*((i+.5)/23)**.5
        c = V((r*cos(a),-.451,r*sin(a)))
        g.egg(fruit[i%5],c,(.081,.043,.064),10,6)
    for i,a in enumerate(circle(16)):
        g.egg(fruit[i%5],(.76*cos(a),.243*(-1)**i,.76*sin(a)),(.095,)*3,10,6)
    emit(g,root,pose(-41,-10,-18))


def flash(g,p,r,hot=False):
    # Two folded facets per point, picked out in gold and enamel.
    p = V(p)
    bright = material("paint","FFF3B0" if hot else "FFB326",True)
    shade = "ivory" if hot else "gilt"
    points = [p+r*(1 if i%2==0 else .49)*(X*sin(a)+Z*cos(a))
              for i,a in enumerate(circle(14))]
    for i,v in enumerate(points):
        pair = [v,points[(i+1)%14]]
        g.panel([p-Y*r*.32,*pair],bright if i%2 else shade,-Y)
        g.panel([p+Y*r*.23,*pair],"brass",Y)


def parcel(root):
    fit(glb("rally_itembox_0",root,pose(-26,-4,7)),1.65,(0,-.16,0))
    g = Part("Surprise spark")
    g.tube("ink",[(.08,0,.38),(.19,0,.708),(.351,0,.828),(.51,0,.816)],.055,10)
    flash(g,(.515,0,.821),.276)
    emit(g,facing(root,"Parcel sparkle",depth=.16))


def crackers(root):
    for i in (-1,1,0):
        g = Part("Red foil roll")
        g.turn("lacquer",[(.169,-.616),(.205,-.583),(.205,.587),(.189,.615)],28)
        for z,h in [(-.536,.043),(0,.104),(.536,.043)]:
            g.turn("gilt",[(.204,z-h),(.216,z-h+.009),(.216,z+h-.009),(.204,z+h)],
                   28,caps=False)
        g.turn("paper",[(.17,.61),(.17,.624)],24)
        flash(g,(0,0,.794),.175 if i else .24)
        g.tube("gilt",[(0,0,.603),(0,0,.8)],.035,8)
        emit(g,root,Matrix.Translation(place(.43*i,0 if i else .115,
                                             -.12 if i else .22)) @ pose(0,-7,-i*22))


def mirror(root):
    star = glb("it_star",root,pose(-14,-20,12))
    # Brushed silver with a dark blue inset seam and a convex ice cabochon.
    mesh = part(star,"Body").data
    for i,m in enumerate(mesh.materials):
        if m.name == "Item_gilt":
            mesh.materials[i] = material("metal","B8DEF9")
        elif m.name == "Item_brass":
            mesh.materials[i] = material("navy")
    g = Part("Mirror facets")
    g.egg("glacier",(0,-.078,0),(.204,.204,.095),16,9,axis=-Y)
    g.ring("gilt",(0,-.091,0),X*.202,Z*.202,.027,32,10)
    g.tube("steel",[(.785 if i%2==0 else .37)*(X*sin(i*pi/5)+Z*cos(i*pi/5))
                    for i in range(11)],.014,8,Y,caps=False)
    emit(g,star)


def magnet(root):
    g = Part("Horseshoe")
    arc = [(.48*cos(a),0,.48*sin(a)) for a in [pi*i/32 for i in range(33)]]
    g.tube("lacquer",[(.48,0,-.344)]+arc+[(-.48,0,-.344)],.18,18,Y)
    for s in (-1,1):
        g.turn("chrome",[(.154,-.625),(.186,-.595),(.186,-.337),(.17,-.317)],
               18,(s*.48,0,0))
    emit(g,root,pose(13,-18,14))
    fit(glb("it_mistletoe",root,pose(0,-21,11)),.88,(-.07,.31,.26))
