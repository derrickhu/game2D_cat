#!/usr/bin/env python3
"""Scheme A (Sunlit Peach-Cream & Mint Atelier) Borderless 3D Toy Board25D Baker.

Re-bakes ALL 22 starter dresses (6 original HY3D + 16 recolored/plump dresses)
and ALL 5 P0 board props directly from the full 20k-tri Hunyuan3D raw GLBs
in Blender EEVEE with:
  - ZERO black comic ink outline & ZERO white sticker border
  - True 2x supersampling (1024x1024 -> 512x512 Lanczos)
  - Sunlit Pixar/PopMart soft-velvet/vinyl PBR materials (Metallic=0, Roughness=0.54, Sheen=0.38)
  - 3-point golden morning boutique lighting (warm top-left key, soft peach fill, crisp warm rim)
  - Also updates AtlasSources/Ui3D/{berry_gift,atelier_gift,atelier_lock,atelier_key,atelier_alarm}.png

Outputs a 27-tile contact sheet on pale-mint (#D6F2EE) at tmp/sunlit_board25d_qa.png.

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python tools/ai3d/bake_sunlit_toy_25d.py
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path
from typing import Dict, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
BOARD_25D_DIR = RES_ROOT / "Board25D"
TEX_DIR = RES_ROOT / "Textures"
PROPS_DIR = RES_ROOT / "Props"
UI3D_DIR = ROOT / "Assets" / "DressSort" / "AtlasSources" / "Ui3D"
OUT_HY3D = ROOT / "tools" / "ai3d" / "out_hy3d"
TMP_DIR = ROOT / "tmp"
TMP_DIR.mkdir(parents=True, exist_ok=True)

sys.path.insert(0, str(ROOT / "tools" / "ai3d"))
from bake_all_board_25d import (  # noqa: E402
    GOLD_ORIGINALS,
    MISSING_BOARD_DRESSES,
    P0_PROPS_25D,
    _center_and_normalize,
    _hex_rgb,
    _sim_fabric_recolor_srgb,
)
from build_route2_dresses import _build_dress_geometry, finalize_smooth_mesh  # noqa: E402
from process_hy3d_assets import import_and_join_glb, save_rgba_png  # noqa: E402


# Vivid commercial-casual candy dye palette (replaces muted pastel hexes so EVERY dress has
# pure, luminous, unmistakable hue separation on the pale-mint #D6F2EE cabinet!)
VIVID_RECOLOR_OVERRIDES = {
    # id: (dye_hex, shadow_hex)
    "strawberry":      ("#FF468A", "#C4185A"),  # Juicy candy berry-pink with crisp white polka dots
    "grape_school":    ("#8A42F0", "#541CB8"),  # Vivid royal-grape purple sailor dress
    "blueberry":       ("#2858F0", "#1430A8"),  # Pure electric cobalt-blueberry
    "cherry_red":      ("#F22444", "#AA0E28"),  # Pure luminous candy ruby-cherry red
    "cocoa_check":     ("#9A4C24", "#5C260E"),  # Rich warm caramel-chocolate gingham
    "coral_sun":       ("#FF5A34", "#C82E10"),  # Vivid sunlit tangerine-coral
    "honey_bow":       ("#FFC418", "#D68A04"),  # Pure sunny golden-butter yellow (zero dull mustard!)
    "lilac_lace":      ("#C254F4", "#8220BC"),  # Bright orchid-amethyst (no washed-out pale lavender!)
    "mint_bow":        ("#12BE7E", "#067E50"),  # Deep vivid jewel-emerald green (pops against pale-mint cabinet!)
    "navy_stripe":     ("#1C3CA8", "#0C1E66"),  # Crisp deep marine-navy sailor
    "peach_puff":      ("#FF7C3E", "#CC4614"),  # Vivid juicy mango-peach gingham
    "sky_dot":         ("#1E98F8", "#0E62C4"),  # Pure popping azure sky-blue polka dots
}

VIVID_TPL_OVERRIDES = {
    # id: (fabric_hex, trim_hex, bow_hex)
    "cream_cloud":     ("#FFE2A8", "#FFFDF8", "#2498F8"),  # Warm golden-vanilla cream + bright sky-blue bow
    "lavender_star":   ("#8C48EC", "#FFFFFF", "#FFC620"),  # Rich royal violet + golden star bow
    "matcha_pinafore": ("#44C442", "#FFFDF6", "#FFA814"),  # Crisp fresh emerald-apple green + sunny gold bow
    "rose_velvet":     ("#E82064", "#FFF8F6", "#9A0A3E"),  # Vivid magenta-rose velvet + deep ruby bow
}


def _configure_bsdf(bsdf, kind: str = "fabric") -> None:
    """Configure crisp Pixar/PopMart vivid satin-toy BSDF (ZERO chalky white Sheen haze!)."""
    if kind == "gold":
        bsdf.inputs["Metallic"].default_value = 0.42
        bsdf.inputs["Roughness"].default_value = 0.25
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.62
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 0.35
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.12
    elif kind == "enamel":
        bsdf.inputs["Metallic"].default_value = 0.0
        bsdf.inputs["Roughness"].default_value = 0.34
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.48
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 0.25
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.18
    else:  # fabric / vivid commercial 3D toy dress (Sheen=0 eliminates chalky white veil!)
        bsdf.inputs["Metallic"].default_value = 0.0
        bsdf.inputs["Roughness"].default_value = 0.46
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.30
        if "Sheen Weight" in bsdf.inputs:
            bsdf.inputs["Sheen Weight"].default_value = 0.0
        if "Coat Weight" in bsdf.inputs:
            bsdf.inputs["Coat Weight"].default_value = 0.08
        if "Coat Roughness" in bsdf.inputs:
            bsdf.inputs["Coat Roughness"].default_value = 0.28


def _downsample_2x_box_lanczos(rgba: np.ndarray) -> np.ndarray:
    """Premultiplied-alpha 2x smooth anti-aliased downsample (1024 -> 512) with zero edge fringe."""
    h, w, _ = rgba.shape
    a = rgba[..., 3:4]
    premul = np.concatenate([rgba[..., :3] * a, a], axis=-1)
    # 2x2 area average on premultiplied RGBA gives razor-clean anti-aliasing without ringing
    premul_ds = premul.reshape(h // 2, 2, w // 2, 2, 4).mean(axis=(1, 3))
    out_a = premul_ds[..., 3:4]
    out_rgb = np.where(out_a > 1e-4, premul_ds[..., :3] / np.maximum(out_a, 1e-4), 0.0)
    out = np.concatenate([np.clip(out_rgb, 0.0, 1.0), np.clip(out_a, 0.0, 1.0)], axis=-1)
    # Kill faint alpha dust
    out[..., 3] = np.where(out[..., 3] < 0.015, 0.0, out[..., 3])
    return out


def _render_sunlit_toy(
    obj: bpy.types.Object,
    out_png: Path,
    final_size: int = 512,
    pitch_deg: float = 19.0,
    yaw_deg: float = 0.0,
    ortho_scale: float = 1.04,
    sat_boost: float = 1.12,
    bright_lift: float = 1.03,
) -> np.ndarray:
    """Render borderless 3D Pixar-toy sprite at 2x SSAA with warm sunlit boutique 3-point lighting."""
    if abs(yaw_deg) > 1e-3:
        obj.rotation_euler[2] += math.radians(yaw_deg)
        bpy.context.view_layer.update()

    render_size = final_size * 2
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = render_size
    scene.render.resolution_y = render_size
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = -0.14

    # 1. Crisp sky ambient world (lower fill = deeper, richer saturated folds with zero chalky washout!)
    world = bpy.data.worlds.new("SunlitToyWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (0.92, 0.96, 1.00, 1.0)
    bg.inputs[1].default_value = 0.36
    scene.world = world

    # 2. Warm golden morning key sun from upper-left-front
    key_d = bpy.data.lights.new("SunlitKey", "SUN")
    key_d.energy = 3.15
    key_d.color = (1.00, 0.96, 0.89)
    key_d.angle = math.radians(10.0)
    key = bpy.data.objects.new("SunlitKey", key_d)
    scene.collection.objects.link(key)
    key.rotation_euler = (math.radians(40), math.radians(-26), math.radians(-30))

    # 3. Controlled warm fill from right-front-below
    fill_d = bpy.data.lights.new("WarmFill", "AREA")
    fill_d.energy = 16.0
    fill_d.color = (1.00, 0.94, 0.90)
    fill_d.size = 3.0
    fill = bpy.data.objects.new("WarmFill", fill_d)
    scene.collection.objects.link(fill)
    fill.location = (2.1, -2.4, -0.3)
    fill.rotation_euler = (mathutils.Vector((0, 0, 0)) - fill.location).to_track_quat("-Z", "Y").to_euler()

    # 4. Crisp rim light for 3D silhouette separation on pale-mint cabinet
    rim_d = bpy.data.lights.new("SunlitRim", "AREA")
    rim_d.energy = 34.0
    rim_d.color = (1.00, 0.97, 0.91)
    rim_d.size = 2.6
    rim = bpy.data.objects.new("SunlitRim", rim_d)
    scene.collection.objects.link(rim)
    rim.location = (-1.1, 2.1, 1.8)
    rim.rotation_euler = (mathutils.Vector((0, 0, 0)) - rim.location).to_track_quat("-Z", "Y").to_euler()

    # Camera: orthographic 19deg slight top-down boutique view
    cam_d = bpy.data.cameras.new("SunlitCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("SunlitCam", cam_d)
    scene.collection.objects.link(cam)
    pitch = math.radians(pitch_deg)
    dist = 3.2
    cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch))
    cam.rotation_euler = (mathutils.Vector((0.0, 0.0, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    tmp_raw = OUT_HY3D / f"_sunlit_raw_{out_png.name}"
    scene.render.filepath = str(tmp_raw)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp_raw))
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba_hi = np.flipud(px.reshape((h, w, 4)))
    bpy.data.images.remove(im)
    tmp_raw.unlink(missing_ok=True)

    rgba = _downsample_2x_box_lanczos(rgba_hi)

    # Vivid commercial-casual saturation + crisp midtone contrast (eliminates milky/washed-out look!)
    rgb = np.clip(rgba[..., :3] * bright_lift, 0.0, 1.0)
    # Subtle S-curve contrast keeping pure whites white and deepening rich colors
    rgb = np.clip((rgb - 0.48) * 1.08 + 0.48, 0.0, 1.0)
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * sat_boost, 0.0, 1.0)

    save_rgba_png(rgba, out_png)
    return rgba


def _apply_sunlit_fabric_mats(obj: bpy.types.Object, tex_img=None, kind: str = "fabric") -> None:
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE" and tex_img is not None:
                node.image = tex_img
            elif node.type == "BSDF_PRINCIPLED":
                _configure_bsdf(node, kind=kind)


def bake_original_hy3d_dress(dress_id: str) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw_glb = OUT_HY3D / f"dress_{dress_id}_raw.glb"
    obj = import_and_join_glb(raw_glb, f"DressSunlit_{dress_id}", yaw_deg=0.0)
    _center_and_normalize(obj, target_span=0.90)

    # Keep GLB's own clean opaque RGB texture; for black_ribbon/teal_sailor/lemon_print/pink_gingham/ivory_lace
    # apply targeted fabric-only vibrancy/depth so NO original dress looks chalky-gray or washed-out!
    _apply_sunlit_fabric_mats(obj, None, kind="fabric")

    out_png = BOARD_25D_DIR / f"dress_{dress_id}.png"
    sat_map = {
        "teal_sailor":  1.34,
        "pink_gingham": 1.38,
        "black_ribbon": 1.08,
        "lemon_print":  1.45,
        "orange_slice": 1.38,
        "ivory_lace":   1.22,
    }
    lift_map = {
        "teal_sailor":  0.96,
        "pink_gingham": 0.98,
        "black_ribbon": 0.94,
        "lemon_print":  0.97,
        "orange_slice": 0.98,
        "ivory_lace":   0.95,
    }
    arr = _render_sunlit_toy(
        obj, out_png, final_size=512, pitch_deg=19.0, ortho_scale=1.04,
        sat_boost=sat_map.get(dress_id, 1.25),
        bright_lift=lift_map.get(dress_id, 0.98),
    )

    # Targeted post-grade for crisp pure colors on 3 sensitive originals:
    if dress_id == "black_ribbon":
        # Deepen chalky charcoal dress body to rich midnight-velvet black while keeping snowy collar/bow pure white!
        rgb = arr[..., :3]
        luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
        dark_mask = np.clip((0.58 - luma) / 0.18, 0.0, 1.0)
        # Rich velvet black-espresso (#221F2A) instead of dusty gray (#656565)
        deepened = rgb * np.array([0.46, 0.45, 0.52], dtype=np.float32)
        arr[..., :3] = np.clip(rgb * (1.0 - dark_mask) + deepened * dark_mask, 0.0, 1.0)
        save_rgba_png(arr, out_png)
    elif dress_id == "ivory_lace":
        # Warm creamy biscuit-vanilla tint so ivory_lace pops cleanly against cool pale-mint cabinet!
        rgb = arr[..., :3]
        warm = np.clip(rgb * np.array([1.02, 0.94, 0.82], dtype=np.float32), 0.0, 1.0)
        arr[..., :3] = warm
        save_rgba_png(arr, out_png)
    elif dress_id == "lemon_print":
        # Boost pale lemon dress into bright sunny butter-yellow!
        rgb = arr[..., :3]
        warm = np.clip(rgb * np.array([1.04, 0.98, 0.72], dtype=np.float32), 0.0, 1.0)
        arr[..., :3] = warm
        save_rgba_png(arr, out_png)

    print(f"[SunlitOrig] dress_{dress_id}.png ({out_png.stat().st_size // 1024} KB)")
    return arr


def bake_hy3d_recolored_sunlit(
    dress_id: str,
    base_id: str,
    dye_hex: str,
    shadow_hex: str,
    extra_pattern: Optional[str],
    luma_map: Dict[str, float],
) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw_glb = OUT_HY3D / f"dress_{base_id}_raw.glb"
    obj = import_and_join_glb(raw_glb, f"DressSunlit_{dress_id}", yaw_deg=0.0)
    _center_and_normalize(obj, target_span=0.90)

    tex_src = OUT_HY3D / "dress_masks" / f"dress_{base_id}.png"
    im = bpy.data.images.load(str(tex_src))
    im.colorspace_settings.name = "Non-Color"
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)

    rgba = px.reshape((h, w, 4))
    dyed_srgb = _sim_fabric_recolor_srgb(
        np.clip(rgba[..., :3], 0.0, 1.0),
        rgba[..., 3],
        luma_map.get(base_id, 0.72),
        dye_hex,
        shadow_hex,
        extra_pattern=extra_pattern,
    )
    rgba_out = np.ones((h, w, 4), dtype=np.float32)
    rgba_out[..., :3] = dyed_srgb
    tmp_tex = OUT_HY3D / f"_sunlit_tex_{dress_id}.png"
    img_out = bpy.data.images.new(f"tex_{dress_id}", width=w, height=h, alpha=False)
    img_out.colorspace_settings.name = "Non-Color"
    img_out.pixels.foreach_set(rgba_out.ravel())
    img_out.filepath_raw = str(tmp_tex)
    img_out.file_format = "PNG"
    img_out.save()
    bpy.data.images.remove(img_out)

    loaded_tex = bpy.data.images.load(str(tmp_tex))
    loaded_tex.colorspace_settings.name = "sRGB"
    _apply_sunlit_fabric_mats(obj, loaded_tex, kind="fabric")

    if dress_id in VIVID_RECOLOR_OVERRIDES:
        dye_hex, shadow_hex = VIVID_RECOLOR_OVERRIDES[dress_id]

    out_png = BOARD_25D_DIR / f"dress_{dress_id}.png"
    arr = _render_sunlit_toy(obj, out_png, final_size=512, pitch_deg=19.0, ortho_scale=1.04, sat_boost=1.22, bright_lift=0.98)
    tmp_tex.unlink(missing_ok=True)
    print(f"[SunlitDye] dress_{dress_id}.png ({base_id} -> {dye_hex}, {out_png.stat().st_size // 1024} KB)")
    return arr


def bake_plump_tpl_sunlit(
    dress_id: str,
    tpl_name: str,
    tex_name: str,
    fabric_hex: str,
    trim_hex: str,
    bow_hex: str,
) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bm = bmesh.new()
    _build_dress_geometry(bm, tpl_name, is_lod1=False)
    obj = finalize_smooth_mesh(bm, f"TplSunlit_{dress_id}", subsurf_levels=2)

    verts = obj.data.vertices
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sx = 0.90 / max(max(xs) - min(xs), 1e-4)
    sz = 0.82 / max(max(zs) - min(zs), 1e-4)
    sy = min(sx, 0.58 / max(max(ys) - min(ys), 1e-4))
    for v in verts:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - cz) * sz
    obj.data.update()

    mat = bpy.data.materials.new(f"MatSunlit_{dress_id}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    _configure_bsdf(bsdf, kind="fabric")

    tex_n = nt.nodes.new("ShaderNodeTexImage")
    tex_n.image = bpy.data.images.load(str(TEX_DIR / tex_name))

    if tex_name == "tpl_p0_lolita.png":
        mix_mul = nt.nodes.new("ShaderNodeMix")
        mix_mul.data_type = "RGBA"
        mix_mul.blend_type = "MULTIPLY"
        mix_mul.inputs["Factor"].default_value = 0.45
        fc = _hex_rgb(fabric_hex)
        mix_mul.inputs[7].default_value = (float(fc[0]), float(fc[1]), float(fc[2]), 1.0)
        nt.links.new(tex_n.outputs["Color"], mix_mul.inputs[6])
        nt.links.new(mix_mul.outputs[2], bsdf.inputs["Base Color"])
    else:
        ca_name = obj.data.color_attributes[0].name if obj.data.color_attributes else "Color"
        vc_n = nt.nodes.new("ShaderNodeAttribute")
        vc_n.attribute_name = ca_name
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(vc_n.outputs["Color"], sep.inputs["Color"])

        def hex_lin(hx: str) -> Tuple[float, float, float]:
            c = _hex_rgb(hx)
            lin = np.where(c <= 0.04045, c / 12.92, np.power((c + 0.055) / 1.055, 2.4))
            return (float(lin[0]), float(lin[1]), float(lin[2]))

        fc, tc, bc = hex_lin(fabric_hex), hex_lin(trim_hex), hex_lin(bow_hex)

        def scale_rgb(col_t, ch_out):
            m = nt.nodes.new("ShaderNodeMix")
            m.data_type = "RGBA"
            m.blend_type = "MIX"
            m.inputs[6].default_value = (0.0, 0.0, 0.0, 1.0)
            m.inputs[7].default_value = (col_t[0], col_t[1], col_t[2], 1.0)
            nt.links.new(ch_out, m.inputs["Factor"])
            return m.outputs[2]

        c_r = scale_rgb(fc, sep.outputs["Red"])
        c_g = scale_rgb(tc, sep.outputs["Green"])
        c_b = scale_rgb(bc, sep.outputs["Blue"])

        add1 = nt.nodes.new("ShaderNodeMix")
        add1.data_type = "RGBA"
        add1.blend_type = "ADD"
        add1.inputs["Factor"].default_value = 1.0
        nt.links.new(c_r, add1.inputs[6])
        nt.links.new(c_g, add1.inputs[7])

        add2 = nt.nodes.new("ShaderNodeMix")
        add2.data_type = "RGBA"
        add2.blend_type = "ADD"
        add2.inputs["Factor"].default_value = 1.0
        nt.links.new(add1.outputs[2], add2.inputs[6])
        nt.links.new(c_b, add2.inputs[7])

        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        nt.links.new(tex_n.outputs["Color"], mul.inputs[6])
        nt.links.new(add2.outputs[2], mul.inputs[7])
        nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])

    nt.links.new(bsdf.outputs["BSDF"], out_n.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)

    out_png = BOARD_25D_DIR / f"dress_{dress_id}.png"
    arr = _render_sunlit_toy(obj, out_png, final_size=512, pitch_deg=19.0, ortho_scale=1.04, sat_boost=1.26, bright_lift=0.98)
    print(f"[SunlitTpl] dress_{dress_id}.png ({tpl_name}, {out_png.stat().st_size // 1024} KB)")
    return arr


def bake_p0_prop_sunlit(prop_name: str, pitch_deg: float, yaw_deg: float, target_span: float) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw_glb = OUT_HY3D / f"p0_{prop_name}_raw.glb"
    obj = import_and_join_glb(raw_glb, f"PropSunlit_{prop_name}", yaw_deg=0.0)
    _center_and_normalize(obj, target_span=target_span)

    clean_tex = PROPS_DIR / f"{prop_name}.png"
    loaded_tex = None
    if clean_tex.exists():
        loaded_tex = bpy.data.images.load(str(clean_tex))
        loaded_tex.colorspace_settings.name = "sRGB"

    kind = "gold" if prop_name in ("prop_gold_lock", "prop_wing_key") else "enamel"
    _apply_sunlit_fabric_mats(obj, loaded_tex, kind=kind)

    out_png = BOARD_25D_DIR / f"{prop_name}.png"
    arr = _render_sunlit_toy(obj, out_png, final_size=512, pitch_deg=pitch_deg, yaw_deg=yaw_deg,
                             ortho_scale=1.04, sat_boost=1.14, bright_lift=1.04)

    # Also mirror crisp borderless prop icons into AtlasSources/Ui3D/ (256x256) so board props match!
    ui_map = {
        "prop_mystery_box": ["berry_gift"],
        "prop_victory_box": ["atelier_gift"],
        "prop_gold_lock":   ["atelier_lock"],
        "prop_wing_key":    ["atelier_key"],
        "prop_retro_alarm": ["atelier_alarm"],
    }
    if prop_name in ui_map:
        arr_256 = _downsample_2x_box_lanczos(arr)
        for key in ui_map[prop_name]:
            save_rgba_png(arr_256, UI3D_DIR / f"{key}.png")
    print(f"[SunlitProp] {prop_name}.png ({kind}, {out_png.stat().st_size // 1024} KB)")
    return arr


def build_mint_contact_sheet() -> None:
    """27-tile contact sheet directly over our Scheme A pale-mint (#D6F2EE) cabinet backdrop!"""
    tile = 256
    cols = 6
    names = (
        [f"dress_{d}" for d in GOLD_ORIGINALS]
        + [f"dress_{spec[0]}" for spec in MISSING_BOARD_DRESSES]
        + [p[0] for p in P0_PROPS_25D]
    )
    rows = int(math.ceil(len(names) / float(cols)))
    sheet = np.zeros((rows * tile, cols * tile, 4), dtype=np.float32)
    # Pale-mint #D6F2EE cabinet interior backdrop
    sheet[..., 0] = 0xD6 / 255.0
    sheet[..., 1] = 0xF2 / 255.0
    sheet[..., 2] = 0xEE / 255.0
    sheet[..., 3] = 1.0

    for idx, stem in enumerate(names):
        p = BOARD_25D_DIR / f"{stem}.png"
        if not p.exists():
            continue
        im = bpy.data.images.load(str(p))
        im.scale(tile, tile)
        px = np.empty(tile * tile * 4, dtype=np.float32)
        im.pixels.foreach_get(px)
        arr = np.flipud(px.reshape((tile, tile, 4)))
        bpy.data.images.remove(im)

        r, c = divmod(idx, cols)
        y0, x0 = r * tile, c * tile
        bg = sheet[y0 : y0 + tile, x0 : x0 + tile, :3]
        a = arr[..., 3:4]
        sheet[y0 : y0 + tile, x0 : x0 + tile, :3] = bg * (1.0 - a) + arr[..., :3] * a

    out_qa = TMP_DIR / "sunlit_board25d_qa.png"
    save_rgba_png(sheet, out_qa)
    print(f"QA contact sheet -> {out_qa}")


def main() -> None:
    luma_file = OUT_HY3D / "mini_dresses_base_luma.json"
    luma_map = json.loads(luma_file.read_text(encoding="utf-8")) if luma_file.exists() else {}

    for orig in GOLD_ORIGINALS:
        bake_original_hy3d_dress(orig)

    for spec in MISSING_BOARD_DRESSES:
        if spec[1] == "hy3d":
            _, _, base_id, dye_hex, sh_hex, pat = spec
            if spec[0] in VIVID_RECOLOR_OVERRIDES:
                dye_hex, sh_hex = VIVID_RECOLOR_OVERRIDES[spec[0]]
            bake_hy3d_recolored_sunlit(spec[0], base_id, dye_hex, sh_hex, pat, luma_map)
        else:
            _, _, tpl_name, tex_name, f_hex, t_hex, b_hex = spec
            if spec[0] in VIVID_TPL_OVERRIDES:
                f_hex, t_hex, b_hex = VIVID_TPL_OVERRIDES[spec[0]]
            bake_plump_tpl_sunlit(spec[0], tpl_name, tex_name, f_hex, t_hex, b_hex)

    for pname, pitch, yaw, span in P0_PROPS_25D:
        bake_p0_prop_sunlit(pname, pitch, yaw, span)

    build_mint_contact_sheet()


if __name__ == "__main__":
    main()
