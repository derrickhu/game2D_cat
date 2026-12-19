#!/usr/bin/env python3
"""Legacy Hunyuan3D comparisons in tmp/wing-studies/wave2/<id>/.
Run build_jewel_wings.py for the wearable meshes and finish palettes.
  - <id>.fbx        (1.4k-1.8k tris, HeroRig 28-bone skinned: Wing.L/Wing.R + Chest or 100% Chest for single-piece items)
  - <id>_albedo.png (1024x1024 cel-smoothed pastel albedo PNG)
  - <id>_icon.png   (256x256 studio 3D thumbnail with crisp sticker outline)

Also generates:
  - tmp/qa_p1_wings_on_doll.png (10 rows x 4 cols: Front / 3/4 / Side / Back mounted on real hero_chibi_rig + hair_apricot + tpl_sailor_puff!)
  - Tools/ai3d/out_hy3d/p1_wings_manifest.json

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/process_p1_wings.py -- --all
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path
from typing import Dict, List, Tuple

import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS_AI3D / "out_hy3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
ARTCDN_WINGS = ROOT / "tmp" / "wing-studies" / "wave2"
TMP_DIR = ROOT / "tmp"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

sys.path.insert(0, str(TOOLS_AI3D))
import process_hy3d_assets as hy3d
import process_p1_heads as heads_mod

# (wing_id, target_span_m, y_offset_from_back_y, z_center_m, yaw_deg, rig_mode, target_tris, icon_yaw_deg)
# rig_mode:
#   "pair"      -> smooth Wing.L / Wing.R across |x| in [0.03, 0.07], Chest at center
#   "soft_pair" -> softer Wing.L / Wing.R flutter on outer ribbons/loops (<= 0.55 weight), Chest core
#   "center"    -> 100% Chest rigid/floating centered sway (zero split-tearing!)
WING_SPECS: List[Tuple[str, float, float, float, float, str, int, float]] = [
    ("wing_angel_feather",  1.06, 0.165, 0.700,   0.0, "pair",      1600, -10.0),
    ("wing_crystal_fairy",  1.08, 0.165, 0.675,   0.0, "pair",      1650, -10.0),
    ("wing_lolita_bow",     0.86, 0.155, 0.575, 180.0, "soft_pair", 1700, -14.0),
    ("wing_plush_bear",     0.54, 0.185, 0.625, 180.0, "center",    1750, -18.0),
    ("wing_star_halo",      0.92, 0.215, 1.010,   0.0, "center",    1600, -10.0),
    ("wing_sakura_petal",   1.02, 0.165, 0.680,   0.0, "pair",      1650, -10.0),
    ("wing_ice_snowflake",  1.00, 0.165, 0.685,   0.0, "pair",      1600, -10.0),
    ("wing_butterfly_cape", 1.06, 0.165, 0.685,   0.0, "pair",      1650, -10.0),
    ("wing_cloud_rainbow",  0.96, 0.220, 0.845,   0.0, "center",    1600, -12.0),
    ("wing_silk_ribbons",   1.02, 0.155, 0.640,   0.0, "soft_pair", 1550, -14.0),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--skip-qa", action="store_true")
    return ap.parse_args(argv)


def process_one_wing(
    wing_id: str,
    target_span: float,
    y_off: float,
    z_center: float,
    yaw_deg: float,
    rig_mode: str,
    target_tris: int,
    icon_yaw_deg: float,
    lm: Dict[str, float],
) -> dict:
    glb_path = OUT_HY3D / f"batch_{wing_id}_raw.glb"
    if not glb_path.is_file():
        raise FileNotFoundError(f"Missing raw wing GLB: {glb_path}")

    out_dir = ARTCDN_WINGS / wing_id
    out_dir.mkdir(parents=True, exist_ok=True)
    out_fbx = out_dir / f"{wing_id}.fbx"
    out_albedo = out_dir / f"{wing_id}_albedo.png"
    out_icon = out_dir / f"{wing_id}_icon.png"

    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = hy3d.import_and_join_glb(glb_path, f"Wing_{wing_id}", yaw_deg=0.0)

    # First extract 1024x1024 cel-polished albedo
    hy3d.extract_pastel_albedo(obj, out_albedo, target_size=1024, sharpen=0.78, cel_smooth=True, sigma_c=0.062)

    # Render crisp 256x256 studio icon BEFORE applying 180° back-mount flip so icon always shows the pretty front!
    heads_mod.render_studio_icon(obj, out_albedo, out_icon, size=256, yaw_deg=icon_yaw_deg, pitch_deg=10.0)

    # Now apply back-mount orientation (e.g. 180° for teddy bear backpack & lolita back bow so face/brooch looks outward!)
    if abs(yaw_deg) > 1e-3:
        obj.rotation_euler[2] = math.radians(yaw_deg)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)

    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs = [c.x for c in coords]
    ys = [c.y for c in coords]
    zs = [c.z for c in coords]
    cx = 0.5 * (min(xs) + max(xs))
    cy = 0.5 * (min(ys) + max(ys))
    cz = 0.5 * (min(zs) + max(zs))
    sc = target_span / max(max(xs) - min(xs), 1e-4)

    # For plush_bear, anchor front strap plane snugly against back_y + 0.045 instead of center Y
    if wing_id == "wing_plush_bear":
        target_y = (lm["back_y"] + 0.042) - min(ys) * sc
    else:
        target_y = (lm["back_y"] + y_off) - cy * sc

    obj.location = (-cx * sc, target_y, z_center - cz * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.context.view_layer.update()

    tris = hy3d.decimate_smooth_and_vcol(obj, target_tris, outline_alpha=0.85)
    hy3d.bake_figurine_vertex_ao(obj, "wing")

    arm_obj = hy3d.create_standard_hero_armature(lm)
    obj.vertex_groups.clear()
    vg_l = obj.vertex_groups.new(name="Wing.L")
    vg_r = obj.vertex_groups.new(name="Wing.R")
    vg_c = obj.vertex_groups.new(name="Chest")

    for vi, v in enumerate(obj.data.vertices):
        ax = abs(v.co.x)
        if rig_mode == "center":
            vg_c.add([vi], 1.0, "REPLACE")
        elif rig_mode == "soft_pair":
            # Gentle flutter on outer loops/tails (max 0.52 wing weight), solid Chest center
            t = float(np.clip((ax - 0.10) / 0.24, 0.0, 1.0)) * 0.52
            if t < 0.005:
                vg_c.add([vi], 1.0, "REPLACE")
            else:
                vg_c.add([vi], 1.0 - t, "REPLACE")
                (vg_l if v.co.x >= 0 else vg_r).add([vi], t, "REPLACE")
        else:
            # Smooth pair blend across |x| in [0.025, 0.075] so center filigree never tears!
            t = float(np.clip((ax - 0.025) / 0.050, 0.0, 1.0))
            if t < 0.005:
                vg_c.add([vi], 1.0, "REPLACE")
            elif t > 0.995:
                (vg_l if v.co.x >= 0 else vg_r).add([vi], 1.0, "REPLACE")
            else:
                vg_c.add([vi], 1.0 - t, "REPLACE")
                (vg_l if v.co.x >= 0 else vg_r).add([vi], t, "REPLACE")

    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm_obj
    obj.parent = arm_obj

    fbx_kb = hy3d.export_rigged_fbx(arm_obj, [obj], out_fbx)
    fpts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    info = {
        "id": wing_id,
        "rig_mode": rig_mode,
        "yaw_deg": yaw_deg,
        "tris": tris,
        "fbx_kb": fbx_kb,
        "albedo_kb": out_albedo.stat().st_size // 1024,
        "icon_kb": out_icon.stat().st_size // 1024,
        "bounds_x": [round(min(p.x for p in fpts), 3), round(max(p.x for p in fpts), 3)],
        "bounds_y": [round(min(p.y for p in fpts), 3), round(max(p.y for p in fpts), 3)],
        "bounds_z": [round(min(p.z for p in fpts), 3), round(max(p.z for p in fpts), 3)],
    }
    print(
        f"✅ [{wing_id}] mode={rig_mode:9s} tris={tris} fbx={fbx_kb}KB "
        f"albedo={info['albedo_kb']}KB icon={info['icon_kb']}KB "
        f"Y={info['bounds_y']} Z={info['bounds_z']}"
    )
    return info


def render_wings_on_doll_qa(manifest: List[dict], tile_size: int = 256) -> None:
    """Mount all 10 exported wings onto hero_chibi_rig + hair_apricot + tpl_sailor_puff
    and render Front (0°) / 3/4 (-38°) / Side (90°) / Back (180°) QA contact sheet."""
    body_fbx = RES_ROOT / "Models" / "hero_chibi_rig.fbx"
    head_fbx = RES_ROOT / "Models" / "hair_apricot.fbx"
    dress_fbx = RES_ROOT / "Models" / "tpl_sailor_puff.fbx"
    body_tex = RES_ROOT / "Textures" / "body_skin.png"
    head_tex = RES_ROOT / "Textures" / "hair_apricot.png"
    dress_tex = RES_ROOT / "Textures" / "tpl_teal_sailor.png"

    rows = []
    for item in manifest:
        wid = item["id"]
        w_fbx = ARTCDN_WINGS / wid / f"{wid}.fbx"
        w_tex = ARTCDN_WINGS / wid / f"{wid}_albedo.png"

        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(body_fbx))
        for o in list(bpy.context.scene.objects):
            if o.type == "MESH":
                if "TorsoInner" in o.name or "UpperArms" in o.name:
                    bpy.data.objects.remove(o, do_unlink=True)
                else:
                    heads_mod.bind_simple_clay_mat(o, body_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(head_fbx))
        for o in bpy.context.scene.objects:
            if o not in before and o.type == "MESH":
                heads_mod.bind_simple_clay_mat(o, head_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(dress_fbx))
        for o in bpy.context.scene.objects:
            if o not in before and o.type == "MESH":
                heads_mod.bind_simple_clay_mat(o, dress_tex)

        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(w_fbx))
        for o in bpy.context.scene.objects:
            if o not in before and o.type == "MESH":
                heads_mod.bind_simple_clay_mat(o, w_tex)

        sc = bpy.context.scene
        sc.render.engine = "BLENDER_EEVEE"
        sc.render.resolution_x = tile_size
        sc.render.resolution_y = tile_size
        sc.render.film_transparent = True
        sc.view_settings.view_transform = "Standard"

        world = bpy.data.worlds.new("WingQAWorld")
        world.use_nodes = True
        world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
        world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
        sc.world = world

        sun_d = bpy.data.lights.new("Sun", "SUN")
        sun_d.energy = 2.4
        sun = bpy.data.objects.new("Sun", sun_d)
        sc.collection.objects.link(sun)
        sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))

        cd = bpy.data.cameras.new("Cam")
        cd.type = "ORTHO"
        cd.ortho_scale = 1.72
        cam = bpy.data.objects.new("Cam", cd)
        sc.collection.objects.link(cam)
        sc.camera = cam

        tiles = []
        for yaw in (0.0, -38.0, 90.0, 180.0):
            dist = 4.0
            yr = math.radians(yaw)
            pr = math.radians(8.0)
            target = mathutils.Vector((0.0, 0.05, 0.78))
            cam.location = (
                dist * math.cos(pr) * math.sin(yr),
                target.y - dist * math.cos(pr) * math.cos(yr),
                target.z + dist * math.sin(pr),
            )
            cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
            tmp = OUT_HY3D / f"_qa_wg_{wid}.png"
            sc.render.filepath = str(tmp)
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(tmp))
            px = np.empty(tile_size * tile_size * 4, dtype=np.float32)
            im.pixels.foreach_get(px)
            bpy.data.images.remove(im)
            tmp.unlink(missing_ok=True)
            rgba = np.flipud(px.reshape((tile_size, tile_size, 4)))
            bg = np.array([0.92, 0.88, 0.94], dtype=np.float32)
            a = rgba[..., 3:4]
            comp = np.concatenate([bg * (1.0 - a) + rgba[..., :3] * a, np.ones((tile_size, tile_size, 1), dtype=np.float32)], axis=-1)
            tiles.append(comp)
        rows.append(np.concatenate(tiles, axis=1))

    TMP_DIR.mkdir(parents=True, exist_ok=True)
    qa_out = TMP_DIR / "qa_p1_wings_on_doll.png"
    hy3d.save_rgba_png(np.concatenate(rows, axis=0), qa_out)
    print(f"🖼️ Doll-mounted 10-wing QA contact sheet -> {qa_out}")


def main() -> int:
    args = parse_args()
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    only = set(args.only)

    manifest = []
    for spec in WING_SPECS:
        wid = spec[0]
        if not args.all and wid not in only:
            continue
        info = process_one_wing(*spec, lm=lm)
        manifest.append(info)

    if manifest and not args.skip_qa:
        render_wings_on_doll_qa(manifest, tile_size=256)

    if manifest:
        m_out = OUT_HY3D / "p1_wings_manifest.json"
        m_out.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")
        print(f"📄 Manifest saved -> {m_out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
