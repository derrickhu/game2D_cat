#!/usr/bin/env python3
"""使用系统 Python PIL (2048->1024 LANCZOS 超采样) 生成路线二 4 套统一 UV 母版裙的印刷级日系动漫贴图。

统一 6 槽 UV 图集（与 build_route2_dresses.py 100% 精确对齐，v=0 在底，v=1 在顶）：
- SKIRT     : u=[0.02, 0.98], v=[0.02, 0.44]  (底边 v=0.02 为裙摆, v=0.44 为腰线, u=0.50 为正前中心)
- BODICE    : u=[0.02, 0.52], v=[0.48, 0.72]  (底边 v=0.48 为腰线, v=0.72 为领口, u=0.27 为正前中心)
- COLLAR    : u=[0.56, 0.98], v=[0.48, 0.72]  (底边 v=0.48 为领外沿, v=0.72 为颈内沿)
- SLEEVE    : u=[0.02, 0.44], v=[0.76, 0.98]  (底边 v=0.76 为袖口, v=0.98 为肩根)
- BOW       : u=[0.48, 0.74], v=[0.76, 0.98]  (3D 蝴蝶结 + 腰带缎带)
- PETTICOAT : u=[0.78, 0.98], v=[0.76, 0.98]  (裙底蕾丝/撞色荷叶衬裙 + 袖口滚边)

用法：
  /usr/bin/python3 Tools/ai3d/gen_route2_textures.py
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Tuple

from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
TEX_DIR = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D" / "Textures"

S = 2048   # 2x 超采样画布，最终 LANCZOS 缩到 1024x1024 印刷级清晰
OUT_SIZE = 1024

# 统一 UV 槽位 (u0, v0, u1, v1)，含安全外扩出血防止 Mip/Bilinear 溢色
SLOTS = {
    "skirt":     (0.02, 0.02, 0.98, 0.44),
    "bodice":    (0.02, 0.48, 0.52, 0.72),
    "collar":    (0.56, 0.48, 0.98, 0.72),
    "sleeve":    (0.02, 0.76, 0.44, 0.98),
    "bow":       (0.48, 0.76, 0.74, 0.98),
    "petticoat": (0.78, 0.76, 0.98, 0.98),
}

RGB = Tuple[int, int, int]
INK_WARM: RGB = (92, 52, 56)


def uv_box(name: str, bleed: float = 0.014) -> Tuple[int, int, int, int]:
    """返回 PIL 像素框 (x0, y0, x1, y1)，注意 PIL y=0 在顶部 = Blender v=1。"""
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
    return mix(c, (55, 32, 38), amt)


def lighten(c: RGB, amt: float) -> RGB:
    return mix(c, (255, 253, 250), amt)


def fill_vertical_gradient(img: Image.Image, box: Tuple[int, int, int, int], top_col: RGB, bot_col: RGB) -> None:
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(img)
    h = max(1, y1 - y0)
    for y in range(y0, y1):
        t = (y - y0) / float(h)
        draw.line([(x0, y), (x1, y)], fill=mix(top_col, bot_col, t))


def draw_pleat_shading(img: Image.Image, box: Tuple[int, int, int, int],
                       base_col: RGB, pleats: int = 12, strength: float = 0.22,
                       ink_lines: bool = True) -> None:
    """在裙身区域绘制柔和的日系手绘褶皱明暗渐变 + 精致细褶暗线（让裙子自带二次元手绘立体层次！）。"""
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    od = ImageDraw.Draw(overlay)
    sh_col = darken(base_col, 0.38)
    hi_col = lighten(base_col, 0.22)
    step = w / float(pleats)
    for i in range(pleats + 1):
        cx = int(round(i * step))
        # 褶谷柔和暗影（越靠裙摆越明显，靠近腰线柔和收窄）
        for dx in range(-int(step * 0.26), int(step * 0.26) + 1):
            t = 1.0 - abs(dx) / max(step * 0.26, 1.0)
            a = int(round(255 * strength * (t * t)))
            if a > 2:
                od.line([(cx + dx, int(h * 0.08)), (cx + dx, h)], fill=(*sh_col, a))
        # 褶峰微高光
        px = int(round((i + 0.5) * step))
        for dx in range(-int(step * 0.16), int(step * 0.16) + 1):
            t = 1.0 - abs(dx) / max(step * 0.16, 1.0)
            a = int(round(255 * (strength * 0.45) * t))
            if a > 2:
                od.line([(px + dx, int(h * 0.12)), (px + dx, int(h * 0.92))], fill=(*hi_col, a))
        # 细微暖棕褶皱线条（从下摆向上渐隐，像原神/暖暖贴图内线！）
        if ink_lines:
            line_col = darken(base_col, 0.52)
            od.line([(cx, int(h * 0.36)), (cx, h)], fill=(*line_col, 95), width=4)
    img.paste(Image.alpha_composite(img.crop(box).convert("RGBA"), overlay).convert("RGB"), (x0, y0))


def draw_gingham(img: Image.Image, box: Tuple[int, int, int, int],
                 c_light: RGB, c_mid: RGB, c_dark: RGB, cell: int) -> None:
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(img)
    draw.rectangle(box, fill=c_light)
    nx = (x1 - x0) // cell + 2
    ny = (y1 - y0) // cell + 2
    for iy in range(ny):
        for ix in range(nx):
            rx0 = x0 + ix * cell
            ry0 = y0 + iy * cell
            rx1 = min(x1, rx0 + cell)
            ry1 = min(y1, ry0 + cell)
            if rx1 <= rx0 or ry1 <= ry0:
                continue
            if (ix % 2 == 0) and (iy % 2 == 0):
                col = c_light
            elif (ix % 2 == 1) and (iy % 2 == 1):
                col = c_dark
            else:
                col = c_mid
            draw.rectangle((rx0, ry0, rx1, ry1), fill=col)


def draw_stripes_h(img: Image.Image, box: Tuple[int, int, int, int],
                   c1: RGB, c2: RGB, stripe_h: int) -> None:
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(img)
    y = y0
    idx = 0
    while y < y1:
        draw.rectangle((x0, y, x1, min(y1, y + stripe_h)), fill=c1 if idx % 2 == 0 else c2)
        y += stripe_h
        idx += 1


def draw_polka_dots(img: Image.Image, box: Tuple[int, int, int, int],
                    dot_col: RGB, spacing: int, radius: int, outline_col: RGB | None = None) -> None:
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(img)
    row = 0
    y = y0 + spacing // 2
    while y < y1 - radius:
        offset = (spacing // 2) if (row % 2 == 1) else 0
        x = x0 + offset + spacing // 2
        while x < x1 - radius:
            if outline_col:
                draw.ellipse((x - radius - 2, y - radius - 2, x + radius + 2, y + radius + 2), fill=outline_col)
            draw.ellipse((x - radius, y - radius, x + radius, y + radius), fill=dot_col)
            x += spacing
        y += int(spacing * 0.86)
        row += 1


def draw_strawberry_motif(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int) -> None:
    """绘制超可爱日系手绘矢量草莓印花（红果 + 暖棕描边 + 白籽 + 嫩绿萼片）。"""
    ink = (96, 46, 52)
    pts = [
        (cx, cy + int(r * 1.15)),
        (cx - int(r * 0.86), cy + int(r * 0.15)),
        (cx - int(r * 0.72), cy - int(r * 0.62)),
        (cx, cy - int(r * 0.50)),
        (cx + int(r * 0.72), cy - int(r * 0.62)),
        (cx + int(r * 0.86), cy + int(r * 0.15)),
    ]
    draw.polygon(pts, fill=(238, 76, 98), outline=ink)
    draw.ellipse((cx - int(r * 0.82), cy - int(r * 0.68), cx + int(r * 0.82), cy + int(r * 0.92)),
                 fill=(242, 82, 102), outline=ink, width=4)
    # 嫩绿三叶萼片
    leaf = (92, 184, 98)
    draw.polygon([(cx - r, cy - int(r * 0.55)), (cx - int(r * 0.25), cy - int(r * 0.85)), (cx, cy - int(r * 0.35))],
                 fill=leaf, outline=ink)
    draw.polygon([(cx + r, cy - int(r * 0.55)), (cx + int(r * 0.25), cy - int(r * 0.85)), (cx, cy - int(r * 0.35))],
                 fill=leaf, outline=ink)
    draw.polygon([(cx - int(r * 0.35), cy - int(r * 0.75)), (cx, cy - int(r * 1.05)), (cx + int(r * 0.35), cy - int(r * 0.75))],
                 fill=leaf, outline=ink)
    # 草莓小籽与高光
    for sx, sy in [(-0.36, -0.05), (0.0, 0.08), (0.36, -0.05), (-0.22, 0.42), (0.22, 0.42)]:
        px, py = int(cx + sx * r), int(cy + sy * r)
        draw.ellipse((px - 4, py - 5, px + 4, py + 5), fill=(255, 232, 178))
    draw.ellipse((cx - int(r * 0.48), cy - int(r * 0.34), cx - int(r * 0.22), cy - int(r * 0.10)),
                 fill=(255, 198, 208))


def draw_lemon_motif(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int) -> None:
    ink = (112, 84, 48)
    draw.ellipse((cx - int(r * 1.1), cy - int(r * 0.78), cx + int(r * 1.1), cy + int(r * 0.78)),
                 fill=(252, 218, 72), outline=ink, width=4)
    draw.ellipse((cx - int(r * 1.25), cy - int(r * 0.22), cx - int(r * 0.88), cy + int(r * 0.22)),
                 fill=(252, 218, 72), outline=ink, width=3)
    draw.ellipse((cx + int(r * 0.88), cy - int(r * 0.22), cx + int(r * 1.25), cy + int(r * 0.22)),
                 fill=(252, 218, 72), outline=ink, width=3)
    draw.ellipse((cx - int(r * 0.55), cy - int(r * 0.45), cx + int(r * 0.15), cy - int(r * 0.12)),
                 fill=(255, 246, 172))
    # 小绿叶
    draw.polygon([(cx + int(r * 0.2), cy - int(r * 0.75)),
                  (cx + int(r * 0.95), cy - int(r * 1.15)),
                  (cx + int(r * 0.85), cy - int(r * 0.55))],
                 fill=(116, 188, 102), outline=ink)


def draw_citrus_slice(draw: ImageDraw.ImageDraw, cx: int, cy: int, r: int, lime: bool = False) -> None:
    ink = (112, 68, 44)
    rind = (118, 194, 88) if lime else (246, 134, 46)
    pulp = (182, 228, 128) if lime else (255, 184, 82)
    draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=rind, outline=ink, width=4)
    ri = int(r * 0.84)
    draw.ellipse((cx - ri, cy - ri, cx + ri, cy + ri), fill=(255, 250, 236))
    rp = int(r * 0.74)
    draw.ellipse((cx - rp, cy - rp, cx + rp, cy + rp), fill=pulp)
    for k in range(8):
        ang = k * math.pi / 4.0
        draw.line([(cx, cy), (int(cx + math.cos(ang) * ri), int(cy + math.sin(ang) * ri))],
                  fill=(255, 250, 236), width=5)
    draw.ellipse((cx - 8, cy - 8, cx + 8, cy + 8), fill=(255, 250, 236))


def draw_scallop_hem_trim(draw: ImageDraw.ImageDraw, box: Tuple[int, int, int, int],
                          trim_col: RGB, ink_col: RGB, waves: int = 24, height_px: int = 48) -> None:
    """在裙摆底边绘制波浪花边与精致暖棕勾边。"""
    x0, y0, x1, y1 = box
    w = x1 - x0
    step = w / float(waves)
    rad = int(step * 0.52)
    base_y = y1 - height_px
    draw.rectangle((x0, base_y, x1, y1), fill=trim_col)
    for i in range(waves + 1):
        cx = int(round(x0 + (i + 0.5) * step))
        draw.ellipse((cx - rad, base_y - rad // 2, cx + rad, base_y + rad),
                     fill=trim_col, outline=ink_col, width=4)
        # 镂空蕾丝小点
        draw.ellipse((cx - 7, base_y + 10, cx + 7, base_y + 24), fill=darken(trim_col, 0.16))
    draw.line([(x0, y1 - 6), (x1, y1 - 6)], fill=ink_col, width=6)


def draw_front_buttons(draw: ImageDraw.ImageDraw, bodice_box: Tuple[int, int, int, int],
                       btn_col: RGB, ink_col: RGB, count: int = 3) -> None:
    x0, y0, x1, y1 = bodice_box
    cx = (x0 + x1) // 2
    h = y1 - y0
    # 细门襟双缝线
    draw.line([(cx - 34, y0 + int(h * 0.14)), (cx - 34, y1 - int(h * 0.08))], fill=(*ink_col,), width=3)
    draw.line([(cx + 34, y0 + int(h * 0.14)), (cx + 34, y1 - int(h * 0.08))], fill=(*ink_col,), width=3)
    for i in range(count):
        cy = y0 + int(h * (0.28 + i * 0.23))
        r = 19
        draw.ellipse((cx - r, cy - r, cx + r, cy + r), fill=btn_col, outline=ink_col, width=5)
        draw.ellipse((cx - r // 2, cy - r // 2, cx, cy), fill=lighten(btn_col, 0.55))


def draw_standard_collar(img: Image.Image, collar_col: RGB, stripe_col: RGB | None = None,
                         double_stripe: bool = False, eyelet: bool = False) -> None:
    box = uv_box("collar")
    in_b = uv_inner("collar")
    fill_vertical_gradient(img, box, lighten(collar_col, 0.06), darken(collar_col, 0.05))
    draw = ImageDraw.Draw(img)
    x0, y0, x1, y1 = in_b
    h = y1 - y0
    ink = darken(collar_col, 0.58)
    # 领子可见顶面外沿 (v∈[0.08..0.42] -> y1 向上) 绘制清晰饱满的水手双杠 / 蕾丝花边，正面 100% 醒目！
    if stripe_col:
        draw.rectangle((box[0], y1 - int(h * 0.22), box[2], y1 - int(h * 0.12)), fill=stripe_col)
        if double_stripe:
            draw.rectangle((box[0], y1 - int(h * 0.38), box[2], y1 - int(h * 0.30)), fill=stripe_col)
    if eyelet:
        for cx in range(x0 + 24, x1 - 16, 44):
            draw.ellipse((cx - 9, y1 - int(h * 0.24), cx + 9, y1 - int(h * 0.24) + 18), fill=darken(collar_col, 0.24))
    draw.line([(box[0], y1 - 14), (box[2], y1 - 14)], fill=ink, width=8)
    draw.line([(box[0], y0 + 10), (box[2], y0 + 10)], fill=ink, width=6)


def draw_standard_sleeve(img: Image.Image, sleeve_col: RGB, cuff_col: RGB,
                         pattern_fn=None) -> None:
    box = uv_box("sleeve")
    in_b = uv_inner("sleeve")
    fill_vertical_gradient(img, box, lighten(sleeve_col, 0.05), darken(sleeve_col, 0.08))
    if pattern_fn:
        pattern_fn(img, box)
    draw = ImageDraw.Draw(img)
    x0, y0, x1, y1 = in_b
    ink = darken(sleeve_col, 0.52)
    # 袖口撞色白边（v=0.76 -> PIL y1）
    cuff_h = 84
    draw.rectangle((box[0], y1 - cuff_h, box[2], box[3]), fill=cuff_col)
    draw.line([(box[0], y1 - cuff_h), (box[2], y1 - cuff_h)], fill=ink, width=7)
    draw.line([(box[0], y1 - 10), (box[2], y1 - 10)], fill=ink, width=7)


def draw_standard_bow(img: Image.Image, bow_col: RGB, trim_col: RGB | None = None) -> None:
    box = uv_box("bow")
    in_b = uv_inner("bow")
    fill_vertical_gradient(img, box, lighten(bow_col, 0.10), darken(bow_col, 0.14))
    draw = ImageDraw.Draw(img)
    x0, y0, x1, y1 = in_b
    ink = darken(bow_col, 0.55)
    # 缎带边缘高光细线与暖棕锁边
    draw.line([(box[0], y0 + 18), (box[2], y0 + 18)], fill=trim_col or lighten(bow_col, 0.40), width=8)
    draw.line([(box[0], y1 - 18), (box[2], y1 - 18)], fill=trim_col or lighten(bow_col, 0.40), width=8)
    draw.line([(box[0], y0 + 6), (box[2], y0 + 6)], fill=ink, width=6)
    draw.line([(box[0], y1 - 6), (box[2], y1 - 6)], fill=ink, width=6)


def draw_standard_petticoat(img: Image.Image, pet_col: RGB, lace_dots: bool = True) -> None:
    box = uv_box("petticoat")
    in_b = uv_inner("petticoat")
    fill_vertical_gradient(img, box, lighten(pet_col, 0.08), darken(pet_col, 0.10))
    draw = ImageDraw.Draw(img)
    x0, y0, x1, y1 = in_b
    ink = darken(pet_col, 0.52)
    if lace_dots:
        for cx in range(x0 + 18, x1 - 10, 38):
            draw.ellipse((cx - 7, y1 - 58, cx + 7, y1 - 44), fill=darken(pet_col, 0.20))
    draw.line([(box[0], y1 - 10), (box[2], y1 - 10)], fill=ink, width=8)


def save_tex(img: Image.Image, filename: str) -> None:
    out = img.resize((OUT_SIZE, OUT_SIZE), Image.Resampling.LANCZOS)
    out_path = TEX_DIR / filename
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out.save(out_path, "PNG", optimize=True)
    print(f"🎨 Saved {out_path.name} ({out_path.stat().st_size // 1024} KB)")


def build_all_textures() -> None:
    # 1. tpl_teal_sailor.png — 泳池水手裙（招牌水蓝 + 雪白双杠水手领 + 粉嫩蝴蝶结 + 深湖蓝层叠裙摆）
    img = Image.new("RGB", (S, S), (124, 212, 224))
    aqua_hi, aqua_lo = (132, 218, 232), (82, 192, 214)
    fill_vertical_gradient(img, uv_box("bodice"), aqua_hi, aqua_lo)
    fill_vertical_gradient(img, uv_box("skirt"), (116, 212, 228), (58, 178, 206))
    draw_pleat_shading(img, uv_inner("skirt"), (88, 196, 218), pleats=12, strength=0.28)
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    # 裙摆双白杠水手线
    draw.rectangle((sb[0], sb[3] - 74, sb[2], sb[3] - 58), fill=(248, 252, 255))
    draw.rectangle((sb[0], sb[3] - 42, sb[2], sb[3] - 28), fill=(248, 252, 255))
    draw.line([(sb[0], sb[3] - 8), (sb[2], sb[3] - 8)], fill=(42, 108, 132), width=8)
    draw_standard_collar(img, (250, 252, 255), stripe_col=(62, 176, 206), double_stripe=True)
    draw_standard_sleeve(img, (116, 212, 228), (250, 252, 255))
    draw_standard_bow(img, (248, 166, 182), (255, 222, 230))
    draw_standard_petticoat(img, (34, 152, 192), lace_dots=False)
    save_tex(img, "tpl_teal_sailor.png")

    # 2. tpl_pink_gingham.png — 粉格蛋糕裙（高精甜粉白格纹 + 白色花边娃娃领 + 樱桃红蝴蝶结 + 蕾丝衬裙）
    img = Image.new("RGB", (S, S), (252, 208, 218))
    p_l, p_m, p_d = (255, 246, 248), (248, 172, 188), (236, 128, 152)
    draw_gingham(img, uv_box("bodice"), p_l, p_m, p_d, cell=44)
    draw_gingham(img, uv_box("skirt"), p_l, p_m, p_d, cell=48)
    draw_pleat_shading(img, uv_inner("skirt"), (242, 154, 174), pleats=14, strength=0.22)
    draw_scallop_hem_trim(ImageDraw.Draw(img), uv_inner("skirt"), (255, 250, 250), (146, 78, 94), waves=24, height_px=38)
    draw_standard_collar(img, (255, 252, 252), eyelet=True)
    draw_standard_sleeve(img, (248, 172, 188), (255, 252, 252),
                         pattern_fn=lambda im, b: draw_gingham(im, b, p_l, p_m, p_d, cell=38))
    draw_standard_bow(img, (226, 74, 98), (255, 192, 202))
    draw_standard_petticoat(img, (252, 246, 248), lace_dots=True)
    save_tex(img, "tpl_pink_gingham.png")

    # 3. tpl_black_ribbon.png — 黑裙白结（高级炭黑礼裙 + 雪白娃娃领 + 大白缎带结）
    img = Image.new("RGB", (S, S), (66, 64, 76))
    fill_vertical_gradient(img, uv_box("bodice"), (78, 76, 90), (54, 52, 64))
    fill_vertical_gradient(img, uv_box("skirt"), (72, 70, 84), (48, 46, 58))
    draw_pleat_shading(img, uv_inner("skirt"), (64, 62, 76), pleats=14, strength=0.30)
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    draw.line([(sb[0], sb[3] - 26), (sb[2], sb[3] - 26)], fill=(238, 234, 244), width=10)
    draw.line([(sb[0], sb[3] - 8), (sb[2], sb[3] - 8)], fill=(30, 26, 36), width=8)
    draw_standard_collar(img, (252, 250, 250), eyelet=True)
    draw_standard_sleeve(img, (68, 66, 80), (250, 248, 250))
    draw_standard_bow(img, (252, 248, 244), (218, 208, 206))
    draw_standard_petticoat(img, (244, 242, 246), lace_dots=True)
    save_tex(img, "tpl_black_ribbon.png")

    # 4. tpl_lemon_print.png — 柠檬衬衫裙（奶油鹅黄 + 手绘小柠檬与嫩叶 + 鹅黄领结）
    img = Image.new("RGB", (S, S), (252, 244, 194))
    fill_vertical_gradient(img, uv_box("bodice"), (255, 248, 206), (246, 234, 168))
    fill_vertical_gradient(img, uv_box("skirt"), (254, 246, 198), (244, 228, 156))
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    for row, ry in enumerate([0.24, 0.56, 0.82]):
        cy = sb[1] + int((sb[3] - sb[1]) * ry)
        for col_i in range(8):
            cx = sb[0] + int(((col_i + (0.5 if row % 2 else 0.15)) / 8.0) * (sb[2] - sb[0]))
            draw_lemon_motif(draw, cx, cy, 42)
    bb = uv_inner("bodice")
    draw_front_buttons(draw, bb, (246, 212, 92), (126, 94, 52), count=3)
    draw_pleat_shading(img, sb, (246, 232, 162), pleats=12, strength=0.20)
    draw_scallop_hem_trim(ImageDraw.Draw(img), sb, (255, 252, 236), (138, 108, 62), waves=24, height_px=34)
    draw_standard_collar(img, (255, 248, 204), stripe_col=(240, 204, 72))
    draw_standard_sleeve(img, (252, 242, 188), (255, 252, 236))
    draw_standard_bow(img, (246, 202, 64), (255, 242, 172))
    draw_standard_petticoat(img, (255, 252, 238), lace_dots=True)
    save_tex(img, "tpl_lemon_print.png")

    # 5. tpl_orange_slice.png — 橙子背心裙（甜橙白条纹上身 + 奶油底橘子青柠切片裙摆）
    img = Image.new("RGB", (S, S), (255, 246, 230))
    draw_stripes_h(img, uv_box("bodice"), (248, 146, 62), (255, 250, 244), stripe_h=58)
    fill_vertical_gradient(img, uv_box("skirt"), (255, 248, 234), (252, 236, 208))
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    for row, ry in enumerate([0.26, 0.62, 0.84]):
        cy = sb[1] + int((sb[3] - sb[1]) * ry)
        for col_i in range(7):
            cx = sb[0] + int(((col_i + (0.5 if row % 2 else 0.18)) / 7.0) * (sb[2] - sb[0]))
            draw_citrus_slice(draw, cx, cy, 48, lime=((row + col_i) % 3 == 0))
    draw_pleat_shading(img, sb, (250, 232, 198), pleats=10, strength=0.18)
    draw_scallop_hem_trim(ImageDraw.Draw(img), sb, (252, 168, 86), (132, 72, 42), waves=22, height_px=34)
    draw_standard_collar(img, (255, 250, 242), stripe_col=(248, 146, 62))
    draw_standard_sleeve(img, (248, 146, 62), (255, 250, 244))
    draw_standard_bow(img, (248, 134, 52), (255, 224, 172))
    draw_standard_petticoat(img, (255, 244, 224), lace_dots=True)
    save_tex(img, "tpl_orange_slice.png")

    # 6. tpl_ivory_lace.png — 象牙蕾丝裙（奶油象牙褶裙 + 奶茶娃娃领 + 焦糖珍珠扣 + 蕾丝下摆）
    img = Image.new("RGB", (S, S), (250, 244, 228))
    fill_vertical_gradient(img, uv_box("bodice"), (254, 249, 236), (244, 234, 212))
    fill_vertical_gradient(img, uv_box("skirt"), (252, 246, 230), (238, 226, 200))
    draw_pleat_shading(img, uv_inner("skirt"), (236, 222, 194), pleats=10, strength=0.22)
    draw = ImageDraw.Draw(img)
    draw_front_buttons(draw, uv_inner("bodice"), (216, 174, 118), (118, 84, 58), count=3)
    draw_scallop_hem_trim(draw, uv_inner("skirt"), (255, 252, 244), (134, 102, 78), waves=24, height_px=42)
    draw_standard_collar(img, (238, 214, 182), eyelet=True)
    draw_standard_sleeve(img, (250, 244, 228), (238, 214, 182))
    draw_standard_bow(img, (224, 186, 142), (252, 242, 226))
    draw_standard_petticoat(img, (255, 252, 245), lace_dots=True)
    save_tex(img, "tpl_ivory_lace.png")

    # 7. tpl_strawberry.png — 草莓奶油裙（甜草莓粉 + 奶油蕾丝领 + 鹅黄奶霜蝴蝶结 + 精致红草莓印花裙摆！）
    img = Image.new("RGB", (S, S), (252, 168, 184))
    fill_vertical_gradient(img, uv_box("bodice"), (255, 176, 192), (246, 138, 160))
    fill_vertical_gradient(img, uv_box("skirt"), (254, 170, 188), (244, 128, 152))
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    # 裙摆大颗可爱小草莓 + 奶白小波点点缀（清晰大方绝不贴边被遮！）
    draw_polka_dots(img, sb, (255, 236, 240), spacing=130, radius=11)
    for col_i in range(9):
        cx = sb[0] + int(((col_i + 0.5) / 9.0) * (sb[2] - sb[0]))
        cy = sb[1] + int((sb[3] - sb[1]) * 0.68)
        draw_strawberry_motif(draw, cx, cy, 56)
    draw_pleat_shading(img, sb, (242, 134, 156), pleats=10, strength=0.22)
    draw_scallop_hem_trim(ImageDraw.Draw(img), sb, (255, 250, 244), (136, 66, 78), waves=24, height_px=44)
    draw_standard_collar(img, (255, 250, 242), eyelet=True)
    draw_standard_sleeve(img, (252, 164, 182), (255, 250, 244))
    draw_standard_bow(img, (255, 236, 178), (255, 252, 236))
    draw_standard_petticoat(img, (255, 250, 244), lace_dots=True)
    save_tex(img, "tpl_strawberry.png")

    # 8. tpl_base_solid.png — 全衣柜通用纯色/蝴蝶结高质感白底母版（配合 Shader 3区精准着色，60+款裙子全部拥有雪白领口+撞色蝴蝶结+清晰褶皱内线！）
    img = Image.new("RGB", (S, S), (248, 246, 248))
    fill_vertical_gradient(img, uv_box("bodice"), (255, 254, 255), (236, 232, 238))
    fill_vertical_gradient(img, uv_box("skirt"), (254, 253, 255), (228, 224, 232))
    draw_pleat_shading(img, uv_inner("skirt"), (232, 228, 236), pleats=14, strength=0.22)
    draw = ImageDraw.Draw(img)
    sb = uv_inner("skirt")
    draw.line([(sb[0], sb[3] - 32), (sb[2], sb[3] - 32)], fill=(255, 254, 255), width=12)
    draw.line([(sb[0], sb[3] - 8), (sb[2], sb[3] - 8)], fill=(158, 146, 154), width=8)
    draw_front_buttons(draw, uv_inner("bodice"), (252, 248, 244), (168, 154, 162), count=3)
    draw_standard_collar(img, (252, 250, 250), eyelet=True)
    draw_standard_sleeve(img, (248, 246, 250), (255, 254, 255))
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_solid.png")

    # 9. tpl_base_polka.png — 全衣柜通用波点/星空高质感母版（配合 3 区着色）
    img = Image.new("RGB", (S, S), (242, 240, 244))
    fill_vertical_gradient(img, uv_box("bodice"), (248, 246, 250), (230, 226, 234))
    fill_vertical_gradient(img, uv_box("skirt"), (246, 244, 248), (224, 220, 230))
    draw_polka_dots(img, uv_inner("skirt"), (255, 255, 255), spacing=124, radius=24)
    draw_polka_dots(img, uv_inner("bodice"), (255, 255, 255), spacing=108, radius=18)
    draw_pleat_shading(img, uv_inner("skirt"), (228, 224, 234), pleats=14, strength=0.20)
    draw_scallop_hem_trim(ImageDraw.Draw(img), uv_inner("skirt"), (255, 254, 255), (164, 152, 160), waves=24, height_px=38)
    draw_standard_collar(img, (252, 250, 250), eyelet=True)
    draw_standard_sleeve(img, (244, 242, 246), (255, 254, 255),
                         pattern_fn=lambda im, b: draw_polka_dots(im, b, (255, 255, 255), spacing=96, radius=16))
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_polka.png")

    # 10. tpl_base_gingham.png — 全衣柜通用格纹高质感母版（配合 3 区着色）
    img = Image.new("RGB", (S, S), (242, 240, 244))
    g_l, g_m, g_d = (255, 254, 255), (224, 220, 228), (192, 186, 198)
    draw_gingham(img, uv_box("bodice"), g_l, g_m, g_d, cell=44)
    draw_gingham(img, uv_box("skirt"), g_l, g_m, g_d, cell=48)
    draw_pleat_shading(img, uv_inner("skirt"), (218, 214, 224), pleats=14, strength=0.20)
    draw_scallop_hem_trim(ImageDraw.Draw(img), uv_inner("skirt"), (255, 254, 255), (156, 146, 154), waves=24, height_px=38)
    draw_standard_collar(img, (252, 250, 250), eyelet=True)
    draw_standard_sleeve(img, (232, 228, 236), (255, 254, 255),
                         pattern_fn=lambda im, b: draw_gingham(im, b, g_l, g_m, g_d, cell=38))
    draw_standard_bow(img, (248, 246, 248), (255, 255, 255))
    draw_standard_petticoat(img, (252, 250, 252), lace_dots=True)
    save_tex(img, "tpl_base_gingham.png")


if __name__ == "__main__":
    build_all_textures()
    print("✅ 路线二全部 10 张 1024x1024 动漫裙 UV 贴图生成完成！")
