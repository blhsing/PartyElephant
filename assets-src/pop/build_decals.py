"""Standalone Blender build of Jingle Pop's five ground decals.
blender -b --factory-startup --python-exit-code 1 -P assets-src/pop/build_decals.py
Writes straight-alpha sRGB PNGs beside this script in out/fx.
"""
from math import sin, cos, tau
from pathlib import Path
from random import Random
import struct
import sys
import zlib

import bpy
import numpy as np
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0,str(HERE.parent / "rally"))
from popkit_items import Geo, O, Z, empty, rgb, sat
from popkit_status import leaf

OUT = HERE/"out"/"fx"
N = 512
STYLES = {
    "tow": ("brass","ffe086",.71),
    "hug": ("pink","ff5798",.72),
    "soot": ("forged","302a40",.44),
    "pull": ("holly","8affb0",.76),
    "box": ("brass","ffc352",1.0),
}


def camera_and_lights(scene):
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = False
    scene.render.resolution_x = N
    scene.render.resolution_y = N
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Softbox")
    scene.world.color = (.38,.42,.5)
    bpy.ops.object.camera_add(location=(0,0,4))
    scene.camera = bpy.context.object
    scene.camera.data.type = "ORTHO"
    scene.camera.data.ortho_scale = 2.0
    for x,y,z,power,size in [(-1,1.8,3,115,2.1),(1.6,-.6,2,62,1.3)]:
        bpy.ops.object.light_add(type="AREA",location=(x,y,z))
        light = bpy.context.object
        light.data.energy = power
        light.data.shape = "DISK"
        light.data.size = size
        light.rotation_euler = (-light.location).to_track_quat("-Z","Y").to_euler()


def polar(a,r,z=0):
    return Vector((cos(a)*r,sin(a)*r,z))


def jewel(g,paint,p,points,phase,outer,inner):
    row = [g.vert(p+polar(phase+i*tau/(2*points),inner if i%2 else outer))
           for i in range(2*points)]
    tip = g.vert(p+Vector((0,0,outer*.44)))
    for i in range(len(row)):
        g.face([row[i],row[(i+1)%len(row)],tip],[(0,0),(1,0),(.5,1)],paint,False)


def heart(g,p,a):
    row = []
    for j in range(28):
        t = tau*j/28
        x = .075*sin(t)**3
        y = .0047*(13*cos(t)-5*cos(2*t)-2*cos(3*t)-cos(4*t)+2)
        row.append(g.vert(p+polar(a,y)+polar(a-tau/4,x)))
    c = g.vert(p+Vector((0,0,.034)))
    for i in range(len(row)):
        g.face([row[(i+1)%len(row)],row[i],c],[(0,0),(1,0),(.5,1)],"pink")


def motif(name):
    rng = Random(25)
    g = Geo()
    ink = STYLES[name][0]
    count = {"box":8,"hug":8,"pull":6,"tow":6,"soot":10}[name]
    for i in range(count):
        a = tau*i/count
        half = tau/(2*count)
        for r,w in ((.735,.015),(.774,.006)):
            arc = [polar(a+half*(.39+1.22*j/28),r) for j in range(29)]
            g.tube("brass" if name=="pull" else ink,arc,w,8)
        p = polar(a,.749,.018)
        if name=="hug":
            heart(g,p,a)
            jewel(g,"ivory",polar(a+half,.638),4,a+half,.032,.011)
        elif name=="tow":
            # Bent recovery hook with a pierced eye at each break in the braid.
            g.hoop("brass",p+polar(a,.072),Z,.031,.01,18)
            coords = [(0,.045),(0,.015),(-.034,-.018),(-.04,-.055),
                      (-.02,-.083),(.019,-.086),(.045,-.057),(.041,-.022)]
            g.tube("brass",[p+polar(a,y)+polar(a+tau/4,x) for x,y in coords],
                   [.013,.015,.017,.019,.016,.013,.011,.003],8)
            for k in range(8):
                t = a+half*(.47+1.05*k/7)
                g.rod("nut",polar(t-.013,.718,.008),polar(t+.013,.753,.008),.006,6)
        elif name=="pull":
            for s in (-1,1):
                leaf(g,p,p+polar(a,.115)+polar(a+tau/4,s*.112),.05)
                g.rod("ivory",polar(a,.539),polar(a+s*.104,.622),.014,8)
            for j in range(3):
                g.oval("ruby",p+polar(tau*j/3,.029,.016),(.029,)*3,10,6)
        elif name=="soot":
            for k in range(9):
                rad = rng.uniform(.013,.058)
                g.oval("coal" if k%3 else "forged",p+polar(rng.random()*tau,rng.random()*.066,k*.004),
                       (rad,rad,.023),10,6)
            for _ in range(14):
                r = rng.uniform(.005,.017)
                g.oval("coal",polar(a+rng.random()*2*half,rng.uniform(.614,.87)),(r,)*3,7,4)
        else:
            jewel(g,"brass",p,4,a,.093 if i%2==0 else .061,.023)
            jewel(g,"ivory",polar(a+half,.654),4,a+half,.033,.012)
            for j in range(7):
                t = a+half*(.4+.2*j)
                g.oval("brass",polar(t,.841),(.009,)*3,7,4)
    if name=="box":
        g.hoop("brass",O,Z,.574,.009,80)
        for i in range(16):
            a = tau*i/16
            g.rod("ivory",polar(a,.32),polar(a,.51 if i%2 else .465),.006,6)
    return g


def blur(alpha, width):
    # Gaussian bloom from the actual render, including its pierced elements.
    q = np.fft.fftfreq(N)
    kernel = np.exp(-.5*(tau*width)**2*(q[:,None]**2+q[None,:]**2))
    return np.fft.ifft2(np.fft.fft2(alpha)*kernel).real


def finish(name,tmp):
    image = bpy.data.images.load(str(tmp),check_existing=False)
    image.colorspace_settings.name = "Non-Color"
    image.alpha_mode = "STRAIGHT"
    raw = np.empty(N*N*4,np.float32)
    image.pixels.foreach_get(raw)
    bpy.data.images.remove(image)
    raw = raw.reshape(N,N,4)
    alpha = raw[:,:,3]
    if alpha.max()<.2:
        raise RuntimeError("Empty decal render: "+name)
    ink,hue,strength = STYLES[name]
    light = rgb(hue)
    broad = blur(alpha,17)
    halo = 1.36*blur(alpha,5)+1.12*broad
    if name=="box":
        halo += 4.7*blur(alpha,61)
    a = sat(alpha*.96)
    under = sat(halo*strength)*(1-a)
    coverage = sat(a+under)
    base = raw[:,:,:3]*(.68 if name!="hug" else .42)
    base += light*(.43 if name!="hug" else .66)
    color = (base*a[:,:,None]+light*under[:,:,None])/np.maximum(coverage[:,:,None],1e-6)
    rgba = np.uint8(sat(np.dstack((color,coverage))[::-1])*255+.5)
    def chunk(tag,buf):
        return struct.pack(">I",len(buf))+tag+buf+struct.pack(">I",zlib.crc32(tag+buf))
    rows = b"".join(b"\0"+row.tobytes() for row in rgba)
    path = OUT/("pop_"+({"box":"box_glow","pull":"pull_ring"}.get(name,"mark_"+name))+".png")
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+
                     chunk(b"IHDR",struct.pack(">2I5B",N,N,8,6,0,0,0))+
                     chunk(b"IDAT",zlib.compress(rows,7))+chunk(b"IEND",b""))
    print("DECAL",path)


def build():
    OUT.mkdir(parents=True,exist_ok=True)
    scene = bpy.context.scene
    camera_and_lights(scene)
    anchor = empty("Decals")
    for name in STYLES:
        tmp = OUT/(".pop_"+name+"_cycles.png")
        ob = motif(name).finish(anchor,name)
        scene.render.filepath = str(tmp)
        bpy.ops.render.render(write_still=True)
        finish(name,tmp)
        bpy.data.objects.remove(ob,do_unlink=True)
        tmp.unlink()


if __name__=="__main__":
    build()
