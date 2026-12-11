#!/usr/bin/env python3
"""Resumable splitter + BiRefNet (`birefnet-general`, CPU-only) cutout generator for all 38 models.

Usage:
  /usr/bin/python3 Tools/ai3d/full_batch/prepare_batch.py --categories dresses wings
  /usr/bin/python3 Tools/ai3d/full_batch/prepare_batch.py --categories heads props
  /usr/bin/python3 Tools/ai3d/full_batch/prepare_batch.py --all
  /usr/bin/python3 Tools/ai3d/full_batch/prepare_batch.py --only head_twin_tails --force
"""
from __future__ import annotations

import argparse
import os
import sys
from pathlib import Path
from typing import Dict, List, Tuple

os.environ.setdefault("OMP_NUM_THREADS", "8")

import numpy as np
from PIL import Image, ImageDraw
from rembg import new_session, remove

sys.path.insert(0, str(Path(__file__).resolve().parent))
from batch_manifest import (  # noqa: E402
    BATCH_DIR,
    CATEGORIES,
    CUTOUT_DIR,
    ITEMS,
    RAW_DIR,
    SHEETS_DIR,
    BatchItem,
    cutout_path_for,
)


def is_blank_white(img: Image.Image) -> bool:
    arr = np.asarray(img.convert("RGB"))
    non_white = ((arr[..., 0] < 244) | (arr[..., 1] < 244) | (arr[..., 2] < 244)).mean()
    return float(non_white) < 0.005


def split_sheet_items(items: List[BatchItem], force: bool = False) -> None:
    RAW_DIR.mkdir(parents=True, exist_ok=True)
    by_sheet: Dict[str, List[BatchItem]] = {}
    for it in items:
        by_sheet.setdefault(it.sheet, []).append(it)

    for sheet_name, s_items in by_sheet.items():
        sheet_path = SHEETS_DIR / sheet_name
        if not sheet_path.is_file():
            continue
        im = Image.open(sheet_path).convert("RGBA")
        w, h = im.size
        # Auto-detect 2x1 horizontal banner vs 2x2 grid
        is_2x1 = (w / max(h, 1)) > 1.45
        cols = 2
        rows = 1 if is_2x1 else 2
        cw, ch = w // cols, h // rows
        pad_x = int(cw * 0.012)
        pad_y = int(ch * 0.012)
        print(f"✂️ Splitting {sheet_name} ({w}x{h}, grid={cols}x{rows}) -> {len(s_items)} target(s)")
        for it in s_items:
            indiv = SHEETS_DIR / f"{it.name}.png"
            if indiv.is_file():
                continue
            out_raw = RAW_DIR / f"{it.name}.png"
            if out_raw.is_file() and not force:
                continue
            col, row = it.quadrant
            if row >= rows:
                print(f"  ⚠️ {it.name} expects row={row} but {sheet_name} is {cols}x{rows}; skipping")
                continue
            x0 = col * cw + pad_x
            y0 = row * ch + pad_y
            x1 = (col + 1) * cw - pad_x
            y1 = (row + 1) * ch - pad_y
            crop = im.crop((x0, y0, x1, y1))
            if is_blank_white(crop):
                print(f"  ⚠️ Blank white cell at {sheet_name} ({col},{row}) for {it.name} — skipped!")
                continue
            crop.save(out_raw, "PNG")
            print(f"  -> raw/{out_raw.name} ({crop.size[0]}x{crop.size[1]})")


def resolve_raw_source(name: str) -> Path | None:
    for p in (SHEETS_DIR / f"{name}.png", RAW_DIR / f"{name}.png"):
        if p.is_file():
            return p
    return None


def cutout_and_center(src: Path, dst: Path, session, alpha_cutoff: int = 12, out_size: int = 1024) -> Image.Image:
    im = Image.open(src).convert("RGBA")
    arr = np.array(im)
    border_a = np.concatenate([arr[0, :, 3], arr[-1, :, 3], arr[:, 0, 3], arr[:, -1, 3]])
    already_cutout = (border_a < 10).mean() > 0.70

    cut = im if already_cutout else remove(im, session=session).convert("RGBA")
    carr = np.array(cut)

    # Alpha dust cleanup (studio remove-background standard)
    carr[carr[..., 3] < alpha_cutoff] = (0, 0, 0, 0)

    ys, xs = np.where(carr[..., 3] >= 20)
    if len(xs) == 0:
        raise RuntimeError(f"Empty cutout after BiRefNet for {src}")

    x0, x1 = int(xs.min()), int(xs.max()) + 1
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    cropped = Image.fromarray(carr[y0:y1, x0:x1], mode="RGBA")
    cw, ch = cropped.size
    inner = int(out_size * 0.78)  # generous ~11% margin on every side for Hunyuan3D-2
    scale = min(inner / max(cw, 1), inner / max(ch, 1))
    nw, nh = max(1, int(round(cw * scale))), max(1, int(round(ch * scale)))
    resized = cropped.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (out_size, out_size), (0, 0, 0, 0))
    canvas.paste(resized, ((out_size - nw) // 2, (out_size - nh) // 2), resized)
    dst.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(dst, "PNG", optimize=True)
    return canvas


def build_category_qa_sheet(cat: str, tiles: List[Tuple[str, Path]]) -> None:
    if not tiles:
        return
    cols = 4
    rows = (len(tiles) + cols - 1) // cols
    cell = 300
    sheet = Image.new("RGB", (cols * cell, rows * cell), (36, 34, 44))
    draw = ImageDraw.Draw(sheet)
    for idx, (name, path) in enumerate(tiles):
        r, c = divmod(idx, cols)
        x0, y0 = c * cell, r * cell
        draw.rectangle((x0 + 4, y0 + 4, x0 + cell - 4, y0 + cell - 4), fill=(48, 46, 58), outline=(92, 88, 110))
        im = Image.open(path).convert("RGBA")
        thumb = im.resize((cell - 26, cell - 42), Image.Resampling.LANCZOS)
        sheet.paste(thumb, (x0 + 13, y0 + 8), thumb)
        draw.text((x0 + 10, y0 + cell - 24), name, fill=(246, 240, 234))
    out_path = BATCH_DIR / f"cutout_qa_{cat}.png"
    sheet.save(out_path, "PNG")
    print(f"🖼️ Cutout QA sheet saved -> {out_path} ({len(tiles)} items)")


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--categories", nargs="*", choices=CATEGORIES, default=[])
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--force", action="store_true")
    args = ap.parse_args()

    selected: List[BatchItem] = []
    if args.only:
        only_set = set(args.only)
        selected = [it for it in ITEMS if it.name in only_set]
    elif args.categories:
        cat_set = set(args.categories)
        selected = [it for it in ITEMS if it.category in cat_set]
    else:
        selected = list(ITEMS)

    split_sheet_items(selected, force=args.force)

    to_cut: List[Tuple[BatchItem, Path, Path]] = []
    ready_by_cat: Dict[str, List[Tuple[str, Path]]] = {}
    for it in selected:
        src = resolve_raw_source(it.name)
        dst = cutout_path_for(it.name)
        if src is None:
            continue
        if dst.is_file() and dst.stat().st_size > 4096 and not args.force:
            print(f"⏭️  Cutout exists: {dst.name}")
            ready_by_cat.setdefault(it.category, []).append((it.name, dst))
        else:
            to_cut.append((it, src, dst))

    if to_cut:
        print(f"🧠 Loading BiRefNet (birefnet-general, CPUExecutionProvider) for {len(to_cut)} image(s)...")
        session = new_session("birefnet-general", providers=["CPUExecutionProvider"])
        for idx, (it, src, dst) in enumerate(to_cut, 1):
            cutout_and_center(src, dst, session)
            print(f"✅ [{idx}/{len(to_cut)}] Cutout {it.name} -> {dst.name} ({dst.stat().st_size // 1024} KB)")
            ready_by_cat.setdefault(it.category, []).append((it.name, dst))

    # Preserve canonical ordering in QA sheets
    order = {it.name: i for i, it in enumerate(ITEMS)}
    for cat, tiles in ready_by_cat.items():
        tiles.sort(key=lambda t: order.get(t[0], 999))
        build_category_qa_sheet(cat, tiles)

    total_ready = sum(len(v) for v in ready_by_cat.values())
    print(f"📊 Ready cutouts for selected scope: {total_ready}/{len(selected)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
