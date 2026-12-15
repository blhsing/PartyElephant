"""Pooled eggnog and droplets. Register this after importing popkit_items."""
import numpy as np
from popkit_items import EXTRA_BAKES, photo, rgb, sat


def cream():
    d, n, orm = photo("snow",512)
    y,x = (np.indices((512,512),dtype=np.float32)+.5)/512
    # Low contrast marbling leaves room for the actual gloss lobe. Air is
    # modelled as highlights on the wet edge in the shader, never in albedo.
    grain = d.mean(axis=2)
    milk = np.sin(15*x+3*np.cos(7*y)+2*np.sin(5*x))*np.cos(9*y+3*x)
    light = 1+.068*(grain-grain.mean())+.018*milk
    d = rgb("ffda8d")*light[:,:,None]
    orm[:,:,0] = .96+.04*orm[:,:,0]
    orm[:,:,1] = .117+.062*(orm[:,:,1]-orm[:,:,1].mean())
    orm[:,:,2] *= .015
    power = np.zeros_like(x)
    rng = np.random.default_rng(5212)
    # Broken flakes with different orientations and a few small clusters.
    for i in range(114):
        if i%4 != 1:
            cx,cy = rng.uniform(.02,.98,2)
        px,py = (cx,cy) if i%4 != 1 else (cx+.012,cy-.009)
        a = rng.uniform(0,6.283)
        r = rng.uniform(.9,3.2)
        dx,dy = (x-px)*512,(y-py)*512
        u = (dx*np.cos(a)+dy*np.sin(a))/r
        v = (dy*np.cos(a)-dx*np.sin(a))*rng.uniform(1.12,2.5)/r
        mask = sat((1.04-np.hypot(u,v))*(r+.7)) * rng.uniform(.57,.96)
        d += (rgb(rng.choice(["8a441c","9b4823","ad5d20","6e351e"]))-d)*mask[:,:,None]
        orm[:,:,1] += mask*.12
        power += .28*mask
    dy,dx = np.gradient(power)
    n[:,:,:2] = .5+(n[:,:,:2]-.5)*.042
    n[:,:,0] -= dx
    n[:,:,1] -= dy
    n[:,:,2] = .5+.5*np.sqrt(sat(1-4*((n[:,:,:2]-.5)**2).sum(axis=2)))
    return d,n,orm


EXTRA_BAKES["custard"] = cream
