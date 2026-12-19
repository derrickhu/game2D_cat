#!/usr/bin/env python3
"""Phase 1 Stage A — Process all 10 sculpted Hunyuan3D chibi heads into Assets/DressSort/ArtCdn/Heads/<id>/:
  - <id>.fbx        (~6.0k tris, HeroRig 28-bone skinned, UV0 + UV2 UVFaceExpr, baked figurine AO)
  - <id>_albedo.png (1024x1024 RGBA: RGB = cel-polished pastel albedo, Alpha = surgical hair-only recolor mask)
  - <id>_expr.png   (1024x1024 RGBA 2x2 UVFaceExpr sheet: HalfBlink / FullBlink / Happy^^ / SparkleWink)
  - <id>_icon.png   (256x256 RGBA studio 3D thumbnail with crisp sticker outline for DressUp Hair Picker)

Also generates:
  - tmp/qa_p1_heads_on_doll.png  (10 rows x 4 cols: Front Orig / 3/4 Sakura Dyed / Front Glacier Dyed / Back Dyed on real hero_chibi_rig!)
  - tmp/qa_p1_heads_expr.png     (10 rows x 5 cols: Default / HalfBlink / FullBlink / Happy^^ / SparkleWink)
  - Tools/ai3d/out_hy3d/p1_heads_manifest.json (polycounts, median hair baseLuma, mask coverage)

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_p1_heads.py -- --all
"""
from __future__ import annotations

import argparse
import importlib.util
import json
import math
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS_AI3D / "out_hy3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
ARTCDN_HEADS = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Heads"
TMP_DIR = ROOT / "tmp"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

# Import proven helper functions from process_hy3d_assets.py & build_face_expressions.py
sys.path.insert(0, str(TOOLS_AI3D))
import process_hy3d_assets as hy3d
import build_face_expressions as expr_mod
import build_hair_masks as hm_mod

# 10 Phase 1 sculpted heads:
# (head_id, has_long_back_hair, extra_accessory_mode, chin_z_offset, scale_mult)
HEAD_SPECS: List[Tuple[str, bool, str, float, float]] = [
    ("head_twin_tails",    True,  "pink_white_bows",    0.000, 1.00),
    ("head_double_buns",   False, "white_bows",         0.000, 1.00),
    ("head_french_bob",    False, "white_clip",         0.000, 1.00),
    ("head_maple_beret",   False, "pink_beret",         0.000, 1.00),
    ("head_princess_bow",  True,  "pink_bow",           0.000, 1.00),
    ("head_high_pony",     True,  "cyan_headband",      0.000, 1.00),
    ("head_flower_crown",  True,  "flower_wreath",      0.000, 1.00),
    ("head_twin_braids",   True,  "white_ties",         0.000, 1.00),
    ("head_oriental_buns", False, "jade_pink_tassels",  0.000, 1.00),
    ("head_royal_crown",   True,  "gold_crown",         0.000, 1.00),
]

# Reference Option B face landmarks measured directly on hair_apricot.fbx:
REF_CHIN_Z = 0.840
REF_EYE_CHIN_SPAN = 0.192
REF_CRANIUM_DEPTH = 0.602
REF_FRONT_Y = -0.278


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--skip-qa", action="store_true")
    ap.add_argument("--qa-only", action="store_true")
    ap.add_argument("--fix-masks-expr", action="store_true")
    return ap.parse_args(argv)


def lin_to_srgb(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(a, 1.0 / 2.4) - 0.055).astype(np.float32)


def srgb_to_lin(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4)).astype(np.float32)


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / max(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def render_unlit_ortho_probe(obj: bpy.types.Object, img: bpy.types.Image,
                             cx: float, cy: float, cz: float, span: float, size: int = 256) -> np.ndarray:
    """Render front unlit ortho RGBA (top-down Linear float32) for face landmark measurement."""
    orig_mats = list(obj.data.materials)
    img.alpha_mode = "NONE"
    mat = bpy.data.materials.new("_UnlitProbeMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    nt.links.new(ti.outputs["Color"], em.inputs["Color"])
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)

    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    cd = bpy.data.cameras.new("_ProbeCam")
    cd.type = "ORTHO"
    cd.ortho_scale = span
    cam = bpy.data.objects.new("_ProbeCam", cd)
    sc.collection.objects.link(cam)
    cam.location = (cx, cy - 3.0, cz)
    cam.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    sc.camera = cam

    tmp = OUT_HY3D / f"_p1_probe_{obj.name}.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp))
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)

    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cd)
    obj.data.materials.clear()
    for m in orig_mats:
        obj.data.materials.append(m)
    bpy.data.materials.remove(mat)

    return np.flipud(px.reshape((size, size, 4))).copy()


def measure_and_align_head(obj: bpy.types.Object, chin_z_offset: float, scale_mult: float) -> Dict[str, float]:
    """Align raw Hunyuan3D head to hair_apricot.fbx exact face/cranium/chin/neck coordinates."""
    src_img = None
    for m in obj.data.materials:
        if m and m.use_nodes:
            for n in m.node_tree.nodes:
                if n.type == "TEX_IMAGE" and n.image and n.image.size[0] > 0:
                    src_img = n.image
                    break
        if src_img is not None:
            break
    if src_img is None:
        raise RuntimeError(f"No embedded texture in {obj.name}")

    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs = [p.x for p in pts]
    ys = [p.y for p in pts]
    zs = [p.z for p in pts]
    cx = 0.5 * (min(xs) + max(xs))
    cy = 0.5 * (min(ys) + max(ys))
    cz = 0.5 * (min(zs) + max(zs))
    span = max(max(xs) - min(xs), max(zs) - min(zs)) * 1.15

    rgba = render_unlit_ortho_probe(obj, src_img, cx, cy, cz, span, size=256)
    srgb = lin_to_srgb(rgba[..., :3])
    a = rgba[..., 3]
    R, G, B = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    luma = 0.299 * R + 0.587 * G + 0.114 * B
    rb = R - B

    yy, xx = np.mgrid[0:256, 0:256].astype(np.float32)
    wx = cx + (xx / 255.0 - 0.5) * span
    wz = cz + (0.5 - yy / 255.0) * span

    # Strict midline porcelain skin to find exact chin bottom Z
    mid_skin = (
        (a > 0.90)
        & (luma > 0.78)
        & (rb > -0.02)
        & (rb < 0.135)
        & (np.abs(wx - cx) < span * 0.13)
        & (wz < min(zs) + (max(zs) - min(zs)) * 0.68)
    )
    sy, sx = np.where(mid_skin)
    if len(sy) < 15:
        raise RuntimeError(f"Could not detect midline face skin on {obj.name}")
    chin_z = float(wz[sy, sx].min())

    # Dark eyes right above chin
    eye_m = (
        (a > 0.90)
        & (luma < 0.48)
        & (wz > chin_z + 0.08 * span)
        & (wz < chin_z + 0.36 * span)
        & (np.abs(wx - cx) < 0.28 * span)
    )
    le = eye_m & (wx < cx - 0.025 * span)
    re = eye_m & (wx > cx + 0.025 * span)
    lex = float(np.median(wx[le])) if le.sum() > 3 else cx - 0.10 * span
    lez = float(np.median(wz[le])) if le.sum() > 3 else chin_z + 0.20 * span
    rex = float(np.median(wx[re])) if re.sum() > 3 else cx + 0.10 * span
    rez = float(np.median(wz[re])) if re.sum() > 3 else chin_z + 0.20 * span
    eye_sep = max(rex - lex, 0.1)
    eye_z = 0.5 * (lez + rez)
    face_cx = 0.5 * (lex + rex)

    verts = np.array([[v.co.x, v.co.y, v.co.z] for v in obj.data.vertices], dtype=np.float32)
    c_verts = verts[(np.abs(verts[:, 0] - face_cx) < eye_sep * 0.45) & (np.abs(verts[:, 2] - eye_z) < eye_sep * 0.35)]
    fy = float(np.percentile(c_verts[:, 1], 1))
    by = float(np.percentile(c_verts[:, 1], 99))
    depth = max(by - fy, 0.2)
    eye_chin = max(eye_z - chin_z, 0.1)

    # Blend cranium-depth scale and eye-to-chin scale for rock-solid Nendoroid consistency
    sc = (0.55 * (REF_CRANIUM_DEPTH / depth) + 0.45 * (REF_EYE_CHIN_SPAN / eye_chin)) * scale_mult

    target_chin_z = REF_CHIN_Z + chin_z_offset
    obj.location = (
        -face_cx * sc,
        REF_FRONT_Y - fy * sc,
        target_chin_z - chin_z * sc,
    )
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    # Re-measure final world bounds
    fpts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    fxs = [p.x for p in fpts]
    fys = [p.y for p in fpts]
    fzs = [p.z for p in fpts]
    return {
        "scale": round(sc, 4),
        "eye_z": round(target_chin_z + eye_chin * sc, 4),
        "eye_sep": round(eye_sep * sc, 4),
        "chin_z": round(target_chin_z, 4),
        "front_y": round(REF_FRONT_Y, 4),
        "bounds_x": [round(min(fxs), 3), round(max(fxs), 3)],
        "bounds_y": [round(min(fys), 3), round(max(fys), 3)],
        "bounds_z": [round(min(fzs), 3), round(max(fzs), 3)],
    }


def rasterize_3d_pos_in_uv0_from_obj(obj: bpy.types.Object, size: int = 512) -> Tuple[np.ndarray, np.ndarray]:
    """Rasterize aligned mesh 3D (x, y, z) into UV0 space (bottom-up matching bpy.data.images)."""
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers[0].data
    verts = mesh.vertices
    mat_w = obj.matrix_world

    pos_map = np.zeros((size, size, 3), dtype=np.float32)
    valid = np.zeros((size, size), dtype=np.float32)

    for tri in mesh.loop_triangles:
        ls = tri.loops
        uvs = [uv_layer[li].uv for li in ls]
        ps = [mat_w @ verts[mesh.loops[li].vertex_index].co for li in ls]

        u0, v0 = uvs[0].x * (size - 1), uvs[0].y * (size - 1)
        u1, v1 = uvs[1].x * (size - 1), uvs[1].y * (size - 1)
        u2, v2 = uvs[2].x * (size - 1), uvs[2].y * (size - 1)

        min_x = max(0, int(math.floor(min(u0, u1, u2))))
        max_x = min(size - 1, int(math.ceil(max(u0, u1, u2))))
        min_y = max(0, int(math.floor(min(v0, v1, v2))))
        max_y = min(size - 1, int(math.ceil(max(v0, v1, v2))))
        if max_x < min_x or max_y < min_y:
            continue

        det = (v1 - v2) * (u0 - u2) + (u2 - u1) * (v0 - v2)
        if abs(det) < 1e-6:
            continue
        inv_det = 1.0 / det

        xs = np.arange(min_x, max_x + 1, dtype=np.float32)[None, :]
        ys = np.arange(min_y, max_y + 1, dtype=np.float32)[:, None]
        w0 = ((v1 - v2) * (xs - u2) + (u2 - u1) * (ys - v2)) * inv_det
        w1 = ((v2 - v0) * (xs - u2) + (u0 - u2) * (ys - v2)) * inv_det
        w2 = 1.0 - w0 - w1
        inside = (w0 >= -0.02) & (w1 >= -0.02) & (w2 >= -0.02)
        if not np.any(inside):
            continue

        iy, ix = np.where(inside)
        bw0, bw1, bw2 = w0[iy, ix], w1[iy, ix], w2[iy, ix]
        gy, gx = min_y + iy, min_x + ix
        pos_map[gy, gx, 0] = bw0 * ps[0].x + bw1 * ps[1].x + bw2 * ps[2].x
        pos_map[gy, gx, 1] = bw0 * ps[0].y + bw1 * ps[1].y + bw2 * ps[2].y
        pos_map[gy, gx, 2] = bw0 * ps[0].z + bw1 * ps[1].z + bw2 * ps[2].z
        valid[gy, gx] = 1.0

    for _ in range(3):
        v_blur = hm_mod.box_blur(valid, radius=2, passes=1)
        need = (valid < 0.5) & (v_blur > 0.05)
        if not np.any(need):
            break
        for c in range(3):
            p_blur = hm_mod.box_blur(pos_map[..., c] * valid, radius=2, passes=1)
            pos_map[..., c] = np.where(need, p_blur / np.maximum(v_blur, 1e-4), pos_map[..., c])
        valid = np.where(need, 1.0, valid)

    return pos_map, valid


def build_surgical_hair_mask(
    obj: bpy.types.Object,
    tex_path: Path,
    acc_mode: str,
    align_info: Dict[str, float],
) -> Tuple[float, float]:
    """Compute surgical hair-only Alpha mask and save losslessly into <id>_albedo.png Alpha channel.
    Alpha = 1.0 ONLY on warm apricot hair; Alpha = 0.0 on porcelain face, eyes, brows, mouth, ears,
    AND all ribbons, bows, clips, beret, headband, flowers, beads, tassels, and gold royal crown!
    """
    pos_512, valid_512 = rasterize_3d_pos_in_uv0_from_obj(obj, size=512)

    img = bpy.data.images.load(str(tex_path))
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)

    rgba_srgb = px.reshape((h, w, 4)).copy()
    srgb = np.clip(rgba_srgb[..., :3], 0.0, 1.0)

    pos = hm_mod.upsample_nearest_or_bilinear(pos_512, h)
    valid = hm_mod.upsample_nearest_or_bilinear(valid_512, h)

    X, Y, Z = pos[..., 0], pos[..., 1], pos[..., 2]
    R, G, B = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    luma = 0.299 * R + 0.587 * G + 0.114 * B
    rb = R - B
    rg = R - G
    gb = G - B
    sat = np.maximum(R, np.maximum(G, B)) - np.minimum(R, np.minimum(G, B))

    eye_z = align_info["eye_z"]
    chin_z = align_info["chin_z"]
    z_max = align_info["bounds_z"][1]

    # 1. Pure sRGB warm apricot hair signature: R > G > B with healthy orange hue
    #    (Porcelain skin has rb < 0.13, eyes have luma < 0.36 & gb < 0.06, pink acc has B >= G - 0.03)
    color_hair = (
        smoothstep(0.165, 0.265, rb)
        * smoothstep(0.035, 0.095, gb)
        * (1.0 - smoothstep(0.84, 0.92, luma))
    )
    # Deep apricot hair creases/shadows (dark warm orange-brown, still R > G > B)
    dark_apricot = (1.0 - smoothstep(0.28, 0.46, luma)) * smoothstep(0.085, 0.16, rb) * smoothstep(0.025, 0.07, gb)
    color_hair = np.maximum(color_hair, dark_apricot)

    # Vivid unmistakable apricot hair (bang tips & side-cheek curls!) — NEVER exists on eyes/skin/mouth!
    is_vivid_apricot = (rb > 0.22) & (gb > 0.075) & (luma > 0.36) & (luma < 0.85)

    # 2. Universal non-hair color exclusions (pure sRGB thresholds):
    is_white_or_skin = ((luma > 0.78) & (rb < 0.165)) | ((sat < 0.13) & (luma > 0.68))
    is_pink_acc = ((B >= G - 0.038) & (R > G + 0.050) & (luma > 0.32)) | ((R > G + 0.26) & (B > 0.30) & (gb < 0.04))
    is_cool_acc = (G >= R - 0.03) | (B >= R - 0.03)

    # 3. Surgical 3D Face features protection:
    #    Protect eyes, brows, mouth & porcelain cheek skin strictly — NEVER block vivid apricot bangs or side-cheek curls!
    in_eyes_mouth = (
        (np.abs(X) < 0.162)
        & (Y < -0.14)
        & (Z >= chin_z - 0.015)
        & (Z <= eye_z + 0.058)
        & (~is_vivid_apricot)
    )
    in_brows = (
        (np.abs(X) < 0.158)
        & (Y < -0.15)
        & (Z > eye_z + 0.042)
        & (Z <= eye_z + 0.105)
        & (rb < 0.20)
        & (~is_vivid_apricot)
    )
    in_front_skin = is_white_or_skin & (Z < eye_z + 0.24) & (Y < 0.08)

    # 4. Per-head accessory-specific 3D + hue protection!
    is_acc = np.zeros_like(luma, dtype=bool)
    if acc_mode == "pink_white_bows":
        is_acc = (is_pink_acc | ((luma > 0.74) & (rb < 0.18))) & (np.abs(X) > 0.13) & (Z > 1.10)
    elif acc_mode == "white_bows":
        is_acc = ((luma > 0.72) & (rb < 0.18)) & (np.abs(X) > 0.13) & (Z > 1.14)
    elif acc_mode == "white_clip":
        is_acc = (X < -0.13) & (Y < -0.09) & (Z >= 1.00) & (Z <= 1.24) & (rb < 0.19) & (luma > 0.68)
    elif acc_mode == "pink_beret":
        is_acc = ((is_pink_acc | ((R > G + 0.18) & (gb < 0.08))) & (Z > 1.18)) | ((luma > 0.72) & (rb < 0.16) & (Z > 1.38))
    elif acc_mode == "pink_bow":
        is_acc = (is_pink_acc | ((luma > 0.76) & (rb < 0.16) & (B > 0.65))) & (Z > 1.12)
    elif acc_mode == "cyan_headband":
        is_acc = (is_cool_acc | ((luma > 0.74) & (rb < 0.17))) & (Z > 1.08)
    elif acc_mode == "flower_wreath":
        in_wreath_band = (Z >= 1.20) & (Z <= 1.48)
        is_acc = (is_pink_acc | is_cool_acc | ((luma > 0.72) & (rb < 0.18))) & in_wreath_band
    elif acc_mode == "white_ties":
        is_acc = ((luma > 0.70) & (rb < 0.19)) & (Z < 0.98) & (np.abs(X) > 0.10)
    elif acc_mode == "jade_pink_tassels":
        is_acc = (is_cool_acc | is_pink_acc | ((luma > 0.72) & (rb < 0.18))) & (np.abs(X) > 0.15) & (Z > 0.96)
    elif acc_mode == "gold_crown":
        crown_base = z_max - 0.105
        is_crown_geo = (Z > crown_base) & (np.abs(X) < 0.17) & (Y < 0.14)
        is_crown_hue = (Z > crown_base - 0.025) & (np.abs(X) < 0.165) & ((rg < 0.075) | is_pink_acc | ((luma > 0.74) & (rb < 0.22)))
        is_acc = is_crown_geo | is_crown_hue

    # Gently dilate accessory protection by 1px (never eating into vivid apricot hair beside flowers/ribbons,
    # EXCEPT for gold_crown where gold itself has warm R-B > 0.22 so the crown geometry must stay strictly protected!)
    if acc_mode == "gold_crown":
        acc_dil = (hm_mod.box_blur(is_acc.astype(np.float32), radius=1, passes=1) > 0.25) | is_acc
    else:
        acc_dil = (hm_mod.box_blur(is_acc.astype(np.float32), radius=1, passes=1) > 0.30) & (~is_vivid_apricot)

    # 5. Strong hair prior on back/sides/crown + vivid bangs/curls (excluding accessories, face, porcelain skin)
    in_hair_prior = (
        ((Y > -0.02) | (Z > eye_z + 0.25) | (Z < chin_z - 0.02) | is_vivid_apricot)
        & (~acc_dil)
        & (~is_white_or_skin)
        & (~is_pink_acc)
        & (~is_cool_acc)
    )
    raw_mask = np.where(in_hair_prior, np.maximum(color_hair, 0.98), color_hair)

    # Strictly zero out non-hair face features, brows, front skin, and all accessories!
    hard_exclude = in_eyes_mouth | in_brows | in_front_skin | acc_dil
    raw_mask = np.where(hard_exclude, 0.0, raw_mask)

    # Dilate hair mask by 2px ONLY into warm-apricot boundary fringe so zero 1px orange halo remains!
    soft_exp = hm_mod.box_blur(raw_mask, radius=2, passes=1)
    mask = np.where(
        (soft_exp > 0.10) & (rb > 0.125) & (gb > 0.020) & (~hard_exclude),
        np.maximum(raw_mask, smoothstep(0.115, 0.20, rb)),
        raw_mask,
    )
    mask = hm_mod.box_blur(mask, radius=1, passes=1)
    mask = np.where(hard_exclude, 0.0, np.clip(mask, 0.0, 1.0))

    valid_m = valid > 0.5
    hair_luma_srgb = float(np.median(lin_to_srgb(srgb)[..., 0:1][(mask > 0.8) & valid_m])) if np.any((mask > 0.8) & valid_m) else 0.79
    # Keep reported base_luma consistent with build_hair_masks.py convention (~0.78..0.82)
    luma_gamma_ref = float(np.median((0.299 * lin_to_srgb(srgb)[..., 0] + 0.587 * lin_to_srgb(srgb)[..., 1] + 0.114 * lin_to_srgb(srgb)[..., 2])[(mask > 0.8) & valid_m])) if np.any((mask > 0.8) & valid_m) else 0.79
    coverage = float((mask[valid_m] > 0.5).mean() * 100.0) if np.any(valid_m) else 0.0

    # Write Alpha channel while preserving RGB 100% bit-exact lossless!
    rgba_srgb[..., 3] = mask
    out_img = bpy.data.images.new(tex_path.stem + "_masked", width=w, height=h, alpha=True)
    out_img.pixels.foreach_set(np.clip(rgba_srgb, 0.0, 1.0).ravel())
    out_img.filepath_raw = str(tex_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)

    return luma_gamma_ref, coverage


def auto_detect_expr_cfg(probe_topdown_lin: np.ndarray) -> Dict:
    """Detect exact eye & mouth pixel coords on the 512x512 front UVFaceExpr ortho probe."""
    h, w = probe_topdown_lin.shape[:2]
    srgb = lin_to_srgb(probe_topdown_lin[..., :3])
    a = probe_topdown_lin[..., 3]
    R, G, B = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    luma = 0.299 * R + 0.587 * G + 0.114 * B
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # Dark eyes in central band y in [220..420]
    dark = (a > 0.90) & (luma < 0.44) & (yy >= 210) & (yy <= 425)
    le = dark & (xx >= 70) & (xx <= 230)
    re = dark & (xx >= 282) & (xx <= 442)

    if le.sum() > 25 and re.sum() > 25:
        le_cx, le_cy = float(np.median(xx[le])), float(np.median(yy[le]))
        re_cx, re_cy = float(np.median(xx[re])), float(np.median(yy[re]))
        # Estimate eye width/height from 5th..95th percentile of dark eye pixels
        le_w = float(np.percentile(xx[le], 96) - np.percentile(xx[le], 4))
        re_w = float(np.percentile(xx[re], 96) - np.percentile(xx[re], 4))
        le_h = float(np.percentile(yy[le], 96) - np.percentile(yy[le], 4))
        re_h = float(np.percentile(yy[re], 96) - np.percentile(yy[re], 4))
        ew = float(np.clip(0.5 * (le_w + re_w) * 1.38, 108.0, 148.0))
        eh = float(np.clip(0.5 * (le_h + re_h) * 1.48, 72.0, 96.0))
    else:
        le_cx, le_cy = 154.0, 336.0
        re_cx, re_cy = 358.0, 336.0
        ew, eh = 128.0, 82.0

    # Mouth sits directly below midpoint between eyes
    mid_x = 0.5 * (le_cx + re_cx)
    eye_y = 0.5 * (le_cy + re_cy)
    mouth_zone = (
        (a > 0.90)
        & (luma < 0.72)
        & (np.abs(xx - mid_x) < 58.0)
        & (yy > eye_y + eh * 0.75)
        & (yy < min(h - 14.0, eye_y + eh * 1.75))
    )
    if mouth_zone.sum() > 8:
        mx = float(np.median(xx[mouth_zone]))
        my = float(np.median(yy[mouth_zone]))
    else:
        mx = mid_x
        my = min(h - 36.0, eye_y + eh * 1.24)

    return {
        "left_eye":   (le_cx, le_cy),
        "right_eye":  (re_cx, re_cy),
        "eye_size":   (ew, eh),
        "mouth":      (mx, my),
        "mouth_size": (80.0, 32.0),
        "blush_l":    (le_cx - 18.0, le_cy + eh * 0.80),
        "blush_r":    (re_cx + 18.0, re_cy + eh * 0.80),
    }


def build_head_expr_atlas(obj: bpy.types.Object, tex_path: Path, out_expr_png: Path) -> np.ndarray:
    """Generate 1024x1024 2x2 UVFaceExpr atlas (HalfBlink / FullBlink / Happy^^ / SparkleWink)
    and return a 5-state 256px-tall QA strip."""
    tex_img = bpy.data.images.load(str(tex_path))
    cx = 0.5 * (expr_mod.FACE_X_MIN + expr_mod.FACE_X_MAX)
    cz = 0.5 * (expr_mod.FACE_Z_MIN + expr_mod.FACE_Z_MAX)
    span = expr_mod.FACE_X_MAX - expr_mod.FACE_X_MIN
    probe = render_unlit_ortho_probe(obj, tex_img, cx, 0.0, cz, span, size=expr_mod.CELL_SIZE)
    bpy.data.images.remove(tex_img)

    cfg = auto_detect_expr_cfg(probe)
    h, w = expr_mod.CELL_SIZE, expr_mod.CELL_SIZE
    orig_rgb = probe[..., :3]
    orig_a = probe[..., 3]

    # Sample clean porcelain skin on the nose bridge between eyes (safe across all heads!)
    mid_x = int(round(0.5 * (cfg["left_eye"][0] + cfg["right_eye"][0])))
    mid_y = int(round(0.5 * (cfg["left_eye"][1] + cfg["right_eye"][1]) + 22))
    y0, y1 = max(0, mid_y - 18), min(h, mid_y + 18)
    x0, x1 = max(0, mid_x - 20), min(w, mid_x + 20)
    patch = orig_rgb[y0:y1, x0:x1]
    patch_srgb = lin_to_srgb(patch)
    patch_lum = 0.299 * patch_srgb[..., 0] + 0.587 * patch_srgb[..., 1] + 0.114 * patch_srgb[..., 2]
    skin_pix = patch[patch_lum > 0.78]
    skin_sample_lin = skin_pix.mean(axis=0) if len(skin_pix) > 10 else srgb_to_lin(np.array([0.96, 0.91, 0.89], dtype=np.float32))
    skin_ref_srgb = lin_to_srgb(skin_sample_lin)

    # Full-height hair safety mask in pure sRGB (orig_rgb from bpy.data.images.load is already sRGB!):
    # Protect EVERY warm-apricot bang tip & side-cheek curl (even below y=250!) so *_expr.png
    # NEVER stamps un-dyed orange bangs over dyed hair when blinking or smiling,
    # while ALWAYS keeping the actual eye-iris boxes hair_safe=1.0 so Blink/Happy/Wink 100% erase open irises!
    probe_srgb = np.clip(orig_rgb, 0.0, 1.0)
    pR, pG, pB = probe_srgb[..., 0], probe_srgb[..., 1], probe_srgb[..., 2]
    p_lum = 0.299 * pR + 0.587 * pG + 0.114 * pB
    p_rb = pR - pB
    p_gb = pG - pB
    skin_rb = float(skin_sample_lin[0] - skin_sample_lin[2])

    le_cx, le_cy = cfg["left_eye"]
    re_cx, re_cy = cfg["right_eye"]
    ew, eh = cfg["eye_size"]
    py_grid, px_grid = np.mgrid[0:h, 0:w].astype(np.float32)

    # Exact eye-iris protection zone (never classify golden-brown eye irises or lower-lid shadow as apricot hair,
    # while keeping ALL bangs above eye_y - eh*0.28 and ALL outer cheek curls strictly hair_safe=0.0!)
    in_le_iris = (
        (((px_grid - le_cx) / (ew * 0.68)) ** 2 + ((py_grid - (le_cy + eh * 0.08)) / (eh * 0.76)) ** 2) <= 1.0
    ) & (py_grid >= le_cy - eh * 0.32)
    in_re_iris = (
        (((px_grid - re_cx) / (ew * 0.68)) ** 2 + ((py_grid - (re_cy + eh * 0.08)) / (eh * 0.76)) ** 2) <= 1.0
    ) & (py_grid >= re_cy - eh * 0.32)
    in_eye_irises = in_le_iris | in_re_iris

    # Warm apricot hair ANYWHERE outside the eye-iris ellipses (catches all low-hanging bangs & cheek locks!)
    is_probe_hair = (
        ((p_rb > max(skin_rb + 0.125, 0.195)) & (p_gb > 0.050) & (p_lum > 0.34) & (p_lum < 0.86) & (~in_eye_irises))
        | (orig_a < 0.90)
    )
    outer_border = ((py_grid < 245.0) & (p_rb > skin_rb + 0.11) & (p_lum < 0.86)) | (px_grid < 58.0) | (px_grid > 454.0) | (py_grid > 492.0)
    hair_raw = ((is_probe_hair | outer_border) & (~in_eye_irises)).astype(np.float32)
    # Dilate 2px cleanly so anti-aliased apricot bang edges ALSO stay alpha=0 in *_expr.png (without encroaching on irises!)
    hair_dil = np.clip(expr_mod.box_blur(hair_raw, radius=2, passes=2) * 2.6, 0.0, 1.0)
    hair_dil = np.where(in_eye_irises, 0.0, hair_dil)
    hair_safe = 1.0 - hair_dil

    le_cx, le_cy = cfg["left_eye"]
    re_cx, re_cy = cfg["right_eye"]
    ew, eh = cfg["eye_size"]
    mx, my = cfg["mouth"]
    mw, mh = cfg["mouth_size"]
    bl_l = cfg["blush_l"]
    bl_r = cfg["blush_r"]

    lash_col = expr_mod.srgb_to_lin((0.36, 0.23, 0.18))
    crease_col = expr_mod.srgb_to_lin((0.72, 0.59, 0.53))

    mask_le = expr_mod.draw_ellipse_mask(h, w, le_cx, le_cy - eh * 0.03, ew * 0.74, eh * 0.76, feather=0.28) * hair_safe
    mask_re = expr_mod.draw_ellipse_mask(h, w, re_cx, re_cy - eh * 0.03, ew * 0.74, eh * 0.76, feather=0.28) * hair_safe
    mask_eyes = np.maximum(mask_le, mask_re)
    mask_mouth = expr_mod.draw_ellipse_mask(h, w, mx, my, mw * 0.88, mh * 1.15, feather=0.38) * hair_safe

    skin_eyes_clean = expr_mod.harmonic_inpaint_skin(orig_rgb, mask_eyes, hair_safe, skin_sample_lin)
    skin_all_clean = expr_mod.harmonic_inpaint_skin(skin_eyes_clean, mask_mouth, hair_safe, skin_sample_lin)

    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # Cell 0 (TL): Half-Blink
    c0_rgb = np.zeros_like(orig_rgb)
    c0_a = np.zeros((h, w), dtype=np.float32)
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        em = mask_le if is_left else mask_re
        sgn = -1.0 if is_left else 1.0
        nx = (xx - ecx) / (ew * 0.52)
        lid_y = ecy + eh * 0.03 + (nx * nx) * (eh * 0.10)
        upper_lid_m = (1.0 - expr_mod.smoothstep(lid_y - 2.0, lid_y + 2.5, yy)) * em
        c0_rgb, c0_a = expr_mod.alpha_over(c0_rgb, c0_a, skin_eyes_clean, upper_lid_m)
        lid_shadow = expr_mod.smoothstep(lid_y - 1.5, lid_y + 1.5, yy) * (1.0 - expr_mod.smoothstep(lid_y + 2.0, lid_y + 11.0, yy)) * em
        c0_rgb, c0_a = expr_mod.paint_solid(c0_rgb, c0_a, expr_mod.srgb_to_lin((0.36, 0.24, 0.20)), lid_shadow * 0.32)
        lash = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.47, ecy + eh * 0.11),
            (ecx + sgn * ew * 0.02, ecy - eh * 0.03),
            (ecx + sgn * ew * 0.53, ecy + eh * 0.07),
            r_start=2.4, r_mid=6.0, r_end=3.2,
        ) * hair_safe
        c0_rgb, c0_a = expr_mod.paint_solid(c0_rgb, c0_a, lash_col, lash)
        cr = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.26, ecy - eh * 0.20),
            (ecx, ecy - eh * 0.27),
            (ecx + sgn * ew * 0.26, ecy - eh * 0.19),
            r_start=0.8, r_mid=1.6, r_end=0.8,
        ) * hair_safe
        c0_rgb, c0_a = expr_mod.paint_solid(c0_rgb, c0_a, crease_col, cr * 0.50)

    # Cell 1 (TR): Full Blink
    c1_rgb = skin_eyes_clean.copy()
    c1_a = mask_eyes.copy()
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        sgn = -1.0 if is_left else 1.0
        closed_lash = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.45, ecy + eh * 0.08),
            (ecx + sgn * ew * 0.04, ecy + eh * 0.28),
            (ecx + sgn * ew * 0.51, ecy + eh * 0.07),
            r_start=2.0, r_mid=5.8, r_end=3.0,
        ) * hair_safe
        c1_rgb, c1_a = expr_mod.paint_solid(c1_rgb, c1_a, lash_col, closed_lash)
        tail = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx + sgn * ew * 0.44, ecy + eh * 0.12),
            (ecx + sgn * ew * 0.52, ecy + eh * 0.09),
            (ecx + sgn * ew * 0.59, ecy + eh * 0.01),
            r_start=2.5, r_mid=2.0, r_end=0.8,
        ) * hair_safe
        c1_rgb, c1_a = expr_mod.paint_solid(c1_rgb, c1_a, lash_col, tail)
        cr = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.24, ecy - eh * 0.12),
            (ecx, ecy - eh * 0.19),
            (ecx + sgn * ew * 0.24, ecy - eh * 0.11),
            r_start=0.8, r_mid=1.4, r_end=0.8,
        ) * hair_safe
        c1_rgb, c1_a = expr_mod.paint_solid(c1_rgb, c1_a, crease_col, cr * 0.28)

    # Cell 2 (BL): Happy ^ ^
    c2_rgb = skin_all_clean.copy()
    c2_a = np.maximum(mask_eyes, mask_mouth)
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        sgn = -1.0 if is_left else 1.0
        happy_arc = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.46, ecy + eh * 0.16),
            (ecx + sgn * ew * 0.02, ecy - eh * 0.36),
            (ecx + sgn * ew * 0.49, ecy + eh * 0.14),
            r_start=2.3, r_mid=6.6, r_end=3.1,
        ) * hair_safe
        c2_rgb, c2_a = expr_mod.paint_solid(c2_rgb, c2_a, lash_col, happy_arc)
        wing = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx + sgn * ew * 0.43, ecy + eh * 0.06),
            (ecx + sgn * ew * 0.52, ecy + eh * 0.07),
            (ecx + sgn * ew * 0.59, ecy - eh * 0.01),
            r_start=2.6, r_mid=2.1, r_end=0.8,
        ) * hair_safe
        c2_rgb, c2_a = expr_mod.paint_solid(c2_rgb, c2_a, lash_col, wing)
        puff = expr_mod.draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.25, ecy + eh * 0.22),
            (ecx, ecy + eh * 0.14),
            (ecx + sgn * ew * 0.25, ecy + eh * 0.22),
            r_start=0.8, r_mid=1.7, r_end=0.8,
        ) * hair_safe
        c2_rgb, c2_a = expr_mod.paint_solid(c2_rgb, c2_a, expr_mod.srgb_to_lin((0.86, 0.68, 0.64)), puff * 0.38)
    c2_rgb, c2_a = expr_mod.add_rosy_blush(c2_rgb, c2_a, bl_l, bl_r, rx=44.0, ry=25.0)
    c2_rgb, c2_a = expr_mod.draw_happy_open_mouth(c2_rgb, c2_a, mx, my - 2.0, mw * 0.86, mh * 0.96)
    c2_a *= hair_safe

    # Cell 3 (BR): Sparkle Wink
    c3_rgb = skin_all_clean.copy()
    c3_a = np.maximum(mask_eyes, mask_mouth)
    c3_rgb, c3_a = expr_mod.draw_sparkle_eye(c3_rgb, c3_a, le_cx, le_cy, ew, eh, True, lash_col, skin_ref_srgb)
    wink_arc = expr_mod.draw_tapered_bezier_stroke(
        h, w,
        (re_cx - ew * 0.44, re_cy + eh * 0.14),
        (re_cx + ew * 0.02, re_cy - eh * 0.30),
        (re_cx + ew * 0.48, re_cy + eh * 0.10),
        r_start=2.4, r_mid=6.5, r_end=3.2,
    ) * hair_safe
    c3_rgb, c3_a = expr_mod.paint_solid(c3_rgb, c3_a, lash_col, wink_arc)
    wink_wing = expr_mod.draw_tapered_bezier_stroke(
        h, w,
        (re_cx + ew * 0.41, re_cy + eh * 0.04),
        (re_cx + ew * 0.50, re_cy + eh * 0.03),
        (re_cx + ew * 0.58, re_cy - eh * 0.06),
        r_start=2.6, r_mid=2.1, r_end=0.8,
    ) * hair_safe
    c3_rgb, c3_a = expr_mod.paint_solid(c3_rgb, c3_a, lash_col, wink_wing)
    c3_rgb, c3_a = expr_mod.add_rosy_blush(c3_rgb, c3_a, bl_l, bl_r, rx=42.0, ry=24.0)
    c3_rgb, c3_a = expr_mod.draw_cat_wink_mouth(c3_rgb, c3_a, mx, my - 2.0, mw * 0.90, mh * 1.05)
    c3_a *= hair_safe

    atlas = np.zeros((h * 2, w * 2, 4), dtype=np.float32)
    cells = [(0, 0, c0_rgb, c0_a), (0, 1, c1_rgb, c1_a), (1, 0, c2_rgb, c2_a), (1, 1, c3_rgb, c3_a)]
    previews = [probe.copy()]
    for r_i, c_i, crgb, ca in cells:
        clean_rgb = np.where(ca[..., None] > 0.005, crgb, skin_all_clean)
        atlas[r_i * h : (r_i + 1) * h, c_i * w : (c_i + 1) * w, :3] = clean_rgb
        atlas[r_i * h : (r_i + 1) * h, c_i * w : (c_i + 1) * w, 3] = ca
        comp = np.empty_like(probe)
        comp[..., :3] = orig_rgb * (1.0 - ca[..., None]) + clean_rgb * ca[..., None]
        comp[..., 3] = orig_a
        previews.append(comp)

    expr_mod.save_linear_rgba(atlas, out_expr_png)
    strip = np.concatenate(previews, axis=1)
    # Downsample to 256px height for compact QA sheet
    return strip[::2, ::2, :]


def render_studio_icon(obj: bpy.types.Object, tex_path: Path, out_icon_png: Path,
                       size: int = 256, yaw_deg: float = -12.0, pitch_deg: float = 10.0) -> None:
    """Render a crisp 256x256 studio 3D thumbnail with velvety matte-clay lighting + soft cocoa sticker outline."""
    orig_mats = list(obj.data.materials)
    img = bpy.data.images.load(str(tex_path))
    img.alpha_mode = "NONE"

    mat = bpy.data.materials.new("_IconClayMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.88
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.28
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)

    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("_IconWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    sc.world = world

    sun_d = bpy.data.lights.new("_IconSun", "SUN")
    sun_d.energy = 2.45
    sun = bpy.data.objects.new("_IconSun", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
    cx, cy, cz = 0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))
    span = max(max(xs) - min(xs), max(zs) - min(zs)) * 1.24

    cd = bpy.data.cameras.new("_IconCam")
    cd.type = "ORTHO"
    cd.ortho_scale = span
    cam = bpy.data.objects.new("_IconCam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam

    dist = 3.6
    yr = math.radians(yaw_deg)
    pr = math.radians(pitch_deg)
    cam.location = (
        cx + dist * math.cos(pr) * math.sin(yr),
        cy - dist * math.cos(pr) * math.cos(yr),
        cz + dist * math.sin(pr),
    )
    cam.rotation_euler = (mathutils.Vector((cx, cy, cz)) - cam.location).to_track_quat("-Z", "Y").to_euler()

    tmp = OUT_HY3D / f"_icon_{obj.name}.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp))
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba = np.flipud(px.reshape((size, size, 4))).copy()
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)

    # Slight clean candy boost + crisp sticker outline scaled for 256px
    rgb = rgba[..., :3]
    lum = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(lum + (rgb - lum) * 1.06, 0.0, 1.0)
    final_rgba = hy3d.add_double_comic_outline(rgba, ink_px=2.6, white_px=3.2)
    hy3d.save_rgba_png(final_rgba, out_icon_png)

    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cd)
    bpy.data.objects.remove(sun, do_unlink=True)
    bpy.data.lights.remove(sun_d)
    bpy.data.worlds.remove(world)
    obj.data.materials.clear()
    for m in orig_mats:
        obj.data.materials.append(m)
    bpy.data.materials.remove(mat)
    bpy.data.images.remove(img)


def process_one_head(
    head_id: str,
    has_long_hair: bool,
    acc_mode: str,
    chin_z_offset: float,
    scale_mult: float,
    lm: Dict[str, float],
) -> Tuple[dict, np.ndarray]:
    glb_path = OUT_HY3D / f"batch_{head_id}_raw.glb"
    if not glb_path.is_file():
        raise FileNotFoundError(f"Missing raw head GLB: {glb_path}")

    out_dir = ARTCDN_HEADS / head_id
    out_dir.mkdir(parents=True, exist_ok=True)
    out_fbx = out_dir / f"{head_id}.fbx"
    out_albedo = out_dir / f"{head_id}_albedo.png"
    out_expr = out_dir / f"{head_id}_expr.png"
    out_icon = out_dir / f"{head_id}_icon.png"

    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = hy3d.import_and_join_glb(glb_path, f"Hair_{head_id}", yaw_deg=0.0)

    # Align precisely to hair_apricot cranium/face/chin coordinates
    align_info = measure_and_align_head(obj, chin_z_offset, scale_mult)

    # Extract 1024x1024 cel-smoothed pastel albedo PNG
    hy3d.extract_pastel_albedo(obj, out_albedo, target_size=1024, sharpen=0.82, cel_smooth=True, sigma_c=0.052)

    # Render crisp 256x256 studio icon on high-poly welded mesh before decimation
    render_studio_icon(obj, out_albedo, out_icon, size=256, yaw_deg=-12.0, pitch_deg=10.0)

    # Build 1024x1024 2x2 UVFaceExpr dynamic expression sheet (HalfBlink / FullBlink / Happy^^ / SparkleWink)
    expr_strip = build_head_expr_atlas(obj, out_albedo, out_expr)

    # Decimate cleanly to ~6,000 tris + smooth shading + figurine AO + UV2 UVFaceExpr
    tris = hy3d.decimate_smooth_and_vcol(obj, 6000, outline_alpha=0.58)
    hy3d.bake_figurine_vertex_ao(obj, "head")
    hy3d.add_face_expr_uv2(obj)

    # Compute & write surgical hair-only Alpha mask into <id>_albedo.png
    hair_luma, mask_cov = build_surgical_hair_mask(obj, out_albedo, acc_mode, align_info)

    # Rig to exact 28-bone HeroRig (Head + smooth HairBack.1/HairBack.2 for long back hair!)
    arm_obj = hy3d.create_standard_hero_armature(lm)
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_b1 = obj.vertex_groups.new(name="HairBack.1")
    vg_b2 = obj.vertex_groups.new(name="HairBack.2")
    neck_z = lm["neck_z"]
    sh_z = lm["shoulder_z"]
    for vi, v in enumerate(obj.data.vertices):
        if has_long_hair and v.co.y > 0.04 and v.co.z < neck_z + 0.05:
            if v.co.z > sh_z - 0.04:
                t = float(np.clip((neck_z + 0.05 - v.co.z) / max((neck_z + 0.05) - (sh_z - 0.04), 0.08), 0.0, 1.0))
                vg_h.add([vi], 1.0 - t, "REPLACE")
                vg_b1.add([vi], t, "REPLACE")
            else:
                t = float(np.clip(((sh_z - 0.04) - v.co.z) / 0.24, 0.0, 1.0))
                vg_b1.add([vi], 1.0 - t, "REPLACE")
                vg_b2.add([vi], t, "REPLACE")
        else:
            vg_h.add([vi], 1.0, "REPLACE")

    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    fbx_kb = hy3d.export_rigged_fbx(arm_obj, [obj], out_fbx)
    info = {
        "id": head_id,
        "tris": tris,
        "fbx_kb": fbx_kb,
        "albedo_kb": out_albedo.stat().st_size // 1024,
        "expr_kb": out_expr.stat().st_size // 1024,
        "icon_kb": out_icon.stat().st_size // 1024,
        "base_luma_srgb": round(hair_luma, 3),
        "hair_mask_pct": round(mask_cov, 1),
        "align": align_info,
    }
    print(
        f"✅ [{head_id}] tris={tris} fbx={fbx_kb}KB albedo={info['albedo_kb']}KB "
        f"expr={info['expr_kb']}KB icon={info['icon_kb']}KB luma={hair_luma:.3f} mask={mask_cov:.1f}% "
        f"Z={align_info['bounds_z']}"
    )
    return info, expr_strip


def make_recolor_head_mat(tex_img: bpy.types.Image, base_luma: float,
                          dye_srgb: Optional[Tuple[float, float, float]],
                          sh_srgb: Optional[Tuple[float, float, float]]) -> bpy.types.Material:
    """Build an EEVEE Principled material replicating DressComicToon.shader's exact HairMask recolor."""
    mat = bpy.data.materials.new("_DollHeadMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.25

    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = tex_img

    if dye_srgb is None:
        nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        # Pre-dye texture in numpy for 100% exact parity with DressComicToon.shader L150-156!
        w, h = tex_img.size[0], tex_img.size[1]
        px = np.empty(w * h * 4, dtype=np.float32)
        tex_img.pixels.foreach_get(px)
        rgba = px.reshape((h, w, 4)).copy()
        srgb = lin_to_srgb(rgba[..., :3])
        hmask = np.clip(rgba[..., 3], 0.0, 1.0)
        lum = 0.299 * srgb[..., 0] + 0.587 * srgb[..., 1] + 0.114 * srgb[..., 2]
        rel = np.clip(lum / max(base_luma, 0.35), 0.42, 1.25)
        t_sh = smoothstep(0.60, 1.04, rel)[..., None]
        dyed = np.array(sh_srgb, dtype=np.float32) * (1.0 - t_sh) + np.array(dye_srgb, dtype=np.float32) * t_sh
        hi = smoothstep(1.03, 1.22, rel)[..., None] * 0.12
        dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)[..., None]) + hi, 0.0, 1.0)
        m3 = hmask[..., None]
        res_srgb = srgb * (1.0 - m3) + dyed * m3
        res_lin = np.concatenate([srgb_to_lin(res_srgb), np.ones((h, w, 1), dtype=np.float32)], axis=-1)
        d_img = bpy.data.images.new("_DyedTmp", width=w, height=h, alpha=True)
        d_img.pixels.foreach_set(res_lin.ravel())
        ti.image = d_img
        nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])

    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def bind_simple_clay_mat(obj: bpy.types.Object, tex_path: Path) -> None:
    img = bpy.data.images.load(str(tex_path))
    img.alpha_mode = "NONE"
    mat = bpy.data.materials.new(f"_Clay_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.25
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def render_heads_on_doll_qa(manifest: List[dict], tile_size: int = 256) -> None:
    """Mount EVERY exported head onto real hero_chibi_rig + tpl_sailor_puff and render 4-col QA sheet:
    Col 0: Front Orig | Col 1: 3/4 Sakura Pink Dyed | Col 2: Front Glacier Blue Dyed | Col 3: Back 180° Sakura Pink Dyed.
    """
    rows = []
    body_fbx = RES_ROOT / "Models" / "hero_chibi_rig.fbx"
    dress_fbx = RES_ROOT / "Models" / "tpl_sailor_puff.fbx"
    body_tex = RES_ROOT / "Textures" / "body_skin.png"
    dress_tex = RES_ROOT / "Textures" / "tpl_teal_sailor.png"

    sakura = ((0.96, 0.65, 0.76), (0.80, 0.45, 0.59))
    glacier = ((0.62, 0.82, 0.96), (0.41, 0.61, 0.80))

    for item in manifest:
        hid = item["id"]
        base_luma = item["base_luma_srgb"]
        head_fbx = ARTCDN_HEADS / hid / f"{hid}.fbx"
        head_tex = ARTCDN_HEADS / hid / f"{hid}_albedo.png"

        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(body_fbx))
        for o in list(bpy.context.scene.objects):
            if o.type == "MESH":
                if "TorsoInner" in o.name or "UpperArms" in o.name:
                    bpy.data.objects.remove(o, do_unlink=True)
                else:
                    bind_simple_clay_mat(o, body_tex)

        bpy.ops.import_scene.fbx(filepath=str(dress_fbx))
        for o in bpy.context.scene.objects:
            if o.type == "MESH" and "Dress_" in o.name:
                bind_simple_clay_mat(o, dress_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(head_fbx))
        head_objs = [o for o in bpy.context.scene.objects if o not in before and o.type == "MESH"]
        head_obj = head_objs[0]

        h_img = bpy.data.images.load(str(head_tex))
        h_img.alpha_mode = "CHANNEL_PACKED"

        sc = bpy.context.scene
        sc.render.engine = "BLENDER_EEVEE"
        sc.render.resolution_x = tile_size
        sc.render.resolution_y = tile_size
        sc.render.film_transparent = True
        sc.view_settings.view_transform = "Standard"

        world = bpy.data.worlds.new("DollQAWorld")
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
        cd.ortho_scale = 1.68
        cam = bpy.data.objects.new("Cam", cd)
        sc.collection.objects.link(cam)
        sc.camera = cam

        def snap(yaw_deg: float, dye) -> np.ndarray:
            mat = make_recolor_head_mat(h_img, base_luma, dye[0] if dye else None, dye[1] if dye else None)
            head_obj.data.materials.clear()
            head_obj.data.materials.append(mat)
            dist = 4.0
            yr = math.radians(yaw_deg)
            pr = math.radians(8.0)
            target = mathutils.Vector((0.0, 0.0, 0.84))
            cam.location = (
                dist * math.cos(pr) * math.sin(yr),
                -dist * math.cos(pr) * math.cos(yr),
                target.z + dist * math.sin(pr),
            )
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            tmp = OUT_HY3D / f"_qa_hd_{hid}.png"
            sc.render.filepath = str(tmp)
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(tmp))
            px = np.empty(tile_size * tile_size * 4, dtype=np.float32)
            im.pixels.foreach_get(px)
            bpy.data.images.remove(im)
            tmp.unlink(missing_ok=True)
            rgba = np.flipud(px.reshape((tile_size, tile_size, 4)))
            bg = np.array([0.96, 0.91, 0.92], dtype=np.float32)
            a = rgba[..., 3:4]
            comp = np.concatenate([bg * (1.0 - a) + rgba[..., :3] * a, np.ones((tile_size, tile_size, 1), dtype=np.float32)], axis=-1)
            return comp

        row_tiles = [
            snap(0.0, None),
            snap(-32.0, sakura),
            snap(0.0, glacier),
            snap(180.0, sakura),
        ]
        rows.append(np.concatenate(row_tiles, axis=1))

    TMP_DIR.mkdir(parents=True, exist_ok=True)
    qa_out = TMP_DIR / "qa_p1_heads_on_doll.png"
    hy3d.save_rgba_png(np.concatenate(rows, axis=0), qa_out)
    print(f"🖼️ Doll-mounted 10-head QA contact sheet -> {qa_out}")


def main() -> int:
    # The authored wigs have independent atlas masks; running the old colour
    # classifier on them would dye the clips and overwrite the face atlas.
    import build_combed_hair as combed
    import build_crown_hair as crown
    authored = set(combed.COMBED + crown.STYLES)
    args = parse_args()
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    only = set(args.only)

    if args.fix_masks_expr:
        # Fast surgical refresh of ONLY *_albedo.png (Alpha HairMask) & *_expr.png (zero bang bleed!)
        # on the already-exported aligned FBXs (leaves FBX & icons 100% untouched, ~18s total!)
        manifest = []
        expr_rows = []
        for head_id, _is_long, acc_mode, _chin_off, _sc_mul in HEAD_SPECS:
            if head_id in authored or (only and head_id not in only):
                continue
            out_dir = ARTCDN_HEADS / head_id
            fbx_p = out_dir / f"{head_id}.fbx"
            tex_p = out_dir / f"{head_id}_albedo.png"
            expr_p = out_dir / f"{head_id}_expr.png"
            icon_p = out_dir / f"{head_id}_icon.png"

            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=str(fbx_p))
            obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
            fpts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
            fzs = [p.z for p in fpts]
            align_info = {
                "chin_z": REF_CHIN_Z,
                "eye_z": REF_CHIN_Z + REF_EYE_CHIN_SPAN,
                "bounds_z": [round(min(fzs), 3), round(max(fzs), 3)],
            }
            hair_luma, mask_cov = build_surgical_hair_mask(obj, tex_p, acc_mode, align_info)
            expr_strip = build_head_expr_atlas(obj, tex_p, expr_p)
            expr_rows.append(expr_strip)
            manifest.append({
                "id": head_id,
                "fbx_kb": fbx_p.stat().st_size // 1024,
                "albedo_kb": tex_p.stat().st_size // 1024,
                "expr_kb": expr_p.stat().st_size // 1024,
                "icon_kb": icon_p.stat().st_size // 1024,
                "base_luma_srgb": round(hair_luma, 3),
                "hair_mask_pct": round(mask_cov, 1),
            })
            print(f"🔧 [{head_id}] refreshed mask={mask_cov:.1f}% luma={hair_luma:.3f} expr={expr_p.stat().st_size // 1024}KB")

        if expr_rows:
            TMP_DIR.mkdir(parents=True, exist_ok=True)
            sheet = np.concatenate(expr_rows, axis=0)
            bg = np.array([0.88, 0.84, 0.88], dtype=np.float32)
            a = sheet[..., 3:4]
            comp = np.concatenate([bg * (1.0 - a) + sheet[..., :3] * a, np.ones(sheet.shape[:2] + (1,), dtype=np.float32)], axis=-1)
            expr_mod.save_linear_rgba(comp, TMP_DIR / "qa_p1_heads_expr.png")
        if manifest and not args.skip_qa:
            render_heads_on_doll_qa(manifest, tile_size=256)
            (OUT_HY3D / "p1_heads_manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        return 0

    if args.qa_only:
        manifest = []
        for head_id, *_ in HEAD_SPECS:
            tex_p = ARTCDN_HEADS / head_id / f"{head_id}_albedo.png"
            img = bpy.data.images.load(str(tex_p))
            w, h = img.size[0], img.size[1]
            px = np.empty(w * h * 4, dtype=np.float32)
            img.pixels.foreach_get(px)
            bpy.data.images.remove(img)
            arr = px.reshape((h, w, 4))
            srgb = lin_to_srgb(arr[..., :3])
            lum = 0.299 * srgb[..., 0] + 0.587 * srgb[..., 1] + 0.114 * srgb[..., 2]
            a = arr[..., 3]
            med = float(np.median(lum[a > 0.8])) if np.any(a > 0.8) else 0.79
            manifest.append({
                "id": head_id,
                "fbx_kb": (ARTCDN_HEADS / head_id / f"{head_id}.fbx").stat().st_size // 1024,
                "albedo_kb": tex_p.stat().st_size // 1024,
                "expr_kb": (ARTCDN_HEADS / head_id / f"{head_id}_expr.png").stat().st_size // 1024,
                "icon_kb": (ARTCDN_HEADS / head_id / f"{head_id}_icon.png").stat().st_size // 1024,
                "base_luma_srgb": round(med, 3),
                "hair_mask_pct": round(float((a > 0.5).mean() * 100.0), 1),
            })
        render_heads_on_doll_qa(manifest, tile_size=256)
        (OUT_HY3D / "p1_heads_manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        print("📄 Refreshed 10-head QA + manifest!")
        return 0

    manifest = []
    expr_rows = []
    for head_id, is_long, acc_mode, chin_off, sc_mul in HEAD_SPECS:
        if head_id in authored or (not args.all and head_id not in only):
            continue
        info, expr_strip = process_one_head(head_id, is_long, acc_mode, chin_off, sc_mul, lm)
        manifest.append(info)
        expr_rows.append(expr_strip)

    if expr_rows:
        TMP_DIR.mkdir(parents=True, exist_ok=True)
        # Composite expression strips onto soft lavender background for crystal-clear inspection
        sheet = np.concatenate(expr_rows, axis=0)
        bg = np.array([0.88, 0.84, 0.88], dtype=np.float32)
        a = sheet[..., 3:4]
        comp = np.concatenate([bg * (1.0 - a) + sheet[..., :3] * a, np.ones(sheet.shape[:2] + (1,), dtype=np.float32)], axis=-1)
        expr_qa_out = TMP_DIR / "qa_p1_heads_expr.png"
        expr_mod.save_linear_rgba(comp, expr_qa_out)
        print(f"🖼️ 10-head 5-state expression QA sheet -> {expr_qa_out}")

    if manifest and not args.skip_qa:
        render_heads_on_doll_qa(manifest, tile_size=256)

    if manifest:
        m_out = OUT_HY3D / "p1_heads_manifest.json"
        m_out.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        print(f"📄 Manifest saved -> {m_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
