"""
Blender 5.3 Procedural Mesh Generator for Mod 7 Pack B
(CSM: World Styles & Civic Variety - Pack B: North American Suburbs, Townhomes & Commercial Corridors)

Author: KooshaPari
License: CC0-1.0 Universal (100% clean-room original procedural geometry)

Conventions (Citystate Metropolis Docs/Blender.md & Skills/citystate-props):
  - Metric units (1 Blender unit = 1 metre)
  - +Z up, front facing -Y, +X right when facing front
  - World origin (0, 0, 0) = center of base at ground level (plinth skirt down to -0.30 m)
  - Single UVMap mapped strictly to verified opaque (minA=255) regions of CSM's shared Prop_0 8x8 atlas
  - Outward-facing normals, manifold closed primitives, zero loose geometry
  - Binary FBX (7400) exported via default bpy.ops.export_scene.fbx(filepath=...)
  - Each prop has LOD0 (<name>.fbx) + LOD1 (<name>_far.fbx, strictly <= 150 triangles)
"""

import json
import math
import os
import sys

import bpy
import bmesh
from mathutils import Euler, Vector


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


# Verified opaque (minA=255) Prop_0 atlas sub-regions (reused from verified Pack A)
MAT = {
    "limestone": atlas_rect(7, 4),                            # warm neutral concrete/limestone
    "cornice": atlas_rect(2, 5),                              # stone cornice & moulding
    "paving": atlas_rect(3, 5),                               # sidewalk & plaza concrete paving
    "sand_plaster": atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95), # warm sand stucco/plaster (top half)
    "granite_dark": atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95), # dark concrete/stone blocks
    "concrete_stain": atlas_rect(5, 4),                       # heavy weathered concrete
    "glass_light": atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),  # blue-grey framed glass
    "glass_dark": atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),   # deep dark framed glass
    "terracotta": atlas_rect(5, 0),                           # terracotta roof tiles
    "dark_roof": atlas_rect(1, 1),                            # dark grey standing seam / shingle
    "white_clad": atlas_rect(0, 1),                           # white corrugated / painted siding
    "light_metal": atlas_rect(1, 5),                          # light aluminum / chrome trim
    "dark_metal": atlas_rect(0, 5),                           # dark charcoal metal trim
    "steel": atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),        # solid structural steel strip
    "galv_rivet": atlas_rect(4, 3),                           # galvanised riveted metal / HVAC
    "bronze": atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),       # bronze architectural doors/trim
    "solar": atlas_rect(6, 1, 0.05, 0.95, 0.55, 0.95),        # solar photovoltaic cells
    "tank_steel": atlas_rect(6, 1, 0.05, 0.95, 0.05, 0.45),   # welded tank shell
    "asphalt": atlas_rect(6, 3),                              # dark asphalt driveway / lot
    "wood_ochre": atlas_rect(1, 0),                           # ochre cedar siding / soffit
    "wood_brown": atlas_rect(2, 0),                           # brown timber trim / beams
    "wood_red": atlas_rect(3, 0),                             # redwood / mahogany door & accent
    "brick": atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),        # dark masonry/brick
    "cont_red": atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),     # rust-red commercial accent
    "cont_olive": atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),   # olive-sage Craftsman siding
    "cont_blue": atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),    # slate/maritime blue cladding
    "red_accent": atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),   # crimson mid-century diner red
    "bin_green": atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),    # fresh market green accent
    "bin_blue": atlas_rect(1, 2, 0.55, 0.95, 0.05, 0.45),     # bright commercial blue accent
    "hazard": atlas_rect(4, 6, 0.05, 0.45, 0.55, 0.95),       # safety bollard / hazard stripe
    "hedge": atlas_rect(4, 7),                                # lawn / manicured hedge greenery
}


class ArchBuilder:
    """Clean procedural architectural bmesh builder with planar Prop_0 UV mapping."""

    def __init__(self, name: str):
        self.name = name
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.verify()

    def _map_face_uv(self, face, rect):
        """Planar project face vertices onto rect (u0, v0, u1, v1) strictly inside rect."""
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
            f = self.bm.faces.new(fverts)
            f.normal_update()
            created.append((f, face_rects[idx] if (face_rects and idx in face_rects) else rect))
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f, _ in created])
        for f, r in created:
            f.normal_update()
            self._map_face_uv(f, r)
        return created

    def box(self, cx, cy, z0, sx, sy, sz, rect, top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0):
        """Closed box centered in X/Y at (cx, cy), base at z0, height sz."""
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

    def gable_y(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
        """Triangular gable prism with gable ends facing -Y and +Y (ridge along Y)."""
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
            (0, 1, 2),       # front triangle -Y
            (4, 3, 5),       # back triangle +Y
            (0, 3, 4, 1),    # bottom
            (1, 4, 5, 2),    # right roof slope
            (3, 0, 2, 5),    # left roof slope
        ]
        frects = {3: roof_rect, 4: roof_rect}
        return self._add_poly_mesh(pts, faces, wall_rect, frects)

    def gable_x(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
        """Gable prism running along X with ridge along X (gable ends facing -X/+X)."""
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

    def hip_frustum(self, cx, cy, z0, w_bot, d_bot, w_top, d_top, h, rect, top_rect=None):
        """Rectangular frustum (tapered Craftsman pier/column, hip roof, parapet cap)."""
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

    def cylinder(self, cx, cy, z0, r_bot, r_top, h, segs, rect, top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0):
        """Closed regular polygon prism / tapered cylinder."""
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

    def stairs(self, cx, y_front, z0, width, depth, height, steps, rect):
        """Stepped staircase rising from -Y (y_front) toward +Y (y_front + depth)."""
        step_d = depth / steps
        step_h = height / steps
        for i in range(steps):
            d_rem = depth - i * step_d
            y_c = y_front + i * step_d + d_rem * 0.5
            self.box(cx, y_c, z0 + i * step_h, width, d_rem, step_h, rect)

    def window_row(self, xs, y_wall, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Add framed windows along X on a wall facing -Y or +Y."""
        sign = -1.0 if facing == "-Y" else 1.0
        for x in xs:
            self.box(x, y_wall + sign * (frame_d * 0.35), z0 - 0.10, w + 0.24, frame_d, 0.12, frame_rect)
            self.box(x, y_wall + sign * (frame_d * 0.35), z0 + h, w + 0.24, frame_d, 0.12, frame_rect)
            self.box(x - w * 0.5 - 0.06, y_wall + sign * (frame_d * 0.35), z0, 0.12, frame_d, h, frame_rect)
            self.box(x + w * 0.5 + 0.06, y_wall + sign * (frame_d * 0.35), z0, 0.12, frame_d, h, frame_rect)
            self.box(x, y_wall + sign * (frame_d * 0.15), z0, w, 0.08, h, glass_rect)

    def window_row_side(self, x_wall, ys, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Add framed windows along Y on a wall facing -X or +X."""
        sign = -1.0 if facing == "-X" else 1.0
        for y in ys:
            self.box(x_wall + sign * (frame_d * 0.35), y, z0 - 0.10, frame_d, w + 0.24, 0.12, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y, z0 + h, frame_d, w + 0.24, 0.12, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y - w * 0.5 - 0.06, z0, frame_d, 0.12, h, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y + w * 0.5 + 0.06, z0, frame_d, 0.12, h, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.15), y, z0, 0.08, w, h, glass_rect)

    def window_row_compact(self, xs, y_wall, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Compact 2-box framed windows along X (24 tris/window) for multi-story residential facades."""
        sign = -1.0 if facing == "-Y" else 1.0
        for x in xs:
            self.box(x, y_wall + sign * (frame_d * 0.25), z0 - 0.09, w + 0.22, frame_d * 0.7, h + 0.18, frame_rect)
            self.box(x, y_wall + sign * (frame_d * 0.55), z0, w, 0.06, h, glass_rect)

    def window_row_side_compact(self, x_wall, ys, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Compact 2-box framed windows along Y (24 tris/window) for multi-story residential facades."""
        sign = -1.0 if facing == "-X" else 1.0
        for y in ys:
            self.box(x_wall + sign * (frame_d * 0.25), y, z0 - 0.09, frame_d * 0.7, w + 0.22, h + 0.18, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.55), y, z0, 0.06, w, h, glass_rect)

    def finish_and_export(self, fbx_path: str):
        """Convert bmesh to Blender object in empty scene, export Binary FBX 7400, return stats."""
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


# =============================================================================
# 1. na_suburban_craftsman - American Craftsman Bungalow / Starter Home
# =============================================================================
def build_na_suburban_craftsman(far=False):
    b = ArchBuilder("na_suburban_craftsman_far" if far else "na_suburban_craftsman")
    if far:
        b.box(0.0, 0.0, -0.30, 15.6, 12.8, 0.45, MAT["concrete_stain"], top_rect=MAT["hedge"])
        b.box(-2.2, 0.8, 0.15, 9.6, 8.6, 3.6, MAT["cont_olive"])
        b.box(-2.2, -4.5, 0.15, 9.2, 2.2, 3.1, MAT["sand_plaster"])
        b.gable_x(-2.2, -0.3, 3.75, 10.6, 11.4, 3.2, MAT["wood_ochre"], MAT["dark_roof"])
        b.gable_y(-2.2, -2.5, 4.90, 3.6, 3.4, 1.5, MAT["white_clad"], MAT["dark_roof"])
        b.box(4.8, 0.6, 0.15, 4.8, 6.8, 3.1, MAT["sand_plaster"])
        b.gable_y(4.8, 0.6, 3.25, 5.4, 7.4, 1.8, MAT["wood_ochre"], MAT["dark_roof"])
        b.box(-7.2, 1.4, 0.15, 0.9, 1.5, 7.2, MAT["brick"])
        return b

    # Grounded lot plinth (-0.30m to 0.15m) with lawn top, concrete walkway, and asphalt driveway
    b.box(0.0, 0.0, -0.30, 15.8, 13.0, 0.45, MAT["granite_dark"], top_rect=MAT["hedge"])
    # Driveway apron leading into right-side garage (-Y)
    b.box(4.8, -4.4, 0.12, 4.2, 4.2, 0.08, MAT["asphalt"])
    # Front concrete path from street (-Y) to porch steps
    b.box(-2.2, -5.8, 0.12, 1.9, 1.6, 0.08, MAT["paving"])
    # Front foundation hedges flanking porch
    b.box(-5.3, -5.6, 0.15, 2.6, 0.85, 0.65, MAT["hedge"])
    b.box( 0.9, -5.6, 0.15, 2.4, 0.85, 0.65, MAT["hedge"])

    # Raised Craftsman river-stone/granite foundation base (0.15m to 0.60m)
    b.box(-2.2, 0.8, 0.15, 9.6, 8.6, 0.45, MAT["granite_dark"])
    # Main bungalow clapboard volume (olive-sage lower body + warm gable timber)
    b.box(-2.2, 0.8, 0.60, 9.4, 8.4, 3.20, MAT["cont_olive"])
    # White corner trim boards & fascia belt
    for cx in (-6.86, 2.46):
        for cy in (-3.36, 4.96):
            b.box(cx, cy, 0.60, 0.20, 0.20, 3.20, MAT["white_clad"])
    b.box(-2.2, 0.8, 3.68, 9.65, 8.65, 0.16, MAT["white_clad"])

    # Deep covered Craftsman front porch (-Y)
    b.box(-2.2, -4.4, 0.15, 9.4, 2.2, 0.45, MAT["granite_dark"], top_rect=MAT["wood_brown"])
    b.stairs(-2.2, -6.2, 0.15, 2.2, 0.80, 0.45, 3, MAT["paving"])
    # Low porch stone knee walls flanking central stairs
    b.box(-5.0, -5.35, 0.60, 3.4, 0.34, 0.72, MAT["granite_dark"], top_rect=MAT["cornice"])
    b.box( 0.6, -5.35, 0.60, 3.4, 0.34, 0.72, MAT["granite_dark"], top_rect=MAT["cornice"])
    # 4 classic tapered Craftsman stone piers + squat wood-clad tapered porch columns
    for px in (-6.5, -3.5, -0.9, 2.1):
        b.hip_frustum(px, -5.32, 0.60, 0.62, 0.62, 0.50, 0.50, 0.95, MAT["granite_dark"], top_rect=MAT["cornice"])
        b.hip_frustum(px, -5.32, 1.55, 0.36, 0.36, 0.26, 0.26, 1.65, MAT["white_clad"])
    # Heavy Craftsman porch header beam & exposed rafter beam tails
    b.box(-2.2, -5.32, 3.20, 9.6, 0.40, 0.36, MAT["white_clad"])
    for rx in (-6.4, -4.7, -3.0, -1.4, 0.3, 2.0):
        b.box(rx, -5.58, 3.28, 0.14, 0.32, 0.18, MAT["wood_brown"])

    # Front door with Craftsman sidelights & wide living room picture windows
    b.box(-2.2, -3.44, 0.60, 1.25, 0.18, 2.30, MAT["white_clad"])
    b.box(-2.2, -3.49, 0.62, 0.98, 0.12, 2.18, MAT["wood_red"])
    b.box(-2.2, -3.52, 2.18, 0.72, 0.08, 0.46, MAT["glass_light"])
    b.window_row([-5.0, 0.6], -3.40, 1.35, 2.0, 1.45, 0.16, "-Y", MAT["white_clad"], MAT["glass_light"])
    # Side & rear bungalow windows
    b.window_row_side(-6.90, [-1.4, 3.4], 1.40, 1.35, 1.35, 0.16, "-X", MAT["white_clad"], MAT["glass_light"])
    b.window_row([-5.0, -2.2, 0.6], 5.00, 1.40, 1.45, 1.35, 0.16, "+Y", MAT["white_clad"], MAT["glass_light"])

    # Wide low-pitched Craftsman gabled main roof (ridge along X, sweeping over front porch)
    b.box(-2.2, -0.35, 3.56, 10.6, 11.4, 0.22, MAT["wood_brown"], top_rect=MAT["dark_roof"])
    b.gable_x(-2.2, -0.35, 3.78, 10.6, 11.4, 3.25, MAT["wood_ochre"], MAT["dark_roof"])
    # Gable-end decorative timber brackets (-X and +X)
    for gx in (-7.42, 3.02):
        b.box(gx, -0.35, 5.20, 0.16, 4.8, 0.18, MAT["wood_brown"])
        for by in (-3.2, 0.0, 3.2):
            b.box(gx, by, 4.10, 0.18, 0.18, 0.55, MAT["wood_brown"])

    # Prominent front gabled dormer window projecting from front roof slope
    b.box(-2.2, -2.4, 4.45, 3.5, 3.2, 1.45, MAT["sand_plaster"])
    b.gable_y(-2.2, -2.5, 5.90, 4.1, 3.7, 1.25, MAT["white_clad"], MAT["dark_roof"])
    b.window_row([-3.0, -2.2, -1.4], -4.00, 4.78, 0.65, 0.95, 0.14, "-Y", MAT["white_clad"], MAT["glass_light"])

    # Tapered exterior Craftsman brick chimney on left (-X) facade
    b.box(-7.22, 1.15, 0.15, 0.95, 1.65, 3.55, MAT["brick"])
    b.hip_frustum(-7.22, 1.15, 3.70, 0.95, 1.65, 0.72, 1.15, 1.20, MAT["brick"])
    b.box(-7.22, 1.15, 4.90, 0.72, 1.15, 2.35, MAT["brick"], top_rect=MAT["cornice"])
    b.box(-7.22, 1.15, 7.25, 0.84, 1.28, 0.16, MAT["cornice"])

    # Attached single-car garage on right (+X) with gabled roof & paneled carriage door
    b.box(4.85, 0.75, 0.15, 4.9, 6.8, 0.25, MAT["granite_dark"])
    b.box(4.85, 0.75, 0.40, 4.8, 6.7, 2.85, MAT["sand_plaster"])
    # Recessed garage door surround + white panels + top glazed transom lites
    b.box(4.85, -2.62, 0.40, 3.35, 0.18, 2.35, MAT["white_clad"])
    b.box(4.85, -2.56, 0.42, 3.05, 0.10, 2.22, MAT["light_metal"])
    for gx in (3.85, 4.52, 5.18, 5.85):
        b.box(gx, -2.63, 2.15, 0.55, 0.08, 0.36, MAT["glass_light"])
    # Garage gable roof facing -Y
    b.box(4.85, 0.75, 3.25, 5.45, 7.35, 0.18, MAT["white_clad"], top_rect=MAT["dark_roof"])
    b.gable_y(4.85, 0.75, 3.43, 5.45, 7.35, 1.85, MAT["wood_ochre"], MAT["dark_roof"])
    # Side garage window
    b.window_row_side(7.25, [0.75], 1.55, 1.20, 1.05, 0.14, "+X", MAT["white_clad"], MAT["glass_light"])
    return b


# =============================================================================
# 2. na_row_townhomes - 3-Unit American Modern Townhome Row
# =============================================================================
def build_na_row_townhomes(far=False):
    b = ArchBuilder("na_row_townhomes_far" if far else "na_row_townhomes")
    if far:
        b.box(0.0, 0.0, -0.30, 18.6, 11.6, 0.50, MAT["concrete_stain"], top_rect=MAT["paving"])
        b.box(-6.0, 0.5, 0.20, 6.0, 9.2, 9.8, MAT["brick"], top_rect=MAT["dark_roof"])
        b.box( 0.0, 0.2, 0.20, 6.0, 9.4, 10.6, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
        b.box( 6.0, 0.5, 0.20, 6.0, 9.2, 10.1, MAT["white_clad"], top_rect=MAT["dark_roof"])
        for ux in (-6.0, 0.0, 6.0):
            b.box(ux - 1.2, -4.6, 3.6, 2.7, 0.9, 5.6, MAT["dark_metal"])
            b.box(ux + 1.5, -5.0, 0.20, 2.0, 1.6, 1.2, MAT["paving"])
        b.box(0.0, 2.4, 10.8, 3.4, 2.8, 1.6, MAT["dark_metal"])
        return b

    # Grounded urban lot plinth (-0.30m to 0.20m) with front sidewalk & rear alley apron
    b.box(0.0, 0.0, -0.30, 18.8, 11.8, 0.50, MAT["granite_dark"], top_rect=MAT["paving"])
    b.box(0.0, 4.95, 0.18, 18.4, 1.8, 0.06, MAT["asphalt"])

    units = [
        # (center_x, y_offset, height, main_mat, accent_mat, door_mat)
        (-6.0,  0.00,  9.90, MAT["brick"],        MAT["dark_metal"], MAT["wood_red"]),
        ( 0.0, -0.30, 10.75, MAT["sand_plaster"], MAT["wood_ochre"], MAT["cont_blue"]),
        ( 6.0,  0.00, 10.20, MAT["white_clad"],   MAT["brick"],      MAT["bronze"]),
    ]

    for ux, y_off, uh, main_mat, accent_mat, door_mat in units:
        yc = 0.45 + y_off
        y_front = yc - 4.40
        y_back = yc + 4.40

        # Ground-level rusticated masonry base (0.20m to 2.95m)
        b.box(ux, yc, 0.20, 5.92, 8.80, 2.75, MAT["granite_dark"])
        # Upper 2.5 residential stories
        b.box(ux, yc, 2.95, 5.88, 8.76, uh - 2.95, main_mat, top_rect=MAT["dark_roof"])
        # Party-wall dark metal architectural pilasters & horizontal cornice bands
        b.box(ux - 2.94, y_front - 0.04, 0.20, 0.20, 0.22, uh + 0.10, MAT["dark_metal"])
        b.box(ux + 2.94, y_front - 0.04, 0.20, 0.20, 0.22, uh + 0.10, MAT["dark_metal"])
        b.box(ux, y_front - 0.04, 2.88, 5.96, 0.24, 0.18, MAT["cornice"])

        # Raised front stoop & staircase on right half of each unit (ux + 1.55)
        sx = ux + 1.55
        b.box(sx, y_front - 0.72, 0.20, 1.85, 1.44, 1.05, MAT["concrete_stain"], top_rect=MAT["paving"])
        b.stairs(sx, y_front - 2.25, 0.20, 1.48, 0.88, 1.05, 5, MAT["paving"])
        # Cheek walls + sleek dark metal stoop railings
        for rx in (sx - 0.82, sx + 0.82):
            b.box(rx, y_front - 1.50, 0.20, 0.14, 1.55, 1.35, MAT["granite_dark"])
            b.box(rx, y_front - 1.45, 1.55, 0.08, 1.45, 0.45, MAT["dark_metal"])
        # Recessed front door + cantilevered metal canopy
        b.box(sx, y_front - 0.04, 1.25, 1.24, 0.16, 2.28, MAT["dark_metal"])
        b.box(sx, y_front - 0.09, 1.28, 0.98, 0.10, 2.15, door_mat)
        b.box(sx, y_front - 0.62, 3.60, 1.75, 1.15, 0.14, MAT["dark_metal"])

        # Ground-level garden window left of stoop + front planter box
        b.window_row([ux - 1.15], y_front, 1.05, 1.75, 1.35, 0.16, "-Y", MAT["dark_metal"], MAT["glass_dark"])
        b.box(ux - 1.20, y_front - 1.15, 0.20, 2.45, 0.85, 0.48, MAT["granite_dark"])
        b.box(ux - 1.20, y_front - 1.15, 0.68, 2.15, 0.60, 0.42, MAT["hedge"])

        # Projecting 2nd- and 3rd-floor architectural Bay Window (left side of unit, ux - 1.15)
        bx = ux - 1.15
        bay_h = uh - 3.60
        b.box(bx, y_front - 0.48, 3.35, 2.75, 0.96, bay_h, accent_mat, top_rect=MAT["dark_metal"])
        # Floor-2 and Floor-3 bay window glazing (front + angled/side lites)
        for fz in (3.95, 6.90):
            if fz + 1.85 < uh:
                b.window_row([bx], y_front - 0.96, fz, 2.20, 1.80, 0.14, "-Y", MAT["dark_metal"], MAT["glass_light"])
                b.box(bx - 1.38, y_front - 0.50, fz, 0.08, 0.55, 1.80, MAT["glass_light"])
                b.box(bx + 1.38, y_front - 0.50, fz, 0.08, 0.55, 1.80, MAT["glass_light"])
        # Companion tall stairwell/bedroom windows above stoop on Floors 2 & 3
        for fz in (4.10, 7.05):
            if fz + 1.65 < uh:
                b.window_row([sx], y_front, fz, 1.30, 1.65, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])

        # Stepped roofline parapet walls + coping + rooftop stair bulkhead & privacy screen
        b.box(ux, y_front + 0.18, uh, 5.96, 0.36, 0.85, main_mat, top_rect=MAT["cornice"])
        b.box(ux, y_back - 0.18, uh, 5.96, 0.36, 0.65, main_mat, top_rect=MAT["cornice"])
        b.box(ux + 1.25, yc + 1.65, uh, 2.30, 2.80, 1.55, MAT["dark_metal"], top_rect=MAT["dark_roof"])
        b.box(ux - 1.25, yc - 2.30, uh, 2.50, 0.14, 1.05, MAT["wood_ochre"])

        # Rear alley garage door + rear upper floor windows
        b.box(ux, y_back + 0.04, 0.22, 3.20, 0.14, 2.30, MAT["light_metal"])
        b.window_row([ux - 1.35, ux + 1.35], y_back, 4.10, 1.35, 1.55, 0.14, "+Y", MAT["dark_metal"], MAT["glass_light"])
        b.window_row([ux - 1.35, ux + 1.35], y_back, 7.05, 1.35, 1.55, 0.14, "+Y", MAT["dark_metal"], MAT["glass_light"])

    return b


# =============================================================================
# 3. na_strip_plaza - Neighborhood Commercial Strip Center
# =============================================================================
def build_na_strip_plaza(far=False):
    b = ArchBuilder("na_strip_plaza_far" if far else "na_strip_plaza")
    if far:
        b.box(0.0, 0.0, -0.30, 23.0, 12.4, 0.48, MAT["concrete_stain"], top_rect=MAT["paving"])
        b.box(0.0, 1.1, 0.18, 22.0, 9.2, 5.2, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
        b.box(0.0, -4.6, 3.45, 22.4, 2.6, 0.55, MAT["dark_metal"])
        b.box(0.0, -3.1, 5.38, 7.6, 1.2, 1.55, MAT["brick"])
        b.box(-6.0, 1.8, 5.38, 2.6, 2.2, 1.0, MAT["galv_rivet"])
        b.box( 6.0, 1.8, 5.38, 2.6, 2.2, 1.0, MAT["galv_rivet"])
        return b

    # Grounded commercial sidewalk & curb plinth (-0.30m to 0.18m)
    b.box(0.0, 0.0, -0.30, 23.2, 12.6, 0.48, MAT["granite_dark"], top_rect=MAT["paving"])
    # Front asphalt parking apron edge & concrete wheel-stops (-Y)
    b.box(0.0, -5.75, 0.15, 22.8, 1.1, 0.06, MAT["asphalt"])
    for wx in (-9.2, -5.5, -1.8, 1.8, 5.5, 9.2):
        b.box(wx, -5.45, 0.21, 1.75, 0.24, 0.16, MAT["concrete_stain"])
    # Flanking landscape corner planters
    for px in (-10.9, 10.9):
        b.box(px, -4.4, 0.18, 1.25, 1.85, 0.52, MAT["brick"])
        b.box(px, -4.4, 0.70, 0.98, 1.55, 0.45, MAT["hedge"])

    # Main 4-bay retail shell (22.0m W x 9.2m D x 5.2m H)
    b.box(0.0, 1.15, 0.18, 22.0, 9.2, 0.95, MAT["brick"])
    b.box(0.0, 1.15, 1.13, 21.9, 9.1, 4.15, MAT["sand_plaster"], top_rect=MAT["dark_roof"])

    # Vertical brick retail bay divider piers across front (-Y = -3.45)
    pier_xs = [-10.85, -5.45, 0.0, 5.45, 10.85]
    for px in pier_xs:
        b.box(px, -3.48, 0.18, 0.65, 0.42, 5.45, MAT["brick"], top_rect=MAT["cornice"])

    # 4 wide glazed retail storefronts with mullions & double entry doors
    bay_centers = [-8.15, -2.72, 2.72, 8.15]
    sign_mats = [MAT["cont_red"], MAT["cont_blue"], MAT["bin_green"], MAT["wood_ochre"]]
    for idx, bx in enumerate(bay_centers):
        # Aluminum storefront frame & recessed glass curtain wall
        b.box(bx, -3.46, 0.62, 4.65, 0.16, 2.75, MAT["light_metal"])
        b.box(bx, -3.50, 0.72, 4.45, 0.10, 2.55, MAT["glass_light"] if idx % 2 == 0 else MAT["glass_dark"])
        # Vertical mullions & glazed retail door leaf
        for mx in (bx - 1.10, bx + 1.10):
            b.box(mx, -3.54, 0.72, 0.09, 0.12, 2.55, MAT["dark_metal"])
        b.box(bx, -3.55, 0.22, 1.35, 0.12, 2.32, MAT["bronze"])
        b.box(bx, -3.58, 0.55, 1.12, 0.08, 1.85, MAT["glass_light"])

        # Tenant illuminated-style fascia sign panel above canopy
        b.box(bx, -3.58, 4.25, 3.85, 0.24, 0.88, sign_mats[idx])
        b.box(bx, -3.72, 4.52, 2.65, 0.08, 0.34, MAT["white_clad"])

    # Deep cantilevered pedestrian steel-and-timber walkway canopy
    b.box(0.0, -4.60, 3.38, 22.4, 2.55, 0.14, MAT["wood_ochre"])
    b.box(0.0, -4.60, 3.52, 22.5, 2.65, 0.34, MAT["dark_metal"], top_rect=MAT["dark_roof"])
    # Canopy front colonnade columns aligned with bay piers
    for px in pier_xs:
        b.box(px, -5.65, 0.18, 0.48, 0.48, 0.95, MAT["brick"], top_rect=MAT["cornice"])
        b.box(px, -5.65, 1.13, 0.24, 0.24, 2.25, MAT["dark_metal"])

    # Stepped architectural roof parapets (central feature pediment + flanking stepped parapets)
    b.box(0.0, -3.28, 5.28, 22.2, 0.46, 0.65, MAT["limestone"], top_rect=MAT["cornice"])
    b.box(0.0, -3.28, 5.93, 8.4, 0.54, 0.95, MAT["brick"], top_rect=MAT["cornice"])
    b.box(0.0, -3.58, 6.18, 4.6, 0.14, 0.48, MAT["white_clad"])
    # Side and rear parapet walls
    b.box(-10.85, 1.15, 5.28, 0.36, 9.2, 0.55, MAT["sand_plaster"], top_rect=MAT["cornice"])
    b.box( 10.85, 1.15, 5.28, 0.36, 9.2, 0.55, MAT["sand_plaster"], top_rect=MAT["cornice"])
    b.box(  0.0,  5.60, 5.28, 22.0, 0.36, 0.55, MAT["sand_plaster"], top_rect=MAT["cornice"])

    # Rooftop packaged HVAC units + louvered mechanical screen wall
    b.box(0.0, 1.1, 5.28, 16.4, 0.16, 1.15, MAT["light_metal"])
    for hx in (-7.2, -2.4, 2.4, 7.2):
        b.box(hx, 2.45, 5.28, 2.15, 1.85, 1.05, MAT["galv_rivet"], top_rect=MAT["light_metal"])
        b.cylinder(hx - 0.45, 2.45, 6.33, 0.38, 0.38, 0.22, 8, MAT["dark_metal"])
        b.cylinder(hx + 0.45, 2.45, 6.33, 0.38, 0.38, 0.22, 8, MAT["dark_metal"])

    # Rear service steel doors + enclosed masonry trash corral (+Y)
    for dx in (-7.5, -2.5, 2.5):
        b.box(dx, 5.76, 0.20, 1.15, 0.12, 2.15, MAT["galv_rivet"])
    b.box(8.4, 5.95, 0.18, 3.2, 0.22, 1.85, MAT["brick"])
    b.box(6.9, 5.85, 0.18, 0.22, 1.85, 1.85, MAT["brick"])
    b.box(9.9, 5.85, 0.18, 0.22, 1.85, 1.85, MAT["brick"])
    b.box(8.4, 5.80, 0.20, 2.1, 1.25, 1.25, MAT["bin_green"])
    return b


# =============================================================================
# 4. na_supermarket - Suburban Supermarket & Loading Dock
# =============================================================================
def build_na_supermarket(far=False):
    b = ArchBuilder("na_supermarket_far" if far else "na_supermarket")
    if far:
        b.box(0.0, 0.0, -0.30, 26.2, 17.4, 0.50, MAT["concrete_stain"], top_rect=MAT["paving"])
        b.box(-2.2, 0.8, 0.20, 21.2, 14.0, 6.8, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
        b.box(-2.8, -5.8, 0.20, 6.4, 3.2, 10.6, MAT["brick"], top_rect=MAT["cornice"])
        b.box(-2.8, -7.2, 0.20, 5.6, 2.2, 4.2, MAT["glass_light"], top_rect=MAT["dark_metal"])
        b.box(10.4, 2.2, 0.20, 4.2, 9.6, 4.8, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
        b.box(-2.2, 0.8, 7.00, 12.0, 4.2, 1.35, MAT["light_metal"])
        return b

    # Grounded supermarket plaza & loading-apron plinth (-0.30m to 0.20m)
    b.box(0.0, 0.0, -0.30, 26.4, 17.6, 0.50, MAT["granite_dark"], top_rect=MAT["paving"])
    # Asphalt truck loading apron on right (+X) side
    b.box(10.6, -1.8, 0.17, 5.0, 13.6, 0.06, MAT["asphalt"])

    # Main wide supermarket hall (21.2m W x 14.0m D x 6.8m H, centered at x=-2.2, y=0.8)
    b.box(-2.2, 0.8, 0.20, 21.2, 14.0, 2.10, MAT["brick"])
    b.box(-2.2, 0.8, 2.30, 21.0, 13.8, 4.50, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    # Architectural concrete facade pilaster ribs & upper horizontal cornice
    for px in (-12.5, -8.8, -5.6, 0.2, 4.2, 8.1):
        b.box(px, -6.18, 0.20, 0.55, 0.32, 6.95, MAT["limestone"])
    b.box(-2.2, -6.22, 6.75, 21.4, 0.45, 0.45, MAT["cornice"])
    # Continuous perimeter parapet coping
    b.box(-12.6, 0.8, 6.80, 0.36, 14.0, 0.60, MAT["limestone"], top_rect=MAT["cornice"])
    b.box(  8.2, 0.8, 6.80, 0.36, 14.0, 0.60, MAT["limestone"], top_rect=MAT["cornice"])
    b.box( -2.2, 7.65, 6.80, 21.2, 0.36, 0.60, MAT["limestone"], top_rect=MAT["cornice"])

    # Signature tall entry signage tower (x=-2.8, y=-5.6, rising to 10.8m)
    b.box(-2.8, -5.6, 0.20, 6.4, 3.2, 10.4, MAT["brick"], top_rect=MAT["dark_roof"])
    b.box(-2.8, -5.6, 10.40, 6.8, 3.5, 0.42, MAT["cornice"])
    # Bold market signage fascia band + upper clerestory tower glazing
    b.box(-2.8, -7.26, 6.35, 5.5, 0.26, 1.55, MAT["bin_green"])
    b.box(-2.8, -7.42, 6.75, 3.9, 0.10, 0.72, MAT["white_clad"])
    b.window_row([-4.5, -2.8, -1.1], -7.20, 8.35, 1.25, 1.45, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])

    # Projecting glazed double-door entry vestibule & steel canopy (-Y)
    b.box(-2.8, -7.85, 0.20, 5.2, 1.75, 3.75, MAT["dark_metal"], top_rect=MAT["dark_roof"])
    b.box(-2.8, -8.74, 0.24, 4.6, 0.12, 3.35, MAT["glass_light"])
    for mx in (-4.1, -2.8, -1.5):
        b.box(mx, -8.78, 0.24, 0.12, 0.16, 3.35, MAT["light_metal"])
    b.box(-2.8, -8.15, 3.95, 6.4, 2.55, 0.32, MAT["red_accent"], top_rect=MAT["dark_metal"])
    # Safety bollards in front of main vestibule
    for bx in (-4.8, -3.5, -2.1, -0.8):
        b.cylinder(bx, -8.95, 0.20, 0.11, 0.11, 0.92, 8, MAT["red_accent"])

    # Flanking wide storefront glass bays + steel awnings (left & right of entry tower)
    b.window_row([-10.6, -7.2], -6.12, 1.25, 2.75, 2.65, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row([ 2.2,  6.1],  -6.12, 1.25, 3.05, 2.65, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.box(-8.9, -6.95, 4.15, 7.0, 1.65, 0.26, MAT["red_accent"], top_rect=MAT["dark_metal"])
    b.box( 4.1, -6.95, 4.15, 7.8, 1.65, 0.26, MAT["red_accent"], top_rect=MAT["dark_metal"])
    # Covered shopping-cart corral along front right
    b.box(5.8, -7.90, 0.20, 3.4, 1.25, 0.08, MAT["concrete_stain"])
    for cx in (4.2, 7.4):
        b.box(cx, -8.40, 0.28, 0.12, 0.12, 2.10, MAT["steel"])
        b.box(cx, -7.40, 0.28, 0.12, 0.12, 2.10, MAT["steel"])
    b.box(5.8, -7.90, 2.38, 3.6, 1.45, 0.14, MAT["light_metal"])

    # Raised side/rear Loading Dock Wing (+X side, x=8.4..12.6, y=-0.5..7.5)
    b.box(10.0, 3.6, 0.20, 3.6, 8.2, 4.85, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
    # Elevated concrete dock platform (z=1.25m) & sloped truck/forklift ramp
    b.box(12.2, 3.6, 0.20, 1.35, 8.2, 1.05, MAT["concrete_stain"], top_rect=MAT["paving"])
    b.box(12.2, -1.5, 0.20, 1.35, 2.4, 0.55, MAT["concrete_stain"], rot_x=0.38)
    # 2 recessed freight roll-up doors with dark weather seals, dock bumpers & steel canopy
    for dy in (1.7, 5.4):
        b.box(11.82, dy, 1.25, 0.22, 2.85, 3.05, MAT["dark_metal"])
        b.box(11.86, dy, 1.28, 0.14, 2.45, 2.75, MAT["white_clad"])
        b.box(12.88, dy - 1.1, 0.85, 0.18, 0.35, 0.42, MAT["dark_metal"])
        b.box(12.88, dy + 1.1, 0.85, 0.18, 0.35, 0.42, MAT["dark_metal"])
    b.box(12.35, 3.6, 4.55, 2.1, 8.4, 0.20, MAT["steel"])
    # Hazard safety bollards flanking dock bays
    for by in (0.1, 3.55, 7.1):
        b.cylinder(12.95, by, 0.20, 0.12, 0.12, 1.05, 8, MAT["hazard"])

    # Clerestory daylight roof monitor, HVAC/refrigeration units & rooftop solar array
    b.box(-2.2, 0.8, 6.80, 12.8, 3.8, 1.35, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.window_row([-6.4, -2.2, 2.0], -1.10, 7.05, 3.4, 0.85, 0.12, "-Y", MAT["dark_metal"], MAT["glass_light"])
    for hx in (-9.6, -5.2, 0.8, 5.2):
        b.box(hx, 4.9, 6.80, 2.4, 2.0, 1.15, MAT["galv_rivet"], top_rect=MAT["light_metal"])
    for sx in (-8.5, -4.5, -0.5, 3.5):
        b.box(sx, -2.8, 7.15, 3.2, 1.8, 0.14, MAT["solar"], rot_x=0.22)
    return b


# =============================================================================
# 5. na_midrise_corridor - 5-Over-1 North American Mixed-Use Apartment Corridor
# =============================================================================
def build_na_midrise_corridor(far=False):
    b = ArchBuilder("na_midrise_corridor_far" if far else "na_midrise_corridor")
    if far:
        b.box(0.0, 0.0, -0.30, 22.4, 14.6, 0.48, MAT["concrete_stain"], top_rect=MAT["paving"])
        b.box(0.0, 0.4, 0.18, 21.4, 12.6, 4.4, MAT["granite_dark"], top_rect=MAT["cornice"])
        b.box(-8.0, 0.2, 4.58, 5.6, 12.8, 13.0, MAT["cont_blue"], top_rect=MAT["dark_roof"])
        b.box( 0.0, 0.8, 4.58, 10.6, 11.4, 12.0, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
        b.box( 7.8, 0.4, 4.58, 5.6, 12.4, 12.4, MAT["brick"], top_rect=MAT["dark_roof"])
        b.box( 0.0, 1.6, 16.58, 5.4, 4.2, 2.3, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
        return b

    # Grounded urban sidewalk corridor plinth (-0.30m to 0.18m)
    b.box(0.0, 0.0, -0.30, 22.6, 14.8, 0.48, MAT["granite_dark"], top_rect=MAT["paving"])
    # Streetscape planters along front sidewalk (-Y)
    for px in (-8.4, -2.6, 2.6, 8.4):
        b.box(px, -6.75, 0.18, 2.2, 0.95, 0.45, MAT["granite_dark"])
        b.box(px, -6.75, 0.63, 1.9, 0.68, 0.42, MAT["hedge"])

    # LEVEL 1: Tall Commercial Retail Podium (0.18m to 4.60m)
    b.box(0.0, 0.45, 0.18, 21.4, 12.4, 4.22, MAT["granite_dark"])
    # Heavy concrete transfer slab cornice band between retail podium & timber apartments
    b.box(0.0, 0.45, 4.40, 21.8, 12.8, 0.32, MAT["cornice"])
    # 5 double-height street-facing retail bays (-Y = -5.75)
    for idx, bx in enumerate((-8.2, -4.1, 0.0, 4.1, 8.2)):
        b.box(bx, -5.78, 0.35, 3.25, 0.16, 3.75, MAT["dark_metal"])
        b.box(bx, -5.82, 0.45, 3.00, 0.10, 3.55, MAT["glass_dark"] if idx == 2 else MAT["glass_light"])
        b.box(bx, -5.86, 2.85, 3.05, 0.10, 0.12, MAT["dark_metal"])
        if idx in (0, 2, 4):
            # Cantilevered steel-and-wood retail/lobby canopy
            b.box(bx, -6.45, 3.55, 3.55, 1.35, 0.16, MAT["dark_metal"])
            b.box(bx, -6.45, 3.47, 3.35, 1.20, 0.08, MAT["wood_ochre"])

    # LEVELS 2-5: 4 Articulated Residential Stories (4.72m to 16.72m, 3.0m per floor)
    # Left contemporary corner accent bay (cont_blue, rising to 17.6m)
    b.box(-8.0, 0.25, 4.72, 5.6, 12.6, 12.90, MAT["cont_blue"], top_rect=MAT["dark_roof"])
    # Center slightly recessed apartment block (sand_plaster + white_clad accent)
    b.box( 0.0, 0.85, 4.72, 10.6, 11.2, 12.00, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    b.box( 0.0, -4.78, 4.72, 3.4, 0.36, 12.00, MAT["white_clad"])
    # Right warm brick apartment wing (rising to 17.1m)
    b.box( 7.9, 0.40, 4.72, 5.6, 12.3, 12.38, MAT["brick"], top_rect=MAT["dark_roof"])

    # Horizontal floor-line slab trims & parapet coping
    for fz in (7.72, 10.72, 13.72):
        b.box(0.0, -4.82, fz, 10.6, 0.18, 0.18, MAT["cornice"])
    b.box(-8.0, 0.25, 17.62, 5.8, 12.8, 0.36, MAT["dark_metal"], top_rect=MAT["cornice"])
    b.box( 0.0, 0.85, 16.72, 10.6, 11.4, 0.42, MAT["sand_plaster"], top_rect=MAT["cornice"])
    b.box( 7.9, 0.40, 17.10, 5.8, 12.5, 0.36, MAT["brick"], top_rect=MAT["cornice"])

    # Front apartment windows & projecting balconies across Levels 2-5
    floor_zs = [5.30, 8.30, 11.30, 14.30]
    for fz in floor_zs:
        # Left blue corner wing windows
        b.window_row_compact([-9.3, -6.7], -6.05, fz, 1.55, 1.85, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])
        # Center bay sliding balcony doors + recessed center window
        b.window_row_compact([-3.4, 3.4], -4.75, fz - 0.35, 2.05, 2.25, 0.14, "-Y", MAT["dark_metal"], MAT["glass_light"])
        b.window_row_compact([0.0], -4.96, fz, 1.85, 1.85, 0.14, "-Y", MAT["dark_metal"], MAT["glass_light"])
        # Right brick wing windows
        b.window_row_compact([6.6, 9.2], -5.75, fz, 1.55, 1.85, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])

        # Projecting balconies on center-left & center-right bays + alternating wing balconies
        for bx in (-3.4, 3.4):
            b.box(bx, -5.50, fz - 0.56, 2.90, 1.50, 0.18, MAT["limestone"])
            # Guardrail frame + translucent-look dark glass/metal rail panel
            b.box(bx, -6.20, fz - 0.38, 2.90, 0.08, 0.96, MAT["dark_metal"])
            b.box(bx - 1.41, -5.50, fz - 0.38, 0.08, 1.42, 0.96, MAT["dark_metal"])
            b.box(bx + 1.41, -5.50, fz - 0.38, 0.08, 1.42, 0.96, MAT["dark_metal"])
        # Side & rear residential windows
        b.window_row_side_compact(-10.80, [-3.0, 0.5, 4.0], fz, 1.55, 1.75, 0.14, "-X", MAT["dark_metal"], MAT["glass_light"])
        b.window_row_side_compact( 10.70, [-3.0, 0.5, 4.0], fz, 1.55, 1.75, 0.14, "+X", MAT["dark_metal"], MAT["glass_light"])
        b.window_row_compact([-8.0, -3.4, 0.0, 3.4, 8.0], 6.45, fz, 1.65, 1.75, 0.14, "+Y", MAT["dark_metal"], MAT["glass_light"])

    # Rooftop mechanical/elevator penthouse, rooftop amenity pergola & solar panels
    b.box(0.0, 1.8, 16.72, 5.6, 4.2, 2.35, MAT["concrete_stain"], top_rect=MAT["dark_metal"])
    b.box(-0.0, -0.32, 17.50, 3.2, 0.12, 1.05, MAT["galv_rivet"])
    # Rooftop HVAC units on right wing
    for hy in (-1.8, 1.8):
        b.box(7.9, hy, 17.10, 2.2, 1.8, 1.05, MAT["galv_rivet"], top_rect=MAT["light_metal"])
    # Rooftop amenity timber pergola & solar array on left wing
    for px in (-9.6, -6.4):
        for py in (-2.4, 0.8):
            b.box(px, py, 17.62, 0.22, 0.22, 2.15, MAT["wood_brown"])
    b.box(-8.0, -0.8, 19.77, 3.8, 3.6, 0.18, MAT["wood_ochre"])
    b.box(-8.0, 3.6, 17.95, 3.8, 2.2, 0.14, MAT["solar"], rot_x=0.22)
    return b


# =============================================================================
# 6. na_drivein_diner - Mid-Century Commercial Corner Diner / Gas Canopy
# =============================================================================
def build_na_drivein_diner(far=False):
    b = ArchBuilder("na_drivein_diner_far" if far else "na_drivein_diner")
    if far:
        b.box(0.0, 0.0, -0.30, 20.6, 15.8, 0.46, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        b.box(-4.2, 2.2, 0.16, 10.2, 8.2, 3.7, MAT["white_clad"], top_rect=MAT["dark_roof"])
        b.box(-4.2, 1.8, 3.86, 12.0, 10.0, 0.65, MAT["red_accent"], top_rect=MAT["dark_roof"])
        b.box( 4.6, -1.6, 4.75, 9.2, 7.6, 0.65, MAT["red_accent"], top_rect=MAT["white_clad"], rot_x=-0.10)
        b.box( 4.6, -3.4, 0.16, 0.6, 0.6, 4.7, MAT["steel"])
        b.box( 4.6,  0.2, 0.16, 0.6, 0.6, 4.9, MAT["steel"])
        b.box( 4.6, -1.6, 0.16, 1.4, 5.2, 1.4, MAT["white_clad"])
        b.box(-8.4, -6.0, 0.16, 0.9, 0.4, 9.5, MAT["red_accent"])
        return b

    # Grounded corner drive-in asphalt lot (-0.30m to 0.16m)
    b.box(0.0, 0.0, -0.30, 20.8, 16.0, 0.46, MAT["granite_dark"], top_rect=MAT["asphalt"])
    # Raised concrete apron sidewalk around diner pavilion
    b.box(-4.2, 2.2, 0.16, 11.8, 9.8, 0.16, MAT["concrete_stain"], top_rect=MAT["paving"])
    # Corner retro planter bed near pylon sign
    b.box(-8.0, -5.6, 0.16, 3.4, 2.2, 0.48, MAT["brick"])
    b.box(-8.0, -5.6, 0.64, 3.0, 1.8, 0.38, MAT["hedge"])

    # Streamlined Mid-Century Diner Pavilion (x=-4.2, y=2.2, z=0.32..3.92)
    b.box(-4.2, 2.2, 0.32, 10.0, 8.0, 1.15, MAT["white_clad"])
    # Horizontal stainless/chrome mid-century belt trim strips
    b.box(-4.2, 2.2, 0.90, 10.12, 8.12, 0.14, MAT["light_metal"])
    b.box(-4.2, 2.2, 1.45, 10.14, 8.14, 0.12, MAT["red_accent"])
    # Upper dining pavilion wall core + panoramic corner glass curtain windows
    b.box(-4.2, 2.4, 1.57, 9.8, 7.6, 2.35, MAT["light_metal"], top_rect=MAT["dark_roof"])
    # Wide front (-Y) panoramic diner glass bay + right (+X) drive-in view window
    b.box(-5.2, -1.52, 1.62, 6.8, 0.14, 2.15, MAT["glass_light"])
    for mx in (-8.4, -6.8, -5.2, -3.6, -2.0):
        b.box(mx, -1.56, 1.62, 0.10, 0.16, 2.15, MAT["steel"])
    # Corner recessed glazed diner entry vestibule (x=-0.4, y=-1.5)
    b.box(-0.4, -1.54, 0.32, 1.85, 0.22, 2.75, MAT["bronze"])
    b.box(-0.4, -1.62, 0.42, 1.48, 0.10, 2.45, MAT["glass_dark"])
    # Side panoramic glass along +X facing fuel/drive-in canopy
    b.box(0.74, 1.2, 1.62, 0.14, 4.8, 2.15, MAT["glass_light"])
    for my in (-1.0, 0.4, 1.8, 3.2):
        b.box(0.78, my, 1.62, 0.16, 0.10, 2.15, MAT["steel"])
    # Rear kitchen service door & stainless exhaust hood
    b.box(-6.8, 6.24, 0.32, 1.25, 0.14, 2.15, MAT["galv_rivet"])
    b.box(-5.4, 4.4, 4.45, 2.2, 1.8, 1.05, MAT["galv_rivet"], top_rect=MAT["light_metal"])

    # Bold cantilevered Mid-Century Wing Roof over diner pavilion
    b.box(-4.2, 1.75, 3.88, 12.2, 10.2, 0.18, MAT["white_clad"])
    b.box(-4.2, 1.75, 4.06, 12.3, 10.3, 0.38, MAT["red_accent"], top_rect=MAT["dark_roof"])
    b.box(-4.2, 1.75, 4.44, 12.4, 10.4, 0.12, MAT["light_metal"], top_rect=MAT["dark_roof"])
    # Rooftop retro diner marquee sign box & angled mid-century fin
    b.box(-4.2, -2.85, 4.56, 6.6, 0.42, 1.15, MAT["red_accent"])
    b.box(-4.2, -3.08, 4.78, 5.4, 0.10, 0.68, MAT["white_clad"])
    b.box(-0.5, -2.2, 4.56, 0.24, 3.6, 1.65, MAT["cont_blue"], rot_x=-0.18)

    # Googie-Style Cantilevered Drive-In / Gas Canopy (right-front, x=4.6, y=-1.6)
    # Tilted dramatic wing canopy roof (sweeping upward toward street -Y)
    b.box(4.6, -1.6, 4.72, 9.2, 7.6, 0.18, MAT["white_clad"], rot_x=-0.11)
    b.box(4.6, -1.6, 4.90, 9.3, 7.7, 0.36, MAT["red_accent"], top_rect=MAT["dark_roof"], rot_x=-0.11)
    b.box(4.6, -1.6, 5.26, 9.4, 7.8, 0.10, MAT["light_metal"], top_rect=MAT["dark_roof"], rot_x=-0.11)
    # Twin angled V-strut steel canopy support pylons
    for py in (-3.2, 0.0):
        b.box(4.6, py, 0.16, 0.65, 0.75, 0.85, MAT["concrete_stain"])
        b.box(4.6, py - 0.18, 0.95, 0.28, 0.28, 4.10, MAT["steel"], rot_x=-0.12)
        b.box(4.6, py + 0.18, 0.95, 0.28, 0.28, 4.10, MAT["steel"], rot_x= 0.12)

    # Two raised service / fuel pump islands under the canopy (x=2.4 and x=6.8)
    for ix in (2.4, 6.8):
        b.box(ix, -1.6, 0.16, 1.35, 5.2, 0.22, MAT["paving"])
        # 2 retro-modern fuel dispensers per island
        for dy in (-2.9, -0.3):
            b.box(ix, dy, 0.38, 0.72, 0.92, 1.58, MAT["white_clad"], top_rect=MAT["red_accent"])
            b.box(ix, dy, 1.15, 0.76, 0.68, 0.45, MAT["glass_dark"])
            b.box(ix, dy, 1.96, 0.78, 0.98, 0.22, MAT["red_accent"])
        # Island end safety bollards
        b.cylinder(ix, -4.05, 0.38, 0.10, 0.10, 0.88, 8, MAT["hazard"])
        b.cylinder(ix,  0.85, 0.38, 0.10, 0.10, 0.88, 8, MAT["hazard"])

    # Drive-in carhop menu speaker posts along far right edge
    for sy in (3.0, 5.2):
        b.cylinder(8.2, sy, 0.16, 0.08, 0.08, 1.35, 6, MAT["steel"])
        b.box(8.2, sy, 1.25, 0.22, 0.75, 0.58, MAT["cont_blue"])

    # Iconic Tall Mid-Century Corner Pylon Sign (x=-8.4, y=-6.0, height 9.8m)
    b.box(-8.4, -6.0, 0.16, 0.95, 0.95, 0.75, MAT["brick"], top_rect=MAT["cornice"])
    b.box(-8.65, -6.0, 0.91, 0.18, 0.18, 8.65, MAT["steel"])
    b.box(-8.15, -6.0, 0.91, 0.18, 0.18, 8.25, MAT["steel"])
    # Stacked geometric Googie sign cabinets
    b.box(-8.4, -6.0, 4.30, 2.35, 0.44, 1.15, MAT["white_clad"])
    b.box(-8.4, -6.0, 5.75, 2.85, 0.48, 1.45, MAT["red_accent"])
    b.box(-8.4, -6.0, 7.50, 2.25, 0.44, 1.10, MAT["cont_blue"])
    # Angled boomerang fin topper
    b.box(-8.2, -6.0, 8.75, 2.65, 0.20, 0.72, MAT["red_accent"], rot_y=-0.22)
    return b


BUILDERS = [
    ("na_suburban_craftsman", build_na_suburban_craftsman),
    ("na_row_townhomes", build_na_row_townhomes),
    ("na_strip_plaza", build_na_strip_plaza),
    ("na_supermarket", build_na_supermarket),
    ("na_midrise_corridor", build_na_midrise_corridor),
    ("na_drivein_diner", build_na_drivein_diner),
]


def main():
    argv = sys.argv
    if "--" in argv:
        args = argv[argv.index("--") + 1:]
        out_dir = args[0]
        stats_path = args[1] if len(args) > 1 else os.path.join(os.path.dirname(os.path.dirname(out_dir)), "mesh_stats.json")
    else:
        out_dir = os.getcwd()
        stats_path = os.path.join(out_dir, "mesh_stats.json")

    os.makedirs(out_dir, exist_ok=True)
    report = []

    for name, fn in BUILDERS:
        lod0_path = os.path.join(out_dir, f"{name}.fbx")
        lod1_path = os.path.join(out_dir, f"{name}_far.fbx")

        s0 = fn(far=False).finish_and_export(lod0_path)
        s1 = fn(far=True).finish_and_export(lod1_path)
        assert s1["triangles"] <= 150, f"{name}_far exceeds 150 tris: {s1['triangles']}"

        report.append({"item": name, "lod0": s0, "lod1": s1})
        print(
            f"[OK] {name}: LOD0={s0['triangles']} tris ({s0['bounds_m']['width_x']}x"
            f"{s0['bounds_m']['depth_y']}x{s0['bounds_m']['height_z']}m), "
            f"LOD1={s1['triangles']} tris"
        )

    os.makedirs(os.path.dirname(stats_path), exist_ok=True)
    with open(stats_path, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(f"ALL_6_NA_PROPS_EXPORTED -> {stats_path}")


if __name__ == "__main__":
    main()
