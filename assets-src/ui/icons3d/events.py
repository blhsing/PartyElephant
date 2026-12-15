"""Ticker miniatures. Compose in the shared studio's screen plane for 28 px."""
from math import cos, sin, pi, tau
from mathutils import Matrix, Vector as V

from studio import Part, X, Y, Z, O, glb, part, fit, pose, material, emit, circle
from ornaments import facing, pennant, flash, balloon


def burst(root, x, z, depth, radius, angle=0):
    g = Part("Impact")
    flash(g,O,radius)
    flash(g,-Y*radius*.235,radius*.57,hot=True)
    emit(g,facing(root,"Spark",x,z,depth,angle))


def kart(root, x, z, depth, size, yaw, tilt, blue=False):
    car = glb("car_dasher",root,pose(yaw,0,tilt))
    if blue:
        body = part(car,"Body").data
        for i,m in enumerate(body.materials):
            if m.name.partition('.')[0] == "SLOT_BODY":
                body.materials[i] = material("paint","26ADFF",True)
    fit(car,size,(x,z,depth))


def arrow(root, x, z, depth, angle):
    g = Part("Passing arrow")
    outline = [(-.46,-.09),(.04,-.09),(.04,-.25),(.45,0),
               (.04,.25),(.04,.09),(-.46,.09)]
    g.skin([[(x*s,y,z*s) for x,z in outline] for y,s in
            ((.07,.94),(.046,1),(-.046,1),(-.07,.94))],
           lambda j,i: "eye" if j==1 else "gilt",smooth=False)
    emit(g,facing(root,"Arrow",x,z,depth,angle))


def overtake(root):
    # Put the motion cue behind the leading red car, clear of both noses.
    kart(root,-.29,-.414,-.54,1.54,61,0,True)
    kart(root,.44,.36,.60,1.55,61,4)
    arrow(root,-.79,.32,.52,5)


def crown(root):
    # Five scalloped points in a single hollow, rolled sheet. A central ruby
    # and two broad emeralds are visible even when the lower band is only 4px.
    g = Part("Winner's coronet")
    angles = [a-pi/2 for a in circle(100)]
    rows = []
    for r,h,scallop in ((.64,-.32,0),(.69,-.30,0),(.745,.02,0),
                         (.82,.16,.60),(.765,.155,.60),(.665,0,0),(.61,-.32,0)):
        row = []
        for a in angles:
            w = ((1+cos(5*(a+pi/2)))*.5)**2
            radius = r+scallop*.23*w
            row.append((radius*cos(a),radius*sin(a),h+scallop*w))
        rows.append(row)
    g.skin(rows+[rows[0]],lambda j,i:"brass" if j in (4,5,6) else "gilt",caps=False)
    for a in angles[::20]:
        g.egg("gilt",(.94*cos(a),.94*sin(a),.778),(.103,)*3,16,9)
    g.turn("velvet",[(.708,-.317),(.762,-.034)],60,caps=False)
    for r,h in ((.712,-.312),(.75,-.035)):
        g.ring("gilt",(0,0,h),X*r,Y*r,.05,64,10)
    for j in (-1,0,1):
        d = V((sin(j*.866),-cos(j*.866),0))
        t = Z.cross(d)
        p = d*.78-Z*.12
        r = .196 if not j else .129
        g.ring("gilt",p,t*r,Z*r,.037,16,7)
        g.turn("ruby" if not j else "teal",[(r,0),(r*.92,.044),(r*.55,.119)],
               8,p,d,t,smooth=False)
    emit(g,root,pose(-9,-16,-8))


def finish(root):
    flag = facing(root,"Finish",roll=-13)
    pennant(flag)
    g = Part("Flagstaff")
    c = V((-.64,-.119*sin(.08*tau),0))
    g.tube("brass",[c-Z*.61,c-Z*.29],.055,12)
    g.turn("lacquer",[(.066,-.82),(.086,-.78),(.086,-.47),(.068,-.44)],16,c)
    g.egg("gilt",c-Z*.808,(.087,)*3,14,8)
    emit(g,flag)


def pop(root):
    # Bright impact and three torn flakes around the upper right shoulder.
    balloon(root,"FF2351",-.18,-.08,0,1.30,18)
    burst(root,.32,.32,.76,.568,-12)
    shards = Part("Torn latex")
    for x,z,a in ((.27,.91,.13),(.953,.47,-1.13),(.81,-.15,-2.18)):
        t = X*cos(a)+Z*sin(a)
        n = Z*cos(a)-X*sin(a)
        c = X*x+Z*z
        shards.tube("rose",[c-.14*n,c+.019*t,c+.17*n+.044*t],
                    [(.091,.045),(.078,.037),(.015,.014)],8,t)
    emit(shards,facing(root,"Fragments",depth=.25))


def fall(root):
    # The down arrow and pitched bonnet alone survive at ticker size.
    kart(root,-.085,.05,0,1.85,62,-43)
    arrow(root,.80,.26,.32,-90)


def crash(root):
    kart(root,-.526,-.16,-.5,1.23,46,21,True)
    kart(root,.526,-.16,.49,1.23,-46,-21)
    burst(root,0,.309,1.13,.523,3)


def critter(root):
    bird = glb("critter_penguin",root,pose(26,-22,33))
    for side in ("Flipper_L","Flipper_R"):
        wing = part(bird,side)
        sign = 1 if wing.location.x > 0 else -1
        wing.matrix_basis = (wing.matrix_basis @ Matrix.Rotation(-sign*1.04,4,'Y')
                             @ Matrix.Rotation(sign*.94,4,'Z'))
    fit(bird,1.78,(-.05,0,0))
    burst(root,.54,.018,.67,.397,8)


def boost(root):
    # Swept three-lobe flame behind the mug and a hot inner tongue.
    g = Part("Turbo plume")
    for i in (-1,1,0):
        tip = V((-1.33 if not i else -.998,0,-.31+i*.55))
        g.tube("eye" if i else "lacquer",
               [tip,tip+V((.42,0,.023-i*.16)),(-.23,0,i*.24),(.3,0,.09)],
               [.014,.17 if i else .228,.22 if i else .308,.11],14,Y)
    g.tube("eye",[(-1.095,-.218,-.31),(-.55,-.236,-.18),(.12,-.23,.06)],
           [.012,.161,.21],14,Y)
    emit(g,facing(root,"Afterglow",depth=-.45,roll=6))
    fit(glb("it_cocoa_mug",root,pose(-9,0,-19)),1.66,(.322,.13,.45))


EVENTS = {"overtake": overtake, "leadChange": crown, "finish": finish, "pop": pop,
          "fall": fall, "crash": crash, "critterHit": critter, "boost": boost}
