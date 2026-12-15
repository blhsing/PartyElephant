"""Road pickup in metres. Paper, rolled lid, two bound satin bands and a six-loop rosette.
The prank insert shares the front/back ribbon surface defined below.
"""
from pathlib import Path
from math import pi, sin, cos, sqrt
import bpy
from itkit_items import Part, V, X, Y, Z, finish

TEX = Path(__file__).resolve().parent / "textures"
STYLES = [
    ("red_gold", "E8AB30", "FFC64A"),
    ("green_holly", "C51B28", "E52932"),
    ("blue_snow", "D5E1F1", "F6FAFF"),
    ("purple_dots", "F98DBB", "FFB0D2"),
    ("candy", "C10C21", "EF2F39"),
    ("orange_dots", "2056AA", "357CDD"),
    ("teal_stripes", "EDAF39", "FFD067"),
    ("risky", "FFB10D", "EC1A27"),
]
BODY, LID, TOP = .88, .916, .862
LID_LOW = .678
BAND_HALF = .073
# The ribbon centre line on the vertical faces is 6 mm above the wrap.
FACE_PAPER = BODY/2
FACE_BAND = FACE_PAPER + .012


def _image(folder, stem, colour=False):
    img = bpy.data.images.load(str(TEX/folder/(stem+".jpg")),check_existing=True)
    img.colorspace_settings.name = "sRGB" if colour else "Non-Color"
    return img


def _risk_print():
    """Re-ink the existing question-mark plate on the CC0 fibre scan."""
    import numpy as np
    from os import getpid
    path = TEX/"itembox"/"itembox_midnight_d.jpg"
    if not path.exists():
        def pixels(folder,stem):
            im = bpy.data.images.load(str(TEX/folder/(stem+".jpg")),check_existing=False)
            try:
                im.colorspace_settings.name = "Non-Color"
                im.scale(1024,1024)
                p = np.empty(1024*1024*4,np.float32)
                im.pixels.foreach_get(p)
                return p.reshape(1024,1024,4)
            finally:
                bpy.data.images.remove(im)
        ink = pixels("itembox","itembox_risky_d")
        fibres = pixels("1024","paper_d")
        mark = np.clip((ink[:,:,1:2]-.35)*2.4,0,1)
        ink[:,:,:3] = ((1-mark)*np.array([.051,.061,.111])+mark*np.array([1.,.696,.104]))*fibres[:,:,:3]
        ink[:,:,3] = 1.
        out = bpy.data.images.new("Midnight plate",1024,1024,alpha=False)
        try:
            out.colorspace_settings.name = "Non-Color"
            out.pixels.foreach_set(ink.ravel())
            out.update()
            tmp = path.with_name(f".midnight-{getpid()}.jpg")
            out.filepath_raw = str(tmp)
            out.file_format = "JPEG"
            out.save()
            tmp.replace(path)
        finally:
            bpy.data.images.remove(out)
    return _image("itembox","itembox_midnight_d",True)


def fabric(style,label,colour=None):
    mat = bpy.data.materials.new("Item"+label+str(style))
    mat.use_nodes = True
    tree = mat.node_tree
    node,link = tree.nodes.new,tree.links.new
    shader = next(n for n in tree.nodes if n.type=="BSDF_PRINCIPLED")
    silk = colour is not None
    folder,stem = ("real","silk") if silk else ("1024","paper")
    def sample(img,y):
        tex = node("ShaderNodeTexImage")
        tex.image = img
        tex.location = (-835,y)
        return tex.outputs["Color"]
    if silk:
        c = tuple((ch/255.)**2.2 for ch in bytes.fromhex(colour))
        mix = node("ShaderNodeMix")
        mix.location = (-440,435)
        mix.data_type = "RGBA"
        mix.blend_type = "MULTIPLY"
        mix.inputs[0].default_value = 1.
        mix.inputs[7].default_value = (*c,1.)
        link(sample(_image("real","silk_d",True),420),mix.inputs[6])
        link(mix.outputs[2],shader.inputs["Base Color"])
        if "Sheen Weight" in shader.inputs:
            shader.inputs["Sheen Weight"].default_value = .33
            shader.inputs["Sheen Roughness"].default_value = .36
    else:
        d = _risk_print() if style==7 else _image("itembox","itembox_"+STYLES[style][0]+"_d",True)
        link(sample(d,420),shader.inputs["Base Color"])
    channels = node("ShaderNodeSeparateColor")
    channels.location = (-415,70)
    link(sample(_image(folder,stem+"_orm"),70),channels.inputs[0])
    link(channels.outputs[1],shader.inputs["Roughness"])
    link(channels.outputs[2],shader.inputs["Metallic"])
    bump = node("ShaderNodeNormalMap")
    bump.location = (-415,-275)
    bump.inputs["Strength"].default_value = .78 if silk else .64
    link(sample(_image(folder,stem+"_n"),-280),bump.inputs["Color"])
    link(bump.outputs["Normal"],shader.inputs["Normal"])
    return mat


def carton(g,wrap,trim,style,lid):
    # The tucked lower roll is narrower than the lid skirt. The shadow line
    # and the thin foil rule above it continue around all four rounded corners.
    if lid:
        profile = [(.027,.678),(.012,.68),(.004,.685),(0,.692),(0,.699),
                   (0,.710),(0,.837),(.003,.849),(.01,.857),(.022,TOP)]
        half,corner = LID/2,.032
    else:
        profile = [(.021,0),(.009,.003),(.003,.009),(0,.02),(0,.65),
                   (.002,.663),(.007,.671),(.009,.684)]
        half,corner = BODY/2,.027
    rows = []
    for inset,z in profile:
        row = []
        for i in range(4):
            u = (X,Y,-X,-Y)[i]
            v = Z.cross(u)
            for j in range(5):
                angle = j*pi/8
                row.append((u+v)*(half-corner)+(u*cos(angle)+v*sin(angle))*(corner-inset)+Z*z)
        rows.append(row)
    def ink(j,i):
        if lid and (j==4 or (style==7 and j==5)):
            return trim
        if not lid and j==6:
            return "ink"
        return wrap
    start = len(g.uv)
    g.skin(rows,ink,v=[h for r,h in profile])
    # Perimeter UVs give the straight panels almost the full tile width.
    # Never stretch the face artwork round the narrow radiused corners.
    tiles = .77 if style not in (4,6) else .98
    for k in range(start,len(g.uv)-40):
        u,v = g.uv[k]
        i = round(u*20)
        f = i//5 + (i%5)*.014
        g.uv[k] = (.5+(f-.528)*tiles,.05+v*tiles/.88)
    for k in range(40):
        # The bottom cap's winding is reversed by skin().
        p = rows[0][19-k] if k<20 else rows[-1][k-20]
        g.uv[start+4*20*(len(profile)-1)+k] = (.5+p.x*tiles,.5+p.y*tiles)


def ribbon(g,mat,points,widths,across,rolls=None,fork=False,hem=None):
    """Double-faced satin with rolled edges, a shallow central flute and a cut end."""
    rows,dist = [],[0.]
    path = list(map(V,points))
    for j,p in enumerate(path):
        if j:
            dist.append(dist[-1]+(p-path[j-1]).length)
        t = (path[min(j+1,len(path)-1)]-path[max(0,j-1)]).normalized()
        n = t.cross(across).normalized()
        w = n.cross(t)
        angle = rolls[j] if rolls else 0
        a,b = w*cos(angle)+n*sin(angle),n*cos(angle)-w*sin(angle)
        width = widths[j] if isinstance(widths,list) else widths
        row = []
        for x,y in [(1,0),(.954,1),(.84,1),(0,1),(-.84,1),(-.954,1),(-1,0),
                    (-.92,-1),(0,-1),(.92,-1)]:
            lift = (.006 if rolls else .0015)*(1-x*x)
            cut = .048*(1-abs(x)) if fork and j==len(path)-1 else 0.
            row.append(p+a*x*width+b*(lift+y*.0036)-t*cut)
        rows.append(row)
    def colour(j,i):
        return hem if hem and i in (1,4) else mat
    g.skin(rows,colour,v=[d/.35 for d in dist],repeat=(.87,1))


def band(g,mat,trim,direction,upper):
    cross = Z.cross(direction)
    half = [(.432,.006),(.442,.011),(.446,.023),(.446,.628),(.45,.655),
            (.464,.687),(.464,.829)]
    for i in range(1,6):
        t = i*pi/10
        half.append((.425+.039*cos(t),.829+.039*sin(t)))
    half += [(.21,.868),(.092,.868+.011*upper)]
    path = [-direction*x+Z*z for x,z in half]+[direction*x+Z*z for x,z in reversed(half)]
    ribbon(g,mat,path,BAND_HALF,cross,hem=trim)


def flower(g,mat):
    # Paired outer ears and two smaller loops nest against the rolled knot.
    for i in range(6):
        angle = .13+i*pi/3
        a = X*cos(angle)+Y*sin(angle)
        b = Z.cross(a)
        length = (.361,.267,.304,.352,.246,.307)[i]
        high = (1.032,1.065,1.036,1.046,1.054,1.036)[i]
        path,w,roll = [],[],[]
        for j in range(17):
            t = j/16
            q = sin(pi*t)
            r = .022+(length-.022)*(1-(1-q)**.78)
            h = .932+(high-.932)*q**1.1*(1+.61*cos(t*pi))-.05*t**3
            path.append(a*r+b*(.032*sin(2*pi*t))+Z*h)
            w.append(.027+.054*q**.72)
            roll.append(.46*sin(2*pi*t+.73*i)+.11)
        ribbon(g,mat,path,w,b,roll)
    g.tube(mat,[(-.079,0,.946),(-.067,0,.952),(-.058,0,.954),(-.047,0,.956),
                (.006,0,.962),(.051,0,.959),(.064,0,.956),(.078,0,.951)],
           [(.067,.051),(.082,.071),(.079,.065),(.082,.073),(.078,.082),
            (.082,.073),(.079,.069),(.065,.052)],16,Y)


def tail(g,mat,s):
    # Fork-cut ends remain above the prank insert.
    pts = [(s*x,y,z) for x,y,z in [(.016,-.012,.926),(.093,-.121,.902),
           (.141,-.223,.888),(.204,-.351,.879),(.226,-.423,.879),
           (.232,-.45,.87),(.237,-.467,.853),(.239,-.474,.831),
           (.241,-.475,.787),(.245,-.478,.718 if s<0 else .688)]]
    ribbon(g,mat,pts,[.031,.045,.054,.061,.062,.064,.065,.067,.069,.072],X,fork=True)


def build_box(asset, style):
    _,colour,bow_colour = STYLES[style]
    g = Part("Box")
    wrap = fabric(style,"Wrap")
    satin = fabric(style,"Satin",colour)
    bow = fabric(style,"Bow",bow_colour)
    trim = "chrome" if style in (2,3,5) else "gilt"
    carton(g,wrap,trim,style,False)
    carton(g,wrap,trim,style,True)
    for i,direction in enumerate((X,Y)):
        band(g,satin,trim,direction,i)
    for s in (-1,1):
        tail(g,bow,s)
    flower(g,bow)
    if style==7:
        # Black slashes on a continuous gold warning stripe. Keep the short
        # straight panels off the curved corners, underneath the vertical tie.
        for d in (X,Y,-X,-Y):
            w = Z.cross(d)
            for k in range(-4,5):
                if k==0:
                    continue
                g.panel([d*.460+w*(.087*k+x)+Z*z for x,z in
                         [(-.045,.714),(-.003,.714),(.046,.829),(.004,.829)]],"ink",d)
    assert min(p[2] for p in g.points) == 0., "Pickup must sit on the road"
    return finish(asset,g)
