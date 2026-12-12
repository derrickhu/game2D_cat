#!/usr/bin/env python3
"""Wave-2 parametric dress textures (system Python + PIL, no Blender).

Generates crisp, near-white neutral 6-slot textures for the 6 rebuilt Wave-2 silhouettes so that
DressComicToon `_UseMaskTint = 1` (R=_Color, G=_TrimColor, B=_AccentColor) tints them cleanly:

  Assets/DressSort/ArtCdn/Dresses/<id>/<id>_albedo.png   (1024x1024 RGBA, Alpha = 255 everywhere)

It also stamps the shared FIXED-COLOUR SWATCH STRIP (v in [0.446, 0.474], hidden under the waist sash)
into every texture, including all 7 Resources/Dress3D/Textures/tpl_base_*.png, so G-zone details
(gold clasps/buttons, pearls, embroidery blossoms + leaves) keep their exact colour under any tint and
under any texture swap.

Usage:
  /usr/bin/python3 Tools/ai3d/gen_wave2_textures.py
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Dict, Tuple

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
TEX_DIR = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D" / "Textures"
ARTCDN_DRESSES = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Dresses"

S = 2048
OUT = 1024
RGB = Tuple[int, int, int]

# Identical to build_route2_dresses.py
SLOTS = {
    "skirt":     (0.02, 0.02, 0.98, 0.44),
    "bodice":    (0.02, 0.48, 0.52, 0.72),
    "collar":    (0.56, 0.48, 0.98, 0.72),
    "sleeve":    (0.02, 0.76, 0.44, 0.98),
    "bow":       (0.48, 0.76, 0.74, 0.98),
    "petticoat": (0.78, 0.76, 0.98, 0.98),
}

# ---------------------------------------------------------------------------
# Shared fixed-colour swatch strip contract (also imported by build_wave2_dresses.py)
# ---------------------------------------------------------------------------
SWATCH_V0, SWATCH_V1 = 0.446, 0.474
SWATCH_V = 0.460
SWATCH_U0, SWATCH_DU = 0.02, 0.05
SWATCHES: Dict[str, RGB] = {
    "gold":        (238, 196, 102),
    "gold_deep":   (204, 150, 66),
    "pearl":       (253, 250, 244),
    "blossom":     (247, 176, 196),
    "blossom_deep": (226, 106, 140),
    "blossom_core": (252, 214, 118),
    "leaf":        (142, 190, 142),
    "cream":       (255, 246, 226),
    "rose":        (238, 132, 160),
    "ink":         (96, 58, 66),
}
SWATCH_ORDER = list(SWATCHES.keys())


def swatch_uv(name: str) -> Tuple[float, float]:
    i = SWATCH_ORDER.index(name)
    return (SWATCH_U0 + SWATCH_DU * (i + 0.5), SWATCH_V)


def stamp_swatches(img: Image.Image) -> None:
    w, h = img.size
    d = ImageDraw.Draw(img)
    y0 = int(round((1.0 - SWATCH_V1) * h))
    y1 = int(round((1.0 - SWATCH_V0) * h))
    for i, name in enumerate(SWATCH_ORDER):
        x0 = int(round((SWATCH_U0 + SWATCH_DU * i) * w))
        x1 = int(round((SWATCH_U0 + SWATCH_DU * (i + 1)) * w)) - 1
        d.rectangle((x0, y0, x1, y1), fill=SWATCHES[name])


# ---------------------------------------------------------------------------
# Drawing helpers (2048 supersampled, LANCZOS down to 1024)
# ---------------------------------------------------------------------------
def uv_box(name: str, bleed: float = 0.014) -> Tuple[int, int, int, int]:
    u0, v0, u1, v1 = SLOTS[name]
    return (
        max(0, int(round((u0 - bleed) * S))),
        max(0, int(round((1.0 - (v1 + bleed)) * S))),
        min(S, int(round((u1 + bleed) * S))),
        min(S, int(round((1.0 - (v0 - bleed)) * S))),
    )


def uv_inner(name: str) -> Tuple[int, int, int, int]:
    return uv_box(name, bleed=0.0)


def mix(a: RGB, b: RGB, t: float) -> RGB:
    t = max(0.0, min(1.0, t))
    return tuple(int(round(a[k] + (b[k] - a[k]) * t)) for k in range(3))  # type: ignore[return-value]


def vgrad(img: Image.Image, box, top: RGB, bot: RGB) -> None:
    x0, y0, x1, y1 = box
    d = ImageDraw.Draw(img)
    h = max(1, y1 - y0)
    for y in range(y0, y1):
        d.line([(x0, y), (x1, y)], fill=mix(top, bot, (y - y0) / float(h)))


def overlay(img: Image.Image, box, ov: Image.Image) -> None:
    x0, y0, _, _ = box
    base = img.crop(box).convert("RGBA")
    img.paste(Image.alpha_composite(base, ov).convert("RGB"), (x0, y0))


# Neutral fabric palette (tinted at runtime by _Color)
FAB_TOP: RGB = (247, 245, 249)
FAB_BOT: RGB = (226, 222, 233)
FAB_INK: RGB = (150, 140, 158)    # comic fold lines -> darker shade of the tint
FAB_SHADE: RGB = (196, 188, 206)
TRIM_TOP: RGB = (255, 254, 253)
TRIM_BOT: RGB = (238, 236, 238)
TRIM_INK: RGB = (176, 168, 178)


def pleats(img: Image.Image, box, n: int, strength: float = 0.22, ink: bool = True, box_pleat: bool = False) -> None:
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    step = w / float(n)
    for i in range(n + 1):
        cx = int(round(i * step))
        rad = int(step * (0.12 if box_pleat else 0.26))
        for dx in range(-rad, rad + 1):
            t = 1.0 - abs(dx) / max(rad, 1.0)
            a = int(255 * strength * t * t)
            if a > 2:
                d.line([(cx + dx, int(h * 0.06)), (cx + dx, h)], fill=(*FAB_SHADE, a))
        hx = int(round((i + 0.5) * step))
        rh = int(step * 0.16)
        for dx in range(-rh, rh + 1):
            t = 1.0 - abs(dx) / max(rh, 1.0)
            a = int(255 * strength * 0.5 * t)
            if a > 2:
                d.line([(hx + dx, int(h * 0.10)), (hx + dx, int(h * 0.94))], fill=(255, 255, 255, a))
        if ink:
            y_start = int(h * (0.06 if box_pleat else 0.34))
            d.line([(cx, y_start), (cx, h)], fill=(*FAB_INK, 120 if box_pleat else 90), width=5 if box_pleat else 4)
    overlay(img, box, ov)


def hem_ink(img: Image.Image, box, rows=(10,), col: RGB = FAB_INK, width: int = 7) -> None:
    x0, _, x1, y1 = box
    d = ImageDraw.Draw(img)
    for off in rows:
        d.line([(x0, y1 - off), (x1, y1 - off)], fill=col, width=width)


def lace_scallop(img: Image.Image, box, waves: int, height: int, eyelets: bool = True) -> None:
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(ov)
    step = w / float(waves)
    base_y = h - height
    for i in range(waves):
        cx = int((i + 0.5) * step)
        r = int(step * 0.48)
        d.ellipse((cx - r, base_y - r // 2, cx + r, base_y + r), outline=(*TRIM_INK, 255), width=4)
        if eyelets:
            d.ellipse((cx - 8, base_y + 6, cx + 8, base_y + 22), fill=(*TRIM_INK, 200))
    d.line([(0, h - 8), (w, h - 8)], fill=(*TRIM_INK, 255), width=6)
    overlay(img, box, ov)


def eyelet_row(img: Image.Image, box, y_frac: float, gap: int = 40, r: int = 8, col: RGB = TRIM_INK) -> None:
    x0, y0, x1, y1 = box
    d = ImageDraw.Draw(img)
    cy = y0 + int((y1 - y0) * y_frac)
    for cx in range(x0 + gap // 2, x1, gap):
        d.ellipse((cx - r, cy - r, cx + r, cy + r), outline=col, width=3)


def gather_lines(img: Image.Image, box, n: int, top: bool = True, bottom: bool = True) -> None:
    """Puff-sleeve gathering creases near the seam and the cuff."""
    x0, y0, x1, y1 = box
    d = ImageDraw.Draw(img)
    h = y1 - y0
    step = (x1 - x0) / float(n)
    for i in range(n):
        cx = int(x0 + (i + 0.5) * step)
        if top:
            d.line([(cx, y0), (cx, y0 + int(h * 0.22))], fill=FAB_INK, width=4)
        if bottom:
            d.line([(cx, y1 - int(h * 0.42)), (cx, y1 - int(h * 0.30))], fill=FAB_INK, width=4)


def neutral_base() -> Image.Image:
    img = Image.new("RGB", (S, S), (236, 233, 240))
    for slot in ("skirt", "bodice", "sleeve"):
        vgrad(img, uv_box(slot), FAB_TOP, FAB_BOT)
    for slot in ("collar", "petticoat"):
        vgrad(img, uv_box(slot), TRIM_TOP, TRIM_BOT)
    vgrad(img, uv_box("bow"), (252, 251, 252), (232, 229, 236))
    d = ImageDraw.Draw(img)
    bb = uv_inner("bow")
    d.line([(bb[0], bb[1] + 20), (bb[2], bb[1] + 20)], fill=(255, 255, 255), width=8)
    d.line([(bb[0], bb[3] - 20), (bb[2], bb[3] - 20)], fill=(212, 206, 218), width=8)
    return img


def cuff_band(img: Image.Image, cuff_h: int = 84) -> None:
    """Sleeve slot bottom band (the rolled cuff samples UV_PETTICOAT; this keeps the sleeve-body hem line crisp)."""
    sb, si = uv_box("sleeve"), uv_inner("sleeve")
    d = ImageDraw.Draw(img)
    d.line([(sb[0], si[3] - 14), (sb[2], si[3] - 14)], fill=FAB_INK, width=7)


def save(img: Image.Image, out_path: Path) -> None:
    out = img.resize((OUT, OUT), Image.Resampling.LANCZOS)
    stamp_swatches(out)
    rgba = out.convert("RGBA")
    out_path.parent.mkdir(parents=True, exist_ok=True)
    rgba.save(out_path, "PNG", optimize=True)
    print(f"🎨 {out_path.relative_to(ROOT)} ({out_path.stat().st_size // 1024} KB)")


# ---------------------------------------------------------------------------
# Six silhouettes
# ---------------------------------------------------------------------------
def tex_lolita_bell() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    bb = uv_inner("bodice")
    bcx, bh = (bb[0] + bb[2]) // 2, bb[3] - bb[1]
    # Princess seams on the bodice
    for sx in (-0.30, 0.30):
        x = bcx + int((bb[2] - bb[0]) * sx * 0.5)
        d.line([(x, bb[1] + int(bh * 0.18)), (x, bb[3])], fill=FAB_INK, width=4)
    sk = uv_inner("skirt")
    pleats(img, sk, 18, strength=0.20)
    # Two tuck lines across the bell
    for f in (0.34, 0.56):
        y = sk[1] + int((sk[3] - sk[1]) * f)
        d.line([(sk[0], y), (sk[2], y)], fill=FAB_INK, width=5)
        d.line([(sk[0], y + 12), (sk[2], y + 12)], fill=(255, 255, 255), width=4)
    hem_ink(img, sk, rows=(12,))
    gather_lines(img, uv_inner("sleeve"), 12)
    cuff_band(img)
    # Collar slot = eyelet lace (lolita wave collar + corset front panel)
    cb = uv_inner("collar")
    eyelet_row(img, cb, 0.80, gap=44, r=9)
    eyelet_row(img, cb, 0.62, gap=44, r=6)
    lace_scallop(img, cb, waves=14, height=40)
    lace_scallop(img, uv_inner("petticoat"), waves=10, height=46)
    return img


def tex_pinafore_jumper() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    # Neutral woven plaid on jumper (bib/straps = bodice slot, skirt)
    for slot, cell in (("bodice", 92), ("skirt", 108)):
        box = uv_box(slot)
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        bw = int(cell * 0.36)
        for x in range(0, w, cell):
            od.rectangle((x, 0, x + bw, h), fill=(*FAB_SHADE, 110))
            od.line([(x + bw + cell // 4, 0), (x + bw + cell // 4, h)], fill=(255, 255, 255, 190), width=5)
        for y in range(0, h, cell):
            od.rectangle((0, y, w, y + bw), fill=(*FAB_SHADE, 90))
            od.line([(0, y + bw + cell // 4), (w, y + bw + cell // 4)], fill=(255, 255, 255, 170), width=5)
        overlay(img, box, ov)
    sk = uv_inner("skirt")
    pleats(img, sk, 12, strength=0.20)
    hem_ink(img, sk, rows=(12,))
    # Top-stitching along the bib edge
    bb = uv_inner("bodice")
    for x in range(bb[0] + 20, bb[2] - 20, 30):
        d.line([(x, bb[1] + 36), (x + 15, bb[1] + 36)], fill=(255, 255, 255), width=5)
    # Blouse (collar slot = blouse body + Peter Pan collar; sleeve slot = white blouse sleeves)
    cb = uv_inner("collar")
    for cx in range(cb[0] + 40, cb[2] - 20, 36):
        d.line([(cx, cb[1] + 28), (cx, cb[1] + int((cb[3] - cb[1]) * 0.55))], fill=(226, 222, 228), width=3)
    eyelet_row(img, cb, 0.84, gap=46, r=7)
    vgrad(img, uv_box("sleeve"), TRIM_TOP, TRIM_BOT)
    sv = uv_inner("sleeve")
    step = (sv[2] - sv[0]) / 12.0
    for i in range(12):
        cx = int(sv[0] + (i + 0.5) * step)
        d.line([(cx, sv[1]), (cx, sv[1] + int((sv[3] - sv[1]) * 0.22))], fill=TRIM_INK, width=3)
    lace_scallop(img, uv_inner("petticoat"), waves=10, height=40)
    return img


def tex_tennis_pleat() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    sk = uv_inner("skirt")
    pleats(img, sk, 18, strength=0.26, box_pleat=True)
    hem_ink(img, sk, rows=(10,))
    bb = uv_inner("bodice")
    bcx = (bb[0] + bb[2]) // 2
    d.line([(bcx, bb[1] + int((bb[3] - bb[1]) * 0.42)), (bcx, bb[3])], fill=FAB_INK, width=4)
    sv = uv_inner("sleeve")
    cuff_band(img)
    # Collar slot: crisp clean white sailor collar
    cb = uv_inner("collar")
    d.line([(cb[0], cb[3] - 12), (cb[2], cb[3] - 12)], fill=TRIM_INK, width=6)
    lace_scallop(img, uv_inner("petticoat"), waves=12, height=30, eyelets=False)
    return img


def tex_princess_gown() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    sk = uv_box("skirt")
    # Soft quilted diamond lattice on the overskirt + satin sheen
    x0, y0, x1, y1 = sk
    w, h = x1 - x0, y1 - y0
    ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    od = ImageDraw.Draw(ov)
    step = 120
    for off in range(-h, w + h, step):
        od.line([(off, 0), (off + h, h)], fill=(*FAB_SHADE, 120), width=4)
        od.line([(off, h), (off + h, 0)], fill=(*FAB_SHADE, 120), width=4)
    for off in range(-h + step // 2, w + h, step):
        for k in range(0, h, step):
            pass
    overlay(img, sk, ov)
    pleats(img, uv_inner("skirt"), 10, strength=0.18, ink=False)
    hem_ink(img, uv_inner("skirt"), rows=(10,))
    # Sweetheart neckline seam on the bodice
    bb = uv_inner("bodice")
    bcx, bw = (bb[0] + bb[2]) // 2, bb[2] - bb[0]
    for s in (-1, 1):
        d.arc((bcx + (0 if s > 0 else -int(bw * 0.24)), bb[1] + 8, bcx + (int(bw * 0.24) if s > 0 else 0), bb[1] + 120),
              180, 360, fill=FAB_INK, width=5)
    gather_lines(img, uv_inner("sleeve"), 14)
    cuff_band(img)
    lace_scallop(img, uv_inner("petticoat"), waves=12, height=44)
    eyelet_row(img, uv_inner("collar"), 0.78, gap=48, r=7)
    return img


def tex_winter_cape() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    # Velvet: soft broad folds, minimal ink
    pleats(img, uv_inner("skirt"), 10, strength=0.24, ink=False)
    sk = uv_inner("skirt")
    for i in range(10):
        cx = int(sk[0] + (i + 0.0) * (sk[2] - sk[0]) / 10.0)
        d.line([(cx, sk[1] + int((sk[3] - sk[1]) * 0.45)), (cx, sk[3])], fill=FAB_INK, width=3)
    sv = uv_inner("sleeve")
    cuff_band(img)
    # Cape lives in the bodice slot top-half: a few soft drape lines
    bb = uv_inner("bodice")
    for i in range(7):
        x = int(bb[0] + (i + 0.5) * (bb[2] - bb[0]) / 7.0)
        d.line([(x, bb[1] + int((bb[3] - bb[1]) * 0.30)), (x, bb[3])], fill=FAB_SHADE, width=5)
    # Fur (collar + petticoat slots): fluffy speckled dabs
    import random
    rnd = random.Random(7)
    for slot in ("collar", "petticoat"):
        box = uv_box(slot)
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        for _ in range(int(w * h / 900)):
            px, py = rnd.randint(0, w), rnd.randint(0, h)
            r = rnd.randint(6, 13)
            shade = rnd.choice([(228, 226, 232, 120), (255, 255, 255, 170), (238, 236, 240, 140)])
            od.ellipse((px - r, py - r, px + r, py + r), fill=shade)
        overlay(img, box, ov)
    return img


def tex_cheongsam_silk() -> Image.Image:
    img = neutral_base()
    d = ImageDraw.Draw(img)
    # Silk: diagonal sheen bands + delicate tone-on-tone auspicious-cloud linework
    for slot in ("skirt", "bodice", "sleeve"):
        box = uv_box(slot)
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        for off in range(-h, w + h, 220):
            od.line([(off, 0), (off + h, h)], fill=(255, 255, 255, 110), width=26)
        for gx in range(80, w, 260):
            for gy in range(90, h, 230):
                ox = gx + (130 if (gy // 230) % 2 else 0)
                for k in range(3):
                    r = 16 + k * 12
                    od.arc((ox - r, gy - r, ox + r, gy + r), 200, 340, fill=(*FAB_SHADE, 150), width=3)
        overlay(img, box, ov)
    sk = uv_inner("skirt")
    pleats(img, sk, 12, strength=0.14, ink=False)
    # Fine double piping along the hem, sleeve hem and the diagonal front opening
    hem_ink(img, sk, rows=(12, 30), width=5)
    sv = uv_inner("sleeve")
    d.line([(sv[0], sv[3] - 14), (sv[2], sv[3] - 14)], fill=FAB_INK, width=5)
    d.line([(sv[0], sv[3] - 30), (sv[2], sv[3] - 30)], fill=FAB_INK, width=4)
    bb = uv_inner("bodice")
    bw, bh = bb[2] - bb[0], bb[3] - bb[1]
    d.arc((bb[0] + int(bw * 0.30), bb[1] - int(bh * 0.40), bb[0] + int(bw * 0.95), bb[1] + int(bh * 0.80)), 90, 180, fill=FAB_INK, width=6)
    # Collar slot: ivory stand-collar rim + cuffs
    cb = uv_inner("collar")
    d.line([(cb[0], cb[1] + 14), (cb[2], cb[1] + 14)], fill=TRIM_INK, width=5)
    lace_scallop(img, uv_inner("petticoat"), waves=10, height=30, eyelets=False)
    return img


TEXTURES = {
    "dress_lolita_bell": tex_lolita_bell,
    "dress_pinafore_jumper": tex_pinafore_jumper,
    "dress_tennis_pleat": tex_tennis_pleat,
    "dress_princess_gown": tex_princess_gown,
    "dress_winter_cape": tex_winter_cape,
    "dress_cheongsam_silk": tex_cheongsam_silk,
}


def main() -> None:
    for did, fn in TEXTURES.items():
        save(fn(), ARTCDN_DRESSES / did / f"{did}_albedo.png")
    # Stamp the shared swatch strip into all starter tpl_base_* (safe: strip is hidden under the waist sash)
    for p in sorted(TEX_DIR.glob("tpl_base_*.png")):
        im = Image.open(p).convert("RGB")
        stamp_swatches(im)
        im.save(p, "PNG", optimize=True)
        print(f"🧷 swatch strip stamped -> {p.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
