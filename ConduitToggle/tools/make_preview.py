"""Generate preview.png (the Steam Workshop cover) for Conduit Toggle.

Reuses the game's own conduit art (ItmConduit02Loose.png, vendored in
tools/source/) in a before/after composition: the conduit shown next to an open
eye, and ghosted next to a slashed eye, with the hotkey keycap underneath.
Same house style as the Ship's Water cover - dark space-navy gradient, faint
stars, bold title. Deterministic; output stays well under Steam's 1 MB limit.
"""

import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
SPRITE = os.path.join(HERE, "source", "ItmConduit02Loose.png")
OUT = os.path.join(HERE, "..", "preview.png")

SIZE = 512
TITLE = "CONDUIT TOGGLE"
TAGLINE = "one key  ·  show / hide conduits"
KEYCAP = "CTRL + H"

GREEN = (125, 201, 135, 255)
RED = (217, 83, 79, 255)
DIM = (110, 126, 148, 255)
INK = (240, 246, 255, 255)
SOFT = (125, 159, 196, 255)

rng = random.Random(20260704)


def font(size, names=("arialbd.ttf", "segoeuib.ttf", "bahnschrift.ttf")):
    for name in names:
        try:
            return ImageFont.truetype(os.path.join(r"C:\Windows\Fonts", name), size)
        except OSError:
            continue
    return ImageFont.load_default()


def sprite(scale):
    im = Image.open(SPRITE).convert("RGBA")
    im = im.crop(im.getbbox())  # trim transparent padding before scaling
    return im.resize((im.width * scale, im.height * scale), Image.NEAREST)


def ghosted(im, alpha=0.24):
    out = im.copy()
    out.putalpha(out.getchannel("A").point(lambda a: int(a * alpha)))
    return out


def paste_with_shadow(canvas, im, xy):
    shadow = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    sil = Image.new("RGBA", im.size, (0, 0, 0, 190))
    shadow.paste(sil, (xy[0] + 5, xy[1] + 8), im)
    canvas.alpha_composite(shadow.filter(ImageFilter.GaussianBlur(6)))
    canvas.alpha_composite(im, xy)


def almond(W, H, width, rise):
    """L-mask of a filled almond/eye shape: the intersection of two equal circles
    whose arcs meet at the left/right corners, opening `rise` px above/below centre."""
    k = ((width / 2) ** 2 - rise ** 2) / (2 * rise)
    R = rise + k
    cx, cy = W / 2, H / 2
    m1 = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m1).ellipse([cx - R, cy + k - R, cx + R, cy + k + R], fill=255)
    m2 = Image.new("L", (W, H), 0)
    ImageDraw.Draw(m2).ellipse([cx - R, cy - k - R, cx + R, cy - k + R], fill=255)
    return ImageChops.darker(m1, m2)


def eye_icon(w, h, colour, slash=False):
    """Draw an eye glyph (optionally slashed = hidden) supersampled 4x for smooth edges."""
    ss = 4
    W, H = w * ss, h * ss
    lw = 5 * ss
    # outline = filled almond minus an inset almond
    outline = ImageChops.subtract(
        almond(W, H, W * 0.96, H * 0.46),
        almond(W, H, W * 0.96 - 2.2 * lw, H * 0.46 - lw))
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    im.paste(Image.new("RGBA", (W, H), colour), (0, 0), outline)
    # iris + pupil
    d = ImageDraw.Draw(im)
    cx, cy, r = W // 2, H // 2, int(H * 0.26)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], outline=colour, width=lw)
    d.ellipse([cx - r / 2.4, cy - r / 2.4, cx + r / 2.4, cy + r / 2.4], fill=colour)
    if slash:
        d.line([W * 0.10, H * 1.02, W * 0.90, -H * 0.02], fill=RED, width=int(lw * 1.3))
    return im.resize((w, h), Image.LANCZOS)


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

    # the two states, side by side around a faint divider
    spr = sprite(8)
    lx, rx = 128 - spr.width // 2, 384 - spr.width // 2
    sy = 208
    d.line([(SIZE // 2, 176), (SIZE // 2, 420)], fill=(125, 159, 196, 60), width=2)
    paste_with_shadow(img, spr, (lx, sy))
    img.alpha_composite(ghosted(spr), (rx, sy))

    icon_y = sy + spr.height + 24
    img.alpha_composite(eye_icon(84, 48, GREEN), (128 - 42, icon_y))
    img.alpha_composite(eye_icon(84, 48, DIM, slash=True), (384 - 42, icon_y))

    f_state = font(20)
    for text, cx, fill in (("SHOWN", 128, GREEN), ("HIDDEN", 384, DIM)):
        w = d.textlength(text, font=f_state)
        d.text((cx - w // 2 + 2, icon_y + 54 + 2), text, font=f_state, fill=(0, 0, 0, 200))
        d.text((cx - w // 2, icon_y + 54), text, font=f_state, fill=fill)

    # title + tagline with a soft drop shadow
    f_title, f_tag = font(52), font(24)
    for text, f, y, fill in ((TITLE, f_title, 36, INK), (TAGLINE, f_tag, 100, SOFT)):
        w = d.textlength(text, font=f)
        x = (SIZE - w) // 2
        d.text((x + 3, y + 3), text, font=f, fill=(0, 0, 0, 200))
        d.text((x, y), text, font=f, fill=fill)

    # hotkey keycap pill
    f_key = font(26, ("consolab.ttf", "consola.ttf", "arialbd.ttf"))
    kw = d.textlength(KEYCAP, font=f_key)
    pad_x, pad_y = 22, 10
    x0 = (SIZE - kw) // 2 - pad_x
    y0 = 448
    x1 = (SIZE + kw) // 2 + pad_x
    y1 = y0 + 26 + 2 * pad_y
    d.rounded_rectangle([x0 + 3, y0 + 4, x1 + 3, y1 + 4], radius=10, fill=(0, 0, 0, 160))
    d.rounded_rectangle([x0, y0, x1, y1], radius=10, fill=(24, 42, 66, 255),
                        outline=(125, 159, 196, 255), width=2)
    d.text(((SIZE - kw) // 2, y0 + pad_y), KEYCAP, font=f_key, fill=INK)

    img.convert("RGB").save(OUT, optimize=True)
    kb = os.path.getsize(OUT) / 1024
    print(f"saved {os.path.abspath(OUT)} ({kb:.0f} KB)")
    assert kb < 1024, "preview.png must stay under 1 MB for the Workshop"


if __name__ == "__main__":
    main()
