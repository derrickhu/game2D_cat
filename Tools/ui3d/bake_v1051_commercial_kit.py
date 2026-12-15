#!/usr/bin/env python3
"""
Bake v1.0.51 commercial-grade studio-lit 3D UI & Wardrobe assets with zero white halo,
interior-hole precision (hanger triangle & pouch handle loop), and real-backdrop QA sheet.
Run with: /usr/bin/python3 Tools/ui3d/bake_v1051_commercial_kit.py
"""
from collections import deque
from pathlib import Path
import numpy as np
from PIL import Image, ImageFilter

ART_DIR = Path("/Users/rosa/.gemini/antigravity/brain/2e5ca8e2-417a-4bb6-817d-0f77c2b1914e")
OUT_DIR = Path("/Users/rosa/rosa_games/game2D_cat/Assets/DressSort/AtlasSources/Ui3D")
QA_OUT = Path("/Users/rosa/rosa_games/game2D_cat/tmp/v1051_assets_qa.png")

BOOSTERS_SRC = ART_DIR / "booster_bases_3d_sheet_1797338201019.jpg"
PROPS_SRC    = ART_DIR / "wardrobe_props_3d_sheet_1797338201777.jpg"
TILE_SRC     = ART_DIR / "boutique_tile_and_card_sheet_1797338230122.jpg"


def flood_bg_mask(arr: np.ndarray, extra_seeds=(), white_thresh: float = 240.0, chroma_thresh: float = 16.0) -> np.ndarray:
    """Connected-component flood fill from borders + optional interior white-hole seeds."""
    h, w, _ = arr.shape
    luma = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    chroma = np.max(arr, axis=2) - np.min(arr, axis=2)
    is_white = (luma >= white_thresh) & (chroma <= chroma_thresh)

    bg = np.zeros((h, w), dtype=bool)
    q = deque()
    for x in range(w):
        if is_white[0, x]:
            bg[0, x] = True; q.append((0, x))
        if is_white[h - 1, x]:
            bg[h - 1, x] = True; q.append((h - 1, x))
    for y in range(h):
        if is_white[y, 0] and not bg[y, 0]:
            bg[y, 0] = True; q.append((y, 0))
        if is_white[y, w - 1] and not bg[y, w - 1]:
            bg[y, w - 1] = True; q.append((y, w - 1))

    for sx_f, sy_f in extra_seeds:
        sx = int(round(sx_f * (w - 1)))
        sy = int(round(sy_f * (h - 1)))
        # Search tiny 15x15 neighborhood in case seed lands slightly off
        found = False
        for dy in range(-8, 9):
            for dx in range(-8, 9):
                ny, nx = sy + dy, sx + dx
                if 0 <= ny < h and 0 <= nx < w and is_white[ny, nx] and not bg[ny, nx]:
                    bg[ny, nx] = True
                    q.append((ny, nx))
                    found = True
                    break
            if found:
                break

    while q:
        cy, cx = q.popleft()
        for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
            if 0 <= ny < h and 0 <= nx < w and not bg[ny, nx] and is_white[ny, nx]:
                bg[ny, nx] = True
                q.append((ny, nx))
    return bg


def extract_clean_3d(
    crop: Image.Image,
    out_w: int,
    out_h: int,
    pad: int = 10,
    extra_seeds=(),
    white_thresh: float = 238.0,
    chroma_thresh: float = 18.0,
    strip_drop_shadow: bool = True,
    shadow_luma: float = 192.0,
    shadow_chroma: float = 20.0,
    shave_px: int = 1,
    soft_radius: float = 0.75,
) -> Image.Image:
    """Clean white-backdrop 3D studio sprite cutout with anti-aliased de-haloed fringe."""
    arr = np.asarray(crop.convert("RGB"), dtype=np.float32)
    h, w, _ = arr.shape
    luma = 0.299 * arr[:, :, 0] + 0.587 * arr[:, :, 1] + 0.114 * arr[:, :, 2]
    chroma = np.max(arr, axis=2) - np.min(arr, axis=2)

    # First flood fill pure white
    bg = flood_bg_mask(arr, extra_seeds=extra_seeds, white_thresh=white_thresh, chroma_thresh=chroma_thresh)

    # Optionally absorb soft grey studio drop shadow directly touching the white backdrop
    if strip_drop_shadow:
        is_shadow = (luma >= shadow_luma) & (chroma <= shadow_chroma)
        # BFS outward from bg into soft pale-grey cast shadow pixels
        q = deque()
        padded = np.pad(bg, 1, constant_values=False)
        adj = padded[:-2, 1:-1] | padded[2:, 1:-1] | padded[1:-1, :-2] | padded[1:-1, 2:]
        start = (~bg) & adj & is_shadow
        ys, xs = np.where(start)
        for y, x in zip(ys, xs):
            bg[y, x] = True
            q.append((y, x))
        while q:
            cy, cx = q.popleft()
            for ny, nx in ((cy - 1, cx), (cy + 1, cx), (cy, cx - 1), (cy, cx + 1)):
                if 0 <= ny < h and 0 <= nx < w and not bg[ny, nx] and is_shadow[ny, nx]:
                    bg[ny, nx] = True
                    q.append((ny, nx))

    # Shave 1.5px neutral grey fringe cleanly off colored objects so zero white/grey rim survives
    if shave_px > 0:
        from PIL import ImageOps
        fg_im = Image.fromarray(((~bg).astype(np.uint8)) * 255, "L")
        eroded = np.asarray(fg_im.filter(ImageFilter.MinFilter(size=shave_px * 2 + 1)), dtype=np.uint8) > 127
        # Only shave boundary pixels that are bright/neutral (leave saturated object pixels intact!)
        boundary = (~bg) & (~eroded)
        bg = bg | (boundary & ((luma > 150.0) | (chroma < 26.0)))

    fg = (~bg).astype(np.float32)
    # 1px gentle alpha feather on the boundary to remove stair-stepping while keeping edges razor crisp
    alpha_im = Image.fromarray((fg * 255).astype(np.uint8), "L")
    if soft_radius > 0:
        alpha_im = alpha_im.filter(ImageFilter.GaussianBlur(radius=soft_radius))
    alpha = np.asarray(alpha_im, dtype=np.float32) / 255.0
    # Tighten alpha curve so interior stays 1.0 and outside drops cleanly to 0.0
    alpha = np.clip((alpha - 0.18) / 0.68, 0.0, 1.0)
    alpha[bg] = np.minimum(alpha[bg], 0.0)

    # Un-premultiply anti-aliased fringe against pure white background so zero white halo remains!
    # For pixels near the boundary where alpha in (0.02, 0.98), solve rgb_obs = a*rgb_true + (1-a)*255
    fringe = (alpha > 0.02) & (alpha < 0.98)
    rgb = arr.copy()
    a_safe = np.maximum(alpha, 0.25)[..., None]
    unprem = np.clip((rgb - (1.0 - alpha[..., None]) * 255.0) / a_safe, 0.0, 255.0)
    rgb = np.where(fringe[..., None], unprem, rgb)

    rgba = np.dstack([rgb, alpha * 255.0]).astype(np.uint8)
    im = Image.fromarray(rgba, "RGBA")

    # Tight bounding-box crop
    a_mask = alpha > 0.08
    ys, xs = np.where(a_mask)
    if len(xs) == 0:
        return Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    im = im.crop((int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))

    # Fit into (out_w, out_h) preserving aspect ratio
    avail_w = out_w - pad * 2
    avail_h = out_h - pad * 2
    scale = min(avail_w / im.width, avail_h / im.height)
    nw = max(1, int(round(im.width * scale)))
    nh = max(1, int(round(im.height * scale)))
    im = im.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    canvas.paste(im, ((out_w - nw) // 2, (out_h - nh) // 2), im)
    return canvas


def main():
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    # 1. Three Jewel-Colored Chunky 3D Booster Cushion Bases
    bs = Image.open(BOOSTERS_SRC).convert("RGB")
    bw, bh = bs.size
    bases = {}
    for name, box in (
        ("booster_base_emerald", (0, 0, int(bw * 0.34), bh)),
        ("booster_base_blue",    (int(bw * 0.34), 0, int(bw * 0.66), bh)),
        ("booster_base_purple",  (int(bw * 0.66), 0, bw, bh)),
    ):
        im = extract_clean_3d(bs.crop(box), 256, 256, pad=10, white_thresh=232.0, chroma_thresh=22.0,
                              strip_drop_shadow=True, shadow_luma=168.0, shadow_chroma=28.0, shave_px=2)
        im.save(OUT_DIR / f"{name}.png")
        bases[name] = im
        print(f"Saved {name}.png")

    # 2. Four Studio-Lit 3D Boutique Wardrobe Props (2x2 sheet)
    ps = Image.open(PROPS_SRC).convert("RGB")
    pw, ph = ps.size
    mx, my = pw // 2, ph // 2

    # TL: Emerald-Gold 3D Checkmark Medal (stage_done)
    im_done = extract_clean_3d(ps.crop((0, 0, mx, my)), 192, 192, pad=8, white_thresh=234.0,
                               strip_drop_shadow=True, shadow_luma=176.0, shadow_chroma=24.0, shave_px=2)
    im_done.save(OUT_DIR / "stage_done.png")
    print("Saved stage_done.png")

    # TR: Chunky Pearl-Ivory & Gold 3D Boutique Coat Hanger (wardrobe_hanger + berry_hanger)
    # Seed interior triangle cleanly! (center-bottom inside triangle & below hook)
    im_hanger = extract_clean_3d(
        ps.crop((mx, 0, pw, my)),
        256, 200, pad=8,
        extra_seeds=[(0.50, 0.63)],
        white_thresh=244.0, chroma_thresh=12.0, strip_drop_shadow=True, shadow_luma=205.0, shadow_chroma=14.0, shave_px=1, soft_radius=0.65
    )
    im_hanger.save(OUT_DIR / "wardrobe_hanger.png")
    im_hanger.save(OUT_DIR / "berry_hanger.png")
    print("Saved wardrobe_hanger.png & berry_hanger.png")

    # BL: Luxury Quilted Pearl-Cream & Rose-Gold Garment Showcase Bag (stage_pouch)
    # Seed ONLY the small top hanging handle loop (y ~ 0.145), NEVER the center frosted showcase window!
    im_pouch = extract_clean_3d(
        ps.crop((0, my, mx, ph)),
        256, 300, pad=8,
        extra_seeds=[(0.50, 0.135)],
        white_thresh=244.0, chroma_thresh=12.0, strip_drop_shadow=True, shadow_luma=202.0, shadow_chroma=14.0, shave_px=1, soft_radius=0.65
    )
    im_pouch.save(OUT_DIR / "stage_pouch.png")
    print("Saved stage_pouch.png")

    # BR: Vibrant Strawberry-Magenta & Sunny-Gold 3D Mystery Gift Box (berry_gift)
    im_gift = extract_clean_3d(ps.crop((mx, my, pw, ph)), 256, 256, pad=10, white_thresh=234.0,
                               strip_drop_shadow=True, shadow_luma=170.0, shadow_chroma=26.0, shave_px=2)
    im_gift.save(OUT_DIR / "berry_gift.png")
    print("Saved berry_gift.png")

    # 3. Boutique Quilted Rose-Coral Diamond Transition Tile & Gold-Framed Hook Display Card
    ts = Image.open(TILE_SRC).convert("RGB")
    tw, th = ts.size
    im_tile = extract_clean_3d(
        ts.crop((0, 0, int(tw * 0.50), th)),
        256, 256, pad=2, white_thresh=234.0, strip_drop_shadow=True, shadow_luma=182.0, shadow_chroma=24.0, shave_px=1, soft_radius=0.55
    )
    im_tile.save(OUT_DIR / "wipe_quilt_tile.png")
    print("Saved wipe_quilt_tile.png")

    im_card = extract_clean_3d(
        ts.crop((int(tw * 0.50), 0, tw, th)),
        256, 256, pad=10, white_thresh=244.0, chroma_thresh=12.0, strip_drop_shadow=True, shadow_luma=202.0, shadow_chroma=14.0, shave_px=1, soft_radius=0.65
    )
    im_card.save(OUT_DIR / "sunlit_hook_card.png")
    print("Saved sunlit_hook_card.png")

    # 4. Build Real-Backdrop QA Contact Sheet (French Blue, Periwinkle Lavender, Warm Oak Wood)
    qa = Image.new("RGBA", (1440, 860), (120, 160, 211, 255))
    # Top-Right: Periwinkle Lavender; Bottom strip: Warm Oak Floor
    for y in range(0, 560):
        for x in range(720, 1440):
            qa.putpixel((x, y), (182, 190, 237, 255))
    for y in range(560, 860):
        for x in range(0, 1440):
            qa.putpixel((x, y), (208, 168, 126, 255))

    # Top-Left (French Blue): stage_done, wardrobe_hanger, stage_pouch, berry_gift
    qa.alpha_composite(im_done.resize((120, 120), Image.Resampling.LANCZOS), (44, 48))
    qa.alpha_composite(im_hanger.resize((160, 125), Image.Resampling.LANCZOS), (190, 48))
    qa.alpha_composite(im_pouch.resize((160, 188), Image.Resampling.LANCZOS), (376, 32))
    qa.alpha_composite(im_gift.resize((160, 160), Image.Resampling.LANCZOS), (546, 48))

    # Show sunlit_hook_card + hanger + gift on French Blue lower row
    qa.alpha_composite(im_card.resize((176, 176), Image.Resampling.LANCZOS), (56, 300))
    qa.alpha_composite(im_hanger.resize((128, 100), Image.Resampling.LANCZOS), (80, 336))

    # Top-Right (Periwinkle Lavender): interlocking 2x2 quilted rose-coral transition wave preview!
    t160 = im_tile.resize((170, 170), Image.Resampling.LANCZOS)
    step = 152
    for ly in range(2):
        half = step // 2 if ly == 1 else 0
        for r in range(3):
            for c in range(4):
                px = 760 + c * step + half - 40
                py = 40 + r * step + half - 20
                if 720 <= px <= 1260 and 0 <= py <= 380:
                    qa.alpha_composite(t160, (px, py))

    # Bottom Oak Wood: All 3 Jewel Booster Bases WITH existing 3D icons on top!
    ico_keys = ("berry_swap", "berry_undo", "berry_shuffle")
    base_keys = ("booster_base_emerald", "booster_base_blue", "booster_base_purple")
    for i, (bk, ik) in enumerate(zip(base_keys, ico_keys)):
        bx = 160 + i * 380
        by = 600
        b_im = bases[bk].resize((210, 210), Image.Resampling.LANCZOS)
        qa.alpha_composite(b_im, (bx, by))
        ico_p = OUT_DIR / f"{ik}.png"
        if ico_p.exists():
            i_im = Image.open(ico_p).convert("RGBA").resize((152, 152), Image.Resampling.LANCZOS)
            qa.alpha_composite(i_im, (bx + 29, by + 6))

    qa.save(QA_OUT)
    print(f"QA contact sheet written: {QA_OUT}")


if __name__ == "__main__":
    main()
