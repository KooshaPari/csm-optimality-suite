"""
Blender 5.3 Clean-Room Studio Preview Renderer for Mod 7 Pack A
Arranges all 8 original Pack A .fbx landmarks in a clean 4x2 isometric architectural diorama
and renders a 1024x1024 PNG via Cycles CPU (100% original geometry, zero vanilla assets).
Author: KooshaPari | License: CC0-1.0
"""

import math
import os
import sys

import bpy
from mathutils import Vector

ITEMS = [
    ("civic_city_hall",     (0.84, 0.80, 0.72, 1.0)),
    ("civic_courthouse",    (0.80, 0.74, 0.66, 1.0)),
    ("civic_central_bank",  (0.70, 0.72, 0.74, 1.0)),
    ("civic_market_hall",   (0.76, 0.50, 0.38, 1.0)),
    ("civic_logistics_hub", (0.72, 0.76, 0.80, 1.0)),
    ("civic_clinic",        (0.86, 0.88, 0.90, 1.0)),
    ("civic_wte_plant",     (0.66, 0.72, 0.70, 1.0)),
    ("defense_radar_pad",   (0.50, 0.56, 0.46, 1.0)),
]


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:]
    mesh_dir = args[0]
    out_png = args[1]

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'
    scene.render.image_settings.compression = 90

    # World sky lighting (soft slate-blue architectural studio)
    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.14, 0.19, 0.27, 1.0)
        bg.inputs[1].default_value = 0.9

    # Ground plinth studio plane
    bpy.ops.mesh.primitive_plane_add(size=240.0, location=(0, 0, -0.32))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("GroundMat")
    gmat.use_nodes = True
    bsdf = gmat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.16, 0.20, 0.25, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.85
    ground.data.materials.append(gmat)

    # Import all 8 landmarks in a 4x2 architectural showcase grid
    spacing_x = 26.5
    spacing_y = 22.0
    for idx, (name, rgba) in enumerate(ITEMS):
        col = idx % 4
        row = idx // 4
        px = (col - 1.5) * spacing_x
        py = (0.5 - row) * spacing_y

        fbx_path = os.path.join(mesh_dir, f"{name}.fbx")
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fbx_path)
        imported = [o for o in bpy.data.objects if o not in before]

        mat = bpy.data.materials.new(f"Mat_{name}")
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = rgba
            bsdf.inputs["Roughness"].default_value = 0.62

        for obj in imported:
            obj.location = Vector((px, py, 0.0))
            if obj.type == 'MESH':
                obj.data.materials.clear()
                obj.data.materials.append(mat)

    # Key sun + fill light
    sun_data = bpy.data.lights.new("KeySun", type='SUN')
    sun_data.energy = 3.8
    sun_data.color = (1.0, 0.96, 0.89)
    sun_obj = bpy.data.objects.new("KeySun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(48), math.radians(15), math.radians(-38))

    fill_data = bpy.data.lights.new("FillSun", type='SUN')
    fill_data.energy = 1.2
    fill_data.color = (0.72, 0.84, 1.0)
    fill_obj = bpy.data.objects.new("FillSun", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(60), math.radians(-10), math.radians(135))

    # Isometric orthographic camera framing all 8 landmarks cleanly
    cam_data = bpy.data.cameras.new("IsoCam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 112.0
    cam_obj = bpy.data.objects.new("IsoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_pos = Vector((58.0, -76.0, 62.0))
    target = Vector((0.0, 2.0, 4.0))
    direction = target - cam_pos
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)
    print("PREVIEW_RENDERED_OK", out_png)


if __name__ == "__main__":
    main()
