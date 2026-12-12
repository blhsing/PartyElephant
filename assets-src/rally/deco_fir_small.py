"""Snow fir with bow trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_small"
BUDGET = 2200
HEIGHT = 2.5
RADIUS = 1.03
TIERS = (11, 10, 10, 10)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "bow")
