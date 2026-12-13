"""Far LOD of sky_santa_sleigh (seen from 50 to 200 m): the same part names, 'Trail' and 'fly_loop' animation with light meshes."""
import rally_real_santa as rs

ASSET = "sky_santa_sleigh_lod"
BUDGET = 10000
TEXTURES = False
ANIMATED = True


def build():
    rs.team(ASSET, lod=True)
