"""Crowd spectator (far LOD) for the rally verges: chibi in a quilted nylon parka (ambientCG Fabric032), knit animal-ear hat,
scarf and mittens (Fabric068), cheering. See rally_real_crowd.VARIANTS."""
import rally_real_crowd as rc

ASSET = "crowd_person_d_lod"
BUDGET = 700
TEXTURES = False


def build():
    rc.build_variant(ASSET)
