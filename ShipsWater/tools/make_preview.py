"""Generate preview.png (the Steam Workshop cover) from the current sprites.

Refreshes the original cover design - dark space-navy gradient, bold title,
tagline - around whatever art currently lives in images/, so the cover never
drifts out of date when sprites change. Deterministic; output stays well under
Steam's 1 MB preview limit.
"""

import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
IMAGES = os.path.join(HERE, "..", "images")
OUT = os.path.join(HERE, "..", "preview.png")

SIZE = 512
TITLE = "SHIP'S WATER"
TAGLINE = "tanks  ·  showers  ·  kiosk refill"

rng = random.Random(20260704)


def font(size):
    for name in ("arialbd.ttf", "segoeuib.ttf", "bahnschrift.ttf"):
        try:
            return ImageFont.truetype(os.path.join(r"C:\Windows\Fonts", name), size)
        except OSError:
            continue
    return ImageFont.load_default()


def sprite(name, scale):
    im = Image.open(os.path.join(IMAGES, name)).convert("RGBA")
    return im.resize((im.width * scale, im.height * scale), Image.NEAREST)


def paste_with_shadow(canvas, im, xy):
    shadow = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    sil = Image.new("RGBA", im.size, (0, 0, 0, 190))
    shadow.paste(sil, (xy[0] + 5, xy[1] + 8), im)
    canvas.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(6)))
    canvas.alpha_composite(im, xy)


def main():
    img = Image.new("RGBA", (SIZE, SIZE))
    # vertical space gradient
    top, bottom = (5, 9, 18), (18, 34, 60)
    for y in range(SIZE):
        t = y / (SIZE - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        ImageDraw.Draw(img).line([(0, y), (SIZE, y)], fill=c + (255,))
    # faint stars
    d = ImageDraw.Draw(img)
    for _ in range(110):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        b = rng.randint(60, 170)
        d.point((x, y), fill=(b, b, min(255, b + 25), 255))

    # sprites: large tank centre stage, small tank and shower flanking
    paste_with_shadow(img, sprite("ItmWaterTankLarge.png", 5), (136, 152))
    paste_with_shadow(img, sprite("ItmWaterTankSmall.png", 5), (66, 316))
    paste_with_shadow(img, sprite("ItmShower01.png", 5), (292, 306))

    # title + tagline with a soft drop shadow
    d = ImageDraw.Draw(img)
    f_title, f_tag = font(58), font(26)
    for text, f, y, fill in ((TITLE, f_title, 34, (240, 246, 255, 255)),
                             (TAGLINE, f_tag, 104, (125, 159, 196, 255))):
        w = d.textlength(text, font=f)
        x = (SIZE - w) // 2
        d.text((x + 3, y + 3), text, font=f, fill=(0, 0, 0, 200))
        d.text((x, y), text, font=f, fill=fill)

    img.convert("RGB").save(OUT, optimize=True)
    kb = os.path.getsize(OUT) / 1024
    print(f"saved {os.path.abspath(OUT)} ({kb:.0f} KB)")
    assert kb < 1024, "preview.png must stay under 1 MB for the Workshop"


if __name__ == "__main__":
    main()
