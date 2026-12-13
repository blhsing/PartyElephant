"""2.5 m leaning spruce with dense fans, a snapped crown and a living side shoot.

Static nodes. Wind sway weight = normalised local height, game bends in the vertex shader.
"""
import wkkit_trees as trees

ASSET = "wk_fir_small_c"
BUDGET = 3500
MANIFEST = trees.manifest([1.683, 2.5, 1.615],
                          "Leaning spruce with dense fans, a snapped crown and a living side shoot")


def build():
    trees.spruce(ASSET, 0, 2)
