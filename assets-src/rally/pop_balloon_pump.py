"""Pocket-size brass bicycle pump. Foot at ground zero. Piston stroke +0.14 m."""
from math import sin, cos, tau
from popkit_items import Geo, empty, X, Y, Z, O

ASSET = "pop_balloon_pump"
BUDGET = 2400
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.box("navy",(.014,0,.015),(.244,.104,.03),.008)
    g.turn("brass",O,[(.025,.072),(.044,.079),(.061,.06),(.344,.06),
                      (.349,.068),(.376,.068),(.391,.054)],Z,20)
    g.rod("red",(0,0,.119),(0,0,.299),.061,20)
    for h in (.11,.308):
        g.hoop("brass",(0,0,h),Z,.062,.005,18)
    # Enamel pressure gauge with dial ticks and needle.
    g.rod("brass",(0,-.041,.215),(0,-.084,.215),.066,20,.005)
    g.rod("ivory",(0,-.083,.215),(0,-.086,.215),.053,20)
    for i in range(9):
        t = (i-4)*tau/12
        d = (sin(t),0,cos(t))
        g.rod("navy",(.037*d[0],-.088,.215+.037*d[2]),
              (.048*d[0],-.088,.215+.048*d[2]),.0023,5)
    g.rod("red",(0,-.092,.215),(.026,-.092,.243),.004,6)
    g.tube("coal",[(.047,0,.056),(.124,0,.052),(.167,0,.073),(.186,0,.121),
                   (.176,0,.213),(.146,0,.277),(.137,0,.347),(.162,0,.385)],.012,8)
    g.rod("brass",(.15,0,.37),(.186,0,.42),.02,10,.005)
    g.finish(root,"Barrel")
    p = Geo()
    p.rod("steel",(0,0,.235),(0,0,.481),.019,12)
    p.rod("brass",(-.106,0,.479),(.106,0,.479),.021,12)
    for s in (-1,1):
        p.rod("navy",(.028*s,0,.479),(.148*s,0,.479),.033,14,.006)
        p.rod("brass",(.142*s,0,.479),(.156*s,0,.479),.034,12,.005)
    p.finish(root,"Piston",(0,0,.479))
    return root
