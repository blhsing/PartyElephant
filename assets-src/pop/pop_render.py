"""Shared orthographic Cycles stage for the Jingle Pop atlas and HUD."""
from pathlib import Path
import struct
import sys
import tempfile
import zlib

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent/"rally"))
from popkit_items import Geo, empty, sat, rgb, EXTRA_BAKES, photo, TEX
import popkit_status
import popkit_cream

OUT = HERE/"out"


def stage():
    scene = bpy.context.scene
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 20
    scene.cycles.max_bounces = 4
    scene.cycles.use_denoising = False
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "Standard"
    # Give the white snow and glass speculars some headroom in the PNG pass.
    scene.view_settings.exposure = -0.7
    scene.world = bpy.data.worlds.new("Winter studio")
    scene.world.color = (.48,.54,.66)
    bpy.ops.object.camera_add(location=(0,0,24))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    scene.camera.data.clip_end = 100
    # Distant key, warm strip and cool kicker. Scale kept constant for each render.
    for pos,power,width,height,color in [
        ((-9,8,15),3550,10,7,(1,.89,.73)),
        ((8,3,9),1650,2,11,(.79,.90,1)),
        ((-3,-10,8),950,9,2,(1,.81,.62))]:
        bpy.ops.object.light_add(type="AREA",location=pos)
        light = bpy.context.object
        light.data.energy = power
        light.data.shape = "RECTANGLE"
        light.data.size = width
        light.data.size_y = height
        light.data.color = color
        light.rotation_euler = (-light.location).to_track_quat("-Z","Y").to_euler()
    OUT.mkdir(exist_ok=True)
    return empty("Pop studio")


def fit(g,centre,size):
    """Centre a mesh by its rendered bounding box, preserving aspect and depth."""
    pts = np.asarray(g.points,dtype=np.float64)
    lo,hi = pts.min(axis=0),pts.max(axis=0)
    scale = size/max((hi-lo)[:2])
    g.points = ((pts-(lo+hi)*.5)*scale+np.asarray(centre)).tolist()


def render(g,root,label,w,h,span,ss=2):
    """Top-left first, straight alpha sRGB. Supersample in premultiplied form."""
    scene = bpy.context.scene
    scene.camera.data.ortho_scale = span
    scene.render.resolution_x = w*ss
    scene.render.resolution_y = h*ss
    ob = g.finish(root,label)
    with tempfile.TemporaryDirectory(dir=OUT) as temp:
        path = Path(temp)/"pass.png"
        scene.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(str(path),check_existing=False)
        im.colorspace_settings.name = "Non-Color"
        im.alpha_mode = "STRAIGHT"
        buf = np.empty(w*h*ss*ss*4,np.float32)
        im.pixels.foreach_get(buf)
        bpy.data.images.remove(im)
    bpy.data.objects.remove(ob,do_unlink=True)
    data = buf.reshape(h*ss,w*ss,4)[::-1]
    data[:,:,:3] *= data[:,:,3:4]
    rgba = data.reshape(h,ss,w,ss,4).mean(axis=(1,3))
    rgba[:,:,:3] /= np.maximum(1e-7,rgba[:,:,3:4])
    if rgba[:,:,3].max() < .18:
        raise RuntimeError("Empty Cycles layer: "+label)
    return rgba


def save(path,rgba):
    """Bleed hidden RGB into 3 transparent texels for filtered sampling."""
    path.parent.mkdir(exist_ok=True,parents=True)
    rgba = sat(rgba.copy())
    valid = rgba[:,:,3] > 0
    for _ in range(3):
        for axis,d in ((0,1),(1,1),(0,-1),(1,-1)):
            mask = (~valid)&np.roll(valid,d,axis)
            mask[(0 if d>0 else -1) if axis==0 else slice(None),
                 (0 if d>0 else -1) if axis==1 else slice(None)] = False
            rgba[mask,:3] = np.roll(rgba[:,:,:3],d,axis)[mask]
            valid |= mask
    def chunk(tag,buf):
        return struct.pack(">I",len(buf))+tag+buf+struct.pack(">I",zlib.crc32(tag+buf))
    h,w = rgba.shape[:2]
    raw = b"".join(b"\0"+row.tobytes() for row in np.uint8(rgba*255+.5))
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+
                     chunk(b"IHDR",struct.pack(">2I5B",w,h,8,6,0,0,0))+
                     chunk(b"IDAT",zlib.compress(raw,7))+chunk(b"IEND",b""))
    print("POP_PNG",path,w,h)


def merge(target,source):
    first = len(target.points)
    target.points.extend(source.points)
    target.faces.extend(tuple(i+first for i in f) for f in source.faces)
    target.corners.extend(source.corners)
    target.paint.extend(source.paint)
    target.soft.extend(source.soft)


def tinted(src,code,roughness,metal=0,strength=.55):
    d,n,o = photo(src,512)
    luma = d.mean(axis=2)
    d = rgb(code)*np.clip(1+(luma-luma.mean())*1.65,.52,1.34)[:,:,None]
    n[:,:,:2] = .5+strength*(n[:,:,:2]-.5)
    o[:,:,1] = sat(roughness+.36*(o[:,:,1]-o[:,:,1].mean()))
    o[:,:,2] = sat(metal+.09*(o[:,:,2]-o[:,:,2].mean()))
    return d,n,o


def gilded_star(g,center,r,key="brass",points=5,inner=.47,phase=0):
    from math import sin,cos,tau
    c = Vector(center)
    row = []
    for i in range(2*points):
        t = phase+i*tau/(2*points)
        a = r*(inner if i%2 else 1)
        row.append(g.vert(c+Vector((-a*sin(t),a*cos(t),0))))
    peak = g.vert(c+Vector((0,0,.37*r)))
    for i,p in enumerate(row):
        g.face([p,row[(i+1)%len(row)],peak],[(0,0),(1,0),(.5,1)],key,False)
