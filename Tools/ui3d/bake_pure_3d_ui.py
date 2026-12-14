#!/usr/bin/env python3
"""Slice & bake pure-hue studio-lit 3D casual UI chrome, ribbons, recessed lane groove,
seamless sunlit peach room wall, and BOTH 3D volumetric wardrobe cabinets (French Blue & Periwinkle Lavender).

Sources (all studio-lit 3D matte-satin renders — ZERO flat Python Web-2.0 gradients, ZERO off-hue colors):
- pure_ui_kit_preview_1797264688045.jpg  -> 5 pure-hue pill buttons + 3 embossed utility buttons (+, X, ||)
- pure_ribbons_preview_1797264758733.jpg -> 3 pure-hue borderless folded 3D ribbons (rose, sky blue, gold)
- cabinet_3d_french_blue_final_1797265713506.jpg -> 3D volumetric honey-oak wardrobe (French Blue interior)
- cabinet_3d_lavender_v2_1797265687380.jpg       -> 3D volumetric honey-oak wardrobe (Periwinkle Lavender interior)
"""
from __future__ import annotations

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets/DressSort/AtlasSources/Ui3D"
ART_DIR = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")

UI_SHEET = ART_DIR / "pure_ui_kit_preview_1797264688045.jpg"
RIBBON_SHEET = ART_DIR / "pure_ribbons_preview_1797264758733.jpg"
CAB_BLUE_SRC = ART_DIR / "cabinet_3d_french_blue_final_1797265713506.jpg"
CAB_LAV_SRC = ART_DIR / "cabinet_3d_lavender_v2_1797265687380.jpg"
QA_OUT = ROOT / "tmp/pure_3d_ui_qa.png"


def hex_rgb(h: str) -> np.ndarray:
    h = h.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def rounded_rect_sdf(h: int, w: int, x0: float, y0: float, x1: float, y1: float, r: float) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    xx += 0.5
    yy += 0.5
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    hx = max(0.0, 0.5 * (x1 - x0) - r)
    hy = max(0.0, 0.5 * (y1 - y0) - r)
    dx = np.maximum(np.abs(xx - cx) - hx, 0.0)
    dy = np.maximum(np.abs(yy - cy) - hy, 0.0)
    inside = np.minimum(np.maximum(np.abs(xx - cx) - hx, np.abs(yy - cy) - hy), 0.0)
    return np.hypot(dx, dy) + inside - r


def flood_bg_mask(rgb: np.ndarray, is_bg: np.ndarray) -> np.ndarray:
    h, w = is_bg.shape
    vis = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()
    for x in range(w):
        if is_bg[0, x]:
            vis[0, x] = True
            q.append((0, x))
        if is_bg[h - 1, x] and not vis[h - 1, x]:
            vis[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_bg[y, 0] and not vis[y, 0]:
            vis[y, 0] = True
            q.append((y, 0))
        if is_bg[y, w - 1] and not vis[y, w - 1]:
            vis[y, w - 1] = True
            q.append((y, w - 1))
    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not vis[ny, nx] and is_bg[ny, nx]:
                vis[ny, nx] = True
                q.append((ny, nx))
    return vis


def unpremultiply_white(rgb: np.ndarray, alpha: np.ndarray) -> np.ndarray:
    out = rgb.copy()
    edge = (alpha > 6.0) & (alpha < 252.0)
    if edge.any():
        af = alpha[edge] / 255.0
        for c in range(3):
            out[:, :, c][edge] = np.clip(
                (rgb[:, :, c][edge] - (1.0 - af) * 255.0) / np.maximum(af, 0.25),
                0.0,
                255.0,
            )
    return out


def symmetrize_rgba(im: Image.Image) -> Image.Image:
    arr = np.asarray(im.convert("RGBA"), dtype=np.float32)
    w = arr.shape[1]
    mid = w // 2
    left = 0.5 * (arr[:, :mid, :] + arr[:, w - mid:, :][:, ::-1, :])
    if w % 2 == 1:
        sym = np.concatenate([left, arr[:, mid:mid + 1, :], left[:, ::-1, :]], axis=1)
    else:
        sym = np.concatenate([left, left[:, ::-1, :]], axis=1)
    return Image.fromarray(np.clip(sym, 0, 255).astype(np.uint8), "RGBA")


def extract_clean_pill_button(
    sheet: Image.Image,
    box: tuple[int, int, int, int],
    target_w: int,
    target_h: int,
    is_slate: bool = False,
    seamless_center: bool = True,
) -> Image.Image:
    """Extract a studio-lit 3D matte-satin pill button from white bg with ZERO drop-shadow bleed."""
    pad_box = (max(0, box[0] - 12), max(0, box[1] - 12), min(sheet.width, box[2] + 12), min(sheet.height, box[3] + 12))
    rgb = np.asarray(sheet.crop(pad_box).convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)

    # Strong foreground body mask excluding faint soft drop shadow on white background
    if is_slate:
        # Slate-blue-grey has lower chroma (~20-35) and medium-dark luminance (< 208)
        solid = (lum < 208.0) & (chroma > 10.0)
    else:
        solid = (chroma > 46.0) | ((lum < 192.0) & (chroma > 22.0))

    # Keep largest connected solid body, then fit exact clean capsule bounding box
    bg = flood_bg_mask(rgb, ~solid)
    fg = ~bg
    ys, xs = np.where(fg)
    x0, x1 = int(xs.min()), int(xs.max())
    y0, y1 = int(ys.min()), int(ys.max())
    bw = x1 - x0 + 1
    bh = y1 - y0 + 1

    # Slightly inset 1.5px from outer AA ring to ensure 0 white/shadow fringe, then apply razor-clean capsule SDF
    sdf = rounded_rect_sdf(h, w, x0 + 1.2, y0 + 1.2, x1 - 0.2, y1 - 0.2, min(bw, bh) * 0.495)
    alpha = np.clip(0.5 - sdf / 1.4, 0.0, 1.0) * 255.0
    out_rgb = unpremultiply_white(rgb, alpha)
    alpha[alpha < 8.0] = 0.0

    # Crop tightly with 2px safety margin
    cx0, cy0 = max(0, x0 - 2), max(0, y0 - 2)
    cx1, cy1 = min(w, x1 + 3), min(h, y1 + 3)
    rgba = np.dstack([out_rgb[cy0:cy1, cx0:cx1], alpha[cy0:cy1, cx0:cx1]]).astype(np.uint8)
    im = symmetrize_rgba(Image.fromarray(rgba, "RGBA"))

    # Resize cleanly to (target_w - 4, target_h - 4) centered inside (target_w, target_h)
    pad = 2
    iw, ih = target_w - 2 * pad, target_h - 2 * pad
    if seamless_center:
        # Preserve original endcap aspect ratio for 3-slice so endcaps are NEVER stretched!
        src_h = im.height
        scale = ih / float(src_h)
        scaled_w = max(1, int(round(im.width * scale)))
        scaled = im.resize((scaled_w, ih), Image.Resampling.LANCZOS)
        arr = np.asarray(scaled, dtype=np.float32)
        cap = min(scaled_w // 2 - 4, int(round(ih * 0.56)))
        # Average a clean 24px central strip so horizontal 3-slice has 0 seam!
        c_mid = scaled_w // 2
        strip = arr[:, c_mid - 12:c_mid + 12, :].mean(axis=1, keepdims=True)
        mid_w = max(4, iw - 2 * cap)
        # Smooth 8px feather blend from endcaps into uniform center strip
        blend_n = min(10, cap // 4)
        left_cap = arr[:, :cap, :].copy()
        right_cap = arr[:, scaled_w - cap:, :].copy()
        for k in range(blend_n):
            t = (k + 1) / float(blend_n + 1)
            left_cap[:, cap - blend_n + k:cap - blend_n + k + 1, :] = (
                left_cap[:, cap - blend_n + k:cap - blend_n + k + 1, :] * (1.0 - t) + strip * t
            )
            right_cap[:, k:k + 1, :] = right_cap[:, k:k + 1, :] * t + strip * (1.0 - t)
        center_block = np.repeat(strip, mid_w, axis=1)
        stitched = np.concatenate([left_cap, center_block, right_cap], axis=1)
        body = Image.fromarray(np.clip(stitched, 0, 255).astype(np.uint8), "RGBA")
    else:
        body = im.resize((iw, ih), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    canvas.paste(body, (pad, pad))
    return canvas


def extract_utility_button(
    sheet: Image.Image,
    box: tuple[int, int, int, int],
    target_size: int,
    radius_frac: float,
    symmetrize_x: bool = True,
) -> Image.Image:
    """Extract embossed 3D +, X, or || utility button cleanly from pure white background."""
    pad_box = (max(0, box[0] - 12), max(0, box[1] - 12), min(sheet.width, box[2] + 12), min(sheet.height, box[3] + 12))
    rgb = np.asarray(sheet.crop(pad_box).convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)

    solid = (chroma > 46.0) | ((lum < 192.0) & (chroma > 22.0))
    bg = flood_bg_mask(rgb, ~solid)
    fg = ~bg
    ys, xs = np.where(fg)
    x0, x1 = int(xs.min()), int(xs.max())
    y0, y1 = int(ys.min()), int(ys.max())
    # Force exact square bounding centered on fg centroid
    side = min(x1 - x0 + 1, y1 - y0 + 1)
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    half = side * 0.5 - 1.2
    sdf = rounded_rect_sdf(h, w, cx - half, cy - half, cx + half, cy + half, side * radius_frac)
    alpha = np.clip(0.5 - sdf / 1.35, 0.0, 1.0) * 255.0
    out_rgb = unpremultiply_white(rgb, alpha)
    alpha[alpha < 8.0] = 0.0

    ix0, iy0 = max(0, int(np.floor(cx - half - 2))), max(0, int(np.floor(cy - half - 2)))
    ix1, iy1 = min(w, int(np.ceil(cx + half + 2))), min(h, int(np.ceil(cy + half + 2)))
    rgba = np.dstack([out_rgb[iy0:iy1, ix0:ix1], alpha[iy0:iy1, ix0:ix1]]).astype(np.uint8)
    im = Image.fromarray(rgba, "RGBA")
    if symmetrize_x:
        im = symmetrize_rgba(im)

    pad = 3
    inner = target_size - 2 * pad
    res = im.resize((inner, inner), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    canvas.paste(res, (pad, pad))
    return canvas


def extract_ribbon(crop: Image.Image) -> Image.Image:
    """Extract richly colored matte-satin 3D folded ribbon from pure #FFFFFF with 0 white halo."""
    rgb = np.asarray(crop.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)
    is_bg = (lum >= 242.0) & (chroma <= 16.0)
    bg = flood_bg_mask(rgb, is_bg)

    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)
    # Feather 1-2px neutral fringe pixels cleanly
    adj1 = np.zeros_like(bg)
    adj1[1:, :] |= bg[:-1, :]
    adj1[:-1, :] |= bg[1:, :]
    adj1[:, 1:] |= bg[:, :-1]
    adj1[:, :-1] |= bg[:, 1:]
    rim1 = (~bg) & adj1
    if rim1.any():
        r_lum = lum[rim1]
        r_chr = chroma[rim1]
        neutral = np.clip(1.0 - r_chr / 48.0, 0.0, 1.0)
        whiteness = np.clip((r_lum - 190.0) / 60.0, 0.0, 1.0) * neutral
        alpha[rim1] = np.minimum(alpha[rim1], np.clip((1.0 - whiteness) * 255.0, 0.0, 255.0))

    out_rgb = unpremultiply_white(rgb, alpha)
    alpha[alpha < 10.0] = 0.0
    im = Image.fromarray(np.dstack([out_rgb, alpha]).astype(np.uint8), "RGBA")
    bbox = im.getbbox()
    trimmed = symmetrize_rgba(im.crop(bbox) if bbox else im)
    pad = 4
    s = min((680 - 2 * pad) / float(trimmed.width), (210 - 2 * pad) / float(trimmed.height))
    nw, nh = max(1, int(round(trimmed.width * s))), max(1, int(round(trimmed.height * s)))
    res = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (680, 210), (0, 0, 0, 0))
    canvas.paste(res, ((680 - nw) // 2, (210 - nh) // 2))
    return canvas


def render_matte_satin_3d_pill(
    w: int,
    h: int,
    top_hex: str,
    mid_hex: str,
    bot_hex: str,
    lip_hex: str,
    rim_hex: str,
    lip_frac: float = 0.13,
    supersample: int = 4,
) -> Image.Image:
    """Render a tactile matte-satin 3D candy-porcelain pill matching pure_ui_kit_preview (NO harsh CSS glare bar!)."""
    ss = supersample
    W, H = w * ss, h * ss
    pad = 2 * ss
    bw, bh = W - 2 * pad, H - 2 * pad
    lip_h = bh * lip_frac
    face_h = bh - lip_h
    r_full = min(bw, bh) * 0.50
    r_face = min(bw, face_h) * 0.50

    sdf_outer = rounded_rect_sdf(H, W, pad, pad, W - pad, H - pad, r_full)
    sdf_face = rounded_rect_sdf(H, W, pad, pad, W - pad, pad + face_h, r_face)
    alpha_outer = np.clip(0.5 - sdf_outer, 0.0, 1.0)
    alpha_face = np.clip(0.5 - sdf_face, 0.0, 1.0)

    c_top, c_mid, c_bot = hex_rgb(top_hex), hex_rgb(mid_hex), hex_rgb(bot_hex)
    c_lip, c_rim = hex_rgb(lip_hex), hex_rgb(rim_hex)

    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ny_face = np.clip((yy - pad) / max(1.0, face_h), 0.0, 1.0)
    ny_full = np.clip((yy - pad) / max(1.0, bh), 0.0, 1.0)

    # 3D bottom lip curvature
    lip_shade = 1.0 - 0.10 * np.clip((ny_full - 0.80) / 0.20, 0.0, 1.0)
    lip_rgb = c_lip[None, None, :] * lip_shade[:, :, None]

    # Soft matte-satin pillow dome gradient (no harsh plastic highlight bar!)
    t1 = np.clip(ny_face / 0.55, 0.0, 1.0)[:, :, None]
    t2 = np.clip((ny_face - 0.55) / 0.45, 0.0, 1.0)[:, :, None]
    face_rgb = np.where(ny_face[:, :, None] < 0.55,
                        c_top * (1.0 - t1) + c_mid * t1,
                        c_mid * (1.0 - t2) + c_bot * t2)

    # Soft porcelain bevel rim inside top & side contour (exact tactile finish of pure_ui_kit!)
    inner_d = np.maximum(-sdf_face, 0.0)
    bevel_top = np.exp(-np.square((inner_d - 3.2 * ss) / (3.8 * ss))) * np.clip(1.0 - ny_face * 1.9, 0.0, 1.0) * 0.34
    face_rgb = face_rgb + (255.0 - face_rgb) * bevel_top[:, :, None]

    # Gentle bottom cushion inner shadow on face before lip crease
    bot_soft = np.exp(-np.square((ny_face - 0.94) / 0.08)) * 0.09
    face_rgb = face_rgb * (1.0 - bot_soft[:, :, None]) + c_lip * bot_soft[:, :, None]

    comp = lip_rgb * (1.0 - alpha_face[:, :, None]) + face_rgb * alpha_face[:, :, None]

    # Whisper-clean 1.4px self-hue edge definition so white pills pop even over sunlit windows
    edge_band = np.clip(1.0 - np.maximum(-sdf_outer, 0.0) / (1.8 * ss), 0.0, 1.0) * alpha_outer
    comp = comp * (1.0 - edge_band[:, :, None] * 0.48) + c_rim * (edge_band[:, :, None] * 0.48)

    rgba = np.dstack([np.clip(comp, 0, 255), np.clip(alpha_outer * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((w, h), Image.Resampling.LANCZOS)


def render_recessed_lane_groove(w: int = 160, h: int = 320, supersample: int = 4) -> Image.Image:
    """Render a neutral 9-sliced 3D recessed vertical display groove (tinted by BoardView per cabinet theme).

    Inspired by board_opt_b_periwinkle_v2: subtle sunken concave channel behind each dress column
    with soft upper inner shadow and whisper-bright lower catch-light edge.
    """
    ss = supersample
    W, H = w * ss, h * ss
    pad = 4 * ss
    bw, bh = W - 2 * pad, H - 2 * pad
    r = bw * 0.46

    sdf = rounded_rect_sdf(H, W, pad, pad, W - pad, H - pad, r)
    alpha = np.clip(0.5 - sdf / (1.2 * ss), 0.0, 1.0)
    inner = np.maximum(-sdf, 0.0)

    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ny = np.clip((yy - pad) / max(1.0, bh), 0.0, 1.0)

    # Neutral soft-recessed shading (RGB around 196..228 so multiplying by theme tint looks genuinely recessed!)
    # Darker near top/inner bevel (recessed shadow), subtly lighter along lower inner catch-light
    top_sh = np.exp(-inner / (11.0 * ss)) * np.clip(1.2 - ny * 1.4, 0.25, 1.0) * 0.26
    bot_hl = np.exp(-np.square((inner - 2.0 * ss) / (2.8 * ss))) * np.clip((ny - 0.65) / 0.35, 0.0, 1.0) * 0.28
    # Center concave soft gradient
    val = 218.0 - 44.0 * top_sh + 34.0 * bot_hl - 10.0 * (1.0 - ny)
    rgb = np.stack([val, val, val], axis=2)

    # Smooth translucent groove (alpha ~ 0.88 inside, crisp soft rim)
    final_a = alpha * 224.0
    rgba = np.dstack([np.clip(rgb, 0, 255), np.clip(final_a, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((w, h), Image.Resampling.LANCZOS)


def render_seamless_peach_wall(w: int = 540, h: int = 512) -> Image.Image:
    """Warm cream-peach striped boutique wall matching sunlit_game_top seamlessly (replaces jarring mint wall)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    # Match sunlit_game_top soft peach-cream vertical stripes (~48px pitch)
    stripe = 0.5 + 0.5 * np.sin((xx / 45.0) * 2.0 * np.pi)
    stripe = np.clip((stripe - 0.35) / 0.30, 0.0, 1.0)
    c_a = hex_rgb("#F4E6D8")
    c_b = hex_rgb("#EBD7C5")
    rgb = c_a[None, None, :] * stripe[:, :, None] + c_b[None, None, :] * (1.0 - stripe[:, :, None])
    # Gentle vertical warm daylight falloff top->bottom
    ny = yy / float(h)
    shade = 1.0 - 0.07 * ny
    rgb = rgb * shade[:, :, None]
    return Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB")


def extract_volumetric_cabinets(target_w: int = 560, target_h: int = 760) -> tuple[Image.Image, Image.Image]:
    """Extract BOTH 3D volumetric honey-oak cabinets at identical 560x760 9-slice geometry!

    Uses the razor-sharp 710x973 3D wood frame + recessed oak inner walls + tapered legs of
    cabinet_3d_french_blue_final for 100% geometric parity between Blue & Lavender chapters,
    and maps the genuine AI-rendered studio-lit Lavender back wall cleanly into the exact cavity rect!
    """
    im_b = Image.open(CAB_BLUE_SRC).convert("RGB")
    arr_b = np.asarray(im_b, dtype=np.float32)
    lum = 0.299 * arr_b[:, :, 0] + 0.587 * arr_b[:, :, 1] + 0.114 * arr_b[:, :, 2]
    chroma = arr_b.max(axis=2) - arr_b.min(axis=2)
    is_bg = (lum >= 242.0) & (chroma <= 14.0)
    bg = flood_bg_mask(arr_b, is_bg)

    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)
    adj1 = np.zeros_like(bg)
    adj1[1:, :] |= bg[:-1, :]
    adj1[:-1, :] |= bg[1:, :]
    adj1[:, 1:] |= bg[:, :-1]
    adj1[:, :-1] |= bg[:, 1:]
    rim1 = (~bg) & adj1
    if rim1.any():
        neutral = np.clip(1.0 - chroma[rim1] / 46.0, 0.0, 1.0)
        whiteness = np.clip((lum[rim1] - 190.0) / 60.0, 0.0, 1.0) * neutral
        alpha[rim1] = np.minimum(alpha[rim1], np.clip((1.0 - whiteness) * 255.0, 0.0, 255.0))
    out_rgb = unpremultiply_white(arr_b, alpha)
    alpha[alpha < 10.0] = 0.0

    # Trim tightly, symmetrize left-right, resize to 560x760
    full_b = Image.fromarray(np.dstack([out_rgb, alpha]).astype(np.uint8), "RGBA")
    bbox = full_b.getbbox()
    trimmed_b = symmetrize_rgba(full_b.crop(bbox))
    cab_blue = trimmed_b.resize((target_w, target_h), Image.Resampling.LANCZOS)

    # Now build matched Lavender cabinet using genuine studio-lit lavender cavity from cabinet_3d_lavender_v2
    im_l = Image.open(CAB_LAV_SRC).convert("RGB")
    arr_l = np.asarray(im_l, dtype=np.float32)
    cav_l = arr_l[:, :, 2] > arr_l[:, :, 0] + 12.0
    lys, lxs = np.where(cav_l)
    # Inset 4px inside lavender back wall so zero wood edge bleeds in
    lav_panel = im_l.crop((int(lxs.min()) + 4, int(lys.min()) + 4, int(lxs.max()) - 3, int(lys.max()) - 3))

    # Locate exact back-wall cavity in cab_blue (560x760)
    cb = np.asarray(cab_blue, dtype=np.float32)
    cav_b = (cb[:, :, 3] > 200.0) & (cb[:, :, 2] > cb[:, :, 0] + 14.0)
    # Flood-fill from dead center so only connected back wall is replaced
    h, w = cav_b.shape
    vis = np.zeros_like(cav_b)
    q: deque[tuple[int, int]] = deque([(h // 2, w // 2)])
    vis[h // 2, w // 2] = True
    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not vis[ny, nx] and cav_b[ny, nx]:
                vis[ny, nx] = True
                q.append((ny, nx))

    bys, bxs = np.where(vis)
    bx0, bx1, by0, by1 = int(bxs.min()), int(bxs.max()), int(bys.min()), int(bys.max())
    lav_resized = np.asarray(
        lav_panel.resize((bx1 - bx0 + 1, by1 - by0 + 1), Image.Resampling.LANCZOS),
        dtype=np.float32,
    )
    # Soft 1.2px edge mask so wood-to-lavender transition has zero jagged pixels
    mask_dil = np.asarray(
        Image.fromarray((vis.astype(np.uint8) * 255), "L").filter(ImageFilter.MaxFilter(3)),
        dtype=np.float32,
    ) > 128.0
    non_wood = cb[:, :, 2] >= cb[:, :, 0] - 8.0
    mask_clean = vis | (mask_dil & non_wood)
    mask_soft = np.asarray(
        Image.fromarray((mask_clean.astype(np.uint8) * 255), "L").filter(ImageFilter.GaussianBlur(0.8)),
        dtype=np.float32,
    ) / 255.0

    lav_full = cb[:, :, :3].copy()
    lav_full[by0:by1 + 1, bx0:bx1 + 1, :] = lav_resized
    # Also fill 2px border dilation with clamped edge color of lav_resized
    pad_rgb = np.pad(lav_resized, ((2, 2), (2, 2), (0, 0)), mode="edge")
    py0, py1 = max(0, by0 - 2), min(h, by1 + 3)
    px0, px1 = max(0, bx0 - 2), min(w, bx1 + 3)
    lav_full[py0:py1, px0:px1, :] = pad_rgb[:py1 - py0, :px1 - px0, :]

    cl = cb.copy()
    cl[:, :, :3] = cb[:, :, :3] * (1.0 - mask_soft[:, :, None]) + lav_full * mask_soft[:, :, None]
    cab_lav = Image.fromarray(np.clip(cl, 0, 255).astype(np.uint8), "RGBA")

    print(f"Cabinets baked {target_w}x{target_h}: cavity x=[{bx0}..{bx1}] y=[{by0}..{by1}] -> suggested 9-slice border L/R={bx0+4}, Top={by0+4}, Bot={target_h - by1 + 4}")
    return cab_blue, cab_lav


def render_booster_pad(size: int, rim_top: str, rim_bot: str, face_top: str, face_bot: str, ss: int = 4) -> Image.Image:
    """Render a crisp 4x-SSAA matte-satin 3D round booster medallion (pure royal sky-blue / sunny gold rim)."""
    S = size * ss
    pad = 4 * ss
    r_out = (S - 2 * pad) * 0.50
    r_in = r_out * 0.875
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    cx = cy = S * 0.5
    d_out = np.hypot(xx + 0.5 - cx, yy + 0.5 - cy) - r_out
    # Slight upward lift on inner porcelain face for 3D bottom bezel thickness
    d_in = np.hypot(xx + 0.5 - cx, yy + 0.5 - (cy - r_out * 0.035)) - r_in
    a_out = np.clip(0.5 - d_out / (1.2 * ss), 0.0, 1.0)
    a_in = np.clip(0.5 - d_in / (1.4 * ss), 0.0, 1.0)
    ny = np.clip((yy - pad) / max(1.0, S - 2 * pad), 0.0, 1.0)[:, :, None]

    c_rt, c_rb = hex_rgb(rim_top), hex_rgb(rim_bot)
    c_ft, c_fb = hex_rgb(face_top), hex_rgb(face_bot)
    rim_rgb = c_rt * (1.0 - ny) + c_rb * ny
    face_rgb = c_ft * (1.0 - ny) + c_fb * ny
    # Subtle soft recessed upper shadow inside porcelain center
    inner_sh = np.exp(-np.maximum(-d_in, 0.0) / (7.5 * ss)) * np.clip(1.0 - ny[:, :, 0] * 1.7, 0.0, 1.0) * 0.14
    face_rgb = face_rgb * (1.0 - inner_sh[:, :, None]) + c_rb * (inner_sh[:, :, None] * 0.35)

    comp = rim_rgb * (1.0 - a_in[:, :, None]) + face_rgb * a_in[:, :, None]
    rgba = np.dstack([np.clip(comp, 0, 255), np.clip(a_out * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((size, size), Image.Resampling.LANCZOS)


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    ui = Image.open(UI_SHEET).convert("RGB")

    # 1. 5 Pure-Hue Studio-Lit 3D Matte-Satin Pill Buttons (exact boxes from connected-component scan)
    boxes = {
        "soft_bar_lime":  ((68, 104, 412, 276), False, ["lobby_lime"]),
        "soft_bar_rose":  ((456, 104, 800, 276), False, ["lobby_pink"]),
        "soft_bar_blue":  ((68, 360, 412, 532), False, ["lobby_blue"]),
        "soft_bar_mango": ((452, 360, 800, 536), False, []),
        "soft_bar_slate": ((68, 624, 412, 796), True,  []),
    }
    rendered = {}
    for key, (box, is_slate, aliases) in boxes.items():
        btn = extract_clean_pill_button(ui, box, 448, 148, is_slate=is_slate, seamless_center=True)
        btn.save(OUT_DIR / f"{key}.png")
        for al in aliases:
            btn.save(OUT_DIR / f"{al}.png")
        rendered[key] = btn

    # 2. Hero CTAs (same genuine studio-lit 3D matte-satin buttons, hero aspect ratios!)
    hero_em = extract_clean_pill_button(ui, (68, 104, 412, 276), 548, 162, is_slate=False, seamless_center=True)
    hero_rs = extract_clean_pill_button(ui, (456, 104, 800, 276), 440, 134, is_slate=False, seamless_center=True)
    hero_em.save(OUT_DIR / "hero_btn_emerald.png")
    hero_rs.save(OUT_DIR / "hero_btn_rose.png")

    # 3. 3 Embossed 3D Utility Buttons (+, X, ||) sliced directly from Row 4!
    btn_plus = extract_utility_button(ui, (100, 884, 272, 1064), 128, radius_frac=0.495, symmetrize_x=True)
    btn_close = extract_utility_button(ui, (344, 884, 520, 1064), 144, radius_frac=0.28, symmetrize_x=True)
    btn_pause = extract_utility_button(ui, (592, 884, 768, 1064), 144, radius_frac=0.495, symmetrize_x=True)
    btn_plus.save(OUT_DIR / "btn_plus_emerald.png")
    btn_close.save(OUT_DIR / "btn_close_rose.png")
    btn_pause.save(OUT_DIR / "soft_blue.png")

    # 4. Pure Warm Milk-White 3D Matte-Satin HUD Pills (Energy/Star Tray + In-Level 第N关 / 步数N)
    # Exact match to board_opt_a / board_opt_b / Fish of Fortune — ZERO muddy eggplant brown, ZERO teal double-border!
    white_tray = render_matte_satin_3d_pill(
        448, 128, "#FFFFFF", "#FFFBF4", "#F6EFE3", "#E2D3BE", "#C9B69E", lip_frac=0.12
    )
    white_tray.save(OUT_DIR / "hud_currency_tray.png")
    white_plaque = render_matte_satin_3d_pill(
        360, 112, "#FFFFFF", "#FFFBF4", "#F6EFE3", "#E2D3BE", "#C9B69E", lip_frac=0.13
    )
    white_plaque.save(OUT_DIR / "sunlit_level_plaque.png")
    white_plaque.save(OUT_DIR / "soft_counter.png")

    # 5. Pure Classic Royal Navy-Slate 3D Pill (Side Icon Captions, Booster Labels & In-Level Toast)
    # Exact match to board_opt_b / board_opt_c — ZERO murky purple-brown #623650!
    navy_pill = render_matte_satin_3d_pill(
        256, 84, "#3B5B9E", "#2D4985", "#233C72", "#182C58", "#122144", lip_frac=0.13
    )
    navy_pill.save(OUT_DIR / "sunlit_wing_pill.png")

    # 6. 3 Pure-Hue Studio-Lit Folded 3D Ribbons (Strawberry Pink, Royal Sky Blue, Sunny Gold)
    rib_sheet = Image.open(RIBBON_SHEET).convert("RGB")
    rib_boxes = [
        ("modal_ribbon_rose", (50, 120, 814, 372)),
        ("modal_ribbon_aqua", (50, 452, 814, 704)),
        ("modal_ribbon_gold", (50, 784, 814, 1036)),
    ]
    ribbons = {}
    for rname, rbox in rib_boxes:
        r_im = extract_ribbon(rib_sheet.crop(rbox))
        r_im.save(OUT_DIR / f"{rname}.png")
        ribbons[rname] = r_im

    # 7. BOTH 3D Volumetric Honey-Oak Wardrobe Cabinets (French Blue & Periwinkle Lavender)
    cab_blue, cab_lav = extract_volumetric_cabinets(560, 760)
    cab_blue.save(OUT_DIR / "berry_well.png")
    cab_lav.save(OUT_DIR / "berry_well_lavender.png")

    # 8. 3D Recessed Vertical Lane Groove + Seamless Warm Peach Room Wall + Pure-Hue Booster Medallions
    groove = render_recessed_lane_groove(160, 320)
    groove.save(OUT_DIR / "lane_groove.png")
    wall = render_seamless_peach_wall(540, 512)
    wall.save(OUT_DIR / "sunlit_mint_wall.png")
    pad_idle = render_booster_pad(256, "#4BAEFF", "#1B7CE6", "#FFFFFF", "#F2F6FC")
    pad_armed = render_booster_pad(256, "#FFD84D", "#E68A00", "#FFFDF4", "#FFEAB5")
    pad_idle.save(OUT_DIR / "sunlit_booster_pad.png")
    pad_armed.save(OUT_DIR / "sunlit_booster_pad_armed.png")

    # 9. Build visual QA contact sheet
    qa = Image.new("RGBA", (1560, 1140), (242, 228, 214, 255))
    draw = ImageDraw.Draw(qa)
    qa.alpha_composite(hero_em.resize((420, 124), Image.Resampling.LANCZOS), (30, 36))
    qa.alpha_composite(hero_rs.resize((350, 106), Image.Resampling.LANCZOS), (30, 178))
    qa.alpha_composite(white_tray.resize((270, 77), Image.Resampling.LANCZOS), (30, 304))
    qa.alpha_composite(navy_pill.resize((180, 59), Image.Resampling.LANCZOS), (318, 312))
    qa.alpha_composite(btn_plus.resize((74, 74), Image.Resampling.LANCZOS), (30, 404))
    qa.alpha_composite(btn_close.resize((82, 82), Image.Resampling.LANCZOS), (124, 400))
    qa.alpha_composite(btn_pause.resize((82, 82), Image.Resampling.LANCZOS), (226, 400))
    qa.alpha_composite(groove.resize((66, 150), Image.Resampling.LANCZOS), (340, 390))

    qa.alpha_composite(cab_blue.resize((275, 374), Image.Resampling.LANCZOS), (30, 560))
    qa.alpha_composite(cab_lav.resize((275, 374), Image.Resampling.LANCZOS), (326, 560))

    y = 36
    for k, im in rendered.items():
        qa.alpha_composite(im.resize((380, 112), Image.Resampling.LANCZOS), (640, y))
        qa.alpha_composite(im.resize((176, 52), Image.Resampling.LANCZOS), (1040, y + 30))
        y += 126

    qa.alpha_composite(ribbons["modal_ribbon_rose"].resize((420, 130), Image.Resampling.LANCZOS), (640, 680))
    qa.alpha_composite(ribbons["modal_ribbon_aqua"].resize((420, 130), Image.Resampling.LANCZOS), (1080, 680))
    qa.alpha_composite(ribbons["modal_ribbon_gold"].resize((420, 130), Image.Resampling.LANCZOS), (640, 830))
    qa.alpha_composite(wall.convert("RGBA").resize((220, 160), Image.Resampling.LANCZOS), (1120, 820))

    draw.text((30, 10), "Pure-Hue Studio-Lit 3D UI + Volumetric Blue & Lavender Cabinets QA", fill=(45, 65, 115, 255))
    qa.save(QA_OUT)
    print("ALL Pure-Hue 3D UI & Dual Volumetric Cabinets baked ->", QA_OUT)


if __name__ == "__main__":
    main()
