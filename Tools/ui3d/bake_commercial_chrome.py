#!/usr/bin/env python3
"""Bake Tier-0 commercial casual UI chrome assets into Assets/DressSort/AtlasSources/Ui3D/.

Processes 3 hand-painted boutique UI sheets generated on pure #FFFFFF backgrounds:
  1. Sheet 1 (Hero CTAs + Recessed Gold-Cocoa Currency Tray + Round Plus + Squircle Close):
     - hero_btn_emerald.png (640x162, simple Hero CTA)
     - hero_btn_rose.png    (520x132, simple Hero CTA)
     - hud_currency_tray.png (448x128, seamless 3-slice border=(76,0,76,0))
     - btn_plus_emerald.png (128x128, simple round jewel)
     - btn_close_rose.png   (144x144, simple squircle jewel)
  2. Sheet 2 (5-Color Boutique Glazed Gem Buttons with Brushed Champagne-Gold Trim):
     - soft_bar_lime.png & lobby_lime.png   (448x148, seamless 3-slice border=(86,0,86,0))
     - soft_bar_rose.png & lobby_pink.png   (448x148, seamless 3-slice border=(86,0,86,0))
     - soft_bar_blue.png & lobby_blue.png   (448x148, seamless 3-slice border=(86,0,86,0))
     - soft_bar_mango.png                   (448x148, seamless 3-slice border=(86,0,86,0))
     - soft_bar_slate.png                   (448x148, seamless 3-slice border=(86,0,86,0))
  3. Sheet 3 (3-Color Sculpted Silk & Champagne-Gold Folded Modal Title Ribbons):
     - modal_ribbon_rose.png (680x210, simple preserveAspect)
     - modal_ribbon_aqua.png (680x210, simple preserveAspect)
     - modal_ribbon_gold.png (680x210, simple preserveAspect)

Outputs dark-canvas QA contact sheet at tmp/commercial_chrome_qa.png for visual verification.
"""
from __future__ import annotations

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageEnhance

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets/DressSort/AtlasSources/Ui3D"
SCRATCH = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")

SHEET1 = SCRATCH / "ui_toy_sheet1_hero_hud_1797260155148.jpg"
SHEET2 = SCRATCH / "ui_toy_sheet2_buttons_5color_1797260150893.jpg"
SHEET3 = SCRATCH / "ui_toy_sheet3_modal_ribbons_1797260146255.jpg"
QA_OUT = ROOT / "tmp/commercial_chrome_qa.png"


def extract_white_bg_floodfill(crop: Image.Image, white_thresh: int = 246, chroma_max: int = 9) -> Image.Image:
    """Cream-safe outer-border flood-fill background removal with white-fringe color decontamination.

    Uses strict neutral-white detection (lum >= 246 & chroma <= 9 & R-B <= 7) so warm marshmallow-cream
    outer bezels stay 100% plump and un-bitten while pure #FFFFFF background is cleanly stripped.
    """
    rgb = np.asarray(crop.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)
    warmth = rgb[:, :, 0] - rgb[:, :, 2]
    is_bg_cand = (lum >= white_thresh) & (chroma <= chroma_max) & (warmth <= 7.0)

    visited = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()
    for x in range(w):
        if is_bg_cand[0, x]:
            visited[0, x] = True
            q.append((0, x))
        if is_bg_cand[h - 1, x] and not visited[h - 1, x]:
            visited[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_bg_cand[y, 0] and not visited[y, 0]:
            visited[y, 0] = True
            q.append((y, 0))
        if is_bg_cand[y, w - 1] and not visited[y, w - 1]:
            visited[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not visited[ny, nx] and is_bg_cand[ny, nx]:
                visited[ny, nx] = True
                q.append((ny, nx))

    alpha = np.where(visited, 0.0, 255.0).astype(np.float32)

    # Identify 1-2px transition rim adjacent to background and feather + decontaminate white bleed
    bg = visited
    adj1 = np.zeros_like(bg)
    adj1[1:, :] |= bg[:-1, :]
    adj1[:-1, :] |= bg[1:, :]
    adj1[:, 1:] |= bg[:, :-1]
    adj1[:, :-1] |= bg[:, 1:]
    rim1 = (~bg) & adj1

    adj2 = np.zeros_like(bg)
    adj2[1:, :] |= rim1[:-1, :]
    adj2[:-1, :] |= rim1[1:, :]
    adj2[:, 1:] |= rim1[:, :-1]
    adj2[:, :-1] |= rim1[:, 1:]
    rim2 = (~bg) & (~rim1) & adj2

    # Estimate soft alpha on rim1 & rim2 based on pure neutral whiteness (protecting warm cream bevels!)
    for mask, lo, hi in ((rim1, 224.0, 254.0), (rim2, 238.0, 255.0)):
        if not mask.any():
            continue
        r_lum = lum[mask]
        r_chr = chroma[mask]
        neutral = np.clip(1.0 - r_chr / 20.0, 0.0, 1.0)
        whiteness = np.clip((r_lum - lo) / (hi - lo), 0.0, 1.0) * neutral
        a_new = np.clip((1.0 - whiteness) * 255.0, 0.0, 255.0)
        alpha[mask] = np.minimum(alpha[mask], a_new)

    # White-background color decontamination on semi-transparent rim pixels
    edge = (alpha > 8.0) & (alpha < 250.0)
    out_rgb = rgb.copy()
    if edge.any():
        af = alpha[edge] / 255.0
        for c in range(3):
            fg = (rgb[:, :, c][edge] - (1.0 - af) * 255.0) / np.maximum(af, 0.22)
            out_rgb[:, :, c][edge] = np.clip(fg, 0.0, 255.0)

    alpha[alpha < 10.0] = 0.0
    rgba = np.dstack([out_rgb, alpha]).astype(np.uint8)
    im = Image.fromarray(rgba, "RGBA")
    bbox = im.getbbox()
    return im.crop(bbox) if bbox else im


def detect_row_spans(img: Image.Image, expected: int, min_row_frac: float = 0.08, pad: int = 12):
    arr = np.asarray(img.convert("RGB"), dtype=np.float32)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    chroma = arr.max(axis=2) - arr.min(axis=2)
    fg = (lum < 235) | (chroma > 18)
    row_has = fg.sum(axis=1) > (arr.shape[1] * min_row_frac)
    spans = []
    in_span = False
    start = 0
    for y, flag in enumerate(row_has):
        if flag and not in_span:
            start = y
            in_span = True
        elif not flag and in_span:
            if y - start > 36:
                spans.append((max(0, start - pad), min(arr.shape[0], y + pad)))
            in_span = False
    if in_span and arr.shape[0] - start > 36:
        spans.append((max(0, start - pad), arr.shape[0]))
    if len(spans) != expected:
        raise RuntimeError(f"Expected {expected} rows, detected {len(spans)}: {spans}")
    return spans


def detect_col_spans(crop: Image.Image, expected: int, pad: int = 12):
    arr = np.asarray(crop.convert("RGB"), dtype=np.float32)
    lum = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    chroma = arr.max(axis=2) - arr.min(axis=2)
    fg = (lum < 235) | (chroma > 18)
    col_has = fg.sum(axis=0) > (arr.shape[0] * 0.08)
    spans = []
    in_span = False
    start = 0
    for x, flag in enumerate(col_has):
        if flag and not in_span:
            start = x
            in_span = True
        elif not flag and in_span:
            if x - start > 36:
                spans.append((max(0, start - pad), min(arr.shape[1], x + pad)))
            in_span = False
    if in_span and arr.shape[1] - start > 36:
        spans.append((max(0, start - pad), arr.shape[1]))
    if len(spans) != expected:
        raise RuntimeError(f"Expected {expected} cols, detected {len(spans)}: {spans}")
    return spans


def lift_emerald_freshness(im: Image.Image, sat: float = 1.18, bright: float = 1.07, warm_g: float = 1.05) -> Image.Image:
    """Give emerald hero/plus buttons sunlit vibrant freshness matching Sheet 2 emerald."""
    r, g, b, a = im.split()
    rgb = Image.merge("RGB", (r, g, b))
    rgb = ImageEnhance.Color(rgb).enhance(sat)
    rgb = ImageEnhance.Brightness(rgb).enhance(bright)
    arr = np.asarray(rgb, dtype=np.float32)
    # Slightly lift green channel relative to blue on green pixels (not gold rim)
    is_green = (arr[:, :, 1] > arr[:, :, 0] + 18) & (arr[:, :, 1] > arr[:, :, 2] + 10)
    arr[:, :, 1][is_green] = np.clip(arr[:, :, 1][is_green] * warm_g, 0, 255)
    arr[:, :, 0][is_green] = np.clip(arr[:, :, 0][is_green] * 1.10, 0, 255)
    out = np.dstack([arr.astype(np.uint8), np.asarray(a)])
    return Image.fromarray(out, "RGBA")


def bake_seamless_3slice(rgba: Image.Image, target_w: int, target_h: int, cap_px: int,
                         preserve_left_sheen: bool = False) -> Image.Image:
    """Bake a mathematically seamless horizontal 3-slice pill (border = (cap_px, 0, cap_px, 0))."""
    bbox = rgba.getbbox()
    if not bbox:
        raise RuntimeError("Empty RGBA")
    trimmed = rgba.crop(bbox)
    tw, th = trimmed.size

    # Scale proportionally so inner height == target_h - 4 (2px clean vertical transparent pad)
    pad_y = 2
    inner_h = target_h - 2 * pad_y
    scale = inner_h / float(th)
    scaled_w = max(target_w, int(round(tw * scale)))
    scaled = trimmed.resize((scaled_w, inner_h), Image.Resampling.LANCZOS)
    sarr = np.asarray(scaled, dtype=np.float32)

    # Symmetrize base profile if not preserving directional sheen
    if not preserve_left_sheen:
        mid = scaled_w // 2
        left = sarr[:, :mid, :]
        right = sarr[:, scaled_w - mid:, :][:, ::-1, :]
        sym_l = 0.5 * (left + right)
        if scaled_w % 2 == 1:
            sarr = np.concatenate([sym_l, sarr[:, mid:mid + 1, :], sym_l[:, ::-1, :]], axis=1)
        else:
            sarr = np.concatenate([sym_l, sym_l[:, ::-1, :]], axis=1)

    # Sample rock-solid uniform vertical cross-section from dead-center band
    c0 = scaled_w // 2 - 28
    c1 = scaled_w // 2 + 28
    center_col = np.median(sarr[:, c0:c1, :], axis=1, keepdims=True)

    # Build output canvas with 2px transparent safety margin left/right/top/bottom
    pad_x = 2
    inner_w = target_w - 2 * pad_x
    core = np.zeros((inner_h, inner_w, 4), dtype=np.float32)
    core[:, :, :] = center_col

    cap_inner = cap_px - pad_x
    blend = 16
    keep = max(24, cap_inner - blend)

    # Left cap verbatim + smoothstep feather into uniform center_col
    core[:, :keep, :] = sarr[:, :keep, :]
    for i in range(blend):
        u = (i + 1) / float(blend + 1)
        t = u * u * (3.0 - 2.0 * u)
        x = keep + i
        core[:, x, :] = sarr[:, x, :] * (1.0 - t) + center_col[:, 0, :] * t

    # Right cap: either mirror left or take right end of sarr
    if preserve_left_sheen:
        core[:, inner_w - keep:, :] = sarr[:, scaled_w - keep:, :]
        for i in range(blend):
            u = (i + 1) / float(blend + 1)
            t = u * u * (3.0 - 2.0 * u)
            rx_out = inner_w - keep - 1 - i
            rx_src = scaled_w - keep - 1 - i
            core[:, rx_out, :] = sarr[:, rx_src, :] * (1.0 - t) + center_col[:, 0, :] * t
    else:
        half = inner_w // 2
        core[:, inner_w - half:, :] = core[:, :half, :][:, ::-1, :]

    core[:, :, 3] = np.where(core[:, :, 3] < 8.0, 0.0, core[:, :, 3])
    out = np.zeros((target_h, target_w, 4), dtype=np.float32)
    out[pad_y:pad_y + inner_h, pad_x:pad_x + inner_w, :] = core
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA")


def fit_simple_rgba(rgba: Image.Image, target_w: int, target_h: int, pad: int = 3,
                    symmetrize: bool = False) -> Image.Image:
    bbox = rgba.getbbox()
    trimmed = rgba.crop(bbox) if bbox else rgba
    if symmetrize:
        arr = np.asarray(trimmed, dtype=np.float32)
        tw = arr.shape[1]
        mid = tw // 2
        sym_l = 0.5 * (arr[:, :mid, :] + arr[:, tw - mid:, :][:, ::-1, :])
        if tw % 2 == 1:
            arr = np.concatenate([sym_l, arr[:, mid:mid + 1, :], sym_l[:, ::-1, :]], axis=1)
        else:
            arr = np.concatenate([sym_l, sym_l[:, ::-1, :]], axis=1)
        trimmed = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")
    tw, th = trimmed.size
    avail_w = target_w - 2 * pad
    avail_h = target_h - 2 * pad
    s = min(avail_w / float(tw), avail_h / float(th))
    nw = max(1, int(round(tw * s)))
    nh = max(1, int(round(th * s)))
    resized = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    canvas.paste(resized, ((target_w - nw) // 2, (target_h - nh) // 2))
    return canvas


def sim_3slice(im: Image.Image, w: int, h: int, cap_px: int) -> Image.Image:
    scale = h / float(im.height)
    cw = min(int(round(cap_px * scale)), int(w * 0.46))
    left = im.crop((0, 0, cap_px, im.height)).resize((cw, h), Image.Resampling.LANCZOS)
    right = im.crop((im.width - cap_px, 0, im.width, im.height)).resize((cw, h), Image.Resampling.LANCZOS)
    mid = im.crop((cap_px, 0, im.width - cap_px, im.height)).resize((max(1, w - 2 * cw), h), Image.Resampling.LANCZOS)
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    out.paste(left, (0, 0))
    out.paste(mid, (cw, 0))
    out.paste(right, (w - cw, 0))
    return out


def tight_crop_rgba(rgba: Image.Image, target_h: int, pad: int = 3) -> Image.Image:
    """Scale strictly to target_h with exact native aspect ratio and minimal padding (zero dead side air)."""
    bbox = rgba.getbbox()
    trimmed = rgba.crop(bbox) if bbox else rgba
    tw, th = trimmed.size
    inner_h = target_h - 2 * pad
    s = inner_h / float(th)
    nw = max(1, int(round(tw * s)))
    resized = trimmed.resize((nw, inner_h), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (nw + 2 * pad, target_h), (0, 0, 0, 0))
    canvas.paste(resized, (pad, pad))
    return canvas


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    # --- 1. Sheet 1: Hero CTAs + Currency Tray + Plus & Close Jewels ---
    s1 = Image.open(SHEET1).convert("RGB")
    s1_rows = detect_row_spans(s1, expected=4)
    hero_em_raw = extract_white_bg_floodfill(s1.crop((0, s1_rows[0][0], s1.width, s1_rows[0][1])))
    hero_em = bake_seamless_3slice(hero_em_raw, target_w=548, target_h=168, cap_px=96, preserve_left_sheen=True)

    hero_rs_raw = extract_white_bg_floodfill(s1.crop((0, s1_rows[1][0], s1.width, s1_rows[1][1])))
    hero_rs = bake_seamless_3slice(hero_rs_raw, target_w=432, target_h=142, cap_px=84, preserve_left_sheen=True)

    tray_raw = extract_white_bg_floodfill(s1.crop((0, s1_rows[2][0], s1.width, s1_rows[2][1])))
    hud_tray = bake_seamless_3slice(tray_raw, target_w=448, target_h=128, cap_px=76, preserve_left_sheen=False)

    row4 = s1.crop((0, s1_rows[3][0], s1.width, s1_rows[3][1]))
    r4_cols = detect_col_spans(row4, expected=2)
    plus_raw = extract_white_bg_floodfill(row4.crop((r4_cols[0][0], 0, r4_cols[0][1], row4.height)))
    btn_plus = fit_simple_rgba(plus_raw, 128, 128, pad=3)

    close_raw = extract_white_bg_floodfill(row4.crop((r4_cols[1][0], 0, r4_cols[1][1], row4.height)))
    btn_close = fit_simple_rgba(close_raw, 144, 144, pad=3)

    hero_em.save(OUT_DIR / "hero_btn_emerald.png")
    hero_rs.save(OUT_DIR / "hero_btn_rose.png")
    hud_tray.save(OUT_DIR / "hud_currency_tray.png")
    btn_plus.save(OUT_DIR / "btn_plus_emerald.png")
    btn_close.save(OUT_DIR / "btn_close_rose.png")
    print("Sheet 1 baked: hero_btn_emerald, hero_btn_rose, hud_currency_tray, btn_plus_emerald, btn_close_rose")

    # --- 2. Sheet 2: 5-Color Boutique Glazed Gem 3-Slice Buttons ---
    s2 = Image.open(SHEET2).convert("RGB")
    s2_rows = detect_row_spans(s2, expected=5)
    s2_targets = [
        ("soft_bar_lime",  ["lobby_lime"]),
        ("soft_bar_rose",  ["lobby_pink"]),
        ("soft_bar_blue",  ["lobby_blue"]),
        ("soft_bar_mango", []),
        ("soft_bar_slate", []),
    ]
    baked_bars = {}
    for idx, (primary, aliases) in enumerate(s2_targets):
        raw = extract_white_bg_floodfill(s2.crop((0, s2_rows[idx][0], s2.width, s2_rows[idx][1])))
        # Keep natural left-lit upper sheen while homogenizing straight middle band for 0-seam 9-slice
        bar = bake_seamless_3slice(raw, target_w=448, target_h=148, cap_px=86, preserve_left_sheen=True)
        bar.save(OUT_DIR / f"{primary}.png")
        for al in aliases:
            bar.save(OUT_DIR / f"{al}.png")
        baked_bars[primary] = bar
    print("Sheet 2 baked: 5-color 3-slice buttons (448x148, cap=86px)")

    # --- 3. Sheet 3: 3-Color Silk & Champagne-Gold Folded Modal Title Ribbons ---
    s3 = Image.open(SHEET3).convert("RGB")
    s3_rows = detect_row_spans(s3, expected=3)
    s3_names = ["modal_ribbon_rose", "modal_ribbon_aqua", "modal_ribbon_gold"]
    ribbons = {}
    for idx, name in enumerate(s3_names):
        raw = extract_white_bg_floodfill(s3.crop((0, s3_rows[idx][0], s3.width, s3_rows[idx][1])))
        rib = fit_simple_rgba(raw, 680, 210, pad=4, symmetrize=True)
        rib.save(OUT_DIR / f"{name}.png")
        ribbons[name] = rib
    print("Sheet 3 baked: modal_ribbon_rose, modal_ribbon_aqua, modal_ribbon_gold (680x210)")

    # --- 4. Render Dark-Plum Boutique QA Contact Sheet (verify 0 white halo & 3-width 9-slice) ---
    qa = Image.new("RGBA", (1440, 1180), (42, 28, 34, 255))
    draw = ImageDraw.Draw(qa)

    # Left column: Hero buttons, currency tray at 2 sizes, round plus & close, and 3 ribbons
    qa.alpha_composite(hero_em.resize((480, 122), Image.Resampling.LANCZOS), (36, 30))
    qa.alpha_composite(hero_rs.resize((400, 103), Image.Resampling.LANCZOS), (36, 174))
    qa.alpha_composite(sim_3slice(hud_tray, 276, 84, 76), (36, 302))
    qa.alpha_composite(sim_3slice(hud_tray, 220, 48, 76), (336, 320))
    qa.alpha_composite(btn_plus.resize((80, 80), Image.Resampling.LANCZOS), (36, 410))
    qa.alpha_composite(btn_close.resize((96, 96), Image.Resampling.LANCZOS), (146, 402))

    ry = 530
    for name in s3_names:
        qa.alpha_composite(ribbons[name].resize((600, 185), Image.Resampling.LANCZOS), (36, ry))
        ry += 205

    # Right column: 5-color 3-slice buttons tested at 3 real widths (Wide CTA, Medium Popup, Mini Pill)
    by = 36
    for primary, _ in s2_targets:
        im = baked_bars[primary]
        qa.alpha_composite(sim_3slice(im, 460, 116, 86), (700, by))
        qa.alpha_composite(sim_3slice(im, 210, 62, 86), (1184, by + 6))
        qa.alpha_composite(sim_3slice(im, 130, 44, 86), (1184, by + 76))
        by += 156

    draw.text((36, 8), "Commercial UI Chrome QA (Dark Plum BG: Zero White Halo + Exact 3-Slice Proportions)", fill=(255, 240, 210, 255))
    qa.save(QA_OUT)
    print(f"QA contact sheet written: {QA_OUT}")


if __name__ == "__main__":
    main()
