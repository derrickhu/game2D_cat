#!/usr/bin/env python3
"""Blender 5.2.1 棋盘 3D→2.5D 立体迷你裙批量产线（兼容 Hunyuan3D-2 GLB 与原生 3D 糖果挂裙）。

功能（复刻并升级 mori-rosa 的 3D 载具/道具产线）：
1. 为 5 款首发 PoC 棋盘裙（teal_sailor / black_ribbon / pink_gingham / lemon_print / orange_slice）
   构建饱满 Q 版软糖玩具风 3D 迷你挂裙（含立体衣架领口、蓬松百褶裙摆、立体蝴蝶结/水手领/圆扣），
   同时支持 --glb-dir 传入 Colab Hunyuan3D-2 生成的 GLB 自动减面、对齐与统一打光！
2. 导出轻量无嵌图 Unity FBX（~750~1,100 tris，约 55~85 KB）到：
     Assets/DressSort/Resources/Dress3D/BoardModels/mini_{id}.fbx
   供局内「手持 + 飞行 360° 立体翻面」实时 3D 舞台使用。
3. 在同一套统一 22° 轻俯视软糖摄影棚下，叠加 3D Inverted-Hull 内折墨线 + 抗锯齿可可棕外描边 + 贴纸白边，
   离线烘焙 512x512 高清 2.5D 立体棋盘精灵图到：
     Assets/DressSort/Resources/Dress3D/Board25D/dress_{id}.png
   供棋盘 64 格以极低 DrawCall 呈现 3D 手办立体质感！

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/bake_board_dresses_25d.py -- \
    --preview-out /tmp/board_25d_preview.png
"""
from __future__ import annotations

import argparse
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
BOARD_25D_DIR = RES_ROOT / "Board25D"
TEX_DIR = RES_ROOT / "Textures"

POC_DRESSES = [
    ("teal_sailor",  "sailor",        "dress_teal_sailor.png"),
    ("black_ribbon", "bow",           "dress_black_ribbon.png"),
    ("pink_gingham", "gingham",       "dress_pink_gingham.png"),
    ("lemon_print",  "buttons",       "dress_lemon_print.png"),
    ("orange_slice", "collar",        "dress_orange_slice.png"),
    ("ivory_lace",   "ivory_buttons", "dress_ivory_lace.png"),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--glb-dir", default="", help="可选：传入 Colab Hunyuan3D-2 生成的 {id}_raw.glb 目录")
    ap.add_argument("--size", type=int, default=512)
    ap.add_argument("--preview-out", default=str(ROOT / "tmp" / "board_25d_preview.png"))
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
    """用二维圆形核做柔和抗锯齿膨胀（用于外描边与贴纸白边，纯 numpy 无额外依赖）。"""
    r = int(math.ceil(radius_px))
    h, w = mask.shape
    pad = np.pad(mask, ((r, r), (r, r)), mode="constant", constant_values=0.0)
    out = np.zeros_like(mask)
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            dist = math.hypot(dx, dy)
            if dist <= radius_px + 0.5:
                weight = float(np.clip(radius_px + 0.5 - dist, 0.0, 1.0))
                shifted = pad[r + dy : r + dy + h, r + dx : r + dx + w] * weight
                out = np.maximum(out, shifted)
    return out


def add_double_comic_outline(rgba: np.ndarray, ink_px: float = 5.0, white_px: float = 6.5) -> np.ndarray:
    """先加可可棕漫画外轮廓，再加外圈柔和贴纸白边（对齐 game2D_cat 棋盘贴纸语言）。"""
    alpha = rgba[..., 3]
    ink_m = dilate_mask(alpha, ink_px)
    white_m = dilate_mask(alpha, ink_px + white_px)

    ink_col = np.array([0.28, 0.14, 0.16], dtype=np.float32)
    white_col = np.array([1.00, 0.995, 0.985], dtype=np.float32)

    out = np.zeros_like(rgba)
    # 底层：白边
    out[..., :3] = white_col[None, None, :]
    out[..., 3] = white_m
    # 中层：可可棕粗描边
    a_ink = ink_m[..., None]
    out[..., :3] = out[..., :3] * (1.0 - a_ink) + ink_col[None, None, :] * a_ink
    out[..., 3] = np.maximum(out[..., 3], ink_m)
    # 顶层：原 3D 渲染主体
    a_fg = alpha[..., None]
    out[..., :3] = out[..., :3] * (1.0 - a_fg) + rgba[..., :3] * a_fg
    out[..., 3] = np.maximum(out[..., 3], alpha)
    return np.clip(out, 0.0, 1.0)


def build_mini_hanger_dress(name: str, style: str, tex_path: Path) -> bpy.types.Object:
    """构建饱满糖果手办风 3D 迷你无袖 A 字挂裙（含立体厚度、微褶裙摆、领口/结/扣细节）。"""
    bm = bmesh.new()
    segs = 32
    zone_map: Dict[bmesh.types.BMVert, int] = {}

    # 1) 立体 A 字裙身（微扁椭圆柱体 + 圆润肩线收肩 + 柔和 8 波浪裙摆，高约 1.00m，居中于原点方便 360° 翻转！）
    rings = [
        ( 0.44, 0.21, 0.072, 0.000, 1),  # 圆润肩线顶
        ( 0.36, 0.245, 0.098, 0.000, 1), # 肩下丰满弧
        ( 0.22, 0.225, 0.108, 0.002, 1), # 收腰
        ( 0.04, 0.295, 0.132, 0.008, 0), # 裙身上
        (-0.16, 0.388, 0.160, 0.015, 0), # 裙身中
        (-0.37, 0.468, 0.185, 0.022, 0), # 裙摆下
        (-0.44, 0.445, 0.165, 0.014, 0), # 底部圆润倒角
    ]
    ring_lists = []
    for z, rx, ry, pamp, zn in rings:
        rv = []
        for s in range(segs):
            ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
            wave = 1.0 + pamp * math.cos(s * 8.0 * math.tau / segs) / max(rx, 0.1)
            # 顶部领口中间自然凹进一个小 U 形空领
            z_mod = z
            if z > 0.39:
                center_w = max(0.0, 1.0 - abs(math.cos(ang)) * 1.45)
                z_mod -= 0.085 * center_w
            v = bm.verts.new((math.cos(ang) * rx * wave, math.sin(ang) * ry * wave, z_mod))
            zone_map[v] = zn
            rv.append(v)
        ring_lists.append(rv)

    for i in range(len(ring_lists) - 1):
        rA, rB = ring_lists[i], ring_lists[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))

    # 顶底封口（顶部微凸圆润封口，防水密 Inverted-Hull 描边在俯视领口露黑边）
    top_c = bm.verts.new((0.0, 0.0, 0.395))
    bot_c = bm.verts.new((0.0, 0.0, -0.45))
    zone_map[top_c] = 3
    zone_map[bot_c] = 2
    for s in range(segs):
        ns = (s + 1) % segs
        bm.faces.new((top_c, ring_lists[0][ns], ring_lists[0][s]))
        bm.faces.new((bot_c, ring_lists[-1][s], ring_lists[-1][ns]))

    # 2) 按款式添加专属 3D 装饰件（贴合肩领的真实翻领环 / 立体大蝴蝶结 / 3 颗糖果扣）
    def add_sphere_part(pos, scale, rot_euler=(0, 0, 0), zn=4):
        before = len(bm.verts)
        m = (
            mathutils.Matrix.Translation(pos)
            @ mathutils.Euler(rot_euler, "XYZ").to_matrix().to_4x4()
            @ mathutils.Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=1.0, matrix=m)
        bm.verts.ensure_lookup_table()
        for i in range(before, len(bm.verts)):
            zone_map[bm.verts[i]] = zn

    if style in ("sailor", "buttons", "collar", "ivory_buttons"):
        # 贴合领口与双肩的真实连续翻领片（不再用两个漂浮椭圆球！）
        c_rings = [
            (0.452, 0.228, 0.086),
            (0.420, 0.258, 0.118),
            (0.390, 0.254, 0.114),
        ]
        cr_lists = []
        for idx_r, (z, rx, ry) in enumerate(c_rings):
            rv = []
            for s in range(segs):
                ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
                fb = abs(math.sin(ang))  # 正面和背面都做漂亮翻领，360° 翻转两面皆美！
                if style == "sailor":
                    drop = 0.165 * (fb ** 1.45) * (idx_r / 2.0)
                else:
                    # 彼得潘双圆弧娃娃领：正中微收、两侧圆润下垂
                    petal = (1.0 - 0.55 * (fb ** 3.0)) * (fb ** 0.4)
                    drop = 0.098 * petal * (idx_r / 2.0)
                center_u = max(0.0, 1.0 - abs(math.cos(ang)) * 1.45) if idx_r == 0 else 0.0
                v = bm.verts.new((math.cos(ang) * rx, math.sin(ang) * ry, z - drop - 0.075 * center_u))
                zone_map[v] = 3
                rv.append(v)
            cr_lists.append(rv)
        for i in range(len(cr_lists) - 1):
            rA, rB = cr_lists[i], cr_lists[i + 1]
            for s in range(segs):
                ns = (s + 1) % segs
                bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))

    # 正反双面立体大蝴蝶结（ivory_buttons 正面突出三颗焦糖扣，仅背面挂立体蝴蝶结！）
    bow_z = 0.19 if style in ("bow", "gingham") else (0.245 if style == "sailor" else 0.265)
    bow_sc = 1.25 if style == "bow" else (1.08 if style == "sailor" else 1.02)
    bow_sides = (1.0,) if style == "ivory_buttons" else (-1.0, 1.0)
    for front_sign in bow_sides:
        by = front_sign * 0.132
        add_sphere_part((0.0, by, bow_z), (0.040 * bow_sc, 0.022 * bow_sc, 0.038 * bow_sc), zn=4)
        for side in (-1.0, 1.0):
            add_sphere_part(
                (side * 0.092 * bow_sc, by - front_sign * 0.008, bow_z + 0.005),
                (0.082 * bow_sc, 0.024 * bow_sc, 0.052 * bow_sc),
                (0.0, math.radians(side * 12), math.radians(-front_sign * side * 14)),
                zn=4,
            )
            if style in ("sailor", "bow"):
                add_sphere_part(
                    (side * 0.050 * bow_sc, by - front_sign * 0.006, bow_z - 0.092 * bow_sc),
                    (0.030 * bow_sc, 0.013 * bow_sc, 0.088 * bow_sc),
                    (0.0, math.radians(side * 18), 0.0),
                    zn=4,
                )

    if style in ("buttons", "ivory_buttons"):
        z0 = 0.15 if style == "ivory_buttons" else 0.06
        for k in range(3):
            add_sphere_part((0.0, -0.132 - k * 0.015, z0 - k * 0.135), (0.048, 0.022, 0.048), zn=4)

    bm.verts.ensure_lookup_table()
    v_zones = [zone_map.get(v, 0) for v in bm.verts]
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # UV 与 dress_*.png 完全同构！零额外贴图开销！
    mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = verts[vi].co
            zn = v_zones[vi] if vi < len(v_zones) else 0
            u = 0.5 + math.atan2(co.x, -co.y) / math.tau
            if zn == 0:
                vv = float(np.clip((co.z + 0.44) / 0.64, 0.0, 1.0)) * 0.54
            elif zn == 1:
                vv = 0.56 + float(np.clip((co.z - 0.18) / 0.28, 0.0, 1.0)) * 0.20
            elif zn == 2:
                vv = 0.81
            elif zn == 3:
                vv = 0.925
            else:
                vv = 0.97
            uv_layer[li].uv = (float(np.clip(u, 0.01, 0.99)), vv)

    # 写入顶点色 Alpha 控制 Unity 描边粗细
    mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    col_attr = mesh.color_attributes.active_color.data
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            col_attr[li].color = (1.0, 1.0, 1.0, 0.82)

    # 材质
    mat = bpy.data.materials.new(f"Mat_{name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.65
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.28
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(tex_path), check_existing=True)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.append(mat)
    return obj


def render_25d_board_sprite(obj: bpy.types.Object, out_png: Path, size: int = 512) -> np.ndarray:
    """在统一 22° 轻俯视软糖摄影棚下，渲染 3D 内折墨线 + 2.5D 立体棋盘精灵图。"""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = size
    scene.render.resolution_y = size
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"

    # 柔和环境白补光让暗面甜美不发黑
    world = bpy.data.worlds.new("Board25DWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
        bg.inputs[1].default_value = 1.05
    scene.world = world

    sun_d = bpy.data.lights.new("Sun", type="SUN")
    sun_d.energy = 2.4
    sun = bpy.data.objects.new("Sun", sun_d)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36), math.radians(-22), math.radians(-26))

    # 22° 轻俯视正交相机（立体的厚度、领结体积与裙摆百褶层次一目了然！）
    cam_d = bpy.data.cameras.new("BoardCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 1.18
    cam = bpy.data.objects.new("BoardCam", cam_d)
    bpy.context.collection.objects.link(cam)
    pitch = math.radians(20.0)
    dist = 3.2
    cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch) - 0.02)
    cam.rotation_euler = (mathutils.Vector((0.0, 0.0, -0.02)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    # 叠加 3D Inverted-Hull Solidify 提供立体蝴蝶结/领子处的内折线！
    ink_mat = bpy.data.materials.new("InkOutline")
    ink_mat.use_nodes = True
    ink_mat.use_backface_culling = True
    nt = ink_mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    em_n = nt.nodes.new("ShaderNodeEmission")
    em_n.inputs["Color"].default_value = (0.28, 0.14, 0.16, 1.0)
    nt.links.new(em_n.outputs["Emission"], out_n.inputs["Surface"])
    obj.data.materials.append(ink_mat)

    sol = obj.modifiers.new("InkHull", "SOLIDIFY")
    sol.thickness = 0.011
    sol.offset = 1.0
    sol.use_flip_normals = True
    sol.material_offset = 1

    tmp_raw = out_png.parent / f"_raw_{out_png.name}"
    tmp_raw.parent.mkdir(parents=True, exist_ok=True)
    scene.render.filepath = str(tmp_raw)
    bpy.ops.render.render(write_still=True)

    img = bpy.data.images.load(str(tmp_raw))
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    rgba = np.flipud(px.reshape((h, w, 4)))
    bpy.data.images.remove(img)
    tmp_raw.unlink(missing_ok=True)

    # 轻度糖果增饱和 + 外圈可可棕描边 + 贴纸白边
    rgb = rgba[..., :3]
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * 1.14, 0.0, 1.0)
    final_rgba = add_double_comic_outline(rgba, ink_px=5.5, white_px=7.0)
    save_rgba_png(final_rgba, out_png)

    # 移除仅用于离线渲染的 Solidify 修改器，导出干净的 FBX（Unity 里由 DressComicToon.shader 做动态描边）
    obj.modifiers.remove(sol)
    obj.data.materials.pop()
    return final_rgba


def main() -> int:
    args = parse_args()
    BOARD_MODELS_DIR.mkdir(parents=True, exist_ok=True)
    BOARD_25D_DIR.mkdir(parents=True, exist_ok=True)

    baked_frames = []
    print("=== Board 2.5D + 3D Mini-Dress PoC Assets ===")
    for dress_id, style, tex_name in POC_DRESSES:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        tex_path = TEX_DIR / tex_name

        # 若 --glb-dir 提供了 Colab Hunyuan3D-2 生成的 GLB，则直接导入并归一化减面！
        glb_path = Path(args.glb_dir) / f"{dress_id}_raw.glb" if args.glb_dir else None
        if glb_path and glb_path.exists():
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
            coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
            xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
            cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
            sc = 0.90 / max(max(xs) - min(xs), max(zs) - min(zs), 1e-4)
            obj.location = (-cx * sc, -cy * sc, -cz * sc)
            obj.scale = (sc, sc, sc)
            bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
            obj.data.calc_loop_triangles()
            if len(obj.data.loop_triangles) > 1200:
                dec = obj.modifiers.new("Decimate", "DECIMATE")
                dec.ratio = 1200.0 / len(obj.data.loop_triangles)
                dec.use_collapse_triangulate = True
                bpy.ops.object.modifier_apply(modifier=dec.name)
            obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
        else:
            obj = build_mini_hanger_dress(f"Mini_{dress_id}", style, tex_path)

        # 1) 渲染 2.5D 立体棋盘精灵图
        sprite_out = BOARD_25D_DIR / f"dress_{dress_id}.png"
        rgba = render_25d_board_sprite(obj, sprite_out, size=args.size)
        baked_frames.append(rgba)

        # 2) 导出轻量无嵌图 Unity FBX（供手持 & 360° 飞行立体翻面）
        fbx_out = BOARD_MODELS_DIR / f"mini_{dress_id}.fbx"
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.export_scene.fbx(
            filepath=str(fbx_out),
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
        obj.data.calc_loop_triangles()
        tris = len(obj.data.loop_triangles)
        kb = fbx_out.stat().st_size / 1024.0
        png_kb = sprite_out.stat().st_size / 1024.0
        print(f"  {dress_id:<14} FBX: {tris:4d} tris ({kb:5.1f} KB) | 2.5D PNG: {png_kb:5.1f} KB")

    # 拼出 5 连排预览条（暖粉背景直观对比 2.5D 立体感与贴纸白边）
    strip_fg = np.concatenate(baked_frames, axis=1)
    bg = np.zeros_like(strip_fg)
    bg[..., :3] = (0.94, 0.88, 0.92)
    bg[..., 3] = 1.0
    a = strip_fg[..., 3:4]
    comp = bg * (1.0 - a) + strip_fg * a
    comp[..., 3] = 1.0
    save_rgba_png(comp, Path(args.preview_out))
    print(f"[PoC] Board 2.5D strip saved -> {args.preview_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
