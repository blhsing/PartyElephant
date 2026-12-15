"""Forged recovery hook. Centre pivot, rope through eye at Z +0.158 m."""
from popkit_items import Geo, empty, Y, Z, maps
import popkit_status

ASSET = "pop_tow_hook"
BUDGET = 2200
TEXTURES = False


def build():
    root = empty(ASSET)
    g = Geo()
    g.hoop("forged",(0,0,.158),Y,.069,.029,24,9)
    g.hoop("brass",(0,0,.158),Y,.045,.009,22,7)
    g.turn("forged",(0,0,0),[(.013,.049),(.03,.06),(.097,.059),(.121,.04)],Z,16)
    for h in (.043,.082):
        g.hoop("brass",(0,0,h),Z,.059,.006,16)
    g.tube("forged",[(0,0,.028),(-.015,0,-.019),(-.055,0,-.068),
                    (-.075,0,-.119),(-.058,0,-.171),(-.017,0,-.205),
                    (.038,0,-.211),(.089,0,-.19),(.118,0,-.143),(.119,0,-.095),
                    (.104,0,-.055),(.092,0,-.037)],
           [.047,.048,.049,.049,.048,.046,.044,.04,.033,.026,.017,.006],12,right=Y)
    g.rod("brass",(-.003,0,.021),(.104,0,-.061),.012,9)
    g.rod("brass",(-.003,-.053,.014),(-.003,.053,.014),.019,10,.004)
    g.finish(root,"Hook")
    maps("rope")
    return root
