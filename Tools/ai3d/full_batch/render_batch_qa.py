#!/usr/bin/env python3
"""Blender 5.2.1 4-View Visual QA Contact Sheet Renderer for the 38-model Full-Game Mega-Batch.

Renders crisp 4-view (0° Front / -35° 3/4 / 90° Side / 180° Back) QA sheets directly from
Tools/ai3d/out_hy3d/batch_<name>_raw.glb to:
  Tools/ai3d/out_hy3d/batch_qa_{dresses,wings,heads,props}.png

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/full_batch/render_batch_qa.py -- --categories dresses wings
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/full_batch/render_batch_qa.py -- --all
"""
from __future__ import annotations

import argparse
import json
import math
import subprocess
import sys
from pathlib import Path
from typing import Dict, List, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from batch_manifest import CATEGORIES, ITEMS, OUT_HY3D, BatchItem, glb_path_for  # noqa: E402


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--categories", nargs="*", choices=CATEGORIES, default=[])
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--frame-size", type=int, default=224)
    return ap.parse_args(argv)


def save_rgba_png(arr: np.ndarray, path: Path) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    h, w, _ = arr.shape
    flipped = np.flipud(np.clip(arr, 0.0, 1.0)).astype(np.float32)
    img = bpy.data.images.new(path.stem, width=w, height=h, alpha=True)
    img.pixels.foreach_set(flipped.ravel())
    img.filepath_raw = str(path)
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def render_glb_4views(glb_path: Path, frame_size: int) -> Tuple[np.ndarray, int]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(glb_path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh in {glb_path}")
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.rotation_mode = "XYZ"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

    # Weld split UV seam vertices so QA renders clean watertight shading
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0003)
    bm.to_mesh(obj.data)
    bm.free()

    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    obj.data.calc_loop_triangles()
    tris = len(obj.data.loop_triangles)

    # Ensure matte-PVC friendly roughness if Principled BSDF exists
    for mat in obj.data.materials:
        if mat and mat.node_tree:
            for n in mat.node_tree.nodes:
                if n.type == "BSDF_PRINCIPLED":
                    n.inputs["Roughness"].default_value = 0.65

    bpy.context.view_layer.update()
    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
    cx, cy, cz = 0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))
    span = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs), 0.3)

    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = frame_size
    scene.render.resolution_y = frame_size
    scene.render.film_transparent = True
    scene.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("QAWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    scene.world = world

    sun_d = bpy.data.lights.new("QASun", "SUN")
    sun_d.energy = 2.4
    sun = bpy.data.objects.new("QASun", sun_d)
    scene.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(38), math.radians(-20), math.radians(-28))

    cam_d = bpy.data.cameras.new("QACam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = span * 1.28
    cam = bpy.data.objects.new("QACam", cam_d)
    scene.collection.objects.link(cam)
    scene.camera = cam

    pivot = bpy.data.objects.new("QAPivot", None)
    scene.collection.objects.link(pivot)
    pivot.location = (cx, cy, cz)
    bpy.context.view_layer.update()
    orig_mw = obj.matrix_world.copy()
    obj.parent = pivot
    obj.matrix_world = orig_mw
    bpy.context.view_layer.update()

    dist = span * 3.5
    elev = math.radians(14.0)
    cam.location = (cx, cy - dist * math.cos(elev), cz + dist * math.sin(elev))
    cam.rotation_euler = (mathutils.Vector((cx, cy, cz)) - cam.location).to_track_quat("-Z", "Y").to_euler()

    frames = []
    tmp_p = OUT_HY3D / "_qa_batch_tmp.png"
    for yaw in (0.0, -35.0, 90.0, 180.0):
        pivot.rotation_euler = (0.0, 0.0, math.radians(yaw))
        scene.render.filepath = str(tmp_p)
        bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(str(tmp_p))
        px = np.empty(frame_size * frame_size * 4, dtype=np.float32)
        im.pixels.foreach_get(px)
        frames.append(np.flipud(px.reshape((frame_size, frame_size, 4))))
        bpy.data.images.remove(im)
    tmp_p.unlink(missing_ok=True)
    return np.concatenate(frames, axis=1), tris


def stamp_row_labels(png_path: Path, labels: List[str], row_h: int) -> None:
    """Use /usr/bin/python3 PIL to stamp crisp row labels on the left edge of the QA sheet."""
    code = (
        "import json, sys; from PIL import Image, ImageDraw; "
        "p, row_h, labels = sys.argv[1], int(sys.argv[2]), json.loads(sys.argv[3]); "
        "im = Image.open(p).convert('RGB'); d = ImageDraw.Draw(im); "
        "[d.rectangle((4, i*row_h+4, 240, i*row_h+24), fill=(26, 22, 34)) or "
        "d.text((8, i*row_h+8), lbl, fill=(255, 244, 232)) for i, lbl in enumerate(labels)]; "
        "im.save(p, 'PNG')"
    )
    subprocess.run(["/usr/bin/python3", "-c", code, str(png_path), str(row_h), json.dumps(labels)], check=False)


def main() -> int:
    args = parse_args()
    if args.only:
        only_set = set(args.only)
        selected = [it for it in ITEMS if it.name in only_set]
    elif args.categories:
        cat_set = set(args.categories)
        selected = [it for it in ITEMS if it.category in cat_set]
    else:
        selected = list(ITEMS)

    by_cat: Dict[str, List[BatchItem]] = {}
    for it in selected:
        by_cat.setdefault(it.category, []).append(it)

    for cat, items in by_cat.items():
        rows: List[np.ndarray] = []
        labels: List[str] = []
        for it in items:
            glb = glb_path_for(it.name)
            if not glb.is_file() or glb.stat().st_size < 100_000:
                print(f"⚠️ Skipping missing/small GLB: {glb.name}")
                continue
            strip, tris = render_glb_4views(glb, args.frame_size)
            rows.append(strip)
            mb = glb.stat().st_size / (1024 * 1024)
            labels.append(f"{it.name} ({tris}t, {mb:.1f}MB)")
            print(f"🎬 QA rendered [{cat}] {it.name}: {tris} tris, {mb:.2f} MB")

        if not rows:
            continue
        sheet = np.concatenate(rows, axis=0)
        bg = np.zeros_like(sheet)
        bg[..., :3] = (0.24, 0.22, 0.28)
        bg[..., 3] = 1.0
        a = sheet[..., 3:4]
        comp = bg * (1.0 - a) + sheet * a
        comp[..., 3] = 1.0
        out_name = f"batch_qa_{cat}.png" if not args.only else f"batch_qa_reroll_{'_'.join(args.only[:2])}.png"
        out_path = OUT_HY3D / out_name
        save_rgba_png(comp, out_path)
        stamp_row_labels(out_path, labels, args.frame_size)
        print(f"🖼️ Saved 4-view QA sheet -> {out_path} ({len(rows)} rows)")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
