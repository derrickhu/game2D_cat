#!/usr/bin/env python3
"""Blender 5.2.1 Post-Processing Pipeline for all 7 Phase 0 Hunyuan3D-2 Hero Props:
- Reads Tools/ai3d/out_hy3d/p0_<name>_raw.glb
- Welds UV seam vertices (remove_doubles 0.0003) to eliminate Hunyuan3D open-seam pinholes
- Normalizes upright (+Z up in Blender -> +Y up in Unity), front facing -Y in Blender (-> -Z in Unity),
  bottom-center pivot strictly at (0, 0, 0), normalized to target height (0.55..0.85m)
- Extracts & bilateral cel-smooths + edge-gated sharpens Albedo PNG (512px or 1024px)
- Decimates to 800..1,600 tris with UV preservation & smooth shading
- Bakes soft Nendoroid figurine vertex-alpha AO (RGB=1,1,1, A=0.72..1.00)
- Exports clean static FBX (embed_textures=False, bake_space_transform=True, -Z forward, +Y up)
  + sidecar PNG directly to Assets/DressSort/Resources/Dress3D/Props/<name>.{fbx,png}
- Renders 4-view QA contact sheet (0° Front / -35° 3/4 / 90° Side / 180° Back) to:
  Tools/ai3d/out_hy3d/p0_props_qa.png

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/p0_concepts/process_p0_props.py -- --all

  # Orientation override example:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/p0_concepts/process_p0_props.py -- --all \
    --yaw-overrides prop_gold_lock:180 prop_lucky_cat:90
"""
from __future__ import annotations

import argparse
import json
import math
import sys
from pathlib import Path
from typing import Dict, List, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[3]
OUT_HY3D = ROOT / "Tools" / "ai3d" / "out_hy3d"
PROPS_DIR = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D" / "Props"

# (name, target_height_m, target_tris, tex_size, default_yaw_deg)
PROP_SPECS: List[Tuple[str, float, int, int, float]] = [
    ("prop_mystery_box",  0.62, 1200,  512, 0.0),
    ("prop_victory_box",  0.78, 1500, 1024, 0.0),
    ("prop_gold_lock",    0.55, 1100,  512, 0.0),
    ("prop_wing_key",     0.60, 1100,  512, 0.0),
    ("prop_retro_alarm",  0.58, 1200,  512, 0.0),
    ("prop_lucky_cat",    0.72, 1500, 1024, 0.0),
    ("prop_heart_mirror", 0.85, 1400, 1024, 0.0),
]


def parse_args() -> argparse.Namespace:
    argv = sys.argv[sys.argv.index("--") + 1 :] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--only", nargs="*", default=[])
    ap.add_argument("--default-yaw", type=float, default=0.0)
    ap.add_argument("--yaw-overrides", nargs="*", default=[], help="name:deg pairs")
    ap.add_argument("--qa-frame", type=int, default=256)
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


def bilateral_cel_smooth_rgb(rgb: np.ndarray, radius: int = 4, sigma_c: float = 0.058, passes: int = 2) -> np.ndarray:
    out = rgb.astype(np.float32, copy=True)
    sigma_s = max(radius * 0.58, 1.0)
    offsets = list(range(-radius, radius + 1))
    s_weights = [math.exp(-0.5 * (d / sigma_s) ** 2) for d in offsets]

    for p_idx in range(passes):
        sc = sigma_c * (0.82 ** p_idx)
        inv_2sc2 = -0.5 / max(sc * sc, 1e-5)

        pad_x = np.pad(out, ((0, 0), (radius, radius), (0, 0)), mode="edge")
        num = np.zeros_like(out)
        den = np.zeros(out.shape[:2] + (1,), dtype=np.float32)
        w_img = out.shape[1]
        for d, sw in zip(offsets, s_weights):
            shifted = pad_x[:, radius + d : radius + d + w_img, :]
            diff = shifted - out
            w = sw * np.exp((diff * diff).sum(axis=2, keepdims=True) * inv_2sc2)
            num += shifted * w
            den += w
        out = num / np.maximum(den, 1e-6)

        pad_y = np.pad(out, ((radius, radius), (0, 0), (0, 0)), mode="edge")
        num = np.zeros_like(out)
        den = np.zeros(out.shape[:2] + (1,), dtype=np.float32)
        h_img = out.shape[0]
        for d, sw in zip(offsets, s_weights):
            shifted = pad_y[radius + d : radius + d + h_img, :, :]
            diff = shifted - out
            w = sw * np.exp((diff * diff).sum(axis=2, keepdims=True) * inv_2sc2)
            num += shifted * w
            den += w
        out = num / np.maximum(den, 1e-6)

    return np.clip(out, 0.0, 1.0)


def unsharp_mask_rgb(rgb: np.ndarray, strength: float = 0.58, passes: int = 1) -> np.ndarray:
    blur = rgb
    for _ in range(passes):
        p = np.pad(blur, ((0, 0), (2, 2), (0, 0)), mode="edge")
        bx = (p[:, 0:-4] + 4.0 * p[:, 1:-3] + 6.0 * p[:, 2:-2] + 4.0 * p[:, 3:-1] + p[:, 4:]) * (1.0 / 16.0)
        q = np.pad(bx, ((2, 2), (0, 0), (0, 0)), mode="edge")
        blur = (q[0:-4, :] + 4.0 * q[1:-3, :] + 6.0 * q[2:-2, :] + 4.0 * q[3:-1, :] + q[4:, :]) * (1.0 / 16.0)
    detail = rgb - blur
    mag = np.sqrt((detail * detail).sum(axis=2, keepdims=True))
    gate = np.clip((mag - 0.014) / 0.042, 0.0, 1.0)
    return np.clip(rgb + detail * (strength * gate), 0.0, 1.0)


def polish_backside_palette(name: str, rgb: np.ndarray) -> np.ndarray:
    """Fix Hunyuan3D single-view metallic/backside olive/teal color hallucinations on lock & alarm
    while keeping front hero faces 100% untouched."""
    r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    luma = 0.299 * r + 0.587 * g + 0.114 * b

    if name == "prop_gold_lock":
        # Front is champagne gold (R>G>B, warm) + pink gem (R>B>G).
        # Back hallucinated olive-greenish-yellow (G >= R - 0.04 and G > B + 0.12) & dark teal shackle (B >= R and G >= R).
        is_pink = (r > g + 0.10) & (b > g + 0.05)
        is_olive = (~is_pink) & (g > r - 0.05) & (g > b + 0.14)
        is_teal = (~is_pink) & (g >= r - 0.02) & (b >= r - 0.02) & (luma < 0.65)
        # Smooth blend mask
        bad = np.clip(
            np.maximum(
                np.clip((g - (r - 0.06)) / 0.08, 0.0, 1.0) * np.clip((g - b - 0.10) / 0.12, 0.0, 1.0),
                is_teal.astype(np.float32),
            ),
            0.0,
            1.0,
        )
        bad = np.where(is_pink, 0.0, bad)
        # Cohesive champagne-gold target preserving relative shading
        rel = np.clip(luma / 0.68, 0.55, 1.18)
        gold_target = np.stack([
            np.clip(0.95 * rel, 0.0, 1.0),
            np.clip(0.84 * rel, 0.0, 1.0),
            np.clip(0.56 * rel, 0.0, 1.0),
        ], axis=-1)
        rgb = rgb * (1.0 - bad[..., None]) + gold_target * bad[..., None]

    elif name == "prop_retro_alarm":
        # Front rim is pastel mint (B >= R, G >= R), bells are champagne gold (R > G + 0.08),
        # dial is warm ivory (luma > 0.84, low sat). Backplate hallucinated olive-yellow-green (G ≈ R >> B).
        is_olive_back = (
            (g > r - 0.06)
            & (g > b + 0.18)
            & (r > 0.45)
            & (luma < 0.88)
        )
        bad = np.clip(
            np.clip((g - (r - 0.07)) / 0.09, 0.0, 1.0)
            * np.clip((g - b - 0.16) / 0.14, 0.0, 1.0)
            * np.clip((0.90 - luma) / 0.10, 0.0, 1.0),
            0.0,
            1.0,
        )
        bad = np.maximum(bad, is_olive_back.astype(np.float32) * 0.92)
        rel = np.clip(luma / 0.72, 0.65, 1.12)
        mint_target = np.stack([
            np.clip(0.74 * rel, 0.0, 1.0),
            np.clip(0.92 * rel, 0.0, 1.0),
            np.clip(0.88 * rel, 0.0, 1.0),
        ], axis=-1)
        rgb = rgb * (1.0 - bad[..., None]) + mint_target * bad[..., None]

    return np.clip(rgb, 0.0, 1.0)


def extract_pastel_albedo(obj: bpy.types.Object, out_png: Path, target_size: int) -> Optional[bpy.types.Image]:
    src_img = None
    for mat in obj.data.materials:
        if not mat or not mat.use_nodes:
            continue
        for node in mat.node_tree.nodes:
            if node.type == "TEX_IMAGE" and node.image is not None and node.image.size[0] > 0:
                src_img = node.image
                break
        if src_img is not None:
            break
    if src_img is None:
        print(f"  ⚠️ [{obj.name}] No embedded BaseColor texture found!")
        return None

    dup = src_img.copy()
    if max(dup.size[0], dup.size[1]) != target_size:
        dup.scale(target_size, target_size)
    w, h = dup.size[0], dup.size[1]
    px = np.empty(w * h * 4, dtype=np.float32)
    dup.pixels.foreach_get(px)
    rgba = px.reshape((h, w, 4))
    rgb = np.clip(rgba[..., :3], 0.0, 1.0)

    rad = 4 if w >= 1024 else 3
    rgb = bilateral_cel_smooth_rgb(rgb, radius=rad, sigma_c=0.056, passes=2)
    rgb = polish_backside_palette(obj.name, rgb)

    # Warm candy matte-PVC lift matching game2D_cat Option B aesthetic
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgb = np.clip(luma + (rgb - luma) * 1.16, 0.0, 1.0)
    rgb = np.clip(np.power(rgb, 0.92) * 1.03, 0.0, 1.0)
    rgb = unsharp_mask_rgb(rgb, strength=0.60, passes=2 if w >= 1024 else 1)

    rgba[..., :3] = rgb
    rgba[..., 3] = 1.0
    dup.pixels.foreach_set(rgba.ravel())
    out_png.parent.mkdir(parents=True, exist_ok=True)
    dup.filepath_raw = str(out_png)
    dup.file_format = "PNG"
    dup.save()
    return dup


def import_weld_and_normalize(glb_path: Path, name: str, target_h: float, yaw_deg: float) -> bpy.types.Object:
    bpy.ops.import_scene.gltf(filepath=str(glb_path))
    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    if not meshes:
        raise RuntimeError(f"No mesh found in {glb_path}")
    bpy.ops.object.select_all(action="DESELECT")
    for m in meshes:
        m.select_set(True)
    bpy.context.view_layer.objects.active = meshes[0]
    if len(meshes) > 1:
        bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name

    # Mandatory pitfall guard: glTF imports with QUATERNION rotation mode
    obj.rotation_mode = "XYZ"
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if abs(yaw_deg) > 1e-3:
        obj.rotation_euler[2] = math.radians(yaw_deg)
        bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)

    # Mandatory pitfall guard: weld split UV-island vertices before Decimate to prevent pinholes!
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0003)
    # Remove any tiny stray disconnected floater islands (< 20 faces)
    bm.faces.ensure_lookup_table()
    visited = set()
    comps = []
    for f in bm.faces:
        if f in visited:
            continue
        comp = []
        stack = [f]
        visited.add(f)
        while stack:
            cur = stack.pop()
            comp.append(cur)
            for e in cur.edges:
                for nf in e.link_faces:
                    if nf not in visited:
                        visited.add(nf)
                        stack.append(nf)
        comps.append(comp)
    if len(comps) > 1:
        max_len = max(len(c) for c in comps)
        del_faces = [f for c in comps if len(c) < min(20, max_len // 10) for f in c]
        if del_faces:
            bmesh.ops.delete(bm, geom=del_faces, context="FACES")
            loose = [v for v in bm.verts if not v.link_faces]
            if loose:
                bmesh.ops.delete(bm, geom=loose, context="VERTS")
    bm.to_mesh(obj.data)
    bm.free()

    # Normalize: upright +Z, exact bottom-center pivot (0, 0, 0), height = target_h
    bpy.context.view_layer.update()
    coords = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [c.x for c in coords], [c.y for c in coords], [c.z for c in coords]
    cx = 0.5 * (min(xs) + max(xs))
    cy = 0.5 * (min(ys) + max(ys))
    min_z, max_z = min(zs), max(zs)
    h_cur = max(max_z - min_z, 1e-4)
    sc = target_h / h_cur
    obj.location = (-cx * sc, -cy * sc, -min_z * sc)
    obj.scale = (sc, sc, sc)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    obj.data.polygons.foreach_set("use_smooth", [True] * len(obj.data.polygons))
    bpy.context.view_layer.update()
    return obj


def decimate_and_bake_soft_ao(obj: bpy.types.Object, target_tris: int) -> Tuple[int, int]:
    mesh = obj.data
    mesh.calc_loop_triangles()
    cur_tris = len(mesh.loop_triangles)
    if cur_tris > target_tris:
        mod = obj.modifiers.new("Decimate", "DECIMATE")
        mod.decimate_type = "COLLAPSE"
        mod.ratio = max(0.03, target_tris / float(cur_tris))
        mod.use_collapse_triangulate = True
        mod.delimit = {"UV"}
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=mod.name)

    mesh = obj.data
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
    mesh.calc_loop_triangles()

    # Bake soft figurine contact + underside + curvature AO into vertex color Alpha (0.72..1.00)
    verts = mesh.vertices
    n_v = len(verts)
    zs = [v.co.z for v in verts]
    z_max = max(zs) if zs else 1.0
    v_ao = [1.0] * n_v
    for vi, v in enumerate(verts):
        ao = 1.0
        nz = v.normal.z
        # Subtle ground contact grounding near z=0
        t_bot = max(0.0, min(1.0, v.co.z / max(z_max * 0.16, 0.06)))
        ao *= (0.86 + 0.14 * t_bot)
        # Soft underside shading for plump toy volume
        if nz < -0.15:
            ao *= (1.0 - 0.16 * min(1.0, (-nz - 0.15) / 0.85))
        v_ao[vi] = max(0.72, min(1.0, ao))

    # 2 passes of neighbor smoothing for buttery matte-PVC AO
    adj: List[List[int]] = [[] for _ in range(n_v)]
    for e in mesh.edges:
        a, b = e.vertices[0], e.vertices[1]
        adj[a].append(b)
        adj[b].append(a)
    for _ in range(2):
        nxt = list(v_ao)
        for vi, nb in enumerate(adj):
            if nb:
                nxt[vi] = v_ao[vi] * 0.55 + (sum(v_ao[j] for j in nb) / float(len(nb))) * 0.45
        v_ao = nxt

    if not mesh.color_attributes:
        mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
    ca = mesh.color_attributes.active_color or mesh.color_attributes[0]
    mesh.color_attributes.active_color = ca
    col_data = ca.data
    for poly in mesh.polygons:
        for li in poly.loop_indices:
            vi = mesh.loops[li].vertex_index
            col_data[li].color = (1.0, 1.0, 1.0, v_ao[vi])

    return len(mesh.loop_triangles), len(verts)


def bind_preview_material(obj: bpy.types.Object, tex_png: Path) -> None:
    mat = bpy.data.materials.new(f"Mat_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.62
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.30
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(tex_png))
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)


def render_4views_strip(obj: bpy.types.Object, frame_size: int = 256) -> np.ndarray:
    """Render 0° Front (-Y) / -35° 3/4 / 90° Side / 180° Back strip."""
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

    bpy.context.view_layer.update()
    pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
    xs, ys, zs = [p.x for p in pts], [p.y for p in pts], [p.z for p in pts]
    cx, cy, cz = 0.5 * (min(xs) + max(xs)), 0.5 * (min(ys) + max(ys)), 0.5 * (min(zs) + max(zs))
    span = max(max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs), 0.3)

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

    dist = 3.6
    elev = math.radians(14.0)
    cam.location = (cx, cy - dist * math.cos(elev), cz + dist * math.sin(elev))
    cam.rotation_euler = (mathutils.Vector((cx, cy, cz)) - cam.location).to_track_quat("-Z", "Y").to_euler()

    frames = []
    tmp_p = OUT_HY3D / "_qa_p0_tmp.png"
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

    obj.parent = None
    obj.matrix_world = orig_mw
    bpy.data.objects.remove(pivot)
    bpy.data.objects.remove(cam)
    bpy.data.objects.remove(sun)
    return np.concatenate(frames, axis=1)


def export_static_prop_fbx(obj: bpy.types.Object, out_fbx: Path) -> float:
    out_fbx.parent.mkdir(parents=True, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=str(out_fbx),
        use_selection=True,
        object_types={"MESH"},
        axis_forward="Z",
        axis_up="Y",
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        bake_space_transform=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="AUTO",
        embed_textures=False,
        colors_type="SRGB",
    )
    return out_fbx.stat().st_size / 1024.0


def main() -> int:
    args = parse_args()
    yaw_map: Dict[str, float] = {}
    for item in args.yaw_overrides:
        if ":" in item:
            k, v = item.split(":", 1)
            yaw_map[k.strip()] = float(v)

    only_set = set(args.only)
    PROPS_DIR.mkdir(parents=True, exist_ok=True)

    qa_rows: List[np.ndarray] = []
    report: List[dict] = []

    for name, target_h, target_tris, tex_size, def_yaw in PROP_SPECS:
        if not args.all and name not in only_set:
            continue
        glb_path = OUT_HY3D / f"p0_{name}_raw.glb"
        if not glb_path.is_file():
            print(f"⚠️ Skipping missing GLB: {glb_path}")
            continue

        bpy.ops.wm.read_factory_settings(use_empty=True)
        yaw = yaw_map.get(name, def_yaw + args.default_yaw)
        obj = import_weld_and_normalize(glb_path, name, target_h, yaw)

        out_png = PROPS_DIR / f"{name}.png"
        extract_pastel_albedo(obj, out_png, target_size=tex_size)

        tris, verts = decimate_and_bake_soft_ao(obj, target_tris)
        bind_preview_material(obj, out_png)

        # Render QA directly on final decimated mesh + final cel-smoothed texture!
        qa_rows.append(render_4views_strip(obj, frame_size=args.qa_frame))

        out_fbx = PROPS_DIR / f"{name}.fbx"
        fbx_kb = export_static_prop_fbx(obj, out_fbx)
        png_kb = out_png.stat().st_size / 1024.0 if out_png.is_file() else 0.0

        pts = [obj.matrix_world @ mathutils.Vector(c) for c in obj.bound_box]
        dims = (
            round(max(p.x for p in pts) - min(p.x for p in pts), 3),
            round(max(p.y for p in pts) - min(p.y for p in pts), 3),
            round(max(p.z for p in pts) - min(p.z for p in pts), 3),
        )
        info = {
            "name": name,
            "yaw_deg": yaw,
            "tris": tris,
            "verts": verts,
            "fbx_kb": round(fbx_kb, 1),
            "tex_size": tex_size,
            "png_kb": round(png_kb, 1),
            "blender_xyz_dims_m": dims,
            "unity_whd_m": [dims[0], dims[2], dims[1]],
        }
        report.append(info)
        print(
            f"📦 [{name}] tris={tris} verts={verts} fbx={fbx_kb:.1f}KB "
            f"tex={tex_size}px ({png_kb:.1f}KB) unity_size(W,H,D)={info['unity_whd_m']} yaw={yaw}°"
        )

    if qa_rows:
        sheet = np.concatenate(qa_rows, axis=0)
        bg = np.zeros_like(sheet)
        bg[..., :3] = (0.24, 0.22, 0.28)
        bg[..., 3] = 1.0
        a = sheet[..., 3:4]
        comp = bg * (1.0 - a) + sheet * a
        comp[..., 3] = 1.0
        qa_out = OUT_HY3D / "p0_props_qa.png"
        save_rgba_png(comp, qa_out)
        print(f"🖼️ 4-view QA contact sheet saved -> {qa_out}")

    manifest_out = OUT_HY3D / "p0_props_manifest.json"
    manifest_out.write_text(json.dumps(report, indent=2, ensure_ascii=False), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
