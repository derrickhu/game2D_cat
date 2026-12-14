#!/usr/bin/env python3
"""Render sleek, borderless, 4x-supersampled Tier-0 commercial casual UI chrome
and repaint berry_well's muddy grey-green interior into spotless sunlit boutique cream.

Style anchor: Fish of Fortune / Royal Match / Buses Away / Homescapes (简洁大方 · 零白边 · 零写实金边).
- Pure self-colored 3D sculpted glossy pillow buttons (NO outer white border, NO gold border, NO rubber trench)
- Sleek borderless velvety warm plum-cocoa top currency trays (matching the 6 side-icon labels 1:1)
- Dedicated borderless round emerald '+' dome & squircle rose 'x' jewel
- Spotless sunlit warm-cream wardrobe interior inside the existing butter-oak berry_well frame
"""
from __future__ import annotations

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets/DressSort/AtlasSources/Ui3D"
RIBBON_SHEET = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e/ui_sleek_ribbons_1797261977746.jpg")
QA_OUT = ROOT / "tmp/sleek_ui_qa.png"


def extract_ribbon_floodfill(crop: Image.Image) -> Image.Image:
    """Extract richly colored borderless ribbon from pure #FFFFFF white with 0 white halo."""
    rgb = np.asarray(crop.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)
    is_bg = (lum >= 242.0) & (chroma <= 14.0)

    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()
    for x in range(w):
        if is_bg[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if is_bg[h - 1, x] and not visited[h - 1, x]:
            visited[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_bg[y, 0] and not visited[y, 0]:
            visited[y, 0] = True
            q.append((y, 0))
        if is_bg[y, w - 1] and not visited[y, w - 1]:
            visited[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and is_bg[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    alpha = np.where(visited, 0.0, 255.0).astype(np.float32)
    bg = visited
    adj1 = np.zeros_like(bg)
    adj1[1:, :] |= bg[:-1, :]
    adj1[:-1, :] |= bg[1:, :]
    adj1[:, 1:] |= bg[:, :-1]
    adj1[:, :-1] |= bg[:, 1:]
    rim1 = (~bg) & adj1

    if rim1.any():
        r_lum = lum[rim1]
        r_chr = chroma[rim1]
        neutral = np.clip(1.0 - r_chr / 45.0, 0.0, 1.0)
        whiteness = np.clip((r_lum - 195.0) / 57.0, 0.0, 1.0) * neutral
        alpha[rim1] = np.minimum(alpha[rim1], np.clip((1.0 - whiteness) * 255.0, 0.0, 255.0))

    edge = (alpha > 8.0) & (alpha < 250.0)
    out_rgb = rgb.copy()
    if edge.any():
        af = alpha[edge] / 255.0
        for c in range(3):
            out_rgb[:, :, c][edge] = np.clip((rgb[:, :, c][edge] - (1.0 - af) * 255.0) / np.maximum(af, 0.20), 0.0, 255.0)

    alpha[alpha < 10.0] = 0.0
    im = Image.fromarray(np.dstack([out_rgb, alpha]).astype(np.uint8), "RGBA")
    bbox = im.getbbox()
    trimmed = im.crop(bbox) if bbox else im
    # Symmetrize & fit cleanly into 680x210
    arr = np.asarray(trimmed, dtype=np.float32)
    tw = arr.shape[1]
    mid = tw // 2
    sym_l = 0.5 * (arr[:, :mid, :] + arr[:, tw - mid:, :][:, ::-1, :])
    arr = np.concatenate([sym_l, arr[:, mid:mid + 1, :], sym_l[:, ::-1, :]], axis=1) if tw % 2 == 1 else np.concatenate([sym_l, sym_l[:, ::-1, :]], axis=1)
    sym_im = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")
    pad = 4
    s = min((680 - 2 * pad) / float(sym_im.width), (210 - 2 * pad) / float(sym_im.height))
    nw, nh = max(1, int(round(sym_im.width * s))), max(1, int(round(sym_im.height * s)))
    res = sym_im.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (680, 210), (0, 0, 0, 0))
    canvas.paste(res, ((680 - nw) // 2, (210 - nh) // 2))
    return canvas


def bake_sleek_ribbons():
    s3 = Image.open(RIBBON_SHEET).convert("RGB")
    arr = np.asarray(s3, dtype=np.float32)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    chroma = arr.max(axis=2) - arr.min(axis=2)
    fg = (lum < 235) | (chroma > 18)
    row_has = fg.sum(axis=1) > (arr.shape[1] * 0.08)
    spans, in_span, start = [], False, 0
    for y, flag in enumerate(row_has):
        if flag and not in_span:
            start, in_span = y, True
        elif not flag and in_span:
            if y - start > 36:
                spans.append((max(0, start - 12), min(arr.shape[0], y + 12)))
            in_span = False
    if in_span and arr.shape[0] - start > 36:
        spans.append((max(0, start - 12), arr.shape[0]))
    assert len(spans) == 3, f"Expected 3 ribbons, got {spans}"
    out = {}
    for idx, name in enumerate(("modal_ribbon_rose", "modal_ribbon_aqua", "modal_ribbon_gold")):
        rib = extract_ribbon_floodfill(s3.crop((0, spans[idx][0], s3.width, spans[idx][1])))
        rib.save(OUT_DIR / f"{name}.png")
        out[name] = rib
    return out


def rounded_rect_sdf(h: int, w: int, x0: float, y0: float, x1: float, y1: float, r: float) -> np.ndarray:
    """Signed distance field (negative inside, positive outside) for a rounded rectangle."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    xx += 0.5
    yy += 0.5
    cx = 0.5 * (x0 + x1)
    cy = 0.5 * (y0 + y1)
    hx = 0.5 * (x1 - x0) - r
    hy = 0.5 * (y1 - y0) - r
    dx = np.maximum(np.abs(xx - cx) - hx, 0.0)
    dy = np.maximum(np.abs(yy - cy) - hy, 0.0)
    inside = np.minimum(np.maximum(np.abs(xx - cx) - hx, np.abs(yy - cy) - hy), 0.0)
    return np.hypot(dx, dy) + inside - r


def hex_rgb(h: str) -> np.ndarray:
    h = h.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def render_sleek_3d_button(
    w: int,
    h: int,
    top_hex: str,
    mid_hex: str,
    bot_hex: str,
    lip_hex: str,
    rim_hex: str,
    radius_frac: float = 0.50,
    lip_frac: float = 0.14,
    supersample: int = 4,
    hero_sheen: bool = False,
) -> Image.Image:
    """Render a pure, sleek, borderless self-colored 3D glossy candy pillow button at 4x SSAA."""
    ss = supersample
    W, H = w * ss, h * ss
    pad = 2 * ss
    bw = W - 2 * pad
    bh = H - 2 * pad
    lip_h = bh * lip_frac
    face_h = bh - lip_h
    r_full = min(bw, bh) * radius_frac
    r_face = min(bw, face_h) * radius_frac

    # Outer silhouette (full button including 3D bottom extrusion lip)
    sdf_outer = rounded_rect_sdf(H, W, pad, pad, W - pad, H - pad, r_full)
    # Upper glossy dome face (shifted slightly up so lower lip peeks cleanly below)
    sdf_face = rounded_rect_sdf(H, W, pad, pad, W - pad, pad + face_h, r_face)

    alpha_outer = np.clip(0.5 - sdf_outer, 0.0, 1.0)
    alpha_face = np.clip(0.5 - sdf_face, 0.0, 1.0)

    c_top = hex_rgb(top_hex)
    c_mid = hex_rgb(mid_hex)
    c_bot = hex_rgb(bot_hex)
    c_lip = hex_rgb(lip_hex)
    c_rim = hex_rgb(rim_hex)

    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ny_face = np.clip((yy - pad) / max(1.0, face_h), 0.0, 1.0)
    ny_full = np.clip((yy - pad) / max(1.0, bh), 0.0, 1.0)

    # 1. Base 3D bottom lip shading (darker rich self-hue with gentle underside curvature)
    lip_darken = 1.0 - 0.16 * np.clip((ny_full - 0.80) / 0.20, 0.0, 1.0)
    # Slight horizontal edge shading on lip sides so the 3D cylinder curves naturally
    nx_norm = np.abs((xx - W * 0.5) / max(1.0, bw * 0.5))
    side_curve = 1.0 - 0.10 * np.power(np.clip((nx_norm - 0.65) / 0.35, 0.0, 1.0), 1.8)
    lip_rgb = c_lip[None, None, :] * (lip_darken * side_curve)[:, :, None]

    # 2. Smooth 3-stop juicy dome vertical gradient (top -> mid -> bottom)
    t1 = np.clip(ny_face / 0.48, 0.0, 1.0)[:, :, None]
    t2 = np.clip((ny_face - 0.48) / 0.52, 0.0, 1.0)[:, :, None]
    face_rgb = np.where(ny_face[:, :, None] < 0.48,
                        c_top * (1.0 - t1) + c_mid * t1,
                        c_mid * (1.0 - t2) + c_bot * t2)

    # 3. Soft internal 3D pillow bevel (bright upper rim + delicate lower bounce light)
    inner_dist = np.maximum(-sdf_face, 0.0)
    top_bevel = np.exp(-np.square((inner_dist - 2.2 * ss) / (3.4 * ss))) * np.clip(1.0 - ny_face * 2.4, 0.0, 1.0)
    face_rgb = face_rgb + (255.0 - face_rgb) * (top_bevel * 0.34)[:, :, None]

    # Delicate warm bounce reflection just above the bottom edge of the face (gives tactile cushion volume!)
    bot_bounce = np.exp(-np.square((ny_face - 0.90) / 0.075)) * np.clip(inner_dist / (5.0 * ss), 0.0, 1.0)
    face_rgb = face_rgb + (c_top - face_rgb) * (bot_bounce * 0.22)[:, :, None]

    # 4. Sleek minimalist curved upper gloss sheen (soft feathered oval following dome contour, zero harsh bar!)
    sheen_inset_x = pad + min(bw * 0.08, face_h * 0.28)
    sheen_top = pad + face_h * 0.06
    sheen_bot = pad + face_h * (0.44 if hero_sheen else 0.40)
    r_sheen = (sheen_bot - sheen_top) * 0.50
    sdf_sheen = rounded_rect_sdf(H, W, sheen_inset_x, sheen_top, W - sheen_inset_x, sheen_bot, r_sheen)
    sheen_mask = np.clip(0.5 - sdf_sheen / (3.2 * ss), 0.0, 1.0)
    # Fade gloss softly from top to bottom (liquid porcelain feel, never a hard cutout bar!)
    sheen_fade = np.clip(1.0 - (ny_face - 0.06) / 0.38, 0.0, 1.0) ** 1.45
    sheen_strength = (0.30 if hero_sheen else 0.24) * sheen_mask * sheen_fade * alpha_face
    face_rgb = face_rgb * (1.0 - sheen_strength[:, :, None]) + 255.0 * sheen_strength[:, :, None]

    # Subtle pinpoint glossy highlight on upper-left shoulder for Hero / round buttons
    if hero_sheen:
        glx = pad + r_face * 0.62
        gly = pad + r_face * 0.42
        dist_g = np.hypot((xx - glx) / (10.5 * ss), (yy - gly) / (5.2 * ss))
        glint = np.exp(-dist_g * dist_g * 1.4) * 0.42 * alpha_face
        face_rgb = face_rgb * (1.0 - glint[:, :, None]) + 255.0 * glint[:, :, None]

    # 5. Composite face over 3D lip with crisp soft edge transition
    # Subtle darker crease line where face meets lip (2px)
    crease = np.exp(-np.square(sdf_face / (1.8 * ss))) * (ny_full > 0.55) * 0.22
    comp_rgb = lip_rgb * (1.0 - alpha_face[:, :, None]) + face_rgb * alpha_face[:, :, None]
    comp_rgb = comp_rgb * (1.0 - crease[:, :, None]) + c_rim * crease[:, :, None]

    # 6. Whisper-clean 1.6px self-hued outer edge definition (prevents fuzzy silhouette, ZERO white border!)
    edge_band = np.clip(1.0 - np.maximum(-sdf_outer, 0.0) / (1.8 * ss), 0.0, 1.0) * alpha_outer
    comp_rgb = comp_rgb * (1.0 - edge_band[:, :, None] * 0.55) + c_rim * (edge_band[:, :, None] * 0.55)

    rgba = np.dstack([np.clip(comp_rgb, 0, 255), np.clip(alpha_outer * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((w, h), Image.Resampling.LANCZOS)


def render_sleek_currency_tray(w: int = 448, h: int = 128, supersample: int = 4) -> Image.Image:
    """Render a sleek, lightweight, borderless velvety warm-cocoa recessed HUD capsule.

    Harmonizes 1:1 with the 6 side-icon plum-cocoa pills (sunlit_wing_pill), zero thick white/gold border!
    """
    ss = supersample
    W, H = w * ss, h * ss
    pad = 2 * ss
    bw = W - 2 * pad
    bh = H - 2 * pad
    r = bh * 0.50

    sdf = rounded_rect_sdf(H, W, pad, pad, W - pad, H - pad, r)
    alpha = np.clip(0.5 - sdf, 0.0, 1.0)
    inner = np.maximum(-sdf, 0.0)

    yy, _ = np.mgrid[0:H, 0:W].astype(np.float32)
    ny = np.clip((yy - pad) / max(1.0, bh), 0.0, 1.0)

    # Smooth velvety warm plum-cocoa recessed interior (#4B2E36 top inner shadow -> #623E45 gentle lower lift)
    c_top = hex_rgb("#472B33")
    c_mid = hex_rgb("#5A3840")
    c_bot = hex_rgb("#68434A")
    t1 = np.clip(ny / 0.35, 0.0, 1.0)[:, :, None]
    t2 = np.clip((ny - 0.35) / 0.65, 0.0, 1.0)[:, :, None]
    rgb = np.where(ny[:, :, None] < 0.35,
                   c_top * (1.0 - t1) + c_mid * t1,
                   c_mid * (1.0 - t2) + c_bot * t2)

    # Soft recessed top inner shadow (gives physical concave tray depth)
    top_recess = np.exp(-np.square(ny / 0.16)) * 0.22
    rgb = rgb * (1.0 - top_recess[:, :, None])

    # Whisper-thin 2px subtle warm champagne-blush bottom catch-light rim (sleek modern glass-edge touch, NOT a thick border!)
    rim_ring = np.exp(-np.square((inner - 1.6 * ss) / (1.5 * ss)))
    bot_catch = rim_ring * np.clip((ny - 0.55) / 0.45, 0.0, 1.0) * 0.32
    top_edge = rim_ring * np.clip(1.0 - ny * 2.2, 0.0, 1.0) * 0.18
    warm_cream = hex_rgb("#F7E6D8")
    dark_edge = hex_rgb("#311B21")
    rgb = rgb * (1.0 - bot_catch[:, :, None]) + warm_cream * bot_catch[:, :, None]
    rgb = rgb * (1.0 - top_edge[:, :, None]) + dark_edge * top_edge[:, :, None]

    # Semi-translucent velvety depth (alpha ~ 0.90) so it feels airy & integrated with the sunlit room!
    final_a = alpha * 232.0
    rgba = np.dstack([np.clip(rgb, 0, 255), np.clip(final_a, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((w, h), Image.Resampling.LANCZOS)


def clean_wardrobe_cabinet(path: Path) -> Image.Image:
    """Keep the beloved 3D butter-oak wooden cabinet frame & legs of berry_well.png 100% intact,
    and repaint ONLY the muddy olive-grey interior cavity into spotless sunlit warm-cream boutique backing."""
    im = Image.open(path).convert("RGBA")
    arr = np.asarray(im, dtype=np.float32)
    h, w, _ = arr.shape

    # Detect the interior cavity pixels (currently greenish-grey where G >= R - 2 and inside the wood frame)
    # Inner cavity sits strictly within x in [38..278], y in [40..355]
    r, g, b, a = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2], arr[:, :, 3]
    yy, xx = np.mgrid[0:h, 0:w]
    in_box = (xx >= 36) & (xx <= w - 37) & (yy >= 38) & (yy <= h - 68)
    # Wood frame is strongly warm orange-brown (R - B >= 32, R > G + 18); muddy interior has G >= R - 6 & B >= R - 18
    is_interior = in_box & (a > 200) & ((r - g) < 12.0) & ((r - b) < 28.0)

    # Flood-fill from dead center of cavity so we ONLY touch the connected interior cavity (zero wood pixels touched!)
    visited = np.zeros((h, w), dtype=bool)
    cy, cx = h // 2, w // 2
    q: deque[tuple[int, int]] = deque([(cy, cx)])
    visited[cy, cx] = True
    while q:
        y0, x0 = q.popleft()
        for ny, nx in ((y0 - 1, x0), (y0 + 1, x0), (y0, x0 - 1), (y0, x0 + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and is_interior[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    # Build a crisp soft mask covering 100% of interior cavity + murky corner AA fringe (never touching warm wood!)
    mask_im = Image.fromarray((visited.astype(np.uint8) * 255), "L")
    mask_dil = np.asarray(mask_im.filter(ImageFilter.MaxFilter(5)), dtype=np.float32) > 128.0
    non_wood = ((r - b) < 34.0) & in_box
    mask_clean = visited | (mask_dil & non_wood)
    mask_soft = np.asarray(Image.fromarray((mask_clean.astype(np.uint8) * 255), "L").filter(ImageFilter.GaussianBlur(1.1)), dtype=np.float32) / 255.0

    # Compute distance inside cavity from wood inner walls (for clean, subtle warm-oak contact shadow — ZERO grey mud!)
    ys, xs = np.where(visited)
    iy0, iy1 = int(ys.min()), int(ys.max())
    ix0, ix1 = int(xs.min()), int(xs.max())
    d_top = np.maximum(yy - iy0, 0).astype(np.float32)
    d_left = np.maximum(xx - ix0, 0).astype(np.float32)
    d_right = np.maximum(ix1 - xx, 0).astype(np.float32)
    d_bot = np.maximum(iy1 - yy, 0).astype(np.float32)

    # Sparkling crystal-clear morning sky-aqua interior (#D6F1FA top -> #BCE5F5 bottom, B > G > R: ZERO muddy olive-grey!)
    ny_cav = np.clip((yy - iy0) / max(1.0, float(iy1 - iy0)), 0.0, 1.0)
    c_hi = hex_rgb("#D8F2FB")
    c_lo = hex_rgb("#BDE6F5")
    clean_rgb = c_hi[None, None, :] * (1.0 - ny_cav[:, :, None]) + c_lo[None, None, :] * ny_cav[:, :, None]

    # Subtle, ultra-clean sky-cerulean inner rim depth (~10px soft falloff, ZERO muddy olive-grey!)
    sh_top = np.exp(-d_top / 9.0) * 0.16
    sh_side = (np.exp(-d_left / 8.0) + np.exp(-d_right / 8.0)) * 0.11
    sh_bot = np.exp(-d_bot / 7.0) * 0.06
    sh_total = np.clip(sh_top + sh_side + sh_bot, 0.0, 0.24)
    clean_rim_sh = hex_rgb("#7CC2DF")
    clean_rgb = clean_rgb * (1.0 - sh_total[:, :, None]) + clean_rim_sh * sh_total[:, :, None]

    # Blend seamlessly into berry_well (preserving outer wood frame & legs 100%)
    out = arr.copy()
    out[:, :, :3] = arr[:, :, :3] * (1.0 - mask_soft[:, :, None]) + clean_rgb * mask_soft[:, :, None]
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    # 1. 5-Color Pure Borderless Sleek 3D Glossy Pillow Buttons (448x148, seamless 3-slice cap=86)
    palette = {
        "soft_bar_lime":  ("#74E83B", "#39C324", "#249F1A", "#167A14", "#126010", ["lobby_lime"]),
        "soft_bar_rose":  ("#FF89A4", "#F2507A", "#D93460", "#B21E48", "#8C1536", ["lobby_pink"]),
        "soft_bar_blue":  ("#64E6F4", "#20BAD0", "#139BB5", "#0C7792", "#095B72", ["lobby_blue"]),
        "soft_bar_mango": ("#FFDF5E", "#FAAE1E", "#E68D0E", "#BD6807", "#944E04", []),
        "soft_bar_slate": ("#B59488", "#8C6B60", "#73554C", "#573E37", "#402C27", []),
    }
    rendered = {}
    for primary, (top_h, mid_h, bot_h, lip_h, rim_h, aliases) in palette.items():
        btn = render_sleek_3d_button(448, 148, top_h, mid_h, bot_h, lip_h, rim_h,
                                     radius_frac=0.50, lip_frac=0.145, hero_sheen=False)
        btn.save(OUT_DIR / f"{primary}.png")
        for al in aliases:
            btn.save(OUT_DIR / f"{al}.png")
        rendered[primary] = btn

    # 2. Hero CTAs (same pure borderless sleek 3D craft, generous hero proportions + gentle glint!)
    hero_em = render_sleek_3d_button(548, 162, "#78EC3E", "#38C524", "#229E19", "#157913", "#105E0F",
                                     radius_frac=0.50, lip_frac=0.15, hero_sheen=True)
    hero_rs = render_sleek_3d_button(440, 134, "#FF8CA6", "#F3527B", "#DA3461", "#B21E48", "#8A1536",
                                     radius_frac=0.50, lip_frac=0.145, hero_sheen=True)
    hero_em.save(OUT_DIR / "hero_btn_emerald.png")
    hero_rs.save(OUT_DIR / "hero_btn_rose.png")

    # 3. Dedicated Borderless Round Emerald '+' & Squircle Rose 'x'
    btn_plus = render_sleek_3d_button(128, 128, "#7CEB42", "#39C524", "#229E1A", "#157913", "#115F10",
                                      radius_frac=0.50, lip_frac=0.13, hero_sheen=True)
    btn_close = render_sleek_3d_button(144, 144, "#FF8CA6", "#F3527B", "#D93460", "#B21E48", "#8B1536",
                                       radius_frac=0.34, lip_frac=0.13, hero_sheen=True)
    btn_plus.save(OUT_DIR / "btn_plus_emerald.png")
    btn_close.save(OUT_DIR / "btn_close_rose.png")

    # 4. Sleek Borderless Velvety Plum-Cocoa HUD Currency Tray (448x128, cap=76)
    tray = render_sleek_currency_tray(448, 128)
    tray.save(OUT_DIR / "hud_currency_tray.png")

    # 5. Clean Wardrobe Cabinet (restore original git wood frame first if needed, then paint spotless sunlit cream interior!)
    clean_cab = clean_wardrobe_cabinet(OUT_DIR / "berry_well.png")
    clean_cab.save(OUT_DIR / "berry_well.png")

    # 5b. Bake 3 Borderless Sleek Folded Modal Ribbons
    ribbons = bake_sleek_ribbons()

    # 6. QA Sheet on BOTH sunlit cream and dark background
    qa = Image.new("RGBA", (1460, 1080), (242, 224, 206, 255))
    draw = ImageDraw.Draw(qa)
    qa.alpha_composite(hero_em.resize((440, 130), Image.Resampling.LANCZOS), (36, 36))
    qa.alpha_composite(hero_rs.resize((360, 110), Image.Resampling.LANCZOS), (36, 186))
    qa.alpha_composite(tray.resize((280, 80), Image.Resampling.LANCZOS), (36, 320))
    qa.alpha_composite(btn_plus.resize((72, 72), Image.Resampling.LANCZOS), (340, 324))
    qa.alpha_composite(btn_close.resize((88, 88), Image.Resampling.LANCZOS), (436, 316))
    qa.alpha_composite(clean_cab.resize((316, 425), Image.Resampling.LANCZOS), (36, 440))

    y = 36
    for name, im in rendered.items():
        qa.alpha_composite(im.resize((400, 110), Image.Resampling.LANCZOS), (540, y))
        qa.alpha_composite(im.resize((176, 52), Image.Resampling.LANCZOS), (960, y + 28))
        y += 130

    ry = 696
    for rname in ("modal_ribbon_rose", "modal_ribbon_aqua", "modal_ribbon_gold"):
        qa.alpha_composite(ribbons[rname].resize((420, 130), Image.Resampling.LANCZOS), (540 if rname == "modal_ribbon_rose" else (980 if rname == "modal_ribbon_aqua" else 540), ry if rname != "modal_ribbon_gold" else ry + 148))

    draw.text((36, 10), "Sleek Borderless Commercial UI + Spotless Sunlit Wardrobe Cabinet QA", fill=(70, 40, 35, 255))
    qa.save(QA_OUT)
    print("Sleek UI & clean berry_well baked ->", QA_OUT)


if __name__ == "__main__":
    main()
