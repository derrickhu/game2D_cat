#!/usr/bin/env python3
"""Render 100% consistent, color-accurate 256x256 3D studio icons for:
  - All 12 3D heads x 7 color beads = 84 hair icons -> Assets/DressSort/ArtCdn/Icons/<hairId>.png
    + starter 2 representative icons -> Assets/DressSort/Resources/Dress3D/Board25D/head_<id>_icon.png
    + refreshed ArtCdn/Heads/<id>/<id>_icon.png (synced with latest grafted hair_apricot faceplate!)
  - All 12 3D wings x 3 pearl colorways = 36 wing icons -> Assets/DressSort/ArtCdn/Icons/<wingId>.png
    + starter 2 representative icons -> Assets/DressSort/Resources/Dress3D/Board25D/<wingId>_icon.png
  - Visual QA contact sheets: tmp/qa_hair_icons_84.png and tmp/qa_wing_icons_36.png

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/bake_all_hair_wing_icons.py
"""
from __future__ import annotations

import math
import sys
from pathlib import Path
from typing import Dict, List, Tuple

import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
RES_3D = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
RES_B25 = RES_3D / "Board25D"
ARTCDN = ROOT / "Assets" / "DressSort" / "ArtCdn"
ARTCDN_HEADS = ARTCDN / "Heads"
ARTCDN_WINGS = ARTCDN / "Wings"
ARTCDN_ICONS = ARTCDN / "Icons"
TMP_DIR = ROOT / "tmp"

sys.path.insert(0, str(TOOLS_AI3D))
import process_hy3d_assets as hy3d


def hex_rgb(h: str) -> Tuple[float, float, float]:
    h = h.lstrip("#")
    return (int(h[0:2], 16) / 255.0, int(h[2:4], 16) / 255.0, int(h[4:6], 16) / 255.0)


# Exact mirror of WardrobeStyleCatalog.HairBeads[0..6]
HAIR_BEADS: List[Tuple[str, str, str]] = [
    ("apricot",  "#F4B888", "#CA865A"),
    ("milktea",  "#CCA27E", "#9E7454"),
    ("sakura",   "#F49CB8", "#D06A8E"),
    ("starblue", "#6EA8DE", "#467CB8"),
    ("wisteria", "#C0A2E8", "#9272C4"),
    ("mint",     "#6EC4B4", "#46988E"),
    ("cocoa",    "#484458", "#2B283A"),
]

# Exact mirror of WardrobeStyleCatalog.HairGroups[0..11]
HAIR_GROUPS: List[Tuple[str, bool, List[str]]] = [
    ("hair_apricot",       False, ["hair_apricot", "hair_milktea", "hair_pink", "hair_denim", "hair_wisteria", "hair_coral", "hair_caramel"]),
    ("hair_milktea_long",  False, ["hair_honey_cascade", "hair_milktea_long", "hair_coral_wings", "hair_ice_wave", "hair_grape_gloss", "hair_mint_hook", "hair_navy_curl"]),
    ("head_twin_tails",    True,  ["hair_cream_twins", "hair_cafe_tails", "hair_twintails_sakura", "hair_twintails_blue", "hair_twintails_lilac", "hair_twintails_mint", "hair_twintails_ink"]),
    ("head_double_buns",   True,  ["hair_peach_bun", "hair_buns_milktea", "hair_buns_sakura", "hair_buns_blue", "hair_buns_lilac", "hair_buns_mint", "hair_buns_ink"]),
    ("head_french_bob",    True,  ["hair_bob_apricot", "hair_bob_milktea", "hair_bob_sakura", "hair_sea_bob", "hair_bob_lilac", "hair_bob_mint", "hair_bob_ink"]),
    ("head_maple_beret",   True,  ["hair_beret_apricot", "hair_maple_beret", "hair_beret_sakura", "hair_beret_blue", "hair_beret_lilac", "hair_beret_mint", "hair_beret_ink"]),
    ("head_princess_bow",  True,  ["hair_pbow_apricot", "hair_pbow_milktea", "hair_sakura_bow", "hair_glacier", "hair_pbow_lilac", "hair_pbow_mint", "hair_pbow_ink"]),
    ("head_high_pony",     True,  ["hair_tennis_pony", "hair_pony_milktea", "hair_pony_sakura", "hair_pony_blue", "hair_pony_lilac", "hair_pony_mint", "hair_pony_ink"]),
    ("head_flower_crown",  True,  ["hair_flower_apricot", "hair_flower_milktea", "hair_sakura", "hair_flower_blue", "hair_flower_lilac", "hair_matcha", "hair_flower_ink"]),
    ("head_twin_braids",   True,  ["hair_baguette", "hair_braids_milktea", "hair_braids_sakura", "hair_braids_blue", "hair_lilac_streak", "hair_braids_mint", "hair_braids_ink"]),
    ("head_oriental_buns", True,  ["hair_oriental_apricot", "hair_oriental_milktea", "hair_berry", "hair_oriental_blue", "hair_oriental_lilac", "hair_oriental_mint", "hair_ink"]),
    ("head_royal_crown",   True,  ["hair_crown_apricot", "hair_tea_crown", "hair_crown_sakura", "hair_crown_blue", "hair_jewel", "hair_crown_mint", "hair_crown_ink"]),
]

# Exact mirror of WardrobeStyleCatalog.LegacyHairColorOverrides
LEGACY_HAIR_OVERRIDES: Dict[str, Tuple[str, str, bool]] = {
    "hair_apricot":       ("#59E4BC", "#189494", False),
    "hair_milktea_long":  ("#FFFFFF", "#FFFFFF", True),
    "hair_milktea":       ("#CCA27E", "#A27756", False),
    "hair_denim":         ("#6E90B8", "#4C6B94", False),
    "hair_pink":          ("#F49CB8", "#D46D90", False),
    "hair_wisteria":      ("#C6ACE8", "#9B7EC9", False),
    "hair_caramel":       ("#DA386B", "#841852", False),
    "hair_sea_bob":       ("#5CA4D8", "#3B7CB4", False),
    "hair_coral_wings":   ("#F08E7A", "#C96354", False),
    "hair_baguette":      ("#E4A862", "#BA7B3C", False),
    "hair_berry":         ("#B06B74", "#82444F", False),
    "hair_sakura":        ("#F6B6C6", "#D688A0", False),
    "hair_ink":           ("#44465A", "#2B2D3E", False),
    "hair_jewel":         ("#A484CA", "#7A5BA4", False),
    "hair_peach_bun":     ("#F5C6AE", "#D4987E", False),
    "hair_glacier":       ("#A6D4EE", "#78AED2", False),
    "hair_beret_apricot":  ("#FFE6B5", "#D6AC77", False),
    "hair_maple_beret":    ("#A67160", "#623946", False),
    "hair_beret_sakura":   ("#F5809D", "#BA395D", False),
    "hair_beret_blue":     ("#A9E3F7", "#608EC6", False),
    "hair_beret_lilac":    ("#BCADF4", "#805ABD", False),
    "hair_beret_mint":     ("#55C9BA", "#168590", False),
    "hair_beret_ink":      ("#4E537E", "#262642", False),
    "hair_tennis_pony":   ("#F2D278", "#CFA44B", False),
    "hair_coral":         ("#F2847C", "#CA5A56", False),
    "hair_ice_wave":      ("#84C6F2", "#589AD2", False),
    "hair_honey_cascade": ("#EEA452", "#C67730", False),
    "hair_grape_gloss":   ("#7E5CA8", "#583A84", False),
    "hair_lilac_streak":  ("#CBB0F0", "#9E7ED0", False),
    "hair_navy_curl":     ("#4B6494", "#314672", False),
    "hair_mint_hook":     ("#66BCC0", "#42949C", False),
    "hair_cream_twins":   ("#F4E2B8", "#D0B482", False),
    "hair_sakura_bow":    ("#F49AB6", "#D26B8D", False),
    "hair_tea_crown":     ("#78584A", "#52392E", False),
    "hair_cafe_tails":    ("#8E6550", "#644232", False),
    "hair_matcha":        ("#8EB46A", "#668A46", False),
}

# 12 3D Wing models x 3 pearl colorways = 36 wings!
# (model_id, is_artcdn, fbx_yaw_fix_deg, icon_yaw_deg, [(item_id, use_orig, tint_hex), ...])
WING_GROUPS: List[Tuple[str, bool, float, float, List[Tuple[str, bool, str]]]] = [
    ("wing_aqua",           False, 0.0,   -10.0, [("wing_aqua", True, "#FFFFFF"), ("wing_glacier", False, "#B8E6FF"), ("wing_aqua_aurora", False, "#C6A8FF")]),
    ("wing_rose",           False, 0.0,   -10.0, [("wing_rose", True, "#FFFFFF"), ("wing_plum", False, "#C88CE2"), ("wing_rose_champagne", False, "#FFE2AE")]),
    ("wing_angel_feather",  True,  0.0,   -10.0, [("wing_pearl", True, "#FFFFFF"), ("wing_angel_gold", False, "#FFE6A8"), ("wing_angel_sakura", False, "#FFC8DC")]),
    ("wing_crystal_fairy",  True,  0.0,   -10.0, [("wing_sea", True, "#FFFFFF"), ("wing_crystal_amethyst", False, "#D8B4FF"), ("wing_crystal_emerald", False, "#9AF2D4")]),
    ("wing_lolita_bow",     True,  180.0, -14.0, [("wing_lolita_rose", True, "#FFFFFF"), ("wing_cocoa", False, "#C89B7E"), ("wing_lolita_sky", False, "#9FD4FF")]),
    ("wing_plush_bear",     True,  180.0, -18.0, [("wing_plush_honey", True, "#FFFFFF"), ("wing_plush_berry", False, "#FFBFD4"), ("wing_plush_matcha", False, "#BCE8A8")]),
    ("wing_star_halo",      True,  0.0,   -10.0, [("wing_moon", True, "#FFFFFF"), ("wing_star_aurora", False, "#C8F0FF"), ("wing_star_rose", False, "#FFB8D4")]),
    ("wing_sakura_petal",   True,  0.0,   -10.0, [("wing_sakura", True, "#FFFFFF"), ("wing_sakura_peach", False, "#FFC6B2"), ("wing_sakura_lilac", False, "#D4BEFF")]),
    ("wing_ice_snowflake",  True,  0.0,   -10.0, [("wing_ice_crystal", True, "#FFFFFF"), ("wing_mint", False, "#A8F2DC"), ("wing_ice_sapphire", False, "#8EC4FF")]),
    ("wing_butterfly_cape", True,  0.0,   -10.0, [("wing_wisteria", True, "#FFFFFF"), ("wing_butterfly_amber", False, "#FFD286"), ("wing_butterfly_jade", False, "#8CE6C8")]),
    ("wing_cloud_rainbow",  True,  0.0,   -12.0, [("wing_cloud_cotton", True, "#FFFFFF"), ("wing_sunflower", False, "#FFE8A6"), ("wing_cloud_lavender", False, "#CEB8FF")]),
    ("wing_silk_ribbons",   True,  0.0,   -14.0, [("wing_lilac", True, "#FFFFFF"), ("wing_silk_crimson", False, "#FF8EA4"), ("wing_silk_azure", False, "#94D8FF")]),
]


def load_rgba_image(path: Path) -> np.ndarray:
    im = bpy.data.images.load(str(path), check_existing=False)
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    arr = px.reshape((h, w, 4)).copy()
    bpy.data.images.remove(im)
    return arr  # bottom-up Blender layout, sRGB-ish float [0..1]


def dye_hair_albedo(src_rgba: np.ndarray, base_luma: float, main_hex: str, shd_hex: str, use_orig: bool) -> np.ndarray:
    """Exact replica of DressComicToon.shader lines 155-161 hair mask recoloring."""
    out = src_rgba.copy()
    out[..., 3] = 1.0  # opaque for clay rendering
    if use_orig:
        return out
    rgb = src_rgba[..., :3]
    mask = np.clip(src_rgba[..., 3:4], 0.0, 1.0)
    main_rgb = np.array(hex_rgb(main_hex), dtype=np.float32)[None, None, :]
    shd_rgb = np.array(hex_rgb(shd_hex), dtype=np.float32)[None, None, :]
    h_lum = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rel = np.clip(h_lum / max(base_luma, 0.20), 0.42, 1.25)
    t = np.clip((rel - 0.60) / (1.04 - 0.60), 0.0, 1.0)
    t = t * t * (3.0 - 2.0 * t)
    dyed = shd_rgb * (1.0 - t) + main_rgb * t
    hi_t = np.clip((rel - 1.03) / (1.22 - 1.03), 0.0, 1.0)
    hi = (hi_t * hi_t * (3.0 - 2.0 * hi_t)) * 0.12
    dyed = np.clip(dyed * (0.90 + 0.12 * np.clip(rel, 0.0, 1.0)) + hi, 0.0, 1.0)
    out[..., :3] = rgb * (1.0 - mask) + dyed * mask
    return out


def tint_wing_albedo(src_rgba: np.ndarray, tint_hex: str, use_orig: bool) -> np.ndarray:
    """Pearl colorway recoloring matching DressComicToon + crisp pastel distinction for 3-colorway wings."""
    out = src_rgba.copy()
    out[..., 3] = 1.0
    if use_orig:
        return out
    rgb = src_rgba[..., :3]
    tint = np.array(hex_rgb(tint_hex), dtype=np.float32)[None, None, :]
    # Preserve value/highlights while shifting hue clearly toward pearl tint (prevents muddy double-multiply on saturated wings!)
    lum = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    neutral = np.repeat(lum, 3, axis=2)
    # Blend 60% neutralized-luminance*tint + 40% direct rgb*tint for clean, luminous pearl colorways
    recolored = np.clip(neutral * (tint * 1.12) * 0.62 + (rgb * tint * 1.06) * 0.38, 0.0, 1.0)
    # Keep tiny near-white sparkle highlights bright
    bright = np.clip((lum - 0.88) / 0.12, 0.0, 1.0)
    out[..., :3] = np.clip(recolored * (1.0 - bright * 0.45) + rgb * (bright * 0.45), 0.0, 1.0)
    return out


def import_fbx_merged(fbx_path: Path, name: str, extra_yaw_deg: float = 0.0) -> bpy.types.Object:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(fbx_path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh found in FBX: {fbx_path}")
    # Clear parent keeping world transform & remove armature modifiers so static pose is clean
    for m in meshes:
        for mod in list(m.modifiers):
            if mod.type == "ARMATURE":
                m.modifiers.remove(mod)
        mat_w = m.matrix_world.copy()
        m.parent = None
        m.matrix_world = mat_w
    for o in list(bpy.context.scene.objects):
        if o.type != "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if abs(extra_yaw_deg) > 1e-3:
        obj.rotation_euler[2] = math.radians(extra_yaw_deg)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return obj


def setup_icon_scene(obj: bpy.types.Object, size: int, yaw_deg: float, pitch_deg: float, span_pad: float = 1.24):
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("_IconWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    sc.world = world

    sun_d = bpy.data.lights.new("_IconSun", "SUN")
    sun_d.energy = 2.45
    sun = bpy.data.objects.new("_IconSun", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
    cx, cy, cz = 0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))
    span = max(max(xs) - min(xs), max(zs) - min(zs)) * span_pad

    cd = bpy.data.cameras.new("_IconCam")
    cd.type = "ORTHO"
    cd.ortho_scale = span
    cam = bpy.data.objects.new("_IconCam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam

    dist = 3.6
    yr = math.radians(yaw_deg)
    pr = math.radians(pitch_deg)
    cam.location = (
        cx + dist * math.cos(pr) * math.sin(yr),
        cy - dist * math.cos(pr) * math.cos(yr),
        cz + dist * math.sin(pr),
    )
    cam.rotation_euler = (mathutils.Vector((cx, cy, cz)) - cam.location).to_track_quat("-Z", "Y").to_euler()

    mat = bpy.data.materials.new("_IconClayMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.88
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.28
    ti = nt.nodes.new("ShaderNodeTexImage")
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return sc, ti


def render_with_rgba_tex(sc, ti, rgba_tex: np.ndarray, out_png: Path, size: int = 256) -> np.ndarray:
    h, w, _ = rgba_tex.shape
    img = bpy.data.images.new("_DynTex", width=w, height=h, alpha=True)
    img.alpha_mode = "NONE"
    img.pixels.foreach_set(rgba_tex.ravel())
    img.pack()
    ti.image = img

    tmp = TMP_DIR / "_tmp_icon_render.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp), check_existing=False)
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba = np.flipud(px.reshape((size, size, 4))).copy()
    bpy.data.images.remove(im)
    bpy.data.images.remove(img)
    tmp.unlink(missing_ok=True)

    rgb = rgba[..., :3]
    lum = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(lum + (rgb - lum) * 1.06, 0.0, 1.0)
    final_rgba = hy3d.add_double_comic_outline(rgba, ink_px=2.6, white_px=3.2)
    out_png.parent.mkdir(parents=True, exist_ok=True)
    hy3d.save_rgba_png(final_rgba, out_png)
    return final_rgba


def make_contact_sheet(grid: List[List[np.ndarray]], out_path: Path, cell: int = 128) -> None:
    rows = len(grid)
    cols = max(len(r) for r in grid)
    canvas = np.ones((rows * cell, cols * cell, 4), dtype=np.float32)
    # Soft lavender studio checker so white sticker borders pop cleanly in QA
    canvas[..., 0] = 0.88
    canvas[..., 1] = 0.87
    canvas[..., 2] = 0.95
    canvas[..., 3] = 1.0
    for r, row in enumerate(grid):
        for c, tile in enumerate(row):
            if tile is None:
                continue
            small = tile[::2, ::2, :] if tile.shape[0] == cell * 2 else tile
            a = small[..., 3:4]
            y0, x0 = r * cell, c * cell
            bg = canvas[y0:y0 + cell, x0:x0 + cell, :3]
            canvas[y0:y0 + cell, x0:x0 + cell, :3] = bg * (1.0 - a) + small[..., :3] * a
    hy3d.save_rgba_png(canvas, out_path)


def bake_all_heads() -> None:
    print("=== Baking 12 heads x 7 colors = 84 color-accurate 3D head icons ===")
    qa_grid: List[List[np.ndarray]] = []
    for head_id, is_artcdn, variants in HAIR_GROUPS:
        if is_artcdn:
            fbx_path = ARTCDN_HEADS / head_id / f"{head_id}.fbx"
            tex_path = ARTCDN_HEADS / head_id / f"{head_id}_albedo.png"
        else:
            fbx_path = RES_3D / "Models" / f"{head_id}.fbx"
            tex_path = RES_3D / "Textures" / f"{head_id}.png"

        print(f"  [Head] {head_id} <- {fbx_path.name}")
        obj = import_fbx_merged(fbx_path, f"Head_{head_id}")
        # Starter heads in Resources/Dress3D/Models might face +Y or -Y; verify orientation:
        # In this project all chibi heads face -Y (Blender front view -> camera at cy - dist looking +Y).
        sc, ti = setup_icon_scene(obj, size=256, yaw_deg=-12.0, pitch_deg=10.0, span_pad=1.24)
        src_rgba = load_rgba_image(tex_path)
        base_luma = 0.700 if head_id == "hair_milktea_long" else 0.800

        row_tiles: List[np.ndarray] = []
        for b_idx, item_id in enumerate(variants):
            _, bead_main, bead_shd = HAIR_BEADS[b_idx]
            use_orig = is_artcdn and b_idx == 0 and (item_id not in LEGACY_HAIR_OVERRIDES)
            main_hex, shd_hex = bead_main, bead_shd
            if item_id in LEGACY_HAIR_OVERRIDES:
                ov_main, ov_shd, ov_orig = LEGACY_HAIR_OVERRIDES[item_id]
                use_orig = ov_orig
                if not use_orig:
                    main_hex, shd_hex = ov_main, ov_shd

            dyed = dye_hair_albedo(src_rgba, base_luma, main_hex, shd_hex, use_orig)
            out_icon = ARTCDN_ICONS / f"{item_id}.png"
            rendered = render_with_rgba_tex(sc, ti, dyed, out_icon, size=256)
            row_tiles.append(rendered)

            # Starter representative icons in Resources/Dress3D/Board25D/ (0ms DressUp Hair Picker!)
            if not is_artcdn and item_id == head_id:
                hy3d.save_rgba_png(rendered, RES_B25 / f"head_{head_id}_icon.png")
            # Refresh ArtCdn representative <headId>_icon.png (bead 0 apricot) so all 12 heads match!
            if is_artcdn and b_idx == 0:
                hy3d.save_rgba_png(rendered, ARTCDN_HEADS / head_id / f"{head_id}_icon.png")

        qa_grid.append(row_tiles)
    make_contact_sheet(qa_grid, TMP_DIR / "qa_hair_icons_84.png", cell=128)
    print(f"  Saved QA sheet -> {TMP_DIR / 'qa_hair_icons_84.png'}")


def bake_all_wings() -> None:
    print("=== Baking 12 wings x 3 pearl colorways = 36 color-accurate 3D wing icons ===")
    qa_grid: List[List[np.ndarray]] = []
    for model_id, is_artcdn, yaw_fix, icon_yaw, variants in WING_GROUPS:
        if is_artcdn:
            fbx_path = ARTCDN_WINGS / model_id / f"{model_id}.fbx"
            tex_path = ARTCDN_WINGS / model_id / f"{model_id}_albedo.png"
        else:
            fbx_path = RES_3D / "Models" / f"{model_id}.fbx"
            tex_path = RES_3D / "Textures" / f"{model_id}.png"

        print(f"  [Wing] {model_id} <- {fbx_path.name}")
        obj = import_fbx_merged(fbx_path, f"Wing_{model_id}", extra_yaw_deg=yaw_fix)
        sc, ti = setup_icon_scene(obj, size=256, yaw_deg=icon_yaw, pitch_deg=10.0, span_pad=1.22)
        src_rgba = load_rgba_image(tex_path)

        row_tiles: List[np.ndarray] = []
        for idx, (item_id, use_orig, tint_hex) in enumerate(variants):
            tinted = tint_wing_albedo(src_rgba, tint_hex, use_orig)
            out_icon = ARTCDN_ICONS / f"{item_id}.png"
            rendered = render_with_rgba_tex(sc, ti, tinted, out_icon, size=256)
            row_tiles.append(rendered)

            # Starter 2 wings representative 3D icons in Resources/Dress3D/Board25D/ (0ms!)
            if not is_artcdn and idx == 0:
                hy3d.save_rgba_png(rendered, RES_B25 / f"{model_id}_icon.png")
            # Keep ArtCdn/<model>/<model>_icon.png synced with variant 0
            if is_artcdn and idx == 0:
                hy3d.save_rgba_png(rendered, ARTCDN_WINGS / model_id / f"{model_id}_icon.png")

        qa_grid.append(row_tiles)
    make_contact_sheet(qa_grid, TMP_DIR / "qa_wing_icons_36.png", cell=128)
    print(f"  Saved QA sheet -> {TMP_DIR / 'qa_wing_icons_36.png'}")


def main() -> None:
    TMP_DIR.mkdir(parents=True, exist_ok=True)
    ARTCDN_ICONS.mkdir(parents=True, exist_ok=True)
    bake_all_heads()
    bake_all_wings()
    print("=== DONE: 84 hair icons + 36 wing icons + 4 starter Resources icons ===")


if __name__ == "__main__":
    main()
