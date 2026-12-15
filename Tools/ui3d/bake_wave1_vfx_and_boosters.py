#!/usr/bin/env python3
"""Slice & bake Wave 1 studio-lit 3D boosters, optical black-canvas VFX sprites,
diamond wipe tile, low-steps cabinet alert rim, and subtle lane direction chevron."""
from __future__ import annotations

from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[2]
OUT_DIR = ROOT / "Assets/DressSort/AtlasSources/Ui3D"
ART_DIR = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")

BOOSTERS_SRC = ART_DIR / "wave1_boosters_3d_1797293462950.jpg"
VFX_SRC = ART_DIR / "wave1_vfx_black_sheet_1797293464415.jpg"
QA_OUT = ROOT / "tmp/wave1_assets_qa.png"


def flood_bg(is_bg: np.ndarray) -> np.ndarray:
    h, w = is_bg.shape
    vis = np.zeros((h, w), dtype=bool)
    q: deque[tuple[int, int]] = deque()
    for x in range(w):
        if is_bg[0, x]:
            vis[0, x] = True
            q.append((0, x))
        if is_bg[h - 1, x] and not vis[h - 1, x]:
            vis[h - 1, x] = True
            q.append((h - 1, x))
    for y in range(h):
        if is_bg[y, 0] and not vis[y, 0]:
            vis[y, 0] = True
            q.append((y, 0))
        if is_bg[y, w - 1] and not vis[y, w - 1]:
            vis[y, w - 1] = True
            q.append((y, w - 1))
    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not vis[ny, nx] and is_bg[ny, nx]:
                vis[ny, nx] = True
                q.append((ny, nx))
    return vis


def extract_white_icon(crop: Image.Image, target_size: int = 256, pad: int = 12) -> Image.Image:
    """Zero-halo flood-fill + white un-premultiply extraction for 3D icons on pure #FFFFFF."""
    rgb = np.asarray(crop.convert("RGB"), dtype=np.float32)
    lum = 0.299 * rgb[:, :, 0] + 0.587 * rgb[:, :, 1] + 0.114 * rgb[:, :, 2]
    chroma = rgb.max(axis=2) - rgb.min(axis=2)
    is_bg = (lum >= 242.0) & (chroma <= 14.0)
    bg = flood_bg(is_bg)

    alpha = np.where(bg, 0.0, 255.0).astype(np.float32)
    # Feather 2px neutral rim cleanly against white
    adj = np.zeros_like(bg)
    adj[1:, :] |= bg[:-1, :]
    adj[:-1, :] |= bg[1:, :]
    adj[:, 1:] |= bg[:, :-1]
    adj[:, :-1] |= bg[:, 1:]
    rim = (~bg) & adj
    if rim.any():
        neutral = np.clip(1.0 - chroma[rim] / 46.0, 0.0, 1.0)
        whiteness = np.clip((lum[rim] - 196.0) / 56.0, 0.0, 1.0) * neutral
        alpha[rim] = np.minimum(alpha[rim], np.clip((1.0 - whiteness) * 255.0, 0.0, 255.0))

    out_rgb = rgb.copy()
    edge = (alpha > 8.0) & (alpha < 252.0)
    if edge.any():
        af = alpha[edge] / 255.0
        for c in range(3):
            out_rgb[:, :, c][edge] = np.clip(
                (rgb[:, :, c][edge] - (1.0 - af) * 255.0) / np.maximum(af, 0.24), 0.0, 255.0
            )
    alpha[alpha < 10.0] = 0.0

    im = Image.fromarray(np.dstack([out_rgb, alpha]).astype(np.uint8), "RGBA")
    bbox = im.getbbox()
    trimmed = im.crop(bbox) if bbox else im
    inner = target_size - 2 * pad
    scale = min(inner / float(trimmed.width), inner / float(trimmed.height))
    nw, nh = max(1, int(round(trimmed.width * scale))), max(1, int(round(trimmed.height * scale)))
    res = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (target_size, target_size), (0, 0, 0, 0))
    canvas.paste(res, ((target_size - nw) // 2, (target_size - nh) // 2))
    return canvas


def extract_black_vfx(crop: Image.Image, max_w: int, max_h: int, gamma: float = 0.82, boost: float = 1.24) -> Image.Image:
    """Optical luminance-alpha extraction for monochrome white VFX on #000000 (0.0% dark fringe!)."""
    rgb = np.asarray(crop.convert("RGB"), dtype=np.float32) / 255.0
    # 1. Strip JPEG dark floor noise cleanly (<= 0.055)
    clean = np.clip((rgb - 0.055) / (1.0 - 0.055), 0.0, 1.0)
    cmax = clean.max(axis=2)
    alpha = np.clip(np.power(np.maximum(cmax, 1e-6), gamma) * boost, 0.0, 1.0)
    alpha[cmax < 0.025] = 0.0

    # 2. Pure luminous white RGB (tinted cleanly by Unity Image.color -> ZERO dusky outer halo on bright/mid boards!)
    out_rgb = np.ones_like(clean)
    # Keep tiny subtle 3D cloud shading only inside opaque puff core (>0.65)
    if gamma < 0.75:
        out_rgb = np.clip(0.88 + 0.12 * clean, 0.88, 1.0)

    rgba = np.dstack([out_rgb * 255.0, alpha * 255.0]).astype(np.uint8)
    im = Image.fromarray(rgba, "RGBA")
    bbox = im.getbbox()
    trimmed = im.crop(bbox) if bbox else im
    pad = 8
    scale = min((max_w - 2 * pad) / float(trimmed.width), (max_h - 2 * pad) / float(trimmed.height))
    nw, nh = max(1, int(round(trimmed.width * scale))), max(1, int(round(trimmed.height * scale)))
    res = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (max_w, max_h), (0, 0, 0, 0))
    canvas.paste(res, ((max_w - nw) // 2, (max_h - nh) // 2))
    return canvas


def render_wipe_diamond(size: int = 128, ss: int = 4) -> Image.Image:
    """Sleek beveled sky-blue diamond tile for Parking-Jam-Flow-style diagonal wave screen wipe."""
    S = size * ss
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) + 0.5
    cx = cy = S * 0.5
    # Manhattan distance for crisp diamond with tiny soft rounded corner
    dx = np.abs(xx - cx)
    dy = np.abs(yy - cy)
    half = S * 0.48
    d = (dx + dy) - half
    alpha = np.clip(0.5 - d / (1.4 * ss), 0.0, 1.0)
    inner = np.maximum(-d, 0.0) / half  # 0 at edge, 1 at center

    # Pure joyful royal sky blue (#50B4FF top -> #2986EB bottom) + subtle faceted inner bevel
    ny = np.clip((yy - (cy - half)) / (2.0 * half), 0.0, 1.0)[:, :, None]
    c_top = np.array([86.0, 184.0, 255.0], dtype=np.float32)
    c_bot = np.array([42.0, 134.0, 236.0], dtype=np.float32)
    rgb = c_top * (1.0 - ny) + c_bot * ny

    # Faceted inner highlight on upper-left edges, gentle shade on lower-right edges
    edge_band = np.clip(1.0 - inner / 0.14, 0.0, 1.0)
    upper_left = ((xx - cx) + (yy - cy) < 0).astype(np.float32)
    rgb = rgb + (255.0 - rgb) * (edge_band * upper_left * 0.24)[:, :, None]
    rgb = rgb * (1.0 - edge_band * (1.0 - upper_left) * 0.18)[:, :, None]

    rgba = np.dstack([np.clip(rgb, 0, 255), np.clip(alpha * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((size, size), Image.Resampling.LANCZOS)


def render_low_steps_glow(size: int = 256, ss: int = 2) -> Image.Image:
    """9-sliced soft inner crimson-coral glowing frame for diegetic low-moves wardrobe alert."""
    S = size * ss
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32) + 0.5
    d_edge = np.minimum(np.minimum(xx, S - xx), np.minimum(yy, S - yy))
    # Bright crisp inner rim fading smoothly inward (~38px at 256)
    band = 38.0 * ss
    t = np.clip(1.0 - d_edge / band, 0.0, 1.0)
    alpha = np.power(t, 1.85) * 0.92
    # Hot coral-red rim (#FF3B52) -> warm ruby core (#FF1F3D)
    rgb = np.zeros((S, S, 3), dtype=np.float32)
    rgb[:, :, 0] = 255.0
    rgb[:, :, 1] = 44.0 + 38.0 * np.power(t, 2.2)
    rgb[:, :, 2] = 66.0 + 26.0 * np.power(t, 2.2)
    rgba = np.dstack([rgb, np.clip(alpha * 255.0, 0, 255)]).astype(np.uint8)
    return Image.fromarray(rgba, "RGBA").resize((size, size), Image.Resampling.LANCZOS)


def render_lane_chevron(size: int = 64, ss: int = 4) -> Image.Image:
    """Clean minimalist downward-pointing rounded triangle indicator (like Parking Jam Flow lane chevrons)."""
    S = size * ss
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im)
    p1 = (int(S * 0.18), int(S * 0.24))
    p2 = (int(S * 0.82), int(S * 0.24))
    p3 = (int(S * 0.50), int(S * 0.78))
    draw.polygon([p1, p2, p3], fill=(255, 255, 255, 225))
    im = im.filter(ImageFilter.GaussianBlur(1.2))
    return im.resize((size, size), Image.Resampling.LANCZOS)


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    # 1. Slice 3 Studio-Lit 3D Boosters (Swap, Undo, Shuffle)
    bs = Image.open(BOOSTERS_SRC).convert("RGB")
    bw, bh = bs.size
    thirds = [
        ("berry_swap",    (0, 0, int(bw * 0.34), bh)),
        ("berry_undo",    (int(bw * 0.34), 0, int(bw * 0.66), bh)),
        ("berry_shuffle", (int(bw * 0.66), 0, bw, bh)),
    ]
    boosters = {}
    for name, box in thirds:
        ic = extract_white_icon(bs.crop(box), target_size=256, pad=14)
        ic.save(OUT_DIR / f"{name}.png")
        boosters[name] = ic

    # 2. Extract 4 Pure Black-Canvas Optical VFX Sprites
    vs = Image.open(VFX_SRC).convert("RGB")
    vw, vh = vs.size
    mx, my = vw // 2, vh // 2
    vfx_beam = extract_black_vfx(vs.crop((0, 0, mx, my)), 256, 512, gamma=0.76, boost=1.28)
    vfx_burst = extract_black_vfx(vs.crop((mx, 0, vw, my)), 384, 384, gamma=0.76, boost=1.26)
    vfx_trail = extract_black_vfx(vs.crop((0, my, mx, vh)), 384, 256, gamma=0.80, boost=1.22)
    vfx_puff = extract_black_vfx(vs.crop((mx, my, vw, vh)), 320, 320, gamma=0.72, boost=1.32)

    vfx_beam.save(OUT_DIR / "fx_vfx_beam.png")
    vfx_burst.save(OUT_DIR / "fx_vfx_starburst.png")
    vfx_trail.save(OUT_DIR / "fx_vfx_trail.png")
    vfx_puff.save(OUT_DIR / "fx_vfx_puff.png")

    # 3. Bake Diamond Wipe Tile, Low-Steps Cabinet Alert Glow, and Lane Chevron
    diamond = render_wipe_diamond(128)
    low_glow = render_low_steps_glow(256)
    chevron = render_lane_chevron(64)
    diamond.save(OUT_DIR / "wipe_diamond.png")
    low_glow.save(OUT_DIR / "low_steps_glow.png")
    chevron.save(OUT_DIR / "lane_chevron.png")

    # 4. Build QA Contact Sheet on Real French Blue (#78A0D3) & Periwinkle Lavender (#B6BEED)
    qa = Image.new("RGBA", (1360, 760), (120, 160, 211, 255))
    draw = ImageDraw.Draw(qa)
    draw.rectangle([680, 0, 1360, 760], fill=(182, 190, 237, 255))

    pad_im = Image.open(OUT_DIR / "sunlit_booster_pad.png").convert("RGBA").resize((180, 180), Image.Resampling.LANCZOS)
    for i, key in enumerate(("berry_swap", "berry_undo", "berry_shuffle")):
        x = 40 + i * 210
        qa.alpha_composite(pad_im, (x, 44))
        ic = boosters[key].resize((148, 148), Image.Resampling.LANCZOS)
        qa.alpha_composite(ic, (x + 16, 60))

    # Show tinted Additive-simulated beam & burst on French Blue & Periwinkle Lavender!
    def tint_im(im: Image.Image, rgb_tint: tuple[int, int, int]) -> Image.Image:
        arr = np.asarray(im, dtype=np.float32)
        for c in range(3):
            arr[:, :, c] = np.clip(arr[:, :, c] * (rgb_tint[c] / 255.0) * 1.15 + arr[:, :, c] * 0.22, 0, 255)
        return Image.fromarray(arr.astype(np.uint8), "RGBA")

    qa.alpha_composite(tint_im(vfx_beam, (255, 222, 46)).resize((150, 380), Image.Resampling.LANCZOS), (48, 280))
    qa.alpha_composite(tint_im(vfx_burst, (255, 92, 148)).resize((220, 220), Image.Resampling.LANCZOS), (230, 320))
    qa.alpha_composite(tint_im(vfx_trail, (255, 232, 120)).resize((220, 146), Image.Resampling.LANCZOS), (440, 360))

    qa.alpha_composite(tint_im(vfx_beam, (176, 84, 255)).resize((150, 380), Image.Resampling.LANCZOS), (720, 280))
    qa.alpha_composite(vfx_puff.resize((180, 180), Image.Resampling.LANCZOS), (910, 320))
    qa.alpha_composite(diamond.resize((120, 120), Image.Resampling.LANCZOS), (1140, 60))
    qa.alpha_composite(low_glow.resize((220, 220), Image.Resampling.LANCZOS), (1100, 240))
    qa.alpha_composite(chevron.resize((52, 52), Image.Resampling.LANCZOS), (960, 110))

    draw.text((24, 12), "Wave 1 QA: 3D Boosters + Optical Black-Canvas VFX on French Blue (L) & Lavender (R)", fill=(255, 255, 255, 255))
    qa.save(QA_OUT)
    print("Wave 1 Boosters & Optical VFX baked ->", QA_OUT)


if __name__ == "__main__":
    main()
