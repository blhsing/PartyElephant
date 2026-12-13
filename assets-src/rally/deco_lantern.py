"""Cast-iron post lantern, 1.8 m: fluted post with scrolls, four-pane carriage lantern with glowing glass and a candle, a fir sprig and a red velvet bow, powder at the foot."""
import rally_real_props as rp

ASSET = "deco_lantern"
BUDGET = 3500
TEXTURES = False


def build():
    import rally_real as rr
    rp.lantern_post(rr.root(ASSET))
