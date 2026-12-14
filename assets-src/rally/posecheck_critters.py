"""Pivot check for the critters (review helper, not a game asset): appends the built _build/critter_*.blend files side by side and rotates
every animated part the way the game will (legs swing, head turns, arms raise, sails turn), so the renders prove the pivots.

    powershell -File assets-src\\rally\\build.ps1 -Previews .local\\critters -Views hero,side posecheck_critters.py
    (set CRITTERS=critter_reindeer,critter_snowman to choose; the exported posecheck_critters.glb in _build is junk: delete it)
"""
import os, math
import bpy

ASSET = "posecheck_critters"
BUDGET = 10 ** 7
TEXTURES = False
HERE = os.path.dirname(os.path.abspath(__file__))

R = math.radians
POSE = {  # part name -> (rx, ry, rz) in degrees about the part's own origin (Blender axes; front = -Y)
    "Leg_FL": (25, 0, 0), "Leg_FR": (-25, 0, 0), "Leg_RL": (-25, 0, 0), "Leg_RR": (25, 0, 0),
    "Leg_L": (30, 0, 0), "Leg_R": (-30, 0, 0),
    "Head": (-15, 0, 30), "Tail": (35, 0, 0),
    "Arm_L": (-70, -30, 0), "Arm_R": (-20, 60, 0),
    "Flipper_L": (0, -45, 0), "Flipper_R": (0, 45, 0),
    "Sails": (0, 22, 0),
}


def build():
    names = [n for n in os.environ.get("CRITTERS", "").split(",") if n] or sorted(
        f[:-6] for f in os.listdir(os.path.join(HERE, "_build")) if f.startswith("critter_") and f.endswith(".blend") and not f.endswith("_lod.blend"))
    root = bpy.data.objects.new(ASSET, None)
    bpy.context.scene.collection.objects.link(root)
    x = 0.0
    prev_half = 0.0
    for n in names:
        path = os.path.join(HERE, "_build", n + ".blend")
        with bpy.data.libraries.load(path) as (src, dst):
            dst.objects = list(src.objects)
        objs = [o for o in dst.objects if o is not None]
        for o in objs:
            bpy.context.scene.collection.objects.link(o)
        r = next(o for o in objs if o.name.startswith(n) and o.type == 'EMPTY' and o.parent is None)
        half = max((max(abs(c[0]) for c in o.bound_box) + abs(o.location.x) for o in objs if o.type == 'MESH'), default=1.0)
        x += prev_half + half + .6
        prev_half = half
        r.parent = root
        r.location = (x, 0, 0)
        for o in objs:
            base = o.name.split(".")[0]
            if o.parent is r and base in POSE:
                o.rotation_euler = tuple(R(a) for a in POSE[base])
