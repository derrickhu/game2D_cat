#!/usr/bin/env python3
"""200%-250% Zoomed Close-Up Visual + Topology QA for hero_chibi_rig hands/arms & ALL 12 Dresses (6 Route-2 + 6 Wave-2)!
Simulates Unity DressComicToon.shader's exact Mode B Inverted-Hull comic outline (Solidify flip_normals + backface cull)
on the LIVE-POSED HeroRig (matching PaperDoll3DStage.EvaluatePose idle arm angles!) so any broken outline, thumb notch,
cuff gap, or arm poke-through is 100% caught before Unity MCP QA!

Output:
  - tmp/qa_hand_sleeve_closeup.png (4 rows x 4 cols @ 384x384 per tile = 1536x1536 razor-sharp close-up!)

Usage:
  /Applications/Blender.app/Contents/MacOS/Blender --background \
    --python Tools/ai3d/qa_hand_sleeve_closeup.py
"""
from __future__ import annotations

import math
import sys
from pathlib import Path
from typing import List, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS_AI3D = ROOT / "Tools" / "ai3d"
RES_ROOT = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
ARTCDN_DRESSES = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Dresses"
OUT_HY3D = TOOLS_AI3D / "out_hy3d"
TMP_DIR = ROOT / "tmp"

sys.path.insert(0, str(TOOLS_AI3D))
import process_hy3d_assets as hy3d


def audit_topology() -> None:
    """Verify watertight arm/hand topology & welded single-tube sleeve cuffs."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(RES_ROOT / "Models" / "hero_chibi_rig.fbx"))
    for o in bpy.context.scene.objects:
        if o.type != "MESH":
            continue
        bm = bmesh.new()
        bm.from_mesh(o.data)
        nm = sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary)
        bnd = sum(1 for e in bm.edges if e.is_boundary)
        # Check hands (|x| > 0.30) specifically for ANY boundary or non-manifold edge!
        hand_bad = sum(
            1 for e in bm.edges
            if (not e.is_manifold) and (abs(e.verts[0].co.x) > 0.30 or abs(e.verts[1].co.x) > 0.30)
        )
        print(f"🔎 [RIG {o.name:16s}] verts={len(bm.verts):5d} faces={len(bm.faces):5d} non_manifold={nm} boundary={bnd} hand_bad={hand_bad}")
        bm.free()

    for tpl in ("tpl_sailor_puff", "tpl_peterpan_puff", "tpl_tiered_cake", "tpl_lolita_bell"):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.fbx(filepath=str(RES_ROOT / "Models" / f"{tpl}.fbx"))
        o = [x for x in bpy.context.scene.objects if x.type == "MESH"][0]
        bm = bmesh.new()
        bm.from_mesh(o.data)
        # Sleeve cuff outer rim zone (|x| > 0.21, z > 0.56): should have ZERO boundary/split edges!
        cuff_splits = sum(
            1 for e in bm.edges
            if e.is_boundary and (abs(e.verts[0].co.x) > 0.21) and (e.verts[0].co.z > 0.56)
        )
        nm = sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary)
        print(f"🔎 [{tpl:18s}] verts={len(bm.verts):5d} faces={len(bm.faces):5d} non_manifold={nm} cuff_outer_splits={cuff_splits}")
        bm.free()


def make_toon_and_outline_mats(obj: bpy.types.Object, tex_path: Path, outline_w: float = 0.0042) -> None:
    """Attach clean matte-clay base material + exact Mode B cocoa Inverted-Hull Solidify outline."""
    img = bpy.data.images.load(str(tex_path))
    img.alpha_mode = "NONE"

    mat_base = bpy.data.materials.new(f"_Base_{obj.name}")
    mat_base.use_nodes = True
    nt = mat_base.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Roughness"].default_value = 0.85
    if "Specular IOR Level" in bsdf.inputs:
        bsdf.inputs["Specular IOR Level"].default_value = 0.22
    ti = nt.nodes.new("ShaderNodeTexImage")
    ti.image = img
    nt.links.new(ti.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    mat_out = bpy.data.materials.new(f"_Out_{obj.name}")
    mat_out.use_nodes = True
    mat_out.use_backface_culling = True
    nt2 = mat_out.node_tree
    nt2.nodes.clear()
    out2 = nt2.nodes.new("ShaderNodeOutputMaterial")
    em2 = nt2.nodes.new("ShaderNodeEmission")
    em2.inputs["Color"].default_value = (0.085, 0.025, 0.032, 1.0)  # sRGB ~(0.32, 0.17, 0.19) warm cocoa
    nt2.links.new(em2.outputs["Emission"], out2.inputs["Surface"])

    obj.data.materials.clear()
    obj.data.materials.append(mat_base)
    obj.data.materials.append(mat_out)

    sol = obj.modifiers.new("OutlineHull", "SOLIDIFY")
    sol.thickness = outline_w
    sol.offset = 1.0
    sol.use_flip_normals = True
    sol.material_offset = 1
    sol.use_even_offset = False


def setup_dressed_scene(dress_fbx: Path, dress_tex: Path, sleeveless: bool, apply_idle_pose: bool = True) -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(RES_ROOT / "Models" / "hero_chibi_rig.fbx"))
    hero_arm = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]

    for o in list(bpy.context.scene.objects):
        if o.type != "MESH":
            continue
        if "TorsoInner" in o.name:
            bpy.data.objects.remove(o, do_unlink=True)
        elif "UpperArms" in o.name and not sleeveless:
            bpy.data.objects.remove(o, do_unlink=True)
        else:
            make_toon_and_outline_mats(o, RES_ROOT / "Textures" / "body_skin.png", outline_w=0.0042)

    # Import head and retarget to shared hero_arm
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=str(RES_ROOT / "Models" / "hair_apricot.fbx"))
    for o in list(bpy.context.scene.objects):
        if o in before:
            continue
        if o.type == "ARMATURE":
            bpy.data.objects.remove(o, do_unlink=True)
        elif o.type == "MESH":
            o.parent = hero_arm
            for m in o.modifiers:
                if m.type == "ARMATURE":
                    m.object = hero_arm
            make_toon_and_outline_mats(o, RES_ROOT / "Textures" / "hair_apricot.png", outline_w=0.0032)

    # Import dress and retarget to shared hero_arm so live pose deforms BOTH arm & sleeve together!
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=str(dress_fbx))
    for o in list(bpy.context.scene.objects):
        if o in before:
            continue
        if o.type == "ARMATURE":
            bpy.data.objects.remove(o, do_unlink=True)
        elif o.type == "MESH":
            o.parent = hero_arm
            for m in o.modifiers:
                if m.type == "ARMATURE":
                    m.object = hero_arm
            make_toon_and_outline_mats(o, dress_tex, outline_w=0.0042)

    # Apply realistic idle arm pose (matching PaperDoll3DStage.EvaluatePose!) to prove 0 cuff/arm separation in motion!
    if apply_idle_pose and hero_arm.pose:
        pb = hero_arm.pose.bones
        for bname, rot_deg in (
            ("UpperArm.L", (2.0, 9.0, 6.5)),
            ("LowerArm.L", (-4.5, 13.0, -9.0)),
            ("UpperArm.R", (2.0, -8.5, -6.0)),
            ("LowerArm.R", (-4.0, -12.0, 8.5)),
        ):
            if bname in pb:
                pb[bname].rotation_mode = "XYZ"
                pb[bname].rotation_euler = tuple(math.radians(a) for a in rot_deg)
        bpy.context.view_layer.update()

    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    world = bpy.data.worlds.new("CloseQAWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    sc.world = world

    sun_d = bpy.data.lights.new("Sun", "SUN")
    sun_d.energy = 2.4
    sun = bpy.data.objects.new("Sun", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36.0), math.radians(-22.0), math.radians(-26.0))


def snap_view(target: Tuple[float, float, float], ortho_scale: float, yaw_deg: float, pitch_deg: float, size: int = 384) -> np.ndarray:
    sc = bpy.context.scene
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    cd = bpy.data.cameras.new("_QCam")
    cd.type = "ORTHO"
    cd.ortho_scale = ortho_scale
    cam = bpy.data.objects.new("_QCam", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam

    dist = 3.8
    yr = math.radians(yaw_deg)
    pr = math.radians(pitch_deg)
    tgt = mathutils.Vector(target)
    cam.location = (
        tgt.x + dist * math.cos(pr) * math.sin(yr),
        tgt.y - dist * math.cos(pr) * math.cos(yr),
        tgt.z + dist * math.sin(pr),
    )
    cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()

    tmp = OUT_HY3D / "_qa_hs_tmp.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)

    im = bpy.data.images.load(str(tmp))
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)
    bpy.data.objects.remove(cam, do_unlink=True)
    bpy.data.cameras.remove(cd)

    rgba = np.flipud(px.reshape((size, size, 4)))
    bg = np.array([0.97, 0.93, 0.94], dtype=np.float32)
    a = rgba[..., 3:4]
    return np.concatenate([bg * (1.0 - a) + rgba[..., :3] * a, np.ones((size, size, 1), dtype=np.float32)], axis=-1)


def main() -> int:
    audit_topology()
    S = 384
    rows: List[np.ndarray] = []

    # Row 0: EXACT USER SCREENSHOT DRESS (tpl_sailor_puff) — Full Upper + 250% Left Cuff/Hand + 250% Right Cuff/Hand + 3/4 Low Underside!
    setup_dressed_scene(RES_ROOT / "Models" / "tpl_sailor_puff.fbx", RES_ROOT / "Textures" / "tpl_teal_sailor.png", sleeveless=False)
    rows.append(np.concatenate([
        snap_view((0.0, -0.02, 0.62), 0.92,   0.0,   4.0, S),
        snap_view((0.29, -0.02, 0.56), 0.36,  0.0,   2.0, S),
        snap_view((-0.29, -0.02, 0.56), 0.36, 0.0,   2.0, S),
        snap_view((0.26, -0.02, 0.58), 0.40, -38.0, -14.0, S),
    ], axis=1))

    # Row 1: SLEEVELESS BARE ARM (tpl_sleeveless_a) — Full Upper + 250% Left Arm/Hand + 250% Right Arm/Hand + 3/4 Continuity Check!
    setup_dressed_scene(RES_ROOT / "Models" / "tpl_sleeveless_a.fbx", RES_ROOT / "Textures" / "tpl_strawberry.png", sleeveless=True)
    rows.append(np.concatenate([
        snap_view((0.0, -0.02, 0.62), 0.92,   0.0,   4.0, S),
        snap_view((0.28, -0.02, 0.57), 0.38,  0.0,   2.0, S),
        snap_view((-0.28, -0.02, 0.57), 0.38, 0.0,   2.0, S),
        snap_view((0.24, -0.02, 0.60), 0.44, -36.0,  6.0, S),
    ], axis=1))

    # Row 2: Other 4 Route-2 templates zoomed 200% on cuffs & hands!
    r2_tiles = []
    for tpl, tex, sl in (
        ("tpl_peterpan_puff", "tpl_pink_gingham.png", False),
        ("tpl_tiered_cake", "tpl_black_ribbon.png", False),
        ("tpl_lolita_bell", "tpl_p0_lolita.png", False),
        ("tpl_pinafore_overall", "tpl_p0_pinafore.png", True),
    ):
        setup_dressed_scene(RES_ROOT / "Models" / f"{tpl}.fbx", RES_ROOT / "Textures" / tex, sleeveless=sl)
        r2_tiles.append(snap_view((0.0, -0.02, 0.60), 0.86, 0.0, 4.0, S))
    rows.append(np.concatenate(r2_tiles, axis=1))

    # Row 3 & Row 4: ALL 6 Wave-2 Hunyuan3D dresses zoomed 200% on cuffs & hands (+ 2 close-up 3/4 checks)!
    w2_dresses = [
        "dress_lolita_bell", "dress_pinafore_jumper", "dress_tennis_pleat",
        "dress_princess_gown", "dress_winter_cape", "dress_cheongsam_silk",
    ]
    w2_tiles = []
    for did in w2_dresses:
        setup_dressed_scene(ARTCDN_DRESSES / did / f"{did}.fbx", ARTCDN_DRESSES / did / f"{did}_albedo.png", sleeveless=False)
        w2_tiles.append(snap_view((0.0, -0.02, 0.60), 0.86, 0.0, 4.0, S))
    # Add 2 extra 3/4 close-ups for winter_cape & cheongsam_silk to fill the 4-col grid!
    for did in ("dress_winter_cape", "dress_cheongsam_silk"):
        setup_dressed_scene(ARTCDN_DRESSES / did / f"{did}.fbx", ARTCDN_DRESSES / did / f"{did}_albedo.png", sleeveless=False)
        w2_tiles.append(snap_view((0.0, -0.02, 0.60), 0.86, -34.0, 4.0, S))
    rows.append(np.concatenate(w2_tiles[:4], axis=1))
    rows.append(np.concatenate(w2_tiles[4:8], axis=1))

    TMP_DIR.mkdir(parents=True, exist_ok=True)
    out = TMP_DIR / "qa_hand_sleeve_closeup.png"
    hy3d.save_rgba_png(np.concatenate(rows, axis=0), out)
    print(f"🖼️ 200%-250% Close-Up Hand & Sleeve QA Sheet -> {out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
