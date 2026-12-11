#!/usr/bin/env python3
"""为《一裙又一裙》两颗高颜值混元 3D 原版头模（hair_apricot / hair_milktea_long）
生成「3D 空间保护 + 精准色相分割」像素级纯头发遮罩，并无损写入贴图 Alpha 通道：
  - alpha = 1.0：纯头发区域（含刘海、鬓角、后脑、侧马尾、长发垂帘）→ 支持 30 款发色清透保明暗换色！
  - alpha = 0.0：脸部瓷肌、眼睛/虹膜/睫毛、眉毛、腮红、嘴巴、双耳、饼干发卡、粉色蝴蝶结发饰 → 100% 原封不动！
  - 零新增贴图文件、零额外显存（ASTC 4x4 RGBA 原生含 Alpha 通道），且需在 Dress3DAssetImporter 对 /hair_ 关闭 alphaIsTransparency！

同时输出双头 6 发色实时模拟质检拼图 Tools/ai3d/out_hy3d/hair_recolor_qa.png 供肉眼验收！

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_hair_masks.py
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Dict, List, Tuple

import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
TEX_DIR = RES_ROOT / "Textures"
QA_DIR = ROOT / "Tools" / "ai3d" / "out_hy3d"


def lin_to_srgb(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(a, 1.0 / 2.4) - 0.055).astype(np.float32)


def srgb_to_lin(c: Tuple[float, float, float]) -> np.ndarray:
    a = np.array(c, dtype=np.float32)
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4)).astype(np.float32)


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / max(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def box_blur(arr: np.ndarray, radius: int, passes: int = 1) -> np.ndarray:
    out = arr.astype(np.float32, copy=True)
    k = 2 * radius + 1
    for _ in range(passes):
        pad_x = np.pad(out, ((0, 0), (radius, radius)), mode="edge")
        cs = np.cumsum(pad_x, axis=1, dtype=np.float64)
        z = np.zeros((out.shape[0], 1), dtype=np.float64)
        cs = np.concatenate([z, cs], axis=1)
        out = ((cs[:, k:] - cs[:, :-k]) / k).astype(np.float32)

        pad_y = np.pad(out, ((radius, radius), (0, 0)), mode="edge")
        cs = np.cumsum(pad_y, axis=0, dtype=np.float64)
        z = np.zeros((1, out.shape[1]), dtype=np.float64)
        cs = np.concatenate([z, cs], axis=0)
        out = ((cs[k:, :] - cs[:-k, :]) / k).astype(np.float32)
    return out


def rasterize_3d_pos_in_uv0(fbx_path: Path, size: int = 512) -> Tuple[np.ndarray, np.ndarray]:
    """将头模 FBX 的 3D 顶点坐标 (x, y, z) 光栅化到 UV0 空间（512x512 快速矢量光栅，随后双线性上采样至 2048），
    用于在 UV0 纹理空间中精确区分：五官保护区 / 耳朵 / 后脑头发 / 发卡位置！
    """
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(fbx_path))
    obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
    mesh = obj.data
    mesh.calc_loop_triangles()
    uv_layer = mesh.uv_layers[0].data
    verts = mesh.vertices
    mat_w = obj.matrix_world

    # 注意：bpy.data.images 像素是 bottom-up (v=0 在行 0, v=1 在行 size-1)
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
        px = bw0 * ps[0].x + bw1 * ps[1].x + bw2 * ps[2].x
        py = bw0 * ps[0].y + bw1 * ps[1].y + bw2 * ps[2].y
        pz = bw0 * ps[0].z + bw1 * ps[1].z + bw2 * ps[2].z
        gy, gx = min_y + iy, min_x + ix
        pos_map[gy, gx, 0] = px
        pos_map[gy, gx, 1] = py
        pos_map[gy, gx, 2] = pz
        valid[gy, gx] = 1.0

    # 对 UV 缝 1~2px 空白填边（膨胀有效像素）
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


def upsample_nearest_or_bilinear(arr: np.ndarray, target_size: int) -> np.ndarray:
    h, w = arr.shape[:2]
    scale = target_size // h
    if scale * h == target_size:
        return np.repeat(np.repeat(arr, scale, axis=0), scale, axis=1)
    idx_y = np.linspace(0, h - 1, target_size).astype(np.int32)
    idx_x = np.linspace(0, w - 1, target_size).astype(np.int32)
    return arr[idx_y][:, idx_x]


def build_mask_for_head(head_id: str) -> Tuple[float, np.ndarray]:
    fbx_path = MODELS_DIR / f"{head_id}.fbx"
    tex_path = TEX_DIR / f"{head_id}.png"

    pos_512, valid_512 = rasterize_3d_pos_in_uv0(fbx_path, size=512)

    img = bpy.data.images.load(str(tex_path))
    w, h = img.size[0], img.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    bpy.data.images.remove(img)

    # bottom-up Linear RGBA（与 UV0 坐标完全对齐！）
    rgba_lin = px.reshape((h, w, 4)).copy()
    rgb_lin = rgba_lin[..., :3]
    srgb = lin_to_srgb(rgb_lin)

    pos = upsample_nearest_or_bilinear(pos_512, h)
    valid = upsample_nearest_or_bilinear(valid_512, h)

    X, Y, Z = pos[..., 0], pos[..., 1], pos[..., 2]
    R, G, B = srgb[..., 0], srgb[..., 1], srgb[..., 2]
    luma = 0.299 * R + 0.587 * G + 0.114 * B
    rb = R - B
    rg = R - G
    gb = G - B
    sat = np.maximum(R, np.maximum(G, B)) - np.minimum(R, np.minimum(G, B))

    if head_id == "hair_apricot":
        # 1. 颜色判定：杏橙头发是饱满暖橙 (R>G>B 且 R-B 明显大于瓷肌与浅米色发卡！)
        #    实测瓷肌 sRGB=(0.94,0.91,0.89) rb≈0.05; 浅米饼干发卡 rb≈0.06..0.11; 杏橙发丝 rb≈0.28..0.55！
        color_hair = smoothstep(0.145, 0.235, rb) * smoothstep(0.015, 0.065, gb) * (1.0 - smoothstep(0.84, 0.93, luma))

        # 2. 3D 精准瞳眸与眉毛保护区（仅严格包裹棕色双眸与细眉 |X|<0.174, Z∈[0.955..1.148], Y<-0.14，
        #    绝不碰触贴颊两侧鬓发 |X|>=0.180；白皙脸皮与嘴巴本身 rb<0.10 已天然 mask=0！）
        in_face_features = (np.abs(X) < 0.174) & (Y < -0.14) & (Z >= 0.955) & (Z <= 1.148)
        #    3D 饼干发卡保护区（仅严格包裹椭圆形饼干发卡本体 X<-0.15, Y<-0.15, Z∈[1.115..1.212]，不误保上方高光发带！）
        in_clip = (X < -0.15) & (Y < -0.15) & (Z >= 1.115) & (Z <= 1.212) & (rb < 0.19) & (luma > 0.70)
        #    3D 双耳与脸皮浅瓷肌保护（严格限定在额际/双耳高度 Z<1.19 以下，不误保头顶亮高光发带！）
        in_skin = (luma > 0.77) & (rb < 0.16) & (Z < 1.19)
        # 3. 3D 后脑勺、头顶与发卡上方亮高光区强头发先验（避开发卡与双耳瓷肌，100% 归入头发！）
        in_back_or_crown = ((Y > -0.02) | (Z > 1.215)) & (~in_clip) & (~in_skin)
        raw_mask = np.where(in_back_or_crown, np.maximum(color_hair, 0.96), color_hair)
        raw_mask = np.where(in_face_features | in_clip, 0.0, raw_mask)
        # 仅在靠近头发 2px 过渡边轻微外扩覆盖橙色抗锯齿过渡像素（绝不碰纯瓷肌 rb<0.095！）
        soft_expand = box_blur(raw_mask, radius=2, passes=1)
        mask = np.where((soft_expand > 0.15) & (rb > 0.105) & (~in_face_features) & (~in_clip),
                        np.maximum(raw_mask, smoothstep(0.105, 0.18, rb)), raw_mask)
        mask = box_blur(mask, radius=1, passes=1)
        mask = np.where(in_face_features | in_clip, 0.0, np.clip(mask, 0.0, 1.0))

    else:  # hair_milktea_long
        # 1. 粉色双蝴蝶结发饰识别（3D 严格限定前额两侧蝴蝶结区 + 真正粉红色 B >= G-0.015 且 R-G>0.075 且 B>0.65！
        #    绝不误伤后脑勺和下巴后方暖棕长发！）
        is_pink_bow = (
            (B >= G - 0.015)
            & (R > G + 0.075)
            & (B > 0.65)
            & (np.abs(X) > 0.14)
            & (Y < -0.02)
            & (Z > 1.00)
            & (Z < 1.30)
        )
        # 膨胀 3px 彻底包住蝴蝶结边缘不渗发色！
        pink_bow_dil = np.clip(box_blur(is_pink_bow.astype(np.float32), radius=3, passes=2) * 3.0, 0.0, 1.0) > 0.22

        # 2. 奶茶棕头发颜色特征（暖栗棕 R>G>B，R-B>0.11，含下巴后方深色阴影背发 dark_hair！）
        color_hair = smoothstep(0.11, 0.19, rb) * smoothstep(0.01, 0.055, gb) * (1.0 - smoothstep(0.76, 0.85, luma))
        dark_hair = (1.0 - smoothstep(0.45, 0.64, luma)) * smoothstep(0.035, 0.10, rb)
        color_hair = np.maximum(color_hair, dark_hair)

        # 3. 3D 精准双眸与眉毛保护区（严格仅包住双眸 |X|<0.172, Z∈[0.985..1.100], Y<-0.14，
        #    完全放开贴颊鬓发 |X|>=0.175 与下巴后方深色背发 Z<0.905，实现 100% 无缝全发染色！）
        in_eyes_mouth = (np.abs(X) < 0.172) & (Y < -0.14) & (Z >= 0.985) & (Z <= 1.100)
        #    仅保护眉弓细眉（|X|∈[0.068..0.155], Z∈[1.102..1.134], Y<-0.16 且偏浅肤围细线，绝不伤中央与外侧垂刘海！）
        in_brows = (np.abs(X) >= 0.068) & (np.abs(X) <= 0.155) & (Y < -0.16) & (Z >= 1.102) & (Z <= 1.134) & (luma > 0.58)
        in_skin = (luma > 0.77) & (rb < 0.15)
        # 后脑、头顶与下巴底下方垂落背发（Y>-0.10 | Z>1.24 | Z<0.905，且非粉结非瓷肌）一律 100% 归入头发！
        in_back_or_crown = ((Y > -0.10) | (Z > 1.24) | (Z < 0.905)) & (~pink_bow_dil) & (~in_skin)
        raw_mask = np.where(in_back_or_crown, np.maximum(color_hair, 0.98), color_hair)
        raw_mask = np.where(in_eyes_mouth | in_brows | pink_bow_dil, 0.0, raw_mask)
        soft_expand = box_blur(raw_mask, radius=2, passes=1)
        mask = np.where((soft_expand > 0.12) & ((rb > 0.085) | (luma < 0.62)) & (~in_eyes_mouth) & (~in_brows) & (~pink_bow_dil) & (~in_skin),
                        np.maximum(raw_mask, np.maximum(smoothstep(0.085, 0.16, rb), 1.0 - smoothstep(0.48, 0.66, luma))), raw_mask)
        mask = box_blur(mask, radius=1, passes=1)
        mask = np.where(in_eyes_mouth | in_brows | pink_bow_dil, 0.0, np.clip(mask, 0.0, 1.0))

    # UV0 无效背景像素填充邻近有效掩码防止 mipmap 渗漏
    valid_m = valid > 0.5
    hair_luma_lin = float(np.median((0.299 * rgb_lin[..., 0] + 0.587 * rgb_lin[..., 1] + 0.114 * rgb_lin[..., 2])[(mask > 0.8) & valid_m]))
    hair_luma_srgb = float(np.median(luma[(mask > 0.8) & valid_m]))
    print(f"🎨 [{head_id}] 纯头发遮罩生成完成: 覆盖像素 {(mask > 0.5).mean()*100:.1f}%, 头发基准明度 sRGB={hair_luma_srgb:.3f} (linear={hair_luma_lin:.3f})")

    # 将精准头发遮罩写入贴图 Alpha 通道并原位保存（RGB 100% 无损保留原像素！）
    rgba_lin[..., 3] = mask
    out_img = bpy.data.images.new(tex_path.stem, width=w, height=h, alpha=True)
    out_img.pixels.foreach_set(np.clip(rgba_lin, 0.0, 1.0).ravel())
    out_img.filepath_raw = str(tex_path)
    out_img.file_format = "PNG"
    out_img.save()
    bpy.data.images.remove(out_img)

    return hair_luma_srgb, mask


def simulate_shader_recolor_qa(base_lumas: Dict[str, float]) -> None:
    """在 Blender 中渲染两颗头正面 6 种发色模拟效果拼图，提前核查 0% 染脸、0% 染发卡、0% 杂色边！"""
    palettes = {
        "hair_apricot": (base_lumas["hair_apricot"], [
            ("原杏橙", None, None),
            ("樱花粉", (0.95, 0.69, 0.77), (0.78, 0.48, 0.60)),
            ("雾牛仔蓝", (0.55, 0.69, 0.82), (0.37, 0.50, 0.66)),
            ("紫藤萝", (0.83, 0.74, 0.92), (0.63, 0.52, 0.76)),
            ("奶油金", (0.95, 0.87, 0.68), (0.78, 0.64, 0.45)),
            ("墨玉黑", (0.32, 0.33, 0.42), (0.19, 0.20, 0.28)),
        ]),
        "hair_milktea_long": (base_lumas["hair_milktea_long"], [
            ("原奶茶", None, None),
            ("冰川蓝", (0.66, 0.85, 0.96), (0.45, 0.66, 0.83)),
            ("葡萄紫", (0.58, 0.44, 0.75), (0.39, 0.27, 0.56)),
            ("薄荷青", (0.46, 0.76, 0.78), (0.29, 0.56, 0.61)),
            ("抹茶绿", (0.62, 0.74, 0.48), (0.43, 0.55, 0.32)),
            ("樱粉长", (0.95, 0.69, 0.77), (0.78, 0.48, 0.60)),
        ]),
    }

    rows = []
    for hid, (base_luma, cols) in palettes.items():
        # 先在 Blender 渲染正面 RGB + Alpha(HairMask) 正交投影图 (256x256)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / f"{hid}.fbx"))
        obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
        tex_img = bpy.data.images.load(str(TEX_DIR / f"{hid}.png"))
        tex_img.alpha_mode = "CHANNEL_PACKED"

        def render_pass(use_alpha: bool, back_view: bool = False) -> np.ndarray:
            mat = bpy.data.materials.new("QA")
            mat.use_nodes = True
            nt = mat.node_tree
            nt.nodes.clear()
            out_n = nt.nodes.new("ShaderNodeOutputMaterial")
            em = nt.nodes.new("ShaderNodeEmission")
            ti = nt.nodes.new("ShaderNodeTexImage")
            ti.image = tex_img
            if use_alpha:
                nt.links.new(ti.outputs["Alpha"], em.inputs["Color"])
            else:
                nt.links.new(ti.outputs["Color"], em.inputs["Color"])
            nt.links.new(em.outputs["Emission"], out_n.inputs["Surface"])
            obj.data.materials.clear()
            obj.data.materials.append(mat)

            sc = bpy.context.scene
            sc.render.engine = "BLENDER_EEVEE"
            sc.render.resolution_x = 256
            sc.render.resolution_y = 256
            sc.render.film_transparent = True
            sc.view_settings.view_transform = "Standard"
            if not sc.camera:
                cd = bpy.data.cameras.new("C")
                cd.type = "ORTHO"
                cd.ortho_scale = 0.88 if hid == "hair_milktea_long" else 0.72
                c = bpy.data.objects.new("C", cd)
                sc.collection.objects.link(c)
                sc.camera = c
            z_mid = 1.04 if hid == "hair_milktea_long" else 1.15
            if back_view:
                sc.camera.location = (0.0, 2.0, z_mid)
                sc.camera.rotation_euler = (math.radians(90.0), 0.0, math.radians(180.0))
            else:
                sc.camera.location = (0.0, -2.0, z_mid)
                sc.camera.rotation_euler = (math.radians(90.0), 0.0, 0.0)
            tmp = QA_DIR / f"_qah_{hid}_{int(use_alpha)}_{int(back_view)}.png"
            sc.render.filepath = str(tmp)
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(tmp))
            px = np.empty(256 * 256 * 4, dtype=np.float32)
            im.pixels.foreach_get(px)
            bpy.data.images.remove(im)
            return np.flipud(px.reshape((256, 256, 4))).copy()

        def dye_tile(rgb_p: np.ndarray, msk_p: np.ndarray, dye_c, sh_c) -> np.ndarray:
            base_srgb = lin_to_srgb(rgb_p[..., :3])
            h_mask = np.clip(msk_p[..., 0], 0.0, 1.0) * rgb_p[..., 3]
            lum = 0.299 * base_srgb[..., 0] + 0.587 * base_srgb[..., 1] + 0.114 * base_srgb[..., 2]
            if dye_c is None:
                res_srgb = base_srgb
            else:
                rel = np.clip(lum / max(base_luma, 0.35), 0.42, 1.25)
                t_sh = smoothstep(0.60, 1.04, rel)[..., None]
                dyed = np.array(sh_c, dtype=np.float32) * (1.0 - t_sh) + np.array(dye_c, dtype=np.float32) * t_sh
                hi = smoothstep(1.03, 1.22, rel)[..., None] * 0.12
                dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)[..., None]) + hi, 0.0, 1.0)
                m3 = h_mask[..., None]
                res_srgb = base_srgb * (1.0 - m3) + dyed * m3
            bg = np.array([0.98, 0.93, 0.90], dtype=np.float32)
            a = rgb_p[..., 3:4]
            comp = bg * (1.0 - a) + res_srgb * a
            return np.concatenate([np.where(comp <= 0.04045, comp / 12.92, np.power((comp + 0.055) / 1.055, 2.4)),
                                   np.ones((256, 256, 1), dtype=np.float32)], axis=-1)

        rgb_pass = render_pass(False, False)
        msk_pass = render_pass(True, False)
        rgb_back = render_pass(False, True)
        msk_back = render_pass(True, True)

        tiles = [dye_tile(rgb_pass, msk_pass, dye_c, sh_c) for _, dye_c, sh_c in cols]
        # 最后追加一张「背面全发染色」质检图，确保后脑与长发垂帘 100% 均匀无漏棕！
        tiles.append(dye_tile(rgb_back, msk_back, cols[1][1], cols[1][2]))
        rows.append(np.concatenate(tiles, axis=1))

    sheet = np.concatenate(rows, axis=0)
    out = QA_DIR / "hair_recolor_qa.png"
    h, w, _ = sheet.shape
    img = bpy.data.images.new("hair_recolor_qa", width=w, height=h, alpha=True)
    img.pixels.foreach_set(np.flipud(np.clip(sheet, 0.0, 1.0)).ravel())
    img.filepath_raw = str(out)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)
    print(f"🖼️ 双头 12 发色无损换色质检拼图已保存 -> {out}")


def main() -> None:
    lumas = {}
    for hid in ("hair_apricot", "hair_milktea_long"):
        lumas[hid], _ = build_mask_for_head(hid)
    simulate_shader_recolor_qa(lumas)


if __name__ == "__main__":
    main()
