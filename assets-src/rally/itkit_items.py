"""Small indexed surfaces for Jingle Rally. Coordinates in metres, Z up, nose -Y.
Each Part accumulates world-space geometry. Only emit() changes to pivot space.
"""
from math import sin, cos, pi, tau, exp
from random import Random
import bpy
from mathutils import Vector as V

O = (0., 0., 0.)
X, Y, Z = V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1))


def circle(n):
    return [tau*i/n for i in range(n)]


class Part:
    def __init__(self, name="Body", pivot=O):
        self.name, self.pivot = name, V(pivot)
        self.points, self.faces, self.uv, self.shading, self.slots = [], [], [], [], []

    def vertex(self, p):
        self.points.append(tuple(V(p) - self.pivot))
        return len(self.points)-1

    def face(self, ids, mat, smooth=True, uv=None, flip=False):
        ids = list(ids)
        if uv is None:
            pts = [V(self.points[k]) for k in ids]
            normal = (pts[1]-pts[0]).cross(pts[2]-pts[0])
            k = max(range(3), key=lambda i: abs(normal[i]))
            uv = [(p[(k+1)%3], p[(k+2)%3]) for p in pts]
        if flip:
            ids.reverse()
            uv = uv[::-1]
        if mat not in self.slots:
            self.slots.append(mat)
        self.faces.append(ids)
        self.uv.extend(uv)
        self.shading.append((self.slots.index(mat), smooth))

    def panel(self, pts, mat, normal):
        pts = list(map(V, pts))
        n = sum((p.cross(pts[(i+1)%len(pts)]) for i,p in enumerate(pts)), V(O))
        self.face([self.vertex(p) for p in pts], mat, False, flip=n.dot(V(normal)) < 0)

    def skin(self, rows, mat, caps=True, smooth=True, flip=False, repeat=(1,1), v=None):
        """Closed circumferences, first to last row along the positive axis.
        Rows are CCW looking down that axis. UV split only on the closing edge.
        """
        n = len(rows[0])
        grid = [[self.vertex(p) for p in row] for row in rows]
        if v is None:
            v = [j/(len(grid)-1) for j in range(len(grid))]
        for j,(lo,hi) in enumerate(zip(grid,grid[1:])):
            for i in range(n):
                k = (i+1)%n
                u0,u1 = repeat[0]*i/n, repeat[0]*(i+1)/n
                v0,v1 = repeat[1]*v[j], repeat[1]*v[j+1]
                m = mat(j,i) if callable(mat) else mat
                self.face([lo[i],lo[k],hi[k],hi[i]], m, smooth,
                          [(u0,v0),(u1,v0),(u1,v1),(u0,v1)], flip)
        if caps:
            for j, end in [(0,False),(len(grid)-1,True)]:
                m = mat(j-int(end),0) if callable(mat) else mat
                if m=="peppermint":
                    # Fold the unrolled stripes into the cut end. The centre
                    # needs separate UV corners for the radial pinwheel.
                    hub = self.vertex(sum(map(V,rows[j]),V(O))/n)
                    y = repeat[1]*v[j]
                    for i in range(n):
                        self.face([hub,grid[j][i],grid[j][(i+1)%n]],m,smooth,
                                  [((i+.5)/n,y+(.073 if end else -.073)),
                                   (i/n,y),((i+1)/n,y)],flip==end)
                else:
                    self.face(grid[j], m, smooth, [(0.5+.46*cos(a),.5+.46*sin(a)) for a in circle(n)],
                              flip == end)

    def turn(self, mat, profile, n=16, c=O, axis=Z, ref=X, **kw):
        axis = V(axis).normalized()
        b = axis.cross(V(ref)).normalized()
        a = b.cross(axis)
        self.skin([[V(c)+axis*z+(a*cos(t)+b*sin(t))*r for t in circle(n)]
                   for r,z in profile], mat, **kw)

    def egg(self, mat, c, r, n=10, h=6, axis=Z, ref=X, warp=None):
        axis = V(axis).normalized()
        b = axis.cross(V(ref)).normalized()
        a = b.cross(axis)
        rows = []
        for j in range(h):
            t = pi*((j+.5)/h-.5)
            row = []
            for u in circle(n):
                p = V((cos(u)*cos(t),sin(u)*cos(t),sin(t)))
                if warp:
                    p = V(warp(*p))
                row.append(V(c)+a*r[0]*p.x+b*r[1]*p.y+axis*r[2]*p.z)
            rows.append(row)
        self.skin(rows, mat)

    def tube(self, mat, path, radius, n=8, ref=None, twist=0., **kw):
        path = list(map(V,path))
        d = [0.]
        for a,b in zip(path,path[1:]):
            d.append(d[-1]+(a-b).length)
        v = [s/d[-1] for s in d]
        rows = []
        closed = (path[0]-path[-1]).length < 1.e-6
        for j,p in enumerate(path):
            if closed and j in (0,len(path)-1):
                t = (path[1]-path[-2]).normalized()
            else:
                t = (path[min(j+1,len(path)-1)]-path[max(0,j-1)]).normalized()
            if ref is None or abs(t.dot(V(ref).normalized())) > .999:
                ref = min((Z,X,Y),key=lambda e: abs(e.dot(t)))
            b = t.cross(V(ref)).normalized()
            ref = b.cross(t)
            r = radius[j] if isinstance(radius,list) else radius
            rx,ry = r if isinstance(r,tuple) else (r,r)
            rows.append([p+ref*(rx*cos(a+twist*v[j]))+b*(ry*sin(a+twist*v[j]))
                         for a in circle(n)])
        if closed:
            rows[-1] = rows[0]
        self.skin(rows,mat,v=v,**kw)

    def ring(self, mat, c, a, b, r, n=16, k=6):
        a,b = V(a),V(b)
        self.tube(mat, [V(c)+a*cos(t)+b*sin(t) for t in circle(n)+[tau]],
                  r,k,ref=a.cross(b),caps=False)

    def emit(self, root):
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.points, [], self.faces)
        for mat in self.slots:
            mesh.materials.append(material(mat) if isinstance(mat,str) else mat)
        uv = mesh.uv_layers.new(name="UVMap")
        for loop,st in zip(uv.data,self.uv):
            loop.uv = st
        for poly,(slot,smooth) in zip(mesh.polygons,self.shading):
            poly.material_index = slot
            poly.use_smooth = smooth
        mesh.update()
        ob = bpy.data.objects.new(self.name,mesh)
        bpy.context.collection.objects.link(ob)
        ob.parent = root
        ob.location = self.pivot
        return ob


def star(g, low):
    outline = [V((sin(t),0,cos(t)))*(.785 if i%2 == 0 else .37)
               for i,t in enumerate(circle(10))]
    rims = []
    for s in (-1,1):
        center = g.vertex(Y*s*.075)
        # An incised line of warmer gold follows the bevel on the stamped shell.
        profile = [(1,.029)] if low else [(.884,.039),(.908,.032),(.926,.039),(.965,.039),(1,.021)]
        rows = [[g.vertex(p*scale+Y*s*d) for p in outline] for scale,d in profile]
        rims.append(rows[-1])
        for i in range(10):
            j = (i+1)%10
            g.face([center,rows[0][i],rows[0][j]],"gilt",False,flip=s<0)
            for k,(a,b) in enumerate(zip(rows,rows[1:])):
                g.face([a[i],b[i],b[j],a[j]],"brass" if k==0 else "gilt",False,flip=s<0)
    a,b = rims
    for i in range(10):
        j = (i+1)%10
        g.face([a[i],a[j],b[j],b[i]],"gilt",False)


def cane(g,c,size,u=X,v=Y,n=28):
    # Arc-length unrolled UV along the bend keeps the pulled-sugar ribbon continuous.
    path = [(-.335,y) for y in (-1.02,-1.004,-.98,-.91,-.39,.13,.55)]
    path += [(-.335*cos(t),.55+.335*sin(t)) for t in [pi*i/22 for i in range(1,23)]]
    path += [(.335,y) for y in (.405,.332,.309,.293)]
    r = [.077,.114,.132]+[.135]*(len(path)-6)+[.132,.114,.077]
    g.tube("peppermint",[V(c)+size*(x*u+y*v) for x,y in path],[size*k for k in r],
           n,ref=u.cross(v),repeat=(1,3.5))


def finish(name,*parts):
    root = bpy.data.objects.new(name,None)
    bpy.context.collection.objects.link(root)
    for part in parts:
        part.emit(root)
    return root


def material(key):
    name = "Item_"+key
    old = bpy.data.materials.get(name)
    if old:
        return old
    from pathlib import Path
    from importlib.util import spec_from_file_location, module_from_spec
    if not hasattr(material,"source"):
        path = Path(__file__).resolve().parent/"textures"/"build_item_textures.py"
        spec = spec_from_file_location("build_item_textures",path)
        module = module_from_spec(spec)
        spec.loader.exec_module(module)
        material.source = module
    d,n,orm = material.source.bake(key)
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    link = mat.node_tree.links.new
    bsdf = next(node for node in nodes if node.type == "BSDF_PRINCIPLED")

    def image(path,y):
        node = nodes.new("ShaderNodeTexImage")
        node.location = (-810,y)
        node.image = bpy.data.images.load(str(path),check_existing=True)
        node.image.colorspace_settings.name = "sRGB" if path == d else "Non-Color"
        return node.outputs["Color"]

    link(image(d,470),bsdf.inputs["Base Color"])
    normal = nodes.new("ShaderNodeNormalMap")
    normal.location = (-390,-270)
    link(image(n,-320),normal.inputs["Color"])
    link(normal.outputs[0],bsdf.inputs["Normal"])
    split = nodes.new("ShaderNodeSeparateColor")
    split.location = (-380,80)
    link(image(orm,80),split.inputs[0])
    link(split.outputs[1],bsdf.inputs["Roughness"])
    link(split.outputs[2],bsdf.inputs["Metallic"])
    # Only these solid shells transmit light. All feathers are closed, opaque meshes.
    if key in ("glacier","pearl"):
        bsdf.inputs["Alpha"].default_value = .68 if key=="glacier" else .87
        mat.surface_render_method = "BLENDED"
        mat.use_backface_culling = True
    return mat


def feather(g,mat,p,q,width,thickness,arch,small=False):
    p,q = V(p),V(q)
    t = (q-p).normalized()
    a = Z.cross(t).normalized()
    b = t.cross(a)
    profile = [(0,.32),(.4,1),(.78,.91),(.936,.64),(1,.125)]
    if small:
        profile = [(0,.25),(.54,1),(.89,.78),(1,.25)]
    rows = []
    for u,w in profile:
        center = p.lerp(q,u) + Z*arch*sin(u*pi)
        # Bend vanes down from the shaft to shingle against the next feather.
        rows.append([center+a*width*w*cos(r)+b*thickness*w*(.58*sin(r)-.48*abs(cos(r)))
                     for r in circle(4 if small else 6)])
    g.skin(rows,mat,v=[u for u,w in profile])


def flight(name,owl):
    body = Part()
    # (Y, height of spine centre, half width, half depth)
    if owl:
        profile = [(-.704,.115,.13,.153),(-.67,.123,.257,.239),(-.598,.13,.353,.326),
                   (-.49,.113,.397,.37),(-.339,.074,.402,.374),(-.24,.035,.373,.352),
                   (-.117,.0,.364,.327),(.054,-.014,.352,.302),(.22,-.032,.308,.262),
                   (.372,-.046,.255,.215),(.49,-.052,.189,.154),(.608,-.042,.096,.078)]
    else:
        profile = [(-.558,.119,.065,.077),(-.525,.127,.14,.146),(-.454,.126,.206,.2),
                   (-.37,.111,.226,.224),(-.296,.077,.227,.241),(-.217,.04,.235,.26),
                   (-.156,.012,.254,.266),(-.065,-.011,.26,.255),(.041,-.026,.25,.238),
                   (.152,-.026,.215,.205),(.257,-.022,.166,.15),(.364,-.009,.118,.105),(.438,0,.065,.056)]
    body.skin([[(w*cos(a),y,z-h*sin(a)) for a in circle(22)] for y,z,w,h in profile],
              "owl" if owl else "robin")
    for i in range(-3,4):
        f = i/3
        if owl:
            feather(body,"barred",(.124*f,.32,-.024),(.32*f,.886-.061*f*f,-.018-.042*f*f),
                    .099,.031,.034)
        else:
            feather(body,"quill",(.083*f,.268,.013),(.173*f,.721-.048*f*f,.041-.025*f*f),
                    .053,.018,.026)
    if owl:
        body.tube("ink",[(0,-.668,.128),(0,-.755,.083),(0,-.782,.022),(0,-.76,-.042)],
                  [(.069,.082),(.054,.06),(.032,.032),(.006,.006)],9,X)
    else:
        body.tube("ink",[(0,-.512,.112),(0,-.568,.118),(0,-.697,.105)],
                  [(.064,.048),(.05,.032),(.003,.004)],8,X)
        body.tube("soot",[(0,-.545,.09),(0,-.653,.098)],[(.046,.023),(.01,.006)],6,X)

    wings = []
    for s in (-1,1):
        if owl:
            # Facial discs, recessed eye surrounds and hooked supraorbital ridges.
            axis = V((s*.29,-1,.04)).normalized()
            c = V((s*.159,-.638,.143))
            body.egg("down",c,(.19,.209,.078),14,5,axis)
            body.egg("soot",c+axis*.061,(.113,.107,.031),10,4,axis)
            body.egg("eye",c+axis*.079,(.087,.089,.03),12,4,axis)
            eye = c+axis*.105
            body.egg("ink",eye,(.048,.055,.019),10,4,axis)
            body.tube("down",[(s*.039,-.737,.191),(s*.144,-.749,.236),
                             (s*.264,-.675,.279),(s*.318,-.606,.269)],
                      [.027,.053,.046,.014],7,Z)
        else:
            axis = V((s*.86,-.53,.1)).normalized()
            eye = V((s*.172,-.465,.174))
            body.egg("covert",eye-axis*.011,(.064,.067,.035),12,5,axis)
            body.egg("ink",eye,(.051,.052,.036),12,6,axis)
        body.egg("rime",eye+axis*(.017 if owl else .031)+V((-.012,0,.018)),
                 (.012,.012,.012),6,3)
        if owl:
            body.egg("owl",(s*.14,.225,-.231),(.103,.136,.20),10,5,Y)
            for k in (-1,0,1):
                x = s*.143+k*.053
                body.tube("iron",[(x,.28,-.32),(x,.366,-.349),(x,.412,-.316),(x,.403,-.28)],
                          [.027,.026,.018,.004],5,X)
            pivot = (s*.281,-.155,.092)
        else:
            body.tube("soot",[(s*.086,.093,-.208),(s*.105,.18,-.237),(s*.087,.296,-.163)],
                      [.019,.016,.01],6,X)
            for k in (-1,0,1):
                body.tube("soot",[(s*.088,.269,-.18),(s*.088+k*.024,.333,-.144),
                                  (s*.091+k*.027,.338,-.116)],[.009,.008,.003],5,X)
            pivot = (s*.19,-.119,.06)
        wing = Part("WingL" if s<0 else "WingR",pivot)
        wings.append(wing)
        scale = 1 if owl else .597

        def point(x,y,z):
            return V(pivot)+V((s*x,y,z))*scale

        # Leading edge and cambered mantle. Profile narrows towards the wrist.
        rows = []
        for x,y,z,w,h in [(-.13,.174,-.024,.27,.12),(.086,.18,.04,.37,.146),
                          (.397,.142,.101,.377,.127),(.65,.087,.167,.341,.105),
                          (.848,.018,.214,.278,.078),(1.056,-.045,.22,.187,.054),
                          (1.27,-.072,.181,.082,.024)]:
            rows.append([point(x,y+w*cos(a),z+s*h*sin(a)) for a in circle(12)])
        wing.skin(rows,"mantle" if owl else "covert")
        tips = [(1.651,-.209,.068),(1.717,-.013,.037),(1.682,.179,.008),
                (1.584,.369,-.011),(1.443,.514,-.019),(1.27,.639,-.026),
                (1.076,.701,-.033),(.879,.751,-.039),(.676,.783,-.051),
                (.48,.803,-.059),(.292,.788,-.064),(.096,.736,-.069)]
        for j,(x,y,z) in enumerate(tips):
            root = min(.959,.049+.62*x)
            p = point(root,-.103+.364*j/11,.209*min(1,x))
            extension = .09*sin(j*2.68)
            feather(wing,"barred" if owl else "quill",p,point(x,y,z+extension*.13),
                    (.133 if j < 4 else .151)*scale,.035*scale,.071*scale)
        for j in range(9):
            f = j/8
            feather(wing,"barred" if owl else "covert",
                    point(.052+.877*f,.061-.167*f,.113+.147*f),
                    point(.156+1.207*f,.637-.563*f**2,.053+.114*f),
                    .142*scale,.037*scale,.062*scale,True)
        # Small overlapping lesser coverts break up the broad leading edge.
        for j in range(4):
            f = j/3
            feather(wing,"down" if owl else "quill",
                    point(.047+.708*f,-.082-.099*f,.109+.13*f),
                    point(.167+.82*f,.415-.264*f,.15+.1*f),
                    .151*scale,.043*scale,.057*scale,True)
    return finish(name,body,*wings)


def block(g,mat,c,size,b=.015):
    x,y,h = [d/2 for d in size]
    b = min(b,x*.48,y*.48,h*.48)
    rows = []
    for z,k in [(-h,b*.55),(-h+b,0),(h-b,0),(h,b*.55)]:
        a,d = x-k,y-k
        rows.append([V(c)+V((i,j,z)) for i,j in
                     [(a,d-b),(a-b,d),(-a+b,d),(-a,d-b),(-a,-d+b),(-a+b,-d),(a-b,-d),(a,-d+b)]])
    g.skin(rows,mat,smooth=False)


def leaf(g,c,d,w,mat="holly",up=Z):
    c,d = V(c),V(d)
    a = V(up).cross(d).normalized()
    b = d.normalized().cross(a)
    sharp = mat == "holly"
    prof = [.05,.52,1,.65,1,.49,.68,.31,.018] if sharp else [.08,.28,.65,.94,1,.78,.25]
    rows = []
    mid = []
    for j,width in enumerate(prof):
        f = j/(len(prof)-1)
        p = c+f*d+w*.32*b*sin(pi*f)
        mid.append(p+b*.105*w)
        rows.append([p+a*w*width*cos(t)+b*w*(.09*sin(t)-.24*abs(cos(t))*width)
                     for t in circle(4)])
    g.skin(rows,mat)
    g.tube("vein",mid[::2],w*.034,4,ref=a)


def sprig(g,c,size):
    c = V(c)
    for p in [(-.199,.082,.057),(.042,.178,.078),(.212,.008,.05)]:
        leaf(g,c,V(p)*size,.066*size)
    for x,y,z in [(-.048,-.028,.04),(.046,-.039,.049),(.003,.028,.083)]:
        g.egg("berry",c+V((x,y,z))*size,[.055*size]*3,9,5)


def bow(g,c,size,mat="silk"):
    c = V(c)
    for s in (-1,1):
        # Flat folded loops with a central pinch and ribbon tails.
        path = [(.018,0,.011),(.085,-.057,.028),(.174,-.079,.048),(.227,-.077,.063),
                (.264,-.059,.072),(.283,-.021,.075),(.277,.023,.075),
                (.25,.051,.067),(.176,.066,.048),(.092,.044,.029),(.04,.007,0)]
        g.tube(mat,[c+V((s*x,y,z+.016*s*x))*size for x,y,z in path],
               [(size*h,size*.012) for h in (.023,.055,.078,.094,.093,.091,.087,.08,.061,.044,.023)],
               10,Z,twist=.47*s)
        # The heavy velvet tails ride on the front of the bell shoulder.
        if mat=="velvet":
            tail = [(.016,-.018,.005),(.047,-.061,-.058),(.092,-.099,-.12),
                    (.129,-.126,-.188),(.173,-.128,-.251),(.204,-.135,-.309+s*.031)]
        else:
            tail = [(.016,0,0),(.064,.014,-.074),(.113,-.016,-.146),
                    (.141,-.058,-.20),(.191,-.054,-.273+s*.024)]
        g.tube(mat,[c+V((s*x,y,z))*size for x,y,z in tail],
               (.061*size,.009*size),8,X,twist=s*.43)
    g.egg(mat,c,(.071*size,.077*size,.076*size),10,6)
