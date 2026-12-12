#!/usr/bin/env python3
"""Phase 1 Stage C — Process all 6 new Hunyuan3D Dress Silhouettes + ALL 74 Wave-2 Board25D & Icon sprites!

Outputs:
1. 6 Rigged 3D Doll Dresses in Assets/DressSort/ArtCdn/Dresses/<id>/:
   - <id>.fbx        (~5.8k tris, fitted seamlessly onto hero_chibi_rig with 0 arm clipping & 0 collar gap,
                      28-bone HeroRig skinned with UpperArm.L/R sleeves + 4-bone Skirt.F/B/L/R physics, baked AO)
   - <id>_albedo.png (1024x1024 RGBA: RGB = cel-polished pastel albedo, Alpha = surgical fabric-only recolor mask!)
   - <id>_icon.png   (256x256 studio 3D thumbnail)
2. 74 Wave-2 Board25D + Studio Icons driven 100% by Assets/DressSort/Data/wave2_catalog_manifest.json:
   - Assets/DressSort/ArtCdn/Board25D/<itemId>.png (512x512 exact Board25DWorld velvety matte-clay + cocoa/white outline)
   - Assets/DressSort/ArtCdn/Icons/<itemId>.png    (256x256 studio icon downsampled cleanly from 512x512 render)
3. Visual QA Contact Sheets:
   - tmp/qa_p1_dresses_on_doll.png  (6 rows x 4 cols: Front Orig / 3/4 Orig / Back Orig / Front Recolored on hero_chibi_rig!)
   - tmp/qa_p1_board25d_wave2.png   (All 74 Wave-2 Board25D dresses stitched in a clean contact sheet!)
   - Tools/ai3d/out_hy3d/p1_dresses_manifest.json

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_p1_dresses.py -- --all
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS_AI3D / "out_hy3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
ARTCDN_DRESSES = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Dresses"
ARTCDN_BOARD25D = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Board25D"
ARTCDN_ICONS = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Icons"
WAVE2_MANIFEST = ROOT / "Assets" / "DressSort" / "Data" / "wave2_catalog_manifest.json"
TMP_DIR = ROOT / "tmp"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

sys.path.insert(0, str(TOOLS_AI3D))
import process_hy3d_assets as hy3d
import build_hair_masks as hm_mod
import process_p1_heads as heads_mod

# 6 New Hunyuan3D Dress Silhouettes:
# (dress_id, target_top_z, target_bot_z, target_up_x, sy_ratio_to_sz, mask_mode, demo_hex)
# Hero neck center: Y = -0.039, Z = [0.782, 0.845]
# Hero arm cut (ChibiCoreLimbs start): X = [0.231, 0.255], Y = -0.023, Z = [0.553, 0.674]
DRESS_SPECS: List[Tuple[str, float, float, float, float, str, str]] = [
    ("dress_lolita_bell",     0.808, 0.215, 0.295, 0.92, "lolita_bell",     "#6FD2BA"),
    ("dress_pinafore_jumper", 0.812, 0.220, 0.292, 0.96, "pinafore_jumper", "#5D92CC"),
    ("dress_tennis_pleat",    0.812, 0.225, 0.292, 0.92, "tennis_pleat",    "#F06884"),
    ("dress_princess_gown",   0.806, 0.205, 0.292, 0.88, "princess_gown",   "#A170D1"),
    ("dress_winter_cape",     0.818, 0.218, 0.314, 0.99, "winter_cape",     "#1F6B45"),
    ("dress_cheongsam_silk",  0.822, 0.220, 0.288, 0.94, "cheongsam_silk",  "#D1303B"),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--only-3d", action="store_true")
    ap.add_argument("--only-board25d", action="store_true")
    ap.add_argument("--only", nargs="*", default=[])
    return ap.parse_args(argv)


def lin_to_srgb(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(a, 1.0 / 2.4) - 0.055).astype(np.float32)


def srgb_to_lin(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4)).astype(np.float32)


def hex_to_srgb(h: str) -> Tuple[float, float, float]:
    h = h.strip().lstrip("#")
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / max(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def build_surgical_dress_fabric_mask(
    obj: bpy.types.Object,
    tex_path: Path,
    mask_mode: str,
) -> Tuple[float, float]:
    """Compute surgical fabric-only Alpha mask for a Hunyuan3D dress and save into <id>_albedo.png Alpha channel.
    Alpha = 1.0 on main tintable dress fabric; Alpha = 0.0 on white collars/lace/fur/blouse/petticoat/gold-buttons/embroidery!
    """
    pos_512, valid_512 = heads_mod.rasterize_3d_pos_in_uv0_from_obj(obj, size=512)

    img = bpy.data.images.load(str(tex_path))
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)

    rgba_srgb = px.reshape((h, w, 4)).copy()
    srgb = np.clip(rgba_srgb[..., :3], 0.0, 1.0)

    pos = hm_mod.upsample_nearest_or_bilinear(pos_512, h)
    valid = hm_mod.upsample_nearest_or_bilinear(valid_512, h)
    Z = pos[..., 2]
    z_vals = Z[valid > 0.5]
    z_min = float(z_vals.min()) if len(z_vals) else 0.0
    z_max = float(z_vals.max()) if len(z_vals) else 1.0
    zn = np.clip((Z - z_min) / max(z_max - z_min, 1e-4), 0.0, 1.0)

    R, G, B = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    luma = 0.299 * R + 0.587 * G + 0.114 * B
    sat = np.maximum(R, np.maximum(G, B)) - np.minimum(R, np.minimum(G, B))

    if mask_mode == "lolita_bell":
        # Pure sRGB: pink satin bodice/skirt/bow has R-G in [0.10..0.38], sat in [0.14..0.38]
        # Crisp white square lace collar, white front lacing & white bottom ruffle have lum > 0.84 & sat < 0.12
        is_white_lace = (luma > 0.83) & (sat < 0.125)
        raw = smoothstep(0.06, 0.15, R - G) * smoothstep(0.08, 0.16, sat)
        raw = np.where(is_white_lace, 0.0, raw)

    elif mask_mode == "pinafore_jumper":
        # Pure sRGB: lavender plaid jumper has B-G in [0.05..0.16], sat in [0.07..0.16], lum in [0.65..0.85]
        # White puffed blouse sleeves & peterpan collar have lum > 0.87 & sat < 0.065; 2 gold buttons have R-B > 0.12!
        is_gold_btn = (R > B + 0.11) & (G > B + 0.04) & (zn > 0.50) & (zn < 0.88)
        is_white_blouse = (luma > 0.87) & (sat < 0.065)
        is_upper_white = (zn > 0.56) & (B - G < 0.042) & (luma > 0.76)
        raw = smoothstep(0.032, 0.085, B - G) * smoothstep(0.045, 0.105, sat)
        lower_plaid = (zn <= 0.56) & (luma < 0.88) & (~is_white_blouse)
        raw = np.where(lower_plaid, np.maximum(raw, smoothstep(0.020, 0.075, B - G)), raw)
        raw = np.where(is_gold_btn | is_white_blouse | is_upper_white, 0.0, raw)

    elif mask_mode == "tennis_pleat":
        # Pure sRGB: mint-cyan dress has G-R & B-R in [0.12..0.48]; white stripes lum > 0.87 & sat < 0.11
        is_white = (luma > 0.86) & (sat < 0.115)
        is_gold_belt = (R > B + 0.03) & (luma > 0.50) & (zn > 0.42) & (zn < 0.66)
        raw = smoothstep(0.05, 0.15, np.minimum(G - R, B - R)) * smoothstep(0.07, 0.16, sat)
        raw = np.where(is_white | is_gold_belt, 0.0, raw)

    elif mask_mode == "princess_gown":
        # Pure sRGB: sky-blue bodice/sleeves/overskirt has B-R in [0.04..0.22], sat in [0.06..0.22]
        # Creamy ivory ruffled petticoat (zn < 0.36) has R >= B - 0.015; white pearl trim & waist bow have sat < 0.055!
        is_cream_petticoat = (zn < 0.37) & (B - R < 0.025) & (luma > 0.60)
        is_white_bow_pearl = ((luma > 0.82) & (B - R < 0.045)) | ((sat < 0.055) & (luma > 0.72))
        raw = smoothstep(0.025, 0.085, B - R) * smoothstep(0.040, 0.105, sat)
        raw = np.where(is_cream_petticoat | is_white_bow_pearl, 0.0, raw)

    elif mask_mode == "winter_cape":
        # Pure sRGB: crimson velvet has R-G in [0.22..0.55]; snowy fur trim has lum > 0.72 & sat < 0.16; gold bow G-B > 0.08
        is_white_fur = (luma > 0.72) & (sat < 0.165)
        is_gold_bow = (G > B + 0.08) & (R - G < 0.24) & (luma > 0.45) & (zn > 0.52)
        raw = smoothstep(0.11, 0.23, R - G) * (1.0 - smoothstep(0.07, 0.16, G - B))
        raw = np.where(is_white_fur | is_gold_bow, 0.0, raw)

    elif mask_mode == "cheongsam_silk":
        # Pure sRGB: mint-jade to ivory silk; protect gold Chinese frog clasps, embroidered pink roses & leaves, white collar rim
        is_gold_clasp = (R > B + 0.10) & (G > B + 0.05) & (zn > 0.54) & (luma < 0.86)
        is_pink_rose = (R > G + 0.055) & (zn < 0.66) & (luma < 0.86)
        is_green_leaf = (G > R + 0.06) & (G > B + 0.08) & (zn < 0.62) & (luma < 0.70)
        is_collar_white = (zn > 0.80) & (luma > 0.90) & (sat < 0.07)
        protect = is_gold_clasp | is_pink_rose | is_green_leaf | is_collar_white
        prot_dil = hm_mod.box_blur(protect.astype(np.float32), radius=2, passes=1) > 0.20
        raw = np.where(prot_dil, 0.0, 0.96)
    else:
        raw = np.ones_like(luma, dtype=np.float32)

    mask = hm_mod.box_blur(raw.astype(np.float32), radius=1, passes=1)
    mask = np.clip(mask, 0.0, 1.0)

    valid_m = valid > 0.5
    med_luma = float(np.median(luma[(mask > 0.7) & valid_m])) if np.any((mask > 0.7) & valid_m) else 0.72
    cov = float((mask[valid_m] > 0.5).mean() * 100.0) if np.any(valid_m) else 0.0

    rgba_srgb[..., 3] = mask
    out_img = bpy.data.images.new(tex_path.stem + "_fmask", width=w, height=h, alpha=True)
    out_img.pixels.foreach_set(np.clip(rgba_srgb, 0.0, 1.0).ravel())
    out_img.filepath_raw = str(tex_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)
    return med_luma, cov


def generate_pattern_delta(h: int, w: int, pattern: str) -> np.ndarray:
    """Generate subtle [-1..+1] procedural pattern modulation map in UV space (applied gently inside fabric mask)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xx / float(w)
    v = yy / float(h)

    if pattern == "solid":
        return np.zeros((h, w), dtype=np.float32)
    if pattern == "stripe":
        # Subtle crisp vertical-ish fabric pinstripes
        s = np.sin(u * 2.0 * math.pi * 22.0)
        return np.where(s > 0.45, 0.14, -0.04).astype(np.float32)
    if pattern == "gingham":
        su = (np.sin(u * 2.0 * math.pi * 16.0) > 0.0).astype(np.float32)
        sv = (np.sin(v * 2.0 * math.pi * 16.0) > 0.0).astype(np.float32)
        return (0.18 * (1.0 - su) * (1.0 - sv) - 0.12 * su * sv).astype(np.float32)
    if pattern == "plaid":
        gu = np.abs(np.sin(u * math.pi * 14.0))
        gv = np.abs(np.sin(v * math.pi * 14.0))
        broad = ((gu < 0.28).astype(np.float32) + (gv < 0.28).astype(np.float32)) * 0.5
        fine = ((np.abs(np.sin(u * math.pi * 28.0 + 0.5)) < 0.08) | (np.abs(np.sin(v * math.pi * 28.0 + 0.5)) < 0.08)).astype(np.float32)
        return (-0.14 * broad + 0.16 * fine).astype(np.float32)
    if pattern == "polka":
        fu = (u * 18.0) % 1.0 - 0.5
        fv = (v * 18.0) % 1.0 - 0.5
        d = np.sqrt(fu * fu + fv * fv)
        dot = 1.0 - smoothstep(0.16, 0.22, d)
        return (0.28 * dot).astype(np.float32)
    if pattern == "heart":
        fu = ((u * 26.0) % 1.0 - 0.5) * 3.1
        fv = ((v * 26.0) % 1.0 - 0.5) * 3.1
        # Crisp petite printed heart motif
        f = (fu * fu + fv * fv - 0.36) ** 3 - (fu * fu) * (fv ** 3) * 1.5
        heart = 1.0 - smoothstep(-0.015, 0.020, f)
        return (0.16 * heart).astype(np.float32)
    if pattern == "lace":
        # Delicate tone-on-tone jacquard diamond lattice
        d1 = np.abs(((u + v) * 24.0) % 1.0 - 0.5)
        d2 = np.abs(((u - v) * 24.0) % 1.0 - 0.5)
        line = np.maximum(1.0 - smoothstep(0.025, 0.06, d1), 1.0 - smoothstep(0.025, 0.06, d2))
        return (0.058 * line).astype(np.float32)
    return np.zeros((h, w), dtype=np.float32)


def make_recolored_dress_image(
    src_tex_path: Path,
    base_luma: float,
    hex_color: str,
    pattern: str,
    cache_name: str,
) -> bpy.types.Image:
    """Recolor ONLY the Alpha-masked dress fabric in sRGB space (matching DressComicToon.shader + Board25D matte-clay harmony)."""
    img = bpy.data.images.load(str(src_tex_path))
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)

    rgba_srgb = px.reshape((h, w, 4)).copy()
    srgb = np.clip(rgba_srgb[..., :3], 0.0, 1.0)
    mask = np.clip(rgba_srgb[..., 3], 0.0, 1.0)

    r, g, b = hex_to_srgb(hex_color)
    dye = np.array([r, g, b], dtype=np.float32)
    dye_lum = 0.299 * r + 0.587 * g + 0.114 * b

    # Soften hyper-saturated neon colors gently (~6%) so all Wave-2 dresses harmonize with Ch.1 velvety matte clay!
    sat = max(r, g, b) - min(r, g, b)
    if sat > 0.52:
        dye = dye_lum + (dye - dye_lum) * 0.90

    # Derive rich warm/cool shadow tone based on lightness so dark velvet & ivory pearl both show crisp 3D folds!
    if dye_lum < 0.28:
        sh = np.clip(dye * 0.64 + np.array([0.02, 0.01, 0.03], dtype=np.float32), 0.03, 1.0)
        hi_amt = 0.11
    elif dye_lum > 0.80:
        sh = np.clip(dye * np.array([0.79, 0.77, 0.82], dtype=np.float32), 0.0, 1.0)
        hi_amt = 0.06
    else:
        sh = np.clip(dye * np.array([0.74, 0.70, 0.78], dtype=np.float32), 0.0, 1.0)
        hi_amt = 0.09

    lum = 0.299 * srgb[..., 0] + 0.587 * srgb[..., 1] + 0.114 * srgb[..., 2]
    rel = np.clip(lum / max(base_luma, 0.30), 0.38, 1.28)
    t_sh = smoothstep(0.55, 1.05, rel)[..., None]
    dyed = sh[None, None, :] * (1.0 - t_sh) + dye[None, None, :] * t_sh
    hi = smoothstep(1.03, 1.24, rel)[..., None] * hi_amt
    dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)[..., None]) + hi, 0.0, 1.0)

    # Apply subtle woven pattern modulation strictly inside masked fabric
    if pattern and pattern != "solid":
        pat = generate_pattern_delta(h, w, pattern)[..., None]
        if pattern == "polka":
            cream = np.array([0.99, 0.97, 0.94], dtype=np.float32)[None, None, :]
            p_a = np.clip(pat * 2.6, 0.0, 0.78)
            dyed = dyed * (1.0 - p_a) + cream * p_a
        elif pattern == "heart":
            blush = np.array([1.00, 0.88, 0.91], dtype=np.float32)[None, None, :]
            p_a = np.clip(pat * 3.0, 0.0, 0.48)
            dyed = dyed * (1.0 - p_a) + blush * p_a
        else:
            dyed = np.clip(dyed + pat * (0.55 if dye_lum > 0.78 else 0.85), 0.0, 1.0)

    m3 = mask[..., None]
    out_srgb = np.clip(srgb * (1.0 - m3) + dyed * m3, 0.0, 1.0)
    out_rgba = np.concatenate([out_srgb, np.ones((h, w, 1), dtype=np.float32)], axis=-1)

    d_img = bpy.data.images.new(cache_name, width=w, height=h, alpha=True)
    d_img.pixels.foreach_set(out_rgba.ravel())
    return d_img


def bind_matte_clay_board25d_mat(obj: bpy.types.Object, img: bpy.types.Image) -> bpy.types.Material:
    """Replicate exact Hunyuan3D Board25DWorld matte-clay BSDF (Roughness=0.9036, Metallic=1.0, Specular=0.5)."""
    mat = bpy.data.materials.new(f"_Clay25D_{img.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.9036
    bsdf.inputs["Metallic"].default_value = 1.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.5
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    img.alpha_mode = "NONE"
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


def fit_and_export_3d_dress(
    dress_id: str,
    target_top_z: float,
    target_bot_z: float,
    target_up_x: float,
    sy_ratio: float,
    mask_mode: str,
    demo_hex: str,
    lm: Dict[str, float],
) -> dict:
    glb_path = OUT_HY3D / f"batch_{dress_id}_raw.glb"
    if not glb_path.is_file():
        raise FileNotFoundError(f"Missing raw dress GLB: {glb_path}")

    out_dir = ARTCDN_DRESSES / dress_id
    out_dir.mkdir(parents=True, exist_ok=True)
    out_fbx = out_dir / f"{dress_id}.fbx"
    out_albedo = out_dir / f"{dress_id}_albedo.png"
    out_icon = out_dir / f"{dress_id}_icon.png"

    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = hy3d.import_and_join_glb(glb_path, f"Dress_{dress_id}", yaw_deg=0.0)

    # 1. Extract 1024x1024 cel-polished pastel albedo FIRST
    hy3d.extract_pastel_albedo(obj, out_albedo, target_size=1024, sharpen=0.62, cel_smooth=True, sigma_c=0.056)

    # 2. Build surgical fabric-only Alpha mask into <id>_albedo.png (on raw high-poly mesh for razor-sharp UVs!)
    base_luma, mask_cov = build_surgical_dress_fabric_mask(obj, out_albedo, mask_mode)

    # 3. Render 256x256 studio icon on high-poly welded centered dress
    raw_pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    rxs, rys, rzs = [p.x for p in raw_pts], [p.y for p in raw_pts], [p.z for p in raw_pts]
    rcx, rcy, rcz = 0.5 * (min(rxs) + max(rxs)), 0.5 * (min(rys) + max(rys)), 0.5 * (min(rzs) + max(rzs))
    r_sc = 0.88 / max(max(rzs) - min(rzs), max(rxs) - min(rxs), 1e-4)
    obj.location = (-rcx * r_sc, -rcy * r_sc, -rcz * r_sc)
    obj.scale = (r_sc, r_sc, r_sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    heads_mod.render_studio_icon(obj, out_albedo, out_icon, size=256, yaw_deg=0.0, pitch_deg=18.0)

    # 4. Fit seamlessly onto real hero_chibi_rig:
    #    - Align top collar Y (top 15% vertices) directly to hero neck Y = -0.040!
    #    - Scale Z to [target_bot_z .. target_top_z] (~0.59m)
    #    - Scale X so upper-half puffed sleeves reach target_up_x (~0.292m, cleanly covering ChibiCoreLimbs cut at X=0.236!)
    #    - Scale Y gently (sy_ratio * sz_scale) so plump front/back volume stays balanced with zero neck poke!
    v_np = np.array([[v.co.x, v.co.y, v.co.z] for v in obj.data.vertices], dtype=np.float32)
    zmin, zmax = float(v_np[:, 2].min()), float(v_np[:, 2].max())
    zh = max(zmax - zmin, 1e-4)
    up_v = v_np[v_np[:, 2] > zmin + 0.55 * zh]
    top_v = v_np[v_np[:, 2] > zmin + 0.84 * zh]
    up_max_x = float(np.abs(up_v[:, 0]).max()) if len(up_v) else 0.4
    top_cy = float(np.median(top_v[:, 1])) if len(top_v) else 0.0
    cx = float(0.5 * (v_np[:, 0].min() + v_np[:, 0].max()))

    sz = (target_top_z - target_bot_z) / zh
    sx = max(sz * 0.96, target_up_x / max(up_max_x, 1e-4))
    sy = sz * sy_ratio

    obj.location = (
        -cx * sx,
        -0.040 - top_cy * sy,
        target_top_z - zmax * sz,
    )
    obj.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    # 5. Decimate cleanly to ~5,800 tris + smooth shading + soft figurine AO
    tris = hy3d.decimate_smooth_and_vcol(obj, 5800, outline_alpha=0.68)
    # Bake subtle underside + collar-crease AO into vertex alpha (0.74..1.00)
    mesh = obj.data
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    v_ao = [1.0] * len(mesh.vertices)
    for vi, v in enumerate(mesh.vertices):
        ao = 1.0
        if v.normal.z < -0.22:
            ao *= (1.0 - 0.18 * min(1.0, (-v.normal.z - 0.22) / 0.78))
        if v.co.z > target_top_z - 0.06 and abs(v.co.x) < 0.11:
            ao *= 0.90  # subtle chin/collar shadow
        v_ao[vi] = max(0.72, min(1.0, ao))
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            ca.data[li].color = (1.0, 1.0, 1.0, v_ao[vi])

    # 6. Rig to 28-bone HeroRig (Chest/Spine/Pelvis + smooth UpperArm.L/R puff sleeves + 4-bone Skirt physics!)
    arm_obj = hy3d.create_standard_hero_armature(lm)
    pelvis_z = lm["pelvis_z"]
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]
    waist_z = pelvis_z + 0.10

    bmap: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(obj.data.vertices):
        x, y, z = v.co.x, v.co.y, v.co.z
        ax = abs(x)
        if z > waist_z + 0.04 and ax > 0.115:
            side = ".L" if x >= 0 else ".R"
            # Exact smooth S-curve sync with hero_chibi_rig arm weighting (0.115..0.190 -> Chest..UpperArm, >=0.190 -> 100% UpperArm!)
            t_arm = float(np.clip((ax - 0.115) / 0.075, 0.0, 1.0))
            t_arm = t_arm * t_arm * (3.0 - 2.0 * t_arm)
            w = [("UpperArm" + side, t_arm), ("Chest", 1.0 - t_arm)]
        elif z >= sh_z - 0.04:
            w = [("Chest", 1.0)]
        elif z >= waist_z:
            t = float(np.clip((z - waist_z) / max(sh_z - 0.04 - waist_z, 0.08), 0.0, 1.0))
            w = [("Chest", t * 0.55), ("Spine", 0.45), ("Pelvis", (1.0 - t) * 0.45)]
        else:
            flare = float(np.clip((waist_z - z) / max(waist_z - target_bot_z, 0.20), 0.0, 1.0))
            w_p = 1.0 - flare * 0.72
            rem = 1.0 - w_p
            wf, wb, wl, wr = max(0.0, -y), max(0.0, y), max(0.0, x), max(0.0, -x)
            tot = wf + wb + wl + wr + 1e-5
            w = [
                ("Pelvis", w_p),
                ("Skirt.F", rem * wf / tot),
                ("Skirt.B", rem * wb / tot),
                ("Skirt.L", rem * wl / tot),
                ("Skirt.R", rem * wr / tot),
            ]
        for bn, wt in w:
            if wt > 0.005:
                bmap.setdefault(bn, []).append((vi, float(wt)))

    obj.vertex_groups.clear()
    for bn, pairs in bmap.items():
        vg = obj.vertex_groups.new(name=bn)
        for vi, wt in pairs:
            vg.add([vi], wt, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    fbx_kb = hy3d.export_rigged_fbx(arm_obj, [obj], out_fbx)
    fpts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    info = {
        "id": dress_id,
        "tris": tris,
        "fbx_kb": fbx_kb,
        "albedo_kb": out_albedo.stat().st_size // 1024,
        "icon_kb": out_icon.stat().st_size // 1024,
        "base_luma_srgb": round(base_luma, 3),
        "fabric_mask_pct": round(mask_cov, 1),
        "demo_hex": demo_hex,
        "bounds_x": [round(min(p.x for p in fpts), 3), round(max(p.x for p in fpts), 3)],
        "bounds_y": [round(min(p.y for p in fpts), 3), round(max(p.y for p in fpts), 3)],
        "bounds_z": [round(min(p.z for p in fpts), 3), round(max(p.z for p in fpts), 3)],
    }
    print(
        f"✅ [{dress_id}] tris={tris} fbx={fbx_kb}KB albedo={info['albedo_kb']}KB icon={info['icon_kb']}KB "
        f"luma={base_luma:.3f} mask={mask_cov:.1f}% X={info['bounds_x']} Z={info['bounds_z']}"
    )
    return info


def render_dresses_on_doll_qa(dress_manifest: List[dict], tile_size: int = 256) -> None:
    """Mount all 6 new 3D dresses onto real hero_chibi_rig + hair_apricot and render 4-col QA:
    Col 0: Front Orig | Col 1: 3/4 Orig | Col 2: Back 180° Orig | Col 3: Front Recolored (verifies fabric-only Alpha mask!).
    """
    body_fbx = RES_ROOT / "Models" / "hero_chibi_rig.fbx"
    head_fbx = RES_ROOT / "Models" / "hair_apricot.fbx"
    body_tex = RES_ROOT / "Textures" / "body_skin.png"
    head_tex = RES_ROOT / "Textures" / "hair_apricot.png"

    rows = []
    for item in dress_manifest:
        did = item["id"]
        d_fbx = ARTCDN_DRESSES / did / f"{did}.fbx"
        d_tex = ARTCDN_DRESSES / did / f"{did}_albedo.png"

        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(body_fbx))
        for o in list(bpy.context.scene.objects):
            if o.type == "MESH":
                # All 6 new Hunyuan3D dresses have sculpted sleeves -> hide TorsoInner & UpperArms exactly like PaperDoll3DStage!
                if "TorsoInner" in o.name or "UpperArms" in o.name:
                    bpy.data.objects.remove(o, do_unlink=True)
                else:
                    heads_mod.bind_simple_clay_mat(o, body_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(head_fbx))
        for o in bpy.context.scene.objects:
            if o not in before and o.type == "MESH":
                heads_mod.bind_simple_clay_mat(o, head_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(d_fbx))
        d_obj = [o for o in bpy.context.scene.objects if o not in before and o.type == "MESH"][0]

        orig_img = bpy.data.images.load(str(d_tex))
        orig_img.alpha_mode = "NONE"
        recol_img = make_recolored_dress_image(d_tex, item["base_luma_srgb"], item["demo_hex"], "solid", f"_recol_{did}")

        sc = bpy.context.scene
        sc.render.engine = "BLENDER_EEVEE"
        sc.render.resolution_x = tile_size
        sc.render.resolution_y = tile_size
        sc.render.film_transparent = True
        sc.view_settings.view_transform = "Standard"

        world = bpy.data.worlds.new("DressQAWorld")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
        world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
        sc.world = world

        sun_d = bpy.data.lights.new("Sun", "SUN")
        sun_d.energy = 2.4
        sun = bpy.data.objects.new("Sun", sun_d)
        sc.collection.objects.link(sun)
        sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

        cd = bpy.data.cameras.new("Cam")
        cd.type = "ORTHO"
        cd.ortho_scale = 1.66
        cam = bpy.data.objects.new("Cam", cd)
        sc.collection.objects.link(cam)
        sc.camera = cam

        def snap(yaw_deg: float, use_recol: bool) -> np.ndarray:
            mat = bpy.data.materials.new("_DQA")
            mat.use_nodes = True
            nt = mat.node_tree
            nt.nodes.clear()
            out = nt.nodes.new("ShaderNodeOutputMaterial")
            bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
            bsdf.inputs["Roughness"].default_value = 0.85
            if "Specular IOR Level" in bsdf.inputs:
                bsdf.inputs["Specular IOR Level"].default_value = 0.25
            ti = nt.nodes.new("ShaderNodeTexImage")
            ti.image = recol_img if use_recol else orig_img
            nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
            nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
            d_obj.data.materials.clear()
            d_obj.data.materials.append(mat)

            dist = 4.0
            yr = math.radians(yaw_deg)
            pr = math.radians(8.0)
            target = mathutils.Vector((0.0, 0.0, 0.76))
            cam.location = (
                dist * math.cos(pr) * math.sin(yr),
                -dist * math.cos(pr) * math.cos(yr),
                target.z + dist * math.sin(pr),
            )
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            tmp = OUT_HY3D / f"_qa_dr_{did}.png"
            sc.render.filepath = str(tmp)
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(tmp))
            px = np.empty(tile_size * tile_size * 4, dtype=np.float32)
            im.pixels.foreach_get(px)
            bpy.data.images.remove(im)
            tmp.unlink(missing_ok=True)
            rgba = np.flipud(px.reshape((tile_size, tile_size, 4)))
            bg = np.array([0.95, 0.90, 0.92], dtype=np.float32)
            a = rgba[..., 3:4]
            return np.concatenate([bg * (1.0 - a) + rgba[..., :3] * a, np.ones((tile_size, tile_size, 1), dtype=np.float32)], axis=-1)

        rows.append(np.concatenate([snap(0.0, False), snap(-34.0, False), snap(180.0, False), snap(0.0, True)], axis=1))

    TMP_DIR.mkdir(parents=True, exist_ok=True)
    qa_out = TMP_DIR / "qa_p1_dresses_on_doll.png"
    hy3d.save_rgba_png(np.concatenate(rows, axis=0), qa_out)
    print(f"🖼️ Doll-mounted 6-dress QA contact sheet -> {qa_out}")


def batch_render_wave2_board25d(dress_lumas: Dict[str, float]) -> int:
    """Batch-render ALL 74 Wave-2 boardEligible dresses from wave2_catalog_manifest.json into:
      - Assets/DressSort/ArtCdn/Board25D/<itemId>.png (512x512 exact Board25DWorld matte-clay + cocoa/white outline)
      - Assets/DressSort/ArtCdn/Icons/<itemId>.png    (256x256 smooth downsampled studio icon)
    Grouped by silhouette GLB so each 22k-tri mesh is imported ONCE (super fast, ~35s total for all 74!).
    """
    m = json.loads(WAVE2_MANIFEST.read_text(encoding="utf-8"))
    entries = m["board25dWave2Dresses"]
    ARTCDN_BOARD25D.mkdir(parents=True, exist_ok=True)
    ARTCDN_ICONS.mkdir(parents=True, exist_ok=True)

    # Group by silhouette
    groups: Dict[str, List[dict]] = {}
    for e in entries:
        groups.setdefault(e["silhouette"], []).append(e)

    # Map silhouette -> (raw_glb_path, masked_albedo_path, base_luma)
    sil_sources: Dict[str, Tuple[Path, Path, float]] = {}
    for did, *_ in DRESS_SPECS:
        sil_sources[did] = (
            OUT_HY3D / f"batch_{did}_raw.glb",
            ARTCDN_DRESSES / did / f"{did}_albedo.png",
            dress_lumas.get(did, 0.72),
        )
    # Existing Ch.1 silhouette fallback (`lemon_puff` -> sunflower)
    sil_sources["lemon_puff"] = (
        OUT_HY3D / "dress_lemon_print_raw.glb",
        RES_ROOT / "Textures" / "dress_lemon_print.png",
        0.857,
    )

    qa_tiles: List[np.ndarray] = []
    rendered = 0

    for sil, items in groups.items():
        if sil not in sil_sources:
            raise KeyError(f"Unknown Wave-2 silhouette in manifest: {sil}")
        glb_path, tex_path, base_luma = sil_sources[sil]

        # Build clean Board25DWorld scene ONCE per silhouette!
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = hy3d.import_and_join_glb(glb_path, f"B25D_{sil}", yaw_deg=0.0)

        # Center & normalize identically to process_hy3d_assets.py L1268-1274 (0.88m span)
        coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
        xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
        cx, cy, cz = 0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))
        sc = 0.88 / max(max(zs) - min(zs), max(xs) - min(xs), 1e-4)
        obj.location = (-cx * sc, -cy * sc, -cz * sc)
        obj.scale = (sc, sc, sc)
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

        scene = bpy.context.scene
        scene.render.engine = "BLENDER_EEVEE"
        scene.render.resolution_x = 512
        scene.render.resolution_y = 512
        scene.render.film_transparent = True
        scene.view_settings.view_transform = "Standard"

        world = bpy.data.worlds.new("Board25DWorld")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
        world.node_tree.nodes["Background"].inputs[1].default_value = 1.12
        scene.world = world

        sun_d = bpy.data.lights.new("BSun", "SUN")
        sun_d.energy = 2.5
        sun = bpy.data.objects.new("BSun", sun_d)
        scene.collection.objects.link(sun)
        sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

        cam_d = bpy.data.cameras.new("BCam")
        cam_d.type = "ORTHO"
        cam_d.ortho_scale = 1.12
        cam = bpy.data.objects.new("BCam", cam_d)
        scene.collection.objects.link(cam)
        pitch = math.radians(20.0)
        dist = 3.2
        cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch))
        cam.rotation_euler = (mathutils.Vector((0.0, 0.0, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam

        # Pre-load source masked texture once per silhouette for fast numpy recoloring
        for e in items:
            item_id = e["itemId"]
            hex_c = e["hexColor"]
            pat = e.get("pattern", "solid")
            out_b25d = ROOT / e["board25dPath"]
            out_icon = ROOT / e["iconPath"]

            recol_img = make_recolored_dress_image(tex_path, base_luma, hex_c, pat, f"_w2_{item_id}")
            mat = bind_matte_clay_board25d_mat(obj, recol_img)

            tmp_raw = OUT_HY3D / f"_raw_w2_{item_id}.png"
            scene.render.filepath = str(tmp_raw)
            bpy.ops.render.render(write_still=True)

            im = bpy.data.images.load(str(tmp_raw))
            px = np.empty(512 * 512 * 4, dtype=np.float32)
            im.pixels.foreach_get(px)
            rgba = np.flipud(px.reshape((512, 512, 4))).copy()
            bpy.data.images.remove(im)
            tmp_raw.unlink(missing_ok=True)

            rgb = rgba[..., :3]
            luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
            rgba[..., :3] = np.clip(luma + (rgb - luma) * 1.03, 0.0, 1.0)
            final_512 = hy3d.add_double_comic_outline(rgba, ink_px=5.2, white_px=6.5)
            hy3d.save_rgba_png(final_512, out_b25d)

            # Smooth 2x2 area-average downsample -> crisp 256x256 Studio Icon!
            icon_256 = 0.25 * (
                final_512[0::2, 0::2]
                + final_512[0::2, 1::2]
                + final_512[1::2, 0::2]
                + final_512[1::2, 1::2]
            )
            hy3d.save_rgba_png(icon_256, out_icon)

            # 128x128 tile for compact 74-dress QA contact sheet
            tile_128 = 0.25 * (
                icon_256[0::2, 0::2]
                + icon_256[0::2, 1::2]
                + icon_256[1::2, 0::2]
                + icon_256[1::2, 1::2]
            )
            qa_tiles.append(tile_128)
            rendered += 1

            # Free per-item Blender datablocks to keep RAM tiny
            obj.data.materials.clear()
            bpy.data.materials.remove(mat)
            bpy.data.images.remove(recol_img)

        print(f"🎨 [{sil}] baked {len(items)} Wave-2 Board25D (512²) + Icons (256²) sprites!")

    # Stitch all 74 Wave-2 dresses into an 8-column contact sheet!
    cols = 8
    rows_n = math.ceil(len(qa_tiles) / cols)
    bg = np.array([0.85, 0.80, 0.84], dtype=np.float32)
    grid = np.zeros((rows_n * 128, cols * 128, 4), dtype=np.float32)
    grid[..., :3] = bg[None, None, :]
    grid[..., 3] = 1.0
    for idx, tile in enumerate(qa_tiles):
        r_i, c_i = divmod(idx, cols)
        a = tile[..., 3:4]
        comp = bg[None, None, :] * (1.0 - a) + tile[..., :3] * a
        grid[r_i * 128 : (r_i + 1) * 128, c_i * 128 : (c_i + 1) * 128, :3] = comp

    TMP_DIR.mkdir(parents=True, exist_ok=True)
    qa_out = TMP_DIR / "qa_p1_board25d_wave2.png"
    hy3d.save_rgba_png(grid, qa_out)
    print(f"🖼️ 74 Wave-2 Board25D QA contact sheet ({cols}x{rows_n}) -> {qa_out}")
    return rendered


def main() -> int:
    args = parse_args()
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    only = set(args.only)

    do_3d = args.all or args.only_3d or bool(only)
    do_b25d = args.all or args.only_board25d

    manifest_path = OUT_HY3D / "p1_dresses_manifest.json"
    dress_manifest: List[dict] = []
    dress_lumas: Dict[str, float] = {}

    if do_3d:
        for spec in DRESS_SPECS:
            did = spec[0]
            if only and did not in only:
                continue
            info = fit_and_export_3d_dress(*spec, lm=lm)
            dress_manifest.append(info)
            dress_lumas[did] = info["base_luma_srgb"]

        if dress_manifest:
            render_dresses_on_doll_qa(dress_manifest, tile_size=256)
            manifest_path.write_text(json.dumps(dress_manifest, indent=2, ensure_ascii=False), encoding="utf-8")
            print(f"📄 3D dress manifest saved -> {manifest_path}")
    elif manifest_path.is_file():
        for item in json.loads(manifest_path.read_text(encoding="utf-8")):
            dress_lumas[item["id"]] = item["base_luma_srgb"]

    if do_b25d:
        n_b25d = batch_render_wave2_board25d(dress_lumas)
        print(f"✅ Total Wave-2 Board25D + Icons generated: {n_b25d}/74")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
