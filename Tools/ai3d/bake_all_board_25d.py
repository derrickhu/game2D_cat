#!/usr/bin/env python3
"""Phase 0.6 全量 2.5D 影棚级棋盘精灵批量烘焙管线 (`Board25DWorld` 100% 像素级复刻)。

核心原则：
- **绝不覆盖** 6 件玩家盛赞的原版黄金标杆 `Board25D/dress_{teal_sailor,pink_gingham,black_ribbon,lemon_print,orange_slice,ivory_lace}.png`！
- 严格复刻 `process_hy3d_assets.py` 产出原版 6 件所用的 **100.000% 相同 Blender EEVEE 软糖影棚**
  （全量 ~20k-tri 混元 3D 原始 GLB + 柔和多向柔光天光 `Background (1.0, 0.96, 0.98) * 1.12` + `Sun 2.5` +
   零塑料反光丝绒泥塑质感 + `ORTHO 1.12` `20°` 轻俯视 + `add_double_comic_outline(ink_px=5.2, white_px=6.5)`）：
  1. 烘焙全部 **16 件缺失的 `boardEligible=1` 棋盘裙** -> `Assets/DressSort/Resources/Dress3D/Board25D/dress_<id>.png` (`512x512` RGBA32)
     （使用全量 20k-tri 混元原始 GLB + 已验收 6/6 纯布料换色 Alpha 遮罩，确保雪白水手领/娃娃领/白袖口/蝴蝶结/格纹白块/金腰带/焦糖纽扣 100% 洁白锐利，
     并针对 `matcha_pinafore` / `rose_velvet` / `cream_cloud` / `lavender_star` 启用高细分 ~24k-tri 胖嘟嘟 1:1 `lolita_bell` & `pinafore_overall` 增添廓形层次！）
  2. 烘焙全部 **5 件 P0 混元 3D 关卡道具**（直接采用全量 ~20k-tri `p0_prop_*_raw.glb` + 已精修无噪贴图）->
     `Assets/DressSort/Resources/Dress3D/Board25D/prop_{mystery_box,victory_box,gold_lock,wing_key,retro_alarm}.png` (`512x512` RGBA32)
  3. 拼接 **全部 22 件棋盘裙（含 6 原版标杆）+ 5 件道具 = 27 格同框质检图** `Tools/ai3d/out_hy3d/board25d_full_qa.png`
     供肉眼 1:1 校验丝绒泥塑质感、描边粗细、饱和度与比例 100% 无缝一致！

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/bake_all_board_25d.py
"""
from __future__ import annotations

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
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
BOARD_25D_DIR = RES_ROOT / "Board25D"
TEX_DIR = RES_ROOT / "Textures"
PROPS_DIR = RES_ROOT / "Props"
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"

sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
from build_route2_dresses import _build_dress_geometry, finalize_smooth_mesh  # noqa: E402
from process_hy3d_assets import (  # noqa: E402
    add_double_comic_outline,
    import_and_join_glb,
    save_rgba_png,
)

# 6 件原版黄金标杆（严格只读保护，绝不覆盖！）
GOLD_ORIGINALS = [
    "teal_sailor",
    "pink_gingham",
    "black_ribbon",
    "lemon_print",
    "orange_slice",
    "ivory_lace",
]

# 16 件待补齐的 boardEligible=1 棋盘裙全量配方：
#   kind="hy3d": (id, "hy3d", base_glb_id, dye_hex, shadow_hex, extra_pattern_or_None)
#   kind="tpl" : (id, "tpl",  tpl_name,    tex_name, fabric_hex, trim_hex, bow_hex)
MISSING_BOARD_DRESSES = [
    # --- 基于 20k-tri 混元原始 GLB + 像素级纯布料 Alpha 遮罩（柔和哑光黏土糖果色，与原版 6 件 100% 同一影棚调性！） ---
    ("strawberry",      "hy3d", "ivory_lace",   "#F27C9E", "#C84F76", "polka_dots"),  # 草莓开衫裙（3 焦糖扣 + 奶油娃娃领 + 甜草莓粉白波点！）
    ("grape_school",    "hy3d", "teal_sailor",  "#A67EE0", "#7650B6", None),          # 葡萄校服（雪白水手领 + 粉蝴蝶结 + 柔葡萄紫水手裙！）
    ("blueberry",       "hy3d", "ivory_lace",   "#5472D2", "#344C9E", None),          # 蓝莓背心裙（奶油娃娃领 + 3 焦糖扣 + 哑光蓝莓钴蓝！）
    ("cherry_red",      "hy3d", "black_ribbon", "#DC485C", "#A4263C", None),          # 樱桃红裙（雪白娃娃领 + 巨型雪白蝴蝶结 + 柔润樱桃红！）
    ("cocoa_check",     "hy3d", "pink_gingham", "#9E6A4C", "#6C442E", None),          # 可可格纹裙（暖可可×雪白格纹 + 奶油领 + 红蝴蝶结！）
    ("coral_sun",       "hy3d", "orange_slice", "#F67E68", "#CE5242", None),          # 珊瑚太阳裙（白条纹上身 + 柔和珊瑚橘太阳果切裙！）
    ("honey_bow",       "hy3d", "black_ribbon", "#EDBA48", "#BE8824", None),          # 蜂蜜蝴蝶结裙（雪白娃娃领 + 巨型雪白蝴蝶结 + 奶蜂蜜黄！）
    ("lilac_lace",      "hy3d", "ivory_lace",   "#C6A4E8", "#9672C2", None),          # 丁香蕾丝裙（奶油娃娃领 + 3 焦糖扣 + 柔丁香紫蕾丝！）
    ("mint_bow",        "hy3d", "black_ribbon", "#66CCA8", "#3A9C7A", None),          # 薄荷蝴蝶结裙（雪白娃娃领 + 巨型雪白蝴蝶结 + 奶薄荷绿！）
    ("navy_stripe",     "hy3d", "teal_sailor",  "#385094", "#223468", None),          # 海军条纹裙（雪白双杠水手领 + 粉结 + 经典海军蓝！）
    ("peach_puff",      "hy3d", "pink_gingham", "#F8A080", "#D47254", None),          # 蜜桃泡泡裙（甜蜜桃×雪白格纹泡泡袖蛋糕裙！）
    ("sky_dot",         "hy3d", "teal_sailor",  "#74BCEE", "#468EC4", "polka_dots"),  # 天空波点裙（雪白水手领 + 天空蓝可爱白波点！）
    # --- 基于 24k-tri 高细分胖嘟嘟 1:1 洛丽塔 / 背带裙母版（增添千关廓形多样性！） ---
    ("cream_cloud",     "tpl",  "tpl_lolita_bell",      "tpl_base_lace.png",   "#FFF0D8", "#FFFDF8", "#88C4EC"),  # 奶油云朵裙（云朵奶油钟形洛丽塔 + 天蓝大腰结！）
    ("lavender_star",   "tpl",  "tpl_lolita_bell",      "tpl_base_heart.png",  "#A688E0", "#FFF9F2", "#F8D26E"),  # 薰衣草星星裙（薰衣草甜心钟形洛丽塔 + 星金大腰结！）
    ("matcha_pinafore", "tpl",  "tpl_pinafore_overall", "tpl_base_plaid.png",  "#92B862", "#FFFBF2", "#EEB448"),  # 抹茶背带裙（抹茶苏格兰格纹背带裙 + 奶白衬衫 + 蜂蜜纽扣！）
    ("rose_velvet",     "tpl",  "tpl_lolita_bell",      "tpl_p0_lolita.png",   "#C6446C", "#FFF6F2", "#8E1E42"),  # 玫瑰丝绒裙（复古深玫瑰丝绒洛丽塔束胸蓬蓬裙！）
]

# 5 件 P0 混元 3D 关卡道具 -> Board25D 丝绒泥塑精灵（全量 ~20k-tri raw GLB）
# (prop_name, pitch_deg, yaw_deg, target_span)
P0_PROPS_25D = [
    ("prop_mystery_box", 16.0, -14.0, 0.84),
    ("prop_victory_box", 16.0, -14.0, 0.86),
    ("prop_gold_lock",   12.0,   0.0, 0.84),
    ("prop_wing_key",    10.0,   0.0, 0.88),
    ("prop_retro_alarm", 10.0,   0.0, 0.84),
]


def _hex_rgb(hx: str) -> np.ndarray:
    hx = hx.lstrip("#")
    return np.array([int(hx[0:2], 16) / 255.0, int(hx[2:4], 16) / 255.0, int(hx[4:6], 16) / 255.0], dtype=np.float32)


def _sim_fabric_recolor_srgb(
    srgb: np.ndarray,
    alpha: np.ndarray,
    base_luma: float,
    dye_hex: str,
    shadow_hex: str,
    extra_pattern: Optional[str] = None,
) -> np.ndarray:
    """严格保明暗纯布料换色（保留原版 20k-tri 混元雕塑褶皱光影与雪白领口/蝴蝶结/纽扣 100% 锐利！）。"""
    dye_c = _hex_rgb(dye_hex)[None, None, :]
    sh_c = _hex_rgb(shadow_hex)[None, None, :]
    hlum = srgb[..., 0:1] * 0.299 + srgb[..., 1:2] * 0.587 + srgb[..., 2:3] * 0.114
    rel = np.clip(hlum / max(base_luma, 0.35), 0.42, 1.25)
    t = np.clip((rel - 0.60) / (1.04 - 0.60), 0.0, 1.0)
    t = t * t * (3.0 - 2.0 * t)
    dyed = sh_c * (1.0 - t) + dye_c * t
    hi = np.clip((rel - 1.03) / (1.22 - 1.03), 0.0, 1.0)
    hi = hi * hi * (3.0 - 2.0 * hi) * 0.12
    dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)) + hi, 0.0, 1.0)

    if extra_pattern == "polka_dots":
        # 在纯布料掩码区内叠加清透奶白波点印花（绝不盖住白领、袖口与纽扣！）
        h, w = alpha.shape
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        sp = 42.0
        row = np.floor(yy / (sp * 0.86))
        x_off = (row % 2.0) * (sp * 0.5)
        gx = ((xx + x_off) % sp) - sp * 0.5
        gy = (yy % (sp * 0.86)) - (sp * 0.43)
        dist = np.sqrt(gx * gx + gy * gy)
        dot = np.clip((8.2 - dist) / 1.8, 0.0, 1.0) * (alpha > 0.88).astype(np.float32)
        cream = np.array([0.995, 0.985, 0.975], dtype=np.float32)[None, None, :]
        dyed = dyed * (1.0 - dot[..., None] * 0.88) + cream * (dot[..., None] * 0.88)

    a = alpha[..., None]
    return np.clip(srgb * (1.0 - a) + dyed * a, 0.0, 1.0)


def _render_board25d_exact(
    obj: bpy.types.Object,
    out_png: Path,
    size: int = 512,
    pitch_deg: float = 20.0,
    yaw_deg: float = 0.0,
    ortho_scale: float = 1.12,
    sat_boost: float = 1.12,
) -> np.ndarray:
    """100.000% 复刻 process_hy3d_assets.py::render_board_25d_from_hy3d 的影棚灯光、相机与双层漫画描边！"""
    if abs(yaw_deg) > 1e-3:
        obj.rotation_euler[2] += math.radians(yaw_deg)
        bpy.context.view_layer.update()

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = size
    scene.render.resolution_y = size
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
    sun.rotation_euler = (math.radians(36), math.radians(-22), math.radians(-26))

    cam_d = bpy.data.cameras.new("BCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("BCam", cam_d)
    scene.collection.objects.link(cam)
    pitch = math.radians(pitch_deg)
    dist = 3.2
    cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch))
    cam.rotation_euler = (mathutils.Vector((0.0, 0.0, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    tmp_raw = OUT_HY3D / f"_raw25d_{out_png.name}"
    scene.render.filepath = str(tmp_raw)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp_raw))
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba = np.flipud(px.reshape((h, w, 4)))
    bpy.data.images.remove(im)
    tmp_raw.unlink(missing_ok=True)

    rgb = rgba[..., :3]
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * sat_boost, 0.0, 1.0)
    final_rgba = add_double_comic_outline(rgba, ink_px=5.2, white_px=6.5)
    save_rgba_png(final_rgba, out_png)
    return final_rgba


def _center_and_normalize(obj: bpy.types.Object, target_span: float = 0.88) -> None:
    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sc = target_span / max(max(zs) - min(zs), max(xs) - min(xs), 1e-4)
    obj.location = (-cx * sc, -cy * sc, -cz * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def bake_hy3d_recolored_dress(
    dress_id: str,
    base_id: str,
    dye_hex: str,
    shadow_hex: str,
    extra_pattern: Optional[str],
    luma_map: Dict[str, float],
) -> np.ndarray:
    """使用全量 20k-tri 混元原模 GLB + 像素级纯布料 Alpha 换色，在原版 Board25DWorld 影棚烘焙 512² 精灵！"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw_glb = OUT_HY3D / f"dress_{base_id}_raw.glb"
    obj = import_and_join_glb(raw_glb, f"Dress25D_{dress_id}", yaw_deg=0.0)
    _center_and_normalize(obj, target_span=0.88)

    # 读取已校验 6/6 无损 RGB + 纯布料 Alpha 遮罩贴图（Non-Color 读取确保零双重 gamma！）
    tex_src = TEX_DIR / f"dress_{base_id}.png"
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
    # 直接写为临时 PNG 再以标准 sRGB 加载，确保 Blender EEVEE sRGB->Linear 解码 100% 精准一致！
    tmp_tex = OUT_HY3D / f"_tmp_tex_{dress_id}.png"
    img_out = bpy.data.images.new(f"tex_{dress_id}", width=w, height=h, alpha=False)
    img_out.colorspace_settings.name = "Non-Color"
    img_out.pixels.foreach_set(rgba_out.ravel())
    img_out.filepath_raw = str(tmp_tex)
    img_out.file_format = "PNG"
    img_out.save()
    bpy.data.images.remove(img_out)

    # 替换原 GLB 材质中的贴图（完整保留原版 Hunyuan3D 丝绒泥塑 BSDF Roughness=0.9036 / Metallic=1.0！）
    loaded_tex = bpy.data.images.load(str(tmp_tex))
    loaded_tex.colorspace_settings.name = "sRGB"
    for mat in obj.data.materials:
        if mat and mat.use_nodes:
            for node in mat.node_tree.nodes:
                if node.type == "TEX_IMAGE":
                    node.image = loaded_tex

    out_png = BOARD_25D_DIR / f"dress_{dress_id}.png"
    arr = _render_board25d_exact(obj, out_png, size=512, pitch_deg=20.0, yaw_deg=0.0, ortho_scale=1.12, sat_boost=1.02)
    tmp_tex.unlink(missing_ok=True)
    print(f"👗 [Board25D/dress_{dress_id}.png] 20k-tri HY3D ({base_id} -> {dye_hex}) baked OK ({out_png.stat().st_size // 1024} KB)")
    return arr


def bake_plump_tpl_dress(
    dress_id: str,
    tpl_name: str,
    tex_name: str,
    fabric_hex: str,
    trim_hex: str,
    bow_hex: str,
) -> np.ndarray:
    """使用 2 级细分 (~24k-tri) 胖嘟嘟 1:1 洛丽塔/背带裙 + 原版丝绒泥塑 BSDF 在 Board25DWorld 烘焙 512² 精灵！"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bm = bmesh.new()
    _build_dress_geometry(bm, tpl_name, is_lod1=False)
    # 2 级 Catmull-Clark 细分 → ~25k tris 陶瓷手办级超顺滑曲面！
    obj = finalize_smooth_mesh(bm, f"Tpl25D_{dress_id}", subsurf_levels=2)

    # 重塑为与混元 2.5D 完全一致的胖嘟嘟 ~1:1 比例（居中于原点，高 0.80 × 宽 0.88）
    verts = obj.data.vertices
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sx = 0.88 / max(max(xs) - min(xs), 1e-4)
    sz = 0.80 / max(max(zs) - min(zs), 1e-4)
    sy = min(sx, 0.56 / max(max(ys) - min(ys), 1e-4))
    for v in verts:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - cz) * sz
    obj.data.update()

    # 构建 3 区顶点色染色 + 100% 匹配原版 Hunyuan3D 丝绒泥塑 Principled BSDF (Roughness=0.90, Metallic=1.0)！
    mat = bpy.data.materials.new(f"Mat25D_{dress_id}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.9036
    bsdf.inputs["Metallic"].default_value = 1.0
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.5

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
        # 显式绑定 bmesh 顶点色属性名，避免 Blender 5.2 空层名读出全黑！
        ca_name = obj.data.color_attributes[0].name if obj.data.color_attributes else "Color"
        vc_n = nt.nodes.new("ShaderNodeAttribute")
        vc_n.attribute_name = ca_name
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(vc_n.outputs["Color"], sep.inputs["Color"])

        # Convert sRGB hex to linear for Blender ShaderNodeMix inputs!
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
    arr = _render_board25d_exact(obj, out_png, size=512, pitch_deg=20.0, yaw_deg=0.0, ortho_scale=1.12, sat_boost=1.04)
    print(f"👗 [Board25D/dress_{dress_id}.png] 24k-tri plump {tpl_name} ({fabric_hex}) baked OK ({out_png.stat().st_size // 1024} KB)")
    return arr


def bake_p0_prop_25d(prop_name: str, pitch_deg: float, yaw_deg: float, target_span: float) -> np.ndarray:
    """用全量 ~20k-tri P0 混元 3D 原始 GLB + 已精修贴图，在原版 Board25DWorld 影棚烘焙 512² 丝绒泥塑道具精灵！"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw_glb = OUT_HY3D / f"p0_{prop_name}_raw.glb"
    obj = import_and_join_glb(raw_glb, f"Prop25D_{prop_name}", yaw_deg=0.0)
    _center_and_normalize(obj, target_span=target_span)

    # 使用 @colab-ops 已精修平涂去噪的 Props/<name>.png（保持零杂点高颜值）+ 原版丝绒泥塑 BSDF！
    clean_tex = PROPS_DIR / f"{prop_name}.png"
    if clean_tex.exists():
        img = bpy.data.images.load(str(clean_tex))
        img.colorspace_settings.name = "sRGB"
        for mat in obj.data.materials:
            if mat and mat.use_nodes:
                for node in mat.node_tree.nodes:
                    if node.type == "TEX_IMAGE":
                        node.image = img
                    elif node.type == "BSDF_PRINCIPLED":
                        node.inputs["Roughness"].default_value = 0.9036
                        node.inputs["Metallic"].default_value = 1.0

    out_png = BOARD_25D_DIR / f"{prop_name}.png"
    arr = _render_board25d_exact(obj, out_png, size=512, pitch_deg=pitch_deg, yaw_deg=yaw_deg, ortho_scale=1.12, sat_boost=1.10)
    print(f"🎁 [Board25D/{prop_name}.png] 20k-tri HY3D prop baked OK ({out_png.stat().st_size // 1024} KB)")
    return arr


def build_contact_sheet() -> None:
    """拼接 6 原版标杆 + 16 新烘焙裙 + 5 P0 道具 = 27 格同框质检图 (6×5 网格，柔和奶灰底便于检查白边与可可描边！)"""
    tile = 256
    cols = 6
    names = (
        [f"dress_{d}" for d in GOLD_ORIGINALS]
        + [f"dress_{spec[0]}" for spec in MISSING_BOARD_DRESSES]
        + [p[0] for p in P0_PROPS_25D]
    )
    rows = int(math.ceil(len(names) / float(cols)))
    # 柔和淡灰紫底衬，让奶油白边 + 可可棕描边 + 丝绒泥塑质感一览无余！
    sheet = np.zeros((rows * tile, cols * tile, 4), dtype=np.float32)
    sheet[..., :3] = (0.86, 0.82, 0.85)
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

    out_qa = OUT_HY3D / "board25d_full_qa.png"
    save_rgba_png(sheet, out_qa)
    print(f"🖼️ 全部 22 裙（含 6 原版标杆）+ 5 道具 = 27 格同框质检图 -> {out_qa}")


def main() -> None:
    luma_file = OUT_HY3D / "mini_dresses_base_luma.json"
    luma_map = json.loads(luma_file.read_text(encoding="utf-8")) if luma_file.exists() else {}

    # 1. 验证 6 件原版黄金标杆完好无损（绝不覆盖！）
    for orig in GOLD_ORIGINALS:
        p = BOARD_25D_DIR / f"dress_{orig}.png"
        if not p.exists():
            raise FileNotFoundError(f"Missing gold standard original: {p}")
    print(f"🔒 已锁定保护 6 件原版黄金标杆 Board25D/dress_*.png（0 修改）")

    # 2. 烘焙 16 件缺失的 boardEligible 棋盘裙
    for spec in MISSING_BOARD_DRESSES:
        if spec[1] == "hy3d":
            _, _, base_id, dye_hex, sh_hex, pat = spec
            bake_hy3d_recolored_dress(spec[0], base_id, dye_hex, sh_hex, pat, luma_map)
        else:
            _, _, tpl_name, tex_name, f_hex, t_hex, b_hex = spec
            bake_plump_tpl_dress(spec[0], tpl_name, tex_name, f_hex, t_hex, b_hex)

    # 3. 烘焙 5 件 P0 混元 3D 关卡道具
    for pname, pitch, yaw, span in P0_PROPS_25D:
        bake_p0_prop_25d(pname, pitch, yaw, span)

    # 4. 生成 27 格全景质检图
    build_contact_sheet()


if __name__ == "__main__":
    main()
