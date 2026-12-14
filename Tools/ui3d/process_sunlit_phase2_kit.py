#!/usr/bin/env python3
"""Process Phase 2 Full-Game Sunlit Boutique UI Art Kit (Scheme A).

Replaces all remaining legacy blueberry/purple UI sprites across DressUp, Workshop,
Reward, Pack, CheckIn, Quest, Rank, Club, Pause, Fail & Lesson with 100% unified
Sunlit Peach-Cream x Sky-Mint x Butter-Oak Boutique 3D tactile art.

Outputs dark-gray QC contact sheet for visual verification before SpriteAtlas packing.
"""
from __future__ import annotations

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART_DIR = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")
UI_DIR = Path("Assets/DressSort/AtlasSources/Ui3D")
QC_OUT = ART_DIR / "scratch" / "phase2_kit_qc.png"


def flood_cutout_white(im: Image.Image, luma_thresh: float = 242.0, sat_thresh: float = 20.0,
                       feather_px: int = 2) -> Image.Image:
    """Outer-border flood-fill cutout on pure white background.

    Preserves 100% of cream/white interiors while decontaminating anti-aliased white fringes.
    """
    rgba = im.convert("RGBA")
    arr = np.array(rgba, dtype=np.float32)
    h, w, _ = arr.shape
    r, g, b = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    sat = np.maximum(np.maximum(r, g), b) - np.minimum(np.minimum(r, g), b)
    is_white = (luma >= luma_thresh) & (sat <= sat_thresh)

    bg = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        if is_white[0, x]:
            bg[0, x] = True
            q.append((0, x))
        if is_white[h - 1, x] and not bg[h - 1, x]:
            bg[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_white[y, 0] and not bg[y, 0]:
            bg[y, 0] = True
            q.append((y, 0))
        if is_white[y, w - 1] and not bg[y, w - 1]:
            bg[y, w - 1] = True
            q.append((y, w - 1))

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not bg[ny, nx] and is_white[ny, nx]:
                bg[ny, nx] = True
                q.append((ny, nx))

    # Also treat soft drop shadow very close to white outside the hard object as soft edge
    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)

    # Dilate bg 2px inward to detect anti-aliased fringe pixels & un-premultiply white
    bg_img = Image.fromarray((bg.astype(np.uint8) * 255), mode="L")
    fringe_dil = np.array(bg_img.filter(ImageFilter.MaxFilter(2 * feather_px + 1))) > 0
    fringe = fringe_dil & (~bg)
    # Estimate soft alpha on fringe based on closeness to pure white
    dist_white = np.sqrt(((255.0 - r) ** 2 + (255.0 - g) ** 2 + (255.0 - b) ** 2) / 3.0)
    soft_a = np.clip((dist_white - 4.0) / 48.0, 0.0, 1.0)
    # Only fade pixels that are genuinely bright-white blended
    fringe_blend = fringe & (luma > 205.0) & (sat < 42.0)
    alpha[fringe_blend] = soft_a[fringe_blend] * 255.0

    # Color decontamination against white background on semi-transparent fringe
    a_norm = np.clip(alpha / 255.0, 0.0, 1.0)
    decon = fringe_blend & (a_norm > 0.04) & (a_norm < 0.99)
    for c in range(3):
        ch = arr[:, :, c]
        ch[decon] = np.clip((ch[decon] - (1.0 - a_norm[decon]) * 255.0) / a_norm[decon], 0.0, 255.0)
        arr[:, :, c] = ch
    arr[:, :, 3] = alpha

    out = Image.fromarray(arr.astype(np.uint8), mode="RGBA")
    bbox = out.getbbox()
    if bbox:
        out = out.crop(bbox)
    return out


def fit_canvas(im: Image.Image, target_size: tuple[int, int], pad: int = 4, stretch: bool = False) -> Image.Image:
    tw, th = target_size
    if stretch:
        return im.resize((tw, th), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (tw, th), (0, 0, 0, 0))
    iw, ih = im.size
    scale = min((tw - pad * 2) / max(1, iw), (th - pad * 2) / max(1, ih))
    nw, nh = max(1, int(round(iw * scale))), max(1, int(round(ih * scale)))
    resized = im.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas.alpha_composite(resized, ((tw - nw) // 2, (th - nh) // 2))
    return canvas


def extract_hero_sheets() -> None:
    # 1. Pause (left) & Lesson (right) sheet
    pl = Image.open(ART_DIR / "sunlit_pause_lesson_sheet_1797245657828.jpg").convert("RGB")
    pw, ph = pl.size
    left_raw = pl.crop((0, 0, pw // 2, ph))
    right_raw = pl.crop((pw // 2, 0, pw, ph))

    pause_cut = flood_cutout_white(left_raw, luma_thresh=240.0, sat_thresh=22.0)
    fit_canvas(pause_cut, (760, 950), pad=6).save(UI_DIR / "lobby_break.png")

    lesson_cut = flood_cutout_white(right_raw, luma_thresh=240.0, sat_thresh=22.0)
    fit_canvas(lesson_cut, (882, 1004), pad=6).save(UI_DIR / "atelier_lesson.png")

    # 2. Ribbon (top) & Salon Frame (bottom) sheet (trim light-gray outer drop shadow on #FFFFFF)
    rs = Image.open(ART_DIR / "sunlit_ribbon_salon_sheet_1797245658180.jpg").convert("RGB")
    rw, rh = rs.size
    ribbon_raw = rs.crop((0, 0, rw, int(rh * 0.40)))
    salon_raw = rs.crop((0, int(rh * 0.40), rw, rh))

    ribbon_cut = flood_cutout_white(ribbon_raw, luma_thresh=190.0, sat_thresh=38.0, feather_px=2)
    fit_canvas(ribbon_cut, (860, 270), pad=6).save(UI_DIR / "soft_ribbon.png")

    salon_cut = flood_cutout_white(salon_raw, luma_thresh=185.0, sat_thresh=38.0, feather_px=2)
    # Match exact 540x720 portrait modal aspect cleanly
    fit_canvas(salon_cut, (540, 720), pad=6, stretch=True).save(UI_DIR / "salon_frame.png")

    # 3. Sunlit Peach-Gold Celebration Backdrop -> soft_theatre.png (512x896)
    bg = Image.open(ART_DIR / "sunlit_reward_backdrop_1797245677263.jpg").convert("RGBA")
    bg.resize((512, 896), Image.Resampling.LANCZOS).save(UI_DIR / "soft_theatre.png")


def make_ssaa_pill(size: tuple[int, int], top_rgb, bot_rgb, rim_rgb, lip_rgb,
                   radius_ratio: float = 0.48, gloss: float = 0.34,
                   pad_x: int = 8, pad_y: int = 10) -> Image.Image:
    """4x SSAA glossy tactile 3D boutique pill button / bar using pure alpha_composite."""
    S = 4
    w, h = size
    W, H = w * S, h * S
    px, py = pad_x * S, pad_y * S
    bw, bh = W - px * 2, H - py * 2
    rad = int(min(bw, bh) * radius_ratio)

    def rrect_mask(x0, y0, x1, y1, r):
        m = Image.new("L", (W, H), 0)
        ImageDraw.Draw(m).rounded_rectangle([x0, y0, x1, y1], radius=r, fill=255)
        return m

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # 1. Outer crisp shadow-lip / 3D bottom thickness
    lip_h = max(8, int(bh * 0.11))
    lip_mask = rrect_mask(px, py + lip_h, W - px, H - py + int(lip_h * 0.35), rad)
    lip_layer = Image.new("RGBA", (W, H), (*lip_rgb, 255))
    lip_layer.putalpha(lip_mask)
    canvas = Image.alpha_composite(canvas, lip_layer)

    # 2. Outer rim bezel
    rim_mask = rrect_mask(px, py, W - px, H - py - int(lip_h * 0.4), rad)
    rim_layer = Image.new("RGBA", (W, H), (*rim_rgb, 255))
    rim_layer.putalpha(rim_mask)
    canvas = Image.alpha_composite(canvas, rim_layer)

    # 3. Inner vertical gradient fill
    inset = max(6, int(min(bw, bh) * 0.06))
    ix0, iy0 = px + inset, py + inset
    ix1, iy1 = W - px - inset, H - py - int(lip_h * 0.4) - inset
    irad = max(4, rad - inset)
    inner_mask = rrect_mask(ix0, iy0, ix1, iy1, irad)

    y_lin = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    y_norm = np.clip((y_lin - iy0 / H) / max(1e-4, (iy1 - iy0) / H), 0.0, 1.0)
    grad = np.zeros((H, W, 4), dtype=np.uint8)
    for c in range(3):
        col = top_rgb[c] * (1.0 - y_norm) + bot_rgb[c] * y_norm
        grad[:, :, c] = np.clip(col, 0, 255).astype(np.uint8)
    grad[:, :, 3] = np.array(inner_mask)
    canvas = Image.alpha_composite(canvas, Image.fromarray(grad, mode="RGBA"))

    # 4. Soft sunlit upper specular pillow (clipped cleanly to inner_mask!)
    if gloss > 0.01:
        gh = max(12, int((iy1 - iy0) * 0.40))
        gx_pad = max(10, int(irad * 0.48))
        g_mask = rrect_mask(ix0 + gx_pad, iy0 + int(inset * 0.6),
                            ix1 - gx_pad, iy0 + int(inset * 0.6) + gh,
                            max(4, gh // 2))
        g_mask = g_mask.filter(ImageFilter.GaussianBlur(radius=S * 1.4))
        # Intersect with inner_mask to guarantee zero alpha bleed
        gm_arr = (np.array(g_mask, dtype=np.float32) / 255.0) * (np.array(inner_mask, dtype=np.float32) / 255.0)
        g_rgba = np.zeros((H, W, 4), dtype=np.uint8)
        g_rgba[:, :, 0] = 255
        g_rgba[:, :, 1] = 252
        g_rgba[:, :, 2] = 242
        g_rgba[:, :, 3] = np.clip(gm_arr * gloss * 255.0, 0, 255).astype(np.uint8)
        canvas = Image.alpha_composite(canvas, Image.fromarray(g_rgba, mode="RGBA"))

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_ssaa_panel(size: tuple[int, int], outer_top, outer_bot, inner_top, inner_bot,
                    rim_px: int, radius_px: int, recessed: bool = False,
                    inner_stroke=None) -> Image.Image:
    """4x SSAA 9-slice boutique panel / card / recessed niche with exact corner geometry."""
    S = 4
    w, h = size
    W, H = w * S, h * S
    R = radius_px * S
    B = rim_px * S

    def rrect_mask(x0, y0, x1, y1, r):
        m = Image.new("L", (W, H), 0)
        ImageDraw.Draw(m).rounded_rectangle([x0, y0, x1, y1], radius=r, fill=255)
        return m

    def vgrad_layer(mask_img, c_top, c_bot, y0, y1):
        y_lin = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
        t = np.clip((y_lin - y0 / H) / max(1e-4, (y1 - y0) / H), 0.0, 1.0)
        arr = np.zeros((H, W, 4), dtype=np.uint8)
        for c in range(3):
            arr[:, :, c] = np.clip(c_top[c] * (1.0 - t) + c_bot[c] * t, 0, 255).astype(np.uint8)
        arr[:, :, 3] = np.array(mask_img)
        return Image.fromarray(arr, mode="RGBA")

    pad = 2 * S
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    outer_m = rrect_mask(pad, pad, W - pad, H - pad, R)
    canvas = Image.alpha_composite(canvas, vgrad_layer(outer_m, outer_top, outer_bot, pad, H - pad))

    # Optional thin inner champagne highlight bead
    if inner_stroke is not None:
        m_st = rrect_mask(pad + B - 2 * S, pad + B - 2 * S,
                          W - pad - B + 2 * S, H - pad - B + 2 * S, max(4, R - B + 2 * S))
        st_layer = Image.new("RGBA", (W, H), (*inner_stroke, 255))
        st_layer.putalpha(m_st)
        canvas = Image.alpha_composite(canvas, st_layer)

    # Inner body
    in_y_off = int(1.5 * S) if recessed else 0
    inner_m = rrect_mask(pad + B, pad + B + in_y_off, W - pad - B, H - pad - B, max(4, R - B))
    canvas = Image.alpha_composite(canvas, vgrad_layer(inner_m, inner_top, inner_bot, pad + B, H - pad - B))

    # Soft inner top shadow if recessed well
    if recessed:
        sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
        inner_arr = np.array(inner_m, dtype=np.float32) / 255.0
        # Shift mask down by 4*S to paint soft inner top edge shadow
        shifted = np.zeros_like(inner_arr)
        shift_px = max(4, 3 * S)
        shifted[shift_px:, :] = inner_arr[:-shift_px, :]
        edge = np.clip(inner_arr * (1.0 - shifted), 0.0, 1.0)
        edge_img = Image.fromarray((edge * 255).astype(np.uint8), mode="L").filter(ImageFilter.GaussianBlur(radius=3 * S))
        ea = (np.array(edge_img, dtype=np.float32) / 255.0) * inner_arr
        sa = np.zeros((H, W, 4), dtype=np.uint8)
        sa[:, :, 0], sa[:, :, 1], sa[:, :, 2] = 110, 96, 82
        sa[:, :, 3] = np.clip(ea * 0.28 * 255.0, 0, 255).astype(np.uint8)
        canvas = Image.alpha_composite(canvas, Image.fromarray(sa, mode="RGBA"))

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def retone_garment_cover() -> None:
    """Retone legacy purple atelier_cover.png -> frosted sky-mint boutique garment bag (keep golden hanger/zipper)."""
    p = UI_DIR / "atelier_cover.png"
    im = Image.open(p).convert("RGBA")
    arr = np.array(im, dtype=np.float32)
    r, g, b, a = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2], arr[:, :, 3]
    # Purple pixels have B and R noticeably higher than G (while gold zipper/hanger has R,G >> B)
    is_purple = (a > 10) & (b > g * 1.05) & (b > 95)
    # Luminance of purple fabric
    luma = 0.299 * r + 0.587 * g + 0.114 * b
    # Map purple fabric -> luminous frosted sky-mint (#7CD7CE -> #CFEBE6 highlights)
    norm = np.clip(luma / 220.0, 0.22, 1.08)
    mint_r = np.clip(118.0 * norm + 34.0 * (norm ** 2), 0, 255)
    mint_g = np.clip(212.0 * norm + 26.0 * (norm ** 2), 0, 255)
    mint_b = np.clip(204.0 * norm + 26.0 * (norm ** 2), 0, 255)
    # Soft blend factor so zipper/fabric seam stays anti-aliased
    w = np.clip((b - g * 1.02) / 28.0, 0.0, 1.0) * (a > 10)
    arr[:, :, 0] = r * (1.0 - w) + mint_r * w
    arr[:, :, 1] = g * (1.0 - w) + mint_g * w
    arr[:, :, 2] = b * (1.0 - w) + mint_b * w
    Image.fromarray(arr.astype(np.uint8), mode="RGBA").save(p)


def build_ssaa_kit() -> None:
    # 1. DressUp bottom 45% drawer (256x254, border=52): Warm Butter-Oak rim + Airy Ivory-Cream interior
    make_ssaa_panel(
        (256, 254),
        outer_top=(228, 178, 122), outer_bot=(186, 132, 82),
        inner_top=(255, 251, 244), inner_bot=(248, 237, 222),
        rim_px=12, radius_px=38, recessed=False, inner_stroke=(250, 232, 200),
    ).save(UI_DIR / "lobby_panel.png")

    # 2. DressUp item card slot & bead tray (256x250, border=52): Crisp Sky-Mint & Porcelain boutique tile
    make_ssaa_panel(
        (256, 250),
        outer_top=(184, 222, 214), outer_bot=(154, 200, 192),
        inner_top=(246, 253, 251), inner_bot=(224, 244, 239),
        rim_px=7, radius_px=34, recessed=True, inner_stroke=(255, 255, 255),
    ).save(UI_DIR / "lobby_slot.png")

    # 3. Workshop recessed showcase well (192x192, border=44): Soft Sky-Mint Porcelain niche
    make_ssaa_panel(
        (192, 192),
        outer_top=(196, 226, 218), outer_bot=(172, 210, 202),
        inner_top=(238, 250, 247), inner_bot=(218, 240, 235),
        rim_px=6, radius_px=28, recessed=True,
    ).save(UI_DIR / "atelier_niche.png")

    # 4. Workshop segmented tab track & neutral pill (224x112, border=56/36): Warm Sand-Oatmeal well
    make_ssaa_panel(
        (224, 112),
        outer_top=(216, 196, 176), outer_bot=(232, 216, 198),
        inner_top=(239, 227, 212), inner_bot=(247, 239, 228),
        rim_px=5, radius_px=44, recessed=True,
    ).save(UI_DIR / "atelier_tab_track.png")

    # 5. Workshop bottom 1x8 material slot (144x144, border=34): Warm Ivory Porcelain with Champagne rim
    make_ssaa_panel(
        (144, 144),
        outer_top=(226, 200, 170), outer_bot=(202, 170, 138),
        inner_top=(255, 253, 248), inner_bot=(250, 242, 230),
        rim_px=6, radius_px=24, recessed=False, inner_stroke=(255, 250, 240),
    ).save(UI_DIR / "atelier_mat_slot.png")

    # 5b. Warm champagne-ivory workshop board & unified row card (eliminates last lavender bottom bevel)
    make_ssaa_panel(
        (256, 256),
        outer_top=(234, 212, 186), outer_bot=(214, 186, 156),
        inner_top=(255, 252, 246), inner_bot=(251, 243, 232),
        rim_px=8, radius_px=38, recessed=False, inner_stroke=(255, 253, 248),
    ).save(UI_DIR / "atelier_board.png")

    make_ssaa_panel(
        (224, 224),
        outer_top=(236, 216, 192), outer_bot=(216, 190, 162),
        inner_top=(255, 253, 249), inner_bot=(253, 247, 238),
        rim_px=7, radius_px=32, recessed=False, inner_stroke=(255, 255, 252),
    ).save(UI_DIR / "atelier_card.png")

    # 6. Sunlit Aqua-Teal Porcelain capsules (replaces harsh cobalt soft_bar_blue & lobby_blue)
    aqua_bar = make_ssaa_pill(
        (508, 140),
        top_rgb=(98, 222, 214), bot_rgb=(36, 174, 170),
        rim_rgb=(172, 244, 236), lip_rgb=(24, 132, 134),
        radius_ratio=0.48, gloss=0.36, pad_x=10, pad_y=12,
    )
    aqua_bar.save(UI_DIR / "soft_bar_blue.png")
    make_ssaa_pill(
        (576, 158),
        top_rgb=(98, 222, 214), bot_rgb=(36, 174, 170),
        rim_rgb=(172, 244, 236), lip_rgb=(24, 132, 134),
        radius_ratio=0.48, gloss=0.36, pad_x=10, pad_y=12,
    ).save(UI_DIR / "lobby_blue.png")

    # 7. Sunlit Honey-Butter Gold capsules & today tile (replaces flat neon orange mango/gold)
    make_ssaa_pill(
        (508, 140),
        top_rgb=(255, 216, 102), bot_rgb=(242, 166, 38),
        rim_rgb=(255, 240, 176), lip_rgb=(196, 118, 22),
        radius_ratio=0.48, gloss=0.36, pad_x=10, pad_y=12,
    ).save(UI_DIR / "soft_bar_mango.png")
    make_ssaa_pill(
        (576, 146),
        top_rgb=(255, 216, 102), bot_rgb=(242, 166, 38),
        rim_rgb=(255, 240, 176), lip_rgb=(196, 118, 22),
        radius_ratio=0.48, gloss=0.36, pad_x=10, pad_y=12,
    ).save(UI_DIR / "lobby_gold.png")
    make_ssaa_panel(
        (220, 218),
        outer_top=(255, 224, 118), outer_bot=(232, 160, 38),
        inner_top=(255, 244, 198), inner_bot=(255, 224, 138),
        rim_px=10, radius_px=34, recessed=False, inner_stroke=(255, 250, 225),
    ).save(UI_DIR / "soft_mango.png")

    # 8. Warm Caramel-Taupe neutral bar (replaces dark indigo soft_bar_slate)
    make_ssaa_pill(
        (508, 140),
        top_rgb=(172, 140, 126), bot_rgb=(132, 102, 90),
        rim_rgb=(210, 186, 172), lip_rgb=(96, 70, 62),
        radius_ratio=0.48, gloss=0.22, pad_x=10, pad_y=12,
    ).save(UI_DIR / "soft_bar_slate.png")

    # 9. Warm Apricot-Peach secondary pill (replaces purple lobby_lilac)
    make_ssaa_pill(
        (576, 136),
        top_rgb=(255, 186, 146), bot_rgb=(240, 134, 96),
        rim_rgb=(255, 224, 200), lip_rgb=(196, 92, 62),
        radius_ratio=0.48, gloss=0.32, pad_x=10, pad_y=12,
    ).save(UI_DIR / "lobby_lilac.png")

    # 10. Retone purple garment cover -> frosted sky-mint
    retone_garment_cover()


def render_qc_sheet() -> None:
    keys = [
        "lobby_break", "atelier_lesson", "soft_ribbon", "salon_frame", "soft_theatre",
        "lobby_panel", "lobby_slot", "atelier_niche", "atelier_tab_track", "atelier_mat_slot",
        "soft_bar_blue", "lobby_blue", "soft_bar_mango", "lobby_gold", "soft_mango",
        "soft_bar_slate", "lobby_lilac", "atelier_cover",
    ]
    cols, cw, ch = 6, 220, 220
    rows = (len(keys) + cols - 1) // cols
    sheet = Image.new("RGBA", (cols * cw, rows * ch), (42, 46, 56, 255))
    draw = ImageDraw.Draw(sheet)
    for idx, k in enumerate(keys):
        r, c = divmod(idx, cols)
        x0, y0 = c * cw, r * ch
        im = Image.open(UI_DIR / f"{k}.png").convert("RGBA")
        im.thumbnail((cw - 18, ch - 34), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (x0 + (cw - im.width) // 2, y0 + 24 + (ch - 34 - im.height) // 2))
        draw.rectangle([x0, y0, x0 + cw - 1, y0 + ch - 1], outline=(76, 82, 98, 255))
        draw.text((x0 + 6, y0 + 4), k, fill=(255, 245, 210, 255))
    QC_OUT.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(QC_OUT)
    print(f"Processed {len(keys)} Phase 2 Sunlit Boutique sprites -> QC sheet: {QC_OUT}")


if __name__ == "__main__":
    extract_hero_sheets()
    build_ssaa_kit()
    render_qc_sheet()
