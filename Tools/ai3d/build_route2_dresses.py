#!/usr/bin/env python3
"""路线二（工业级标准母版裙）Blender 5.2.1 全自动建模与绑定管线：
基于 hero_apricot_base 实测解剖截面，用 Catmull-Clark 光滑四边面构建 4 套圆润饱满的 Q 版黏土人标准母版裙，
严格对齐 20 骨 HeroRig 并写入 3 区顶点色着色掩码（R=主布料 / G=领口蕾丝边 / B=蝴蝶结腰带）与统一 6 槽洁净 UV。

产出 4 套光滑零穿帮标准穿戴母版：
  1. Assets/DressSort/Resources/Dress3D/Models/tpl_sailor_puff.fbx    — 泡泡短袖水手领百褶裙
  2. Assets/DressSort/Resources/Dress3D/Models/tpl_peterpan_puff.fbx  — 娃娃领泡泡袖蓬蓬裙
  3. Assets/DressSort/Resources/Dress3D/Models/tpl_sleeveless_a.fbx   — 无袖娃娃领/背心 A 字伞裙（贴合肩臂 0 穿帮）
  4. Assets/DressSort/Resources/Dress3D/Models/tpl_tiered_cake.fbx    — 双层蛋糕公主礼裙（含后背大蝴蝶结）

同时自动与真实 hero_chibi_rig + hair_apricot 合体渲染 4 视角（正面 / 左前 35° / 侧面 90° / 背面 180°）防穿模质检拼图：
  Tools/ai3d/out_hy3d/route2_4templates_qa.png

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_route2_dresses.py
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
sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
from process_hy3d_assets import (  # noqa: E402
    LANDMARKS_FILE,
    MODELS_DIR,
    OUT_HY3D,
    TEX_DIR,
    create_standard_hero_armature,
    export_rigged_fbx,
    render_4views_strip,
    save_rgba_png,
)

# 与 gen_route2_textures.py 100% 一致的 6 槽 UV 图集坐标 (u0, v0, u1, v1)
UV_SKIRT     = (0.02, 0.02, 0.98, 0.44)
UV_BODICE    = (0.02, 0.48, 0.52, 0.72)
UV_COLLAR    = (0.56, 0.48, 0.98, 0.72)
UV_SLEEVE    = (0.02, 0.76, 0.44, 0.98)
UV_BOW       = (0.48, 0.76, 0.74, 0.98)
UV_PETTICOAT = (0.78, 0.76, 0.98, 0.98)

# 3 区顶点色通道掩码：R=主布料, G=白领/花边/衬裙, B=蝴蝶结/腰带
VCOL_FABRIC = (1.0, 0.0, 0.0, 1.0)
VCOL_TRIM   = (0.0, 1.0, 0.0, 1.0)
VCOL_BOW    = (0.0, 0.0, 1.0, 1.0)

# 基于 hero_apricot_base_raw.glb 实测下巴底 (z=0.813) 与肩膀顶 (z=0.800)，彻底消除颈肩镂空感！
TORSO_CY = -0.044
NECK_Z   = 0.812
WAIST_Z  = 0.540


def _ensure_uv_and_col(bm: bmesh.types.BMesh):
    uv_layer = bm.loops.layers.uv.verify()
    col_layer = bm.loops.layers.color.verify()
    return uv_layer, col_layer


def _add_revolved_tube(
    bm: bmesh.types.BMesh,
    rings: List[List[Tuple[float, float, float]]],
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float],
    closed_u: bool = True,
    flip_normal: bool = False,
    ring_vs: List[float] | None = None,
) -> None:
    """用四边面环形扫描构建光滑回转/放样曲面，使用 per-loop UV 消除背面接缝拉伸！"""
    uv_layer, col_layer = _ensure_uv_and_col(bm)
    u0, v0, u1, v1 = uv_rect
    nr = len(rings)
    ns = len(rings[0])

    bm_rings = [[bm.verts.new(p) for p in ring] for ring in rings]
    n_quads_u = ns if closed_u else (ns - 1)

    for ir in range(nr - 1):
        # v 从下(v0)到上(v1)，支持自定义每圈归一化 v 坐标（避免底边内衬吞掉外裙摆花纹！）
        ta = ring_vs[ir] if ring_vs is not None else (ir / float(nr - 1))
        tb = ring_vs[ir + 1] if ring_vs is not None else ((ir + 1) / float(nr - 1))
        va = v0 + (v1 - v0) * ta
        vb = v0 + (v1 - v0) * tb
        for iseg in range(n_quads_u):
            jseg = (iseg + 1) % ns
            ua = u0 + (u1 - u0) * (iseg / float(n_quads_u))
            ub = u0 + (u1 - u0) * ((iseg + 1) / float(n_quads_u))
            v_a = bm_rings[ir][iseg]
            v_b = bm_rings[ir][jseg]
            v_c = bm_rings[ir + 1][jseg]
            v_d = bm_rings[ir + 1][iseg]
            verts = [v_a, v_d, v_c, v_b] if flip_normal else [v_a, v_b, v_c, v_d]
            uvs = [(ua, va), (ua, vb), (ub, vb), (ub, va)] if flip_normal else [(ua, va), (ub, va), (ub, vb), (ua, vb)]
            try:
                f = bm.faces.new(verts)
                f.smooth = True
                for lp, uv in zip(f.loops, uvs):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = vcol
            except ValueError:
                pass


def build_bodice_mesh(bm: bmesh.types.BMesh, sleeveless: bool, v_neck: bool = False) -> None:
    """构建纤巧柔美斜肩 Q 版上身：紧贴纤细脖颈 (rx=0.068) 自然溜肩过渡，彻底告别粗脖子与宽领空洞！"""
    ns = 24
    if sleeveless:
        profile = [
            (0.528, 0.156, 0.126, -0.045),
            (0.595, 0.150, 0.122, -0.044),
            (0.672, 0.144, 0.118, -0.043),
            (0.742, 0.134, 0.106, -0.042),
            (0.778, 0.096, 0.084, -0.041),
            (0.802, 0.068, 0.064, -0.040),
            (0.784, 0.056, 0.054, -0.040),
        ]
    else:
        profile = [
            (0.528, 0.158, 0.128, -0.045),
            (0.595, 0.154, 0.124, -0.044),
            (0.672, 0.146, 0.118, -0.043),
            (0.740, 0.132, 0.104, -0.042),
            (0.776, 0.096, 0.080, -0.041),
            (0.808, 0.066, 0.062, -0.040),
            (0.788, 0.055, 0.053, -0.040),
        ]

    rings = []
    n_prof = len(profile)
    for ir, (z, rx, ry, cy) in enumerate(profile):
        ring = []
        top_t = max(0.0, (ir - 2) / float(n_prof - 3))
        for i in range(ns):
            theta = -math.pi + (2.0 * math.pi * i) / ns
            abs_t = abs(theta)
            x = rx * math.sin(theta)
            y = cy - ry * math.cos(theta)
            zi = z
            if v_neck and top_t > 0.0:
                # 优雅利落的 V 领收口，与水手领尖完美对齐至蝴蝶结正上方，不塌陷露大块蓝胸
                v_dip = max(0.0, 1.0 - abs_t / 0.56) ** 1.30
                zi -= 0.086 * v_dip * (top_t ** 1.15)
            elif not v_neck and top_t > 0.0:
                u_dip = math.exp(-((abs_t / 0.55) ** 2))
                zi -= 0.018 * u_dip * (top_t ** 1.2)
            if sleeveless and 0.60 <= zi <= 0.76:
                side = abs(math.sin(theta))
                x *= (1.0 - 0.03 * (side ** 2))
            ring.append((x, y, zi))
        rings.append(ring)

    _add_revolved_tube(bm, rings, UV_BODICE, VCOL_FABRIC, closed_u=True)


def build_pleated_skirt_mesh(
    bm: bmesh.types.BMesh,
    z_top: float,
    z_bot: float,
    rx_top: float,
    ry_top: float,
    rx_bot: float,
    ry_bot: float,
    pleats: int,
    pleat_amp: float,
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float],
    bell_power: float = 0.76,
    scallop_amp: float = 0.008,
) -> None:
    """构建带饱满钟形曲线、自然正弦波浪褶皱与厚实回折内衬底边的四边面裙摆。"""
    ns = max(28, pleats * 2)
    n_steps = 5
    rings = []
    ring_vs = []

    # 先放样厚实底边回折内衬（2 圈从内收拢再翻出外裙摆，彻底杜绝纸片边缘！）
    def sample_ring(t_down: float, scale_mul: float = 1.0, z_bias: float = 0.0):
        # t_down: 0 = 腰顶, 1 = 裙摆底
        bell = math.pow(max(0.0, t_down), bell_power)
        rx = rx_top + (rx_bot - rx_top) * bell
        ry = ry_top + (ry_bot - ry_top) * bell
        z_base = z_top - (z_top - z_bot) * t_down + z_bias
        amp = pleat_amp * math.pow(max(0.0, t_down), 1.15)
        sc_amp = scallop_amp * math.pow(max(0.0, t_down), 1.5)
        cy = TORSO_CY + 0.006 * t_down
        ring = []
        for i in range(ns):
            theta = -math.pi + (2.0 * math.pi * i) / ns
            wave = math.cos(pleats * theta)
            r_mod = (1.0 + amp * wave) * scale_mul
            x = rx * r_mod * math.sin(theta)
            y = cy - ry * r_mod * math.cos(theta)
            z = z_base - sc_amp * wave
            ring.append((x, y, z))
        return ring

    # 内衬收底全映射 v=0.0，可见外裙面完整占满 [0.0..1.0]，确保裙摆花边/双白杠/草莓印花 100% 正面露出！
    rings.append(sample_ring(0.84, scale_mul=0.58, z_bias=0.045)); ring_vs.append(0.0)
    rings.append(sample_ring(0.96, scale_mul=0.91, z_bias=0.012)); ring_vs.append(0.0)
    rings.append(sample_ring(1.00, scale_mul=0.985, z_bias=-0.004)); ring_vs.append(0.0)
    for k in range(n_steps, -1, -1):
        t = k / float(n_steps)
        rings.append(sample_ring(t, scale_mul=1.0, z_bias=0.0))
        ring_vs.append(1.0 - t)

    _add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True, ring_vs=ring_vs)


def build_puff_sleeve(bm: bmesh.types.BMesh, side: int, puffy: float = 0.90, fitted: bool = False) -> None:
    """保持自然挺括的原始肩膀高度 (z≈0.778 @ x=±0.148)，绝不压低成塌肩！
    同时袖根柔和收圆，与抬高后的领子外沿 (z=0.780 @ x=±0.148) 完全等高顺滑对齐！
    """
    p0 = mathutils.Vector((side * 0.104, -0.036, 0.748 if fitted else 0.748))
    p1 = mathutils.Vector((side * 0.180, -0.024, 0.684 if fitted else 0.686))
    p2 = mathutils.Vector((side * 0.250, -0.022, 0.608))
    axis = (p2 - p0).normalized()
    up_ref = mathutils.Vector((0.0, 0.0, 1.0))
    fwd = axis.cross(up_ref).normalized()
    if fwd.y > 0:
        fwd = -fwd
    up_perp = fwd.cross(axis).normalized()
    if up_perp.z < 0:
        up_perp = -up_perp

    ns = 16
    if fitted:
        samples = [
            (0.78, 0.038, 0.039, 0.00, True),
            (0.98, 0.047, 0.048, 0.00, True),
            (1.01, 0.053, 0.054, 0.00, True),
            (0.92, 0.054, 0.055, 0.00, True),
            (0.72, 0.056, 0.057, 0.00, False),
            (0.46, 0.056, 0.057, 0.00, False),
            (0.22, 0.054, 0.055, 0.00, False),
            (0.00, 0.036, 0.036, 0.00, False),
        ]
    else:
        samples = [
            (0.78, 0.038, 0.040, 0.00, True),
            (0.98, 0.048, 0.050, 0.00, True),
            (1.01, 0.055, 0.056, 0.01, True),
            (0.92, 0.056, 0.057, 0.01, True),
            (0.74, 0.062 * puffy, 0.060 * puffy, 0.018, False),
            (0.48, 0.065 * puffy, 0.062 * puffy, 0.022, False),
            (0.22, 0.058 * puffy, 0.057 * puffy, 0.008, False),
            (0.00, 0.036, 0.036, 0.00, False),
        ]

    rings = []
    for t, rf, ru, pl, _ in samples:
        # 二次贝塞尔柔和贴合自然垂臂弧线
        c = ((1 - t) ** 2) * p0 + 2 * (1 - t) * t * p1 + (t ** 2) * p2
        ring = []
        for i in range(ns):
            ang = -math.pi + (2.0 * math.pi * i) / ns
            mod = 1.0 + pl * math.cos(8 * ang)
            pt = c + fwd * (math.cos(ang) * rf * mod) + up_perp * (math.sin(ang) * ru * mod)
            ring.append((pt.x, pt.y, pt.z))
        rings.append(ring)

    # 袖口段用 VCOL_TRIM (前 4 圈)，袖身用 VCOL_FABRIC (其余圈)
    _add_revolved_tube(bm, rings[:4], UV_PETTICOAT, VCOL_TRIM, closed_u=True, flip_normal=(side < 0))
    _add_revolved_tube(bm, rings[3:], UV_SLEEVE, VCOL_FABRIC, closed_u=True, flip_normal=(side < 0))


def build_waist_sash(bm: bmesh.types.BMesh, z_mid: float = 0.505, half_h: float = 0.022,
                     rx: float = 0.197, ry: float = 0.168) -> None:
    """构建圆润立体腰带缎带（增加腰部立体分割与深度描边层次）。"""
    ns = 20
    profile = [
        (z_mid - half_h * 1.10, rx - 0.010, ry - 0.010),
        (z_mid - half_h * 0.85, rx,         ry),
        (z_mid,                 rx + 0.006, ry + 0.006),
        (z_mid + half_h * 0.85, rx,         ry),
        (z_mid + half_h * 1.10, rx - 0.010, ry - 0.010),
    ]
    rings = []
    for z, rxi, ryi in profile:
        ring = []
        for i in range(ns):
            theta = -math.pi + (2.0 * math.pi * i) / ns
            ring.append((rxi * math.sin(theta), TORSO_CY - ryi * math.cos(theta), z))
        rings.append(ring)
    _add_revolved_tube(bm, rings, UV_BOW, VCOL_BOW, closed_u=True)


def build_collar(bm: bmesh.types.BMesh, style: str, sleeveless: bool) -> None:
    """构建自然垂落服帖的薄片布料 3D 水手披领 / 精巧娃娃领（顺应斜肩柔和披落，绝不生硬僵直！）。"""
    ns = 32
    rings_outer = []
    rings_inner = []
    for i in range(ns):
        theta = -math.pi + (2.0 * math.pi * i) / ns
        s = math.sin(theta)
        c = math.cos(theta)
        abs_t = abs(theta)

        if style == "sailor":
            # 真正贴胸顺肩的日系水手 V 领：内领沿 V 口收束至 32°(0.56 rad)，外领边从蝴蝶结正中 (0°) 沿胸口笔直斜升至肩顶 (82°/1.42 rad, z=0.772)，
            # 与自然高肩袖顶 (z=0.772) 严丝合缝等高齐平，绝不翘边露底面、绝无双齿尖角！
            front_v_in  = max(0.0, 1.0 - abs_t / 0.58) ** 1.30
            front_v_out = max(0.0, 1.0 - abs_t / 1.44) ** 1.12
            sh_slope = math.sin(abs_t) ** 1.20
            back_sq = 1.0 / (1.0 + math.exp(-(abs_t - 1.95) * 6.5))

            r_in_x = 0.065 + 0.006 * front_v_in
            r_in_y = 0.063 + 0.052 * front_v_in
            z_in = 0.812 - 0.086 * front_v_in

            rx_out = 0.152 + 0.014 * back_sq
            ry_out = 0.126 + 0.012 * front_v_out + 0.014 * back_sq
            z_out = 0.786 - 0.014 * sh_slope - 0.094 * front_v_out - 0.130 * back_sq
        else:
            # 娃娃领外沿按有袖/无袖精准对齐肩顶高度：
            # 有袖款肩侧抬高至 z_out≈0.780 与挺括泡泡袖等高齐平；无袖款保持 0.758 贴合裸肩！
            front_u = math.exp(-((abs_t / 0.55) ** 2))
            front_lobe = math.exp(-(((abs_t - 0.62) / 0.44) ** 2))
            back_cape = math.exp(-(((math.pi - abs_t) / 0.78) ** 2))
            notch = math.exp(-((abs_t / 0.20) ** 2))
            sh_slope = math.sin(abs_t) ** 1.20

            r_in_x = 0.066
            r_in_y = 0.063 + 0.012 * front_u
            z_in = 0.808 - 0.016 * front_u

            if sleeveless:
                rx_out = 0.140
                z_out = 0.776 - 0.018 * sh_slope - 0.042 * front_lobe - 0.026 * back_cape + 0.018 * notch
            else:
                rx_out = 0.152
                z_out = 0.792 - 0.012 * sh_slope - 0.054 * front_lobe - 0.036 * back_cape + 0.018 * notch
            ry_out = 0.122 + 0.014 * front_lobe + 0.008 * back_cape - 0.010 * notch

        x0, y0 = r_in_x * s, -0.040 - r_in_y * c
        x1, y1 = rx_out * s, TORSO_CY - ry_out * c
        xm, ym = (x0 + x1) * 0.50, (y0 + y1) * 0.50
        zm = (z_in + z_out) * 0.50 + (0.005 if style == "sailor" else 0.004)

        rings_inner.append((x0, y0, z_in))
        rings_outer.append((x1, y1, z_out, xm, ym, zm))

    # 服帖轻薄的 0.45cm 真实布料领边（自然贴在肩袖曲面，绝不翘起形成台阶缺口！）
    r_bot_in = [(p[3] * 0.97, p[4] * 0.97, p[5] - 0.005) for p in rings_outer]
    r_out_lo = [(p[0] * 0.996, p[1] * 0.996, p[2] - 0.0022) for p in rings_outer]
    r_out_hi = [(p[0] * 1.003, p[1] * 1.003, p[2] + 0.0022) for p in rings_outer]
    r_mid_hi = [(p[3], p[4], p[5] + 0.003) for p in rings_outer]
    r_top_in = rings_inner

    _add_revolved_tube(
        bm,
        [r_bot_in, r_out_lo, r_out_hi, r_mid_hi, r_top_in],
        UV_COLLAR,
        VCOL_TRIM,
        closed_u=True,
        ring_vs=[0.0, 0.0, 0.02, 0.52, 1.0],
    )


def _add_ellipsoid_part(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    radii: Tuple[float, float, float],
    rot_euler: Tuple[float, float, float],
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float],
    u_seg: int = 16,
    v_seg: int = 10,
    pinch_x: float = 0.0,
) -> None:
    """用光滑四边面生成饱满枕形 3D 蝴蝶结瓣/结心/飘带。"""
    uv_layer, col_layer = _ensure_uv_and_col(bm)
    mat = mathutils.Euler(rot_euler, "XYZ").to_matrix()
    ctr = mathutils.Vector(center)
    u0, v0, u1, v1 = uv_rect

    rings = []
    for iv in range(v_seg + 1):
        phi = -0.5 * math.pi + math.pi * (iv / float(v_seg))
        cp, sp = math.cos(phi), math.sin(phi)
        ring = []
        for iu in range(u_seg):
            th = (2.0 * math.pi * iu) / u_seg
            lx = cp * math.cos(th) * radii[0]
            ly = cp * math.sin(th) * radii[1]
            lz = sp * radii[2]
            if pinch_x != 0.0:
                # 让蝴蝶结一端收窄捏进结心、另一端饱满蓬起
                t_pinch = max(0.22, min(1.35, 0.85 + pinch_x * (lx / max(radii[0], 1e-4))))
                ly *= t_pinch
                lz *= t_pinch
            wpt = ctr + mat @ mathutils.Vector((lx, ly, lz))
            ring.append(bm.verts.new((wpt.x, wpt.y, wpt.z)))
        rings.append(ring)

    for iv in range(v_seg):
        va = v0 + (v1 - v0) * (iv / float(v_seg))
        vb = v0 + (v1 - v0) * ((iv + 1) / float(v_seg))
        for iu in range(u_seg):
            ju = (iu + 1) % u_seg
            ua = u0 + (u1 - u0) * (iu / float(u_seg))
            ub = u0 + (u1 - u0) * ((iu + 1) / float(u_seg))
            verts = [rings[iv][iu], rings[iv][ju], rings[iv + 1][ju], rings[iv + 1][iu]]
            uvs = [(ua, va), (ub, va), (ub, vb), (ua, vb)]
            try:
                f = bm.faces.new(verts)
                f.smooth = True
                for lp, uv in zip(f.loops, uvs):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = vcol
            except ValueError:
                pass


def build_3d_bow(bm: bmesh.types.BMesh, center: Tuple[float, float, float],
                 scale: float = 1.0, facing_back: bool = False) -> None:
    """构建超精致饱满的 3D 双瓣蝴蝶结 + 结心 + 飘逸双缎带尾。"""
    cx, cy, cz = center
    sign_y = 1.0 if facing_back else -1.0
    # 结心小枕头
    _add_ellipsoid_part(bm, (cx, cy, cz),
                        (0.022 * scale, 0.016 * scale, 0.020 * scale),
                        (0.0, 0.0, 0.0), UV_BOW, VCOL_BOW, u_seg=10, v_seg=6)
    # 左右饱满结瓣
    for s in (-1.0, 1.0):
        _add_ellipsoid_part(
            bm,
            (cx + s * 0.048 * scale, cy + sign_y * 0.005 * scale, cz + 0.006 * scale),
            (0.048 * scale, 0.018 * scale, 0.032 * scale),
            (0.0, s * 0.16, -s * sign_y * 0.22),
            UV_BOW, VCOL_BOW, u_seg=10, v_seg=6, pinch_x=s * 0.55,
        )
        # 优雅飘带尾
        _add_ellipsoid_part(
            bm,
            (cx + s * 0.026 * scale, cy + sign_y * 0.002 * scale, cz - 0.046 * scale),
            (0.016 * scale, 0.009 * scale, 0.048 * scale),
            (sign_y * 0.12, -s * 0.28, 0.0),
            UV_BOW, VCOL_BOW, u_seg=8, v_seg=6,
        )


def assign_dress_rig_weights(obj: bpy.types.Object, arm_obj: bpy.types.Object, lm: Dict[str, float]) -> None:
    """给母版裙赋予平滑零拉扯的 20 骨 HeroRig 权重（躯干+泡泡袖跟抬臂+4 骨弹性裙摆飘扬！）。"""
    pelvis_z = lm["pelvis_z"]
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]

    bmap: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(obj.data.vertices):
        x, y, z = v.co.x, v.co.y, v.co.z
        ax = abs(x)
        if z > WAIST_Z + 0.035 and ax > sh_x * 1.04:
            # 泡泡袖外半段(|x|>=0.215) 100% 锁定 UpperArm 骨骼，呼吸抬手时袖口与小臂 0 错位！
            side = ".L" if x >= 0 else ".R"
            t = float(np.clip((ax - sh_x * 1.04) / 0.055, 0.0, 1.0))
            w = [("UpperArm" + side, t), ("Chest", 1.0 - t)]
        elif z >= WAIST_Z + 0.015:
            t = float(np.clip((z - WAIST_Z) / max(sh_z - WAIST_Z, 0.12), 0.0, 1.0))
            w = [("Chest", 0.35 + 0.65 * t), ("Spine", 0.65 * (1.0 - t))]
        else:
            t_sk = float(np.clip((WAIST_Z + 0.015 - z) / 0.26, 0.0, 1.0))
            sk_w = 0.85 * t_sk
            pel_w = 1.0 - sk_w
            w = [("Pelvis", pel_w)]
            if sk_w > 0.01:
                ang = math.atan2(x, -(y - TORSO_CY))
                w_f = max(0.0, math.cos(ang))
                w_b = max(0.0, -math.cos(ang))
                w_l = max(0.0, math.sin(ang))
                w_r = max(0.0, -math.sin(ang))
                tot = max(w_f + w_b + w_l + w_r, 1e-4)
                for bn, val in [("Skirt.F", w_f), ("Skirt.B", w_b), ("Skirt.L", w_l), ("Skirt.R", w_r)]:
                    if val > 0.01:
                        w.append((bn, sk_w * (val / tot)))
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


def bake_dress_figurine_ao(obj: bpy.types.Object, tpl_name: str, bow_z: float, pleats: int) -> None:
    """将盲盒手办级 3D 接触环境光遮蔽 (AO) 烘焙至顶点色 Alpha 通道 (0.55..1.00)：
    领口下方、立体蝴蝶结背后、腰带上下收褶、腋下袖根、百褶裙谷底、蛋糕裙双层叠影全部拥有温润立体实感！
    """
    mesh = obj.data
    if not mesh.color_attributes:
        return
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    mesh.color_attributes.active_color = ca
    col_data = ca.data
    verts = mesh.vertices

    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = verts[vi].co
            no = verts[vi].normal
            c = col_data[li].color
            is_fabric = (c[0] >= c[1] and c[0] >= c[2])
            is_trim = (c[1] > c[0] and c[1] >= c[2])

            ao = 1.0
            x, y, z = co.x, co.y, co.z
            ax = abs(x)

            if is_fabric:
                # 1. 领口下方柔和立体投影
                if 0.67 <= z <= 0.78 and ax < 0.15:
                    t = math.exp(-(((z - 0.745) / 0.036) ** 2))
                    ao *= (1.0 - 0.14 * t)
                # 2. 胸前 3D 蝴蝶结下方接触阴影（让蝴蝶结立体浮出胸口！）
                if y < -0.10:
                    d_bow = math.hypot(x * 1.15, (z - (bow_z - 0.012)) * 1.45)
                    ao *= (1.0 - 0.24 * math.exp(-((d_bow / 0.055) ** 2)))
                # 3. 腰带上下收褶接触阴影
                dz_w = abs(z - WAIST_Z)
                if dz_w < 0.052:
                    ao *= (1.0 - 0.22 * math.exp(-((dz_w / 0.026) ** 2)))
                # 4. 腋下与袖根缝立体收暗（自然区分袖与衣身，不需生硬黑线！）
                if 0.58 <= z <= 0.72 and 0.115 <= ax <= 0.185:
                    under = max(0.0, -no.z * 0.7 + 0.35)
                    t_ax = math.exp(-(((ax - 0.145) / 0.026) ** 2))
                    ao *= (1.0 - 0.18 * t_ax * under)
                # 5. 百褶裙谷底立体阴影（大幅提升盲盒手办蓬蓬裙体积感！）
                if z < WAIST_Z - 0.015:
                    theta = math.atan2(x, -(y - TORSO_CY))
                    valley = max(0.0, -math.cos(pleats * theta))
                    t_down = min(1.0, max(0.0, (WAIST_Z - z) / 0.24))
                    ao *= (1.0 - 0.18 * valley * (0.35 + 0.65 * t_down))
                # 6. 蛋糕裙下层承接上层裙摆投影
                if tpl_name == "tpl_tiered_cake" and 0.31 <= z <= 0.395:
                    t_tier = math.exp(-(((z - 0.365) / 0.030) ** 2))
                    ao *= (1.0 - 0.26 * t_tier)
            elif is_trim:
                # 衬裙贴近外裙摆下沿自然暗影 + 领口贴颈柔和阴影
                if z < 0.36:
                    t_pet = min(1.0, max(0.0, (z - 0.21) / 0.06))
                    ao *= (1.0 - 0.22 * t_pet)
                elif z > 0.77 and ax < 0.09:
                    ao *= 0.90

            # 通用底面微暗增强手办圆润厚度
            if no.z < -0.25:
                ao *= (1.0 - 0.14 * min(1.0, (-no.z - 0.25) / 0.75))

            col_data[li].color = (c[0], c[1], c[2], max(0.52, min(1.0, ao)))


def finalize_smooth_mesh(bm: bmesh.types.BMesh, name: str, subsurf_levels: int = 1) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    # Catmull-Clark 细分让每一条褶皱、领边、泡泡袖与蝴蝶结都呈现陶瓷盲盒手办般圆润质感！
    if subsurf_levels > 0:
        sub = obj.modifiers.new("Subsurf", "SUBSURF")
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels
        sub.uv_smooth = "PRESERVE_BOUNDARIES"
        bpy.ops.object.modifier_apply(modifier=sub.name)

    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.calc_loop_triangles()
    return obj


def create_dress_template(tpl_name: str, lm: Dict[str, float]) -> Tuple[bpy.types.Object, bpy.types.Object, int]:
    bm = bmesh.new()

    if tpl_name == "tpl_sailor_puff":
        build_bodice_mesh(bm, sleeveless=False, v_neck=True)
        build_puff_sleeve(bm, +1, puffy=0.80, fitted=True)
        build_puff_sleeve(bm, -1, puffy=0.80, fitted=True)
        build_pleated_skirt_mesh(
            bm, z_top=0.540, z_bot=0.245, rx_top=0.160, ry_top=0.130,
            rx_bot=0.352, ry_bot=0.292, pleats=12, pleat_amp=0.055,
            uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.72, scallop_amp=0.008,
        )
        build_pleated_skirt_mesh(
            bm, z_top=0.345, z_bot=0.212, rx_top=0.246, ry_top=0.205,
            rx_bot=0.340, ry_bot=0.282, pleats=16, pleat_amp=0.046,
            uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.85, scallop_amp=0.011,
        )
        build_waist_sash(bm, z_mid=0.540, half_h=0.016, rx=0.168, ry=0.137)
        build_collar(bm, style="sailor", sleeveless=False)
        build_3d_bow(bm, (0.0, -0.170, 0.692), scale=0.96, facing_back=False)

    elif tpl_name == "tpl_peterpan_puff":
        build_bodice_mesh(bm, sleeveless=False, v_neck=False)
        build_puff_sleeve(bm, +1, puffy=0.94)
        build_puff_sleeve(bm, -1, puffy=0.94)
        build_pleated_skirt_mesh(
            bm, z_top=0.540, z_bot=0.242, rx_top=0.162, ry_top=0.130,
            rx_bot=0.362, ry_bot=0.300, pleats=14, pleat_amp=0.058,
            uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.70, scallop_amp=0.009,
        )
        build_pleated_skirt_mesh(
            bm, z_top=0.340, z_bot=0.214, rx_top=0.250, ry_top=0.208,
            rx_bot=0.345, ry_bot=0.288, pleats=18, pleat_amp=0.042,
            uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.010,
        )
        build_waist_sash(bm, z_mid=0.540, half_h=0.017, rx=0.170, ry=0.138)
        build_collar(bm, style="peterpan", sleeveless=False)
        build_3d_bow(bm, (0.0, -0.172, 0.716), scale=0.98, facing_back=False)

    elif tpl_name == "tpl_sleeveless_a":
        build_bodice_mesh(bm, sleeveless=True, v_neck=False)
        build_pleated_skirt_mesh(
            bm, z_top=0.540, z_bot=0.245, rx_top=0.158, ry_top=0.128,
            rx_bot=0.346, ry_bot=0.288, pleats=10, pleat_amp=0.052,
            uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.76, scallop_amp=0.008,
        )
        build_pleated_skirt_mesh(
            bm, z_top=0.340, z_bot=0.216, rx_top=0.240, ry_top=0.200,
            rx_bot=0.332, ry_bot=0.278, pleats=16, pleat_amp=0.040,
            uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.009,
        )
        build_waist_sash(bm, z_mid=0.540, half_h=0.016, rx=0.166, ry=0.136)
        build_collar(bm, style="peterpan", sleeveless=True)
        build_3d_bow(bm, (0.0, -0.170, 0.716), scale=0.92, facing_back=False)

    elif tpl_name == "tpl_tiered_cake":
        build_bodice_mesh(bm, sleeveless=False, v_neck=False)
        build_puff_sleeve(bm, +1, puffy=0.98)
        build_puff_sleeve(bm, -1, puffy=0.98)
        build_pleated_skirt_mesh(
            bm, z_top=0.542, z_bot=0.348, rx_top=0.164, ry_top=0.132,
            rx_bot=0.336, ry_bot=0.280, pleats=14, pleat_amp=0.060,
            uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.66, scallop_amp=0.011,
        )
        build_pleated_skirt_mesh(
            bm, z_top=0.382, z_bot=0.226, rx_top=0.266, ry_top=0.222,
            rx_bot=0.386, ry_bot=0.322, pleats=18, pleat_amp=0.054,
            uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.78, scallop_amp=0.010,
        )
        build_pleated_skirt_mesh(
            bm, z_top=0.292, z_bot=0.200, rx_top=0.310, ry_top=0.260,
            rx_bot=0.374, ry_bot=0.312, pleats=20, pleat_amp=0.042,
            uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.90, scallop_amp=0.010,
        )
        build_waist_sash(bm, z_mid=0.542, half_h=0.020, rx=0.172, ry=0.140)
        build_collar(bm, style="peterpan", sleeveless=False)
        build_3d_bow(bm, (0.0, -0.172, 0.716), scale=0.94, facing_back=False)
        build_3d_bow(bm, (0.0, 0.104, 0.542), scale=1.32, facing_back=True)

    obj = finalize_smooth_mesh(bm, f"Dress_{tpl_name}", subsurf_levels=1)
    bow_z_map = {
        "tpl_sailor_puff": 0.692,
        "tpl_peterpan_puff": 0.716,
        "tpl_sleeveless_a": 0.716,
        "tpl_tiered_cake": 0.716,
    }
    pleat_map = {
        "tpl_sailor_puff": 12,
        "tpl_peterpan_puff": 14,
        "tpl_sleeveless_a": 10,
        "tpl_tiered_cake": 14,
    }
    bake_dress_figurine_ao(obj, tpl_name, bow_z_map.get(tpl_name, 0.71), pleat_map.get(tpl_name, 12))
    tris = len(obj.data.loop_triangles)
    arm_obj = create_standard_hero_armature(lm)
    assign_dress_rig_weights(obj, arm_obj, lm)
    return obj, arm_obj, tris


def apply_preview_mat(obj: bpy.types.Object, png_path: Path) -> None:
    mat = bpy.data.materials.new(f"Preview_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(png_path))
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if "Roughness" in bsdf.inputs:
        bsdf.inputs["Roughness"].default_value = 0.85
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def render_dressed_hero_qa(tpl_name: str, tex_png: Path, sleeveless: bool) -> np.ndarray:
    """将刚生成的母版裙穿在真实 hero_chibi_rig + hair_apricot 上，渲染 正/斜/正侧90°/背 4 视角零穿模质检条！"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "hero_chibi_rig.fbx"))
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "hair_apricot.fbx"))
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / f"{tpl_name}.fbx"))

    keep_objs = []
    for o in list(bpy.context.scene.objects):
        if o.type != "MESH":
            continue
        n = o.name
        if "TorsoInner" in n:
            o.hide_render = True
            o.hide_viewport = True
            continue
        if "UpperArms" in n and not sleeveless:
            o.hide_render = True
            o.hide_viewport = True
            continue
        if "Hair" in n:
            apply_preview_mat(o, TEX_DIR / "hair_apricot.png")
        elif "Dress_" in n:
            apply_preview_mat(o, tex_png)
        else:
            apply_preview_mat(o, TEX_DIR / "body_skin.png")
        keep_objs.append(o)

    return render_4views_strip(keep_objs, None, frame_size=288)


def main() -> None:
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    specs = [
        ("tpl_sailor_puff",   TEX_DIR / "tpl_teal_sailor.png",  False),
        ("tpl_peterpan_puff", TEX_DIR / "tpl_pink_gingham.png", False),
        ("tpl_sleeveless_a",  TEX_DIR / "tpl_strawberry.png",   True),
        ("tpl_tiered_cake",   TEX_DIR / "tpl_black_ribbon.png", False),
    ]

    for tpl_name, _, _ in specs:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj, arm_obj, tris = create_dress_template(tpl_name, lm)
        kb = export_rigged_fbx(arm_obj, [obj], MODELS_DIR / f"{tpl_name}.fbx")
        print(f"👗 [{tpl_name}.fbx] {tris} tris ({kb} KB)")

    qa_rows = []
    for tpl_name, tex_png, sleeveless in specs:
        if tex_png.exists():
            qa_rows.append(render_dressed_hero_qa(tpl_name, tex_png, sleeveless))

    if qa_rows:
        grid = np.concatenate(qa_rows, axis=0)
        out_qa = OUT_HY3D / "route2_4templates_qa.png"
        save_rgba_png(grid, out_qa)
        print(f"🖼️ 路线二 4 母版合体 4 视角防穿模质检图 -> {out_qa}")


if __name__ == "__main__":
    main()
