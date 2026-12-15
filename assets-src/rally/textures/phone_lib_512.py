"""512 px phone copies of the shared model textures that have none yet (same output as tools/godot/phone_textures.gd: Lanczos, jpg quality 86,
png kept png), so a new asset's images reach textures/lib_512 without a Godot run. Existing copies are left alone.
  "C:\\Program Files\\Blender Foundation\\Blender 5.2\\5.2\\python\\bin\\python.exe" -I assets-src\\rally\\textures\\phone_lib_512.py
"""
import os
import sys

sys.path.append(r"C:\Users\blhsi\AppData\Local\AshenAbyssTools\pylibs")
from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
TEX = os.path.join(ROOT, "game", "assets", "minigames", "rally", "textures")
SRC, DST = os.path.join(TEX, "lib"), os.path.join(TEX, "lib_512")
made = 0
for f in sorted(os.listdir(SRC)):
    ext = f.rsplit(".", 1)[-1].lower()
    if ext not in ("jpg", "png") or os.path.exists(os.path.join(DST, f)):
        continue
    im = Image.open(os.path.join(SRC, f))
    if max(im.size) > 512:
        k = 512 / max(im.size)
        im = im.resize((max(1, round(im.size[0] * k)), max(1, round(im.size[1] * k))), Image.LANCZOS)
    if ext == "jpg":
        im.convert("RGB").save(os.path.join(DST, f), quality=86)
    else:
        im.save(os.path.join(DST, f))
    made += 1
print("lib_512: %d new copies" % made)
