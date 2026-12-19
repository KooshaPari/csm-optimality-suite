"""
Renders a 1024x1024 preview of Pack F LOD0 meshes for banner compositing.
Author: KooshaPari | License: CC0-1.0
"""
import bpy, math, os, sys

ITEMS = [
    "concrete_plant",
    "brickworks",
    "steel_mill",
    "timber_yard",
    "grain_silo",
    "rail_freight_terminal",
    "district_heating_plant",
]

def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    for m in list(bpy.data.meshes):
        if m.users == 0:
            bpy.data.meshes.remove(m)

def look_at(cam, target, dist=30.0, elev_deg=28.0, azim_deg=-45.0):
    az = math.radians(azim_deg)
    el = math.radians(elev_deg)
    cam.location = (
        target.x + dist * math.cos(el) * math.cos(az),
        target.y + dist * math.cos(el) * math.sin(az),
        target.z + dist * math.sin(el),
    )
    direction = target - cam.location
    rot_quat = direction.to_track_quat('-Z', 'Y')
    cam.rotation_euler = rot_quat.to_euler()

def main():
    argv = sys.argv
    argv = argv[argv.index("--") + 1:] if "--" in argv else []
    mesh_dir = argv[0]
    out_png = argv[1]

    clear_scene()

    # Layout in a row/grid
    positions = [
        (-18,  8, 0),
        (-6,   8, 0),
        (6,    8, 0),
        (18,   8, 0),
        (-12, -6, 0),
        (2,   -6, 0),
        (16,  -6, 0),
    ]
    imported = []
    for name, pos in zip(ITEMS, positions):
        path = os.path.join(mesh_dir, name + ".fbx")
        before = set(bpy.data.objects.keys())
        bpy.ops.import_scene.fbx(filepath=path)
        after = [bpy.data.objects[k] for k in bpy.data.objects.keys() if k not in before]
        if not after:
            # fallback: take selected
            after = [o for o in bpy.context.selected_objects]
        for o in after:
            o.location.x += pos[0]
            o.location.y += pos[1]
            o.location.z += pos[2]
            imported.append(o)

    # Ground plane
    bpy.ops.mesh.primitive_plane_add(size=120, location=(0, 0, -0.31))
    ground = bpy.context.active_object
    mat = bpy.data.materials.new("Ground")
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.22, 0.23, 0.25, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.9
    ground.data.materials.append(mat)

    # Simple material for imports
    obj_mat = bpy.data.materials.new("PropMat")
    obj_mat.use_nodes = True
    bsdf = obj_mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.62, 0.62, 0.64, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.7
        bsdf.inputs["Metallic"].default_value = 0.15
    for o in imported:
        if o.type == 'MESH':
            if not o.data.materials:
                o.data.materials.append(obj_mat)
            else:
                o.data.materials[0] = obj_mat

    # Camera
    cam_data = bpy.data.cameras.new("Cam")
    cam_obj = bpy.data.objects.new("Cam", cam_data)
    bpy.context.collection.objects.link(cam_obj)
    bpy.context.scene.camera = cam_obj
    cam_data.lens = 55
    target = bpy.data.objects.new("Target", None)
    target.location = (0.0, 1.5, 3.0)
    bpy.context.collection.objects.link(target)
    look_at(cam_obj, target.location, dist=52.0, elev_deg=24.0, azim_deg=-52.0)

    # Light
    light_data = bpy.data.lights.new(name="Key", type='SUN')
    light_data.energy = 3.2
    light_obj = bpy.data.objects.new(name="Key", object_data=light_data)
    bpy.context.collection.objects.link(light_obj)
    light_obj.rotation_euler = (math.radians(55), math.radians(15), math.radians(-35))
    fill = bpy.data.lights.new(name="Fill", type='AREA')
    fill.energy = 400
    fill_obj = bpy.data.objects.new(name="Fill", object_data=fill)
    bpy.context.collection.objects.link(fill_obj)
    fill_obj.location = (-20, -20, 20)
    fill_obj.rotation_euler = (math.radians(60), 0, math.radians(-45))

    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_WORKBENCH'
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 1024
    scene.render.filepath = out_png
    scene.render.image_settings.file_format = 'PNG'
    # workbench settings
    scene.display_settings.display_device = 'sRGB'
    if hasattr(scene, 'view_settings'):
        scene.view_settings.view_transform = 'Standard'
    wb = scene.display
    # shading
    sh = scene.display.shading if hasattr(scene.display, 'shading') else None
    try:
        scene.display.shading.light = 'STUDIO'
        scene.display.shading.color_type = 'OBJECT'
        scene.display.shading.show_shadows = True
    except Exception:
        pass

    bpy.ops.render.render(write_still=True)
    print("RENDER_OK", out_png)

if __name__ == "__main__":
    main()
