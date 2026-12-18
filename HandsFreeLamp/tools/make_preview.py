"""Generate preview.png (the Steam Workshop cover) for Hands Free Lamp.

Same house style as the Ship's Water cover - dark space-navy gradient, faint
stars, bold title, dotted tagline - around this mod's own art: a space suit
wearing the lit belt lamp, with a warm light glow at the belt. Deterministic;
output stays well under Steam's 1 MB preview limit.
"""

import os
import random

from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
MODROOT = os.path.join(HERE, "..")
MOD_IMAGES = os.path.join(MODROOT, "images")
GAME_IMAGES = (
    r"C:\Program Files (x86)\Steam\steamapps\common\Ostranauts"
    r"\Ostranauts_Data\StreamingAssets\images"
)
OUT = os.path.join(MODROOT, "preview.png")

SIZE = 512
TITLE = "HANDS FREE LAMP"
TAGLINE = "clip-on lamp  ·  hands-free light  ·  every suit"

# on-body lamp sprite centre in the 968x1200 paperdoll sheet (content bbox midpoint)
LAMP_SHEET = (489, 360)

rng = random.Random(20260720)


def font(size):
    for name in ("arialbd.ttf", "segoeuib.ttf", "bahnschrift.ttf"):
        try:
            return ImageFont.truetype(os.path.join(r"C:\Windows\Fonts", name), size)
        except OSError:
            continue
    return ImageFont.load_default()


def fit_font(draw, text, start, max_w):
    """Largest font (<= start) whose rendered width fits max_w."""
    size = start
    while size > 8 and draw.textlength(text, font=font(size)) > max_w:
        size -= 1
    return font(size)


def main():
    img = Image.new("RGBA", (SIZE, SIZE))
    draw = ImageDraw.Draw(img)

    # vertical space gradient (same palette as Ship's Water)
    top, bottom = (5, 9, 18), (18, 34, 60)
    for y in range(SIZE):
        t = y / (SIZE - 1)
        c = tuple(int(top[i] + (bottom[i] - top[i]) * t) for i in range(3))
        draw.line([(0, y), (SIZE, y)], fill=c + (255,))

    # faint stars
    for _ in range(110):
        x, y = rng.randrange(SIZE), rng.randrange(SIZE)
        b = rng.randint(60, 170)
        draw.point((x, y), fill=(b, b, min(255, b + 25), 255))

    # hero: EVA suit wearing the lit belt lamp (both share the paperdoll frame)
    suit = Image.open(
        os.path.join(GAME_IMAGES, "paperdoll", "bodyOutfitEVA01.png")
    ).convert("RGBA")
    belt = Image.open(
        os.path.join(MOD_IMAGES, "paperdoll", "held", "bodyWorkLamp01Belt.png")
    ).convert("RGBA")
    hero = Image.alpha_composite(suit, belt)

    # Drop the detached helmet/backpack graphic (sheet top-right, x>=712 & y<380).
    # The suit's right glove also reaches past that column but only lower down
    # (y>440), so clearing just the helmet's rectangle keeps the glove intact.
    ImageDraw.Draw(hero).rectangle([712, 0, hero.width, 380], fill=(0, 0, 0, 0))
    box = hero.getbbox()
    hero = hero.crop(box)
    lamp_cx, lamp_cy = LAMP_SHEET[0] - box[0], LAMP_SHEET[1] - box[1]

    # scale to target height, keep boots inside the canvas
    target_h = 352
    scale = target_h / hero.height
    hero = hero.resize((max(1, round(hero.width * scale)), target_h), Image.LANCZOS)
    lamp_cx, lamp_cy = round(lamp_cx * scale), round(lamp_cy * scale)

    hx, hy = (SIZE - hero.width) // 2, 150
    lamp_x, lamp_y = hx + lamp_cx, hy + lamp_cy

    # warm light halo behind the figure, centred on the belt lamp
    glow = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    R = 150
    ImageDraw.Draw(glow).ellipse(
        [lamp_x - R, lamp_y - R, lamp_x + R, lamp_y + R], fill=(255, 224, 168, 175)
    )
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(46)))

    # soft drop shadow + the hero
    shadow = Image.new("RGBA", img.size, (0, 0, 0, 0))
    shadow.paste(Image.new("RGBA", hero.size, (0, 0, 0, 170)), (hx + 6, hy + 10), hero)
    img.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(7)))
    img.alpha_composite(hero, (hx, hy))

    # tighter, brighter bloom right at the lamp so it reads as lit
    bloom = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    r2 = 44
    ImageDraw.Draw(bloom).ellipse(
        [lamp_x - r2, lamp_y - r2, lamp_x + r2, lamp_y + r2], fill=(255, 241, 208, 135)
    )
    img.alpha_composite(bloom.filter(ImageFilter.GaussianBlur(19)))

    # title + tagline with a soft drop shadow (auto-fit width)
    d = ImageDraw.Draw(img)
    f_title = fit_font(d, TITLE, 54, SIZE - 44)
    f_tag = fit_font(d, TAGLINE, 25, SIZE - 44)
    for text, f, y, fill in ((TITLE, f_title, 34, (240, 246, 255, 255)),
                             (TAGLINE, f_tag, 98, (125, 159, 196, 255))):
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
