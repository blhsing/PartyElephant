"""Jingle Rally, bauble skin and seamless frozen-kart material.
blender -b --factory-startup --python assets-src/fx/fx_shells.py -- OUT [bauble_glass frost_glaze]
Keep fx_particles.py beside this file. A frost selection always builds the pair.
"""
import random
import sys
import time
from math import sin, cos, pi, tau
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
import fx_particles as fx  # Shared PNG writer for RGB normals/reviews and RGBA skins.

PAD = 24


def sheet(out, maps):
    height = sum(len(im)+80 for im in maps)
    page = np.empty((height,3072,3),'u1')
    for b,bg in enumerate(fx.BACKGROUNDS):
        x = b*1024
        page[:,x:x+1024] = bg
        y = 0
        for im in maps:
            for size in (1024,64):
                thumb = fx.preview(im,bg,size)
                dx = x+(1024-size)//2
                dy = y if size==1024 else y+(80-len(thumb))//2
                page[dy:dy+len(thumb),dx:dx+size] = thumb
                y += len(thumb) if size==1024 else 80
    fx.png(out/"review_shells.png", page)


def wrap(image, axis):
    # The same geometry appears on both sides of a padded exposure. Blend
    # neighbouring samples in premultiplied linear light to match the lighting
    # and remove sampling noise at the join. Keep one full period of texels.
    src = np.swapaxes(image,0,axis)
    result = src[PAD:-PAD].copy()
    t = np.linspace(0,1,2*PAD,dtype='f')[:,None,None]
    f = t*t*(3-2*t)
    seam = src[-2*PAD:]*(1-f)+src[:2*PAD]*f
    result[-PAD:],result[:PAD] = seam[:PAD],seam[PAD:]
    return np.swapaxes(result,0,axis)


def tile_render():
    return wrap(wrap(fx.render(),0),1)


def exposed(film):
    a = fx.clip(film[...,3])
    light = film[...,:3].mean(axis=2)/np.maximum(.015,a)
    return a,1-np.exp(-1.64*np.maximum(light,0))


def repeat(mesh, mat, width, height=None):
    # Clone only the branch clusters touching a boundary. Local coordinates
    # also repeat the boxed ice photo and the crystal-face microstructure.
    base = mesh.finish(mat)
    xy = np.array(mesh.v)[:,:2]
    shifts = []
    for axis,period in enumerate((width,height)):
        offsets = [0]
        if period:
            margin = period/2+PAD/512
            if xy[:,axis].min() < margin-period:
                offsets.append(period)
            if xy[:,axis].max() > period-margin:
                offsets.append(-period)
        shifts.append(offsets)
    for dx in shifts[0]:
        for dy in shifts[1]:
            if dx or dy:
                ob = fx.obj("Continuation",base.data)
                ob.location = (dx,dy,0)


def normal_material():
    # Object plane lies in XY with its top at +Y. Encode the real prism
    # normals in OpenGL tangent space. Export as data, bypassing the display.
    mat = bpy.data.materials.new("Tangent normals")
    mat.use_nodes = True
    tree = mat.node_tree
    tree.nodes.clear()
    n = tree.nodes.new("ShaderNodeNewGeometry").outputs["Normal"]
    for op in ("SCALE","ADD"):
        v = tree.nodes.new("ShaderNodeVectorMath")
        v.operation = op
        fx.socket(tree,v.inputs[0],n)
        if op=="SCALE":
            v.inputs['Scale'].default_value = .5
        else:
            v.inputs[1].default_value = (.5,.5,.5)
        n = v.outputs[0]
    emission = tree.nodes.new("ShaderNodeEmission")
    fx.socket(tree,emission.inputs[0],n)
    fx.socket(tree,tree.nodes.new("ShaderNodeOutputMaterial").inputs[0],emission.outputs[0])
    return mat


def needle(m, rng, x, y, z, angle, length, radius, bend, level):
    # Long tapering leaders carry alternating sprays of successively finer
    # prisms. Occasional interrupted faces and loose rime break the silhouette.
    count = (1, 6, 35)[level]
    ds = length/count
    slope = rng.uniform(-.08,.11)
    for i in range(count):
        u = i/count
        a = angle+bend*(u-.5)+rng.uniform(-.036,.036)
        end = (x+ds*cos(a),y+ds*sin(a),z+ds*slope)
        w = radius*(1-.88*u)
        tip = radius*(1-.88*(i+1)/count)
        m.stem((x,y,z),end,w,tip,rng.uniform(.41,.92))
        if level and i>0:
            for sign in (-1,1):
                if rng.random() < (.08 if level==2 else .27):
                    continue
                # Long, swept-back plates grow mostly on the windward
                # side. Keep each fan on a nearly common crystal lattice.
                reach = (.391 if sign==1 else .224) if level==2 else .31
                r = rng.uniform(.72,1.13)*length*reach*(1-u)**.61
                direction = a+sign*(.88-.29*u+rng.uniform(-.065,.065))
                offset = ds*rng.random()
                needle(m,rng,x+offset*cos(a),y+offset*sin(a),z+.0005,
                       direction,r,w*rng.uniform(.39,.73),bend*.28,level-1)
        if not level and rng.random()<.43:
            m.bead((x+rng.gauss(0,.004),y+rng.gauss(0,.004),z),rng.uniform(.0007,.0033))
        x,y,z = end


FRONTS = ((-.91,-.52,.44,.93,7),(-.31,.90,-.32,-.67,6),
          (.24,-.96,.86,.66,5),(-.83,.16,1.04,-.82,4),
          (.53,.13,.34,-.48,4))


def frost_paths(rng,ice):
    # Several contiguous fronts run diagonally across the UV square. Place
    # the secondary fans directly along a leader instead of independent
    # floating tufts. Rewrap each nucleus before making boundary copies.
    for x,y,angle,turn,count in FRONTS:
        for j in range(count):
            direction = angle+turn*(j/count-.5)
            length = rng.uniform(.263,.417)
            x,y = (x+1)%2-1,(y+1)%2-1
            m = fx.Mesh()
            needle(m,rng,x,y,.013,direction,length,.0056+length*.007,turn*.58,2)
            for sign in (-1,1):
                theta = direction+sign*rng.uniform(.59,1.25)
                size = length*rng.uniform(.39,.87)
                needle(m,rng,x,y,.009,theta,size,.0047,turn*.45,2)
            repeat(m,ice,2,2)
            x += length*.68*cos(direction)
            y += length*.68*sin(direction)


def rime_patches(ice):
    # Small crystal fronts just beyond the major ferns break up the
    # perimeter. Keep the same geometry in the normal and colour passes.
    rng = random.Random(92710)
    for x,y,angle,turn,count in FRONTS:
        m = fx.Mesh()
        for j in range(count*16):
            t = rng.random()
            a = angle+turn*(t*.5-.5)
            offset = rng.gauss(.046,.102)
            px = x+.212*count*t*cos(a)-offset*sin(a)
            py = y+.212*count*t*sin(a)+offset*cos(a)
            size = rng.uniform(.021,.083)
            orientation = a+rng.uniform(-.49,.64)
            for k in range(5):
                needle(m,rng,px,py,.002,orientation+k*1.047,
                       size*rng.uniform(.3,1),rng.uniform(.0017,.0038),.1,1)
            for k in range(16):
                p = (px+rng.gauss(0,size*.63),py+rng.gauss(0,size*.63),.003)
                m.bead(p,rng.uniform(.001,.0057),rng.uniform(.38,1.))
        repeat(m,ice,2,2)


def frost():
    size = 1024+2*PAD
    scene = fx.reset(size,size,size/512,15)
    fx.light((-4,3,3),490,3,1.6)
    fx.light((4,1,2),315,.84,4)
    rng = random.Random(934855)
    ice = fx.material("Hoarfrost",.97,.125,.28,.16,147,"ice",.085)
    frost_paths(rng,ice)
    rime_patches(ice)
    for j in range(45):
        # Several scales, a prevailing wind and small nuclei in the gaps.
        x,y = rng.uniform(-1,1),rng.uniform(-1,1)
        length = rng.uniform(.24,.44) if j<11 else rng.uniform(.091,.196)
        a = rng.gauss(.81,.56)
        bend = rng.uniform(-.73,.73)
        m = fx.Mesh()
        for k in range(rng.randint(1,2)):
            l = length*(1 if k==0 else rng.uniform(.32,.87))
            theta = a if k==0 else a+rng.choice((-1,1))*rng.uniform(.78,2.61)
            needle(m,rng,x,y,rng.uniform(0,.007),theta,l,.0029+l*.011,bend,2)
        repeat(m,ice,2,2)
    beauty = tile_render()
    a,brightness = exposed(beauty)
    # Thin condensate fringes at the foot of each spray. Use circular taps
    # so both the frost plate and the relief have the same UV period.
    mist = a.copy()
    for stride in (1,2,4,8):
        for axis in (0,1):
            mist = (2*mist+np.roll(mist,stride,axis)+np.roll(mist,-stride,axis))*.25
    # Build a broader veil of frozen condensate around nearby branches.
    # Circular filtering preserves the zero-coverage windows in the paint.
    bloom = mist.copy()
    for stride in (10,16,24):
        for axis in (0,1):
            bloom = (2*bloom+np.roll(bloom,stride,axis)+np.roll(bloom,-stride,axis))*.25
    # Triplanar sampling can combine three differently oriented fringes.
    # Keep the wide film subtle and reserve opacity for the actual ice.
    frost_film = fx.clip((bloom-.082)*2.16)
    fringe = .47*mist+.16*frost_film
    cover = fx.clip(a*(.425+.515*brightness)+fringe*(1-a))
    light = .275+.71*brightness+.089*mist
    light = light*a+(.351+.41*mist)*(1-a)
    col = light[...,None]*np.array([.773,.921,1.],dtype='f')
    glaze = fx.rgba(col,cover)
    scene.view_layers[0].material_override = normal_material()
    scene.cycles.use_denoising = False
    scene.cycles.samples = 12
    film = tile_render()
    # Recover the coverage-weighted vector and fill all clear samples with
    # the neutral surface normal before normalizing the filtered result.
    normal = 2*film[...,:3]-film[...,3:4]
    normal[...,2] += 1-fx.clip(film[...,3])
    normal[...,:2] *= .89
    normal[...,0] += (np.roll(mist,1,1)-np.roll(mist,-1,1))*.63
    normal[...,1] += (np.roll(mist,-1,0)-np.roll(mist,1,0))*.63
    normal /= np.maximum(.0001,np.linalg.norm(normal,axis=2,keepdims=True))
    normal_rgb = np.rint(fx.clip(normal*.5+.5)*255).astype('u1')
    return glaze,normal_rgb


def glass_surface():
    # A blown sheet in lat-long coordinates. Harmonics of the
    # direction vector vary the thickness smoothly through the meridian.
    w = 1024+2*PAD
    fx.reset(w,512,w/256,18)
    fx.light((-1.4,2.1,6),350,1.52,4.5)
    fx.light((1.8,-1.2,5),270,1.1,3.7)
    rng = random.Random(7732)
    x = np.linspace(-w/512-.02,w/512+.02,548)
    y = np.linspace(-1.01,1.01,268)
    u,v = np.meshgrid(x*pi/2,y*pi/2)
    sx,sy,sz = np.cos(v)*np.cos(u),np.cos(v)*np.sin(u),np.sin(v)
    height = np.zeros_like(sx)
    for k in range(19):
        f = 3+k*1.75
        a,b,c = [rng.uniform(-f,f) for _ in range(3)]
        height += .026*np.sin(a*sx+b*sy+c*sz+rng.random()*tau)/f**1.31
    m = fx.Mesh()
    prev = None
    for j,t in enumerate(y):
        row = m.ring([(s,t,float(h)) for s,h in zip(x,height[j])])
        if prev:
            m.bridge(prev,row,False)
        prev = row
    m.finish(fx.material("Blown glass",.97,.015,.154,.008,45,glass=.86),smooth=True,thickness=.024)
    img = wrap(fx.render(),1)
    return img[...,:3].mean(axis=2)


def bauble():
    surface = glass_surface()
    w = 1024+2*PAD
    fx.reset(w,512,w/256,20)
    fx.studio()
    rng = random.Random(5173)
    etch = fx.material("Acid etch",.84,.085,.52,.29,113,"ice")
    foil = fx.material("Silver leaf",1,.84,.196,.13,167)
    glitter = fx.Mesh()
    # Staggered snow-crystal medallions. Correct the horizontal scale by
    # latitude, and leave the poles clear to avoid pinched ornaments.
    for band in (-1,1):
        for j in range(16):
            x = -2+j*.25+(.125 if band<0 else 0)
            y = band*((.35 if j%2==0 else .513)+.024*sin(j*pi/4))
            size = (.16 if j%2==0 else .079)*rng.uniform(.9,1.1)
            angle = rng.uniform(-.46,.46)
            m = fx.Mesh()
            fx.dendrite(m,j%4)
            m.v = [(x+size*(u*cos(angle)-v*sin(angle))/cos(pi*y/2),
                    y+size*(u*sin(angle)+v*cos(angle)),size*z)
                   for u,v,z in m.v]
            repeat(m,etch,4)
            for k in range(29):
                t = rng.uniform(0,tau)
                r = size*rng.uniform(.97,1.21)
                glitter.bead((x+r*cos(t)/cos(pi*y/2),y+r*sin(t),0),rng.uniform(.002,.006))
    # A slightly wandering equatorial trail of real metal flecks between
    # two fine beaded lines. Loose grains taper away from the band.
    for j in range(4800):
        x = rng.uniform(-2,2)
        y = .044*sin(4*pi*x)+.008*cos(8*pi*x)+rng.gauss(0,.024)
        r = .0025+.0085*rng.random()**2
        glitter.bead((x,y,rng.uniform(.001,.013)),r,rng.uniform(.21,1.15))
    for side in (-1,1):
        for j in range(448):
            x = j/112-2
            y = .044*sin(4*pi*x)+.008*cos(8*pi*x)+side*.065
            glitter.bead((x,y,0),.0056 if j%7 else .008)
    repeat(glitter,foil,4)
    mask,shine = exposed(wrap(fx.render(),1))
    # Reserve the rim for the game's Fresnel. Preserve the transmitted
    # silhouette of the driver, even through the etched regions.
    y = (np.arange(512,dtype='f')[:,None]+.5)/512
    poles = np.sin(pi*y)**.7
    wave = fx.clip((surface-np.percentile(surface,5))/max(.001,np.ptp(np.percentile(surface,[5,96]))))
    base = .035+poles*(.023+.084*wave)
    band = np.abs(y-.5)<.131
    # Deeper silver in the recesses of the etching gives the same mark
    # a dark edge over snow and a lit face over asphalt or blue paint.
    alpha = base+(1-base)*mask*np.where(band,.44+.37*shine,.302+.179*shine)
    recess = .25*(np.roll(mask,-1,0)+np.roll(mask,1,0)+np.roll(mask,-1,1)+np.roll(mask,1,1))
    edge = fx.clip((mask-recess)*1.62)
    silver = (.197+.801*shine**1.55)*(1-.68*edge)
    light = (.51+poles*(.36*wave-.091))*(1-mask)+mask*silver
    color = light[...,None]*np.array([.754,.89,1.],dtype='f')
    return fx.rgba(color,alpha)


def main():
    out,names = fx.options(("bauble_glass","frost_glaze"),
        {"bauble":"bauble_glass","glass":"bauble_glass","frost":"frost_glaze","frost_glaze_n":"frost_glaze"})
    fx.photo_path('ice')
    maps = []
    start = time.perf_counter()
    if "bauble_glass" in names:
        im = bauble()
        fx.png(out/"bauble_glass.png",im)
        maps.append(im)
    if "frost_glaze" in names:
        glaze,normal = frost()
        fx.png(out/"frost_glaze.png",glaze)
        fx.png(out/"frost_glaze_n.png",normal)
        maps.extend([glaze,np.dstack((normal,np.full(normal.shape[:2],255,'u1')))])
    sheet(out,maps)
    print(f"Shells: {time.perf_counter()-start:.1f}s",flush=True)


if __name__ == "__main__":
    main()
