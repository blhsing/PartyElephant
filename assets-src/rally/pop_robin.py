"""European robin in flight. Shoulder pivots are in body space, flap around Y."""
from mathutils import Vector
from popkit_items import Geo, empty, Z

ASSET = "pop_robin"
BUDGET = 4000
TEXTURES = False


def plume(g, paint, root, tip, width, depth):
    v = Vector(tip)-Vector(root)
    g.oval(paint, Vector(root)+v*.5, (depth,width,v.length*.5), 8, 5, v, Z,
           lambda x,y,z: (x+.23*z*z,y*(1-.29*z),z))


def build():
    root = empty(ASSET)
    g = Geo()
    g.oval("mantle",(0,.021,0),(.211,.314,.202),22,13,
           shape=lambda x,y,z:(x*(1-.24*y),y,z*(1-.21*y)))
    g.oval("down",(0,-.021,-.076),(.196,.265,.159),18,10)
    for i in range(-2,3):
        plume(g,"flight" if abs(i)<2 else "mantle",(0,.19,-.014),
              (.071*i,.539-.014*abs(i),.05-.012*abs(i)),.049,.021)
    g.oval("mantle",(0,-.18,.114),(.192,.193,.185),20,12)
    g.oval("bib",(0,-.236,.051),(.179,.163,.187),18,11)
    g.oval("bib",(0,-.205,-.039),(.181,.136,.133),16,9)
    for s in (-1,1):
        d = Vector((s*.77,-.63,.12)).normalized()
        eye = Vector((s*.135,-.314,.155))
        g.oval("flight",eye-d*.013,(.061,.059,.034),12,6,d)
        g.oval("eye",eye,(.042,.042,.036),12,7,d)
        g.oval("ivory",eye+d*.031+Vector((-.009,-.006,.013)),(.009,)*3,7,4)
        plume(g,"mantle",(s*.080,-.311,.202),(s*.182,-.191,.187),.021,.014)
        # Feet tucked against the cream rump.
        g.tube("nut",[(s*.082,.028,-.188),(s*.094,.129,-.192),
                      (s*.091,.192,-.148)], [.013,.012,.005],6)
    g.turn("eye",(0,-.367,.111),[(0,.047),(.037,.038),(.113,0)],(0,-1,-.13),10)
    g.turn("nut",(0,-.36,.084),[(0,.034),(.046,.027),(.097,0)],(0,-1,.015),9)
    g.finish(root,"Body")
    for s, name in ((1,"Wing_L"),(-1,"Wing_R")):
        shoulder = (s*.145,-.072,.061)
        wing = Geo()
        # Overlapping primaries fan backwards, pale-tipped coverts cross the roots.
        for i in range(8):
            f = i/7
            plume(wing,"flight" if i<6 else "mantle",
                  (s*(.24-.073*f),-.086+.16*f,.067),
                  (s*(.727-.348*f**1.6),-.08+.493*f,.148-.117*f),.066-.014*f,.023)
        wing.oval("mantle",(s*.306,-.007,.089),(.039,.152,.24),
                  12,7,(s,.19,.19),Z)
        for i in range(5):
            f = i/4
            plume(wing,"down" if i in (1,2) else "mantle",
                  (s*.21,-.105+.16*f,.114),
                  (s*(.53-.151*f),-.061+.27*f,.126-.026*f),.045,.017)
        wing.finish(root,name,shoulder)
    return root
