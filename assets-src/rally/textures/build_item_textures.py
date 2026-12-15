"""Blender + bundled NumPy. Called on demand from itkit_items.
For a complete rebake run this file with blender -b -P from the checkout.
Sources are the unmodified ambientCG JPG sets under .local/tex* (CC0).
"""
from pathlib import Path
from os import getpid
from functools import lru_cache
import bpy
import numpy as np

OUT = Path(__file__).resolve().parent / "real"
# id, roughness, metallic, normal gain, contrast
SURFACES = {
    "metal": ("Metal032", .27, .93, 1.05, 1.17),
    "enamel": ("Metal032", .22, .04, .18, .28),
    "stone": ("Rock030", .19, .02, .095, 1.15),
    "ground": ("Rock030", .56, .01, .45, .89),
    "snow": ("Snow006", .55, 0., 1.85, 2.7),
    "ice": ("Ice002", .21, .04, .72, .80),
    "sugar": ("Ice002", .22, .02, .21, .12),
    "cake": ("Rock030", .53, 0., 1.12, 1.24),
    "cloth": ("Fabric030", .64, 0., .85, .64),
    "satin": ("Fabric030", .31, .13, .50, .43),
    "feather": ("Fabric030", .57, 0., .38, .29),
    "leaf": ("Ice002", .43, .01, .43, .103),
    "coal": ("Rock030", .47, .17, 1.23, 1.45),
}
# Display-space pigments. Variants of a finish share the normal and ORM pair.
COLORS = {
    "metal": dict(gilt="efb443", brass="bf7729", chrome="d2dbe0", steel="86939b", iron="404451"),
    "enamel": dict(lacquer="ce1226", teal="096568", navy="102d47", ivory="f7ebce",
                   ink="15111a", rose="f04a70", shell="ffbd88", berry="bf0821", eye="faaa17"),
    "stone": dict(granite="53565a"), "ground": dict(strike="949593"),
    "snow": dict(packed="c3d4e2", rime="edf6fb", mallows="f1e2c9"),
    "ice": dict(glaze="aadbef", glacier="68c9ec"),
    "sugar": dict(peppermint="fff8e6", custard="f5cf85", cream="fff2d8", pearl="ecebd7",
                  cocoa="532010", raisin="301118", peel="f89319", ruby="c81239"),
    "cake": dict(pudding="572510", dust="883c1b"),
    "cloth": dict(velvet="b60b22", paper="ebca87", pine="005544"),
    "satin": dict(silk="d00829"),
    "leaf": dict(holly="0b5026", sage="658d42", vein="98b958"),
    "coal": dict(coal="25252c"),
    "feather": dict(robin="664330", owl="e1e0dc", barred="d8d5ca", quill="503a2e",
                    down="eae5d8", covert="806044", soot="493d40", mantle="c7c6bf"),
}
FINISH = {k: f for f,palette in COLORS.items() for k in palette}


@lru_cache(None)
def files(asset):
    for base in OUT.parents:
        local = base / ".local"
        if local.is_dir():
            paths = sorted(p for folder in local.glob("tex*") if folder.is_dir()
                           for p in folder.rglob(asset+"_*") if p.suffix.lower() in (".jpg",".png",".jpeg"))
            if paths:
                return paths
    raise FileNotFoundError(f"Missing ambientCG {asset} under .local/tex*")


def scan(asset,channel,res):
    src = next((p for p in files(asset) if p.stem.lower().endswith("_"+channel.lower())),None)
    if not src:
        raise FileNotFoundError(f"No {channel} for {asset}")
    image = bpy.data.images.load(str(src),check_existing=False)
    try:
        image.colorspace_settings.name = "Non-Color"
        image.scale(res,res)
        rgba = np.empty(res*res*4,np.float32)
        image.pixels.foreach_get(rgba)
        return rgba.reshape(res,res,4)[:,:,:3].copy()
    finally:
        bpy.data.images.remove(image)


def save(path,rgb):
    h,w,_ = rgb.shape
    im = bpy.data.images.new(path.stem,w,h,alpha=False)
    try:
        im.colorspace_settings.name = "Non-Color"
        rgba = np.ones((h,w,4),np.float32)
        rgba[:,:,:3] = np.clip(rgb,0,1)
        im.pixels.foreach_set(rgba.ravel())
        im.update()
        # Parallel asset builds can request the same finish. Publish only a full JPEG.
        temp = path.with_name(f".{path.stem}-{getpid()}.jpg")
        im.filepath_raw = str(temp)
        im.file_format = "JPEG"
        im.save()
        temp.replace(path)
    finally:
        bpy.data.images.remove(im)


def tint(code):
    return np.array(list(bytes.fromhex(code)),dtype=np.float32)/255.


def plumage(rgb,key,u,v):
    """Broken contour feathers over the scan. u wraps the body, v runs tailward."""
    tau = np.pi*2
    rng = np.random.default_rng(39021)
    # Correlated wisps bend and break up pigment boundaries.
    drift = .004*np.sin(tau*(u*15+v*1.7))+.002*np.sin(tau*(u*33-v*2))
    fine = .003*np.sin(tau*(u*95+v*6))+.003*rng.standard_normal(u.shape)
    fuzz = drift+fine
    if key in ("robin","owl","mantle"):
        side = np.cos((u-.25)*tau)
        if key=="robin":
            cheek = side+fuzz*5+.055*np.cos(16*v)
            grey = np.clip((cheek+.21)*4,0,1)[:,:,None]
            pale = np.clip((cheek-.19)*6,0,1)[:,:,None]
            rgb[:] = (rgb*(1-grey)+tint("88776b")*grey)*(1-pale)+tint("e8dbbd")*pale
            edge = .61-.245*(1-side)-v+.022*np.sin(14*u)+fuzz*2.8
            bib = np.clip(edge*28+.5,0,1)*np.clip((cheek+.68-.94*v)*8,0,1)
            pigment = tint("c53c0d")+(1-v[:,:,None])*tint("1a2006")
            rgb[:] = rgb*(1-bib[:,:,None])+pigment*bib[:,:,None]
        else:
            rgb *= (1-.109*(1-side)*np.sin(v*np.pi)**2)[:,:,None]
        # The longer feathers toward the rump overlap in uneven rows.
        step = v*(12 if key=="mantle" else 15)+drift*13+fine*4
        shade = np.zeros_like(u)
        for layer in (0,1):
            row = np.floor(step)-layer
            freq = 14 if key=="mantle" else 21
            col = u*freq+.42*row+.074*np.sin(11*row)+.028*np.sin(37*v)
            ix = np.floor(col)
            seed = (np.sin((ix%freq)*78.21+row*13.63)*351.61)%1
            lateral = (col-ix-.5)*2
            tip = step-row+.45*lateral**2+.28*seed
            shaft = np.abs(lateral)
            soft = np.clip((1-shaft)*5,0,1)
            shade += soft*(.105*np.exp(-32*(tip-1.21)**2)+.07*seed*np.exp(-6*(tip-.9)**2))
            if key!="robin":
                bar = np.clip((.185-np.abs(tip-1.02))*14,0,1)*soft
                mask = (seed>.42)&(v>.30)&(side<.39)
                if key=="mantle":
                    mask = (seed>.65)&(v>.21)
                shade += mask*bar*(.28+.4*seed)
        barb = np.sin(tau*(u*173+v*8+drift*110))
        rgb *= np.clip(1-shade+.047*barb+.018*rng.standard_normal(u.shape),.16,1.12)[:,:,None]
    else:
        # Offset rachis and tapered vanes. Age the tips and let bars fade at the edges.
        x = np.cos(u*tau)+.05*np.sin(v*3)
        vane = np.abs(x)
        rgb *= (1-.15*(1-v)+.11*vane**4)[:,:,None]
        if key=="barred":
            line = (v*3.59+.14*x+.12*x*x+fuzz*2.9)%1
            strength = np.clip((.127-np.abs(line-.36))*24,0,1)*np.clip((1.065-vane)*4,0,1)
            rgb *= (1-.69*strength)[:,:,None]
        if key in ("barred","quill","covert"):
            shaft = np.clip((.04-.022*v-vane)*45,0,1)[:,:,None]
            rgb[:] = rgb*(1-shaft)+tint("a49175")*shaft
        rgb *= (1+.079*np.sin(tau*(v*102-14*vane+3*x*v+fine*11)))[:,:,None]


def paint(key,res):
    u,v = np.meshgrid(*([(np.arange(res,dtype=np.float32)+.5)/res]*2))
    rgb = np.broadcast_to(tint(COLORS[FINISH[key]][key]),(res,res,3)).copy()
    if key == "peppermint":
        stripe = (2*u - 3*v) % 1
        rgb[stripe < .392] = tint("cd0921")
        rgb[(stripe > .48)&(stripe < .528)] = tint("e32028")
        rgb[(stripe > .79)&(stripe < .843)] = tint("07764d")
    if key in ("glaze","glacier","pearl"):
        # Cool shadow and a milky rim where the scan catches the light.
        edge = np.abs(v*2-1)**3
        rgb *= (.89+.22*edge+.08*v)[:,:,None]
    if key == "eye":
        # A striated amber iris around a separate domed pupil.
        rgb *= (.89+.10*np.cos(u*110*np.pi)+.09*np.sin(u*158*np.pi+v*4))[:,:,None]
    if FINISH[key] == "feather":
        plumage(rgb,key,u,v)
    if key in ("holly","sage"):
        x = np.abs(np.cos(2*np.pi*u))
        vein = np.exp(-420*((v*8-.65*x)%1-.5)**2)
        rgb *= (.81+.19*x+.12*vein+.04*np.sin(v*11))[:,:,None]
    return rgb


@lru_cache(3)
def base(asset,res):
    data = scan(asset,"Color",res)
    lum = data.mean(axis=2,keepdims=True)
    return (lum/np.maximum(lum.mean(),.03)-1)


def bake(key,force=False):
    OUT.mkdir(parents=True,exist_ok=True)
    finish = FINISH[key]
    asset,rough,metal,gain,contrast = SURFACES[finish]
    res = 512 if finish in ("feather","ice","stone","snow","cake","ground","sugar") else 256
    d,n,orm = [OUT/("item_"+suffix+".jpg") for suffix in (key+"_d",finish+"_n",finish+"_orm")]
    revision = Path(__file__).stat().st_mtime_ns
    def stale(path):
        return force or not path.exists() or path.stat().st_mtime_ns < revision
    if stale(d):
        detail = base(asset,res)
        if key=="packed":
            grain = np.tile(detail[::3,::3],(3,3,1))[:res,:res]
            detail = .72*detail+.69*grain
        if key in ("peppermint","ruby"):
            detail = .8*detail
        if finish in ("stone","ground"):
            # Separate the larger cloudy veins from the close mineral speckle.
            fine = np.tile(detail[::4,::4],(4,4,1))
            detail = .63*detail+.79*fine
        save(d,paint(key,res)*np.clip(1+contrast*detail,.32,1.9))
    if stale(n):
        normal = scan(asset,"NormalGL",res)*2-1
        normal[:,:,:2] *= gain
        if finish in ("metal","snow"):
            # High-frequency hammered highlights from the granular scan.
            grain = scan("Snow006","NormalGL",res)[:,:,:2]*2-1
            grain = np.tile(grain[::4,::4],(4,4,1))
            normal[:,:,:2] += grain*(.33 if finish=="metal" else 1.18)
        normal /= np.maximum(np.linalg.norm(normal,axis=2,keepdims=True),.001)
        save(n,.5*normal+.5)
    if stale(orm):
        packed = scan(asset,"Roughness",res)
        packed[:,:,1] = np.clip(rough+.68*(packed[:,:,1]-packed[:,:,1].mean()),.09,.94)
        detail = base(asset,res)[:,:,0]
        if finish == "snow":
            # Isolated ice crystals interrupt the much softer packed surface.
            facets = (detail>np.percentile(detail,92)) & (packed[:,:,1]<rough)
            packed[:,:,1][facets] *= .32
        packed[:,:,0] = np.clip(1+.24*detail,.62,1)
        packed[:,:,2] = metal
        save(orm,packed)
    return d,n,orm


if __name__ == "__main__":
    for name in FINISH:
        bake(name,True)
