"""Bake the berry wardrobe's enamel, ceramic and lettering into Ui3DCore.

Run from the project with Python 3 + Pillow + numpy. Uses the shipped OFL
font. No runtime texture generation or changes to Board25D art.
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageColor, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[2] / "Assets/DressSort"
OUT = ROOT / "AtlasSources/Ui3D"
FONT = ROOT / "Resources/Fonts/UiFont.ttf"
S = 3


def xy(*values):
    return tuple(round(x * S) for x in values)


def blank(w, h):
    return Image.new("RGBA", xy(w, h))


def save(im, name):
    im.resize((im.width // S, im.height // S), Image.Resampling.LANCZOS).save(
        OUT / f"stage_{name}.png", optimize=True)


def gradient(size, stops):
    colors = np.array([ImageColor.getrgb("#" + x) for x in stops.split()])
    y = np.linspace(0, len(colors) - 1, size[1])
    strip = np.stack([np.interp(y, np.arange(len(c)), c) for c in colors.T], 1)
    return Image.fromarray(strip.astype("uint8")[:, None]).resize(size)


def bevel(im, inset, top, bottom, radius, colors, oval=False):
    w, h = im.width - 2 * inset * S, im.height - (top + bottom) * S
    mask = Image.new("L", (w, h))
    draw = ImageDraw.Draw(mask)
    bounds = (0, 0, w - 1, h - 1)
    if oval:
        draw.ellipse(bounds, fill=255)
    else:
        draw.rounded_rectangle(bounds, S * radius, fill=255)
    surface = gradient(mask.size, colors)
    im.paste(surface, xy(inset, top), mask)


def studio():
    y, x = np.mgrid[0:768, 0:480]
    light = np.exp(-((x - 200) / 318)**2 - ((y - 240) / 490)**2)
    bounce = np.exp(-((x - 350) / 230)**2 - ((y - 840) / 190)**2)
    bg = [48, 34, 64] + light[..., None] * [60, 50, 54] + bounce[..., None] * [53, 28, 34]
    Image.fromarray(bg.astype("uint8")).save(OUT / "stage_bg.png")
    im = blank(680, 920)
    bevel(im, 0, 0, 0, 43, "21172e 69465b e2a687")
    bevel(im, 2, 2, 3, 41, "241830 372440 2f1e36")
    bevel(im, 4, 9, 5, 39, "281e35 41334f 463757 382c49 292337")
    save(im, "well")
    im = blank(1000, 38)
    bevel(im, 0, 0, 0, 19, "613948 3d2339 32172a")
    bevel(im, 4, 2, 7, 15, "af6c52 ffd896 fff7cf eab27a b87251 925041")
    save(im, "rail")
    im = blank(96, 96)
    bevel(im, 1, 2, 0, 44, "31213a 191d35")
    bevel(im, 4, 3, 8, 42, "b8824f ffe7aa fffff1 f5c175 9c573c")
    bevel(im, 18, 16, 20, 30, "93553a f0c079 fff4c9")
    bevel(im, 21, 20, 25, 26, "371e39 6c4155")
    bevel(im, 33, 0, 39, 14, "68434c fbe3a0 fff4cf d68848 72423c")
    save(im, "pin")
    im = blank(400, 100)
    bevel(im, 0, 6, 0, 0, "803e4e 391e35", True)
    bevel(im, 3, 4, 9, 0, "ffedd4 c27078 89455b f0b688", True)
    bevel(im, 3, 0, 22, 0, "efa76d fff5bb fdd192", True)
    bevel(im, 8, 3, 27, 0, "86435b b76576 ed9f97", True)
    save(im, "stand")
    im = blank(256, 256)
    bevel(im, 0, 0, 0, 78, "271732 382139 221528")
    bevel(im, 4, 3, 6, 76, "ffd9aa b88174 815c68 c39085")
    bevel(im, 7, 6, 11, 73, "24182f 362337 513348")
    save(im, "inset")
    im = blank(288, 264)
    bevel(im, 0, 0, 0, 89, "78425b 4d2841 2d1c35")
    bevel(im, 4, 2, 7, 86, "f9c8b0 bc7a77 a46068")
    bevel(im, 5, 1, 14, 84, "fff4da f9d4b6 d69884")
    bevel(im, 5, 0, 33, 79, "fff3de fffdec f7c798")
    bevel(im, 11, 8, 39, 75, "ffe3be fff8e8 fff5e0 f6d2b6")
    ImageDraw.Draw(im).arc(xy(16, 14, 150, 144), 197, 261, "white", width=10)
    save(im, "key")
    im = blank(96, 96)
    bevel(im, 0, 0, 0, 0, "762747 5e2341", True)
    bevel(im, 4, 3, 7, 0, "ffb5bf ff6788 f43468 c72859", True)
    save(im, "count")
    im = blank(112, 112)
    bevel(im, 0, 1, 0, 0, "285766 142f47", True)
    bevel(im, 4, 3, 7, 0, "beffdc 69e9bc 22bd9a 09987c", True)
    d = ImageDraw.Draw(im)
    for offset, color in [(5, "#12836f"), (0, "#ffffed")]:
        d.line(xy(28, 53 + offset, 48, 72 + offset, 85, 33 + offset),
               color, width=14 * S, joint="curve")
    save(im, "done")
    im = blank(208, 640)
    bevel(im, 0, 0, 0, 68, "181e40 272b4e 131a38")
    bevel(im, 4, 3, 10, 66, "c6cdec 8b95ce 63709f")
    bevel(im, 9, 9, 19, 61, "7f8dc7 5b6698 515784 40486e")
    d = ImageDraw.Draw(im)
    for x in (22, 186):
        for y in range(68, 568, 20):
            d.line(xy(x, y, x, y+10), "#a8afd9", width=2*S)
    d.line(xy(104, 11, 104, 619), "#363f6f", width=9*S)
    d.line(xy(100, 12, 100, 619), "#a3b4dc", width=3*S)
    d.rounded_rectangle(xy(93, 21, 115, 64), radius=8*S, fill="#ffdb98", outline="#865e45", width=2*S)
    save(im, "cover")
    im = blank(160, 160)
    ImageDraw.Draw(im).ellipse(xy(23, 24, 137, 136), fill=(8, 9, 38, 185))
    save(im.filter(ImageFilter.GaussianBlur(S * 12)), "shade")
    im = blank(144, 144)
    points = [(72, 2), (82, 53), (94, 64), (130, 72), (94, 80), (82, 91)]
    path = points + [(144 - x, 144 - y) for x, y in points]
    ImageDraw.Draw(im).polygon([xy(*p) for p in path], "#ffdc98")
    aura = im.filter(ImageFilter.GaussianBlur(S * 8))
    ImageDraw.Draw(aura).polygon([xy(*p) for p in path], "#fffeee")
    save(aura, "spark")


def accessories():
    # A short stitched garment pouch with a scallop flap and a brass snap.
    im = blank(204, 242)
    bevel(im, 3, 14, 0, 44, "1b142d 241329")
    bevel(im, 5, 11, 7, 43, "ecc197 c18376 8e525f")
    bevel(im, 9, 15, 13, 41, "825268 68405d 7b4d66")
    d = ImageDraw.Draw(im)
    d.rounded_rectangle(xy(16, 28, 188, 221), 31*S, outline="#cc8890", width=2*S)
    for x in range(43, 167, 13):
        d.line(xy(x, 214, x+5, 214), "#ffcfab", width=S*2)
    for y, color in [(6, "#51334a"), (2, "#ffce9e"), (0, "#b46775")]:
        d.rounded_rectangle(xy(4, 6+y, 200, 59+y), 23*S, fill=color)
        d.ellipse(xy(68, 20+y, 136, 76+y), fill=color)
    d.arc(xy(12, 13, 192, 69), 188, 350, "#fac3ab", width=2*S)
    for r, y, color in [(14, 57, "#774349"), (12, 54, "#ffc477"), (7, 51, "#fff3c4")]:
        d.ellipse(xy(102-r, y-r, 102+r, y+r), fill=color)
    save(im, "pouch")
    im = blank(100, 58)
    d = ImageDraw.Draw(im)
    for y, color, width in [(7, "#502643", 17), (3, "#f3a04f", 15), (0, "#fff2bd", 11)]:
        d.line(xy(10, 9+y, 50, 39+y, 90, 9+y), color, width=width*S, joint="curve")
    save(im, "arrow")
    im = blank(112, 98)
    d = ImageDraw.Draw(im)
    for offset, color, width in [(3, "#4d293a", 9),(0, "#e6a771", 7),(-1, "#fff1b9", 3)]:
        d.line(xy(56, 2, 56, 59+offset), color, width=width*S)
        d.line(xy(7, 90+offset, 56, 55+offset, 105, 90+offset), color, width=width*S, joint="curve")
    save(im, "hanger")


def lettering(word, name, rim, depth, tint):
    font = ImageFont.truetype(str(FONT), 132 * S)
    im = blank(132 * len(word) + 60, 220)
    for y, stroke, color in [(15, 19, "171a3a"), (11, 17, depth),
                              (3, 16, rim), (0, 12, depth), (0, 9, rim),
                              (5, 3, depth), (0, 0, "ffffff")]:
        mask = Image.new("L", im.size)
        draw = ImageDraw.Draw(mask)
        for i, ch in enumerate(word):
            arch = 1 - ((i + .5) * 2 / len(word) - 1)**2
            draw.text(xy(96 + 132 * i, 109 + y - 11 * arch), ch, font=font,
                      fill=255, anchor="mm", stroke_width=stroke * S)
        surface = gradient(im.size, "ffffff ffffff ffffff " + tint if not stroke else color)
        im.paste(surface, (0, 0), mask)
    save(im, name)


if __name__ == "__main__":
    studio()
    accessories()
    lettering("好看！", "nice", "32bbff", "004693", "7de9ff")
    lettering("精彩！", "great", "42e5c4", "076877", "84ffdb")
    lettering("太好了！", "super", "ffb329", "b44419", "ffdd6b")
    lettering("完美！", "perfect", "ff729a", "962158", "ffbfde")
    lettering("整理完成！", "clear", "ffbe38", "a24526", "ffe06a")
