"""Flying Santa sleigh team (sky over Jingle Rally and the Jingle Pop arena): Santa in a red velvet suit with fur trim, beard, belt and a
sack of presents in a carved, gilded red sleigh, nine reindeer (four harnessed pairs and red-nosed Rudolph) with antlers, collars, bells,
traces and reins. glTF animation 'fly_loop' (0.8 s, seamless gallop, head bob, Santa waving); root motion zero (the game moves the root).
'Trail' marks the sparkle-trail anchor behind the sleigh. See rally_real_santa."""
import rally_real_santa as rs

ASSET = "sky_santa_sleigh"
BUDGET = 120000
TEXTURES = False
ANIMATED = True


def build():
    rs.team(ASSET, lod=False)
