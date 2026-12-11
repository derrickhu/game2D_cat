#!/usr/bin/env python3
"""Phase 0 Ch.1 奶油甜心 3D 精品屋、模块化 3D 衣柜架、动态机制件与 3D 裙挂件全脚本化产线 (Blender 5.2.1)。

产出清单：
1. 2 张 1024x1024 (2048->1024 LANCZOS) L0/L1 柔暖低饱和 Trim Sheet：
   - Assets/DressSort/Resources/Dress3D/Textures/room_ch1_boutique.png
   - Assets/DressSort/Resources/Dress3D/Textures/rack_ch1_wardrobe.png
2. 12 件标准静态 Unity FBX（全部输出至 Assets/DressSort/Resources/Dress3D/Stages/，
   导出参数 axis_forward='Z', axis_up='Y', apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True，
   导入 Unity 后 Quaternion.identity 零旋转即正面朝 -Z、+Y 向上、+X 向右！）：
   - room_ch1_boutique.fbx   (2,500–3,800 tris, 中心圆台顶面精确 y=0.0)
   - rack_ch1_wardrobe.fbx   (1,200–1,800 tris, 宽 1.00 × 高 5.40 × 深 0.85, 底 y=0, 挂杆 y=5.05)
   - hanger_ch1_gold.fbx     (~250 tris, 挂钩顶内弧 (0,0,0))
   - plinth_held_dress.fbx   (~450 tris, 顶面 y=0.0 柔和发光展台)
   - mech_temp_hook.fbx      (~480 tris, 底面 y=0.0, 挂钩尖 (0, 0.96, -0.14))
   - mech_parcel_flap.fbx    (~400 tris, 中心 (0,0,0) 可爱翻盖丝带礼盒)
   - mech_dust_cover.fbx     (~480 tris, 原点 (0,0,0) 罩住 LOD1 挂裙 y∈[-0.94,+0.02])
   - mech_bubble_orb.fbx     (~320 tris, r=0.48 无极点畸变球体, 适配 Fresnel 泡泡 Shader)
   - mech_gold_chain.fbx     (~500 tris, 跨度 X∈[-0.50,+0.50] 悬链金链条)
   - charm_ribbon_bow.fbx    (300–500 tris, 原点背部贴合中心)
   - charm_pearl_brooch.fbx  (300–500 tris, 原点背部贴合中心)
   - charm_lace_collar.fbx   (300–500 tris, 颈圈原点 (0,0,0))
3. 综合视觉质检拼图：Tools/ai3d/out_hy3d/p0_blender_world_qa.png

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_p0_3d_world.py
  # 仅生成贴图：
  /usr/bin/python3 Tools/ai3d/build_p0_3d_world.py --textures-only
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
BOARD_LOD1_DIR = RES_ROOT / "BoardLod1"
STAGES_DIR = RES_ROOT / "Stages"
TEX_DIR = RES_ROOT / "Textures"
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"

# -----------------------------------------------------------------------------
# Trim Sheet UV 槽位定义 (u0, v0, u1, v1)，v=0 在底、v=1 在顶
# -----------------------------------------------------------------------------
ROOM_SLOTS = {
    "wall":    (0.02, 0.56, 0.48, 0.98),
    "wainscot": (0.52, 0.56, 0.98, 0.98),
    "marble":  (0.02, 0.28, 0.34, 0.52),
    "curtain": (0.36, 0.28, 0.66, 0.52),
    "floor":   (0.68, 0.28, 0.98, 0.52),
    "gold":    (0.02, 0.02, 0.24, 0.24),
    "rug":     (0.26, 0.02, 0.50, 0.24),
    "sky":     (0.52, 0.02, 0.74, 0.24),
    "gift_a":  (0.76, 0.13, 0.86, 0.24),  # 薄荷条纹礼盒
    "gift_b":  (0.88, 0.13, 0.98, 0.24),  # 甜粉波点礼盒
    "gift_c":  (0.76, 0.02, 0.86, 0.11),  # 薰衣草礼盒
    "bulb":    (0.88, 0.02, 0.98, 0.11),  # 暖金灯珠发光
}

RACK_SLOTS = {
    "alcove":  (0.02, 0.52, 0.48, 0.98),  # 冷柔奶雾凹槽背板（带烘焙角落柔影）
    "wood":    (0.52, 0.52, 0.98, 0.98),  # 温润奶油哑光烤漆木板
    "gold":    (0.02, 0.26, 0.48, 0.48),  # 香槟金拉丝金属渐变
    "marble":  (0.52, 0.26, 0.74, 0.48),  # 柔光珠光奶油圆盘面（含淡金同心环）
    "parcel":  (0.76, 0.26, 0.98, 0.48),  # 柔和粉奶礼盒面
    "ribbon":  (0.02, 0.02, 0.34, 0.22),  # 丝缎玫瑰粉红丝带/宝石面
    "pearl":   (0.36, 0.02, 0.66, 0.22),  # 珍珠乳白与维多利亚蕾丝面
    "organza": (0.68, 0.02, 0.98, 0.22),  # 半透欧根纱纹理面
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

    def fill_hgrad(img: Image.Image, box: Tuple[int, int, int, int], c_l: RGB, c_r: RGB) -> None:
        x0, y0, x1, y1 = box
        draw = ImageDraw.Draw(img)
        w = max(1, x1 - x0)
        for x in range(x0, x1):
            draw.line([(x, y0), (x, y1)], fill=mix(c_l, c_r, (x - x0) / float(w)))

    def paint_marble(img: Image.Image, box: Tuple[int, int, int, int], base: RGB, vein: RGB, ring_gold: bool = False) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        nx, ny = xx / max(w, 1), yy / max(h, 1)
        # 柔和暖奶油大理石云纹（低对比 L0/L1 柔雾，绝不脏乱）
        w1 = np.sin((nx * 3.8 + ny * 2.4 + 0.35 * np.sin(nx * 7.0 - ny * 5.0)) * math.pi)
        w2 = np.sin((nx * 7.2 - ny * 4.5 + 0.45 * np.cos(nx * 5.0 + ny * 6.0)) * math.pi)
        vein_mask = np.clip(np.power(1.0 - np.abs(w1), 5.0) * 0.55 + np.power(1.0 - np.abs(w2), 7.0) * 0.30, 0.0, 1.0)
        # 中心微柔光晕
        r2 = (nx - 0.5) ** 2 + (ny - 0.5) ** 2
        glow = np.clip(1.0 - r2 * 2.2, 0.0, 1.0) * 0.04
        b_arr = np.array(base, dtype=np.float32)[None, None, :]
        v_arr = np.array(vein, dtype=np.float32)[None, None, :]
        rgb = b_arr * (1.0 - vein_mask[..., None]) + v_arr * vein_mask[..., None] + glow[..., None] * 255.0
        if ring_gold:
            dist = np.sqrt(r2)
            ring = np.exp(-((dist - 0.41) / 0.014) ** 2) + 0.65 * np.exp(-((dist - 0.36) / 0.008) ** 2)
            g_arr = np.array([238.0, 200.0, 134.0], dtype=np.float32)[None, None, :]
            rgb = rgb * (1.0 - ring[..., None] * 0.85) + g_arr * (ring[..., None] * 0.85)
        patch = Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB")
        img.paste(patch, (x0, y0))

    def paint_gold(img: Image.Image, box: Tuple[int, int, int, int]) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
        ny = yy / max(h, 1)
        nx = xx / max(w, 1)
        # 香槟金丝缎拉丝金属高光带
        spec = np.exp(-((ny - 0.28) / 0.16) ** 2) * 0.65 + np.exp(-((ny - 0.72) / 0.20) ** 2) * 0.25
        brush = 0.025 * np.sin(ny * 140.0 + nx * 8.0)
        c_dark = np.array([204.0, 158.0, 94.0], dtype=np.float32)
        c_mid  = np.array([236.0, 198.0, 134.0], dtype=np.float32)
        c_hi   = np.array([255.0, 245.0, 214.0], dtype=np.float32)
        t = np.clip(0.35 + spec * 0.65 + brush, 0.0, 1.0)[..., None]
        rgb = np.where(t < 0.5, c_dark + (c_mid - c_dark) * (t * 2.0), c_mid + (c_hi - c_mid) * ((t - 0.5) * 2.0))
        img.paste(Image.fromarray(np.clip(rgb, 0, 255).astype(np.uint8), "RGB"), (x0, y0))

    def save_trim(img: Image.Image, filename: str) -> None:
        out = img.resize((OUT_SIZE, OUT_SIZE), Image.Resampling.LANCZOS)
        p = TEX_DIR / filename
        p.parent.mkdir(parents=True, exist_ok=True)
        out.save(p, "PNG", optimize=True)
        print(f"🎨 Saved Trim Sheet {p.name} ({p.stat().st_size // 1024} KB)")

    # =========================================================================
    # 1. room_ch1_boutique.png (L0/L1 暖瓷奶油精品屋 Trim Sheet)
    # =========================================================================
    room = Image.new("RGB", (S, S), (252, 244, 236))
    draw = ImageDraw.Draw(room)

    # wall: 暖瓷奶油柔雾竖条纹壁纸 + 顶部淡香槟线脚（柔和暖奶油对比，不发白！）
    wb = uv_box(ROOM_SLOTS, "wall")
    fill_vgrad(room, wb, (252, 243, 234), (242, 226, 212))
    stripe_w = 54
    for x in range(wb[0], wb[2], stripe_w * 2):
        ov = Image.new("RGBA", (min(stripe_w, wb[2] - x), wb[3] - wb[1]), (255, 250, 245, 130))
        room.paste(Image.alpha_composite(room.crop((x, wb[1], min(wb[2], x + stripe_w), wb[3])).convert("RGBA"), ov).convert("RGB"), (x, wb[1]))
    draw.rectangle((wb[0], wb[1], wb[2], wb[1] + 54), fill=(250, 240, 228))
    draw.rectangle((wb[0], wb[1] + 54, wb[2], wb[1] + 68), fill=(228, 192, 136))

    # wainscot: 法式奶油护墙板（清晰柔暖法式框线 + 香槟金腰线）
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

    # marble: 中心奶油大理石圆台面
    paint_marble(room, uv_box(ROOM_SLOTS, "marble"), (253, 247, 240), (228, 205, 188), ring_gold=True)

    # curtain: 柔雾腮红粉真丝纱帘（垂直自然柔褶明暗 + 边缘蕾丝白滚边）
    cb = uv_box(ROOM_SLOTS, "curtain")
    fill_vgrad(room, cb, (248, 212, 224), (238, 182, 202))
    cw, ch = cb[2] - cb[0], cb[3] - cb[1]
    yy, xx = np.mgrid[0:ch, 0:cw].astype(np.float32)
    fold = 0.5 + 0.5 * np.sin((xx / max(cw, 1)) * 7.0 * 2.0 * math.pi)
    c_patch = np.array(room.crop(cb), dtype=np.float32)
    c_patch = c_patch * (0.89 + 0.16 * fold[..., None])
    room.paste(Image.fromarray(np.clip(c_patch, 0, 255).astype(np.uint8), "RGB"), (cb[0], cb[1]))
    draw.rectangle((cb[0], cb[1], cb[0] + 28, cb[3]), fill=(255, 246, 248))
    draw.rectangle((cb[2] - 28, cb[1], cb[2], cb[3]), fill=(255, 246, 248))

    # floor: 温润淡枫木阳光拼花木地板
    fb = uv_box(ROOM_SLOTS, "floor")
    fill_vgrad(room, fb, (238, 218, 196), (224, 198, 174))
    plank_h = 64
    for row_i, y in enumerate(range(fb[1], fb[3], plank_h)):
        tint = (238, 216, 194) if (row_i % 2 == 0) else (231, 208, 185)
        draw.rectangle((fb[0], y, fb[2], min(fb[3], y + plank_h)), fill=tint)
        draw.line([(fb[0], y), (fb[2], y)], fill=(208, 182, 158), width=5)
        off = 120 if (row_i % 2 == 1) else 0
        for x in range(fb[0] + off, fb[2], 240):
            draw.line([(x, y), (x, min(fb[3], y + plank_h))], fill=(214, 188, 164), width=4)

    # gold: 香槟金拉丝金属
    paint_gold(room, uv_box(ROOM_SLOTS, "gold"))

    # rug: 柔粉奶油编织圆地毯（带奶白同心编织环）
    rb = uv_box(ROOM_SLOTS, "rug")
    rw, rh = rb[2] - rb[0], rb[3] - rb[1]
    yy, xx = np.mgrid[0:rh, 0:rw].astype(np.float32)
    nx, ny = xx / max(rw, 1) - 0.5, yy / max(rh, 1) - 0.5
    rad = np.sqrt(nx * nx + ny * ny)
    weave = 0.022 * np.sin(xx * 0.45) * np.sin(yy * 0.45)
    base_rug = np.array([244.0, 204.0, 216.0], dtype=np.float32)[None, None, :]
    ring1 = np.exp(-((rad - 0.39) / 0.028) ** 2)[..., None]
    ring2 = np.exp(-((rad - 0.46) / 0.020) ** 2)[..., None]
    cream_c = np.array([255.0, 248.0, 244.0], dtype=np.float32)[None, None, :]
    rose_c  = np.array([228.0, 174.0, 192.0], dtype=np.float32)[None, None, :]
    r_rgb = base_rug * (1.0 + weave[..., None])
    r_rgb = r_rgb * (1.0 - ring1 * 0.88) + cream_c * (ring1 * 0.88)
    r_rgb = r_rgb * (1.0 - ring2 * 0.70) + rose_c * (ring2 * 0.70)
    room.paste(Image.fromarray(np.clip(r_rgb, 0, 255).astype(np.uint8), "RGB"), (rb[0], rb[1]))

    # sky: 窗外柔和晨光晴空渐变
    sb = uv_box(ROOM_SLOTS, "sky")
    fill_vgrad(room, sb, (198, 226, 248), (255, 242, 224))
    sw, sh = sb[2] - sb[0], sb[3] - sb[1]
    yy, xx = np.mgrid[0:sh, 0:sw].astype(np.float32)
    dist2 = ((xx / sw - 0.5) ** 2) + ((yy / sh - 0.62) ** 2)
    sun = np.exp(-dist2 * 8.5)[..., None]
    s_arr = np.array(room.crop(sb), dtype=np.float32)
    s_arr = s_arr * (1.0 - sun * 0.60) + np.array([255.0, 252.0, 238.0])[None, None, :] * (sun * 0.60)
    room.paste(Image.fromarray(np.clip(s_arr, 0, 255).astype(np.uint8), "RGB"), (sb[0], sb[1]))

    # gift_a / gift_b / gift_c / bulb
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
    # 2. rack_ch1_wardrobe.png (L1 奶油烤漆木 + 香槟金衣柜架 & 机制件 Trim Sheet)
    # =========================================================================
    rack = Image.new("RGB", (S, S), (248, 242, 236))
    rdraw = ImageDraw.Draw(rack)

    # alcove: 冷柔奶雾凹槽背板（极低饱和度 + 柔和四周内壁 AO 暗角，确保前景糖果 3D 挂裙 0.2s 锁定焦点！）
    ab = uv_box(RACK_SLOTS, "alcove")
    aw, ah = ab[2] - ab[0], ab[3] - ab[1]
    yy, xx = np.mgrid[0:ah, 0:aw].astype(np.float32)
    nx, ny = xx / max(aw, 1), yy / max(ah, 1)
    # 极柔和冷雾奶油竖向渐变（顶偏柔冷淡薰衣草雾 #EEF1F8，中底偏暖瓷奶白 #F8F4F2）
    top_c = np.array([235.0, 238.0, 247.0], dtype=np.float32)[None, None, :]
    bot_c = np.array([248.0, 243.0, 242.0], dtype=np.float32)[None, None, :]
    alc = top_c * (1.0 - ny[..., None]) + bot_c * ny[..., None]
    # 细腻柔和法式竖槽纹理
    flute = 0.012 * np.sin(nx * 6.0 * 2.0 * math.pi)
    # 烘焙四周凹槽内侧柔和接触阴影（顶/左/右微压暗，呈现立体深柜格质感！）
    edge_l = np.exp(-((nx / 0.11) ** 2))
    edge_r = np.exp(-(((1.0 - nx) / 0.11) ** 2))
    edge_t = np.exp(-((ny / 0.09) ** 2))
    edge_b = np.exp(-(((1.0 - ny) / 0.06) ** 2))
    ao_vig = 1.0 - 0.14 * np.clip(edge_l + edge_r + edge_t * 1.15 + edge_b * 0.65, 0.0, 1.35)
    alc = alc * (ao_vig[..., None] + flute[..., None])
    rack.paste(Image.fromarray(np.clip(alc, 0, 255).astype(np.uint8), "RGB"), (ab[0], ab[1]))

    # wood: 温润奶油哑光木烤漆面板（微木纹 + 温柔暖调高光）
    wdb = uv_box(RACK_SLOTS, "wood")
    ww, wh = wdb[2] - wdb[0], wdb[3] - wdb[1]
    yy, xx = np.mgrid[0:wh, 0:ww].astype(np.float32)
    nx, ny = xx / max(ww, 1), yy / max(wh, 1)
    grain = 0.016 * np.sin(nx * 28.0 + 0.6 * np.sin(ny * 8.0)) + 0.008 * np.sin(nx * 64.0)
    w_top = np.array([255.0, 249.0, 240.0], dtype=np.float32)[None, None, :]
    w_bot = np.array([241.0, 227.0, 210.0], dtype=np.float32)[None, None, :]
    wood = (w_top * (1.0 - ny[..., None]) + w_bot * ny[..., None]) * (1.0 + grain[..., None])
    rack.paste(Image.fromarray(np.clip(wood, 0, 255).astype(np.uint8), "RGB"), (wdb[0], wdb[1]))

    # gold: 香槟金拉丝金属
    paint_gold(rack, uv_box(RACK_SLOTS, "gold"))

    # marble: 发光珠光奶油圆台顶面（带淡香槟金同心光环）
    paint_marble(rack, uv_box(RACK_SLOTS, "marble"), (255, 252, 247), (242, 224, 210), ring_gold=True)

    # parcel: 甜美草莓奶粉礼盒面（高辨识度糖果斜条纹 + 细腻镶边）
    pb = uv_box(RACK_SLOTS, "parcel")
    pw, ph = pb[2] - pb[0], pb[3] - pb[1]
    yy, xx = np.mgrid[0:ph, 0:pw].astype(np.float32)
    diag = np.sin((xx + yy) * 0.085)
    p_base = np.array([248.0, 182.0, 206.0], dtype=np.float32)[None, None, :]
    p_hi   = np.array([255.0, 224.0, 236.0], dtype=np.float32)[None, None, :]
    t_p = (diag > 0).astype(np.float32)[..., None] * 0.65
    rack.paste(Image.fromarray(np.clip(p_base * (1.0 - t_p) + p_hi * t_p, 0, 255).astype(np.uint8), "RGB"), (pb[0], pb[1]))
    rdraw.rectangle((pb[0] + 18, pb[1] + 18, pb[2] - 18, pb[3] - 18), outline=(228, 128, 162), width=10)

    # ribbon: 糖果玫瑰丝缎丝带 + 奶金亮边
    rib = uv_box(RACK_SLOTS, "ribbon")
    fill_vgrad(rack, rib, (255, 134, 170), (228, 72, 118))
    rdraw.line([(rib[0], rib[1] + 22), (rib[2], rib[1] + 22)], fill=(255, 226, 236), width=10)
    rdraw.line([(rib[0], rib[3] - 22), (rib[2], rib[3] - 22)], fill=(255, 226, 236), width=10)

    # pearl: 珍珠乳白与蕾丝镂空点
    prl = uv_box(RACK_SLOTS, "pearl")
    fill_vgrad(rack, prl, (255, 253, 250), (242, 234, 228))
    for y in range(prl[1] + 40, prl[3] - 24, 52):
        for x in range(prl[0] + 40, prl[2] - 24, 52):
            rdraw.ellipse((x - 8, y - 8, x + 8, y + 8), fill=(224, 214, 208))

    # organza: 半透磨砂欧根纱防尘罩纹理 + 居中香槟金拉链线
    og = uv_box(RACK_SLOTS, "organza")
    fill_vgrad(rack, og, (252, 250, 255), (236, 232, 246))
    og_cx = (og[0] + og[2]) // 2
    rdraw.line([(og_cx, og[1]), (og_cx, og[3])], fill=(232, 202, 146), width=10)
    for y in range(og[1] + 24, og[3] - 24, 28):
        rdraw.line([(og_cx - 12, y), (og_cx + 12, y)], fill=(242, 218, 172), width=4)

    save_trim(rack, "rack_ch1_wardrobe.png")


if "--textures-only" in sys.argv:
    generate_world_textures()
    print("✅ Ch.1 精品屋与衣柜架 2 张 1024x1024 Trim Sheet 生成完成！")
    sys.exit(0)


# =============================================================================
# Part B: Blender 5.2.1 3D 场景/衣柜/机制件/挂件构建与质检管线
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
    """将一组新面片按平面/盒式局部投影干净写入指定 Trim Sheet UV 槽位。"""
    if not faces:
        return
    u0, v0, u1, v1 = uv_rect
    # 计算包围盒用于整洁 0..1 映射
    pts = [v.co for f in faces for v in f.verts]
    xs = [p.x for p in pts]
    ys = [p.y for p in pts]
    zs = [p.z for p in pts]
    x0, x1 = min(xs), max(xs)
    y0, y1 = min(ys), max(ys)
    z0, z1 = min(zs), max(zs)
    dx = max(x1 - x0, 1e-4)
    dy = max(y1 - y0, 1e-4)
    dz = max(z1 - z0, 1e-4)

    for f in faces:
        f.smooth = smooth
        n = f.normal
        ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
        for lp in f.loops:
            p = lp.vert.co
            if az >= ax and az >= ay:
                tu = (p.x - x0) / dx
                tv = (p.y - y0) / dy
            elif ay >= ax:
                tu = (p.x - x0) / dx
                tv = (p.z - z0) / dz
            else:
                tu = (p.y - y0) / dy
                tv = (p.z - z0) / dz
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
    mat = (
        mathutils.Matrix.Translation(center)
        @ mathutils.Euler(rot_euler, "XYZ").to_matrix().to_4x4()
        @ mathutils.Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    )
    res = bmesh.ops.create_cube(bm, size=1.0, matrix=mat)
    verts = res["verts"]
    faces = list({f for v in verts for f in v.link_faces})
    if bevel > 1e-5:
        edges = list({e for f in faces for e in f.edges})
        bres = bmesh.ops.bevel(
            bm, geom=edges, offset=bevel, offset_type="OFFSET",
            segments=bevel_segs, profile=0.5, affect="EDGES", clamp_overlap=True,
        )
        faces = list(set(faces) | set(bres["faces"]))
        faces = [f for f in faces if f.is_valid]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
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
    """沿 3D 样条折线扫掠光滑圆管（用于衣架、天鹅颈挂钩、金链环、拱形灯线、衣架杆）。"""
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

        # Parallel transport frame to prevent twist artifacts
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
    # Note: Blender (x, y, z) -> Unity (+x, +z, +y) with axis_forward='Z', axis_up='Y'
    unity_bounds = (min(xs), max(xs), min(zs), max(zs), min(ys), max(ys))
    return obj, tris, unity_bounds


# =============================================================================
# 1. Ch.1 3D 奶油甜心精品屋微缩沙盘 (room_ch1_boutique.fbx, 2,500–3,800 tris)
# =============================================================================
def build_room_ch1_boutique() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)

    # 1) 中心奶油大理石圆形舞台底座：顶面精确 Blender Z = 0.000 (Unity Y = 0.000)！
    #    底座厚 0.14 (Z ∈ [-0.14, 0.0]), 半径 0.74 + 香槟金外沿圈
    _add_cylinder(bm, (0.0, 0.0, -0.070), 0.755, 0.735, 0.140, 32, ROOM_SLOTS["marble"], radial_top_uv=True)
    # 顶沿香槟金包边光环
    _add_cylinder(bm, (0.0, 0.0, -0.015), 0.768, 0.758, 0.028, 32, ROOM_SLOTS["gold"], cap_ends=False)
    # 底沿香槟金阶梯脚圈
    _add_cylinder(bm, (0.0, 0.0, -0.125), 0.805, 0.780, 0.030, 32, ROOM_SLOTS["gold"], cap_ends=True)

    # 2) 淡枫木阳光宽阔地板 (Z = -0.14, 覆盖 720x1280 与 1170x2532 长屏无破边)
    _add_box(bm, (0.0, 0.30, -0.180), (7.6, 6.8, 0.08), ROOM_SLOTS["floor"], smooth=False)

    # 3) 柔粉奶油编织椭圆地毯（垫在圆台下方 Z ∈ [-0.14, -0.128]）
    rug_pts = []
    r_seg = 28
    for ir, (rx, ry, z) in enumerate([(1.52, 1.18, -0.140), (1.50, 1.16, -0.128), (0.0, 0.0, -0.127)]):
        if ir < 2:
            ring = [bm.verts.new((rx * math.cos(2 * math.pi * i / r_seg),
                                  0.06 + ry * math.sin(2 * math.pi * i / r_seg), z)) for i in range(r_seg)]
            rug_pts.append(ring)
    u0, v0, u1, v1 = ROOM_SLOTS["rug"]
    vc = bm.verts.new((0.0, 0.06, -0.126))
    for i in range(r_seg):
        j = (i + 1) % r_seg
        f_side = bm.faces.new([rug_pts[0][i], rug_pts[0][j], rug_pts[1][j], rug_pts[1][i]])
        f_top = bm.faces.new([rug_pts[1][i], rug_pts[1][j], vc])
        for f in (f_side, f_top):
            f.smooth = True
            for lp in f.loops:
                co = lp.vert.co
                tu = max(0.0, min(1.0, 0.5 + 0.46 * (co.x / 1.52)))
                tv = max(0.0, min(1.0, 0.5 + 0.46 * ((co.y - 0.06) / 1.18)))
                lp[uv_layer].uv = (u0 + (u1 - u0) * tu, v0 + (v1 - v0) * tv)
                lp[col_layer] = WHITE_AO

    # 4) 弧形奶油甜心精品屋背景墙（下层护墙板 + 上层柔纹壁纸 + 顶底线脚，高度到 Z=4.30 适配 19.5:9！）
    w_seg = 20
    w_rad = 3.25
    wall_cy = -0.55
    ang_min, ang_max = math.radians(-68), math.radians(68)
    z_bands = [
        (-0.14, 1.06, ROOM_SLOTS["wainscot"]),
        (1.06,  4.30, ROOM_SLOTS["wall"]),
    ]
    for zb0, zb1, slot in z_bands:
        su0, sv0, su1, sv1 = slot
        r_lo = []
        r_hi = []
        for i in range(w_seg + 1):
            t = i / float(w_seg)
            ang = ang_min + (ang_max - ang_min) * t
            x = w_rad * math.sin(ang)
            y = wall_cy + w_rad * math.cos(ang)
            r_lo.append(bm.verts.new((x, y, zb0)))
            r_hi.append(bm.verts.new((x, y, zb1)))
        for i in range(w_seg):
            ua = su0 + (su1 - su0) * ((i % 4) / 4.0)
            ub = su0 + (su1 - su0) * (((i % 4) + 1) / 4.0)
            # 内表面朝向 -Y（正面朝向相机！）
            f = bm.faces.new([r_lo[i + 1], r_lo[i], r_hi[i], r_hi[i + 1]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ub, sv0), (ua, sv0), (ua, sv1), (ub, sv1)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    # 墙腰香槟金装饰腰线与顶沿石膏檐口
    for rail_z, rail_r, rail_slot in [(1.06, 0.032, ROOM_SLOTS["gold"]), (3.95, 0.055, ROOM_SLOTS["wainscot"])]:
        r_pts = [
            mathutils.Vector(((w_rad - 0.03) * math.sin(ang_min + (ang_max - ang_min) * (i / 18.0)),
                              wall_cy + (w_rad - 0.03) * math.cos(ang_min + (ang_max - ang_min) * (i / 18.0)),
                              rail_z))
            for i in range(19)
        ]
        _add_tube_along_path(bm, r_pts, [rail_r] * 19, segs=6, uv_rect=rail_slot, cap_ends=False)

    # 5) 居中法式圆拱阳光落地窗 (X∈[-0.86,+0.86], Y≈2.55, Z∈[0.92, 3.02])
    win_y = 2.52
    win_w = 0.84
    win_z0 = 0.92
    win_z_arch = 2.24
    # 窗内柔光晨曦玻璃面（扇形圆拱）
    arch_seg = 12
    v_bl = bm.verts.new((-win_w, win_y, win_z0))
    v_br = bm.verts.new((+win_w, win_y, win_z0))
    arch_vs = []
    for i in range(arch_seg + 1):
        ang = math.pi * (i / float(arch_seg))
        ax = win_w * math.cos(ang)
        az = win_z_arch + win_w * 0.88 * math.sin(ang)
        arch_vs.append(bm.verts.new((ax, win_y, az)))
    v_mid = bm.verts.new((0.0, win_y, win_z_arch))
    sku0, skv0, sku1, skv1 = ROOM_SLOTS["sky"]
    win_faces = [
        bm.faces.new([v_br, v_bl, arch_vs[-1], v_mid]),
        bm.faces.new([v_br, v_mid, arch_vs[0]]),
    ]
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

    # 圆拱奶油木窗框 + 香槟金细窗格
    frame_pts = [mathutils.Vector((-win_w, win_y - 0.04, win_z0))]
    for i in range(arch_seg, -1, -1):
        ang = math.pi * (i / float(arch_seg))
        frame_pts.append(mathutils.Vector((win_w * math.cos(ang), win_y - 0.04, win_z_arch + win_w * 0.88 * math.sin(ang))))
    frame_pts.append(mathutils.Vector((win_w, win_y - 0.04, win_z0)))
    _add_tube_along_path(bm, frame_pts, [0.055] * len(frame_pts), segs=6, uv_rect=ROOM_SLOTS["wainscot"], cap_ends=True)
    # 窗台底板
    _add_box(bm, (0.0, win_y - 0.09, win_z0 - 0.03), (1.92, 0.24, 0.09), ROOM_SLOTS["wainscot"], bevel=0.015)
    # 法式精细十字金窗格
    _add_box(bm, (0.0, win_y - 0.02, 1.94), (0.035, 0.035, 2.02), ROOM_SLOTS["gold"])
    _add_box(bm, (0.0, win_y - 0.02, 1.58), (1.66, 0.035, 0.035), ROOM_SLOTS["gold"])
    _add_box(bm, (0.0, win_y - 0.02, 2.24), (1.66, 0.035, 0.035), ROOM_SLOTS["gold"])

    # 6) 窗户两侧柔雾腮红粉纱帘（自然束腰弧线褶皱 + 香槟金绑带环！）
    for side in (-1.0, 1.0):
        c_rows = 7
        c_cols = 7
        c_grid = []
        for ir in range(c_rows):
            tz = ir / float(c_rows - 1)  # 0=bottom, 1=top
            z = -0.12 + tz * 3.16
            # 中腰 z≈1.28 处优雅束收向外飘开
            pinch = math.exp(-(((z - 1.28) / 0.42) ** 2))
            x_inner = side * (0.76 + 0.26 * pinch + 0.14 * (1.0 - tz) * 0.35)
            x_outer = side * (1.28 - 0.10 * pinch)
            row_vs = []
            for ic in range(c_cols):
                tx = ic / float(c_cols - 1)
                x = x_inner + (x_outer - x_inner) * tx
                pleat_y = 0.045 * math.sin(tx * 3.0 * math.pi) * (1.0 - 0.45 * pinch)
                y = win_y - 0.18 - 0.06 * math.sin(tx * math.pi) + pleat_y
                row_vs.append(bm.verts.new((x, y, z)))
            c_grid.append(row_vs)
        cu0, cv0, cu1, cv1 = ROOM_SLOTS["curtain"]
        for ir in range(c_rows - 1):
            va = cv0 + (cv1 - cv0) * (ir / float(c_rows - 1))
            vb = cv0 + (cv1 - cv0) * ((ir + 1) / float(c_rows - 1))
            for ic in range(c_cols - 1):
                ua = cu0 + (cu1 - cu0) * (ic / float(c_cols - 1))
                ub = cu0 + (cu1 - cu0) * ((ic + 1) / float(c_cols - 1))
                v_a, v_b = c_grid[ir][ic], c_grid[ir][ic + 1]
                v_c, v_d = c_grid[ir + 1][ic + 1], c_grid[ir + 1][ic]
                verts = [v_a, v_b, v_c, v_d] if side > 0 else [v_b, v_a, v_d, v_c]
                uvs = [(ua, va), (ub, va), (ub, vb), (ua, vb)]
                f = bm.faces.new(verts)
                f.smooth = True
                for lp, uv in zip(f.loops, uvs):
                    lp[uv_layer].uv = uv
                    lp[col_layer] = WHITE_AO
        # 纱帘金环绑带
        _add_cylinder(bm, (side * 1.08, win_y - 0.21, 1.28), 0.14, 0.14, 0.045, 10, ROOM_SLOTS["gold"],
                      rot_euler=(0.0, side * 0.25, 0.0), cap_ends=False)

    # 7) 左侧优雅弧形香槟金落地衣架展示杆 (X ∈ [-1.72, -0.96], Y ≈ 0.95..1.55)
    rail_a = mathutils.Vector((-1.68, 0.92, -0.14))
    rail_b = mathutils.Vector((-1.02, 1.48, -0.14))
    rail_top_a = mathutils.Vector((-1.68, 0.92, 1.42))
    rail_top_b = mathutils.Vector((-1.02, 1.48, 1.42))
    rail_path = [
        rail_a,
        rail_a + mathutils.Vector((0.0, 0.0, 1.42)),
        mathutils.Vector((-1.60, 0.99, 1.50)),
        mathutils.Vector((-1.10, 1.41, 1.50)),
        rail_top_b,
        rail_b,
    ]
    _add_tube_along_path(bm, rail_path, [0.024] * len(rail_path), segs=7, uv_rect=ROOM_SLOTS["gold"])
    # 衣架底脚横杆与支撑圆垫
    _add_cylinder(bm, (rail_a.x, rail_a.y, -0.12), 0.10, 0.09, 0.036, 10, ROOM_SLOTS["marble"])
    _add_cylinder(bm, (rail_b.x, rail_b.y, -0.12), 0.10, 0.09, 0.036, 10, ROOM_SLOTS["marble"])
    _add_tube_along_path(bm, [rail_a + mathutils.Vector((0, 0, 0.08)), rail_b + mathutils.Vector((0, 0, 0.08))],
                         [0.016, 0.016], segs=6, uv_rect=ROOM_SLOTS["gold"])
    # 展示杆上挂 3 件柔和低饱和点缀小衣饰轮廓（衬托精品屋氛围，不抢人偶主视觉！）
    for k, (slot_k, s_col) in enumerate([(ROOM_SLOTS["gift_b"], 0.28), (ROOM_SLOTS["gift_a"], 0.50), (ROOM_SLOTS["gift_c"], 0.72)]):
        p_hang = rail_top_a.lerp(rail_top_b, s_col) + mathutils.Vector((0.0, 0.0, 0.07))
        _add_cylinder(bm, (p_hang.x, p_hang.y, p_hang.z - 0.34), 0.18, 0.08, 0.56, 8, slot_k,
                      rot_euler=(0.0, 0.0, math.radians(-38)))
        _add_box(bm, (p_hang.x, p_hang.y, p_hang.z - 0.04), (0.04, 0.22, 0.04), ROOM_SLOTS["gold"],
                 rot_euler=(0.0, 0.0, math.radians(-38)))

    # 8) 右侧精品屋小圆几（预留放置招财猫/心形镜，顶面精确 Y=0.42 @ (X=+1.16, Z=+0.76)）
    _add_cylinder(bm, (1.16, 0.76, 0.400), 0.30, 0.30, 0.040, 16, ROOM_SLOTS["marble"], radial_top_uv=True)
    _add_cylinder(bm, (1.16, 0.76, 0.400), 0.31, 0.31, 0.025, 16, ROOM_SLOTS["gold"], cap_ends=False)
    _add_cylinder(bm, (1.16, 0.76, 0.130), 0.045, 0.036, 0.500, 10, ROOM_SLOTS["gold"])
    _add_cylinder(bm, (1.16, 0.76, -0.120), 0.21, 0.18, 0.040, 14, ROOM_SLOTS["gold"])

    # 9) 右后方堆叠马卡龙礼盒堆 (X≈+1.48, Y≈1.28)
    _add_box(bm, (1.50, 1.32, 0.08), (0.48, 0.46, 0.44), ROOM_SLOTS["gift_a"], bevel=0.025, rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.50, 1.32, 0.31), (0.51, 0.49, 0.07), ROOM_SLOTS["gift_a"], bevel=0.015, rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.50, 1.32, 0.09), (0.50, 0.07, 0.46), ROOM_SLOTS["gold"], rot_euler=(0, 0, math.radians(-16)))
    _add_box(bm, (1.46, 1.30, 0.50), (0.36, 0.34, 0.32), ROOM_SLOTS["gift_b"], bevel=0.020, rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.46, 1.30, 0.67), (0.39, 0.37, 0.05), ROOM_SLOTS["gift_b"], bevel=0.012, rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.46, 1.30, 0.51), (0.06, 0.36, 0.34), ROOM_SLOTS["gold"], rot_euler=(0, 0, math.radians(14)))
    _add_box(bm, (1.12, 1.56, 0.01), (0.30, 0.30, 0.30), ROOM_SLOTS["gift_c"], bevel=0.018, rot_euler=(0, 0, math.radians(24)))

    # 10) 顶部弧形香槟金仙女串灯拱（适配 1170x2532 长屏顶部层次，柔和梦幻氛围！）
    n_arch = 14
    arch_pts = []
    for i in range(n_arch + 1):
        t = i / float(n_arch)
        x = -2.15 + 4.30 * t
        y = 1.65 + 0.25 * math.cos((t - 0.5) * math.pi)
        z = 3.22 - 0.38 * math.sin(t * math.pi)
        arch_pts.append(mathutils.Vector((x, y, z)))
    _add_tube_along_path(bm, arch_pts, [0.012] * len(arch_pts), segs=5, uv_rect=ROOM_SLOTS["gold"], cap_ends=False)
    for i in range(1, n_arch, 2):
        p = arch_pts[i]
        _add_ellipsoid(bm, (p.x, p.y, p.z - 0.048), (0.036, 0.036, 0.044), ROOM_SLOTS["bulb"], u_seg=6, v_seg=4)

    def room_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        # 地板贴合微影
        if co.z < -0.08:
            r_plinth = math.hypot(co.x, co.y)
            if 0.72 < r_plinth < 1.15:
                ao *= (1.0 - 0.22 * math.exp(-(((r_plinth - 0.80) / 0.14) ** 2)))
        # 弧形墙底角与顶角柔影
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
# 2. Ch.1 模块化单列 3D 精品衣柜格 (rack_ch1_wardrobe.fbx, 1,200–1,800 tris)
#    精确尺寸：宽 1.00 (X∈[-0.50,+0.50]), 高 5.40 (Y∈[0.0,5.40]), 深 0.85 (Z∈[-0.425,+0.425])
#    水平香槟金挂杆：Y=5.05, Z=-0.04，正面开口朝 Unity -Z！
# =============================================================================
def build_rack_ch1_wardrobe() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)

    # Blender 坐标映射：Unity X = Blender X, Unity Y = Blender Z, Unity Z = Blender Y
    # 因此正面开口为 Blender -Y (y = -0.425)，背板在 Blender +Y (y = +0.36..+0.425)

    # 1) 凹槽冷柔背板（面向 -Y，带烘焙角落柔影 UV，突出高饱和前景 3D 挂裙！）
    _add_box(bm, (0.0, 0.385, 2.70), (0.96, 0.08, 5.16), RACK_SLOTS["alcove"], smooth=False)
    # 背板内圈优雅装饰细边框条（增强柜内建筑层次）
    _add_box(bm, (0.0, 0.340, 0.22), (0.86, 0.018, 0.036), RACK_SLOTS["wood"])
    _add_box(bm, (0.0, 0.340, 4.92), (0.86, 0.018, 0.036), RACK_SLOTS["wood"])

    # 2) 左右圆润奶油烤漆木隔板（精确收在 X=±0.500 以便 3~8 列无缝平铺！）
    for s in (-1.0, 1.0):
        # 主侧板（宽 0.044 -> 内侧 0.456, 外侧 0.500）
        _add_box(bm, (s * 0.478, 0.020, 2.66), (0.044, 0.810, 5.28), RACK_SLOTS["wood"], bevel=0.012, bevel_segs=2)
        # 正面垂直香槟金细镶边条（视觉优雅分列！）
        _add_box(bm, (s * 0.478, -0.390, 2.62), (0.022, 0.022, 4.94), RACK_SLOTS["gold"], bevel=0.005)
        # 侧板内壁微拱装饰立柱脚与柱头
        _add_box(bm, (s * 0.452, -0.340, 0.20), (0.018, 0.120, 0.12), RACK_SLOTS["gold"], bevel=0.005)
        _add_box(bm, (s * 0.452, -0.340, 5.05), (0.018, 0.120, 0.12), RACK_SLOTS["gold"], bevel=0.005)

    # 3) 底部稳固底座与圆角香槟金前沿饰条 (Z ∈ [0.00, 0.14])
    _add_box(bm, (0.0, 0.000, 0.070), (1.000, 0.850, 0.140), RACK_SLOTS["wood"], bevel=0.016, bevel_segs=2)
    _add_box(bm, (0.0, -0.415, 0.122), (0.996, 0.022, 0.026), RACK_SLOTS["gold"], bevel=0.004)
    _add_box(bm, (0.0, -0.415, 0.022), (0.996, 0.022, 0.024), RACK_SLOTS["gold"], bevel=0.004)

    # 4) 顶部拱形奶油皇冠楣板 (Z ∈ [5.14, 5.40]) + 弧形香槟金饰线
    _add_box(bm, (0.0, 0.005, 5.330), (1.000, 0.840, 0.140), RACK_SLOTS["wood"], bevel=0.016, bevel_segs=2)
    # 前额拱形雕花压条（沿 X∈[-0.46, +0.46] 优雅上拱，Z: 5.12 -> 5.26 -> 5.12）
    n_arch = 12
    arch_top_pts = []
    for i in range(n_arch + 1):
        t = i / float(n_arch)
        x = -0.46 + 0.92 * t
        z_curve = 5.13 + 0.13 * math.sin(t * math.pi)
        arch_top_pts.append(mathutils.Vector((x, -0.388, z_curve)))
    _add_tube_along_path(bm, arch_top_pts, [0.020] * len(arch_top_pts), segs=6, uv_rect=RACK_SLOTS["gold"])
    # 两侧拱角三角填板（让顶部拱形过渡饱满圆润！）
    for s in (-1.0, 1.0):
        _add_box(bm, (s * 0.41, -0.355, 5.20), (0.14, 0.08, 0.15), RACK_SLOTS["wood"], bevel=0.012)
    # 拱顶居中香槟金珍珠装饰徽扣
    _add_ellipsoid(bm, (0.0, -0.405, 5.29), (0.048, 0.024, 0.040), RACK_SLOTS["gold"], u_seg=10, v_seg=6)
    _add_ellipsoid(bm, (0.0, -0.422, 5.29), (0.024, 0.016, 0.024), RACK_SLOTS["pearl"], u_seg=8, v_seg=5)

    # 5) 水平香槟金主挂杆：严格居中在 Unity Y = 5.05 (Blender Z = 5.05), Unity Z = -0.04 (Blender Y = -0.04)！
    _add_cylinder(
        bm, (0.0, -0.040, 5.050), 0.025, 0.025, 0.94, 14,
        RACK_SLOTS["gold"], rot_euler=(0.0, math.pi * 0.5, 0.0), cap_ends=False,
    )
    # 左右挂杆黄铜法兰座
    for s in (-1.0, 1.0):
        _add_cylinder(
            bm, (s * 0.452, -0.040, 5.050), 0.048, 0.036, 0.036, 10,
            RACK_SLOTS["gold"], rot_euler=(0.0, s * math.pi * 0.5, 0.0), cap_ends=True,
        )

    def rack_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        # 柜内深处与边角烘焙自然 Contact AO
        if co.y > 0.25:
            d_side = max(0.0, abs(co.x) - 0.34) / 0.16
            ao *= (1.0 - 0.18 * d_side)
            if co.z > 4.85:
                ao *= (1.0 - 0.20 * min(1.0, (co.z - 4.85) / 0.40))
            elif co.z < 0.35:
                ao *= (1.0 - 0.16 * min(1.0, (0.35 - co.z) / 0.35))
        if no.z < -0.4:
            ao *= 0.82
        return ao

    return _finalize_obj(bm, "Rack_Ch1_Wardrobe", ao_fn=rack_ao)


# =============================================================================
# 3. 香槟金圆润 3D 精品衣架 (hanger_ch1_gold.fbx, ~250 tris, 挂钩顶内弧在 (0,0,0))
# =============================================================================
def build_hanger_ch1_gold() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 问号形圆润挂钩：内顶弧精确过 (0, 0, 0)，向上微凸至 +0.025，向下接衣架肩颈 (0, 0, -0.078)
    hook_pts = [
        mathutils.Vector((-0.030, 0.0, -0.008)),
        mathutils.Vector((-0.032, 0.0,  0.016)),
        mathutils.Vector((-0.012, 0.0,  0.030)),
        mathutils.Vector(( 0.014, 0.0,  0.026)),
        mathutils.Vector(( 0.024, 0.0,  0.006)),
        mathutils.Vector(( 0.006, 0.0, -0.018)),
        mathutils.Vector(( 0.000, 0.0, -0.044)),
        mathutils.Vector(( 0.000, 0.0, -0.072)),
    ]
    _add_tube_along_path(bm, hook_pts, [0.0095] * len(hook_pts), segs=6, uv_rect=RACK_SLOTS["gold"])

    # 左右优雅斜肩衣臂 + 柔和下横杆（饱满圆润如精品店黄铜衣架，宽 0.44）
    arm_pts = [
        mathutils.Vector((-0.215, 0.0, -0.158)),
        mathutils.Vector((-0.150, 0.0, -0.118)),
        mathutils.Vector((-0.075, 0.0, -0.086)),
        mathutils.Vector(( 0.000, 0.0, -0.072)),
        mathutils.Vector(( 0.075, 0.0, -0.086)),
        mathutils.Vector(( 0.150, 0.0, -0.118)),
        mathutils.Vector(( 0.215, 0.0, -0.158)),
        mathutils.Vector(( 0.195, 0.0, -0.172)),
        mathutils.Vector(( 0.000, 0.0, -0.174)),
        mathutils.Vector((-0.195, 0.0, -0.172)),
    ]
    arm_r = [0.013, 0.0135, 0.014, 0.015, 0.014, 0.0135, 0.013, 0.011, 0.010, 0.011]
    _add_tube_along_path(bm, arm_pts, arm_r, segs=6, uv_rect=RACK_SLOTS["gold"], closed_loop=True)

    # 颈部可爱珍珠小点缀
    _add_ellipsoid(bm, (0.0, -0.014, -0.070), (0.022, 0.016, 0.022), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)

    return _finalize_obj(bm, "Hanger_Ch1_Gold", ao_fn=lambda co, no: 0.90 + 0.10 * max(0.0, no.z))


# =============================================================================
# 4. 底部手持裙柔光 3D 展示圆台 (plinth_held_dress.fbx, ~450 tris, 顶面 y=0.0)
# =============================================================================
def build_plinth_held_dress() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 主奶油珠光转台圆盘（顶面精确 Z = 0.000 -> Unity Y = 0.000！精控 ~450 tris）
    _add_cylinder(bm, (0.0, 0.0, -0.055), 0.46, 0.44, 0.110, 20, RACK_SLOTS["marble"], radial_top_uv=True)
    # 顶部高光泽香槟金包边环
    _add_cylinder(bm, (0.0, 0.0, -0.016), 0.478, 0.468, 0.032, 20, RACK_SLOTS["gold"], cap_ends=False)
    # 下层香槟金阶梯托盘底座
    _add_cylinder(bm, (0.0, 0.0, -0.140), 0.515, 0.475, 0.080, 20, RACK_SLOTS["gold"], cap_ends=True)
    # 沿台身镶嵌 8 颗圆润小珍珠装饰珠
    for k in range(8):
        ang = k * math.pi * 0.25
        _add_ellipsoid(
            bm, (0.468 * math.cos(ang), 0.468 * math.sin(ang), -0.072),
            (0.024, 0.024, 0.024), RACK_SLOTS["pearl"], u_seg=5, v_seg=3,
        )

    def plinth_ao(co: mathutils.Vector, no: mathutils.Vector) -> float:
        ao = 1.0
        if -0.115 < co.z < -0.085:
            ao *= 0.80
        if no.z < -0.4:
            ao *= 0.78
        return ao

    return _finalize_obj(bm, "Plinth_Held_Dress", ao_fn=plinth_ao)


# =============================================================================
# 5. 桌上黄铜立式临时挂钩架 (mech_temp_hook.fbx, ~480 tris, 底 y=0.0, 钩尖 (0, 1.00, -0.14))
# =============================================================================
def build_mech_temp_hook() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 加厚奶油大理石+香槟金双层圆底盘（底面精确 Z=0.0）
    _add_cylinder(bm, (0.0, 0.0, 0.024), 0.255, 0.245, 0.048, 20, RACK_SLOTS["gold"], cap_ends=True)
    _add_cylinder(bm, (0.0, 0.0, 0.062), 0.220, 0.205, 0.036, 18, RACK_SLOTS["marble"], radial_top_uv=True)
    # 底座连接法兰颈
    _add_cylinder(bm, (0.0, 0.055, 0.110), 0.052, 0.030, 0.070, 12, RACK_SLOTS["gold"])

    # 优雅天鹅颈立杆（从底盘后侧上升至 Z=1.12 再前拱垂落至挂钩尖 (0, -0.14, 1.00)，挂 0.88 裙余足 0.12 净空！）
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
    stem_r = [0.024, 0.020, 0.018, 0.017, 0.016, 0.015, 0.014, 0.013, 0.012]
    _add_tube_along_path(bm, stem_pts, stem_r, segs=8, uv_rect=RACK_SLOTS["gold"])

    # 立杆中段装饰球环 & 钩尖珍珠圆顶（防滑可爱细节）
    _add_ellipsoid(bm, (0.0, 0.055, 0.58), (0.034, 0.034, 0.024), RACK_SLOTS["gold"], u_seg=8, v_seg=5)
    _add_ellipsoid(bm, (0.0, -0.118, 0.986), (0.022, 0.022, 0.022), RACK_SLOTS["pearl"], u_seg=8, v_seg=5)

    return _finalize_obj(bm, "Mech_Temp_Hook", ao_fn=lambda co, no: 0.84 + 0.16 * min(1.0, co.z / 0.25))


# =============================================================================
# 6. 可爱翻盖丝带礼盒 (mech_parcel_flap.fbx, ~400 tris, 中心 (0,0,0))
# =============================================================================
def build_mech_parcel_flap() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 圆润倒角粉奶主盒体 (0.66 x 0.44 x 0.64)
    _add_box(bm, (0.0, 0.0, -0.02), (0.64, 0.42, 0.58), RACK_SLOTS["parcel"], bevel=0.045, bevel_segs=2)
    # 左右微掀双翻盖顶翼（视觉一眼识别“可翻盖拆盲盒”！）
    _add_box(bm, (-0.17, 0.0, 0.295), (0.32, 0.44, 0.042), RACK_SLOTS["parcel"], bevel=0.012, rot_euler=(0.0, -0.11, 0.0))
    _add_box(bm, ( 0.17, 0.0, 0.295), (0.32, 0.44, 0.042), RACK_SLOTS["parcel"], bevel=0.012, rot_euler=(0.0,  0.11, 0.0))
    # 十字丝缎玫瑰丝带环抱
    _add_box(bm, (0.0, 0.0, -0.02), (0.11, 0.445, 0.61), RACK_SLOTS["ribbon"], bevel=0.008)
    _add_box(bm, (0.0, 0.0, -0.02), (0.665, 0.11, 0.61), RACK_SLOTS["ribbon"], bevel=0.008)
    # 顶部迷你立体蝴蝶结
    _add_ellipsoid(bm, (0.0, 0.0, 0.345), (0.042, 0.036, 0.036), RACK_SLOTS["ribbon"], u_seg=6, v_seg=4)
    for s in (-1.0, 1.0):
        _add_ellipsoid(bm, (s * 0.098, 0.0, 0.365), (0.092, 0.046, 0.056), RACK_SLOTS["ribbon"],
                       u_seg=6, v_seg=4, rot_euler=(0.0, s * 0.22, 0.0), pinch_x=s * 0.50)

    return _finalize_obj(bm, "Mech_Parcel_Flap", ao_fn=lambda co, no: 0.85 + 0.15 * max(0.0, no.z * 0.5 + 0.5))


# =============================================================================
# 7. 半透欧根纱防尘衣罩 (mech_dust_cover.fbx, ~480 tris, 原点 (0,0,0), y∈[-0.94,+0.02])
# =============================================================================
def build_mech_dust_cover() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)

    # 精确套在 LOD1 挂裙外围 (宽 0.76, 深 0.42, 高 [-0.94..+0.02])，精控 ~476 tris，UV 精准对齐 organza 槽位！
    ns = 22
    profile = [
        (-0.940, 0.360, 0.185, 0.016),  # 底边微收
        (-0.880, 0.382, 0.212, 0.018),  # 最宽下摆
        (-0.680, 0.364, 0.208, 0.012),  # 中下裙段
        (-0.460, 0.336, 0.198, 0.006),  # 柔和腰弧
        (-0.240, 0.308, 0.184, 0.000),  # 胸肩部
        (-0.105, 0.254, 0.142, 0.000),  # 斜肩收拢
        (-0.025, 0.112, 0.072, 0.000),  # 领口收口
        ( 0.010, 0.052, 0.044, 0.000),  # 挂钩孔圈
    ]
    rings = []
    for z, rx, ry, sc in profile:
        ring = []
        for i in range(ns):
            th = -math.pi + (2.0 * math.pi * i) / ns
            wave = 1.0 + 0.025 * math.cos(10 * th) if z < -0.4 else 1.0
            zip_bump = 0.012 * math.exp(-((th / 0.16) ** 2))
            x = rx * wave * math.sin(th)
            y = -(ry * wave + zip_bump) * math.cos(th)
            zi = z - sc * math.cos(11 * th)
            ring.append(bm.verts.new((x, y, zi)))
        rings.append(ring)

    ou0, ov0, ou1, ov1 = RACK_SLOTS["organza"]
    for ir in range(len(rings) - 1):
        va = ov0 + (ov1 - ov0) * (ir / float(len(rings) - 1))
        vb = ov0 + (ov1 - ov0) * ((ir + 1) / float(len(rings) - 1))
        for i in range(ns):
            j = (i + 1) % ns
            ua = ou0 + (ou1 - ou0) * (i / float(ns))
            ub = ou0 + (ou1 - ou0) * ((i + 1) / float(ns))
            f = bm.faces.new([rings[ir][i], rings[ir][j], rings[ir + 1][j], rings[ir + 1][i]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    # 底部封闭柔和薄底面 + 顶部金孔圈
    vc_bot = bm.verts.new((0.0, 0.0, -0.920))
    for i in range(ns):
        j = (i + 1) % ns
        f = bm.faces.new([rings[0][j], rings[0][i], vc_bot])
        f.smooth = True
        for lp in f.loops:
            lp[uv_layer].uv = ((ou0 + ou1) * 0.5, ov0 + 0.01)
            lp[col_layer] = WHITE_AO

    # 顶部挂钩穿孔金环 (r=0.055)
    ring_pts = [mathutils.Vector((0.052 * math.cos(2 * math.pi * k / 10),
                                  0.044 * math.sin(2 * math.pi * k / 10), 0.012)) for k in range(10)]
    _add_tube_along_path(bm, ring_pts, [0.012] * 10, segs=5, uv_rect=RACK_SLOTS["gold"], closed_loop=True)

    return _finalize_obj(bm, "Mech_Dust_Cover", ao_fn=lambda co, no: 0.88 + 0.12 * max(0.0, no.z * 0.5 + 0.5))


# =============================================================================
# 8. 无极点畸变虹彩光滑泡泡球 (mech_bubble_orb.fbx, 精确 320 tris, r=0.48)
# =============================================================================
def build_mech_bubble_orb() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)
    # subdivisions=3 在 Blender bmesh.create_icosphere 中恰好输出 320 个等边光滑三角面，0 极点挤皱！
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=0.48)
    for f in bm.faces:
        f.smooth = True
        for lp in f.loops:
            p = lp.vert.co.normalized()
            u = 0.5 + math.atan2(p.x, -p.y) / (2.0 * math.pi)
            v = 0.5 + math.asin(max(-1.0, min(1.0, p.z))) / math.pi
            lp[uv_layer].uv = (u, v)
            lp[col_layer] = WHITE_AO
    return _finalize_obj(bm, "Mech_Bubble_Orb")


# =============================================================================
# 9. 跨列 1.0 单位悬链 3D 金链条 (mech_gold_chain.fbx, ~500 tris, X∈[-0.50,+0.50])
# =============================================================================
def build_mech_gold_chain() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    n_links = 7
    # 沿跨度 X∈[-0.415, +0.415] 呈优美悬链线微垂 (Z: 0 -> -0.09 -> 0)，加上两端环精确落于 X∈[-0.500, +0.500]！
    for i in range(n_links):
        t = i / float(n_links - 1)
        cx = -0.405 + 0.810 * t
        cz = -0.090 * math.sin(t * math.pi)
        dz_dx = -0.090 * math.pi * math.cos(t * math.pi) / 0.810
        pitch_y = -math.atan(dz_dx)
        roll_x = 0.0 if (i % 2 == 0) else (math.pi * 0.5)
        rot = mathutils.Euler((roll_x, pitch_y, 0.0), "XYZ").to_matrix()
        ctr = mathutils.Vector((cx, 0.0, cz))

        n_ring = 8
        pts = []
        for k in range(n_ring):
            ang = (2.0 * math.pi * k) / n_ring
            lx = 0.078 * math.cos(ang)
            lz = 0.038 * math.sin(ang)
            pts.append(ctr + rot @ mathutils.Vector((lx, 0.0, lz)))
        _add_tube_along_path(bm, pts, [0.0165] * n_ring, segs=4, uv_rect=RACK_SLOTS["gold"], closed_loop=True)

    # 两端墙锚金扣环精确收于 X = ±0.500
    for s in (-1.0, 1.0):
        _add_ellipsoid(bm, (s * 0.478, 0.0, 0.0), (0.022, 0.028, 0.028), RACK_SLOTS["gold"], u_seg=6, v_seg=4)

    return _finalize_obj(bm, "Mech_Gold_Chain", ao_fn=lambda co, no: 0.88 + 0.12 * max(0.0, no.z * 0.5 + 0.5))


# =============================================================================
# 10–12. 3 件 Blender 3D 连衣裙立体挂件 (300–500 tris/件)
# =============================================================================
def build_charm_ribbon_bow() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 高定双层饱满大丝带结：原点 (0,0,0) 在背部贴合点，正面朝 -Y (Unity -Z)
    _add_ellipsoid(bm, (0.0, -0.028, 0.0), (0.034, 0.024, 0.030), RACK_SLOTS["ribbon"], u_seg=8, v_seg=5)
    _add_ellipsoid(bm, (0.0, -0.048, 0.0), (0.016, 0.012, 0.016), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)
    for s in (-1.0, 1.0):
        # 主丰满结瓣
        _add_ellipsoid(bm, (s * 0.078, -0.034, 0.012), (0.078, 0.028, 0.052), RACK_SLOTS["ribbon"],
                       u_seg=8, v_seg=5, rot_euler=(0.0, s * 0.18, s * 0.24), pinch_x=s * 0.55)
        # 优雅飘带燕尾
        _add_ellipsoid(bm, (s * 0.044, -0.024, -0.074), (0.026, 0.012, 0.076), RACK_SLOTS["ribbon"],
                       u_seg=6, v_seg=4, rot_euler=(-0.10, -s * 0.28, 0.0))
    return _finalize_obj(bm, "Charm_Ribbon_Bow", ao_fn=lambda co, no: 0.85 + 0.15 * max(0.0, -no.y * 0.5 + 0.5))


def build_charm_pearl_brooch() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    # 香槟金椭圆雕花底座托架
    _add_cylinder(bm, (0.0, -0.012, 0.0), 0.072, 0.076, 0.020, 16, RACK_SLOTS["gold"],
                  rot_euler=(math.pi * 0.5, 0.0, 0.0))
    # 居中糖果玫瑰宝石蛋面主石
    _add_ellipsoid(bm, (0.0, -0.028, 0.0), (0.046, 0.024, 0.056), RACK_SLOTS["ribbon"], u_seg=10, v_seg=5)
    # 环绕 8 颗圆润乳白珍珠
    for k in range(8):
        ang = (2.0 * math.pi * k) / 8.0
        _add_ellipsoid(
            bm, (0.068 * math.cos(ang), -0.024, 0.076 * math.sin(ang)),
            (0.018, 0.016, 0.018), RACK_SLOTS["pearl"], u_seg=6, v_seg=3,
        )
    # 底部悬挂一颗优雅垂坠水滴小珍珠
    _add_ellipsoid(bm, (0.0, -0.022, -0.108), (0.018, 0.016, 0.026), RACK_SLOTS["pearl"], u_seg=6, v_seg=4)
    return _finalize_obj(bm, "Charm_Pearl_Brooch", ao_fn=lambda co, no: 0.86 + 0.14 * max(0.0, -no.y * 0.5 + 0.5))


def build_charm_lace_collar() -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    bm = bmesh.new()
    uv_layer, col_layer = _layers(bm)
    # 维多利亚波浪扇形蕾丝领围（贴合人偶颈肩原点 (0,0,0)，12 瓣圆润花边 + 绕领珍珠珠链 + 金宝石扣，~410 tris）
    ns = 24
    r_in, r_out = 0.072, 0.168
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
    for ir in range(len(strips) - 1):
        va = pv0 + (pv1 - pv0) * (ir / 3.0)
        vb = pv0 + (pv1 - pv0) * ((ir + 1) / 3.0)
        for i in range(ns):
            j = (i + 1) % ns
            ua = pu0 + (pu1 - pu0) * (i / float(ns))
            ub = pu0 + (pu1 - pu0) * ((i + 1) / float(ns))
            f = bm.faces.new([strips[ir][i], strips[ir][j], strips[ir + 1][j], strips[ir + 1][i]])
            f.smooth = True
            for lp, uv in zip(f.loops, [(ua, va), (ub, va), (ub, vb), (ua, vb)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = WHITE_AO

    # 8 颗沿扇形领缘镶嵌的小珍珠 + 居中玫瑰丝带金宝石扣
    for k in range(8):
        th = -math.radians(105) + math.radians(210) * (k / 7.0)
        front_dip = 0.036 * math.exp(-((th / 0.72) ** 2))
        _add_ellipsoid(
            bm, (0.148 * math.sin(th), -0.148 * math.cos(th), -0.020 - front_dip),
            (0.011, 0.011, 0.011), RACK_SLOTS["gold"], u_seg=5, v_seg=3,
        )
    _add_ellipsoid(bm, (0.0, -0.115, -0.022), (0.026, 0.016, 0.022), RACK_SLOTS["gold"], u_seg=6, v_seg=4)
    _add_ellipsoid(bm, (0.0, -0.128, -0.022), (0.016, 0.012, 0.016), RACK_SLOTS["ribbon"], u_seg=6, v_seg=3)
    return _finalize_obj(bm, "Charm_Lace_Collar", ao_fn=lambda co, no: 0.86 + 0.14 * max(0.0, no.z * 0.5 + 0.5))


# =============================================================================
# Part C: 综合视觉 QA 渲染拼图 (Tools/ai3d/out_hy3d/p0_blender_world_qa.png)
# =============================================================================
def _apply_tex_mat(obj: bpy.types.Object, png_path: Path, roughness: float = 0.65,
                   alpha: float = 1.0, base_mul: Tuple[float, float, float] | None = None) -> None:
    mat = bpy.data.materials.new(f"Mat_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    if png_path is not None and png_path.exists():
        tex = nt.nodes.new("ShaderNodeTexImage")
        img = bpy.data.images.load(str(png_path))
        img.alpha_mode = "NONE"
        tex.image = img
        if base_mul is not None:
            mix_n = nt.nodes.new("ShaderNodeMix")
            mix_n.data_type = "RGBA"
            mix_n.blend_type = "MULTIPLY"
            mix_n.inputs["Factor"].default_value = 1.0
            mix_n.inputs[7].default_value = (*base_mul, 1.0)
            nt.links.new(tex.outputs["Color"], mix_n.inputs[6])
            nt.links.new(mix_n.outputs[2], bsdf.inputs["Base Color"])
        else:
            nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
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
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.72
    scene.world = world

    sun_d = bpy.data.lights.new("KeySun", "SUN")
    sun_d.energy = 1.45
    sun = bpy.data.objects.new("KeySun", sun_d)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(38), math.radians(-22), math.radians(-24))

    fill_d = bpy.data.lights.new("FillSun", "SUN")
    fill_d.energy = 0.45
    fill = bpy.data.objects.new("FillSun", fill_d)
    scene.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(52), math.radians(30), math.radians(40))
    return scene


def _render_to_array(scene: bpy.types.Scene, cam_loc: Tuple[float, float, float],
                     target: Tuple[float, float, float], lens: float = 45.0) -> np.ndarray:
    cam_d = bpy.data.cameras.new("QACam")
    cam_d.type = "PERSP"
    cam_d.lens = lens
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


def render_world_qa_sheet() -> None:
    W, H = 768, 768

    # Panel 1 (Top-Left): Ch.1 3D 精品屋 + 真实主角人偶穿新洛丽塔裙立于 y=0 圆台（正面视角）
    sc = _setup_qa_scene(W, H, (0.98, 0.95, 0.93))
    for o in _import_fbx_meshes(STAGES_DIR / "room_ch1_boutique.fbx"):
        _apply_tex_mat(o, TEX_DIR / "room_ch1_boutique.png", roughness=0.72)
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "hero_chibi_rig.fbx"))
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "hair_apricot.fbx"))
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "tpl_lolita_bell.fbx"))
    for o in bpy.context.scene.objects:
        if o.type != "MESH" or "Room_" in o.name:
            continue
        if "TorsoInner" in o.name or "UpperArms" in o.name:
            o.hide_render = True
            continue
        if "Hair" in o.name:
            _apply_tex_mat(o, TEX_DIR / "hair_apricot.png", roughness=0.65)
        elif "Dress_" in o.name:
            _apply_tex_mat(o, TEX_DIR / "tpl_p0_lolita.png", roughness=0.68)
        else:
            _apply_tex_mat(o, TEX_DIR / "body_skin.png", roughness=0.72)
    p_room_front = _render_to_array(sc, (0.0, -3.75, 1.25), (0.0, 0.20, 0.85), lens=38.0)

    # Panel 2 (Top-Right): 精品屋 35° 斜视微缩沙盘全貌（验收窗/帘/衣架/礼盒/小圆几/顶部仙女灯！）
    p_room_34 = _render_to_array(sc, (-2.35, -3.45, 2.05), (0.05, 0.65, 1.00), lens=32.0)

    # Panel 3 (Bottom-Left): 4 列无缝拼接 3D 衣柜架 + 全部 6 套 LOD1 挂裙 + 衣架 + 金链 + 防尘罩 + 气泡
    sc = _setup_qa_scene(W, H, (0.95, 0.93, 0.97))
    for col in range(4):
        cx = (col - 1.5) * 1.00
        for o in _import_fbx_meshes(STAGES_DIR / "rack_ch1_wardrobe.fbx"):
            o.location.x += cx
            _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.62)

    dress_grid = [
        (0, 4.92, "lod1_sailor_puff",      TEX_DIR / "tpl_teal_sailor.png"),
        (0, 3.85, "lod1_pinafore_overall", TEX_DIR / "tpl_p0_pinafore.png"),
        (1, 4.92, "lod1_peterpan_puff",    TEX_DIR / "tpl_pink_gingham.png"),
        (1, 3.85, "lod1_lolita_bell",      TEX_DIR / "tpl_p0_lolita.png"),
        (2, 4.92, "lod1_sleeveless_a",     TEX_DIR / "tpl_strawberry.png"),
        (2, 3.85, "lod1_tiered_cake",      TEX_DIR / "tpl_black_ribbon.png"),
        (3, 4.92, "lod1_lolita_bell",      TEX_DIR / "tpl_base_heart.png"),
        (3, 3.85, "lod1_sailor_puff",      TEX_DIR / "tpl_base_plaid.png"),
    ]
    for col, z_pos, lod_name, tex_p in dress_grid:
        cx = (col - 1.5) * 1.00
        for o in _import_fbx_meshes(STAGES_DIR / "hanger_ch1_gold.fbx"):
            o.location.x += cx
            o.location.y += -0.04
            o.location.z += z_pos + 0.13
            _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.35)
        for o in _import_fbx_meshes(BOARD_LOD1_DIR / f"{lod_name}.fbx"):
            o.location.x += cx
            o.location.y += -0.04
            o.location.z += z_pos
            _apply_tex_mat(o, tex_p, roughness=0.68)

    # 在第 3 列挂载金链条 + 第 0 列下格展示包裹 + 第 2 列下格展示防尘罩 + 第 3 列下格展示泡泡球
    for o in _import_fbx_meshes(STAGES_DIR / "mech_gold_chain.fbx"):
        o.location.x += 1.50
        o.location.y += -0.34
        o.location.z += 4.35
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.32)
    for o in _import_fbx_meshes(STAGES_DIR / "mech_parcel_flap.fbx"):
        o.location.x += -1.50
        o.location.y += -0.06
        o.location.z += 2.35
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.58)
    for o in _import_fbx_meshes(STAGES_DIR / "mech_dust_cover.fbx"):
        o.location.x += 0.50
        o.location.y += -0.04
        o.location.z += 2.80
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.55, alpha=0.52)
    for o in _import_fbx_meshes(STAGES_DIR / "mech_bubble_orb.fbx"):
        o.location.x += 1.50
        o.location.y += -0.05
        o.location.z += 2.35
        _apply_tex_mat(o, None, roughness=0.15, alpha=0.38, base_mul=(0.82, 0.94, 1.0))

    p_rack = _render_to_array(sc, (0.0, -7.2, 4.35), (0.0, 0.0, 3.25), lens=44.0)

    # Panel 4 (Bottom-Right): 展台 + 临时挂钩（实挂一条裙子！）+ 机制件 + 3 枚裙挂件近景陈列台
    sc = _setup_qa_scene(W, H, (0.96, 0.94, 0.96))
    # Row 1 (bottom): plinth_held_dress + held dress on it | mech_temp_hook + hanging dress | mech_parcel_flap
    for o in _import_fbx_meshes(STAGES_DIR / "plinth_held_dress.fbx"):
        o.location.x += -0.95
        o.location.z += 0.18
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.45)
    for o in _import_fbx_meshes(BOARD_LOD1_DIR / "lod1_pinafore_overall.fbx"):
        o.location.x += -0.95
        o.location.z += 1.08
        _apply_tex_mat(o, TEX_DIR / "tpl_p0_pinafore.png", roughness=0.68)

    for o in _import_fbx_meshes(STAGES_DIR / "mech_temp_hook.fbx"):
        o.location.x += 0.05
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.38)
    for o in _import_fbx_meshes(BOARD_LOD1_DIR / "lod1_lolita_bell.fbx"):
        o.location.x += 0.05
        o.location.y += -0.14
        o.location.z += 1.00
        _apply_tex_mat(o, TEX_DIR / "tpl_p0_lolita.png", roughness=0.68)

    for o in _import_fbx_meshes(STAGES_DIR / "mech_parcel_flap.fbx"):
        o.location.x += 1.00
        o.location.z += 0.36
        _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.55)

    # Row 2 (top shelf): 3 charms scaled 2.4x (lace_collar tilted 48° so scalloped bib + pearls show clearly!)
    for idx, (cname, cx) in enumerate([
        ("charm_ribbon_bow", -0.85),
        ("charm_pearl_brooch", 0.0),
        ("charm_lace_collar", 0.85),
    ]):
        for o in _import_fbx_meshes(STAGES_DIR / f"{cname}.fbx"):
            o.location.x += cx
            o.location.z += 1.62
            o.scale = (2.4, 2.4, 2.4)
            if cname == "charm_lace_collar":
                o.rotation_euler.x += math.radians(52.0)
            _apply_tex_mat(o, TEX_DIR / "rack_ch1_wardrobe.png", roughness=0.42)

    p_props = _render_to_array(sc, (0.0, -3.75, 1.28), (0.0, 0.0, 0.92), lens=44.0)

    top_row = np.concatenate([p_room_front, p_room_34], axis=1)
    bot_row = np.concatenate([p_rack, p_props], axis=1)
    full = np.concatenate([top_row, bot_row], axis=0)
    out_qa = OUT_HY3D / "p0_blender_world_qa.png"
    save_rgba_png(full, out_qa)
    print(f"🖼️ Phase 0 3D 精品屋/衣柜/机制件/挂件 4 宫格质检图 -> {out_qa}")


def main() -> None:
    # Step 1: 生成 2 张 1024x1024 Trim Sheet
    subprocess.run(["/usr/bin/python3", str(Path(__file__).resolve()), "--textures-only"], check=True)

    builders = [
        ("room_ch1_boutique",  build_room_ch1_boutique),
        ("rack_ch1_wardrobe",  build_rack_ch1_wardrobe),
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

    render_world_qa_sheet()


if __name__ == "__main__":
    main()
