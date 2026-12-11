#!/usr/bin/env python3
"""Phase 0.5 Ch.1 奶油甜心 3D 精品屋 + 奢华暖焦糖木 3D 精品衣柜 + 温馨 3D 关卡精品屋环绕背景 + 机制件/挂件管线 (Blender 5.2.1)。

产出清单：
1. 3 张 1024x1024 (2048->1024 LANCZOS) 贴图：
   - Assets/DressSort/Resources/Dress3D/Textures/room_ch1_boutique.png  (首页/换装 3D 精品屋 Trim Sheet)
   - Assets/DressSort/Resources/Dress3D/Textures/rack_ch1_wardrobe.png  (暖焦糖胡桃木 + 烟熏丁香粉凹槽 + 拉丝古董香槟金 Trim Sheet)
   - Assets/DressSort/Resources/Dress3D/Textures/board_room_ch1.png     (温馨关卡 3D 精品屋环绕背景 Trim Sheet)
2. 13 件标准静态 Unity FBX（全部输出至 Assets/DressSort/Resources/Dress3D/Stages/，
   导出参数 axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True，
   导入 Unity 后 Quaternion.identity 零旋转即正面朝 -Z、+Y 向上、+X 向右！）：
   - room_ch1_boutique.fbx   (2,500–3,800 tris, 中心圆台顶面精确 y=0.0)
   - rack_ch1_wardrobe.fbx   (1,400–1,800 tris, 宽 1.06 × 高 5.45 × 深 0.90, 底 y=0, 古董金挂杆 y=5.08, z=-0.04)
   - board_room_ch1.fbx      (~1,800 tris, 温馨关卡 3D 精品屋环绕：法式暖粉壁板墙 + 两侧丝绒窗帘 + 顶置暖金串灯 + 焦糖木地台 + 暖橡木地板与柔粉地毯)
   - hanger_ch1_gold.fbx     (~260 tris, 宽 0.50, 挂钩顶内弧 (0,0,0))
   - plinth_held_dress.fbx   (~440 tris, 顶面 y=0.0, r=0.54 暖光转台)
   - mech_temp_hook.fbx      (~488 tris, 底面 y=0.0, 挂钩尖 (0, 1.00, -0.14))
   - mech_parcel_flap.fbx    (~428 tris, 中心 (0,0,0) 可爱翻盖丝带礼盒)
   - mech_dust_cover.fbx     (~430 tris, 原点 (0,0,0), 宽 0.92 × y∈[-0.84,+0.02] 完美罩住胖嘟嘟 1:1 混元裙)
   - mech_bubble_orb.fbx     (320 tris, r=0.48 无极点畸变球体)
   - mech_gold_chain.fbx     (~544 tris, 精确跨度 X∈[-0.530,+0.530] 匹配 1.06 列宽)
   - charm_ribbon_bow.fbx    (384 tris, 原点背部贴合中心)
   - charm_pearl_brooch.fbx  (496 tris, 原点背部贴合中心)
   - charm_lace_collar.fbx   (468 tris, 颈圈原点 (0,0,0))
3. 视觉质检图：
   - Tools/ai3d/out_hy3d/p0_blender_world_qa.png
   - Tools/ai3d/out_hy3d/p05_board_overhaul_qa.png

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_p0_3d_world.py
"""
from __future__ import annotations

import math
import subprocess
import sys
from pathlib import Path
from typing import Dict, List, Tuple

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
BOARD_MODELS_DIR = RES_ROOT / "BoardModels"
BOARD_LOD1_DIR = RES_ROOT / "BoardLod1"
STAGES_DIR = RES_ROOT / "Stages"
TEX_DIR = RES_ROOT / "Textures"
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"

ROOM_SLOTS = {
    "wall":     (0.02, 0.56, 0.48, 0.98),
    "wainscot": (0.52, 0.56, 0.98, 0.98),
    "marble":   (0.02, 0.28, 0.34, 0.52),
    "curtain":  (0.36, 0.28, 0.66, 0.52),
    "floor":    (0.68, 0.28, 0.98, 0.52),
    "gold":     (0.02, 0.02, 0.24, 0.24),
    "rug":      (0.26, 0.02, 0.50, 0.24),
    "sky":      (0.52, 0.02, 0.74, 0.24),
    "gift_a":   (0.76, 0.13, 0.86, 0.24),
    "gift_b":   (0.88, 0.13, 0.98, 0.24),
    "gift_c":   (0.76, 0.02, 0.86, 0.11),
    "bulb":     (0.88, 0.02, 0.98, 0.11),
}

RACK_SLOTS = {
    "alcove":   (0.02, 0.52, 0.48, 0.98),  # 柔和烟熏丁香粉/暖鸽紫凹槽背板（黑白彩色裙全员鲜亮跳出！）
    "wood":     (0.52, 0.52, 0.98, 0.98),  # 奢华暖焦糖奶茶木纹烤漆框体
    "gold":     (0.02, 0.26, 0.48, 0.48),  # 拉丝古董香槟金
    "marble":   (0.52, 0.26, 0.74, 0.48),  # 柔光暖奶大理石转盘面
    "parcel":   (0.76, 0.26, 0.98, 0.48),  # 草莓奶粉斜纹礼盒面
    "ribbon":   (0.02, 0.02, 0.34, 0.22),  # 糖果玫瑰丝缎丝带
    "pearl":    (0.36, 0.02, 0.66, 0.22),  # 珍珠乳白蕾丝面
    "organza":  (0.68, 0.02, 0.98, 0.22),  # 磨砂半透欧根纱+居中金拉链
}

BOARD_ROOM_SLOTS = {
    "wall":     (0.02, 0.54, 0.48, 0.98),  # 暖腮红拿铁法式护墙板背景墙 (#EBD6CE -> #D9BBAE)
    "curtain":  (0.52, 0.54, 0.98, 0.98),  # 丝绒玫瑰蜜桃柔褶窗帘 (#E4A0B0 -> #BD7188)
    "floor":    (0.02, 0.26, 0.48, 0.50),  # 温暖蜂蜜橡木拼花地板 (#D8AF88 -> #B88760)
    "dais":     (0.52, 0.26, 0.98, 0.50),  # 焦糖实木地台立面与雕花木框 (#C89068 -> #8E5B3F)
    "rug":      (0.02, 0.02, 0.34, 0.22),  # 柔粉奶油编织椭圆地毯
    "gold":     (0.36, 0.02, 0.66, 0.22),  # 古董香槟金线脚与窗帘绑带
    "bulb":     (0.68, 0.02, 0.98, 0.22),  # 暖金发光仙女灯珠
}


# =============================================================================
# Part A: 2048 -> 1024 LANCZOS 超采样 Trim Sheet 生成器 (Python PIL)
# =============================================================================
def generate_world_textures() -> None:
    import numpy as np
    from PIL import Image, ImageDraw

    S = 2048
    OUT_SIZE = 1024
    RGB = Tuple[int, int, int]

    def uv_box(slots: Dict[str, Tuple[float, float, float, float]], name: str, bleed: float = 0.012):
        u0, v0, u1, v1 = slots[name]
        x0 = max(0, int(round((u0 - bleed) * S)))
        x1 = min(S, int(round((u1 + bleed) * S)))
        y0 = max(0, int(round((1.0 - (v1 + bleed)) * S)))
        y1 = min(S, int(round((1.0 - (v0 - bleed)) * S)))
        return (x0, y0, x1, y1)

    def mix(c1: RGB, c2: RGB, t: float) -> RGB:
        t = max(0.0, min(1.0, t))
        return (
            int(round(c1[0] + (c2[0] - c1[0]) * t)),
            int(round(c1[1] + (c2[1] - c1[1]) * t)),
            int(round(c1[2] + (c2[2] - c1[2]) * t)),
        )

    def fill_vgrad(img: Image.Image, box: Tuple[int, int, int, int], c_top: RGB, c_bot: RGB) -> None:
        x0, y0, x1, y1 = box
        draw = ImageDraw.Draw(img)
        h = max(1, y1 - y0)
        for y in range(y0, y1):
            draw.line([(x0, y), (x1, y)], fill=mix(c_top, c_bot, (y - y0) / float(h)))

    def paint_marble(img: Image.Image, box: Tuple[int, int, int, int], base: RGB, vein: RGB, ring_gold: bool = False) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        nx, ny = xx / max(w, 1), yy / max(h, 1)
        w1 = np.sin((nx * 3.8 + ny * 2.4 + 0.35 * np.sin(nx * 7.0 - ny * 5.0)) * math.pi)
        w2 = np.sin((nx * 7.2 - ny * 4.5 + 0.45 * np.cos(nx * 5.0 + ny * 6.0)) * math.pi)
        vein_mask = np.clip(np.power(1.0 - np.abs(w1), 5.0) * 0.55 + np.power(1.0 - np.abs(w2), 7.0) * 0.30, 0.0, 1.0)
        r2 = (nx - 0.5) ** 2 + (ny - 0.5) ** 2
        glow = np.clip(1.0 - r2 * 2.2, 0.0, 1.0) * 0.04
        b_arr = np.array(base, dtype=np.float32)[None, None, :]
        v_arr = np.array(vein, dtype=np.float32)[None, None, :]
        rgb = b_arr * (1.0 - vein_mask[..., None]) + v_arr * vein_mask[..., None] + glow[..., None] * 255.0
        if ring_gold:
            dist = np.sqrt(r2)
            ring = np.exp(-((dist - 0.41) / 0.014) ** 2) + 0.65 * np.exp(-((dist - 0.36) / 0.008) ** 2)
            g_arr = np.array([233.0, 195.0, 115.0], dtype=np.float32)[None, None, :]
            rgb = rgb * (1.0 - ring[..., None] * 0.88) + g_arr * (ring[..., None] * 0.88)
        img.paste(Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB"), (x0, y0))

    def paint_gold(img: Image.Image, box: Tuple[int, int, int, int], antique: bool = False) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        ny, nx = yy / max(h, 1), xx / max(w, 1)
        spec = np.exp(-((ny - 0.28) / 0.16) ** 2) * 0.65 + np.exp(-((ny - 0.72) / 0.20) ** 2) * 0.25
        brush = 0.028 * np.sin(ny * 145.0 + nx * 8.0)
        if antique:
            c_dark = np.array([182.0, 134.0, 72.0], dtype=np.float32)
            c_mid  = np.array([233.0, 195.0, 115.0], dtype=np.float32)
            c_hi   = np.array([255.0, 240.0, 196.0], dtype=np.float32)
        else:
            c_dark = np.array([204.0, 158.0, 94.0], dtype=np.float32)
            c_mid  = np.array([236.0, 198.0, 134.0], dtype=np.float32)
            c_hi   = np.array([255.0, 245.0, 214.0], dtype=np.float32)
        t = np.clip(0.32 + spec * 0.68 + brush, 0.0, 1.0)[..., None]
        rgb = np.where(t < 0.5, c_dark + (c_mid - c_dark) * (t * 2.0), c_mid + (c_hi - c_mid) * ((t - 0.5) * 2.0))
        img.paste(Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB"), (x0, y0))

    def paint_wood(img: Image.Image, box: Tuple[int, int, int, int],
                   c_hi: RGB, c_mid: RGB, c_sh: RGB, grain_amp: float = 0.042, vertical: bool = True) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        nx, ny = xx / max(w, 1), yy / max(h, 1)
        u_g, v_g = (nx, ny) if vertical else (ny, nx)
        grain = (
            grain_amp * np.sin(u_g * 34.0 + 1.4 * np.sin(v_g * 7.0 + u_g * 3.0))
            + (grain_amp * 0.55) * np.sin(u_g * 78.0 + 0.8 * np.cos(v_g * 12.0))
            + (grain_amp * 0.25) * np.sin(u_g * 150.0)
        )
        # 边缘柔和倒角亮边与暖可可凹槽底影
        edge_sh = np.exp(-((nx / 0.055) ** 2)) + np.exp(-(((1.0 - nx) / 0.055) ** 2))
        top_hi = np.exp(-((ny / 0.08) ** 2))
        bot_sh = np.exp(-(((1.0 - ny) / 0.08) ** 2))
        t_v = np.clip(ny, 0.0, 1.0)[..., None]
        hi_a = np.array(c_hi, dtype=np.float32)[None, None, :]
        md_a = np.array(c_mid, dtype=np.float32)[None, None, :]
        sh_a = np.array(c_sh, dtype=np.float32)[None, None, :]
        base = hi_a * (1.0 - t_v) + md_a * t_v
        base = base * (1.0 + grain[..., None])
        base = base * (1.0 - np.clip(edge_sh * 0.22 + bot_sh * 0.25, 0.0, 0.45)[..., None]) + sh_a * np.clip(edge_sh * 0.22 + bot_sh * 0.25, 0.0, 0.45)[..., None]
        base = base + top_hi[..., None] * 14.0
        img.paste(Image.fromarray(np.clip(base, 0, 255).astype(np.uint8), "RGB"), (x0, y0))

    def paint_rug(img: Image.Image, box: Tuple[int, int, int, int], base_c: RGB, ring1_c: RGB, ring2_c: RGB) -> None:
        x0, y0, x1, y1 = box
        rw, rh = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:rh, 0:rw].astype(np.float32)
        nx, ny = xx / max(rw, 1) - 0.5, yy / max(rh, 1) - 0.5
        rad = np.sqrt(nx * nx + ny * ny)
        weave = 0.022 * np.sin(xx * 0.45) * np.sin(yy * 0.45)
        b_a = np.array(base_c, dtype=np.float32)[None, None, :]
        r1_a = np.array(ring1_c, dtype=np.float32)[None, None, :]
        r2_a = np.array(ring2_c, dtype=np.float32)[None, None, :]
        m1 = np.exp(-((rad - 0.39) / 0.028) ** 2)[..., None]
        m2 = np.exp(-((rad - 0.46) / 0.020) ** 2)[..., None]
        rgb = b_a * (1.0 + weave[..., None])
        rgb = rgb * (1.0 - m1 * 0.88) + r1_a * (m1 * 0.88)
        rgb = rgb * (1.0 - m2 * 0.72) + r2_a * (m2 * 0.72)
        img.paste(Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB"), (x0, y0))

    def save_trim(img: Image.Image, filename: str) -> None:
        out = img.resize((OUT_SIZE, OUT_SIZE), Image.Resampling.LANCZOS)
        p = TEX_DIR / filename
        p.parent.mkdir(parents=True, exist_ok=True)
        out.save(p, "PNG", optimize=True)
        print(f"🎨 Saved Trim Sheet {p.name} ({p.stat().st_size // 1024} KB)")

    # =========================================================================
    # 1. room_ch1_boutique.png (首页/换装 3D 精品屋 Trim Sheet — 保持高评价品质)
    # =========================================================================
    room = Image.new("RGB", (S, S), (248, 238, 228))
    draw = ImageDraw.Draw(room)

    wb = uv_box(ROOM_SLOTS, "wall")
    fill_vgrad(room, wb, (252, 243, 234), (242, 226, 212))
    stripe_w = 54
    for x in range(wb[0], wb[2], stripe_w * 2):
        ov = Image.new("RGBA", (min(stripe_w, wb[2] - x), wb[3] - wb[1]), (255, 250, 245, 130))
        room.paste(Image.alpha_composite(room.crop((x, wb[1], min(wb[2], x + stripe_w), wb[3])).convert("RGBA"), ov).convert("RGB"), (x, wb[1]))
    draw.rectangle((wb[0], wb[1], wb[2], wb[1] + 54), fill=(250, 240, 228))
    draw.rectangle((wb[0], wb[1] + 54, wb[2], wb[1] + 68), fill=(228, 192, 136))

    ws = uv_box(ROOM_SLOTS, "wainscot")
    fill_vgrad(room, ws, (246, 232, 218), (232, 212, 196))
    draw.rectangle((ws[0], ws[1], ws[2], ws[1] + 46), fill=(252, 244, 235))
    draw.rectangle((ws[0], ws[1] + 46, ws[2], ws[1] + 64), fill=(224, 186, 128))
    pw = (ws[2] - ws[0]) // 2
    for ci in range(2):
        px0 = ws[0] + ci * pw + 48
        px1 = ws[0] + (ci + 1) * pw - 48
        py0 = ws[1] + 120
        py1 = ws[3] - 96
        draw.rounded_rectangle((px0, py0, px1, py1), radius=24, fill=(238, 222, 206), outline=(210, 188, 168), width=12)
        draw.rounded_rectangle((px0 + 20, py0 + 20, px1 - 20, py1 - 20), radius=16, fill=(246, 234, 222), outline=(255, 248, 240), width=6)

    paint_marble(room, uv_box(ROOM_SLOTS, "marble"), (253, 247, 240), (228, 205, 188), ring_gold=True)

    cb = uv_box(ROOM_SLOTS, "curtain")
    fill_vgrad(room, cb, (248, 212, 224), (238, 182, 202))
    cw, ch = cb[2] - cb[0], cb[3] - cb[1]
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    fold = 0.5 + 0.5 * np.sin((xx / max(cw, 1)) * 7.0 * 2.0 * math.pi)
    c_patch = np.array(room.crop(cb), dtype=np.float32) * (0.89 + 0.16 * fold[..., None])
    room.paste(Image.fromarray(np.clip(c_patch, 0, 255).astype(np.uint8), "RGB"), (cb[0], cb[1]))
    draw.rectangle((cb[0], cb[1], cb[0] + 28, cb[3]), fill=(255, 246, 248))
    draw.rectangle((cb[2] - 28, cb[1], cb[2], cb[3]), fill=(255, 246, 248))

    fb = uv_box(ROOM_SLOTS, "floor")
    fill_vgrad(room, fb, (238, 218, 196), (224, 198, 174))
    for row_i, y in enumerate(range(fb[1], fb[3], 64)):
        tint = (238, 216, 194) if (row_i % 2 == 0) else (231, 208, 185)
        draw.rectangle((fb[0], y, fb[2], min(fb[3], y + 64)), fill=tint)
        draw.line([(fb[0], y), (fb[2], y)], fill=(208, 182, 158), width=5)
        for x in range(fb[0] + (120 if row_i % 2 else 0), fb[2], 240):
            draw.line([(x, y), (x, min(fb[3], y + 64))], fill=(214, 188, 164), width=4)

    paint_gold(room, uv_box(ROOM_SLOTS, "gold"), antique=False)
    paint_rug(room, uv_box(ROOM_SLOTS, "rug"), (244, 204, 216), (255, 248, 244), (228, 174, 192))

    sb = uv_box(ROOM_SLOTS, "sky")
    fill_vgrad(room, sb, (198, 226, 248), (255, 242, 224))
    sw, sh = sb[2] - sb[0], sb[3] - sb[1]
    yy, xx = np.mgrid[0:sh, 0:sw].astype(np.float32)
    sun = np.exp(-(((xx / sw - 0.5) ** 2) + ((yy / sh - 0.62) ** 2)) * 8.5)[..., None]
    s_arr = np.array(room.crop(sb), dtype=np.float32)
    s_arr = s_arr * (1.0 - sun * 0.60) + np.array([255.0, 252.0, 238.0])[None, None, :] * (sun * 0.60)
    room.paste(Image.fromarray(np.clip(s_arr, 0, 255).astype(np.uint8), "RGB"), (sb[0], sb[1]))

    ga = uv_box(ROOM_SLOTS, "gift_a", bleed=0.008)
    draw.rectangle(ga, fill=(182, 232, 218))
    for x in range(ga[0], ga[2], 32):
        draw.rectangle((x, ga[1], min(ga[2], x + 14), ga[3]), fill=(224, 248, 242))
    gb = uv_box(ROOM_SLOTS, "gift_b", bleed=0.008)
    draw.rectangle(gb, fill=(246, 186, 206))
    for y in range(gb[1] + 20, gb[3] - 10, 42):
        for x in range(gb[0] + 20, gb[2] - 10, 42):
            draw.ellipse((x - 9, y - 9, x + 9, y + 9), fill=(255, 242, 246))
    gc = uv_box(ROOM_SLOTS, "gift_c", bleed=0.008)
    draw.rectangle(gc, fill=(216, 198, 242))
    draw.rectangle((gc[0], (gc[1] + gc[3]) // 2 - 14, gc[2], (gc[1] + gc[3]) // 2 + 14), fill=(246, 198, 128))
    bb = uv_box(ROOM_SLOTS, "bulb", bleed=0.008)
    fill_vgrad(room, bb, (255, 252, 234), (255, 226, 154))
    save_trim(room, "room_ch1_boutique.png")

    # =========================================================================
    # 2. rack_ch1_wardrobe.png (Phase 0.5 彻底重做：暖焦糖胡桃木 × 烟熏丁香粉凹槽 × 古董香槟金！)
    # =========================================================================
    rack = Image.new("RGB", (S, S), (196, 146, 110))
    rdraw = ImageDraw.Draw(rack)

    # alcove: 柔雾烟熏丁香粉 / 暖鸽紫凹槽背板 (#C9B6C4 -> #B59FB0，四角柔和焦糖紫暗角！)
    # 关键：中明度低饱和度！让雪白象牙裙、柠檬鹅黄裙、粉格纹、水手蓝、黑裙白结全部如糖果珠宝般鲜亮跳出！
    ab = uv_box(RACK_SLOTS, "alcove")
    aw, ah = ab[2] - ab[0], ab[3] - ab[1]
    yy, xx = np.mgrid[0:ah, 0:aw].astype(np.float32)
    nx, ny = xx / max(aw, 1), yy / max(ah, 1)
    c_top = np.array([201.0, 182.0, 196.0], dtype=np.float32)[None, None, :]  # #C9B6C4
    c_bot = np.array([181.0, 159.0, 176.0], dtype=np.float32)[None, None, :]  # #B59FB0
    alc = c_top * (1.0 - ny[..., None]) + c_bot * ny[..., None]
    # 优雅细腻法式竖条绒布凹槽暗纹
    flute = 0.018 * np.sin(nx * 5.0 * 2.0 * math.pi)
    # 丰富柔和的柜体内部四周 Contact AO 暗角（顶檐最深、左右隔板次之、底台柔和收敛）
    edge_l = np.exp(-((nx / 0.13) ** 2))
    edge_r = np.exp(-(((1.0 - nx) / 0.13) ** 2))
    edge_t = np.exp(-((ny / 0.11) ** 2))
    edge_b = np.exp(-(((1.0 - ny) / 0.08) ** 2))
    ao_vig = 1.0 - 0.26 * np.clip(edge_l * 0.95 + edge_r * 0.95 + edge_t * 1.25 + edge_b * 0.72, 0.0, 1.35)
    # 中央极柔和橱窗射灯暖光晕
    spot = np.exp(-(((nx - 0.5) / 0.42) ** 2 + ((ny - 0.46) / 0.55) ** 2)) * 0.065
    alc = alc * (ao_vig[..., None] + flute[..., None] + spot[..., None])
    rack.paste(Image.fromarray(np.clip(alc, 0, 255).astype(np.uint8), "RGB"), (ab[0], ab[1]))

    # wood: 奢华暖蜂蜜焦糖 / 奶茶精品木纹烤漆框体 (#DFB390 -> #C9926B -> 暖可可阴影 #7E513A)
    paint_wood(rack, uv_box(RACK_SLOTS, "wood"), (223, 179, 144), (196, 140, 102), (126, 81, 58), grain_amp=0.045, vertical=True)

    # gold: 拉丝古董香槟金 (#E9C373)
    paint_gold(rack, uv_box(RACK_SLOTS, "gold"), antique=True)

    # marble: 温润奶杏色珠光圆盘面（用于手持裙转台 & 临时挂钩底座）
    paint_marble(rack, uv_box(RACK_SLOTS, "marble"), (252, 240, 228), (222, 192, 168), ring_gold=True)

    # parcel: 鲜亮草莓奶霜斜纹礼盒面（在焦糖木与烟熏紫凹槽内超高辨识度！）
    pb = uv_box(RACK_SLOTS, "parcel")
    pw, ph = pb[2] - pb[0], pb[3] - pb[1]
    yy, xx = np.mgrid[0:ph, 0:pw].astype(np.float32)
    diag = np.sin((xx + yy) * 0.085)
    p_base = np.array([255.0, 184.0, 212.0], dtype=np.float32)[None, None, :]
    p_hi   = np.array([255.0, 232.0, 242.0], dtype=np.float32)[None, None, :]
    t_p = (diag > 0).astype(np.float32)[..., None] * 0.65
    rack.paste(Image.fromarray(np.clip(p_base * (1.0 - t_p) + p_hi * t_p, 0, 255).astype(np.uint8), "RGB"), (pb[0], pb[1]))
    rdraw.rectangle((pb[0] + 18, pb[1] + 18, pb[2] - 18, pb[3] - 18), outline=(238, 114, 158), width=10)

    # ribbon: 糖果玫瑰丝缎丝带 + 奶金亮边
    rib = uv_box(RACK_SLOTS, "ribbon")
    fill_vgrad(rack, rib, (255, 134, 170), (224, 68, 114))
    rdraw.line([(rib[0], rib[1] + 22), (rib[2], rib[1] + 22)], fill=(255, 228, 238), width=10)
    rdraw.line([(rib[0], rib[3] - 22), (rib[2], rib[3] - 22)], fill=(255, 228, 238), width=10)

    # pearl: 珍珠乳白与蕾丝镂空点
    prl = uv_box(RACK_SLOTS, "pearl")
    fill_vgrad(rack, prl, (255, 251, 246), (238, 226, 218))
    for y in range(prl[1] + 40, prl[3] - 24, 52):
        for x in range(prl[0] + 40, prl[2] - 24, 52):
            rdraw.ellipse((x - 8, y - 8, x + 8, y + 8), fill=(216, 202, 194))

    # organza: 半透磨砂欧根纱防尘罩纹理 + 居中古董金拉链线
    og = uv_box(RACK_SLOTS, "organza")
    fill_vgrad(rack, og, (250, 246, 254), (230, 222, 240))
    og_cx = (og[0] + og[2]) // 2
    rdraw.line([(og_cx, og[1]), (og_cx, og[3])], fill=(224, 186, 120), width=12)
    for y in range(og[1] + 24, og[3] - 24, 28):
        rdraw.line([(og_cx - 14, y), (og_cx + 14, y)], fill=(238, 206, 146), width=5)

    save_trim(rack, "rack_ch1_wardrobe.png")

    # =========================================================================
    # 3. board_room_ch1.png (NEW: 温馨 3D 关卡精品屋环绕背景 Trim Sheet)
    # =========================================================================
    br = Image.new("RGB", (S, S), (228, 204, 194))
    bdraw = ImageDraw.Draw(br)

    # wall: 暖腮红拿铁法式护墙板精品屋背景墙 (#EBD6CE -> #D7B8AE，带温柔复古法式凹框 + 淡金腰线)
    bwb = uv_box(BOARD_ROOM_SLOTS, "wall")
    fill_vgrad(br, bwb, (238, 218, 210), (218, 190, 180))
    # Subtle soft pastel vertical wallpaper stripes
    sw_b = 58
    for x in range(bwb[0], bwb[2], sw_b * 2):
        ov = Image.new("RGBA", (min(sw_b, bwb[2] - x), bwb[3] - bwb[1]), (252, 242, 236, 75))
        br.paste(Image.alpha_composite(br.crop((x, bwb[1], min(bwb[2], x + sw_b), bwb[3])).convert("RGBA"), ov).convert("RGB"), (x, bwb[1]))
    # French panel moldings along lower half
    bdraw.rectangle((bwb[0], bwb[1] + int((bwb[3] - bwb[1]) * 0.56), bwb[2], bwb[1] + int((bwb[3] - bwb[1]) * 0.585)), fill=(228, 192, 134))
    pw_b = (bwb[2] - bwb[0]) // 2
    for ci in range(2):
        px0 = bwb[0] + ci * pw_b + 54
        px1 = bwb[0] + (ci + 1) * pw_b - 54
        py0 = bwb[1] + int((bwb[3] - bwb[1]) * 0.62)
        py1 = bwb[3] - 64
        bdraw.rounded_rectangle((px0, py0, px1, py1), radius=24, fill=(216, 188, 178), outline=(190, 158, 148), width=10)
        bdraw.rounded_rectangle((px0 + 18, py0 + 18, px1 - 18, py1 - 18), radius=16, fill=(228, 202, 192), outline=(244, 226, 218), width=6)

    # curtain: 温暖玫瑰蜜桃天鹅绒落地垂帘 (#E6A2B2 -> #BA6F86，浓郁柔和立体褶皱 + 奶油金丝蕾丝边)
    bcb = uv_box(BOARD_ROOM_SLOTS, "curtain")
    fill_vgrad(br, bcb, (232, 166, 182), (186, 114, 136))
    cw, ch = bcb[2] - bcb[0], bcb[3] - bcb[1]
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    fold = 0.5 + 0.5 * np.sin((xx / max(cw, 1)) * 6.0 * 2.0 * math.pi)
    velvet = np.array(br.crop(bcb), dtype=np.float32) * (0.80 + 0.28 * fold[..., None])
    br.paste(Image.fromarray(np.clip(velvet, 0, 255).astype(np.uint8), "RGB"), (bcb[0], bcb[1]))
    bdraw.rectangle((bcb[0], bcb[1], bcb[0] + 34, bcb[3]), fill=(242, 212, 162))
    bdraw.rectangle((bcb[2] - 34, bcb[1], bcb[2], bcb[3]), fill=(242, 212, 162))

    # floor: 温暖蜂蜜橡木拼花精品店地板 (#D9B08A -> #BC8B64)
    bfb = uv_box(BOARD_ROOM_SLOTS, "floor")
    fill_vgrad(br, bfb, (218, 178, 140), (188, 142, 104))
    for row_i, y in enumerate(range(bfb[1], bfb[3], 56)):
        tint = (214, 172, 134) if (row_i % 2 == 0) else (204, 160, 122)
        bdraw.rectangle((bfb[0], y, bfb[2], min(bfb[3], y + 56)), fill=tint)
        bdraw.line([(bfb[0], y), (bfb[2], y)], fill=(166, 122, 86), width=5)
        for x in range(bfb[0] + (130 if row_i % 2 else 0), bfb[2], 260):
            bdraw.line([(x, y), (x, min(bfb[3], y + 56))], fill=(172, 128, 92), width=4)

    # dais: 温暖焦糖实木衣柜地台木纹（与衣柜木框同色系浑然一体！）
    paint_wood(br, uv_box(BOARD_ROOM_SLOTS, "dais"), (206, 152, 114), (168, 112, 78), (104, 62, 42), grain_amp=0.048, vertical=False)

    # rug: 柔粉奶油编织椭圆地毯（衬托底部手持裙转台与黄铜临时钩！）
    paint_rug(br, uv_box(BOARD_ROOM_SLOTS, "rug"), (236, 192, 204), (252, 240, 234), (210, 152, 172))

    # gold: 古董香槟金
    paint_gold(br, uv_box(BOARD_ROOM_SLOTS, "gold"), antique=True)

    # bulb: 暖金发光仙女灯珠
    bbb = uv_box(BOARD_ROOM_SLOTS, "bulb")
    fill_vgrad(br, bbb, (255, 250, 222), (255, 212, 124))

    save_trim(br, "board_room_ch1.png")


if "--textures-only" in sys.argv:
    generate_world_textures()
    print("✅ Phase 0.5 全部 3 张 1024x1024 3D 场景/衣柜 Trim Sheet 生成完成！")
    sys.exit(0)


# =============================================================================
# Part B: Blender 5.2.1 3D 场景/衣柜/环绕背景/机制件/挂件构建
# =============================================================================
import bmesh  # noqa: E402
import bpy  # noqa: E402
import mathutils  # noqa: E402
import numpy as np  # noqa: E402

sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
from build_route2_dresses import export_static_unity_fbx  # noqa: E402
from process_hy3d_assets import save_rgba_png  # noqa: E402

WHITE_AO = (1.0, 1.0, 1.0, 1.0)


def _layers(bm: bmesh.types.BMesh):
    return bm.loops.layers.uv.verify(), bm.loops.layers.color.verify()


def _paint_faces(
    faces: List[bmesh.types.BMFace],
    uv_layer,
    col_layer,
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float] = WHITE_AO,
    smooth: bool = True,
) -> None:
    if not faces:
        return
    u0, v0, u1, v1 = uv_rect
    pts = [v.co for f in faces for v in f.verts]
    xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
    x0, x1 = min(xs), max(xs)
    y0, y1 = min(ys), max(ys)
    z0, z1 = min(zs), max(zs)
    dx, dy, dz = max(x1 - x0, 1e-4), max(y1 - y0, 1e-4), max(z1 - z0, 1e-4)

    for f in faces:
        f.smooth = smooth
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            p = lp.vert.co
            if az >= ax and az >= ay:
                tu, tv = (p.x - x0) / dx, (p.y - y0) / dy
            elif ay >= ax:
                tu, tv = (p.x - x0) / dx, (p.z - z0) / dz
            else:
                tu, tv = (p.y - y0) / dy, (p.z - z0) / dz
            tu = max(0.0, min(1.0, tu))
            tv = max(0.0, min(1.0, tv))
            lp[uv_layer].uv = (u0 + (u1 - u0) * tu, v0 + (v1 - v0) * tv)
            lp[col_layer] = vcol


def _add_box(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    size: Tuple[float, float, float],
    uv_rect: Tuple[float, float, float, float],
    bevel: float = 0.0,
    bevel_segs: int = 1,
    rot_euler: Tuple[float, float, float] = (0.0, 0.0, 0.0),
    vcol: Tuple[float, float, float, float] = WHITE_AO,
    smooth: bool = True,
) -> List[bmesh.types.BMFace]:
    uv_layer, col_layer = _layers(bm)
    before_faces = set(bm.faces)
    mat = (
        mathutils.Matrix.Translation(center)
        @ mathutils.Euler(rot_euler, "XYZ").to_matrix().to_4x4()
        @ mathutils.Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    faces = [f for f in bm.faces if f not in before_faces]
    if bevel > 1e-5:
        edges = list({e for f in faces for e in f.edges})
        bmesh.ops.bevel(
            bm, geom=edges, offset=bevel, offset_type="OFFSET",
            segments=bevel_segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
        faces = [f for f in bm.faces if f not in before_faces]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    bm.normal_update()
    _paint_faces(faces, uv_layer, col_layer, uv_rect, vcol=vcol, smooth=smooth)
    return faces


def _add_cylinder(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    r1: float,
    r2: float,
    depth: float,
    segs: int,
    uv_rect: Tuple[float, float, float, float],
    rot_euler: Tuple[float, float, float] = (0.0, 0.0, 0.0),
    cap_ends: bool = True,
    vcol: Tuple[float, float, float, float] = WHITE_AO,
    radial_top_uv: bool = False,
) -> List[bmesh.types.BMFace]:
    uv_layer, col_layer = _layers(bm)
    mat = mathutils.Matrix.Translation(center) @ mathutils.Euler(rot_euler, "XYZ").to_matrix().to_4x4()
    res = bmesh.ops.create_cone(
        bm, cap_ends=cap_ends, cap_tris=False, segments=segs,
        radius1=r1, radius2=r2, depth=depth, matrix=mat,
    )
    verts = res["verts"]
    faces = list({f for v in verts for f in v.link_faces})
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    _paint_faces(faces, uv_layer, col_layer, uv_rect, vcol=vcol, smooth=True)
    if radial_top_uv:
        u0, v0, u1, v1 = uv_rect
        r_max = max(r1, r2, 1e-4)
        for f in faces:
            if abs(f.normal.z) > 0.7:
                for lp in f.loops:
                    co = lp.vert.co
                    tu = 0.5 + 0.48 * ((co.x - center[0]) / r_max)
                    tv = 0.5 + 0.48 * ((co.y - center[1]) / r_max)
                    lp[uv_layer].uv = (u0 + (u1 - u0) * max(0.0, min(1.0, tu)),
                                       v0 + (v1 - v0) * max(0.0, min(1.0, tv)))
    return faces


def _add_tube_along_path(
    bm: bmesh.types.BMesh,
    pts: List[mathutils.Vector],
    radii: List[float],
    segs: int,
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float] = WHITE_AO,
    closed_loop: bool = False,
    cap_ends: bool = True,
) -> None:
    uv_layer, col_layer = _layers(bm)
    u0, v0, u1, v1 = uv_rect
    n = len(pts)
    rings = []
    prev_up = mathutils.Vector((0.0, 0.0, 1.0))

    for idx in range(n):
        p = pts[idx]
        if closed_loop:
            tan = (pts[(idx + 1) % n] - pts[(idx - 1) % n]).normalized()
        elif idx == 0:
            tan = (pts[1] - pts[0]).normalized()
        elif idx == n - 1:
            tan = (pts[-1] - pts[-2]).normalized()
        else:
            tan = (pts[idx + 1] - pts[idx - 1]).normalized()
        if tan.length < 1e-6:
            tan = mathutils.Vector((0.0, 0.0, 1.0))

        up = prev_up - tan * prev_up.dot(tan)
        if up.length < 1e-4:
            alt = mathutils.Vector((1.0, 0.0, 0.0)) if abs(tan.x) < 0.8 else mathutils.Vector((0.0, 1.0, 0.0))
            up = (alt - tan * alt.dot(tan)).normalized()
        else:
            up.normalize()
        prev_up = up
        side = tan.cross(up).normalized()
        r = radii[idx]
        ring = []
        for s in range(segs):
            ang = (2.0 * math.pi * s) / segs
            co = p + (side * math.cos(ang) + up * math.sin(ang)) * r
            ring.append(bm.verts.new((co.x, co.y, co.z)))
        rings.append(ring)

    span = n if closed_loop else (n - 1)
    for ir in range(span):
        jr = (ir + 1) % n
        va = v0 + (v1 - v0) * (ir / float(max(span, 1)))
        vb = v0 + (v1 - v0) * ((ir + 1) / float(max(span, 1)))
        for s in range(segs):
            js = (s + 1) % segs
            ua = u0 + (u1 - u0) * (s / float(segs))
            ub = u0 + (u1 - u0) * ((s + 1) / float(segs))
            try:
                f = bm.faces.new([rings[ir][s], rings[ir][js], rings[jr][js], rings[jr][s]])
                f.smooth = True
                for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = vcol
            except ValueError:
                pass

    if cap_ends and not closed_loop:
        uv_mid = ((u0 + u1) * 0.5, (v0 + v1) * 0.5)
        for end_ring, flip in ((rings[0], True), (rings[-1], False)):
            verts = list(reversed(end_ring)) if flip else list(end_ring)
            try:
                f = bm.faces.new(verts)
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = uv_mid
                    lp[col_layer] = vcol
            except ValueError:
                pass


def _add_ellipsoid(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    radii: Tuple[float, float, float],
    uv_rect: Tuple[float, float, float, float],
    u_seg: int = 10,
    v_seg: int = 6,
    rot_euler: Tuple[float, float, float] = (0.0, 0.0, 0.0),
    vcol: Tuple[float, float, float, float] = WHITE_AO,
    pinch_x: float = 0.0,
) -> None:
    uv_layer, col_layer = _layers(bm)
    u0, v0, u1, v1 = uv_rect
    mat = mathutils.Euler(rot_euler, "XYZ").to_matrix()
    ctr = mathutils.Vector(center)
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
                tp = max(0.22, min(1.35, 0.85 + pinch_x * (lx / max(radii[0], 1e-4))))
                ly *= tp
                lz *= tp
            wp = ctr + mat @ mathutils.Vector((lx, ly, lz))
            ring.append(bm.verts.new((wp.x, wp.y, wp.z)))
        rings.append(ring)

    for iv in range(v_seg):
        va = v0 + (v1 - v0) * (iv / float(v_seg))
        vb = v0 + (v1 - v0) * ((iv + 1) / float(v_seg))
        for iu in range(u_seg):
            ju = (iu + 1) % u_seg
            ua = u0 + (u1 - u0) * (iu / float(u_seg))
            ub = u0 + (u1 - u0) * ((iu + 1) / float(u_seg))
            try:
                f = bm.faces.new([rings[iv][iu], rings[iv][ju], rings[iv + 1][ju], rings[iv + 1][iu]])
                f.smooth = True
                for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = vcol
            except ValueError:
                pass


def _finalize_obj(bm: bmesh.types.BMesh, name: str, ao_fn=None) -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.calc_loop_triangles()

    if ao_fn is not None and mesh.color_attributes:
        ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
        mesh.color_attributes.active_color = ca
        verts = mesh.vertices
        for poly in mesh.polygons:
            for li in poly.loop_indices:
                vi = mesh.loops[li].vertex_index
                co = verts[vi].co
                no = verts[vi].normal
                c = ca.data[li].color
                ao = float(max(0.55, min(1.0, ao_fn(co, no))))
                ca.data[li].color = (c[0], c[1], c[2], ao)

    tris = len(obj.data.loop_triangles)
    xs = [v.co.x for v in mesh.vertices]
    ys = [v.co.y for v in mesh.vertices]
    zs = [v.co.z for v in mesh.vertices]
    unity_bounds = (min(xs), max(xs), min(zs), max(zs), min(ys), max(ys))
    return obj, tris, unity_bounds


# =============================================================================
# 1. Ch.1 首页/换装 3D 奶油甜心精品屋微缩沙盘 (room_ch1_boutique.fbx)
# =============================================================================
def build_room_ch1_boutique() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)

    _add_cylinder(bm, (0.0, 0.0, -0.070), 0.755, 0.735, 0.140, 32, ROOM_SLOTS["marble"], radial_top_uv=True)
    _add_cylinder(bm, (0.0, 0.0, -0.015), 0.768, 0.758, 0.028, 32, ROOM_SLOTS["gold"], cap_ends=False)
    _add_cylinder(bm, (0.0, 0.0, -0.125), 0.805, 0.780, 0.030, 32, ROOM_SLOTS["gold"], cap_ends=True)
    _add_box(bm, (0.0, 0.30, -0.180), (7.6, 6.8, 0.08), ROOM_SLOTS["floor"], smooth=False)

    rug_pts = []
    r_seg = 28
    for ir, (rx, ry, z) in enumerate([(1.52, 1.18, -0.140), (1.50, 1.16, -0.128)]):
        rug_pts.append([bm.verts.new((rx * math.cos(2 * math.pi * i / r_seg),
                                      0.06 + ry * math.sin(2 * math.pi * i / r_seg), z)) for i in range(r_seg)])
    u0, v0, u1, v1 = ROOM_SLOTS["rug"]
    vc = bm.verts.new((0.0, 0.06, -0.126))
    for i in range(r_seg):
        j = (i + 1) % r_seg
        for f in (bm.faces.new([rug_pts[0][i], rug_pts[0][j], rug_pts[1][j], rug_pts[1][i]]),
                  bm.faces.new([rug_pts[1][i], rug_pts[1][j], vc])):
            f.smooth = True
            for lp in f.loops:
                co = lp.vert.co
                tu = max(0.0, min(1.0, 0.5 + 0.46 * (co.x / 1.52)))
                tv = max(0.0, min(1.0, 0.5 + 0.46 * ((co.y - 0.06) / 1.18)))
                lp[uv_layer].uv = (u0 + (u1 - u0) * tu, v0 + (v1 - v0) * tv)
                lp[col_layer] = WHITE_AO

    w_seg, w_rad, wall_cy = 20, 3.25, -0.55
    ang_min, ang_max = math.radians(-68), math.radians(68)
    for zb0, zb1, slot in [(-0.14, 1.06, ROOM_SLOTS["wainscot"]), (1.06, 4.30, ROOM_SLOTS["wall"])]:
        su0, sv0, su1, sv1 = slot
        r_lo, r_hi = [], []
        for i in range(w_seg + 1):
            ang = ang_min + (ang_max - ang_min) * (i / float(w_seg))
            x, y = w_rad * math.sin(ang), wall_cy + w_rad * math.cos(ang)
            r_lo.append(bm.verts.new((x, y, zb0)))
            r_hi.append(bm.verts.new((x, y, zb1)))
        for i in range(w_seg):
            ua = su0 + (su1 - su0) * ((i % 4) / 4.0)
            ub = su0 + (su1 - su0) * (((i % 4) + 1) / 4.0)
            f = bm.faces.new([r_lo[i + 1], r_lo[i], r_hi[i], r_hi[i + 1]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ub, sv0), (ua, sv0), (ua, sv1), (ub, sv1)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    for rail_z, rail_r, rail_slot in [(1.06, 0.032, ROOM_SLOTS["gold"]), (3.95, 0.055, ROOM_SLOTS["wainscot"])]:
        r_pts = [
            mathutils.Vector(((w_rad - 0.03) * math.sin(ang_min + (ang_max - ang_min) * (i / 18.0)),
                              wall_cy + (w_rad - 0.03) * math.cos(ang_min + (ang_max - ang_min) * (i / 18.0)),
                              rail_z))
            for i in range(19)
        ]
        _add_tube_along_path(bm, r_pts, [rail_r] * 19, segs=6, uv_rect=rail_slot, cap_ends=False)

    win_y, win_w, win_z0, win_z_arch, arch_seg = 2.52, 0.84, 0.92, 2.24, 12
    v_bl, v_br = bm.verts.new((-win_w, win_y, win_z0)), bm.verts.new((+win_w, win_y, win_z0))
    arch_vs = [bm.verts.new((win_w * math.cos(math.pi * i / arch_seg), win_y,
                             win_z_arch + win_w * 0.88 * math.sin(math.pi * i / arch_seg))) for i in range(arch_seg + 1)]
    v_mid = bm.verts.new((0.0, win_y, win_z_arch))
    sku0, skv0, sku1, skv1 = ROOM_SLOTS["sky"]
    win_faces = [bm.faces.new([v_br, v_bl, arch_vs[-1], v_mid]), bm.faces.new([v_br, v_mid, arch_vs[0]])]
    for i in range(arch_seg):
        win_faces.append(bm.faces.new([v_mid, arch_vs[i], arch_vs[i + 1]]))
    for f in win_faces:
        f.smooth = False
        for lp in f.loops:
            p = lp.vert.co
            tu = max(0.0, min(1.0, (p.x + win_w) / (2.0 * win_w)))
            tv = max(0.0, min(1.0, (p.z - win_z0) / (win_z_arch + win_w * 0.88 - win_z0)))
            lp[uv_layer].uv = (sku0 + (sku1 - sku0) * tu, skv0 + (skv1 - skv0) * tv)
            lp[col_layer] = WHITE_AO

    frame_pts = [mathutils.Vector((-win_w, win_y - 0.04, win_z0))] + [
        mathutils.Vector((win_w * math.cos(math.pi * i / arch_seg), win_y - 0.04,
                          win_z_arch + win_w * 0.88 * math.sin(math.pi * i / arch_seg)))
        for i in range(arch_seg, -1, -1)
    ] + [mathutils.Vector((win_w, win_y - 0.04, win_z0))]
    _add_tube_along_path(bm, frame_pts, [0.055] * len(frame_pts), segs=6, uv_rect=ROOM_SLOTS["wainscot"], cap_ends=True)
    _add_box(bm, (0.0, win_y - 0.09, win_z0 - 0.03), (1.92, 0.24, 0.09), ROOM_SLOTS["wainscot"], bevel=0.015)
    _add_box(bm, (0.0, win_y - 0.02, 1.94), (0.035, 0.035, 2.02), ROOM_SLOTS["gold"])
    _add_box(bm, (0.0, win_y - 0.02, 1.58), (1.66, 0.035, 0.035), ROOM_SLOTS["gold"])
    _add_box(bm, (0.0, win_y - 0.02, 2.24), (1.66, 0.035, 0.035), ROOM_SLOTS["gold"])

    for side in (-1.0, 1.0):
        c_rows, c_cols = 7, 7
        c_grid = []
        for ir in range(c_rows):
            tz = ir / float(c_rows - 1)
            z = -0.12 + tz * 3.16
            pinch = math.exp(-(((z - 1.28) / 0.42) ** 2))
            x_in = side * (0.76 + 0.26 * pinch + 0.14 * (1.0 - tz) * 0.35)
            x_out = side * (1.28 - 0.10 * pinch)
            c_grid.append([
                bm.verts.new((
                    x_in + (x_out - x_in) * (ic / float(c_cols - 1)),
                    win_y - 0.18 - 0.06 * math.sin((ic / float(c_cols - 1)) * math.pi)
                    + 0.045 * math.sin((ic / float(c_cols - 1)) * 3.0 * math.pi) * (1.0 - 0.45 * pinch),
                    z,
                ))
                for ic in range(c_cols)
            ])
        cu0, cv0, cu1, cv1 = ROOM_SLOTS["curtain"]
        for ir in range(c_rows - 1):
            va, vb = cv0 + (cv1 - cv0) * (ir / float(c_rows - 1)), cv0 + (cv1 - cv0) * ((ir + 1) / float(c_rows - 1))
            for ic in range(c_cols - 1):
                ua, ub = cu0 + (cu1 - cu0) * (ic / float(c_cols - 1)), cu0 + (cu1 - cu0) * ((ic + 1) / float(c_cols - 1))
                v_a, v_b, v_c, v_d = c_grid[ir][ic], c_grid[ir][ic + 1], c_grid[ir + 1][ic + 1], c_grid[ir + 1][ic]
                f = bm.faces.new([v_a, v_b, v_c, v_d] if side > 0 else [v_b, v_a, v_d, v_c])
                f.smooth = True
                for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = WHITE_AO
        _add_cylinder(bm, (side * 1.08, win_y - 0.21, 1.28), 0.14, 0.14, 0.045, 10, ROOM_SLOTS["gold"],
                      rot_euler=(0.0, side * 0.25, 0.0), cap_ends=False)

    rail_a, rail_b = mathutils.Vector((-1.68, 0.92, -0.14)), mathutils.Vector((-1.02, 1.48, -0.14))
    rail_top_a, rail_top_b = mathutils.Vector((-1.68, 0.92, 1.42)), mathutils.Vector((-1.02, 1.48, 1.42))
    rail_path = [rail_a, rail_top_a, mathutils.Vector((-1.60, 0.99, 1.50)), mathutils.Vector((-1.10, 1.41, 1.50)), rail_top_b, rail_b]
    _add_tube_along_path(bm, rail_path, [0.024] * len(rail_path), segs=7, uv_rect=ROOM_SLOTS["gold"])
    _add_cylinder(bm, (rail_a.x, rail_a.y, -0.12), 0.10, 0.09, 0.036, 10, ROOM_SLOTS["marble"])
    _add_cylinder(bm, (rail_b.x, rail_b.y, -0.12), 0.10, 0.09, 0.036, 10, ROOM_SLOTS["marble"])
    _add_tube_along_path(bm, [rail_a + mathutils.Vector((0, 0, 0.08)), rail_b + mathutils.Vector((0, 0, 0.08))],
                         [0.016, 0.016], segs=6, uv_rect=ROOM_SLOTS["gold"])
    for slot_k, s_col in [(ROOM_SLOTS["gift_b"], 0.28), (ROOM_SLOTS["gift_a"], 0.50), (ROOM_SLOTS["gift_c"], 0.72)]:
        p_h = rail_top_a.lerp(rail_top_b, s_col) + mathutils.Vector((0.0, 0.0, 0.07))
        _add_cylinder(bm, (p_h.x, p_h.y, p_h.z - 0.34), 0.18, 0.08, 0.56, 8, slot_k, rot_euler=(0, 0, math.radians(-38)))
        _add_box(bm, (p_h.x, p_h.y, p_h.z - 0.04), (0.04, 0.22, 0.04), ROOM_SLOTS["gold"], rot_euler=(0, 0, math.radians(-38)))

    _add_cylinder(bm, (1.16, 0.76, 0.400), 0.30, 0.30, 0.040, 16, ROOM_SLOTS["marble"], radial_top_uv=True)
    _add_cylinder(bm, (1.16, 0.76, 0.400), 0.31, 0.31, 0.025, 16, ROOM_SLOTS["gold"], cap_ends=False)
    _add_cylinder(bm, (1.16, 0.76, 0.130), 0.045, 0.036, 0.500, 10, ROOM_SLOTS["gold"])
    _add_cylinder(bm, (1.16, 0.76, -0.120), 0.21, 0.18, 0.040, 14, ROOM_SLOTS["gold"])

    _add_box(bm, (1.50, 1.32, 0.08), (0.48, 0.46, 0.44), ROOM_SLOTS["gift_a"], bevel=0.025, rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.50, 1.32, 0.31), (0.51, 0.49, 0.07), ROOM_SLOTS["gift_a"], bevel=0.015, rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.50, 1.32, 0.09), (0.50, 0.07, 0.46), ROOM_SLOTS["gold"], rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.46, 1.30, 0.50), (0.36, 0.34, 0.32), ROOM_SLOTS["gift_b"], bevel=0.020, rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.46, 1.30, 0.67), (0.39, 0.37, 0.05), ROOM_SLOTS["gift_b"], bevel=0.012, rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.46, 1.30, 0.51), (0.06, 0.36, 0.34), ROOM_SLOTS["gold"], rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.12, 1.56, 0.01), (0.30, 0.30, 0.30), ROOM_SLOTS["gift_c"], bevel=0.018, rot_euler=(0, 0, math.radians(24)))

    arch_pts = [mathutils.Vector((-2.15 + 4.30 * (i / 14.0), 1.65 + 0.25 * math.cos(((i / 14.0) - 0.5) * math.pi),
                                  3.22 - 0.38 * math.sin((i / 14.0) * math.pi))) for i in range(15)]
    _add_tube_along_path(bm, arch_pts, [0.012] * len(arch_pts), segs=5, uv_rect=ROOM_SLOTS["gold"], cap_ends=False)
    for i in range(1, 14, 2):
        p = arch_pts[i]
        _add_ellipsoid(bm, (p.x, p.y, p.z - 0.048), (0.036, 0.036, 0.044), ROOM_SLOTS["bulb"], u_seg=6, v_seg=4)

    def room_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        if co.z < -0.08:
            r_plinth = math.hypot(co.x, co.y)
            if 0.72 < r_plinth < 1.15:
                ao *= (1.0 - 0.22 * math.exp(-(((r_plinth - 0.80) / 0.14) ** 2)))
        if co.y > 1.80:
            if co.z < 0.25:
                ao *= (0.82 + 0.18 * max(0.0, (co.z + 0.14) / 0.39))
            elif co.z > 3.55:
                ao *= (1.0 - 0.14 * min(1.0, (co.z - 3.55) / 0.75))
        if no.z < -0.35:
            ao *= 0.84
        return ao

    return _finalize_obj(bm, "Room_Ch1_Boutique", ao_fn=room_ao)


# =============================================================================
# 2. Phase 0.5 奢华暖焦糖木 × 烟熏丁香粉凹槽 3D 精品衣柜格 (rack_ch1_wardrobe.fbx)
#    精确尺寸：宽 1.06 (X∈[-0.53,+0.53]), 高 5.45 (Y∈[0.0,5.45]), 深 0.90 (Z∈[-0.45,+0.45])
#    水平古董香槟金挂杆：Y=5.08, Z=-0.04，正面开口朝 Unity -Z！
# =============================================================================
def build_rack_ch1_wardrobe() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()

    # 1) 烟熏丁香粉/暖鸽紫深凹槽背板（面向 -Y，位于 Blender Y=+0.39，中明度低饱和度托起全色系胖嘟嘟混元裙！）
    _add_box(bm, (0.0, 0.405, 2.725), (1.00, 0.09, 5.18), RACK_SLOTS["alcove"], smooth=False)
    # 凹槽内柔和装饰焦糖木框线
    _add_box(bm, (0.0, 0.355, 0.24), (0.92, 0.018, 0.040), RACK_SLOTS["wood"])
    _add_box(bm, (0.0, 0.355, 4.92), (0.92, 0.018, 0.040), RACK_SLOTS["wood"])

    # 2) 左右圆润焦糖实木隔板（精确外缘 X = ±0.530 无缝平铺 3~8 列！）
    for s in (-1.0, 1.0):
        # 实木侧板（宽 0.048 -> 内侧 0.482, 外侧 0.530）
        _add_box(bm, (s * 0.506, 0.020, 2.68), (0.048, 0.860, 5.30), RACK_SLOTS["wood"], bevel=0.013, bevel_segs=2)
        # 侧板前沿古董香槟金细线脚（精致温暖分列边界！）
        _add_box(bm, (s * 0.506, -0.415, 2.65), (0.022, 0.022, 4.94), RACK_SLOTS["gold"], bevel=0.004)
        # 内柱脚与柱头雕花金饰块
        _add_box(bm, (s * 0.478, -0.365, 0.22), (0.020, 0.12, 0.13), RACK_SLOTS["gold"], bevel=0.005)
        _add_box(bm, (s * 0.478, -0.365, 5.06), (0.020, 0.12, 0.13), RACK_SLOTS["gold"], bevel=0.005)

    # 3) 底部稳固焦糖实木阶梯底板 (Z ∈ [0.00, 0.155]) + 双道古董金踢脚线
    _add_box(bm, (0.0, 0.000, 0.078), (1.060, 0.900, 0.156), RACK_SLOTS["wood"], bevel=0.016, bevel_segs=2)
    _add_box(bm, (0.0, -0.440, 0.134), (1.056, 0.022, 0.026), RACK_SLOTS["gold"], bevel=0.004)
    _add_box(bm, (0.0, -0.440, 0.026), (1.056, 0.022, 0.024), RACK_SLOTS["gold"], bevel=0.004)

    # 4) 顶部豪华法式木雕花冠楣 (Z ∈ [5.16, 5.45]) + 甜美波浪木花边 + 古董香槟金圆拱线脚！
    _add_box(bm, (0.0, 0.005, 5.375), (1.060, 0.890, 0.150), RACK_SLOTS["wood"], bevel=0.016, bevel_segs=2)
    # 顶冠前挑法式双阶雕花檐口
    _add_box(bm, (0.0, -0.425, 5.425), (1.060, 0.070, 0.046), RACK_SLOTS["wood"], bevel=0.010)
    _add_box(bm, (0.0, -0.446, 5.388), (1.056, 0.026, 0.024), RACK_SLOTS["gold"], bevel=0.004)
    # 可爱波浪木雕檐边（5 瓣饱满小扇贝沿前额垂下，童话精品屋灵魂细节！）
    for k in range(5):
        sx = -0.38 + k * 0.19
        _add_cylinder(bm, (sx, -0.415, 5.285), 0.098, 0.098, 0.044, 10, RACK_SLOTS["wood"],
                      rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 优雅弧形古董金拱条（X∈[-0.48, +0.48]）
    arch_pts = [
        mathutils.Vector((-0.48 + 0.96 * (i / 12.0), -0.412, 5.15 + 0.12 * math.sin((i / 12.0) * math.pi)))
        for i in range(13)
    ]
    _add_tube_along_path(bm, arch_pts, [0.020] * len(arch_pts), segs=6, uv_rect=RACK_SLOTS["gold"])
    # 拱顶居中古董金珍珠雕花徽扣
    _add_ellipsoid(bm, (0.0, -0.436, 5.31), (0.056, 0.024, 0.044), RACK_SLOTS["gold"], u_seg=10, v_seg=5)
    _add_ellipsoid(bm, (0.0, -0.452, 5.31), (0.026, 0.016, 0.026), RACK_SLOTS["pearl"], u_seg=8, v_seg=4)

    # 5) 水平拉丝古董香槟金挂杆：精确位于 Unity Y = 5.080, Z = -0.040！
    _add_cylinder(
        bm, (0.0, -0.040, 5.080), 0.028, 0.028, 0.99, 14,
        RACK_SLOTS["gold"], rot_euler=(0.0, math.pi * 0.5, 0.0), cap_ends=False,
    )
    for s in (-1.0, 1.0):
        _add_cylinder(
            bm, (s * 0.478, -0.040, 5.080), 0.052, 0.038, 0.040, 10,
            RACK_SLOTS["gold"], rot_euler=(0.0, s * math.pi * 0.5, 0.0), cap_ends=True,
        )

    def rack_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        if co.y > 0.26:
            d_side = max(0.0, abs(co.x) - 0.34) / 0.19
            ao *= (1.0 - 0.24 * d_side)
            if co.z > 4.80:
                ao *= (1.0 - 0.26 * min(1.0, (co.z - 4.80) / 0.45))
            elif co.z < 0.40:
                ao *= (1.0 - 0.20 * min(1.0, (0.40 - co.z) / 0.40))
        if no.z < -0.35:
            ao *= 0.78
        return ao

    return _finalize_obj(bm, "Rack_Ch1_Wardrobe", ao_fn=rack_ao)


# =============================================================================
# 2B. NEW 温馨 3D 关卡精品屋环绕背景 (board_room_ch1.fbx, ~1,800 tris)
#     - 精准包裹 3~8 列衣柜架 (衣柜坐于 Y=0..5.45, Z∈[-0.45,+0.45])
#     - 后墙 Z=+0.66, 两侧天鹅绒窗帘 Z=+0.54 (绝不穿插 8 列衣柜!), 顶置暖金串灯 Y=5.82..6.50,
#       焦糖实木地台 Y∈[-1.22, 0.00], 温暖蜂蜜橡木地板 Y=-1.22 + 柔粉编织地毯托起手持转台与临时钩！
# =============================================================================
def build_board_room_ch1() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)

    # 1) 宽阔法式暖腮红拿铁壁板后墙 (Blender Y = +0.66, X ∈ [-11, +11], Z ∈ [-4.5, +12.0])
    #    用 4 列平铺 UV 让法式护墙板框线精致不拉伸！
    wall_y = 0.66
    x_strips = [-11.0, -5.5, 0.0, 5.5, 11.0]
    wu0, wv0, wu1, wv1 = BOARD_ROOM_SLOTS["wall"]
    for i in range(4):
        xa, xb = x_strips[i], x_strips[i + 1]
        v0 = bm.verts.new((xb, wall_y, -4.5))
        v1 = bm.verts.new((xa, wall_y, -4.5))
        v2 = bm.verts.new((xa, wall_y, 12.0))
        v3 = bm.verts.new((xb, wall_y, 12.0))
        f = bm.faces.new([v0, v1, v2, v3])
        f.smooth = False
        for lp, uv in zip(f.loops, [(wu1, wv0), (wu0, wv0), (wu0, wv1), (wu1, wv1)]):
            lp[uv_layer].uv = uv
            lp[col_layer] = WHITE_AO

    # 后墙水平焦糖实木腰线与顶部雕花檐口
    _add_box(bm, (0.0, wall_y - 0.06, 1.50), (22.0, 0.12, 0.14), BOARD_ROOM_SLOTS["dais"], bevel=0.02)
    _add_box(bm, (0.0, wall_y - 0.08, 6.75), (22.0, 0.18, 0.22), BOARD_ROOM_SLOTS["dais"], bevel=0.03)
    _add_box(bm, (0.0, wall_y - 0.14, 6.66), (22.0, 0.06, 0.06), BOARD_ROOM_SLOTS["gold"])

    # 2) 左右两侧优雅垂坠玫瑰蜜桃天鹅绒落地窗帘 (Z=+0.50..+0.60，位于衣柜后方绝不遮挡，左右如剧院般温柔包框！)
    for side in (-1.0, 1.0):
        c_rows, c_cols = 8, 8
        c_grid = []
        for ir in range(c_rows):
            tz = ir / float(c_rows - 1)
            z = -1.25 + tz * 9.80
            pinch = math.exp(-(((z - 3.15) / 1.15) ** 2))
            # 内缘约 ±2.62 (顶部垂帘微微向内聚拢至 ±2.45，5列衣柜 ±2.65 两侧清晰露出丝绒红粉幕帘；8列衣柜在 Z=-0.45..+0.45 完美前置 0 穿插！)
            top_in = 0.25 * max(0.0, (tz - 0.65) / 0.35)
            x_in = side * (2.68 - top_in + 0.38 * pinch)
            x_out = side * (6.90 - 0.20 * pinch)
            row_vs = []
            for ic in range(c_cols):
                tx = ic / float(c_cols - 1)
                x = x_in + (x_out - x_in) * tx
                pleat_y = 0.12 * math.sin(tx * 4.0 * math.pi) * (1.0 - 0.35 * pinch)
                y = wall_y - 0.14 - 0.06 * math.sin(tx * math.pi) + pleat_y
                row_vs.append(bm.verts.new((x, y, z)))
            c_grid.append(row_vs)
        cu0, cv0, cu1, cv1 = BOARD_ROOM_SLOTS["curtain"]
        for ir in range(c_rows - 1):
            va, vb = cv0 + (cv1 - cv0) * (ir / float(c_rows - 1)), cv0 + (cv1 - cv0) * ((ir + 1) / float(c_rows - 1))
            for ic in range(c_cols - 1):
                ua, ub = cu0 + (cu1 - cu0) * (ic / float(c_cols - 1)), cu0 + (cu1 - cu0) * ((ic + 1) / float(c_cols - 1))
                v_a, v_b, v_c, v_d = c_grid[ir][ic], c_grid[ir][ic + 1], c_grid[ir + 1][ic + 1], c_grid[ir + 1][ic]
                f = bm.faces.new([v_a, v_b, v_c, v_d] if side > 0 else [v_b, v_a, v_d, v_c])
                f.smooth = True
                for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = WHITE_AO
        # 古董香槟金丝绒窗帘绑带环
        _add_cylinder(bm, (side * 4.25, wall_y - 0.18, 3.15), 0.36, 0.36, 0.10, 12, BOARD_ROOM_SLOTS["gold"],
                      rot_euler=(0.0, side * 0.22, 0.0), cap_ends=False)

    # 3) 顶部跨衣柜梦幻暖金仙女串灯花环拱 (X∈[-5.2,+5.2], Y∈[5.85,6.55], Z=+0.15)
    n_g = 16
    garland_pts = []
    for i in range(n_g + 1):
        t = i / float(n_g)
        x = -5.2 + 10.4 * t
        # 双波浪优雅垂弧（中低两侧高，恰好温柔环绕顶部 HUD 与衣柜冠顶！）
        sag = 0.42 * abs(math.sin(t * 2.0 * math.pi))
        z = 6.52 - sag
        y = 0.20 + 0.12 * math.cos((t - 0.5) * math.pi)
        garland_pts.append(mathutils.Vector((x, y, z)))
    _add_tube_along_path(bm, garland_pts, [0.022] * len(garland_pts), segs=5, uv_rect=BOARD_ROOM_SLOTS["gold"], cap_ends=False)
    for i in range(1, n_g):
        if i % 2 == 1:
            p = garland_pts[i]
            _add_ellipsoid(bm, (p.x, p.y, p.z - 0.095), (0.078, 0.078, 0.096), BOARD_ROOM_SLOTS["bulb"], u_seg=6, v_seg=4)

    # 4) 焦糖实木精品衣柜底座阶梯地台 (Z ∈ [-1.22, 0.00], 严丝合缝托住 Y=0.00 的衣柜架，彻底告别浮空！)
    _add_box(bm, (0.0, 0.06, -0.61), (11.2, 1.24, 1.22), BOARD_ROOM_SLOTS["dais"], bevel=0.035, bevel_segs=2)
    # 地台前沿两道复古古董香槟金饰线
    _add_box(bm, (0.0, -0.57, -0.06), (11.2, 0.05, 0.07), BOARD_ROOM_SLOTS["gold"], bevel=0.01)
    _add_box(bm, (0.0, -0.57, -1.12), (11.2, 0.05, 0.07), BOARD_ROOM_SLOTS["gold"], bevel=0.01)

    # 5) 温暖蜂蜜橡木拼花前景地板 (Z = -1.22, 铺满下屏至 Y=-6.5，稳托手持裙展示台与黄铜临时挂钩！)
    _add_box(bm, (0.0, -3.50, -1.32), (22.0, 7.20, 0.20), BOARD_ROOM_SLOTS["floor"], smooth=False)

    # 6) 前景柔粉奶油编织椭圆地毯（居中铺于手持裙圆台与黄铜挂钩下方 Z = -1.205, Y = -1.65）
    r_seg = 28
    rx_r, ry_r, cy_r = 3.35, 1.48, -1.70
    ring_lo = [bm.verts.new((rx_r * math.cos(2 * math.pi * i / r_seg), cy_r + ry_r * math.sin(2 * math.pi * i / r_seg), -1.220)) for i in range(r_seg)]
    ring_hi = [bm.verts.new((rx_r * 0.99 * math.cos(2 * math.pi * i / r_seg), cy_r + ry_r * 0.99 * math.sin(2 * math.pi * i / r_seg), -1.198)) for i in range(r_seg)]
    vc = bm.verts.new((0.0, cy_r, -1.194))
    ru0, rv0, ru1, rv1 = BOARD_ROOM_SLOTS["rug"]
    for i in range(r_seg):
        j = (i + 1) % r_seg
        for f in (bm.faces.new([ring_lo[i], ring_lo[j], ring_hi[j], ring_hi[i]]),
                  bm.faces.new([ring_hi[i], ring_hi[j], vc])):
            f.smooth = True
            for lp in f.loops:
                co = lp.vert.co
                tu = max(0.0, min(1.0, 0.5 + 0.46 * (co.x / rx_r)))
                tv = max(0.0, min(1.0, 0.5 + 0.46 * ((co.y - cy_r) / ry_r)))
                lp[uv_layer].uv = (ru0 + (ru1 - ru0) * tu, rv0 + (rv1 - rv0) * tv)
                lp[col_layer] = WHITE_AO

    def board_room_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        # 地台与地板交界柔和阴影
        if co.z < -1.10 and -1.15 < co.y < -0.45:
            ao *= (1.0 - 0.26 * math.exp(-(((co.y + 0.58) / 0.25) ** 2)))
        # 背景墙顶部柔和压暗让金色串灯发光感更强
        if co.y > 0.50 and co.z > 6.8:
            ao *= (1.0 - 0.16 * min(1.0, (co.z - 6.8) / 3.5))
        if no.z < -0.35:
            ao *= 0.80
        return ao

    return _finalize_obj(bm, "Board_Room_Ch1", ao_fn=board_room_ao)


# =============================================================================
# 3–12. 衣架 / 手持展台 / 临时挂钩 / 4 动态机制件 / 3 挂件
# =============================================================================
def build_hanger_ch1_gold() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    hook_pts = [
        mathutils.Vector((-0.032, 0.0, -0.008)),
        mathutils.Vector((-0.034, 0.0,  0.018)),
        mathutils.Vector((-0.013, 0.0,  0.032)),
        mathutils.Vector(( 0.015, 0.0,  0.028)),
        mathutils.Vector(( 0.026, 0.0,  0.006)),
        mathutils.Vector(( 0.006, 0.0, -0.018)),
        mathutils.Vector(( 0.000, 0.0, -0.044)),
        mathutils.Vector(( 0.000, 0.0, -0.074)),
    ]
    _add_tube_along_path(bm, hook_pts, [0.0105] * len(hook_pts), segs=6, uv_rect=RACK_SLOTS["gold"])

    # 匹配胖嘟嘟 0.86 宽混元裙的饱满圆润香槟金精品衣架（宽 0.50）
    arm_pts = [
        mathutils.Vector((-0.245, 0.0, -0.164)),
        mathutils.Vector((-0.170, 0.0, -0.122)),
        mathutils.Vector((-0.085, 0.0, -0.088)),
        mathutils.Vector(( 0.000, 0.0, -0.074)),
        mathutils.Vector(( 0.085, 0.0, -0.088)),
        mathutils.Vector(( 0.170, 0.0, -0.122)),
        mathutils.Vector(( 0.245, 0.0, -0.164)),
        mathutils.Vector(( 0.222, 0.0, -0.178)),
        mathutils.Vector(( 0.000, 0.0, -0.180)),
        mathutils.Vector((-0.222, 0.0, -0.178)),
    ]
    arm_r = [0.014, 0.0145, 0.015, 0.016, 0.015, 0.0145, 0.014, 0.0115, 0.0105, 0.0115]
    _add_tube_along_path(bm, arm_pts, arm_r, segs=6, uv_rect=RACK_SLOTS["gold"], closed_loop=True)
    _add_ellipsoid(bm, (0.0, -0.015, -0.072), (0.024, 0.018, 0.024), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)
    return _finalize_obj(bm, "Hanger_Ch1_Gold", ao_fn=lambda co, no: 0.90 + 0.10 * max(0.0, no.z))


def build_plinth_held_dress() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    _add_cylinder(bm, (0.0, 0.0, -0.055), 0.49, 0.47, 0.110, 20, RACK_SLOTS["marble"], radial_top_uv=True)
    _add_cylinder(bm, (0.0, 0.0, -0.016), 0.508, 0.498, 0.032, 20, RACK_SLOTS["gold"], cap_ends=False)
    _add_cylinder(bm, (0.0, 0.0, -0.140), 0.548, 0.505, 0.080, 20, RACK_SLOTS["gold"], cap_ends=True)
    for k in range(8):
        ang = k * math.pi * 0.25
        _add_ellipsoid(bm, (0.498 * math.cos(ang), 0.498 * math.sin(ang), -0.072),
                       (0.025, 0.025, 0.025), RACK_SLOTS["pearl"], u_seg=5, v_seg=3)
    return _finalize_obj(bm, "Plinth_Held_Dress",
                         ao_fn=lambda co, no: (0.80 if -0.115 < co.z < -0.085 else 1.0) * (0.78 if no.z < -0.4 else 1.0))


def build_mech_temp_hook() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    _add_cylinder(bm, (0.0, 0.0, 0.024), 0.265, 0.255, 0.048, 20, RACK_SLOTS["gold"], cap_ends=True)
    _add_cylinder(bm, (0.0, 0.0, 0.062), 0.230, 0.215, 0.036, 18, RACK_SLOTS["marble"], radial_top_uv=True)
    _add_cylinder(bm, (0.0, 0.055, 0.110), 0.054, 0.032, 0.070, 12, RACK_SLOTS["gold"])
    stem_pts = [
        mathutils.Vector((0.0,  0.055, 0.12)),
        mathutils.Vector((0.0,  0.055, 0.58)),
        mathutils.Vector((0.0,  0.050, 0.98)),
        mathutils.Vector((0.0,  0.025, 1.085)),
        mathutils.Vector((0.0, -0.030, 1.125)),
        mathutils.Vector((0.0, -0.095, 1.105)),
        mathutils.Vector((0.0, -0.135, 1.055)),
        mathutils.Vector((0.0, -0.142, 1.005)),
        mathutils.Vector((0.0, -0.120, 0.988)),
    ]
    stem_r = [0.025, 0.021, 0.019, 0.018, 0.017, 0.016, 0.015, 0.014, 0.013]
    _add_tube_along_path(bm, stem_pts, stem_r, segs=8, uv_rect=RACK_SLOTS["gold"])
    _add_ellipsoid(bm, (0.0, 0.055, 0.58), (0.036, 0.036, 0.025), RACK_SLOTS["gold"], u_seg=8, v_seg=5)
    _add_ellipsoid(bm, (0.0, -0.118, 0.986), (0.024, 0.024, 0.024), RACK_SLOTS["pearl"], u_seg=8, v_seg=5)
    return _finalize_obj(bm, "Mech_Temp_Hook", ao_fn=lambda co, no: 0.84 + 0.16 * min(1.0, co.z / 0.25))


def build_mech_parcel_flap() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    _add_box(bm, (0.0, 0.0, -0.02), (0.68, 0.46, 0.62), RACK_SLOTS["parcel"], bevel=0.048, bevel_segs=2)
    _add_box(bm, (-0.18, 0.0, 0.315), (0.34, 0.48, 0.044), RACK_SLOTS["parcel"], bevel=0.012, rot_euler=(0.0, -0.11, 0.0))
    _add_box(bm, ( 0.18, 0.0, 0.315), (0.34, 0.48, 0.044), RACK_SLOTS["parcel"], bevel=0.012, rot_euler=(0.0,  0.11, 0.0))
    _add_box(bm, (0.0, 0.0, -0.02), (0.12, 0.485, 0.65), RACK_SLOTS["ribbon"], bevel=0.008)
    _add_box(bm, (0.0, 0.0, -0.02), (0.705, 0.12, 0.65), RACK_SLOTS["ribbon"], bevel=0.008)
    _add_ellipsoid(bm, (0.0, 0.0, 0.365), (0.044, 0.038, 0.038), RACK_SLOTS["ribbon"], u_seg=6, v_seg=4)
    for s in (-1.0, 1.0):
        _add_ellipsoid(bm, (s * 0.104, 0.0, 0.388), (0.098, 0.048, 0.060), RACK_SLOTS["ribbon"],
                       u_seg=6, v_seg=4, rot_euler=(0.0, s * 0.22, 0.0), pinch_x=s * 0.50)
    return _finalize_obj(bm, "Mech_Parcel_Flap", ao_fn=lambda co, no: 0.85 + 0.15 * max(0.0, no.z * 0.5 + 0.5))


def build_mech_dust_cover() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)
    # 拓宽为饱满胖嘟嘟防尘衣罩 (宽 0.92, 深 0.56, y∈[-0.84, +0.02])，严密包裹 0.86×0.78 混元迷你裙！
    ns = 22
    profile = [
        (-0.840, 0.440, 0.250, 0.014),
        (-0.770, 0.462, 0.280, 0.016),
        (-0.580, 0.445, 0.275, 0.012),
        (-0.380, 0.410, 0.258, 0.006),
        (-0.200, 0.368, 0.232, 0.000),
        (-0.090, 0.292, 0.175, 0.000),
        (-0.022, 0.125, 0.088, 0.000),
        ( 0.010, 0.056, 0.048, 0.000),
    ]
    rings = []
    for z, rx, ry, sc in profile:
        ring = []
        for i in range(ns):
            th = -math.pi + (2.0 * math.pi * i) / ns
            wave = 1.0 + 0.022 * math.cos(10 * th) if z < -0.35 else 1.0
            zip_bump = 0.014 * math.exp(-((th / 0.16) ** 2))
            x = rx * wave * math.sin(th)
            y = -(ry * wave + zip_bump) * math.cos(th)
            zi = z - sc * math.cos(11 * th)
            ring.append(bm.verts.new((x, y, zi)))
        rings.append(ring)

    ou0, ov0, ou1, ov1 = RACK_SLOTS["organza"]
    for ir in range(len(rings) - 1):
        va, vb = ov0 + (ov1 - ov0) * (ir / float(len(rings) - 1)), ov0 + (ov1 - ov0) * ((ir + 1) / float(len(rings) - 1))
        for i in range(ns):
            j = (i + 1) % ns
            ua, ub = ou0 + (ou1 - ou0) * (i / float(ns)), ou0 + (ou1 - ou0) * ((i + 1) / float(ns))
            f = bm.faces.new([rings[ir][i], rings[ir][j], rings[ir + 1][j], rings[ir + 1][i]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    vc_bot = bm.verts.new((0.0, 0.0, -0.820))
    for i in range(ns):
        j = (i + 1) % ns
        f = bm.faces.new([rings[0][j], rings[0][i], vc_bot])
        f.smooth = True
        for lp in f.loops:
            lp[uv_layer].uv = ((ou0 + ou1) * 0.5, ov0 + 0.01)
            lp[col_layer] = WHITE_AO

    ring_pts = [mathutils.Vector((0.056 * math.cos(2 * math.pi * k / 10),
                                  0.048 * math.sin(2 * math.pi * k / 10), 0.012)) for k in range(10)]
    _add_tube_along_path(bm, ring_pts, [0.013] * 10, segs=5, uv_rect=RACK_SLOTS["gold"], closed_loop=True)
    return _finalize_obj(bm, "Mech_Dust_Cover", ao_fn=lambda co, no: 0.88 + 0.12 * max(0.0, no.z * 0.5 + 0.5))


def build_mech_bubble_orb() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.48)
    for f in bm.faces:
        f.smooth = True
        for lp in f.loops:
            p = lp.vert.co.normalized()
            lp[uv_layer].uv = (0.5 + math.atan2(p.x, -p.y) / (2.0 * math.pi),
                               0.5 + math.asin(max(-1.0, min(1.0, p.z))) / math.pi)
            lp[col_layer] = WHITE_AO
    return _finalize_obj(bm, "Mech_Bubble_Orb")


def build_mech_gold_chain() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    n_links = 7
    # 精确跨越宽 1.06 单列衣柜 (X ∈ [-0.530, +0.530])
    for i in range(n_links):
        t = i / float(n_links - 1)
        cx = -0.432 + 0.864 * t
        cz = -0.095 * math.sin(t * math.pi)
        dz_dx = -0.095 * math.pi * math.cos(t * math.pi) / 0.864
        rot = mathutils.Euler((0.0 if i % 2 == 0 else math.pi * 0.5, -math.atan(dz_dx), 0.0), "XYZ").to_matrix()
        ctr = mathutils.Vector((cx, 0.0, cz))
        pts = [ctr + rot @ mathutils.Vector((0.082 * math.cos(2 * math.pi * k / 8), 0.0, 0.040 * math.sin(2 * math.pi * k / 8))) for k in range(8)]
        _add_tube_along_path(bm, pts, [0.017] * 8, segs=4, uv_rect=RACK_SLOTS["gold"], closed_loop=True)
    for s in (-1.0, 1.0):
        _add_ellipsoid(bm, (s * 0.508, 0.0, 0.0), (0.022, 0.028, 0.028), RACK_SLOTS["gold"], u_seg=6, v_seg=4)
    return _finalize_obj(bm, "Mech_Gold_Chain", ao_fn=lambda co, no: 0.88 + 0.12 * max(0.0, no.z * 0.5 + 0.5))


def build_charm_ribbon_bow() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    _add_ellipsoid(bm, (0.0, -0.028, 0.0), (0.034, 0.024, 0.030), RACK_SLOTS["ribbon"], u_seg=8, v_seg=5)
    _add_ellipsoid(bm, (0.0, -0.048, 0.0), (0.016, 0.012, 0.016), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)
    for s in (-1.0, 1.0):
        _add_ellipsoid(bm, (s * 0.078, -0.034, 0.012), (0.078, 0.028, 0.052), RACK_SLOTS["ribbon"],
                       u_seg=8, v_seg=5, rot_euler=(0.0, s * 0.18, s * 0.24), pinch_x=s * 0.55)
        _add_ellipsoid(bm, (s * 0.044, -0.024, -0.074), (0.026, 0.012, 0.076), RACK_SLOTS["ribbon"],
                       u_seg=6, v_seg=4, rot_euler=(-0.10, -s * 0.28, 0.0))
    return _finalize_obj(bm, "Charm_Ribbon_Bow", ao_fn=lambda co, no: 0.85 + 0.15 * max(0.0, -no.y * 0.5 + 0.5))


def build_charm_pearl_brooch() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    _add_cylinder(bm, (0.0, -0.012, 0.0), 0.072, 0.076, 0.020, 16, RACK_SLOTS["gold"], rot_euler=(math.pi * 0.5, 0.0, 0.0))
    _add_ellipsoid(bm, (0.0, -0.028, 0.0), (0.046, 0.024, 0.056), RACK_SLOTS["ribbon"], u_seg=10, v_seg=5)
    for k in range(8):
        ang = (2.0 * math.pi * k) / 8.0
        _add_ellipsoid(bm, (0.068 * math.cos(ang), -0.024, 0.076 * math.sin(ang)),
                       (0.018, 0.016, 0.018), RACK_SLOTS["pearl"], u_seg=6, v_seg=3)
    _add_ellipsoid(bm, (0.0, -0.022, -0.108), (0.018, 0.016, 0.026), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)
    return _finalize_obj(bm, "Charm_Pearl_Brooch", ao_fn=lambda co, no: 0.86 + 0.14 * max(0.0, -no.y * 0.5 + 0.5))


def build_charm_lace_collar() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)
    ns, r_in, r_out = 24, 0.072, 0.168
    ring_in_hi, ring_mid, ring_out_hi, ring_out_lo = [], [], [], []
    for i in range(ns):
        th = -math.pi + (2.0 * math.pi * i) / ns
        s, c = math.sin(th), math.cos(th)
        petal = 0.016 * abs(math.sin(6.0 * th))
        front_dip = 0.036 * math.exp(-((th / 0.72) ** 2))
        ro = r_out + petal
        ring_in_hi.append(bm.verts.new((r_in * s, -r_in * c, 0.022 - 0.010 * front_dip)))
        ring_mid.append(bm.verts.new(((r_in + ro) * 0.5 * s, -(r_in + ro) * 0.5 * c, 0.002 - front_dip * 0.6)))
        ring_out_hi.append(bm.verts.new((ro * s, -ro * c, -0.032 - front_dip)))
        ring_out_lo.append(bm.verts.new(((ro - 0.006) * s, -(ro - 0.006) * c, -0.042 - front_dip)))

    pu0, pv0, pu1, pv1 = RACK_SLOTS["pearl"]
    strips = [ring_out_lo, ring_out_hi, ring_mid, ring_in_hi]
    for ir in range(3):
        va, vb = pv0 + (pv1 - pv0) * (ir / 3.0), pv0 + (pv1 - pv0) * ((ir + 1) / 3.0)
        for i in range(ns):
            j = (i + 1) % ns
            ua, ub = pu0 + (pu1 - pu0) * (i / float(ns)), pu0 + (pu1 - pu0) * ((i + 1) / float(ns))
            f = bm.faces.new([strips[ir][i], strips[ir][j], strips[ir + 1][j], strips[ir + 1][i]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    for k in range(8):
        th = -math.radians(105) + math.radians(210) * (k / 7.0)
        front_dip = 0.036 * math.exp(-((th / 0.72) ** 2))
        _add_ellipsoid(bm, (0.148 * math.sin(th), -0.148 * math.cos(th), -0.020 - front_dip),
                       (0.011, 0.011, 0.011), RACK_SLOTS["gold"], u_seg=5, v_seg=3)
    _add_ellipsoid(bm, (0.0, -0.115, -0.022), (0.026, 0.016, 0.022), RACK_SLOTS["gold"], u_seg=6, v_seg=4)
    _add_ellipsoid(bm, (0.0, -0.128, -0.022), (0.016, 0.012, 0.016), RACK_SLOTS["ribbon"], u_seg=6, v_seg=3)
    return _finalize_obj(bm, "Charm_Lace_Collar", ao_fn=lambda co, no: 0.86 + 0.14 * max(0.0, no.z * 0.5 + 0.5))


# =============================================================================
# Part C: Phase 0.5 关卡页大改造视觉 QA 拼图 (p05_board_overhaul_qa.png)
# =============================================================================
def _apply_tex_mat(obj: bpy.types.Object, png_path: Path | None, roughness: float = 0.68,
                   alpha: float = 1.0, base_mul: Tuple[float, float, float] | None = None,
                   use_vcol_ao: bool = True) -> None:
    mat = bpy.data.materials.new(f"Mat_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    src_col = None
    if png_path is not None and png_path.exists():
        tex = nt.nodes.new("ShaderNodeTexImage")
        img = bpy.data.images.load(str(png_path))
        img.alpha_mode = "NONE"
        tex.image = img
        src_col = tex.outputs["Color"]
    if src_col is not None and use_vcol_ao and obj.data.color_attributes:
        attr = nt.nodes.new("ShaderNodeVertexColor")
        mix_ao = nt.nodes.new("ShaderNodeMix")
        mix_ao.data_type = "RGBA"
        mix_ao.blend_type = "MULTIPLY"
        mix_ao.inputs["Factor"].default_value = 0.85
        nt.links.new(src_col, mix_ao.inputs[6])
        nt.links.new(attr.outputs["Alpha"], mix_ao.inputs[7])
        nt.links.new(mix_ao.outputs[2], bsdf.inputs["Base Color"])
    elif src_col is not None:
        nt.links.new(src_col, bsdf.inputs["Base Color"])
    elif base_mul is not None:
        bsdf.inputs["Base Color"].default_value = (*base_mul, 1.0)
    if "Roughness" in bsdf.inputs:
        bsdf.inputs["Roughness"].default_value = roughness
    if alpha < 0.99 and "Alpha" in bsdf.inputs:
        bsdf.inputs["Alpha"].default_value = alpha
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def _setup_qa_scene(res_x: int, res_y: int, bg_col: Tuple[float, float, float]) -> bpy.types.Scene:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = res_x
    scene.render.resolution_y = res_y
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("QAWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (*bg_col, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.68
    scene.world = world

    sun_d = bpy.data.lights.new("KeySun", "SUN")
    sun_d.energy = 1.55
    sun = bpy.data.objects.new("KeySun", sun_d)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(38), math.radians(-22), math.radians(-22))

    fill_d = bpy.data.lights.new("FillSun", "SUN")
    fill_d.energy = 0.45
    fill = bpy.data.objects.new("FillSun", fill_d)
    scene.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(52), math.radians(28), math.radians(38))
    return scene


def _render_to_array(scene: bpy.types.Scene, cam_loc: Tuple[float, float, float],
                     target: Tuple[float, float, float], fov_deg: float = 27.0) -> np.ndarray:
    cam_d = bpy.data.cameras.new("QACam")
    cam_d.type = "PERSP"
    cam_d.lens_unit = "FOV"
    cam_d.sensor_fit = "VERTICAL"
    cam_d.angle_y = math.radians(fov_deg)
    cam = bpy.data.objects.new("QACam", cam_d)
    scene.collection.objects.link(cam)
    cam.location = cam_loc
    cam.rotation_euler = (mathutils.Vector(target) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    tmp = OUT_HY3D / "_world_qa_tmp.png"
    scene.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(str(tmp))
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    arr = np.flipud(px.reshape((h, w, 4)))
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)
    bpy.data.objects.remove(cam)
    return arr


def _import_fbx_meshes(path: Path) -> List[bpy.types.Object]:
    bpy.ops.object.select_all(action="DESELECT")
    bpy.ops.import_scene.fbx(filepath=str(path))
    return [o for o in bpy.context.selected_objects if o.type == "MESH"]


def render_p05_board_overhaul_qa() -> None:
    """渲染 Phase 0.5 关卡页大改造双视角质检图（左：9:16 实机机位全貌 | 右：近景特写 6 胖混元裙+洛丽塔+背带裙）！"""
    sc = _setup_qa_scene(720, 1280, (0.90, 0.82, 0.78))

    # 1. 温馨 3D 精品屋环绕背景
    for o in _import_fbx_meshes(STAGES_DIR / "board_room_ch1.fbx"):
        _apply_tex_mat(o, TEX_DIR / "board_room_ch1.png", roughness=0.72)

    # 2. 5 列暖焦糖胡桃木精品衣柜（colPitch = 1.06）
    col_pitch = 1.06
    for col in range(5):
        cx = (col - 2.0) * col_pitch
        for o in _import_fbx_meshes(STAGES_DIR / "rack_ch1_wardrobe.fbx"):
            o.location.x += cx
            _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.58)

    # 3. 挂满全部 6 件胖嘟嘟 ~1:1 混元 3D 迷你裙 + 胖嘟嘟 1:1 洛丽塔 & 背带裙 + 机制件！
    board_layout = [
        (0, 4.92, BOARD_MODELS_DIR / "mini_teal_sailor.fbx",  TEX_DIR / "dress_teal_sailor.png"),
        (0, 4.02, BOARD_MODELS_DIR / "mini_ivory_lace.fbx",   TEX_DIR / "dress_ivory_lace.png"),
        (0, 3.12, BOARD_MODELS_DIR / "mini_pink_gingham.fbx", TEX_DIR / "dress_pink_gingham.png"),
        (0, 2.22, BOARD_MODELS_DIR / "mini_lemon_print.fbx",  TEX_DIR / "dress_lemon_print.png"),
        (1, 4.92, BOARD_MODELS_DIR / "mini_pink_gingham.fbx", TEX_DIR / "dress_pink_gingham.png"),
        (1, 4.02, BOARD_MODELS_DIR / "mini_black_ribbon.fbx", TEX_DIR / "dress_black_ribbon.png"),
        (1, 3.12, BOARD_MODELS_DIR / "mini_orange_slice.fbx", TEX_DIR / "dress_orange_slice.png"),
        (1, 2.22, BOARD_MODELS_DIR / "mini_teal_sailor.fbx",  TEX_DIR / "dress_teal_sailor.png"),
        (2, 4.92, BOARD_MODELS_DIR / "mini_lemon_print.fbx",  TEX_DIR / "dress_lemon_print.png"),
        (2, 4.02, BOARD_LOD1_DIR   / "lod1_lolita_bell.fbx",  TEX_DIR / "tpl_p0_lolita.png"),
        (2, 3.12, BOARD_MODELS_DIR / "mini_ivory_lace.fbx",   TEX_DIR / "dress_ivory_lace.png"),
        (2, 2.22, BOARD_LOD1_DIR   / "lod1_pinafore_overall.fbx", TEX_DIR / "tpl_p0_pinafore.png"),
        (3, 4.92, BOARD_MODELS_DIR / "mini_black_ribbon.fbx", TEX_DIR / "dress_black_ribbon.png"),
        (3, 4.02, BOARD_MODELS_DIR / "mini_orange_slice.fbx", TEX_DIR / "dress_orange_slice.png"),
        (3, 3.12, BOARD_LOD1_DIR   / "lod1_pinafore_overall.fbx", TEX_DIR / "tpl_p0_pinafore.png"),
        (3, 2.22, BOARD_MODELS_DIR / "mini_pink_gingham.fbx", TEX_DIR / "dress_pink_gingham.png"),
        (4, 4.92, BOARD_MODELS_DIR / "mini_orange_slice.fbx", TEX_DIR / "dress_orange_slice.png"),
        (4, 4.02, BOARD_MODELS_DIR / "mini_teal_sailor.fbx",  TEX_DIR / "dress_teal_sailor.png"),
        (4, 3.12, BOARD_MODELS_DIR / "mini_black_ribbon.fbx", TEX_DIR / "dress_black_ribbon.png"),
        (4, 2.22, BOARD_LOD1_DIR   / "lod1_lolita_bell.fbx",  TEX_DIR / "tpl_p0_lolita.png"),
    ]
    for col, z_top, fbx_p, tex_p in board_layout:
        cx = (col - 2.0) * col_pitch
        for o in _import_fbx_meshes(STAGES_DIR / "hanger_ch1_gold.fbx"):
            o.location.x += cx
            o.location.y += -0.04
            o.location.z += z_top + 0.14
            _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.35)
        for o in _import_fbx_meshes(fbx_p):
            o.location.x += cx
            o.location.y += -0.04
            o.location.z += z_top
            _apply_tex_mat(o, tex_p, roughness=0.68)

    # 机制件实景验收：col 0 底部包裹, col 3 金链条, col 4 底部磨砂欧根纱防尘罩
    for o in _import_fbx_meshes(STAGES_DIR / "mech_parcel_flap.fbx"):
        o.location.x += -2.0 * col_pitch
        o.location.y += -0.06
        o.location.z += 0.90
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.55)
    for o in _import_fbx_meshes(STAGES_DIR / "mech_gold_chain.fbx"):
        o.location.x += 1.0 * col_pitch
        o.location.y += -0.38
        o.location.z += 4.35
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.32)
    for o in _import_fbx_meshes(STAGES_DIR / "mech_dust_cover.fbx"):
        o.location.x += 2.0 * col_pitch
        o.location.y += -0.04
        o.location.z += 2.22
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.52, alpha=0.45)

    # 4. 底部 3D 手持裙转台 + 胖嘟嘟手持裙 & 右侧黄铜临时挂钩架（严密落于橡木地板柔粉地毯上！）
    for o in _import_fbx_meshes(STAGES_DIR / "plinth_held_dress.fbx"):
        o.location.x += -0.32
        o.location.y += -1.35
        o.location.z += -1.02
        o.scale = (1.15, 1.15, 1.15)
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.42)
    for o in _import_fbx_meshes(BOARD_MODELS_DIR / "mini_teal_sailor.fbx"):
        o.location.x += -0.32
        o.location.y += -1.35
        o.location.z += -0.02
        o.scale = (1.18, 1.18, 1.18)
        _apply_tex_mat(o, TEX_DIR / "dress_teal_sailor.png", roughness=0.65)

    for o in _import_fbx_meshes(STAGES_DIR / "mech_temp_hook.fbx"):
        o.location.x += 1.72
        o.location.y += -1.35
        o.location.z += -1.20
        o.scale = (1.12, 1.12, 1.12)
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.35)

    # 视图 1：真实 9:16 局内机位 (FOV 27°, 12.5° 微俯, 完整验收构图/配色/帘幕/串灯/地板/胖嘟嘟裙！)
    p_full = _render_to_array(sc, (0.0, -22.2, 6.65), (0.0, 0.0, 1.85), fov_deg=27.0)
    # 视图 2：衣柜中上部近景特写（验收木纹雕花冠顶、烟熏丁香粉凹槽、胖嘟嘟 1:1 混元裙立体层次与防尘罩！）
    p_close = _render_to_array(sc, (-3.6, -10.8, 5.25), (0.0, 0.0, 3.10), fov_deg=31.0)

    out_qa = OUT_HY3D / "p05_board_overhaul_qa.png"
    save_rgba_png(np.concatenate([p_full, p_close], axis=1), out_qa)
    print(f"🖼️ Phase 0.5 关卡页暖木衣柜 + 胖嘟嘟 1:1 混元裙 + 温馨精品屋环绕质检图 -> {out_qa}")


def main() -> None:
    subprocess.run(["/usr/bin/python3", str(Path(__file__).resolve()), "--textures-only"], check=True)

    builders = [
        ("room_ch1_boutique",  build_room_ch1_boutique),
        ("rack_ch1_wardrobe",  build_rack_ch1_wardrobe),
        ("board_room_ch1",     build_board_room_ch1),
        ("hanger_ch1_gold",    build_hanger_ch1_gold),
        ("plinth_held_dress",  build_plinth_held_dress),
        ("mech_temp_hook",     build_mech_temp_hook),
        ("mech_parcel_flap",   build_mech_parcel_flap),
        ("mech_dust_cover",    build_mech_dust_cover),
        ("mech_bubble_orb",    build_mech_bubble_orb),
        ("mech_gold_chain",    build_mech_gold_chain),
        ("charm_ribbon_bow",   build_charm_ribbon_bow),
        ("charm_pearl_brooch", build_charm_pearl_brooch),
        ("charm_lace_collar",  build_charm_lace_collar),
    ]

    for name, fn in builders:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj, tris, ub = fn()
        kb = export_static_unity_fbx([obj], STAGES_DIR / f"{name}.fbx")
        print(
            f"🏛️ [{name}.fbx] {tris} tris ({kb} KB) | "
            f"UnityBounds X:[{ub[0]:+.3f},{ub[1]:+.3f}] Y:[{ub[2]:+.3f},{ub[3]:+.3f}] Z:[{ub[4]:+.3f},{ub[5]:+.3f}]"
        )

    render_p05_board_overhaul_qa()


if __name__ == "__main__":
    main()
