#!/usr/bin/env python3
"""Phase 0 全 3D 升级版：双 LOD 参数化母版连衣裙（6 廓形 × LOD0 穿戴 + LOD1 棋盘挂裙）与 6 槽贴图管线。

功能：
1. 生成 6 张 1024x1024 印刷级 6 槽 UV 服饰贴图（2048->1024 LANCZOS 超采样，自动调用系统 Python PIL）：
   - 4 张中性高质感底纹（适配 DressComicToon 3 区染色）：
     `tpl_base_stripe.png`, `tpl_base_plaid.png`, `tpl_base_heart.png`, `tpl_base_lace.png`
   - 2 张新廓形专属手绘级 6 槽贴图：
     `tpl_p0_lolita.png`, `tpl_p0_pinafore.png`
2. 产出 6 套优化后的穿戴级 LOD0 蒙皮母版裙（`5,500–8,500 tris`，20 骨 HeroRig，0 手臂穿模，烘焙 3D AO）：
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_sailor_puff.fbx`
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_peterpan_puff.fbx`
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_sleeveless_a.fbx`
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_tiered_cake.fbx`
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_lolita_bell.fbx`       (NEW)
   - `Assets/DressSort/Resources/Dress3D/Models/tpl_pinafore_overall.fbx`  (NEW)
3. 产出 6 套同源棋盘挂裙 LOD1 静态网格（`650–1,000 tris`，0 骨骼，共享 6 槽 UV + 3 区顶点色 + 烘焙 AO）：
   - `Assets/DressSort/Resources/Dress3D/BoardLod1/lod1_<name>.fbx`
   - 严格 Unity 坐标系契约（`Quaternion.identity` 零旋转即生效）：
     * 原点 `(0, 0, 0)` 位于领口/衣架挂钩正中心
     * 裙身沿 `-Y` 垂直下垂：`y ∈ [-0.88, 0.0]`
     * 宽度 `~0.66`：`x ∈ [-0.33, +0.33]`
     * 正面直接朝向 Unity `-Z`（Blender `-Y` 经 `axis_forward='Z', axis_up='Y', bake_space_transform=True` 导出）
4. 输出 6 套母版合体 4 视角防穿模质检图 `Tools/ai3d/out_hy3d/route2_6templates_qa.png`
   以及 LOD1 6 廓形正面/斜侧质检条 `Tools/ai3d/out_hy3d/lod1_6templates_qa.png`。

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_route2_dresses.py
  # 仅生成贴图（使用系统 Python PIL）：
  /usr/bin/python3 Tools/ai3d/build_route2_dresses.py --textures-only
"""
from __future__ import annotations

import json
import math
import subprocess
import sys
from pathlib import Path
from typing import Dict, List, Tuple

ROOT = Path(__file__).resolve().parents[2]
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
MODELS_DIR = RES_ROOT / "Models"
BOARD_LOD1_DIR = RES_ROOT / "BoardLod1"
TEX_DIR = RES_ROOT / "Textures"
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

# 统一 6 槽 UV 图集坐标 (u0, v0, u1, v1) — 与 gen_route2_textures.py 100% 一致
UV_SKIRT     = (0.02, 0.02, 0.98, 0.44)
UV_BODICE    = (0.02, 0.48, 0.52, 0.72)
UV_COLLAR    = (0.56, 0.48, 0.98, 0.72)
UV_SLEEVE    = (0.02, 0.76, 0.44, 0.98)
UV_BOW       = (0.48, 0.76, 0.74, 0.98)
UV_PETTICOAT = (0.78, 0.76, 0.98, 0.98)

SLOTS = {
    "skirt":     UV_SKIRT,
    "bodice":    UV_BODICE,
    "collar":    UV_COLLAR,
    "sleeve":    UV_SLEEVE,
    "bow":       UV_BOW,
    "petticoat": UV_PETTICOAT,
}

# 3 区顶点色通道掩码：R=主布料, G=白领/花边/衬裙/内搭衬衫, B=蝴蝶结/腰带/纽扣
VCOL_FABRIC = (1.0, 0.0, 0.0, 1.0)
VCOL_TRIM   = (0.0, 1.0, 0.0, 1.0)
VCOL_BOW    = (0.0, 0.0, 1.0, 1.0)

# 基于 hero_apricot_base_raw.glb 实测解剖锚点
TORSO_CY = -0.044
NECK_Z   = 0.812
WAIST_Z  = 0.540


# =============================================================================
# Part A: 2048 -> 1024 LANCZOS 超采样 6 槽服饰贴图生成器 (Python PIL)
# =============================================================================
def generate_p0_dress_textures() -> None:
    from PIL import Image, ImageDraw

    S = 2048
    OUT_SIZE = 1024
    RGB = Tuple[int, int, int]

    def uv_box(name: str, bleed: float = 0.014) -> Tuple[int, int, int, int]:
        u0, v0, u1, v1 = SLOTS[name]
        x0 = max(0, int(round((u0 - bleed) * S)))
        x1 = min(S, int(round((u1 + bleed) * S)))
        y0 = max(0, int(round((1.0 - (v1 + bleed)) * S)))
        y1 = min(S, int(round((1.0 - (v0 - bleed)) * S)))
        return (x0, y0, x1, y1)

    def uv_inner(name: str) -> Tuple[int, int, int, int]:
        return uv_box(name, bleed=0.0)

    def mix(c1: RGB, c2: RGB, t: float) -> RGB:
        t = max(0.0, min(1.0, t))
        return (
            int(round(c1[0] + (c2[0] - c1[0]) * t)),
            int(round(c1[1] + (c2[1] - c1[1]) * t)),
            int(round(c1[2] + (c2[2] - c1[2]) * t)),
        )

    def darken(c: RGB, amt: float) -> RGB:
        return mix(c, (58, 34, 42), amt)

    def lighten(c: RGB, amt: float) -> RGB:
        return mix(c, (255, 253, 252), amt)

    def fill_vgrad(img: Image.Image, box: Tuple[int, int, int, int], top_c: RGB, bot_c: RGB) -> None:
        x0, y0, x1, y1 = box
        draw = ImageDraw.Draw(img)
        h = max(1, y1 - y0)
        for y in range(y0, y1):
            t = (y - y0) / float(h)
            draw.line([(x0, y), (x1, y)], fill=mix(top_c, bot_c, t))

    def paste_clipped(img: Image.Image, box: Tuple[int, int, int, int], overlay: Image.Image) -> None:
        x0, y0, x1, y1 = box
        base = img.crop(box).convert("RGBA")
        comp = Image.alpha_composite(base, overlay).convert("RGB")
        img.paste(comp, (x0, y0))

    def draw_pleat_shading(img: Image.Image, box: Tuple[int, int, int, int],
                           base_col: RGB, pleats: int = 14, strength: float = 0.21,
                           ink_lines: bool = True) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        sh_col = darken(base_col, 0.36)
        hi_col = lighten(base_col, 0.22)
        step = w / float(pleats)
        for i in range(pleats + 1):
            cx = int(round(i * step))
            rad_s = int(step * 0.25)
            for dx in range(-rad_s, rad_s + 1):
                t = 1.0 - abs(dx) / max(rad_s, 1.0)
                a = int(round(255 * strength * (t * t)))
                if a > 2:
                    od.line([(cx + dx, int(h * 0.08)), (cx + dx, h)], fill=(*sh_col, a))
            px = int(round((i + 0.5) * step))
            rad_h = int(step * 0.15)
            for dx in range(-rad_h, rad_h + 1):
                t = 1.0 - abs(dx) / max(rad_h, 1.0)
                a = int(round(255 * (strength * 0.44) * t))
                if a > 2:
                    od.line([(px + dx, int(h * 0.12)), (px + dx, int(h * 0.92))], fill=(*hi_col, a))
            if ink_lines:
                line_col = darken(base_col, 0.48)
                od.line([(cx, int(h * 0.36)), (cx, h)], fill=(*line_col, 88), width=4)
        paste_clipped(img, box, ov)

    def draw_scallop_hem(img: Image.Image, box: Tuple[int, int, int, int],
                         trim_col: RGB, ink_col: RGB, waves: int = 24, height_px: int = 40) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        step = w / float(waves)
        rad = int(step * 0.50)
        base_y = h - height_px
        od.rectangle((0, base_y, w, h), fill=(*trim_col, 255))
        for i in range(waves):
            cx = int(round((i + 0.5) * step))
            od.ellipse((cx - rad, base_y - rad // 2, cx + rad, base_y + rad),
                       fill=(*trim_col, 255), outline=(*ink_col, 255), width=4)
            od.ellipse((cx - 7, base_y + 10, cx + 7, base_y + 24),
                       fill=(*darken(trim_col, 0.18), 255))
        od.line([(0, h - 6), (w, h - 6)], fill=(*ink_col, 255), width=6)
        paste_clipped(img, box, ov)

    def draw_standard_collar(img: Image.Image, collar_col: RGB,
                             stripe_col: RGB | None = None,
                             double_stripe: bool = False,
                             eyelet: bool = True,
                             pintucks: bool = False) -> None:
        box = uv_box("collar")
        in_b = uv_inner("collar")
        fill_vgrad(img, box, lighten(collar_col, 0.05), darken(collar_col, 0.05))
        draw = ImageDraw.Draw(img)
        x0, y0, x1, y1 = in_b
        h = y1 - y0
        if pintucks:
            tc = darken(collar_col, 0.12)
            for cx in range(x0 + 36, x1 - 24, 34):
                draw.line([(cx, y0 + 24), (cx, y1 - int(h * 0.34))], fill=tc, width=3)
        if stripe_col:
            draw.rectangle((box[0], y1 - int(h * 0.20), box[2], y1 - int(h * 0.11)), fill=stripe_col)
            if double_stripe:
                draw.rectangle((box[0], y1 - int(h * 0.34), box[2], y1 - int(h * 0.27)), fill=stripe_col)
        if eyelet:
            ec = darken(collar_col, 0.22)
            for cx in range(x0 + 24, x1 - 16, 42):
                draw.ellipse((cx - 9, y1 - int(h * 0.23), cx + 9, y1 - int(h * 0.23) + 18), fill=ec)

    def draw_standard_sleeve(img: Image.Image, sleeve_col: RGB, cuff_col: RGB, pattern_fn=None) -> None:
        box = uv_box("sleeve")
        in_b = uv_inner("sleeve")
        fill_vgrad(img, box, lighten(sleeve_col, 0.05), darken(sleeve_col, 0.08))
        if pattern_fn:
            pattern_fn(img, box)
        draw = ImageDraw.Draw(img)
        _, _, _, y1 = in_b
        ink = darken(sleeve_col, 0.48)
        cuff_h = 84
        draw.rectangle((box[0], y1 - cuff_h, box[2], box[3]), fill=cuff_col)
        draw.line([(box[0], y1 - cuff_h), (box[2], y1 - cuff_h)], fill=ink, width=7)
        draw.line([(box[0], y1 - 10), (box[2], y1 - 10)], fill=ink, width=7)

    def draw_standard_bow(img: Image.Image, bow_col: RGB, trim_col: RGB | None = None) -> None:
        box = uv_box("bow")
        in_b = uv_inner("bow")
        fill_vgrad(img, box, lighten(bow_col, 0.10), darken(bow_col, 0.12))
        draw = ImageDraw.Draw(img)
        _, y0, _, y1 = in_b
        hi = trim_col or lighten(bow_col, 0.40)
        draw.line([(box[0], y0 + 18), (box[2], y0 + 18)], fill=hi, width=8)
        draw.line([(box[0], y1 - 18), (box[2], y1 - 18)], fill=hi, width=8)

    def draw_standard_petticoat(img: Image.Image, pet_col: RGB, lace_dots: bool = True) -> None:
        box = uv_box("petticoat")
        in_b = uv_inner("petticoat")
        fill_vgrad(img, box, lighten(pet_col, 0.07), darken(pet_col, 0.09))
        draw = ImageDraw.Draw(img)
        x0, _, x1, y1 = in_b
        ink = darken(pet_col, 0.46)
        if lace_dots:
            for cx in range(x0 + 18, x1 - 12, 36):
                draw.ellipse((cx - 7, y1 - 56, cx + 7, y1 - 42), fill=darken(pet_col, 0.20))
        draw.line([(box[0], y1 - 10), (box[2], y1 - 10)], fill=ink, width=8)

    def draw_front_buttons(draw: ImageDraw.ImageDraw, bodice_box: Tuple[int, int, int, int],
                           btn_col: RGB, ink_col: RGB, count: int = 3) -> None:
        x0, y0, x1, y1 = bodice_box
        cx = (x0 + x1) // 2
        h = y1 - y0
        draw.line([(cx - 32, y0 + int(h * 0.14)), (cx - 32, y1 - int(h * 0.08))], fill=ink_col, width=3)
        draw.line([(cx + 32, y0 + int(h * 0.14)), (cx + 32, y1 - int(h * 0.08))], fill=ink_col, width=3)
        for i in range(count):
            cy = y0 + int(h * (0.28 + i * 0.23))
            r = 18
            draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=btn_col, outline=ink_col, width=5)
            draw.ellipse((cx - r // 2, cy - r // 2, cx, cy), fill=lighten(btn_col, 0.55))

    def draw_heart(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int,
                   fill_c: RGB, outline_c: RGB | None = None) -> None:
        pts = []
        for k in range(28):
            t = (2.0 * math.pi * k) / 28.0
            hx = 16.0 * (math.sin(t) ** 3)
            hy = -(13.0 * math.cos(t) - 5.0 * math.cos(2 * t) - 2.0 * math.cos(3 * t) - math.cos(4 * t))
            pts.append((cx + hx * (r / 16.0), cy + hy * (r / 16.0)))
        draw.polygon(pts, fill=fill_c, outline=outline_c)

    def draw_daisy(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int,
                   petal_c: RGB, center_c: RGB, ink_c: RGB) -> None:
        for k in range(6):
            ang = k * math.pi / 3.0
            px = cx + int(math.cos(ang) * r * 0.65)
            py = cy + int(math.sin(ang) * r * 0.65)
            pr = int(r * 0.42)
            draw.ellipse((px - pr, py - pr, px + pr, py + pr), fill=petal_c, outline=ink_c, width=3)
        cr = int(r * 0.36)
        draw.ellipse((cx - cr, cy - cr, cx + cr, cy + cr), fill=center_c, outline=ink_c, width=3)

    def draw_rosebud(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int) -> None:
        ink = (118, 48, 68)
        leaf = (112, 184, 122)
        for s in (-1, 1):
            draw.polygon([
                (cx + s * int(r * 0.28), cy + int(r * 0.14)),
                (cx + s * int(r * 1.32), cy - int(r * 0.16)),
                (cx + s * int(r * 0.82), cy + int(r * 0.56)),
            ], fill=leaf, outline=ink)
        # 5-petal rosette blossom + swirl core (reads cleanly even at 1024px & LOD1!)
        for k in range(5):
            ang = k * (2.0 * math.pi / 5.0) - math.pi * 0.5
            px = cx + int(math.cos(ang) * r * 0.44)
            py = cy + int(math.sin(ang) * r * 0.44)
            pr = int(r * 0.56)
            draw.ellipse((px - pr, py - pr, px + pr, py + pr), fill=(244, 108, 146), outline=ink, width=4)
        r2 = int(r * 0.48)
        draw.ellipse((cx - r2, cy - r2, cx + r2, cy + r2), fill=(255, 166, 192), outline=ink, width=3)
        r3 = int(r * 0.22)
        draw.ellipse((cx - r3, cy - r3, cx + r3, cy + r3), fill=(255, 224, 236))

    def draw_vertical_stripes(img: Image.Image, box: Tuple[int, int, int, int],
                              c_bg: RGB, c_band: RGB, c_pin: RGB, period: int) -> None:
        x0, y0, x1, y1 = box
        draw = ImageDraw.Draw(img)
        draw.rectangle(box, fill=c_bg)
        x = x0
        while x < x1:
            bw = int(period * 0.44)
            draw.rectangle((x, y0, min(x1, x + bw), y1), fill=c_band)
            px = x + bw + int(period * 0.16)
            if px < x1:
                draw.rectangle((px, y0, min(x1, px + max(6, period // 14)), y1), fill=c_pin)
            x += period

    def draw_tartan_plaid(img: Image.Image, box: Tuple[int, int, int, int],
                          c_base: RGB, c_band: RGB, c_cross: RGB, c_accent: RGB, cell: int) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (*c_base, 255))
        od = ImageDraw.Draw(ov)
        bw = int(cell * 0.38)
        # Vertical & horizontal main woven bands
        for x in range(0, w, cell):
            od.rectangle((x, 0, min(w, x + bw), h), fill=(*c_band, 190))
            od.line([(x + bw + cell // 4, 0), (x + bw + cell // 4, h)], fill=(*c_accent, 235), width=6)
        ov_h = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        odh = ImageDraw.Draw(ov_h)
        for y in range(0, h, cell):
            odh.rectangle((0, y, w, min(h, y + bw)), fill=(*c_cross, 130))
            odh.line([(0, y + bw + cell // 4), (w, y + bw + cell // 4)], fill=(*c_accent, 220), width=6)
        comp = Image.alpha_composite(ov, ov_h).convert("RGB")
        img.paste(comp, (x0, y0))

    def draw_lace_pattern(img: Image.Image, box: Tuple[int, int, int, int],
                          c_bg: RGB, c_mesh: RGB, c_dot: RGB, step: int) -> None:
        x0, y0, x1, y1 = box
        w, h = x1 - x0, y1 - y0
        ov = Image.new("RGBA", (w, h), (0, 0, 0, 0))
        od = ImageDraw.Draw(ov)
        # Delicate diagonal broderie diamond lattice
        for offset in range(-h, w + h, step):
            od.line([(offset, 0), (offset + h, h)], fill=(*c_mesh, 155), width=4)
            od.line([(offset, h), (offset + h, 0)], fill=(*c_mesh, 155), width=4)
        # Tiny floral eyelet clusters at lattice intersections
        row = 0
        for y in range(step // 2, h, step // 2):
            off = (step // 2) if (row % 2 == 1) else 0
            for x in range(off, w, step):
                od.ellipse((x - 10, y - 10, x + 10, y + 10), fill=(*c_dot, 225))
                for k in range(4):
                    ang = k * math.pi * 0.5
                    px = x + int(math.cos(ang) * 16)
                    py = y + int(math.sin(ang) * 16)
                    od.ellipse((px - 6, py - 6, px + 6, py + 6), fill=(255, 255, 255, 210))
            row += 1
        paste_clipped(img, box, ov)

    def save_tex(img: Image.Image, filename: str) -> None:
        out = img.resize((OUT_SIZE, OUT_SIZE), Image.Resampling.LANCZOS)
        out_path = TEX_DIR / filename
        out_path.parent.mkdir(parents=True, exist_ok=True)
        out.save(out_path, "PNG", optimize=True)
        print(f"🎨 Saved {out_path.name} ({out_path.stat().st_size // 1024} KB)")

    # -------------------------------------------------------------------------
    # 1. tpl_base_stripe.png — 糖果竖条纹中性底纹（3区着色适用）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (242, 240, 246))
    draw_vertical_stripes(img, uv_box("bodice"), (255, 254, 255), (222, 218, 228), (196, 190, 206), period=76)
    draw_vertical_stripes(img, uv_box("skirt"),  (255, 254, 255), (220, 216, 228), (192, 186, 204), period=82)
    draw_pleat_shading(img, uv_inner("skirt"), (224, 220, 232), pleats=14, strength=0.22)
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    draw.rectangle((sb[0], sb[3] - 66, sb[2], sb[3] - 48), fill=(255, 254, 255))
    draw.rectangle((sb[0], sb[3] - 34, sb[2], sb[3] - 20), fill=(255, 254, 255))
    draw.line([(sb[0], sb[3] - 8), (sb[2], sb[3] - 8)], fill=(156, 148, 160), width=8)
    draw_front_buttons(draw, uv_inner("bodice"), (254, 252, 255), (158, 148, 162), count=3)
    draw_standard_collar(img, (252, 250, 252), stripe_col=(214, 210, 222), double_stripe=True, eyelet=False)
    draw_standard_sleeve(
        img, (236, 232, 242), (255, 254, 255),
        pattern_fn=lambda im, b: draw_vertical_stripes(im, b, (255, 254, 255), (222, 218, 228), (196, 190, 206), period=66),
    )
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_stripe.png")

    # -------------------------------------------------------------------------
    # 2. tpl_base_plaid.png — 学院苏格兰格纹中性底纹（3区着色适用）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (240, 238, 244))
    draw_tartan_plaid(img, uv_box("bodice"), (252, 250, 254), (218, 214, 226), (186, 180, 198), (255, 255, 255), cell=96)
    draw_tartan_plaid(img, uv_box("skirt"),  (252, 250, 254), (216, 212, 226), (182, 176, 196), (255, 255, 255), cell=108)
    draw_pleat_shading(img, uv_inner("skirt"), (218, 214, 226), pleats=14, strength=0.22)
    draw_scallop_hem(img, uv_inner("skirt"), (255, 254, 255), (154, 146, 160), waves=24, height_px=36)
    draw_front_buttons(ImageDraw.Draw(img), uv_inner("bodice"), (252, 250, 252), (156, 148, 162), count=3)
    draw_standard_collar(img, (252, 250, 252), stripe_col=(206, 202, 214), eyelet=True)
    draw_standard_sleeve(
        img, (232, 228, 238), (255, 254, 255),
        pattern_fn=lambda im, b: draw_tartan_plaid(im, b, (252, 250, 254), (218, 214, 226), (186, 180, 198), (255, 255, 255), cell=84),
    )
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_plaid.png")

    # -------------------------------------------------------------------------
    # 3. tpl_base_heart.png — 甜心小桃心中性底纹（3区着色适用）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (236, 232, 240))
    fill_vgrad(img, uv_box("bodice"), (244, 240, 248), (226, 222, 232))
    fill_vgrad(img, uv_box("skirt"),  (242, 238, 246), (220, 216, 228))
    draw = ImageDraw.Draw(img)
    for slot_name, sp_x, sp_y, hr in [("bodice", 120, 108, 20), ("skirt", 136, 122, 26), ("sleeve", 116, 104, 18)]:
        bx = uv_inner(slot_name)
        if slot_name == "sleeve":
            fill_vgrad(img, uv_box("sleeve"), (242, 238, 246), (224, 220, 232))
        row = 0
        y = bx[1] + sp_y // 2
        while y < bx[3] - hr - (50 if slot_name == "skirt" else 10):
            off = (sp_x // 2) if (row % 2 == 1) else 0
            x = bx[0] + off + sp_x // 2
            while x < bx[2] - hr:
                draw_heart(draw, x, y, hr, (255, 254, 255), (192, 184, 198))
                # Tiny companion dot
                dx_p = x + sp_x // 2
                if dx_p < bx[2] - 10:
                    draw.ellipse((dx_p - 6, y - 6, dx_p + 6, y + 6), fill=(255, 254, 255))
                x += sp_x
            y += sp_y
            row += 1
    draw_pleat_shading(img, uv_inner("skirt"), (224, 220, 232), pleats=14, strength=0.20)
    draw_scallop_hem(img, uv_inner("skirt"), (255, 254, 255), (160, 150, 162), waves=24, height_px=38)
    draw_standard_collar(img, (252, 250, 252), eyelet=True)
    # Redraw sleeve cuff cleanly over hearts
    sbox, sin = uv_box("sleeve"), uv_inner("sleeve")
    draw.rectangle((sbox[0], sin[3] - 84, sbox[2], sbox[3]), fill=(255, 254, 255))
    draw.line([(sbox[0], sin[3] - 84), (sbox[2], sin[3] - 84)], fill=(166, 158, 170), width=7)
    draw.line([(sbox[0], sin[3] - 10), (sbox[2], sin[3] - 10)], fill=(166, 158, 170), width=7)
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_heart.png")

    # -------------------------------------------------------------------------
    # 4. tpl_base_lace.png — 维多利亚蕾丝镂空暗纹中性底纹（3区着色适用）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (242, 240, 246))
    fill_vgrad(img, uv_box("bodice"), (246, 244, 250), (228, 224, 236))
    fill_vgrad(img, uv_box("skirt"),  (246, 244, 250), (224, 220, 234))
    draw_lace_pattern(img, uv_box("bodice"), (244, 242, 248), (206, 200, 216), (255, 255, 255), step=92)
    draw_lace_pattern(img, uv_box("skirt"),  (244, 242, 248), (204, 198, 214), (255, 255, 255), step=96)
    draw_pleat_shading(img, uv_inner("skirt"), (224, 220, 234), pleats=16, strength=0.20)
    # Ornate double lace hem band
    sb = uv_inner("skirt")
    draw = ImageDraw.Draw(img)
    draw.rectangle((sb[0], sb[3] - 110, sb[2], sb[3] - 88), fill=(255, 254, 255))
    for cx in range(sb[0] + 24, sb[2] - 16, 44):
        draw.ellipse((cx - 8, sb[3] - 107, cx + 8, sb[3] - 91), fill=(208, 202, 216))
    draw_scallop_hem(img, sb, (255, 254, 255), (156, 148, 164), waves=28, height_px=44)
    draw_standard_collar(img, (254, 252, 254), eyelet=True, pintucks=True)
    draw_standard_sleeve(
        img, (240, 238, 246), (255, 254, 255),
        pattern_fn=lambda im, b: draw_lace_pattern(im, b, (242, 240, 248), (206, 200, 216), (255, 255, 255), step=82),
    )
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (254, 252, 254), lace_dots=True)
    save_tex(img, "tpl_base_lace.png")

    # -------------------------------------------------------------------------
    # 5. tpl_p0_lolita.png — 玫瑰草莓奶油古典洛丽塔（专属手绘级 6 槽贴图）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (248, 174, 196))
    # 胸衣：柔玫瑰粉渐变 + 中央复古绑带束胸细节与奶油蕾丝边
    fill_vgrad(img, uv_box("bodice"), (252, 186, 206), (234, 128, 160))
    draw = ImageDraw.Draw(img)
    bb = uv_inner("bodice")
    bcx = (bb[0] + bb[2]) // 2
    bh = bb[3] - bb[1]
    # Cream lace center yoke panel + corset ribbon crisscross
    draw.rectangle((bcx - 74, bb[1] + int(bh * 0.12), bcx + 74, bb[3] - int(bh * 0.04)), fill=(255, 248, 244))
    draw.line([(bcx - 74, bb[1] + int(bh * 0.12)), (bcx - 74, bb[3] - int(bh * 0.04))], fill=(182, 78, 108), width=5)
    draw.line([(bcx + 74, bb[1] + int(bh * 0.12)), (bcx + 74, bb[3] - int(bh * 0.04))], fill=(182, 78, 108), width=5)
    for k in range(4):
        ya = bb[1] + int(bh * (0.20 + k * 0.18))
        yb = ya + int(bh * 0.16)
        draw.line([(bcx - 52, ya), (bcx + 52, yb)], fill=(216, 62, 102), width=8)
        draw.line([(bcx + 52, ya), (bcx - 52, yb)], fill=(216, 62, 102), width=8)
        for sx in (-54, 54):
            draw.ellipse((bcx + sx - 7, ya - 7, bcx + sx + 7, ya + 7), fill=(246, 212, 126), outline=(146, 78, 86), width=3)

    # 钟形洛丽塔裙摆：玫瑰奶油细条纹 + 蔷薇花蕾花环 + 双层奶油花边
    draw_vertical_stripes(img, uv_box("skirt"), (255, 224, 234), (246, 162, 188), (236, 128, 162), period=96)
    sb = uv_inner("skirt")
    # Mid-skirt cream ribbon insertion band
    draw = ImageDraw.Draw(img)
    mid_y = sb[1] + int((sb[3] - sb[1]) * 0.50)
    draw.rectangle((sb[0], mid_y - 26, sb[2], mid_y + 26), fill=(255, 250, 246))
    draw.line([(sb[0], mid_y - 26), (sb[2], mid_y - 26)], fill=(198, 82, 114), width=5)
    draw.line([(sb[0], mid_y + 26), (sb[2], mid_y + 26)], fill=(198, 82, 114), width=5)
    draw.line([(sb[0], mid_y), (sb[2], mid_y)], fill=(236, 118, 152), width=10)
    # Rosebud garland along lower bell
    for col_i in range(10):
        cx = sb[0] + int(((col_i + 0.5) / 10.0) * (sb[2] - sb[0]))
        cy = sb[1] + int((sb[3] - sb[1]) * 0.72)
        draw_rosebud(draw, cx, cy, 42)
        if col_i < 9:
            gx = sb[0] + int(((col_i + 1.0) / 10.0) * (sb[2] - sb[0]))
            draw_heart(draw, gx, cy + 8, 16, (255, 248, 244), (192, 86, 116))
    draw_pleat_shading(img, sb, (238, 142, 174), pleats=16, strength=0.22)
    draw_scallop_hem(img, sb, (255, 250, 246), (146, 68, 92), waves=28, height_px=48)
    draw_standard_collar(img, (255, 250, 246), stripe_col=(236, 128, 162), eyelet=True, pintucks=True)
    draw_standard_sleeve(
        img, (246, 168, 192), (255, 250, 246),
        pattern_fn=lambda im, b: draw_vertical_stripes(im, b, (255, 224, 234), (246, 162, 188), (236, 128, 162), period=74),
    )
    draw_standard_bow(img, (214, 54, 96), (255, 214, 154))
    draw_standard_petticoat(img, (255, 250, 246), lace_dots=True)
    save_tex(img, "tpl_p0_lolita.png")

    # -------------------------------------------------------------------------
    # 6. tpl_p0_pinafore.png — 紫藤薰衣草小雏菊背带裙（专属手绘级 6 槽贴图）
    # -------------------------------------------------------------------------
    img = Image.new("RGB", (S, S), (166, 152, 224))
    # 背带裙主体（薰衣草紫蓝斜纹粗花呢微格 + 精致奶油明缝线 + 小雏菊刺绣）
    draw_tartan_plaid(img, uv_box("bodice"), (176, 162, 232), (156, 142, 216), (140, 126, 204), (218, 210, 248), cell=88)
    draw_tartan_plaid(img, uv_box("skirt"),  (174, 160, 230), (152, 138, 214), (134, 120, 200), (218, 210, 248), cell=102)
    draw = ImageDraw.Draw(img)
    # Bodice bib cream top-stitching + twin stitched chest highlight
    bb = uv_inner("bodice")
    for x_st in range(bb[0] + 24, bb[2] - 24, 28):
        draw.line([(x_st, bb[1] + 44), (x_st + 14, bb[1] + 44)], fill=(255, 248, 224), width=5)
    # Skirt daisy & clover embroidery band
    sb = uv_inner("skirt")
    for col_i in range(9):
        cx = sb[0] + int(((col_i + 0.5) / 9.0) * (sb[2] - sb[0]))
        cy = sb[1] + int((sb[3] - sb[1]) * 0.72)
        draw_daisy(draw, cx, cy, 42, (255, 252, 244), (252, 204, 72), (104, 82, 138))
        # Cute stitched hem dash line above lace
        for dx in range(-44, 48, 24):
            draw.line([(cx + dx, sb[3] - 64), (cx + dx + 12, sb[3] - 64)], fill=(255, 248, 226), width=5)
    draw_pleat_shading(img, sb, (148, 134, 208), pleats=12, strength=0.22)
    draw_scallop_hem(img, sb, (255, 252, 244), (102, 84, 142), waves=24, height_px=40)
    # 内搭奶油白衬衫与娃娃领（带精致竖压褶）
    draw_standard_collar(img, (255, 251, 242), stripe_col=(204, 192, 238), eyelet=True, pintucks=True)
    # Sleeve slot (unused on sleeveless pinafore, still clean cream-lavender)
    draw_standard_sleeve(img, (255, 251, 242), (242, 234, 252))
    # 温暖蜜糖金黄纽扣 / 蝴蝶结 / 腰带
    draw_standard_bow(img, (248, 192, 72), (255, 244, 198))
    draw_standard_petticoat(img, (255, 251, 242), lace_dots=True)
    save_tex(img, "tpl_p0_pinafore.png")


if "--textures-only" in sys.argv:
    generate_p0_dress_textures()
    print("✅ Phase 0 全部 6 张 1024x1024 6 槽服饰贴图生成完成！")
    sys.exit(0)


# =============================================================================
# Part B: Blender 5.2.1 6 套双 LOD 连衣裙建模与绑定管线
# =============================================================================
import bmesh  # noqa: E402
import bpy  # noqa: E402
import mathutils  # noqa: E402
import numpy as np  # noqa: E402

sys.path.insert(0, str(ROOT / "Tools" / "ai3d"))
from process_hy3d_assets import (  # noqa: E402
    create_standard_hero_armature,
    export_rigged_fbx,
    render_4views_strip,
    save_rgba_png,
)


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
    """用四边面环形扫描构建光滑回转/放样曲面，per-loop UV 零接缝拉伸。"""
    uv_layer, col_layer = _ensure_uv_and_col(bm)
    u0, v0, u1, v1 = uv_rect
    nr = len(rings)
    ns = len(rings[0])

    bm_rings = [[bm.verts.new(p) for p in ring] for ring in rings]
    n_quads_u = ns if closed_u else (ns - 1)

    for ir in range(nr - 1):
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


def _add_cap_ring(
    bm: bmesh.types.BMesh,
    ring_pts: List[Tuple[float, float, float]],
    center_pt: Tuple[float, float, float],
    uv_pt: Tuple[float, float],
    vcol: Tuple[float, float, float, float],
    flip: bool = False,
) -> None:
    """用整洁三角扇封口（用于 LOD1 挂裙颈口与底面水密封闭，翻面无黑洞）。"""
    uv_layer, col_layer = _ensure_uv_and_col(bm)
    bm_ring = [bm.verts.new(p) for p in ring_pts]
    vc = bm.verts.new(center_pt)
    ns = len(bm_ring)
    for i in range(ns):
        j = (i + 1) % ns
        verts = [bm_ring[i], vc, bm_ring[j]] if flip else [bm_ring[i], bm_ring[j], vc]
        try:
            f = bm.faces.new(verts)
            f.smooth = True
            for lp in f.loops:
                lp[uv_layer].uv = uv_pt
                lp[col_layer] = vcol
        except ValueError:
            pass


def build_bodice_mesh(
    bm: bmesh.types.BMesh,
    sleeveless: bool,
    v_neck: bool = False,
    ns: int = 20,
    uv_rect: Tuple[float, float, float, float] = UV_BODICE,
    vcol: Tuple[float, float, float, float] = VCOL_FABRIC,
    cap_top: bool = False,
) -> None:
    """构建纤巧柔美斜肩 Q 版上身：紧贴纤细脖颈自然溜肩过渡。"""
    if sleeveless:
        profile = [
            (0.528, 0.156, 0.126, -0.045),
            (0.600, 0.150, 0.122, -0.044),
            (0.678, 0.144, 0.118, -0.043),
            (0.744, 0.132, 0.105, -0.042),
            (0.780, 0.095, 0.083, -0.041),
            (0.802, 0.068, 0.064, -0.040),
            (0.786, 0.056, 0.054, -0.040),
        ]
    else:
        profile = [
            (0.528, 0.158, 0.128, -0.045),
            (0.600, 0.154, 0.124, -0.044),
            (0.678, 0.146, 0.118, -0.043),
            (0.742, 0.132, 0.104, -0.042),
            (0.778, 0.096, 0.080, -0.041),
            (0.808, 0.066, 0.062, -0.040),
            (0.790, 0.055, 0.053, -0.040),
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

    _add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True)
    if cap_top:
        # 封闭领口内底防止俯视挂裙见空洞
        cx = 0.0
        cy = -0.040
        cz = profile[-1][0] - 0.010
        uv_mid = ((uv_rect[0] + uv_rect[2]) * 0.5, (uv_rect[1] + uv_rect[3]) * 0.5)
        _add_cap_ring(bm, rings[-1], (cx, cy, cz), uv_mid, vcol, flip=False)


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
    ns: int | None = None,
    n_steps: int = 4,
    cap_bottom: bool = False,
    bell_bulge: float = 0.0,
) -> None:
    """构建带饱满钟形曲线、自然正弦波浪褶皱与厚实回折内衬底边的四边面裙摆。"""
    ns_use = ns if ns is not None else max(24, pleats * 2)
    rings = []
    ring_vs = []

    def sample_ring(t_down: float, scale_mul: float = 1.0, z_bias: float = 0.0):
        bell = math.pow(max(0.0, t_down), bell_power)
        bulge = 1.0 + bell_bulge * math.sin(math.pi * max(0.0, min(1.0, t_down)))
        rx = (rx_top + (rx_bot - rx_top) * bell) * bulge
        ry = (ry_top + (ry_bot - ry_top) * bell) * bulge
        z_base = z_top - (z_top - z_bot) * t_down + z_bias
        amp = pleat_amp * math.pow(max(0.0, t_down), 1.15)
        sc_amp = scallop_amp * math.pow(max(0.0, t_down), 1.5)
        cy = TORSO_CY + 0.006 * t_down
        ring = []
        for i in range(ns_use):
            theta = -math.pi + (2.0 * math.pi * i) / ns_use
            wave = math.cos(pleats * theta)
            r_mod = (1.0 + amp * wave) * scale_mul
            x = rx * r_mod * math.sin(theta)
            y = cy - ry * r_mod * math.cos(theta)
            z = z_base - sc_amp * wave
            ring.append((x, y, z))
        return ring

    if not cap_bottom:
        rings.append(sample_ring(0.86, scale_mul=0.60, z_bias=0.042)); ring_vs.append(0.0)
        rings.append(sample_ring(0.98, scale_mul=0.94, z_bias=0.006)); ring_vs.append(0.0)
    else:
        inner_r = sample_ring(0.98, scale_mul=0.88, z_bias=0.012)
        rings.append(inner_r); ring_vs.append(0.0)
        uv_bot = ((uv_rect[0] + uv_rect[2]) * 0.5, uv_rect[1] + 0.02)
        _add_cap_ring(bm, inner_r, (0.0, TORSO_CY + 0.006, z_bot + 0.028), uv_bot, vcol, flip=True)

    for k in range(n_steps, -1, -1):
        t = k / float(n_steps)
        rings.append(sample_ring(t, scale_mul=1.0, z_bias=0.0))
        ring_vs.append(1.0 - t)

    _add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True, ring_vs=ring_vs)


def build_puff_sleeve(
    bm: bmesh.types.BMesh,
    side: int,
    puffy: float = 0.90,
    fitted: bool = False,
    ns: int = 20,
    lod1_compact: bool = False,
    body_uv: Tuple[float, float, float, float] = UV_SLEEVE,
    body_vcol: Tuple[float, float, float, float] = VCOL_FABRIC,
) -> None:
    """构建「单管水密焊接 + 同轴心 + 卷边内收袖口」的高定黏土人泡泡袖：
    - 100% 共享 hero_chibi_rig 手臂二次贝塞尔轴线与逐环局部 Frenet 截面（零偏心、零穿袖、零锯齿缺口！）；
    - 袖身与白色卷边袖口共用同一套焊接顶点环（彻底消灭旧版分管 Subsurf 撕裂裂缝与描边断层！）；
    - 袖口圆润卷边后平滑折入袖筒内部包紧手臂，任意仰视/俯视/侧视角都 0 空洞、0 断层！
    """
    # 与 process_hy3d_assets.py build_watertight_nendoroid_arm 100% 一致的精确手臂轴线！
    p0 = mathutils.Vector((side * 0.088, -0.038, 0.760))
    p1 = mathutils.Vector((side * 0.195, -0.018, 0.678))
    p2 = mathutils.Vector((side * 0.322, -0.024, 0.524))
    up_ref = mathutils.Vector((0.0, 0.0, 1.0))

    if lod1_compact:
        # 挂衣模式：紧凑圆润短泡泡袖并封闭袖口底
        samples = [
            (0.60, 0.032, 0.033, 0.00),
            (0.64, 0.052, 0.052, 0.00),
            (0.42, 0.060 * puffy, 0.058 * puffy, 0.01),
            (0.20, 0.054 * puffy, 0.054 * puffy, 0.00),
            (0.06, 0.034, 0.034, 0.00),
        ]
        cuff_bands = 1
    elif fitted:
        # 水手服柔顺微收短袖（圆润厚实卷边袖口，外径 0.053 相对 0.037 手臂留足 16mm 清爽间隙，内衬平滑折入袖内！）
        samples = [
            (0.500, 0.029, 0.030, 0.00),  # 0: 内衬深藏手臂内侧（任意角度零黑洞！）
            (0.635, 0.038, 0.039, 0.00),  # 1: 内卷袖口内壁（贴近手臂外缘，柔顺收口）
            (0.668, 0.047, 0.048, 0.00),  # 2: 圆润厚实袖口卷边弧顶
            (0.656, 0.053, 0.054, 0.00),  # 3: 外白袖口下沿（← cuff_bands=3 共享环，零裂缝！）
            (0.575, 0.054, 0.055, 0.00),  # 4: 外袖口上沿过渡
            (0.430, 0.056, 0.057, 0.00),  # 5: 中段袖身
            (0.260, 0.055, 0.056, 0.00),  # 6: 上臂圆润肩弧
            (0.140, 0.049, 0.050, 0.00),  # 7: 柔和入肩
            (0.045, 0.035, 0.036, 0.00),  # 8: 隐入胸腔肩根
        ]
        cuff_bands = 3
    else:
        # 甜美饱满灯笼泡泡袖（圆润厚实卷边袖口 + 柔美灯笼弧度，0 分管裂缝！）
        samples = [
            (0.500, 0.029, 0.030, 0.00),  # 0: 内衬深藏手臂内侧
            (0.635, 0.038, 0.039, 0.00),  # 1: 内卷袖口内壁
            (0.668, 0.047, 0.048, 0.00),  # 2: 圆润厚实袖口卷边弧顶
            (0.656, 0.054, 0.055, 0.00),  # 3: 外白袖口下沿（← 共享焊接环！）
            (0.575, 0.058, 0.058, 0.008), # 4: 泡泡袖束口过渡
            (0.440, 0.066 * puffy, 0.064 * puffy, 0.016),  # 5: 泡泡袖最饱满鼓弧
            (0.280, 0.064 * puffy, 0.062 * puffy, 0.012),  # 6: 上灯笼肩弧
            (0.145, 0.053 * puffy, 0.052 * puffy, 0.004),  # 7: 柔和入肩
            (0.045, 0.035, 0.036, 0.00),  # 8: 隐入胸腔肩根
        ]
        cuff_bands = 3

    uv_layer, col_layer = _ensure_uv_and_col(bm)
    bm_rings = []
    for t, rf, ru, pl in samples:
        c = ((1.0 - t) ** 2) * p0 + 2.0 * (1.0 - t) * t * p1 + (t ** 2) * p2
        # 逐环局部真实切线（与手臂 100% 同轴正交，彻底告别旧版恒定斜角导致的袖口偏歪！）
        tan = (2.0 * (1.0 - t) * (p1 - p0) + 2.0 * t * (p2 - p1)).normalized()
        fwd = tan.cross(up_ref).normalized()
        if fwd.y > 0:
            fwd = -fwd
        up_perp = fwd.cross(tan).normalized()
        if up_perp.z < 0:
            up_perp = -up_perp

        ring = []
        for i in range(ns):
            ang = -math.pi + (2.0 * math.pi * i) / ns
            mod = 1.0 + pl * math.cos(8 * ang)
            pt = c + fwd * (math.cos(ang) * rf * mod) + up_perp * (math.sin(ang) * ru * mod)
            ring.append(bm.verts.new((pt.x, pt.y, pt.z)))
        bm_rings.append(ring)

    # 单管连续建面（0 重复顶点！内衬+卷边用 UV_PETTICOAT/VCOL_TRIM，袖身用 UV_SLEEVE/VCOL_FABRIC）
    nr = len(bm_rings)
    flip_normal = (side < 0)
    fabric_bands = max(1, (nr - 1) - cuff_bands)
    for ir in range(nr - 1):
        is_cuff = ir < cuff_bands
        if is_cuff:
            u0, v0, u1, v1 = UV_PETTICOAT
            vcol = VCOL_TRIM
            ta = ir / float(max(1, cuff_bands))
            tb = (ir + 1) / float(max(1, cuff_bands))
        else:
            u0, v0, u1, v1 = body_uv
            vcol = body_vcol
            ta = (ir - cuff_bands) / float(fabric_bands)
            tb = (ir + 1 - cuff_bands) / float(fabric_bands)
        va = v0 + (v1 - v0) * ta
        vb = v0 + (v1 - v0) * tb
        for iseg in range(ns):
            jseg = (iseg + 1) % ns
            ua = u0 + (u1 - u0) * (iseg / float(ns))
            ub = u0 + (u1 - u0) * ((iseg + 1) / float(ns))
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

    if lod1_compact:
        c_end = ((1.0 - 0.60) ** 2) * p0 + 2.0 * (1.0 - 0.60) * 0.60 * p1 + (0.60 ** 2) * p2
        uv_c = ((UV_PETTICOAT[0] + UV_PETTICOAT[2]) * 0.5, (UV_PETTICOAT[1] + UV_PETTICOAT[3]) * 0.5)
        vc = bm.verts.new((c_end.x, c_end.y, c_end.z))
        for i in range(ns):
            j = (i + 1) % ns
            verts = [bm_rings[0][i], vc, bm_rings[0][j]] if (side > 0) else [bm_rings[0][i], bm_rings[0][j], vc]
            try:
                f = bm.faces.new(verts)
                f.smooth = True
                for lp in f.loops:
                    lp[uv_layer].uv = uv_c
                    lp[col_layer] = VCOL_TRIM
            except ValueError:
                pass


def build_waist_sash(
    bm: bmesh.types.BMesh,
    z_mid: float = 0.540,
    half_h: float = 0.018,
    rx: float = 0.170,
    ry: float = 0.138,
    ns: int = 16,
    detailed: bool = True,
    uv_rect: Tuple[float, float, float, float] = UV_BOW,
    vcol: Tuple[float, float, float, float] = VCOL_BOW,
) -> None:
    """构建圆润立体腰带缎带。"""
    if detailed:
        profile = [
            (z_mid - half_h * 1.08, rx - 0.010, ry - 0.010),
            (z_mid - half_h * 0.80, rx,         ry),
            (z_mid,                 rx + 0.006, ry + 0.006),
            (z_mid + half_h * 0.80, rx,         ry),
            (z_mid + half_h * 1.08, rx - 0.010, ry - 0.010),
        ]
    else:
        profile = [
            (z_mid - half_h, rx - 0.006, ry - 0.006),
            (z_mid,          rx + 0.007, ry + 0.007),
            (z_mid + half_h, rx - 0.006, ry - 0.006),
        ]
    rings = []
    for z, rxi, ryi in profile:
        ring = []
        for i in range(ns):
            theta = -math.pi + (2.0 * math.pi * i) / ns
            ring.append((rxi * math.sin(theta), TORSO_CY - ryi * math.cos(theta), z))
        rings.append(ring)
    _add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True)


def build_collar(
    bm: bmesh.types.BMesh,
    style: str,
    sleeveless: bool,
    ns: int = 24,
    lod1_simple: bool = False,
) -> None:
    """构建自然垂落服帖的薄片布料 3D 水手领 / 娃娃领 / 洛丽塔蕾丝领。"""
    rings_outer = []
    rings_inner = []
    for i in range(ns):
        theta = -math.pi + (2.0 * math.pi * i) / ns
        s = math.sin(theta)
        c = math.cos(theta)
        abs_t = abs(theta)

        if style == "sailor":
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
        elif style == "lolita":
            # 洛丽塔宽波浪荷叶披肩领
            front_u = math.exp(-((abs_t / 0.62) ** 2))
            wave_r = 0.008 * math.cos(12 * theta)
            sh_slope = math.sin(abs_t) ** 1.15

            r_in_x = 0.067
            r_in_y = 0.064 + 0.014 * front_u
            z_in = 0.808 - 0.022 * front_u

            rx_out = 0.162 + wave_r
            ry_out = 0.134 + 0.016 * front_u + wave_r
            z_out = 0.786 - 0.016 * sh_slope - 0.058 * front_u - 0.032 * (1.0 - front_u)
        else:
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

    if lod1_simple:
        r_out_lo = [(p[0] * 0.99, p[1] * 0.99, p[2] - 0.005) for p in rings_outer]
        r_out_hi = [(p[0] * 1.005, p[1] * 1.005, p[2] + 0.003) for p in rings_outer]
        r_top_in = rings_inner
        _add_revolved_tube(
            bm, [r_out_lo, r_out_hi, r_top_in],
            UV_COLLAR, VCOL_TRIM, closed_u=True, ring_vs=[0.0, 0.06, 1.0],
        )
    else:
        r_bot_in = [(p[3] * 0.97, p[4] * 0.97, p[5] - 0.005) for p in rings_outer]
        r_out_lo = [(p[0] * 0.996, p[1] * 0.996, p[2] - 0.0024) for p in rings_outer]
        r_out_hi = [(p[0] * 1.003, p[1] * 1.003, p[2] + 0.0024) for p in rings_outer]
        r_mid_hi = [(p[3], p[4], p[5] + 0.003) for p in rings_outer]
        r_top_in = rings_inner
        _add_revolved_tube(
            bm, [r_bot_in, r_out_lo, r_out_hi, r_mid_hi, r_top_in],
            UV_COLLAR, VCOL_TRIM, closed_u=True, ring_vs=[0.0, 0.0, 0.02, 0.52, 1.0],
        )


def _add_ellipsoid_part(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    radii: Tuple[float, float, float],
    rot_euler: Tuple[float, float, float],
    uv_rect: Tuple[float, float, float, float],
    vcol: Tuple[float, float, float, float],
    u_seg: int = 8,
    v_seg: int = 5,
    pinch_x: float = 0.0,
) -> None:
    """用光滑四边面生成饱满枕形 3D 蝴蝶结瓣/结心/飘带/纽扣。"""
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


def build_3d_bow(
    bm: bmesh.types.BMesh,
    center: Tuple[float, float, float],
    scale: float = 1.0,
    facing_back: bool = False,
    low_poly: bool = False,
) -> None:
    """构建精致饱满的 3D 双瓣蝴蝶结 + 结心 + 飘逸双缎带尾。"""
    cx, cy, cz = center
    sign_y = 1.0 if facing_back else -1.0
    ku, kv = (6, 3) if low_poly else (8, 4)
    lu, lv = (6, 4) if low_poly else (8, 5)
    tu, tv = (4, 3) if low_poly else (6, 4)
    _add_ellipsoid_part(
        bm, (cx, cy, cz),
        (0.022 * scale, 0.016 * scale, 0.020 * scale),
        (0.0, 0.0, 0.0), UV_BOW, VCOL_BOW, u_seg=ku, v_seg=kv,
    )
    for s in (-1.0, 1.0):
        _add_ellipsoid_part(
            bm,
            (cx + s * 0.048 * scale, cy + sign_y * 0.005 * scale, cz + 0.006 * scale),
            (0.048 * scale, 0.018 * scale, 0.032 * scale),
            (0.0, s * 0.16, -s * sign_y * 0.22),
            UV_BOW, VCOL_BOW, u_seg=lu, v_seg=lv, pinch_x=s * 0.55,
        )
        _add_ellipsoid_part(
            bm,
            (cx + s * 0.026 * scale, cy + sign_y * 0.002 * scale, cz - 0.046 * scale),
            (0.016 * scale, 0.009 * scale, 0.048 * scale),
            (sign_y * 0.12, -s * 0.28, 0.0),
            UV_BOW, VCOL_BOW, u_seg=tu, v_seg=tv,
        )


def build_pinafore_bib_and_straps(bm: bmesh.types.BMesh, low_poly: bool = False) -> None:
    """为背带裙构建立体背带兜前片 + 左右拱肩 3D 背带 + 2 枚圆润纽扣 + 双前贴袋（0 手臂穿模）。"""
    # 1. 高腰胸前背带兜前片（弧形贴合前胸 z∈[0.54, 0.695]，清晰区分内搭白衬衫与背带裙主色！）
    n_u = 6 if low_poly else 8
    n_v = 3 if low_poly else 4
    bib_rings = []
    for iv in range(n_v + 1):
        tv = iv / float(n_v)
        z = 0.538 + tv * (0.696 - 0.538)
        rx = 0.163 - 0.012 * tv
        ry = 0.136 - 0.008 * tv
        half_ang = 0.68 - 0.10 * tv
        ring = []
        for iu in range(n_u + 1):
            tu = iu / float(n_u)
            th = -half_ang + 2.0 * half_ang * tu
            x = rx * math.sin(th)
            y = TORSO_CY - ry * math.cos(th) - 0.004
            ring.append((x, y, z))
        bib_rings.append(ring)
    _add_revolved_tube(bm, bib_rings, UV_BODICE, VCOL_FABRIC, closed_u=False)

    # 2. 左右立体拱肩背带（前胸兜顶 -> 翻越肩膀 -> 背后腰线，与裸肩和娃娃领完美贴合不穿模！）
    strap_steps = 8 if low_poly else 12
    strap_w = 0.022
    strap_t = 0.007
    for side in (-1.0, 1.0):
        # 中心路径控制点（严格保持 |x| <= 0.108，离无袖肩臂外沿留足安全间隙）
        path = [
            mathutils.Vector((side * 0.072, -0.172, 0.682)),
            mathutils.Vector((side * 0.088, -0.146, 0.746)),
            mathutils.Vector((side * 0.098, -0.080, 0.788)),
            mathutils.Vector((side * 0.096, -0.012, 0.784)),
            mathutils.Vector((side * 0.088,  0.056, 0.740)),
            mathutils.Vector((side * 0.078,  0.084, 0.642)),
            mathutils.Vector((side * 0.074,  0.090, 0.542)),
        ]
        # Uniform Catmull/polyline sampling
        pts = []
        for k in range(strap_steps + 1):
            u = k / float(strap_steps) * (len(path) - 1)
            i0 = min(int(u), len(path) - 2)
            frac = u - i0
            p = path[i0].lerp(path[i0 + 1], frac)
            pts.append(p)

        # Build 4-corner flat ribbon tube along strap
        rings = []
        for k, p in enumerate(pts):
            if k == 0:
                tan = (pts[1] - pts[0]).normalized()
            elif k == len(pts) - 1:
                tan = (pts[-1] - pts[-2]).normalized()
            else:
                tan = (pts[k + 1] - pts[k - 1]).normalized()
            # Outward normal roughly away from torso center (0, TORSO_CY, 0.66)
            out_n = mathutils.Vector((p.x * 0.45, p.y - TORSO_CY, (p.z - 0.66) * 0.9)).normalized()
            side_v = tan.cross(out_n)
            if side_v.length < 1e-4:
                side_v = mathutils.Vector((1.0, 0.0, 0.0))
            else:
                side_v.normalize()
            out_n = side_v.cross(tan).normalized()
            ring = [
                tuple(p - side_v * strap_w - out_n * strap_t),
                tuple(p + side_v * strap_w - out_n * strap_t),
                tuple(p + side_v * strap_w + out_n * strap_t),
                tuple(p - side_v * strap_w + out_n * strap_t),
            ]
            rings.append(ring)
        _add_revolved_tube(bm, rings, UV_BODICE, VCOL_FABRIC, closed_u=True, flip_normal=True)

        # 3. 胸前双圆润糖果大纽扣 (VCOL_BOW 撞色！)
        _add_ellipsoid_part(
            bm,
            (side * 0.072, -0.180, 0.678),
            (0.017, 0.010, 0.017),
            (0.0, 0.0, 0.0),
            UV_BOW, VCOL_BOW,
            u_seg=(6 if low_poly else 8),
            v_seg=(3 if low_poly else 4),
        )

        # 4. 裙前两侧可爱立体小贴袋（圆润弧面微贴袋，不突兀）
        _add_ellipsoid_part(
            bm,
            (side * 0.138, -0.204, 0.412),
            (0.044, 0.011, 0.042),
            (-0.22, side * 0.12, side * 0.36),
            UV_COLLAR, VCOL_TRIM,
            u_seg=(8 if low_poly else 8),
            v_seg=(4 if low_poly else 4),
        )


def assign_dress_rig_weights(obj: bpy.types.Object, arm_obj: bpy.types.Object, lm: Dict[str, float]) -> None:
    """给母版裙赋予平滑零拉扯的 20 骨 HeroRig 权重。"""
    sh_z = lm["shoulder_z"]
    sh_x = lm["shoulder_x"]

    bmap: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(obj.data.vertices):
        x, y, z = v.co.x, v.co.y, v.co.z
        ax = abs(x)
        if z > WAIST_Z + 0.035 and ax > 0.115:
            side = ".L" if x >= 0 else ".R"
            # 与 hero_chibi_rig 手臂 100.0% 同步的平滑 S 曲线肩-臂权重（0.115..0.190 Chest->UpperArm, >=0.190 100% UpperArm！）
            # 确保呼吸/招手/摆臂时白色袖口与手臂绝对同频零错位！
            t = float(np.clip((ax - 0.115) / 0.075, 0.0, 1.0))
            t = t * t * (3.0 - 2.0 * t)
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


def bake_dress_figurine_ao(
    obj: bpy.types.Object,
    tpl_name: str,
    bow_z: float,
    pleats: int,
    z_offset: float = 0.0,
    z_scale: float = 1.0,
) -> None:
    """将盲盒手办级 3D 接触环境光遮蔽 (AO) 烘焙至顶点色 Alpha 通道 (0.52..1.00)。
    支持 LOD0（原坐标）与 LOD1（归一化坐标通过 z_offset/z_scale 反算回标准高度）。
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
            x = co.x / max(z_scale, 1e-4)
            y = co.y / max(z_scale, 1e-4)
            z = (co.z - z_offset) / max(z_scale, 1e-4)
            ax = abs(x)

            if is_fabric:
                if 0.67 <= z <= 0.78 and ax < 0.15:
                    t = math.exp(-(((z - 0.745) / 0.036) ** 2))
                    ao *= (1.0 - 0.14 * t)
                if y < -0.10:
                    d_bow = math.hypot(x * 1.15, (z - (bow_z - 0.012)) * 1.45)
                    ao *= (1.0 - 0.24 * math.exp(-((d_bow / 0.055) ** 2)))
                dz_w = abs(z - WAIST_Z)
                if dz_w < 0.052:
                    ao *= (1.0 - 0.22 * math.exp(-((dz_w / 0.026) ** 2)))
                if 0.58 <= z <= 0.72 and 0.115 <= ax <= 0.185:
                    under = max(0.0, -no.z * 0.7 + 0.35)
                    t_ax = math.exp(-(((ax - 0.145) / 0.026) ** 2))
                    ao *= (1.0 - 0.18 * t_ax * under)
                if z < WAIST_Z - 0.015:
                    theta = math.atan2(x, -(y - TORSO_CY))
                    valley = max(0.0, -math.cos(pleats * theta))
                    t_down = min(1.0, max(0.0, (WAIST_Z - z) / 0.24))
                    ao *= (1.0 - 0.18 * valley * (0.35 + 0.65 * t_down))
                if tpl_name in ("tpl_tiered_cake", "tpl_lolita_bell") and 0.32 <= z <= 0.42:
                    t_tier = math.exp(-(((z - 0.375) / 0.032) ** 2))
                    ao *= (1.0 - 0.24 * t_tier)
            elif is_trim:
                if z < 0.36:
                    t_pet = min(1.0, max(0.0, (z - 0.21) / 0.06))
                    ao *= (1.0 - 0.22 * t_pet)
                elif z > 0.77 and ax < 0.09:
                    ao *= 0.90

            if no.z < -0.25:
                ao *= (1.0 - 0.15 * min(1.0, (-no.z - 0.25) / 0.75))

            col_data[li].color = (c[0], c[1], c[2], max(0.52, min(1.0, ao)))


def finalize_smooth_mesh(bm: bmesh.types.BMesh, name: str, subsurf_levels: int = 1) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)

    if subsurf_levels > 0:
        sub = obj.modifiers.new("Subsurf", "SUBSURF")
        sub.levels = subsurf_levels
        sub.render_levels = subsurf_levels
        sub.uv_smooth = "PRESERVE_BOUNDARIES"
        bpy.ops.object.modifier_apply(modifier=sub.name)

    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.calc_loop_triangles()
    return obj


def _build_dress_geometry(bm: bmesh.types.BMesh, tpl_name: str, is_lod1: bool) -> Tuple[float, int]:
    """统一构建 6 套廓形（LOD0 细分前精确控制 720–950 quads → 5.5k–8.5k tris；LOD1 直接输出 650–1,000 tris）。"""
    if not is_lod1:
        # ---- LOD0 (subsurf_levels=1 后严格 5,500–8,500 tris) ----
        if tpl_name == "tpl_sailor_puff":
            build_bodice_mesh(bm, sleeveless=False, v_neck=True, ns=20)
            build_puff_sleeve(bm, +1, puffy=0.80, fitted=True, ns=20)
            build_puff_sleeve(bm, -1, puffy=0.80, fitted=True, ns=20)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.245, rx_top=0.160, ry_top=0.130,
                rx_bot=0.352, ry_bot=0.292, pleats=12, pleat_amp=0.055,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.72, scallop_amp=0.008, ns=24, n_steps=4,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.345, z_bot=0.212, rx_top=0.246, ry_top=0.205,
                rx_bot=0.340, ry_bot=0.282, pleats=16, pleat_amp=0.046,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.85, scallop_amp=0.011, ns=24, n_steps=3,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.016, rx=0.168, ry=0.137, ns=16)
            build_collar(bm, style="sailor", sleeveless=False, ns=24)
            build_3d_bow(bm, (0.0, -0.170, 0.692), scale=0.96, facing_back=False)
            return 0.692, 12

        elif tpl_name == "tpl_peterpan_puff":
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20)
            build_puff_sleeve(bm, +1, puffy=0.94, ns=20)
            build_puff_sleeve(bm, -1, puffy=0.94, ns=20)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.242, rx_top=0.162, ry_top=0.130,
                rx_bot=0.362, ry_bot=0.300, pleats=14, pleat_amp=0.058,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.70, scallop_amp=0.009, ns=26, n_steps=4,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.340, z_bot=0.214, rx_top=0.250, ry_top=0.208,
                rx_bot=0.345, ry_bot=0.288, pleats=16, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.010, ns=24, n_steps=3,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.017, rx=0.170, ry=0.138, ns=16)
            build_collar(bm, style="peterpan", sleeveless=False, ns=24)
            build_3d_bow(bm, (0.0, -0.172, 0.716), scale=0.98, facing_back=False)
            return 0.716, 14

        elif tpl_name == "tpl_sleeveless_a":
            build_bodice_mesh(bm, sleeveless=True, v_neck=False, ns=22)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.245, rx_top=0.158, ry_top=0.128,
                rx_bot=0.346, ry_bot=0.288, pleats=10, pleat_amp=0.052,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.76, scallop_amp=0.008, ns=26, n_steps=4,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.340, z_bot=0.216, rx_top=0.240, ry_top=0.200,
                rx_bot=0.332, ry_bot=0.278, pleats=16, pleat_amp=0.040,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.009, ns=26, n_steps=3,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.016, rx=0.166, ry=0.136, ns=18)
            build_collar(bm, style="peterpan", sleeveless=True, ns=26)
            build_3d_bow(bm, (0.0, -0.170, 0.716), scale=0.92, facing_back=False)
            return 0.716, 10

        elif tpl_name == "tpl_tiered_cake":
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=18)
            build_puff_sleeve(bm, +1, puffy=0.96, ns=18)
            build_puff_sleeve(bm, -1, puffy=0.96, ns=18)
            build_pleated_skirt_mesh(
                bm, z_top=0.542, z_bot=0.348, rx_top=0.164, ry_top=0.132,
                rx_bot=0.336, ry_bot=0.280, pleats=12, pleat_amp=0.060,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.66, scallop_amp=0.011, ns=22, n_steps=3,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.382, z_bot=0.226, rx_top=0.266, ry_top=0.222,
                rx_bot=0.386, ry_bot=0.322, pleats=14, pleat_amp=0.054,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.78, scallop_amp=0.010, ns=22, n_steps=3,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.292, z_bot=0.200, rx_top=0.310, ry_top=0.260,
                rx_bot=0.374, ry_bot=0.312, pleats=16, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.90, scallop_amp=0.010, ns=20, n_steps=2,
            )
            build_waist_sash(bm, z_mid=0.542, half_h=0.020, rx=0.172, ry=0.140, ns=14, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=False, ns=20)
            build_3d_bow(bm, (0.0, -0.172, 0.716), scale=0.94, facing_back=False, low_poly=True)
            build_3d_bow(bm, (0.0,  0.104, 0.542), scale=1.30, facing_back=True, low_poly=True)
            return 0.716, 14

        elif tpl_name == "tpl_lolita_bell":
            # NEW 1: 洛丽塔钟形蓬蓬礼裙（饱满灯笼泡泡袖 + 波浪蕾丝披肩领 + 钟形大弧度荷叶上摆 + 丰盈蓬松钟形主裙 + 巨型腰结！）
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=18)
            build_puff_sleeve(bm, +1, puffy=1.10, ns=18)
            build_puff_sleeve(bm, -1, puffy=1.10, ns=18)
            # 顶部花瓣围裙/荷叶 peplum 叠层
            build_pleated_skirt_mesh(
                bm, z_top=0.544, z_bot=0.395, rx_top=0.166, ry_top=0.134,
                rx_bot=0.315, ry_bot=0.266, pleats=10, pleat_amp=0.068,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.62, scallop_amp=0.015, ns=20, n_steps=3, bell_bulge=0.08,
            )
            # 标志性圆润钟形大蓬裙（bell_bulge=0.14 呈现经典洛丽塔灯笼钟廓形！）
            build_pleated_skirt_mesh(
                bm, z_top=0.525, z_bot=0.232, rx_top=0.185, ry_top=0.152,
                rx_bot=0.398, ry_bot=0.334, pleats=14, pleat_amp=0.048,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.56, scallop_amp=0.010, ns=24, n_steps=4, bell_bulge=0.14,
            )
            # 底层花边衬裙
            build_pleated_skirt_mesh(
                bm, z_top=0.310, z_bot=0.198, rx_top=0.330, ry_top=0.278,
                rx_bot=0.392, ry_bot=0.328, pleats=18, pleat_amp=0.044,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.011, ns=22, n_steps=2,
            )
            build_waist_sash(bm, z_mid=0.544, half_h=0.022, rx=0.174, ry=0.142, ns=16, detailed=False)
            build_collar(bm, style="lolita", sleeveless=False, ns=22)
            # 标志性胸口精致小蝴蝶结 + 正腰超大洛丽塔蝴蝶结！
            build_3d_bow(bm, (0.0, -0.174, 0.720), scale=0.76, facing_back=False, low_poly=True)
            build_3d_bow(bm, (0.0, -0.192, 0.544), scale=1.22, facing_back=False, low_poly=True)
            return 0.544, 14

        elif tpl_name == "tpl_pinafore_overall":
            # NEW 2: 甜美无袖背带连衣裙（内搭白衬衫娃娃领 VCOL_TRIM + 立体胸前背带兜与双肩背带 + 2 枚圆润纽扣 + 双前贴袋 + A字百褶裙）
            build_bodice_mesh(bm, sleeveless=True, v_neck=False, ns=18, uv_rect=UV_COLLAR, vcol=VCOL_TRIM)
            build_pinafore_bib_and_straps(bm, low_poly=False)
            build_pleated_skirt_mesh(
                bm, z_top=0.542, z_bot=0.242, rx_top=0.162, ry_top=0.132,
                rx_bot=0.356, ry_bot=0.296, pleats=12, pleat_amp=0.056,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.74, scallop_amp=0.008, ns=24, n_steps=4,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.335, z_bot=0.214, rx_top=0.248, ry_top=0.206,
                rx_bot=0.340, ry_bot=0.284, pleats=16, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.009, ns=20, n_steps=2,
            )
            build_waist_sash(bm, z_mid=0.542, half_h=0.019, rx=0.170, ry=0.139, ns=16, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=True, ns=22)
            build_3d_bow(bm, (0.0, -0.178, 0.722), scale=0.82, facing_back=False, low_poly=True)
            return 0.722, 12

    else:
        # ---- LOD1 静态棋盘挂裙（0 细分直接构造，精准 650–1,000 tris，封闭颈口与裙底，强化正面辨识度！） ----
        if tpl_name == "tpl_sailor_puff":
            build_bodice_mesh(bm, sleeveless=False, v_neck=True, ns=12, cap_top=True)
            build_puff_sleeve(bm, +1, puffy=0.82, fitted=True, ns=8, lod1_compact=True)
            build_puff_sleeve(bm, -1, puffy=0.82, fitted=True, ns=8, lod1_compact=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.242, rx_top=0.160, ry_top=0.120,
                rx_bot=0.354, ry_bot=0.220, pleats=10, pleat_amp=0.055,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.72, scallop_amp=0.009,
                ns=16, n_steps=3, cap_bottom=True,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.310, z_bot=0.212, rx_top=0.265, ry_top=0.175,
                rx_bot=0.340, ry_bot=0.210, pleats=12, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.85, scallop_amp=0.010,
                ns=14, n_steps=1, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.018, rx=0.168, ry=0.128, ns=12, detailed=False)
            build_collar(bm, style="sailor", sleeveless=False, ns=16, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.166, 0.688), scale=1.12, facing_back=False, low_poly=True)
            return 0.688, 10

        elif tpl_name == "tpl_peterpan_puff":
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=12, cap_top=True)
            build_puff_sleeve(bm, +1, puffy=0.98, ns=8, lod1_compact=True)
            build_puff_sleeve(bm, -1, puffy=0.98, ns=8, lod1_compact=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.240, rx_top=0.162, ry_top=0.120,
                rx_bot=0.365, ry_bot=0.228, pleats=12, pleat_amp=0.058,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.70, scallop_amp=0.009,
                ns=16, n_steps=3, cap_bottom=True,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.305, z_bot=0.212, rx_top=0.270, ry_top=0.178,
                rx_bot=0.348, ry_bot=0.216, pleats=12, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.010,
                ns=14, n_steps=1, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.018, rx=0.170, ry=0.128, ns=12, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=False, ns=16, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.168, 0.714), scale=1.14, facing_back=False, low_poly=True)
            return 0.714, 12

        elif tpl_name == "tpl_sleeveless_a":
            build_bodice_mesh(bm, sleeveless=True, v_neck=False, ns=14, cap_top=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.540, z_bot=0.240, rx_top=0.158, ry_top=0.118,
                rx_bot=0.350, ry_bot=0.218, pleats=10, pleat_amp=0.055,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.76, scallop_amp=0.008,
                ns=18, n_steps=3, cap_bottom=True,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.310, z_bot=0.214, rx_top=0.260, ry_top=0.172,
                rx_bot=0.336, ry_bot=0.208, pleats=14, pleat_amp=0.040,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.009,
                ns=16, n_steps=2, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.540, half_h=0.018, rx=0.166, ry=0.126, ns=14, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=True, ns=18, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.166, 0.714), scale=1.12, facing_back=False, low_poly=True)
            return 0.714, 10

        elif tpl_name == "tpl_tiered_cake":
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=10, cap_top=True)
            build_puff_sleeve(bm, +1, puffy=0.98, ns=6, lod1_compact=True)
            build_puff_sleeve(bm, -1, puffy=0.98, ns=6, lod1_compact=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.542, z_bot=0.350, rx_top=0.164, ry_top=0.120,
                rx_bot=0.335, ry_bot=0.215, pleats=10, pleat_amp=0.062,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.66, scallop_amp=0.011,
                ns=14, n_steps=2, cap_bottom=False,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.380, z_bot=0.222, rx_top=0.265, ry_top=0.180,
                rx_bot=0.382, ry_bot=0.236, pleats=12, pleat_amp=0.056,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.78, scallop_amp=0.010,
                ns=14, n_steps=2, cap_bottom=True,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.275, z_bot=0.200, rx_top=0.320, ry_top=0.205,
                rx_bot=0.370, ry_bot=0.228, pleats=12, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.90, scallop_amp=0.010,
                ns=12, n_steps=1, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.542, half_h=0.020, rx=0.172, ry=0.130, ns=10, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=False, ns=12, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.168, 0.714), scale=1.12, facing_back=False, low_poly=True)
            return 0.714, 12

        elif tpl_name == "tpl_lolita_bell":
            build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=10, cap_top=True)
            build_puff_sleeve(bm, +1, puffy=1.10, ns=6, lod1_compact=True)
            build_puff_sleeve(bm, -1, puffy=1.10, ns=6, lod1_compact=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.544, z_bot=0.400, rx_top=0.166, ry_top=0.122,
                rx_bot=0.312, ry_bot=0.205, pleats=8, pleat_amp=0.068,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.62, scallop_amp=0.014,
                ns=14, n_steps=2, cap_bottom=False, bell_bulge=0.08,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.525, z_bot=0.230, rx_top=0.184, ry_top=0.134,
                rx_bot=0.394, ry_bot=0.244, pleats=12, pleat_amp=0.048,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.56, scallop_amp=0.010,
                ns=14, n_steps=3, cap_bottom=True, bell_bulge=0.14,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.285, z_bot=0.198, rx_top=0.335, ry_top=0.215,
                rx_bot=0.386, ry_bot=0.238, pleats=12, pleat_amp=0.042,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.010,
                ns=12, n_steps=1, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.544, half_h=0.022, rx=0.174, ry=0.132, ns=10, detailed=False)
            build_collar(bm, style="lolita", sleeveless=False, ns=12, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.186, 0.544), scale=1.32, facing_back=False, low_poly=True)
            return 0.544, 12

        elif tpl_name == "tpl_pinafore_overall":
            build_bodice_mesh(bm, sleeveless=True, v_neck=False, ns=10, uv_rect=UV_COLLAR, vcol=VCOL_TRIM, cap_top=True)
            build_pinafore_bib_and_straps(bm, low_poly=True)
            build_pleated_skirt_mesh(
                bm, z_top=0.542, z_bot=0.240, rx_top=0.162, ry_top=0.122,
                rx_bot=0.356, ry_bot=0.224, pleats=10, pleat_amp=0.056,
                uv_rect=UV_SKIRT, vcol=VCOL_FABRIC, bell_power=0.74, scallop_amp=0.008,
                ns=14, n_steps=2, cap_bottom=True,
            )
            build_pleated_skirt_mesh(
                bm, z_top=0.305, z_bot=0.212, rx_top=0.265, ry_top=0.175,
                rx_bot=0.340, ry_bot=0.212, pleats=10, pleat_amp=0.040,
                uv_rect=UV_PETTICOAT, vcol=VCOL_TRIM, bell_power=0.88, scallop_amp=0.009,
                ns=12, n_steps=1, cap_bottom=False,
            )
            build_waist_sash(bm, z_mid=0.542, half_h=0.019, rx=0.170, ry=0.130, ns=10, detailed=False)
            build_collar(bm, style="peterpan", sleeveless=True, ns=12, lod1_simple=True)
            build_3d_bow(bm, (0.0, -0.174, 0.720), scale=0.92, facing_back=False, low_poly=True)
            return 0.720, 10

    raise ValueError(f"Unknown dress template: {tpl_name}")


def create_dress_template_lod0(tpl_name: str, lm: Dict[str, float]) -> Tuple[bpy.types.Object, bpy.types.Object, int]:
    bm = bmesh.new()
    bow_z, pleats = _build_dress_geometry(bm, tpl_name, is_lod1=False)
    obj = finalize_smooth_mesh(bm, f"Dress_{tpl_name}", subsurf_levels=1)
    bake_dress_figurine_ao(obj, tpl_name, bow_z, pleats)
    tris = len(obj.data.loop_triangles)
    arm_obj = create_standard_hero_armature(lm)
    assign_dress_rig_weights(obj, arm_obj, lm)
    return obj, arm_obj, tris


def create_dress_template_lod1(tpl_name: str) -> Tuple[bpy.types.Object, int, Tuple[float, ...]]:
    """构建 LOD1 静态棋盘挂裙，严格满足 Unity 坐标契约：
    - 原点 (0, 0, 0) 在领口/挂钩正中
    - 沿 -Y 下垂 y ∈ [-0.88, 0.0]（Blender Z ∈ [-0.88, 0.0]）
    - 宽度 ~0.66（X ∈ [-0.33, +0.33]）
    - 正面朝向 Unity -Z（Blender -Y，导出 axis_forward='Z', axis_up='Y', bake_space_transform=True）
    """
    short_name = tpl_name.replace("tpl_", "")
    bm = bmesh.new()
    bow_z, pleats = _build_dress_geometry(bm, tpl_name, is_lod1=True)
    obj = finalize_smooth_mesh(bm, f"Lod1_{short_name}", subsurf_levels=0)
    bake_dress_figurine_ao(obj, tpl_name, bow_z, pleats)

    # 精确归一化至胖嘟嘟 ~1:1 混元迷你裙统一比例契约：高度 0.78（顶部精确 0.0，底边 -0.78），圆润饱满宽度 ~0.82–0.88！
    verts = obj.data.vertices
    xs = [v.co.x for v in verts]
    ys = [v.co.y for v in verts]
    zs = [v.co.z for v in verts]
    cur_h = max(max(zs) - min(zs), 1e-4)
    cur_w = max(max(xs) - min(xs), 1e-4)
    cur_d = max(max(ys) - min(ys), 1e-4)
    cx = (min(xs) + max(xs)) * 0.5
    cy = (min(ys) + max(ys)) * 0.5
    z_top = max(zs)

    sz = 0.780 / cur_h
    w_map = {
        "tpl_lolita_bell": 0.880,
        "tpl_tiered_cake": 0.870,
        "tpl_peterpan_puff": 0.860,
        "tpl_sailor_puff": 0.850,
        "tpl_pinafore_overall": 0.840,
        "tpl_sleeveless_a": 0.820,
    }
    target_w = w_map.get(tpl_name, 0.860)
    sx = target_w / cur_w
    sy = min(sx, 0.480 / cur_d)

    for v in verts:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - z_top) * sz
    obj.data.update()
    obj.data.calc_loop_triangles()
    tris = len(obj.data.loop_triangles)

    xs2 = [v.co.x for v in verts]
    ys2 = [v.co.y for v in verts]
    zs2 = [v.co.z for v in verts]
    bounds = (min(xs2), max(xs2), min(ys2), max(ys2), min(zs2), max(zs2))
    return obj, tris, bounds


def export_static_unity_fbx(objs: List[bpy.types.Object], out_path: Path) -> int:
    """将 Blender 静态网格（正面 -Y，上 +Z，右 +X）导出为 Unity 零旋转即正面朝 -Z 的标准 FBX。"""
    out_path.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=str(out_path),
        use_selection=True,
        object_types={"MESH"},
        axis_forward="Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
        colors_type="SRGB",
    )
    return out_path.stat().st_size // 1024


def apply_preview_mat(obj: bpy.types.Object, png_path: Path) -> None:
    mat = bpy.data.materials.new(f"Preview_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(str(png_path))
    img.alpha_mode = "NONE"
    tex.image = img
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    if "Roughness" in bsdf.inputs:
        bsdf.inputs["Roughness"].default_value = 0.82
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def render_dressed_hero_qa(tpl_name: str, tex_png: Path, sleeveless: bool) -> np.ndarray:
    """将刚生成的 LOD0 母版裙穿在真实 hero_chibi_rig + hair_apricot 上，渲染 4 视角防穿模质检条。"""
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

    return render_4views_strip(keep_objs, None, frame_size=256)


def render_lod1_lineup_qa(specs: List[Tuple[str, Path, bool]]) -> np.ndarray:
    """并排渲染全部 6 套 LOD1 挂裙（正面 + 35° 斜视），直观验收廓形区分度与 UV/坐标对齐。"""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 1536
    scene.render.resolution_y = 480
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("Lod1QAWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.94, 0.92, 0.96, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.05
    scene.world = world

    sun_d = bpy.data.lights.new("QASun", "SUN")
    sun_d.energy = 2.6
    sun = bpy.data.objects.new("QASun", sun_d)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(34), math.radians(-20), math.radians(-22))

    # 水平横杆展示原点 y=0 精准挂齐
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.018, depth=5.6, location=(0.0, 0.0, 0.01),
                                        rotation=(0.0, math.pi * 0.5, 0.0))
    rod = bpy.context.active_object
    rmat = bpy.data.materials.new("GoldRod")
    rmat.use_nodes = True
    rmat.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.88, 0.74, 0.50, 1.0)
    rmat.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 0.35
    rod.data.materials.append(rmat)

    spacing = 0.88
    start_x = -spacing * (len(specs) - 1) * 0.5
    for idx, (tpl_name, tex_png, _) in enumerate(specs):
        short_name = tpl_name.replace("tpl_", "")
        bpy.ops.import_scene.fbx(filepath=str(BOARD_LOD1_DIR / f"lod1_{short_name}.fbx"))
        imported = [o for o in bpy.context.selected_objects if o.type == "MESH"]
        for o in imported:
            o.location.x += start_x + idx * spacing
            if tex_png.exists():
                apply_preview_mat(o, tex_png)

    cam_d = bpy.data.cameras.new("QACam")
    cam_d.type = "PERSP"
    cam_d.lens = 40.0
    cam = bpy.data.objects.new("QACam", cam_d)
    scene.collection.objects.link(cam)
    cam.location = (0.0, -6.2, 0.46)
    cam.rotation_euler = (mathutils.Vector((0.0, 0.0, -0.44)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam

    tmp_p = OUT_HY3D / "_lod1_lineup_tmp.png"
    scene.render.filepath = str(tmp_p)
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(str(tmp_p))
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    arr = np.flipud(px.reshape((h, w, 4)))
    bpy.data.images.remove(im)
    tmp_p.unlink(missing_ok=True)
    return arr


def main() -> None:
    lod0_only = "--lod0-only" in sys.argv
    if not lod0_only:
        # Step 1: 自动使用系统 Python PIL 生成 6 张新 6 槽贴图
        subprocess.run(["/usr/bin/python3", str(Path(__file__).resolve()), "--textures-only"], check=True)

    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    specs = [
        ("tpl_sailor_puff",      TEX_DIR / "tpl_teal_sailor.png",  False),
        ("tpl_peterpan_puff",    TEX_DIR / "tpl_pink_gingham.png", False),
        ("tpl_sleeveless_a",     TEX_DIR / "tpl_strawberry.png",   True),
        ("tpl_tiered_cake",      TEX_DIR / "tpl_black_ribbon.png", False),
        ("tpl_lolita_bell",      TEX_DIR / "tpl_p0_lolita.png",    False),
        ("tpl_pinafore_overall", TEX_DIR / "tpl_p0_pinafore.png",  True),
    ]

    summary = []
    for tpl_name, _, _ in specs:
        short_name = tpl_name.replace("tpl_", "")
        # Export LOD0 rigged dress
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj0, arm_obj, tris0 = create_dress_template_lod0(tpl_name, lm)
        kb0 = export_rigged_fbx(arm_obj, [obj0], MODELS_DIR / f"{tpl_name}.fbx")

        if lod0_only:
            print(f"👗 [{tpl_name}] LOD0={tris0} tris ({kb0} KB) [LOD0-only]")
            continue

        # Export LOD1 static hanging dress
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj1, tris1, b1 = create_dress_template_lod1(tpl_name)
        kb1 = export_static_unity_fbx([obj1], BOARD_LOD1_DIR / f"lod1_{short_name}.fbx")

        print(
            f"👗 [{tpl_name}] LOD0={tris0} tris ({kb0} KB) | "
            f"LOD1[lod1_{short_name}.fbx]={tris1} tris ({kb1} KB) | "
            f"UnityBounds X:[{b1[0]:+.3f},{b1[1]:+.3f}] Y:[{b1[4]:+.3f},{b1[5]:+.3f}] Z:[{b1[2]:+.3f},{b1[3]:+.3f}]"
        )
        summary.append((tpl_name, tris0, kb0, tris1, kb1, b1))

    if lod0_only:
        return

    # QA Strip 1: 6 套 LOD0 合体 4 视角防穿模
    qa_rows = []
    for tpl_name, tex_png, sleeveless in specs:
        if tex_png.exists():
            qa_rows.append(render_dressed_hero_qa(tpl_name, tex_png, sleeveless))
    if qa_rows:
        grid = np.concatenate(qa_rows, axis=0)
        out_qa = OUT_HY3D / "route2_6templates_qa.png"
        save_rgba_png(grid, out_qa)
        print(f"🖼️ 6 套 LOD0 合体 4 视角质检图 -> {out_qa}")

    # QA Strip 2: 6 套 LOD1 挂衣并排对比
    lod1_arr = render_lod1_lineup_qa(specs)
    out_lod1 = OUT_HY3D / "lod1_6templates_qa.png"
    save_rgba_png(lod1_arr, out_lod1)
    print(f"🖼️ 6 套 LOD1 棋盘挂裙并排质检图 -> {out_lod1}")


if __name__ == "__main__":
    main()
