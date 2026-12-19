"""
Blender 4.4+ Procedural Mesh Generator for Mod 8 Pack F
(CSM: World Styles & Civic Variety - Pack F: Supply Chains & Heavy Industry)

Author: KooshaPari
License: CC0-1.0 Universal (100% clean-room original procedural geometry)

Conventions (Citystate Metropolis Docs/Blender.md & Skills/citystate-props):
  - Metric units (1 Blender unit = 1 metre)
  - +Z up, front facing -Y, +X right when facing front
  - World origin (0, 0, 0) = center of base at ground level (plinth skirt down to -0.30 m)
  - Single UVMap mapped strictly to verified opaque regions of CSM's shared Prop_0 8x8 atlas
  - Outward-facing normals, manifold closed primitives, zero loose geometry
  - Binary FBX exported via default bpy.ops.export_scene.fbx(filepath=...)
  - Each asset has LOD0 (<name>.fbx) + LOD1 (<name>_far.fbx, <= 150 triangles)
"""

import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Euler, Matrix, Vector


def atlas_rect(col: int, row: int, u0f=0.05, u1f=0.95, v0f=0.05, v1f=0.95):
    """Return (u0, v0, u1, v1) in Blender UV space (V up) for Prop_0 8x8 cell (col, row from top)."""
    cu0 = col / 8.0
    cv0 = 1.0 - (row + 1) / 8.0
    step = 1.0 / 8.0
    return (
        cu0 + u0f * step,
        cv0 + v0f * step,
        cu0 + u1f * step,
        cv0 + v1f * step,
    )


# Verified opaque (minA=255) Prop_0 atlas sub-regions (same atlas convention as Pack A)
MAT = {
    "limestone": atlas_rect(7, 4),
    "cornice": atlas_rect(2, 5),
    "paving": atlas_rect(3, 5),
    "sand_plaster": atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95),
    "granite_dark": atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95),
    "concrete_stain": atlas_rect(5, 4),
    "glass_light": atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),
    "glass_dark": atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),
    "terracotta": atlas_rect(5, 0),
    "dark_roof": atlas_rect(1, 1),
    "white_clad": atlas_rect(0, 1),
    "light_metal": atlas_rect(1, 5),
    "dark_metal": atlas_rect(0, 5),
    "steel": atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),
    "galv_rivet": atlas_rect(4, 3),
    "bronze": atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),
    "solar": atlas_rect(6, 1, 0.05, 0.95, 0.55, 0.95),
    "tank_steel": atlas_rect(6, 1, 0.05, 0.95, 0.05, 0.45),
    "asphalt": atlas_rect(6, 3),
    "wood_ochre": atlas_rect(1, 0),
    "wood_brown": atlas_rect(2, 0),
    "wood_red": atlas_rect(3, 0),
    "brick": atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),
    "cont_red": atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),
    "cont_olive": atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),
    "cont_blue": atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),
    "red_accent": atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),
    "bin_green": atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),
    "bin_blue": atlas_rect(1, 2, 0.55, 0.95, 0.05, 0.45),
    "hazard": atlas_rect(4, 6, 0.05, 0.45, 0.55, 0.95),
    "hedge": atlas_rect(4, 7),
}


class ArchBuilder:
    """Clean procedural architectural bmesh builder with box/planar Prop_0 UV mapping."""

    def __init__(self, name: str):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()

    def _map_face_uv(self, face, rect, scale_uv=None):
        """Planar project face vertices onto rect (u0, v0, u1, v1) with no clipping outside rect."""
        u0, v0, u1, v1 = rect
        n = face.normal
        if n.length < 1e-6:
            for lp in face.loops:
                lp[self.uv].uv = (0.5 * (u0 + u1), 0.5 * (v0 + v1))
            return
        if abs(n.z) < 0.92:
            t_u = Vector((0.0, 0.0, 1.0)).cross(n).normalized()
            t_v = n.cross(t_u).normalized()
        else:
            t_u = Vector((1.0, 0.0, 0.0))
            t_v = Vector((0.0, 1.0, 0.0))
        coords = [(lp.vert.co.dot(t_u), lp.vert.co.dot(t_v)) for lp in face.loops]
        min_u = min(c[0] for c in coords)
        max_u = max(c[0] for c in coords)
        min_v = min(c[1] for c in coords)
        max_v = max(c[1] for c in coords)
        du = max(max_u - min_u, 1e-5)
        dv = max(max_v - min_v, 1e-5)
        for lp, (cu, cv) in zip(face.loops, coords):
            nu = (cu - min_u) / du
            nv = (cv - min_v) / dv
            lp[self.uv].uv = (u0 + nu * (u1 - u0), v0 + nv * (v1 - v0))

    def _add_poly_mesh(self, pts, face_defs, rect, face_rects=None):
        """Create vertices & faces, enforce outward orientation, assign UVs."""
        verts = [self.bm.verts.new(Vector(p)) for p in pts]
        created = []
        for idx, fidx in enumerate(face_defs):
            fverts = [verts[i] for i in fidx]
            try:
                f = self.bm.faces.new(fverts)
            except ValueError:
                # face exists; skip duplicate
                continue
            f.normal_update()
            created.append((f, face_rects[idx] if (face_rects and idx in face_rects) else rect))
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f, _ in created])
        for f, r in created:
            f.normal_update()
            self._map_face_uv(f, r)
        return created

    def box(self, cx, cy, z0, sx, sy, sz, rect, top_rect=None, rot_z=0.0):
        """Add closed box centered in X/Y at (cx, cy), base at z0, height sz."""
        hx, hy = sx * 0.5, sy * 0.5
        hz = sz * 0.5
        local = [
            Vector((-hx, -hy, -hz)),
            Vector(( hx, -hy, -hz)),
            Vector(( hx,  hy, -hz)),
            Vector((-hx,  hy, -hz)),
            Vector((-hx, -hy,  hz)),
            Vector(( hx, -hy,  hz)),
            Vector(( hx,  hy,  hz)),
            Vector((-hx,  hy,  hz)),
        ]
        rot = Euler((0.0, 0.0, rot_z), 'XYZ').to_matrix()
        center = Vector((cx, cy, z0 + hz))
        pts = [center + rot @ v for v in local]
        faces = [
            (0, 3, 2, 1),  # bottom
            (4, 5, 6, 7),  # top
            (0, 1, 5, 4),  # front -Y
            (2, 3, 7, 6),  # back +Y
            (1, 2, 6, 5),  # right +X
            (3, 0, 4, 7),  # left -X
        ]
        frects = {1: top_rect} if top_rect else None
        return self._add_poly_mesh(pts, faces, rect, frects)

    def gable_x(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
        """Gable prism running along X with ridge along X (shed/warehouse roof)."""
        hx, hy = sx * 0.5, sy * 0.5
        pts = [
            (cx - hx, cy - hy, z0),
            (cx - hx, cy + hy, z0),
            (cx - hx, cy,      z0 + ridge_h),
            (cx + hx, cy - hy, z0),
            (cx + hx, cy + hy, z0),
            (cx + hx, cy,      z0 + ridge_h),
        ]
        faces = [
            (0, 2, 1),       # left gable -X
            (3, 4, 5),       # right gable +X
            (0, 1, 4, 3),    # bottom
            (0, 3, 5, 2),    # front roof slope -Y
            (1, 2, 5, 4),    # back roof slope +Y
        ]
        frects = {3: roof_rect, 4: roof_rect}
        return self._add_poly_mesh(pts, faces, wall_rect, frects)

    def cylinder(self, cx, cy, z0, radius, height, sides, rect, cap_rect=None, top_rect=None):
        """Closed vertical cylinder/prism (manifold)."""
        cap = cap_rect or rect
        top = top_rect or cap
        ring_b = []
        ring_t = []
        for i in range(sides):
            a = (2.0 * math.pi * i) / sides
            x = cx + radius * math.cos(a)
            y = cy + radius * math.sin(a)
            ring_b.append((x, y, z0))
            ring_t.append((x, y, z0 + height))
        pts = ring_b + ring_t
        faces = []
        # side quads
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((i, j, sides + j, sides + i))
        # bottom cap (reverse winding)
        faces.append(tuple(reversed(range(sides))))
        # top cap
        faces.append(tuple(range(sides, 2 * sides)))
        frects = {len(faces) - 2: cap, len(faces) - 1: top}
        return self._add_poly_mesh(pts, faces, rect, frects)

    def cone_frustum(self, cx, cy, z0, r_bot, r_top, height, sides, rect, cap_rect=None, top_rect=None):
        """Closed vertical cone/frustum."""
        cap = cap_rect or rect
        top = top_rect or cap
        ring_b = []
        ring_t = []
        for i in range(sides):
            a = (2.0 * math.pi * i) / sides
            ring_b.append((cx + r_bot * math.cos(a), cy + r_bot * math.sin(a), z0))
            ring_t.append((cx + r_top * math.cos(a), cy + r_top * math.sin(a), z0 + height))
        pts = ring_b + ring_t
        faces = []
        for i in range(sides):
            j = (i + 1) % sides
            faces.append((i, j, sides + j, sides + i))
        faces.append(tuple(reversed(range(sides))))
        faces.append(tuple(range(sides, 2 * sides)))
        frects = {len(faces) - 2: cap, len(faces) - 1: top}
        return self._add_poly_mesh(pts, faces, rect, frects)

    def ramp(self, cx, cy, z0, sx, sy, z_hi_front, z_hi_back, rect):
        """Wedge/ramp box with different front/back top heights (for loading docks)."""
        hx, hy = sx * 0.5, sy * 0.5
        # front is -Y, back is +Y
        pts = [
            (cx - hx, cy - hy, z0),
            (cx + hx, cy - hy, z0),
            (cx + hx, cy + hy, z0),
            (cx - hx, cy + hy, z0),
            (cx - hx, cy - hy, z0 + z_hi_front),
            (cx + hx, cy - hy, z0 + z_hi_front),
            (cx + hx, cy + hy, z0 + z_hi_back),
            (cx - hx, cy + hy, z0 + z_hi_back),
        ]
        faces = [
            (0, 3, 2, 1),
            (4, 5, 6, 7),
            (0, 1, 5, 4),
            (2, 3, 7, 6),
            (1, 2, 6, 5),
            (3, 0, 4, 7),
        ]
        return self._add_poly_mesh(pts, faces, rect)

    def to_mesh(self):
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        mesh.update(calc_edges=True, calc_edges_loose=True)
        return mesh

# ---------------------------------------------------------------------------
# Helpers
# ---------------------------------------------------------------------------

def skirt(b, cx, cy, sx, sy, rect):
    """Plinth skirt down to -0.30m to avoid z-fighting at grade (CSM convention)."""
    b.box(cx, cy, -0.30, sx, sy, 0.30, rect)


def export_fbx(obj, filepath):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=filepath,
        use_selection=True,
        apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Y',
        axis_up='Z',
        object_types={'MESH'},
        use_mesh_modifiers=True,
        mesh_smooth_type='OFF',
        add_leaf_bones=False,
        bake_anim=False,
        path_mode='AUTO',
    )


def mesh_stats(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    tri_count = len(mesh.polygons) if len(mesh.polygons) > 0 else 0
    # actual triangle count (triangulated)
    tri_count = len(mesh.loop_triangles)
    verts = len(mesh.vertices)
    # UV bounds
    uv_layer = mesh.uv_layers.active
    umin = vmin = 1e9
    umax = vmax = -1e9
    if uv_layer:
        for d in uv_layer.data:
            u, v = d.uv.x, d.uv.y
            umin = min(umin, u); umax = max(umax, u)
            vmin = min(vmin, v); vmax = max(vmax, v)
    else:
        umin = vmin = umax = vmax = 0.0
    return {
        "triangles": int(tri_count),
        "vertices": int(verts),
        "uv_bounds": [round(umin, 6), round(vmin, 6), round(umax, 6), round(vmax, 6)],
    }


def build_object(name, builder_fn):
    b = ArchBuilder(name)
    builder_fn(b)
    mesh = b.to_mesh()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return obj


def clear_scene():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete(use_global=False)
    # purge orphan meshes
    for m in list(bpy.data.meshes):
        if m.users == 0:
            bpy.data.meshes.remove(m)

# ---------------------------------------------------------------------------
# LOD0 builders (7 industrial props)
# ---------------------------------------------------------------------------

def build_concrete_plant(b: ArchBuilder):
    # Base slab / truck loading yard
    skirt(b, 0.0, 0.0, 12.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 12.0, 10.0, 0.25, MAT["paving"], top_rect=MAT["asphalt"])  # yard
    # Twin aggregate/cement silos (cylinders)
    for x in (-3.0, 0.2):
        b.cylinder(x, 2.4, 0.25, 1.55, 8.2, 10, MAT["white_clad"], cap_rect=MAT["granite_dark"], top_rect=MAT["light_metal"])
        b.cone_frustum(x, 2.4, 8.45, 1.55, 0.7, 0.9, 10, MAT["light_metal"], top_rect=MAT["dark_metal"])  # roof cap
        b.cylinder(x, 2.4, 0.25, 0.35, 1.8, 8, MAT["steel"])  # discharge cone stub
    # Mixer tower / headhouse
    b.box(3.4, 0.8, 0.25, 3.2, 4.0, 6.2, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(3.4, -1.2, 4.5, 2.6, 1.2, 1.2, MAT["galv_rivet"])  # mixer drum housing
    b.cylinder(3.4, -1.2, 4.8, 0.7, 2.2, 8, MAT["tank_steel"])  # rotary drum (horizontal-ish represented as raised cylinder mass)
    # Conveyor chute to silos
    b.box(-1.2, 1.2, 5.2, 3.8, 0.8, 0.6, MAT["galv_rivet"], top_rect=MAT["dark_metal"])  # conveyor bridge
    b.box(-1.2, 1.2, 3.0, 0.5, 0.5, 2.2, MAT["steel"])  # support
    # Truck loading bay canopy
    b.box(3.2, -3.2, 0.25, 4.0, 2.8, 3.0, MAT["granite_dark"], top_rect=MAT["dark_roof"])
    b.box(3.2, -4.6, 2.6, 4.4, 0.4, 0.35, MAT["dark_roof"])  # canopy lip
    # Control cabin
    b.box(-4.6, -2.8, 0.25, 2.2, 2.0, 2.4, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    b.box(-4.6, -3.81, 0.8, 1.2, 0.05, 1.0, MAT["glass_dark"])  # window


def build_brickworks(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    # Hoffmann kiln hall (long brick building)
    b.box(-1.0, 0.6, 0.2, 8.5, 5.5, 4.2, MAT["brick"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.0, 0.6, 4.4, 8.8, 5.8, 1.6, MAT["brick"], MAT["dark_roof"])
    # Tall stepped brick smokestack
    b.box(4.6, 2.8, 0.2, 2.0, 2.0, 1.5, MAT["brick"])  # base plinth
    b.cylinder(4.6, 2.8, 1.7, 0.95, 7.5, 10, MAT["brick"], cap_rect=MAT["brick"], top_rect=MAT["granite_dark"])
    b.cylinder(4.6, 2.8, 9.2, 1.15, 0.5, 10, MAT["dark_metal"], top_rect=MAT["granite_dark"])  # cap ring
    # Clay drying shed (open sided)
    b.box(-4.2, -2.8, 0.2, 4.0, 3.2, 0.3, MAT["paving"], top_rect=MAT["sand_plaster"])  # floor
    for dx, dy in [(-5.9, -4.1), (-2.5, -4.1), (-5.9, -1.5), (-2.5, -1.5)]:
        b.box(dx, dy, 0.2, 0.25, 0.25, 2.8, MAT["wood_brown"])
    b.gable_x(-4.2, -2.8, 3.0, 4.4, 3.6, 1.0, MAT["wood_brown"], MAT["terracotta"])  # roof
    # Stacked brick pallets
    for i, (px, py) in enumerate([(1.8, -2.6), (3.2, -2.6), (4.6, -2.6), (2.5, -3.8), (3.9, -3.8)]):
        h = 0.9 + (i % 2) * 0.35
        b.box(px, py, 0.2, 1.0, 0.9, h, MAT["terracotta"], top_rect=MAT["brick"])
    # Small kiln annex
    b.box(2.8, 3.2, 0.2, 2.4, 2.2, 2.6, MAT["brick"], top_rect=MAT["dark_roof"])

def build_steel_mill(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 14.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 14.0, 10.0, 0.25, MAT["paving"], top_rect=MAT["concrete_stain"])
    # Main heavy structural bay with sawtooth/monitor roof
    b.box(-1.5, 0.2, 0.25, 9.5, 6.0, 5.0, MAT["dark_metal"], top_rect=MAT["granite_dark"])
    # monitor roof (raised clerestory)
    b.box(-1.5, 0.2, 5.25, 6.0, 2.0, 1.4, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.box(-1.5, -0.55, 5.25, 6.0, 0.1, 1.2, MAT["glass_dark"])  # monitor glazing south
    b.box(-1.5, 0.95, 5.25, 6.0, 0.1, 1.2, MAT["glass_dark"])   # north
    b.box(-1.5, 0.2, 6.65, 6.4, 2.4, 0.25, MAT["dark_roof"])     # monitor cap
    # Blast/EAF furnace stack block
    b.box(4.8, 1.5, 0.25, 2.8, 2.8, 4.5, MAT["granite_dark"], top_rect=MAT["steel"])
    b.cylinder(4.2, 2.0, 4.75, 0.7, 4.5, 10, MAT["tank_steel"], top_rect=MAT["dark_metal"])  # stack 1
    b.cylinder(5.5, 1.0, 4.75, 0.55, 3.8, 10, MAT["galv_rivet"], top_rect=MAT["dark_metal"])  # stack 2
    # Overhead crane frame (gantry)
    for x in (-5.2, 2.2):
        b.box(x, -2.4, 0.25, 0.45, 0.45, 5.8, MAT["steel"])
        b.box(x, 2.8, 0.25, 0.45, 0.45, 5.8, MAT["steel"])
    b.box(-1.5, -2.4, 5.8, 8.2, 0.35, 0.45, MAT["steel"])  # rail beam front
    b.box(-1.5, 2.8, 5.8, 8.2, 0.35, 0.45, MAT["steel"])   # rail beam back
    b.box(-1.5, 0.2, 5.9, 1.2, 5.6, 0.5, MAT["hazard"])    # crane bridge
    b.box(-1.5, 0.2, 4.8, 0.7, 1.2, 1.1, MAT["dark_metal"]) # hoist block
    # Slag/ingot yard pads
    b.box(-4.8, -3.2, 0.25, 2.8, 2.0, 0.45, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
    b.box(-4.0, -3.2, 0.7, 1.2, 0.8, 0.35, MAT["steel"])  # ingot stack
    b.box(-5.5, -3.0, 0.7, 0.9, 0.7, 0.25, MAT["steel"])
    # Side annex
    b.box(5.2, -2.8, 0.25, 2.4, 2.6, 2.8, MAT["concrete_stain"], top_rect=MAT["dark_roof"])


def build_timber_yard(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["sand_plaster"])
    # Sawmill shed (timber frame, open front)
    b.box(-2.0, 0.8, 0.2, 7.0, 5.0, 3.2, MAT["wood_ochre"], top_rect=MAT["wood_brown"])
    b.gable_x(-2.0, 0.8, 3.4, 7.4, 5.4, 1.6, MAT["wood_brown"], MAT["dark_roof"])
    # Timber posts at front
    for x in (-5.2, -2.0, 1.2):
        b.box(x, -1.6, 0.2, 0.35, 0.35, 3.2, MAT["wood_brown"])
    # Log gantry frame
    b.box(4.2, 1.5, 0.2, 0.35, 0.35, 4.2, MAT["wood_brown"])
    b.box(6.0, 1.5, 0.2, 0.35, 0.35, 4.2, MAT["wood_brown"])
    b.box(4.2, -1.2, 0.2, 0.35, 0.35, 4.2, MAT["wood_brown"])
    b.box(6.0, -1.2, 0.2, 0.35, 0.35, 4.2, MAT["wood_brown"])
    b.box(5.1, 1.5, 4.2, 2.4, 0.3, 0.3, MAT["steel"])
    b.box(5.1, -1.2, 4.2, 2.4, 0.3, 0.3, MAT["steel"])
    b.box(5.1, 0.15, 4.2, 0.3, 3.0, 0.3, MAT["steel"])
    # Log pile
    for i in range(3):
        b.cylinder(5.1, 0.2 + i * 0.55 - 0.55, 0.4, 0.28, 2.8, 8, MAT["wood_red"])  # logs (vertical cylinders as stacked log stand-in)
    # Stacked lumber cribs
    for i, (px, py) in enumerate([(-4.0, -3.4), (-2.2, -3.4), (-0.4, -3.4), (-3.1, -4.3), (-1.3, -4.3)]):
        h = 0.7 + (i % 3) * 0.25
        b.box(px, py, 0.2, 1.4, 0.7, h, MAT["wood_ochre"], top_rect=MAT["wood_brown"])
    # Sawdust/woodchip bin
    b.box(3.8, -3.6, 0.2, 2.2, 1.8, 1.2, MAT["dark_metal"], top_rect=MAT["wood_ochre"])

def build_grain_silo(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 11.0, 9.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 11.0, 9.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    # Cluster of 4 cylindrical corrugated silos
    silo_positions = [(-3.2, 1.4), (-0.4, 1.4), (2.4, 1.4), (-1.8, -1.2)]
    for i, (sx, sy) in enumerate(silo_positions):
        h = 7.8 if i < 3 else 6.4
        r = 1.35 if i < 3 else 1.15
        b.cylinder(sx, sy, 0.2, r, h, 12, MAT["galv_rivet"], cap_rect=MAT["granite_dark"], top_rect=MAT["light_metal"])
        b.cone_frustum(sx, sy, 0.2 + h, r, 0.25, 0.9, 12, MAT["light_metal"], top_rect=MAT["dark_metal"])  # roof cone
        b.cone_frustum(sx, sy, 0.2, r, 0.45, -0.2, 12, MAT["steel"])  # hopper skirt (inverted visual via small frustum) - keep simple
    # Grain elevator headhouse
    b.box(4.4, 0.2, 0.2, 2.2, 3.2, 9.2, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(4.4, 0.2, 9.4, 2.5, 3.5, 0.5, MAT["dark_roof"])  # cap
    # Receiving hopper / pit building
    b.box(4.2, -3.0, 0.2, 2.8, 2.0, 2.2, MAT["granite_dark"], top_rect=MAT["steel"])
    b.box(2.8, -3.0, 2.0, 1.0, 0.8, 0.8, MAT["galv_rivet"])  # intake
    # Overhead conveyor gallery between headhouse and silos
    b.box(0.6, 0.6, 6.8, 6.8, 0.9, 0.8, MAT["galv_rivet"], top_rect=MAT["light_metal"])
    b.box(0.6, 0.6, 5.0, 0.35, 0.35, 1.8, MAT["steel"])  # support leg
    # Truck scale / office
    b.box(-4.2, -3.2, 0.2, 2.0, 1.8, 2.0, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    b.box(-4.2, -4.11, 0.7, 0.9, 0.05, 0.8, MAT["glass_dark"])


def build_rail_freight_terminal(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 16.0, 10.0, MAT["asphalt"])
    # rail ballast strip
    b.box(-1.0, -3.8, 0.0, 13.5, 2.0, 0.25, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
    # two rails
    b.box(-1.0, -4.2, 0.25, 13.2, 0.12, 0.12, MAT["steel"])
    b.box(-1.0, -3.4, 0.25, 13.2, 0.12, 0.12, MAT["steel"])
    # platform
    b.box(0.0, 0.0, 0.0, 14.0, 6.0, 0.35, MAT["paving"], top_rect=MAT["concrete_stain"])
    # Long corrugated transfer shed
    b.box(-1.0, 1.2, 0.35, 10.5, 4.2, 4.2, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.0, 1.2, 4.55, 10.8, 4.5, 1.3, MAT["light_metal"], MAT["dark_roof"])
    # Awning canopy on rail side
    b.box(-1.0, -1.5, 3.2, 10.8, 1.6, 0.2, MAT["dark_metal"], top_rect=MAT["dark_roof"])
    for x in (-5.6, -2.2, 1.2, 4.6):
        b.box(x, -2.1, 0.35, 0.2, 0.2, 2.85, MAT["steel"])
    # Loading dock doors (dark recesses)
    for x in (-4.2, -1.4, 1.4, 4.2):
        b.box(x, -0.92, 0.35, 1.8, 0.08, 2.6, MAT["dark_metal"])
    # Stacked intermodal containers on platform
    b.box(5.8, 1.0, 0.35, 2.4, 1.2, 1.3, MAT["cont_red"], top_rect=MAT["cont_red"])
    b.box(5.8, 2.4, 0.35, 2.4, 1.2, 1.3, MAT["cont_blue"], top_rect=MAT["cont_blue"])
    b.box(5.8, 1.7, 1.65, 2.4, 1.2, 1.3, MAT["cont_olive"], top_rect=MAT["cont_olive"])
    # Small gantry crane over rail
    b.box(-5.8, -2.6, 0.25, 0.35, 0.35, 4.8, MAT["steel"])
    b.box(-5.8, -5.0, 0.25, 0.35, 0.35, 4.8, MAT["steel"])
    b.box(-5.8, -3.8, 4.9, 0.5, 2.9, 0.4, MAT["steel"])
    b.box(-5.8, -3.8, 4.2, 0.5, 0.8, 0.7, MAT["hazard"])  # hoist
    # End office
    b.box(-6.5, 1.2, 0.35, 2.2, 3.0, 2.8, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    b.box(-6.5, -0.31, 0.9, 1.0, 0.05, 0.9, MAT["glass_dark"])


def build_district_heating_plant(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    # Boiler hall
    b.box(-1.5, 0.5, 0.2, 7.5, 5.5, 5.0, MAT["brick"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.5, 0.5, 5.2, 7.8, 5.8, 1.4, MAT["brick"], MAT["dark_roof"])
    # Clerestory windows
    b.box(-1.5, -2.26, 2.5, 5.0, 0.06, 1.2, MAT["glass_light"])
    # Twin tall flues/chimneys
    b.cylinder(0.8, 2.2, 0.2, 0.7, 9.5, 10, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
    b.cylinder(0.8, 2.2, 9.7, 0.85, 0.4, 10, MAT["dark_metal"], top_rect=MAT["granite_dark"])
    b.cylinder(-2.2, 2.2, 0.2, 0.55, 8.2, 10, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
    b.cylinder(-2.2, 2.2, 8.4, 0.68, 0.35, 10, MAT["dark_metal"], top_rect=MAT["granite_dark"])
    # Dual insulated hot-water accumulator tanks
    b.cylinder(4.2, -0.8, 0.2, 1.9, 6.2, 12, MAT["white_clad"], cap_rect=MAT["granite_dark"], top_rect=MAT["light_metal"])
    b.cone_frustum(4.2, -0.8, 6.4, 1.9, 0.3, 0.8, 12, MAT["light_metal"], top_rect=MAT["dark_metal"])
    b.cylinder(4.2, 3.0, 0.2, 1.5, 5.2, 12, MAT["white_clad"], cap_rect=MAT["granite_dark"], top_rect=MAT["light_metal"])
    b.cone_frustum(4.2, 3.0, 5.4, 1.5, 0.25, 0.7, 12, MAT["light_metal"], top_rect=MAT["dark_metal"])
    # Pipe bridge manifold between tanks and hall
    b.box(1.8, -0.8, 3.2, 2.8, 0.55, 0.55, MAT["galv_rivet"])
    b.box(1.8, 0.6, 2.8, 2.8, 0.45, 0.45, MAT["galv_rivet"])
    b.box(2.6, 1.1, 2.0, 0.45, 1.8, 0.45, MAT["steel"])  # vertical pipe
    # Pump/valve house
    b.box(-5.0, -2.2, 0.2, 2.6, 2.8, 2.6, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(-5.0, -3.61, 0.8, 1.0, 0.05, 1.0, MAT["glass_dark"])
    # Front pipe stubs / manifold
    b.box(-5.0, -0.6, 0.8, 1.2, 1.2, 0.6, MAT["steel"])
    b.cylinder(-4.6, -0.6, 0.2, 0.2, 0.8, 8, MAT["galv_rivet"])
    b.cylinder(-5.4, -0.6, 0.2, 0.2, 0.8, 8, MAT["galv_rivet"])

# ---------------------------------------------------------------------------
# LOD1 builders (<= 150 triangles each) - massing silhouettes
# ---------------------------------------------------------------------------

def lod_concrete_plant(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 12.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 12.0, 10.0, 0.25, MAT["paving"], top_rect=MAT["asphalt"])
    for x in (-3.0, 0.2):
        b.cylinder(x, 2.4, 0.25, 1.55, 9.1, 6, MAT["white_clad"], top_rect=MAT["light_metal"])
    b.box(3.4, 0.8, 0.25, 3.2, 4.0, 6.2, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(3.2, -3.2, 0.25, 4.0, 2.8, 3.0, MAT["granite_dark"], top_rect=MAT["dark_roof"])
    b.box(-1.2, 1.2, 5.2, 3.8, 0.8, 0.6, MAT["galv_rivet"])


def lod_brickworks(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    b.box(-1.0, 0.6, 0.2, 8.5, 5.5, 4.2, MAT["brick"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.0, 0.6, 4.4, 8.8, 5.8, 1.6, MAT["brick"], MAT["dark_roof"])
    b.cylinder(4.6, 2.8, 0.2, 1.0, 9.5, 6, MAT["brick"], top_rect=MAT["granite_dark"])
    b.box(-4.2, -2.8, 0.2, 4.0, 3.2, 2.8, MAT["wood_brown"], top_rect=MAT["terracotta"])


def lod_steel_mill(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 14.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 14.0, 10.0, 0.25, MAT["paving"], top_rect=MAT["concrete_stain"])
    b.box(-1.5, 0.2, 0.25, 9.5, 6.0, 5.0, MAT["dark_metal"], top_rect=MAT["granite_dark"])
    b.box(-1.5, 0.2, 5.25, 6.0, 2.0, 1.6, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.box(4.8, 1.5, 0.25, 2.8, 2.8, 4.5, MAT["granite_dark"], top_rect=MAT["steel"])
    b.cylinder(4.2, 2.0, 4.75, 0.7, 4.5, 6, MAT["tank_steel"], top_rect=MAT["dark_metal"])
    b.cylinder(5.5, 1.0, 4.75, 0.55, 3.8, 6, MAT["galv_rivet"], top_rect=MAT["dark_metal"])
    b.box(-1.5, 0.2, 5.9, 8.2, 5.8, 0.5, MAT["steel"])


def lod_timber_yard(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["sand_plaster"])
    b.box(-2.0, 0.8, 0.2, 7.0, 5.0, 3.2, MAT["wood_ochre"], top_rect=MAT["wood_brown"])
    b.gable_x(-2.0, 0.8, 3.4, 7.4, 5.4, 1.6, MAT["wood_brown"], MAT["dark_roof"])
    b.box(5.1, 0.15, 0.2, 2.4, 3.2, 4.2, MAT["wood_brown"])  # gantry mass
    b.box(-2.2, -3.8, 0.2, 4.8, 1.8, 1.0, MAT["wood_ochre"], top_rect=MAT["wood_brown"])


def lod_grain_silo(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 11.0, 9.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 11.0, 9.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    silo_positions = [(-3.2, 1.4), (-0.4, 1.4), (2.4, 1.4), (-1.8, -1.2)]
    for i, (sx, sy) in enumerate(silo_positions):
        h = 7.8 if i < 3 else 6.4
        r = 1.35 if i < 3 else 1.15
        b.cylinder(sx, sy, 0.2, r, h + 0.9, 6, MAT["galv_rivet"], top_rect=MAT["light_metal"])
    b.box(4.4, 0.2, 0.2, 2.2, 3.2, 9.7, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(0.6, 0.6, 6.8, 6.8, 0.9, 0.8, MAT["galv_rivet"])


def lod_rail_freight_terminal(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 16.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 14.0, 6.0, 0.35, MAT["paving"], top_rect=MAT["concrete_stain"])
    b.box(-1.0, 1.2, 0.35, 10.5, 4.2, 4.2, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.0, 1.2, 4.55, 10.8, 4.5, 1.3, MAT["light_metal"], MAT["dark_roof"])
    b.box(-1.0, -1.5, 3.2, 10.8, 1.6, 0.2, MAT["dark_metal"])
    b.box(5.8, 1.7, 0.35, 2.4, 2.6, 2.6, MAT["cont_blue"], top_rect=MAT["cont_olive"])
    b.box(-6.5, 1.2, 0.35, 2.2, 3.0, 2.8, MAT["sand_plaster"], top_rect=MAT["dark_roof"])


def lod_district_heating_plant(b: ArchBuilder):
    skirt(b, 0.0, 0.0, 13.0, 10.0, MAT["asphalt"])
    b.box(0.0, 0.0, 0.0, 13.0, 10.0, 0.2, MAT["paving"], top_rect=MAT["concrete_stain"])
    b.box(-1.5, 0.5, 0.2, 7.5, 5.5, 5.0, MAT["brick"], top_rect=MAT["dark_roof"])
    b.gable_x(-1.5, 0.5, 5.2, 7.8, 5.8, 1.4, MAT["brick"], MAT["dark_roof"])
    b.cylinder(0.8, 2.2, 0.2, 0.75, 10.0, 6, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
    b.cylinder(-2.2, 2.2, 0.2, 0.6, 8.6, 6, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
    b.cylinder(4.2, -0.8, 0.2, 1.9, 7.0, 8, MAT["white_clad"], top_rect=MAT["light_metal"])
    b.cylinder(4.2, 3.0, 0.2, 1.5, 6.0, 8, MAT["white_clad"], top_rect=MAT["light_metal"])

# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------

BUILDERS = {
    "concrete_plant": (build_concrete_plant, lod_concrete_plant),
    "brickworks": (build_brickworks, lod_brickworks),
    "steel_mill": (build_steel_mill, lod_steel_mill),
    "timber_yard": (build_timber_yard, lod_timber_yard),
    "grain_silo": (build_grain_silo, lod_grain_silo),
    "rail_freight_terminal": (build_rail_freight_terminal, lod_rail_freight_terminal),
    "district_heating_plant": (build_district_heating_plant, lod_district_heating_plant),
}


def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = []
    out_dir = argv[0] if len(argv) > 0 else os.path.join(os.path.dirname(__file__), "..", "Meshes")
    out_dir = os.path.abspath(out_dir)
    os.makedirs(out_dir, exist_ok=True)

    report = {"pack": "csm.pack.industry", "author": "KooshaPari", "license": "CC0-1.0", "items": []}

    for name, (lod0_fn, lod1_fn) in BUILDERS.items():
        item_report = {"name": name, "lods": {}}
        for suffix, fn in [("", lod0_fn), ("_far", lod1_fn)]:
            clear_scene()
            obj_name = name + suffix
            obj = build_object(obj_name, fn)
            stats = mesh_stats(obj)
            fpath = os.path.join(out_dir, obj_name + ".fbx")
            export_fbx(obj, fpath)
            size = os.path.getsize(fpath)
            item_report["lods"][obj_name] = {
                **stats,
                "file": fpath,
                "bytes": int(size),
            }
            print(f"EXPORTED {obj_name} tris={stats['triangles']} verts={stats['vertices']} bytes={size} uv={stats['uv_bounds']}")
        report["items"].append(item_report)

    report_path = os.path.join(os.path.dirname(out_dir), "mesh_report.json")
    with open(report_path, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(f"REPORT_WRITTEN {report_path}")


if __name__ == "__main__":
    main()
