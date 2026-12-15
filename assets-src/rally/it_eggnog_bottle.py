from itkit_items import *

ASSET = "it_eggnog_bottle"
BUDGET = 2300
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def bottle_frame():
    """Use the original bottle as a sizing jig, including its road pose."""
    import numpy as np
    import wk_eggnog_bottle as old
    before = set(bpy.data.objects)
    try:
        old.build()
        bpy.context.view_layer.update()
        objs = set(bpy.data.objects)-before
        root = next(o for o in objs if o.name==old.ASSET)
        inv = root.matrix_world.inverted()
        vertices = []
        for ob in objs:
            if ob.type == "MESH":
                matrix = inv @ ob.matrix_world
                vertices.extend(tuple(matrix @ v.co) for v in ob.data.vertices)
        p = np.asarray(vertices)
        # Use the long axis of the lathe, then disambiguate by neck diameter.
        axis = np.linalg.eigh(np.cov(p.T))[1][:,-1]
        h = p @ axis
        radial = p-np.outer(h,axis)
        center = radial.mean(axis=0)
        r = np.linalg.norm(radial-center,axis=1)
        if r[h < h.min()+np.ptp(h)*.18].mean() < r[h > h.max()-np.ptp(h)*.18].mean():
            axis,h = -axis,-h
        return V(center+axis*h.min()),V(axis),float(np.ptp(h)),float(r.max())
    finally:
        for ob in set(bpy.data.objects)-before:
            bpy.data.objects.remove(ob,do_unlink=True)

def build():
    g = Part()
    base,axis,L,R = bottle_frame()
    # A ceramic dairy bottle, cream glaze, neck seal, rolled mouth and dark bore.
    ref = min((Z,Y,X),key=lambda t:abs(t.dot(axis)))
    a = (ref-axis*ref.dot(axis)).normalized()
    b = axis.cross(a)

    def spin(mat,profile,n=32):
        # Leave paper and foil open so they cannot cap the neck inside the bore.
        g.turn(mat,[(R*r,L*h) for r,h in profile],n,base,axis,a,caps=len(profile)>4)

    spin(lambda j,i: "ink" if j>=17 else "ivory",
         [(.78,0),(.94,.013),(1,.038),(1,.08),(.973,.091),(.969,.53),(.984,.549),
          (.967,.589),(.89,.635),(.689,.694),(.501,.75),(.433,.81),(.432,.918),
          (.5,.936),(.51,.979),(.47,1),(.353,1),(.328,.971),(.329,.84)])
    spin("lacquer",[(.444,.811),(.45,.902)])
    spin("gilt",[(.453,.841),(.453,.865)])
    spin(lambda j,i: "gilt" if j in (0,2) else "pine",
         [(.98,.128),(.98,.155),(.98,.464),(.98,.49)])
    for j in range(4):
        t = pi*j/2
        normal = a*cos(t)+b*sin(t)
        tangent = axis.cross(normal)
        c = base+axis*(.31*L)
        # A transfer stamped onto the cylindrical paper. Subdivide radially to
        # keep every arc inside the few millimetres between the three inks.
        for mat,r,h in [("brass",.52,.987),("lacquer",.468,.997),("ivory",.357,1.007)]:
            def surface(u,v):
                return g.vertex(c+R*(h*(normal*cos(u)+tangent*sin(u))+axis*v))
            centre = surface(0,0)
            prev = []
            for layer in range(1,4):
                row = []
                for k,theta in enumerate(circle(24)):
                    rad = r*layer/3
                    if mat=="ivory":
                        rad *= (1,.62,.455,.62)[k%4]
                    row.append(surface(rad*sin(theta),rad*cos(theta)))
                for k in range(24):
                    l = (k+1)%24
                    face = [centre,row[l],row[k]] if layer==1 else [prev[k],prev[l],row[l],row[k]]
                    g.face(face,mat,True,[(V(g.points[i]).dot(tangent),V(g.points[i]).dot(axis)) for i in face])
                prev = row
    return finish(ASSET,g)
