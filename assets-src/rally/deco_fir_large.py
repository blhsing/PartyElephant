"""Snow fir with lights trim."""
from rally_deco_kit import fir

ASSET = "deco_fir_large"
BUDGET = 5500
HEIGHT = 8
RADIUS = 3.04
TIERS = (13, 12, 11, 11, 10, 10, 10)


def build():
    fir(ASSET, HEIGHT, RADIUS, TIERS, "lights")
