"""Snow fir with tinsel trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_medium"
BUDGET = 4200
HEIGHT = 4.5
RADIUS = 1.74
TIERS = (13, 12, 12, 12, 12)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "tinsel")
