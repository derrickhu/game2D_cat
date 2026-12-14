#!/usr/bin/env python3
"""Process Scheme A (Sunlit Peach-Cream & Mint Atelier) Phase 1 UI & Stage sprites.

Extracts clean, halo-free RGBA sprites from the 4 verified Scheme A generated sheets:
  1. sunlit_home_room_*.jpg          -> lobby_room.png, lobby_day.png (1080x1920)
  2. sunlit_game_stage_bg_v2_*.jpg   -> sunlit_game_top.png, sunlit_mint_wall.png, sunlit_oak_floor.png, berry_bg.png
  3. sunlit_cabinet_sheet_*.jpg      -> berry_well.png, atelier_rail.png, berry_hanger.png, berry_stand.png
  4. sunlit_ui_boosters_sheet_*.jpg  -> soft_blue.png, sunlit_level_plaque.png, soft_counter.png,
                                        soft_bar_lime.png, lobby_lime.png, soft_bar_rose.png, lobby_pink.png,
                                        lobby_ink.png, berry_swap.png, berry_undo.png, berry_shuffle.png
  5. Crisp glossy sunlit_heart_bubble.png + sunlit_badge_coral.png + sunlit_pill_plum.png

Outputs a dark-gray QC contact sheet at tmp/sunlit_kit_qc.png for visual inspection.
"""
from __future__ import annotations

import math
import subprocess
import tempfile
from pathlib import Path
from typing import Dict, Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
ART_DIR = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")
UI3D_DIR = ROOT / "Assets" / "DressSort" / "AtlasSources" / "Ui3D"
TMP_DIR = ROOT / "tmp"
TMP_DIR.mkdir(parents=True, exist_ok=True)
REMBG_BIN = "/Users/rosa/Library/Python/3.9/bin/rembg"

HOME_ROOM_SRC = ART_DIR / "sunlit_home_room_1797235370383.jpg"
GAME_BG_SRC = ART_DIR / "sunlit_game_stage_bg_v2_1797235432798.jpg"
CABINET_SHEET_SRC = ART_DIR / "sunlit_cabinet_sheet_1797235370001.jpg"
UI_SHEET_SRC = ART_DIR / "sunlit_ui_boosters_sheet_1797235378277.jpg"


def remove_magenta_chroma(img: Image.Image) -> Image.Image:
    """Clean chroma-key extraction for pure #FF00FF magenta studio sheets with spill removal."""
    rgb = np.asarray(img.convert("RGB"), dtype=np.float32)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]

    # Magenta excess: high R & B relative to G
    min_rb = np.minimum(r, b)
    mag_excess = min_rb - g
    rb_diff = np.abs(r - b)

    # Pure magenta bg has mag_excess ~ 255 and rb_diff ~ 0; wood/gold/mint/white have mag_excess <= 35
    is_bg_score = mag_excess - rb_diff * 0.45

    # Flood-fill outer background so no interior pixel can ever be punched through
    h, w = r.shape
    seed_mask = is_bg_score > 72.0
    visited = np.zeros((h, w), dtype=bool)
    from collections import deque
    q = deque()
    for x in range(w):
        if seed_mask[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if seed_mask[h - 1, x]:
            visited[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if seed_mask[y, 0]:
            visited[y, 0] = True
            q.append((y, 0))
        if seed_mask[y, w - 1]:
            visited[y, w - 1] = True
            q.append((y, w - 1))

    # Also allow interior holes (like inside hanger hook) only if clearly pure magenta (>150)
    while q:
        cy, cx = q.popleft()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and seed_mask[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    # Include pure interior magenta holes (e.g., closed loops if any)
    bg_hard = visited | (is_bg_score > 165.0)

    # Dilate bg_hard slightly to find edge transition band (4px) for smooth anti-aliased alpha & spill removal
    bg_img = Image.fromarray((bg_hard.astype(np.uint8) * 255), mode="L")
    bg_near = np.asarray(bg_img.filter(ImageFilter.MaxFilter(9)), dtype=np.uint8) > 0
    fg_near = np.asarray(bg_img.filter(ImageFilter.MinFilter(3)), dtype=np.uint8) == 0
    edge_band = bg_near & fg_near

    alpha = np.where(bg_hard, 0.0, 255.0).astype(np.float32)
    # Soft feathered alpha in edge_band based on is_bg_score in [18..120]
    t = np.clip((is_bg_score - 14.0) / (115.0 - 14.0), 0.0, 1.0)
    edge_alpha = (1.0 - t) * 255.0
    alpha = np.where(edge_band, np.minimum(alpha, edge_alpha), alpha)

    # Spill suppression along edge_band (and slight outer fringe): clamp magenta excess
    out_rgb = rgb.copy()
    spill_zone = np.asarray(bg_img.filter(ImageFilter.MaxFilter(11)), dtype=np.uint8) > 0
    # Un-premultiply magenta contribution on semi-transparent pixels
    a_norm = np.clip(alpha / 255.0, 0.0, 1.0)
    semi = spill_zone & (a_norm > 0.02) & (a_norm < 0.99)
    # Solve C_obs = a * C_fg + (1 - a) * [255, 0, 255] => C_fg = (C_obs - (1-a)*M) / a
    safe_a = np.maximum(a_norm, 0.22)
    un_r = np.clip((r - (1.0 - a_norm) * 255.0) / safe_a, 0.0, 255.0)
    un_g = np.clip(g / safe_a, 0.0, 255.0)
    un_b = np.clip((b - (1.0 - a_norm) * 255.0) / safe_a, 0.0, 255.0)
    out_rgb[..., 0] = np.where(semi, un_r, out_rgb[..., 0])
    out_rgb[..., 1] = np.where(semi, un_g, out_rgb[..., 1])
    out_rgb[..., 2] = np.where(semi, un_b, out_rgb[..., 2])

    # Extra spill clamp for any remaining pink cast near border
    r2, g2, b2 = out_rgb[..., 0], out_rgb[..., 1], out_rgb[..., 2]
    excess2 = np.maximum(0.0, np.minimum(r2, b2) - g2 - 12.0)
    out_rgb[..., 0] = np.where(spill_zone, np.clip(r2 - excess2 * 0.75, 0, 255), r2)
    out_rgb[..., 2] = np.where(spill_zone, np.clip(b2 - excess2 * 0.75, 0, 255), b2)

    # Zero RGB where alpha < 8
    alpha = np.where(alpha < 10.0, 0.0, alpha)
    out = np.dstack([out_rgb, alpha]).astype(np.uint8)
    return Image.fromarray(out, mode="RGBA")


def remove_white_studio(img: Image.Image, tag: str, punch_interior_white: bool = False) -> Image.Image:
    """Crisp flood-fill white-studio extraction with anti-aliased white un-premultiplication.

    Never punches holes inside cream-ivory button interiors, and preserves tiny floating
    golden stars around the magic wand.
    """
    from collections import deque
    rgb = np.asarray(img.convert("RGB"), dtype=np.float32)
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    h, w = r.shape

    # White background score: high min channel and very low saturation (neutral white)
    min_c = np.minimum(np.minimum(r, g), b)
    max_c = np.maximum(np.maximum(r, g), b)
    sat = max_c - min_c
    # Pure white background + subtle neutral drop shadow has min_c >= 232 and sat <= 14
    # (Cream buttons have warm yellow tint sat >= 18 and golden/mint/coral rims!)
    bg_candidate = (min_c >= 232.0) & (sat <= 15.0)

    visited = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        if bg_candidate[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if bg_candidate[h - 1, x]:
            visited[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if bg_candidate[y, 0]:
            visited[y, 0] = True
            q.append((y, 0))
        if bg_candidate[y, w - 1]:
            visited[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            ny, nx = cy + dy, cx + dx
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and bg_candidate[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    bg_hard = visited
    if punch_interior_white:
        # For hollow icons like berry_swap ring, also punch pure neutral white holes (min_c >= 244, sat <= 8)
        bg_hard = bg_hard | ((min_c >= 244.0) & (sat <= 8.0))

    # Smooth 3px anti-aliased border band around bg_hard
    bg_img = Image.fromarray((bg_hard.astype(np.uint8) * 255), mode="L")
    bg_near = np.asarray(bg_img.filter(ImageFilter.MaxFilter(7)), dtype=np.uint8) > 0
    fg_near = np.asarray(bg_img.filter(ImageFilter.MinFilter(3)), dtype=np.uint8) == 0
    edge_band = bg_near & fg_near

    # Distance from pure white [255,255,255] along edge_band
    white_dist = np.sqrt((255.0 - r) ** 2 + (255.0 - g) ** 2 + (255.0 - b) ** 2)
    edge_alpha = np.clip((white_dist - 12.0) / (68.0 - 12.0), 0.0, 1.0) * 255.0

    alpha = np.where(bg_hard, 0.0, 255.0).astype(np.float32)
    alpha = np.where(edge_band, np.minimum(alpha, edge_alpha), alpha)

    # Un-premultiply white halo on semi-transparent border pixels
    out_rgb = rgb.copy()
    a_norm = np.clip(alpha / 255.0, 0.0, 1.0)
    semi = edge_band & (a_norm > 0.03) & (a_norm < 0.98)
    safe_a = np.maximum(a_norm, 0.25)
    for c in range(3):
        un = np.clip((rgb[..., c] - (1.0 - a_norm) * 255.0) / safe_a, 0.0, 255.0)
        out_rgb[..., c] = np.where(semi, un, out_rgb[..., c])

    alpha = np.where(alpha < 12.0, 0.0, alpha)
    return Image.fromarray(np.dstack([out_rgb, alpha]).astype(np.uint8), mode="RGBA")


def trim_rgba(img: Image.Image, pad: int = 4, alpha_thr: int = 16) -> Image.Image:
    arr = np.asarray(img)
    ys, xs = np.where(arr[..., 3] >= alpha_thr)
    if len(xs) == 0:
        return img
    x0 = max(0, int(xs.min()) - pad)
    y0 = max(0, int(ys.min()) - pad)
    x1 = min(img.width, int(xs.max()) + 1 + pad)
    y1 = min(img.height, int(ys.max()) + 1 + pad)
    return img.crop((x0, y0, x1, y1))


def resize_max(img: Image.Image, max_w: int, max_h: int) -> Image.Image:
    scale = min(max_w / max(1, img.width), max_h / max(1, img.height), 1.0)
    if scale < 0.999:
        nw = max(1, int(round(img.width * scale)))
        nh = max(1, int(round(img.height * scale)))
        return img.resize((nw, nh), Image.Resampling.LANCZOS)
    return img


def make_square_icon(img: Image.Image, size: int = 256, pad_frac: float = 0.06) -> Image.Image:
    trimmed = trim_rgba(img, pad=2)
    inner = int(round(size * (1.0 - 2.0 * pad_frac)))
    scale = min(inner / max(1, trimmed.width), inner / max(1, trimmed.height))
    nw = max(1, int(round(trimmed.width * scale)))
    nh = max(1, int(round(trimmed.height * scale)))
    resized = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.paste(resized, ((size - nw) // 2, (size - nh) // 2), resized)
    return canvas


def _composite_shape(base: Image.Image, draw_fn) -> Image.Image:
    layer = Image.new("RGBA", base.size, (0, 0, 0, 0))
    draw_fn(ImageDraw.Draw(layer))
    return Image.alpha_composite(base, layer)


def make_sunlit_aux_sprites() -> Dict[str, Image.Image]:
    """Generate 4x-SSAA buttery-smooth 3D-shaded auxiliary UI sprites (proper alpha compositing)."""
    out: Dict[str, Image.Image] = {}

    # 1. Compact dark-plum rounded pill label for Home Wing Icons (4x SSAA -> 256x84)
    S = 4
    W, H = 256 * S, 84 * S
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    im = _composite_shape(im, lambda d: d.rounded_rectangle([10*S, 14*S, W-10*S, H-4*S], radius=33*S, fill=(48, 22, 38, 120)))
    im = im.filter(ImageFilter.GaussianBlur(3.0 * S))
    im = _composite_shape(im, lambda d: d.rounded_rectangle([8*S, 9*S, W-8*S, H-10*S], radius=32*S, fill=(72, 36, 58, 252)))
    im = _composite_shape(im, lambda d: d.rounded_rectangle([8*S, 6*S, W-8*S, H-16*S], radius=31*S, fill=(98, 54, 80, 255)))
    im = _composite_shape(im, lambda d: d.rounded_rectangle([18*S, 11*S, W-18*S, 28*S], radius=10*S, fill=(148, 92, 124, 95)))
    out["sunlit_wing_pill"] = im.resize((256, 84), Image.Resampling.LANCZOS)

    # 2. Plump coral-red glossy 3D count badge (4x SSAA -> 128x128)
    SZ = 128 * S
    b = Image.new("RGBA", (SZ, SZ), (0, 0, 0, 0))
    b = _composite_shape(b, lambda d: d.ellipse([10*S, 16*S, SZ-10*S, SZ-4*S], fill=(135, 28, 48, 115)))
    b = b.filter(ImageFilter.GaussianBlur(3.2 * S))
    b = _composite_shape(b, lambda d: d.ellipse([8*S, 8*S, SZ-8*S, SZ-8*S], fill=(255, 250, 246, 255)))
    b = _composite_shape(b, lambda d: d.ellipse([14*S, 14*S, SZ-14*S, SZ-12*S], fill=(206, 40, 74, 255)))
    b = _composite_shape(b, lambda d: d.ellipse([14*S, 12*S, SZ-14*S, SZ-19*S], fill=(252, 76, 108, 255)))
    b = _composite_shape(b, lambda d: d.ellipse([25*S, 18*S, SZ-25*S, 54*S], fill=(255, 148, 168, 125)))
    b = _composite_shape(b, lambda d: d.ellipse([33*S, 22*S, 60*S, 38*S], fill=(255, 236, 240, 170)))
    out["soft_badge"] = b.resize((128, 128), Image.Resampling.LANCZOS)

    # 3. Cute glossy 3D white speech bubble with pink heart & sparkle (4x SSAA -> 220x196)
    BW, BH = 220 * S, 196 * S
    hb = Image.new("RGBA", (BW, BH), (0, 0, 0, 0))
    hb = _composite_shape(hb, lambda d: (
        d.rounded_rectangle([18*S, 18*S, BW-18*S, BH-34*S], radius=46*S, fill=(115, 76, 68, 72)),
        d.polygon([(52*S, BH-44*S), (30*S, BH-12*S), (82*S, BH-38*S)], fill=(115, 76, 68, 72))
    ))
    hb = hb.filter(ImageFilter.GaussianBlur(4.0 * S))
    hb = _composite_shape(hb, lambda d: (
        d.rounded_rectangle([16*S, 15*S, BW-16*S, BH-34*S], radius=46*S, fill=(235, 218, 210, 255)),
        d.polygon([(50*S, BH-42*S), (28*S, BH-14*S), (82*S, BH-36*S)], fill=(235, 218, 210, 255))
    ))
    hb = _composite_shape(hb, lambda d: (
        d.rounded_rectangle([16*S, 10*S, BW-16*S, BH-42*S], radius=46*S, fill=(255, 252, 249, 255)),
        d.polygon([(50*S, BH-48*S), (30*S, BH-20*S), (80*S, BH-42*S)], fill=(255, 252, 249, 255))
    ))
    cx, cy = BW * 0.5, (BH - 42 * S) * 0.5 + 8 * S
    pts = []
    for k in range(80):
        t = (k / 80.0) * math.tau
        hx = 16.0 * (math.sin(t) ** 3)
        hy = -(13.0 * math.cos(t) - 5.0 * math.cos(2 * t) - 2.0 * math.cos(3 * t) - math.cos(4 * t))
        pts.append((cx + hx * 2.55 * S, cy + hy * 2.55 * S))
    hb = _composite_shape(hb, lambda d: d.polygon([(x, y + 4 * S) for x, y in pts], fill=(215, 58, 108, 255)))
    hb = _composite_shape(hb, lambda d: d.polygon(pts, fill=(255, 92, 144, 255)))
    hb = _composite_shape(hb, lambda d: d.ellipse([cx - 28*S, cy - 26*S, cx - 6*S, cy - 10*S], fill=(255, 196, 216, 175)))
    sx, sy = cx + 44 * S, cy - 30 * S
    hb = _composite_shape(hb, lambda d: d.polygon([
        (sx, sy - 11*S), (sx + 3.5*S, sy - 3.5*S), (sx + 11*S, sy), (sx + 3.5*S, sy + 3.5*S),
        (sx, sy + 11*S), (sx - 3.5*S, sy + 3.5*S), (sx - 11*S, sy), (sx - 3.5*S, sy - 3.5*S)
    ], fill=(255, 206, 86, 255)))
    out["sunlit_heart_bubble"] = hb.resize((220, 196), Image.Resampling.LANCZOS)

    # 4. Clean sunlit temp-hook card slot (4x SSAA -> 224x224)
    TW, TH = 224 * S, 224 * S
    tk = Image.new("RGBA", (TW, TH), (0, 0, 0, 0))
    tk = _composite_shape(tk, lambda d: d.rounded_rectangle([10*S, 14*S, TW-10*S, TH-6*S], radius=40*S, fill=(75, 132, 134, 65)))
    tk = tk.filter(ImageFilter.GaussianBlur(3.2 * S))
    tk = _composite_shape(tk, lambda d: d.rounded_rectangle([10*S, 8*S, TW-10*S, TH-12*S], radius=38*S, fill=(242, 251, 249, 232), outline=(255, 255, 255, 250), width=6*S))
    out["sunlit_hook_card"] = tk.resize((224, 224), Image.Resampling.LANCZOS)

    # 5. Chunky glossy 3D ceramic circular booster medallion (4x SSAA -> 256x256)
    # High-contrast snow-cream dish + satin turquoise-gold bezel + thick 3D lip so boosters POP on warm oak floorboards!
    def build_booster_pad(rim_bot, rim_top, rim_hi, dish_bot, dish_top):
        PS = 256 * S
        p = Image.new("RGBA", (PS, PS), (0, 0, 0, 0))
        # Grounded oak contact drop shadow
        p = _composite_shape(p, lambda d: d.ellipse([18*S, 30*S, PS-18*S, PS-6*S], fill=(86, 48, 24, 130)))
        p = p.filter(ImageFilter.GaussianBlur(5.0 * S))
        # Outer extruded 3D bezel bottom wall
        p = _composite_shape(p, lambda d: d.ellipse([14*S, 24*S, PS-14*S, PS-10*S], fill=rim_bot))
        # Outer bezel face (with clipped top specular crescent so zero ears ever poke out!)
        rim_face = Image.new("RGBA", (PS, PS), (0, 0, 0, 0))
        ImageDraw.Draw(rim_face).ellipse([14*S, 12*S, PS-14*S, PS-22*S], fill=rim_top)
        rim_mask = rim_face.split()[3]
        hi_layer = Image.new("RGBA", (PS, PS), (0, 0, 0, 0))
        ImageDraw.Draw(hi_layer).ellipse([24*S, 8*S, PS-24*S, 108*S], fill=rim_hi)
        # Intersect highlight alpha with rim circle mask
        hi_a = np.minimum(np.asarray(hi_layer.split()[3]), np.asarray(rim_mask))
        hi_layer.putalpha(Image.fromarray(hi_a, mode="L"))
        rim_face = Image.alpha_composite(rim_face, hi_layer)
        p = Image.alpha_composite(p, rim_face)
        # Inner recessed cream ceramic dish (lower shade + bright snowy cream top face)
        p = _composite_shape(p, lambda d: d.ellipse([30*S, 28*S, PS-30*S, PS-36*S], fill=dish_bot))
        dish = Image.new("RGBA", (PS, PS), (0, 0, 0, 0))
        ImageDraw.Draw(dish).ellipse([30*S, 32*S, PS-30*S, PS-34*S], fill=dish_top)
        dish_mask = dish.split()[3]
        d_hi = Image.new("RGBA", (PS, PS), (0, 0, 0, 0))
        ImageDraw.Draw(d_hi).ellipse([44*S, 26*S, PS-44*S, 118*S], fill=(255, 255, 255, 175))
        d_hi.putalpha(Image.fromarray(np.minimum(np.asarray(d_hi.split()[3]), np.asarray(dish_mask)), mode="L"))
        p = Image.alpha_composite(p, Image.alpha_composite(dish, d_hi))
        return p.resize((256, 256), Image.Resampling.LANCZOS)

    out["sunlit_booster_pad"] = build_booster_pad(
        rim_bot=(40, 152, 148, 255),     # Deep jewel turquoise 3D bottom wall (contrasts warm oak!)
        rim_top=(86, 212, 202, 255),     # Bright aqua-mint top bezel (matches top counter capsule!)
        rim_hi=(185, 246, 240, 150),     # Soft top specular sheen
        dish_bot=(230, 224, 214, 255),   # Subtle inner rim shadow
        dish_top=(255, 252, 246, 255),   # Bright snowy cream ceramic center (makes orange/rainbow/lilac POP!)
    )
    out["sunlit_booster_pad_armed"] = build_booster_pad(
        rim_bot=(214, 134, 18, 255),     # Warm golden bottom wall when Swap is armed!
        rim_top=(255, 204, 56, 255),     # Bright sunny gold bezel
        rim_hi=(255, 244, 182, 175),     # Golden shine
        dish_bot=(245, 232, 186, 255),
        dish_top=(255, 252, 232, 255),
    )

    return out


def main() -> None:
    qc_tiles: Dict[str, Image.Image] = {}

    # --- 1. Home Sunlit French Boutique Room (1080x1920) ---
    home_src = Image.open(HOME_ROOM_SRC).convert("RGB")
    home_1080 = home_src.resize((1080, 1920), Image.Resampling.LANCZOS)
    home_1080.save(UI3D_DIR / "lobby_room.png", optimize=True)
    home_1080.save(UI3D_DIR / "lobby_day.png", optimize=True)
    print(f"Saved lobby_room.png & lobby_day.png ({home_src.size} -> 1080x1920)")

    # --- 2. Game Stage Backdrop Split (exact measurements on sunlit_game_stage_bg_v2) ---
    gbg = Image.open(GAME_BG_SRC).convert("RGB")
    gw, gh = gbg.size
    arr_g = np.asarray(gbg, dtype=np.float32)
    # Find the exact oak ledge bottom & white baseboard top by inspecting center column rows
    # Ledge is warm oak brown (R > B + 30) around y=30%..38%, followed by pastel mint (B > R)
    mid_band = arr_g[:, gw // 4 : 3 * gw // 4, :].mean(axis=1)  # (gh, 3)
    y_ledge_end = int(gh * 0.342)
    for y in range(int(gh * 0.28), int(gh * 0.42)):
        r, g, b = mid_band[y]
        if b > r + 4 and g > r + 8:
            y_ledge_end = y
            break
    # Baseboard + floor starts where mint wall switches to bright white trim then oak floor
    y_floor_start = int(gh * 0.805)
    for y in range(int(gh * 0.76), int(gh * 0.88)):
        r, g, b = mid_band[y]
        if r > 220 and g > 220 and b > 220 and (b - r) < 6:
            y_floor_start = max(0, y - 3)
            break
    print(f"Game BG {gw}x{gh}: detected oak_ledge_end={y_ledge_end} ({y_ledge_end/gh:.3f}), baseboard_start={y_floor_start} ({y_floor_start/gh:.3f})")

    # Save top sunlit room + oak ledge (exact edge-to-edge boutique stage for HeroStageSingleton Game mode)
    top_crop = gbg.crop((0, 0, gw, y_ledge_end + 8))
    top_1080_h = int(round(top_crop.height * 1080.0 / top_crop.width))
    top_out = top_crop.resize((1080, top_1080_h), Image.Resampling.LANCZOS)
    top_out.save(UI3D_DIR / "sunlit_game_top.png", optimize=True)

    # Save seamless mint wall (between ledge and baseboard)
    wall_crop = gbg.crop((0, y_ledge_end + 4, gw, y_floor_start))
    wall_out = wall_crop.resize((540, 512), Image.Resampling.LANCZOS)
    wall_out.save(UI3D_DIR / "sunlit_mint_wall.png", optimize=True)

    # Save white baseboard + oak floorboards (bottom strip)
    floor_crop = gbg.crop((0, y_floor_start, gw, gh))
    floor_1080_h = int(round(floor_crop.height * 1080.0 / floor_crop.width))
    floor_out = floor_crop.resize((1080, floor_1080_h), Image.Resampling.LANCZOS)
    floor_out.save(UI3D_DIR / "sunlit_oak_floor.png", optimize=True)

    # Also compose a full 1080x1920 fallback berry_bg.png with ledge at y=25.5% and floor at y=84%
    berry_bg = Image.new("RGB", (1080, 1920))
    top_h_target = 490
    floor_h_target = 308
    wall_h_target = 1920 - top_h_target - floor_h_target
    berry_bg.paste(top_crop.resize((1080, top_h_target), Image.Resampling.LANCZOS), (0, 0))
    berry_bg.paste(wall_crop.resize((1080, wall_h_target), Image.Resampling.LANCZOS), (0, top_h_target))
    berry_bg.paste(floor_crop.resize((1080, floor_h_target), Image.Resampling.LANCZOS), (0, top_h_target + wall_h_target))
    berry_bg.save(UI3D_DIR / "berry_bg.png", optimize=True)
    print(f"Saved sunlit_game_top ({top_out.size}), sunlit_mint_wall ({wall_out.size}), sunlit_oak_floor ({floor_out.size}), berry_bg (1080x1920)")

    # --- 3. Cabinet & Stage Kit (2x2 pure #FF00FF magenta sheet) ---
    cab_sheet = Image.open(CABINET_SHEET_SRC).convert("RGB")
    cw, ch = cab_sheet.size
    mx, my = cw // 2, ch // 2
    cab_cells = {
        "berry_well":   (cab_sheet.crop((0, 0, mx, my)),   (640, 820), False),
        "atelier_rail": (cab_sheet.crop((mx, 0, cw, my)),  (640, 160), False),
        "berry_hanger": (cab_sheet.crop((0, my, mx, ch)),  (320, 320), True),
        "berry_stand":  (cab_sheet.crop((mx, my, cw, ch)), (512, 320), False),
    }
    for name, (cell, max_sz, square) in cab_cells.items():
        cut = remove_magenta_chroma(cell)
        if square:
            final = make_square_icon(cut, max_sz[0], pad_frac=0.05)
        else:
            final = resize_max(trim_rgba(cut, pad=4), max_sz[0], max_sz[1])
        final.save(UI3D_DIR / f"{name}.png", optimize=True)
        qc_tiles[name] = final
        print(f"Saved {name}.png -> {final.size}")

    # --- 4. UI & Boosters 3x3 Sheet (rembg BiRefNet on pure white) ---
    ui_sheet = Image.open(UI_SHEET_SRC).convert("RGB")
    uw, uh = ui_sheet.size
    cw3, ch3 = uw / 3.0, uh / 3.0
    ui_specs = [
        # (row, col, output_keys, max_sz, square)
        (0, 0, ["soft_blue"],                       (220, 220), True),
        (0, 1, ["sunlit_level_plaque"],             (480, 220), False),
        (0, 2, ["soft_counter"],                    (440, 200), False),
        (1, 0, ["soft_bar_lime", "lobby_lime"],     (480, 210), False),
        (1, 1, ["soft_bar_rose", "lobby_pink"],     (480, 210), False),
        (1, 2, ["lobby_ink"],                       (440, 180), False),
        (2, 0, ["berry_swap"],                      (256, 256), True),
        (2, 1, ["berry_undo"],                      (256, 256), True),
        (2, 2, ["berry_shuffle"],                   (256, 256), True),
    ]
    for r, c, keys, max_sz, square in ui_specs:
        x0 = int(round(c * cw3))
        y0 = int(round(r * ch3))
        x1 = int(round((c + 1) * cw3))
        y1 = int(round((r + 1) * ch3))
        cell = ui_sheet.crop((x0, y0, x1, y1))
        cut = remove_white_studio(cell, keys[0], punch_interior_white=(keys[0] == "berry_swap"))
        if square:
            final = make_square_icon(cut, max_sz[0], pad_frac=0.05)
        else:
            final = resize_max(trim_rgba(cut, pad=4), max_sz[0], max_sz[1])
        for k in keys:
            final.save(UI3D_DIR / f"{k}.png", optimize=True)
        qc_tiles[keys[0]] = final
        print(f"Saved {keys} -> {final.size}")

    # --- 5. Auxiliary high-res 3D-shaded sprites ---
    for k, img in make_sunlit_aux_sprites().items():
        img.save(UI3D_DIR / f"{k}.png", optimize=True)
        qc_tiles[k] = img
        print(f"Saved {k}.png -> {img.size}")

    # --- 6. Build dark-gray QC contact sheet for visual verification ---
    cols = 4
    tile_sz = 260
    names = list(qc_tiles.keys())
    rows = math.ceil(len(names) / cols)
    sheet = Image.new("RGB", (cols * tile_sz, rows * tile_sz), (42, 46, 54))
    draw = ImageDraw.Draw(sheet)
    for idx, name in enumerate(names):
        im = qc_tiles[name]
        r, c = divmod(idx, cols)
        x0, y0 = c * tile_sz, r * tile_sz
        # Checkerboard subtle bg inside tile to reveal any stray alpha / halos
        for by in range(0, tile_sz, 20):
            for bx in range(0, tile_sz, 20):
                col = (54, 58, 68) if ((bx // 20 + by // 20) % 2 == 0) else (44, 48, 56)
                draw.rectangle([x0 + bx, y0 + by, x0 + bx + 19, y0 + by + 19], fill=col)
        scale = min((tile_sz - 36) / max(1, im.width), (tile_sz - 48) / max(1, im.height))
        nw, nh = max(1, int(im.width * scale)), max(1, int(im.height * scale))
        rs = im.resize((nw, nh), Image.Resampling.LANCZOS)
        sheet.paste(rs, (x0 + (tile_sz - nw) // 2, y0 + (tile_sz - 24 - nh) // 2), rs)
        draw.text((x0 + 8, y0 + tile_sz - 22), f"{name} ({im.width}x{im.height})", fill=(235, 240, 245))
    qc_path = TMP_DIR / "sunlit_kit_qc.png"
    sheet.save(qc_path)
    print(f"QC sheet -> {qc_path}")


if __name__ == "__main__":
    main()
