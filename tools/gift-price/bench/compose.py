# compose.py: builds the composite gift photos 8, 9 and 10 from CC0 / public-domain source photos (simple cut and
# paste on a plain background, no AI). Run with Python + Pillow from the repo root: python compose.py tumblers | gift8grid | gift9
# Then each composite is downscaled to 1024 px (JPEG q85) into photos/giftNN.jpg.
import sys
from PIL import Image, ImageDraw, ImageFilter
import os
S = os.environ.get("GIFT_SRC", ".local/gift-price/src/")  # the downloaded source photos (see photos/CREDITS.md)
BG = (226, 222, 214)

def tile(paths, out, h=640, gap=40, pad=60, shift=None):
    ims = []
    for p in paths:
        im = Image.open(S + p).convert("RGB"); im = im.resize((int(im.width * h / im.height), h), Image.LANCZOS); ims.append(im)
    W = sum(i.width for i in ims) + gap * (len(ims) - 1) + 2 * pad
    canvas = Image.new("RGB", (W, h + 2 * pad), BG)
    x = pad
    for i, im in enumerate(ims):
        sh = Image.new("RGBA", (im.width + 24, im.height + 24), (0, 0, 0, 0)); ImageDraw.Draw(sh).rectangle((12, 12, im.width + 12, im.height + 12), fill=(0, 0, 0, 70))
        sh = sh.filter(ImageFilter.GaussianBlur(8)); canvas.paste(sh, (x - 4, pad - 4), sh)
        canvas.paste(im, (x, pad)); x += im.width + gap
    canvas.save(out, quality=92); print(out, canvas.size)

def tumblers(out):
    im = Image.open(S + "Gold_tumblers_at_Safeway_Starbucks.jpg").convert("RGB"); k = im.width / 800
    m = Image.new("L", im.size, 0); d = ImageDraw.Draw(m)
    sc = lambda pts: [(x * k, y * k) for x, y in pts]
    d.ellipse(sc([(243, 268), (379, 347)]), fill=255)
    d.polygon(sc([(258, 340), (371, 340), (361, 474), (342, 481), (318, 483), (295, 481), (276, 474)]), fill=255)
    d.polygon(sc([(279, 212), (289, 212), (314, 302), (304, 302)]), fill=255)
    box = tuple(int(v * k) for v in (236, 208, 385, 490))
    cut = im.crop(box); mask = m.crop(box).filter(ImageFilter.GaussianBlur(1.5))
    W, H = int(cut.width * 2 + 260), int(cut.height + 200)
    canvas = Image.new("RGB", (W, H), BG)
    for i in range(2):
        x = 80 + i * (cut.width + 100); y = 120
        sh = Image.new("L", canvas.size, 0); ImageDraw.Draw(sh).ellipse((x + 20, y + cut.height - 40, x + cut.width - 10, y + cut.height + 20), fill=110)
        canvas.paste((60, 55, 50), (0, 0), sh.filter(ImageFilter.GaussianBlur(14)))
        canvas.paste(cut, (x, y), mask)
    canvas.save(out, quality=92); print(out, canvas.size)

if __name__ == "__main__":
    which = sys.argv[1]
    if which == "tumblers": tumblers(os.environ.get("GIFT_OUT", ".local/gift-price/scratch/") + "comp-gift10.jpg")
    if which == "gift8": tile(["mug-7.jpg", "stash-tea.jpg", "Ankle_socks.jpg"], os.environ.get("GIFT_OUT", ".local/gift-price/scratch/") + "comp-gift08.jpg")
    if which == "gift9": tile(["Godiva_Chocolate.jpg", "tote-1.jpg"], os.environ.get("GIFT_OUT", ".local/gift-price/scratch/") + "comp-gift09.jpg")

def grid(rows, out, h=520, gap=36, pad=50):
    tiles = [[Image.open(S + p).convert("RGB") for p in r] for r in rows]
    tiles = [[im.resize((int(im.width * h / im.height), h), Image.LANCZOS) for im in r] for r in tiles]
    W = max(sum(i.width for i in r) + gap * (len(r) - 1) for r in tiles) + 2 * pad
    H = len(tiles) * h + gap * (len(tiles) - 1) + 2 * pad
    canvas = Image.new("RGB", (W, H), BG)
    for ri, r in enumerate(tiles):
        rw = sum(i.width for i in r) + gap * (len(r) - 1); x = (W - rw) // 2; y = pad + ri * (h + gap)
        for im in r:
            sh = Image.new("RGBA", (im.width + 24, im.height + 24), (0, 0, 0, 0)); ImageDraw.Draw(sh).rectangle((12, 12, im.width + 12, im.height + 12), fill=(0, 0, 0, 70))
            sh = sh.filter(ImageFilter.GaussianBlur(8)); canvas.paste(sh, (x - 4, y - 4), sh)
            canvas.paste(im, (x, y)); x += im.width + gap
    canvas.save(out, quality=92); print(out, canvas.size)

if __name__ == "__main__" and sys.argv[1] == "gift8grid":
    grid([["mug-7.jpg", "stash-tea.jpg"], ["Ankle_socks.jpg"]], os.environ.get("GIFT_OUT", ".local/gift-price/scratch/") + "comp-gift08.jpg")
