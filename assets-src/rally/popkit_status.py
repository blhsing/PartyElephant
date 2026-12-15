"""Jingle Pop status props. Additional Blender bakes use the Group A photo library."""
from math import cos, sin, tau
from mathutils import Vector
import numpy as np
from popkit_items import EXTRA_BAKES, TEX, photo, png, rgb, sat, star, frame, Z


def grid():
    y,x = (np.indices((512,512), dtype=np.float32)+.5)/512
    return x,y


def relief_map(normal, height, amount):
    dy, dx = np.gradient(height)
    n = (normal*2-1)*amount
    n[:,:,0] -= dx
    n[:,:,1] -= dy
    n[:,:,2] = 1
    return .5+.5*n/np.linalg.norm(n,axis=2,keepdims=True)


def swatch(name):
    # Surface hue, roughness, metalness and fine bump. Keep grain, micro-normal,
    # occlusion and roughness variation from the original photograph.
    src, code, rough, metal, amount = {
        "mirror": ("metal","d4eafb",.116,.98,.08),
        "forged": ("stone","434656",.34,.82,.53),
        "holly": ("felt","176043",.29,.0,.24),
        "sage": ("felt","699645",.41,.0,.28),
        "velour": ("velvet","c80930",.58,.0,.48),
        "rope": ("fabric","c78e50",.65,.0,.62),
        "rink": ("ice","a8dcf5",.195,.0,.29)
    }[name]
    d,n,o = photo(src,512)
    x,y = grid()
    luma = d.mean(axis=2)
    light = np.clip(1+(luma-luma.mean())*1.65,.4,1.43)
    o[:,:,1] = sat(rough+(o[:,:,1]-o[:,:,1].mean())*.43)
    o[:,:,2] = sat(metal+(o[:,:,2]-o[:,:,2].mean())*.13)
    height = np.zeros_like(x)
    color = np.full_like(d,rgb(code))
    if name in ("holly","sage"):
        # UV along the midrib. Side veins follow the rising points of the leaf.
        r = abs(x-.5)*2
        midrib = np.exp(-r*36)
        arch = y*6-r*1.04+.53*r*r
        veins = np.exp(-abs((arch+.5)%1-.5)*34)*(1-r*.7)
        light *= .79+.22*y+.18*r+.18*veins
        color += (rgb("b4c766")-color)*(.57*midrib+.13*veins)[:,:,None]
        height += 2.1*midrib+.74*veins
        o[:,:,1] += .06*veins
    elif name=="velour":
        light *= .96+.055*np.sin(tau*(x*9+.13*np.sin(tau*y)))
    elif name=="rope":
        # U wraps once around a circular section. V repeats every 24 cm.
        twist = 3*x-2*y
        f = (twist%1)-.5
        strands = np.cos(tau*f)
        fibre = np.sin(tau*(17*x+13*y+.54*strands))
        light *= .85+.18*strands+.047*fibre-.21*np.exp(-(.5-abs(f))*27)
        height += 14*strands+.81*fibre
        o[:,:,0] *= .88+.12*strands
    elif name=="forged":
        flecks = photo("metal",512)[2][:,:,1]
        light *= .98+.46*(flecks-flecks.mean())
    elif name=="mirror":
        # Cool plating and long polishing streaks. Facets carry the reflections.
        light *= .96+.026*np.sin(42*tau*y)+.02*np.sin(tau*(x+y*89))
    elif name=="rink":
        # Traces of steel skates crossing in arcs in the ice.
        rng = np.random.default_rng(77)
        for _ in range(22):
            u,v = rng.uniform(-.7,1.7,2)
            arc = np.hypot(x-u,y-v)-rng.uniform(.42,1.41)
            score = np.exp(-(arc*475)**2)
            light += .13*score
            height -= .58*score
            o[:,:,1] += .16*score
    return color*light[:,:,None], relief_map(n,height,amount), o


for _key in ("mirror","forged","holly","sage","velour","rope","rink"):
    EXTRA_BAKES[_key] = lambda key=_key: swatch(key)


def bake_glass():
    """Seamless equatorial etched band in sphere UVs, red = opacity of the cut."""
    x,y = grid()
    a = (x*12)%1-.5
    b = (y-.5)*6
    lozenge = abs(a)+abs(b)
    flake = star(a,b,6,.38)
    frost = sat((.266-flake)*48)
    frost *= .52+.48*sat((flake-.095)*49)
    frost += sat((.021-abs(lozenge-.395))*62)
    frost += sat((.014-abs(abs(b)-.527))*78)
    frost += sat((.035-np.hypot(abs(a)-.5,b))*40)
    frost += sat((.030-abs(abs(b)-.68-.04*np.cos(tau*a)))*38)
    dust = photo("snow",512)[0].mean(axis=2)
    etched = sat(frost*(.54+.52*dust))
    (TEX/"pop").mkdir(exist_ok=True)
    png(TEX/"pop"/"pop_etch.png",np.repeat(etched[:,:,None],3,axis=2))


def bake_rink():
    """16 m square. R interior coverage, G hoar frost, B radial edge glint."""
    from popkit_items import maps
    maps("rink")
    x,y = grid()
    x,y = (x-.5)*16,(y-.5)*16
    r,t = np.hypot(x,y),np.arctan2(y,x)
    edge = 7.5+.126*np.sin(5*t)+.107*np.cos(9*t)+.064*np.sin(21*t)+.037*np.cos(38*t)
    dist = edge-r
    snow = photo("snow",512)[0].mean(axis=2)
    grain = snow-snow.mean()
    # Packed crystals, lobed frost edge and branching needles reaching inward.
    u = t*74/tau
    finger = abs((u+.23*np.sin(23*t)+.25*dist)%1-.5)
    length = .48+.26*np.sin(17*t)+.19*np.cos(7*t)
    spine = sat(1-finger*27)
    branches = sat(1-abs((dist*9+finger*2.1)%1-.5)*11)*sat(1-finger*3)
    fringe = (spine+branches)*sat(3*(length-dist))
    frost = sat((.39-dist+grain*.44)*3.8+.83*fringe)
    rim = np.exp(-((dist-.073)*19)**2)
    png(TEX/"pop"/"pop_rink_mask.png",np.stack([sat(dist*23+.5),frost,rim],axis=2))


def leaf(g, start, end, width, up=Z, holly=True):
    """Folded pointed blades with a shared midrib and an actual serrated outline."""
    a = Vector(start)
    v = Vector(end)-a
    side = v.cross(Vector(up)).normalized()
    normal = side.cross(v).normalized()
    profile = ([0,.42,.94,.6,1,.63,.83,.41,0] if holly
               else [0,.31,.61,.88,1,.92,.65,0])
    rows = []
    for k, f in enumerate(profile):
        t = k/(len(profile)-1)
        p = a+v*t+normal*(width*.33*sin(tau*t*.72))
        row = []
        for s in ((-1,0,1) if f else (0,)):
            bend = .28*abs(s)*f+.09*s*sin(8*t)
            row.append(g.vert(p+width*(side*(s*f)+normal*bend)))
        rows.append(row)
    for k,(prev,row) in enumerate(zip(rows,rows[1:])):
        for j in range(2):
            ids,uv = [],[]
            for r,c in ((k,j),(k,j+1),(k+1,j+1),(k+1,j)):
                i = rows[r][c if len(rows[r])>1 else 0]
                if i in ids:
                    continue
                ids.append(i)
                uv.append((c*.5 if len(rows[r])>1 else .5,r/(len(rows)-1)))
            g.face(ids,uv,"holly" if holly else "sage")


def bow(g, at, scale=1.):
    """Velvet loops pinched under a brass-edged knot, with two forked tails."""
    p = Vector(at)
    for s in (-1,1):
        path = []
        for k in range(17):
            t = tau*k/16
            r = .025+.064*(1-cos(t))
            path.append((s*r,-.013-.034*sin(t),.37*r+.019*sin(t)))
        for loop in (True,False):
            count = 17 if loop else 6
            for k in range(count):
                t = k/(count-1)
                if loop:
                    half = .017+.012*(1-cos(tau*t))
                    mid = Vector(path[k])
                    width = Vector((-.21*s,0,1))*half
                    tangent = Vector(path[(k+1)%16])-Vector(path[(k-1)%16])
                else:
                    mid = Vector((s*(.016+.078*t),-.018-.024*sin(t*4),-.143*t))
                    width = Vector((s*.027,0,0))
                    tangent = Vector((s*.078,-.096*cos(t*4),-.143))
                normal = tangent.cross(width).normalized()
                row = []
                for j,facing in ((-1,1),(0,1),(1,1),(1,-1),(0,-1),(-1,-1)):
                    lift = .031 if not loop and j==0 and k==count-1 else 0
                    q = mid+j*width+Vector((0,-.006*(1-j*j),lift))+normal*(facing*.002)
                    row.append(g.vert(p+q*scale))
                if k:
                    for i in range(6):
                        j = (i+1)%6
                        u = (0,.5,1,1,.5,0)
                        a,b = (0,1) if i in (2,5) else (u[i],u[j])
                        last = (k-1)/(count-1)
                        g.face([prev[i],row[i],row[j],prev[j]],
                               [(a,last),(a,t),(b,t),(b,last)],
                               "brass" if i in (2,5) else "velour",i not in (2,5))
                prev = row
    g.oval("velour",p+Vector((0,-.03,0))*scale,Vector((.038,.035,.045))*scale,12,6)
    g.oval("brass",p+Vector((0,-.059,0))*scale,Vector((.016,.01,.016))*scale,9,5)
