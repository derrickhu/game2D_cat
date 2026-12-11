#!/usr/bin/env python3
"""Prepare P0 Hunyuan3D-2 concept art inputs:
1. Auto-detect either individual PNGs (`<name>.png`) OR 2x2 sheets (`sheet_p0_a.png`, `sheet_p0_b.png`)
   inside Tools/ai3d/p0_concepts/.
2. Split 2x2 sheets cleanly into raw/<name>.png.
3. Run BiRefNet (`birefnet-general`, CPU-only, alpha-cutoff=12) to produce halo-free centered
   transparent PNGs in cutout/<name>.png (ideal 1024x1024 with ~12% transparent margin for Hunyuan3D-2).
4. Render a dark-slate QA contact sheet cutout_qa.png for visual inspection before Colab upload.

Run with:
  /usr/bin/python3 Tools/ai3d/p0_concepts/prepare_p0_inputs.py
"""
from __future__ import annotations

import os
import sys
from pathlib import Path
from typing import Dict, List, Tuple

os.environ.setdefault("OMP_NUM_THREADS", "8")

import numpy as np
from PIL import Image, ImageDraw
from rembg import new_session, remove

CONCEPT_DIR = Path(__file__).resolve().parent
RAW_DIR = CONCEPT_DIR / "raw"
CUTOUT_DIR = CONCEPT_DIR / "cutout"

SHEET_MAP: Dict[str, List[Tuple[str, Tuple[int, int]]]] = {
    "sheet_p0_a.png": [
        ("prop_mystery_box", (0, 0)),
        ("prop_victory_box", (1, 0)),
        ("prop_gold_lock",   (0, 1)),
        ("prop_wing_key",    (1, 1)),
    ],
    "sheet_p0_b.png": [
        ("prop_retro_alarm",  (0, 0)),
        ("prop_lucky_cat",    (1, 0)),
        ("prop_heart_mirror", (0, 1)),
    ],
}

ALL_PROPS = [
    "prop_mystery_box",
    "prop_victory_box",
    "prop_gold_lock",
    "prop_wing_key",
    "prop_retro_alarm",
    "prop_lucky_cat",
    "prop_heart_mirror",
]


def split_sheets_if_present() -> None:
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    for sheet_name, entries in SHEET_MAP.items():
        sheet_path = CONCEPT_DIR / sheet_name
        if not sheet_path.is_file():
            continue
        im = Image.open(sheet_path).convert("RGBA")
        w, h = im.size
        hw, hh = w // 2, h // 2
        # Slight 2% inset avoids any accidental border bleed between quadrants
        pad_x = int(hw * 0.015)
        pad_y = int(hh * 0.015)
        print(f"✂️ Splitting {sheet_name} ({w}x{h}) -> {len(entries)} quadrants")
        for prop_name, (col, row) in entries:
            indiv = CONCEPT_DIR / f"{prop_name}.png"
            if indiv.is_file():
                continue  # Individual image overrides sheet quadrant
            x0 = col * hw + pad_x
            y0 = row * hh + pad_y
            x1 = (col + 1) * hw - pad_x
            y1 = (row + 1) * hh - pad_y
            crop = im.crop((x0, y0, x1, y1))
            out_raw = RAW_DIR / f"{prop_name}.png"
            crop.save(out_raw, "PNG")
            print(f"  -> {out_raw.name} ({crop.size[0]}x{crop.size[1]})")


def resolve_source_image(prop_name: str) -> Path | None:
    for p in (CONCEPT_DIR / f"{prop_name}.png", RAW_DIR / f"{prop_name}.png"):
        if p.is_file():
            return p
    return None


def cutout_and_center(src: Path, dst: Path, session, alpha_cutoff: int = 12, out_size: int = 1024) -> Image.Image:
    im = Image.open(src).convert("RGBA")
    arr = np.array(im)
    # Check if already cleanly transparent (>20% fully transparent border pixels)
    border_a = np.concatenate([arr[0, :, 3], arr[-1, :, 3], arr[:, 0, 3], arr[:, -1, 3]])
    already_cutout = (border_a < 10).mean() > 0.70

    if already_cutout:
        cut = im
    else:
        cut = remove(im, session=session).convert("RGBA")

    carr = np.array(cut)
    # Alpha-dust cleanup (studio remove-background standard: cutoff=12)
    mask_low = carr[..., 3] < alpha_cutoff
    carr[mask_low] = (0, 0, 0, 0)

    # Keep only significant foreground pixels (removes tiny stray specks)
    alpha = carr[..., 3]
    ys, xs = np.where(alpha >= 20)
    if len(xs) == 0:
        raise RuntimeError(f"Empty cutout after BiRefNet for {src}")

    # Trim bbox and center on square transparent canvas with 12% margin
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    cropped = Image.fromarray(carr[y0:y1, x0:x1], mode="RGBA")
    cw, ch = cropped.size
    inner = int(out_size * 0.80)
    scale = min(inner / max(cw, 1), inner / max(ch, 1))
    nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (out_size, out_size), (0, 0, 0, 0))
    canvas.paste(resized, ((out_size - nw) // 2, (out_size - nh) // 2), resized)
    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst, "PNG", optimize=True)
    return canvas


def build_qa_sheet(tiles: List[Tuple[str, Image.Image]], out_path: Path) -> None:
    if not tiles:
        return
    cols = 4
    rows = (len(tiles) + cols - 1) // cols
    cell = 320
    sheet = Image.new("RGB", (cols * cell, rows * cell), (38, 36, 46))
    draw = ImageDraw.Draw(sheet)
    for idx, (name, img) in enumerate(tiles):
        r, c = divmod(idx, cols)
        x0, y0 = c * cell, r * cell
        # Subtle checker/slate cell background so any white halo pops immediately!
        draw.rectangle((x0 + 4, y0 + 4, x0 + cell - 4, y0 + cell - 4), fill=(48, 46, 58), outline=(90, 86, 108))
        thumb = img.resize((cell - 28, cell - 44), Image.Resampling.LANCZOS)
        sheet.paste(thumb, (x0 + 14, y0 + 10), thumb)
        draw.text((x0 + 14, y0 + cell - 26), name, fill=(245, 240, 235))
    sheet.save(out_path, "PNG")
    print(f"🖼️ Cutout QA sheet saved -> {out_path}")


def main() -> int:
    split_sheets_if_present()
    missing = [p for p in ALL_PROPS if resolve_source_image(p) is None]
    if missing:
        print(f"❌ Missing concept images: {', '.join(missing)}", file=sys.stderr)
        return 1

    print("🧠 Loading BiRefNet (birefnet-general, CPUExecutionProvider)...")
    session = new_session("birefnet-general", providers=["CPUExecutionProvider"])

    qa_tiles: List[Tuple[str, Image.Image]] = []
    for prop in ALL_PROPS:
        src = resolve_source_image(prop)
        assert src is not None
        dst = CUTOUT_DIR / f"{prop}.png"
        im = cutout_and_center(src, dst, session)
        print(f"✅ Cutout {prop} ({src.name}) -> {dst.name} ({dst.stat().st_size // 1024} KB)")
        qa_tiles.append((prop, im))

    build_qa_sheet(qa_tiles, CONCEPT_DIR / "cutout_qa.png")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
