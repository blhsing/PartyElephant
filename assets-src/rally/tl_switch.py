from itkit_items import *

ASSET = "tl_switch"
BUDGET = 1900
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    for s,mat in [(1,"gilt"),(-1,"teal")]:
        # Sweep a rolled rectangular section. The shoulder jumps out to a broad arrowhead.
        rows = []
        for a,w,h in [(-.44,.064,.018),(-.409,.078,.042)]+[
                (-.4+i*.112,.078,.042) for i in range(1,18)]+[
                (1.522,.078,.042),(1.525,.173,.043),(1.572,.168,.043),
                (1.87,.102,.042),(2.163,.022,.018),(2.196,.006,.005)]:
            p = s*(cos(a)*X+sin(a)*Z)
            b = min(w*.48,.013,h*.48)
            rows.append([p*(.352+x)+Y*y for x,y in
                         [(w,h-b),(w-b,h),(-w+b,h),(-w,h-b),(-w,-h+b),(-w+b,-h),(w-b,-h),(w,-h+b)]])
        g.skin(rows,mat)
        for a in (-.31,-.17,-.03):
            p = s*(cos(a)*X+sin(a)*Z)
            t = s*(-sin(a)*X+cos(a)*Z)
            for k in (-1,1):
                g.panel([p*r+t*d+Y*k*.043 for r,d in [(.29,-.016),(.416,-.016),(.416,.016),(.29,.016)]],
                        "ivory",Y*k)
    return finish(ASSET,g)
