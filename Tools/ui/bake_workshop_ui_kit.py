#!/usr/bin/env python3
"""4x supersampled vector-SDF bakery for 《一裙又一裙》 Dream Parisian Atelier Workshop UI 9-slice kit.

Outputs crisp, 100% symmetrical, anti-aliased RGBA PNGs into Assets/DressSort/AtlasSources/Ui3D/
matching the game's cohesive Dreamy Pastel Lavender × Porcelain Ivory × Champagne Rose-Gold × Candy Pink/Mint aesthetic.

Run via Blender Python (ships numpy + bpy.data.images, zero external deps):
  /Applications/Blender.app/Contents/MacOS/Blender --background --python Tools/ui/bake_workshop_ui_kit.py
"""
from __future__ import annotations

import math
from pathlib import Path
import bpy
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
UI3D = ROOT / "Assets" / "DressSort" / "AtlasSources" / "Ui3D"
TMP = ROOT / "tmp"


def hex_rgb(h: str) -> np.ndarray:
    h = h.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], np.float32) / 255.0


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / max(e1 - e0, 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def sdf_round_rect(px: np.ndarray, py: np.ndarray, hx: float, hy: float, r: float) -> np.ndarray:
    qx = np.abs(px) - (hx - r)
    qy = np.abs(py) - (hy - r)
    outside = np.sqrt(np.maximum(qx, 0.0) ** 2 + np.maximum(qy, 0.0) ** 2)
    inside = np.minimum(np.maximum(qx, qy), 0.0)
    return outside + inside - r


def blend_over(dst: np.ndarray, src_rgb: np.ndarray, src_a: np.ndarray) -> np.ndarray:
    a = np.clip(src_a, 0.0, 1.0)[..., None]
    out_a = a + dst[..., 3:4] * (1.0 - a)
    out_rgb = (src_rgb * a + dst[..., :3] * dst[..., 3:4] * (1.0 - a)) / np.maximum(out_a, 1e-6)
    return np.concatenate([np.clip(out_rgb, 0.0, 1.0), np.clip(out_a, 0.0, 1.0)], axis=-1)


def downsample_4x(arr: np.ndarray) -> np.ndarray:
    h, w, c = arr.shape
    # Premultiplied box downsample so semi-transparent borders have zero dark/white halo
    pre = np.concatenate([arr[..., :3] * arr[..., 3:4], arr[..., 3:4]], axis=-1)
    pre = pre.reshape(h // 4, 4, w // 4, 4, 4).mean(axis=(1, 3))
    a = pre[..., 3:4]
    rgb = np.where(a > 1e-5, pre[..., :3] / np.maximum(a, 1e-5), 0.0)
    return np.concatenate([np.clip(rgb, 0.0, 1.0), np.clip(a, 0.0, 1.0)], axis=-1)


def save_png(arr_topdown: np.ndarray, path: Path) -> None:
    h, w = arr_topdown.shape[:2]
    im = bpy.data.images.new(path.stem, width=w, height=h, alpha=True)
    im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.flipud(arr_topdown).astype(np.float32).ravel())
    im.filepath_raw = str(path)
    im.file_format = "PNG"
    im.save()
    bpy.data.images.remove(im)


def make_grid(w: int, h: int, ss: int = 4):
    W, H = w * ss, h * ss
    xs = (np.arange(W, dtype=np.float32) + 0.5) - W * 0.5
    ys = (np.arange(H, dtype=np.float32) + 0.5) - H * 0.5  # top-down: -H/2 top, +H/2 bottom
    X, Y = np.meshgrid(xs, ys)
    return W, H, X, Y


def bake_plush_frame(
    w: int, h: int, pad: float, radius: float,
    lip_h: float, border_w: float,
    top_col: str, bot_col: str,
    rim_top: str, rim_bot: str,
    lip_col: str, outer_stroke: str,
    gloss_strength: float = 0.24,
    inner_bevel: bool = False,
) -> np.ndarray:
    ss = 4
    W, H, X, Y = make_grid(w, h, ss)
    hx = (w * 0.5 - pad) * ss
    hy = (h * 0.5 - pad - lip_h * 0.5) * ss
    r = radius * ss
    lh = lip_h * ss
    bw = border_w * ss
    cy_body = -lh * 0.5
    cy_lip = lh * 0.5

    canvas = np.zeros((H, W, 4), np.float32)

    # 1. Soft bottom 3D cushion lip
    d_lip = sdf_round_rect(X, Y - cy_lip, hx, hy, r)
    a_lip = 1.0 - smoothstep(-1.0, 1.0, d_lip)
    # Slight darker lower edge on lip
    t_lip = np.clip((Y - (cy_lip - hy)) / max(2.0 * hy, 1.0), 0.0, 1.0)
    lip_rgb = hex_rgb(lip_col) * (0.94 + 0.08 * (1.0 - t_lip[..., None]))
    # Subtle 1px outer hairline stroke around entire silhouette
    d_union = np.minimum(d_lip, sdf_round_rect(X, Y - cy_body, hx, hy, r))
    a_outer = 1.0 - smoothstep(-1.0, 1.0, d_union - 1.5 * ss)
    canvas = blend_over(canvas, np.broadcast_to(hex_rgb(outer_stroke), (H, W, 3)), a_outer * 0.85)
    canvas = blend_over(canvas, lip_rgb, a_lip)

    # 2. Main raised bezel body
    d_body = sdf_round_rect(X, Y - cy_body, hx, hy, r)
    a_body = 1.0 - smoothstep(-1.0, 1.0, d_body)
    t_y = np.clip((Y - (cy_body - hy)) / max(2.0 * hy, 1.0), 0.0, 1.0)[..., None]
    rim_rgb = hex_rgb(rim_top) * (1.0 - t_y) + hex_rgb(rim_bot) * t_y
    canvas = blend_over(canvas, rim_rgb, a_body)

    # 3. Inner face surface
    d_in = sdf_round_rect(X, Y - cy_body, hx - bw, hy - bw, max(r - bw, 2.0 * ss))
    a_in = 1.0 - smoothstep(-1.0, 1.0, d_in)
    face_rgb = hex_rgb(top_col) * (1.0 - t_y) + hex_rgb(bot_col) * t_y

    # Subtle glossy crown highlight near top rim
    if gloss_strength > 0.001:
        top_band = np.exp(-(((Y - (cy_body - hy + bw + 6.0 * ss)) / (11.0 * ss)) ** 2))
        x_mask = 1.0 - smoothstep(hx - r * 0.85, hx - bw, np.abs(X))
        gloss = (top_band * x_mask * gloss_strength)[..., None]
        face_rgb = np.clip(face_rgb + gloss, 0.0, 1.0)

    if inner_bevel:
        # Delicate recessed top shadow inside the inner well
        d_in_shift = sdf_round_rect(X, (Y - cy_body) - 3.0 * ss, hx - bw, hy - bw, max(r - bw, 2.0 * ss))
        sh = (1.0 - smoothstep(-1.5 * ss, 6.0 * ss, -d_in_shift)) * 0.10
        face_rgb = face_rgb * (1.0 - sh[..., None])

    canvas = blend_over(canvas, face_rgb, a_in)

    # 4. Crisp 1.2px inner pearl highlight ring on top half of rim
    ring = np.exp(-(((d_in - 0.5 * ss) / (1.3 * ss)) ** 2)) * (1.0 - t_y[..., 0]) * 0.55
    canvas = blend_over(canvas, np.ones((H, W, 3), np.float32), ring * a_body)

    return downsample_4x(canvas)


def bake_recessed_well(
    w: int, h: int, pad: float, radius: float,
    top_col: str, bot_col: str,
    border_top: str, border_bot: str,
    shadow_strength: float = 0.14,
) -> np.ndarray:
    ss = 4
    W, H, X, Y = make_grid(w, h, ss)
    hx = (w * 0.5 - pad) * ss
    hy = (h * 0.5 - pad) * ss
    r = radius * ss
    bw = 2.5 * ss

    canvas = np.zeros((H, W, 4), np.float32)

    # Outer rim (darker top = carved-in bevel, brighter bottom = caught light!)
    d_out = sdf_round_rect(X, Y, hx, hy, r)
    a_out = 1.0 - smoothstep(-1.0, 1.0, d_out)
    t_y = np.clip((Y + hy) / max(2.0 * hy, 1.0), 0.0, 1.0)[..., None]
    b_rgb = hex_rgb(border_top) * (1.0 - t_y) + hex_rgb(border_bot) * t_y
    canvas = blend_over(canvas, b_rgb, a_out)

    # Inner recessed fill
    d_in = sdf_round_rect(X, Y, hx - bw, hy - bw, max(r - bw, 2.0 * ss))
    a_in = 1.0 - smoothstep(-1.0, 1.0, d_in)
    fill_rgb = hex_rgb(top_col) * (1.0 - t_y) + hex_rgb(bot_col) * t_y

    # Soft upper inner drop-shadow (makes tray feel genuinely recessed!)
    d_sh = sdf_round_rect(X, Y - 5.0 * ss, hx - bw, hy - bw, max(r - bw, 2.0 * ss))
    inner_sh = smoothstep(-10.0 * ss, 2.0 * ss, d_sh) * (1.0 - t_y[..., 0] * 0.85) * shadow_strength
    fill_rgb = fill_rgb * (1.0 - inner_sh[..., None])

    # Subtle radial warm spotlight in center
    rn = np.sqrt((X / max(hx, 1.0)) ** 2 + (Y / max(hy, 1.0)) ** 2)
    glow = np.exp(-(rn ** 2) * 1.6) * 0.045
    fill_rgb = np.clip(fill_rgb + glow[..., None], 0.0, 1.0)

    canvas = blend_over(canvas, fill_rgb, a_in)
    return downsample_4x(canvas)


def main() -> None:
    UI3D.mkdir(parents=True, exist_ok=True)
    baked = []

    # 1. Master Atelier Cabinet Board (Champagne-Rose Satin Double-Bevel Ivory Frame)
    arr = bake_plush_frame(
        256, 256, pad=5, radius=38, lip_h=8, border_w=7,
        top_col="#FFFDF9", bot_col="#FBF3EC",
        rim_top="#FFF8F0", rim_bot="#ECD4C8",
        lip_col="#D8B3B8", outer_stroke="#C69BA8",
        gloss_strength=0.22,
    )
    save_png(arr, UI3D / "atelier_board.png")
    baked.append(("atelier_board.png", arr))

    # 2. Elevated Couture Blueprint Card (Crisp Pearl-White with Soft Lavender-Champagne Cushion)
    arr = bake_plush_frame(
        224, 224, pad=5, radius=28, lip_h=6, border_w=4,
        top_col="#FFFFFF", bot_col="#FFF9F6",
        rim_top="#FFFFFF", rim_bot="#ECE0F2",
        lip_col="#D6C2E0", outer_stroke="#C5AED3",
        gloss_strength=0.18,
    )
    save_png(arr, UI3D / "atelier_card.png")
    baked.append(("atelier_card.png", arr))

    # 3. Recessed Soft Lavender-Blush Showcase Niche / Scroll Well
    arr = bake_recessed_well(
        192, 192, pad=3, radius=24,
        top_col="#EFE8FA", bot_col="#FBF3FA",
        border_top="#D5C4E8", border_bot="#FFFFFF",
        shadow_strength=0.13,
    )
    save_png(arr, UI3D / "atelier_niche.png")
    baked.append(("atelier_niche.png", arr))

    # 4. Unified Recessed Segmented Tab Bar Track
    arr = bake_recessed_well(
        224, 112, pad=3, radius=42,
        top_col="#E4D8F5", bot_col="#EFE6FA",
        border_top="#C6B4E2", border_bot="#FFFFFF",
        shadow_strength=0.16,
    )
    save_png(arr, UI3D / "atelier_tab_track.png")
    baked.append(("atelier_tab_track.png", arr))

    # 5. Soft Mint-Ivory Ingredient Chip (Enough Material)
    arr = bake_plush_frame(
        160, 64, pad=2, radius=26, lip_h=3, border_w=2.5,
        top_col="#F2FDF7", bot_col="#E2F7EC",
        rim_top="#B8EBD1", rim_bot="#8EDAB4",
        lip_col="#7CC9A3", outer_stroke="#73BE9A",
        gloss_strength=0.16,
    )
    save_png(arr, UI3D / "atelier_chip_ok.png")
    baked.append(("atelier_chip_ok.png", arr))

    # 6. Soft Rose-Blush Ingredient Chip (Short Material)
    arr = bake_plush_frame(
        160, 64, pad=2, radius=26, lip_h=3, border_w=2.5,
        top_col="#FFF5F7", bot_col="#FDE6EC",
        rim_top="#F6C1CE", rim_bot="#EBA0B3",
        lip_col="#DC8BA0", outer_stroke="#CF7D93",
        gloss_strength=0.16,
    )
    save_png(arr, UI3D / "atelier_chip_need.png")
    baked.append(("atelier_chip_need.png", arr))

    # 7. Compact Pearl Material Organizer Cell (Bottom Ribbon)
    arr = bake_plush_frame(
        144, 144, pad=3, radius=20, lip_h=4, border_w=3,
        top_col="#FFFFFF", bot_col="#FAF5FD",
        rim_top="#F5ECFC", rim_bot="#E0D1EE",
        lip_col="#CEBCE0", outer_stroke="#BCA8D2",
        gloss_strength=0.14,
    )
    save_png(arr, UI3D / "atelier_mat_slot.png")
    baked.append(("atelier_mat_slot.png", arr))

    # 8. Sculpted Champagne-Rose-Gold Header Title Plaque (Harmonized with curtains!)
    arr = bake_plush_frame(
        320, 112, pad=4, radius=46, lip_h=7, border_w=5,
        top_col="#FFE7A8", bot_col="#F6B856",
        rim_top="#FFF5D6", rim_bot="#E8A042",
        lip_col="#C97D28", outer_stroke="#A8611C",
        gloss_strength=0.34,
    )
    save_png(arr, UI3D / "atelier_header_plaque.png")
    baked.append(("atelier_header_plaque.png", arr))

    # 9. Sleek Status Badge — Owned (Warm Champagne-Gold Pill)
    arr = bake_plush_frame(
        160, 60, pad=2, radius=25, lip_h=3, border_w=2.5,
        top_col="#FFD86B", bot_col="#F2A72B",
        rim_top="#FFF0B8", rim_bot="#E08E1B",
        lip_col="#C27412", outer_stroke="#A66010",
        gloss_strength=0.30,
    )
    save_png(arr, UI3D / "atelier_badge_owned.png")
    baked.append(("atelier_badge_owned.png", arr))

    # 10. Sleek Status Badge — Ready to Craft (Candy Emerald Pill)
    arr = bake_plush_frame(
        160, 60, pad=2, radius=25, lip_h=3, border_w=2.5,
        top_col="#4AE09B", bot_col="#1DB873",
        rim_top="#9BF2C8", rim_bot="#139A5E",
        lip_col="#0E7D4C", outer_stroke="#0C693F",
        gloss_strength=0.30,
    )
    save_png(arr, UI3D / "atelier_badge_ready.png")
    baked.append(("atelier_badge_ready.png", arr))

    # Bake a quick visual QA preview contact sheet
    TMP.mkdir(exist_ok=True)
    cell = 220
    cols = 5
    rows = 2
    sheet = np.full((rows * cell, cols * cell, 4), [0.88, 0.85, 0.94, 1.0], np.float32)
    for idx, (name, im) in enumerate(baked):
        r, c = divmod(idx, cols)
        ih, iw = im.shape[:2]
        scale = min((cell - 24) / iw, (cell - 24) / ih)
        nw, nh = max(1, int(iw * scale)), max(1, int(ih * scale))
        ys = np.clip(np.round(np.linspace(0, ih - 1, nh)).astype(int), 0, ih - 1)
        xs = np.clip(np.round(np.linspace(0, iw - 1, nw)).astype(int), 0, iw - 1)
        rs = im[ys[:, None], xs[None, :]]
        y0 = r * cell + (cell - nh) // 2
        x0 = c * cell + (cell - nw) // 2
        bg = sheet[y0:y0 + nh, x0:x0 + nw]
        sheet[y0:y0 + nh, x0:x0 + nw] = blend_over(bg, rs[..., :3], rs[..., 3])
    save_png(sheet, TMP / "qa_atelier_ui_kit.png")
    print(f"✅ Baked {len(baked)} 4x-supersampled Atelier 9-slice sprites into {UI3D}")


if __name__ == "__main__":
    main()
