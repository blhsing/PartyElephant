# Builds the animation clips of the phone's Trapdoor Twirl view (web/play/trapdoor3d/anims.bin) from the game's clip library:
# Sizzle's clips (moods in every avatar style) plus the locomotion the runners need (run, fall, jump, hit). The avatars
# themselves (meshes, faces, emotes) are Sizzle's (web/play/sizzle3d/av/, index.json, emotes.webp): run build_sizzle3d.py
# first after the avatars change, then this. Not needed at runtime:
#
#   uv run --no-project --with pillow python web/play/_tools/build_trapdoor3d.py
#
# Output: trapdoor3d/anims.bin ("PEA1", same format and skeleton as sizzle3d/anims.bin) and trapdoor3d/clips.json (the clip list).
import json
import os
import struct
import sys
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
try:
    import PIL.Image  # noqa: F401  (build_sizzle3d imports it; the clips need no images)
except ImportError:
    import types
    sys.modules['PIL'] = types.SimpleNamespace(Image=None)
import build_sizzle3d as sz  # noqa: E402  (guarded: importing it builds nothing)

OUT = os.path.join(sz.PLAY, 'trapdoor3d')
CLIPS = sz.CLIPS + ['run', 'fall', 'jump', 'hit']


def sizzle_joints():
    """The skeleton's joint names, as the Sizzle build wrote them (every avatar shares the skeleton)."""
    with open(os.path.join(sz.OUT, 'anims.bin'), 'rb') as fh:
        raw = zlib.decompress(fh.read())
    jl = struct.unpack_from('<I', raw, 4)[0]
    return json.loads(raw[8:8 + jl])['joints']


def main():
    os.makedirs(OUT, exist_ok=True)
    joints = sizzle_joints()
    sz.CLIPS = CLIPS
    sz.OUT = OUT
    sz.build_anims(joints)
    with open(os.path.join(OUT, 'clips.json'), 'w', encoding='utf-8', newline='\n') as fh:
        json.dump({'clips': CLIPS}, fh, separators=(',', ':'))


if __name__ == '__main__':
    main()
