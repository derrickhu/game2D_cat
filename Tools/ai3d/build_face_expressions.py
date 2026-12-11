#!/usr/bin/env python3
"""为《一裙又一裙》现有 3D 黏土人头模（hair_apricot / hair_milktea_long）
生成 100% 肤色无缝融合的高清 2x2 动态表情贴图集 (1024x1024, 单格 512x512)：
  - Cell 0 (TL): Half-Blink   半闭温柔过渡眼（保留真实原眸下半部分 + 平滑下降上眼睑，眨眼丝滑不闪跳）
  - Cell 1 (TR): Full Blink   温柔闭眼轻眨（无痕谐波补肤 + 笔锋渐细可可棕弯睫）
  - Cell 2 (BL): Happy ^ ^    开心弯弯笑眼 + 粉嫩腮红 + 甜甜开口笑（换装转圈/点击触发）
  - Cell 3 (BR): Sparkle Wink 俏皮闪亮 Wink（左眼星星高光眸 + 右眼俏皮弯眸 + 腮红甜笑，点击/待机招手触发）

同时生成两颗头模 5 态可视化拼图供肉眼验收，确保 0 肤色接缝、0 遮挡刘海发丝！

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_face_expressions.py
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Dict, Tuple

import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
TEX_DIR = RES_ROOT / "Textures"
QA_DIR = ROOT / "Tools" / "ai3d" / "out_hy3d"

# 与 process_hy3d_assets.py 写入 UVFaceExpr (UV2) 完全一致的正交面部投影窗！
FACE_X_MIN, FACE_X_MAX = -0.25, 0.25
FACE_Z_MIN, FACE_Z_MAX = 0.85, 1.35
CELL_SIZE = 512


def srgb_to_lin(c: Tuple[float, float, float]) -> np.ndarray:
    a = np.array(c, dtype=np.float32)
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4)).astype(np.float32)


def lin_to_srgb(arr: np.ndarray) -> np.ndarray:
    a = np.clip(arr, 0.0, 1.0)
    return np.where(a <= 0.0031308, a * 12.92, 1.055 * np.power(a, 1.0 / 2.4) - 0.055).astype(np.float32)


def smoothstep(e0, e1, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / np.maximum(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def render_front_ortho_albedo(head_id: str, size: int = CELL_SIZE) -> np.ndarray:
    """在 Blender 中用精确无光照正交相机渲染头模正面 Albedo（返回 top-down 视觉坐标 Linear RGBA）。"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    fbx = MODELS_DIR / f"{head_id}.fbx"
    tex = TEX_DIR / f"{head_id}.png"
    bpy.ops.import_scene.fbx(filepath=str(fbx))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"未找到网格: {fbx}")
    obj = meshes[0]

    mat = bpy.data.materials.new("UnlitProbe")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = bpy.data.images.load(str(tex))
    nt.links.new(ti.outputs["Color"], em.inputs["Color"])
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = size
    scene.render.resolution_y = size
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"

    cam_d = bpy.data.cameras.new("FaceCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = FACE_X_MAX - FACE_X_MIN
    cam = bpy.data.objects.new("FaceCam", cam_d)
    scene.collection.objects.link(cam)
    cam.location = (
        0.5 * (FACE_X_MIN + FACE_X_MAX),
        -2.0,
        0.5 * (FACE_Z_MIN + FACE_Z_MAX),
    )
    cam.rotation_euler = (math.radians(90.0), 0.0, 0.0)
    scene.camera = cam

    tmp_png = QA_DIR / f"_probe_{head_id}.png"
    tmp_png.parent.mkdir(parents=True, exist_ok=True)
    scene.render.filepath = str(tmp_png)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp_png))
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    # 转为 top-down (y=0 为图像顶部) Linear RGBA
    return np.flipud(px.reshape((h, w, 4))).copy()


def save_linear_rgba(arr_topdown: np.ndarray, out_path: Path) -> None:
    """将 top-down Linear RGBA 精准保存为 sRGB PNG（与 Blender 纹理管线 0 色差）。"""
    out_path.parent.mkdir(parents=True, exist_ok=True)
    h, w, _ = arr_topdown.shape
    flipped = np.flipud(np.clip(arr_topdown, 0.0, 1.0)).astype(np.float32)
    img = bpy.data.images.new(out_path.stem, width=w, height=h, alpha=True)
    img.pixels.foreach_set(flipped.ravel())
    img.filepath_raw = str(out_path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def box_blur(arr: np.ndarray, radius: int, passes: int = 2) -> np.ndarray:
    out = arr.astype(np.float32, copy=True)
    k = 2 * radius + 1
    for _ in range(passes):
        # Horizontal
        pad_x = np.pad(out, ((0, 0), (radius, radius)) + ((0, 0),) * (out.ndim - 2), mode="edge")
        cs = np.cumsum(pad_x, axis=1, dtype=np.float64)
        # prepend zero slice
        z = np.zeros((out.shape[0], 1) + out.shape[2:], dtype=np.float64)
        cs = np.concatenate([z, cs], axis=1)
        out = ((cs[:, k:] - cs[:, :-k]) / k).astype(np.float32)
        # Vertical
        pad_y = np.pad(out, ((radius, radius), (0, 0)) + ((0, 0),) * (out.ndim - 2), mode="edge")
        cs = np.cumsum(pad_y, axis=0, dtype=np.float64)
        z = np.zeros((1, out.shape[1]) + out.shape[2:], dtype=np.float64)
        cs = np.concatenate([z, cs], axis=0)
        out = ((cs[k:, :] - cs[:-k, :]) / k).astype(np.float32)
    return out


def compute_hair_safety_mask(rgb_lin: np.ndarray, alpha: np.ndarray, skin_ref_srgb: np.ndarray) -> np.ndarray:
    """识别刘海与两侧垂发区域（高饱和暖橙/奶茶棕或明显偏暗发影），返回 1=安全肤区 / 0=绝对禁涂头发区。"""
    srgb = lin_to_srgb(rgb_lin)
    # 头发颜色显著偏离瓷白蜜桃肤色（R-B 差大或明显更暗更黄）
    rb = srgb[..., 0] - srgb[..., 2]
    luma = 0.299 * srgb[..., 0] + 0.587 * srgb[..., 1] + 0.114 * srgb[..., 2]
    skin_rb = float(skin_ref_srgb[0] - skin_ref_srgb[2])
    # 头发特征：偏橙棕 (rb > skin_rb + 0.145) 或 头部最外侧边界透明区
    is_hair = ((rb > skin_rb + 0.145) & (luma < 0.86)) | (alpha < 0.90)
    # 排除面部中央核心眼口区（眼睛本身也是棕色的，绝不能把眼睛当头发保护起来！）
    h, w = alpha.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    # 只在发际线外围（y < 252 顶部刘海，或 x < 64 / x > 448 两侧鬓发）启用头发保护！
    in_hair_zone = (yy < 250.0) | (xx < 64.0) | (xx > 448.0) | (yy > 488.0)
    hair_mask = (is_hair & in_hair_zone).astype(np.float32)
    # 轻微向外膨胀 3px 留出干净刘海发丝安全边距
    dilated = np.clip(box_blur(hair_mask, radius=3, passes=2) * 3.0, 0.0, 1.0)
    return 1.0 - dilated


def harmonic_inpaint_skin(rgb_lin: np.ndarray, mask: np.ndarray,
                          hair_safe: np.ndarray, skin_ref_lin: np.ndarray) -> np.ndarray:
    """谐波拉普拉斯补肤：仅锁定眼/口外环的「纯净瓷肌像素」(绝不把侧发橙棕或旧眼角暗影当边界吸进眼皮！)，
    在内部插值出 100% 无斑无影、完美延续原头光影渐变的清透瓷肌底色！"""
    m = (mask > 0.02)
    # 识别真正纯净的皮肤边界像素（排除橙棕头发与残余深色眼角像素）
    dist_skin = np.linalg.norm(lin_to_srgb(rgb_lin) - lin_to_srgb(skin_ref_lin)[None, None, :], axis=2)
    is_clean_skin = (hair_safe > 0.88) & (dist_skin < 0.13)
    # 凡在眼/口罩内，或紧邻眼/口罩的脏/发像素，一律不作为锚点，只由周边纯净瓷肌扩散填充！
    fill_zone = m | ((box_blur(mask, radius=10, passes=1) > 0.02) & (~is_clean_skin))

    out = rgb_lin.copy()
    ring = (box_blur(fill_zone.astype(np.float32), radius=12, passes=1) > 0.05) & (~fill_zone) & is_clean_skin
    fill_init = rgb_lin[ring].mean(axis=0) if np.any(ring) else skin_ref_lin
    out[fill_zone] = fill_init

    for rad, steps in ((12, 18), (6, 24), (3, 30), (1, 22)):
        for _ in range(steps):
            blurred = box_blur(out, radius=rad, passes=1)
            out[fill_zone] = blurred[fill_zone]
    return out


def alpha_over(dst_rgb: np.ndarray, dst_a: np.ndarray,
               src_rgb: np.ndarray, src_a: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    """标准直通 Alpha 叠加（保留精确软羽化边缘）。"""
    sa = np.clip(src_a, 0.0, 1.0)
    out_a = sa + dst_a * (1.0 - sa)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (src_rgb * sa[..., None] + dst_rgb * (dst_a * (1.0 - sa))[..., None]) / safe_a[..., None]
    return out_rgb, out_a


def paint_solid(dst_rgb: np.ndarray, dst_a: np.ndarray,
                color_lin: np.ndarray, coverage: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    src_rgb = np.broadcast_to(color_lin[None, None, :], dst_rgb.shape)
    return alpha_over(dst_rgb, dst_a, src_rgb, coverage)


def draw_tapered_bezier_stroke(
    h: int, w: int,
    p0: Tuple[float, float], p1: Tuple[float, float], p2: Tuple[float, float],
    r_start: float, r_mid: float, r_end: float,
    samples: int = 80, aa: float = 1.6
) -> np.ndarray:
    """绘制笔锋两端自然收尖的二次贝塞尔书法级手绘睫毛/笑眼弧线（抗锯齿超顺滑！）。"""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ts = np.linspace(0.0, 1.0, samples, dtype=np.float32)
    bx = (1 - ts) ** 2 * p0[0] + 2 * (1 - ts) * ts * p1[0] + ts ** 2 * p2[0]
    by = (1 - ts) ** 2 * p0[1] + 2 * (1 - ts) * ts * p1[1] + ts ** 2 * p2[1]
    # 笔锋粗细沿弧长平滑过渡：中段饱满、两端秀气收尖
    br = (1 - ts) ** 2 * r_start + 2 * (1 - ts) * ts * r_mid + ts ** 2 * r_end

    # 仅计算包围盒内距离，速度快 8 倍
    pad = int(math.ceil(max(r_start, r_mid, r_end) + aa + 4))
    x0 = max(0, int(bx.min()) - pad)
    x1 = min(w, int(bx.max()) + pad + 1)
    y0 = max(0, int(by.min()) - pad)
    y1 = min(h, int(by.max()) + pad + 1)

    cov = np.zeros((h, w), dtype=np.float32)
    if x1 <= x0 or y1 <= y0:
        return cov

    gx = xx[y0:y1, x0:x1]
    gy = yy[y0:y1, x0:x1]
    sdf = np.full(gx.shape, 1e6, dtype=np.float32)

    for i in range(samples - 1):
        ax, ay, ar = float(bx[i]), float(by[i]), float(br[i])
        cx, cy, cr = float(bx[i + 1]), float(by[i + 1]), float(br[i + 1])
        vx, vy = cx - ax, cy - ay
        vlen2 = vx * vx + vy * vy + 1e-6
        t = np.clip(((gx - ax) * vx + (gy - ay) * vy) / vlen2, 0.0, 1.0)
        px = ax + t * vx
        py = ay + t * vy
        pr = ar + t * (cr - ar)
        d = np.sqrt((gx - px) ** 2 + (gy - py) ** 2) - pr
        sdf = np.minimum(sdf, d)

    cov[y0:y1, x0:x1] = 1.0 - smoothstep(-aa * 0.5, aa * 0.75, sdf)
    return cov


def draw_ellipse_mask(h: int, w: int, cx: float, cy: float, rx: float, ry: float,
                      feather: float = 0.22) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.sqrt(((xx - cx) / max(rx, 1e-4)) ** 2 + ((yy - cy) / max(ry, 1e-4)) ** 2)
    return 1.0 - smoothstep(1.0 - feather, 1.0, r)


def draw_4point_star(h: int, w: int, cx: float, cy: float, r_outer: float, r_inner: float = 0.24) -> np.ndarray:
    """绘制晶莹锐利的二次元四角星星高光 ✦。"""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    dx = np.abs(xx - cx) / max(r_outer, 1e-4)
    dy = np.abs(yy - cy) / max(r_outer, 1e-4)
    # 凹星超椭圆 p=0.58 + 中心柔和亮核
    d_star = np.power(dx + 1e-4, 0.58) + np.power(dy + 1e-4, 0.58)
    star = 1.0 - smoothstep(0.82, 1.08, d_star)
    core = 1.0 - smoothstep(r_inner * 0.5, r_inner * 1.35, np.sqrt(dx * dx + dy * dy))
    return np.clip(np.maximum(star, core), 0.0, 1.0)


def draw_sparkle_eye(
    rgb: np.ndarray, a: np.ndarray,
    cx: float, cy: float, ew: float, eh: float, is_left_viewer: bool,
    lash_col: np.ndarray, skin_ref: np.ndarray
) -> Tuple[np.ndarray, np.ndarray]:
    """在左眼区域绘制水灵晶莹的星星眼（严格延续原头暖焦糖栗棕瞳色，毫无违和感！）。"""
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    sgn = -1.0 if is_left_viewer else 1.0  # 朝外眼角方向

    # 1. 柔和暖白眼白区域（上宽下微圆的俏皮大眼轮廓）
    nx = (xx - cx) / (ew * 0.54)
    ny = (yy - (cy - eh * 0.04)) / (eh * 0.54)
    # 轻微倾斜符合动漫灵动眼型
    eye_shape = np.sqrt(nx * nx + (ny * (1.0 + 0.14 * ny)) ** 2)
    # 上眼眶稍平弧、下眼眶圆润
    upper_cut = smoothstep(cy - eh * 0.50, cy - eh * 0.34, yy + (nx * nx) * (eh * 0.18))
    sclera_m = (1.0 - smoothstep(0.92, 1.04, eye_shape)) * upper_cut

    # 眼白带柔和暖米色上眼睑投影（清透自然，绝不发冷灰！）
    sclera_top = srgb_to_lin((0.94, 0.90, 0.89))
    sclera_bot = srgb_to_lin((0.996, 0.988, 0.978))
    t_sc = smoothstep(cy - eh * 0.42, cy + eh * 0.12, yy)
    sclera_col = sclera_top[None, None, :] * (1.0 - t_sc[..., None]) + sclera_bot[None, None, :] * t_sc[..., None]
    rgb, a = alpha_over(rgb, a, sclera_col, sclera_m)

    # 2. 暖焦糖栗棕水灵虹膜（完全延续原头通透暖栗色，上暖棕 → 中焦糖 → 下琥珀蜂蜜亮月牙！）
    ix = (xx - (cx + sgn * (-ew * 0.02))) / (ew * 0.33)
    iy = (yy - (cy + eh * 0.04)) / (eh * 0.46)
    ir = np.sqrt(ix * ix + iy * iy)
    iris_m = (1.0 - smoothstep(0.92, 1.02, ir)) * sclera_m

    col_top = srgb_to_lin((0.35, 0.21, 0.14))
    col_mid = srgb_to_lin((0.56, 0.34, 0.19))
    col_honey = srgb_to_lin((0.92, 0.64, 0.33))
    col_rim = srgb_to_lin((0.36, 0.22, 0.15))

    t_v = np.clip((iy + 0.90) / 1.85, 0.0, 1.0)
    iris_col = col_top[None, None, :] * (1.0 - smoothstep(0.10, 0.56, t_v)[..., None]) + \
               col_mid[None, None, :] * smoothstep(0.10, 0.56, t_v)[..., None]
    # 下半圈清透蜂蜜琥珀反光月牙
    crescent = smoothstep(0.32, 0.74, iy) * (1.0 - smoothstep(0.66, 0.93, ir))
    iris_col = iris_col * (1.0 - 0.88 * crescent[..., None]) + col_honey[None, None, :] * (0.88 * crescent[..., None])
    # 瞳孔中心暖深棕（柔和不死黑）
    pupil_m = 1.0 - smoothstep(0.28, 0.45, np.sqrt(ix * ix + (iy - 0.01) ** 2))
    iris_col = iris_col * (1.0 - 0.58 * pupil_m[..., None]) + col_top[None, None, :] * (0.58 * pupil_m[..., None])
    # 外圈柔和暖棕虹膜边
    rim_m = smoothstep(0.76, 0.94, ir)
    iris_col = iris_col * (1.0 - 0.68 * rim_m[..., None]) + col_rim[None, None, :] * (0.68 * rim_m[..., None])
    rgb, a = alpha_over(rgb, a, iris_col, iris_m)

    # 3. 晶莹璀璨四角星高光 ✦ + 小圆珍珠高光点
    star_main = draw_4point_star(h, w, cx - ew * 0.13, cy - eh * 0.15, r_outer=ew * 0.16, r_inner=0.30) * iris_m
    rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.995, 0.97)), star_main * 0.98)

    dot_sec = (1.0 - smoothstep(ew * 0.045, ew * 0.068,
                                np.sqrt((xx - (cx + ew * 0.14)) ** 2 + (yy - (cy + eh * 0.19)) ** 2))) * iris_m
    rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.97, 0.90)), dot_sec * 0.92)

    # 4. 饱满柔和微翘的深可可上眼睫（带俏皮外眼角微翘）
    p_in = (cx - sgn * ew * 0.48, cy - eh * 0.24)
    p_top = (cx + sgn * ew * 0.04, cy - eh * 0.60)
    p_out = (cx + sgn * ew * 0.56, cy - eh * 0.22)
    upper_lash = draw_tapered_bezier_stroke(h, w, p_in, p_top, p_out, r_start=2.4, r_mid=6.6, r_end=3.4)
    rgb, a = paint_solid(rgb, a, lash_col, upper_lash)

    # 俏皮小外睫尾
    wing_lash = draw_tapered_bezier_stroke(
        h, w,
        (cx + sgn * ew * 0.48, cy - eh * 0.26),
        (cx + sgn * ew * 0.56, cy - eh * 0.29),
        (cx + sgn * ew * 0.63, cy - eh * 0.35),
        r_start=3.2, r_mid=2.4, r_end=0.9
    )
    rgb, a = paint_solid(rgb, a, lash_col, wing_lash)

    # 5. 精致暖棕下眼线与淡雅双眼皮折痕
    lower_lash = draw_tapered_bezier_stroke(
        h, w,
        (cx - sgn * ew * 0.28, cy + eh * 0.42),
        (cx + sgn * ew * 0.02, cy + eh * 0.51),
        (cx + sgn * ew * 0.32, cy + eh * 0.40),
        r_start=1.1, r_mid=2.2, r_end=1.1
    )
    rgb, a = paint_solid(rgb, a, srgb_to_lin((0.46, 0.30, 0.23)), lower_lash * 0.72)

    crease = draw_tapered_bezier_stroke(
        h, w,
        (cx - sgn * ew * 0.26, cy - eh * 0.56),
        (cx + sgn * ew * 0.02, cy - eh * 0.67),
        (cx + sgn * ew * 0.28, cy - eh * 0.56),
        r_start=0.8, r_mid=1.7, r_end=0.8
    )
    rgb, a = paint_solid(rgb, a, srgb_to_lin((0.68, 0.54, 0.48)), crease * 0.55)
    return rgb, a


def draw_happy_open_mouth(
    rgb: np.ndarray, a: np.ndarray,
    mx: float, my: float, mw: float, mh: float
) -> Tuple[np.ndarray, np.ndarray]:
    """绘制软萌可爱的黏土人小巧开心开口笑嘴（温润玫瑰线 + 草莓珊瑚内口 + 浅蜜桃舌影）。"""
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # 上唇平柔微弯、下唇圆润饱满的小 D 笑嘴
    nx = (xx - mx) / (mw * 0.50)
    upper_y = my - mh * 0.16 + (nx * nx) * (mh * 0.22)
    lower_y = my + mh * 0.78 - (nx * nx) * (mh * 0.74)
    in_x = 1.0 - smoothstep(0.92, 1.06, np.abs(nx))
    mouth_fill = smoothstep(upper_y - 1.2, upper_y + 1.2, yy) * \
                 (1.0 - smoothstep(lower_y - 1.2, lower_y + 1.2, yy)) * in_x

    # 柔和草莓牛奶珊瑚内口 + 底部浅蜜桃舌弧（马卡龙低饱和清甜风！）
    inside_col = srgb_to_lin((0.91, 0.54, 0.54))
    tongue_col = srgb_to_lin((0.99, 0.75, 0.73))
    t_tongue = (1.0 - smoothstep(0.58, 0.86, np.sqrt((nx * 1.12) ** 2 + ((yy - (my + mh * 0.66)) / (mh * 0.55)) ** 2)))
    m_col = inside_col[None, None, :] * (1.0 - t_tongue[..., None]) + tongue_col[None, None, :] * t_tongue[..., None]
    rgb, a = alpha_over(rgb, a, m_col, mouth_fill * 0.94)

    # 秀气温润上唇微笑线
    lip_col = srgb_to_lin((0.73, 0.49, 0.43))
    lip_top = draw_tapered_bezier_stroke(
        h, w,
        (mx - mw * 0.52, my - mh * 0.04),
        (mx,             my + mh * 0.14),
        (mx + mw * 0.52, my - mh * 0.04),
        r_start=1.1, r_mid=2.0, r_end=1.1
    )
    rgb, a = paint_solid(rgb, a, lip_col, lip_top * 0.88)

    # 极淡的下嘴弧轮廓（保持黏土人秀气感，绝不画粗黑嘴框！）
    lip_bot = draw_tapered_bezier_stroke(
        h, w,
        (mx - mw * 0.40, my + mh * 0.20),
        (mx,             my + mh * 0.82),
        (mx + mw * 0.40, my + mh * 0.20),
        r_start=0.7, r_mid=1.2, r_end=0.7
    )
    rgb, a = paint_solid(rgb, a, srgb_to_lin((0.80, 0.58, 0.52)), lip_bot * 0.55)
    return rgb, a


def draw_cat_wink_mouth(
    rgb: np.ndarray, a: np.ndarray,
    mx: float, my: float, mw: float, mh: float
) -> Tuple[np.ndarray, np.ndarray]:
    """俏皮小猫笑嘴（柔和温润 ω 笑弧，可爱不浮夸）。"""
    h, w = a.shape
    lip_col = srgb_to_lin((0.72, 0.48, 0.42))
    left_arc = draw_tapered_bezier_stroke(
        h, w,
        (mx - mw * 0.50, my - mh * 0.04),
        (mx - mw * 0.25, my + mh * 0.42),
        (mx,             my + mh * 0.02),
        r_start=1.0, r_mid=2.1, r_end=1.5
    )
    right_arc = draw_tapered_bezier_stroke(
        h, w,
        (mx,             my + mh * 0.02),
        (mx + mw * 0.25, my + mh * 0.42),
        (mx + mw * 0.50, my - mh * 0.04),
        r_start=1.5, r_mid=2.1, r_end=1.0
    )
    # 中心微微张开一点可爱桃粉小舌尖
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    tiny_fill = (1.0 - smoothstep(0.75, 1.0,
                                  np.sqrt(((xx - mx) / (mw * 0.16)) ** 2 + ((yy - (my + mh * 0.28)) / (mh * 0.28)) ** 2)))
    rgb, a = paint_solid(rgb, a, srgb_to_lin((0.96, 0.67, 0.65)), tiny_fill * 0.85)
    rgb, a = paint_solid(rgb, a, lip_col, np.maximum(left_arc, right_arc) * 0.90)
    return rgb, a


def add_rosy_blush(
    rgb: np.ndarray, a: np.ndarray,
    bl_l: Tuple[float, float], bl_r: Tuple[float, float], rx: float = 42.0, ry: float = 24.0
) -> Tuple[np.ndarray, np.ndarray]:
    """粉嫩透亮的黏土人双颊腮红光晕 + 秀气动漫斜线腮红。"""
    h, w = a.shape
    blush_col = srgb_to_lin((0.97, 0.58, 0.56))
    line_col = srgb_to_lin((0.94, 0.52, 0.52))
    for bx, by in (bl_l, bl_r):
        glow = draw_ellipse_mask(h, w, bx, by, rx, ry, feather=0.95) ** 1.45
        rgb, a = paint_solid(rgb, a, blush_col, glow * 0.42)
        for dx in (-10.0, 5.0):
            s = draw_tapered_bezier_stroke(
                h, w,
                (bx + dx - 5.0, by + 6.0),
                (bx + dx,       by),
                (bx + dx + 5.0, by - 6.0),
                r_start=0.8, r_mid=1.7, r_end=0.8
            )
            rgb, a = paint_solid(rgb, a, line_col, s * 0.42)
    return rgb, a


def build_expressions_for_head(head_id: str, cfg: Dict) -> Tuple[np.ndarray, np.ndarray]:
    """为指定头模构建 1024x1024 2x2 表情贴图集，同时返回 5 态并排 QA 预览条 (Linear RGBA)。"""
    probe = render_front_ortho_albedo(head_id, size=CELL_SIZE)
    h, w = CELL_SIZE, CELL_SIZE
    orig_rgb = probe[..., :3]
    orig_a = probe[..., 3]

    skin_sample_lin = orig_rgb[320:370, 232:280].mean(axis=(0, 1))
    skin_ref_srgb = lin_to_srgb(skin_sample_lin)
    hair_safe = compute_hair_safety_mask(orig_rgb, orig_a, skin_ref_srgb)

    le_cx, le_cy = cfg["left_eye"]
    re_cx, re_cy = cfg["right_eye"]
    ew, eh = cfg["eye_size"]
    mx, my = cfg["mouth"]
    mw, mh = cfg["mouth_size"]
    bl_l = cfg["blush_l"]
    bl_r = cfg["blush_r"]

    lash_col = srgb_to_lin((0.36, 0.23, 0.18))      # 温润奶咖可可棕（100% 贴合原头眼睫与暖棕描边！）
    crease_col = srgb_to_lin((0.72, 0.59, 0.53))    # 柔和眼皮折痕

    # 预计算无痕补肤区域（分别覆盖左眼、右眼、嘴巴，彻底擦净外眼角睫尾且绝不外溢到刘海/鬓发！）
    mask_le = draw_ellipse_mask(h, w, le_cx, le_cy - eh * 0.03, ew * 0.74, eh * 0.76, feather=0.28) * hair_safe
    mask_re = draw_ellipse_mask(h, w, re_cx, re_cy - eh * 0.03, ew * 0.74, eh * 0.76, feather=0.28) * hair_safe
    mask_eyes = np.maximum(mask_le, mask_re)
    mask_mouth = draw_ellipse_mask(h, w, mx, my, mw * 0.88, mh * 1.15, feather=0.38) * hair_safe

    skin_eyes_clean = harmonic_inpaint_skin(orig_rgb, mask_eyes, hair_safe, skin_sample_lin)
    skin_all_clean = harmonic_inpaint_skin(skin_eyes_clean, mask_mouth, hair_safe, skin_sample_lin)

    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # =====================================================================
    # Cell 0 (TL): Half-Blink（温柔半闭过渡眼 —— 保留原眸下半部 + 上眼皮平滑下压）
    # =====================================================================
    c0_rgb = np.zeros_like(orig_rgb)
    c0_a = np.zeros((h, w), dtype=np.float32)
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        em = mask_le if is_left else mask_re
        sgn = -1.0 if is_left else 1.0
        # 眼睑下降到眼球中部略偏下（保留下半段焦糖瞳仁 + 白色眼角，过渡极其自然！）
        nx = (xx - ecx) / (ew * 0.52)
        lid_y = ecy + eh * 0.03 + (nx * nx) * (eh * 0.10)
        # 仅在 lid_y 上方覆盖平滑肤色眼睑，下方 alpha=0 直接透出原模真实下眼球！
        upper_lid_m = (1.0 - smoothstep(lid_y - 2.0, lid_y + 2.5, yy)) * em
        c0_rgb, c0_a = alpha_over(c0_rgb, c0_a, skin_eyes_clean, upper_lid_m)

        # 上眼皮下方一抹极柔和的睫毛投影（立体贴合眼球）
        lid_shadow = smoothstep(lid_y - 1.5, lid_y + 1.5, yy) * (1.0 - smoothstep(lid_y + 2.0, lid_y + 11.0, yy)) * em
        c0_rgb, c0_a = paint_solid(c0_rgb, c0_a, srgb_to_lin((0.36, 0.24, 0.20)), lid_shadow * 0.32)

        # 顺滑下降的粗细自然可可棕上睫毛
        lash = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.47, ecy + eh * 0.11),
            (ecx + sgn * ew * 0.02, ecy - eh * 0.03),
            (ecx + sgn * ew * 0.53, ecy + eh * 0.07),
            r_start=2.4, r_mid=6.0, r_end=3.2
        ) * hair_safe
        c0_rgb, c0_a = paint_solid(c0_rgb, c0_a, lash_col, lash)

        # 柔和双眼皮折痕随眼睑一起下移
        cr = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.26, ecy - eh * 0.20),
            (ecx,                   ecy - eh * 0.27),
            (ecx + sgn * ew * 0.26, ecy - eh * 0.19),
            r_start=0.8, r_mid=1.6, r_end=0.8
        ) * hair_safe
        c0_rgb, c0_a = paint_solid(c0_rgb, c0_a, crease_col, cr * 0.50)

    # =====================================================================
    # Cell 1 (TR): Full Blink（温柔自然闭眼 —— 舒展下弯睫弧 + 秀气眼尾翘 + 淡雅眼折）
    # =====================================================================
    c1_rgb = skin_eyes_clean.copy()
    c1_a = mask_eyes.copy()
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        sgn = -1.0 if is_left else 1.0
        # 温柔舒展的闭眼下弯睫弧（略高于原眼底线，既自然又温柔！）
        closed_lash = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.45, ecy + eh * 0.08),
            (ecx + sgn * ew * 0.04, ecy + eh * 0.28),
            (ecx + sgn * ew * 0.51, ecy + eh * 0.07),
            r_start=2.0, r_mid=5.8, r_end=3.0
        ) * hair_safe
        c1_rgb, c1_a = paint_solid(c1_rgb, c1_a, lash_col, closed_lash)

        # 俏皮小眼尾细睫
        tail = draw_tapered_bezier_stroke(
            h, w,
            (ecx + sgn * ew * 0.44, ecy + eh * 0.12),
            (ecx + sgn * ew * 0.52, ecy + eh * 0.09),
            (ecx + sgn * ew * 0.59, ecy + eh * 0.01),
            r_start=2.5, r_mid=2.0, r_end=0.8
        ) * hair_safe
        c1_rgb, c1_a = paint_solid(c1_rgb, c1_a, lash_col, tail)

        # 闭眼时上方柔和的淡雅双眼皮弧
        cr = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.24, ecy - eh * 0.12),
            (ecx,                   ecy - eh * 0.19),
            (ecx + sgn * ew * 0.24, ecy - eh * 0.11),
            r_start=0.8, r_mid=1.4, r_end=0.8
        ) * hair_safe
        c1_rgb, c1_a = paint_solid(c1_rgb, c1_a, crease_col, cr * 0.28)

    # =====================================================================
    # Cell 2 (BL): Happy ^ ^（开心弯弯笑眼 + 粉嫩双颊腮红 + 甜甜开口笑）
    # =====================================================================
    c2_rgb = skin_all_clean.copy()
    c2_a = np.maximum(mask_eyes, mask_mouth)
    for (ecx, ecy, is_left) in ((le_cx, le_cy, True), (re_cx, re_cy, False)):
        sgn = -1.0 if is_left else 1.0
        # 饱满治愈的向上弯弯月牙笑眼 ⌒ ⌒
        happy_arc = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.46, ecy + eh * 0.16),
            (ecx + sgn * ew * 0.02, ecy - eh * 0.36),
            (ecx + sgn * ew * 0.49, ecy + eh * 0.14),
            r_start=2.3, r_mid=6.6, r_end=3.1
        ) * hair_safe
        c2_rgb, c2_a = paint_solid(c2_rgb, c2_a, lash_col, happy_arc)

        # 笑眼外侧俏皮小上翘睫尾
        wing = draw_tapered_bezier_stroke(
            h, w,
            (ecx + sgn * ew * 0.43, ecy + eh * 0.06),
            (ecx + sgn * ew * 0.52, ecy + eh * 0.07),
            (ecx + sgn * ew * 0.59, ecy - eh * 0.01),
            r_start=2.6, r_mid=2.1, r_end=0.8
        ) * hair_safe
        c2_rgb, c2_a = paint_solid(c2_rgb, c2_a, lash_col, wing)

        # 笑起来微微鼓起的下眼卧蚕柔光
        puff = draw_tapered_bezier_stroke(
            h, w,
            (ecx - sgn * ew * 0.25, ecy + eh * 0.22),
            (ecx,                   ecy + eh * 0.14),
            (ecx + sgn * ew * 0.25, ecy + eh * 0.22),
            r_start=0.8, r_mid=1.7, r_end=0.8
        ) * hair_safe
        c2_rgb, c2_a = paint_solid(c2_rgb, c2_a, srgb_to_lin((0.86, 0.68, 0.64)), puff * 0.38)

    c2_rgb, c2_a = add_rosy_blush(c2_rgb, c2_a, bl_l, bl_r, rx=44.0, ry=25.0)
    c2_rgb, c2_a = draw_happy_open_mouth(c2_rgb, c2_a, mx, my - 2.0, mw * 0.86, mh * 0.96)
    c2_a *= hair_safe

    # =====================================================================
    # Cell 3 (BR): Sparkle Wink ✦_⌒（左眼晶莹星星眼 + 右眼俏皮弯眸 Wink + 害羞猫嘴笑）
    # =====================================================================
    c3_rgb = skin_all_clean.copy()
    c3_a = np.maximum(mask_eyes, mask_mouth)
    # 画面左眼（角色右眼）：睁大晶莹星星眼！
    c3_rgb, c3_a = draw_sparkle_eye(c3_rgb, c3_a, le_cx, le_cy, ew, eh, True, lash_col, skin_ref_srgb)
    # 画面右眼（角色左眼）：俏皮弯弯 Wink 眼！
    wink_arc = draw_tapered_bezier_stroke(
        h, w,
        (re_cx - ew * 0.44, re_cy + eh * 0.14),
        (re_cx + ew * 0.02, re_cy - eh * 0.30),
        (re_cx + ew * 0.48, re_cy + eh * 0.10),
        r_start=2.4, r_mid=6.5, r_end=3.2
    ) * hair_safe
    c3_rgb, c3_a = paint_solid(c3_rgb, c3_a, lash_col, wink_arc)
    wink_wing = draw_tapered_bezier_stroke(
        h, w,
        (re_cx + ew * 0.41, re_cy + eh * 0.04),
        (re_cx + ew * 0.50, re_cy + eh * 0.03),
        (re_cx + ew * 0.58, re_cy - eh * 0.06),
        r_start=2.6, r_mid=2.1, r_end=0.8
    ) * hair_safe
    c3_rgb, c3_a = paint_solid(c3_rgb, c3_a, lash_col, wink_wing)

    c3_rgb, c3_a = add_rosy_blush(c3_rgb, c3_a, bl_l, bl_r, rx=42.0, ry=24.0)
    c3_rgb, c3_a = draw_cat_wink_mouth(c3_rgb, c3_a, mx, my - 2.0, mw * 0.90, mh * 1.05)
    c3_a *= hair_safe

    # =====================================================================
    # 拼装为 1024x1024 2x2 贴图集（注意 top-down 排布对应 Unity UV：
    #   TL [0..512, 0..512] -> UV u∈[0,0.5], v∈[0.5,1.0] (Cell 0: Half-Blink)
    #   TR [0..512, 512..1024] -> UV u∈[0.5,1.0], v∈[0.5,1.0] (Cell 1: Full Blink)
    #   BL [512..1024, 0..512] -> UV u∈[0,0.5], v∈[0,0.5] (Cell 2: Happy ^ ^)
    #   BR [512..1024, 512..1024] -> UV u∈[0.5,1.0], v∈[0,0.5] (Cell 3: Sparkle Wink)
    # ）
    # 重要：Alpha=0 的空白区域仍填肤色 RGB，彻底消除双线性/Mipmap 采样黑边！
    # =====================================================================
    atlas = np.zeros((h * 2, w * 2, 4), dtype=np.float32)
    cells = [(0, 0, c0_rgb, c0_a), (0, 1, c1_rgb, c1_a), (1, 0, c2_rgb, c2_a), (1, 1, c3_rgb, c3_a)]
    previews = [probe.copy()]

    for r_i, c_i, crgb, ca in cells:
        # Alpha=0 处填入无缝肤色防 Mipmap 渗黑
        clean_rgb = np.where(ca[..., None] > 0.005, crgb, skin_all_clean)
        atlas[r_i * h : (r_i + 1) * h, c_i * w : (c_i + 1) * w, :3] = clean_rgb
        atlas[r_i * h : (r_i + 1) * h, c_i * w : (c_i + 1) * w, 3] = ca

        # 合成 1:1 真实效果预览（模拟 Shader 中 baseCol = lerp(baseCol, expr.rgb, expr.a)）
        comp = np.empty_like(probe)
        comp[..., :3] = orig_rgb * (1.0 - ca[..., None]) + clean_rgb * ca[..., None]
        comp[..., 3] = orig_a
        previews.append(comp)

    out_tex = TEX_DIR / f"expr_{head_id}.png"
    save_linear_rgba(atlas, out_tex)
    print(f"✨ [{head_id}] 已生成 2x2 高清表情图集 → {out_tex} ({out_tex.stat().st_size // 1024} KB)")

    strip = np.concatenate(previews, axis=1)
    return atlas, strip


def main() -> None:
    configs = {
        "hair_apricot": {
            "left_eye":   (141.0, 343.0),
            "right_eye":  (375.0, 342.0),
            "eye_size":   (134.0,  84.0),
            "mouth":      (257.0, 450.0),
            "mouth_size": ( 84.0,  34.0),
            "blush_l":    (120.0, 414.0),
            "blush_r":    (392.0, 412.0),
        },
        "hair_milktea_long": {
            "left_eye":   (140.0, 310.0),
            "right_eye":  (374.0, 310.0),
            "eye_size":   (136.0,  90.0),
            "mouth":      (254.0, 419.0),
            "mouth_size": ( 80.0,  32.0),
            "blush_l":    (124.0, 384.0),
            "blush_r":    (388.0, 382.0),
        },
    }

    strips = []
    for hid, cfg in configs.items():
        _, strip = build_expressions_for_head(hid, cfg)
        # 缩到 256px 高拼进双头 5 态 QA 总览图
        strips.append(strip[::2, ::2, :])

    qa_sheet = np.concatenate(strips, axis=0)
    qa_path = QA_DIR / "face_expressions_5state_qa.png"
    save_linear_rgba(qa_sheet, qa_path)
    print(f"🖼️ 5 态双头表情质检拼图 → {qa_path}")


if __name__ == "__main__":
    main()
