"""Render the three sculpted wigs without a face. Called by build_crown_hair.py --icons."""

import json
import re
from pathlib import Path
import bpy
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

ROOT = Path(__file__).resolve().parents[2]
SHEET = ROOT / "ArtSource/WardrobeIcons"


def dye_colors():
    catalog = (
        ROOT / "Assets/DressSort/Scripts/Data/WardrobeStyleCatalog.cs"
    ).read_text()
    overrides = dict(re.findall(r'\{ "(hair_\w+)",\s*\(Hex\("#(\w{6})"\)', catalog))
    beads = re.findall(r'dyeMain = Hex\("#(\w{6})"\)', catalog)
    assert len(beads) == 7
    return overrides, beads


def rgb(value):
    return tuple(((n / 255 + 0.055) / 1.055) ** 2.4 for n in bytes.fromhex(value)) + (
        1.0,
    )


def material(name, value):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bs = mat.node_tree.nodes.get("Principled BSDF")
    bs.inputs["Base Color"].default_value = rgb(value)
    bs.inputs["Roughness"].default_value = 0.51
    bs.inputs["Specular IOR Level"].default_value = 0.26
    if name == "Hair":
        noise = mat.node_tree.nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 162.0
        bump = mat.node_tree.nodes.new("ShaderNodeBump")
        bump.inputs["Strength"].default_value = 0.24
        bump.inputs["Distance"].default_value = 0.006
        mat.node_tree.links.new(noise.outputs["Fac"], bump.inputs["Height"])
        mat.node_tree.links.new(bump.outputs["Normal"], bs.inputs["Normal"])
    return mat


def scene_for(wig):
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = True
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_x = scene.render.resolution_y = 384
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = "Standard"
    scene.world = bpy.data.worlds.new("Backdrop")
    scene.world.color = (0.49, 0.45, 0.49)
    target = Vector((0, 0, 1.2))
    for loc, energy, size, color in [
        ((-1.6, -1.8, 3.45), 93, 2.1, (1, 0.93, 0.86)),
        ((1.8, -1.6, 1.85), 49, 1.6, (0.82, 0.9, 1)),
        ((1, 1.45, 3), 58, 1.6, (1, 0.86, 0.69)),
    ]:
        data = bpy.data.lights.new("Softbox", "AREA")
        data.energy = energy
        data.color = color
        data.size = size
        light = bpy.data.objects.new("Softbox", data)
        scene.collection.objects.link(light)
        light.location = loc
        light.rotation_euler = (
            (target - light.location).to_track_quat("-Z", "Y").to_euler()
        )
    # The mannequin is removed on the cards. A small bounce inside the cap
    # keeps its lining visible at the actual 56-point display size.
    inner = bpy.data.lights.new("Bounce", "POINT")
    inner.energy = 0.42
    inner.shadow_soft_size = 0.14
    fill = bpy.data.objects.new("Bounce", inner)
    scene.collection.objects.link(fill)
    fill.location = (0, -0.008, 1.06)
    cam = bpy.data.objects.new("Ortho", bpy.data.cameras.new("Ortho"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.location = (0, -4, 1.56)
    cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 1
    bpy.context.view_layer.update()
    points = [world_to_camera_view(scene, cam, v.co) for v in wig.data.vertices]
    x, y = ([p[i] for p in points] for i in range(2))
    cam.location += cam.rotation_euler.to_matrix() @ Vector(
        ((max(x) + min(x) - 1) / 2, (max(y) + min(y) - 1) / 2, 0)
    )
    cam.data.ortho_scale = max(max(x) - min(x), max(y) - min(y)) * 1.044
    return scene


def render(styles, factory, hair, dest):
    rows = json.loads((SHEET / "pieces.json").read_text())
    overrides, beads = dye_colors()
    dest.mkdir(parents=True, exist_ok=True)
    for name in styles:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        group = {"head_double_buns": 3, "head_high_pony": 7, "head_maple_beret": 5}[
            name
        ]
        parts = factory(name).build()
        # Omit only the tucked-in closing triangles that sit inside the doll's face.
        crown = parts[0]
        for k in ["faces", "uv0", "uv2"]:
            crown[k] = crown[k][: 16 * 48]
        wig = hair.face.assemble(parts, "Wig")
        # Lift the nape behind the opening, leaving the free curls intact.
        for v in wig.data.vertices:
            weight = min(1.0, max(0.0, (v.co.y + 0.14) / 0.15)) * min(
                1.0, max(0.0, (0.3 - abs(v.co.x)) / 0.075)
            )
            hem = 0.958 - 0.9 * v.co.x**2
            v.co.z += max(0, hem - v.co.z) * weight * 0.71
        scene = scene_for(wig)
        dye = material("Hair", "F4B888")
        wig.data.materials.append(dye)
        for i, col in enumerate(hair.PALETTE):
            wig.data.materials.append(material(str(i), col))
        uv = wig.data.uv_layers["UVMap"].data
        for poly in wig.data.polygons:
            pos = uv[poly.loop_start].uv
            if pos.y > 0.9:
                poly.material_index = 1 + int(pos.x * 8)
        for j in range(7):
            key = rows[j][group]
            base = overrides.get(key, beads[j])
            dye.node_tree.nodes["Principled BSDF"].inputs[
                "Base Color"
            ].default_value = rgb(base)
            scene.render.filepath = str(dest / (key + ".png"))
            bpy.ops.render.render(write_still=True)
