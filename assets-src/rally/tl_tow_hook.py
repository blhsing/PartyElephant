from itkit_items import *

ASSET = "tl_tow_hook"
BUDGET = 2100
MANIFEST = {}
TEXTURES = False
TEX_RES = 512

def build():
    g = Part()
    # Interlocking chain and bow shackle; top inside of first link is the tie point.
    for j in range(2):
        g.ring("iron" if j else "steel",(0,0,-.052-.093*j),(X if not j else Y)*.043,
               Z*.061,.014,18,7)
    g.tube("steel",[(-.059,0,-.297),(-.061,0,-.248),(-.058,0,-.217),(-.041,0,-.19),
                    (0,0,-.178),(.041,0,-.19),(.058,0,-.217),(.061,0,-.248),(.059,0,-.297)],.019,9,Y)
    g.turn("chrome",[(.029,-.085),(.029,.078),(.042,.081),(.042,.104)],10,(0,0,-.287),X,Z)
    g.turn("iron",[(.038,-.111),(.038,-.082)],6,(0,0,-.287),X,Z,smooth=False)
    g.ring("steel",(0,0,-.301),Y*.046,Z*.055,.025,16,8)
    g.turn("iron",[(.052,-.391),(.057,-.379),(.057,-.356),(.044,-.346)],14)
    path = [(0,0,-.369),(-.004,0,-.405),(-.043,0,-.436),(-.088,0,-.469),
            (-.102,0,-.514),(-.088,0,-.553),(-.055,0,-.584),(-.008,0,-.596),
            (.046,0,-.585),(.088,0,-.551),(.106,0,-.498),(.099,0,-.447),(.082,0,-.422)]
    # Refine the forged taper while preserving the eye seat and hook tip.
    stations = [V((*p,r)) for p,r in zip(path,
                (.04,.045,.051,.055,.054,.051,.044,.041,.038,.034,.029,.019,.006))]
    for _ in range(2):
        stations = [stations[0]]+[a.lerp(b,t) for a,b in zip(stations,stations[1:])
                                  for t in (.25,.75)]+[stations[-1]]
    g.tube("steel",[p.xyz for p in stations],[(p.w*.84,p.w) for p in stations],16,Y)
    g.tube("brass",[(0,0,-.406),(.023,0,-.421),(.091,0,-.467)],(.021,.007),6,Y)
    g.turn("chrome",[(.018,-.043),(.018,.043)],10,(0,0,-.411),Y)
    return finish(ASSET,g)
