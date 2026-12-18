"""Generate the Ship's Water sprites in the core Ostranauts art style.

Produces every image in images/ (base + normal + Loose + Loosen + damaged for
the shower, the recycler, the filter and all six tanks). Style rules are lifted
from the live core sprites:

- Palette sampled from ItmBed01 (steel frame, hazard chevrons), ItmToilet01
  (beige interior), ItmBed01Loose / ItmCanisterLH02Loose (crate tan) and
  ItmCanisterLH02 (dome shading, navy frame).
- Loose variants follow the core pattern: same object shown strapped in a tan
  crate frame, hazard accents removed (see ItmBed01Loose).
- Normal maps: R+ faces image-right, G+ faces image-down, flat = (127,127,255)
  (verified against ItmCanisterLH02n's dome). Derived from a height map here.
- The large tank keeps the hand-edited H2O art; it only gets its saturation
  pulled back toward the core palette (core has no candy blue). Its normals
  stay the core LH02 copies.

Deterministic (fixed noise seed) - rerunning yields identical PNGs.
"""

import math
import os
import random

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "images")
CORE = r"C:/Program Files (x86)/Steam/steamapps/common/Ostranauts/Ostranauts_Data/StreamingAssets/images"

# --- core palette (sampled from live sprites) --------------------------------
STEEL_HI = (199, 210, 204)     # bed frame highlight  #c7d2cc
STEEL = (171, 180, 175)        # bed frame base       #abb4af
STEEL_LO = (154, 162, 158)     # bed frame shade      #9aa29e
STEEL_LINE = (69, 73, 81)      # panel seams          #454951
OUTLINE = (43, 42, 46)         # soft dark outline    #2b2a2e
TAN = (165, 164, 152)          # bed interior tile    #a5a498
TAN_LO = (158, 157, 145)       # bed interior alt     #9e9d91
TAN_SEAM = (138, 137, 125)     # tile seams           #8a897d
CRATE = (186, 167, 138)        # loose crate tan      #baa78a
CRATE_LO = (89, 85, 68)        # crate bolts/edges    #595544
NAVY = (35, 55, 100)           # canister frame       #233764
HAZ_Y = (255, 240, 124)        # hazard yellow        #fff07c
HAZ_B = (74, 92, 124)          # hazard navy          #4a5c7c
GRATE = (43, 41, 46)           # floor grate          #2b292e
GRATE_HI = (58, 56, 64)        # grate slats          #3a3840
DOME_HI = (226, 236, 248)      # tank dome, cool white (LH02 dome tinted blue)
DOME = (183, 203, 224)         # tank dome mid
DOME_RING = (111, 138, 166)    # tank dome outer ring #6f8aa6
DOME_DARK = (76, 78, 91)       # dome shadow ring     #4c4e5b
GLASS = (212, 214, 226)        # toilet's steel-glass #d4d6e2
GLASS_HI = (232, 234, 244)

_rng = random.Random(31173)


def clamp(v):
    return max(0, min(255, int(round(v))))


def noisy(c, amp=3):
    d = _rng.randint(-amp, amp)
    return (clamp(c[0] + d), clamp(c[1] + d), clamp(c[2] + d), 255)


def put(img, x, y, c, amp=3):
    if 0 <= x < img.width and 0 <= y < img.height:
        img.putpixel((x, y), noisy(c, amp))


def rect(img, x0, y0, x1, y1, c, amp=3):
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            put(img, x, y, c, amp)


def normals_from_height(height, strength=2.2):
    """height: 2D list [y][x] of 0..255. Returns RGBA normal image."""
    h = len(height)
    w = len(height[0])
    img = Image.new("RGBA", (w, h))
    for y in range(h):
        for x in range(w):
            xl = height[y][max(0, x - 1)]
            xr = height[y][min(w - 1, x + 1)]
            yu = height[max(0, y - 1)][x]
            yd = height[min(h - 1, y + 1)][x]
            nx = (xl - xr) / 255.0 * strength
            ny = (yu - yd) / 255.0 * strength
            nz = 1.0
            mag = math.sqrt(nx * nx + ny * ny + nz * nz)
            img.putpixel((x, y), (clamp(127 + nx / mag * 127),
                                  clamp(127 + ny / mag * 127),
                                  clamp(128 + nz / mag * 127), 255))
    return img


def new_height(w, h, v=0):
    return [[v] * w for _ in range(h)]


def hrect(height, x0, y0, x1, y1, v):
    for y in range(max(0, y0), min(len(height), y1 + 1)):
        for x in range(max(0, x0), min(len(height[0]), x1 + 1)):
            height[y][x] = v


# =============================================================================
# Shower: enclosed 2x2 pod in the bed's visual language - rounded steel frame,
# vent slats, hazard chevrons, glass door segment, tiled tan floor sloping to a
# central drain grate, corner shower head.
# =============================================================================
def draw_shower_interior(img, height, x0, y0, x1, y1):
    """Tiled floor + drain + head, shared by installed and loose variants."""
    # floor tiles (5px pitch), subtly darker toward the central drain
    cx, cy = (x0 + x1) / 2.0, (y0 + y1) / 2.0
    maxd = math.hypot(x1 - cx, y1 - cy)
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            tile = ((x - x0) // 5 + (y - y0) // 5) % 2
            base = TAN if tile == 0 else TAN_LO
            if (x - x0) % 5 == 0 or (y - y0) % 5 == 0:
                base = TAN_SEAM
            # slope shading: darker near the drain
            fall = 1.0 - (math.hypot(x - cx, y - cy) / maxd) * 0.55
            shade = 1.0 - 0.14 * fall
            put(img, x, y, (base[0] * shade, base[1] * shade, base[2] * shade))
            height[y][x] = 60 - int(18 * fall)
    # drain grate 6x6, recessed, with readable slats
    dx0, dy0 = int(cx) - 3, int(cy) - 3
    for y in range(dy0, dy0 + 6):
        for x in range(dx0, dx0 + 6):
            c = (90, 92, 102) if (y - dy0) % 2 == 1 else GRATE
            put(img, x, y, c, 3)
            height[y][x] = 30 if (y - dy0) % 2 == 1 else 16
    for x in range(dx0 - 1, dx0 + 7):  # drain rim
        put(img, x, dy0 - 1, TAN_SEAM, 2)
        put(img, x, dy0 + 6, TAN_SEAM, 2)
    for y in range(dy0 - 1, dy0 + 7):
        put(img, dx0 - 1, y, TAN_SEAM, 2)
        put(img, dx0 + 6, y, TAN_SEAM, 2)
    # shower head: steel disc top-left with a short arm into the frame
    hx, hy = x0 + 3, y0 + 3
    for y in range(hy, hy + 5):
        for x in range(hx, hx + 5):
            d = math.hypot(x - hx - 2, y - hy - 2)
            if d <= 2.5:
                put(img, x, y, STEEL_HI if d <= 1.2 else STEEL, 2)
                height[y][x] = 100 if d <= 1.2 else 92
    put(img, hx + 1, hy + 1, STEEL_LINE, 0)  # nozzle holes
    put(img, hx + 3, hy + 2, STEEL_LINE, 0)
    put(img, hx + 2, hy + 3, STEEL_LINE, 0)
    for i in range(2):  # arm to the corner
        put(img, x0 + i, y0 + i, STEEL_LO, 2)
        height[y0 + i][x0 + i] = 96


def make_shower():
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)

    # rounded steel frame, 4px thick
    FR = 4
    for y in range(H):
        for x in range(W):
            # rounded corners: skip a 3px triangle at each corner
            corner = min(x, W - 1 - x) + min(y, H - 1 - y)
            if corner < 3:
                continue
            on_edge = x < FR or x >= W - FR or y < FR or y >= H - FR
            if not on_edge:
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            c = STEEL_HI if depth == 1 else (STEEL if depth < 3 else STEEL_LO)
            if corner == 3 or depth == 0:
                c = OUTLINE
            put(img, x, y, c, 2 if c != OUTLINE else 0)
            height[y][x] = 0 if c == OUTLINE else 200

    # panel seams on the frame
    for x, y0, y1 in ((10, 0, 3), (21, 0, 3), (10, 28, 31), (21, 28, 31)):
        for y in range(y0, y1 + 1):
            put(img, x, y, STEEL_LINE, 0)
    for y, x0, x1 in ((10, 0, 3), (21, 0, 3), (10, 28, 31), (21, 28, 31)):
        for x in range(x0, x1 + 1):
            put(img, x, y, STEEL_LINE, 0)

    # vent slats on the right frame side (like the bed's)
    for gy in (8, 14, 20):
        for dy in range(3):
            for x in range(W - 3, W - 1):
                put(img, x, gy + dy * 2, STEEL_LINE, 0)

    # hazard chevrons on the top frame edge
    for i in range(6):
        x = 12 + i
        put(img, x, 1, HAZ_Y if i % 2 == 0 else HAZ_B, 0)
        put(img, x, 2, HAZ_B if i % 2 == 0 else HAZ_Y, 0)

    # glass door: a lighter panel replacing part of the bottom frame
    for y in range(H - FR, H - 1):
        for x in range(9, 23):
            c = GLASS_HI if (x + y) % 7 == 0 else GLASS  # diagonal streaks
            put(img, x, y, c, 2)
            height[y][x] = 180
    for y in range(H - FR, H):  # door jambs
        put(img, 8, y, STEEL_LINE, 0)
        put(img, 23, y, STEEL_LINE, 0)

    # control panel on the top-right frame
    rect(img, 24, 1, 26, 2, STEEL_LINE, 0)
    put(img, 25, 1, HAZ_Y, 0)

    draw_shower_interior(img, height, FR, FR, W - FR - 1, H - FR - 1)
    return img, normals_from_height(height)


def make_shower_loose():
    """Core loose pattern: same pod interior, tan crate frame, no hazard."""
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)

    FR = 3
    for y in range(H):
        for x in range(W):
            on_edge = x < FR or x >= W - FR or y < FR or y >= H - FR
            if not on_edge:
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            c = OUTLINE if depth == 0 else CRATE
            put(img, x, y, c, 4 if c == CRATE else 0)
            height[y][x] = 0 if depth == 0 else 170
    # crate corner bolts
    for x, y in ((1, 1), (W - 2, 1), (1, H - 2), (W - 2, H - 2)):
        put(img, x, y, CRATE_LO, 0)

    draw_shower_interior(img, height, FR, FR, W - FR - 1, H - FR - 1)

    # packing straps across the whole crate
    for x in range(1, W - 1):
        for y in (11, 21):
            put(img, x, y, CRATE, 4)
            put(img, x, y + 1 if y == 11 else y - 1, CRATE_LO, 2)
            height[y][x] = 185
    return img, normals_from_height(height)


# =============================================================================
# Small tank: 1x1 canister top in the LH02 language - domed lid with radial
# shading, navy corner brackets, slate droplet mark.
# =============================================================================
# murky grey-green dome palette for the waste tanks (mirrors tint_waste's shift of
# the potable blue toward grey/black-water sludge), so the small waste tank reads
# as waste at a glance instead of looking like the blue potable dome.
WDOME_HI = (198, 206, 180)     # pale murky highlight
WDOME = (150, 160, 120)        # mid grey-green
WDOME_RING = (96, 108, 78)     # outer ring
WDOME_DARK = (60, 66, 50)      # shadow ring
WBRACKET = (58, 74, 58)        # dark green-grey mounting brackets
WDROP = (52, 60, 40)           # sludge droplet ink


def draw_dome(img, height, cx, cy, r, droplet=True,
              hi=DOME_HI, mid=DOME, ring=DOME_RING, dark=DOME_DARK, droplet_col=HAZ_B):
    for y in range(img.height):
        for x in range(img.width):
            d = math.hypot(x - cx, y - cy)
            if d > r + 0.5:
                continue
            if d > r - 0.6:
                c = OUTLINE
                hgt = 30
            elif d > r - 1.8:
                c = dark
                hgt = 60
            elif d > r - 3.0:
                c = ring
                hgt = 120
            else:
                # radial highlight, offset to the upper-left like core domes
                dd = math.hypot(x - cx + r * 0.25, y - cy + r * 0.25)
                c = hi if dd < r * 0.45 else mid
                hgt = 200 - int(60 * (d / r) ** 2)
            put(img, x, y, c, 2)
            height[y][x] = hgt
    if droplet:
        # tiny slate droplet glyph at the dome centre
        for dx, dy in ((0, -1), (-1, 0), (0, 0), (1, 0), (-1, 1), (0, 1), (1, 1), (0, 2)):
            put(img, int(cx) + dx, int(cy) + dy, droplet_col, 0)


def make_tank_small():
    W = H = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)
    # navy mounting brackets behind the dome, one per corner
    for x0, y0 in ((0, 0), (W - 3, 0), (0, H - 3), (W - 3, H - 3)):
        rect(img, x0, y0, x0 + 2, y0 + 2, NAVY, 2)
        hrect(height, x0, y0, x0 + 2, y0 + 2, 90)
    draw_dome(img, height, 7.5, 7.5, 7.0)
    return img, normals_from_height(height)


def make_tank_small_loose():
    W = H = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)
    # crate corners instead of navy brackets
    for x0, y0 in ((0, 0), (W - 3, 0), (0, H - 3), (W - 3, H - 3)):
        rect(img, x0, y0, x0 + 2, y0 + 2, CRATE, 3)
        hrect(height, x0, y0, x0 + 2, y0 + 2, 90)
        put(img, x0 + 1, y0 + 1, CRATE_LO, 0)
    draw_dome(img, height, 7.5, 7.5, 7.0, droplet=False)
    # packing straps over the dome
    for x in range(0, W):
        for y in (5, 10):
            put(img, x, y, CRATE, 4)
            height[y][x] = max(height[y][x], 205)
        put(img, x, 6, CRATE_LO, 2)
        put(img, x, 9, CRATE_LO, 2)
    return img, normals_from_height(height)


# =============================================================================
# Small waste tank: the same 1x1 dome as the small potable tank, recoloured to
# the murky grey-green waste palette (so it reads as waste, not potable) with
# dark green-grey mounting brackets and a sludge droplet mark.
# =============================================================================
def make_tank_waste_small():
    W = H = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)
    # murky mounting brackets, one per corner
    for x0, y0 in ((0, 0), (W - 3, 0), (0, H - 3), (W - 3, H - 3)):
        rect(img, x0, y0, x0 + 2, y0 + 2, WBRACKET, 2)
        hrect(height, x0, y0, x0 + 2, y0 + 2, 90)
    draw_dome(img, height, 7.5, 7.5, 7.0,
              hi=WDOME_HI, mid=WDOME, ring=WDOME_RING, dark=WDOME_DARK, droplet_col=WDROP)
    return img, normals_from_height(height)


def make_tank_waste_small_loose():
    W = H = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)
    # crate corners instead of murky brackets
    for x0, y0 in ((0, 0), (W - 3, 0), (0, H - 3), (W - 3, H - 3)):
        rect(img, x0, y0, x0 + 2, y0 + 2, CRATE, 3)
        hrect(height, x0, y0, x0 + 2, y0 + 2, 90)
        put(img, x0 + 1, y0 + 1, CRATE_LO, 0)
    draw_dome(img, height, 7.5, 7.5, 7.0, droplet=False,
              hi=WDOME_HI, mid=WDOME, ring=WDOME_RING, dark=WDOME_DARK)
    # packing straps over the dome
    for x in range(0, W):
        for y in (5, 10):
            put(img, x, y, CRATE, 4)
            height[y][x] = max(height[y][x], 205)
        put(img, x, 6, CRATE_LO, 2)
        put(img, x, 9, CRATE_LO, 2)
    return img, normals_from_height(height)


# =============================================================================
# Medium tank: the 2x2 middle size. 32x32 is not a stylistic choice - the world
# renderer derives an item's tile footprint from its texture at a hardcoded
# 16 px/tile (Item.SetData: vScale = round(texWidth / 16), then
# _tf.localScale = vScale), so a 2x2 fixture IS 32x32 and a 64x64 one would
# render as a 4x4. The budget is therefore spent on density instead: the same
# canvas as the Shower and Recycler, drawn to the same level of detail
# (bevelled body, bracket corners, panel seams, hazard chevrons, a plumbing
# riser, a level sight gauge, a stamped label and a dispensing tap), rather
# than a scaled-up copy of the 1x1 dome.
#
# One builder serves both the potable and the waste tank; only the palette, the
# label and the south-edge fitting differ (a drinking tap vs a drain inlet),
# mirroring how the 1x1 pair share draw_dome.
# =============================================================================
# Body plate for the 2x2 tanks. The 1x1 and 3x3 tanks both read as water at a
# glance because their dominant surface IS the fluid colour; a neutral-steel 2x2
# would read as machinery next to them. These are the core steel values pulled
# toward the potable dome / waste sludge hues, staying inside core saturation
# (compare GLASS #d4d6e2 and DOME_RING #6f8aa6, both live core samples).
TANK_HI = (196, 210, 222)      # blue-steel plate, lit face
TANK = (166, 182, 197)         # blue-steel plate, mid
TANK_LO = (139, 154, 170)      # blue-steel plate, shaded face
WTANK_HI = (176, 186, 152)     # waste plate, lit face
WTANK = (146, 157, 122)        # waste plate, mid
WTANK_LO = (118, 128, 98)      # waste plate, shaded face

# 3x5 pixel font, enough for the two stencilled labels.
_LABEL_FONT = {
    "H": ["#.#", "#.#", "###", "#.#", "#.#"],
    "2": ["###", "..#", "###", "#..", "###"],
    "O": ["###", "#.#", "#.#", "#.#", "###"],
    "W": ["#.#", "#.#", "###", "###", "#.#"],
    "S": ["###", "#..", "###", "..#", "###"],
    "T": ["###", ".#.", ".#.", ".#.", ".#."],
}


def draw_label(img, x0, y0, text, ink):
    """Stencil a short label at 3x5 per glyph, 1 px tracking."""
    for i, ch in enumerate(text):
        rows = _LABEL_FONT.get(ch)
        if rows is None:
            continue
        for gy, row in enumerate(rows):
            for gx, c in enumerate(row):
                if c == "#":
                    put(img, x0 + i * 4 + gx, y0 + gy, ink, 0)


def make_tank_medium(potable=True):
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)

    hi, mid = (DOME_HI, DOME) if potable else (WDOME_HI, WDOME)
    ring, dark = (DOME_RING, DOME_DARK) if potable else (WDOME_RING, WDOME_DARK)
    plate_hi, plate, plate_lo = (TANK_HI, TANK, TANK_LO) if potable else (WTANK_HI, WTANK, WTANK_LO)
    bracket = NAVY if potable else WBRACKET
    ink = HAZ_B if potable else WDROP

    # bevelled body - lit from the top-left, shaded bottom-right (as the recycler)
    for y in range(H):
        for x in range(W):
            corner = min(x, W - 1 - x) + min(y, H - 1 - y)
            if corner < 2:
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            if depth == 0 or corner == 2:
                c, hgt = OUTLINE, 0
            elif x >= W - 3 or y >= H - 3:
                c, hgt = plate_lo, 158
            elif x < 4 or y < 4:
                c, hgt = plate_hi, 190
            else:
                c, hgt = plate, 172
            put(img, x, y, c, 2 if c != OUTLINE else 0)
            height[y][x] = hgt

    # mounting brackets at each corner - the 1x1 tank's cue, scaled up and bolted
    for bx, by in ((1, 1), (W - 4, 1), (1, H - 4), (W - 4, H - 4)):
        rect(img, bx, by, bx + 2, by + 2, bracket, 2)
        hrect(height, bx, by, bx + 2, by + 2, 96)
        put(img, bx + 1, by + 1, STEEL_LINE, 0)

    # panel seams between the brackets, top and bottom
    for x in (9, 22):
        for y in range(0, 3):
            put(img, x, y, STEEL_LINE, 0)
            put(img, x, H - 1 - y, STEEL_LINE, 0)

    # hazard chevrons along the top edge
    for i in range(8):
        x = 12 + i
        put(img, x, 1, HAZ_Y if i % 2 == 0 else HAZ_B, 0)
        put(img, x, 2, HAZ_B if i % 2 == 0 else HAZ_Y, 0)

    # plumbing riser up the left flank, with two coupling collars
    for y in range(6, 22):
        put(img, 2, y, STEEL_HI, 1)
        put(img, 3, y, STEEL_LO, 1)
        height[y][2] = 150
        height[y][3] = 140
    for y in (9, 18):
        rect(img, 1, y, 4, y + 1, STEEL_LINE, 0)

    # main inspection dome, radially shaded with the family droplet glyph. Deliberately
    # large: it is the cue that ties this to the 1x1 and 3x3 tanks.
    draw_dome(img, height, 14.0, 13.0, 9.0,
              hi=hi, mid=mid, ring=ring, dark=dark, droplet_col=ink)

    # level sight gauge up the right flank: dark frame, contents to ~70%
    rect(img, 25, 6, 29, 22, STEEL_LINE, 1)
    for y in range(7, 22):
        for x in range(26, 29):
            if y >= 11:                       # fill line
                c = hi if (x + y) % 4 == 0 else mid
                hgt = 130
            else:                             # ullage above it
                c, hgt = (34, 36, 42), 110
            put(img, x, y, c, 2)
            height[y][x] = hgt
    for y in (11, 15, 19):                    # graduation ticks
        put(img, 25, y, HAZ_Y, 0)

    # south-edge service panel: the dispensing tap (potable) or drain inlet (waste),
    # set to the left so it reads toward the tank's "use" tile, plus the stencilled label
    rect(img, 5, 24, 26, 29, STEEL_LINE, 1)
    for y in range(25, 29):
        for x in range(6, 26):
            put(img, x, y, (30, 32, 38), 2)
            height[y][x] = 150
    if potable:
        rect(img, 7, 25, 10, 26, STEEL_HI, 1)  # spout body
        rect(img, 8, 27, 9, 29, STEEL_LO, 1)   # nozzle, pointing at the use tile
        put(img, 8, 26, DOME_HI, 0)            # a bead of water at the lip
    else:
        rect(img, 7, 25, 10, 27, (96, 112, 82), 1)   # murky inlet stub
        rect(img, 8, 28, 9, 29, (78, 92, 66), 1)
    draw_label(img, 14, 26, "H2O" if potable else "WST", HAZ_Y if potable else (150, 160, 120))

    return img, normals_from_height(height)


def make_tank_medium_loose(potable=True):
    """Core loose pattern: the same tank crated up, hazard and tap removed."""
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)

    hi, mid = (DOME_HI, DOME) if potable else (WDOME_HI, WDOME)
    ring, dark = (DOME_RING, DOME_DARK) if potable else (WDOME_RING, WDOME_DARK)
    ink = HAZ_B if potable else WDROP

    FR = 3
    for y in range(H):
        for x in range(W):
            if not (x < FR or x >= W - FR or y < FR or y >= H - FR):
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            c = OUTLINE if depth == 0 else CRATE
            put(img, x, y, c, 4 if c == CRATE else 0)
            height[y][x] = 0 if depth == 0 else 175
    for x, y in ((2, 2), (W - 3, 2), (2, H - 3), (W - 3, H - 3)):
        put(img, x, y, CRATE_LO, 0)

    # tank plate inside the crate
    plate = TANK if potable else WTANK
    for y in range(FR, H - FR):
        for x in range(FR, W - FR):
            put(img, x, y, plate, 2)
            height[y][x] = 140

    draw_dome(img, height, 15.5, 14.5, 9.0,
              hi=hi, mid=mid, ring=ring, dark=dark, droplet=False)

    # stencilled label below the dome, then packing straps over the whole crate
    draw_label(img, 10, 24, "H2O" if potable else "WST", ink)
    for x in range(0, W):
        for y in (7, 21):
            put(img, x, y, CRATE, 4)
            height[y][x] = max(height[y][x], 205)
        put(img, x, 8, CRATE_LO, 2)
        put(img, x, 20, CRATE_LO, 2)
    return img, normals_from_height(height)


# =============================================================================
# Large tank: keep the hand-edited H2O art, pull its blues back to core
# saturation levels. Core has no candy blue - its coolest surfaces are the
# LH02 dome (#f6f8ff) and the navy frame (#233764).
# =============================================================================
def desaturate_blues(path, sat_scale=0.42, val_lift=1.06):
    import colorsys
    im = Image.open(path).convert("RGBA")
    out = Image.new("RGBA", im.size)
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = im.getpixel((x, y))
            if a == 0:
                out.putpixel((x, y), (0, 0, 0, 0))
                continue
            h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
            if 0.5 <= h <= 0.72 and s > 0.15:  # saturated blues only
                s *= sat_scale
                v = min(1.0, v * val_lift)
            r2, g2, b2 = colorsys.hsv_to_rgb(h, s, v)
            out.putpixel((x, y), (clamp(r2 * 255), clamp(g2 * 255), clamp(b2 * 255), a))
    return out


# =============================================================================
# Water Recycler: a 2x2 industrial reclamation unit - steel body, hazard strip,
# a dark control panel with a status light, a filter-access hatch, and a small
# blue sight glass of treated water. Damaged + loose variants follow.
# =============================================================================
def make_recycler():
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)

    # bevelled steel body - highlight the top/left faces, shade the bottom/right
    for y in range(H):
        for x in range(W):
            corner = min(x, W - 1 - x) + min(y, H - 1 - y)
            if corner < 2:
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            if depth == 0 or corner == 2:
                c, hgt = OUTLINE, 0
            elif x >= W - 3 or y >= H - 3:
                c, hgt = STEEL_LO, 158
            elif x < 4 or y < 4:
                c, hgt = STEEL_HI, 190
            else:
                c, hgt = STEEL, 172
            put(img, x, y, c, 2 if c != OUTLINE else 0)
            height[y][x] = hgt

    # corner bolts
    for bx, by in ((3, 3), (W - 4, 3), (3, H - 4), (W - 4, H - 4)):
        put(img, bx, by, STEEL_LINE, 0)
        put(img, bx, by - 1, STEEL_HI, 0)
        height[by][bx] = 150

    # power-connector nubs along the TOP edge - the wall/conduit side (PowerA / PowerB nodes)
    for nx in (9, 19):
        rect(img, nx, 0, nx + 4, 2, NAVY, 1)
        put(img, nx + 1, 1, HAZ_Y, 0)
        put(img, nx + 3, 1, HAZ_Y, 0)

    # central multi-stage filter cylinder - the reclamation core (blue-steel, banded)
    cx0, cx1, cy0, cy1 = 12, 20, 5, 22
    mid = (cx0 + cx1) // 2
    for y in range(cy0, cy1 + 1):
        for x in range(cx0, cx1 + 1):
            if (y - cy0) % 5 == 0:            # stage bands
                c = STEEL_LINE
            elif x <= cx0 + 1:                # lit left edge
                c = DOME_HI
            elif x >= cx1 - 1:                # shaded right edge
                c = DOME_RING
            else:
                c = DOME
            put(img, x, y, c, 1)
            height[y][x] = 200 - abs(x - mid) * 7
    for x in range(cx0, cx1 + 1):            # end caps
        put(img, x, cy0, STEEL_HI, 1)
        put(img, x, cy1, STEEL_LO, 1)

    # treated-water sight glass, right side
    rect(img, 22, 6, 28, 15, STEEL_LINE, 1)
    for y in range(7, 15):
        for x in range(23, 28):
            c = DOME_HI if (x + y) % 4 == 0 else DOME
            put(img, x, y, c, 2)
            height[y][x] = 120

    # murky waste-inlet stub, left side
    for y in range(7, 14):
        put(img, 4, y, (96, 112, 82), 1)
        put(img, 5, y, (78, 92, 66), 1)
        height[y][4] = 130

    # control panel along the BOTTOM edge - the use / footprint side (status lights + readout)
    rect(img, 4, 24, 27, 29, STEEL_LINE, 1)
    for y in range(25, 29):
        for x in range(5, 27):
            put(img, x, y, (30, 32, 38), 2)
            height[y][x] = 150
    put(img, 7, 26, (120, 225, 150), 0)       # green: running
    put(img, 9, 26, DOME_HI, 0)               # blue: water
    for x in range(12, 25):                    # readout ticks
        put(img, x, 27, HAZ_Y if x % 2 == 0 else STEEL_LO, 0)

    return img, normals_from_height(height)


def make_recycler_dmg():
    """Scorched, torn-panel version of the recycler - reuses the functional normal map."""
    img, _ = make_recycler()
    return damage_overlay(img, heavy=True)


def make_recycler_loose():
    # 2x2 crated form (matches the installed footprint), shown in the kiosk / inventory.
    W = H = 32
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    height = new_height(W, H)
    FR = 3
    # tan crate frame + corner bolts
    for y in range(H):
        for x in range(W):
            if not (x < FR or x >= W - FR or y < FR or y >= H - FR):
                continue
            depth = min(x, y, W - 1 - x, H - 1 - y)
            c = OUTLINE if depth == 0 else CRATE
            put(img, x, y, c, 4 if c == CRATE else 0)
            height[y][x] = 0 if depth == 0 else 175
    for x, y in ((2, 2), (W - 3, 2), (2, H - 3), (W - 3, H - 3)):
        put(img, x, y, CRATE_LO, 0)
    # steel face
    for y in range(FR, H - FR):
        for x in range(FR, W - FR):
            put(img, x, y, STEEL, 2)
            height[y][x] = 140
    # central filter cylinder (blue-steel, banded) - echoes the installed unit
    for y in range(6, 26):
        for x in range(14, 19):
            c = STEEL_LINE if (y - 6) % 5 == 0 else (DOME_HI if x == 14 else DOME)
            put(img, x, y, c, 1)
            height[y][x] = 165
    # control panel + status lights, upper-left
    rect(img, 5, 6, 11, 12, STEEL_LINE, 1)
    put(img, 6, 8, (120, 225, 150), 0)
    put(img, 8, 8, DOME_HI, 0)
    # treated-water sight glass, lower-right
    rect(img, 21, 18, 26, 25, STEEL_LINE, 1)
    for y in range(19, 25):
        for x in range(22, 26):
            put(img, x, y, DOME_HI if (x + y) % 3 == 0 else DOME, 2)
            height[y][x] = 120
    # packing straps
    for x in range(0, W):
        put(img, x, 9, CRATE, 3)
        put(img, x, 23, CRATE, 3)
    return img, normals_from_height(height)


# --- recolour helpers for reused core / source art ---------------------------
def tint_waste(path):
    """Large-tank shell -> murky grey-green (grey/black water)."""
    import colorsys
    im = Image.open(path).convert("RGBA")
    out = Image.new("RGBA", im.size)
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = im.getpixel((x, y))
            if a == 0:
                out.putpixel((x, y), (0, 0, 0, 0))
                continue
            h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
            if 0.45 <= h <= 0.75 and s > 0.12:  # potable blues only
                h = 0.28
                s = min(1.0, s * 0.5)
                v = v * 0.82
            r2, g2, b2 = colorsys.hsv_to_rgb(h, s, v)
            out.putpixel((x, y), (clamp(r2 * 255), clamp(g2 * 255), clamp(b2 * 255), a))
    return out


def tint_blue(path):
    """Core LiOH cartridge -> water-blue, to read as a water filter."""
    import colorsys
    im = Image.open(path).convert("RGBA")
    out = Image.new("RGBA", im.size)
    for y in range(im.height):
        for x in range(im.width):
            r, g, b, a = im.getpixel((x, y))
            if a == 0:
                out.putpixel((x, y), (0, 0, 0, 0))
                continue
            h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
            h = 0.58
            s = min(1.0, s * 0.55 + 0.28)
            r2, g2, b2 = colorsys.hsv_to_rgb(h, s, v)
            out.putpixel((x, y), (clamp(r2 * 255), clamp(g2 * 255), clamp(b2 * 255), a))
    return out


def relabel_wst(im):
    """Rewrite the waste tank's vertical 'H2O' label (inherited from the large-tank art) to 'WST'."""
    # 1) erase the H2O glyphs by copying the clean body column just right of them (keeps the gradient)
    for y in range(14, 32):
        body = im.getpixel((15, y))
        for x in range(5, 15):
            r, g, b, a = im.getpixel((x, y))
            if a > 0 and (r + g + b) < 200:
                im.putpixel((x, y), body)
    # 2) stamp 'WST' upright + stacked, in dark ink
    ink = (34, 42, 30, 255)
    glyphs = {
        "W": ["#...#", "#...#", "#.#.#", "#.#.#", ".#.#."],
        "S": [".####", "#....", ".###.", "....#", "####."],
        "T": ["#####", "..#..", "..#..", "..#..", "..#.."],
    }
    ox = 6
    for i, ch in enumerate("WST"):
        oy = 15 + i * 6
        for gy, row in enumerate(glyphs[ch]):
            for gx, c in enumerate(row):
                if c == "#":
                    im.putpixel((ox + gx, oy + gy), ink)
    return im


def damage_overlay(im, heavy=False):
    """A scorched / worn version of a sprite, used as its strImgDamaged wear art. The game
    blends base -> this as StatDamage rises. Deterministic per sprite size."""
    import colorsys
    W, H = im.size
    out = im.copy()
    px = out.load()
    rng = random.Random(90210 + W * 31 + H)
    # 1) grimy: darken + desaturate the whole sprite
    for y in range(H):
        for x in range(W):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            h, s, v = colorsys.rgb_to_hsv(r / 255.0, g / 255.0, b / 255.0)
            r2, g2, b2 = colorsys.hsv_to_rgb(h, s * 0.5, v * 0.64)
            px[x, y] = (clamp(r2 * 255), clamp(g2 * 255), clamp(b2 * 255), a)
    # 2) scorch blotches
    for _ in range(max(4, (W * H) // 150)):
        bx, by = rng.randint(1, W - 2), rng.randint(1, H - 2)
        br = rng.randint(1, max(2, W // 10))
        for dy in range(-br, br + 1):
            for dx in range(-br, br + 1):
                if dx * dx + dy * dy <= br * br and rng.random() < 0.75:
                    x, y = bx + dx, by + dy
                    if 0 <= x < W and 0 <= y < H:
                        r, g, b, a = px[x, y]
                        if a > 0:
                            px[x, y] = (clamp(r * 0.38), clamp(g * 0.36), clamp(b * 0.34), a)
    # 3) rust streaks
    for _ in range(max(2, W // 10)):
        rx, ry = rng.randint(1, W - 2), rng.randint(1, H - 4)
        for k in range(rng.randint(2, 5)):
            y = ry + k
            if 0 <= rx < W and 0 <= y < H and px[rx, y][3] > 0:
                r, g, b, a = px[rx, y]
                px[rx, y] = (clamp(r * 0.5 + 80), clamp(g * 0.35 + 20), clamp(b * 0.3), a)
    # 4) heavy machines: a torn-open panel showing hazard stripes + dark interior
    if heavy:
        tw, th = rng.randint(W // 5, W // 3), rng.randint(H // 6, H // 4)
        tx0 = rng.randint(3, max(4, W - tw - 3))
        ty0 = rng.randint(3, max(4, H - th - 3))
        for y in range(ty0, ty0 + th):
            for x in range(tx0, tx0 + tw):
                if 0 <= x < W and 0 <= y < H and px[x, y][3] > 0:
                    if (x + y) % 4 < 2:
                        px[x, y] = (28, 28, 32, px[x, y][3])
                    else:
                        px[x, y] = (clamp(HAZ_Y[0] * 0.7), clamp(HAZ_Y[1] * 0.7), clamp(HAZ_Y[2] * 0.5), px[x, y][3])
        for x in range(tx0 - 1, tx0 + tw + 1):
            if 0 <= x < W and 0 <= ty0 - 1 < H and px[x, ty0 - 1][3] > 0:
                px[x, ty0 - 1] = (OUTLINE[0], OUTLINE[1], OUTLINE[2], 255)
    return out


def main():
    os.makedirs(OUT, exist_ok=True)

    img, nrm = make_shower()
    img.save(os.path.join(OUT, "ItmShower01.png"))
    nrm.save(os.path.join(OUT, "ItmShower01n.png"))
    img, nrm = make_shower_loose()
    img.save(os.path.join(OUT, "ItmShower01Loose.png"))
    nrm.save(os.path.join(OUT, "ItmShower01Loosen.png"))

    img, nrm = make_tank_small()
    img.save(os.path.join(OUT, "ItmWaterTankSmall.png"))
    nrm.save(os.path.join(OUT, "ItmWaterTankSmalln.png"))
    img, nrm = make_tank_small_loose()
    img.save(os.path.join(OUT, "ItmWaterTankSmallLoose.png"))
    nrm.save(os.path.join(OUT, "ItmWaterTankSmallLoosen.png"))

    # large tank: tone down the hand-edited art. Pristine sources live in
    # tools/source/ so reruns don't compound the desaturation.
    src = os.path.join(HERE, "source")
    desaturate_blues(os.path.join(src, "ItmWaterTankLarge.png")).save(
        os.path.join(OUT, "ItmWaterTankLarge.png"))
    # loose variant: core loose items always sit in the tan crate frame, so
    # composite the desaturated dome (a centred disc) onto the core crate.
    crate = Image.open(os.path.join(CORE, "ItmCanisterLH02Loose.png")).convert("RGBA")
    toned = desaturate_blues(os.path.join(src, "ItmWaterTankLargeLoose.png"))
    out = crate.copy()
    cx = cy = (toned.width - 1) / 2.0
    for y in range(toned.height):
        for x in range(toned.width):
            if math.hypot(x - cx, y - cy) <= 21.5:
                out.putpixel((x, y), toned.getpixel((x, y)))
    out.save(os.path.join(OUT, "ItmWaterTankLargeLoose.png"))
    # large tank normals: keep the core LH02 copies already in images/

    # Waste Water Tank: the large-tank shell recoloured to murky grey-green. Reuses the
    # large tank's normal maps (identical relief).
    relabel_wst(tint_waste(os.path.join(src, "ItmWaterTankLarge.png"))).save(
        os.path.join(OUT, "ItmWaterTankWaste.png"))
    Image.open(os.path.join(OUT, "ItmWaterTankLargen.png")).save(
        os.path.join(OUT, "ItmWaterTankWasten.png"))
    crate2 = Image.open(os.path.join(CORE, "ItmCanisterLH02Loose.png")).convert("RGBA")
    tw = tint_waste(os.path.join(src, "ItmWaterTankLargeLoose.png"))
    out2 = crate2.copy()
    cx = cy = (tw.width - 1) / 2.0
    for y in range(tw.height):
        for x in range(tw.width):
            if math.hypot(x - cx, y - cy) <= 21.5:
                out2.putpixel((x, y), tw.getpixel((x, y)))
    relabel_wst(out2).save(os.path.join(OUT, "ItmWaterTankWasteLoose.png"))
    Image.open(os.path.join(OUT, "ItmWaterTankLargeLoosen.png")).save(
        os.path.join(OUT, "ItmWaterTankWasteLoosen.png"))

    # Water Recycler (2x2) + damaged (reuses the functional normal) + loose crate.
    img, nrm = make_recycler()
    img.save(os.path.join(OUT, "ItmWaterRecycler.png"))
    nrm.save(os.path.join(OUT, "ItmWaterRecyclern.png"))
    make_recycler_dmg().save(os.path.join(OUT, "ItmWaterRecyclerDmg.png"))
    img, nrm = make_recycler_loose()
    img.save(os.path.join(OUT, "ItmWaterRecyclerLoose.png"))
    nrm.save(os.path.join(OUT, "ItmWaterRecyclerLoosen.png"))

    # Small Waste Water Tank (1x1). Generated AFTER the recycler on purpose: it draws from the
    # shared _rng, so placing it earlier would shift every later sprite's noise stream and churn
    # unrelated PNGs (e.g. the recycler) for no visual change.
    img, nrm = make_tank_waste_small()
    img.save(os.path.join(OUT, "ItmWaterTankWasteSmall.png"))
    nrm.save(os.path.join(OUT, "ItmWaterTankWasteSmalln.png"))
    img, nrm = make_tank_waste_small_loose()
    img.save(os.path.join(OUT, "ItmWaterTankWasteSmallLoose.png"))
    nrm.save(os.path.join(OUT, "ItmWaterTankWasteSmallLoosen.png"))

    # Medium Water Tank + Medium Waste Water Tank (2x2). Appended here for the same reason as the
    # small waste tank above: these draw from the shared _rng, so generating them earlier would
    # shift every later sprite's noise stream and churn unrelated PNGs for no visual change.
    for potable, stem in ((True, "ItmWaterTankMedium"), (False, "ItmWaterTankWasteMedium")):
        img, nrm = make_tank_medium(potable)
        img.save(os.path.join(OUT, stem + ".png"))
        nrm.save(os.path.join(OUT, stem + "n.png"))
        img, nrm = make_tank_medium_loose(potable)
        img.save(os.path.join(OUT, stem + "Loose.png"))
        nrm.save(os.path.join(OUT, stem + "Loosen.png"))

    # Water Filter: core LiOH cartridge art, tinted water-blue, with the core filter's
    # damaged normal map (relief reads fine for the reused shape).
    tint_blue(os.path.join(CORE, "ItmFilter01Full.png")).save(
        os.path.join(OUT, "ItmWaterFilterWater.png"))
    Image.open(os.path.join(CORE, "ItmFilter01Dmgn.png")).save(
        os.path.join(OUT, "ItmWaterFilterWatern.png"))

    # Damaged (worn) variants for every sprite - the strImgDamaged wear art the game blends
    # in as StatDamage rises. Naming convention: ItmXDmg / ItmXDmgLoose (Dmg before Loose).
    # (ItmWaterRecyclerDmg, the installed recycler's, is made by make_recycler_dmg above.)
    dmg_specs = [
        ("ItmShower01", "ItmShower01Dmg", False),
        ("ItmShower01Loose", "ItmShower01DmgLoose", False),
        ("ItmWaterTankSmall", "ItmWaterTankSmallDmg", False),
        ("ItmWaterTankSmallLoose", "ItmWaterTankSmallDmgLoose", False),
        ("ItmWaterTankLarge", "ItmWaterTankLargeDmg", False),
        ("ItmWaterTankLargeLoose", "ItmWaterTankLargeDmgLoose", False),
        ("ItmWaterTankWaste", "ItmWaterTankWasteDmg", False),
        ("ItmWaterTankWasteLoose", "ItmWaterTankWasteDmgLoose", False),
        ("ItmWaterTankWasteSmall", "ItmWaterTankWasteSmallDmg", False),
        ("ItmWaterTankWasteSmallLoose", "ItmWaterTankWasteSmallDmgLoose", False),
        ("ItmWaterTankMedium", "ItmWaterTankMediumDmg", False),
        ("ItmWaterTankMediumLoose", "ItmWaterTankMediumDmgLoose", False),
        ("ItmWaterTankWasteMedium", "ItmWaterTankWasteMediumDmg", False),
        ("ItmWaterTankWasteMediumLoose", "ItmWaterTankWasteMediumDmgLoose", False),
        ("ItmWaterRecyclerLoose", "ItmWaterRecyclerDmgLoose", True),
        ("ItmWaterFilterWater", "ItmWaterFilterWaterDmg", False),
    ]
    for base_name, dmg_name, heavy in dmg_specs:
        base = Image.open(os.path.join(OUT, base_name + ".png")).convert("RGBA")
        damage_overlay(base, heavy=heavy).save(os.path.join(OUT, dmg_name + ".png"))

    print("sprites written to", os.path.abspath(OUT))


if __name__ == "__main__":
    main()
