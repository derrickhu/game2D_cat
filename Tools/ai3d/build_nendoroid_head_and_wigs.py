#!/usr/bin/env python3
"""《一裙又一裙》方案 A：正统黏土人「1 颗统一高颜值素脸头雕 + 10 款模块化可染色 3D 假发」Blender 5.2.1 全自动管线！

零 Colab 依赖、100% 参数化 2 级 Catmull-Clark 细分盲盒手办质感、0% 穿模：
1. 生成 Models/hero_head_base.fbx（陶瓷光滑圆润黏土人素脸头 + 可爱小耳朵 + 微挺小琼鼻 + 正面 UV0/UV2 + 烘焙 3D AO）
2. 生成 Textures/face_head_base.png (1024x1024 招牌得意暖栗眸) + Textures/expr_head_base.png (1024x1024 2x2 动态表情集)
3. 生成 Textures/tpl_wig_anime.png (512x512 统一天使光环丝绒发质贴图，配合 3 区顶点色自由染全游 30 款发型！)
4. 生成 10 款高辨识度 3D 假发母版（全绑定 HeroRig Head + HairBack.1/2 弹性物理骨）：
   - wig_side_pony    : 招牌齐刘海侧低马尾 + 饼干发卡 (apricot/milktea/denim/pink/wisteria)
   - wig_long_wave    : 温柔波浪长发 + 挑染发束 + 侧发夹 (milktea_long/ice_wave/honey_cascade/grape_gloss/lilac_streak/navy_curl/mint_hook)
   - wig_bob_short    : 蓬松内扣齐肩波波头 + 侧发卡 (caramel/sea_bob/coral_wings)
   - wig_double_bun   : 软萌双丸子头 + 双蝴蝶结飘带 (baguette/berry/sakura)
   - wig_twin_tails   : 蓬松螺旋长双马尾 + 双蝴蝶结 (cream_twins/cafe_tails/coral/matcha)
   - wig_high_bun     : 优雅皇室高丸子 + 珠链蝴蝶结 (ink/jewel/peach_bun/glacier)
   - wig_beret_bob    : 日系法式枫叶贝雷帽短发 (maple_beret)
   - wig_princess_bow : 公主头顶大蝴蝶结长卷发 (sakura_bow)
   - wig_flower_crown : 森系编发小花皇冠长卷发 (tea_crown)
   - wig_tennis_pony  : 活力高马尾 + 运动遮阳帽 (tennis_pony)

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_nendoroid_head_and_wigs.py
"""
from __future__ import annotations

import json
import math
import sys
from pathlib import Path
from typing import Callable, Dict, List, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
import process_hy3d_assets as hy3d  # noqa: E402

OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
TEX_DIR = RES_ROOT / "Textures"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

# 统一头雕空间基准（严格吻合 hero_chibi_rig 纤细颈柱 z=0.752..0.890, y=-0.041）
HEAD_CX, HEAD_CY, HEAD_CZ = 0.0, -0.015, 1.132
HEAD_RX, HEAD_RY, HEAD_RZ = 0.244, 0.242, 0.284

# 素脸头雕正面平面投影窗（UV0 与 UV2 共享同一精确坐标，保证默认脸与 4 态动态表情亚像素对齐！）
FACE_X_MIN, FACE_X_SPAN = -0.24, 0.48
FACE_Z_MIN, FACE_Z_SPAN = 0.84, 0.48

# 3 区顶点色分区编码（与 DressComicToon.shader _UseMaskTint & DressPartMask.shader _SubPartMode=2 完全对齐）
# R>G,B = 主发色 (_Color) | G>R,B = 副色/帽体/挑染/珠链 (_TrimColor) | B>R,G = 蝴蝶结/发卡/花朵/徽章 (_AccentColor)
VCOL_HAIR = (1.0, 0.0, 0.0)
VCOL_TRIM = (0.0, 1.0, 0.0)
VCOL_ACC  = (0.0, 0.0, 1.0)


# ==============================================================================
# 1. 像素绘图与高清素脸 + 2x2 动态表情贴图生成（零色差 sRGB <-> Linear）
# ==============================================================================

def srgb_to_lin(c: Tuple[float, float, float]) -> np.ndarray:
    a = np.array(c, dtype=np.float32)
    return np.where(a <= 0.04045, a / 12.92, np.power((a + 0.055) / 1.055, 2.4)).astype(np.float32)


def smoothstep(e0, e1, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / np.maximum(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def save_linear_rgba(arr_topdown: np.ndarray, out_path: Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    h, w, _ = arr_topdown.shape
    flipped = np.flipud(np.clip(arr_topdown, 0.0, 1.0)).astype(np.float32)
    img = bpy.data.images.new(out_path.stem, width=w, height=h, alpha=True)
    img.pixels.foreach_set(flipped.ravel())
    img.filepath_raw = str(out_path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def alpha_over(dst_rgb: np.ndarray, dst_a: np.ndarray,
               src_rgb: np.ndarray, src_a: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    sa = np.clip(src_a, 0.0, 1.0)
    out_a = sa + dst_a * (1.0 - sa)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (src_rgb * sa[..., None] + dst_rgb * (dst_a * (1.0 - sa))[..., None]) / safe_a[..., None]
    return out_rgb, out_a


def paint_solid(dst_rgb: np.ndarray, dst_a: np.ndarray,
                color_lin: np.ndarray, cov: np.ndarray) -> Tuple[np.ndarray, np.ndarray]:
    return alpha_over(dst_rgb, dst_a, np.broadcast_to(color_lin[None, None, :], dst_rgb.shape), cov)


def draw_tapered_bezier(
    h: int, w: int,
    p0: Tuple[float, float], p1: Tuple[float, float], p2: Tuple[float, float],
    r0: float, r1: float, r2: float, samples: int = 72, aa: float = 1.6
) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    ts = np.linspace(0.0, 1.0, samples, dtype=np.float32)
    bx = (1 - ts) ** 2 * p0[0] + 2 * (1 - ts) * ts * p1[0] + ts ** 2 * p2[0]
    by = (1 - ts) ** 2 * p0[1] + 2 * (1 - ts) * ts * p1[1] + ts ** 2 * p2[1]
    br = (1 - ts) ** 2 * r0 + 2 * (1 - ts) * ts * r1 + ts ** 2 * r2

    pad = int(math.ceil(max(r0, r1, r2) + aa + 4))
    x0, x1 = max(0, int(bx.min()) - pad), min(w, int(bx.max()) + pad + 1)
    y0, y1 = max(0, int(by.min()) - pad), min(h, int(by.max()) + pad + 1)
    cov = np.zeros((h, w), dtype=np.float32)
    if x1 <= x0 or y1 <= y0:
        return cov
    gx, gy = xx[y0:y1, x0:x1], yy[y0:y1, x0:x1]
    sdf = np.full(gx.shape, 1e6, dtype=np.float32)
    for i in range(samples - 1):
        ax, ay, ar = float(bx[i]), float(by[i]), float(br[i])
        cx, cy, cr = float(bx[i + 1]), float(by[i + 1]), float(br[i + 1])
        vx, vy = cx - ax, cy - ay
        v2 = vx * vx + vy * vy + 1e-6
        t = np.clip(((gx - ax) * vx + (gy - ay) * vy) / v2, 0.0, 1.0)
        d = np.sqrt((gx - (ax + t * vx)) ** 2 + (gy - (ay + t * vy)) ** 2) - (ar + t * (cr - ar))
        sdf = np.minimum(sdf, d)
    cov[y0:y1, x0:x1] = 1.0 - smoothstep(-aa * 0.5, aa * 0.75, sdf)
    return cov


def draw_ellipse(h: int, w: int, cx: float, cy: float, rx: float, ry: float, feather: float = 0.25) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.sqrt(((xx - cx) / max(rx, 1e-4)) ** 2 + ((yy - cy) / max(ry, 1e-4)) ** 2)
    return 1.0 - smoothstep(1.0 - feather, 1.0, r)


def draw_4point_star(h: int, w: int, cx: float, cy: float, r_outer: float, r_inner: float = 0.28) -> np.ndarray:
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    dx = np.abs(xx - cx) / max(r_outer, 1e-4)
    dy = np.abs(yy - cy) / max(r_outer, 1e-4)
    star = 1.0 - smoothstep(0.82, 1.08, np.power(dx + 1e-4, 0.58) + np.power(dy + 1e-4, 0.58))
    core = 1.0 - smoothstep(r_inner * 0.5, r_inner * 1.35, np.sqrt(dx * dx + dy * dy))
    return np.clip(np.maximum(star, core), 0.0, 1.0)


def build_base_skin_canvas(size: int) -> np.ndarray:
    """生成 100% 吻合 body_skin 颈部肤色的丝绒瓷肌底板（带极柔和额头刘海投影与暖桃脸颊光泽）。"""
    yy, xx = np.mgrid[0:size, 0:size].astype(np.float32) / float(size)
    # 实测 body_skin 颈部 sRGB=(0.935, 0.892, 0.872), hair_apricot 脸部 (0.943, 0.909, 0.889)
    skin_base = srgb_to_lin((0.946, 0.906, 0.884))
    skin_warm = srgb_to_lin((0.962, 0.894, 0.862))
    # 轻微鼻梁中心透亮 + 下颌/太阳穴极柔暖桃过渡
    r_ctr = np.sqrt(((xx - 0.50) * 1.15) ** 2 + ((yy - 0.62) * 1.05) ** 2)
    t = np.clip(r_ctr * 0.85, 0.0, 1.0)
    rgb = skin_base[None, None, :] * (1.0 - 0.25 * t[..., None]) + skin_warm[None, None, :] * (0.25 * t[..., None])
    return rgb


def draw_smug_eye(
    rgb: np.ndarray, a: np.ndarray,
    cx: float, cy: float, ew: float, eh: float, is_left_viewer: bool,
    half_blink: bool = False, sparkle: bool = False
) -> Tuple[np.ndarray, np.ndarray]:
    """绘制主角招牌半眯得意暖栗棕水灵眸（支持半闭过渡与星星高光版），笔触细腻如 GoodSmile 官图移印！"""
    h, w = a.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    sgn = -1.0 if is_left_viewer else 1.0
    lash_col = srgb_to_lin((0.34, 0.22, 0.17))
    crease_col = srgb_to_lin((0.73, 0.59, 0.53))

    # 1. 眼白区域：招牌略平微垂的慵懒可爱上眼眶（sparkle 时微微睁大更有神！）
    top_y_off = -eh * (0.44 if sparkle else (0.04 if half_blink else 0.27))
    bot_y_off = eh * 0.48
    nx = (xx - cx) / (ew * 0.50)
    ny = (yy - (cy + eh * 0.05)) / (eh * 0.50)
    bowl = np.sqrt(nx * nx + np.maximum(ny, 0.0) ** 2 * 1.12)
    # 上眼睑平柔微弧线
    upper_line = cy + top_y_off + (nx * nx) * (eh * (0.14 if sparkle else 0.07))
    # 外眼角略高、内眼角略柔
    upper_line = upper_line - sgn * nx * (eh * 0.04)
    sclera_m = (1.0 - smoothstep(0.92, 1.04, bowl)) * smoothstep(upper_line - 1.5, upper_line + 2.0, yy)
    # 防溢出左右眼角
    sclera_m *= (1.0 - smoothstep(0.96, 1.06, np.abs(nx)))

    sclera_top = srgb_to_lin((0.91, 0.87, 0.86))
    sclera_bot = srgb_to_lin((0.996, 0.990, 0.982))
    t_sc = smoothstep(upper_line, upper_line + eh * 0.42, yy)
    sclera_col = sclera_top[None, None, :] * (1.0 - t_sc[..., None]) + sclera_bot[None, None, :] * t_sc[..., None]
    rgb, a = alpha_over(rgb, a, sclera_col, sclera_m)

    # 2. 招牌暖焦糖栗棕通透虹膜（深暖可可顶 → 温暖栗棕中 → 蜂蜜琥珀月牙底！）
    ix = (xx - (cx - sgn * ew * 0.03)) / (ew * 0.32)
    iy = (yy - (cy + eh * 0.06)) / (eh * (0.45 if sparkle else 0.43))
    ir = np.sqrt(ix * ix + iy * iy)
    iris_m = (1.0 - smoothstep(0.91, 1.02, ir)) * sclera_m

    col_top = srgb_to_lin((0.31, 0.19, 0.13))
    col_mid = srgb_to_lin((0.55, 0.34, 0.20))
    col_honey = srgb_to_lin((0.92, 0.65, 0.34))
    col_rim = srgb_to_lin((0.35, 0.21, 0.15))

    t_v = np.clip((iy + 0.85) / 1.75, 0.0, 1.0)
    iris_col = col_top[None, None, :] * (1.0 - smoothstep(0.12, 0.56, t_v)[..., None]) + \
               col_mid[None, None, :] * smoothstep(0.12, 0.56, t_v)[..., None]
    crescent = smoothstep(0.28, 0.72, iy) * (1.0 - smoothstep(0.65, 0.92, ir))
    iris_col = iris_col * (1.0 - 0.86 * crescent[..., None]) + col_honey[None, None, :] * (0.86 * crescent[..., None])
    pupil_m = 1.0 - smoothstep(0.27, 0.45, np.sqrt(ix * ix + (iy - 0.03) ** 2))
    iris_col = iris_col * (1.0 - 0.58 * pupil_m[..., None]) + col_top[None, None, :] * (0.58 * pupil_m[..., None])
    rim_m = smoothstep(0.76, 0.94, ir)
    iris_col = iris_col * (1.0 - 0.68 * rim_m[..., None]) + col_rim[None, None, :] * (0.68 * rim_m[..., None])
    # 上眼睑投影压暗虹膜最上缘，立体感拉满
    top_sh = 1.0 - smoothstep(upper_line, upper_line + eh * 0.26, yy)
    iris_col = iris_col * (1.0 - 0.30 * top_sh[..., None])
    rgb, a = alpha_over(rgb, a, iris_col, iris_m)

    # 3. 灵动高光点（日常清透圆珍珠高光，Wink 时升级四角星星高光 ✦！）
    if not half_blink:
        if sparkle:
            star = draw_4point_star(h, w, cx - ew * 0.13, cy - eh * 0.08, r_outer=ew * 0.16, r_inner=0.30) * iris_m
            rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.995, 0.97)), star * 0.98)
            dot2 = (1.0 - smoothstep(ew * 0.045, ew * 0.068,
                                     np.sqrt((xx - (cx + ew * 0.13)) ** 2 + (yy - (cy + eh * 0.20)) ** 2))) * iris_m
            rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.97, 0.90)), dot2 * 0.92)
        else:
            # 左上主高光 + 右下微亮反光（与原杏橙头神态 100% 呼应！）
            hl1 = (1.0 - smoothstep(ew * 0.085, ew * 0.115,
                                    np.sqrt((xx - (cx - ew * 0.14)) ** 2 + (yy - (cy - eh * 0.04)) ** 2))) * iris_m
            rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.99, 0.96)), hl1 * 0.96)
            hl2 = (1.0 - smoothstep(ew * 0.032, ew * 0.052,
                                    np.sqrt((xx - (cx + ew * 0.13)) ** 2 + (yy - (cy + eh * 0.22)) ** 2))) * iris_m
            rgb, a = paint_solid(rgb, a, srgb_to_lin((1.0, 0.97, 0.91)), hl2 * 0.80)

    # 4. 饱满微翘暖可可上眼睫（半眯时平柔自信，半闭时下压）
    s_scale = h / 512.0
    p_in = (cx - sgn * ew * 0.49, cy + top_y_off + eh * (0.16 if sparkle else 0.10))
    p_mid = (cx + sgn * ew * 0.04, cy + top_y_off - eh * (0.12 if sparkle else 0.05))
    p_out = (cx + sgn * ew * 0.56, cy + top_y_off + eh * (0.10 if sparkle else 0.03))
    upper_lash = draw_tapered_bezier(h, w, p_in, p_mid, p_out,
                                     r0=2.5 * s_scale, r1=6.6 * s_scale, r2=3.6 * s_scale, aa=1.5 * s_scale)
    rgb, a = paint_solid(rgb, a, lash_col, upper_lash)

    # 俏皮小外眼角睫尾
    wing_lash = draw_tapered_bezier(
        h, w,
        (cx + sgn * ew * 0.47, p_out[1] + eh * 0.02),
        (cx + sgn * ew * 0.55, p_out[1] - eh * 0.01),
        (cx + sgn * ew * 0.62, p_out[1] - eh * 0.07),
        r0=3.1 * s_scale, r1=2.2 * s_scale, r2=0.8 * s_scale, aa=1.4 * s_scale
    )
    rgb, a = paint_solid(rgb, a, lash_col, wing_lash)

    # 精致暖棕下眼线与淡雅双眼皮折痕
    lower_lash = draw_tapered_bezier(
        h, w,
        (cx - sgn * ew * 0.28, cy + bot_y_off - eh * 0.07),
        (cx + sgn * ew * 0.02, cy + bot_y_off + eh * 0.04),
        (cx + sgn * ew * 0.30, cy + bot_y_off - eh * 0.08),
        r0=1.0 * s_scale, r1=2.0 * s_scale, r2=1.0 * s_scale, aa=1.4 * s_scale
    )
    rgb, a = paint_solid(rgb, a, srgb_to_lin((0.50, 0.34, 0.27)), lower_lash * 0.68)

    cr_y = cy + top_y_off - eh * 0.22
    crease = draw_tapered_bezier(
        h, w,
        (cx - sgn * ew * 0.26, cr_y + eh * 0.04),
        (cx,                   cr_y - eh * 0.04),
        (cx + sgn * ew * 0.26, cr_y + eh * 0.04),
        r0=0.8 * s_scale, r1=1.6 * s_scale, r2=0.8 * s_scale, aa=1.3 * s_scale
    )
    rgb, a = paint_solid(rgb, a, crease_col, crease * 0.46)
    return rgb, a


def draw_brows_blush_smile(
    rgb: np.ndarray, a: np.ndarray, size: int,
    blush_strength: float = 0.28, blush_lines: bool = False,
    mouth_mode: str = "smug"
) -> Tuple[np.ndarray, np.ndarray]:
    """绘制标志性略挑得意细眉、粉嫩双颊腮红与可切换可爱嘴巴（smug / happy_open / cat_wink）。"""
    s = size / 512.0
    # 招牌微倾暖栗细眉（配合圆润麻薯小脸黄金眼位微下移，神态 100% 傲娇软萌！）
    brow_col = srgb_to_lin((0.58, 0.38, 0.27))
    for sgn in (-1.0, 1.0):
        bx_in = 256.0 + sgn * 62.0
        bx_out = 256.0 + sgn * 114.0
        by_in = 246.0
        by_out = 230.0
        brow = draw_tapered_bezier(
            size, size,
            (bx_in * s, by_in * s),
            (0.5 * (bx_in + bx_out) * s, (0.5 * (by_in + by_out) - 4.0) * s),
            (bx_out * s, by_out * s),
            r0=1.7 * s, r1=2.7 * s, r2=1.4 * s, aa=1.4 * s
        )
        rgb, a = paint_solid(rgb, a, brow_col, brow * 0.90)

    # 双颊柔和暖桃腮红
    blush_col = srgb_to_lin((0.97, 0.59, 0.57))
    line_col = srgb_to_lin((0.94, 0.53, 0.53))
    for bx in (122.0, 390.0):
        by = 388.0
        glow = draw_ellipse(size, size, bx * s, by * s, 42.0 * s, 23.0 * s, feather=0.95) ** 1.45
        rgb, a = paint_solid(rgb, a, blush_col, glow * blush_strength)
        if blush_lines:
            for dx in (-9.0, 5.0):
                st = draw_tapered_bezier(
                    size, size,
                    ((bx + dx - 4.5) * s, (by + 5.5) * s),
                    ((bx + dx) * s,       by * s),
                    ((bx + dx + 4.5) * s, (by - 5.5) * s),
                    r0=0.8 * s, r1=1.6 * s, r2=0.8 * s, aa=1.3 * s
                )
                rgb, a = paint_solid(rgb, a, line_col, st * 0.42)

    # 嘴巴
    mx, my, mw, mh = 256.0 * s, 422.0 * s, 72.0 * s, 30.0 * s
    if mouth_mode == "smug":
        sm = draw_tapered_bezier(
            size, size,
            (mx - mw * 0.50, my - mh * 0.14),
            (mx,             my + mh * 0.34),
            (mx + mw * 0.50, my - mh * 0.14),
            r0=1.2 * s, r1=2.4 * s, r2=1.2 * s, aa=1.5 * s
        )
        rgb, a = paint_solid(rgb, a, srgb_to_lin((0.76, 0.57, 0.49)), sm * 0.86)
    elif mouth_mode == "happy_open":
        yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
        nx = (xx - mx) / (mw * 0.48)
        uy = my - mh * 0.14 + (nx * nx) * (mh * 0.20)
        ly = my + mh * 0.72 - (nx * nx) * (mh * 0.68)
        fill = smoothstep(uy - 1.2 * s, uy + 1.2 * s, yy) * \
               (1.0 - smoothstep(ly - 1.2 * s, ly + 1.2 * s, yy)) * \
               (1.0 - smoothstep(0.92, 1.06, np.abs(nx)))
        in_c = srgb_to_lin((0.91, 0.54, 0.54))
        tg_c = srgb_to_lin((0.99, 0.75, 0.73))
        tg_m = 1.0 - smoothstep(0.56, 0.85, np.sqrt((nx * 1.12) ** 2 + ((yy - (my + mh * 0.62)) / (mh * 0.52)) ** 2))
        mc = in_c[None, None, :] * (1.0 - tg_m[..., None]) + tg_c[None, None, :] * tg_m[..., None]
        rgb, a = alpha_over(rgb, a, mc, fill * 0.94)
        top_l = draw_tapered_bezier(size, size, (mx - mw * 0.50, my - mh * 0.04), (mx, my + mh * 0.12), (mx + mw * 0.50, my - mh * 0.04),
                                    r0=1.1 * s, r1=2.0 * s, r2=1.1 * s, aa=1.4 * s)
        rgb, a = paint_solid(rgb, a, srgb_to_lin((0.73, 0.49, 0.43)), top_l * 0.88)
    elif mouth_mode == "cat_wink":
        lip = srgb_to_lin((0.72, 0.48, 0.42))
        l_arc = draw_tapered_bezier(size, size, (mx - mw * 0.48, my - mh * 0.04), (mx - mw * 0.24, my + mh * 0.38), (mx, my + mh * 0.02),
                                    r0=1.0 * s, r1=2.1 * s, r2=1.5 * s, aa=1.4 * s)
        r_arc = draw_tapered_bezier(size, size, (mx, my + mh * 0.02), (mx + mw * 0.24, my + mh * 0.38), (mx + mw * 0.48, my - mh * 0.04),
                                    r0=1.5 * s, r1=2.1 * s, r2=1.0 * s, aa=1.4 * s)
        yy, xx = np.mgrid[0:size, 0:size].astype(np.float32)
        tg = 1.0 - smoothstep(0.72, 1.0, np.sqrt(((xx - mx) / (mw * 0.16)) ** 2 + ((yy - (my + mh * 0.28)) / (mh * 0.26)) ** 2))
        rgb, a = paint_solid(rgb, a, srgb_to_lin((0.96, 0.67, 0.65)), tg * 0.85)
        rgb, a = paint_solid(rgb, a, lip, np.maximum(l_arc, r_arc) * 0.90)
    return rgb, a


def render_face_state(size: int, mode: str) -> np.ndarray:
    """绘制单张高清面部贴图（mode: smug / half_blink / full_blink / happy / wink），返回 Linear RGBA。"""
    s = size / 512.0
    rgb = build_base_skin_canvas(size)
    a = np.ones((size, size), dtype=np.float32)

    le_cx, re_cx, eye_cy = 148.0 * s, 364.0 * s, 322.0 * s
    ew, eh = 124.0 * s, 82.0 * s
    lash_col = srgb_to_lin((0.34, 0.22, 0.17))
    crease_col = srgb_to_lin((0.73, 0.59, 0.53))

    if mode == "smug":
        rgb, a = draw_smug_eye(rgb, a, le_cx, eye_cy, ew, eh, True, half_blink=False, sparkle=False)
        rgb, a = draw_smug_eye(rgb, a, re_cx, eye_cy, ew, eh, False, half_blink=False, sparkle=False)
        rgb, a = draw_brows_blush_smile(rgb, a, size, blush_strength=0.25, blush_lines=False, mouth_mode="smug")
    elif mode == "half_blink":
        rgb, a = draw_smug_eye(rgb, a, le_cx, eye_cy, ew, eh, True, half_blink=True, sparkle=False)
        rgb, a = draw_smug_eye(rgb, a, re_cx, eye_cy, ew, eh, False, half_blink=True, sparkle=False)
        rgb, a = draw_brows_blush_smile(rgb, a, size, blush_strength=0.25, blush_lines=False, mouth_mode="smug")
    elif mode == "full_blink":
        for ecx, is_l in ((le_cx, True), (re_cx, False)):
            sgn = -1.0 if is_l else 1.0
            lash = draw_tapered_bezier(
                size, size,
                (ecx - sgn * ew * 0.44, eye_cy + eh * 0.08),
                (ecx + sgn * ew * 0.04, eye_cy + eh * 0.26),
                (ecx + sgn * ew * 0.50, eye_cy + eh * 0.06),
                r0=2.0 * s, r1=5.8 * s, r2=3.0 * s, aa=1.5 * s
            )
            rgb, a = paint_solid(rgb, a, lash_col, lash)
            tail = draw_tapered_bezier(
                size, size,
                (ecx + sgn * ew * 0.43, eye_cy + eh * 0.10),
                (ecx + sgn * ew * 0.51, eye_cy + eh * 0.07),
                (ecx + sgn * ew * 0.58, eye_cy - eh * 0.01),
                r0=2.4 * s, r1=1.9 * s, r2=0.8 * s, aa=1.4 * s
            )
            rgb, a = paint_solid(rgb, a, lash_col, tail)
            cr = draw_tapered_bezier(
                size, size,
                (ecx - sgn * ew * 0.24, eye_cy - eh * 0.12),
                (ecx,                   eye_cy - eh * 0.18),
                (ecx + sgn * ew * 0.24, eye_cy - eh * 0.12),
                r0=0.8 * s, r1=1.4 * s, r2=0.8 * s, aa=1.3 * s
            )
            rgb, a = paint_solid(rgb, a, crease_col, cr * 0.28)
        rgb, a = draw_brows_blush_smile(rgb, a, size, blush_strength=0.25, blush_lines=False, mouth_mode="smug")
    elif mode == "happy":
        for ecx, is_l in ((le_cx, True), (re_cx, False)):
            sgn = -1.0 if is_l else 1.0
            arc = draw_tapered_bezier(
                size, size,
                (ecx - sgn * ew * 0.46, eye_cy + eh * 0.16),
                (ecx + sgn * ew * 0.02, eye_cy - eh * 0.34),
                (ecx + sgn * ew * 0.49, eye_cy + eh * 0.14),
                r0=2.3 * s, r1=6.6 * s, r2=3.1 * s, aa=1.5 * s
            )
            rgb, a = paint_solid(rgb, a, lash_col, arc)
            wing = draw_tapered_bezier(
                size, size,
                (ecx + sgn * ew * 0.43, eye_cy + eh * 0.06),
                (ecx + sgn * ew * 0.52, eye_cy + eh * 0.06),
                (ecx + sgn * ew * 0.59, eye_cy - eh * 0.02),
                r0=2.5 * s, r1=2.0 * s, r2=0.8 * s, aa=1.4 * s
            )
            rgb, a = paint_solid(rgb, a, lash_col, wing)
        rgb, a = draw_brows_blush_smile(rgb, a, size, blush_strength=0.44, blush_lines=True, mouth_mode="happy_open")
    elif mode == "wink":
        rgb, a = draw_smug_eye(rgb, a, le_cx, eye_cy, ew, eh, True, half_blink=False, sparkle=True)
        w_arc = draw_tapered_bezier(
            size, size,
            (re_cx - ew * 0.44, eye_cy + eh * 0.14),
            (re_cx + ew * 0.02, eye_cy - eh * 0.28),
            (re_cx + ew * 0.48, eye_cy + eh * 0.10),
            r0=2.4 * s, r1=6.5 * s, r2=3.2 * s, aa=1.5 * s
        )
        rgb, a = paint_solid(rgb, a, lash_col, w_arc)
        w_wing = draw_tapered_bezier(
            size, size,
            (re_cx + ew * 0.41, eye_cy + eh * 0.04),
            (re_cx + ew * 0.50, eye_cy + eh * 0.03),
            (re_cx + ew * 0.58, eye_cy - eh * 0.06),
            r0=2.5 * s, r1=2.0 * s, r2=0.8 * s, aa=1.4 * s
        )
        rgb, a = paint_solid(rgb, a, lash_col, w_wing)
        rgb, a = draw_brows_blush_smile(rgb, a, size, blush_strength=0.42, blush_lines=True, mouth_mode="cat_wink")

    out = np.empty((size, size, 4), dtype=np.float32)
    out[..., :3] = rgb
    out[..., 3] = 1.0
    return out


def generate_face_textures() -> None:
    """生成 1024x1024 素脸基础贴图 face_head_base.png 与 1024x1024 2x2 表情集 expr_head_base.png。"""
    base_face = render_face_state(1024, "smug")
    save_linear_rgba(base_face, TEX_DIR / "face_head_base.png")

    c0 = render_face_state(512, "half_blink")
    c1 = render_face_state(512, "full_blink")
    c2 = render_face_state(512, "happy")
    c3 = render_face_state(512, "wink")
    # 整个正面软羽化 Alpha 遮罩（纯素脸头雕无头发遮挡，四周柔滑融入纯肤色！）
    yy, xx = np.mgrid[0:512, 0:512].astype(np.float32)
    face_a = draw_ellipse(512, 512, 256.0, 315.0, 218.0, 175.0, feather=0.22)
    atlas = np.zeros((1024, 1024, 4), dtype=np.float32)
    for r, c, cell in ((0, 0, c0), (0, 1, c1), (1, 0, c2), (1, 1, c3)):
        atlas[r * 512 : (r + 1) * 512, c * 512 : (c + 1) * 512, :3] = cell[..., :3]
        atlas[r * 512 : (r + 1) * 512, c * 512 : (c + 1) * 512, 3] = face_a
    save_linear_rgba(atlas, TEX_DIR / "expr_head_base.png")

    # 同步保存 5 态素脸质检横条
    strip = np.concatenate([base_face[::2, ::2, :], c0, c1, c2, c3], axis=1)
    save_linear_rgba(strip, OUT_HY3D / "head_base_5expr_qa.png")
    print("✨ 已生成素脸高清贴图 face_head_base.png + 2x2 动态表情集 expr_head_base.png")


def generate_wig_anime_texture() -> None:
    """生成 512x512 盲盒手办丝绒天使光环发质贴图 tpl_wig_anime.png（纯白中性基底，3 区自由染任意发色！）：
    - u ∈ [0.0, 0.72]: 头发区（沿 v=0 发梢 → v=1 发顶，带柔美丝绒发丝微纹 + 动漫天使光环高光带！）
    - u ∈ [0.72, 1.0]: 发饰/帽体/蝴蝶结/花朵区（温润哑光 PVC 纯净基底 + 细微点缀纹）
    """
    h, w = 512, 512
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    u = xx / float(w)
    v = 1.0 - yy / float(h)  # Unity UV v=1 在顶部 (发根/发顶)，v=0 在底部 (发梢)

    # 头发区极克制奶油丝绸微明暗（彻底告别搓衣板条纹，呈现 PopMart 奶油哑光 PVC 顺滑质感！）
    strand_wave = 0.006 * np.sin(u * 2.0 * math.pi * 16.0) + 0.003 * np.sin(u * 2.0 * math.pi * 33.0 + 1.2)
    # 动漫标志性柔和「天使光环」高光带（在发冠中上段 v≈0.64 处泛起一抹丝绒柔亮环！）
    halo_v = 0.65 + 0.022 * np.sin(u * 2.0 * math.pi * 5.0)
    halo = np.exp(-(((v - halo_v) / 0.075) ** 2)) * (0.82 + 0.18 * np.sin(u * 2.0 * math.pi * 12.0))
    # 发根到发梢极温柔的立体梯度（顶清透 0.99 → 发梢柔和微暖 0.92）
    grad = 0.91 + 0.08 * smoothstep(0.05, 0.85, v)

    lum_hair = np.clip(grad + strand_wave + 0.095 * halo, 0.84, 1.0)
    # 发梢/光环保持通透中性白（略微暖奶油感，保证所有冷暖发色都清透鲜亮！）
    hair_r = np.clip(lum_hair * 1.005, 0.0, 1.0)
    hair_g = np.clip(lum_hair * 0.998, 0.0, 1.0)
    hair_b = np.clip(lum_hair * 0.992, 0.0, 1.0)

    # 发饰/帽体区 (u >= 0.72): 丝绒纯净哑光白
    acc_lum = np.full((h, w), 0.975, dtype=np.float32)
    is_acc = (u >= 0.72)

    srgb = np.stack([
        np.where(is_acc, acc_lum, hair_r),
        np.where(is_acc, acc_lum, hair_g),
        np.where(is_acc, acc_lum, hair_b),
    ], axis=-1)
    lin = np.where(srgb <= 0.04045, srgb / 12.92, np.power((srgb + 0.055) / 1.055, 2.4)).astype(np.float32)
    rgba = np.concatenate([lin, np.ones((h, w, 1), dtype=np.float32)], axis=-1)
    save_linear_rgba(rgba, TEX_DIR / "tpl_wig_anime.png")
    print("✨ 已生成盲盒手办丝绒天使光环发质贴图 tpl_wig_anime.png")


# ==============================================================================
# 2. 陶瓷光滑黏土人素脸头雕 hero_head_base.fbx
# ==============================================================================

def head_surface_point(theta: float, phi: float) -> mathutils.Vector:
    """给定球面方向 (theta=方位角 0=-Y正前, phi=俯仰角 -pi/2底..+pi/2顶)，返回黏土人圆润脸颊头雕表面坐标！"""
    cp = math.cos(phi)
    sp = math.sin(phi)
    # 基础微扁 Q 版球头
    nx = math.sin(theta) * cp
    ny = -math.cos(theta) * cp
    nz = sp

    rx, ry, rz = HEAD_RX, HEAD_RY, HEAD_RZ

    # 1. 黏土人经典肉嘟嘟软萌麻薯双颊（中下脸饱满圆润托脸，告别尖V下巴，可爱度瞬间翻倍！）
    cheek_z = math.exp(-(((sp + 0.36) / 0.38) ** 2))
    front_w = max(0.0, -ny)
    rx_mod = rx * (1.0 + 0.125 * cheek_z * (0.50 + 0.50 * front_w))
    ry_mod = ry * (1.0 + 0.065 * cheek_z * front_w)

    # 2. 柔美圆润小下巴轻收（保住饱满可爱包子脸颊弧线，仅最底端柔和收拢衔接纤细颈柱！）
    if sp < -0.62:
        t_chin = min(1.0, (-0.62 - sp) / 0.38)
        chin_shrink = 1.0 - 0.075 * (t_chin ** 1.5)
        rx_mod *= chin_shrink
        ry_mod *= (1.0 - 0.065 * (t_chin ** 1.5))

    # 3. 颅顶平滑圆润饱满（微收顶部略呈蛋形，戴任意假发都不显大头怪！）
    if sp > 0.35:
        t_top = (sp - 0.35) / 0.65
        rx_mod *= (1.0 - 0.04 * t_top)
        ry_mod *= (1.0 - 0.03 * t_top)

    x = HEAD_CX + nx * rx_mod
    y = HEAD_CY + ny * ry_mod
    z = HEAD_CZ + nz * rz

    # 4. 极秀气微挺小琼鼻（仅正面中线 z≈0.985 处 4.5mm 细腻微凸，3/4 侧颜手办感爆棚！）
    nose_r2 = ((x - 0.0) / 0.028) ** 2 + ((z - 0.992) / 0.024) ** 2
    if ny < -0.75 and nose_r2 < 3.5:
        y -= 0.0055 * math.exp(-nose_r2)

    return mathutils.Vector((x, y, z))


def build_hero_head_base(arm_obj: bpy.types.Object) -> bpy.types.Object:
    """构建水密 2 级细分黏土人素脸头雕 + 双侧软萌小耳朵 + 正面高清 UV0/UV2 + 烘焙 3D AO。"""
    bm = bmesh.new()
    # 高质量经纬网格（u=36, v=24）→ 经 Subsurf-1 直接得到 ~3,600 三角面极滑陶瓷曲率！
    nu, nv = 36, 22
    rings = []
    # 顶部极点与底部极点
    v_bot = bm.verts.new(head_surface_point(0.0, -math.pi * 0.5))
    v_top = bm.verts.new(head_surface_point(0.0, +math.pi * 0.5))
    for iv in range(1, nv):
        phi = -math.pi * 0.5 + math.pi * (iv / float(nv))
        ring = []
        for iu in range(nu):
            theta = 2.0 * math.pi * (iu / float(nu))
            ring.append(bm.verts.new(head_surface_point(theta, phi)))
        rings.append(ring)

    for iu in range(nu):
        inext = (iu + 1) % nu
        f1 = bm.faces.new([v_bot, rings[0][inext], rings[0][iu]])
        f1.smooth = True
        f2 = bm.faces.new([v_top, rings[-1][iu], rings[-1][inext]])
        f2.smooth = True
    for ir in range(len(rings) - 1):
        for iu in range(nu):
            inext = (iu + 1) % nu
            f = bm.faces.new([rings[ir][iu], rings[ir][inext], rings[ir + 1][inext], rings[ir + 1][iu]])
            f.smooth = True

    # 软萌小耳朵（左右对称圆润豆耳，微向后抿，戴短发/丸子头/马尾露耳超可爱！）
    for side in (-1.0, 1.0):
        e_nu, e_nv = 14, 8
        ecx, ecy, ecz = side * 0.244, -0.022, 1.028
        erx, ery, erz = 0.033, 0.022, 0.044
        e_rings = []
        ev_b = bm.verts.new((ecx, ecy, ecz - erz))
        ev_t = bm.verts.new((ecx, ecy, ecz + erz))
        for iv in range(1, e_nv):
            ph = -math.pi * 0.5 + math.pi * (iv / float(e_nv))
            r_list = []
            for iu in range(e_nu):
                th = 2.0 * math.pi * (iu / float(e_nu))
                lx = math.cos(th) * math.cos(ph) * erx
                ly = math.sin(th) * math.cos(ph) * ery
                lz = math.sin(ph) * erz
                # 微微向后贴角旋转 14°
                ang = side * math.radians(14.0)
                rx_ = lx * math.cos(ang) - ly * math.sin(ang)
                ry_ = lx * math.sin(ang) + ly * math.cos(ang)
                r_list.append(bm.verts.new((ecx + rx_, ecy + ry_, ecz + lz)))
            e_rings.append(r_list)
        for iu in range(e_nu):
            inext = (iu + 1) % e_nu
            bm.faces.new([ev_b, e_rings[0][inext], e_rings[0][iu]]).smooth = True
            bm.faces.new([ev_t, e_rings[-1][iu], e_rings[-1][inext]]).smooth = True
        for ir in range(len(e_rings) - 1):
            for iu in range(e_nu):
                inext = (iu + 1) % e_nu
                bm.faces.new([e_rings[ir][iu], e_rings[ir][inext], e_rings[ir + 1][inext], e_rings[ir + 1][iu]]).smooth = True

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new("HeroHeadBase")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new("HeroHeadBase", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    sub = obj.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 1
    sub.render_levels = 1
    bpy.ops.object.modifier_apply(modifier=sub.name)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # 写入 UV0 (UVMap) + UV1 (UVFaceExpr)：
    # - 正面脸区 (centroid.y < -0.06 且 normal.y < -0.15) 精确正交映射到 [0,1]^2；
    # - 后脑/顶底/耳背全部映射到纯洁额头肤色角落 (0.50, 0.96)（UV0）与 (0, 0)（UV2），绝不把五官印到后脑！
    m = obj.data
    uv0 = m.uv_layers.new(name="UVMap")
    uv2 = m.uv_layers.new(name="UVFaceExpr")
    ca = m.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    m.color_attributes.active_color = ca

    verts = m.vertices
    for poly in m.polygons:
        c = poly.center
        n = poly.normal
        is_front_face = (c.y < -0.06) and (n.y < -0.12) and (abs(c.x) < 0.242)
        for li in poly.loop_indices:
            v = verts[m.loops[li].vertex_index]
            co = v.co
            no = v.normal
            if is_front_face:
                u = (co.x - FACE_X_MIN) / FACE_X_SPAN
                vv = (co.z - FACE_Z_MIN) / FACE_Z_SPAN
                uv0.data[li].uv = (min(0.995, max(0.005, u)), min(0.995, max(0.005, vv)))
                uv2.data[li].uv = (u, vv)
            else:
                # 颅脑/双耳/后脑取纯瓷白肤色点（耳廓凹槽微偏暖桃）
                uv0.data[li].uv = (0.50, 0.96)
                uv2.data[li].uv = (0.0, 0.0)

            # 烘焙盲盒手办 3D AO：下巴底柔和投影 + 额顶刘海下方微柔阴影 + 耳后自然弧影
            ao = 1.0
            if no.z < -0.25:
                ao *= (1.0 - 0.18 * min(1.0, (-no.z - 0.25) / 0.75))
            # 额头上方接近刘海处一抹极柔和的立体过渡
            if co.y < -0.10 and co.z > 1.155:
                t_b = min(1.0, (co.z - 1.155) / 0.085)
                ao *= (1.0 - 0.09 * t_b)
            # 耳廓内侧微暗
            if abs(co.x) > 0.245:
                ao *= 0.92
            ca.data[li].color = (1.0, 1.0, 1.0, max(0.68, min(1.0, ao)))

    # 绑定 Head 骨
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_h.add([v.index for v in obj.data.vertices], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    m.calc_loop_triangles()
    kb = hy3d.export_rigged_fbx(arm_obj, [obj], MODELS_DIR / "hero_head_base.fbx")
    print(f"📦 [hero_head_base.fbx] {len(m.loop_triangles)} tris ({kb} KB)")
    return obj


# ==============================================================================
# 3. GoodSmile 黏土人级 3D 发束/发冠/发饰雕刻几何基元（2 级细分扁弧缎带发束！）
# ==============================================================================

def _new_wig_bmesh() -> Tuple[bmesh.types.BMesh, object, object]:
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")
    col_layer = bm.loops.layers.color.new("Col")
    return bm, uv_layer, col_layer


def add_sculpted_ribbon(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    spine: List[Tuple[mathutils.Vector, float, float, Optional[mathutils.Vector]]],
    vcol_rgb: Tuple[float, float, float] = VCOL_HAIR,
    u_center: float = 0.36, u_span: float = 0.22,
    n_seg: int = 8, crescent: float = 0.22,
    cap_start: bool = True, cap_end: bool = True,
) -> None:
    """雕刻一根饱满的 GoodSmile 黏土人扁月牙断面发束（绝非生硬圆管！）：
    - spine: [(pos, half_width, half_thick, outward_normal_hint), ...] 从发根到发梢
    - crescent: 截面外凸内微凹弧度，完美贴合头骨并自带清晰饱满立体棱脊！
    - UV v 沿发根(0.95)→发梢(0.05)连续展开，天然呈现柔和动漫天使光环高光！
    """
    n_pts = len(spine)
    if n_pts < 2:
        return
    rings = []
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    for i, (pt, hw, ht, out_hint) in enumerate(spine):
        if i == 0:
            tan = (spine[1][0] - spine[0][0])
        elif i == n_pts - 1:
            tan = (spine[-1][0] - spine[-2][0])
        else:
            tan = (spine[i + 1][0] - spine[i - 1][0])
        if tan.length < 1e-6:
            tan = mathutils.Vector((0.0, 0.0, -1.0))
        else:
            tan = tan.normalized()

        out_v = out_hint.copy() if out_hint is not None else (pt - hc)
        # 正交化外法线
        out_v = out_v - tan * out_v.dot(tan)
        if out_v.length < 1e-5:
            out_v = mathutils.Vector((0.0, -1.0, 0.0))
            out_v = out_v - tan * out_v.dot(tan)
        out_v.normalize()
        side_v = tan.cross(out_v).normalized()

        ring = []
        for k in range(n_seg):
            ang = 2.0 * math.pi * (k / float(n_seg))
            ca = math.cos(ang)  # 沿宽度 (-1..+1)
            sa = math.sin(ang)  # 沿厚度 (-1内..+1外)
            # 扁月牙微拱截面：边缘略内收贴合头型，中央外拱呈丝滑缎带感！
            arch = -crescent * hw * (ca * ca)
            off = side_v * (ca * hw) + out_v * (sa * ht + arch)
            ring.append(bm.verts.new(pt + off))
        rings.append(ring)

    vcol4 = (vcol_rgb[0], vcol_rgb[1], vcol_rgb[2], 1.0)
    for i in range(n_pts - 1):
        v0 = 0.94 - 0.88 * (i / float(n_pts - 1))
        v1 = 0.94 - 0.88 * ((i + 1) / float(n_pts - 1))
        for k in range(n_seg):
            kn = (k + 1) % n_seg
            u0 = u_center + u_span * (k / float(n_seg) - 0.5)
            u1 = u_center + u_span * ((k + 1) / float(n_seg) - 0.5)
            try:
                f = bm.faces.new([rings[i][k], rings[i][kn], rings[i + 1][kn], rings[i + 1][k]])
                f.smooth = True
                for lp, uv in zip(f.loops, ((u0, v0), (u1, v0), (u1, v1), (u0, v1))):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = vcol4
            except ValueError:
                pass

    if cap_start:
        tan0 = (spine[1][0] - spine[0][0]).normalized()
        v_s = bm.verts.new(spine[0][0] - tan0 * (spine[0][2] * 0.6))
        for k in range(n_seg):
            kn = (k + 1) % n_seg
            try:
                f = bm.faces.new([v_s, rings[0][kn], rings[0][k]])
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = (u_center, 0.94)
                    lp[col_layer] = vcol4
            except ValueError:
                pass

    if cap_end:
        tan1 = (spine[-1][0] - spine[-2][0]).normalized()
        v_e = bm.verts.new(spine[-1][0] + tan1 * (max(spine[-1][2], 0.004) * 1.4))
        for k in range(n_seg):
            kn = (k + 1) % n_seg
            try:
                f = bm.faces.new([v_e, rings[-1][k], rings[-1][kn]])
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = (u_center, 0.06)
                    lp[col_layer] = vcol4
            except ValueError:
                pass


def add_ellipsoid(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    center: Tuple[float, float, float], radii: Tuple[float, float, float],
    rot_xyz: Tuple[float, float, float] = (0.0, 0.0, 0.0),
    vcol_rgb: Tuple[float, float, float] = VCOL_ACC,
    uv_pt: Tuple[float, float] = (0.86, 0.50),
    nu: int = 14, nv: int = 8, pinch_x: float = 0.0,
    swirl_lobes: int = 0, swirl_amp: float = 0.0,
) -> None:
    """添加饱满光滑 3D 椭球部件（支持螺旋褶纹丸子头、蝴蝶结瓣、贝雷帽、珍珠、花瓣！）。"""
    rot = mathutils.Euler(rot_xyz, "XYZ").to_matrix()
    ctr = mathutils.Vector(center)
    rx, ry, rz = radii
    vcol4 = (vcol_rgb[0], vcol_rgb[1], vcol_rgb[2], 1.0)

    def pt_at(th: float, ph: float) -> mathutils.Vector:
        nx = math.cos(th) * math.cos(ph)
        ny = math.sin(th) * math.cos(ph)
        nz = math.sin(ph)
        sc = 1.0
        if pinch_x != 0.0:
            t_p = max(0.0, -nx * math.copysign(1.0, pinch_x))
            sc = 1.0 - abs(pinch_x) * (t_p ** 1.2)
        sw = 1.0
        if swirl_lobes > 0 and swirl_amp > 0.0:
            sw = 1.0 + swirl_amp * math.sin(swirl_lobes * th + 2.6 * ph) * math.cos(ph)
        p = mathutils.Vector((nx * rx * sw, ny * ry * sc * sw, nz * rz * sc * sw))
        return ctr + rot @ p

    vb = bm.verts.new(pt_at(0.0, -math.pi * 0.5))
    vt = bm.verts.new(pt_at(0.0, +math.pi * 0.5))
    rings = []
    for iv in range(1, nv):
        ph = -math.pi * 0.5 + math.pi * (iv / float(nv))
        ring = []
        for iu in range(nu):
            th = 2.0 * math.pi * (iu / float(nu))
            ring.append(bm.verts.new(pt_at(th, ph)))
        rings.append(ring)

    def make_f(vs, v_coord: float):
        try:
            f = bm.faces.new(vs)
            f.smooth = True
            for lp in f.loops:
                lp[uv_layer].uv = (uv_pt[0], v_coord)
                lp[col_layer] = vcol4
        except ValueError:
            pass

    for iu in range(nu):
        inext = (iu + 1) % nu
        make_f([vb, rings[0][inext], rings[0][iu]], uv_pt[1])
        make_f([vt, rings[-1][iu], rings[-1][inext]], uv_pt[1])
    for ir in range(len(rings) - 1):
        v_c = 0.15 + 0.72 * (ir / max(len(rings) - 1, 1)) if vcol_rgb == VCOL_HAIR else uv_pt[1]
        for iu in range(nu):
            inext = (iu + 1) % nu
            make_f([rings[ir][iu], rings[ir][inext], rings[ir + 1][inext], rings[ir + 1][iu]], v_c)


def add_3d_hair_bow(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    center: Tuple[float, float, float], rot_xyz: Tuple[float, float, float],
    scale: float = 1.0, with_tails: bool = True,
    vcol_rgb: Tuple[float, float, float] = VCOL_ACC,
) -> None:
    """精致饱满 3D 蝴蝶结发饰（带中心小枕头结 + 双饱满瓣 + 可选双飘带尾）。"""
    rot = mathutils.Euler(rot_xyz, "XYZ").to_matrix()
    ctr = mathutils.Vector(center)

    def place(local_off, radii, local_rot, pinch=0.0):
        w_pos = ctr + rot @ mathutils.Vector(local_off)
        w_rot = (rot @ mathutils.Euler(local_rot, "XYZ").to_matrix()).to_euler("XYZ")
        add_ellipsoid(bm, uv_layer, col_layer, tuple(w_pos), radii, tuple(w_rot),
                      vcol_rgb=vcol_rgb, uv_pt=(0.86, 0.50), nu=12, nv=7, pinch_x=pinch)

    place((0.0, 0.0, 0.0), (0.020 * scale, 0.017 * scale, 0.018 * scale), (0.0, 0.0, 0.0))
    for s in (-1.0, 1.0):
        place((s * 0.044 * scale, 0.004 * scale, 0.005 * scale),
              (0.046 * scale, 0.020 * scale, 0.032 * scale),
              (0.0, s * 0.14, -s * 0.18), pinch=s * 0.55)
        if with_tails:
            place((s * 0.026 * scale, 0.002 * scale, -0.044 * scale),
                  (0.016 * scale, 0.009 * scale, 0.046 * scale),
                  (0.10, -s * 0.28, 0.0))


def add_pill_hairclip(bm: bmesh.types.BMesh, uv_layer, col_layer, side: float = -1.0) -> None:
    """招牌 3D 甜美椭圆形饼干发卡（贴在左/右额前发梢，与原杏橙/奶茶/波波头图标 100% 呼应！）。"""
    cx = side * 0.215
    cy = -0.228
    cz = 1.242
    add_ellipsoid(bm, uv_layer, col_layer,
                  (cx, cy, cz), (0.056, 0.016, 0.024),
                  (0.24, side * 0.30, -side * 0.62),
                  vcol_rgb=VCOL_ACC, uv_pt=(0.88, 0.52), nu=14, nv=8)


def add_hair_dome_cap(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    fluff_top: float = 0.048, fluff_side: float = 0.040, fluff_back: float = 0.048,
    back_drop_phi: float = -1.18, front_hairline_phi: float = 0.22,
    vcol_rgb: Tuple[float, float, float] = VCOL_HAIR,
) -> None:
    """构建蓬松水密圆润发冠基底（后脑勺一直温柔包覆到颈根 z≈0.87，360° 旋转绝无后脑露白秃缝！）。"""
    nu, nv = 32, 18
    vcol4 = (vcol_rgb[0], vcol_rgb[1], vcol_rgb[2], 1.0)
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))

    def cap_pt(theta: float, t_v: float) -> mathutils.Vector:
        front_f = max(0.0, math.cos(theta))
        side_f = abs(math.sin(theta))
        back_f = max(0.0, -math.cos(theta))
        # 前额止于发际线，耳侧绕过小耳朵，后脑勺一路顺滑包覆到后颈根 back_drop_phi (-1.18 ≈ -68°)！
        phi_min = front_hairline_phi * (front_f ** 1.45) \
                + (-0.42) * (side_f ** 1.5) * (1.0 - 0.45 * front_f) \
                + back_drop_phi * (back_f ** 0.85)
        phi = math.pi * 0.5 - t_v * (math.pi * 0.5 - phi_min)
        base = head_surface_point(theta, phi)
        radial = (base - hc).normalized()
        thickness = fluff_top * max(0.0, radial.z) ** 0.7 \
                  + fluff_side * abs(radial.x) ** 1.2 \
                  + fluff_back * max(0.0, radial.y) ** 0.9
        # 后颈收口贴合后脑曲线（不发鼓不露头皮）
        edge_taper = 1.0 - 0.52 * (max(0.0, (t_v - 0.75) / 0.25) ** 1.4)
        extra_lift = 0.014 * max(0.0, radial.z)
        p = base + radial * (0.014 + thickness * edge_taper) + mathutils.Vector((0.0, 0.0, extra_lift))
        return p

    v_top = bm.verts.new(cap_pt(0.0, 0.0))
    rings = []
    for iv in range(1, nv + 1):
        t_v = iv / float(nv)
        ring = []
        for iu in range(nu):
            th = 2.0 * math.pi * (iu / float(nu))
            ring.append(bm.verts.new(cap_pt(th, t_v)))
        rings.append(ring)

    # 内侧厚壳底收口（让发冠有真实黏土人实体厚度，低视角也绝不看到空壳穿帮！）
    inner_ring = []
    for iu in range(nu):
        th = 2.0 * math.pi * (iu / float(nu))
        p_out = rings[-1][iu].co
        p_in = hc + (p_out - hc) * 0.88
        inner_ring.append(bm.verts.new(p_in))

    for iu in range(nu):
        inext = (iu + 1) % nu
        u0 = 0.04 + 0.64 * (iu / float(nu))
        u1 = 0.04 + 0.64 * ((iu + 1) / float(nu))
        f = bm.faces.new([v_top, rings[0][iu], rings[0][inext]])
        f.smooth = True
        for lp, uv in zip(f.loops, ((0.36, 0.96), (u0, 0.90), (u1, 0.90))):
            lp[uv_layer].uv = uv
            lp[col_layer] = vcol4

    for ir in range(len(rings) - 1):
        v0 = 0.90 - 0.72 * (ir / float(len(rings) - 1))
        v1 = 0.90 - 0.72 * ((ir + 1) / float(len(rings) - 1))
        for iu in range(nu):
            inext = (iu + 1) % nu
            u0 = 0.04 + 0.64 * (iu / float(nu))
            u1 = 0.04 + 0.64 * ((iu + 1) / float(nu))
            f = bm.faces.new([rings[ir][iu], rings[ir + 1][iu], rings[ir + 1][inext], rings[ir][inext]])
            f.smooth = True
            for lp, uv in zip(f.loops, ((u0, v0), (u0, v1), (u1, v1), (u1, v0))):
                lp[uv_layer].uv = uv
                lp[col_layer] = vcol4

    # 底边翻折收口
    for iu in range(nu):
        inext = (iu + 1) % nu
        f = bm.faces.new([rings[-1][iu], inner_ring[iu], inner_ring[inext], rings[-1][inext]])
        f.smooth = True
        for lp in f.loops:
            lp[uv_layer].uv = (0.36, 0.14)
            lp[col_layer] = vcol4


def add_nendoroid_bangs(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    style: str = "blunt", tip_z: float = 1.158,
    streak_lock_idx: int = -1,
) -> None:
    """雕刻宽大顺滑的 GoodSmile 黏土人奶油整片式分层刘海（宽片微弧齐边 + 2~3 道秀气自然透气分缝，彻底告别锯齿梳子感！）。"""
    # (theta_deg, width_root, width_mid, tip_dz, flare_y, side_bend, tip_keep_ratio)
    if style == "blunt":
        # 招牌宽片软萌奶油齐刘海（4 大宽片柔和衔接 + 两侧衔接鬓角，还原杏橙原头与官图图标！）
        locks = [
            (-42, 0.070, 0.062, -0.020, 0.032,  0.012, 0.52),
            (-21, 0.072, 0.068, -0.002, 0.036,  0.004, 0.78),
            (  0, 0.078, 0.074,  0.000, 0.038,  0.000, 0.80),
            (+21, 0.072, 0.068, -0.002, 0.036, -0.004, 0.78),
            (+42, 0.070, 0.062, -0.020, 0.032, -0.012, 0.52),
        ]
    elif style == "airy":
        # 温柔长发微斜分空气宽片刘海（中间柔和微垂尖 + 两侧丰盈流畅）
        locks = [
            (-43, 0.068, 0.060, -0.026, 0.032,  0.016, 0.45),
            (-22, 0.070, 0.064, -0.002, 0.036,  0.010, 0.62),
            ( -1, 0.074, 0.064, -0.018, 0.039,  0.004, 0.42),
            (+21, 0.070, 0.064,  0.000, 0.036, -0.010, 0.62),
            (+43, 0.068, 0.060, -0.026, 0.032, -0.016, 0.45),
        ]
    else:  # "wispy"
        locks = [
            (-40, 0.066, 0.058, -0.022, 0.032,  0.014, 0.48),
            (-20, 0.068, 0.062,  0.000, 0.036,  0.006, 0.66),
            (  0, 0.070, 0.064, -0.006, 0.038,  0.000, 0.62),
            (+20, 0.068, 0.062,  0.000, 0.036, -0.006, 0.66),
            (+40, 0.066, 0.058, -0.022, 0.032, -0.014, 0.48),
        ]

    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    for idx, (th_deg, w_root, w_mid, dz, flare, side_bend, tip_keep) in enumerate(locks):
        th = math.radians(th_deg)
        vcol = VCOL_TRIM if idx == streak_lock_idx else VCOL_HAIR
        spine = []
        n_steps = 8
        p_end_phi = math.asin(max(-0.9, min(0.9, ((tip_z + dz) - HEAD_CZ) / HEAD_RZ)))
        for s_i in range(n_steps):
            t = s_i / float(n_steps - 1)
            phi = 1.24 * (1.0 - t) + p_end_phi * t
            th_t = th * (0.28 + 0.72 * smoothstep_f(0.0, 0.55, t)) + side_bend * (t ** 1.6)
            base = head_surface_point(th_t, phi)
            rad = (base - hc).normalized()
            lift = 0.024 + flare * math.sin(t * math.pi * 0.72) + 0.012 * (1.0 - t)
            pt = base + rad * lift
            if t < 0.76:
                hw = w_root * (1.0 - 0.08 * t)
                ht = 0.018 * (1.0 - 0.22 * t)
            else:
                tt = (t - 0.76) / 0.24
                hw = w_mid * (1.0 - (1.0 - tip_keep) * (tt ** 1.6))
                ht = 0.014 * (1.0 - 0.65 * (tt ** 1.5))
            spine.append((pt, max(hw, 0.012), max(ht, 0.004), rad))
        add_sculpted_ribbon(bm, uv_layer, col_layer, spine, vcol_rgb=vcol,
                            u_center=0.20 + 0.09 * (idx % 5), u_span=0.18, n_seg=8, crescent=0.10)


def smoothstep_f(e0: float, e1: float, x: float) -> float:
    t = max(0.0, min(1.0, (x - e0) / max(e1 - e0, 1e-6)))
    return t * t * (3.0 - 2.0 * t)


def add_cheek_side_locks(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    end_z: float = 0.84, curl_in: float = 0.032, width_scale: float = 1.0,
    curl_wave: float = 0.0, streak_right: bool = False,
) -> None:
    """雕刻左右贴颊修饰脸型的柔美鬓角发束（精准绕开脸颊与耳朵，内扣托衬出精致鹅蛋脸！）。"""
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    for side in (-1.0, 1.0):
        # 每侧 2 缕前后叠层鬓角：前缕修脸颊、后缕衔接侧发
        for layer_i, (th_base, y_off, w_mul, z_extra) in enumerate((
            (54.0, -0.014, 1.00,  0.00),
            (72.0,  0.012, 1.15, -0.02),
        )):
            vcol = VCOL_TRIM if (streak_right and side > 0 and layer_i == 0) else VCOL_HAIR
            spine = []
            n_steps = 10
            for s_i in range(n_steps):
                t = s_i / float(n_steps - 1)
                z = 1.36 * (1.0 - t) + (end_z + z_extra) * t
                # 绕脸颊自然外弧再温柔内扣
                th = math.radians(side * th_base)
                bulge = math.sin(t * math.pi * 0.78) * 0.042
                inward = (t ** 1.9) * curl_in
                wave_x = math.sin(t * math.pi * 2.5) * curl_wave * side
                # 贴头表面参考半径
                phi = math.asin(max(-0.92, min(0.92, (z - HEAD_CZ) / max(HEAD_RZ, 0.1))))
                ref = head_surface_point(th, phi)
                rad = mathutils.Vector((side * 0.82, -0.52, 0.12 * (1.0 - t))).normalized()
                if z >= 0.90:
                    x = ref.x + side * (0.034 + bulge - inward) + wave_x
                    y = ref.y + y_off - 0.016 * math.sin(t * math.pi)
                else:
                    # 下巴以下自由垂落略向内收，避开锁骨衣领
                    x = side * (0.246 + bulge * 0.5 - inward) + wave_x
                    y = -0.145 + y_off + 0.035 * max(0.0, (0.90 - z) / 0.20)
                hw = (0.050 * width_scale * w_mul) * (1.0 - 0.15 * t if t < 0.75 else (1.0 - 0.72 * ((t - 0.75) / 0.25) ** 1.4))
                ht = (0.022 * width_scale) * (1.0 - 0.20 * t if t < 0.75 else (1.0 - 0.68 * ((t - 0.75) / 0.25) ** 1.4))
                spine.append((mathutils.Vector((x, y, z)), max(hw, 0.008), max(ht, 0.004), rad))
            add_sculpted_ribbon(bm, uv_layer, col_layer, spine, vcol_rgb=vcol,
                                u_center=0.22 + 0.16 * layer_i, u_span=0.20, n_seg=8, crescent=0.22)


def add_long_back_curtain(
    bm: bmesh.types.BMesh, uv_layer, col_layer,
    end_z: float = 0.48, wave_amp: float = 0.028, flare_out: float = 0.065,
    n_locks: int = 9, front_drape: bool = True,
) -> None:
    """雕刻垂顺蓬松的波浪长发后背发幕 + 披肩两侧前垂发缕（安全位于双肩后方 y>=0.075，0% 穿袖穿领！）。"""
    # 后脑大发幕（从左耳后绕后脑到右耳后共 n_locks 缕饱满叠层宽发带）
    for i in range(n_locks):
        frac = i / float(max(n_locks - 1, 1))  # 0..1
        th_deg = -110.0 + 220.0 * frac         # -110° .. +110°? 注意 theta=0 是正前 -Y，正后是 ±180°！
        # 正确映射正后半圈：theta ∈ [98°, 262°]（180° = 正后 +Y！）
        th_deg = 96.0 + 168.0 * frac
        th = math.radians(th_deg)
        phase = i * 0.85
        spine = []
        n_steps = 12
        for s_i in range(n_steps):
            t = s_i / float(n_steps - 1)
            z = 1.32 * (1.0 - t) + (end_z + 0.025 * math.sin(i * 1.7)) * t
            # 上段贴头骨外侧，中下段自然向后外舒展避开翅膀与后背衣身
            r_xy = 0.285 + flare_out * (t ** 1.25) + wave_amp * math.sin(t * math.pi * 2.4 + phase) * smoothstep_f(0.15, 0.55, t)
            x = math.sin(th) * r_xy
            y = HEAD_CY - math.cos(th) * r_xy
            # 防止前侧发束在胸肩高度(z<0.86)插进手臂/泡泡袖：轻轻向后或向外托开！
            if z < 0.88 and y < 0.075:
                y = max(y, 0.075 + 0.03 * (0.88 - z))
            out_v = mathutils.Vector((math.sin(th), -math.cos(th), 0.15 * (1.0 - t))).normalized()
            hw = 0.074 * (1.0 + 0.12 * math.sin(t * math.pi) if t < 0.76 else (1.0 - 0.65 * ((t - 0.76) / 0.24) ** 1.4))
            ht = 0.026 * (1.0 if t < 0.76 else (1.0 - 0.65 * ((t - 0.76) / 0.24) ** 1.4))
            spine.append((mathutils.Vector((x, y, z)), max(hw, 0.012), max(ht, 0.005), out_v))
        add_sculpted_ribbon(bm, uv_layer, col_layer, spine, vcol_rgb=VCOL_HAIR,
                            u_center=0.14 + 0.06 * (i % 7), u_span=0.22, n_seg=8, crescent=0.18)

    if front_drape:
        # 两侧正面可见的温柔披肩长卷发（垂在脸侧外围 x≈±0.285..0.335，从正面立刻认出是温柔长发！）
        for side in (-1.0, 1.0):
            spine = []
            n_steps = 11
            for s_i in range(n_steps):
                t = s_i / float(n_steps - 1)
                z = 1.28 * (1.0 - t) + (end_z + 0.14) * t
                wave = wave_amp * 0.85 * math.sin(t * math.pi * 2.3 + (0.0 if side < 0 else 1.2)) * smoothstep_f(0.15, 0.5, t)
                x = side * (0.285 + 0.045 * math.sin(t * math.pi * 0.85)) + wave
                # 优雅落在脸侧偏后方 y≈-0.02..+0.04（既正面饱满可见，又绝不插进胸前领口蝴蝶结！）
                y = -0.055 + 0.085 * t + 0.014 * math.cos(t * math.pi * 2.0)
                out_v = mathutils.Vector((side * 0.85, -0.45, 0.10)).normalized()
                hw = 0.062 * (1.0 if t < 0.74 else (1.0 - 0.70 * ((t - 0.74) / 0.26) ** 1.5))
                ht = 0.024 * (1.0 if t < 0.74 else (1.0 - 0.68 * ((t - 0.74) / 0.26) ** 1.5))
                spine.append((mathutils.Vector((x, y, z)), max(hw, 0.010), max(ht, 0.005), out_v))
            add_sculpted_ribbon(bm, uv_layer, col_layer, spine, vcol_rgb=VCOL_HAIR,
                                u_center=0.32, u_span=0.20, n_seg=8, crescent=0.22)


def add_bob_back_curtain(bm: bmesh.types.BMesh, uv_layer, col_layer, end_z: float = 0.82, flare_tips: bool = False) -> None:
    """蓬松齐肩 C 字内扣（或俏皮微外翘）波波头后发束！"""
    n_locks = 11
    for i in range(n_locks):
        frac = i / float(n_locks - 1)
        th = math.radians(82.0 + 196.0 * frac)
        spine = []
        n_steps = 9
        for s_i in range(n_steps):
            t = s_i / float(n_steps - 1)
            z = 1.34 * (1.0 - t) + end_z * t
            # 中段蓬松饱满，发尾温柔 C 字内扣收拢（或外翘）
            poof = 0.055 * math.sin(t * math.pi * 0.88)
            curl = (0.032 * (t ** 2.4)) if flare_tips else (-0.036 * (t ** 2.2))
            r_xy = 0.272 + poof + curl
            x = math.sin(th) * r_xy
            y = HEAD_CY - math.cos(th) * r_xy
            out_v = mathutils.Vector((math.sin(th), -math.cos(th), 0.10)).normalized()
            hw = 0.068 * (1.0 if t < 0.76 else (1.0 - 0.65 * ((t - 0.76) / 0.24) ** 1.4))
            ht = 0.026 * (1.0 if t < 0.76 else (1.0 - 0.62 * ((t - 0.76) / 0.24) ** 1.4))
            spine.append((mathutils.Vector((x, y, z)), max(hw, 0.012), max(ht, 0.005), out_v))
        add_sculpted_ribbon(bm, uv_layer, col_layer, spine, vcol_rgb=VCOL_HAIR,
                            u_center=0.16 + 0.06 * (i % 6), u_span=0.22, n_seg=8, crescent=0.20)


# ==============================================================================
# 4. 10 款模块化 3D 假发母版生成与统一后处理（Subsurf + 3D AO + 弹簧绑骨）
# ==============================================================================

def finalize_and_export_wig(
    wig_name: str, bm: bmesh.types.BMesh, arm_obj: bpy.types.Object, lm: Dict[str, float],
    spring_tails: bool = True,
) -> bpy.types.Object:
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    mesh = bpy.data.meshes.new(f"Wig_{wig_name}")
    bm.to_mesh(mesh)
    bm.free()

    obj = bpy.data.objects.new(f"Wig_{wig_name}", mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    # 1 级 Catmull-Clark 细分：得到真正盲盒 PVC 丝滑发束与圆润蝴蝶结/帽檐！
    sub = obj.modifiers.new("Subsurf", "SUBSURF")
    sub.levels = 1
    sub.render_levels = 1
    bpy.ops.object.modifier_apply(modifier=sub.name)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # 烘焙发束接触 3D AO 至顶点色 Alpha（保持 R/G/B 3 区编码 100% 干净！）
    m = obj.data
    ca = m.color_attributes.active_color or m.color_attributes[0]
    m.color_attributes.active_color = ca
    verts = m.vertices
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    for poly in m.polygons:
        for li in poly.loop_indices:
            vi = m.loops[li].vertex_index
            co = verts[vi].co
            no = verts[vi].normal
            c = ca.data[li].color
            # 重新二值归一化 R/G/B 防 Subsurf 在区界处轻微插值脏色
            if c[2] >= c[0] and c[2] >= c[1]:
                rgb = VCOL_ACC
            elif c[1] >= c[0] and c[1] >= c[2]:
                rgb = VCOL_TRIM
            else:
                rgb = VCOL_HAIR

            ao = 1.0
            # 发束底面与贴头内侧自然加深，营造真实层次感！
            if no.z < -0.25:
                ao *= (1.0 - 0.22 * min(1.0, (-no.z - 0.25) / 0.75))
            rad = (co - hc).normalized()
            inward = max(0.0, -no.dot(rad))
            if inward > 0.20:
                ao *= (1.0 - 0.18 * inward)
            # 后颈处与长发中段微柔阴影
            if co.z < 0.88 and co.y > 0.05:
                ao *= 0.90
            ca.data[li].color = (rgb[0], rgb[1], rgb[2], max(0.62, min(1.0, ao)))

    # 绑定 HeroRig：Head + 长发/马尾平滑过渡 HairBack.1 / HairBack.2 二阶弹簧骨！
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_b1 = obj.vertex_groups.new(name="HairBack.1")
    vg_b2 = obj.vertex_groups.new(name="HairBack.2")
    neck_z = lm["neck_z"]
    sh_z = lm["shoulder_z"]
    for vi, v in enumerate(obj.data.vertices):
        co = v.co
        # 后背垂发或垂落马尾 (z < 0.88 且 y > 0.03 或 |x| > 0.26) 赋平滑弹簧权重
        if spring_tails and co.z < neck_z + 0.04 and (co.y > 0.03 or abs(co.x) > 0.265):
            if co.z > sh_z - 0.06:
                t = float(np.clip((neck_z + 0.04 - co.z) / max(neck_z + 0.04 - (sh_z - 0.06), 0.10), 0.0, 1.0))
                vg_h.add([vi], 1.0 - t, "REPLACE")
                vg_b1.add([vi], t, "REPLACE")
            else:
                t = float(np.clip(((sh_z - 0.06) - co.z) / 0.26, 0.0, 1.0))
                vg_b1.add([vi], 1.0 - t, "REPLACE")
                vg_b2.add([vi], t, "REPLACE")
        else:
            vg_h.add([vi], 1.0, "REPLACE")

    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    m.calc_loop_triangles()
    kb = hy3d.export_rigged_fbx(arm_obj, [obj], MODELS_DIR / f"wig_{wig_name}.fbx")
    print(f"🎀 [wig_{wig_name}.fbx] {len(m.loop_triangles)} tris ({kb} KB)")
    return obj


def build_wig_side_pony(arm_obj, lm) -> bpy.types.Object:
    """1. 招牌齐刘海侧低马尾 + 饼干发卡（apricot / milktea / denim / pink / wisteria）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.046, fluff_side=0.038, fluff_back=0.046, back_drop_phi=-1.18)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.85, curl_in=0.034)
    add_pill_hairclip(bm, uv, col, side=-1.0)

    # 招牌左后侧低马尾（从 x=-0.20, y=+0.09, z=0.92 蓬松探出到画面左侧，3 缕叠层饱满水滴发尾！）
    add_ellipsoid(bm, uv, col, (-0.215, 0.075, 0.905), (0.034, 0.030, 0.024), (0.2, 0.4, 0.3),
                  vcol_rgb=VCOL_ACC, uv_pt=(0.86, 0.50), nu=12, nv=7)
    for k_i, (dx, dy, dz_end, w_sc) in enumerate(((0.0, 0.0, 0.67, 1.05), (-0.038, -0.018, 0.71, 0.85), (0.025, 0.028, 0.70, 0.82))):
        spine = []
        for s_i in range(9):
            t = s_i / 8.0
            x = -0.215 + dx - 0.110 * math.sin(t * math.pi * 0.65) - 0.025 * (t ** 1.5)
            y = 0.075 + dy - 0.045 * math.sin(t * math.pi * 0.7) + 0.035 * t
            z = 0.905 * (1.0 - t) + dz_end * t
            hw = 0.056 * w_sc * (0.55 + 0.72 * math.sin(t * math.pi * 0.78)) * (1.0 - 0.75 * max(0.0, (t - 0.68) / 0.32) ** 1.4)
            ht = 0.030 * w_sc * (0.65 + 0.55 * math.sin(t * math.pi * 0.75)) * (1.0 - 0.72 * max(0.0, (t - 0.68) / 0.32) ** 1.4)
            spine.append((mathutils.Vector((x, y, z)), max(hw, 0.008), max(ht, 0.004), mathutils.Vector((-0.85, -0.45, 0.15)).normalized()))
        add_sculpted_ribbon(bm, uv, col, spine, vcol_rgb=VCOL_HAIR, u_center=0.28 + 0.10 * k_i, u_span=0.22, n_seg=8, crescent=0.14)
    return finalize_and_export_wig("side_pony", bm, arm_obj, lm, spring_tails=True)


def build_wig_long_wave(arm_obj, lm) -> bpy.types.Object:
    """2. 温柔波浪长发 + 挑染发束 + 侧发饰（milktea_long / ice_wave / honey_cascade / grape_gloss / lilac_streak / navy_curl / mint_hook）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.050, fluff_side=0.044, fluff_back=0.050, back_drop_phi=-1.16)
    add_nendoroid_bangs(bm, uv, col, style="airy", tip_z=1.154)
    add_cheek_side_locks(bm, uv, col, end_z=0.78, curl_in=0.022, curl_wave=0.014, streak_right=True)
    add_long_back_curtain(bm, uv, col, end_z=0.49, wave_amp=0.026, flare_out=0.068, n_locks=9, front_drape=True)
    # 两侧醒目可爱的 3D 蝴蝶结小发夹（稳稳贴在侧发最外表面，绝不埋进头发！）
    add_3d_hair_bow(bm, uv, col, (-0.252, -0.205, 1.242), (0.18, 0.42, -0.46), scale=0.95, with_tails=False, vcol_rgb=VCOL_ACC)
    add_3d_hair_bow(bm, uv, col, (+0.252, -0.205, 1.242), (0.18, -0.42, +0.46), scale=0.95, with_tails=False, vcol_rgb=VCOL_ACC)
    return finalize_and_export_wig("long_wave", bm, arm_obj, lm, spring_tails=True)


def build_wig_bob_short(arm_obj, lm) -> bpy.types.Object:
    """3. 蓬松内扣齐肩波波头 + 甜美侧发卡（caramel / sea_bob / coral_wings）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.052, fluff_side=0.046, fluff_back=0.052, back_drop_phi=-1.16)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.81, curl_in=0.046, width_scale=1.16)
    add_bob_back_curtain(bm, uv, col, end_z=0.81, flare_tips=False)
    add_pill_hairclip(bm, uv, col, side=-1.0)
    return finalize_and_export_wig("bob_short", bm, arm_obj, lm, spring_tails=False)


def build_wig_double_bun(arm_obj, lm) -> bpy.types.Object:
    """4. 软萌双丸子头 + 双蝴蝶结飘带（baguette / berry / sakura）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.046, fluff_side=0.038, fluff_back=0.044, back_drop_phi=-1.18)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.160)
    add_cheek_side_locks(bm, uv, col, end_z=0.85, curl_in=0.028, width_scale=0.86, curl_wave=0.015)

    for side in (-1.0, 1.0):
        # 饱满螺旋编纹高双丸子（非光秃圆球！）
        add_ellipsoid(bm, uv, col, (side * 0.228, -0.005, 1.402), (0.105, 0.095, 0.098),
                      (0.0, side * 0.25, 0.0), vcol_rgb=VCOL_HAIR, uv_pt=(0.35, 0.62),
                      nu=18, nv=10, swirl_lobes=5, swirl_amp=0.075)
        # 丸子底部的精致 3D 蝴蝶结 + 垂落飘带
        add_3d_hair_bow(bm, uv, col, (side * 0.252, -0.072, 1.320), (0.18, -side * 0.45, -side * 0.35),
                        scale=0.88, with_tails=True, vcol_rgb=VCOL_ACC)
    return finalize_and_export_wig("double_bun", bm, arm_obj, lm, spring_tails=False)


def build_wig_twin_tails(arm_obj, lm) -> bpy.types.Object:
    """5. 蓬松螺旋长双马尾 + 双蝴蝶结（cream_twins / cafe_tails / coral / matcha）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.048, fluff_side=0.038, fluff_back=0.046, back_drop_phi=-1.18)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.86, curl_in=0.028, width_scale=0.88)

    for side in (-1.0, 1.0):
        # 扎发大蝴蝶结（位于两侧高马尾根部，正面辨识度拉满！）
        add_3d_hair_bow(bm, uv, col, (side * 0.268, -0.045, 1.255), (0.12, -side * 0.55, -side * 0.28),
                        scale=0.95, with_tails=True, vcol_rgb=VCOL_ACC)
        # 每侧 3 缕交织饱满螺旋长双马尾，优雅甩在双臂外后侧（绝对不穿手臂！）
        for k_i, (ph, rad_mul, z_end) in enumerate(((0.0, 1.05, 0.50), (2.1, 0.85, 0.56), (4.2, 0.82, 0.58))):
            spine = []
            for s_i in range(13):
                t = s_i / 12.0
                ang = t * math.pi * 3.0 + ph
                spiral_r = 0.028 * math.sin(t * math.pi * 0.90)
                x = side * (0.282 + 0.115 * math.sin(t * math.pi * 0.62) + 0.025 * t) + math.cos(ang) * spiral_r
                y = 0.010 + 0.085 * t + math.sin(ang) * spiral_r
                z = 1.255 * (1.0 - t) + z_end * t + 0.042 * math.sin(t * math.pi * 0.55) * (1.0 - t)
                hw = 0.052 * rad_mul * (0.65 + 0.50 * math.sin(t * math.pi * 0.8)) * (1.0 - 0.72 * max(0.0, (t - 0.74) / 0.26) ** 1.4)
                ht = 0.028 * rad_mul * (0.70 + 0.40 * math.sin(t * math.pi * 0.8)) * (1.0 - 0.70 * max(0.0, (t - 0.74) / 0.26) ** 1.4)
                out_v = mathutils.Vector((side * 0.88, -0.35, 0.20)).normalized()
                spine.append((mathutils.Vector((x, y, z)), max(hw, 0.010), max(ht, 0.005), out_v))
            add_sculpted_ribbon(bm, uv, col, spine, vcol_rgb=VCOL_HAIR, u_center=0.18 + 0.16 * k_i, u_span=0.22, n_seg=8, crescent=0.15)
    return finalize_and_export_wig("twin_tails", bm, arm_obj, lm, spring_tails=True)


def build_wig_high_bun(arm_obj, lm) -> bpy.types.Object:
    """6. 优雅皇室高丸子盘发 + 珠链蝴蝶结（ink / jewel / peach_bun / glacier）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.042, fluff_side=0.036, fluff_back=0.042, back_drop_phi=-1.18)
    add_nendoroid_bangs(bm, uv, col, style="wispy", tip_z=1.162)
    add_cheek_side_locks(bm, uv, col, end_z=0.84, curl_in=0.030, width_scale=0.80, curl_wave=0.016)

    # 饱满高耸皇室螺旋大丸子（略微前倾抬高，正面饱满华贵！）
    add_ellipsoid(bm, uv, col, (0.0, -0.020, 1.535), (0.122, 0.110, 0.102),
                  (0.16, 0.0, 0.0), vcol_rgb=VCOL_HAIR, uv_pt=(0.35, 0.62),
                  nu=20, nv=10, swirl_lobes=6, swirl_amp=0.070)
    # 围绕丸子前上方清晰闪耀的 3D 珍珠链环（G 区金色/珍珠色）
    for i in range(12):
        ang = 2.0 * math.pi * (i / 12.0)
        px = math.sin(ang) * 0.118
        py = -0.020 - math.cos(ang) * 0.110
        pz = 1.480 + 0.022 * math.cos(ang)
        add_ellipsoid(bm, uv, col, (px, py, pz), (0.019, 0.019, 0.019),
                      vcol_rgb=VCOL_TRIM, uv_pt=(0.86, 0.50), nu=8, nv=6)
    # 丸子正前方醒目闪亮的 3D 蝴蝶结（B 区撞色，正视角完整清晰！）
    add_3d_hair_bow(bm, uv, col, (0.0, -0.132, 1.472), (0.28, 0.0, 0.0), scale=1.32, with_tails=False, vcol_rgb=VCOL_ACC)
    return finalize_and_export_wig("high_bun", bm, arm_obj, lm, spring_tails=False)


def build_wig_beret_bob(arm_obj, lm) -> bpy.types.Object:
    """7. 日系法式画家贝雷帽短发 + 枫叶徽章（maple_beret）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.044, fluff_side=0.042, fluff_back=0.046, back_drop_phi=-1.16)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.82, curl_in=0.036, width_scale=1.12)
    add_bob_back_curtain(bm, uv, col, end_z=0.82, flare_tips=True)

    # 歪戴蓬松 3D 法式画家贝雷帽（G 区暖秋枫叶橙红！倾斜 -15° 超俏皮！）
    b_rot = (0.14, -0.26, -0.12)
    b_ctr = mathutils.Vector((-0.038, 0.002, 1.438))
    add_ellipsoid(bm, uv, col, tuple(b_ctr), (0.310, 0.286, 0.114), b_rot,
                  vcol_rgb=VCOL_TRIM, uv_pt=(0.86, 0.50), nu=24, nv=12)
    # 贝雷帽顶部小蒂
    rot_m = mathutils.Euler(b_rot, "XYZ").to_matrix()
    stem_p = b_ctr + rot_m @ mathutils.Vector((0.0, 0.0, 0.120))
    add_ellipsoid(bm, uv, col, tuple(stem_p), (0.020, 0.020, 0.034), b_rot,
                  vcol_rgb=VCOL_TRIM, uv_pt=(0.86, 0.50), nu=10, nv=6)
    # 贝雷帽前外表面精致立体小枫叶徽章（清晰浮于帽面之上！）
    badge_p = b_ctr + rot_m @ mathutils.Vector((-0.165, -0.242, -0.002))
    for ang_d in (-52, 0, 52):
        l_rot = (rot_m @ mathutils.Euler((0.20, 0.30, math.radians(ang_d)), "XYZ").to_matrix()).to_euler("XYZ")
        add_ellipsoid(bm, uv, col, tuple(badge_p), (0.022, 0.015, 0.056), tuple(l_rot),
                      vcol_rgb=VCOL_ACC, uv_pt=(0.86, 0.50), nu=8, nv=6)
    return finalize_and_export_wig("beret_bob", bm, arm_obj, lm, spring_tails=False)


def build_wig_princess_bow(arm_obj, lm) -> bpy.types.Object:
    """8. 公主头顶大蝴蝶结长卷发（sakura_bow）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.050, fluff_side=0.044, fluff_back=0.050, back_drop_phi=-1.16)
    add_nendoroid_bangs(bm, uv, col, style="blunt", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.79, curl_in=0.025, curl_wave=0.014)
    add_long_back_curtain(bm, uv, col, end_z=0.50, wave_amp=0.028, flare_out=0.068, n_locks=9, front_drape=True)
    # 头顶标志性超大饱满公主丝带蝴蝶结（B 区浓郁玫瑰粉红！）
    add_3d_hair_bow(bm, uv, col, (0.0, -0.042, 1.495), (0.28, 0.0, 0.0), scale=2.25, with_tails=False, vcol_rgb=VCOL_ACC)
    return finalize_and_export_wig("princess_bow", bm, arm_obj, lm, spring_tails=True)


def build_wig_flower_crown(arm_obj, lm) -> bpy.types.Object:
    """9. 森系编发小花皇冠长卷发（tea_crown）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.050, fluff_side=0.044, fluff_back=0.050, back_drop_phi=-1.16)
    add_nendoroid_bangs(bm, uv, col, style="airy", tip_z=1.156)
    add_cheek_side_locks(bm, uv, col, end_z=0.78, curl_in=0.022, curl_wave=0.016)
    add_long_back_curtain(bm, uv, col, end_z=0.49, wave_amp=0.030, flare_out=0.068, n_locks=9, front_drape=True)

    # 清晰浮于发冠外侧的 3D 森林小花花环（7 朵饱满 5 瓣奶油雏菊 + 暖金花蕊，正面清晰绝不被头发淹没！）
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    for i in range(7):
        th = math.radians(-58.0 + 19.3 * i)
        phi = math.radians(44.0 - 8.0 * abs(i - 3) / 3.0)
        p = head_surface_point(th, phi)
        rad = (p - hc).normalized()
        fc = p + rad * 0.078
        # 花蕊（G 区暖金）
        add_ellipsoid(bm, uv, col, tuple(fc + rad * 0.012), (0.016, 0.016, 0.016),
                      vcol_rgb=VCOL_TRIM, uv_pt=(0.86, 0.50), nu=8, nv=6)
        # 5 片饱满奶油花瓣（B 区象牙白）
        up = mathutils.Vector((0.0, 0.0, 1.0))
        t1 = rad.cross(up)
        if t1.length < 1e-4:
            t1 = mathutils.Vector((1.0, 0.0, 0.0))
        t1.normalize()
        t2 = rad.cross(t1).normalized()
        for p_i in range(5):
            a = 2.0 * math.pi * (p_i / 5.0)
            pet_c = fc + (t1 * math.cos(a) + t2 * math.sin(a)) * 0.024
            add_ellipsoid(bm, uv, col, tuple(pet_c), (0.020, 0.020, 0.014),
                          vcol_rgb=VCOL_ACC, uv_pt=(0.86, 0.50), nu=8, nv=6)
    return finalize_and_export_wig("flower_crown", bm, arm_obj, lm, spring_tails=True)


def build_wig_tennis_pony(arm_obj, lm) -> bpy.types.Object:
    """10. 活力高马尾 + 运动遮阳帽（tennis_pony）。"""
    bm, uv, col = _new_wig_bmesh()
    add_hair_dome_cap(bm, uv, col, fluff_top=0.044, fluff_side=0.036, fluff_back=0.044, back_drop_phi=-1.18)
    add_nendoroid_bangs(bm, uv, col, style="wispy", tip_z=1.158)
    add_cheek_side_locks(bm, uv, col, end_z=0.86, curl_in=0.026, width_scale=0.86)

    # 3D 运动遮阳帽头箍 + 饱满弯弧帽檐（G 区清爽奶油白！）
    hc = mathutils.Vector((HEAD_CX, HEAD_CY, HEAD_CZ))
    band_spine = []
    for i in range(17):
        th = math.radians(-115.0 + 230.0 * (i / 16.0))
        phi = math.radians(34.0 + 10.0 * math.cos(th))
        p = head_surface_point(th, phi)
        rad = (p - hc).normalized()
        band_spine.append((p + rad * 0.054, 0.046, 0.018, rad))
    add_sculpted_ribbon(bm, uv, col, band_spine, vcol_rgb=VCOL_TRIM, u_center=0.86, u_span=0.08, n_seg=8, crescent=0.08)

    # 饱满弧形运动遮阳帽檐（微微上扬绝不挡脸，辨识度 100%！）
    brim_pts = []
    for i in range(11):
        frac = (i / 10.0) * 2.0 - 1.0
        th = math.radians(frac * 56.0)
        x = math.sin(th) * 0.298
        y = -0.258 - 0.132 * math.cos(th * 1.42)
        z = 1.328 + 0.036 * (1.0 - frac * frac)
        hw = 0.066 * (1.0 - 0.30 * frac * frac)
        brim_pts.append((mathutils.Vector((x, y, z)), hw, 0.014, mathutils.Vector((0.0, -0.35, 0.94)).normalized()))
    add_sculpted_ribbon(bm, uv, col, brim_pts, vcol_rgb=VCOL_TRIM, u_center=0.86, u_span=0.08, n_seg=8, crescent=0.05)

    # 活力高甩偏侧大马尾（略微向外舒展至 x≈-0.36，正面一眼可见元气高马尾与蝴蝶结！）
    add_3d_hair_bow(bm, uv, col, (-0.18, 0.16, 1.40), (-0.18, 0.55, 0.20), scale=1.05, with_tails=False, vcol_rgb=VCOL_ACC)
    for k_i, (dx, dz_end, w_sc) in enumerate(((0.0, 0.68, 1.12), (-0.05, 0.74, 0.90), (0.04, 0.72, 0.86))):
        spine = []
        for s_i in range(12):
            t = s_i / 11.0
            x = -0.15 + dx - 0.285 * math.sin(t * math.pi * 0.64) - 0.075 * t
            y = 0.14 + 0.125 * math.sin(t * math.pi * 0.55) - 0.03 * (t ** 2)
            z = 1.40 * (1.0 - t) + dz_end * t + 0.145 * math.sin(t * math.pi * 0.72) * (1.0 - 0.42 * t)
            hw = 0.064 * w_sc * (0.55 + 0.70 * math.sin(t * math.pi * 0.75)) * (1.0 - 0.75 * max(0.0, (t - 0.72) / 0.28) ** 1.4)
            ht = 0.032 * w_sc * (0.60 + 0.50 * math.sin(t * math.pi * 0.75)) * (1.0 - 0.72 * max(0.0, (t - 0.72) / 0.28) ** 1.4)
            spine.append((mathutils.Vector((x, y, z)), max(hw, 0.010), max(ht, 0.005), mathutils.Vector((-0.80, 0.45, 0.30)).normalized()))
        add_sculpted_ribbon(bm, uv, col, spine, vcol_rgb=VCOL_HAIR, u_center=0.22 + 0.14 * k_i, u_span=0.22, n_seg=8, crescent=0.14)
    return finalize_and_export_wig("tennis_pony", bm, arm_obj, lm, spring_tails=True)


def main() -> None:
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    generate_face_textures()
    generate_wig_anime_texture()

    # 构建素脸头雕
    bpy.ops.wm.read_factory_settings(use_empty=True)
    arm_obj = hy3d.create_standard_hero_armature(lm)
    build_hero_head_base(arm_obj)

    # 逐款构建 10 款模块化 3D 假发母版
    builders = [
        build_wig_side_pony,
        build_wig_long_wave,
        build_wig_bob_short,
        build_wig_double_bun,
        build_wig_twin_tails,
        build_wig_high_bun,
        build_wig_beret_bob,
        build_wig_princess_bow,
        build_wig_flower_crown,
        build_wig_tennis_pony,
    ]
    for fn in builders:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        arm = hy3d.create_standard_hero_armature(lm)
        fn(arm, lm)

    print("🎉 方案 A 全部资产完成：1 颗统一高颜值素脸头雕 + 2 套高清面部贴图 + 10 款 3D 可染色假发母版！")


if __name__ == "__main__":
    main()
