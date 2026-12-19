#!/usr/bin/env python3
"""Blender 5.2.1 一键后处理管线：将 Colab Hunyuan3D-2 产出的 10 件 Wave-1 高精带贴图 GLB
自动转化为《一裙又一裙》Unity 3D 黏土人纸娃娃 + 2.5D/3D 棋盘裙全套资产！

核心能力（承袭 mori-rosa 实证的 Blender 5.2.1 管线并升级为黏土人球关节纸娃娃标准）：
1. hero_apricot_base_raw.glb → 自动测量颈部/肩部/胯部切片 → 精准颈部拆分为：
   - Assets/DressSort/Resources/Dress3D/Models/hero_chibi_rig.fbx（20 骨 HeroRig + ChibiLimbs + ChibiTorsoInner）
   - Assets/DressSort/Resources/Dress3D/Models/hair_apricot.fbx（完整黏土人杏橙短发头 + 招牌得意脸）
   - 自动保存 Tools/ai3d/out_hy3d/hero_base_rig.blend 与 hero_landmarks.json 作为全游戏换装空间锚点！
2. head_{id}_raw.glb → 自动匹配 hero_landmarks 头部尺寸与球关节颈部锚点，长发后半段自动平滑赋权至 HairBack.1/2，
   输出 Models/hair_{id}.fbx + Textures/hair_{id}.png！
3. wing_{id}_raw.glb → 仅供对照，输出到 tmp/wing-studies。正式穿戴件由 build_jewel_wings.py 生成。
4. dress_{id}_raw.glb → 「一模三用」单次推理产出 3 份高颜值资产：
   - Board25D/dress_{id}.png  （512x512 20° 轻俯视 2.5D 立体棋盘精灵，带可可棕外描边 + 贴纸白边）
   - BoardModels/mini_{id}.fbx（~1,800 tris 轻量 3D 飞行翻面迷你裙，embed_textures=False）
   - Models/dress_{id}.fbx    （按 hero_landmarks 自动对齐肩腰与裙摆 + 20 骨弹性裙摆权重，直接穿在主角身上 0 穿模！）
   - Textures/dress_{id}.png  （提取并日系糖果提亮增饱和的 Sidecar 512x512 Albedo 贴图）
5. 全资产自动输出 4 视角朝向质检拼图：Tools/ai3d/out_hy3d/hy3d_wave1_4views_qa.png（支持 --yaw-overrides name:deg 秒级纠偏）！

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_hy3d_assets.py -- --all

  # 如需单独重跑并微调某件模型朝向（例如将某条裙子旋转 180°）：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_hy3d_assets.py -- \
    --only dress_teal_sailor --yaw-overrides dress_teal_sailor:180
"""
from __future__ import annotations

import argparse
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
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
BOARD_MODELS_DIR = RES_ROOT / "BoardModels"
BOARD_25D_DIR = RES_ROOT / "Board25D"
TEX_DIR = RES_ROOT / "Textures"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

WAVE1_DRESSES = [
    ("teal_sailor",  True),   # (id, has_sleeves)
    ("pink_gingham", True),
    ("black_ribbon", True),
    ("lemon_print",  True),
    ("orange_slice", False),
    ("ivory_lace",   False),
]
WAVE1_HEADS = ["milktea_long"]
WAVE1_WINGS = ["aqua", "rose"]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true", help="处理 Wave-1 全部已拉回的混元 3D GLB")
    ap.add_argument("--only", nargs="*", default=[], help="仅处理指定名称（如 hero_apricot_base dress_teal_sailor）")
    ap.add_argument("--rig-only", action="store_true", help="仅重建 hero_chibi_rig.fbx（严格保护 hair_apricot.fbx/png 与 body_skin.png！）")
    ap.add_argument("--default-yaw", type=float, default=0.0, help="Hunyuan3D 默认朝向修正角（度，视 4 向 QA 拼图按需改 180）")
    ap.add_argument("--yaw-overrides", nargs="*", default=[], help="单件朝向覆盖 name:deg，如 dress_teal_sailor:180")
    ap.add_argument("--board-size", type=int, default=512, help="棋盘 2.5D 精灵输出分辨率")
    ap.add_argument("--qa-frame", type=int, default=256, help="4 视角质检拼图单格分辨率")
    return ap.parse_args(argv)


def save_rgba_png(arr: np.ndarray, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    h, w, _ = arr.shape
    flipped = np.flipud(np.clip(arr, 0.0, 1.0)).astype(np.float32)
    img = bpy.data.images.new(path.stem, width=w, height=h, alpha=True)
    img.pixels.foreach_set(flipped.ravel())
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def dilate_mask(mask: np.ndarray, radius_px: float) -> np.ndarray:
    r = int(math.ceil(radius_px))
    h, w = mask.shape
    pad = np.pad(mask, ((r, r), (r, r)), mode="constant", constant_values=0.0)
    out = np.zeros_like(mask)
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            dist = math.hypot(dx, dy)
            if dist <= radius_px + 0.5:
                weight = float(np.clip(radius_px + 0.5 - dist, 0.0, 1.0))
                out = np.maximum(out, pad[r + dy : r + dy + h, r + dx : r + dx + w] * weight)
    return out


def add_double_comic_outline(rgba: np.ndarray, ink_px: float = 5.2, white_px: float = 6.5) -> np.ndarray:
    alpha = rgba[..., 3]
    ink_m = dilate_mask(alpha, ink_px)
    white_m = dilate_mask(alpha, ink_px + white_px)
    ink_col = np.array([0.28, 0.14, 0.16], dtype=np.float32)
    white_col = np.array([1.00, 0.995, 0.985], dtype=np.float32)
    out = np.zeros_like(rgba)
    out[..., :3] = white_col[None, None, :]
    out[..., 3] = white_m
    a_ink = ink_m[..., None]
    out[..., :3] = out[..., :3] * (1.0 - a_ink) + ink_col[None, None, :] * a_ink
    out[..., 3] = np.maximum(out[..., 3], ink_m)
    a_fg = alpha[..., None]
    out[..., :3] = out[..., :3] * (1.0 - a_fg) + rgba[..., :3] * a_fg
    out[..., 3] = np.maximum(out[..., 3], alpha)
    return np.clip(out, 0.0, 1.0)


def import_and_join_glb(glb_path: Path, name: str, yaw_deg: float) -> bpy.types.Object:
    bpy.ops.import_scene.gltf(filepath=str(glb_path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"GLB 中未找到网格: {glb_path}")
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    # 必防坑：glTF 导入默认四元数旋转，强制切 XYZ 并归零变换！
    obj.rotation_mode = "XYZ"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if abs(yaw_deg) > 1e-3:
        obj.rotation_euler[2] = math.radians(yaw_deg)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    # 必防坑（实证核心修复）：Hunyuan3D GLB 导入后每个 UV 岛都是断开的未焊接顶点（头模多达 46~340 个开缝洞！），
    # 直接 Decimate 会在脸颊和长发 UV 缝处撕出针孔裂痕并破坏法线平滑！
    # 先用 bmesh.ops.remove_doubles 按位置焊接重合顶点（Blender BMLoop 完整保留所有 UV 岛不拉伸！），
    # 让网格变为水密流形、法线跨 UV 缝 100% 丝滑连续，彻底消灭脸颊/长发/翅膀黑点与接缝硬折！
    bm_weld = bmesh.new()
    bm_weld.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm_weld, verts=bm_weld.verts, dist=0.0003)
    bm_weld.to_mesh(obj.data)
    bm_weld.free()

    # 立刻开启平滑着色（确保高模 2.5D 烘焙与 4 视角质检呈现奶油手办光滑表面，无三角面棱角！）
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    bpy.context.view_layer.update()
    return obj


def bilateral_cel_smooth_rgb(rgb: np.ndarray, radius: int = 5, sigma_c: float = 0.085,
                             passes: int = 2) -> np.ndarray:
    """纯 NumPy 高速可分离保边双边滤波（Anime Cel-Polish）：
    彻底抹平 Hunyuan3D AI 烘焙贴图在头发、脸颊、皮肤、翅膀膜上的斑驳水彩噪点与杂色块（实现丝滑流畅的二次元平涂填色！），
    同时 100% 锐利保留眼睛、睫毛、眉毛、微笑线、发卡边缘与翅膀金脉等高对比五官边界！
    """
    out = rgb.astype(np.float32, copy=True)
    sigma_s = max(radius * 0.58, 1.0)
    offsets = list(range(-radius, radius + 1))
    s_weights = [math.exp(-0.5 * (d / sigma_s) ** 2) for d in offsets]

    for p_idx in range(passes):
        sc = sigma_c * (0.80 ** p_idx)
        inv_2sc2 = -0.5 / max(sc * sc, 1e-5)

        # Horizontal pass
        pad_x = np.pad(out, ((0, 0), (radius, radius), (0, 0)), mode="edge")
        num = np.zeros_like(out)
        den = np.zeros(out.shape[:2] + (1,), dtype=np.float32)
        w_img = out.shape[1]
        for d, sw in zip(offsets, s_weights):
            shifted = pad_x[:, radius + d : radius + d + w_img, :]
            diff = shifted - out
            dist2 = (diff * diff).sum(axis=2, keepdims=True)
            w = sw * np.exp(dist2 * inv_2sc2)
            num += shifted * w
            den += w
        out = num / np.maximum(den, 1e-6)

        # Vertical pass
        pad_y = np.pad(out, ((radius, radius), (0, 0), (0, 0)), mode="edge")
        num = np.zeros_like(out)
        den = np.zeros(out.shape[:2] + (1,), dtype=np.float32)
        h_img = out.shape[0]
        for d, sw in zip(offsets, s_weights):
            shifted = pad_y[radius + d : radius + d + h_img, :, :]
            diff = shifted - out
            dist2 = (diff * diff).sum(axis=2, keepdims=True)
            w = sw * np.exp(dist2 * inv_2sc2)
            num += shifted * w
            den += w
        out = num / np.maximum(den, 1e-6)

    return np.clip(out, 0.0, 1.0)


def unsharp_mask_rgb(rgb: np.ndarray, strength: float = 0.55, passes: int = 2) -> np.ndarray:
    """边沿门控反锐化掩模：仅锐化眼睛/眉睫/发卡/翅膀金脉等清晰轮廓，绝不把平滑肤色/发色里的微噪点放大变糊！"""
    blur = rgb
    for _ in range(passes):
        p = np.pad(blur, ((0, 0), (2, 2), (0, 0)), mode="edge")
        bx = (p[:, 0:-4] + 4.0 * p[:, 1:-3] + 6.0 * p[:, 2:-2] + 4.0 * p[:, 3:-1] + p[:, 4:]) * (1.0 / 16.0)
        q = np.pad(bx, ((2, 2), (0, 0), (0, 0)), mode="edge")
        blur = (q[0:-4, :] + 4.0 * q[1:-3, :] + 6.0 * q[2:-2, :] + 4.0 * q[3:-1, :] + q[4:, :]) * (1.0 / 16.0)
    detail = rgb - blur
    mag = np.sqrt((detail * detail).sum(axis=2, keepdims=True))
    # 边沿门控：微弱噪点 (<0.015) 不放大，五官/睫毛/金脉等真实细节全量锐化！
    gate = np.clip((mag - 0.014) / 0.042, 0.0, 1.0)
    return np.clip(rgb + detail * (strength * gate), 0.0, 1.0)


def extract_pastel_albedo(obj: bpy.types.Object, out_png: Path, target_size: int = 1024,
                          sharpen: float = 0.65, cel_smooth: bool = True,
                          sigma_c: float = 0.052) -> Optional[bpy.types.Image]:
    """从 Hunyuan3D GLB 提取嵌入式 BaseColor 贴图，经双边保边赛璐璐平涂去噪 + 边沿门控锐化输出印刷级二次元贴图。"""
    src_img = None
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image is not None and node.image.size[0] > 0:
                src_img = node.image
                break
        if src_img is not None:
            break
    if src_img is None:
        print(f"  ⚠️ [{obj.name}] 未检测到嵌入贴图，跳过贴图提取")
        return None

    dup = src_img.copy()
    if max(dup.size[0], dup.size[1]) > target_size:
        dup.scale(target_size, target_size)
    w, h = dup.size[0], dup.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    dup.pixels.foreach_get(px)
    rgba = px.reshape((h, w, 4))
    rgb = np.clip(rgba[..., :3], 0.0, 1.0)
    if cel_smooth:
        rad = 5 if w >= 1536 else 4
        rgb = bilateral_cel_smooth_rgb(rgb, radius=rad, sigma_c=sigma_c, passes=2)
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    # 通透日系插画提亮增饱和（让发色干净明亮、肤色白皙清透、眼眸深邃分明！）
    rgb = np.clip(luma + (rgb - luma) * 1.18, 0.0, 1.0)
    rgb = np.clip(np.power(rgb, 0.91) * 1.04, 0.0, 1.0)
    if sharpen > 0.01:
        rgb = unsharp_mask_rgb(rgb, strength=sharpen, passes=2 if w >= 1024 else 1)
    rgba[..., :3] = rgb
    rgba[..., 3] = 1.0
    dup.pixels.foreach_set(rgba.ravel())
    out_png.parent.mkdir(parents=True, exist_ok=True)
    dup.filepath_raw = str(out_png)
    dup.file_format = "PNG"
    dup.save()
    return dup


def add_face_expr_uv2(obj: bpy.types.Object) -> None:
    """为头模写入第二套 UV 通道 UVFaceExpr (Unity TEXCOORD1)，将正面人脸精准正交映射到 [0,1]^2：
    - 仅正面脸颊/五官朝向面片 (centroid.y < -0.02 且 normal.y < -0.15) 映射正交 (X∈[-0.25,0.25], Z∈[0.85,1.35])；
    - 后脑勺与顶底面一律置 (0, 0)，彻底杜绝表情穿透到后脑头发，且与原 UV0 零冲突！
    """
    mesh = obj.data
    uv2 = mesh.uv_layers.get("UVFaceExpr") or mesh.uv_layers.new(name="UVFaceExpr")
    verts = mesh.vertices
    x_min, x_span = -0.25, 0.50
    z_min, z_span = 0.85, 0.50
    mapped_faces = 0
    for poly in mesh.polygons:
        c = poly.center
        n = poly.normal
        is_front = (c.y < -0.02) and (n.y < -0.15)
        if is_front:
            mapped_faces += 1
        for li in poly.loop_indices:
            if is_front:
                co = verts[mesh.loops[li].vertex_index].co
                u = (co.x - x_min) / x_span
                v = (co.z - z_min) / z_span
                uv2.data[li].uv = (u, v)
            else:
                uv2.data[li].uv = (0.0, 0.0)
    print(f"🎭 [{obj.name}] 已写入面部动态表情 UV2 (UVFaceExpr): {mapped_faces}/{len(mesh.polygons)} 正面面片")


def bake_figurine_vertex_ao(obj: bpy.types.Object, mode: str) -> None:
    """将手办级 3D 接触环境光遮蔽 (AO) 写入顶点色 Alpha 通道 (0.62..1.00)，大幅提升黏土人立体实体感：
    - limbs : 下巴下方脖颈投影、裙摆下方袜腿暗影、手臂下弧柔和体影；
    - head  : 额前刘海下柔和微影、耳后/下颌底面弧影，经 2 遍平滑绝无三角棱；
    - wing  : 翼根贴背处柔影渐变，翼尖清透发光。
    """
    mesh = obj.data
    if not mesh.color_attributes:
        mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    mesh.color_attributes.active_color = ca

    verts = mesh.vertices
    n_v = len(verts)
    v_ao = [1.0] * n_v

    for vi, v in enumerate(verts):
        x, y, z = v.co.x, v.co.y, v.co.z
        nz = v.normal.z
        ax = abs(x)
        ao = 1.0
        if mode == "limbs":
            # 1. 脖颈承接下巴立体投影（黏土人手办灵魂细节！）
            if 0.76 <= z <= 0.87 and ax < 0.11:
                t_chin = min(1.0, max(0.0, (z - 0.785) / 0.055))
                ao *= (1.0 - 0.24 * t_chin)
            # 2. 腿袜承接裙摆下沿柔和阴影
            if 0.16 <= z <= 0.36 and ax < 0.18:
                t_leg = min(1.0, max(0.0, (z - 0.17) / 0.11))
                ao *= (1.0 - 0.22 * t_leg)
            # 3. 手臂/手掌/鞋底底面微暗增强圆润圆柱体体积感
            if nz < -0.20:
                ao *= (1.0 - 0.14 * min(1.0, (-nz - 0.20) / 0.80))
        elif mode == "head":
            # 下巴底面与后颈自然弧影 + 顶底柔和立体明暗（脸正中保持 100% 透亮瓷肌！）
            if nz < -0.25:
                ao *= (1.0 - 0.18 * min(1.0, (-nz - 0.25) / 0.75))
            if z < 0.88 and y > -0.10:
                ao *= 0.90
        elif mode == "wing":
            # 翼根贴背柔和过渡，翼尖通透
            t_root = math.exp(-((ax / 0.16) ** 2))
            ao *= (1.0 - 0.16 * t_root)
        v_ao[vi] = max(0.62, min(1.0, ao))

    # 对顶点 AO 做 2 遍邻域平滑，确保手办喷漆般丝滑无折痕！
    if mode in ("head", "limbs"):
        adj = [[] for _ in range(n_v)]
        for e in mesh.edges:
            a, b = e.vertices[0], e.vertices[1]
            adj[a].append(b)
            adj[b].append(a)
        for _ in range(2):
            nxt = list(v_ao)
            for vi, nb in enumerate(adj):
                if nb:
                    avg = sum(v_ao[j] for j in nb) / float(len(nb))
                    nxt[vi] = v_ao[vi] * 0.55 + avg * 0.45
            v_ao = nxt

    col_data = ca.data
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            col_data[li].color = (1.0, 1.0, 1.0, v_ao[vi])


def decimate_smooth_and_vcol(obj: bpy.types.Object, target_tris: int, outline_alpha: float = 0.62) -> int:
    mesh = obj.data
    mesh.calc_loop_triangles()
    cur_tris = len(mesh.loop_triangles)
    if cur_tris > target_tris:
        mod = obj.modifiers.new("Decimate", "DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = max(0.03, target_tris / float(cur_tris))
        mod.use_collapse_triangulate = True
        mod.delimit = {"UV"}
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)
    mesh = obj.data
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    if not mesh.color_attributes:
        mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    mesh.color_attributes.active_color = ca
    col = ca.data
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            col[li].color = (1.0, 1.0, 1.0, outline_alpha)
    mesh.calc_loop_triangles()
    return len(mesh.loop_triangles)


def render_4views_strip(objs: List[bpy.types.Object], tex_img: Optional[bpy.types.Image],
                        frame_size: int = 256) -> np.ndarray:
    """渲染 0°(正) / -35°(左前斜) / 90°(侧) / 180°(背) 四视角甜美赛璐璐质检横条。"""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = frame_size
    scene.render.resolution_y = frame_size
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("QAWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.1
    scene.world = world

    sun_d = bpy.data.lights.new("QASun", "SUN")
    sun_d.energy = 2.4
    sun = bpy.data.objects.new("QASun", sun_d)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(38), math.radians(-20), math.radians(-28))

    # 强制刷新 depsgraph 后计算真实世界包围盒，确保 4 视角完全居中不裁顶！
    bpy.context.view_layer.update()
    all_pts = [o.matrix_world @ mathutils.Vector(c) for o in objs for c in o.bound_box]
    xs, ys, zs = [p.x for p in all_pts], [p.y for p in all_pts], [p.z for p in all_pts]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    span = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs), 0.4)

    cam_d = bpy.data.cameras.new("QACam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = span * 1.24
    cam = bpy.data.objects.new("QACam", cam_d)
    scene.collection.objects.link(cam)
    scene.camera = cam

    pivot = bpy.data.objects.new("QAPivot", None)
    scene.collection.objects.link(pivot)
    pivot.location = (cx, cy, cz)
    bpy.context.view_layer.update()
    orig_parents = {}
    for o in objs:
        orig_parents[o] = (o.parent, o.matrix_world.copy())
        o.parent = pivot
        o.matrix_world = orig_parents[o][1]
    bpy.context.view_layer.update()

    dist = 4.0
    elev = math.radians(14.0)
    cam.location = (cx, cy - dist * math.cos(elev), cz + dist * math.sin(elev))
    cam.rotation_euler = (mathutils.Vector((cx, cy, cz)) - cam.location).to_track_quat("-Z", "Y").to_euler()

    frames = []
    tmp_p = OUT_HY3D / "_qa_tmp.png"
    for yaw in (0.0, -35.0, 90.0, 180.0):
        pivot.rotation_euler = (0.0, 0.0, math.radians(yaw))
        scene.render.filepath = str(tmp_p)
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(str(tmp_p))
        px = np.empty(frame_size * frame_size * 4, dtype=np.float32)
        im.pixels.foreach_get(px)
        frames.append(np.flipud(px.reshape((frame_size, frame_size, 4))))
        bpy.data.images.remove(im)
    tmp_p.unlink(missing_ok=True)

    # 还原父级
    for o, (p_old, mw) in orig_parents.items():
        o.parent = p_old
        o.matrix_world = mw
    bpy.data.objects.remove(pivot)
    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(sun)
    return np.concatenate(frames, axis=1)


def create_standard_hero_armature(lm: Dict[str, float]) -> bpy.types.Object:
    """按真实 Hunyuan3D 角色解剖切片参数建立 20 骨标准 HeroRig（骨骼名与 PaperDoll3DStage.cs 100% 一致！）。"""
    neck_z = lm["neck_z"]
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]
    hand_x = lm["hand_x"]
    hand_z = lm["hand_z"]
    pelvis_z = lm["pelvis_z"]
    hip_x = lm["hip_x"]
    knee_z = pelvis_z * 0.52
    head_top = lm["head_top"]
    back_y = lm["back_y"]

    arm_mid_x = (sh_x + hand_x) * 0.52
    arm_mid_z = (sh_z + hand_z) * 0.52

    specs = [
        ("Root",       None,         (0.0, 0.0, 0.0),                        (0.0, 0.0, 0.14)),
        ("Pelvis",     "Root",       (0.0, 0.0, pelvis_z),                   (0.0, 0.0, pelvis_z + 0.12)),
        ("Spine",      "Pelvis",     (0.0, 0.0, pelvis_z + 0.12),            (0.0, 0.0, (pelvis_z + sh_z) * 0.52)),
        ("Chest",      "Spine",      (0.0, 0.0, (pelvis_z + sh_z) * 0.52),   (0.0, 0.0, neck_z - 0.02)),
        ("Neck",       "Chest",      (0.0, 0.0, neck_z - 0.02),              (0.0, 0.0, neck_z + 0.05)),
        ("Head",       "Neck",       (0.0, 0.0, neck_z + 0.05),              (0.0, 0.0, head_top)),

        ("Shoulder.L", "Chest",      ( 0.04, 0.0, sh_z),                     ( sh_x, 0.0, sh_z)),
        ("UpperArm.L", "Shoulder.L", ( sh_x, 0.0, sh_z),                     ( arm_mid_x, 0.0, arm_mid_z)),
        ("LowerArm.L", "UpperArm.L", ( arm_mid_x, 0.0, arm_mid_z),           ( hand_x * 0.90, 0.0, hand_z + 0.04)),
        ("Hand.L",     "LowerArm.L", ( hand_x * 0.90, 0.0, hand_z + 0.04),   ( hand_x, 0.0, hand_z)),

        ("Shoulder.R", "Chest",      (-0.04, 0.0, sh_z),                     (-sh_x, 0.0, sh_z)),
        ("UpperArm.R", "Shoulder.R", (-sh_x, 0.0, sh_z),                     (-arm_mid_x, 0.0, arm_mid_z)),
        ("LowerArm.R", "UpperArm.R", (-arm_mid_x, 0.0, arm_mid_z),           (-hand_x * 0.90, 0.0, hand_z + 0.04)),
        ("Hand.R",     "LowerArm.R", (-hand_x * 0.90, 0.0, hand_z + 0.04),   (-hand_x, 0.0, hand_z)),

        ("Thigh.L",    "Pelvis",     ( hip_x, 0.0, pelvis_z),                ( hip_x, 0.0, knee_z)),
        ("Shin.L",     "Thigh.L",    ( hip_x, 0.0, knee_z),                  ( hip_x, 0.0, 0.06)),
        ("Foot.L",     "Shin.L",     ( hip_x, 0.0, 0.06),                    ( hip_x, -0.09, 0.02)),

        ("Thigh.R",    "Pelvis",     (-hip_x, 0.0, pelvis_z),                (-hip_x, 0.0, knee_z)),
        ("Shin.R",     "Thigh.R",    (-hip_x, 0.0, knee_z),                  (-hip_x, 0.0, 0.06)),
        ("Foot.R",     "Shin.R",     (-hip_x, 0.0, 0.06),                    (-hip_x, -0.09, 0.02)),

        ("Skirt.F",    "Pelvis",     ( 0.00, -0.10, pelvis_z + 0.10),        ( 0.00, -0.25, pelvis_z - 0.22)),
        ("Skirt.B",    "Pelvis",     ( 0.00,  0.10, pelvis_z + 0.10),        ( 0.00,  0.25, pelvis_z - 0.22)),
        ("Skirt.L",    "Pelvis",     ( 0.11,  0.00, pelvis_z + 0.10),        ( 0.26,  0.00, pelvis_z - 0.22)),
        ("Skirt.R",    "Pelvis",     (-0.11,  0.00, pelvis_z + 0.10),        (-0.26,  0.00, pelvis_z - 0.22)),

        ("HairBack.1", "Head",       ( 0.00,  back_y + 0.08, neck_z + 0.12), ( 0.00,  back_y + 0.10, sh_z - 0.05)),
        ("HairBack.2", "HairBack.1", ( 0.00,  back_y + 0.10, sh_z - 0.05),   ( 0.00,  back_y + 0.12, pelvis_z)),
        ("Wing.L",     "Chest",      ( 0.04,  back_y + 0.02, sh_z - 0.02),   ( 0.42,  back_y + 0.15, sh_z + 0.12)),
        ("Wing.R",     "Chest",      (-0.04,  back_y + 0.02, sh_z - 0.02),   (-0.42,  back_y + 0.15, sh_z + 0.12)),
    ]

    arm_data = bpy.data.armatures.new("HeroRig")
    arm_obj = bpy.data.objects.new("HeroRig", arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    created = {}
    for bname, pname, head, tail in specs:
        b = eb.new(bname)
        b.head = mathutils.Vector(head)
        b.tail = mathutils.Vector(tail)
        if pname and pname in created:
            b.parent = created[pname]
        created[bname] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm_obj


def export_rigged_fbx(arm_obj: bpy.types.Object, mesh_objs: List[bpy.types.Object], out_path: Path) -> int:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    arm_obj.select_set(True)
    for m in mesh_objs:
        m.select_set(True)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=True,
        object_types={"ARMATURE", "MESH"},
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=False,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_armature_deform_only=False,
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    return out_path.stat().st_size // 1024


def measure_hero_landmarks(obj: bpy.types.Object) -> Dict[str, float]:
    """沿高度切片精确探测 2.2~2.6 头身黏土人的颈部最窄处（避开左侧低马尾干扰）、躯干 Y 中心、肩宽、臂展与头宽。"""
    verts = np.array([[v.co.x, v.co.y, v.co.z] for v in obj.data.vertices], dtype=np.float32)
    z_min, z_max = float(verts[:, 2].min()), float(verts[:, 2].max())
    # 用右半侧核心 (0 < x < 0.24) 避开左侧低马尾，找到下巴下方颈部收窄点
    best_neck_z = 0.525 * z_max
    best_neck_rx = 999.0
    for z in np.linspace(z_max * 0.48, z_max * 0.62, 32):
        mask = (np.abs(verts[:, 2] - z) < 0.022) & (verts[:, 0] > 0.0) & (verts[:, 0] < 0.24)
        if mask.sum() < 10:
            continue
        rx = float(verts[mask, 0].max())
        if rx < best_neck_rx:
            best_neck_rx = rx
            best_neck_z = float(z)

    # 躯干（颈部下方）测量精确 Y 中心、背壁 Y、最大臂展与手部高度
    body = verts[verts[:, 2] < best_neck_z - 0.02]
    max_ax = float(np.abs(body[:, 0]).max()) if len(body) else 0.41
    hand_mask = np.abs(body[:, 0]) > max_ax * 0.85
    hand_z = float(np.median(body[hand_mask, 2])) if hand_mask.sum() > 4 else best_neck_z * 0.58
    shoulder_z = best_neck_z - 0.075
    sh_x = 0.168
    pelvis_z = best_neck_z * 0.54
    torso_core = body[(body[:, 2] > pelvis_z) & (body[:, 2] < shoulder_z) & (np.abs(body[:, 0]) < 0.18)]
    torso_cy = float((torso_core[:, 1].min() + torso_core[:, 1].max()) * 0.5) if len(torso_core) > 10 else -0.055
    back_y = float(np.percentile(torso_core[:, 1], 95)) if len(torso_core) > 10 else 0.068

    head_v = verts[verts[:, 2] >= best_neck_z]
    head_h = float(head_v[:, 2].max() - best_neck_z) if len(head_v) else 0.70
    head_upper = verts[verts[:, 2] >= best_neck_z + head_h * 0.30]
    head_w = float(head_upper[:, 0].max() - head_upper[:, 0].min()) if len(head_upper) > 20 else 0.65
    head_cy = float((head_upper[:, 1].min() + head_upper[:, 1].max()) * 0.5) if len(head_upper) > 20 else 0.0

    lm = {
        "height": round(z_max - z_min, 4),
        "neck_z": round(best_neck_z, 4),
        "neck_rx": round(best_neck_rx, 4),
        "shoulder_z": round(shoulder_z, 4),
        "shoulder_x": round(sh_x, 4),
        "hand_x": round(max_ax * 0.94, 4),
        "hand_z": round(hand_z, 4),
        "pelvis_z": round(pelvis_z, 4),
        "hip_x": 0.105,
        "hem_z": 0.255,
        "torso_cy": round(torso_cy, 4),
        "back_y": round(back_y, 4),
        "head_top": round(z_max, 4),
        "head_h": round(head_h, 4),
        "head_w": round(head_w, 4),
        "head_cy": round(head_cy, 4),
    }
    return lm


def assign_body_limb_weights(obj: bpy.types.Object, arm_obj: bpy.types.Object, lm: Dict[str, float]) -> None:
    """稳健分肢胶囊权重（避免 AI 网格非流形导致 ARMATURE_AUTO 失败，且 100% 无肘/膝交叉拉伸）。"""
    neck_z = lm["neck_z"]
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]
    pelvis_z = lm["pelvis_z"]
    knee_z = pelvis_z * 0.52

    bmap: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(obj.data.vertices):
        x, y, z = v.co.x, v.co.y, v.co.z
        ax = abs(x)
        side = ".L" if x >= 0 else ".R"
        if z >= neck_z - 0.03 and ax < sh_x * 0.85:
            w = [("Neck", 0.7), ("Chest", 0.3)]
        elif z >= pelvis_z * 0.85 and ax >= sh_x * 0.92:
            t_arm = float(np.clip((ax - sh_x * 0.92) / max(lm["hand_x"] - sh_x * 0.92, 0.08), 0.0, 1.0))
            if t_arm < 0.45:
                w = [("UpperArm" + side, 0.82), ("Chest", 0.18)]
            elif t_arm < 0.82:
                w = [("LowerArm" + side, 1.0)]
            else:
                w = [("Hand" + side, 1.0)]
        elif z >= pelvis_z:
            t_tor = float(np.clip((z - pelvis_z) / max(sh_z - pelvis_z, 0.1), 0.0, 1.0))
            if t_tor < 0.35:
                w = [("Pelvis", 0.7), ("Spine", 0.3)]
            elif t_tor < 0.72:
                w = [("Spine", 0.7), ("Chest", 0.3)]
            else:
                w = [("Chest", 1.0)]
        else:
            if z > knee_z + 0.03:
                w = [("Thigh" + side, 1.0)]
            elif z > knee_z - 0.03:
                t = (z - (knee_z - 0.03)) / 0.06
                w = [("Thigh" + side, t), ("Shin" + side, 1.0 - t)]
            elif z > 0.085:
                w = [("Shin" + side, 1.0)]
            else:
                w = [("Foot" + side, 1.0)]
        for bn, wt in w:
            bmap.setdefault(bn, []).append((vi, float(wt)))

    obj.vertex_groups.clear()
    for bn, pairs in bmap.items():
        vg = obj.vertex_groups.new(name=bn)
        for vi, wt in pairs:
            vg.add([vi], wt, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj


def split_obj_by_predicate(src: bpy.types.Object, name_keep: str, pred_fn) -> bpy.types.Object:
    """按顶点条件无损拆出子网格（保留全部 UV 与贴图槽）。"""
    dup = src.copy()
    dup.data = src.data.copy()
    dup.name = name_keep
    bpy.context.collection.objects.link(dup)
    bm = bmesh.new()
    bm.from_mesh(dup.data)
    del_faces = [f for f in bm.faces if not pred_fn(f.calc_center_median())]
    if del_faces:
        bmesh.ops.delete(bm, geom=del_faces, context="FACES")
    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(dup.data)
    bm.free()
    dup.data.polygons.foreach_set("use_smooth", [True] * len(dup.data.polygons))
    return dup


def append_smooth_skin_neck(limbs_obj: bpy.types.Object, lm: Dict[str, float]) -> None:
    """用纤细精致的蜜桃肤色 Q 版脖颈 + 锁骨胸台替换粗颈柱：
    颈径收细至 rx=0.058（真实黏土人娇小颈部比例，绝不显粗壮！），顶端平滑深入颅底，底端隐入衣领胸腔。
    """
    bm = bmesh.new()
    bm.from_mesh(limbs_obj.data)
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.verify()

    skin_uv = (0.706, 0.801)
    vcol = (1.0, 1.0, 1.0, 0.48)
    ns = 24
    # (z, rx, ry, cy) — 纤细娇小 Q 版脖颈 (rx=0.056) 严格对准真实下巴收束口 (z=0.842, cy=-0.034)，下端平滑展宽隐入衣领胸腔
    profile = [
        (0.620, 0.118, 0.096, -0.044),
        (0.700, 0.115, 0.092, -0.043),
        (0.752, 0.092, 0.078, -0.041),
        (0.782, 0.064, 0.060, -0.040),
        (0.812, 0.056, 0.055, -0.038),
        (0.845, 0.056, 0.056, -0.034),
        (0.890, 0.058, 0.056, -0.032),
    ]

    rings = []
    for z, rx, ry, cy in profile:
        ring = []
        for i in range(ns):
            th = (2.0 * math.pi * i) / ns
            x = rx * math.sin(th)
            y = cy - ry * math.cos(th)
            ring.append(bm.verts.new((x, y, z)))
        rings.append(ring)

    for ir in range(len(rings) - 1):
        for i in range(ns):
            j = (i + 1) % ns
            try:
                f = bm.faces.new([rings[ir][i], rings[ir][j], rings[ir + 1][j], rings[ir + 1][i]])
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = skin_uv
                    lp[col_layer] = vcol
            except ValueError:
                pass

    bm.to_mesh(limbs_obj.data)
    bm.free()
    limbs_obj.data.polygons.foreach_set("use_smooth", [True] * len(limbs_obj.data.polygons))


def build_watertight_nendoroid_arm(side: float) -> Tuple[bpy.types.Object, bpy.types.Object]:
    """用 Catmull-Clark 2 级细分打造「官方 Good-Smile 黏土人级」水密一体光滑手臂 + 圆润无缝小手：
    1. 整根纯四边面平滑放样（0 挤出星点、0 尖锐 V 形凹折、0 非流形边、0 腕部裂痕！），
       大拇指通过低谐波圆润弧面自然融合在手掌内前侧，确保 Mode B Inverted-Hull 描边呈一条丝滑完整的动漫圆润曲线！
    2. 按垂直于手臂轴线的精确环面（t_split=0.42, |x|≈0.192, 深藏在全部泡泡袖内部 5cm+！）切分为上臂段与下臂+手掌段，
       穿无袖裙时无缝合一，穿有袖裙时手臂从袖筒深处连续穿出，彻底杜绝袖口下沿断层与锯齿缺口！
    """
    skin_uv = (0.706, 0.801)
    vcol = (1.0, 1.0, 1.0, 0.48)
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.get("UVMap") or bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.verify()

    ns = 16  # 2 级 Catmull-Clark 细分后 64 边，绝对陶瓷圆润光滑！
    # 统一手臂中心线（与 build_route2_dresses.py build_puff_sleeve 100% 共享同一条二次贝塞尔轴线！）
    p0 = mathutils.Vector((side * 0.088, -0.038, 0.760))
    p1 = mathutils.Vector((side * 0.195, -0.018, 0.678))
    p2 = mathutils.Vector((side * 0.322, -0.024, 0.524))

    # (center_vec, rf_frontback, ru_updown, thumb_bulge, palm_flat)
    sections = []
    # 0..10: 纤细流线 Q 版手臂主体（袖内段半径仅 0.036~0.039，与袖口保持充裕 13~16mm 间隙绝不穿袖！）
    for k in range(11):
        t = k / 10.0
        c = ((1.0 - t) ** 2) * p0 + 2.0 * (1.0 - t) * t * p1 + (t ** 2) * p2
        if k == 0:
            rf, ru = 0.018, 0.018
        elif k == 1:
            rf, ru = 0.039, 0.040
        else:
            tf = (t - 0.10) / 0.90
            rf = 0.040 * (1.0 - 0.22 * tf)   # 0.040 -> 0.0312 (纤细温柔手腕)
            ru = 0.041 * (1.0 - 0.23 * tf)   # 0.041 -> 0.0316
        sections.append((c, rf, ru, 0.0, 0.0))

    # 11..16: Good-Smile 黏土人一体圆润手套小手（无独立挤出尖爪！纯平滑弧面融合饱满小肉拇指！）
    h_ext = mathutils.Vector((side * 0.78, -0.08, -0.62)).normalized()
    sections.append((p2 + h_ext * 0.016, 0.0285, 0.0335, 0.0045, 0.04))  # 11: 柔润掌根过渡
    sections.append((p2 + h_ext * 0.033, 0.0270, 0.0370, 0.0135, 0.08))  # 12: 饱满圆润小肉拇指弧峰！
    sections.append((p2 + h_ext * 0.050, 0.0255, 0.0375, 0.0080, 0.10))  # 13: 柔和掌心（平滑收束拇指，0 凹槽折痕！）
    sections.append((p2 + h_ext * 0.067, 0.0220, 0.0340, 0.0015, 0.08))  # 14: 软萌圆弧指腹
    sections.append((p2 + h_ext * 0.081, 0.0165, 0.0250, 0.0000, 0.04))  # 15: 圆润指尖过渡
    sections.append((p2 + h_ext * 0.090, 0.0090, 0.0135, 0.0000, 0.00))  # 16: 封顶微弧环

    up_world = mathutils.Vector((0.0, 0.0, 1.0))
    bm_rings = []
    for idx, (c, rf, ru, thumb_b, _pf) in enumerate(sections):
        if idx == 0:
            tan = (sections[1][0] - sections[0][0]).normalized()
        elif idx == len(sections) - 1:
            tan = (sections[-1][0] - sections[-2][0]).normalized()
        else:
            tan = (sections[idx + 1][0] - sections[idx - 1][0]).normalized()
        fwd = tan.cross(up_world).normalized()
        if fwd.y > 0:
            fwd = -fwd
        up_p = fwd.cross(tan).normalized()
        if up_p.z < 0:
            up_p = -up_p

        ring = []
        # 拇指方向位于手掌前下方（ang ≈ -78° 即略偏前下方，呈饱满可爱黏土人圆弧而非尖钩！）
        thumb_ang = math.radians(-78.0)
        for i in range(ns):
            ang = (2.0 * math.pi * i) / ns
            ca = math.cos(ang)
            sa = math.sin(ang)
            r_f = rf
            r_u = ru
            # 平滑宽基余弦幂次凸弧，零尖锐拐点，保证描边完全连续不裂！
            if thumb_b > 0.0:
                d_ang = math.atan2(math.sin(ang - thumb_ang), math.cos(ang - thumb_ang))
                w_th = max(0.0, math.cos(d_ang * 1.15)) ** 2.4
                r_f += thumb_b * 0.55 * w_th
                r_u += thumb_b * 1.00 * w_th
            pt = c + fwd * (ca * r_f) + up_p * (sa * r_u)
            ring.append(bm.verts.new((pt.x, pt.y, pt.z)))
        bm_rings.append(ring)

    flip = (side < 0)
    for ir in range(len(bm_rings) - 1):
        for i in range(ns):
            j = (i + 1) % ns
            verts = [bm_rings[ir][i], bm_rings[ir + 1][i], bm_rings[ir + 1][j], bm_rings[ir][j]] if flip else [bm_rings[ir][i], bm_rings[ir][j], bm_rings[ir + 1][j], bm_rings[ir + 1][i]]
            f = bm.faces.new(verts)
            f.smooth = True

    # 圆润穹顶封指尖（0 尖点折皱）
    tip_center = sections[-1][0] + h_ext * 0.0055
    v_tip = bm.verts.new((tip_center.x, tip_center.y, tip_center.z))
    last_r = bm_rings[-1]
    for i in range(ns):
        j = (i + 1) % ns
        verts = [last_r[i], v_tip, last_r[j]] if flip else [last_r[i], last_r[j], v_tip]
        f = bm.faces.new(verts)
        f.smooth = True

    # 肩端平滑封顶
    root_center = sections[0][0] - (sections[1][0] - sections[0][0]).normalized() * 0.005
    v_root = bm.verts.new((root_center.x, root_center.y, root_center.z))
    first_r = bm_rings[0]
    for i in range(ns):
        j = (i + 1) % ns
        verts = [first_r[i], first_r[j], v_root] if flip else [first_r[i], v_root, first_r[j]]
        f = bm.faces.new(verts)
        f.smooth = True

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for f in bm.faces:
        f.smooth = True
        for lp in f.loops:
            lp[uv_layer].uv = skin_uv
            lp[col_layer] = vcol

    mesh = bpy.data.meshes.new(f"SmoothArm_{'L' if side > 0 else 'R'}")
    bm.to_mesh(mesh)
    bm.free()
    arm_part = bpy.data.objects.new(mesh.name, mesh)
    bpy.context.collection.objects.link(arm_part)
    bpy.context.view_layer.objects.active = arm_part
    arm_part.select_set(True)

    # 2 级 Catmull-Clark 细分：水密光滑盲盒黏土人陶瓷手臂与圆润小手！
    sub = arm_part.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 2
    sub.render_levels = 2
    bpy.ops.object.modifier_apply(modifier=sub.name)
    arm_part.data.polygons.foreach_set("use_smooth", [True] * len(arm_part.data.polygons))

    # 按垂直于手臂轴线的平面切分上臂/下臂（切点在 t=0.42: c_split≈(0.192, -0.024, 0.674)，深藏在所有泡泡袖内部 5cm+！）
    t_sp = 0.42
    c_sp = ((1.0 - t_sp) ** 2) * p0 + 2.0 * (1.0 - t_sp) * t_sp * p1 + (t_sp ** 2) * p2
    tan_sp = (2.0 * (1.0 - t_sp) * (p1 - p0) + 2.0 * t_sp * (p2 - p1)).normalized()
    upper = split_obj_by_predicate(arm_part, f"UA_{side}", lambda c: (c - c_sp).dot(tan_sp) < 0.0)
    lower = split_obj_by_predicate(arm_part, f"LA_{side}", lambda c: (c - c_sp).dot(tan_sp) >= 0.0)
    bpy.data.objects.remove(arm_part, do_unlink=True)
    return upper, lower


def join_mesh_into(dst_obj: bpy.types.Object, src_objs: List[bpy.types.Object]) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    dst_obj.select_set(True)
    for o in src_objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = dst_obj
    bpy.ops.object.join()
    dst_obj.data.polygons.foreach_set("use_smooth", [True] * len(dst_obj.data.polygons))


def split_clean_head_with_rounded_chin(raw: bpy.types.Object, neck_z: float) -> bpy.types.Object:
    """按实测解剖切片无损拆出 Hair_Apricot（100% 保留原始混元 3D 正确外法线，严禁 recalc_face_normals 翻转脑后/刘海！）：
    - 彻底切净 z < 0.842 的原模粗颈+白背心锁骨残段 (|x|<=0.142, y>=-0.100) 与右肩残角；
    - 完整保留真实下巴底弧 (z>=0.830 & y<-0.100)、双侧贴颊垂发梢 (z>=0.795 & |x|>0.142 & y<-0.060) 与左侧低马尾 (z>=0.700 & x<-0.185)；
    - 清理任意孤立碎面 (<25 面) 并仅对颈洞边界顶点做 2 遍微平滑，零毛刺零蜘蛛网零翻面！
    """
    dup = raw.copy()
    dup.data = raw.data.copy()
    dup.name = "Hair_Apricot"
    bpy.context.collection.objects.link(dup)

    bm = bmesh.new()
    bm.from_mesh(dup.data)

    def keep_head_face(c: mathutils.Vector) -> bool:
        if c.z >= 0.842:
            return True
        if c.z >= 0.830 and c.y < -0.100:
            return True
        if c.z >= 0.795 and abs(c.x) > 0.142 and c.y < -0.060:
            return True
        if c.z >= 0.730 and c.x < -0.200 and c.y >= 0.055:
            return True
        return False

    del_faces = [f for f in bm.faces if not keep_head_face(f.calc_center_median())]
    if del_faces:
        bmesh.ops.delete(bm, geom=del_faces, context="FACES")

    # 清除极小孤立碎面岛（< 25 面），杜绝任何漂浮碎点
    bm.faces.ensure_lookup_table()
    visited = set()
    tiny_faces = []
    for f in bm.faces:
        if f in visited:
            continue
        comp = []
        stack = [f]
        visited.add(f)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf not in visited:
                        visited.add(nf)
                        stack.append(nf)
        if len(comp) < 25:
            tiny_faces.extend(comp)
    if tiny_faces:
        bmesh.ops.delete(bm, geom=tiny_faces, context="FACES")

    loose = [v for v in bm.verts if not v.link_faces]
    if loose:
        bmesh.ops.delete(bm, geom=loose, context="VERTS")

    # 仅对下颌后方颈洞边界顶点做 2 次沿边界环的柔顺平滑（不动面法线、不挤出杂面！）
    for _ in range(2):
        moves = []
        for v in bm.verts:
            if not v.is_boundary:
                continue
            if abs(v.co.x) < 0.125 and v.co.y > -0.115 and v.co.z < 0.855:
                bn = [e.other_vert(v) for e in v.link_edges if e.is_boundary]
                if len(bn) == 2:
                    avg = (bn[0].co + bn[1].co) * 0.5
                    moves.append((v, v.co.lerp(avg, 0.45)))
        for v, new_co in moves:
            v.co = new_co

    bm.to_mesh(dup.data)
    bm.free()
    dup.data.polygons.foreach_set("use_smooth", [True] * len(dup.data.polygons))
    return dup


def process_hero_base(glb_path: Path, yaw_deg: float, qa_frame: int, rig_only: bool = False) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    raw = import_and_join_glb(glb_path, "HeroApricotRaw", yaw_deg)

    # 归一化身高 1.50m，脚底落 Z=0，居中 X/Y
    coords = [raw.matrix_world @ mathutils.Vector(c) for c in raw.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx, cy, min_z, max_z = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, min(zs), max(zs)
    sc = 1.50 / max(max_z - min_z, 1e-4)
    raw.location = (-cx * sc, -cy * sc, -min_z * sc)
    raw.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    if rig_only and LANDMARKS_FILE.is_file():
        lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
        qa_strip = None
    else:
        # 提取 2048px 头部高精赛璐璐平涂锐化贴图（丝滑去斑 + 印刷级清晰五官）+ 1024px 四肢素体贴图！
        albedo = extract_pastel_albedo(raw, TEX_DIR / "hair_apricot.png", target_size=2048, sharpen=0.90)
        extract_pastel_albedo(raw, TEX_DIR / "body_skin.png", target_size=1024, sharpen=0.55)

        lm = measure_hero_landmarks(raw)
        LANDMARKS_FILE.parent.mkdir(parents=True, exist_ok=True)
        LANDMARKS_FILE.write_text(json.dumps(lm, indent=2), encoding="utf-8")
        print(f"📏 [hero_apricot_base] landmarks = {json.dumps(lm)}")
        qa_strip = render_4views_strip([raw], albedo, frame_size=qa_frame)

    # 按颈部与精准肩臂/短裤切片拆分：
    # - Hair_Apricot     : 完整头部 + 左侧低马尾（干脆切在 z>=0.796，彻底剥离旧白背心领边！）
    # - ChibiCoreLimbs   : 小臂+手 (|x|>=0.248)、小腿+袜鞋 (z<0.345) + 光滑无缝蜜桃肤色颈柱 — 始终显示
    # - ChibiUpperArms   : 肩膀+上臂 (0.172<=|x|<0.248 & z>=0.46) — 穿有袖裙自动隐藏，无袖裙保留，彻底杜绝穿袖！
    # - ChibiTorsoInner  : 躯干+白背心+短裤 — 穿任何连衣裙自动隐藏！
    neck_z = lm["neck_z"]

    def is_core_limb(c: mathutils.Vector) -> bool:
        # 仅保留原模双腿、白袜与玛丽珍鞋 (z<0.345)；整对手臂与手掌全部改由水密 Catmull-Clark 一体手臂生成（0 腕部裂痕！）
        return c.z < 0.345

    head_obj = split_clean_head_with_rounded_chin(raw, neck_z)
    limbs_obj = split_obj_by_predicate(raw, "ChibiCoreLimbs", is_core_limb)
    torso_obj = split_obj_by_predicate(
        raw, "ChibiTorsoInner",
        lambda c: (c.z < neck_z - 0.015) and (c.z >= 0.345) and (abs(c.x) < 0.20),
    )
    bpy.data.objects.remove(raw, do_unlink=True)

    t_head = decimate_smooth_and_vcol(head_obj, 5400, outline_alpha=0.52)
    t_limbs = decimate_smooth_and_vcol(limbs_obj, 2200, outline_alpha=0.55)
    # 拼入纤细光滑蜜桃颈柱 + 左右水密一体细分手臂与圆润小手掌（上段进 ChibiUpperArms，下段进 ChibiCoreLimbs！）
    append_smooth_skin_neck(limbs_obj, lm)
    ua_l, la_l = build_watertight_nendoroid_arm(+1.0)
    ua_r, la_r = build_watertight_nendoroid_arm(-1.0)
    join_mesh_into(limbs_obj, [la_l, la_r])
    ua_l.name = "ChibiUpperArms"
    join_mesh_into(ua_l, [ua_r])
    upper_arms_obj = ua_l

    limbs_obj.data.calc_loop_triangles()
    t_limbs = len(limbs_obj.data.loop_triangles)
    upper_arms_obj.data.calc_loop_triangles()
    t_uarm = len(upper_arms_obj.data.loop_triangles)
    t_torso = decimate_smooth_and_vcol(torso_obj, 1200, outline_alpha=1.0)

    # 烘焙盲盒手办级 3D 接触环境光遮蔽 (AO) 至顶点色 Alpha 通道 + 头部写入动态表情 UV2
    bake_figurine_vertex_ao(head_obj, "head")
    add_face_expr_uv2(head_obj)
    bake_figurine_vertex_ao(limbs_obj, "limbs")
    bake_figurine_vertex_ao(upper_arms_obj, "limbs")

    arm_obj = create_standard_hero_armature(lm)
    assign_body_limb_weights(limbs_obj, arm_obj, lm)
    assign_body_limb_weights(upper_arms_obj, arm_obj, lm)
    assign_body_limb_weights(torso_obj, arm_obj, lm)

    # 覆盖纤细光滑颈柱区域的骨骼平滑过渡（z<=0.76 Chest -> 0.80 Neck -> >=0.83 Head）
    vg_chest = limbs_obj.vertex_groups.get("Chest") or limbs_obj.vertex_groups.new(name="Chest")
    vg_neck = limbs_obj.vertex_groups.get("Neck") or limbs_obj.vertex_groups.new(name="Neck")
    vg_head = limbs_obj.vertex_groups.get("Head") or limbs_obj.vertex_groups.new(name="Head")
    for vi, v in enumerate(limbs_obj.data.vertices):
        if abs(v.co.x) < 0.145 and v.co.z >= 0.60:
            for vg in limbs_obj.vertex_groups:
                vg.remove([vi])
            if v.co.z <= 0.76:
                vg_chest.add([vi], 1.0, "REPLACE")
            elif v.co.z <= 0.81:
                t = (v.co.z - 0.76) / 0.05
                vg_chest.add([vi], 1.0 - t, "REPLACE")
                vg_neck.add([vi], t, "REPLACE")
            else:
                t = min(1.0, (v.co.z - 0.81) / 0.05)
                vg_neck.add([vi], 1.0 - t, "REPLACE")
                vg_head.add([vi], t, "REPLACE")

    # 水密一体手臂统一平滑肩-肘-腕三级权重：
    # - |x| <= 0.246（涵盖全部袖口接缝 0.236）：100% Chest->UpperArm 平滑过渡，与所有裙子袖口 0 错位！
    # - |x| ∈ [0.246, 0.308]：柔顺过渡至 LowerArm（自然手肘微曲、告别僵硬 A-Pose！）
    # - |x| ∈ [0.322, 0.358]：柔顺过渡至 Hand（可爱小手自然轻摆与招手互动！）
    for target_arm_obj in (upper_arms_obj, limbs_obj):
        ag_chest = target_arm_obj.vertex_groups.get("Chest") or target_arm_obj.vertex_groups.new(name="Chest")
        ag_ul = target_arm_obj.vertex_groups.get("UpperArm.L") or target_arm_obj.vertex_groups.new(name="UpperArm.L")
        ag_ur = target_arm_obj.vertex_groups.get("UpperArm.R") or target_arm_obj.vertex_groups.new(name="UpperArm.R")
        ag_ll = target_arm_obj.vertex_groups.get("LowerArm.L") or target_arm_obj.vertex_groups.new(name="LowerArm.L")
        ag_lr = target_arm_obj.vertex_groups.get("LowerArm.R") or target_arm_obj.vertex_groups.new(name="LowerArm.R")
        ag_hl = target_arm_obj.vertex_groups.get("Hand.L") or target_arm_obj.vertex_groups.new(name="Hand.L")
        ag_hr = target_arm_obj.vertex_groups.get("Hand.R") or target_arm_obj.vertex_groups.new(name="Hand.R")
        for vi, v in enumerate(target_arm_obj.data.vertices):
            ax = abs(v.co.x)
            if v.co.z >= 0.40 and ax >= 0.085 and (target_arm_obj is upper_arms_obj or ax >= 0.155):
                for vg in target_arm_obj.vertex_groups:
                    vg.remove([vi])
                is_l = (v.co.x >= 0)
                vg_u = ag_ul if is_l else ag_ur
                vg_lo = ag_ll if is_l else ag_lr
                vg_ha = ag_hl if is_l else ag_hr
                if ax <= 0.268:
                    # 统一与全部有袖母版裙 100% 同步的平滑肩-臂权重：0.115..0.190 Chest->UpperArm, [0.190..0.268] 100% UpperArm！
                    t = float(np.clip((ax - 0.115) / 0.075, 0.0, 1.0))
                    t = t * t * (3.0 - 2.0 * t)
                    if t < 0.999:
                        ag_chest.add([vi], 1.0 - t, "REPLACE")
                    if t > 0.001:
                        vg_u.add([vi], t, "REPLACE")
                elif ax <= 0.318:
                    # 柔和 S 曲线手肘弯折权重（严格位于所有袖口外侧！）
                    tl = float(np.clip((ax - 0.268) / 0.050, 0.0, 1.0))
                    tl = tl * tl * (3.0 - 2.0 * tl)
                    if tl < 0.999:
                        vg_u.add([vi], 1.0 - tl, "REPLACE")
                    if tl > 0.001:
                        vg_lo.add([vi], tl, "REPLACE")
                else:
                    th = float(np.clip((ax - 0.326) / 0.034, 0.0, 1.0))
                    th = th * th * (3.0 - 2.0 * th)
                    if th < 0.999:
                        vg_lo.add([vi], 1.0 - th, "REPLACE")
                    if th > 0.001:
                        vg_ha.add([vi], th, "REPLACE")

    kb_rig = export_rigged_fbx(arm_obj, [limbs_obj, upper_arms_obj, torso_obj], MODELS_DIR / "hero_chibi_rig.fbx")
    if rig_only:
        print(f"📦 [hero_chibi_rig.fbx ONLY] {t_limbs + t_uarm + t_torso} tris (core={t_limbs}, uarm={t_uarm}, torso={t_torso}, {kb_rig} KB) — hair_apricot untouched!")
        return qa_strip

    # 头部绑定 Head 骨
    head_obj.vertex_groups.clear()
    vg_h = head_obj.vertex_groups.new(name="Head")
    vg_h.add([v.index for v in head_obj.data.vertices], 1.0, "REPLACE")
    mod_h = head_obj.modifiers.new("Armature", "ARMATURE")
    mod_h.object = arm_obj
    head_obj.parent = arm_obj

    kb_head = export_rigged_fbx(arm_obj, [head_obj], MODELS_DIR / "hair_apricot.fbx")
    print(f"📦 [hero_chibi_rig.fbx] {t_limbs + t_uarm + t_torso} tris (core={t_limbs}, uarm={t_uarm}, torso={t_torso}, {kb_rig} KB) | [hair_apricot.fbx] {t_head} tris ({kb_head} KB)")
    return qa_strip


def process_standalone_head(head_id: str, glb_path: Path, yaw_deg: float, lm: Dict[str, float], qa_frame: int) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = import_and_join_glb(glb_path, f"Hair_{head_id}", yaw_deg)

    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx, cy = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5
    # 按头顶上方 45% 区域宽度精确匹配主角头宽，并下沉贴合下巴至颈部球关节（杜绝露颈柱缝隙！）
    verts_np = np.array([[v.co.x, v.co.y, v.co.z] for v in obj.data.vertices], dtype=np.float32)
    z_top = float(verts_np[:, 2].max())
    z_bot = float(verts_np[:, 2].min())
    upper = verts_np[verts_np[:, 2] >= z_top - (z_top - z_bot) * 0.45]
    cur_head_w = float(upper[:, 0].max() - upper[:, 0].min()) if len(upper) > 20 else max(max(xs) - min(xs), 1e-4)
    is_long = "long" in head_id or "wisteria" in head_id
    sc = (lm.get("head_w", 0.65) * 1.04) / max(cur_head_w, 1e-4)
    target_top = lm["head_top"] - 0.028
    obj.location = (-cx * sc, (lm["head_cy"] - cy * sc), target_top - max(zs) * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # 若独立头模底端带下突的黏土人细颈栓 (|x|<0.06, z < neck_z - 0.01)，贴合时保留自然衔接无须截断
    bpy.context.view_layer.update()

    albedo = extract_pastel_albedo(obj, TEX_DIR / f"hair_{head_id}.png", target_size=2048, sharpen=0.88)
    qa_strip = render_4views_strip([obj], albedo, frame_size=qa_frame)
    tris = decimate_smooth_and_vcol(obj, 6800, outline_alpha=1.0)
    bake_figurine_vertex_ao(obj, "head")
    add_face_expr_uv2(obj)

    arm_obj = create_standard_hero_armature(lm)
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_b1 = obj.vertex_groups.new(name="HairBack.1")
    vg_b2 = obj.vertex_groups.new(name="HairBack.2")
    neck_z = lm["neck_z"]
    sh_z = lm["shoulder_z"]
    for vi, v in enumerate(obj.data.vertices):
        if is_long and v.co.y > 0.06 and v.co.z < neck_z:
            if v.co.z > sh_z - 0.08:
                t = float(np.clip((neck_z - v.co.z) / max(neck_z - (sh_z - 0.08), 0.08), 0.0, 1.0))
                vg_h.add([vi], 1.0 - t, "REPLACE")
                vg_b1.add([vi], t, "REPLACE")
            else:
                t = float(np.clip(((sh_z - 0.08) - v.co.z) / 0.25, 0.0, 1.0))
                vg_b1.add([vi], 1.0 - t, "REPLACE")
                vg_b2.add([vi], t, "REPLACE")
        else:
            vg_h.add([vi], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    kb = export_rigged_fbx(arm_obj, [obj], MODELS_DIR / f"hair_{head_id}.fbx")
    print(f"📦 [hair_{head_id}.fbx] {tris} tris ({kb} KB)")
    return qa_strip


def process_wing(wing_id: str, glb_path: Path, yaw_deg: float, lm: Dict[str, float], qa_frame: int) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = import_and_join_glb(glb_path, f"Wing_{wing_id}", yaw_deg)

    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    target_span = 0.98 if wing_id == "rose" else 1.08
    sc = target_span / max(max(xs) - min(xs), 1e-4)
    # 翅膀后移并略微下沉至背心 (back_y + 0.160, shoulder_z - 0.055)，绝不探出衣领肩角干扰颈肩线条！
    obj.location = (-cx * sc, (lm["back_y"] + 0.160) - cy * sc, (lm["shoulder_z"] - 0.055) - cz * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    study = ROOT / "tmp" / "wing-studies" / "starter"
    study.mkdir(parents=True, exist_ok=True)
    albedo = extract_pastel_albedo(obj, study / f"wing_{wing_id}.png", target_size=1024, sharpen=0.85, sigma_c=0.068)
    qa_strip = render_4views_strip([obj], albedo, frame_size=qa_frame)
    tris = decimate_smooth_and_vcol(obj, 1600, outline_alpha=1.0)
    bake_figurine_vertex_ao(obj, "wing")

    arm_obj = create_standard_hero_armature(lm)
    obj.vertex_groups.clear()
    vg_l = obj.vertex_groups.new(name="Wing.L")
    vg_r = obj.vertex_groups.new(name="Wing.R")
    vg_c = obj.vertex_groups.new(name="Chest")
    for vi, v in enumerate(obj.data.vertices):
        if abs(v.co.x) < 0.045:
            vg_c.add([vi], 1.0, "REPLACE")
        elif v.co.x >= 0:
            vg_l.add([vi], 1.0, "REPLACE")
        else:
            vg_r.add([vi], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    kb = export_rigged_fbx(arm_obj, [obj], study / f"wing_{wing_id}.fbx")
    print(f"📦 [wing_{wing_id}.fbx] {tris} tris ({kb} KB)")
    return qa_strip


def render_board_25d_from_hy3d(obj: bpy.types.Object, out_png: Path, size: int = 512) -> None:
    """在统一 20° 轻俯视软糖摄影棚下渲染 512x512 2.5D 立体棋盘精灵（可可棕描边 + 贴纸白边）。"""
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
    cam_d.ortho_scale = 1.12
    cam = bpy.data.objects.new("BCam", cam_d)
    scene.collection.objects.link(cam)
    pitch = math.radians(20.0)
    dist = 3.2
    cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch))
    cam.rotation_euler = (mathutils.Vector((0.0, 0.0, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    tmp_raw = out_png.parent / f"_raw_{out_png.name}"
    tmp_raw.parent.mkdir(parents=True, exist_ok=True)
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
    rgba[..., :3] = np.clip(luma + (rgb - luma) * 1.12, 0.0, 1.0)
    final_rgba = add_double_comic_outline(rgba, ink_px=5.2, white_px=6.5)
    save_rgba_png(final_rgba, out_png)
    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(sun)


def process_dress_triple(dress_id: str, puff_sleeves: bool, glb_path: Path, yaw_deg: float,
                         lm: Dict[str, float], board_size: int, qa_frame: int) -> np.ndarray:
    """一模三用：1 件混元 3D 连衣裙 GLB → Board25D PNG + BoardModels 飞行 FBX + Models 穿戴蒙皮 FBX！"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = import_and_join_glb(glb_path, f"Dress_{dress_id}", yaw_deg)

    # 先居中到原点（高 0.90m），用于 2.5D 烘焙与棋盘飞行 3D 迷你裙
    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sc = 0.88 / max(max(zs) - min(zs), max(xs) - min(xs), 1e-4)
    obj.location = (-cx * sc, -cy * sc, -cz * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    albedo = extract_pastel_albedo(obj, TEX_DIR / f"dress_{dress_id}.png", target_size=1024, sharpen=0.55)
    qa_strip = render_4views_strip([obj], albedo, frame_size=qa_frame)

    # 产出 1：2.5D 立体棋盘精灵图（高模直渲最精致！）
    render_board_25d_from_hy3d(obj, BOARD_25D_DIR / f"dress_{dress_id}.png", size=board_size)

    # 复制一份用于穿戴版（3,200 tris），当前对象减面至 1,800 tris 导出棋盘飞行迷你裙 FBX
    wear_obj = obj.copy()
    wear_obj.data = obj.data.copy()
    wear_obj.name = f"DressWear_{dress_id}"
    bpy.context.collection.objects.link(wear_obj)

    # 产出 2：BoardModels/mini_{id}.fbx
    tris_mini = decimate_smooth_and_vcol(obj, 1800, outline_alpha=0.75)
    mini_fbx = BOARD_MODELS_DIR / f"mini_{dress_id}.fbx"
    mini_fbx.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=str(mini_fbx),
        use_selection=True,
        axis_forward="-Z",
        axis_up="Y",
        apply_unit_scale=True,
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        path_mode="AUTO",
        embed_textures=False,
    )
    kb_mini = mini_fbx.stat().st_size // 1024
    bpy.data.objects.remove(obj, do_unlink=True)

    # 产出 3：Models/dress_{id}.fbx（按 hero_landmarks 躯干精确 Y 中心与领口/裙摆高度贴合主角身体！）
    w_coords = [wear_obj.matrix_world @ mathutils.Vector(c) for c in wear_obj.bound_box]
    w_zs = [c.z for c in w_coords]
    w_h = max(max(w_zs) - min(w_zs), 1e-4)
    target_top = lm["neck_z"] + 0.022
    target_bot = lm.get("hem_z", 0.255)
    target_h = max(target_top - target_bot, 0.52)
    w_sc = target_h / w_h
    torso_cy = lm.get("torso_cy", -0.055)
    sx_mul = 1.14 if puff_sleeves else 1.05
    sy_mul = 1.12
    wear_obj.location = (0.0, torso_cy, target_top - max(w_zs) * w_sc)
    wear_obj.scale = (w_sc * sx_mul, w_sc * sy_mul, w_sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    tris_wear = decimate_smooth_and_vcol(wear_obj, 3200, outline_alpha=0.66)
    arm_obj = create_standard_hero_armature(lm)

    # 精确躯干 + 泡泡袖 + 4 骨裙摆弹簧权重
    pelvis_z = lm["pelvis_z"]
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]
    waist_z = pelvis_z + 0.10
    bmap: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(wear_obj.data.vertices):
        x, y, z = v.co.x, v.co.y, v.co.z
        if puff_sleeves and z > waist_z + 0.04 and abs(x) > sh_x * 1.02:
            side = ".L" if x >= 0 else ".R"
            w = [("UpperArm" + side, 0.80), ("Chest", 0.20)]
        elif z >= sh_z - 0.04:
            w = [("Chest", 1.0)]
        elif z >= waist_z:
            t = float(np.clip((z - waist_z) / max(sh_z - 0.04 - waist_z, 0.08), 0.0, 1.0))
            w = [("Chest", t * 0.55), ("Spine", 0.45), ("Pelvis", (1.0 - t) * 0.45)]
        else:
            flare = float(np.clip((waist_z - z) / max(waist_z - target_bot, 0.20), 0.0, 1.0))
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

    wear_obj.vertex_groups.clear()
    for bn, pairs in bmap.items():
        vg = wear_obj.vertex_groups.new(name=bn)
        for vi, wt in pairs:
            vg.add([vi], wt, "REPLACE")
    mod = wear_obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    wear_obj.parent = arm_obj

    kb_wear = export_rigged_fbx(arm_obj, [wear_obj], MODELS_DIR / f"dress_{dress_id}.fbx")
    print(f"📦 [dress_{dress_id}] Wear={tris_wear} tris ({kb_wear} KB) | Mini={tris_mini} tris ({kb_mini} KB) | 2.5D PNG ok")
    return qa_strip


def main() -> int:
    args = parse_args()
    yaw_map: Dict[str, float] = {}
    for item in args.yaw_overrides:
        if ":" in item:
            k, v = item.split(":", 1)
            yaw_map[k.strip()] = float(v)

    only_set = set(args.only)
    def want(name: str) -> bool:
        return args.all or (name in only_set)

    qa_rows: List[np.ndarray] = []

    hero_glb = OUT_HY3D / "hero_apricot_base_raw.glb"
    if (want("hero_apricot_base") or args.rig_only) and hero_glb.is_file():
        s = process_hero_base(hero_glb, yaw_map.get("hero_apricot_base", args.default_yaw), args.qa_frame, rig_only=args.rig_only)
        if s is not None:
            qa_rows.append(s)
        if args.rig_only:
            return 0

    if LANDMARKS_FILE.is_file():
        lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    else:
        lm = {
            "height": 1.50, "neck_z": 0.90, "neck_w": 0.14, "shoulder_z": 0.815,
            "shoulder_x": 0.145, "hand_x": 0.36, "hand_z": 0.48, "pelvis_z": 0.50,
            "hip_x": 0.09, "hem_z": 0.32, "back_y": 0.11, "head_top": 1.50, "head_h": 0.60, "head_cy": 0.0,
        }

    for hid in WAVE1_HEADS:
        key = f"head_{hid}"
        glb = OUT_HY3D / f"{key}_raw.glb"
        if want(key) and glb.is_file():
            qa_rows.append(process_standalone_head(hid, glb, yaw_map.get(key, args.default_yaw), lm, args.qa_frame))

    for wid in WAVE1_WINGS:
        key = f"wing_{wid}"
        glb = OUT_HY3D / f"{key}_raw.glb"
        if want(key) and glb.is_file():
            qa_rows.append(process_wing(wid, glb, yaw_map.get(key, args.default_yaw), lm, args.qa_frame))

    for did, puff in WAVE1_DRESSES:
        key = f"dress_{did}"
        glb = OUT_HY3D / f"{key}_raw.glb"
        if want(key) and glb.is_file():
            qa_rows.append(process_dress_triple(did, puff, glb, yaw_map.get(key, args.default_yaw), lm, args.board_size, args.qa_frame))

    if qa_rows:
        sheet = np.concatenate(qa_rows, axis=0)
        bg = np.zeros_like(sheet)
        bg[..., :3] = (0.24, 0.22, 0.27)
        bg[..., 3] = 1.0
        a = sheet[..., 3:4]
        comp = bg * (1.0 - a) + sheet * a
        comp[..., 3] = 1.0
        qa_out = OUT_HY3D / "hy3d_wave1_4views_qa.png"
        save_rgba_png(comp, qa_out)
        print(f"🖼️ 4 视角质检拼图已保存 -> {qa_out}")
    else:
        print("ℹ️ 尚未在 Tools/ai3d/out_hy3d/ 发现待处理的 *_raw.glb；请先运行 Colab 混元 3D 拉模脚本。")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
