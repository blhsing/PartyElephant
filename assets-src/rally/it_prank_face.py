"""Torn apertures on the two broad faces of the road pickup."""
from itkit_items import *
from rally_itembox_kit import FACE_PAPER, FACE_BAND, BAND_HALF

ASSET = "it_prank_face"
BUDGET = 1950
MANIFEST = {}
TEXTURES = False
TEX_RES = 512


def build():
    g = Part()
    rng = Random(936)
    half = .427
    seam = BAND_HALF/half
    for s in (-1,1):
        def point(x,z,d):
            over = max(0.,min(1.,(seam+.018-abs(x))/.018))
            depth = FACE_PAPER+(FACE_BAND-FACE_PAPER)*over
            return (-s*x*half,s*(depth+d),.345+z*half)
        def patch(mat,coords,depth):
            g.panel([point(x,z,depth) for x,z in coords],mat,s*Y)
        def rip(limit,low,high):
            # Split across both edges of the satin. Leave room for ragged flaps.
            xs = sorted([.081*i for i in range(-limit,limit+1) if abs(i)!=2]
                        +[k*t for k in (-1,1) for t in (seam,seam+.018)])
            for a,b in zip(xs,xs[1:]):
                patch("ink",[(a,low(a)),(b,low(b)),(b,high(b)),(a,high(a))],.002)
                if b-a<.026:
                    continue
                for sign,f in [(-1,low),(1,high)]:
                    x = a+(b-a)*rng.uniform(.18,.86)
                    z = f(x)+sign*rng.uniform(.028,.084)
                    start,end = point(a,f(a),.002),point(b,f(b),.002)
                    tip = point(x,z,rng.uniform(.012,.032))
                    g.panel([start,end,tip],"paper",s*Y)
                    g.panel([start,tip,point(a,f(a)+sign*.025,.003)],"ivory",s*Y)

        rip(10,lambda x:.056+.129*x*x,lambda x:.306+.158*x*x)
        for k in (-1,1):
            patch("ivory",[(k*x,z) for x,z in [(.191,.191),(.72,.373),(.64,.194),
                  (.506,.122),(.337,.112),(.235,.139)]],.004)
            for mat,x,z,w,h,d in [("eye",.351,.198,.097,.083,.006),
                                  ("ink",.324,.191,.056,.074,.008),
                                  ("rime",.319,.218,.021,.018,.01)]:
                patch(mat,[(k*x+w*cos(t),z+h*sin(t)) for t in circle(12)],d)
            patch("ink",[(k*x,z) for x,z in [(.191,.323),(.512,.563),(.72,.503),
                  (.535,.692),(.39,.635),(.2,.449)]],.005)
        def upper(x):
            return -.225+.361*x*x
        def lower(x):
            return -.642+1.088*x*x
        rip(9,lower,upper)
        # Two large centre incisors sit directly on the ribbon.
        for k in (-1,1):
            for a,b in [(.009,.164),(.196,.319),(.335,.444),(.46,.558),(.574,.652)]:
                mid = (a+b)/2
                patch("ivory",[(k*a,upper(a)-.021),(k*b,upper(b)-.022),
                               (k*(b-.006),lower(b)+.072),(k*mid,lower(mid)+.05),
                               (k*(a+.006),lower(a)+.065)],.005)
    return finish(ASSET,g)
