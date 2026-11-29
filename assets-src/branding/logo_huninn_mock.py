# Mock-up: the branding logo with the Chinese wordmark set in jf open 粉圓 (the in-game title font), styled like
# game/src/Ui/ToyTitle.cs after the readability fix (light embolden, thin ink outline, white sticker edge, soft
# shadow, slight alternating tilt). Run with a Python that has Pillow:
#   "C:\Program Files\Blender Foundation\Blender 5.2\5.2\python\bin\python.exe" assets-src\branding\logo_huninn_mock.py
import os
from PIL import Image, ImageDraw, ImageFont, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FONTS = os.path.join(ROOT, "game", "assets", "fonts")
HUNINN = os.path.join(FONTS, "jf-openhuninn-2.1.ttf")
FREDOKA = os.path.join(FONTS, "Fredoka-Variable.ttf")
MARK = os.path.join(ROOT, "game", "assets", "branding", "logo_mark.png")
OUT_DIR = os.path.join(ROOT, "assets-src", "_review")

INK = (0x3A, 0x23, 0x48)
COLORS = [(0xF2, 0x36, 0x4B), (0xFF, 0xC9, 0x3C), (0x27, 0xB3, 0x6A), (0x38, 0xB6, 0xFF)]   # red, gold, pine, ice


def darker(c, k=0.22):
    return tuple(int(v * (1 - k)) for v in c)


def glyph(ch, font, size, color, cjk=True, tilt=0.0):
    """One sticker letter: shadow, white edge, ink outline, darker 3D copy, face colour."""
    white = int(size * (0.20 if cjk else 0.36))
    ink = max(3, int(size * (0.09 if cjk else 0.20)))
    embolden = max(1, int(size * 0.012)) if cjk else 0          # ToyTitle uses embolden 0.2 for Chinese
    pad = white + size // 2
    w = int(font.getlength(ch)) + 2 * pad
    h = int(size * 1.35) + 2 * pad
    img = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    x, y = pad, pad
    shadow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).text((x, y + int(size * 0.09)), ch, font=font, fill=INK + (77,), stroke_width=white, stroke_fill=INK + (77,))
    img.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(size * 0.02)))
    d.text((x, y), ch, font=font, fill=(255, 255, 255, 255), stroke_width=white, stroke_fill=(255, 255, 255, 255))
    d.text((x, y), ch, font=font, fill=INK + (255,), stroke_width=ink + embolden, stroke_fill=INK + (255,))
    depth = int(size * (0.02 if cjk else 0.035))
    d.text((x, y + depth), ch, font=font, fill=darker(color) + (255,), stroke_width=embolden, stroke_fill=darker(color) + (255,))
    d.text((x, y), ch, font=font, fill=color + (255,), stroke_width=embolden, stroke_fill=color + (255,))
    if tilt:
        img = img.rotate(tilt, resample=Image.BICUBIC, expand=False)
    return img, pad


def word(text, font, size, colors, cjk, spacing=0.04, tilt=5.0):
    parts = []
    for i, ch in enumerate(text):
        if ch == " ":
            parts.append((None, int(size * 0.3), 0))
            continue
        img, pad = glyph(ch, font, size, colors[i % len(colors)], cjk, tilt if i % 2 else -tilt)
        parts.append((img, int(font.getlength(ch) + size * spacing), pad))
    width = sum(a for _, a, _ in parts) + size
    height = int(size * 1.35) + size
    out = Image.new("RGBA", (width, height), (0, 0, 0, 0))
    x = size // 2
    for img, adv, pad in parts:
        if img is not None:
            out.alpha_composite(img, (x - pad, size // 2 - pad))
        x += adv
    return out


def main():
    huninn = ImageFont.truetype(HUNINN, 300)
    fredoka = ImageFont.truetype(FREDOKA, 120)
    try:
        fredoka.set_variation_by_axes([700])
    except Exception:
        pass
    zh = word("派對大象", huninn, 300, COLORS, cjk=True)
    en = word("PARTY ELEPHANT", fredoka, 120, [(255, 255, 255)], cjk=True, spacing=0.10, tilt=0)
    mark = Image.open(MARK).convert("RGBA")
    mh = int(zh.height * 1.45)
    mark = mark.resize((int(mark.width * mh / mark.height), mh), Image.LANCZOS)

    gap = 40
    text_w = max(zh.width, en.width)
    W = mark.width + gap + text_w + 80
    H = max(mark.height, zh.height + en.height - 120) + 80
    logo = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    logo.alpha_composite(mark, (40, (H - mark.height) // 2))
    tx = 40 + mark.width + gap
    ty = (H - (zh.height + en.height - 120)) // 2
    logo.alpha_composite(zh, (tx + (text_w - zh.width) // 2, ty))
    logo.alpha_composite(en, (tx + (text_w - en.width) // 2, ty + zh.height - 120))

    os.makedirs(OUT_DIR, exist_ok=True)
    logo.save(os.path.join(OUT_DIR, "logo_huninn_mock.png"))
    # side-by-side review on the two backgrounds the logo is used on
    cur = Image.open(os.path.join(ROOT, "game", "assets", "branding", "logo.png")).convert("RGBA")
    def fit(im, w):
        return im.resize((w, int(im.height * w / im.width)), Image.LANCZOS)
    a, b = fit(cur, 1100), fit(logo, 1100)
    sheet = Image.new("RGBA", (2300, max(a.height, b.height) * 2 + 120), (0, 0, 0, 255))
    for row, bg in enumerate([(0x2E, 0x26, 0x56), (0xF4, 0xF6, 0xFB)]):
        y0 = row * (max(a.height, b.height) + 60) + 30
        ImageDraw.Draw(sheet).rectangle([0, y0 - 30, 2300, y0 + max(a.height, b.height) + 30], fill=bg + (255,))
        sheet.alpha_composite(a, (30, y0))
        sheet.alpha_composite(b, (1170, y0))
    sheet.convert("RGB").save(os.path.join(OUT_DIR, "logo_huninn_compare.png"))
    print("ok")


if __name__ == "__main__":
    main()
