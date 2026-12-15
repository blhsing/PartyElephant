"""Road-fit check for Santa's landmark pieces (review helper, not a game asset): appends the built _build/wk_santa_*.blend files of the
re-laid pieces in the landmark frame and draws the CURRENT road from santa_road_local.json: a grey ribbon at the sim's centreline height and
bright edge lines (yellow left, cyan right). With LINES_UP=1 the edge lines are also drawn 70 m up, so an orthographic top view shows them
over the roofs. The belt is draped the way the game does it (SantaBeltDrape: each vertex moves by the current road minus the first
layout's road at its Y, plus 1.2 cm). YR=a,b limits the road drawn to Blender Y a..b (front / side views of one piece).

    powershell -File assets-src\\rally\\build.ps1 -Previews .local\\santa -Views top,hero fitcheck_santa.py
    (set SANTA=wk_santa_chimney,... to choose; the exported fitcheck_santa.glb in _build is junk: delete it)
"""
import os
import bpy
import rally_common as c
import rally_deco_kit as d
import wkkit_santa as k

ASSET = "fitcheck_santa"
BUDGET = 10 ** 7
TEXTURES = False
HERE = os.path.dirname(os.path.abspath(__file__))
c.define("FitRoad", "6E7480", .8, coat=0)
c.define("FitLeft", "FFD21A", .5, glow=4)
c.define("FitRight", "19E0FF", .5, glow=4)


def art_road(y):
    """The first layout's road with the jump's void bridged (as SantaBeltDrape.ArtRoad)."""
    if 0 < y < 13:
        return k.road(0)+(15-k.road(0))*y/13
    return k.road(y)


def build():
    names = [n for n in os.environ.get("SANTA", "").split(",") if n] or ["wk_santa_sack_tunnel", "wk_santa_belt_ramp", "wk_santa_chimney"]
    root = c.new_root(ASSET)
    for n in names:
        with bpy.data.libraries.load(os.path.join(HERE, "_build", n + ".blend")) as (src, dst):
            dst.objects = list(src.objects)
        for o in dst.objects:
            if o is not None:
                bpy.context.scene.collection.objects.link(o)
                if o.parent is None:
                    o.parent = root
                if n == "wk_santa_belt_ramp" and o.type == 'MESH':
                    for v in o.data.vertices:
                        v.co.z += k.road_now(v.co.y) - art_road(v.co.y) + .012
    a, b = (float(v) for v in os.environ.get("YR", "-85,120").split(","))
    ys = [y/2 for y in range(int(a*2), int(b*2)+1)]
    m = k.Mesh()
    m.stack([[(x, y, k.road_now(y)-.03) for x in k.edges_now(y)] for y in ys], "FitRoad", caps=False)
    up = os.environ.get("LINES_UP") == "1"
    for side, mat in ((0, "FitLeft"), (1, "FitRight")):
        for lift in ((.25, 70.0) if up else (.25,)):
            path = [(k.edges_now(y)[side], y, (k.road_now(y) if lift < 1 else 0)+lift) for y in ys[::2]]
            d.tube(m, path, .3 if lift > 1 else .14, mat, 6)
    m.emit("CurrentRoad", root)
