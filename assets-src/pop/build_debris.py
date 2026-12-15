"""Blender -b --factory-startup -P assets-src/pop/build_debris.py
One 8x8 atlas, 128px cells. Indices count from top left, across, then down.
"""
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))

from math import sin, cos, tau
from random import Random
import bpy
import numpy as np
from mathutils import Vector, Euler
from pop_render import (stage, render, save, Geo, merge, fit, gilded_star,
                        OUT, TEX, rgb, sat, EXTRA_BAKES)
from popkit_items import O, Z
from popkit_status import leaf

GRID, CELL = 8, 128
CELLS = [
    ("feather",4),("wrap",4),("crumb",4),("fruit",4),("drop",4),("cracker",4),
    ("spring",2),("star",2),("confetti",4),("glass",4),("cannon",4),
    ("snow",4),("leaf",2),("heart",2),("soot",4),("spark",4),("gold",4),("candy",4),
]


def paper_sets():
    # Use the actual wrapped gifts' complete triplets when present alongside
    # the bomb paper. Preserve the source artwork and tangent space unchanged.
    keys = ["wrap"]
    for path in sorted(TEX.glob("*/wrap_*_d.*")):
        if path.suffix.lower() not in (".jpg",".png",".jpeg"):
            continue
        base = path.stem[:-2]
        files = [next((p for p in path.parent.glob(base+"_"+k+".*")
                       if p.suffix.lower() in (".png",".jpg",".jpeg")),None)
                 for k in ("d","n","orm")]
        if not all(files):
            continue
        def read(paths=files):
            for f in paths:
                img = bpy.data.images.load(str(f),check_existing=False)
                img.colorspace_settings.name = "Non-Color"
                if tuple(img.size)!=(512,512):
                    img.scale(512,512)
                buf = np.empty(512*512*4,np.float32)
                img.pixels.foreach_get(buf)
                bpy.data.images.remove(img)
                yield buf.reshape(512,512,4)[:,:,:3]
        key = "debris_"+base
        EXTRA_BAKES[key] = read
        keys.append(key)
        if len(keys)==4:
            break
    print("POP_WRAP_SOURCES",keys)
    return keys


def feather(g,i):
    key = ("flight","mantle","bib","down")[i]
    # Curled vane, barbs cut at unequal intervals, a raised shaft and a pale quill.
    shaft = []
    for j in range(23):
        t = j/22
        p = Vector((.135*sin(3.3*t),t-.5,.108*cos(4*t)))
        shaft.append(p+Vector((0,0,.014)))
        row = []
        for side in (-1,0,1):
            w = .193*(sin(3.14159*t)**.7)*(.99-.25*t)+.004
            if (j+side*3+i)%8==0:
                w *= .41
            row.append(g.vert(p+Vector((side*w,.08*abs(side)*sin(3.14*t),-.048*abs(side)))))
        if j:
            for k in (0,1):
                g.face([prev[k],prev[k+1],row[k+1],row[k]],
                       [(k*.5,(j-1)/22),((k+1)*.5,(j-1)/22),((k+1)*.5,t),(k*.5,t)],key)
        prev = row
    g.tube("nut" if i<3 else "ivory",[Vector((-.078,-.653,.102))]+shaft,
           [.018]+[.016-.013*j/22 for j in range(23)],6)


def scrap(g,key,i,rng,strip=False):
    for j in range(13):
        t = j/12
        row = []
        for k in range(9):
            f = k/8
            width = .218 if strip else .77
            x = (f-.5)*width*(.79+.19*sin(3.7*t+i))
            y = t-.5+(rng.uniform(-.11,.07) if j in (0,12) else 0)
            z = .19*cos((5+i)*t+.43*i)+.094*sin(3*x+t*4+i)
            x += .175*sin((3+i)*t)
            row.append(g.vert((x,y,z)))
        if j:
            for k in range(8):
                g.face([prev[k],prev[k+1],row[k+1],row[k]],
                       [(a/8,b/12) for a,b in ((k,j-1),(k+1,j-1),(k+1,j),(k,j))],key)
        prev = row


def lump(g,key,i,rng):
    def rough(x,y,z):
        return (x*rng.uniform(.76,1.16),y*rng.uniform(.75,1.19),z*rng.uniform(.73,1.14))
    g.oval(key,O,(.46,.35+.029*i,.34),10,7,shape=rough)
    for j in range(4):
        t = rng.random()*tau
        w = rng.uniform(.084,.162)
        g.oval(key,(.31*cos(t),.32*sin(t),.17),(w,w*.87,w),8,5,shape=rough)


def shard(g,i,rng):
    pts = [(-.32,-.46),(.31,-.32),(.37,.05),(-.06,.52),(-.24,.18)]
    rim,inside = [],[]
    for x,y in pts:
        x += rng.uniform(-.095,.095)
        rim.append(g.vert((x,y,-.06+.12*x*y)))
        inside.append(g.vert((.82*x,.82*y,.033)))
    apex = g.vert((.03,-.06,.183))
    for j in range(5):
        k = (j+1)%5
        g.face([rim[j],rim[k],inside[k],inside[j]],[(0,0),(1,0),(1,1),(0,1)],
               "ivory" if j%2 else "mirror",False)
        g.face([inside[j],inside[k],apex],[(0,0),(1,0),(.5,1)],
               "ice" if (j+i)%3 else "mirror",False)


def sweet_heart(g,i):
    row = []
    for j in range(40):
        t = -tau*j/40
        row.append(g.vert((.48*sin(t)**3,.03*(13*cos(t)-5*cos(2*t)-2*cos(3*t)-cos(4*t)),0)))
    tip = g.vert((0,-.05,.251))
    for j in range(40):
        ids = [row[j],row[(j+1)%40],tip]
        g.face(ids,[(.5+g.points[k][0],.55+g.points[k][1]) for k in ids],"velour" if not i else "pink")
    g.tube("brass",[Vector(p)*.88+Vector((0,0,.043)) for p in g.points[:40]],.018,6,True,Z)


def piece(kind,i,papers):
    g = Geo()
    rng = Random(1711+17*i+sum(map(ord,kind)))
    if kind=="feather":
        feather(g,i)
    elif kind=="wrap":
        scrap(g,papers[i%len(papers)],i,rng)
    elif kind in ("crumb","soot","snow","cannon"):
        key = {"crumb":"cake","soot":"coal","snow":"snowpack","cannon":"ice"}[kind]
        lump(g,key,i,rng)
        if kind=="cannon":
            g.oval("snowpack",(-.08,.12,.25),(.39,.24,.18),10,6)
    elif kind=="fruit":
        key = ("ruby","lime","ember","plum")[i]
        g.box(key,O,(.71,.84,.54),.15)
        g.oval(key,(.04,.18,.17),(.30,.25,.148),10,6)
    elif kind=="drop":
        g.oval("custard",O,(.39-.048*i,.57,.34),20,13,
               shape=lambda x,y,z:(x*(1-.41*y),y,z*(1-.39*y)))
    elif kind=="cracker":
        scrap(g,"cracker",i,rng,i%2==1)
    elif kind=="spring":
        g.tube("steel",[(.244*cos(tau*j/19),j/65-.5,.24*sin(tau*j/19)) for j in range(66)],.068,10)
    elif kind=="star":
        gilded_star(g,O,.54,"brass" if not i else "red")
    elif kind=="confetti":
        scrap(g,("pine","ruby","brass","tin")[i],i,rng,True)
    elif kind=="glass":
        shard(g,i,rng)
    elif kind=="leaf":
        leaf(g,(0,-.54,0),(.06,.54,0),.315,Z,True)
        g.rod("pine",(0,-.62,0),(0,-.446,0),.017,7)
    elif kind=="heart":
        sweet_heart(g,i)
    elif kind=="spark":
        g.oval("ember",O,(.061+.018*i,.59,.071),12,8,
               shape=lambda x,y,z:(x*(1-.53*y),y,z))
    elif kind in ("gold","candy"):
        gilded_star(g,O,.5,"brass" if kind=="gold" else ("pink","ice","lime","ruby")[i],
                    (4,6,4,8)[i],(.22,.34,.32,.29)[i])
    # Keep a useful spread of silhouettes even with particle spin disabled.
    rot = Euler((rng.uniform(-.32,.32),rng.uniform(-.42,.42),(.34,-.69,1.14,-1.13)[i])).to_matrix()
    g.points = [rot@Vector(p) for p in g.points]
    return g


def soften(mask,sigma):
    f = np.fft.fftfreq(CELL)
    filt = np.exp(-.5*(tau*sigma)**2*(f[:,None]**2+f[None,:]**2))
    return np.fft.ifft2(np.fft.fft2(mask)*filt).real


def finish(tile,kind,i):
    alpha = tile[:,:,3].copy()
    if alpha.max()<.5:
        raise RuntimeError("Empty cell "+kind+str(i))
    if kind=="glass":
        # Preserve bright cut edges, allow track colour through the body.
        tile[:,:,3] *= .46+.5*tile[:,:,:3].mean(axis=2)
    elif kind in ("gold","spark","candy"):
        hue = rgb({"spark":"ff7b20","gold":"ffca38",
                   "candy":("ff72c2","55daff","abff5e","ff406c")[i]}[kind])
        core = soften(alpha,1.35)
        flare = soften(alpha,5.9)
        bright = sat(.28*tile[:,:,:3]+hue*.85+.62*core[:,:,None])
        tile[:,:,:3] = hue+(bright-hue)*alpha[:,:,None]
        tile[:,:,3] = sat(alpha+1.25*flare+.45*core)
    # Hard transparent gutter for random atlas sampling on both renderers.
    tile[:4,:,3] = tile[-4:,:,3] = tile[:,:4,3] = tile[:,-4:,3] = 0


def build():
    root = stage()
    papers = paper_sets()
    layout = [(name,i) for name,n in CELLS for i in range(n)]
    assert len(layout)==GRID*GRID
    g = Geo()
    for idx,(name,i) in enumerate(layout):
        part = piece(name,i,papers)
        x,y = idx%GRID,idx//GRID
        fit(part,(x-3.5,3.5-y,0),.717 if idx>=52 else .821)
        merge(g,part)
    atlas = render(g,root,"Debris",CELL*GRID,CELL*GRID,GRID)
    for idx,(name,i) in enumerate(layout):
        x,y = idx%GRID*CELL,idx//GRID*CELL
        finish(atlas[y:y+CELL,x:x+CELL],name,i)
    save(OUT/"fx"/"pop_debris.png",atlas)


if __name__=="__main__":
    build()
