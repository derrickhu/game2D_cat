#!/usr/bin/env python3
"""Blender 5.2.1 自动化资产生成器：《一裙又一裙》Q版 3D 纸娃娃 PoC 全套资产。

产出目录：
  Assets/DressSort/Resources/Dress3D/Models/
    - hero_chibi_rig.fbx         (2.85头身 Q版素体 + 20骨共享骨架 + 球面法线脸 + 独立分区子网)
    - dress_m02_puff_short.fbx   (母版2：泡泡袖双层裙摆 + 水手领/胸结，与 HeroRig 共享骨骼)
    - dress_m01_sleeveless_a.fbx (母版1：无袖 A 字背心裙 + 领结/蝴蝶结，与 HeroRig 共享骨骼)
    - hair_apricot.fbx           (杏橙招牌短发 + 侧低马尾 + 奶油波点发夹)
    - hair_milktea_long.fbx      (奶茶长发 + 2节后发动态骨)
    - wing_aqua.fbx              (水蓝金脉蝴蝶仙翼，绑定 Wing.L / Wing.R)
    - wing_rose.fbx              (樱粉金脉蝴蝶仙翼，绑定 Wing.L / Wing.R)
  Assets/DressSort/Resources/Dress3D/Textures/
    - face_atlas.png             (2x2 表情图集：得意浅笑 / 眨眼 / 开心^ ^ / 惊喜)
    - body_skin.png              (素体肤色/袜子/玛丽珍鞋贴图)
    - dress_teal_sailor.png / dress_pink_gingham.png / dress_strawberry.png
    - dress_black_ribbon.png / dress_lemon_print.png / dress_orange_slice.png
    - hair_apricot.png / hair_milktea_long.png
    - wing_aqua.png / wing_rose.png

用法：
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/build_chibi_paperdoll_poc.py -- \
    --preview-out /tmp/chibi_poc_preview.png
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
MODELS_DIR = RES_ROOT / "Models"
TEX_DIR = RES_ROOT / "Textures"


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview-out", default=str(ROOT / "tmp" / "chibi_poc_preview.png"))
    ap.add_argument("--no-preview", action="store_true")
    return ap.parse_args(argv)


# =====================================================================
# 1. 高清 2D 纹理绘制器（纯 numpy，无需外部 PIL，Blender 内置 Python 直跑）
# =====================================================================
def save_rgba_png(arr: np.ndarray, path: Path) -> None:
    """arr: (H, W, 4) float32 [0..1], top-down (row 0 = top)."""
    path.parent.mkdir(parents=True, exist_ok=True)
    h, w, _ = arr.shape
    flipped = np.flipud(np.clip(arr, 0.0, 1.0)).astype(np.float32)
    img = bpy.data.images.new(path.stem, width=w, height=h, alpha=True)
    img.pixels.foreach_set(flipped.ravel())
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def fill_ellipse(buf: np.ndarray, cx: float, cy: float, rx: float, ry: float,
                 color: Tuple[float, float, float, float], angle: float = 0.0, soft: float = 1.5) -> None:
    h, w, _ = buf.shape
    x0 = max(0, int(cx - max(rx, ry) - soft - 4))
    x1 = min(w, int(cx + max(rx, ry) + soft + 5))
    y0 = max(0, int(cy - max(rx, ry) - soft - 4))
    y1 = min(h, int(cy + max(rx, ry) + soft + 5))
    if x0 >= x1 or y0 >= y1:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1]
    dx = xx - cx
    dy = yy - cy
    ca, sa = math.cos(angle), math.sin(angle)
    ux = dx * ca + dy * sa
    uy = -dx * sa + dy * ca
    d = np.sqrt((ux / max(rx, 1e-3)) ** 2 + (uy / max(ry, 1e-3)) ** 2)
    scale = max(rx, ry)
    alpha = np.clip((1.0 - d) * (scale / max(soft, 0.5)), 0.0, 1.0) * color[3]
    a = alpha[..., None]
    col = np.array(color[:3], dtype=np.float32)[None, None, :]
    buf[y0:y1, x0:x1, :3] = buf[y0:y1, x0:x1, :3] * (1.0 - a) + col * a
    buf[y0:y1, x0:x1, 3] = np.clip(buf[y0:y1, x0:x1, 3] + alpha * (1.0 - buf[y0:y1, x0:x1, 3]), 0.0, 1.0)


def draw_stroke_arc(buf: np.ndarray, pts: List[Tuple[float, float]], thickness: float,
                    color: Tuple[float, float, float, float], soft: float = 1.2) -> None:
    """绘制平滑抗锯齿折线/弧线（用于眉眼、睫毛、微笑嘴型）。"""
    h, w, _ = buf.shape
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    pad = int(thickness + soft + 4)
    x0 = max(0, int(min(xs)) - pad)
    x1 = min(w, int(max(xs)) + pad + 1)
    y0 = max(0, int(min(ys)) - pad)
    y1 = min(h, int(max(ys)) + pad + 1)
    if x0 >= x1 or y0 >= y1:
        return
    yy, xx = np.mgrid[y0:y1, x0:x1].astype(np.float32)
    min_d2 = np.full(xx.shape, 1e9, dtype=np.float32)
    for i in range(len(pts) - 1):
        ax, ay = pts[i]
        bx, by = pts[i + 1]
        vx, vy = bx - ax, by - ay
        l2 = vx * vx + vy * vy + 1e-6
        t = np.clip(((xx - ax) * vx + (yy - ay) * vy) / l2, 0.0, 1.0)
        px = ax + t * vx
        py = ay + t * vy
        d2 = (xx - px) ** 2 + (yy - py) ** 2
        min_d2 = np.minimum(min_d2, d2)
    d = np.sqrt(min_d2)
    alpha = np.clip((thickness * 0.5 + soft * 0.5 - d) / max(soft, 0.5), 0.0, 1.0) * color[3]
    a = alpha[..., None]
    col = np.array(color[:3], dtype=np.float32)[None, None, :]
    buf[y0:y1, x0:x1, :3] = buf[y0:y1, x0:x1, :3] * (1.0 - a) + col * a
    buf[y0:y1, x0:x1, 3] = np.clip(buf[y0:y1, x0:x1, 3] + alpha * (1.0 - buf[y0:y1, x0:x1, 3]), 0.0, 1.0)


def generate_face_atlas(out_path: Path) -> None:
    """绘制 1024x1024 (2x2 表情图集)：严格还原《一裙又一裙》杏橙发少女的茶褐椭圆眼与得意浅笑！
    Cell (0,0) top-left    : Normal Smug Smile (招牌得意浅笑)
    Cell (1,0) top-right   : Blink (轻柔眨眼)
    Cell (0,1) bottom-left : Happy ^ ^ (换装转圈开心笑)
    Cell (1,1) bottom-right: Surprised O (点击惊喜)
    """
    S = 1024
    C = 512
    skin = (1.00, 0.905, 0.855, 1.0)
    buf = np.zeros((S, S, 4), dtype=np.float32)
    buf[..., :3] = skin[:3]
    buf[..., 3] = 1.0

    ink = (0.27, 0.14, 0.16, 1.0)         # 可可棕描边
    iris_dark = (0.31, 0.16, 0.11, 1.0)   # 茶褐深瞳
    iris_mid = (0.50, 0.28, 0.18, 1.0)    # 暖茶褐中调
    iris_light = (0.78, 0.52, 0.30, 1.0)  # 瞳孔底部琥珀高光
    blush_col = (0.98, 0.62, 0.56, 0.42)  # 水蜜桃柔腮红
    blush_line = (0.92, 0.46, 0.44, 0.50) # 腮红小斜线
    brow_col = (0.72, 0.42, 0.22, 0.95)   # 杏橙眉

    for idx, (gx, gy, mode) in enumerate([
        (0, 0, "smug"),
        (1, 0, "blink"),
        (0, 1, "happy"),
        (1, 1, "surprised"),
    ]):
        ox, oy = gx * C, gy * C
        cx, cy = ox + C * 0.5, oy + C * 0.54

        # 1. 两侧水蜜桃腮红 + 可爱斜线
        for side in (-1.0, 1.0):
            bx = cx + side * 108.0
            by = cy + 44.0
            fill_ellipse(buf, bx, by, 54.0, 30.0, blush_col, soft=24.0)
            for k in (-1, 0, 1):
                sx = bx + k * 14.0
                draw_stroke_arc(buf, [(sx - 4, by + 6), (sx + 4, by - 7)], 3.2, blush_line, soft=1.5)

        # 2. 眉毛（细巧微扬，还原得意神态）
        for side in (-1.0, 1.0):
            pts = []
            for t in np.linspace(0.0, 1.0, 10):
                px = cx + side * (50.0 + t * 54.0)
                if mode == "happy":
                    py = cy - 78.0 - math.sin(t * math.pi) * 10.0
                elif mode == "surprised":
                    py = cy - 92.0 - math.sin(t * math.pi) * 12.0
                else:
                    py = cy - 72.0 - t * 9.0 + math.sin(t * math.pi) * 4.0
                pts.append((px, py))
            draw_stroke_arc(buf, pts, 6.5, brow_col, soft=1.4)

        # 3. 眼睛
        for side in (-1.0, 1.0):
            ex = cx + side * 86.0
            ey = cy - 6.0
            if mode == "blink":
                pts = [(ex + (t - 0.5) * 76.0, ey + 10.0 + math.cos((t - 0.5) * math.pi) * 10.0)
                       for t in np.linspace(0.0, 1.0, 14)]
                draw_stroke_arc(buf, pts, 9.0, ink, soft=1.4)
            elif mode == "happy":
                pts = [(ex + (t - 0.5) * 74.0, ey + 8.0 - math.cos((t - 0.5) * math.pi) * 24.0)
                       for t in np.linspace(0.0, 1.0, 16)]
                draw_stroke_arc(buf, pts, 10.5, ink, soft=1.4)
            else:
                # 眼白
                ey_h = 34.0 if mode == "smug" else 42.0
                fill_ellipse(buf, ex, ey + 4.0, 42.0, ey_h, (1.0, 0.995, 0.99, 1.0), soft=2.0)
                # 虹膜（椭圆茶褐瞳）
                ix = ex - side * 2.0
                iy = ey + (5.0 if mode == "smug" else 2.0)
                fill_ellipse(buf, ix, iy, 28.0, 31.0 if mode == "smug" else 35.0, iris_dark, soft=1.8)
                fill_ellipse(buf, ix, iy + 5.0, 22.0, 23.0, iris_mid, soft=2.0)
                # 琥珀底光月牙
                fill_ellipse(buf, ix, iy + 15.0, 15.0, 9.0, iris_light, soft=3.0)
                # 深瞳仁
                fill_ellipse(buf, ix, iy - 1.0, 11.0, 13.0, (0.18, 0.08, 0.06, 1.0), soft=1.5)
                # 眼眸高光（大圆 + 小点）
                fill_ellipse(buf, ix - 11.0, iy - 10.0, 8.5, 8.5, (1.0, 1.0, 1.0, 0.96), soft=1.2)
                fill_ellipse(buf, ix + 11.0, iy + 11.0, 4.2, 4.2, (1.0, 1.0, 1.0, 0.85), soft=1.0)
                # 半眯上眼睑遮罩（打造 head_apricot 标志性“得意浅笑”微眯感！）
                if mode == "smug":
                    fill_ellipse(buf, ex, ey - 36.0, 56.0, 24.0, skin, soft=1.8)
                    lid_pts = [
                        (ex - side * 44.0, ey - 10.0),
                        (ex - side * 12.0, ey - 16.0),
                        (ex + side * 24.0, ey - 16.0),
                        (ex + side * 48.0, ey - 20.0),
                    ]
                    draw_stroke_arc(buf, lid_pts, 11.5, ink, soft=1.4)
                    # 下眼线轻描
                    low_pts = [(ex - 26.0, ey + 34.0), (ex, ey + 38.0), (ex + 26.0, ey + 34.0)]
                    draw_stroke_arc(buf, low_pts, 3.8, (0.38, 0.22, 0.22, 0.65), soft=1.3)
                else:
                    lid_pts = [(ex + (t - 0.5) * 86.0, ey - 24.0 - math.sin(t * math.pi) * 14.0)
                               for t in np.linspace(0.0, 1.0, 14)]
                    draw_stroke_arc(buf, lid_pts, 10.5, ink, soft=1.4)

        # 4. 迷你小鼻点
        fill_ellipse(buf, cx, cy + 28.0, 3.5, 2.5, (0.86, 0.62, 0.56, 0.55), soft=1.5)

        # 5. 嘴型
        my = cy + 66.0
        if mode == "surprised":
            fill_ellipse(buf, cx, my + 4.0, 14.0, 17.0, (0.92, 0.44, 0.48, 1.0), soft=1.5)
            pts = [(cx + math.cos(a) * 14.5, my + 4.0 + math.sin(a) * 17.5)
                   for a in np.linspace(0, math.tau, 24)]
            draw_stroke_arc(buf, pts, 5.2, ink, soft=1.2)
        elif mode == "happy":
            # 张嘴开心甜笑
            fill_ellipse(buf, cx, my + 6.0, 24.0, 18.0, (0.94, 0.45, 0.50, 1.0), soft=1.4)
            fill_ellipse(buf, cx, my - 6.0, 30.0, 12.0, skin, soft=1.4)
            pts = [(cx + (t - 0.5) * 54.0, my + 1.0 + math.sin(t * math.pi) * 14.0)
                   for t in np.linspace(0.0, 1.0, 14)]
            draw_stroke_arc(buf, pts, 5.8, ink, soft=1.2)
        else:
            # 招牌得意闭嘴浅笑
            pts = [(cx + (t - 0.5) * 58.0, my + math.sin(t * math.pi) * 15.0 - (t * 4.0))
                   for t in np.linspace(0.0, 1.0, 16)]
            draw_stroke_arc(buf, pts, 5.8, ink, soft=1.2)

    save_rgba_png(buf, out_path)


def generate_body_skin_texture(out_path: Path) -> None:
    """512x512 素体/袜子/鞋子色区图（UV V轴分区：上部肤色，中下白袜，底部鞋面）。"""
    S = 512
    buf = np.zeros((S, S, 4), dtype=np.float32)
    buf[..., 3] = 1.0
    # 0.0..0.55 肤色（柔和牛奶蜜桃肌 + 微微膝盖/指尖暖红）
    buf[: int(S * 0.58), :, :3] = (1.00, 0.905, 0.855)
    # 0.58..0.78 白色中筒袜（带一条暖奶油粉细条纹，百搭所有色系连衣裙）
    y_sock0, y_sock1 = int(S * 0.58), int(S * 0.78)
    buf[y_sock0:y_sock1, :, :3] = (0.99, 0.985, 0.99)
    buf[y_sock0 + 10 : y_sock0 + 22, :, :3] = (0.94, 0.74, 0.76)
    # 0.78..1.00 百搭可可莓果玛丽珍小皮鞋（适配泳池蓝/粉格/黑丝绒/奶油白全系裙装）
    y_shoe = int(S * 0.78)
    buf[y_shoe : int(S * 0.93), :, :3] = (0.56, 0.34, 0.34)
    buf[int(S * 0.93) :, :, :3] = (0.30, 0.18, 0.19)
    save_rgba_png(buf, out_path)


def generate_dress_texture(out_path: Path, kind: str) -> None:
    """生成 512x512 规整 UV 裙子贴图（统一规范：所有母版裙共享同一 UV 语义分区！）：
       - V in [0.00, 0.55] (图下方): 裙摆外层 (U: 0..1 环绕一周, V: 0=底边 -> 0.55=腰线)
       - V in [0.55, 0.78] (图中上): 上衣身 & 泡泡袖
       - V in [0.78, 0.88] : 里层衬裙 / 荷叶底边 / 袖口
       - V in [0.88, 0.94] : 领子 (水手领 / 娃娃领)
       - V in [0.94, 1.00] : 胸结 / 腰间大蝴蝶结
    注意：数组 row=0 是图像顶部 (V=1.0), row=S-1 是图像底部 (V=0.0)。
    """
    S = 512
    buf = np.zeros((S, S, 4), dtype=np.float32)
    buf[..., 3] = 1.0

    def y_of_v(v: float) -> int:
        return int(round((1.0 - v) * S))

    def fill_v(v0: float, v1: float, rgb: Tuple[float, float, float]) -> None:
        r0, r1 = min(y_of_v(v1), S), min(y_of_v(v0), S)
        buf[max(0, r0) : max(0, r1), :, :3] = rgb

    if kind == "teal_sailor":
        fill_v(0.00, 0.78, (0.44, 0.82, 0.79))        # 泳池水蓝主裙身
        fill_v(0.00, 0.055, (0.98, 0.97, 0.94))       # 裙摆下缘细白线装饰
        fill_v(0.78, 0.88, (0.24, 0.62, 0.62))        # 深泳池蓝双层里裙 + 白袖口区分
        fill_v(0.84, 0.88, (0.98, 0.97, 0.95))        # 白袖口
        fill_v(0.88, 0.94, (0.98, 0.97, 0.94))        # 奶白水手领
        fill_v(0.892, 0.908, (0.38, 0.76, 0.74))      # 水手领青蓝双杠
        fill_v(0.94, 1.00, (0.97, 0.57, 0.65))        # 水蜜桃粉胸结
    elif kind == "pink_gingham":
        # 草莓牛奶大方格裙
        yy, xx = np.mgrid[0:S, 0:S]
        cx = (xx // 42) % 2
        cy = (yy // 42) % 2
        gingham = np.zeros((S, S, 3), dtype=np.float32)
        c_white = np.array([1.00, 0.97, 0.97], dtype=np.float32)
        c_pink = np.array([0.97, 0.66, 0.74], dtype=np.float32)
        c_deep = np.array([0.93, 0.48, 0.60], dtype=np.float32)
        gingham[(cx == 0) & (cy == 0)] = c_white
        gingham[(cx != cy)] = c_pink
        gingham[(cx == 1) & (cy == 1)] = c_deep
        r_skirt_top = y_of_v(0.78)
        buf[r_skirt_top:, :, :3] = gingham[r_skirt_top:, :, :]
        fill_v(0.78, 0.88, (1.00, 0.96, 0.95))        # 奶油蓬蓬内衬
        fill_v(0.88, 0.94, (1.00, 0.96, 0.92))        # 奶油娃娃领
        fill_v(0.94, 1.00, (0.94, 0.36, 0.52))        # 树莓粉蝴蝶结
    elif kind == "strawberry":
        fill_v(0.00, 0.78, (0.99, 0.74, 0.80))        # 草莓牛奶粉
        # 俏皮小草莓圆点印花
        for row in range(6):
            for col in range(10):
                px = (col + (0.5 if row % 2 else 0.0)) * (S / 10.0)
                py = y_of_v(0.06 + row * 0.09)
                fill_ellipse(buf, px, py, 9.0, 10.0, (0.94, 0.30, 0.44, 0.95), soft=1.2)
                fill_ellipse(buf, px, py - 9.0, 6.0, 3.5, (0.42, 0.78, 0.46, 0.95), soft=1.0)
        fill_v(0.78, 0.88, (1.00, 0.95, 0.90))        # 奶油衬裙与袖口
        fill_v(0.88, 0.94, (1.00, 0.96, 0.92))        # 奶油领
        fill_v(0.94, 1.00, (0.90, 0.24, 0.38))        # 草莓红大蝴蝶结
    elif kind == "black_ribbon":
        fill_v(0.00, 0.78, (0.21, 0.20, 0.24))        # 高级曜石炭黑
        fill_v(0.00, 0.045, (0.98, 0.93, 0.82))       # 细香草奶油底边
        fill_v(0.78, 0.88, (0.97, 0.92, 0.82))        # 香草奶油里裙
        fill_v(0.88, 0.94, (0.98, 0.94, 0.85))        # 香草领边
        fill_v(0.94, 1.00, (0.99, 0.93, 0.80))        # 招牌奶油大蝴蝶结
    elif kind == "lemon_print":
        fill_v(0.00, 0.78, (0.99, 0.89, 0.46))        # 明快柠檬黄
        # 正面三颗温暖焦糖橘圆扣（位于 U=0.5 附近，即前正中）
        for k in range(3):
            fill_ellipse(buf, S * 0.50, y_of_v(0.56 + k * 0.075), 11.0, 11.0, (0.92, 0.55, 0.28, 1.0), soft=1.2)
            fill_ellipse(buf, S * 0.50 - 3, y_of_v(0.56 + k * 0.075) - 3, 3.2, 3.2, (1.0, 0.86, 0.65, 0.9), soft=0.8)
        fill_v(0.78, 0.88, (1.00, 0.97, 0.88))        # 奶油内衬
        fill_v(0.88, 0.94, (0.99, 0.96, 0.86))        # 奶白圆领
        fill_v(0.94, 1.00, (0.90, 0.58, 0.34))        # 焦糖橘蝴蝶结
    elif kind == "orange_slice":
        fill_v(0.00, 0.78, (0.96, 0.58, 0.28))        # 熟橘子暖橙
        fill_v(0.00, 0.05, (0.99, 0.93, 0.80))        # 奶油下摆滚边
        fill_v(0.78, 0.88, (0.99, 0.93, 0.82))        # 奶油内衬
        fill_v(0.88, 0.94, (0.99, 0.94, 0.84))        # 奶油彼得潘领
        fill_v(0.94, 1.00, (0.99, 0.94, 0.82))        # 奶油蝴蝶结
    elif kind == "ivory_lace":
        fill_v(0.00, 0.78, (0.99, 0.985, 0.968))      # 纯净象牙奶油白主裙身
        fill_v(0.00, 0.048, (0.95, 0.88, 0.73))       # 浅香槟花边底边
        fill_v(0.78, 0.88, (0.96, 0.91, 0.80))        # 暖香槟内衬
        fill_v(0.88, 0.94, (0.96, 0.88, 0.72))        # 暖奶油彼得潘娃娃领
        fill_v(0.94, 1.00, (0.87, 0.62, 0.39))        # 焦糖金圆扣与背部缎带色
    else:
        fill_v(0.00, 1.00, (0.96, 0.68, 0.78))

    # 在腰线加一条柔和暗色压边增强立体分界
    r_w0, r_w1 = y_of_v(0.56), y_of_v(0.54)
    buf[r_w0:r_w1, :, :3] *= 0.88

    save_rgba_png(buf, out_path)


def generate_hair_texture(out_path: Path, base_rgb: Tuple[float, float, float],
                          hi_rgb: Tuple[float, float, float], clip_style: str = "polka") -> None:
    """512x512 动漫赛璐璐发丝纹理（含柔和天使光环高光带 + V>0.86 发夹专区）。"""
    S = 512
    buf = np.zeros((S, S, 4), dtype=np.float32)
    buf[..., 3] = 1.0
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    v = 1.0 - yy / S
    u = xx / S
    # 垂直发丝微明暗条纹 + 顶部微微暖亮渐变
    strand = 0.96 + 0.045 * np.sin(u * math.tau * 26.0) + 0.025 * np.sin(u * math.tau * 53.0 + 1.1)
    grad = (0.90 + 0.14 * np.clip(v / 0.85, 0.0, 1.0))[..., None]
    col = np.array(base_rgb, dtype=np.float32)[None, None, :] * strand[..., None] * grad
    # 天使光环高光（V 约 0.56..0.64）
    halo = np.exp(-((v - 0.60) / 0.045) ** 2) * (0.55 + 0.45 * np.sin(u * math.tau * 10.0) ** 2)
    hi = np.array(hi_rgb, dtype=np.float32)[None, None, :]
    col = col * (1.0 - halo[..., None] * 0.45) + hi * (halo[..., None] * 0.45)
    buf[..., :3] = np.clip(col, 0.0, 1.0)

    # 顶部 V in [0.86, 1.00] 给发夹/发饰专区
    r_clip = int((1.0 - 0.86) * S)
    if clip_style == "polka":
        buf[:r_clip, :, :3] = (1.00, 0.96, 0.88)
        for row in range(3):
            for col_i in range(14):
                px = (col_i + (0.5 if row % 2 else 0.0)) * (S / 14.0)
                py = 14.0 + row * 22.0
                fill_ellipse(buf, px, py, 6.0, 6.0, (0.90, 0.64, 0.34, 0.95), soft=1.0)
    else:
        buf[:r_clip, :, :3] = (0.98, 0.66, 0.74)

    save_rgba_png(buf, out_path)


def generate_wing_texture(out_path: Path, inner_rgb: Tuple[float, float, float],
                          outer_rgb: Tuple[float, float, float], vein_rgb: Tuple[float, float, float]) -> None:
    """512x512 梦幻蝴蝶仙翼渐变纹理（含金色叶脉纹与星点闪烁，V>0.85 为金边框脉络专区）。"""
    S = 512
    buf = np.zeros((S, S, 4), dtype=np.float32)
    buf[..., 3] = 1.0
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    u = xx / S
    v = 1.0 - yy / S
    t = np.clip(u * 0.75 + (1.0 - v) * 0.25, 0.0, 1.0)[..., None]
    c_in = np.array(inner_rgb, dtype=np.float32)[None, None, :]
    c_out = np.array(outer_rgb, dtype=np.float32)[None, None, :]
    buf[..., :3] = c_in * (1.0 - t) + c_out * t

    # 绘制优雅的蝴蝶翅脉弧线
    for k in range(5):
        pts = [(12.0, S * 0.52)]
        for s in np.linspace(0.15, 0.95, 10):
            px = 12.0 + s * (S - 36.0)
            py = S * (0.52 - 0.38 * (k / 4.0 - 0.32) * (s ** 0.85))
            pts.append((px, py))
        draw_stroke_arc(buf, pts, 7.5, (*vein_rgb, 0.92), soft=1.6)

    # 闪烁星点
    rng = np.random.default_rng(42)
    for _ in range(36):
        sx = float(rng.uniform(40, S - 40))
        sy = float(rng.uniform(90, S - 40))
        r = float(rng.uniform(3.0, 6.5))
        fill_ellipse(buf, sx, sy, r, r, (1.0, 1.0, 1.0, 0.90), soft=1.8)

    # V > 0.86 金色外边框专区
    r_vein = int((1.0 - 0.86) * S)
    buf[:r_vein, :, :3] = vein_rgb
    save_rgba_png(buf, out_path)


# =====================================================================
# 2. 几何辅助工具（Subsurf 雕塑化 + 球面法线 + 统一骨架创建）
# =====================================================================
def new_mesh_obj(name: str, bm: bmesh.types.BMesh) -> bpy.types.Object:
    mesh = bpy.data.meshes.new(name)
    bm.normal_update()
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def set_uv_box_or_custom(obj: bpy.types.Object, uv_fn) -> None:
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            v = verts[mesh.loops[li].vertex_index]
            u, vv = uv_fn(v.co, v.normal)
            uv_layer[li].uv = (u, vv)


def set_vertex_color_alpha(obj: bpy.types.Object, alpha_fn) -> None:
    """将描边粗细权重写入顶点色 Alpha（与 MoriComicToon / DressComicToon 完全对齐）。"""
    mesh = obj.data
    if not mesh.color_attributes:
        mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    col_attr = mesh.color_attributes.active_color.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            v = verts[mesh.loops[li].vertex_index]
            a = float(np.clip(alpha_fn(v.co, v.normal), 0.0, 1.0))
            col_attr[li].color = (1.0, 1.0, 1.0, a)


def apply_subsurf_and_smooth(obj: bpy.types.Object, levels: int = 2) -> None:
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    if levels > 0:
        mod = obj.modifiers.new("Subsurf", "SUBSURF")
        mod.levels = levels
        mod.render_levels = levels
        bpy.ops.object.modifier_apply(modifier=mod.name)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))


def bake_spherical_normals(obj: bpy.types.Object, center: Tuple[float, float, float]) -> None:
    """将平滑球面法线烘焙进头部网格，消除卡通脸部的丑陋 3D 鼻梁/眼窝硬影。"""
    mesh = obj.data
    c = mathutils.Vector(center)
    loop_normals = []
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            v = mesh.vertices[mesh.loops[li].vertex_index]
            n = (v.co - c)
            n.y *= 1.15  # 稍微强化正面朝向柔化阴影过渡
            if n.length < 1e-5:
                n = mathutils.Vector((0, -1, 0))
            else:
                n.normalize()
            loop_normals.append(tuple(n))
    mesh.normals_split_custom_set(loop_normals)


def assign_material(obj: bpy.types.Object, mat_name: str, tex_path: Path | None = None,
                    base_color=(1.0, 1.0, 1.0, 1.0)) -> bpy.types.Material:
    mat = bpy.data.materials.get(mat_name) or bpy.data.materials.new(mat_name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.12
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    if tex_path is not None and tex_path.exists():
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(str(tex_path), check_existing=True)
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        bsdf.inputs["Base Color"].default_value = base_color
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


# =====================================================================
# 3. 共享 20 骨标准骨架（所有换装网格 100% 绑定此骨架）
# =====================================================================
BONE_SPECS = [
    # (name, parent, head, tail) — 角色面向 -Y，+Z 为上，身高 1.50m
    ("Root",       None,         (0.00,  0.00, 0.00), (0.00,  0.00, 0.14)),
    ("Pelvis",     "Root",       (0.00,  0.00, 0.50), (0.00,  0.00, 0.62)),
    ("Spine",      "Pelvis",     (0.00,  0.00, 0.62), (0.00,  0.00, 0.74)),
    ("Chest",      "Spine",      (0.00,  0.00, 0.74), (0.00,  0.00, 0.87)),
    ("Neck",       "Chest",      (0.00,  0.00, 0.87), (0.00,  0.00, 0.94)),
    ("Head",       "Neck",       (0.00,  0.00, 0.94), (0.00,  0.00, 1.44)),

    # 手臂（柔和自然下垂的 Q 版可爱站姿，贴近裙侧不僵硬）
    ("Shoulder.L", "Chest",      ( 0.05, 0.00, 0.82), ( 0.135, 0.00, 0.805)),
    ("UpperArm.L", "Shoulder.L", ( 0.135, 0.00, 0.805), ( 0.235, 0.01, 0.645)),
    ("LowerArm.L", "UpperArm.L", ( 0.235, 0.01, 0.645), ( 0.315, -0.025, 0.485)),
    ("Hand.L",     "LowerArm.L", ( 0.315, -0.025, 0.485), ( 0.355, -0.035, 0.425)),

    ("Shoulder.R", "Chest",      (-0.05, 0.00, 0.82), (-0.135, 0.00, 0.805)),
    ("UpperArm.R", "Shoulder.R", (-0.135, 0.00, 0.805), (-0.235, 0.01, 0.645)),
    ("LowerArm.R", "UpperArm.R", (-0.235, 0.01, 0.645), (-0.315, -0.025, 0.485)),
    ("Hand.R",     "LowerArm.R", (-0.315, -0.025, 0.485), (-0.355, -0.035, 0.425)),

    # 双腿
    ("Thigh.L",    "Pelvis",     ( 0.088, 0.00, 0.50), ( 0.092, 0.00, 0.27)),
    ("Shin.L",     "Thigh.L",    ( 0.092, 0.00, 0.27), ( 0.094, 0.00, 0.06)),
    ("Foot.L",     "Shin.L",     ( 0.094, 0.00, 0.06), ( 0.094, -0.10, 0.02)),

    ("Thigh.R",    "Pelvis",     (-0.088, 0.00, 0.50), (-0.092, 0.00, 0.27)),
    ("Shin.R",     "Thigh.R",    (-0.092, 0.00, 0.27), (-0.094, 0.00, 0.06)),
    ("Foot.R",     "Shin.R",     (-0.094, 0.00, 0.06), (-0.094, -0.10, 0.02)),

    # 4 根裙摆弹簧骨（运行时程序化微晃 & 转圈飞扬）
    ("Skirt.F",    "Pelvis",     ( 0.00, -0.10, 0.63), ( 0.00, -0.25, 0.30)),
    ("Skirt.B",    "Pelvis",     ( 0.00,  0.10, 0.63), ( 0.00,  0.25, 0.30)),
    ("Skirt.L",    "Pelvis",     ( 0.11,  0.00, 0.63), ( 0.26,  0.00, 0.30)),
    ("Skirt.R",    "Pelvis",     (-0.11,  0.00, 0.63), (-0.26,  0.00, 0.30)),

    # 长发动态骨 & 翅膀扇动骨
    ("HairBack.1", "Head",       ( 0.00,  0.22, 1.06), ( 0.00,  0.24, 0.80)),
    ("HairBack.2", "HairBack.1", ( 0.00,  0.24, 0.80), ( 0.00,  0.26, 0.54)),
    ("Wing.L",     "Chest",      ( 0.04,  0.11, 0.78), ( 0.42,  0.24, 0.92)),
    ("Wing.R",     "Chest",      (-0.04,  0.11, 0.78), (-0.42,  0.24, 0.92)),
]


def create_hero_armature(name: str = "HeroRig") -> bpy.types.Object:
    arm_data = bpy.data.armatures.new(name)
    arm_obj = bpy.data.objects.new(name, arm_data)
    bpy.context.collection.objects.link(arm_obj)
    bpy.context.view_layer.objects.active = arm_obj
    bpy.ops.object.mode_set(mode="EDIT")
    eb = arm_data.edit_bones
    created: Dict[str, bpy.types.EditBone] = {}
    for bname, pname, head, tail in BONE_SPECS:
        b = eb.new(bname)
        b.head = mathutils.Vector(head)
        b.tail = mathutils.Vector(tail)
        if pname and pname in created:
            b.parent = created[pname]
        created[bname] = b
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm_obj


def bind_rigid_bone(obj: bpy.types.Object, arm_obj: bpy.types.Object, bone_name: str) -> None:
    obj.vertex_groups.clear()
    vg = obj.vertex_groups.new(name=bone_name)
    vg.add([v.index for v in obj.data.vertices], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj


def add_capsule_limb(bm: bmesh.types.BMesh, p0: Tuple[float, float, float], p1: Tuple[float, float, float],
                     r0: float, r1: float, segs: int = 16, rings: int = 8) -> None:
    """光滑胶囊段（两端半球封口，关节处零尖角）。"""
    v0 = mathutils.Vector(p0)
    v1 = mathutils.Vector(p1)
    axis = v1 - v0
    length = axis.length
    if length < 1e-5:
        return
    z_dir = axis.normalized()
    quat = mathutils.Vector((0, 0, 1)).rotation_difference(z_dir)
    rot_m = quat.to_matrix().to_4x4()

    ring_verts: List[List[bmesh.types.BMVert]] = []
    # 构建从底部封口到顶部封口的平滑截面环
    profile = []
    # 下端帽
    for k in range(1, 4):
        ang = -math.pi * 0.5 + (k / 4.0) * math.pi * 0.5
        profile.append((r0 * math.sin(ang), r0 * math.cos(ang)))
    # 柱身
    for k in range(rings + 1):
        t = k / float(rings)
        profile.append((t * length, r0 * (1.0 - t) + r1 * t))
    # 上端帽
    for k in range(1, 4):
        ang = (k / 4.0) * math.pi * 0.5
        profile.append((length + r1 * math.sin(ang), r1 * math.cos(ang)))

    bot_v = bm.verts.new(v0 + (rot_m @ mathutils.Vector((0, 0, -r0))))
    top_v = bm.verts.new(v0 + (rot_m @ mathutils.Vector((0, 0, length + r1))))
    for z_off, rad in profile:
        rv = []
        for s in range(segs):
            a = (s / float(segs)) * math.tau
            p = v0 + (rot_m @ mathutils.Vector((math.cos(a) * rad, math.sin(a) * rad, z_off)))
            rv.append(bm.verts.new(p))
        ring_verts.append(rv)

    for s in range(segs):
        ns = (s + 1) % segs
        bm.faces.new((bot_v, ring_verts[0][ns], ring_verts[0][s]))
        bm.faces.new((top_v, ring_verts[-1][s], ring_verts[-1][ns]))
    for i in range(len(ring_verts) - 1):
        rA, rB = ring_verts[i], ring_verts[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rA[s], rA[ns], rB[ns], rB[s]))


# =====================================================================
# 4. 构建 Q 版素体（Head_Face / Body_Limbs / Torso_Inner）
# =====================================================================
def build_chibi_head(arm_obj: bpy.types.Object, face_tex: Path) -> bpy.types.Object:
    """Q版日系大头（圆润脸颊 + 柔和尖下巴 + 可爱双耳 + 球面法线 + 2x2 表情 UV）。"""
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=32, v_segments=22, radius=1.0)
    for v in bm.verts:
        x, y, z = v.co.x, v.co.y, v.co.z
        # 塑造柔和 Q 版鹅蛋脸（微宽脸颊，下方收窄，前脸略扁平利于贴脸）
        rx = 0.275
        ry = 0.252
        rz = 0.262
        if z < 0.0:
            chin_t = abs(z)
            # 脸颊在 z=-0.25 附近略饱满，下巴在 z=-1 收尖
            cheek_bulge = 1.0 + 0.08 * math.sin(chin_t * math.pi) - 0.16 * (chin_t ** 2.2)
            rx *= cheek_bulge
            ry *= (1.0 - 0.12 * (chin_t ** 1.8))
        if y < 0.0:
            # 前脸微收平，贴图不变形
            ry *= 0.94
        v.co = mathutils.Vector((x * rx, y * ry, z * rz + 1.18))

    # 双耳
    for side in (-1.0, 1.0):
        mat_e = (
            mathutils.Matrix.Translation((side * 0.268, 0.015, 1.13))
            @ mathutils.Matrix.Diagonal((0.045, 0.036, 0.062, 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1.0, matrix=mat_e)

    obj = new_mesh_obj("ChibiHead", bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # 正面人脸区域映射到 2x2 表情图集的左上格 (U in [0..0.5], V in [0.5..1.0])；
    # 背面/侧面统一采样角落纯肤色像素 (0.04, 0.96)
    def head_uv(co: mathutils.Vector, n: mathutils.Vector) -> Tuple[float, float]:
        if co.y < -0.03 and abs(co.x) < 0.24 and 0.93 < co.z < 1.38:
            # 映射到 cell (0,0): u in [0.02..0.48], v in [0.52..0.98]
            u_local = 0.5 + (co.x / 0.265) * 0.46
            v_local = 0.5 + ((co.z - 1.16) / 0.265) * 0.46
            return (float(np.clip(u_local, 0.04, 0.96)) * 0.5,
                    0.5 + float(np.clip(v_local, 0.04, 0.96)) * 0.5)
        return (0.03, 0.97)

    set_uv_box_or_custom(obj, head_uv)
    # 脸部描边精细一点，避免太粗显脏
    set_vertex_color_alpha(obj, lambda co, n: 0.45)
    bake_spherical_normals(obj, (0.0, 0.01, 1.17))
    assign_material(obj, "Mat_ChibiFace", face_tex)
    bind_rigid_bone(obj, arm_obj, "Head")
    return obj


def build_chibi_limbs_and_shoes(arm_obj: bpy.types.Object, skin_tex: Path) -> bpy.types.Object:
    """颈部 + 完整四肢 + 小手 + 白袜 + 玛丽珍小鞋（穿连衣裙时常驻可见）。"""
    bm = bmesh.new()
    # 脖子
    add_capsule_limb(bm, (0, 0, 0.84), (0, 0, 0.97), 0.056, 0.052, segs=16, rings=4)

    for side in (-1.0, 1.0):
        # 上臂 + 前臂 + 圆润Q版小手（自然垂于裙摆两侧）
        add_capsule_limb(bm, (side * 0.130, 0.00, 0.805), (side * 0.235, 0.01, 0.645), 0.048, 0.040, segs=16, rings=5)
        add_capsule_limb(bm, (side * 0.235, 0.01, 0.645), (side * 0.315, -0.025, 0.485), 0.039, 0.032, segs=16, rings=5)
        # Q版圆萌小手
        hm = (
            mathutils.Matrix.Translation((side * 0.340, -0.032, 0.450))
            @ mathutils.Matrix.Rotation(math.radians(-side * 26), 4, "Y")
            @ mathutils.Matrix.Diagonal((0.038, 0.028, 0.046, 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=10, radius=1.0, matrix=hm)

        # 大腿 + 小腿（微内八可爱站姿）
        add_capsule_limb(bm, (side * 0.088, 0.00, 0.50), (side * 0.092, 0.00, 0.27), 0.068, 0.052, segs=16, rings=6)
        add_capsule_limb(bm, (side * 0.092, 0.00, 0.27), (side * 0.094, 0.00, 0.07), 0.050, 0.042, segs=16, rings=6)

        # 玛丽珍小皮鞋（饱满圆头 + 鞋底）
        sm = (
            mathutils.Matrix.Translation((side * 0.094, -0.036, 0.044))
            @ mathutils.Matrix.Diagonal((0.060, 0.098, 0.044, 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=10, radius=1.0, matrix=sm)

    # 脚底压平确保站在 Z=0.00
    for v in bm.verts:
        if v.co.z < 0.002:
            v.co.z = 0.0

    obj = new_mesh_obj("ChibiLimbs", bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    def limb_uv(co: mathutils.Vector, n: mathutils.Vector) -> Tuple[float, float]:
        if co.z < 0.018:
            return (0.5, 0.03)  # 鞋底
        if co.z < 0.086:
            return (0.5, 0.14)  # 玛丽珍鞋面
        if co.z < 0.185 and abs(co.x) < 0.18:
            # 白色中筒袜（Z=0.175 处恰好压到袜口青色细条）
            t = (co.z - 0.086) / (0.185 - 0.086)
            return (0.5, 0.24 + t * 0.17)
        return (0.5, 0.72)      # 柔和蜜桃肤色

    set_uv_box_or_custom(obj, limb_uv)
    set_vertex_color_alpha(obj, lambda co, n: 0.60 if co.z < 0.10 else 0.42)
    assign_material(obj, "Mat_ChibiBody", skin_tex)

    # 精确分肢权重（无交叉拉伸、无反向折膝）
    bone_map: Dict[str, List[Tuple[int, float]]] = {}
    for v in obj.data.vertices:
        x, y, z = v.co.x, v.co.y, v.co.z
        side_s = ".L" if x >= 0 else ".R"
        if z > 0.85 and abs(x) < 0.10:
            w = [("Neck", 0.65), ("Head", 0.35)] if z > 0.91 else [("Chest", 0.5), ("Neck", 0.5)]
        elif z > 0.42 and abs(x) >= 0.10:
            ax = abs(x)
            if ax < 0.155:
                w = [("Chest", 0.35), ("UpperArm" + side_s, 0.65)]
            elif ax < 0.235:
                t = np.clip((ax - 0.19) / 0.06, 0.0, 1.0)
                w = [("UpperArm" + side_s, 1.0 - t * 0.4), ("LowerArm" + side_s, t * 0.4)]
            elif ax < 0.315:
                w = [("LowerArm" + side_s, 1.0)]
            else:
                w = [("Hand" + side_s, 1.0)]
        else:
            if z > 0.29:
                w = [("Thigh" + side_s, 1.0)]
            elif z > 0.25:
                t = (z - 0.25) / 0.04
                w = [("Thigh" + side_s, t), ("Shin" + side_s, 1.0 - t)]
            elif z > 0.085:
                w = [("Shin" + side_s, 1.0)]
            else:
                w = [("Foot" + side_s, 1.0)]
        for bn, wt in w:
            bone_map.setdefault(bn, []).append((v.index, float(wt)))

    obj.vertex_groups.clear()
    for bn, pairs in bone_map.items():
        vg = obj.vertex_groups.new(name=bn)
        for vi, wt in pairs:
            vg.add([vi], wt, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj
    return obj


def build_chibi_torso_inner(arm_obj: bpy.types.Object, skin_tex: Path) -> bpy.types.Object:
    """躯干内衬素体（穿连衣裙时由 PaperDoll3D 自动隐藏，彻底 0% 穿模）。"""
    bm = bmesh.new()
    add_capsule_limb(bm, (0, 0, 0.52), (0, 0, 0.84), 0.115, 0.125, segs=18, rings=6)
    obj = new_mesh_obj("ChibiTorsoInner", bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    set_uv_box_or_custom(obj, lambda co, n: (0.5, 0.72))
    set_vertex_color_alpha(obj, lambda co, n: 0.45)
    assign_material(obj, "Mat_ChibiBody", skin_tex)

    obj.vertex_groups.clear()
    vg_p = obj.vertex_groups.new(name="Pelvis")
    vg_s = obj.vertex_groups.new(name="Spine")
    vg_c = obj.vertex_groups.new(name="Chest")
    for v in obj.data.vertices:
        z = v.co.z
        if z < 0.60:
            vg_p.add([v.index], 1.0, "REPLACE")
        elif z < 0.74:
            vg_s.add([v.index], 1.0, "REPLACE")
        else:
            vg_c.add([v.index], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj
    return obj


# =====================================================================
# 5. 构建 2 套标准 3D 母版裙模（共享 HeroRig，含 4 骨动态裙摆 + 立体领结）
# =====================================================================
def add_sculpted_bow(bm: bmesh.types.BMesh, center: Tuple[float, float, float],
                     scale: float = 1.0, tilt_x_deg: float = -10.0,
                     uv_tag_verts: set | None = None) -> None:
    """精致扁平捏褶日系缎带蝴蝶结（绝不鼓成丸子球）。"""
    cx, cy, cz = center
    rot = mathutils.Matrix.Rotation(math.radians(tilt_x_deg), 4, "X")
    base = mathutils.Matrix.Translation((cx, cy, cz)) @ rot
    before = len(bm.verts)

    # 中心方圆缎带结扣
    m_knot = base @ mathutils.Matrix.Diagonal((0.022 * scale, 0.014 * scale, 0.022 * scale, 1.0))
    bmesh.ops.create_uvsphere(bm, u_segments=12, v_segments=8, radius=1.0, matrix=m_knot)

    # 左右俏丽缎带耳 + 斜垂飘带（贴身微弧）
    for side in (-1.0, 1.0):
        m_loop = (
            base
            @ mathutils.Matrix.Translation((side * 0.048 * scale, 0.008 * scale, 0.004 * scale))
            @ mathutils.Matrix.Rotation(math.radians(side * 10), 4, "Y")
            @ mathutils.Matrix.Rotation(math.radians(-side * 18), 4, "Z")
            @ mathutils.Matrix.Diagonal((0.046 * scale, 0.015 * scale, 0.028 * scale, 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=1.0, matrix=m_loop)
        m_tail = (
            base
            @ mathutils.Matrix.Translation((side * 0.026 * scale, 0.004 * scale, -0.052 * scale))
            @ mathutils.Matrix.Rotation(math.radians(side * 22), 4, "Y")
            @ mathutils.Matrix.Diagonal((0.017 * scale, 0.007 * scale, 0.050 * scale, 1.0))
        )
        bmesh.ops.create_uvsphere(bm, u_segments=10, v_segments=8, radius=1.0, matrix=m_tail)

    bm.verts.ensure_lookup_table()
    if uv_tag_verts is not None:
        for i in range(before, len(bm.verts)):
            uv_tag_verts.add(bm.verts[i])


def build_master_dress(arm_obj: bpy.types.Object, name: str, puff_sleeves: bool,
                       sample_tex: Path) -> bpy.types.Object:
    """构建贴合 HeroRig 的 3D 母版连衣裙，采用与 generate_dress_texture 严格一致的 UV 分区！"""
    bm = bmesh.new()
    segs = 32
    # 标记每个顶点的语义区域，供精确 UV 映射：
    # 0=skirt_outer, 1=bodice/sleeve, 2=inner_petticoat/cuff, 3=collar, 4=bow
    zone_map: Dict[bmesh.types.BMVert, int] = {}

    # 1) 上衣身 + 蓬松 A 字裙摆一体化流畅外廓（14 层环状放样，带优雅百褶波浪）
    # (z, rx, ry, pleat_amp, zone)
    if puff_sleeves:
        # M02：蓬松双层娃娃/水手连衣裙
        rings = [
            (0.865, 0.095, 0.088, 0.000, 1),  # 领口
            (0.835, 0.140, 0.118, 0.000, 1),  # 肩胸上
            (0.760, 0.136, 0.118, 0.000, 1),  # 胸围
            (0.690, 0.124, 0.108, 0.000, 1),  # 腰上
            (0.635, 0.122, 0.106, 0.003, 0),  # 腰线（V=0.55）
            (0.580, 0.175, 0.155, 0.008, 0),
            (0.500, 0.235, 0.212, 0.014, 0),
            (0.415, 0.285, 0.258, 0.019, 0),
            (0.335, 0.320, 0.290, 0.022, 0),  # 外裙摆底边
            (0.320, 0.302, 0.274, 0.016, 0),  # 轻微卷边厚度
        ]
    else:
        # M01：利落无袖 A 字背心裙
        rings = [
            (0.862, 0.092, 0.086, 0.000, 1),
            (0.832, 0.132, 0.114, 0.000, 1),
            (0.755, 0.128, 0.114, 0.000, 1),
            (0.680, 0.134, 0.118, 0.000, 1),
            (0.625, 0.152, 0.136, 0.003, 0),
            (0.540, 0.198, 0.178, 0.007, 0),
            (0.440, 0.248, 0.224, 0.010, 0),
            (0.345, 0.292, 0.264, 0.012, 0),
            (0.332, 0.276, 0.250, 0.008, 0),
        ]

    ring_lists: List[List[bmesh.types.BMVert]] = []
    for z, rx, ry, pamp, zn in rings:
        rv = []
        for s in range(segs):
            # s=0 朝向 -Y（正面），逆时针环绕
            ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
            wave = 1.0 + pamp * math.cos(s * 8.0 * math.tau / segs) / max(rx, 0.1)
            px = math.cos(ang) * rx * wave
            py = math.sin(ang) * ry * wave
            v = bm.verts.new((px, py, z))
            zone_map[v] = zn
            rv.append(v)
        ring_lists.append(rv)

    for i in range(len(ring_lists) - 1):
        rA, rB = ring_lists[i], ring_lists[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))

    # 2) 里层双层荷叶衬裙（M02 优雅探出一圈深色裙摆；M01 彻底缩入内侧绝不穿出黑裙边缘）
    if puff_sleeves:
        petti_rings = [
            (0.450, 0.205, 0.184, 0.000),
            (0.335, 0.275, 0.248, 0.012),
            (0.276, 0.308, 0.278, 0.016),
            (0.270, 0.110, 0.100, 0.000),
        ]
    else:
        petti_rings = [
            (0.440, 0.185, 0.168, 0.000),
            (0.335, 0.252, 0.228, 0.004),
            (0.312, 0.264, 0.240, 0.005),
            (0.308, 0.110, 0.100, 0.000),
        ]
    pr_lists = []
    for z, rx, ry, pamp in petti_rings:
        rv = []
        for s in range(segs):
            ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
            wave = 1.0 + pamp * math.cos(s * 12.0 * math.tau / segs) / max(rx, 0.1)
            v = bm.verts.new((math.cos(ang) * rx * wave, math.sin(ang) * ry * wave, z))
            zone_map[v] = 2
            rv.append(v)
        pr_lists.append(rv)
    for i in range(len(pr_lists) - 1):
        rA, rB = pr_lists[i], pr_lists[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))

    # 3) M02 专属：泡泡短袖 + 白色袖口环（精确贴合自然下垂的上臂）
    if puff_sleeves:
        for side in (-1.0, 1.0):
            before = len(bm.verts)
            m_puff = (
                mathutils.Matrix.Translation((side * 0.172, 0.005, 0.778))
                @ mathutils.Matrix.Rotation(math.radians(-side * 28), 4, "Y")
                @ mathutils.Matrix.Diagonal((0.078, 0.078, 0.078, 1.0))
            )
            bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=12, radius=1.0, matrix=m_puff)
            bm.verts.ensure_lookup_table()
            for i in range(before, len(bm.verts)):
                zone_map[bm.verts[i]] = 1

            before2 = len(bm.verts)
            m_cuff = (
                mathutils.Matrix.Translation((side * 0.214, 0.008, 0.708))
                @ mathutils.Matrix.Rotation(math.radians(-side * 30), 4, "Y")
                @ mathutils.Matrix.Diagonal((0.056, 0.056, 0.022, 1.0))
            )
            bmesh.ops.create_uvsphere(bm, u_segments=16, v_segments=8, radius=1.0, matrix=m_cuff)
            bm.verts.ensure_lookup_table()
            for i in range(before2, len(bm.verts)):
                zone_map[bm.verts[i]] = 2

    # 4) 立体领子（M02=经典 V 领翻片水手领；M01=整齐圆环娃娃领）
    if puff_sleeves:
        c_rings = [
            (0.872, 0.096, 0.088),
            (0.848, 0.156, 0.136),
            (0.822, 0.164, 0.144),
        ]
        cr_lists = []
        for idx_r, (z, rx, ry) in enumerate(c_rings):
            rv = []
            for s in range(segs):
                ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
                front_v = max(0.0, -math.sin(ang)) ** 1.6
                back_sq = max(0.0, math.sin(ang)) ** 0.8
                z_mod = z - (0.092 * front_v * (idx_r / 2.0)) - (0.055 * back_sq * (idx_r / 2.0))
                v = bm.verts.new((math.cos(ang) * rx, math.sin(ang) * ry, z_mod))
                zone_map[v] = 3
                rv.append(v)
            cr_lists.append(rv)
        for i in range(len(cr_lists) - 1):
            rA, rB = cr_lists[i], cr_lists[i + 1]
            for s in range(segs):
                ns = (s + 1) % segs
                bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))
    else:
        # M01：贴合领口的平滑圆润彼得潘领（绕领一圈、正面略分瓣）
        c_rings = [
            (0.868, 0.094, 0.088),
            (0.846, 0.138, 0.122),
            (0.834, 0.136, 0.120),
        ]
        cr_lists = []
        for idx_r, (z, rx, ry) in enumerate(c_rings):
            rv = []
            for s in range(segs):
                ang = -math.pi * 0.5 + (s / float(segs)) * math.tau
                # 正面居中微收形成可爱彼得潘领双弧
                notch = abs(math.cos(ang)) if math.sin(ang) < 0 else 0.7
                z_mod = z - (0.032 * notch * (idx_r / 2.0))
                v = bm.verts.new((math.cos(ang) * rx, math.sin(ang) * ry, z_mod))
                zone_map[v] = 3
                rv.append(v)
            cr_lists.append(rv)
        for i in range(len(cr_lists) - 1):
            rA, rB = cr_lists[i], cr_lists[i + 1]
            for s in range(segs):
                ns = (s + 1) % segs
                bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))

    # 5) 饱满立体蝴蝶结（正面胸前清晰立于水手领/娃娃领前方，绝不埋进领片里）
    bow_verts = set()
    bow_z = 0.748 if puff_sleeves else 0.752
    bow_y = -0.152 if puff_sleeves else -0.132
    add_sculpted_bow(bm, (0.0, bow_y, bow_z), scale=1.12 if puff_sleeves else 1.22, uv_tag_verts=bow_verts)
    for bv in bow_verts:
        zone_map[bv] = 4

    # 记录顶点 zone 索引数组（to_mesh 后顺序一致）
    bm.verts.ensure_lookup_table()
    v_zones = [zone_map.get(v, 0) for v in bm.verts]

    obj = new_mesh_obj(name, bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    # UV 映射严格匹配 generate_dress_texture
    mesh = obj.data
    mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = verts[vi].co
            zn = v_zones[vi] if vi < len(v_zones) else 0
            # 正面 -Y 映射到 U=0.5
            ang = math.atan2(co.x, -co.y)  # 0 at front (-Y)
            u = 0.5 + (ang / math.tau)
            if zn == 0:
                vv = float(np.clip((co.z - 0.32) / (0.64 - 0.32), 0.0, 1.0)) * 0.54
            elif zn == 1:
                vv = 0.56 + float(np.clip((co.z - 0.64) / (0.87 - 0.64), 0.0, 1.0)) * 0.21
            elif zn == 2:
                # 衬裙下摆走 0.79..0.83，白袖口走 0.85..0.87
                vv = 0.86 if co.z > 0.60 else 0.805
            elif zn == 3:
                vv = 0.885 + float(np.clip((co.z - 0.78) / 0.10, 0.0, 1.0)) * 0.05
            else:
                vv = 0.97
            uv_layer[li].uv = (float(np.clip(u, 0.01, 0.99)), vv)

    set_vertex_color_alpha(obj, lambda co, n: 0.72 if co.z < 0.66 else 0.62)
    assign_material(obj, f"Mat_{name}", sample_tex)

    # 精确平滑权重（上衣身 -> Chest/Spine，泡泡袖 -> UpperArm，裙摆 -> Pelvis + 4根 Skirt 弹簧骨）
    bone_map: Dict[str, List[Tuple[int, float]]] = {}
    for vi, v in enumerate(verts):
        x, y, z = v.co.x, v.co.y, v.co.z
        zn = v_zones[vi] if vi < len(v_zones) else 0
        if puff_sleeves and z > 0.66 and abs(x) > 0.145:
            side_s = ".L" if x >= 0 else ".R"
            w = [("UpperArm" + side_s, 0.82), ("Chest", 0.18)]
        elif zn in (3, 4) or z >= 0.73:
            w = [("Chest", 1.0)]
        elif z >= 0.63:
            t = (z - 0.63) / 0.10
            w = [("Chest", t * 0.5), ("Spine", 0.5 + (1.0 - t) * 0.2), ("Pelvis", (1.0 - t) * 0.3)]
        else:
            # 裙摆：越靠近底边受 Skirt.F/B/L/R 四根弹簧骨权重越高（实现转圈/呼吸优雅飘动！）
            flare = float(np.clip((0.63 - z) / 0.32, 0.0, 1.0))
            w_pelvis = 1.0 - flare * 0.72
            rem = 1.0 - w_pelvis
            wf = max(0.0, -y)
            wb = max(0.0, y)
            wl = max(0.0, x)
            wr = max(0.0, -x)
            tot = wf + wb + wl + wr + 1e-5
            w = [
                ("Pelvis", w_pelvis),
                ("Skirt.F", rem * wf / tot),
                ("Skirt.B", rem * wb / tot),
                ("Skirt.L", rem * wl / tot),
                ("Skirt.R", rem * wr / tot),
            ]
        for bn, wt in w:
            if wt > 0.005:
                bone_map.setdefault(bn, []).append((vi, float(wt)))

    obj.vertex_groups.clear()
    for bn, pairs in bone_map.items():
        vg = obj.vertex_groups.new(name=bn)
        for vi, wt in pairs:
            vg.add([vi], wt, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj
    return obj


# =====================================================================
# 6. 构建 2 款雕塑感 3D 发型 & 2 对 3D 仙女翅膀
# =====================================================================
def add_curved_hair_lock(bm: bmesh.types.BMesh, pts: List[Tuple[float, float, float]],
                         radii: List[Tuple[float, float]], segs: int = 8) -> None:
    """沿 3D 样条轨迹挤出扁椭圆发束（尖端自然收锋）。"""
    rings: List[List[bmesh.types.BMVert]] = []
    n_pts = len(pts)
    for i, p in enumerate(pts):
        pos = mathutils.Vector(p)
        if i == 0:
            tan = (mathutils.Vector(pts[1]) - pos).normalized()
        elif i == n_pts - 1:
            tan = (pos - mathutils.Vector(pts[-2])).normalized()
        else:
            tan = (mathutils.Vector(pts[i + 1]) - mathutils.Vector(pts[i - 1])).normalized()
        ref = mathutils.Vector((0, -1, 0)) if abs(tan.y) < 0.9 else mathutils.Vector((1, 0, 0))
        side_v = tan.cross(ref).normalized()
        front_v = side_v.cross(tan).normalized()
        rw, rt = radii[i]
        rv = []
        for s in range(segs):
            a = (s / float(segs)) * math.tau
            off = side_v * (math.cos(a) * rw) + front_v * (math.sin(a) * rt)
            rv.append(bm.verts.new(pos + off))
        rings.append(rv)
    for i in range(len(rings) - 1):
        rA, rB = rings[i], rings[i + 1]
        for s in range(segs):
            ns = (s + 1) % segs
            bm.faces.new((rA[s], rB[s], rB[ns], rA[ns]))
    # 顶底双封口（确保水密闭合体，Inverted-Hull 描边零破口）
    root_cap = bm.verts.new(mathutils.Vector(pts[0]))
    tip = bm.verts.new(mathutils.Vector(pts[-1]))
    for s in range(segs):
        ns = (s + 1) % segs
        bm.faces.new((root_cap, rings[0][ns], rings[0][s]))
        bm.faces.new((rings[-1][s], tip, rings[-1][ns]))


def add_sculpted_bangs_fringe(bm: bmesh.types.BMesh, rx: float, ry: float, rz: float,
                              cy: float, cz: float, asymmetric: bool = False) -> None:
    """用整片顺滑雕塑刘海帘（含前后厚度与柔和羽毛状锯齿底边）替代分条块状刘海，
    彻底杜绝 Inverted-Hull 描边在额头产生竖向黑条，呈现黏土人级圆润精致感！"""
    u_segs = 32
    v_segs = 7
    phi_min = -math.pi * 0.38
    phi_max = math.pi * 0.38

    outer_grid: List[List[bmesh.types.BMVert]] = []
    inner_grid: List[List[bmesh.types.BMVert]] = []
    for vi in range(v_segs + 1):
        t = vi / float(v_segs)  # 0=藏在发冠内的发根 -> 1=眉上柔美发尾
        o_row, i_row = [], []
        for ui in range(u_segs + 1):
            u = ui / float(u_segs)
            phi = phi_min + u * (phi_max - phi_min)
            edge_fade = math.sin(u * math.pi) ** 0.35
            # 顶部起于发冠内部 (theta_top=0.14*pi)，顺滑渐变过渡到额前（无水平阶梯描边缝！）
            wave = 0.022 * math.sin(u * math.pi * 5.0) + 0.012 * math.cos(u * math.pi * 9.0)
            asym_bias = (0.028 * (u - 0.5)) if asymmetric else 0.0
            theta_bot = math.pi * (0.455 + 0.035 * (1.0 - edge_fade) + wave * edge_fade + asym_bias)
            theta_top = math.pi * 0.14
            theta = theta_top + t * (theta_bot - theta_top)

            # 平滑 S 曲线过渡：发根完全贴合发冠内部，中下段自然饱满拱起
            s_t = t * t * (3.0 - 2.0 * t)
            puff_out = 0.978 + 0.072 * s_t
            thick = 0.013 * (0.35 + 0.65 * math.sin(t * math.pi)) * (0.55 + 0.45 * edge_fade)
            # 表面轻微纵向发丝起伏（光照下有柔和动漫高光带，但无撕裂描边缝）
            strand_ripple = 0.004 * math.sin(u * math.pi * 10.0) * math.sin(t * math.pi)

            dir_x = math.sin(theta) * math.sin(phi)
            dir_y = -math.sin(theta) * math.cos(phi)
            dir_z = math.cos(theta)

            ox = dir_x * rx * (puff_out + strand_ripple)
            oy = dir_y * ry * (puff_out + strand_ripple) + cy
            oz = dir_z * rz * puff_out + cz

            ix = dir_x * (rx * puff_out - thick)
            iy = dir_y * (ry * puff_out - thick) + cy
            iz = dir_z * (rz * puff_out - thick * 0.4) + cz

            o_row.append(bm.verts.new((ox, oy, oz)))
            i_row.append(bm.verts.new((ix, iy, iz)))
        outer_grid.append(o_row)
        inner_grid.append(i_row)

    for vi in range(v_segs):
        for ui in range(u_segs):
            bm.faces.new((outer_grid[vi][ui], outer_grid[vi + 1][ui], outer_grid[vi + 1][ui + 1], outer_grid[vi][ui + 1]))
            bm.faces.new((inner_grid[vi][ui + 1], inner_grid[vi + 1][ui + 1], inner_grid[vi + 1][ui], inner_grid[vi][ui]))
    # 封闭四条边界（底边/顶边/左右侧边）
    for ui in range(u_segs):
        bm.faces.new((outer_grid[0][ui + 1], inner_grid[0][ui + 1], inner_grid[0][ui], outer_grid[0][ui]))
        bm.faces.new((outer_grid[-1][ui], inner_grid[-1][ui], inner_grid[-1][ui + 1], outer_grid[-1][ui + 1]))
    for vi in range(v_segs):
        bm.faces.new((outer_grid[vi][0], inner_grid[vi][0], inner_grid[vi + 1][0], outer_grid[vi + 1][0]))
        bm.faces.new((outer_grid[vi + 1][-1], inner_grid[vi + 1][-1], inner_grid[vi][-1], outer_grid[vi][-1]))


def add_smooth_hair_dome(bm: bmesh.types.BMesh, rx: float, ry: float, rz: float,
                         cy: float, cz: float, u_segs: int = 36, v_segs: int = 16) -> None:
    """用连续参数化圆拱（无删面锯齿！）构建饱满光滑的黏土人发冠，自然留出弧形脸窗。"""
    top_v = bm.verts.new((0.0, cy, cz + rz))
    rings: List[List[bmesh.types.BMVert]] = []
    for vi in range(1, v_segs + 1):
        t = vi / float(v_segs)  # 0=头顶 -> 1=发尾底边
        rv = []
        for ui in range(u_segs):
            # phi=0 朝正前 (-Y), 绕 Z 轴一圈
            phi = (ui / float(u_segs)) * math.tau
            # 正面 (cos(phi) > 0) 发际线停在额头上方 (theta_max ~ 0.44*pi)，
            # 两侧与后脑包覆至下颌后方 (theta_max ~ 0.90*pi) — 绝无锯齿缺口！
            front_w = max(0.0, math.cos(phi)) ** 1.5
            theta_max = math.pi * (0.88 - 0.43 * front_w)
            theta = t * theta_max
            # 轻微波波头外鼓感
            puff = 1.0 + 0.055 * math.sin(theta)
            sx = math.sin(theta) * math.sin(phi) * rx * puff
            sy = -math.sin(theta) * math.cos(phi) * ry * puff + cy
            sz = math.cos(theta) * rz + cz
            rv.append(bm.verts.new((sx, sy, sz)))
        rings.append(rv)

    for ui in range(u_segs):
        nu = (ui + 1) % u_segs
        bm.faces.new((top_v, rings[0][ui], rings[0][nu]))
    for i in range(len(rings) - 1):
        rA, rB = rings[i], rings[i + 1]
        for ui in range(u_segs):
            nu = (ui + 1) % u_segs
            bm.faces.new((rA[ui], rB[ui], rB[nu], rA[nu]))


def build_hair_apricot(arm_obj: bpy.types.Object, hair_tex: Path) -> bpy.types.Object:
    """招牌杏橙短发（黏土人级圆润发冠 + 丰满弧形齐刘海 + 贴颊双鬓 + 饱满左侧小马尾 + 奶油波点发夹）。"""
    bm = bmesh.new()
    clip_verts = set()

    # 1) 无锯齿光滑参数化波波头发冠
    add_smooth_hair_dome(bm, rx=0.312, ry=0.292, rz=0.294, cy=0.018, cz=1.198, u_segs=36, v_segs=16)

    # 2) 一体化雕塑圆润齐刘海（无缝零黑竖纹，完美呈现呆萌黏土人额头轮廓！）
    add_sculpted_bangs_fringe(bm, rx=0.306, ry=0.288, rz=0.290, cy=0.016, cz=1.196, asymmetric=False)

    # 3) 贴合圆脸曲线的双侧鬓发（发根完全藏进发冠内，彻底消除额角尖棱！）
    for side in (-1.0, 1.0):
        pts = [
            (side * 0.215, -0.055, 1.290),
            (side * 0.270, -0.105, 1.185),
            (side * 0.252, -0.118, 1.055),
            (side * 0.196, -0.128, 0.945),
        ]
        radii = [(0.032, 0.020), (0.048, 0.028), (0.036, 0.022), (0.008, 0.006)]
        add_curved_hair_lock(bm, pts, radii, segs=10)

    # 4) 饱满圆润的左侧低马尾（-X 侧 + 可爱发圈小结）
    for dy, dz, s_mul in [(0.0, 0.0, 1.0), (0.032, -0.018, 0.80)]:
        pts = [
            (-0.245, 0.085 + dy, 1.015 + dz),
            (-0.330, 0.110 + dy, 0.975 + dz),
            (-0.388, 0.105 + dy, 0.900 + dz),
            (-0.355, 0.085 + dy, 0.815 + dz),
        ]
        radii = [(0.038 * s_mul, 0.034 * s_mul), (0.062 * s_mul, 0.050 * s_mul),
                 (0.048 * s_mul, 0.040 * s_mul), (0.012, 0.010)]
        add_curved_hair_lock(bm, pts, radii, segs=10)

    # 5) 标志性奶油波点椭圆发夹（清晰斜戴在 -X 额角）
    before_clip = len(bm.verts)
    m_clip = (
        mathutils.Matrix.Translation((-0.215, -0.200, 1.298))
        @ mathutils.Matrix.Rotation(math.radians(24), 4, "Y")
        @ mathutils.Matrix.Rotation(math.radians(-40), 4, "Z")
        @ mathutils.Matrix.Diagonal((0.072, 0.018, 0.030, 1.0))
    )
    bmesh.ops.create_uvsphere(bm, u_segments=14, v_segments=10, radius=1.0, matrix=m_clip)
    bm.verts.ensure_lookup_table()
    for i in range(before_clip, len(bm.verts)):
        clip_verts.add(bm.verts[i])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    v_is_clip = [v in clip_verts for v in bm.verts]
    obj = new_mesh_obj("Hair_Apricot", bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    mesh = obj.data
    mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = verts[vi].co
            if vi < len(v_is_clip) and v_is_clip[vi]:
                u = 0.5 + (co.x + 0.215) * 4.0
                vv = 0.93 + (co.z - 1.298) * 2.0
                uv_layer[li].uv = (float(np.clip(u, 0.05, 0.95)), float(np.clip(vv, 0.87, 0.99)))
            else:
                u = 0.5 + math.atan2(co.x, -co.y) / math.tau
                vv = float(np.clip((co.z - 0.78) / (1.50 - 0.78), 0.02, 0.84))
                uv_layer[li].uv = (float(np.clip(u, 0.01, 0.99)), vv)

    set_vertex_color_alpha(obj, lambda co, n: 0.58)
    assign_material(obj, "Mat_HairApricot", hair_tex)
    bind_rigid_bone(obj, arm_obj, "Head")
    return obj


def build_hair_milktea_long(arm_obj: bpy.types.Object, hair_tex: Path) -> bpy.types.Object:
    """温婉奶茶长发（无缺口光滑发冠 + 丰盈斜刘海 + 2 节后发动态骨 HairBack.1 / HairBack.2）。"""
    bm = bmesh.new()
    clip_verts = set()

    # 1) 无锯齿光滑参数化发冠
    add_smooth_hair_dome(bm, rx=0.314, ry=0.294, rz=0.296, cy=0.018, cz=1.202, u_segs=36, v_segs=16)

    # 2) 柔美微斜空气刘海（整片顺滑雕塑曲面，零黑竖纹！）
    add_sculpted_bangs_fringe(bm, rx=0.308, ry=0.290, rz=0.292, cy=0.016, cz=1.200, asymmetric=True)

    # 垂胸侧长发（发根隐入发冠内，两侧顺滑垂下无尖角）
    for side in (-1.0, 1.0):
        pts_s = [
            (side * 0.215, -0.055, 1.290),
            (side * 0.272, -0.100, 1.135),
            (side * 0.242, -0.122, 0.900),
            (side * 0.195, -0.132, 0.720),
        ]
        add_curved_hair_lock(bm, pts_s, [(0.032, 0.020), (0.050, 0.030), (0.040, 0.024), (0.012, 0.008)], segs=10)

    # 3) 背后大波浪长发帘（垂到腰背 Z=0.52，留出肩背空隙防穿模）
    for col in range(7):
        t = (col - 3.0) / 3.0
        hx = t * 0.24
        hy = 0.22 + (1.0 - t * t) * 0.06
        pts_b = [
            (hx * 0.88, hy * 0.82, 1.26),
            (hx * 1.05, hy * 1.04, 1.02),
            (hx * 1.18, hy * 1.16, 0.76),
            (hx * 1.12, hy * 1.22, 0.52 + abs(t) * 0.06),
        ]
        add_curved_hair_lock(bm, pts_b, [(0.072, 0.044), (0.076, 0.048), (0.068, 0.042), (0.024, 0.016)], segs=10)

    # 4) 侧边粉色蝴蝶结发饰
    before_clip = len(bm.verts)
    add_sculpted_bow(bm, (0.245, -0.150, 1.320), scale=0.82, tilt_x_deg=-18.0)
    bm.verts.ensure_lookup_table()
    for i in range(before_clip, len(bm.verts)):
        clip_verts.add(bm.verts[i])

    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    v_is_clip = [v in clip_verts for v in bm.verts]
    obj = new_mesh_obj("Hair_MilkteaLong", bm)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))

    mesh = obj.data
    mesh.uv_layers.new(name="UVMap")
    uv_layer = mesh.uv_layers.active.data
    verts = mesh.vertices
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            co = verts[vi].co
            if vi < len(v_is_clip) and v_is_clip[vi]:
                uv_layer[li].uv = (0.5, 0.93)
            else:
                u = 0.5 + math.atan2(co.x, -co.y) / math.tau
                vv = float(np.clip((co.z - 0.50) / (1.50 - 0.50), 0.02, 0.84))
                uv_layer[li].uv = (float(np.clip(u, 0.01, 0.99)), vv)

    set_vertex_color_alpha(obj, lambda co, n: 0.60)
    assign_material(obj, "Mat_HairMilktea", hair_tex)

    # 头部静骨 + 后发 2 节动态骨平滑渐变
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_b1 = obj.vertex_groups.new(name="HairBack.1")
    vg_b2 = obj.vertex_groups.new(name="HairBack.2")
    for vi, v in enumerate(verts):
        if v.co.y > 0.14 and v.co.z < 1.05:
            if v.co.z > 0.80:
                t = (1.05 - v.co.z) / 0.25
                vg_h.add([vi], 1.0 - t, "REPLACE")
                vg_b1.add([vi], t, "REPLACE")
            else:
                t = float(np.clip((0.80 - v.co.z) / 0.28, 0.0, 1.0))
                vg_b1.add([vi], 1.0 - t, "REPLACE")
                vg_b2.add([vi], t, "REPLACE")
        else:
            vg_h.add([vi], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj
    return obj


def build_fairy_wings(arm_obj: bpy.types.Object, name: str, wing_tex: Path) -> bpy.types.Object:
    """雕塑感双瓣蝴蝶仙女翅膀（贴合 wing_aqua.png 轮廓：大上翅 + 泪滴尾下翅 + 立体金脉边框）。"""
    bm = bmesh.new()
    # 轮廓点 (x>=0 右翼局部坐标，再镜像出左翼)
    upper_outline = [
        (0.03, 0.00), (0.14, 0.07), (0.30, 0.19), (0.48, 0.28),
        (0.58, 0.30), (0.61, 0.24), (0.55, 0.12), (0.44, 0.01), (0.30, -0.05), (0.03, -0.03),
    ]
    lower_outline = [
        (0.03, -0.03), (0.28, -0.05), (0.38, -0.13), (0.36, -0.24),
        (0.28, -0.32), (0.26, -0.45), (0.29, -0.54), (0.24, -0.58),
        (0.18, -0.54), (0.17, -0.42), (0.13, -0.26), (0.05, -0.14),
    ]

    def add_wing_lobe(side: float, outline: List[Tuple[float, float]], z_base: float, thick: float) -> None:
        # 前后双层凸面 + 边缘连接，形成饱满立体翼片
        n = len(outline)
        cx = sum(p[0] for p in outline) / n
        cy = sum(p[1] for p in outline) / n
        front_ring, back_ring = [], []
        for ox, oy in outline:
            wx = side * ox
            # 向背后自然掠角 (+Y 向后扬起)
            wy = 0.12 + ox * 0.32
            wz = z_base + oy
            front_ring.append(bm.verts.new((wx, wy - thick * 0.5, wz)))
            back_ring.append(bm.verts.new((wx, wy + thick * 0.5, wz)))
        cf = bm.verts.new((side * cx, 0.12 + cx * 0.32 - thick * 1.15, z_base + cy))
        cb = bm.verts.new((side * cx, 0.12 + cx * 0.32 + thick * 1.15, z_base + cy))
        for i in range(n):
            ni = (i + 1) % n
            if side > 0:
                bm.faces.new((cf, front_ring[i], front_ring[ni]))
                bm.faces.new((cb, back_ring[ni], back_ring[i]))
                bm.faces.new((front_ring[i], back_ring[i], back_ring[ni], front_ring[ni]))
            else:
                bm.faces.new((cf, front_ring[ni], front_ring[i]))
                bm.faces.new((cb, back_ring[i], back_ring[ni]))
                bm.faces.new((front_ring[ni], back_ring[ni], back_ring[i], front_ring[i]))

    for side in (-1.0, 1.0):
        add_wing_lobe(side, upper_outline, 0.80, 0.018)
        add_wing_lobe(side, lower_outline, 0.80, 0.015)

    # 强制重算外法线（避免双侧镜像后正面翻转为背面导致 Inverted-Hull 描边盖住彩色翼面！）
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = new_mesh_obj(name, bm)
    apply_subsurf_and_smooth(obj, levels=1)

    # UV：沿翼展映射到 wing_tex 渐变 + 边缘走金色纹
    def wing_uv(co: mathutils.Vector, n: mathutils.Vector) -> Tuple[float, float]:
        u = float(np.clip(abs(co.x) / 0.62, 0.02, 0.98))
        vv = float(np.clip((co.z - 0.22) / 0.90, 0.04, 0.83))
        return (u, vv)

    set_uv_box_or_custom(obj, wing_uv)
    set_vertex_color_alpha(obj, lambda co, n: 0.35)
    assign_material(obj, f"Mat_{name}", wing_tex)

    obj.vertex_groups.clear()
    vg_l = obj.vertex_groups.new(name="Wing.L")
    vg_r = obj.vertex_groups.new(name="Wing.R")
    for vi, v in enumerate(obj.data.vertices):
        (vg_l if v.co.x >= 0 else vg_r).add([vi], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj
    return obj


# =====================================================================
# 7. FBX 导出 & 4 视角视觉验收拼图渲染
# =====================================================================
def export_rigged_fbx(arm_obj: bpy.types.Object, mesh_objs: List[bpy.types.Object], out_path: Path) -> None:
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


def render_preview_contact_sheet(arm_obj, parts: Dict[str, bpy.types.Object],
                                 textures: Dict[str, Path], out_png: Path) -> None:
    """在 Blender EEVEE 渲染 4 格实拍拼图：
       1) 招牌泳池水手裙 + 杏橙发 + 水蓝翼 (正面)
       2) 同装扮 (右后 3/4 视角，验证背面头发/蝴蝶结/翅膀/0穿模)
       3) 切换粉格裙 + 奶茶长发 + 樱粉翼 (正面，验证真纸娃娃换装!)
       4) 切换无袖黑裙白结 + 杏橙发 (正面，验证双母版零穿模!)
    """
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = 420
    scene.render.resolution_y = 560
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("PreviewWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.97, 0.94, 0.96, 1.0)
        bg.inputs[1].default_value = 0.85
    scene.world = world

    # 主光 + 补光
    sun_d = bpy.data.lights.new("KeySun", type="SUN")
    sun_d.energy = 2.6
    sun = bpy.data.objects.new("KeySun", sun_d)
    bpy.context.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(42), math.radians(-18), math.radians(-28))

    fill_d = bpy.data.lights.new("FillSun", type="SUN")
    fill_d.energy = 1.2
    fill = bpy.data.objects.new("FillSun", fill_d)
    bpy.context.collection.objects.link(fill)
    fill.rotation_euler = (math.radians(65), math.radians(24), math.radians(145))

    cam_d = bpy.data.cameras.new("PreviewCam")
    cam_d.lens = 65.0
    cam = bpy.data.objects.new("PreviewCam", cam_d)
    bpy.context.collection.objects.link(cam)
    scene.camera = cam

    def set_cam(yaw_deg: float) -> None:
        rad = math.radians(yaw_deg)
        dist = 3.25
        cam.location = (math.sin(rad) * dist, -math.cos(rad) * dist, 0.98)
        direction = mathutils.Vector((0.0, 0.0, 0.78)) - cam.location
        cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()

    def set_vis(visible_keys: List[str]) -> None:
        for k, o in parts.items():
            hide = k not in visible_keys
            o.hide_viewport = hide
            o.hide_render = hide

    def swap_tex(obj: bpy.types.Object, tex_path: Path) -> None:
        mat = obj.data.materials[0]
        for n in mat.node_tree.nodes:
            if n.type == "TEX_IMAGE":
                n.image = bpy.data.images.load(str(tex_path), check_existing=True)

    shots = [
        (["head", "limbs", "dress_m02", "hair_apricot", "wing_aqua"], "dress_m02", textures["teal_sailor"], 12.0),
        (["head", "limbs", "dress_m02", "hair_apricot", "wing_aqua"], "dress_m02", textures["teal_sailor"], 150.0),
        (["head", "limbs", "dress_m02", "hair_milktea", "wing_rose"], "dress_m02", textures["pink_gingham"], -12.0),
        (["head", "limbs", "dress_m01", "hair_apricot"], "dress_m01", textures["black_ribbon"], 10.0),
    ]

    frames = []
    tmp_dir = out_png.parent / "_chibi_frames"
    tmp_dir.mkdir(parents=True, exist_ok=True)
    for idx, (vis, dkey, dtex, yaw) in enumerate(shots):
        set_vis(vis)
        swap_tex(parts[dkey], dtex)
        set_cam(yaw)
        fpath = tmp_dir / f"shot_{idx}.png"
        scene.render.filepath = str(fpath)
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(str(fpath))
        w, h = img.size[0], img.size[1]
        px = np.empty(w * h * 4, dtype=np.float32)
        img.pixels.foreach_get(px)
        frames.append(np.flipud(px.reshape((h, w, 4))))
        bpy.data.images.remove(img)

    strip = np.concatenate(frames, axis=1)
    save_rgba_png(strip, out_png)
    print(f"[PoC] 4-shot preview saved -> {out_png}")


def main() -> int:
    args = parse_args()
    MODELS_DIR.mkdir(parents=True, exist_ok=True)
    TEX_DIR.mkdir(parents=True, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)

    # 1. 生成全部高清 2D 贴图
    face_tex = TEX_DIR / "face_atlas.png"
    skin_tex = TEX_DIR / "body_skin.png"
    generate_face_atlas(face_tex)
    generate_body_skin_texture(skin_tex)

    dress_tex_map: Dict[str, Path] = {}
    for dk in ("teal_sailor", "pink_gingham", "strawberry", "black_ribbon", "lemon_print", "orange_slice", "ivory_lace"):
        p = TEX_DIR / f"dress_{dk}.png"
        generate_dress_texture(p, dk)
        dress_tex_map[dk] = p

    hair_apricot_tex = TEX_DIR / "hair_apricot.png"
    hair_milktea_tex = TEX_DIR / "hair_milktea_long.png"
    generate_hair_texture(hair_apricot_tex, (0.94, 0.59, 0.27), (1.00, 0.86, 0.62), "polka")
    generate_hair_texture(hair_milktea_tex, (0.64, 0.47, 0.37), (0.88, 0.75, 0.64), "ribbon")

    wing_aqua_tex = TEX_DIR / "wing_aqua.png"
    wing_rose_tex = TEX_DIR / "wing_rose.png"
    generate_wing_texture(wing_aqua_tex, (0.82, 0.98, 1.00), (0.34, 0.84, 0.99), (0.98, 0.82, 0.42))
    generate_wing_texture(wing_rose_tex, (1.00, 0.92, 0.96), (0.98, 0.56, 0.74), (0.99, 0.84, 0.46))

    # 2. 创建统一 20 骨共享骨架 + 全套 Q 版 3D 换装部件
    arm_obj = create_hero_armature("HeroRig")
    head_obj = build_chibi_head(arm_obj, face_tex)
    limbs_obj = build_chibi_limbs_and_shoes(arm_obj, skin_tex)
    torso_obj = build_chibi_torso_inner(arm_obj, skin_tex)

    dress_m02 = build_master_dress(arm_obj, "Dress_M02_PuffShort", True, dress_tex_map["teal_sailor"])
    dress_m01 = build_master_dress(arm_obj, "Dress_M01_SleevelessA", False, dress_tex_map["black_ribbon"])

    hair_apricot = build_hair_apricot(arm_obj, hair_apricot_tex)
    hair_milktea = build_hair_milktea_long(arm_obj, hair_milktea_tex)

    wing_aqua = build_fairy_wings(arm_obj, "Wing_Aqua", wing_aqua_tex)
    wing_rose = build_fairy_wings(arm_obj, "Wing_Rose", wing_rose_tex)

    # 3. 按部件分别导出轻量无嵌图 Unity FBX（全部共享 HeroRig 骨骼名与初始姿态！）
    export_rigged_fbx(arm_obj, [head_obj, limbs_obj, torso_obj], MODELS_DIR / "hero_chibi_rig.fbx")
    export_rigged_fbx(arm_obj, [dress_m02], MODELS_DIR / "dress_m02_puff_short.fbx")
    export_rigged_fbx(arm_obj, [dress_m01], MODELS_DIR / "dress_m01_sleeveless_a.fbx")
    export_rigged_fbx(arm_obj, [hair_apricot], MODELS_DIR / "hair_apricot.fbx")
    export_rigged_fbx(arm_obj, [hair_milktea], MODELS_DIR / "hair_milktea_long.fbx")
    export_rigged_fbx(arm_obj, [wing_aqua], MODELS_DIR / "wing_aqua.fbx")
    export_rigged_fbx(arm_obj, [wing_rose], MODELS_DIR / "wing_rose.fbx")

    # 统计面数与文件大小
    all_objs = [
        ("hero_chibi_rig.fbx", [head_obj, limbs_obj, torso_obj]),
        ("dress_m02_puff_short.fbx", [dress_m02]),
        ("dress_m01_sleeveless_a.fbx", [dress_m01]),
        ("hair_apricot.fbx", [hair_apricot]),
        ("hair_milktea_long.fbx", [hair_milktea]),
        ("wing_aqua.fbx", [wing_aqua]),
        ("wing_rose.fbx", [wing_rose]),
    ]
    print("=== Chibi 3D PaperDoll PoC Assets ===")
    for fname, objs in all_objs:
        tris = 0
        for o in objs:
            o.data.calc_loop_triangles()
            tris += len(o.data.loop_triangles)
        kb = (MODELS_DIR / fname).stat().st_size / 1024.0
        print(f"  {fname:<28} {tris:5d} tris   {kb:6.1f} KB")

    if not args.no_preview:
        render_preview_contact_sheet(
            arm_obj,
            {
                "head": head_obj,
                "limbs": limbs_obj,
                "torso": torso_obj,
                "dress_m02": dress_m02,
                "dress_m01": dress_m01,
                "hair_apricot": hair_apricot,
                "hair_milktea": hair_milktea,
                "wing_aqua": wing_aqua,
                "wing_rose": wing_rose,
            },
            dress_tex_map,
            Path(args.preview_out),
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
