#!/usr/bin/env python3
"""Give 2.5D board dresses Parking-Jam-Flow-grade tactile pop against French Blue & Lavender cabinets:
1. Subtle pure-color vibrancy lift (+14% on chromatic pixels, preserving crisp white collars & lace)
2. Gentle specular highlight / shadow S-curve micro-contrast
3. Crisp, ultra-clean dark self-hued vinyl-toy contour rim (~4px at 512px -> ~1.2px on screen, ZERO muddy black!)
4. Soft grounded bottom contact shadow beneath the skirt hem so every dress floats with real 3D volume.

Use --preview first to inspect Before vs After on real French Blue & Lavender backgrounds!
Use --apply to process Wave-1 (Resources/Dress3D/Board25D/dress_*.png) & Wave-2 (ArtCdn/Board25D/*.png) safely
(backups raw originals into tmp/board25d_raw_backup on first run so re-runs are 100% idempotent!).
"""
from __future__ import annotations

import argparse
import shutil
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
WAVE1_DIR = ROOT / "Assets/DressSort/Resources/Dress3D/Board25D"
WAVE2_DIR = ROOT / "Assets/DressSort/ArtCdn/Board25D"
BACKUP_DIR = ROOT / "tmp/board25d_raw_backup"
QA_OUT = ROOT / "tmp/dress_pop_qa.png"


def polish_dress(im: Image.Image) -> Image.Image:
    rgba = im.convert("RGBA")
    w, h = rgba.size
    arr = np.asarray(rgba, dtype=np.float32)
    rgb = arr[:, :, :3] / 255.0
    a = arr[:, :, 3] / 255.0

    # 1. Pure-color vibrancy lift (+15% on chromatic pixels, protects neutral white collars & jet black)
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    cmax = rgb.max(axis=2)
    cmin = rgb.min(axis=2)
    sat = (cmax - cmin) / np.maximum(cmax, 1e-4)
    # Boost mid-to-high saturation hues cleanly, leave neutral whites/blacks untouched
    vib_mask = np.clip((sat - 0.10) / 0.25, 0.0, 1.0) * np.clip(lum / 0.18, 0.0, 1.0)
    sat_gain = 1.0 + 0.16 * vib_mask[:, :, None]
    rgb_vib = np.clip(lum[:, :, None] + (rgb - lum[:, :, None]) * sat_gain, 0.0, 1.0)

    # 2. Crisp gentle 3D S-curve micro-contrast (punchier specular + richer fold shadow)
    # Smooth S-curve around 0.50: keeps highlights luminous and folds sculpted
    s_curve = rgb_vib + 0.065 * np.sin(2.0 * np.pi * (rgb_vib - 0.5))
    rgb_pop = np.clip(s_curve, 0.0, 1.0)

    # 3. Crisp self-hued dark vinyl-toy contour rim (scaled proportionally to sprite size, ~4.5px at 512px)
    scale = max(w, h) / 512.0
    rim_px = max(2, int(round(4.2 * scale)))
    a_u8 = np.clip(a * 255.0, 0, 255).astype(np.uint8)
    a_im = Image.fromarray(a_u8, "L")
    # Dilate alpha cleanly using smooth disk-like MaxFilter + tiny Gaussian AA
    k_odd = rim_px * 2 + 1
    dil = a_im.filter(ImageFilter.MaxFilter(k_odd)).filter(ImageFilter.GaussianBlur(0.85 * scale))
    dil_a = np.asarray(dil, dtype=np.float32) / 255.0

    # Compute dark self-hued contour color by blurring edge RGB outward and darkening + blending with deep royal navy
    # Premultiply rgb_pop by a, blur, divide by blurred a -> smooth nearest-edge color!
    a_blur = np.asarray(a_im.filter(ImageFilter.GaussianBlur(rim_px * 1.4)), dtype=np.float32) / 255.0
    edge_rgb = np.zeros_like(rgb_pop)
    for c in range(3):
        ch = Image.fromarray(np.clip(rgb_pop[:, :, c] * a * 255.0, 0, 255).astype(np.uint8), "L")
        ch_b = np.asarray(ch.filter(ImageFilter.GaussianBlur(rim_px * 1.4)), dtype=np.float32) / 255.0
        edge_rgb[:, :, c] = np.clip(ch_b / np.maximum(a_blur, 0.05), 0.0, 1.0)

    navy_ink = np.array([0.11, 0.14, 0.27], dtype=np.float32)
    rim_rgb = np.clip(edge_rgb * 0.34 + navy_ink * 0.42, 0.0, 1.0)
    # Crisp toy outline opacity ~0.88 so it pops cleanly without looking harsh
    rim_alpha = np.clip(dil_a * 0.88, 0.0, 1.0)

    # 4. Soft grounded drop shadow offset slightly downward (+9px at 512px)
    dy_sh = max(3, int(round(9.5 * scale)))
    sh_src = Image.new("L", (w, h), 0)
    sh_src.paste(a_im, (0, dy_sh))
    sh_blur = np.asarray(sh_src.filter(ImageFilter.GaussianBlur(6.5 * scale)), dtype=np.float32) / 255.0
    sh_alpha = sh_blur * 0.24
    sh_rgb = np.array([0.10, 0.14, 0.30], dtype=np.float32)

    # Composite layers back-to-front: DropShadow -> VinylContourRim -> PoppedDress
    def over(bg_rgb, bg_a, fg_rgb, fg_a):
        out_a = fg_a + bg_a * (1.0 - fg_a)
        safe_a = np.maximum(out_a, 1e-5)[:, :, None]
        out_rgb = (fg_rgb * fg_a[:, :, None] + bg_rgb * (bg_a * (1.0 - fg_a))[:, :, None]) / safe_a
        return np.clip(out_rgb, 0.0, 1.0), np.clip(out_a, 0.0, 1.0)

    c1_rgb, c1_a = over(np.broadcast_to(sh_rgb, rgb_pop.shape), sh_alpha, rim_rgb, rim_alpha)
    final_rgb, final_a = over(c1_rgb, c1_a, rgb_pop, a)

    out = np.dstack([final_rgb * 255.0, final_a * 255.0]).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def run_preview():
    samples = [
        "dress_strawberry.png",
        "dress_teal_sailor.png",
        "dress_black_ribbon.png",
        "dress_lemon_print.png",
        "dress_cherry_red.png",
        "dress_grape_school.png",
    ]
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)
    qa = Image.new("RGBA", (1120, 620), (120, 160, 211, 255))
    draw = ImageDraw.Draw(qa)
    draw.rectangle([0, 310, 1120, 620], fill=(182, 190, 237, 255))
    draw.text((20, 10), "TOP: BEFORE (Flat soft edges)  |  BOTTOM: AFTER (Crisp vinyl-toy rim + vibrancy + soft 3D shadow)", fill=(255, 255, 255, 255))

    for i, fname in enumerate(samples):
        p = WAVE1_DIR / fname
        if not p.exists():
            continue
        raw = Image.open(p).convert("RGBA")
        pop = polish_dress(raw)
        x = 24 + i * 180
        qa.alpha_composite(raw.resize((156, 156), Image.Resampling.LANCZOS), (x, 56))
        qa.alpha_composite(pop.resize((156, 156), Image.Resampling.LANCZOS), (x, 366))
        # Also show a tiny real-board 108px preview beside/below
        qa.alpha_composite(raw.resize((92, 92), Image.Resampling.LANCZOS), (x + 32, 214))
        qa.alpha_composite(pop.resize((92, 92), Image.Resampling.LANCZOS), (x + 32, 524))

    qa.save(QA_OUT)
    print("Preview QA written ->", QA_OUT)


def run_apply():
    BACKUP_DIR.mkdir(parents=True, exist_ok=True)
    targets: list[tuple[str, Path]] = []
    for p in sorted(WAVE1_DIR.glob("dress_*.png")):
        targets.append(("wave1", p))
    for p in sorted(WAVE2_DIR.glob("*.png")):
        # Only dresses (skip icons/props if any)
        if p.name.startswith("prop_") or p.name.startswith("head_") or p.name.startswith("wing_"):
            continue
        targets.append(("wave2", p))

    count = 0
    for tag, p in targets:
        bdir = BACKUP_DIR / tag
        bdir.mkdir(parents=True, exist_ok=True)
        bp = bdir / p.name
        if not bp.exists():
            shutil.copy2(p, bp)
        # Always read from raw backup so re-running is 100% idempotent!
        raw = Image.open(bp).convert("RGBA")
        pop = polish_dress(raw)
        pop.save(p)
        count += 1
    print(f"Polished {count} Board25D dress sprites (idempotent via raw backup).")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", action="store_true")
    ap.add_argument("--apply", action="store_true")
    args = ap.parse_args()
    if args.apply:
        run_apply()
    else:
        run_preview()


if __name__ == "__main__":
    main()
