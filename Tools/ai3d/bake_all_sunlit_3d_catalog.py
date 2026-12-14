#!/usr/bin/env python3
"""Scheme B — Unified Sunlit Peach-Cream & Mint Atelier Borderless 3D Toy Catalog Baker.

Eliminates 100% of legacy comic ink + white sticker borders across the ENTIRE game catalog
and aligns every Board25D sprite, UI icon, and silhouette icon with C# Single-Source-of-Truth
(WardrobeStyleCatalog.cs + PaperDoll3DStage.cs + purified ItemDef.accent):

  1. Dresses (--dresses):
     - Re-bakes the 8 silhouette/color-drifted starter Board25D dresses in Resources/Dress3D/Board25D/
       strictly from their C# 3D mesh & accent (keeping the 6 Gold Originals + 8 matching HY3D renders!).
     - Re-bakes ALL 74 ArtCdn/Board25D/*.png (512x512) + matching 74 ArtCdn/Icons/*.png (256x256).
     - Re-bakes ALL 24 pure-wardrobe dress icons ArtCdn/Icons/*.png (256x256).
     - Re-bakes ALL 6 silhouette icons ArtCdn/Dresses/<sil>/<sil>_icon.png (256x256).
  2. Heads / Hair (--heads):
     - Re-bakes ALL 12 heads x 7 beads = 84 ArtCdn/Icons/<hairId>.png (256x256)
     - + 2 starter icons Resources/Dress3D/Board25D/head_{hair_apricot,hair_milktea_long}_icon.png
     - + 10 representative icons ArtCdn/Heads/<headId>/<headId>_icon.png
  3. Wings (--wings):
     - Re-bakes ALL 12 wings x 3 pearl colorways = 36 ArtCdn/Icons/<wingId>.png (256x256)
     - + 2 starter icons Resources/Dress3D/Board25D/{wing_aqua,wing_rose}_icon.png
     - + 10 representative icons ArtCdn/Wings/<wingId>/<wingId>_icon.png
  4. Props (--props):
     - Re-bakes ALL 12 Meta & Chapter Prop UI sprites ArtCdn/Props/<propId>/<propId>_ui.png (512x512)
       from high-poly raw GLBs (without modifying FBX or albedo).

Every sprite uses true 2x SSAA premultiplied downsample, zero black/white sticker outlines,
and the unified Sunlit Boutique 3-point morning studio lighting matching bake_sunlit_toy_25d.py.

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/bake_all_sunlit_3d_catalog.py -- --test-sample
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/bake_all_sunlit_3d_catalog.py -- --all
"""
from __future__ import annotations

import argparse
import math
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS / "out_hy3d"
RES = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
RES_B25 = RES / "Board25D"
TEX_DIR = RES / "Textures"
ART = ROOT / "Assets" / "DressSort" / "ArtCdn"
ART_B25 = ART / "Board25D"
ART_ICONS = ART / "Icons"
ART_HEADS = ART / "Heads"
ART_WINGS = ART / "Wings"
ART_PROPS = ART / "Props"
TMP = ROOT / "tmp"
TMP.mkdir(parents=True, exist_ok=True)

sys.path.insert(0, str(TOOLS))
sys.path.insert(0, str(TOOLS / "p0_concepts"))
import bake_all_hair_wing_icons as hw  # noqa: E402
import bake_sunlit_toy_25d as sunlit  # noqa: E402
import build_route2_dresses as r2  # noqa: E402
import build_wave2_dresses as w2  # noqa: E402
import process_hy3d_assets as hy3d  # noqa: E402
import process_p0_props as p0_props  # noqa: E402
import process_p1_props as p1_props  # noqa: E402

V = mathutils.Vector

# 8 Starter Board25D dresses that MUST be re-baked from exact C# 3D mesh + vivid accent
# (fixes silhouette mismatches on cream_cloud/honey_bow/lilac_lace/mint_bow/strawberry,
#  fixes rose_velvet pale-pink bug, and syncs lavender_star/matcha_pinafore Wave-2 meshes!)
STARTER_RESYNC_IDS = [
    "cream_cloud",
    "honey_bow",
    "matcha_pinafore",
    "lilac_lace",
    "lavender_star",
    "rose_velvet",
    "strawberry",
    "mint_bow",
]


# =============================================================================
# Exact mirror of updated PaperDoll3DStage.ComputeZoneTints (ZERO 10% white bleach!)
# =============================================================================
def sunlit_zone_tints(acc: Tuple[float, float, float]) -> Tuple[Tuple[float, float, float], ...]:
    lum = acc[0] * 0.299 + acc[1] * 0.587 + acc[2] * 0.114
    fabric = w2.lerp3(acc, (0.20, 0.18, 0.28), 0.10) if lum < 0.26 else acc
    trim = (1.0, 0.992, 0.976)
    if lum < 0.34:
        accent = (1.0, 0.89, 0.60)
    elif lum > 0.85:
        accent = (0.98, 0.56, 0.36)
    else:
        accent = w2.lerp3(acc, (0.96, 0.34, 0.52), 0.36)
    return fabric, trim, accent


# =============================================================================
# Shared Sunlit 3-Point Morning Boutique Studio (2x SSAA, Borderless Pixar Toy)
# =============================================================================
def setup_sunlit_lights(
    world_strength: float = 0.36,
    exposure: float = -0.14,
    world_color: Tuple[float, float, float] = (0.94, 0.97, 1.00),
    fill_energy: float = 16.0,
    fill_color: Tuple[float, float, float] = (1.00, 0.94, 0.90),
) -> None:
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.exposure = exposure

    world = bpy.data.worlds.new("SunlitCatWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes["Background"]
    bg.inputs[0].default_value = (world_color[0], world_color[1], world_color[2], 1.0)
    bg.inputs[1].default_value = world_strength
    sc.world = world

    key_d = bpy.data.lights.new("SunlitKey", "SUN")
    key_d.energy = 3.15
    key_d.color = (1.00, 0.96, 0.89)
    key_d.angle = math.radians(10.0)
    key = bpy.data.objects.new("SunlitKey", key_d)
    sc.collection.objects.link(key)
    key.rotation_euler = (math.radians(40), math.radians(-26), math.radians(-30))

    fill_d = bpy.data.lights.new("WarmFill", "AREA")
    fill_d.energy = fill_energy
    fill_d.color = fill_color
    fill_d.size = 3.0
    fill = bpy.data.objects.new("WarmFill", fill_d)
    sc.collection.objects.link(fill)
    fill.location = (2.1, -2.4, -0.3)
    fill.rotation_euler = (V((0, 0, 0)) - fill.location).to_track_quat("-Z", "Y").to_euler()

    rim_d = bpy.data.lights.new("SunlitRim", "AREA")
    rim_d.energy = 34.0
    rim_d.color = (1.00, 0.97, 0.91)
    rim_d.size = 2.6
    rim = bpy.data.objects.new("SunlitRim", rim_d)
    sc.collection.objects.link(rim)
    rim.location = (-1.1, 2.1, 1.8)
    rim.rotation_euler = (V((0, 0, 0)) - rim.location).to_track_quat("-Z", "Y").to_euler()


def setup_dress_camera(pitch_deg: float = 19.0, ortho_scale: float = 1.04) -> None:
    sc = bpy.context.scene
    cam_d = bpy.data.cameras.new("SunlitDressCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("SunlitDressCam", cam_d)
    sc.collection.objects.link(cam)
    pitch = math.radians(pitch_deg)
    dist = 3.2
    cam.location = (0.0, -dist * math.cos(pitch), dist * math.sin(pitch))
    cam.rotation_euler = (V((0.0, 0.0, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam


def setup_framed_camera(obj: bpy.types.Object, yaw_deg: float, pitch_deg: float, pad: float = 1.14) -> None:
    sc = bpy.context.scene
    pts = [obj.matrix_world @ V(c) for c in obj.bound_box]
    cx = 0.5 * (min(p.x for p in pts) + max(p.x for p in pts))
    cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
    cz = 0.5 * (min(p.z for p in pts) + max(p.z for p in pts))
    center = V((cx, cy, cz))

    dist = 3.6
    yr = math.radians(yaw_deg)
    pr = math.radians(pitch_deg)
    cam_pos = V((
        cx + dist * math.cos(pr) * math.sin(yr),
        cy - dist * math.cos(pr) * math.cos(yr),
        cz + dist * math.sin(pr),
    ))
    cam_rot = (center - cam_pos).to_track_quat("-Z", "Y").to_matrix()
    cam_right, cam_up = cam_rot.col[0], cam_rot.col[1]
    proj_x = [(p - center).dot(cam_right) for p in pts]
    proj_y = [(p - center).dot(cam_up) for p in pts]
    span = max(max(proj_x) - min(proj_x), max(proj_y) - min(proj_y), 0.15) * pad

    cam_d = bpy.data.cameras.new("SunlitItemCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = span
    cam = bpy.data.objects.new("SunlitItemCam", cam_d)
    sc.collection.objects.link(cam)
    cam.location = cam_pos
    cam.rotation_euler = (center - cam_pos).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam


def render_2x_ssaa(
    final_size: int,
    sat_boost: float = 1.18,
    bright_lift: float = 0.99,
    contrast: float = 1.07,
) -> np.ndarray:
    """Render at 2x resolution, premultiplied-alpha downsample, apply crisp sunlit grading."""
    sc = bpy.context.scene
    render_size = final_size * 2
    sc.render.resolution_x = render_size
    sc.render.resolution_y = render_size

    tmp = TMP / "_sunlit_cat_tmp.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp), check_existing=False)
    w, h = im.size[0], im.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba_hi = np.flipud(px.reshape((h, w, 4))).copy()
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)

    rgba = sunlit._downsample_2x_box_lanczos(rgba_hi)

    rgb = np.clip(rgba[..., :3] * bright_lift, 0.0, 1.0)
    rgb = np.clip((rgb - 0.48) * contrast + 0.48, 0.0, 1.0)
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * sat_boost, 0.0, 1.0)
    return rgba


def plump_normalize_sunlit(obj: bpy.types.Object) -> None:
    """Exact framing parity with bake_sunlit_toy_25d.py (0.90 wide x 0.83 tall, centered)."""
    vs = obj.data.vertices
    xs = [v.co.x for v in vs]
    ys = [v.co.y for v in vs]
    zs = [v.co.z for v in vs]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sx = 0.90 / max(max(xs) - min(xs), 1e-4)
    sz = 0.83 / max(max(zs) - min(zs), 1e-4)
    sy = min(sx, 0.58 / max(max(ys) - min(ys), 1e-4))
    for v in vs:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - cz) * sz
    obj.data.update()


def make_sunlit_dress_material(
    obj: bpy.types.Object,
    tex_path: Path,
    fabric: Tuple[float, float, float],
    trim: Tuple[float, float, float],
    accent: Tuple[float, float, float],
    tinted: bool = True,
) -> bpy.types.Material:
    """Sunlit Pixar-toy velvet/satin BSDF (Metallic=0, Sheen=0) with 3-zone vertex-color tint + subtle AO."""
    mat = bpy.data.materials.new(f"_SunlitDress_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    sunlit._configure_bsdf(bsdf, kind="fabric")

    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(str(tex_path), check_existing=True)
    img.alpha_mode = "NONE"
    tex.image = img

    if not tinted:
        color_out = tex.outputs["Color"]
    else:
        ca_name = obj.data.color_attributes[0].name
        vc = nt.nodes.new("ShaderNodeAttribute")
        vc.attribute_name = ca_name
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(vc.outputs["Color"], sep.inputs["Color"])

        def scaled(col, chan):
            m = nt.nodes.new("ShaderNodeMix")
            m.data_type = "RGBA"
            m.inputs[6].default_value = (0, 0, 0, 1)
            lc = w2.s2l(col)
            m.inputs[7].default_value = (lc[0], lc[1], lc[2], 1)
            nt.links.new(sep.outputs[chan], m.inputs["Factor"])
            return m.outputs[2]

        def add_c(a, b):
            m = nt.nodes.new("ShaderNodeMix")
            m.data_type = "RGBA"
            m.blend_type = "ADD"
            m.inputs["Factor"].default_value = 1.0
            nt.links.new(a, m.inputs[6])
            nt.links.new(b, m.inputs[7])
            return m.outputs[2]

        tint = add_c(add_c(scaled(fabric, "Red"), scaled(trim, "Green")), scaled(accent, "Blue"))
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        nt.links.new(tex.outputs["Color"], mul.inputs[6])
        nt.links.new(tint, mul.inputs[7])

        # Gentle baked crease AO from vcol.alpha (0.86..1.00) adds plush figurine fold depth
        ao_mix = nt.nodes.new("ShaderNodeMix")
        ao_mix.data_type = "RGBA"
        ao_mix.blend_type = "MIX"
        ao_mix.inputs[6].default_value = (0.84, 0.78, 0.76, 1.0)
        ao_mix.inputs[7].default_value = (1.0, 1.0, 1.0, 1.0)
        nt.links.new(vc.outputs["Alpha"], ao_mix.inputs["Factor"])

        ao_mul = nt.nodes.new("ShaderNodeMix")
        ao_mul.data_type = "RGBA"
        ao_mul.blend_type = "MULTIPLY"
        ao_mul.inputs["Factor"].default_value = 1.0
        nt.links.new(mul.outputs[2], ao_mul.inputs[6])
        nt.links.new(ao_mix.outputs[2], ao_mul.inputs[7])
        color_out = ao_mul.outputs[2]

    nt.links.new(color_out, bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out_n.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


def make_sunlit_item_material(obj: bpy.types.Object, kind: str = "fabric") -> bpy.types.ShaderNodeTexImage:
    mat = bpy.data.materials.new(f"_SunlitMat_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    sunlit._configure_bsdf(bsdf, kind=kind)
    ti = nt.nodes.new("ShaderNodeTexImage")
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out_n.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return ti


def build_dress_mesh(kind: str, shape: str) -> bpy.types.Object:
    if kind == "wave2":
        obj, *_ = w2.build_dress_object(shape, main_subsurf=2)
        r2.bake_dress_figurine_ao(obj, "tpl_sailor_puff", 0.6, 12)
        plump_normalize_sunlit(obj)
        return obj
    bm = bmesh.new()
    r2._build_dress_geometry(bm, "tpl_" + shape, is_lod1=False)
    obj = r2.finalize_smooth_mesh(bm, f"TplSunlit_{shape}", subsurf_levels=2)
    r2.bake_dress_figurine_ao(obj, "tpl_" + shape, 0.6, 12)
    plump_normalize_sunlit(obj)
    return obj


def bind_dress_material_for_item(obj: bpy.types.Object, iid: str, kind: str, shape: str, acc_map: Dict) -> None:
    acc = acc_map.get(iid, (0.95, 0.48, 0.66))
    if kind == "wave2":
        tex = w2.wave2_texture_for(iid, shape)
        fab, trim, accn = sunlit_zone_tints(acc)
        make_sunlit_dress_material(obj, tex, fab, trim, accn, tinted=True)
    else:
        bespoke = "strawberry" if iid in ("berry_buns", "candy_berry") else iid
        bp = TEX_DIR / f"tpl_{bespoke}.png"
        if bp.is_file():
            make_sunlit_dress_material(obj, bp, (1, 1, 1), (1, 1, 1), (1, 1, 1), tinted=False)
        else:
            fab, trim, accn = sunlit_zone_tints(acc)
            pk = w2.pattern_key(iid)
            tp = TEX_DIR / f"tpl_base_{pk}.png"
            if not tp.is_file():
                tp = TEX_DIR / "tpl_base_solid.png"
            make_sunlit_dress_material(obj, tp, fab, trim, accn, tinted=True)


def save_contact_sheet(tiles: List[np.ndarray], cols: int, out: Path, cell: int = 200, bg=(214/255, 242/255, 238/255)) -> None:
    if not tiles:
        return
    rows = math.ceil(len(tiles) / float(cols))
    sheet = np.zeros((rows * cell, cols * cell, 4), dtype=np.float32)
    sheet[..., 0] = bg[0]
    sheet[..., 1] = bg[1]
    sheet[..., 2] = bg[2]
    sheet[..., 3] = 1.0
    for i, t in enumerate(tiles):
        h, w = t.shape[:2]
        if h != cell or w != cell:
            # Simple nearest/box downsample to fit cell
            ys = (np.arange(cell) * (h / float(cell))).astype(np.int32)
            xs = (np.arange(cell) * (w / float(cell))).astype(np.int32)
            t = t[np.ix_(ys, xs)]
        r, c = divmod(i, cols)
        a = t[..., 3:4]
        y0, x0 = r * cell, c * cell
        sheet[y0:y0 + cell, x0:x0 + cell, :3] = (
            sheet[y0:y0 + cell, x0:x0 + cell, :3] * (1.0 - a) + t[..., :3] * a
        )
    hy3d.save_rgba_png(sheet, out)
    print(f"🖼️ Contact sheet -> {out} ({len(tiles)} tiles)")


# =============================================================================
# 1. Bake ALL dresses (8 Starter Resync + 74 ArtCdn Board25D + 98 ArtCdn Icons + 6 Silhouette Icons)
# =============================================================================
def bake_all_dresses() -> None:
    acc_map = w2.load_accents()
    cdn_b25_ids = sorted(p.stem for p in ART_B25.glob("*.png"))
    starter_only_ids = sorted(w2.STARTER_ICON_IDS)

    # Build unified work list: (item_id, out_512_or_None, out_256_or_None, is_sil_rep_candidate)
    jobs: List[Tuple[str, Optional[Path], Optional[Path]]] = []
    for iid in STARTER_RESYNC_IDS:
        jobs.append((iid, RES_B25 / f"dress_{iid}.png", None))
    for iid in cdn_b25_ids:
        jobs.append((iid, ART_B25 / f"{iid}.png", ART_ICONS / f"{iid}.png"))
    for iid in starter_only_ids:
        jobs.append((iid, None, ART_ICONS / f"{iid}.png"))

    by_shape: Dict[Tuple[str, str], List[Tuple[str, Optional[Path], Optional[Path]]]] = {}
    for job in jobs:
        by_shape.setdefault(w2.starter_style(job[0]), []).append(job)

    print(f"=== Baking {len(jobs)} dresses across {len(by_shape)} 3D silhouettes (Sunlit Borderless 2x SSAA) ===")
    qa_tiles: List[np.ndarray] = []
    sil_rep_done = set()

    for (kind, shape), group in sorted(by_shape.items()):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build_dress_mesh(kind, shape)
        setup_sunlit_lights(world_strength=0.36, exposure=-0.14)
        setup_dress_camera(pitch_deg=19.0, ortho_scale=1.04)

        for iid, out_512, out_256 in group:
            bind_dress_material_for_item(obj, iid, kind, shape, acc_map)
            if out_512 is not None:
                arr512 = render_2x_ssaa(512, sat_boost=1.22, bright_lift=0.98, contrast=1.08)
                hy3d.save_rgba_png(arr512, out_512)
                arr256 = sunlit._downsample_2x_box_lanczos(arr512)
                if out_256 is not None:
                    hy3d.save_rgba_png(arr256, out_256)
            else:
                arr256 = render_2x_ssaa(256, sat_boost=1.22, bright_lift=0.98, contrast=1.08)
                if out_256 is not None:
                    hy3d.save_rgba_png(arr256, out_256)

            if kind == "wave2" and shape not in sil_rep_done and iid in cdn_b25_ids:
                hy3d.save_rgba_png(arr256, ART / "Dresses" / shape / f"{shape}_icon.png")
                sil_rep_done.add(shape)

            qa_tiles.append(arr256)
            print(f"  👗 [{iid:22s}] ({kind}:{shape}) -> 512={out_512.name if out_512 else '-'} 256={out_256.name if out_256 else '-'}")

    save_contact_sheet(qa_tiles, cols=10, out=TMP / "qa_sunlit_dresses_all106.png", cell=160)


# =============================================================================
# 2. Bake ALL 84 Hair Icons + 2 Starter + 10 Representative Head Icons
# =============================================================================
def bake_all_heads() -> None:
    print("=== Baking 12 heads x 7 colors = 84 Sunlit Borderless 3D head icons ===")
    qa_tiles: List[np.ndarray] = []
    for head_id, is_artcdn, variants in hw.HAIR_GROUPS:
        fbx_path = (ART_HEADS / head_id / f"{head_id}.fbx") if is_artcdn else (RES / "Models" / f"{head_id}.fbx")
        tex_path = (ART_HEADS / head_id / f"{head_id}_albedo.png") if is_artcdn else (RES / "Textures" / f"{head_id}.png")

        obj = hw.import_fbx_merged(fbx_path, f"Head_{head_id}")
        # Warm peach-porcelain morning portrait lighting (zero cool/gray chin shadow!)
        setup_sunlit_lights(
            world_strength=0.78,
            exposure=-0.02,
            world_color=(1.00, 0.93, 0.89),
            fill_energy=28.0,
            fill_color=(1.00, 0.90, 0.85),
        )
        setup_framed_camera(obj, yaw_deg=-12.0, pitch_deg=10.0, pad=1.14)
        ti = make_sunlit_item_material(obj, kind="fabric")
        src_rgba = hw.load_rgba_image(tex_path)
        base_luma = 0.700 if head_id == "hair_milktea_long" else 0.800

        for b_idx, item_id in enumerate(variants):
            _, bead_main, bead_shd = hw.HAIR_BEADS[b_idx]
            use_orig = is_artcdn and b_idx == 0 and (item_id not in hw.LEGACY_HAIR_OVERRIDES)
            main_hex, shd_hex = bead_main, bead_shd
            if item_id in hw.LEGACY_HAIR_OVERRIDES:
                ov_main, ov_shd, ov_orig = hw.LEGACY_HAIR_OVERRIDES[item_id]
                use_orig = ov_orig
                if not use_orig:
                    main_hex, shd_hex = ov_main, ov_shd

            dyed = hw.dye_hair_albedo(src_rgba, base_luma, main_hex, shd_hex, use_orig)
            h, w, _ = dyed.shape
            img = bpy.data.images.new("_DynHeadTex", width=w, height=h, alpha=True)
            img.alpha_mode = "NONE"
            img.pixels.foreach_set(dyed.ravel())
            img.pack()
            ti.image = img

            arr256 = render_2x_ssaa(256, sat_boost=1.12, bright_lift=1.01, contrast=1.04)
            bpy.data.images.remove(img)

            hy3d.save_rgba_png(arr256, ART_ICONS / f"{item_id}.png")
            if not is_artcdn and item_id == head_id:
                hy3d.save_rgba_png(arr256, RES_B25 / f"head_{head_id}_icon.png")
            if is_artcdn and b_idx == 0:
                hy3d.save_rgba_png(arr256, ART_HEADS / head_id / f"{head_id}_icon.png")
            qa_tiles.append(arr256)
        print(f"  🎀 [Head] {head_id} (7 colors baked)")

    save_contact_sheet(qa_tiles, cols=7, out=TMP / "qa_sunlit_heads_84.png", cell=140, bg=(228/255, 244/255, 240/255))


# =============================================================================
# 3. Bake ALL 36 Wing Icons + 2 Starter + 10 Representative Wing Icons
# =============================================================================
def bake_all_wings() -> None:
    print("=== Baking 12 wings x 3 pearl colorways = 36 Sunlit Borderless 3D wing icons ===")
    qa_tiles: List[np.ndarray] = []
    for model_id, is_artcdn, yaw_fix, icon_yaw, variants in hw.WING_GROUPS:
        fbx_path = (ART_WINGS / model_id / f"{model_id}.fbx") if is_artcdn else (RES / "Models" / f"{model_id}.fbx")
        tex_path = (ART_WINGS / model_id / f"{model_id}_albedo.png") if is_artcdn else (RES / "Textures" / f"{model_id}.png")

        obj = hw.import_fbx_merged(fbx_path, f"Wing_{model_id}", extra_yaw_deg=yaw_fix)
        setup_sunlit_lights(world_strength=0.46, exposure=-0.10)
        setup_framed_camera(obj, yaw_deg=icon_yaw, pitch_deg=10.0, pad=1.14)
        ti = make_sunlit_item_material(obj, kind="enamel")
        src_rgba = hw.load_rgba_image(tex_path)

        for idx, (item_id, use_orig, tint_hex) in enumerate(variants):
            tinted = hw.tint_wing_albedo(src_rgba, tint_hex, use_orig)
            h, w, _ = tinted.shape
            img = bpy.data.images.new("_DynWingTex", width=w, height=h, alpha=True)
            img.alpha_mode = "NONE"
            img.pixels.foreach_set(tinted.ravel())
            img.pack()
            ti.image = img

            arr256 = render_2x_ssaa(256, sat_boost=1.18, bright_lift=0.99, contrast=1.06)
            bpy.data.images.remove(img)

            hy3d.save_rgba_png(arr256, ART_ICONS / f"{item_id}.png")
            if not is_artcdn and idx == 0:
                hy3d.save_rgba_png(arr256, RES_B25 / f"{model_id}_icon.png")
            if is_artcdn and idx == 0:
                hy3d.save_rgba_png(arr256, ART_WINGS / model_id / f"{model_id}_icon.png")
            qa_tiles.append(arr256)
        print(f"  🪽 [Wing] {model_id} (3 colorways baked)")

    save_contact_sheet(qa_tiles, cols=6, out=TMP / "qa_sunlit_wings_36.png", cell=160, bg=(228/255, 244/255, 240/255))


# =============================================================================
# 4. Bake ALL 12 Meta & Chapter Prop UI Sprites (512x512 Borderless Sunlit Toy)
# =============================================================================
def bake_all_props() -> None:
    print("=== Baking 12 Meta & Chapter Prop UI sprites (512x512 Sunlit Borderless 2x SSAA) ===")
    qa_tiles: List[np.ndarray] = []
    gold_props = {"prop_gold_trophy", "prop_ch10_royal_crown_pillow", "prop_ch6_star_globe"}

    for prop_id, group, target_h, _tris, ui_yaw, ui_pitch in p1_props.PROP_SPECS:
        glb_path = OUT_HY3D / f"batch_{prop_id}_raw.glb"
        albedo_path = ART_PROPS / prop_id / f"{prop_id}_albedo.png"
        out_ui = ART_PROPS / prop_id / f"{prop_id}_ui.png"

        bpy.ops.wm.read_factory_settings(use_empty=True)
        if glb_path.is_file():
            obj = p0_props.import_weld_and_normalize(glb_path, prop_id, target_h, yaw_deg=0.0)
        else:
            obj = hw.import_fbx_merged(ART_PROPS / prop_id / f"{prop_id}.fbx", prop_id)

        setup_sunlit_lights(world_strength=0.42, exposure=-0.10)
        setup_framed_camera(obj, yaw_deg=ui_yaw, pitch_deg=ui_pitch, pad=1.16)
        kind = "gold" if prop_id in gold_props else "enamel"
        ti = make_sunlit_item_material(obj, kind=kind)
        if albedo_path.is_file():
            img = bpy.data.images.load(str(albedo_path), check_existing=False)
            img.alpha_mode = "NONE"
            ti.image = img

        arr512 = render_2x_ssaa(512, sat_boost=1.15, bright_lift=1.01, contrast=1.05)
        hy3d.save_rgba_png(arr512, out_ui)
        qa_tiles.append(sunlit._downsample_2x_box_lanczos(arr512))
        print(f"  🏺 [Prop] {prop_id}_ui.png ({kind}, {out_ui.stat().st_size // 1024} KB)")

    save_contact_sheet(qa_tiles, cols=4, out=TMP / "qa_sunlit_props_12.png", cell=220, bg=(228/255, 244/255, 240/255))


# =============================================================================
# Quick 12-tile visual QC sample (before full batch)
# =============================================================================
def run_test_sample() -> None:
    acc_map = w2.load_accents()
    sample_dresses = [
        "cream_cloud", "honey_bow", "lilac_lace", "rose_velvet", "strawberry", "mint_bow",
        "camellia", "sapphire_star", "tennis_sakura_pink", "cape_berry_velvet",
        "snow_coat", "pinafore_navy_school",
    ]
    tiles: List[np.ndarray] = []
    by_shape: Dict[Tuple[str, str], List[str]] = {}
    for iid in sample_dresses:
        by_shape.setdefault(w2.starter_style(iid), []).append(iid)

    rendered_map: Dict[str, np.ndarray] = {}
    for (kind, shape), group in by_shape.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = build_dress_mesh(kind, shape)
        setup_sunlit_lights(world_strength=0.36, exposure=-0.14)
        setup_dress_camera(pitch_deg=19.0, ortho_scale=1.04)
        for iid in group:
            bind_dress_material_for_item(obj, iid, kind, shape, acc_map)
            rendered_map[iid] = render_2x_ssaa(256, sat_boost=1.22, bright_lift=0.98, contrast=1.08)

    for iid in sample_dresses:
        tiles.append(rendered_map[iid])

    # Add 2 sample heads + 2 sample wings + 2 sample props
    for head_id, is_cdn in [("hair_apricot", False), ("head_royal_crown", True)]:
        fbx = (ART_HEADS / head_id / f"{head_id}.fbx") if is_cdn else (RES / "Models" / f"{head_id}.fbx")
        tex = (ART_HEADS / head_id / f"{head_id}_albedo.png") if is_cdn else (RES / "Textures" / f"{head_id}.png")
        obj = hw.import_fbx_merged(fbx, f"Sample_{head_id}")
        setup_sunlit_lights(world_strength=0.68, exposure=-0.06)
        setup_framed_camera(obj, yaw_deg=-12.0, pitch_deg=10.0, pad=1.14)
        ti = make_sunlit_item_material(obj, kind="fabric")
        dyed = hw.dye_hair_albedo(hw.load_rgba_image(tex), 0.800, "#FFFFFF", "#FFFFFF", True)
        img = bpy.data.images.new("_S", width=dyed.shape[1], height=dyed.shape[0], alpha=True)
        img.alpha_mode = "NONE"
        img.pixels.foreach_set(dyed.ravel())
        img.pack()
        ti.image = img
        tiles.append(render_2x_ssaa(256, sat_boost=1.12, bright_lift=1.01, contrast=1.04))

    for wid, is_cdn, yfix, iyaw in [("wing_aqua", False, 0.0, -10.0), ("wing_angel_feather", True, 0.0, -10.0)]:
        fbx = (ART_WINGS / wid / f"{wid}.fbx") if is_cdn else (RES / "Models" / f"{wid}.fbx")
        tex = (ART_WINGS / wid / f"{wid}_albedo.png") if is_cdn else (RES / "Textures" / f"{wid}.png")
        obj = hw.import_fbx_merged(fbx, f"Sample_{wid}", extra_yaw_deg=yfix)
        setup_sunlit_lights(world_strength=0.46, exposure=-0.10)
        setup_framed_camera(obj, yaw_deg=iyaw, pitch_deg=10.0, pad=1.14)
        ti = make_sunlit_item_material(obj, kind="enamel")
        img = bpy.data.images.load(str(tex), check_existing=False)
        img.alpha_mode = "NONE"
        ti.image = img
        tiles.append(render_2x_ssaa(256, sat_boost=1.18, bright_lift=0.99, contrast=1.06))

    for pid, th, uy, up in [("prop_sewing_machine", 0.66, -22.0, 16.0), ("prop_gold_trophy", 0.70, -10.0, 14.0)]:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = p0_props.import_weld_and_normalize(OUT_HY3D / f"batch_{pid}_raw.glb", pid, th, yaw_deg=0.0)
        setup_sunlit_lights(world_strength=0.42, exposure=-0.10)
        setup_framed_camera(obj, yaw_deg=uy, pitch_deg=up, pad=1.16)
        ti = make_sunlit_item_material(obj, kind="gold" if "trophy" in pid else "enamel")
        img = bpy.data.images.load(str(ART_PROPS / pid / f"{pid}_albedo.png"), check_existing=False)
        img.alpha_mode = "NONE"
        ti.image = img
        tiles.append(render_2x_ssaa(256, sat_boost=1.15, bright_lift=1.01, contrast=1.05))

    save_contact_sheet(tiles, cols=6, out=TMP / "qa_sunlit_sample_18.png", cell=220)


def main() -> int:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--test-sample", action="store_true")
    ap.add_argument("--dresses", action="store_true")
    ap.add_argument("--heads", action="store_true")
    ap.add_argument("--wings", action="store_true")
    ap.add_argument("--props", action="store_true")
    ap.add_argument("--all", action="store_true")
    a = ap.parse_args(argv)

    if a.test_sample:
        run_test_sample()
        return 0
    if a.all or a.dresses:
        bake_all_dresses()
    if a.all or a.heads:
        bake_all_heads()
    if a.all or a.wings:
        bake_all_wings()
    if a.all or a.props:
        bake_all_props()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
