"""Scorched scarlet paper, wired double-loop bow and a warning ticket."""
from math import cos, sin, tau
from mathutils import Vector
from popkit_items import Geo, empty, wick, O, X, Y, Z

ASSET = "pop_present_bomb"
BUDGET = 3400
TEXTURES = False


def ribbon(g, path, across, widths, thick=.005):
    # Real backs and selvedges are visible through the bow loops.
    a = Vector(across).normalized()
    pts = [Vector(p) for p in path]
    for k, p in enumerate(pts):
        tangent = (pts[min(k+1,len(pts)-1)]-pts[max(k-1,0)]).normalized()
        b = tangent.cross(a).normalized()
        row = [g.vert(p+a*(widths[k]*x)+b*(y*thick))
               for x,y in ((-.5,-1),(0,-1.55),(.5,-1),(.5,1),(0,1.55),(-.5,1))]
        if k:
            us = (0,.5,1,1,.5,0)
            for i in range(6):
                j = (i+1)%6
                v = (k-1)/(len(path)-1)
                w = k/(len(path)-1)
                a0, a1 = (0.,1.) if i in (2,5) else (us[i],us[j])
                g.face([prev[i],prev[j],row[j],row[i]],
                       [(a0,v),(a1,v),(a1,w),(a0,w)],
                       "brass" if i in (2,5) else "satin",i not in (2,5))
        prev = row


def build():
    root = empty(ASSET)
    g = Geo()
    g.box("wrap",O,(.8,)*3,.019)
    # Straps round all four edges of the parcel.
    for i, a in enumerate((X,Y)):
        h = .407+.013*i
        q = h-.025
        path = [(-q,h),(q,h),(h-.005,h-.005),(h,q),(h,-q),(h-.005,-h+.005),
                (q,-h),(-q,-h),(-h+.005,-h+.005),(-h,-q),(-h,q),(-h+.005,h-.005),(-q,h)]
        ribbon(g,[(t*a[1],t*a[0],z) for t,z in path],a,[.136]*len(path),.004)
    for s in (-1,1):
        # Slightly splayed wired loops with pinched waists.
        for j in range(2):
            angle = s*(.46 if j else -.4)
            along = Vector((s*cos(angle),s*sin(angle),0))
            path = []
            widths = []
            for k in range(17):
                t = tau*k/16
                r = .042+(.132-.022*j)*(1-cos(t))
                h = .455+.29*r+(.072-.012*j)*sin(t)+.012*j
                path.append(along*r+Vector((0,0,h)))
                widths.append(.061+.034*(1-cos(t)))
            ribbon(g,path,(-along.y,along.x,0),widths)
    g.turn("brass", O, [(.414,.107),(.47,.111),(.49,.078),(.55,.071),(.566,.055)], Z,20)
    g.hoop("coal",(0,0,.561),Z,.039,.012,16)
    path = [(0,0,.556),(.002,0,.62),(.028,0,.678),(.077,0,.72),
            (.138,.015,.742),(.198,.029,.737),(.24,.04,.716)]
    wick(g,path,.024)
    empty("Spark",root,Vector(path[-1])+(Vector(path[-1])-Vector(path[-2])).normalized()*.03)
    # The ticket lies over the front, hanging from a punched brass eyelet.
    g.tube("cord",[(0,-.09,.461),(.052,-.31,.428),(.12,-.422,.412),(.176,-.445,.267)],.008,6)
    g.box("tag",(.211,-.429,.148),(.211,.282,.009),.003,
          (0,-1,0),(.96,0,.28))
    g.hoop("brass",(.18,-.436,.253),Y,.016,.005,12)
    g.finish(root,"Parcel")
    return root
