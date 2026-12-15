"""Party Elephant | Jingle Rally and Jingle Pop.

From the checkout use tools/run_blender.ps1 with arguments
    -b --factory-startup --python assets-src/ui/icons3d/build_icons.py -- [set/id ...]
Without selectors the whole manifest is built. Item and talent keys follow
RallyItems.Names, PopItems.Names and KartTalents.Ids in wire order. The
576 x 324 pick/dasher_0 .. pick/dasher_35 tiles share one scene. The six
pickmini/<car>_<paint> families share one scale and a 384 x 216 frame.
"""
from functools import partial
from pathlib import Path
import shutil
import sys
import time

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parent))

import studio
import ornaments as art
from events import EVENTS
from holiday_events import HOLIDAY_EVENTS
import pick


def model(name, yaw, pitch=0, roll=0):
    def build(root):
        studio.glb(name,root,studio.pose(yaw,pitch,roll))
    return build


# Blender -Y is the front. A pitch of -27 brings a vertical face square
# to the lens. The cane is an exception: it lies flat in the source GLB.
rally = {
    "snowball": model("it_snowball",32),
    "curlingStone": model("it_curling_stone",65,0,7),
    "snowballTrio": partial(art.trio,mugs=False),
    "robin": partial(art.bird,owl=False),
    "snowOwl": partial(art.bird,owl=True),
    "candyCane": model("it_candy_cane",13,62,-30),
    "cocoaTurbo": model("it_cocoa_mug",-12,0,7),
    "tripleCocoa": partial(art.trio,mugs=True),
    "eggnogSlick": model("it_eggnog_bottle",15,0,-46),
    "prankPresent": art.prank,
    "jackInBox": art.jack,
    "puddingSplat": model("it_pudding",22,0,-6),
    "blizzard": art.blizzard,
    "shootingStar": model("it_star",-16,-14,-13),
    "goldenBell": model("it_golden_bell",14,-38,19),
    "giftSwap": art.exchange,
    "mistletoe": model("it_mistletoe",9,-18,-9),
    "baubleShield": art.bauble,
}

pop = {
    "cocoaTurbo": rally["cocoaTurbo"],
    "tripleCocoa": rally["tripleCocoa"],
    "tripleSnowball": rally["snowballTrio"],
    "robin": rally["robin"],
    "presentBomb": art.parcel,
    "eggnogSlick": rally["eggnogSlick"],
    "fruitcake": art.cake,
    "baubleShield": art.bauble,
    "mirrorStar": art.mirror,
    "jackInBox": art.jack,
    "hollyWreath": art.wreath,
    "spareBalloon": partial(art.balloon,rgb="FA2245",x=0,z=0,depth=0,size=1,roll=-18),
    "firecrackers": art.crackers,
    "mistletoeMagnet": art.magnet,
    "windUpKey": art.key,
    "snowCannon": art.snow_maker,
    "snowball": rally["snowball"],
}

talent = {
    "sugarRush": model("tl_sugar",12,-17,27),
    "groupHug": model("tl_heart",-18,-17,-9),
    "iceRink": model("tl_ice",32,0,-9),
    "towHook": model("tl_tow_hook",-12,-18,-29),
    "sootCloud": model("tl_coal",34,0,13),
    "switcheroo": model("tl_switch",11,-19,-18),
}

SETS = {"badge": {"rally": art.rally_badge, "pop": art.pop_badge},
        "rally": rally, "pop": pop, "talent": talent, "event": {**EVENTS,**HOLIDAY_EVENTS}}
ICONS = {f"{category}/{name}": fn for category,entries in SETS.items()
         for name,fn in entries.items()}
PICKS = {f"pick/dasher_{index}": index for index in range(36)}
MINIS = {f"pickmini/{car}_{index}": (car,index) for car in pick.CARS for index in range(36)}


def main(args):
    available = dict.fromkeys([*ICONS,*PICKS,*MINIS])
    choices = list(dict.fromkeys(args or available))
    unknown = [key for key in choices if key not in available]
    if unknown:
        raise SystemExit("Unknown icon(s): " + ", ".join(unknown)
                         + "\nAvailable: " + " ".join(available))
    paints = [PICKS[key] for key in choices if key in PICKS]
    minis = {}
    for key in choices:
        if key in MINIS:
            car,paint = MINIS[key]
            minis.setdefault(car,[]).append(paint)
    rendered = {}
    start = time.monotonic()
    for i,key in enumerate((k for k in choices if k in ICONS),1):
        build = ICONS[key]
        path = studio.OUT / (key + ".png")
        print(f"ICON {i}/{len(choices)} {key}",flush=True)
        if build in rendered:
            # The same physical pickup has two wire IDs. Share the actual
            # pixels only within this invocation, never reuse stale outputs.
            path.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(rendered[build],path)
        else:
            root = studio.start()
            build(root)
            studio.save(root,key)
            rendered[build] = path
        print(f"ICON OK {path} elapsed={time.monotonic()-start:.1f}s",flush=True)
    if paints:
        pick.render_batch(paints)
    if minis:
        pick.render_minis(minis)
    count = len(rendered)+len(paints)+sum(map(len,minis.values()))
    print(f"ICONS {len(choices)} PNGs, {count} renders, "
          f"{time.monotonic()-start:.1f}s",flush=True)


if __name__ == "__main__":
    main(sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else [])
