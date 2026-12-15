"""Dasher fallback and six-car roster. One camera scale per set, fixed per-car pose."""
from math import pi, radians, sin, cos
import re

import bpy
import numpy as np
from mathutils import Matrix, Vector

import studio
from studio import ROOT, X, Y, Z, linear

U = (-1.3038, 1.2659)        # PickKarts.Measure on the TV (the log line "pick karts: ... sweep bounds"); pickkart.js DASHER
V = (-.3677, 1.0333)
HEIGHT = max((V[1]-V[0])/.86, (U[1]-U[0])/(.90*16/9))
ELEV = radians(22)
YAW = radians(54)
CARS = {
    "dasher": "car_dasher",
    "gingersnap": "car_gingersnap",
    "snowplow": "car_snowplow",
    "cometsled": "car_comet_sled",
    "windup": "car_windup",
    "bigstocking": "car_big_stocking",
}


def palette():
    """Read the phone source and cross-check every slot against Mg.SlotColor."""
    js = (ROOT/"web/play/js/gl3d.js").read_text(encoding="utf-8-sig")
    cs = (ROOT/"game/src/Minigames/Common/Mg.cs").read_text(encoding="utf-8-sig")
    def values(src, key):
        array = re.search(r"\b"+key+r"\s*=\s*(\[.*?\])\s*;",src,re.S)
        if not array:
            raise ValueError("Cannot read paint table " + key)
        return re.findall(r"""['"]([0-9A-Fa-f]{6})['"]""",array[1].upper())
    hues = values(js,"SLOT_HUES")
    tv = sum((values(cs,key) for key in ("Vivid","Light","Deep")),[])
    if len(hues)!=36 or tv != hues[::3]+hues[1::3]+hues[2::3]:
        raise ValueError("SLOT_HUES and Mg.cs disagree. Check the 36 kart paints.")
    return tv


def colors(h, tone):
    base = linear(h)
    if tone == 2:
        # Color.Lightened happens in display space before source_color conversion.
        srgb = [int(h[i:i+2],16)/255 for i in (0,2,4)]
        second = tuple(((.65*c+.35+.055)/1.055)**2.4 for c in srgb)
    else:
        second = (1,1,1) if tone else base
    return base,second


def paint(mat, car):
    """Port rally_kart_tex.gdshader to Cycles, retaining glTF UVs and scan maps."""
    nt = mat.node_tree
    nodes, link = nt.nodes, nt.links.new
    bs = next(n for n in nodes if n.type == 'BSDF_PRINCIPLED')
    photo = next(n for n in nodes if n.type == 'TEX_IMAGE' and n.image
                 and 'paint_d' in n.image.filepath.lower())

    def calc(op,*args):
        n = nodes.new('ShaderNodeMath')
        n.operation = op
        for arg,sock in zip(args,n.inputs):
            if isinstance(arg,(int,float)):
                sock.default_value = arg
            else:
                link(arg,sock)
        return n.outputs[0]

    def dot(v,axis):
        n = nodes.new('ShaderNodeVectorMath')
        n.operation = 'DOT_PRODUCT'
        link(v,n.inputs[0])
        n.inputs[1].default_value = axis
        return n.outputs['Value']

    def clip(v,lo,hi):
        return calc('MINIMUM',hi,calc('MAXIMUM',lo,v))

    tc = nodes.new('ShaderNodeTexCoord')
    tc.object = car
    p = tc.outputs['Object']
    # Blender (x,y,z) -> glTF (x,z,-y) -> RallyGlb's half-turn (-x,z,y).
    u = dot(p,(-1,0,.37))
    v = dot(p,(0,1,.93))
    f = calc('FRACT',calc('MULTIPLY',2.4,calc('ADD',u,v)))
    stripes = calc('SUBTRACT',1,calc('LESS_THAN',f,.5))
    def cell(x):
        q = calc('SUBTRACT',calc('FRACT',calc('MULTIPLY_ADD',x,3,.5)),.5)
        return calc('MULTIPLY',q,q)
    r = calc('SQRT',calc('ADD',cell(u),cell(v)))
    t = clip(calc('MULTIPLY_ADD',r,-25,6),0,1)
    dots = calc('MULTIPLY',calc('MULTIPLY',t,t),calc('MULTIPLY_ADD',t,-2,3))
    tone = nodes.new('ShaderNodeValue').outputs[0]
    pat = calc('ADD',calc('MULTIPLY',dots,calc('COMPARE',tone,1,.1)),
               calc('MULTIPLY',stripes,calc('GREATER_THAN',tone,1.5)))
    mix = nodes.new('ShaderNodeMixRGB')
    link(pat,mix.inputs[0])
    lum = dot(photo.outputs['Color'],(.299,.587,.114))
    detail = clip(calc('MULTIPLY',lum,1.5),.75,1.15)
    flakes = nodes.new('ShaderNodeVectorMath')
    flakes.operation = 'SCALE'
    link(mix.outputs[0],flakes.inputs[0])
    link(calc('MULTIPLY_ADD',detail,.18,.82),flakes.inputs['Scale'])
    link(flakes.outputs[0],bs.inputs['Base Color'])
    rough = bs.inputs['Roughness']
    source = rough.links[0].from_socket if rough.is_linked else rough.default_value
    link(calc('MULTIPLY_ADD',source,.08,.24),rough)
    for key,value in (('Metallic',.45),('Coat Weight',1.),('Coat Roughness',.06)):
        sock = bs.inputs[key]
        for old in list(sock.links):
            nt.links.remove(old)
        sock.default_value = value
    for n in nodes:
        if n.type == 'NORMAL_MAP':
            n.inputs['Strength'].default_value = .12
    return mix.inputs[1],mix.inputs[2],tone


def shadow_field(width, length, hubs):
    """Analytic PickKarts shadow sampled in the ground plane at subpixel scale."""
    x = ((np.arange(512,dtype=np.float32)+.5)/512-.5)*width
    y = ((np.arange(768,dtype=np.float32)[:,None]+.5)/768-.5)*length
    r2 = (2*x/width)**2+(2*y/length)**2
    t = np.clip((1-r2)/.4,0,1)
    blob = .205*np.exp(-2.7*r2)*t*t*(3-2*t)
    w = sum(np.exp(-2.2*(((x-u)/.135)**2+((y-v)/.21)**2)) for u,v in hubs)
    return np.minimum(.29,blob+.12*np.minimum(1,w))


def contact(car):
    bpy.context.view_layer.update()
    inv = car.matrix_world.inverted()
    hubs = []
    bounds = []
    for ob in car.children_recursive:
        if ob.type != 'MESH':
            continue
        m = inv @ ob.matrix_world
        bounds.extend(m @ Vector(q) for q in ob.bound_box)
        if ob.name.startswith("Wheel_"):
            hubs.append(m.translation.xy)
    if len(hubs)!=4:
        raise ValueError(f"Expected four wheels on {car.name}, got {len(hubs)}")
    lo = np.min(np.array(bounds),axis=0)
    hi = np.max(np.array(bounds),axis=0)
    car.location.z = -float(lo[2])
    width,length = float(hi[0]-lo[0])*1.15,float(hi[1]-lo[1])*1.10
    a = shadow_field(width,length,hubs)
    pixels = np.ones((*a.shape,4),dtype=np.float32)
    pixels[:,:,:3] = a[:,:,None]
    im = bpy.data.images.new("Contact opacity",width=512,height=768,float_buffer=True)
    im.colorspace_settings.name = 'Non-Color'
    im.pixels.foreach_set(pixels.ravel())
    im.update()

    # A camera-only decal. Transparent throughput (1-a) + emission a*C gives
    # the actual soft alpha without noisy stochastic cutouts or a visible floor.
    mat = bpy.data.materials.new("Pick contact")
    mat.use_nodes = True
    nodes,link = mat.node_tree.nodes,mat.node_tree.links.new
    nodes.clear()
    tex = nodes.new('ShaderNodeTexImage')
    tex.image = im
    tex.extension = 'EXTEND'
    inv_a = nodes.new('ShaderNodeMath')
    inv_a.operation = 'SUBTRACT'
    inv_a.inputs[0].default_value = 1
    link(tex.outputs[0],inv_a.inputs[1])
    trans = nodes.new('ShaderNodeBsdfTransparent')
    link(inv_a.outputs[0],trans.inputs[0])
    ink = nodes.new('ShaderNodeEmission')
    ink.inputs['Color'].default_value = (*linear("493333"),1)
    link(tex.outputs[0],ink.inputs['Strength'])
    add = nodes.new('ShaderNodeAddShader')
    link(trans.outputs[0],add.inputs[0])
    link(ink.outputs[0],add.inputs[1])
    link(add.outputs[0],nodes.new('ShaderNodeOutputMaterial').inputs['Surface'])
    g = studio.Part("Contact")
    uv = [(0,0),(1,0),(1,1),(0,1)]
    g.face([g.vertex(((u-.5)*width,(v-.5)*length,.006)) for u,v in uv],
           mat,False,uv)
    plane = studio.emit(g,car.parent,Matrix.Rotation(YAW,4,'Z'))
    plane.visible_diffuse = plane.visible_glossy = plane.visible_shadow = False
    plane.visible_transmission = plane.visible_volume_scatter = False


def prepare(mini=False):
    root = studio.start(pick=True)
    scene = bpy.context.scene
    scene.render.resolution_x,scene.render.resolution_y = (384,216) if mini else (576,324)
    scene.render.use_persistent_data = True
    up = Y*sin(ELEV)+Z*cos(ELEV)
    eye = -Y*cos(ELEV)+Z*sin(ELEV)
    target = X*(sum(U)*.5)+up*(sum(V)*.5-.02*HEIGHT)
    scene.camera.matrix_world = (Matrix.Translation(target+eye*6)
                                 @ Matrix((X,up,eye)).to_4x4().transposed())
    scene.camera.data.sensor_fit = 'HORIZONTAL'
    scene.camera.data.ortho_scale = HEIGHT*16/9
    bg = next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND')
    bg.inputs['Color'].default_value = (*linear('F3F5FF'),1)
    bg.inputs['Strength'].default_value = .32
    for name,(x,y,z),h,energy,spec in [
        ("Key",(.35857,.71714,-.59761),"FFF3DF",.78,.85),
        ("Fill",(-.81784,.24934,-.51863),"E1EEFF",.38,.20),
        ("Rim",(-.36020,.58032,.73040),"FFF0CF",.36,.65)]:
        light = bpy.data.lights.new(name,'SUN')
        light.color = linear(h)
        light.energy = pi*energy  # Cycles irradiance -> Lambertian reflected radiance
        light.angle = radians(14)
        light.use_shadow = False
        light.specular_factor = spec
        ob = bpy.data.objects.new(name,light)
        scene.collection.objects.link(ob)
        ob.location = Vector((-x,z,y))*5
        ob.rotation_euler = (-ob.location).to_track_quat('-Z','Y').to_euler()
    return root


def controls(car):
    mats = {m for o in car.children_recursive if o.type == 'MESH'
            for m in o.data.materials if m and m.name.partition('.')[0]=='SLOT_BODY'}
    if not mats:
        raise ValueError("Missing SLOT_BODY paint on " + car.name)
    return [paint(m,car) for m in mats]


def render_paints(prefix, paints, table, sockets):
    for index in paints:
        tone = index//12
        base,second = colors(table[index],tone)
        for first,other,pattern in sockets:
            first.default_value = (*base,1)
            other.default_value = (*second,1)
            pattern.default_value = tone
        key = f"{prefix}_{index}"
        print(f"ICON {key} #{table[index]} tone={tone}",flush=True)
        studio.render_png(key)
        print(f"ICON OK {key}",flush=True)


def render_batch(paints):
    table = palette()
    root = prepare()
    car = studio.glb(CARS["dasher"],root,Matrix.Rotation(YAW,4,'Z'))
    contact(car)
    render_paints("pick/dasher",paints,table,controls(car))


def roster_height(boxes):
    """Union before centring. Use the same metres/pixel even for a one-tile run."""
    w,h = (max(hi[i] for lo,hi in boxes)-min(lo[i] for lo,hi in boxes)
           for i in (0,1))
    return max(h/.86,w/(.90*16/9))


def render_minis(requests):
    table = palette()
    root = prepare(mini=True)
    camera = bpy.context.scene.camera
    up = Y*sin(ELEV)+Z*cos(ELEV)
    eye = -Y*cos(ELEV)+Z*sin(ELEV)
    view = Matrix((X,up,eye)).to_4x4()
    rigs, boxes = {}, {}
    for key,stem in CARS.items():
        holder = studio.group(key,root)
        car = studio.glb(stem,holder,Matrix.Rotation(YAW,4,'Z'))
        contact(car)
        # The contact quad is a sibling. Its transparent corners must never
        # contribute to either the scale or the optical centre.
        boxes[key] = studio.bounds(car,view)
        meshes = [ob for ob in holder.children_recursive if ob.type == 'MESH']
        for ob in meshes:
            ob.hide_render = True
        rigs[key] = (car,meshes)
    height = roster_height(list(boxes.values()))
    camera.data.ortho_scale = height*16/9
    print(f"PICKMINI common ortho height={height:.6f} m",flush=True)
    for key,paints in requests.items():
        car,meshes = rigs[key]
        lo,hi = boxes[key]
        mid = (lo+hi)*.5
        camera.location = X*mid.x+up*mid.y+eye*6
        for ob in meshes:
            ob.hide_render = False
        print(f"PICKMINI {key} bounds={tuple(lo)[:2]}..{tuple(hi)[:2]}",flush=True)
        render_paints("pickmini/"+key,paints,table,controls(car))
        for ob in meshes:
            ob.hide_render = True
