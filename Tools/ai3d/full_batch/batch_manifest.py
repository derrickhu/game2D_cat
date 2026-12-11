#!/usr/bin/env python3
"""Canonical manifest for the 38-model Full-Game Colab L4 Hunyuan3D-2 Mega-Batch."""
from __future__ import annotations

from dataclasses import dataclass
from pathlib import Path
from typing import Dict, List, Tuple

REPO_ROOT = Path(__file__).resolve().parents[3]
BATCH_DIR = REPO_ROOT / "Tools" / "ai3d" / "full_batch"
SHEETS_DIR = BATCH_DIR / "sheets"
RAW_DIR = BATCH_DIR / "raw"
CUTOUT_DIR = BATCH_DIR / "inputs"
OUT_HY3D = REPO_ROOT / "Tools" / "ai3d" / "out_hy3d"
HY3D_CLI = REPO_ROOT / "Tools" / "ai3d" / "hunyuan3d_cli.py"


@dataclass(frozen=True)
class BatchItem:
    name: str
    category: str      # dresses | wings | heads | props
    sheet: str         # filename inside sheets/
    quadrant: Tuple[int, int]  # (col, row) in 2x2 grid
    octree: int
    steps: int
    max_faces: int


ITEMS: List[BatchItem] = [
    # === 6 NEW Plump Mini Dresses (octree=288, steps=30, max_faces=22000) ===
    BatchItem("dress_lolita_bell",     "dresses", "sheet_dresses_a.png", (0, 0), 288, 30, 22000),
    BatchItem("dress_pinafore_jumper", "dresses", "sheet_dresses_a.png", (1, 0), 288, 30, 22000),
    BatchItem("dress_tennis_pleat",    "dresses", "sheet_dresses_a.png", (0, 1), 288, 30, 22000),
    BatchItem("dress_princess_gown",   "dresses", "sheet_dresses_a.png", (1, 1), 288, 30, 22000),
    BatchItem("dress_winter_cape",     "dresses", "sheet_dresses_b.png", (0, 0), 288, 30, 22000),
    BatchItem("dress_cheongsam_silk",  "dresses", "sheet_dresses_b.png", (1, 0), 288, 30, 22000),

    # === 10 NEW Sculpted Wings / Back Accessories (octree=256, steps=28, max_faces=18000) ===
    BatchItem("wing_angel_feather",    "wings",   "sheet_wings_a.png",   (0, 0), 256, 28, 18000),
    BatchItem("wing_crystal_fairy",    "wings",   "sheet_wings_a.png",   (1, 0), 256, 28, 18000),
    BatchItem("wing_lolita_bow",       "wings",   "sheet_wings_a.png",   (0, 1), 256, 28, 18000),
    BatchItem("wing_plush_bear",       "wings",   "sheet_wings_a.png",   (1, 1), 256, 28, 18000),
    BatchItem("wing_star_halo",        "wings",   "sheet_wings_b.png",   (0, 0), 256, 28, 18000),
    BatchItem("wing_sakura_petal",     "wings",   "sheet_wings_b.png",   (1, 0), 256, 28, 18000),
    BatchItem("wing_ice_snowflake",    "wings",   "sheet_wings_b.png",   (0, 1), 256, 28, 18000),
    BatchItem("wing_butterfly_cape",   "wings",   "sheet_wings_b.png",   (1, 1), 256, 28, 18000),
    BatchItem("wing_cloud_rainbow",    "wings",   "sheet_wings_c.png",   (0, 0), 256, 28, 18000),
    BatchItem("wing_silk_ribbons",     "wings",   "sheet_wings_c.png",   (1, 0), 256, 28, 18000),

    # === 10 NEW Face-Locked Chibi Heads (octree=288, steps=30, max_faces=22000) ===
    BatchItem("head_twin_tails",       "heads",   "sheet_heads_a.png",   (0, 0), 288, 30, 22000),
    BatchItem("head_double_buns",      "heads",   "sheet_heads_a.png",   (1, 0), 288, 30, 22000),
    BatchItem("head_french_bob",       "heads",   "sheet_heads_a.png",   (0, 1), 288, 30, 22000),
    BatchItem("head_maple_beret",      "heads",   "sheet_heads_a.png",   (1, 1), 288, 30, 22000),
    BatchItem("head_princess_bow",     "heads",   "sheet_heads_b.png",   (0, 0), 288, 30, 22000),
    BatchItem("head_high_pony",        "heads",   "sheet_heads_b.png",   (1, 0), 288, 30, 22000),
    BatchItem("head_flower_crown",     "heads",   "sheet_heads_b.png",   (0, 1), 288, 30, 22000),
    BatchItem("head_twin_braids",      "heads",   "sheet_heads_b.png",   (1, 1), 288, 30, 22000),
    BatchItem("head_oriental_buns",    "heads",   "sheet_heads_c.png",   (0, 0), 288, 30, 22000),
    BatchItem("head_royal_crown",      "heads",   "sheet_heads_c.png",   (1, 0), 288, 30, 22000),

    # === 12 NEW Meta & Chapter Hero Props (octree=256, steps=28, max_faces=18000) ===
    BatchItem("prop_sewing_machine",          "props", "sheet_props_a.png", (0, 0), 256, 28, 18000),
    BatchItem("prop_dress_mannequin",         "props", "sheet_props_a.png", (1, 0), 256, 28, 18000),
    BatchItem("prop_washer_candy",            "props", "sheet_props_a.png", (0, 1), 256, 28, 18000),
    BatchItem("prop_delivery_van",            "props", "sheet_props_a.png", (1, 1), 256, 28, 18000),
    BatchItem("prop_gold_trophy",             "props", "sheet_props_b.png", (0, 0), 256, 28, 18000),
    BatchItem("prop_gift_calendar",           "props", "sheet_props_b.png", (1, 0), 256, 28, 18000),
    BatchItem("prop_ch2_shell_lamp",          "props", "sheet_props_b.png", (0, 1), 256, 28, 18000),
    BatchItem("prop_ch3_sakura_bonsai",       "props", "sheet_props_b.png", (1, 1), 256, 28, 18000),
    BatchItem("prop_ch5_book_stack",          "props", "sheet_props_c.png", (0, 0), 256, 28, 18000),
    BatchItem("prop_ch6_star_globe",          "props", "sheet_props_c.png", (1, 0), 256, 28, 18000),
    BatchItem("prop_ch8_silk_lantern",        "props", "sheet_props_c.png", (0, 1), 256, 28, 18000),
    BatchItem("prop_ch10_royal_crown_pillow", "props", "sheet_props_c.png", (1, 1), 256, 28, 18000),
]

CATEGORIES = ("dresses", "wings", "heads", "props")
ITEMS_BY_NAME: Dict[str, BatchItem] = {it.name: it for it in ITEMS}


def glb_path_for(name: str) -> Path:
    return OUT_HY3D / f"batch_{name}_raw.glb"


def cutout_path_for(name: str) -> Path:
    return CUTOUT_DIR / f"{name}.png"
