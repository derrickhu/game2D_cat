#!/usr/bin/env python3
"""Phase 1 Stage D — Process all 12 Meta & Chapter Landmark Hunyuan3D props into Assets/DressSort/ArtCdn/Props/<id>/:
  - <id>.fbx        (1.4k-1.8k tris, watertight welded, grounded Y=0.00 in Unity, front facing -Z in Unity, baked soft AO)
  - <id>_albedo.png (1024x1024 cel-smoothed pastel albedo PNG)
  - <id>_ui.png     (512x512 crisp velvety matte-clay 2.5D studio UI render with soft cocoa + sticker-white outline)

Also generates:
  - tmp/qa_p1_props.png (12 rows x 4 cols: 3D Front / 3D -35° / 3D Back 180° / 512² Studio UI Render)
  - Tools/ai3d/out_hy3d/p1_props_manifest.json

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_p1_props.py -- --all
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path
from typing import List, Tuple

import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS_AI3D / "out_hy3d"
ARTCDN_PROPS = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Props"
TMP_DIR = ROOT / "tmp"

sys.path.insert(0, str(TOOLS_AI3D))
sys.path.insert(0, str(TOOLS_AI3D / "p0_concepts"))
import process_hy3d_assets as hy3d
import process_p0_props as p0_props

# (prop_id, group, target_height_m, target_tris, ui_yaw_deg, ui_pitch_deg)
PROP_SPECS: List[Tuple[str, str, float, int, float, float]] = [
    # 6 Meta Hero Props (Workshop, Pack, Rank, CheckIn)
    ("prop_sewing_machine",          "props_meta",     0.66, 1700, -22.0, 16.0),
    ("prop_dress_mannequin",         "props_meta",     0.88, 1500, -18.0, 12.0),
    ("prop_washer_candy",            "props_meta",     0.72, 1500, -24.0, 16.0),
    ("prop_delivery_van",            "props_meta",     0.68, 1750, -34.0, 16.0),
    ("prop_gold_trophy",             "props_meta",     0.70, 1500, -10.0, 14.0),
    ("prop_gift_calendar",           "props_meta",     0.64, 1500, -22.0, 16.0),
    # 6 Chapter Landmark Props (Ch.2, Ch.3, Ch.5, Ch.6, Ch.8, Ch.10)
    ("prop_ch2_shell_lamp",          "props_chapters", 0.66, 1650, -14.0, 16.0),
    ("prop_ch3_sakura_bonsai",       "props_chapters", 0.74, 1800, -16.0, 16.0),
    ("prop_ch5_book_stack",          "props_chapters", 0.66, 1600, -22.0, 16.0),
    ("prop_ch6_star_globe",          "props_chapters", 0.72, 1600, -14.0, 14.0),
    ("prop_ch8_silk_lantern",        "props_chapters", 0.78, 1600, -10.0, 12.0),
    ("prop_ch10_royal_crown_pillow", "props_chapters", 0.62, 1800, -18.0, 20.0),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--only", nargs="*", default=[])
    return ap.parse_args(argv)


def render_prop_ui_512(obj: bpy.types.Object, tex_png: Path, out_ui_png: Path,
                       yaw_deg: float, pitch_deg: float, size: int = 512) -> np.ndarray:
    """Render 512x512 velvety matte-clay 2.5D studio UI sprite matching Board25DWorld aesthetic."""
    orig_mats = list(obj.data.materials)
    img = bpy.data.images.load(str(tex_png))
    img.alpha_mode = "NONE"

    mat = bpy.data.materials.new("_PropUiClayMat")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.88
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.35
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)

    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("_PropUiWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.14
    sc.world = world

    sun_d = bpy.data.lights.new("_PropUiSun", "SUN")
    sun_d.energy = 2.5
    sun = bpy.data.objects.new("_PropUiSun", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

    # Project 8 bbox corners onto the angled camera view plane for snug 86% framing!
    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    cx = 0.5 * (min(p.x for p in pts) + max(p.x for p in pts))
    cy = 0.5 * (min(p.y for p in pts) + max(p.y for p in pts))
    cz = 0.5 * (min(p.z for p in pts) + max(p.z for p in pts))
    center = mathutils.Vector((cx, cy, cz))

    dist = 3.8
    yr = math.radians(yaw_deg)
    pr = math.radians(pitch_deg)
    cam_pos = mathutils.Vector((
        cx + dist * math.cos(pr) * math.sin(yr),
        cy - dist * math.cos(pr) * math.cos(yr),
        cz + dist * math.sin(pr),
    ))
    cam_rot = (center - cam_pos).to_track_quat("-Z", "Y").to_matrix()
    cam_right = cam_rot.col[0]
    cam_up = cam_rot.col[1]
    proj_x = [(p - center).dot(cam_right) for p in pts]
    proj_y = [(p - center).dot(cam_up) for p in pts]
    span = max(max(proj_x) - min(proj_x), max(proj_y) - min(proj_y), 0.3) * 1.30

    cd = bpy.data.cameras.new("_PropUiCam")
    cd.type = "ORTHO"
    cd.ortho_scale = span
    cam = bpy.data.objects.new("_PropUiCam", cd)
    sc.collection.objects.link(cam)
    cam.location = cam_pos
    cam.rotation_euler = (center - cam_pos).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam

    tmp = OUT_HY3D / f"_prop_ui_{obj.name}.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp))
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    rgba = np.flipud(px.reshape((size, size, 4))).copy()
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)

    rgb = rgba[..., :3]
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * 1.06, 0.0, 1.0)
    final_rgba = hy3d.add_double_comic_outline(rgba, ink_px=5.0, white_px=6.2)
    hy3d.save_rgba_png(final_rgba, out_ui_png)

    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cd)
    bpy.data.objects.remove(sun, do_unlink=True)
    bpy.data.lights.remove(sun_d)
    bpy.data.worlds.remove(world)
    obj.data.materials.clear()
    for m in orig_mats:
        obj.data.materials.append(m)
    bpy.data.materials.remove(mat)
    bpy.data.images.remove(img)
    return final_rgba


def main() -> int:
    args = parse_args()
    only = set(args.only)

    qa_rows: List[np.ndarray] = []
    manifest: List[dict] = []

    for prop_id, group, target_h, target_tris, ui_yaw, ui_pitch in PROP_SPECS:
        if not args.all and prop_id not in only:
            continue
        glb_path = OUT_HY3D / f"batch_{prop_id}_raw.glb"
        if not glb_path.is_file():
            raise FileNotFoundError(f"Missing raw prop GLB: {glb_path}")

        out_dir = ARTCDN_PROPS / prop_id
        out_dir.mkdir(parents=True, exist_ok=True)
        out_fbx = out_dir / f"{prop_id}.fbx"
        out_albedo = out_dir / f"{prop_id}_albedo.png"
        out_ui = out_dir / f"{prop_id}_ui.png"

        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = p0_props.import_weld_and_normalize(glb_path, prop_id, target_h, yaw_deg=0.0)

        # Extract 1024x1024 cel-smoothed pastel albedo
        p0_props.extract_pastel_albedo(obj, out_albedo, target_size=1024)

        # Render 512x512 studio UI sprite on full 18k-tri welded mesh BEFORE decimation!
        ui_rgba = render_prop_ui_512(obj, out_albedo, out_ui, yaw_deg=ui_yaw, pitch_deg=ui_pitch, size=512)

        # Decimate to 1.5k-1.8k tris + bake soft figurine grounding AO
        tris, verts = p0_props.decimate_and_bake_soft_ao(obj, target_tris)
        p0_props.bind_preview_material(obj, out_albedo)

        # Render 3D views (0° / -35° / 180°) + place 256px downsampled UI sprite as Col 3!
        strip_4 = p0_props.render_4views_strip(obj, frame_size=256)
        # Keep cols 0 (0°), 1 (-35°), 3 (180°) + ui_rgba[::2, ::2] as col 3
        ui_256 = ui_rgba[::2, ::2, :]
        row_4 = np.concatenate([
            strip_4[:, 0:256, :],
            strip_4[:, 256:512, :],
            strip_4[:, 768:1024, :],
            ui_256,
        ], axis=1)
        qa_rows.append(row_4)

        fbx_kb = p0_props.export_static_prop_fbx(obj, out_fbx)
        pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
        dims = (
            round(max(p.x for p in pts) - min(p.x for p in pts), 3),
            round(max(p.y for p in pts) - min(p.y for p in pts), 3),
            round(max(p.z for p in pts) - min(p.z for p in pts), 3),
        )
        info = {
            "id": prop_id,
            "group": group,
            "tris": tris,
            "verts": verts,
            "fbx_kb": round(fbx_kb, 1),
            "albedo_kb": out_albedo.stat().st_size // 1024,
            "ui_kb": out_ui.stat().st_size // 1024,
            "z_min_blender": round(min(p.z for p in pts), 4),
            "unity_whd_m": [dims[0], dims[2], dims[1]],
        }
        manifest.append(info)
        print(
            f"✅ [{prop_id}] grp={group:14s} tris={tris} fbx={fbx_kb:.1f}KB "
            f"albedo={info['albedo_kb']}KB ui={info['ui_kb']}KB unity_WHD={info['unity_whd_m']} z_min={info['z_min_blender']}"
        )

    if qa_rows:
        TMP_DIR.mkdir(parents=True, exist_ok=True)
        sheet = np.concatenate(qa_rows, axis=0)
        bg = np.zeros_like(sheet)
        bg[..., :3] = (0.93, 0.89, 0.92)
        bg[..., 3] = 1.0
        a = sheet[..., 3:4]
        comp = bg * (1.0 - a) + sheet * a
        comp[..., 3] = 1.0
        qa_out = TMP_DIR / "qa_p1_props.png"
        hy3d.save_rgba_png(comp, qa_out)
        print(f"🖼️ 12-prop QA contact sheet -> {qa_out}")

    if manifest:
        m_out = OUT_HY3D / "p1_props_manifest.json"
        m_out.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        print(f"📄 Manifest saved -> {m_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
