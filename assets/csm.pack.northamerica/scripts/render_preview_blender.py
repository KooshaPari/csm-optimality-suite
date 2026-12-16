"""
Blender 5.3 Clean-Room Studio Preview Renderer for Mod 7 Pack B
Arranges all 6 original Pack B .fbx North American props in a crisp 3x2 isometric
architectural showcase and renders a 1024x1024 PNG via Cycles CPU (100% original geometry).
Author: KooshaPari | License: CC0-1.0
"""

import math
import os
import sys

import bpy
from mathutils import Vector

ITEMS = [
    # Back row (taller/larger corridor & retail anchors)
    ("na_midrise_corridor",   (0.74, 0.68, 0.62, 1.0)),
    ("na_supermarket",        (0.84, 0.78, 0.68, 1.0)),
    ("na_row_townhomes",      (0.78, 0.56, 0.48, 1.0)),
    # Front row (human-scale neighborhood & corner icons)
    ("na_suburban_craftsman", (0.64, 0.70, 0.58, 1.0)),
    ("na_strip_plaza",        (0.86, 0.80, 0.70, 1.0)),
    ("na_drivein_diner",      (0.88, 0.42, 0.36, 1.0)),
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

    # Warm dusk-slate architectural studio world lighting
    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.14, 0.19, 0.27, 1.0)
        bg.inputs[1].default_value = 0.95

    # Studio ground plane
    bpy.ops.mesh.primitive_plane_add(size=240.0, location=(0, 0, -0.32))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("GroundMat")
    gmat.use_nodes = True
    bsdf = gmat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.16, 0.20, 0.25, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.86
    ground.data.materials.append(gmat)

    # Import all 6 props in a clean 3x2 showcase grid
    spacing_x = 29.0
    spacing_y = 24.0
    for idx, (name, rgba) in enumerate(ITEMS):
        col = idx % 3
        row = idx // 3
        px = (col - 1.0) * spacing_x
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
            bsdf.inputs["Roughness"].default_value = 0.60

        for obj in imported:
            obj.location = Vector((px, py, 0.0))
            if obj.type == 'MESH':
                obj.data.materials.clear()
                obj.data.materials.append(mat)

    # Key sun + cool fill sun
    sun_data = bpy.data.lights.new("KeySun", type='SUN')
    sun_data.energy = 3.8
    sun_data.color = (1.0, 0.95, 0.88)
    sun_obj = bpy.data.objects.new("KeySun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(46), math.radians(15), math.radians(-38))

    fill_data = bpy.data.lights.new("FillSun", type='SUN')
    fill_data.energy = 1.25
    fill_data.color = (0.72, 0.84, 1.0)
    fill_obj = bpy.data.objects.new("FillSun", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(60), math.radians(-10), math.radians(135))

    # Isometric orthographic camera framing all 6 props cleanly
    cam_data = bpy.data.cameras.new("IsoCam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 98.0
    cam_obj = bpy.data.objects.new("IsoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_pos = Vector((54.0, -72.0, 56.0))
    target = Vector((0.0, 1.0, 3.5))
    direction = target - cam_pos
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)
    print("PREVIEW_RENDERED_OK", out_png)


if __name__ == "__main__":
    main()
