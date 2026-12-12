"""Six metres of windblown snow along the verge."""
from rally_deco_kit import drift

ASSET = "deco_snowbank_long"
BUDGET = 1500
LENGTH = 6.0


def build():
    drift(ASSET, LENGTH, corner=False)
