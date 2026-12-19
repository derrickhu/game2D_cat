#!/usr/bin/env python3
"""
Phase 0 3D Casual UI Asset Processor for game2D_cat.

Splits 2x2 / 3x2 white-background sheets generated via built-in image-generator,
removes backgrounds using rembg + BiRefNet (birefnet-general, CPUExecutionProvider),
decontaminates white anti-aliased fringes, trims & pads each asset to crisp 4x-aligned
RGBA32 PNGs inside Assets/DressSort/AtlasSources/Ui3D/ (NEVER inside Resources/),
and renders dark-slate + warm-cream QA contact sheets for visual inspection.

Usage:
    /usr/bin/python3 Tools/ui3d/process_ui3d_assets.py
    /usr/bin/python3 Tools/ui3d/process_ui3d_assets.py --only btn_mint ico_rank
    /usr/bin/python3 Tools/ui3d/process_ui3d_assets.py --raw-dir Tools/ui3d/raw_sheets
"""
from __future__ import annotations

import argparse
import json
import os
import sys
import time
from collections import deque
from dataclasses import dataclass
from typing import Dict, List, Optional, Tuple

os.environ["OMP_NUM_THREADS"] = "8"

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from rembg import new_session, remove

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEFAULT_RAW_DIR = os.path.join(REPO_ROOT, "Tools", "ui3d", "raw_sheets")
DEFAULT_OUT_DIR = os.path.join(REPO_ROOT, "Assets", "DressSort", "AtlasSources", "Ui3D")
DEFAULT_QA_DIR = os.path.join(REPO_ROOT, "Tools", "ui3d")


@dataclass(frozen=True)
class AssetSpec:
    name: str
    category: str  # "pill" | "frame" | "wing" | "icon"
    canvas_w: int
    canvas_h: int
    pad: int
    # Recommended Unity 9-slice border (left, bottom, right, top); None = Simple sprite
    border: Optional[Tuple[int, int, int, int]] = None
    # True for closed pale-cream frames on #FFFFFF where BiRefNet eats the pale interior;
    # uses exterior flood-fill + anti-aliased white un-premultiply boundary matting instead.
    closed_light_frame: bool = False


# All 26 P0 UI3D assets (total area ~55% of one 2048x2048 ASTC_4x4 Ui3DCore.spriteatlas)
ASSETS: Dict[str, AssetSpec] = {
    # 9-slice horizontal candy-jelly buttons & HUD pill (tight 8px margin, multiples of 4)
    "btn_mint": AssetSpec("btn_mint", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "btn_rose": AssetSpec("btn_rose", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "btn_gold": AssetSpec("btn_gold", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "btn_emerald": AssetSpec("btn_emerald", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "btn_sky": AssetSpec("btn_sky", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "btn_cocoa": AssetSpec("btn_cocoa", "pill", 384, 192, 8, (108, 60, 108, 56)),
    "pill_hud": AssetSpec("pill_hud", "pill", 320, 160, 8, (96, 48, 96, 48)),
    # 9-slice square cream card & booster slot (384x384, multiples of 4)
    "panel_cream": AssetSpec("panel_cream", "frame", 384, 384, 8, (96, 104, 96, 96), closed_light_frame=True),
    "card_slot": AssetSpec("card_slot", "frame", 384, 384, 8, (96, 104, 96, 96)),
    # 6 frameless 3D sculpted Home wing icons (320x320, ~3x oversampled for 104px UI)
    "ico_rank": AssetSpec("ico_rank", "wing", 320, 320, 12, None),
    "ico_checkin": AssetSpec("ico_checkin", "wing", 320, 320, 12, None),
    "ico_club": AssetSpec("ico_club", "wing", 320, 320, 12, None),
    "ico_workshop": AssetSpec("ico_workshop", "wing", 320, 320, 12, None),
    "ico_quest": AssetSpec("ico_quest", "wing", 320, 320, 12, None),
    "ico_event": AssetSpec("ico_event", "wing", 320, 320, 12, None),
    # 11 Top HUD & In-Level Booster 3D icons (256x256, ~2.5-4x oversampled)
    "ico_energy": AssetSpec("ico_energy", "icon", 256, 256, 10, None),
    "ico_star": AssetSpec("ico_star", "icon", 256, 256, 10, None),
    "ico_crown": AssetSpec("ico_crown", "icon", 256, 256, 10, None),
    "ico_steps": AssetSpec("ico_steps", "icon", 256, 256, 10, None),
    "ico_pause": AssetSpec("ico_pause", "icon", 256, 256, 10, None),
    "ico_profile": AssetSpec("ico_profile", "icon", 256, 256, 10, None, closed_light_frame=True),
    "ico_ad_play": AssetSpec("ico_ad_play", "icon", 256, 256, 10, None),
    "ico_swap": AssetSpec("ico_swap", "icon", 256, 256, 10, None),
    "ico_undo": AssetSpec("ico_undo", "icon", 256, 256, 10, None),
    "ico_shuffle": AssetSpec("ico_shuffle", "icon", 256, 256, 10, None),
    "ico_hook": AssetSpec("ico_hook", "icon", 256, 256, 10, None),
}

# Canonical sheet layouts (rows x cols, row-major order)
SHEET_LAYOUTS: Dict[str, Tuple[int, int, List[str]]] = {
    "sheet1_buttons_a": (2, 2, ["btn_mint", "btn_rose", "btn_gold", "btn_emerald"]),
    "sheet2_frames": (2, 3, ["btn_sky", "btn_cocoa", "pill_hud", "panel_cream", "card_slot", "ico_profile"]),
    "sheet3_home_wings": (2, 3, ["ico_rank", "ico_checkin", "ico_club", "ico_workshop", "ico_quest", "ico_event"]),
    "sheet4_hud_icons": (2, 3, ["ico_energy", "ico_star", "ico_crown", "ico_steps", "ico_pause", "ico_ad_play"]),
    "sheet5_boosters": (2, 2, ["ico_swap", "ico_undo", "ico_shuffle", "ico_hook"]),
}


def find_sheet_file(raw_dir: str, stem: str) -> Optional[str]:
    for ext in (".png", ".jpg", ".jpeg", ".webp"):
        p = os.path.join(raw_dir, stem + ext)
        if os.path.isfile(p):
            return p
    return None


def find_best_split_lines(rgb: np.ndarray, count: int, axis: int) -> List[int]:
    """
    Find optimal white-valley split coordinates along axis (0 = row cuts, 1 = col cuts)
    near expected equal divisions so off-center generated sprites are never clipped.
    """
    length = rgb.shape[axis]
    # Distance from pure white (255,255,255): higher = ink/content
    non_white = (255.0 - rgb.astype(np.float32)).max(axis=2)
    # Content density per row (axis=0) or col (axis=1)
    reduce_axis = 1 if axis == 0 else 0
    # Use 95th percentile + mean to penalize any single colored pixel crossing the cut
    profile = non_white.mean(axis=reduce_axis) + 0.35 * np.percentile(non_white, 97, axis=reduce_axis)

    cuts = [0]
    for i in range(1, count):
        expected = int(round(length * i / count))
        margin = max(12, int(round(length * 0.12)))
        lo = max(cuts[-1] + 16, expected - margin)
        hi = min(length - 16, expected + margin)
        window = profile[lo:hi + 1]
        if window.size == 0:
            cuts.append(expected)
            continue
        # Slight preference for being near expected when tied in a wide white band
        offsets = np.abs(np.arange(lo, hi + 1) - expected).astype(np.float32) / max(1, margin)
        score = window + offsets * 0.25
        best = lo + int(np.argmin(score))
        cuts.append(best)
    cuts.append(length)
    return cuts


def split_sheet(img: Image.Image, rows: int, cols: int) -> List[Image.Image]:
    rgb = np.asarray(img.convert("RGB"))
    y_cuts = find_best_split_lines(rgb, rows, axis=0)
    x_cuts = find_best_split_lines(rgb, cols, axis=1)
    cells: List[Image.Image] = []
    for r in range(rows):
        for c in range(cols):
            cell = img.crop((x_cuts[c], y_cuts[r], x_cuts[c + 1], y_cuts[r + 1]))
            cells.append(cell)
    return cells


def remove_tiny_specks(alpha: np.ndarray, min_pixels: int = 24, min_ratio: float = 0.0006) -> np.ndarray:
    """Drop isolated alpha noise specks while preserving multi-part icons (pause bars, sparkles)."""
    mask = alpha > 0
    h, w = mask.shape
    visited = np.zeros((h, w), dtype=np.bool_)
    components: List[List[Tuple[int, int]]] = []
    for y in range(h):
        xs = np.flatnonzero(mask[y] & ~visited[y])
        for x in xs:
            if visited[y, x]:
                continue
            q = deque([(y, int(x))])
            visited[y, int(x)] = True
            comp: List[Tuple[int, int]] = []
            while q:
                cy, cx = q.popleft()
                comp.append((cy, cx))
                for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                    if 0 <= ny < h and 0 <= nx < w and mask[ny, nx] and not visited[ny, nx]:
                        visited[ny, nx] = True
                        q.append((ny, nx))
            components.append(comp)

    if not components:
        return alpha
    largest = max(len(c) for c in components)
    threshold = max(min_pixels, int(largest * min_ratio))
    out = alpha.copy()
    for comp in components:
        if len(comp) < threshold:
            ys = [p[0] for p in comp]
            xs = [p[1] for p in comp]
            out[ys, xs] = 0
    return out


def cutout_closed_light_frame(cell: Image.Image) -> np.ndarray:
    """
    Halo-free exterior flood-fill + subpixel edge un-premultiply cutout for closed pale-cream
    ceramic frames (e.g. panel_cream, ico_profile) on pure #FFFFFF backgrounds, protecting the
    warm cream interior from BiRefNet transparency punch-through.
    """
    rgb = np.asarray(cell.convert("RGB"), dtype=np.float32)
    h, w, _ = rgb.shape
    # Distance from pure white (255, 255, 255)
    dist = np.sqrt(((255.0 - rgb) ** 2).mean(axis=2))
    # Exterior pure-white region flood-filled from image perimeter only
    bg_candidate = dist < 14.0
    bg = np.zeros((h, w), dtype=np.bool_)
    q = deque()
    for x in range(w):
        if bg_candidate[0, x] and not bg[0, x]:
            bg[0, x] = True
            q.append((0, x))
        if bg_candidate[h - 1, x] and not bg[h - 1, x]:
            bg[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if bg_candidate[y, 0] and not bg[y, 0]:
            bg[y, 0] = True
            q.append((y, 0))
        if bg_candidate[y, w - 1] and not bg[y, w - 1]:
            bg[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not bg[ny, nx] and bg_candidate[ny, nx]:
                bg[ny, nx] = True
                q.append((ny, nx))

    # Build crisp alpha: 0 on exterior bg, smooth anti-aliased ramp on 2px exterior boundary, 255 inside
    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)
    # 1px dilation of bg identifies exterior rim pixels that may carry white anti-alias bleed
    bg_pad = np.pad(bg, ((2, 2), (2, 2)), mode="constant", constant_values=True)
    near1 = (
        bg_pad[1:h + 1, 2:w + 2] | bg_pad[3:h + 3, 2:w + 2] |
        bg_pad[2:h + 2, 1:w + 1] | bg_pad[2:h + 2, 3:w + 3] |
        bg_pad[1:h + 1, 1:w + 1] | bg_pad[1:h + 1, 3:w + 3] |
        bg_pad[3:h + 3, 1:w + 1] | bg_pad[3:h + 3, 3:w + 3]
    )
    rim = (~bg) & near1
    # Map distance on 1px rim smoothly into [0..255] so outer curve has zero jagged stair-step & zero white halo
    rim_alpha = np.clip((dist - 10.0) / 38.0, 0.0, 1.0) * 255.0
    alpha[rim] = rim_alpha[rim]

    rgba = np.concatenate([rgb, alpha[:, :, None]], axis=2)
    return decontaminate_white_fringe(np.clip(rgba, 0, 255).astype(np.uint8), alpha_cutoff=14)


def decontaminate_white_fringe(rgba: np.ndarray, alpha_cutoff: int = 14) -> np.ndarray:
    """
    Eliminate white halo fringes from BiRefNet cutouts against #FFFFFF backgrounds:
    1) Zero alpha dust below alpha_cutoff.
    2) Un-premultiply white background bleed on semi-transparent boundary pixels (alpha in [cutoff, 245]).
    3) Zero RGB on fully transparent pixels so mip/bilinear taps never sample #FFFFFF!
    """
    arr = rgba.copy().astype(np.float32)
    a = arr[:, :, 3]
    a[a < alpha_cutoff] = 0.0

    # Remove tiny isolated dust specks
    a_u8 = remove_tiny_specks(a.astype(np.uint8))
    a = a_u8.astype(np.float32)
    arr[:, :, 3] = a

    # Semi-transparent edge un-premultiply against white (255, 255, 255)
    edge = (a >= alpha_cutoff) & (a < 248.0)
    if np.any(edge):
        alpha_norm = np.clip(a[edge] / 255.0, 0.18, 1.0)[:, None]
        rgb_edge = arr[edge, :3]
        # True foreground color if blended over white: fg = (obs - (1 - a) * 255) / a
        unpremul = np.clip((rgb_edge - (1.0 - alpha_norm) * 255.0) / alpha_norm, 0.0, 255.0)
        # Blend strongly on pale fringes while avoiding harsh darkening on intentional white highlights
        luma = 0.299 * rgb_edge[:, 0] + 0.587 * rgb_edge[:, 1] + 0.114 * rgb_edge[:, 2]
        weight = np.clip((luma - 140.0) / 115.0, 0.25, 0.92)[:, None]
        arr[edge, :3] = rgb_edge * (1.0 - weight) + unpremul * weight

    # Dilate opaque edge colors by 1px into fully-transparent neighbors (alpha stays 0)
    # so Unity bilinear texture sampling NEVER bleeds white or black!
    opaque = a > 0
    if np.any(opaque):
        rgb = arr[:, :, :3]
        empty = ~opaque
        padded_rgb = np.pad(rgb, ((1, 1), (1, 1), (0, 0)), mode="edge")
        padded_a = np.pad(a, ((1, 1), (1, 1)), mode="constant", constant_values=0.0)
        acc_rgb = np.zeros_like(rgb)
        acc_w = np.zeros(a.shape, dtype=np.float32)
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                if dy == 0 and dx == 0:
                    continue
                na = padded_a[1 + dy:1 + dy + a.shape[0], 1 + dx:1 + dx + a.shape[1]]
                nrgb = padded_rgb[1 + dy:1 + dy + a.shape[0], 1 + dx:1 + dx + a.shape[1]]
                acc_rgb += nrgb * na[:, :, None]
                acc_w += na
        bleed = empty & (acc_w > 0.0)
        rgb[bleed] = acc_rgb[bleed] / acc_w[bleed, None]
        still_empty = empty & (acc_w <= 0.0)
        rgb[still_empty] = 0.0
        arr[:, :, :3] = rgb

    return np.clip(arr, 0, 255).astype(np.uint8)


def fit_to_spec(cutout: Image.Image, spec: AssetSpec) -> Tuple[Image.Image, dict]:
    """Trim alpha bbox, resize preserving aspect (or gentle fit for pills), center onto 4x canvas."""
    rgba = cutout.convert("RGBA")
    alpha_band = rgba.split()[3]
    bbox = alpha_band.getbbox()
    if bbox is None:
        raise ValueError(f"Empty cutout (100% transparent) for {spec.name}")

    cropped = rgba.crop(bbox)
    cw, ch = cropped.size
    inner_w = spec.canvas_w - spec.pad * 2
    inner_h = spec.canvas_h - spec.pad * 2

    if spec.category == "pill":
        # Keep authentic horizontal pill proportions, filling target box cleanly
        scale = min(inner_w / cw, inner_h / ch)
        nw = max(4, int(round(cw * scale)))
        nh = max(4, int(round(ch * scale)))
    elif spec.category == "frame":
        scale = min(inner_w / cw, inner_h / ch)
        nw = max(4, int(round(cw * scale)))
        nh = max(4, int(round(ch * scale)))
    else:
        scale = min(inner_w / cw, inner_h / ch)
        nw = max(4, int(round(cw * scale)))
        nh = max(4, int(round(ch * scale)))

    # Premultiplied-alpha resize avoids dark/white bilinear fringes during LANCZOS downscale
    arr = np.asarray(cropped, dtype=np.float32)
    a = arr[:, :, 3:4] / 255.0
    premul = np.concatenate([arr[:, :, :3] * a, arr[:, :, 3:4]], axis=2)
    premul_img = Image.fromarray(np.clip(premul, 0, 255).astype(np.uint8), "RGBA")
    resized_pm = np.asarray(premul_img.resize((nw, nh), Image.Resampling.LANCZOS), dtype=np.float32)
    ra = resized_pm[:, :, 3:4]
    out_rgb = np.zeros_like(resized_pm[:, :, :3])
    nz = ra[:, :, 0] > 1.0
    out_rgb[nz] = np.clip(resized_pm[nz, :3] * 255.0 / ra[nz], 0, 255)
    out_a = np.where(ra < 10.0, 0.0, ra)
    resized_rgba = np.concatenate([out_rgb, out_a], axis=2).astype(np.uint8)
    # Re-run 1px edge color bleed into transparent halo for bilinear safety
    resized_rgba = decontaminate_white_fringe(resized_rgba, alpha_cutoff=10)
    resized = Image.fromarray(resized_rgba, "RGBA")

    canvas = Image.new("RGBA", (spec.canvas_w, spec.canvas_h), (0, 0, 0, 0))
    ox = (spec.canvas_w - nw) // 2
    oy = (spec.canvas_h - nh) // 2
    canvas.paste(resized, (ox, oy), resized)

    # Measure edge-halo metric (average brightness of faint semi-transparent boundary pixels)
    final_arr = np.asarray(canvas, dtype=np.float32)
    fa = final_arr[:, :, 3]
    rim = (fa >= 10) & (fa <= 180)
    rim_luma = float(
        (0.299 * final_arr[rim, 0] + 0.587 * final_arr[rim, 1] + 0.114 * final_arr[rim, 2]).mean()
    ) if np.any(rim) else 0.0
    opaque_ratio = float((fa >= 128).mean())

    # Compute exact 9-slice border adjusted for actual placed content rect
    border = None
    if spec.border is not None:
        if spec.category == "pill":
            cap = min(int(round(nh * 0.48)), int(round(nw * 0.32)))
            left_b = ox + cap
            right_b = (spec.canvas_w - ox - nw) + cap
            top_b = oy + int(round(nh * 0.30))
            bot_b = (spec.canvas_h - oy - nh) + int(round(nh * 0.34))
            border = [left_b, bot_b, right_b, top_b]
        else:
            bx = int(round(nw * 0.28))
            by_top = int(round(nh * 0.28))
            by_bot = int(round(nh * 0.30))
            border = [ox + bx, (spec.canvas_h - oy - nh) + by_bot, (spec.canvas_w - ox - nw) + bx, oy + by_top]

    meta = {
        "name": spec.name,
        "category": spec.category,
        "size": [spec.canvas_w, spec.canvas_h],
        "content_rect": [ox, oy, nw, nh],
        "opaque_ratio": round(opaque_ratio, 3),
        "rim_luma": round(rim_luma, 1),
        "border_lbrt": border,
    }
    return canvas, meta


def render_contact_sheet(
    out_dir: str,
    names: List[str],
    out_path: str,
    bg_a: Tuple[int, int, int],
    bg_b: Tuple[int, int, int],
    label_color: Tuple[int, int, int],
    title: str,
) -> None:
    cols = 6
    rows = (len(names) + cols - 1) // cols
    cell_w, cell_h = 260, 220
    header_h = 48
    img = Image.new("RGB", (cols * cell_w, header_h + rows * cell_h), bg_a)
    draw = ImageDraw.Draw(img)

    # Subtle checkerboard in the body to make alpha & edge halos crystal clear
    tile = 20
    for y in range(header_h, img.height, tile):
        for x in range(0, img.width, tile):
            if ((x // tile) + ((y - header_h) // tile)) % 2 == 1:
                draw.rectangle([x, y, x + tile - 1, y + tile - 1], fill=bg_b)

    draw.rectangle([0, 0, img.width, header_h], fill=bg_b)
    draw.text((16, 14), title, fill=label_color)

    for idx, name in enumerate(names):
        p = os.path.join(out_dir, f"{name}.png")
        r, c = divmod(idx, cols)
        x0 = c * cell_w
        y0 = header_h + r * cell_h
        draw.rectangle([x0, y0, x0 + cell_w - 1, y0 + cell_h - 1], outline=bg_b, width=1)
        if not os.path.isfile(p):
            draw.text((x0 + 12, y0 + 90), f"MISSING: {name}", fill=(255, 90, 90))
            continue
        sp = Image.open(p).convert("RGBA")
        sw, sh = sp.size
        scale = min((cell_w - 28) / sw, (cell_h - 46) / sh)
        tw, th = max(1, int(round(sw * scale))), max(1, int(round(sh * scale)))
        thumb = sp.resize((tw, th), Image.Resampling.LANCZOS)
        px = x0 + (cell_w - tw) // 2
        py = y0 + 8 + (cell_h - 42 - th) // 2
        img.paste(thumb, (px, py), thumb)
        draw.text((x0 + 10, y0 + cell_h - 28), f"{name} ({sw}x{sh})", fill=label_color)

    img.save(out_path, "PNG")
    print(f"QA sheet saved: {out_path}", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser(description="Split & BiRefNet-cutout Phase 0 UI3D assets")
    parser.add_argument("--raw-dir", default=DEFAULT_RAW_DIR, help="Directory with raw sheet or single PNGs")
    parser.add_argument("--out-dir", default=DEFAULT_OUT_DIR, help="Output directory (Assets/DressSort/AtlasSources/Ui3D)")
    parser.add_argument("--qa-dir", default=DEFAULT_QA_DIR, help="Directory for QA contact sheets & manifest")
    parser.add_argument("--model", default="birefnet-general", help="rembg model (default: birefnet-general)")
    parser.add_argument("--alpha-cutoff", type=int, default=14, help="Alpha dust cutoff (default: 14)")
    parser.add_argument("--only", nargs="*", help="Process only specific asset names")
    args = parser.parse_args()

    os.makedirs(args.out_dir, exist_ok=True)
    os.makedirs(args.qa_dir, exist_ok=True)

    wanted = set(args.only) if args.only else set(ASSETS.keys())
    unknown = wanted - set(ASSETS.keys())
    if unknown:
        print(f"Error: unknown asset names: {sorted(unknown)}", file=sys.stderr)
        return 2

    # Collect raw cells: individual <name>.png takes priority over sheet cells
    raw_cells: Dict[str, Image.Image] = {}
    for name in sorted(wanted):
        single = find_sheet_file(args.raw_dir, name)
        if single:
            raw_cells[name] = Image.open(single).convert("RGB")
            print(f"Loaded single input: {name} <- {os.path.basename(single)}", flush=True)

    for sheet_stem, (rows, cols, names) in SHEET_LAYOUTS.items():
        needed_from_sheet = [n for n in names if n in wanted and n not in raw_cells]
        if not needed_from_sheet:
            continue
        sheet_path = find_sheet_file(args.raw_dir, sheet_stem)
        if not sheet_path:
            print(f"WARNING: missing sheet {sheet_stem} in {args.raw_dir} (needed: {needed_from_sheet})", flush=True)
            continue
        sheet_img = Image.open(sheet_path).convert("RGB")
        print(f"Splitting {os.path.basename(sheet_path)} ({sheet_img.size}) -> {rows}x{cols}", flush=True)
        cells = split_sheet(sheet_img, rows, cols)
        for name, cell in zip(names, cells):
            if name in wanted and name not in raw_cells:
                raw_cells[name] = cell

    if not raw_cells:
        print(f"No raw UI3D inputs found in {args.raw_dir}. Waiting for image-generator sheets.", flush=True)
        return 1

    # The video clapper now uses a standalone transparent toy sprite.
    ordered = [n for n in ASSETS if n in raw_cells and n != "ico_ad_play"]
    needs_birefnet = any(not ASSETS[n].closed_light_frame for n in ordered)
    session = None
    t0 = time.time()
    if needs_birefnet:
        print(f"Loading rembg model '{args.model}' on CPUExecutionProvider...", flush=True)
        session = new_session(args.model, providers=["CPUExecutionProvider"])
        print(f"Model loaded in {time.time() - t0:.1f}s", flush=True)

    manifest_path = os.path.join(args.qa_dir, "ui3d_manifest.json")
    manifest: Dict[str, dict] = {}
    if os.path.isfile(manifest_path):
        try:
            with open(manifest_path, "r", encoding="utf-8") as f:
                manifest = json.load(f)
        except Exception:
            manifest = {}

    for idx, name in enumerate(ordered, 1):
        spec = ASSETS[name]
        t1 = time.time()
        if spec.closed_light_frame:
            cleaned_arr = cutout_closed_light_frame(raw_cells[name])
            cleaned = Image.fromarray(cleaned_arr, "RGBA")
        else:
            cut = remove(raw_cells[name], session=session)
            cleaned = Image.fromarray(
                decontaminate_white_fringe(np.asarray(cut.convert("RGBA")), alpha_cutoff=args.alpha_cutoff),
                "RGBA",
            )
        final_img, meta = fit_to_spec(cleaned, spec)
        out_path = os.path.join(args.out_dir, f"{name}.png")
        final_img.save(out_path, "PNG", optimize=True)
        kb = os.path.getsize(out_path) / 1024.0
        meta["kb"] = round(kb, 1)
        manifest[name] = meta
        print(
            f"[{idx:02d}/{len(ordered):02d}] {name}.png -> {spec.canvas_w}x{spec.canvas_h} "
            f"({kb:.1f} KB, opaque={meta['opaque_ratio']:.2f}, rimLuma={meta['rim_luma']:.0f}, {time.time() - t1:.1f}s)",
            flush=True,
        )

    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
    print(f"Manifest saved: {manifest_path}", flush=True)

    all_names = list(ASSETS.keys())
    render_contact_sheet(
        args.out_dir,
        all_names,
        os.path.join(args.qa_dir, "qa_contact_dark.png"),
        bg_a=(35, 39, 51),
        bg_b=(46, 52, 68),
        label_color=(245, 240, 232),
        title=f"Ui3D Cutout QA (Dark Slate — White Halo Check) | {len(ordered)} processed",
    )
    render_contact_sheet(
        args.out_dir,
        all_names,
        os.path.join(args.qa_dir, "qa_contact_cream.png"),
        bg_a=(255, 245, 234),
        bg_b=(247, 234, 220),
        label_color=(74, 38, 44),
        title=f"Ui3D Cutout QA (Warm Boutique Cream — Cohesion Check) | {len(ordered)} processed",
    )
    print(f"Finished {len(ordered)}/{len(ASSETS)} assets in {time.time() - t0:.1f}s", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
