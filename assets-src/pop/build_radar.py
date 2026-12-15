"""Jingle Pop snow-globe HUD. Render with Blender factory startup, no .blend needed.

The three plates share a 720x660 canvas centred on (360,330). Native map
radius 278, 2px of overscan on the floors. Draw the small sprites separately.
"""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from math import sin,cos,tau,pi
from random import Random
import numpy as np
from mathutils import Vector
from pop_render import (Geo,stage,render,save,fit,gilded_star,merge,tinted,
                        EXTRA_BAKES,OUT,sat,rgb)
from popkit_items import O,X,Y,Z
from popkit_status import leaf

W,H = 720,660
UI = OUT/"ui"
# The mesh coordinates below are 2x panel pixels, positive Y upwards.
UNIT = 8/W


def cocoa():
    d,n,o = tinted("ice","894324",.23,0,.14)
    y,x = (np.indices((512,512),dtype=np.float32)+.5)/512
    u,v = x-.5,y-.5
    ang,r = np.arctan2(v,u),np.hypot(u,v)
    wave = 29*r+2*np.sin(ang*3-13*r)+.82*np.sin(5*ang+7*r)
    cream = sat((np.cos(wave)-.77)*3.7)*sat(.45+np.sin(ang*4+8*r))*.36
    d += (rgb("e7a765")-d)*cream[:,:,None]
    n[:,:,0] += np.sin(wave)*.014
    n[:,:,1] += np.cos(wave)*.014
    return d,n,o


EXTRA_BAKES["hud_cocoa"] = cocoa
EXTRA_BAKES["hud_walnut"] = lambda: tinted("wood","743319",.38,.02,.74)
EXTRA_BAKES["hud_bronze"] = lambda: tinted("metal","6e3516",.31,.76,.42)
EXTRA_BAKES["hud_snow"] = lambda: tinted("snowpack","ecf5fc",.77,0,.51)
EXTRA_BAKES["hud_evergreen"] = lambda: tinted("felt","13604b",.62,0,.39)


def plate(g,root,label):
    g.points = [Vector(q)*UNIT for q in g.points]
    return render(g,root,label,W,H,8)


def floor(root,chocolate=False):
    g = Geo()
    # A single uninterrupted photo UV disc; truck routes and rails stay dynamic.
    key = "hud_cocoa" if chocolate else "hud_snow"
    g.rod(key,(0,0,-4),O,280,192)
    rng = Random(916)
    if chocolate:
        for i in range(108):
            t = rng.random()*tau
            r = rng.uniform(164,272)
            s = rng.uniform(1.2,4.2)
            p = Vector((r*cos(t),r*sin(t),-.22*s))
            g.oval("hud_cocoa",p,(s,s,.68*s),10,6)
            if i%3==0:
                g.oval("nut",p+Vector((-.36*s,.34*s,.37*s)),(.21*s,.16*s,.15*s),7,4)
    else:
        # Restrained, low snowdrifts leave the badge field clear.
        for i in range(36):
            t = i*tau/36
            r = rng.uniform(265,276)
            g.oval("hud_snow",(r*cos(t),r*sin(t),-1),
                   (rng.uniform(12,23),rng.uniform(7,15),rng.uniform(2,5)),
                   16,7,Z,(-sin(t),cos(t),0))
    name = "cocoa" if chocolate else "snow"
    data = plate(g,root,name)
    y,x = np.indices((H,W),dtype=np.float32)
    r = np.hypot(x+.5-W/2,y+.5-H/2)
    data[:,:,3] *= sat(280.5-r)
    # Cold reflected sky on the perimeter. Texture contrast stays below badges.
    if chocolate:
        data[:,:,:3] = data[:,:,:3]*.85+rgb("602816")*.15
    else:
        data[:,:,:3] = data[:,:,:3]*.79+rgb("d1e3f6")*.21
    data[:,:,:3] *= (1-.19*sat((r-241)/39)**2)[:,:,None]
    save(UI/("pop_radar_"+name+".png"),data)


def arc(g,r,start,end,wire,z):
    pts, radii = [],[]
    for j in range(49):
        t = start+(end-start)*j/48
        pts.append((r*cos(t),r*sin(t),z))
        radii.append(wire*(.04+.96*sin(pi*j/48)**.7))
    g.tube("ivory",pts,radii,8)


def frame(root):
    # Carved walnut foot, rolled brass edges, inlaid plaque and gilded star.
    g = Geo()
    g.turn("hud_walnut",O,[(-326,193),(-322,202),(-315,206),(-309,204),
                            (-304,198),(-300,184),(-289,178),(-281,181),
                            (-274,173),(-258,157),(-252,155),(-245,163),
                            (-239,164),(-235,158)],Y,100,repeat=4)
    for y,r,h in ((-318,205,2.4),(-303,195,2.1),(-278,178,2),(-243,165,3)):
        g.hoop("brass",(0,y,0),Y,r,h,100,8)
    # Keep the plaque below the lowest point on the rolled bezel.
    g.box("hud_bronze",(0,-309,207),(207,28,6),2.7)
    g.box("brass",(0,-309,211),(201,23,4),1.8)
    for s in (-1,1):
        g.oval("hud_bronze",(s*91,-309,214),(3,3,1.6),9,5)
        g.rod("hud_bronze",(s*18,-309,213.4),(s*75,-309,213.4),1.3,6)
    gilded_star(g,(0,-309,213.4),9,"hud_bronze")
    # Place globe ahead of the foot. An aperture mask cuts the hidden part of
    # the base afterwards so it cannot conceal any point on the map.
    z = 235
    g.turn("hud_bronze",(0,0,z),[(-10,276),(-9,293),(-5,296),(0,296),(5,292),
                                  (6,280),(1,276),(-10,276)],Z,192,False)
    for r,h,wire,key in ((292,4,3.4,"brass"),(285,6,5.3,"brass"),
                         (279,5,2.3,"hud_bronze"),(277.8,6,1.45,"brass")):
        g.hoop(key,(0,0,z+h),Z,r,wire,192,10)
    for i in range(48):
        t = i*tau/48
        if i==12:
            continue
        r = 285
        g.oval("hud_bronze",(r*cos(t),r*sin(t),z+11),(1.32,1.32,.9),8,4)
        if i%6==0:
            g.oval("brass",(r*cos(t),r*sin(t),z+11.5),(4,4,2),10,5)
    gilded_star(g,(0,298,z+16),31,"hud_bronze")
    gilded_star(g,(0,298,z+29),26.4,"brass")
    g.oval("ruby",(0,298,z+39),(5.6,5.6,3.8),12,7)
    data = plate(g,root,"Globe")
    y,x = np.indices((H,W),dtype=np.float32)
    r = np.hypot(x+.5-W/2,y+.5-H/2)
    data[:,:,3] *= sat(r-276.5)
    # A lightly silvered inner surface. The sweeps are lit curved strips,
    # composited separately to keep real alpha over the transparent aperture.
    h = Geo()
    for args in ((271,.56,2.69,2.3,0),(264,1.96,2.52,3.7,0),
                 (269,3.75,5.91,1.5,0),(265,5.12,5.81,2.8,0)):
        arc(h,*args)
    sheen = plate(h,root,"Reflections")
    ring = .28*sat((r-251)/25)**2*sat(277-r)
    alpha = sat(sheen[:,:,3]*.74+ring)*(1-data[:,:,3])
    outa = data[:,:,3]+alpha
    data[:,:,:3] = (data[:,:,:3]*data[:,:,3:4]+rgb("ecfbff")*alpha[:,:,None])/np.maximum(1e-7,outa[:,:,None])
    data[:,:,3] = outa
    save(UI/"pop_radar_frame.png",data)


def sprig():
    g = Geo()
    p = Vector((-.12,-.07,0))
    for a,b,w in ((.02,.61,.23),(.56,.33,.241),(.57,-.136,.228),
                  (-.42,.45,.19),(-.54,.086,.21)):
        leaf(g,p,(a,b,.09),w)
    g.rod("pine",p,(-.33,-.34,0),.033,7)
    for x,y in ((-.16,.071),(.024,-.029),(-.184,-.158)):
        g.oval("ruby",(x,y,.145),(.137,)*3,14,9)
        g.oval("ivory",(x-.044,y+.052,.264),(.022,.022,.012),7,4)
    return g


def evergreen(g):
    for j in range(3):
        scale = 1-.219*j
        h = .27*j
        # Lobed, layered boughs with snow lying just inside the edge.
        def lobe(k,t,z,r):
            return z,r*(1+.126*cos(8*t+1.5*j))
        g.turn("hud_evergreen",(0,0,h),[(0,.59*scale),(.062,.623*scale),(.51*scale,0)],
               Z,48,deform=lobe)
        g.turn("hud_snow",(0,0,h),[(.158*scale,.465*scale),(.54*scale,0)],
               Z,48,deform=lobe)
        for k in range(6):
            t = tau*(k+.44*j)/6
            g.oval("ruby" if k%2==0 else "brass",
                   (.551*scale*cos(t),.551*scale*sin(t),h+.096*scale),(.055,)*3,10,6)
    gilded_star(g,(0,0,1.03),.185)


def cabin(g,workshop):
    roof = "pine" if workshop else "red"
    g.box("hud_bronze",O,(1.1,.79,.52),.032)
    g.box("hud_walnut",(0,-.386,0),(1.035,.048,.43),.016)
    for s in (-1,1):
        g.box("brass",(.315*s,-.42,.065),(.212,.038,.228),.014)
        g.box("ivory",(.315*s,-.45,.071),(.14,.018,.141))
    g.box("navy",(0,-.421,-.051),(.213,.044,.394),.017)
    for s in (-1,1):
        # Gable ridge along X, snow blankets broken by coloured metal ribs.
        axis = (0,.59*s,.81)
        g.box(roof,(0,s*.242,.388),(1.29,.622,.11),.037,axis)
        g.box("hud_snow",(0,s*.246,.467),(1.18,.499,.058),.02,axis)
        for x in (-.44,.44):
            g.box(roof,(x,s*.265,.493),(.058,.526,.039),.01,axis)
    g.rod("brass",(-.638,0,.615),(.638,0,.615),.049,10)
    for x in ((-.454,-.174) if workshop else (.374,)):
        g.box("red" if workshop else "hud_bronze",(x,.171,.678),(.182,.198,.55),.018)
        g.box("ivory",(x,.171,.932),(.243,.239,.084),.019)
        g.box("eye",(x,.171,.979),(.137,.137,.015))
    if workshop:
        g.oval("navy",(.177,-.246,.635),(.232,.232,.052),16,6)
        gilded_star(g,(.177,-.246,.688),.193)


def tunnel(g):
    # Rounded bank with a deep arch at its near end.
    g.oval("hud_snow",(0,.151,.005),(.69,.544,.434),22,11)
    g.box("navy",(0,-.169,.039),(1.174,.413,.57),.056)
    for i in range(13):
        t = pi*i/12
        p = (.472*cos(t),-.366,.066+.472*sin(t))
        g.box("steel" if i%2 else "ivory",p,(.137,.212,.171),.019,(cos(t),0,sin(t)),Y)
    g.oval("eye",(0,-.438,.13),(.4,.105,.347),20,10)
    g.box("eye",(0,-.467,-.094),(.78,.156,.292),.019)
    for s in (-1,1):
        g.rod("brass",(.18*s,-.314,-.215),(.238*s,-.844,-.225),.035,8)
        g.oval("ember",(.49*s,-.488,.223),(.081,)*3,10,5)


def snow_cannon(g):
    # Toy landmark, round turret on a red sleigh with a white snowball at its mouth.
    g.rod("navy",(0,0,-.162),(0,0,.06),.529,24,.052)
    g.hoop("brass",(0,0,.055),Z,.474,.036,24)
    for s in (-1,1):
        g.box("red",(.348*s,.021,.148),(.172,.77,.29),.052)
        g.oval("brass",(.374*s,-.05,.3),(.084,.084,.081),12,7)
    g.turn("navy",(0,0,.285),[(-.397,.153),(-.28,.278),(.162,.227),(.446,.268)],
           (0,-1,.34),18)
    g.rod("brass",(0,-.335,.39),(0,-.493,.457),.312,20,.029)
    g.oval("snowpack",(0,-.536,.521),(.238,)*3,16,9)
    gilded_star(g,(0,.045,.577),.157)


def gift(g):
    g.box("red",O,(.92,.92,.65),.048)
    g.box("pine",(0,0,.331),(1.02,1.02,.146),.035)
    g.box("red",(0,0,.402),(.944,.944,.04),.018)
    for s in (-1,1):
        g.box("brass",(.469*s,0,.05),(.114,.185,.743),.023)
        g.box("brass",(0,.469*s,.05),(.185,.114,.743),.023)
    g.box("brass",(0,0,.442),(.185,1.043,.058),.02)
    g.box("brass",(0,0,.452),(1.043,.185,.059),.02)
    for s in (-1,1):
        g.tube("brass",[(s*(.142-.14*cos(tau*j/18)),.14*sin(tau*j/18),
                         .534+.093*(1-cos(tau*j/18))) for j in range(18)],.048,9,True)
    g.oval("ruby",(0,0,.631),(.114,)*3,10,6)


def icon(root,name,g,tilt,spin):
    from mathutils import Euler
    # Slight rake keeps entrances and roof ridges legible at 16-24 logical pixels.
    m = Euler((tilt,0,spin)).to_matrix()
    g.points = [m@Vector(p) for p in g.points]
    fit(g,O,5.47)
    size = 80 if name=="holly" else 64
    data = render(g,root,name,size,size,6.4,ss=4)
    # A single dark keyline keeps snow, brass and glass distinct on both floors.
    a = data[:,:,3]
    edge = a.copy()
    for i,j in ((1,0),(0,1),(1,1),(1,-1)):
        for k in (-2,-1,1,2):
            edge = np.maximum(edge,np.roll(a,(k*i,k*j),axis=(0,1)))
    fill = (1-a)*edge*.92
    data[:,:,:3] = (data[:,:,:3]*a[:,:,None]+rgb("271938")*fill[:,:,None])/np.maximum((a+fill)[:,:,None],1e-7)
    data[:,:,3] = a+fill
    save(UI/("pop_radar_"+name+".png"),data)


def build():
    root = stage()
    floor(root)
    floor(root,True)
    frame(root)
    icon(root,"holly",sprig(),0,.23)
    for name,func,tilt,spin in (
        ("tree",evergreen,.35,0),("house",lambda g:cabin(g,False),.64,-.1),
        ("tunnel",tunnel,.94,0),("workshop",lambda g:cabin(g,True),.58,.11),
        ("cannon",snow_cannon,.42,-.76),("gift",gift,.31,-.12)):
        g = Geo()
        func(g)
        icon(root,name,g,tilt,spin)


if __name__=="__main__":
    build()
