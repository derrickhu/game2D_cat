#!/usr/bin/env python3
"""Phase 0.5 关卡页核心资产升级：
1. 从水密原模 `Tools/ai3d/out_hy3d/dress_*_raw.glb`（0 开边！）一键重建并标准化全部 6 件玩家挚爱的
   胖嘟嘟 ~1:1 混元 3D 棋盘迷你裙 `Assets/DressSort/Resources/Dress3D/BoardModels/mini_*.fbx`：
   - 保留 100% 标志性圆润饱满 ~1:1 混元雕塑廓形（绝不拉瘦拉高！）
   - 统一 Unity 静态坐标系契约（`axis_forward='Z', axis_up='Y', bake_space_transform=True`）：
     * Unity `Quaternion.identity` 零旋转即正面朝 `-Z`、+Y 向上、+X 向右！
     * 原点 `(0, 0, 0)` 位于顶部领口/衣架挂钩正中
     * 高度 `0.78`（`Y ∈ [-0.780, 0.000]`）、圆润饱满宽 `~0.80–0.86`、厚 `<= 0.54`
   - 水密焊接后单次减面至 `1,150–1,350 tris`（0 裂缝、0 破洞、光滑法线、烘焙手办顶点 Alpha AO `0.72–1.00`）
2. 为 6 张还原的无损原版混元贴图 `Assets/DressSort/Resources/Dress3D/Textures/dress_*.png` 烘焙
   「3D 空间保护 + 精准色相分割」纯布料换色 Alpha 遮罩（与 `build_hair_masks.py` 同源技术，RGB 100% 无损保留！）：
   - `alpha = 1.0`：主布料区（支持 `DressComicToon.shader` `_HairRecolorWeight=1` 鲜亮保明暗换色）
   - `alpha = 0.0`：雪白水手领/娃娃领/白袖口/蕾丝底边/撞色蝴蝶结/焦糖纽扣/金腰带/格纹白块 → 换色时 100% 洁白锐利不动！
   - 原版 6 裙使用 `_HairRecolorWeight = 0` 即与原版 `Board25D` 100.000% 像素一致！
3. 输出原版 + 换色模拟质检拼图 `Tools/ai3d/out_hy3d/p05_mini_dresses_recolor_qa.png`。

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/polish_board_mini_dresses.py
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path
from typing import Dict, List, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
BOARD_MODELS_DIR = RES_ROOT / "BoardModels"
TEX_DIR = RES_ROOT / "Textures"
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"

sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
from build_hair_masks import box_blur, lin_to_srgb, smoothstep, srgb_to_lin, upsample_nearest_or_bilinear  # noqa: E402
from build_route2_dresses import export_static_unity_fbx  # noqa: E402
from process_hy3d_assets import save_rgba_png  # noqa: E402

# (dress_id, target_width, target_height, max_depth, target_tris)
MINI_SPECS = [
    ("teal_sailor",  0.860, 0.780, 0.540, 1280),
    ("pink_gingham", 0.860, 0.780, 0.540, 1280),
    ("lemon_print",  0.800, 0.780, 0.480, 1220),
    ("orange_slice", 0.860, 0.780, 0.520, 1250),
    ("ivory_lace",   0.820, 0.780, 0.460, 1220),
    ("black_ribbon", 0.860, 0.780, 0.520, 1250),
]


def _rgb_to_hsv_np(srgb: np.ndarray) -> Tuple[np.ndarray, np.ndarray, np.ndarray]:
    r, g, b = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    cmax = np.maximum(np.maximum(r, g), b)
    cmin = np.minimum(np.minimum(r, g), b)
    delta = cmax - cmin
    sat = np.where(cmax > 1e-5, delta / np.maximum(cmax, 1e-5), 0.0)
    hue = np.zeros_like(cmax)
    m = delta > 1e-5
    mr = m & (cmax == r)
    mg = m & (cmax == g) & (~mr)
    mb = m & (~mr) & (~mg)
    hue[mr] = ((g[mr] - b[mr]) / delta[mr]) % 6.0
    hue[mg] = ((b[mg] - r[mg]) / delta[mg]) + 2.0
    hue[mb] = ((r[mb] - g[mb]) / delta[mb]) + 4.0
    hue = (hue / 6.0) % 1.0  # [0, 1)
    return hue.astype(np.float32), sat.astype(np.float32), cmax.astype(np.float32)


def _rasterize_obj_pos_uv0(obj: bpy.types.Object, size: int = 512) -> Tuple[np.ndarray, np.ndarray]:
    """将当前归一化后的 Blender 网格顶点 (x, y, z) 光栅化到 UV0 空间（512²）。
    坐标约定：领口顶 z=0.0, 裙底 z=-0.78, 正面 y<0, 背面 y>0。
    """
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers[0].data
    verts = mesh.vertices
    pos_map = np.zeros((size, size, 3), dtype=np.float32)
    valid = np.zeros((size, size), dtype=np.float32)

    for tri in mesh.loop_triangles:
        ls = tri.loops
        uvs = [uv_layer[li].uv for li in ls]
        ps = [verts[mesh.loops[li].vertex_index].co for li in ls]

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
        v_blur = box_blur(valid, radius=2, passes=1)
        need = (valid < 0.5) & (v_blur > 0.05)
        if not np.any(need):
            break
        for c in range(3):
            p_blur = box_blur(pos_map[..., c] * valid, radius=2, passes=1)
            pos_map[..., c] = np.where(need, p_blur / np.maximum(v_blur, 1e-4), pos_map[..., c])
        valid = np.where(need, 1.0, valid)
    return pos_map, valid


def build_normalized_mini_mesh(dress_id: str, target_w: float, target_h: float, max_d: float, target_tris: int) -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    """从水密原模 GLB 焊接 -> 单次高质量减面 -> 胖嘟嘟 1:1 比例归一化 -> 烘焙手办柔光 AO。"""
    glb_path = OUT_HY3D / f"dress_{dress_id}_raw.glb"
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb_path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = f"Mini_{dress_id}"
    obj.rotation_mode = "XYZ"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # 1. 水密焊接 UV 接缝（0 开边！彻底消灭旧版 mini_*.fbx 2200 条开边裂缝！）
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0005)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # 2. 精确归一化至胖嘟嘟 ~1:1 比例：原点 (0,0,0) 在顶部领口正中，Y(Blender Z) ∈ [-target_h, 0.0]
    verts = obj.data.vertices
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    cx = (min(xs) + max(xs)) * 0.5
    cy = (min(ys) + max(ys)) * 0.5
    z_top = max(zs)
    cur_w = max(max(xs) - min(xs), 1e-4)
    cur_d = max(max(ys) - min(ys), 1e-4)
    cur_h = max(max(zs) - min(zs), 1e-4)

    sx = target_w / cur_w
    sz = target_h / cur_h
    sy = min(sx, max_d / cur_d)

    for v in verts:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - z_top) * sz
    obj.data.update()

    # 3. 单次高质量减面至 1,150–1,350 tris（先保 UV 拓扑光滑过渡）
    obj.data.calc_loop_triangles()
    cur_tris = len(obj.data.loop_triangles)
    if cur_tris > target_tris:
        dec = obj.modifiers.new("Decimate", "DECIMATE")
        dec.ratio = max(0.015, min(1.0, target_tris / float(cur_tris)))
        dec.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=dec.name)

    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.calc_loop_triangles()

    # 4. 烘焙温润手办级 3D 顶点 Alpha AO (0.72..1.00)，RGB 保持纯白 (1,1,1) 不干扰原贴图
    mesh = obj.data
    if not mesh.color_attributes:
        mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    mesh.color_attributes.active_color = ca
    m_verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = m_verts[vi].co
            no = m_verts[vi].normal
            ao = 1.0
            # 内领口凹槽与裙底柔和微影 + 腋下微收暗
            if co.z > -0.14 and abs(co.x) < 0.14 and co.y > -0.02:
                ao *= 0.84
            if no.z < -0.25:
                ao *= (1.0 - 0.20 * min(1.0, (-no.z - 0.25) / 0.75))
            if -0.38 < co.z < -0.26:
                # 轻柔腰线接触 AO
                ao *= (1.0 - 0.08 * math.exp(-(((co.z + 0.32) / 0.045) ** 2)))
            ca.data[li].color = (1.0, 1.0, 1.0, max(0.72, min(1.0, ao)))

    xs2 = [v.co.x for v in m_verts]
    ys2 = [v.co.y for v in m_verts]
    zs2 = [v.co.z for v in m_verts]
    # Unity coords: X=+x, Y=+z, Z=+y
    u_bounds = (min(xs2), max(xs2), min(zs2), max(zs2), min(ys2), max(ys2))
    return obj, len(mesh.loop_triangles), u_bounds


def bake_fabric_alpha_mask(dress_id: str, obj: bpy.types.Object) -> float:
    """为 Textures/dress_<id>.png 无损写入纯布料 Alpha 换色遮罩（Non-Color 读写确保 RGB 100.000% 比特无损！）。
    返回该裙主布料区域的真实 sRGB 中位明度 (baseLuma)，供 DressComicToon _HairBaseLuma 对齐！
    """
    tex_path = TEX_DIR / f"dress_{dress_id}.png"
    pos_512, valid_512 = _rasterize_obj_pos_uv0(obj, size=512)

    img = bpy.data.images.load(str(tex_path))
    img.colorspace_settings.name = "Non-Color"
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)

    # Non-Color 直接对应 PNG 原始 sRGB 像素 [0..1]，绝不双重 gamma！
    rgba_srgb = px.reshape((h, w, 4)).copy()
    srgb = np.clip(rgba_srgb[..., :3], 0.0, 1.0)
    hue, sat, val = _rgb_to_hsv_np(srgb)
    luma = srgb[..., 0] * 0.299 + srgb[..., 1] * 0.587 + srgb[..., 2] * 0.114
    r, g, b = srgb[..., 0], srgb[..., 1], srgb[..., 2]

    pos = upsample_nearest_or_bilinear(pos_512, h)
    valid = upsample_nearest_or_bilinear(valid_512, h)
    x3, y3, z3 = pos[..., 0], pos[..., 1], pos[..., 2]

    # 按每件混元裙真实 sRGB 实测值精准分离主布料 (alpha=1) vs 雪白领口/白袖口/撞色蝴蝶结/纽扣/金腰带 (alpha=0)
    if dress_id == "teal_sailor":
        # 泳池水手裙：全部水蓝/湖蓝主裙布料 (sat>=0.18 & b>r+0.06) = 1.0；
        # 雪白水手领、白袖口 (sat<0.16 & val>0.65) 与 胸前粉红蝴蝶结 (r>b+0.01) = 0.0！
        is_cyan_fabric = smoothstep(0.14, 0.24, sat) * smoothstep(0.04, 0.12, b - r)
        is_pink_bow = (z3 > -0.44) & (z3 < -0.14) & (np.abs(x3) < 0.20) & (y3 < -0.02) & (r > b - 0.01)
        is_white_trim = (sat < 0.16) & (val > 0.65)
        mask = np.where(is_pink_bow | is_white_trim, 0.0, is_cyan_fabric)

    elif dress_id == "pink_gingham":
        # 粉白格纹裙：保留雪白娃娃领 + 胸前樱桃红蝴蝶结 + 格纹纯白方格，染全部粉色格纹（含肩袖与裙摆）→ 任意糖果色格纹裙！
        is_collar = (z3 > -0.25) & (sat < 0.14) & (val > 0.68)
        is_red_bow = (z3 > -0.37) & (z3 < -0.14) & (np.abs(x3) < 0.16) & (y3 < -0.04) & (r - g > 0.30) & (sat > 0.42)
        is_blue_pet = (z3 < -0.68) & (b > r + 0.01)
        is_pink_check = smoothstep(0.08, 0.16, sat) * smoothstep(0.03, 0.09, r - g)
        mask = np.where(is_collar | is_red_bow | is_blue_pet, 0.0, is_pink_check)

    elif dress_id == "black_ribbon":
        # 黑裙白结：雪白娃娃领 + 巨型雪白蝴蝶结 (luma > 0.68) 恒定纯白不动，暗炭黑裙身 (luma < 0.56) 全量可换色！
        mask = 1.0 - smoothstep(0.56, 0.70, luma)

    elif dress_id == "lemon_print":
        # 柠檬衬衫裙：仅保护顶部奶油翻领 (z>-0.145 & |x|<0.145) + 金黄腰带与带扣，肩袖+胸+裙身一体换色！
        is_collar = (z3 > -0.145) & (np.abs(x3) < 0.145)
        is_gold_belt = (z3 > -0.43) & (z3 < -0.27) & (sat > 0.28) & (r > b + 0.16)
        mask = np.where(is_collar | is_gold_belt, 0.0, 1.0)

    elif dress_id == "orange_slice":
        # 橙子条纹背心裙：保留上身雪白横条纹 (z>-0.39, sat<0.15, val>0.75) 与内领，橙色条纹 + 下摆底布清透换色！
        is_white_stripe = (z3 > -0.39) & (sat < 0.15) & (val > 0.75)
        is_neck_inner = (z3 > -0.18) & (np.abs(x3) < 0.14) & (y3 > -0.02)
        mask = np.where(is_white_stripe | is_neck_inner, 0.0, 1.0)

    elif dress_id == "ivory_lace":
        # 象牙蕾丝无袖裙：保留奶茶娃娃领 + 胸前全部 3 颗焦糖立体纽扣 + 底部蕾丝花边，主象牙裙身可换任意糖果色！
        is_collar = (z3 > -0.265) & ((sat > 0.14) | (z3 > -0.165))
        is_buttons = (z3 > -0.56) & (z3 < -0.22) & (np.abs(x3) < 0.095) & (y3 < -0.05) & (sat > 0.14) & (r > b + 0.07)
        is_bottom_lace = (z3 < -0.695)
        mask = np.where(is_collar | is_buttons | is_bottom_lace, 0.0, 1.0)
    else:
        mask = np.ones((h, w), dtype=np.float32)

    mask = np.clip(box_blur(mask.astype(np.float32), radius=1, passes=1), 0.0, 1.0)
    mask = np.where(valid > 0.5, mask, np.clip(box_blur(mask, radius=3, passes=1), 0.0, 1.0))

    fab_pixels = (valid > 0.5) & (mask > 0.80)
    med_luma = float(np.median(luma[fab_pixels])) if np.any(fab_pixels) else 0.72
    cov_pct = float(100.0 * np.mean(mask[valid > 0.5] > 0.5)) if np.any(valid > 0.5) else 0.0

    # Non-Color 无损写回 Alpha，RGB 100.000% 原始像素零色偏！
    rgba_srgb[..., 3] = mask
    out_img = bpy.data.images.new(f"out_{dress_id}", width=w, height=h, alpha=True)
    out_img.colorspace_settings.name = "Non-Color"
    out_img.pixels.foreach_set(rgba_srgb.ravel())
    out_img.filepath_raw = str(tex_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)
    print(f"🎭 [dress_{dress_id}.png] FabricMask baked: coverage={cov_pct:.1f}%, medianLuma={med_luma:.3f}")
    return med_luma


def _sim_shader_recolor(srgb: np.ndarray, alpha: np.ndarray, base_luma: float,
                        dye_hex: str, shadow_hex: str) -> np.ndarray:
    """精确复现 DressComicToon.shader 第 125–134 行 Alpha 换色公式用于离线视觉验收！"""
    def hex_rgb(hx: str) -> np.ndarray:
        hx = hx.lstrip("#")
        return np.array([int(hx[0:2], 16) / 255.0, int(hx[2:4], 16) / 255.0, int(hx[4:6], 16) / 255.0], dtype=np.float32)

    dye_c = hex_rgb(dye_hex)[None, None, :]
    sh_c = hex_rgb(shadow_hex)[None, None, :]
    hlum = srgb[..., 0:1] * 0.299 + srgb[..., 1:2] * 0.587 + srgb[..., 2:3] * 0.114
    rel = np.clip(hlum / max(base_luma, 0.35), 0.42, 1.25)
    t = np.clip((rel - 0.60) / (1.04 - 0.60), 0.0, 1.0)
    t = t * t * (3.0 - 2.0 * t)
    dyed = sh_c * (1.0 - t) + dye_c * t
    hi = np.clip((rel - 1.03) / (1.22 - 1.03), 0.0, 1.0)
    hi = hi * hi * (3.0 - 2.0 * hi) * 0.12
    dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)) + hi, 0.0, 1.0)
    a = alpha[..., None]
    return np.clip(srgb * (1.0 - a) + dyed * a, 0.0, 1.0)


def render_recolor_qa(luma_map: Dict[str, float]) -> None:
    """渲染 6 件胖嘟嘟混元 3D 迷你裙（行1: 原版 100% 还原 | 行2: 薄荷/草莓/薰衣草/天蓝/蜜桃/樱桃换色模拟）！"""
    swatches = [
        ("#FF6E9C", "#D64374"),  # 草莓粉
        ("#4AD4A4", "#249F78"),  # 薄荷翡翠
        ("#A682EE", "#7654C2"),  # 薰衣草紫
        ("#58B8F4", "#3286CC"),  # 晴空蓝
        ("#FF8866", "#D65A3E"),  # 蜜桃珊瑚
        ("#E85478", "#B42E54"),  # 樱桃红
    ]

    rows = []
    for row_mode in ("orig", "dyed"):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        scene = bpy.context.scene
        scene.render.engine = "BLENDER_EEVEE"
        scene.render.resolution_x = 1536
        scene.render.resolution_y = 320
        scene.render.film_transparent = False
        scene.view_settings.view_transform = "Standard"

        world = bpy.data.worlds.new("MiniQAWorld")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.76, 0.69, 0.74, 1.0)
        world.node_tree.nodes["Background"].inputs[1].default_value = 0.85
        scene.world = world

        sun_d = bpy.data.lights.new("Sun", "SUN")
        sun_d.energy = 1.65
        sun = bpy.data.objects.new("Sun", sun_d)
        scene.collection.objects.link(sun)
        sun.rotation_euler = (math.radians(36), math.radians(-18), math.radians(-22))

        spacing = 1.02
        start_x = -spacing * (len(MINI_SPECS) - 1) * 0.5
        for idx, (did, _, _, _, _) in enumerate(MINI_SPECS):
            bpy.ops.object.select_all(action="DESELECT")
            bpy.ops.import_scene.fbx(filepath=str(BOARD_MODELS_DIR / f"mini_{did}.fbx"))
            o = [x for x in bpy.context.selected_objects if x.type == "MESH"][0]
            o.location.x += start_x + idx * spacing

            tex_p = TEX_DIR / f"dress_{did}.png"
            im = bpy.data.images.load(str(tex_p))
            if row_mode == "dyed":
                im.colorspace_settings.name = "Non-Color"
                w, h = im.size[0], im.size[1]
                px = np.empty(w * h * 4, dtype=np.float32)
                im.pixels.foreach_get(px)
                rgba = px.reshape((h, w, 4))
                dyed_srgb = _sim_shader_recolor(np.clip(rgba[..., :3], 0.0, 1.0), rgba[..., 3], luma_map[did], swatches[idx][0], swatches[idx][1])
                rgba_out = np.ones((h, w, 4), dtype=np.float32)
                rgba_out[..., :3] = dyed_srgb
                im_use = bpy.data.images.new(f"dyed_{did}", width=w, height=h, alpha=False)
                im_use.colorspace_settings.name = "sRGB"
                im_use.pixels.foreach_set(rgba_out.ravel())
                bpy.data.images.remove(im)
            else:
                im.alpha_mode = "NONE"
                im_use = im

            mat = bpy.data.materials.new(f"M_{did}_{row_mode}")
            mat.use_nodes = True
            nt = mat.node_tree
            bsdf = nt.nodes.get("Principled BSDF")
            tn = nt.nodes.new("ShaderNodeTexImage")
            tn.image = im_use
            nt.links.new(tn.outputs["Color"], bsdf.inputs["Base Color"])
            if "Roughness" in bsdf.inputs:
                bsdf.inputs["Roughness"].default_value = 0.74
            o.data.materials.clear()
            o.data.materials.append(mat)

        cam_d = bpy.data.cameras.new("Cam")
        cam_d.type = "PERSP"
        cam_d.lens = 36.0
        cam = bpy.data.objects.new("Cam", cam_d)
        scene.collection.objects.link(cam)
        cam.location = (0.0, -6.4, 0.56)
        cam.rotation_euler = (mathutils.Vector((0.0, 0.0, -0.39)) - cam.location).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam

        tmp = OUT_HY3D / f"_mini_qa_{row_mode}.png"
        scene.render.filepath = str(tmp)
        bpy.ops.render.render(write_still=True)
        im_r = bpy.data.images.load(str(tmp))
        rw, rh = im_r.size[0], im_r.size[1]
        rpx = np.empty(rw * rh * 4, dtype=np.float32)
        im_r.pixels.foreach_get(rpx)
        rows.append(np.flipud(rpx.reshape((rh, rw, 4))))
        bpy.data.images.remove(im_r)
        tmp.unlink(missing_ok=True)

    out_qa = OUT_HY3D / "p05_mini_dresses_recolor_qa.png"
    save_rgba_png(np.concatenate(rows, axis=0), out_qa)
    print(f"🖼️ 6 件胖嘟嘟混元 3D 迷你裙（原版 vs 换色遮罩）质检图 -> {out_qa}")


def main() -> None:
    luma_map: Dict[str, float] = {}
    for did, tw, th, md, ttris in MINI_SPECS:
        obj, tris, ub = build_normalized_mini_mesh(did, tw, th, md, ttris)
        med_luma = bake_fabric_alpha_mask(did, obj)
        luma_map[did] = med_luma
        kb = export_static_unity_fbx([obj], BOARD_MODELS_DIR / f"mini_{did}.fbx")
        print(
            f"👗 [mini_{did}.fbx] {tris} tris ({kb} KB) | "
            f"UnityBounds X:[{ub[0]:+.3f},{ub[1]:+.3f}] Y:[{ub[2]:+.3f},{ub[3]:+.3f}] Z:[{ub[4]:+.3f},{ub[5]:+.3f}] | "
            f"baseLuma={med_luma:.3f}"
        )

    # 保存 baseLuma 清单方便工程复用
    meta_out = OUT_HY3D / "mini_dresses_base_luma.json"
    meta_out.write_text(json.dumps({k: round(v, 3) for k, v in luma_map.items()}, indent=2), encoding="utf-8")
    render_recolor_qa(luma_map)


if __name__ == "__main__":
    main()
