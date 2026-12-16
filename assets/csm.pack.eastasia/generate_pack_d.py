"""
Blender 5.3 & Python Clean-Room Generator for Mod 7 Pack D
(CSM: World Styles & Civic Variety - Pack D: East Asian & Global High-Density Mixed-Use)

Mod Folder : csm.pack.eastasia
Mod ID     : c5a70004d8e24f71b9a63c50e17a842d
Author     : KooshaPari
License    : CC0-1.0 Universal (100% clean-room original procedural geometry)

Conventions (Citystate Metropolis Docs/Blender.md, Docs/Content.md, Pack A verified):
  - Metric units (1 Blender unit = 1 metre), +Z up, front facing -Y, +X right
  - World origin (0, 0, 0) = center of base at ground level (plinth skirt down to -0.30 m)
  - Single UVMap mapped strictly to verified opaque (minA=255) regions of CSM's Prop_0 8x8 atlas
  - Outward-facing normals, closed manifold primitives, zero loose geometry
  - Binary FBX 7400 exported via default bpy.ops.export_scene.fbx(filepath=...)
  - Each prop has LOD0 (<name>.fbx) + LOD1 (<name>_far.fbx, strictly <= 150 triangles)

Usage:
  1. Generate meshes (inside Blender 5.3.0):
       blender -b --python generate_pack_d.py -- --mode meshes --mod-root <mod_dir> --stage-root <stage_dir>
  2. Render Cycles 1024x1024 studio preview (inside Blender 5.3.0):
       blender -b --python generate_pack_d.py -- --mode preview --mod-root <mod_dir> --raw-png <raw_preview.png>
  3. Generate mod.json, Source/<item>.json, composited preview.png (<1 MB), verify all outputs,
     and write machine-readable LICENSE-EVIDENCE.md (standard Python 3 + Pillow):
       python generate_pack_d.py --mode finalize --mod-root <mod_dir> --stage-root <stage_dir> --raw-png <raw_preview.png>
  4. Verify FBX re-import & UV/manifold invariants (inside Blender 5.3.0):
       blender -b --python generate_pack_d.py -- --mode verify-fbx --mod-root <mod_dir> --stage-root <stage_dir>
"""

import argparse
import hashlib
import json
import math
import os
import sys
from datetime import datetime, timezone
from pathlib import Path

MOD_ID = "c5a70004d8e24f71b9a63c50e17a842d"
MOD_FOLDER = "csm.pack.eastasia"
MOD_TITLE = "CSM: World Styles & Civic Variety - Pack D (East Asian & Global High-Density Mixed-Use)"
MOD_AUTHOR = "KooshaPari"
MOD_VERSION = "1.0"

ITEMS_META = [
    ("ea_pencil_tower", "Pencil Tower"),
    ("ea_shotengai_arcade", "Shotengai Arcade"),
    ("ea_transit_station_plaza", "Transit Station Plaza"),
    ("ea_mansion_midrise", "Mansion Mid-Rise"),
    ("ea_tech_datacenter", "Tech Data Center"),
    ("ea_pocket_shrine_garden", "Pocket Shrine Garden"),
]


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


# Verified opaque (minA=255) Prop_0 atlas sub-regions (identical to verified Pack A palette)
MAT = {
    "limestone": atlas_rect(7, 4),                            # warm neutral concrete/limestone
    "cornice": atlas_rect(2, 5),                              # stone cornice & moulding
    "paving": atlas_rect(3, 5),                               # civic plaza stone paving
    "sand_plaster": atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95), # warm sand plaster / zen gravel
    "granite_dark": atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95), # dark concrete/granite blocks
    "concrete_stain": atlas_rect(5, 4),                       # heavy architectural concrete
    "glass_light": atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),  # blue-grey framed glass
    "glass_dark": atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),   # deep dark framed glass / pond
    "terracotta": atlas_rect(5, 0),                           # terracotta roof tiles
    "dark_roof": atlas_rect(1, 1),                            # dark slate / standing seam roof
    "white_clad": atlas_rect(0, 1),                           # white architectural cladding
    "light_metal": atlas_rect(1, 5),                          # light brushed aluminum trim
    "dark_metal": atlas_rect(0, 5),                           # dark anodized steel trim
    "steel": atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),        # structural steel strip
    "galv_rivet": atlas_rect(4, 3),                           # galvanized louvered steel
    "bronze": atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),       # bronze architectural trim/finials
    "solar": atlas_rect(6, 1, 0.05, 0.95, 0.55, 0.95),        # solar photovoltaic cells
    "tank_steel": atlas_rect(6, 1, 0.05, 0.95, 0.05, 0.45),   # welded rooftop water tank
    "asphalt": atlas_rect(6, 3),                              # dark asphalt tarmac
    "wood_ochre": atlas_rect(1, 0),                           # warm cedar / hinoki timber
    "wood_brown": atlas_rect(2, 0),                           # dark walnut / cypress slats
    "wood_red": atlas_rect(3, 0),                             # lacquered red-brown timber
    "brick": atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),        # dark masonry / tile
    "cont_red": atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),     # vermilion / rust-red accent
    "cont_olive": atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),   # muted olive accent
    "cont_blue": atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),    # deep transit blue
    "red_accent": atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),   # vivid crimson signage / torii
    "bin_green": atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),    # konbini / transit emerald green
    "bin_blue": atlas_rect(1, 2, 0.55, 0.95, 0.05, 0.45),     # vivid cyan-blue signage / tech
    "hazard": atlas_rect(4, 6, 0.05, 0.45, 0.55, 0.95),       # safety hazard strip
    "hedge": atlas_rect(4, 7),                                # sculpted garden greenery
}

# Clean-room procedural swatch colors for in-memory Cycles studio preview ONLY (never exported)
PREVIEW_SWATCH_RGB = {
    "limestone": (0.80, 0.77, 0.71),
    "cornice": (0.86, 0.83, 0.78),
    "paving": (0.64, 0.65, 0.67),
    "sand_plaster": (0.85, 0.81, 0.72),
    "granite_dark": (0.32, 0.34, 0.37),
    "concrete_stain": (0.58, 0.59, 0.60),
    "glass_light": (0.46, 0.68, 0.82),
    "glass_dark": (0.14, 0.24, 0.35),
    "terracotta": (0.72, 0.38, 0.26),
    "dark_roof": (0.20, 0.23, 0.28),
    "white_clad": (0.91, 0.92, 0.93),
    "light_metal": (0.74, 0.77, 0.80),
    "dark_metal": (0.24, 0.27, 0.31),
    "steel": (0.52, 0.56, 0.60),
    "galv_rivet": (0.66, 0.69, 0.71),
    "bronze": (0.68, 0.52, 0.28),
    "solar": (0.12, 0.20, 0.38),
    "tank_steel": (0.72, 0.75, 0.77),
    "asphalt": (0.22, 0.23, 0.25),
    "wood_ochre": (0.74, 0.56, 0.34),
    "wood_brown": (0.42, 0.29, 0.19),
    "wood_red": (0.54, 0.23, 0.18),
    "brick": (0.48, 0.30, 0.26),
    "cont_red": (0.76, 0.22, 0.18),
    "cont_olive": (0.36, 0.44, 0.32),
    "cont_blue": (0.16, 0.36, 0.62),
    "red_accent": (0.84, 0.18, 0.16),
    "bin_green": (0.16, 0.62, 0.38),
    "bin_blue": (0.16, 0.56, 0.86),
    "hazard": (0.88, 0.68, 0.14),
    "hedge": (0.22, 0.46, 0.24),
}


# =============================================================================
# Blender Geometry Builder (only imported in Blender modes)
# =============================================================================
def _get_arch_builder_class():
    import bpy
    import bmesh
    from mathutils import Euler, Vector

    class ArchBuilder:
        """Clean procedural architectural bmesh builder with planar Prop_0 UV mapping."""

        def __init__(self, name: str):
            self.name = name
            self.bm = bmesh.new()
            self.uv = self.bm.loops.layers.uv.verify()

        def _map_face_uv(self, face, rect):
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
            verts = [self.bm.verts.new(Vector(p)) for p in pts]
            created = []
            for idx, fidx in enumerate(face_defs):
                fverts = [verts[i] for i in fidx]
                f = self.bm.faces.new(fverts)
                f.normal_update()
                created.append((f, face_rects[idx] if (face_rects and idx in face_rects) else rect))
            bmesh.ops.recalc_face_normals(self.bm, faces=[f for f, _ in created])
            for f, r in created:
                f.normal_update()
                self._map_face_uv(f, r)
            return created

        def box(self, cx, cy, z0, sx, sy, sz, rect, top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0):
            hx, hy, hz = sx * 0.5, sy * 0.5, sz * 0.5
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
            rot = Euler((rot_x, rot_y, rot_z), 'XYZ').to_matrix()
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

        def hip_frustum(self, cx, cy, z0, w_bot, d_bot, w_top, d_top, h, rect, top_rect=None):
            hwb, hdb = w_bot * 0.5, d_bot * 0.5
            hwt, hdt = w_top * 0.5, d_top * 0.5
            pts = [
                (cx - hwb, cy - hdb, z0),
                (cx + hwb, cy - hdb, z0),
                (cx + hwb, cy + hdb, z0),
                (cx - hwb, cy + hdb, z0),
                (cx - hwt, cy - hdt, z0 + h),
                (cx + hwt, cy - hdt, z0 + h),
                (cx + hwt, cy + hdt, z0 + h),
                (cx - hwt, cy + hdt, z0 + h),
            ]
            faces = [
                (0, 3, 2, 1),
                (4, 5, 6, 7),
                (0, 1, 5, 4),
                (2, 3, 7, 6),
                (1, 2, 6, 5),
                (3, 0, 4, 7),
            ]
            frects = {1: top_rect} if top_rect else None
            return self._add_poly_mesh(pts, faces, rect, frects)

        def gable_y(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
            hx, hy = sx * 0.5, sy * 0.5
            pts = [
                (cx - hx, cy - hy, z0),
                (cx + hx, cy - hy, z0),
                (cx,      cy - hy, z0 + ridge_h),
                (cx - hx, cy + hy, z0),
                (cx + hx, cy + hy, z0),
                (cx,      cy + hy, z0 + ridge_h),
            ]
            faces = [
                (0, 1, 2),
                (4, 3, 5),
                (0, 3, 4, 1),
                (1, 4, 5, 2),
                (3, 0, 2, 5),
            ]
            frects = {3: roof_rect, 4: roof_rect}
            return self._add_poly_mesh(pts, faces, wall_rect, frects)

        def cylinder(self, cx, cy, z0, r_bot, r_top, h, segs, rect, top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0):
            rot = Euler((rot_x, rot_y, rot_z), 'XYZ').to_matrix()
            origin = Vector((cx, cy, z0))
            pts = []
            for i in range(segs):
                a = 2.0 * math.pi * i / segs
                pts.append(origin + rot @ Vector((r_bot * math.cos(a), r_bot * math.sin(a), 0.0)))
            for i in range(segs):
                a = 2.0 * math.pi * i / segs
                pts.append(origin + rot @ Vector((r_top * math.cos(a), r_top * math.sin(a), h)))
            faces = [
                tuple(range(segs - 1, -1, -1)),
                tuple(range(segs, 2 * segs)),
            ]
            for i in range(segs):
                j = (i + 1) % segs
                faces.append((i, j, segs + j, segs + i))
            frects = {1: top_rect} if top_rect else None
            return self._add_poly_mesh(pts, faces, rect, frects)

        def arch_vault_y(self, cx, cy, z0, span_x, depth_y, rise_z, thick, segs, rect):
            """Closed segmented barrel-vault shell running along Y (for shotengai skylight)."""
            hy = depth_y * 0.5
            r_in = span_x * 0.5
            for i in range(segs):
                a0 = math.pi * (i / float(segs))
                a1 = math.pi * ((i + 1) / float(segs))
                # outer and inner chord points (from +X at angle 0 to -X at angle pi)
                x0_in = cx + r_in * math.cos(a0)
                z0_in = z0 + rise_z * math.sin(a0)
                x1_in = cx + r_in * math.cos(a1)
                z1_in = z0 + rise_z * math.sin(a1)

                x0_out = cx + (r_in + thick) * math.cos(a0)
                z0_out = z0 + (rise_z + thick) * math.sin(a0)
                x1_out = cx + (r_in + thick) * math.cos(a1)
                z1_out = z0 + (rise_z + thick) * math.sin(a1)

                pts = [
                    (x0_in,  cy - hy, z0_in),
                    (x1_in,  cy - hy, z1_in),
                    (x1_out, cy - hy, z1_out),
                    (x0_out, cy - hy, z0_out),
                    (x0_in,  cy + hy, z0_in),
                    (x1_in,  cy + hy, z1_in),
                    (x1_out, cy + hy, z1_out),
                    (x0_out, cy + hy, z0_out),
                ]
                faces = [
                    (0, 1, 2, 3),  # front -Y
                    (5, 4, 7, 6),  # back +Y
                    (0, 4, 5, 1),  # inner soffit
                    (3, 2, 6, 7),  # outer roof
                    (0, 3, 7, 4),  # start cap
                    (1, 5, 6, 2),  # end cap
                ]
                self._add_poly_mesh(pts, faces, rect)

        def stairs(self, cx, y_front, z0, width, depth, height, steps, rect):
            step_d = depth / steps
            step_h = height / steps
            for i in range(steps):
                d_rem = depth - i * step_d
                y_c = y_front + i * step_d + d_rem * 0.5
                self.box(cx, y_c, z0 + i * step_h, width, d_rem, step_h, rect)

        def finish_and_export(self, fbx_path: str):
            bpy.ops.wm.read_factory_settings(use_empty=True)
            scene = bpy.context.scene
            scene.unit_settings.system = 'METRIC'
            scene.unit_settings.scale_length = 1.0

            bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=1e-4)
            bmesh.ops.recalc_face_normals(self.bm, faces=self.bm.faces)

            mesh = bpy.data.meshes.new(self.name)
            self.bm.to_mesh(mesh)
            self.bm.free()

            obj = bpy.data.objects.new(self.name, mesh)
            scene.collection.objects.link(obj)

            mesh.calc_loop_triangles()
            tris = len(mesh.loop_triangles)
            verts = len(mesh.vertices)
            xs = [v.co.x for v in mesh.vertices]
            ys = [v.co.y for v in mesh.vertices]
            zs = [v.co.z for v in mesh.vertices]

            assert tris > 0 and verts > 0, f"{self.name}: empty mesh"
            assert len(mesh.uv_layers) == 1, f"{self.name}: expected 1 UV map, got {len(mesh.uv_layers)}"
            for d in mesh.uv_layers[0].data:
                assert 0.0 <= d.uv.x <= 1.0 and 0.0 <= d.uv.y <= 1.0, f"{self.name}: UV out of bounds {d.uv}"

            os.makedirs(os.path.dirname(fbx_path), exist_ok=True)
            bpy.ops.export_scene.fbx(filepath=fbx_path)

            return {
                "name": self.name,
                "file": os.path.basename(fbx_path),
                "vertices": verts,
                "triangles": tris,
                "bounds_m": {
                    "width_x": round(max(xs) - min(xs), 2),
                    "depth_y": round(max(ys) - min(ys), 2),
                    "height_z": round(max(zs) - min(zs), 2),
                    "min_z": round(min(zs), 2),
                    "max_z": round(max(zs), 2),
                },
            }

    return ArchBuilder


# =============================================================================
# 1. ea_pencil_tower: Narrow-lot Tokyo/Seoul 9-story mixed-use pencil building
# =============================================================================
def build_ea_pencil_tower(ArchBuilder, far=False):
    b = ArchBuilder("ea_pencil_tower_far" if far else "ea_pencil_tower")
    if far:
        b.box(0, 0, -0.30, 8.6, 11.4, 0.55, MAT["paving"])
        b.box(0, 0.1, 0.25, 7.6, 10.4, 3.65, MAT["white_clad"], top_rect=MAT["granite_dark"])
        b.box(0, 0.2, 3.90, 7.4, 10.0, 24.0, MAT["limestone"], top_rect=MAT["dark_roof"])
        # Iconic vertical signage fins
        b.box(-4.25, -3.4, 5.2, 0.55, 1.5, 17.0, MAT["red_accent"])
        b.box( 4.25, -2.6, 7.0, 0.55, 1.4, 14.5, MAT["bin_blue"])
        b.box(-4.25,  1.0, 11.0, 0.50, 1.2, 11.0, MAT["bin_green"])
        # Rooftop penthouse + water tank
        b.box(0.0, 1.4, 27.9, 4.2, 4.2, 3.1, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
        b.cylinder(-1.8, -1.6, 27.9, 0.95, 0.95, 2.3, 6, MAT["tank_steel"])
        return b

    # Sidewalk plinth (-0.30 to 0.25 m)
    b.box(0, 0, -0.30, 8.6, 11.4, 0.55, MAT["paving"], top_rect=MAT["paving"])

    # Ground-floor konbini (0.25 to 3.90 m)
    b.box(0, 0.35, 0.25, 7.6, 10.0, 3.65, MAT["white_clad"], top_rect=MAT["concrete_stain"])
    # Corner structural piers & konbini recessed storefront facing -Y
    b.box(-3.45, -4.65, 0.25, 0.70, 0.70, 3.65, MAT["granite_dark"])
    b.box( 3.45, -4.65, 0.25, 0.70, 0.70, 3.65, MAT["granite_dark"])
    b.box(0.0, -4.68, 0.35, 6.1, 0.14, 2.75, MAT["glass_light"])
    # Storefront door mullions
    for mx in (-1.6, -0.6, 0.6, 1.6):
        b.box(mx, -4.74, 0.35, 0.10, 0.14, 2.75, MAT["dark_metal"])
    # Konbini fascia canopy with iconic tri-color stripes (emerald / white / crimson / blue)
    b.box(0.0, -5.05, 3.12, 7.8, 0.95, 0.76, MAT["white_clad"], top_rect=MAT["dark_metal"])
    b.box(0.0, -5.54, 3.62, 7.8, 0.08, 0.16, MAT["bin_green"])
    b.box(0.0, -5.54, 3.42, 7.8, 0.08, 0.16, MAT["red_accent"])
    b.box(0.0, -5.54, 3.22, 7.8, 0.08, 0.14, MAT["bin_blue"])
    # Side konbini vending machines tucked on +X right sidewalk
    b.box(4.02, -3.4, 0.25, 0.52, 1.05, 1.85, MAT["red_accent"], top_rect=MAT["light_metal"])
    b.box(4.02, -2.2, 0.25, 0.52, 1.05, 1.85, MAT["bin_blue"], top_rect=MAT["light_metal"])

    # Floors 2..9 narrow mixed-use shaft (z = 3.90 to 27.90 m, 8 stories @ 3.0 m)
    b.box(0.0, 0.30, 3.90, 7.4, 9.8, 24.0, MAT["limestone"], top_rect=MAT["dark_roof"])
    # Vertical architectural side pilasters
    for px in (-3.55, 3.55):
        b.box(px, -4.62, 3.90, 0.52, 0.32, 24.0, MAT["white_clad"])
        b.box(px,  5.22, 3.90, 0.52, 0.28, 24.0, MAT["concrete_stain"])

    # Floor-by-floor ribbon windows, spandrel ledges, and side balconies
    for fl in range(8):
        fz = 3.90 + fl * 3.0
        # Horizontal floor cornice ledge on front (-Y)
        b.box(0.0, -4.72, fz, 7.55, 0.34, 0.22, MAT["cornice"])
        # Continuous modern ribbon glazing on front (-Y)
        b.box(0.0, -4.64, fz + 0.85, 6.2, 0.14, 1.75, MAT["glass_dark"])
        for mx in (-2.0, 0.0, 2.0):
            b.box(mx, -4.70, fz + 0.85, 0.12, 0.14, 1.75, MAT["dark_metal"])
        # Side narrow utility/office windows (-X and +X)
        for wy in (-2.2, 0.8, 3.4):
            b.box(-3.73, wy, fz + 1.0, 0.10, 1.45, 1.45, MAT["glass_light"])
            b.box( 3.73, wy, fz + 1.0, 0.10, 1.45, 1.45, MAT["glass_light"])
        # Rear (+Y) exterior emergency landing + ladder rail every floor
        b.box(0.0, 5.52, fz, 3.8, 0.75, 0.16, MAT["dark_metal"])
        b.box(0.0, 5.86, fz + 0.16, 3.8, 0.08, 0.92, MAT["steel"])

    # Vertical protruding neon/blade signage fins (signature Tokyo/Seoul zakkyo-biru silhouette)
    fin_specs = [
        (-4.35, -3.9, 5.0,  0.42, 1.35, 16.8, MAT["red_accent"], -1),
        (-4.25, -0.6, 10.5, 0.36, 1.10, 11.2, MAT["bin_green"],  -1),
        ( 4.35, -3.5, 6.5,  0.42, 1.35, 15.2, MAT["bin_blue"],    1),
        ( 4.25,  0.6, 13.0, 0.36, 1.05, 9.4,  MAT["cont_red"],    1),
        ( 0.0,  -5.15, 22.8, 5.6, 0.35, 2.4,  MAT["bin_blue"],    0),  # upper front horizontal sign
    ]
    for fx, fy, fz, sx, sy, sz, rect, side in fin_specs:
        b.box(fx, fy, fz, sx, sy, sz, rect, top_rect=MAT["dark_metal"])
        if side != 0:
            # Steel mounting brackets back to facade
            bx = side * 3.92
            for bh in (fz + 1.2, fz + sz * 0.5, fz + sz - 1.2):
                b.box(bx, fy, bh, 0.55, 0.14, 0.14, MAT["steel"])

    # Rooftop parapet (27.90 to 29.0 m)
    b.box(0.0, -4.45, 27.90, 7.4, 0.32, 1.10, MAT["granite_dark"])
    b.box(0.0,  5.05, 27.90, 7.4, 0.32, 1.10, MAT["granite_dark"])
    b.box(-3.54, 0.30, 27.90, 0.32, 9.2, 1.10, MAT["granite_dark"])
    b.box( 3.54, 0.30, 27.90, 0.32, 9.2, 1.10, MAT["granite_dark"])

    # Rooftop elevator penthouse, water tank, AC condensers, billboard frame & antenna
    b.box(0.4, 2.0, 27.90, 3.8, 3.8, 3.05, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.box(0.4, 0.06, 28.15, 1.0, 0.12, 2.05, MAT["dark_metal"])  # roof access door
    # Elevated rooftop water tank on steel legs
    b.cylinder(-2.0, 2.4, 28.60, 0.92, 0.92, 2.10, 8, MAT["tank_steel"], top_rect=MAT["light_metal"])
    for lx in (-2.5, -1.5):
        for ly in (1.9, 2.9):
            b.box(lx, ly, 27.90, 0.14, 0.14, 0.72, MAT["steel"])
    # 4 rooftop AC chiller/condenser units
    for ax in (-2.1, -0.5, 1.1, 2.4):
        b.box(ax, -1.8, 27.90, 1.05, 1.25, 1.15, MAT["light_metal"], top_rect=MAT["dark_metal"])
    # Rooftop crown sign frame & comms mast
    b.box(0.0, -3.9, 29.00, 6.2, 0.28, 2.15, MAT["white_clad"], top_rect=MAT["dark_metal"])
    b.box(0.0, -4.08, 29.25, 5.5, 0.10, 1.55, MAT["red_accent"])
    b.cylinder(2.2, 3.2, 30.95, 0.09, 0.05, 3.4, 6, MAT["steel"])
    return b


# =============================================================================
# 2. ea_shotengai_arcade: Covered pedestrian shopping arcade bay (Shotengai)
# =============================================================================
def build_ea_shotengai_arcade(ArchBuilder, far=False):
    b = ArchBuilder("ea_shotengai_arcade_far" if far else "ea_shotengai_arcade")
    if far:
        b.box(0, 0, -0.30, 15.6, 16.0, 0.50, MAT["paving"])
        b.box(-5.5, 0, 0.20, 4.4, 15.4, 6.6, MAT["limestone"], top_rect=MAT["dark_roof"])
        b.box( 5.5, 0, 0.20, 4.4, 15.4, 6.6, MAT["limestone"], top_rect=MAT["dark_roof"])
        b.arch_vault_y(0.0, 0.0, 6.80, 7.2, 15.6, 3.5, 0.35, 3, MAT["glass_light"])
        b.box(0.0, -7.85, 6.20, 8.2, 0.45, 1.40, MAT["red_accent"])
        return b

    # Tiled arcade street promenade plinth (-0.30 to 0.20 m)
    b.box(0, 0, -0.30, 15.6, 16.0, 0.50, MAT["paving"], top_rect=MAT["paving"])
    # Subtle raised tactile promenade center band
    b.box(0, 0, 0.20, 1.2, 15.6, 0.04, MAT["cornice"])

    # Dual 2-story flanking shopfront blocks (left -X, right +X)
    awning_colors_l = [MAT["cont_red"], MAT["bin_blue"], MAT["wood_ochre"]]
    awning_colors_r = [MAT["bin_green"], MAT["red_accent"], MAT["cont_blue"]]
    shop_ys = [-4.8, 0.0, 4.8]

    for side_idx, sx in enumerate((-5.5, 5.5)):
        inward = 1.0 if sx < 0 else -1.0  # points toward central arcade
        # Main 2-story building mass
        b.box(sx, 0.0, 0.20, 4.4, 15.4, 6.60, MAT["limestone"], top_rect=MAT["dark_roof"])
        # Upper cornice & inner parapet ledge supporting arcade arch
        b.box(sx + inward * 0.1, 0.0, 6.65, 4.6, 15.6, 0.28, MAT["cornice"])

        # 3 distinct shop bays along Y on each side
        for idx, sy in enumerate(shop_ys):
            # Vertical brick/granite shop divider pilasters
            b.box(sx + inward * 2.22, sy - 2.35, 0.20, 0.34, 0.36, 6.50, MAT["granite_dark"])
            if idx == 2:
                b.box(sx + inward * 2.22, sy + 2.35, 0.20, 0.34, 0.36, 6.50, MAT["granite_dark"])

            # Ground floor glazed storefront window
            b.box(sx + inward * 2.24, sy, 0.45, 0.14, 3.85, 2.45, MAT["glass_light"])
            # Wooden stall counter / noren lintel
            b.box(sx + inward * 2.38, sy, 0.20, 0.38, 3.90, 0.62, MAT["wood_brown"])
            # Sloped colorful shop awning projecting into promenade
            aw_mat = awning_colors_l[idx] if side_idx == 0 else awning_colors_r[idx]
            b.box(
                sx + inward * 2.75, sy, 2.95,
                1.05, 4.05, 0.22,
                aw_mat,
                rot_y=inward * 0.24,
            )

            # Second-floor merchant window with timber lattice screen (koshi)
            b.box(sx + inward * 2.24, sy, 4.15, 0.14, 3.55, 1.75, MAT["glass_dark"])
            for ly in (-1.2, -0.4, 0.4, 1.2):
                b.box(sx + inward * 2.34, sy + ly, 4.15, 0.08, 0.10, 1.75, MAT["wood_ochre"])
            # Projecting illuminated hanging shop blade sign
            b.box(sx + inward * 2.88, sy - 1.55, 4.30, 0.85, 0.16, 1.35, aw_mat, top_rect=MAT["dark_metal"])

            # Exterior street-facing side windows (away from arcade)
            b.box(sx - inward * 2.24, sy, 4.15, 0.12, 2.8, 1.55, MAT["glass_dark"])

        # Front (-Y) and Back (+Y) gable-end shop facades
        for ey in (-7.74, 7.74):
            b.box(sx, ey, 0.55, 3.2, 0.12, 2.35, MAT["glass_light"])
            b.box(sx, ey, 4.15, 3.0, 0.12, 1.65, MAT["glass_dark"])

    # Signature Arched Glazed Barrel-Vault Skylight Roof spanning central street
    # Structural steel arch ribs (5 ribs along Y)
    for ry in (-7.4, -3.7, 0.0, 3.7, 7.4):
        b.arch_vault_y(0.0, ry, 6.72, 6.75, 0.36, 3.45, 0.30, 8, MAT["dark_metal"])
    # Translucent glazed skylight vault shell
    b.arch_vault_y(0.0, 0.0, 6.88, 6.95, 15.2, 3.45, 0.18, 8, MAT["glass_light"])
    # Longitudinal ridge spine & purlins along Y
    b.box(0.0, 0.0, 10.42, 0.45, 15.6, 0.28, MAT["light_metal"])
    for px in (-2.55, 2.55):
        b.box(px, 0.0, 9.25, 0.22, 15.4, 0.22, MAT["steel"])

    # Iconic Front (-Y) and Rear (+Y) Shotengai Entrance Portal Header Arches & Banners
    for py in (-7.75, 7.75):
        b.box(0.0, py, 6.25, 7.8, 0.42, 1.15, MAT["white_clad"], top_rect=MAT["dark_metal"])
        b.box(0.0, py + (-0.24 if py < 0 else 0.24), 6.42, 6.8, 0.08, 0.78, MAT["red_accent"])
        # Central bronze emblem medallion on portal header
        b.box(0.0, py + (-0.30 if py < 0 else 0.30), 6.45, 1.45, 0.12, 0.95, MAT["bronze"])

    # Suspended arcade pendant lanterns & cross-bars along promenade centerline
    for ly in (-4.8, 0.0, 4.8):
        b.box(0.0, ly, 6.85, 6.8, 0.10, 0.10, MAT["steel"])
        b.box(0.0, ly, 5.75, 0.08, 0.08, 1.10, MAT["dark_metal"])
        b.cylinder(0.0, ly, 5.10, 0.32, 0.28, 0.68, 6, MAT["sand_plaster"], top_rect=MAT["red_accent"])
    return b


# =============================================================================
# 3. ea_transit_station_plaza: Modern East Asian transit hub & skybridge portal
# =============================================================================
def build_ea_transit_station_plaza(ArchBuilder, far=False):
    b = ArchBuilder("ea_transit_station_plaza_far" if far else "ea_transit_station_plaza")
    if far:
        b.box(0, 0, -0.30, 22.0, 16.4, 0.65, MAT["paving"])
        b.box(0, 1.2, 0.35, 15.6, 9.6, 5.4, MAT["glass_light"], top_rect=MAT["white_clad"])
        b.box(0, -1.0, 5.75, 17.8, 12.2, 0.85, MAT["white_clad"], top_rect=MAT["dark_roof"])
        # Elevated skybridge spanning full 22 m width
        b.box(0, 3.2, 6.2, 22.0, 4.8, 3.9, MAT["glass_light"], top_rect=MAT["light_metal"])
        # Elevator core tower + plaza transit totem
        b.cylinder(-7.8, -1.8, 0.35, 2.0, 2.0, 11.4, 6, MAT["white_clad"], top_rect=MAT["dark_roof"])
        b.box(8.8, -6.2, 0.35, 1.2, 0.7, 7.6, MAT["white_clad"], top_rect=MAT["red_accent"])
        return b

    # Granite transit forecourt plaza plinth (-0.30 to 0.35 m)
    b.box(0, 0, -0.30, 22.0, 16.4, 0.65, MAT["paving"], top_rect=MAT["paving"])
    # Dark granite pedestrian guiding strips & curb edges
    b.box(0, -7.85, 0.35, 21.8, 0.55, 0.08, MAT["granite_dark"])
    b.box(0, -3.8, 0.35, 7.2, 7.6, 0.04, MAT["cornice"])

    # Landscaped urban plaza planters with benches on left & right forecourt
    for px in (-6.8, 6.8):
        b.box(px, -5.6, 0.35, 4.6, 2.4, 0.58, MAT["granite_dark"], top_rect=MAT["paving"])
        b.box(px, -5.6, 0.93, 3.8, 1.6, 0.78, MAT["hedge"])
        b.box(px, -4.15, 0.35, 3.6, 0.55, 0.45, MAT["wood_ochre"])

    # Lower Metro Concourse Pavilion (z = 0.35 to 5.65 m)
    b.box(0.0, 1.4, 0.35, 14.8, 9.2, 5.20, MAT["limestone"], top_rect=MAT["concrete_stain"])
    # Curtain-wall glazed concourse facade (-Y)
    b.box(0.0, -3.22, 0.45, 13.6, 0.16, 4.85, MAT["glass_light"])
    for mx in (-6.0, -4.0, -2.0, 2.0, 4.0, 6.0):
        b.box(mx, -3.30, 0.45, 0.14, 0.22, 4.85, MAT["dark_metal"])
    # Grand recessed ticket-gate entrance portal & flanked escalator balustrades
    b.box(0.0, -3.32, 0.45, 3.8, 0.35, 3.45, MAT["glass_dark"])
    b.stairs(0.0, -5.0, 0.35, 4.2, 1.6, 0.45, 3, MAT["granite_dark"])
    for ex in (-2.3, 2.3):
        b.box(ex, -4.2, 0.35, 0.42, 2.0, 1.15, MAT["steel"], top_rect=MAT["dark_metal"])

    # Bold East Asian multi-line transit fascia beam above entrance
    b.box(0.0, -3.55, 4.25, 15.2, 0.55, 1.15, MAT["white_clad"], top_rect=MAT["dark_metal"])
    b.box(0.0, -3.86, 4.78, 14.6, 0.08, 0.26, MAT["bin_blue"])
    b.box(0.0, -3.86, 4.46, 14.6, 0.08, 0.24, MAT["bin_green"])
    b.box(0.0, -3.86, 4.28, 3.8,  0.10, 0.16, MAT["red_accent"])

    # Swooping Cantilevered Wing Canopy Roof over forecourt (z = 5.55 to 7.25 m)
    b.box(0.0, -1.6, 5.55, 17.6, 11.4, 0.48, MAT["white_clad"], top_rect=MAT["dark_roof"], rot_x=0.08)
    # Central glazed skylight bay cutting through canopy
    b.box(0.0, -2.4, 6.02, 11.2, 3.4, 0.22, MAT["glass_light"], rot_x=0.08)
    # 4 tapered steel canopy support columns on forecourt
    for cx in (-6.8, -2.8, 2.8, 6.8):
        b.cylinder(cx, -4.6, 0.35, 0.26, 0.20, 5.15, 8, MAT["steel"])
        # Angled Y-strut brace
        b.box(cx, -4.6, 4.55, 0.22, 1.8, 0.22, MAT["dark_metal"], rot_x=0.42)

    # Elevated Pedestrian Skybridge Portal spanning full 22.0 m width at z = 6.10..10.20 m
    # Structural concrete box-girder soffit
    b.box(0.0, 3.4, 5.85, 22.0, 4.4, 0.72, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
    # Skybridge support portal piers at -X and +X ends
    for px in (-9.6, 9.6):
        b.box(px, 3.4, 0.35, 1.65, 3.4, 5.55, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        # Portal entrance frame collar at each bridge end
        b.box(px + (1.1 if px > 0 else -1.1), 3.4, 6.55, 0.55, 4.85, 3.65, MAT["dark_metal"])
    # Full-height skybridge curtain wall glazing + structural mullions
    b.box(0.0, 3.4, 6.57, 21.2, 4.15, 3.25, MAT["glass_light"], top_rect=MAT["light_metal"])
    for mx in (-8.4, -5.6, -2.8, 0.0, 2.8, 5.6, 8.4):
        b.box(mx, 1.28, 6.57, 0.20, 0.22, 3.25, MAT["dark_metal"])
        b.box(mx, 5.52, 6.57, 0.20, 0.22, 3.25, MAT["dark_metal"])
    # Sleek curved-edge aerodynamic metal skybridge roof + rooftop solar strip
    b.hip_frustum(0.0, 3.4, 9.82, 22.2, 4.8, 21.4, 3.6, 0.85, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.box(0.0, 3.4, 10.67, 15.6, 2.4, 0.14, MAT["solar"])

    # Glass-and-white cylindrical vertical elevator core tower linking plaza to skybridge (-X)
    b.cylinder(-7.8, -0.4, 0.35, 2.05, 2.05, 11.4, 8, MAT["white_clad"], top_rect=MAT["dark_roof"])
    b.box(-7.8, -2.38, 1.2, 1.65, 0.22, 9.2, MAT["glass_dark"])
    b.cylinder(-7.8, -0.4, 11.75, 1.45, 1.15, 1.55, 8, MAT["dark_metal"], top_rect=MAT["light_metal"])

    # Tall iconic transit station totem pylon + digital departure board at front-right (+X, -Y)
    b.box(8.8, -6.2, 0.35, 1.15, 0.58, 7.8, MAT["white_clad"], top_rect=MAT["dark_metal"])
    b.box(8.8, -6.52, 6.2, 0.95, 0.10, 1.45, MAT["red_accent"])
    b.box(8.8, -6.52, 4.4, 0.95, 0.10, 1.45, MAT["bin_blue"])
    b.box(8.8, -6.52, 2.2, 0.95, 0.10, 1.85, MAT["glass_dark"])
    return b


# =============================================================================
# 4. ea_mansion_midrise: Japanese/Korean 7-story concrete residential "mansion"
# =============================================================================
def build_ea_mansion_midrise(ArchBuilder, far=False):
    b = ArchBuilder("ea_mansion_midrise_far" if far else "ea_mansion_midrise")
    if far:
        b.box(0, 0, -0.30, 21.6, 13.2, 0.55, MAT["paving"])
        b.box(-0.8, 0.0, 0.25, 18.8, 10.6, 3.15, MAT["granite_dark"])
        b.box(-0.8, 0.0, 3.40, 18.8, 10.8, 18.0, MAT["limestone"], top_rect=MAT["dark_roof"])
        # Front balcony mass + rear corridor slab + end stair core
        b.box(-0.8, -5.6, 3.40, 18.4, 1.1, 18.0, MAT["white_clad"])
        b.box( 9.5,  0.2, 0.25, 2.6, 7.2, 22.8, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
        b.cylinder(-4.2, 1.8, 21.4, 1.1, 1.1, 2.1, 6, MAT["tank_steel"])
        return b

    # Base residential site plinth (-0.30 to 0.25 m)
    b.box(0, 0, -0.30, 21.6, 13.2, 0.55, MAT["paving"], top_rect=MAT["paving"])
    # Front landscaped hedge strip flanking lobby approach
    b.box(-6.6, -5.9, 0.25, 6.2, 1.0, 0.85, MAT["hedge"])
    b.box( 5.8, -5.9, 0.25, 5.4, 1.0, 0.85, MAT["hedge"])

    # Ground-floor tiled lobby podium & covered bicycle parking bay (0.25 to 3.40 m)
    b.box(-0.8, 0.2, 0.25, 18.8, 10.2, 3.15, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
    # Warm timber-soffit residential entrance canopy & glazed automatic doors
    b.box(-0.8, -5.35, 2.75, 5.2, 1.75, 0.42, MAT["dark_metal"], top_rect=MAT["light_metal"])
    b.box(-0.8, -5.35, 2.68, 4.8, 1.55, 0.08, MAT["wood_ochre"])
    b.box(-0.8, -4.92, 0.30, 3.8, 0.14, 2.38, MAT["glass_light"])
    # Ground-floor flanking pilotis / bike shelter openings
    for bx in (-6.8, 5.2):
        b.box(bx, -4.92, 0.30, 4.4, 0.14, 2.30, MAT["glass_dark"])

    # Main 6 upper residential floors (floors 2..7, z = 3.40 to 21.40 m @ 3.0 m/floor)
    b.box(-0.8, 0.2, 3.40, 18.8, 9.6, 18.0, MAT["limestone"], top_rect=MAT["dark_roof"])

    bay_xs = [-7.8, -4.3, -0.8, 2.7, 6.2]  # 5 apartment bays across width
    for fl in range(6):
        fz = 3.40 + fl * 3.0

        # Front (-Y) continuous deep balcony floor slab & frosted glass/concrete balustrade
        b.box(-0.8, -5.25, fz, 19.0, 1.45, 0.22, MAT["white_clad"])
        b.box(-0.8, -5.90, fz + 0.22, 19.0, 0.16, 1.05, MAT["glass_light"], top_rect=MAT["light_metal"])

        # Rear (+Y) signature exterior open-air access walkway corridor + steel railing
        b.box(-0.8, 5.65, fz, 19.0, 1.35, 0.22, MAT["concrete_stain"])
        b.box(-0.8, 6.26, fz + 0.22, 19.0, 0.12, 1.02, MAT["dark_metal"])

        # Per-unit front balcony doors, privacy divider fins, and AC boxes; rear doors
        for idx, bx in enumerate(bay_xs):
            # Front recessed sliding balcony door
            b.box(bx, -4.62, fz + 0.22, 2.55, 0.12, 2.15, MAT["glass_dark"])
            # Compact outdoor AC compressor unit on balcony edge
            b.box(bx + 1.25, -5.15, fz + 0.22, 0.58, 0.36, 0.68, MAT["light_metal"])
            # Rear apartment entry door + small corridor window
            b.box(bx - 0.55, 5.02, fz + 0.22, 0.92, 0.12, 2.05, MAT["wood_brown"])
            b.box(bx + 0.65, 5.02, fz + 1.15, 0.95, 0.12, 1.05, MAT["glass_dark"])
            # Inter-unit balcony privacy partition fin
            if idx < len(bay_xs) - 1:
                px = bx + 1.75
                b.box(px, -5.25, fz + 0.22, 0.16, 1.25, 2.75, MAT["concrete_stain"])

    # Side facade (-X) clean vertical architectural tile pilasters & ventilation vents
    b.box(-10.22, -2.4, 3.40, 0.24, 1.6, 18.0, MAT["white_clad"])
    b.box(-10.22,  2.8, 3.40, 0.24, 1.6, 18.0, MAT["white_clad"])

    # Exterior Semi-Open Stairwell & Elevator Core Tower on +X end (z = 0.25 to 23.2 m)
    b.box(9.45, 0.4, 0.25, 2.55, 6.8, 22.8, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    # Vertical continuous stair glazing slit on front (-Y) and side (+X)
    b.box(9.45, -3.02, 2.2, 1.15, 0.14, 18.6, MAT["glass_light"])
    b.box(10.74, 0.4, 2.2, 0.14, 2.2, 18.6, MAT["glass_light"])

    # Rooftop parapet walls (21.40 to 22.45 m)
    b.box(-0.8, -4.45, 21.40, 18.8, 0.32, 1.05, MAT["limestone"])
    b.box(-0.8,  4.85, 21.40, 18.8, 0.32, 1.05, MAT["limestone"])
    b.box(-10.04, 0.20, 21.40, 0.32, 9.0, 1.05, MAT["limestone"])

    # Rooftop mechanical penthouse, water tank, & twin solar arrays
    b.box(5.6, 1.6, 21.40, 3.6, 3.8, 2.05, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    b.cylinder(-6.2, 1.8, 21.85, 1.15, 1.15, 2.15, 8, MAT["tank_steel"], top_rect=MAT["light_metal"])
    b.box(-6.2, 1.8, 21.40, 1.9, 1.9, 0.48, MAT["dark_metal"])
    for sx in (-2.2, 1.8):
        b.box(sx, -1.2, 21.55, 3.2, 2.8, 0.22, MAT["solar"], rot_x=0.22)
    return b


# =============================================================================
# 5. ea_tech_datacenter: Sleek modern sovereign data center & server campus
# =============================================================================
def build_ea_tech_datacenter(ArchBuilder, far=False):
    b = ArchBuilder("ea_tech_datacenter_far" if far else "ea_tech_datacenter")
    if far:
        b.box(0, 0, -0.30, 22.4, 15.6, 0.70, MAT["asphalt"])
        b.box(0.8, 0.8, 0.40, 16.8, 11.4, 10.6, MAT["dark_metal"], top_rect=MAT["dark_roof"])
        b.box(5.6, -5.2, 0.40, 6.8, 3.2, 6.8, MAT["glass_dark"], top_rect=MAT["light_metal"])
        b.box(-8.6, 1.2, 0.40, 3.2, 9.8, 3.4, MAT["white_clad"])
        b.box(0.8, 0.8, 11.0, 15.6, 9.8, 2.1, MAT["light_metal"], top_rect=MAT["dark_roof"])
        b.cylinder(6.8, 4.2, 11.0, 0.14, 0.08, 4.5, 6, MAT["steel"])
        return b

    # Hardened concrete & asphalt security campus pad (-0.30 to 0.40 m)
    b.box(0, 0, -0.30, 22.4, 15.6, 0.70, MAT["asphalt"], top_rect=MAT["asphalt"])
    b.box(4.8, -5.8, 0.40, 10.2, 3.8, 0.05, MAT["paving"])

    # Perimeter security wall + anti-ram bollard line + checkpoint kiosk
    b.box(0.0, 7.55, 0.40, 22.0, 0.42, 2.25, MAT["granite_dark"])
    b.box(10.98, 0.0, 0.40, 0.42, 15.2, 2.25, MAT["granite_dark"])
    b.box(-10.98, 0.0, 0.40, 0.42, 15.2, 2.25, MAT["granite_dark"])
    # Front security checkpoint booth (-X, -Y) & hazard barrier strip
    b.box(-8.2, -5.8, 0.40, 3.2, 2.4, 2.85, MAT["granite_dark"], top_rect=MAT["dark_metal"])
    b.box(-8.2, -7.02, 1.35, 2.2, 0.12, 1.15, MAT["glass_light"])
    b.box(-4.2, -6.9, 0.40, 4.2, 0.25, 0.18, MAT["hazard"])
    # Anti-ram steel security bollards along front (-Y)
    for bx in (-1.2, 0.2, 1.6, 3.0, 4.4, 5.8, 7.2, 8.6, 10.0):
        b.cylinder(bx, -7.35, 0.40, 0.14, 0.14, 0.92, 6, MAT["steel"], top_rect=MAT["hazard"])

    # Monolithic Armored Server Hall Fortress (z = 0.40 to 11.0 m)
    b.box(1.0, 0.8, 0.40, 16.4, 11.2, 10.6, MAT["dark_metal"], top_rect=MAT["dark_roof"])
    # Heavy reinforced concrete lower base armor skirt
    b.box(1.0, 0.8, 0.40, 16.7, 11.5, 2.6, MAT["granite_dark"])

    # Signature vertical aluminum cooling louver fins wrapping front, rear, and +X facades
    for lx in range(-6, 9, 2):
        # Front louvers (stopping before NOC wing on right)
        if lx <= 1:
            b.box(lx, -4.92, 3.4, 0.34, 0.48, 7.2, MAT["light_metal"])
        # Rear louvers across full width
        b.box(lx, 6.52, 3.4, 0.34, 0.48, 7.2, MAT["light_metal"])
    for ly in (-3.2, -1.2, 0.8, 2.8, 4.8):
        b.box(9.32, ly, 3.4, 0.48, 0.34, 7.2, MAT["light_metal"])
        b.box(-7.32, ly, 3.4, 0.48, 0.34, 7.2, MAT["galv_rivet"])

    # Crisp sovereign-tech cyan/blue architectural LED accent bands
    b.box(-2.4, -4.98, 10.35, 9.2, 0.16, 0.28, MAT["bin_blue"])
    b.box( 9.38, 0.8, 10.35, 0.16, 10.8, 0.28, MAT["bin_blue"])
    b.box( 1.0,  6.58, 10.35, 16.0, 0.16, 0.28, MAT["bin_blue"])

    # Cantilevered 2-Story Glass Network Operations Center (NOC) Lobby Wing (front-right)
    b.box(5.6, -5.2, 0.40, 6.8, 3.0, 6.8, MAT["glass_dark"], top_rect=MAT["light_metal"])
    b.box(5.6, -5.2, 7.20, 7.2, 3.4, 0.42, MAT["light_metal"], top_rect=MAT["dark_roof"])
    # Vertical structural mullions on NOC curtain wall
    for mx in (2.8, 4.2, 5.6, 7.0, 8.4):
        b.box(mx, -6.72, 0.40, 0.16, 0.18, 6.8, MAT["dark_metal"])
    b.box(5.6, -6.74, 3.65, 6.8, 0.20, 0.22, MAT["light_metal"])
    # Sleek NOC entrance canopy
    b.box(5.6, -7.15, 2.85, 3.2, 0.95, 0.18, MAT["white_clad"])

    # Side Backup Power & Generator Yard (-X flank): 3 containerized generators + exhaust stacks
    for gy in (-2.6, 1.0, 4.6):
        b.box(-8.9, gy, 0.40, 2.8, 2.7, 2.95, MAT["white_clad"], top_rect=MAT["galv_rivet"])
        b.cylinder(-9.7, gy + 0.6, 3.35, 0.18, 0.16, 2.45, 6, MAT["steel"])

    # Rooftop Acoustic Louvered Mechanical Screen Wall (11.0 to 13.0 m)
    b.box(1.0, -4.1, 11.0, 15.2, 0.30, 2.0, MAT["light_metal"])
    b.box(1.0,  5.7, 11.0, 15.2, 0.30, 2.0, MAT["light_metal"])
    b.box(-6.45, 0.8, 11.0, 0.30, 9.6, 2.0, MAT["light_metal"])
    b.box( 8.45, 0.8, 11.0, 0.30, 9.6, 2.0, MAT["light_metal"])

    # 8 Modular Adiabatic Rooftop Chiller / Cooling Tower Units (2x4 array)
    for cx in (-4.0, -1.0, 2.0, 5.0):
        for cy in (-1.2, 2.8):
            b.box(cx, cy, 11.0, 2.2, 2.6, 1.85, MAT["white_clad"], top_rect=MAT["dark_metal"])
            b.cylinder(cx, cy, 12.85, 0.72, 0.65, 0.42, 8, MAT["dark_metal"])

    # Sovereign uplink microwave comms mast & twin satellite dishes on rear-right corner
    b.cylinder(7.4, 4.6, 11.0, 0.16, 0.09, 4.6, 6, MAT["steel"])
    b.cylinder(7.4, 4.2, 14.3, 0.55, 0.12, 0.35, 8, MAT["white_clad"], rot_x=1.15)
    b.cylinder(7.0, 4.6, 13.4, 0.42, 0.10, 0.30, 8, MAT["light_metal"], rot_y=-1.05)
    return b


# =============================================================================
# 6. ea_pocket_shrine_garden: Urban pocket garden pavilion & stone lantern plaza
# =============================================================================
def build_ea_pocket_shrine_garden(ArchBuilder, far=False):
    b = ArchBuilder("ea_pocket_shrine_garden_far" if far else "ea_pocket_shrine_garden")
    if far:
        b.box(0, 0, -0.30, 14.4, 14.4, 0.75, MAT["paving"])
        # Entrance vermilion torii gate
        b.box(-1.6, -5.2, 0.45, 0.42, 0.42, 4.4, MAT["red_accent"])
        b.box( 1.6, -5.2, 0.45, 0.42, 0.42, 4.4, MAT["red_accent"])
        b.box( 0.0, -5.2, 4.75, 4.9,  0.65, 0.48, MAT["red_accent"], top_rect=MAT["dark_roof"])
        # Rear garden pavilion + tiered roof
        b.box(0.0, 2.6, 0.45, 6.2, 5.2, 0.65, MAT["granite_dark"])
        b.box(0.0, 2.6, 1.10, 4.8, 4.0, 2.95, MAT["white_clad"])
        b.hip_frustum(0.0, 2.6, 4.05, 7.6, 6.6, 4.4, 3.6, 1.45, MAT["dark_roof"])
        b.hip_frustum(0.0, 2.6, 5.50, 5.0, 4.2, 1.6, 0.6, 1.55, MAT["dark_roof"], top_rect=MAT["bronze"])
        # Flanking sculpted hedges
        b.box(-4.8, -1.2, 0.45, 2.8, 4.8, 1.45, MAT["hedge"])
        b.box( 4.8, -1.2, 0.45, 2.8, 4.8, 1.45, MAT["hedge"])
        return b

    # Stepped granite & stone-paved pocket plaza plinth (-0.30 to 0.45 m)
    b.box(0, 0, -0.30, 14.4, 14.4, 0.75, MAT["paving"], top_rect=MAT["paving"])
    # Low traditional stone & tile-capped perimeter sanctuary walls (left, right, back)
    b.box(-6.95, 0.6, 0.45, 0.42, 12.6, 1.35, MAT["limestone"])
    b.box(-6.95, 0.6, 1.80, 0.66, 12.8, 0.24, MAT["dark_roof"])
    b.box( 6.95, 0.6, 0.45, 0.42, 12.6, 1.35, MAT["limestone"])
    b.box( 6.95, 0.6, 1.80, 0.66, 12.8, 0.24, MAT["dark_roof"])
    b.box( 0.0,  6.95, 0.45, 14.2, 0.42, 1.45, MAT["limestone"])
    b.box( 0.0,  6.95, 1.90, 14.4, 0.66, 0.24, MAT["dark_roof"])

    # Reflecting koi pond (-X side) & raked zen gravel garden (+X side)
    b.box(-3.8, -1.8, 0.42, 4.4, 4.2, 0.08, MAT["glass_dark"])
    b.box(-3.8, -1.8, 0.45, 4.7, 0.25, 0.22, MAT["granite_dark"])  # pond stone rim
    b.box( 3.8, -1.8, 0.42, 4.4, 4.2, 0.08, MAT["sand_plaster"])
    # Sculpted zen garden feature stones
    b.hip_frustum(3.6, -1.6, 0.48, 1.15, 0.95, 0.55, 0.45, 0.85, MAT["granite_dark"])
    b.hip_frustum(4.6, -2.5, 0.48, 0.75, 0.70, 0.40, 0.35, 0.55, MAT["concrete_stain"])

    # Central stone approach walkway + arched lacquered timber footbridge
    b.box(0.0, -4.6, 0.45, 2.6, 4.6, 0.08, MAT["cornice"])
    # Arched footbridge crossing mid-plaza
    b.box(0.0, -1.8, 0.58, 2.35, 2.6, 0.22, MAT["wood_ochre"])
    b.box(0.0, -3.25, 0.48, 2.35, 0.85, 0.16, MAT["wood_ochre"], rot_x=0.18)
    b.box(0.0, -0.35, 0.48, 2.35, 0.85, 0.16, MAT["wood_ochre"], rot_x=-0.18)
    for rx in (-1.12, 1.12):
        b.box(rx, -1.8, 0.80, 0.12, 3.6, 0.68, MAT["wood_red"], top_rect=MAT["bronze"])

    # Ceremonial Vermilion Torii Gate at -Y plaza entrance (z = 0.45 to 5.45 m)
    for gx in (-1.65, 1.65):
        b.cylinder(gx, -5.5, 0.45, 0.36, 0.32, 0.52, 8, MAT["granite_dark"])
        b.cylinder(gx, -5.5, 0.97, 0.22, 0.19, 3.95, 8, MAT["red_accent"])
    # Lower horizontal tie beam (nuki)
    b.box(0.0, -5.5, 3.85, 4.5, 0.26, 0.28, MAT["red_accent"])
    # Central plaque tablet (gakuzuka)
    b.box(0.0, -5.5, 4.13, 0.52, 0.28, 0.78, MAT["bronze"])
    # Upper double lintel (shimaki + kasagi) with upturned wing tips
    b.box(0.0, -5.5, 4.82, 5.1, 0.48, 0.28, MAT["red_accent"])
    b.box(0.0, -5.5, 5.10, 5.4, 0.64, 0.24, MAT["dark_roof"])
    b.box(-2.82, -5.5, 5.20, 0.55, 0.62, 0.22, MAT["dark_roof"], rot_y=-0.26)
    b.box( 2.82, -5.5, 5.20, 0.55, 0.62, 0.22, MAT["dark_roof"], rot_y= 0.26)

    # Rear Garden Pavilion / Urban Shrine Hall (z = 0.45 to 7.55 m)
    b.box(0.0, 2.8, 0.45, 6.4, 5.2, 0.72, MAT["granite_dark"], top_rect=MAT["paving"])
    b.stairs(0.0, -0.6, 0.45, 2.6, 0.8, 0.72, 3, MAT["cornice"])
    # Inner white-plaster sanctuary core + timber lattice entrance doors
    b.box(0.0, 2.95, 1.17, 4.5, 3.6, 2.90, MAT["white_clad"])
    b.box(0.0, 1.12, 1.22, 1.85, 0.14, 2.25, MAT["wood_ochre"])
    b.box(0.0, 1.06, 2.55, 2.25, 0.18, 0.24, MAT["wood_red"])
    # Perimeter timber veranda columns (8 posts around veranda)
    for px in (-2.75, -1.0, 1.0, 2.75):
        b.cylinder(px, 0.55, 1.17, 0.14, 0.13, 2.85, 6, MAT["wood_red"])
        b.cylinder(px, 5.05, 1.17, 0.14, 0.13, 2.85, 6, MAT["wood_red"])
    # Wooden veranda perimeter railing
    b.box(-2.85, 2.8, 1.17, 0.12, 4.5, 0.75, MAT["wood_brown"])
    b.box( 2.85, 2.8, 1.17, 0.12, 4.5, 0.75, MAT["wood_brown"])
    # Double-tiered hipped-gable East Asian roof (irimoya-inspired silhouette)
    b.hip_frustum(0.0, 2.8, 3.95, 7.8, 6.6, 5.0, 4.0, 1.35, MAT["dark_roof"], top_rect=MAT["dark_roof"])
    b.box(0.0, 2.8, 5.25, 4.4, 3.4, 0.42, MAT["wood_brown"])  # upper bracket frieze
    b.hip_frustum(0.0, 2.8, 5.65, 5.6, 4.6, 2.8, 0.45, 1.55, MAT["dark_roof"], top_rect=MAT["bronze"])
    # Ridge beam & bronze finials (shibi / chigi accents)
    b.box(0.0, 2.8, 7.20, 3.2, 0.36, 0.34, MAT["bronze"])
    for rx in (-1.55, 1.55):
        b.box(rx, 2.8, 7.50, 0.28, 0.30, 0.42, MAT["bronze"])

    # 4 Traditional Carved Stone Lanterns (Toro) flanking approach & pavilion steps
    for lx, ly in ((-2.4, -4.2), (2.4, -4.2), (-2.6, 0.1), (2.6, 0.1)):
        b.cylinder(lx, ly, 0.45, 0.34, 0.26, 0.30, 6, MAT["granite_dark"])
        b.cylinder(lx, ly, 0.75, 0.14, 0.13, 0.85, 6, MAT["limestone"])
        b.box(lx, ly, 1.60, 0.42, 0.42, 0.38, MAT["cornice"])
        b.box(lx, ly, 1.66, 0.45, 0.22, 0.24, MAT["bronze"])  # glowing firebox core
        b.hip_frustum(lx, ly, 1.98, 0.72, 0.72, 0.14, 0.14, 0.38, MAT["limestone"], top_rect=MAT["bronze"])

    # Sculpted urban garden foliage mounds & dwarf pine trees in corners
    for gx, gy, sx, sy, sz in [
        (-5.4, -5.2, 2.2, 2.0, 1.35),
        ( 5.4, -5.2, 2.2, 2.0, 1.35),
        (-5.2,  4.8, 2.4, 2.6, 1.85),
        ( 5.2,  4.8, 2.4, 2.6, 1.85),
    ]:
        b.cylinder(gx, gy, 0.45, 0.22, 0.16, sz * 0.65, 6, MAT["wood_brown"])
        b.hip_frustum(gx, gy, 0.45 + sz * 0.45, sx, sy, sx * 0.55, sy * 0.55, sz * 0.85, MAT["hedge"])
    return b


BUILDERS = [
    ("ea_pencil_tower", build_ea_pencil_tower),
    ("ea_shotengai_arcade", build_ea_shotengai_arcade),
    ("ea_transit_station_plaza", build_ea_transit_station_plaza),
    ("ea_mansion_midrise", build_ea_mansion_midrise),
    ("ea_tech_datacenter", build_ea_tech_datacenter),
    ("ea_pocket_shrine_garden", build_ea_pocket_shrine_garden),
]


# =============================================================================
# Mode 1: Generate LOD0 + LOD1 Binary FBX Meshes (Blender 5.3.0)
# =============================================================================
def run_meshes(mod_root: Path, stage_root: Path):
    ArchBuilder = _get_arch_builder_class()
    mesh_dir = mod_root / "Source" / "Meshes"
    mesh_dir.mkdir(parents=True, exist_ok=True)
    stage_root.mkdir(parents=True, exist_ok=True)

    report = []
    for name, fn in BUILDERS:
        lod0_path = str(mesh_dir / f"{name}.fbx")
        lod1_path = str(mesh_dir / f"{name}_far.fbx")

        s0 = fn(ArchBuilder, far=False).finish_and_export(lod0_path)
        s1 = fn(ArchBuilder, far=True).finish_and_export(lod1_path)
        assert s1["triangles"] <= 150, f"{name}_far exceeds 150 tris: {s1['triangles']}"

        report.append({"item": name, "lod0": s0, "lod1": s1})
        print(
            f"[OK] {name}: LOD0={s0['triangles']} tris ({s0['bounds_m']['width_x']}x"
            f"{s0['bounds_m']['depth_y']}x{s0['bounds_m']['height_z']}m), "
            f"LOD1={s1['triangles']} tris"
        )

    stats_path = stage_root / "mesh_stats.json"
    stats_path.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"ALL_6_PROPS_EXPORTED -> {stats_path}")


# =============================================================================
# Mode 2: Render 1024x1024 Cycles Studio Preview (Blender 5.3.0)
# =============================================================================
def run_preview(mod_root: Path, raw_png: Path):
    import bpy
    from mathutils import Vector

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 28
    scene.cycles.use_denoising = False
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 1024
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGB'
    scene.render.image_settings.compression = 90

    # Create pure-math in-memory procedural swatch texture matching our UV rects
    # (verifies UV placement visually without touching or shipping any game textures)
    tex_size = 512
    swatch_img = bpy.data.images.new("CleanRoomSwatch", width=tex_size, height=tex_size, alpha=False)
    pixels = [0.65, 0.65, 0.65, 1.0] * (tex_size * tex_size)
    for key, rect in MAT.items():
        r, g, b_col = PREVIEW_SWATCH_RGB[key]
        u0, v0, u1, v1 = rect
        x0 = max(0, int(math.floor(u0 * tex_size)) - 2)
        x1 = min(tex_size, int(math.ceil(u1 * tex_size)) + 2)
        y0 = max(0, int(math.floor(v0 * tex_size)) - 2)
        y1 = min(tex_size, int(math.ceil(v1 * tex_size)) + 2)
        for py in range(y0, y1):
            row_off = py * tex_size
            for px in range(x0, x1):
                idx = (row_off + px) * 4
                pixels[idx] = r
                pixels[idx + 1] = g
                pixels[idx + 2] = b_col
                pixels[idx + 3] = 1.0
    swatch_img.pixels.foreach_set(pixels)
    swatch_img.pack()

    # Shared studio architectural shader using the in-memory UV swatch
    studio_mat = bpy.data.materials.new("CleanRoomPreviewMat")
    studio_mat.use_nodes = True
    nt = studio_mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    tex_node = nt.nodes.new("ShaderNodeTexImage")
    tex_node.image = swatch_img
    tex_node.interpolation = 'Closest'
    nt.links.new(tex_node.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.58

    # World sky lighting (crisp urban twilight-slate studio)
    world = bpy.data.worlds.new("StudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.11, 0.16, 0.24, 1.0)
        bg.inputs[1].default_value = 0.95

    # Ground studio plane
    bpy.ops.mesh.primitive_plane_add(size=260.0, location=(0, 0, -0.32))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("GroundMat")
    gmat.use_nodes = True
    gbsdf = gmat.node_tree.nodes.get("Principled BSDF")
    if gbsdf:
        gbsdf.inputs["Base Color"].default_value = (0.14, 0.18, 0.23, 1.0)
        gbsdf.inputs["Roughness"].default_value = 0.82
    ground.data.materials.append(gmat)

    # Arrange all 6 original Pack D .fbx models in a balanced 3x2 architectural showcase grid
    # Back row (+Y): tallest buildings (Pencil Tower, Mansion Midrise, Tech Data Center)
    # Front row (-Y): mid/low architectural showcase (Shotengai Arcade, Transit Station Plaza, Pocket Shrine Garden)
    placements = [
        ("ea_pencil_tower",          (-25.0,  14.5, 0.0)),
        ("ea_mansion_midrise",       (  0.0,  14.5, 0.0)),
        ("ea_tech_datacenter",       ( 26.5,  14.5, 0.0)),
        ("ea_shotengai_arcade",      (-25.0, -11.5, 0.0)),
        ("ea_transit_station_plaza", (  1.0, -11.5, 0.0)),
        ("ea_pocket_shrine_garden",  ( 25.5, -11.5, 0.0)),
    ]

    mesh_dir = mod_root / "Source" / "Meshes"
    for name, loc in placements:
        fbx_path = str(mesh_dir / f"{name}.fbx")
        before = set(bpy.data.objects)
        bpy.ops.import_scene.fbx(filepath=fbx_path)
        imported = [o for o in bpy.data.objects if o not in before]
        for obj in imported:
            obj.location = Vector(loc)
            if obj.type == 'MESH':
                obj.data.materials.clear()
                obj.data.materials.append(studio_mat)

    # Key sun + cool sky fill + subtle rim
    sun_data = bpy.data.lights.new("KeySun", type='SUN')
    sun_data.energy = 3.9
    sun_data.color = (1.0, 0.95, 0.88)
    sun_obj = bpy.data.objects.new("KeySun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(46), math.radians(14), math.radians(-35))

    fill_data = bpy.data.lights.new("FillSun", type='SUN')
    fill_data.energy = 1.35
    fill_data.color = (0.72, 0.85, 1.0)
    fill_obj = bpy.data.objects.new("FillSun", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(60), math.radians(-12), math.radians(138))

    # Isometric orthographic camera framing all 6 buildings cleanly
    cam_data = bpy.data.cameras.new("IsoCam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 102.0
    cam_obj = bpy.data.objects.new("IsoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_pos = Vector((54.0, -74.0, 58.0))
    target = Vector((1.5, 2.5, 8.8))
    direction = target - cam_pos
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    raw_png.parent.mkdir(parents=True, exist_ok=True)
    scene.render.filepath = str(raw_png)
    bpy.ops.render.render(write_still=True)
    print("PREVIEW_RENDERED_OK", str(raw_png))


# =============================================================================
# Mode 3: Standalone Blender FBX Re-Import & Geometry/UV Verification
# =============================================================================
def run_verify_fbx(mod_root: Path, stage_root: Path):
    import bpy

    mesh_dir = mod_root / "Source" / "Meshes"
    valid_rects = list(MAT.values())

    def in_any_opaque_rect(u, v, eps=1e-4):
        for u0, v0, u1, v1 in valid_rects:
            if (u0 - eps) <= u <= (u1 + eps) and (v0 - eps) <= v <= (v1 + eps):
                return True
        return False

    results = []
    for name, _ in ITEMS_META:
        for suffix, max_tris in [("", 15000), ("_far", 150)]:
            fname = f"{name}{suffix}.fbx"
            fpath = mesh_dir / fname
            assert fpath.is_file(), f"Missing FBX: {fpath}"
            raw = fpath.read_bytes()
            assert len(raw) > 1024, f"FBX too small: {fpath} ({len(raw)} bytes)"
            assert raw[:21] == b"Kaydara FBX Binary  \x00", f"Not Binary FBX 7400: {fpath}"

            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=str(fpath))
            mesh_objs = [o for o in bpy.data.objects if o.type == 'MESH']
            assert len(mesh_objs) == 1, f"{fname}: expected 1 mesh object, got {len(mesh_objs)}"
            obj = mesh_objs[0]
            mesh = obj.data
            mesh.calc_loop_triangles()
            tris = len(mesh.loop_triangles)
            verts = len(mesh.vertices)
            assert 0 < tris <= max_tris, f"{fname}: tris={tris} out of (0, {max_tris}]"
            assert verts > 0, f"{fname}: 0 vertices"
            assert len(mesh.uv_layers) == 1, f"{fname}: expected 1 UV layer, got {len(mesh.uv_layers)}"

            # Verify no NaN/Inf and all UVs inside verified opaque Prop_0 rects
            for v in mesh.vertices:
                for coord in (v.co.x, v.co.y, v.co.z):
                    assert math.isfinite(coord), f"{fname}: non-finite vertex coord"
            bad_uvs = 0
            for d in mesh.uv_layers[0].data:
                if not in_any_opaque_rect(d.uv.x, d.uv.y):
                    bad_uvs += 1
            assert bad_uvs == 0, f"{fname}: {bad_uvs} UVs outside verified opaque Prop_0 rects"

            # Verify zero loose vertices
            used_verts = set()
            for poly in mesh.polygons:
                for vi in poly.vertices:
                    used_verts.add(vi)
            assert len(used_verts) == verts, f"{fname}: {verts - len(used_verts)} loose vertices"

            results.append({
                "file": fname,
                "bytes": len(raw),
                "binary_fbx_header": True,
                "vertices": verts,
                "triangles": tris,
                "uv_layers": len(mesh.uv_layers),
                "opaque_uv_verified": True,
                "loose_vertices": 0,
            })
            print(f"[VERIFIED] {fname}: {len(raw)}B, {tris} tris, {verts} verts, opaque_uvs=OK")

    out_path = stage_root / "fbx_verification.json"
    out_path.write_text(json.dumps(results, indent=2), encoding="utf-8")
    print(f"ALL_12_FBX_VERIFIED -> {out_path}")


# =============================================================================
# Mode 4: Write mod.json, Source/*.json, bannered preview.png, LICENSE-EVIDENCE.md
# =============================================================================
CC0_TEXT = """Creative Commons Legal Code - CC0 1.0 Universal

CREATIVE COMMONS CORPORATION IS NOT A LAW FIRM AND DOES NOT PROVIDE LEGAL
SERVICES. DISTRIBUTION OF THIS DOCUMENT DOES NOT CREATE AN ATTORNEY-CLIENT
RELATIONSHIP. CREATIVE COMMONS PROVIDES THIS INFORMATION ON AN "AS-IS"
BASIS. CREATIVE COMMONS MAKES NO WARRANTIES REGARDING THE USE OF THIS
DOCUMENT OR THE INFORMATION OR WORKS PROVIDED HEREUNDER, AND DISCLAIMS
LIABILITY FOR DAMAGES RESULTING FROM THE USE OF THIS DOCUMENT OR THE
INFORMATION OR WORKS PROVIDED HEREUNDER.

Statement of Purpose

The person who associated a work with this deed has dedicated the work to
the public domain by waiving all of his or her rights to the work worldwide
under copyright law, including all related and neighboring rights, to the
extent allowed by law.

You can copy, modify, distribute and perform the work, even for commercial
purposes, all without asking permission.

1. Copyright and Related Rights. A Work made available under CC0 may be
protected by copyright and related or neighboring rights ("Copyright and
Related Rights"). To the greatest extent permitted by, but not in
contravention of, applicable law, Affirmer hereby overtly, fully,
permanently, irrevocably and unconditionally waives, abandons, and
surrenders all of Affirmer's Copyright and Related Rights and associated
claims and causes of action, whether now known or unknown (including
existing as well as future claims and causes of action), in the Work (i) in
all territories worldwide, (ii) for the maximum duration provided by
applicable law or treaty (including future time extensions), (iii) in any
current or future medium and for any number of copies, and (iv) for any
purpose whatsoever, including without limitation commercial, advertising or
promotional purposes (the "Waiver").

2. Public License Fallback. Should any part of the Waiver for any reason be
judged legally invalid or ineffective under applicable law, then the Waiver
shall be preserved to the maximum extent permitted taking into account
Affirmer's express Statement of Purpose. In addition, to the extent the
Waiver is so judged Affirmer hereby grants to each affected person a
royalty-free, non transferable, non sublicensable, non exclusive,
irrevocable and unconditional license to exercise Affirmer's Copyright and
Related Rights in the Work in all territories worldwide, for the maximum
duration provided by applicable law or treaty, in any current or future
medium and for any number of copies, and for any purpose whatsoever.

3. Limitations and Disclaimers.
a. No trademark or patent rights held by Affirmer are waived, abandoned,
   surrendered, licensed or otherwise affected by this document.
b. Affirmer offers the Work as-is and makes no representations or
   warranties of any kind concerning the Work, express, implied, statutory
   or otherwise, including without limitation warranties of title,
   merchantability, fitness for a particular purpose, non infringement, or
   the absence of latent or other defects, accuracy, or the present or
   absence of errors, whether or not discoverable, all to the greatest
   extent permissible under applicable law.
c. Affirmer disclaims responsibility for clearing rights of other persons
   that may apply to the Work or any use thereof, including without
   limitation any person's Copyright and Related Rights in the Work.

SPDX-License-Identifier: CC0-1.0
Canonical URL: https://creativecommons.org/publicdomain/zero/1.0/legalcode
"""


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def load_font(size: int):
    from PIL import ImageFont
    for cand in [
        r"C:\Windows\Fonts\segoeuib.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ]:
        if os.path.exists(cand):
            return ImageFont.truetype(cand, size)
    return ImageFont.load_default()


def run_finalize(mod_root: Path, stage_root: Path, raw_png: Path):
    from PIL import Image, ImageDraw

    source_dir = mod_root / "Source"
    source_dir.mkdir(parents=True, exist_ok=True)

    # 1. Write mod.json
    assert len(MOD_ID) == 32 and all(c in "0123456789abcdef" for c in MOD_ID)
    mod_json = {
        "id": MOD_ID,
        "title": MOD_TITLE,
        "description": (
            "Six clean-room original East Asian and global high-density mixed-use props for "
            "Citystate Metropolis: 9-story Pencil Tower, Covered Shotengai Shopping Arcade, "
            "Modern Transit Station Plaza & Skybridge Portal, 7-story Concrete Residential "
            "Mansion Block, Sovereign Tech Data Center, and Urban Pocket Shrine Garden. "
            "Includes LOD1 far models. CC0-1.0 by KooshaPari."
        ),
        "author": MOD_AUTHOR,
        "version": MOD_VERSION,
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    mod_json_path = mod_root / "mod.json"
    mod_json_path.write_text(json.dumps(mod_json, indent=2) + "\n", encoding="utf-8")

    # 2. Write 6 Source/<item>.json prop definitions
    for item_name, _ in ITEMS_META:
        item_def = {
            "name": item_name,
            "category": "prop",
            "values": [
                {"key": "mesh", "value": f"Meshes/{item_name}.fbx"},
                {"key": "far", "value": f"Meshes/{item_name}_far.fbx"},
                {"key": "size", "value": "6"},
                {"key": "noShadows", "value": "false"},
                {"key": "placeable", "value": "true"},
            ],
        }
        item_path = source_dir / f"{item_name}.json"
        item_path.write_text(json.dumps(item_def, indent=2) + "\n", encoding="utf-8")

        # Validate JSON & referenced FBX paths exist
        parsed = json.loads(item_path.read_text(encoding="utf-8"))
        vals = {v["key"]: v["value"] for v in parsed["values"]}
        assert (source_dir / vals["mesh"]).is_file(), f"Missing mesh for {item_name}"
        assert (source_dir / vals["far"]).is_file(), f"Missing far mesh for {item_name}"

    # 3. Composite crisp architectural banner onto Cycles 1024x1024 preview.png (< 1 MB)
    img = Image.open(raw_png).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    # Top banner (deep indigo slate + crimson-vermilion East Asian accent rule)
    draw.rectangle([0, 0, 1024, 138], fill=(13, 20, 32, 224))
    draw.rectangle([0, 134, 1024, 138], fill=(216, 68, 56, 255))
    # Bottom strip
    draw.rectangle([0, 944, 1024, 1024], fill=(13, 20, 32, 224))
    draw.rectangle([0, 944, 1024, 947], fill=(216, 68, 56, 255))

    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(36)
    f_sub = load_font(21)
    f_foot = load_font(15)

    draw.text((36, 26), "CSM: WORLD STYLES & CIVIC VARIETY", fill=(246, 248, 252), font=f_title)
    draw.text((38, 82), "PACK D  |  EAST ASIAN & GLOBAL HIGH-DENSITY MIXED-USE  (6 PROPS + LOD1)", fill=(238, 132, 114), font=f_sub)
    draw.text(
        (36, 974),
        "Pencil Tower | Shotengai Arcade | Transit Plaza | Mansion Mid-Rise | Tech Data Center | Pocket Shrine  |  CC0-1.0 KooshaPari",
        fill=(214, 224, 236),
        font=f_foot,
    )

    preview_path = mod_root / "preview.png"
    img.save(preview_path, format="PNG", optimize=True)
    sz = preview_path.stat().st_size
    if sz >= 1000000:
        img_q = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
        img_q.save(preview_path, format="PNG", optimize=True)
        sz = preview_path.stat().st_size
    assert sz < 1048576, f"preview.png exceeds 1 MB: {sz} bytes"

    # Re-open to verify PNG integrity & dimensions
    chk = Image.open(preview_path)
    assert chk.size == (1024, 1024), f"Unexpected preview size: {chk.size}"
    chk.close()

    # Clean up temporary raw render outside mod folder
    if raw_png.exists() and raw_png.parent != mod_root:
        raw_png.unlink()

    # 4. Write machine-readable LICENSE-EVIDENCE.md with SHA-256 of EVERY file in mod_root
    records = []
    for p in sorted(mod_root.rglob("*")):
        if not p.is_file() or p.name == "LICENSE-EVIDENCE.md":
            continue
        rel = p.relative_to(mod_root).as_posix()
        ext = p.suffix.lower()
        kind = {
            ".fbx": "procedural_mesh",
            ".png": "procedural_preview",
            ".json": "mod_metadata_or_item_def",
            ".py": "procedural_generator_script",
        }.get(ext, "other")
        records.append({
            "path": rel,
            "kind": kind,
            "bytes": p.stat().st_size,
            "sha256": sha256_file(p),
            "author": MOD_AUTHOR,
            "license": "CC0-1.0",
            "provenance": "100% clean-room procedurally generated original asset",
        })

    now_utc = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    lines = [
        f"# LICENSE-EVIDENCE - Mod 7 Pack D (`{MOD_FOLDER}`)",
        "",
        "## Provenance & Authorship Attestation",
        "",
        f"- **Package**: `{MOD_TITLE}`",
        f"- **Mod Folder / ID**: `{MOD_FOLDER}` / `{MOD_ID}`",
        f"- **Author**: `{MOD_AUTHOR}`",
        "- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)",
        f"- **Generated (UTC)**: `{now_utc}`",
        "- **Build Host**: `[desk-win]` (native Windows)",
        "- **Build State**: Ready for serialized batch `Citystate Metropolis.exe -modbuild` / `-modcheck` (not invoked during parallel staging lane).",
        "- **Toolchain**:",
        "  - Geometry: `Blender 5.3.0` (`generate_pack_d.py --mode meshes` - 100% clean-room `bmesh` procedural architecture, Binary FBX 7400)",
        "  - Preview Render: `Blender 5.3.0` Cycles CPU + `Python 3.14` / `Pillow` (`generate_pack_d.py --mode preview` & `--mode finalize`)",
        "  - Verification: Standalone Blender 5.3.0 FBX re-import, binary header, UV-bounds, manifold/loose-vert, JSON schema, and PNG checks (`--mode verify-fbx`)",
        "- **Clean-Room IP Statement**:",
        "  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.",
        "  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via verified opaque UV coordinates only; no `Prop_0` texture files are bundled.",
        "",
        "## Asset Inventory & SHA-256 Checksums",
        "",
        "| Relative Path | Kind | Bytes | Author | License | SHA-256 |",
        "|---|---|---:|---|---|---|",
    ]
    for r in records:
        lines.append(
            f"| `{r['path']}` | `{r['kind']}` | {r['bytes']} | `{r['author']}` | `{r['license']}` | `{r['sha256']}` |"
        )

    lines += [
        "",
        "## Machine-Readable Manifest (JSON)",
        "",
        "```json",
        json.dumps({
            "schema": "csm-license-evidence/v1",
            "modId": MOD_ID,
            "modFolder": MOD_FOLDER,
            "author": MOD_AUTHOR,
            "spdxLicense": "CC0-1.0",
            "generatedUtc": now_utc,
            "host": "desk-win",
            "buildState": "ready_for_batch_modbuild",
            "assets": records,
        }, indent=2),
        "```",
        "",
        "## Full License Text (`CC0-1.0`)",
        "",
        "```text",
        CC0_TEXT.strip(),
        "```",
        "",
    ]

    ev_path = mod_root / "LICENSE-EVIDENCE.md"
    ev_path.write_text("\n".join(lines), encoding="utf-8")

    summary = {
        "mod_id": MOD_ID,
        "mod_folder": MOD_FOLDER,
        "preview_bytes": sz,
        "asset_count": len(records),
        "fbx_count": sum(1 for r in records if r["kind"] == "procedural_mesh"),
        "json_count": sum(1 for r in records if r["kind"] == "mod_metadata_or_item_def"),
        "evidence_path": str(ev_path),
        "evidence_bytes": ev_path.stat().st_size,
        "evidence_sha256": sha256_file(ev_path),
        "assets": records,
    }
    summary_path = stage_root / "finalize_summary.json"
    summary_path.write_text(json.dumps(summary, indent=2), encoding="utf-8")
    print(json.dumps(summary, indent=2))


def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = argv[1:]

    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", required=True, choices=["meshes", "preview", "verify-fbx", "finalize"])
    ap.add_argument("--mod-root", required=True)
    ap.add_argument("--stage-root", default="")
    ap.add_argument("--raw-png", default="")
    args = ap.parse_args(argv)

    mod_root = Path(args.mod_root)
    stage_root = Path(args.stage_root) if args.stage_root else mod_root.parent

    if args.mode == "meshes":
        run_meshes(mod_root, stage_root)
    elif args.mode == "preview":
        run_preview(mod_root, Path(args.raw_png))
    elif args.mode == "verify-fbx":
        run_verify_fbx(mod_root, stage_root)
    elif args.mode == "finalize":
        run_finalize(mod_root, stage_root, Path(args.raw_png))


if __name__ == "__main__":
    main()
