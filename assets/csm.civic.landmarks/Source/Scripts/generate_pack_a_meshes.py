"""
Blender 5.3 Procedural Mesh Generator for Mod 7 Pack A
(CSM: World Styles & Civic Variety - Pack A: Civic, Statecraft & Defense Landmarks)

Author: KooshaPari
License: CC0-1.0 Universal (100% clean-room original procedural geometry)

Conventions (Citystate Metropolis Docs/Blender.md & Skills/citystate-props):
  - Metric units (1 Blender unit = 1 metre)
  - +Z up, front facing -Y, +X right when facing front
  - World origin (0, 0, 0) = center of base at ground level (plinth skirt down to -0.30 m)
  - Single UVMap mapped strictly to verified opaque regions of CSM's shared Prop_0 8x8 atlas
  - Outward-facing normals, manifold closed primitives, zero loose geometry
  - Binary FBX exported via default bpy.ops.export_scene.fbx(filepath=...)
  - Each landmark has LOD0 (<name>.fbx) + LOD1 (<name>_far.fbx, <= 150 triangles)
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


# Verified opaque (minA=255) Prop_0 atlas sub-regions
MAT = {
    "limestone": atlas_rect(7, 4),                            # warm neutral concrete/limestone
    "cornice": atlas_rect(2, 5),                              # stone cornice & moulding
    "paving": atlas_rect(3, 5),                               # civic plaza stone paving
    "sand_plaster": atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95), # warm sand plaster (top half)
    "granite_dark": atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95), # dark concrete/granite blocks
    "concrete_stain": atlas_rect(5, 4),                       # heavy weathered concrete
    "glass_light": atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),  # blue-grey framed glass
    "glass_dark": atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),   # deep dark framed glass
    "terracotta": atlas_rect(5, 0),                           # terracotta roof tiles
    "dark_roof": atlas_rect(1, 1),                            # dark grey standing seam
    "white_clad": atlas_rect(0, 1),                           # white corrugated cladding
    "light_metal": atlas_rect(1, 5),                          # light metal trim sheet
    "dark_metal": atlas_rect(0, 5),                           # dark metal trim sheet
    "steel": atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),        # solid steel strip (right half)
    "galv_rivet": atlas_rect(4, 3),                           # galvanised riveted steel
    "bronze": atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),       # bronze architectural trim/doors
    "solar": atlas_rect(6, 1, 0.05, 0.95, 0.55, 0.95),        # solar photovoltaic cells
    "tank_steel": atlas_rect(6, 1, 0.05, 0.95, 0.05, 0.45),   # welded tank shell
    "asphalt": atlas_rect(6, 3),                              # dark asphalt tarmac
    "wood_ochre": atlas_rect(1, 0),                           # ochre wood planks
    "wood_brown": atlas_rect(2, 0),                           # brown timber slats
    "wood_red": atlas_rect(3, 0),                             # red-brown timber
    "brick": atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),        # dark masonry/brick top
    "cont_red": atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),     # rust-red shipping container
    "cont_olive": atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),   # olive green container / military drab
    "cont_blue": atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),    # maritime blue container
    "red_accent": atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),   # crimson medical / warning red
    "bin_green": atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),    # green recycling bin
    "bin_blue": atlas_rect(1, 2, 0.55, 0.95, 0.05, 0.45),     # blue recycling bin
    "hazard": atlas_rect(4, 6, 0.05, 0.45, 0.55, 0.95),       # hazard warning strip
    "hedge": atlas_rect(4, 7),                                # solid civic hedge greenery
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
        # Build orthonormal tangent frame aligned with world Z where possible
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
        # Recalc outward normals for this closed shell
        bmesh.ops.recalc_face_normals(self.bm, faces=[f for f, _ in created])
        for f, r in created:
            f.normal_update()
            self._map_face_uv(f, r)
        return created

    def box(self, cx, cy, z0, sx, sy, sz, rect, top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0):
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
        """Triangular gable prism with triangles facing -Y and +Y (temple pediment)."""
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
        """Gable prism running along X with ridge along X (market hall / warehouse roof)."""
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
        """Rectangular frustum (hip roof, tapered tower, stepped pedestal)."""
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
        faces = []
        faces.append(tuple(range(segs - 1, -1, -1)))          # bottom cap
        faces.append(tuple(range(segs, 2 * segs)))            # top cap
        for i in range(segs):
            j = (i + 1) % segs
            faces.append((i, j, segs + j, segs + i))
        frects = {1: top_rect} if top_rect else None
        return self._add_poly_mesh(pts, faces, rect, frects)

    def dome(self, cx, cy, z0, radius, height, segs, rings, rect):
        """Closed hemispherical / elliptical dome with flat base cap."""
        pts = []
        # ring 0..rings-1 from base up; apex at last point
        for r in range(rings):
            phi = (math.pi * 0.5) * (r / float(rings))
            rr = radius * math.cos(phi)
            zz = z0 + height * math.sin(phi)
            for s in range(segs):
                a = 2.0 * math.pi * s / segs
                pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a), zz))
        apex_idx = len(pts)
        pts.append((cx, cy, z0 + height))

        faces = []
        # base cap
        faces.append(tuple(range(segs - 1, -1, -1)))
        for r in range(rings - 1):
            base0 = r * segs
            base1 = (r + 1) * segs
            for s in range(segs):
                sn = (s + 1) % segs
                faces.append((base0 + s, base0 + sn, base1 + sn, base1 + s))
        top_base = (rings - 1) * segs
        for s in range(segs):
            sn = (s + 1) % segs
            faces.append((top_base + s, top_base + sn, apex_idx))
        return self._add_poly_mesh(pts, faces, rect)

    def stairs(self, cx, y_front, z0, width, depth, height, steps, rect):
        """Stepped monument staircase rising from -Y (y_front) toward +Y (y_front + depth)."""
        step_d = depth / steps
        step_h = height / steps
        for i in range(steps):
            # Solid stepped terrace block from step i back to y_front + depth
            d_rem = depth - i * step_d
            y_c = y_front + i * step_d + d_rem * 0.5
            self.box(cx, y_c, z0 + i * step_h, width, d_rem, step_h, rect)

    def window_row(self, xs, y_wall, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Add recessed architectural windows along X on a wall facing -Y or +Y."""
        sign = -1.0 if facing == "-Y" else 1.0
        for x in xs:
            # Frame surround protruding slightly
            self.box(x, y_wall + sign * (frame_d * 0.35), z0 - 0.12, w + 0.28, frame_d, 0.14, frame_rect)
            self.box(x, y_wall + sign * (frame_d * 0.35), z0 + h, w + 0.28, frame_d, 0.14, frame_rect)
            self.box(x - w * 0.5 - 0.07, y_wall + sign * (frame_d * 0.35), z0, 0.14, frame_d, h, frame_rect)
            self.box(x + w * 0.5 + 0.07, y_wall + sign * (frame_d * 0.35), z0, 0.14, frame_d, h, frame_rect)
            # Glass pane slightly proud of wall surface inside frame
            self.box(x, y_wall + sign * (frame_d * 0.15), z0, w, 0.08, h, glass_rect)

    def window_row_side(self, x_wall, ys, z0, w, h, frame_d, facing, frame_rect, glass_rect):
        """Add recessed architectural windows along Y on a wall facing -X or +X."""
        sign = -1.0 if facing == "-X" else 1.0
        for y in ys:
            self.box(x_wall + sign * (frame_d * 0.35), y, z0 - 0.12, frame_d, w + 0.28, 0.14, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y, z0 + h, frame_d, w + 0.28, 0.14, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y - w * 0.5 - 0.07, z0, frame_d, 0.14, h, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.35), y + w * 0.5 + 0.07, z0, frame_d, 0.14, h, frame_rect)
            self.box(x_wall + sign * (frame_d * 0.15), y, z0, 0.08, w, h, glass_rect)

    def finish_and_export(self, fbx_path: str):
        """Convert bmesh to Blender object in an empty scene, export default Binary FBX, return stats."""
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

        # Compute triangulated stats & bounds
        mesh.calc_loop_triangles()
        tris = len(mesh.loop_triangles)
        verts = len(mesh.vertices)
        xs = [v.co.x for v in mesh.vertices]
        ys = [v.co.y for v in mesh.vertices]
        zs = [v.co.z for v in mesh.vertices]

        # Sanity checks
        assert tris > 0 and verts > 0, f"{self.name}: empty mesh"
        assert len(mesh.uv_layers) == 1, f"{self.name}: expected 1 UV map, got {len(mesh.uv_layers)}"
        uv_data = mesh.uv_layers[0].data
        for d in uv_data:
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
# 1. civic_city_hall - Neoclassical City Hall / Parliament Monument
# =============================================================================
def build_civic_city_hall(far=False):
    b = ArchBuilder("civic_city_hall_far" if far else "civic_city_hall")
    if far:
        b.box(0, 0, -0.30, 22.0, 15.0, 1.80, MAT["paving"])
        b.box(0, 0.8, 1.50, 20.4, 12.2, 8.8, MAT["limestone"], top_rect=MAT["dark_roof"])
        b.box(0, -5.8, 1.50, 10.6, 2.2, 8.2, MAT["sand_plaster"])
        b.gable_y(0, -5.8, 9.7, 11.2, 2.6, 2.4, MAT["cornice"], MAT["dark_roof"])
        b.cylinder(0, 0.8, 10.3, 4.4, 4.4, 2.6, 8, MAT["limestone"])
        b.dome(0, 0.8, 12.9, 4.2, 4.8, 8, 2, MAT["dark_roof"])
        b.cylinder(0, 0.8, 17.7, 0.9, 0.2, 2.8, 6, MAT["cornice"])
        return b

    # Stepped granite & stone monumental plinth (-0.30 to 1.50m)
    b.box(0, 0.4, -0.30, 22.4, 15.6, 1.80, MAT["granite_dark"], top_rect=MAT["paving"])
    b.stairs(0, -8.6, 0.0, 11.2, 2.4, 1.50, 5, MAT["paving"])
    # Cheek walls flanking stairs + civic hedge planters
    for sx in (-6.1, 6.1):
        b.box(sx, -7.4, -0.30, 1.0, 2.5, 1.95, MAT["cornice"])
    for sx in (-9.0, 9.0):
        b.box(sx, -7.2, -0.30, 3.6, 2.0, 0.95, MAT["cornice"])
        b.box(sx, -7.2, 0.65, 3.1, 1.5, 0.55, MAT["hedge"])

    # Main neoclassical hall body + wings
    b.box(0, 1.2, 1.50, 20.6, 11.8, 8.6, MAT["sand_plaster"], top_rect=MAT["dark_roof"])
    # Lower rusticated base band
    b.box(0, 1.2, 1.50, 21.0, 12.2, 2.0, MAT["limestone"])
    # Upper entablature cornice & roof parapet
    b.box(0, 1.2, 9.9, 21.4, 12.6, 0.65, MAT["cornice"])
    b.box(0, 1.2, 10.55, 20.8, 12.0, 0.65, MAT["limestone"], top_rect=MAT["dark_roof"])

    # Front classical portico (-Y): 6 octagonal columns + bases + capitals + pediment
    col_xs = [-5.0, -3.0, -1.0, 1.0, 3.0, 5.0]
    for cx in col_xs:
        b.box(cx, -5.8, 1.50, 0.92, 0.92, 0.45, MAT["cornice"])
        b.cylinder(cx, -5.8, 1.95, 0.36, 0.31, 6.9, 8, MAT["limestone"])
        b.box(cx, -5.8, 8.85, 0.96, 0.96, 0.40, MAT["cornice"])
    # Portico architrave & triangular pediment
    b.box(0, -5.4, 9.25, 11.6, 2.6, 0.90, MAT["cornice"])
    b.gable_y(0, -5.4, 10.15, 12.0, 2.8, 2.55, MAT["limestone"], MAT["dark_roof"])
    # Recessed monumental entry doors
    b.box(0, -4.75, 1.50, 4.2, 0.45, 4.2, MAT["bronze"])
    b.box(0, -4.85, 5.70, 4.6, 0.55, 0.35, MAT["cornice"])

    # Wing pilasters & tall framed windows (front, back, sides)
    for px in (-9.6, -7.2, 7.2, 9.6):
        b.box(px, -4.75, 1.50, 0.55, 0.35, 8.4, MAT["limestone"])
    b.window_row([-8.4, 8.4], -4.72, 2.8, 1.35, 2.4, 0.25, "-Y", MAT["cornice"], MAT["glass_dark"])
    b.window_row([-8.4, 8.4], -4.72, 6.2, 1.35, 2.4, 0.25, "-Y", MAT["cornice"], MAT["glass_light"])
    b.window_row([-7.5, -4.5, -1.5, 1.5, 4.5, 7.5], 7.12, 3.2, 1.45, 4.6, 0.22, "+Y", MAT["cornice"], MAT["glass_light"])
    b.window_row_side(-10.32, [-2.0, 1.2, 4.4], 3.2, 1.5, 4.6, 0.22, "-X", MAT["cornice"], MAT["glass_light"])
    b.window_row_side( 10.32, [-2.0, 1.2, 4.4], 3.2, 1.5, 4.6, 0.22, "+X", MAT["cornice"], MAT["glass_light"])

    # Central neoclassical drum, peristyle columns, ribbed dome & lantern spire
    b.box(0, 1.0, 10.55, 9.8, 9.8, 1.0, MAT["limestone"])
    b.cylinder(0, 1.0, 11.55, 4.45, 4.45, 2.75, 16, MAT["sand_plaster"])
    b.cylinder(0, 1.0, 14.30, 4.68, 4.68, 0.45, 16, MAT["cornice"])
    # 8 drum pilasters
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
        b.cylinder(4.55 * math.cos(a), 1.0 + 4.55 * math.sin(a), 11.55, 0.22, 0.20, 2.75, 6, MAT["limestone"])
    # Dome + cupola lantern + flagpole spire
    b.dome(0, 1.0, 14.75, 4.25, 4.15, 16, 4, MAT["dark_roof"])
    b.cylinder(0, 1.0, 18.75, 1.05, 1.05, 1.45, 8, MAT["limestone"])
    b.dome(0, 1.0, 20.20, 1.10, 0.75, 8, 2, MAT["bronze"])
    b.cylinder(0, 1.0, 20.90, 0.08, 0.05, 1.80, 6, MAT["steel"])
    return b


# =============================================================================
# 2. civic_courthouse - Municipal Courthouse & Justice Hall
# =============================================================================
def build_civic_courthouse(far=False):
    b = ArchBuilder("civic_courthouse_far" if far else "civic_courthouse")
    if far:
        b.box(0, 0, -0.30, 18.4, 14.0, 1.50, MAT["paving"])
        b.box(0, 0.8, 1.20, 17.2, 11.4, 8.2, MAT["limestone"], top_rect=MAT["terracotta"])
        b.box(0, -5.2, 1.20, 8.4, 2.0, 7.6, MAT["sand_plaster"])
        b.gable_y(0, -5.2, 8.8, 9.0, 2.4, 2.2, MAT["cornice"], MAT["terracotta"])
        b.hip_frustum(0, 0.8, 9.4, 17.6, 11.8, 12.0, 5.0, 2.8, MAT["terracotta"])
        return b

    # Broad stepped terrace plinth (-0.30 to 1.20m)
    b.box(0, 0.3, -0.30, 18.4, 14.2, 1.50, MAT["granite_dark"], top_rect=MAT["paving"])
    b.stairs(0, -7.8, 0.0, 8.6, 2.0, 1.20, 4, MAT["paving"])
    for sx in (-4.8, 4.8):
        b.box(sx, -6.8, -0.30, 0.9, 2.1, 1.65, MAT["cornice"])
    for sx in (-7.2, 7.2):
        b.box(sx, -6.6, -0.30, 3.2, 1.8, 0.85, MAT["cornice"])
        b.box(sx, -6.6, 0.55, 2.7, 1.3, 0.50, MAT["hedge"])

    # Main Justice Hall body
    b.box(0, 1.0, 1.20, 17.2, 11.2, 8.0, MAT["limestone"])
    b.box(0, 1.0, 1.20, 17.6, 11.6, 1.6, MAT["brick"])
    b.box(0, 1.0, 9.0, 17.8, 11.8, 0.55, MAT["cornice"])

    # Four monumental portico columns + pediment (-Y)
    for cx in (-3.3, -1.1, 1.1, 3.3):
        b.box(cx, -5.4, 1.20, 0.88, 0.88, 0.40, MAT["cornice"])
        b.cylinder(cx, -5.4, 1.60, 0.34, 0.30, 6.4, 8, MAT["sand_plaster"])
        b.box(cx, -5.4, 8.0, 0.92, 0.92, 0.38, MAT["cornice"])
    b.box(0, -5.0, 8.38, 8.6, 2.4, 0.78, MAT["cornice"])
    b.gable_y(0, -5.0, 9.16, 9.0, 2.6, 2.35, MAT["sand_plaster"], MAT["terracotta"])

    # Recessed bronze doors + justice transom
    b.box(0, -4.62, 1.20, 3.4, 0.40, 3.8, MAT["bronze"])
    b.box(0, -4.65, 5.15, 3.4, 0.30, 1.5, MAT["glass_dark"])

    # Symmetrical courtroom wing windows
    b.window_row([-6.8, -5.0, 5.0, 6.8], -4.62, 3.2, 1.15, 4.4, 0.22, "-Y", MAT["cornice"], MAT["glass_dark"])
    b.window_row([-6.0, -3.0, 0.0, 3.0, 6.0], 6.62, 3.2, 1.4, 4.4, 0.22, "+Y", MAT["cornice"], MAT["glass_light"])
    b.window_row_side(-8.62, [-2.0, 1.0, 4.0], 3.2, 1.4, 4.4, 0.22, "-X", MAT["cornice"], MAT["glass_light"])
    b.window_row_side( 8.62, [-2.0, 1.0, 4.0], 3.2, 1.4, 4.4, 0.22, "+X", MAT["cornice"], MAT["glass_light"])

    # Hipped terracotta roof + central clerestory lantern skylight
    b.hip_frustum(0, 1.0, 9.55, 17.6, 11.6, 11.4, 5.2, 2.6, MAT["terracotta"], top_rect=MAT["dark_roof"])
    b.box(0, 1.0, 12.15, 7.2, 3.4, 1.15, MAT["cornice"])
    b.window_row([-2.2, 0.0, 2.2], -0.72, 12.30, 1.4, 0.80, 0.14, "-Y", MAT["steel"], MAT["glass_light"])
    b.window_row([-2.2, 0.0, 2.2],  2.72, 12.30, 1.4, 0.80, 0.14, "+Y", MAT["steel"], MAT["glass_light"])
    b.hip_frustum(0, 1.0, 13.30, 7.6, 3.8, 5.0, 1.2, 1.10, MAT["dark_roof"])
    return b


# =============================================================================
# 3. civic_central_bank - Central Bank & Reserve Vault Facade
# =============================================================================
def build_civic_central_bank(far=False):
    b = ArchBuilder("civic_central_bank_far" if far else "civic_central_bank")
    if far:
        b.box(0, 0, -0.30, 18.4, 15.0, 2.0, MAT["granite_dark"])
        b.box(0, 0.3, 1.70, 17.6, 13.8, 10.6, MAT["limestone"], top_rect=MAT["dark_roof"])
        b.box(0, 0.8, 12.30, 11.2, 9.2, 3.6, MAT["granite_dark"], top_rect=MAT["dark_roof"])
        return b

    # Heavy fortified granite plinth (-0.30 to 1.80m)
    b.box(0, 0.2, -0.30, 18.6, 15.2, 2.10, MAT["granite_dark"], top_rect=MAT["paving"])
    b.stairs(0, -8.2, 0.0, 6.2, 1.6, 1.80, 5, MAT["paving"])
    # Security stone bollards along front apron
    for bx in (-7.5, -5.5, -3.5, 3.5, 5.5, 7.5):
        b.cylinder(bx, -8.2, -0.25, 0.24, 0.22, 1.15, 6, MAT["steel"])

    # Main monumental reserve hall (neoclassical-modernist limestone fortress)
    b.box(0, 0.5, 1.80, 17.4, 13.4, 10.2, MAT["limestone"], top_rect=MAT["dark_roof"])
    # Corner fortified stone pylons
    for sx in (-7.9, 7.9):
        for sy in (-5.6, 6.6):
            b.box(sx, sy, 1.80, 2.2, 2.0, 10.5, MAT["cornice"])

    # Deep vertical front limestone fins / colonnade piers (-Y)
    for px in (-5.4, -3.6, -1.8, 1.8, 3.6, 5.4):
        b.box(px, -6.35, 1.80, 0.72, 1.05, 9.6, MAT["cornice"])
    # Recessed dark glass curtainwall behind colonnade
    b.box(0, -6.10, 2.6, 13.0, 0.25, 8.2, MAT["glass_dark"])
    # Monumental central bronze/steel vault-portal frame
    b.box(0, -6.45, 1.80, 3.4, 0.90, 5.4, MAT["dark_metal"])
    b.box(0, -6.60, 1.80, 2.4, 0.75, 4.4, MAT["bronze"])
    b.box(0, -6.65, 6.9, 4.2, 0.70, 0.55, MAT["cornice"])

    # Heavy dentil cornice & attic parapet
    b.box(0, 0.5, 11.75, 18.2, 14.2, 0.75, MAT["cornice"])
    b.box(0, 0.5, 12.50, 17.6, 13.6, 0.65, MAT["limestone"], top_rect=MAT["dark_roof"])

    # Side & rear high-security slit windows
    b.window_row_side(-8.72, [-3.0, -0.8, 1.4, 3.6], 3.4, 1.0, 6.8, 0.28, "-X", MAT["cornice"], MAT["glass_dark"])
    b.window_row_side( 8.72, [-3.0, -0.8, 1.4, 3.6], 3.4, 1.0, 6.8, 0.28, "+X", MAT["cornice"], MAT["glass_dark"])
    b.window_row([-5.2, -2.6, 0.0, 2.6, 5.2], 7.22, 3.4, 1.2, 6.8, 0.28, "+Y", MAT["cornice"], MAT["glass_dark"])

    # Set-back upper Reserve Bullion & Comms Penthouse
    b.box(0, 0.8, 13.15, 11.4, 8.6, 2.65, MAT["granite_dark"], top_rect=MAT["dark_roof"])
    b.box(0, 0.8, 15.80, 11.8, 9.0, 0.35, MAT["light_metal"])
    # Louvered mechanical units & secure comms mast
    b.box(-2.8, 1.2, 16.15, 2.6, 2.2, 1.0, MAT["galv_rivet"])
    b.box( 2.8, 1.2, 16.15, 2.6, 2.2, 1.0, MAT["galv_rivet"])
    b.cylinder(0, 2.2, 16.15, 0.14, 0.08, 2.4, 6, MAT["steel"])
    return b


# =============================================================================
# 4. civic_market_hall - Covered Farmers' Market Pavilion
# =============================================================================
def build_civic_market_hall(far=False):
    b = ArchBuilder("civic_market_hall_far" if far else "civic_market_hall")
    if far:
        b.box(0, 0, -0.30, 18.2, 12.2, 0.60, MAT["paving"])
        b.box(0, 0, 0.30, 16.4, 10.0, 3.8, MAT["wood_brown"])
        b.gable_x(0, 0, 4.10, 18.0, 11.6, 2.8, MAT["wood_ochre"], MAT["terracotta"])
        b.gable_x(0, 0, 6.60, 12.0, 3.4, 1.4, MAT["glass_light"], MAT["dark_roof"])
        return b

    # Stone-paved market square apron (-0.30 to 0.30m)
    b.box(0, 0, -0.30, 18.6, 12.6, 0.60, MAT["paving"])
    # Low brick & stone dwarf perimeter walls on ends and corners
    for sx in (-8.2, 8.2):
        b.box(sx, -3.5, 0.30, 0.45, 3.0, 1.0, MAT["brick"], top_rect=MAT["cornice"])
        b.box(sx,  3.5, 0.30, 0.45, 3.0, 1.0, MAT["brick"], top_rect=MAT["cornice"])

    # 10 Timber & steel pavilion columns (5 front, 5 back) with stone plinth bases & diagonal knee braces
    col_xs = [-8.0, -4.0, 0.0, 4.0, 8.0]
    for cx in col_xs:
        for cy in (-4.8, 4.8):
            b.box(cx, cy, 0.30, 0.65, 0.65, 0.70, MAT["granite_dark"])
            b.box(cx, cy, 1.00, 0.38, 0.38, 3.40, MAT["wood_brown"])
            # Diagonal timber knee braces toward ridge
            brace_y = cy + (0.75 if cy < 0 else -0.75)
            ang = 0.65 if cy < 0 else -0.65
            b.box(cx, brace_y, 3.35, 0.24, 1.45, 0.22, MAT["wood_brown"], rot_x=ang)
        # Overhead tie-beam spanning Y
        b.box(cx, 0.0, 4.15, 0.34, 10.2, 0.34, MAT["wood_brown"])

    # Longitudinal eave beams along X
    for cy in (-4.8, 4.8):
        b.box(0.0, cy, 4.15, 16.8, 0.36, 0.36, MAT["wood_brown"])

    # Main gabled terracotta pavilion roof + timber fascia
    b.gable_x(0.0, 0.0, 4.45, 18.4, 11.4, 2.75, MAT["wood_ochre"], MAT["terracotta"])
    # Raised continuous ridge clerestory monitor with glass skylight & standing-seam cap
    b.box(0.0, 0.0, 6.75, 13.6, 2.8, 0.95, MAT["glass_light"])
    for cx in (-6.6, -3.3, 0.0, 3.3, 6.6):
        b.box(cx, -1.42, 6.75, 0.22, 0.16, 0.95, MAT["dark_metal"])
        b.box(cx,  1.42, 6.75, 0.22, 0.16, 0.95, MAT["dark_metal"])
    b.gable_x(0.0, 0.0, 7.70, 14.2, 3.4, 0.85, MAT["dark_metal"], MAT["dark_roof"])

    # Interior farmers' market stalls (two rows of counters, striped canopies, wooden produce crates)
    stall_xs = [-5.8, -2.0, 2.0, 5.8]
    awning_mats = [MAT["red_accent"], MAT["cont_olive"], MAT["cont_blue"], MAT["wood_ochre"]]
    for i, sx in enumerate(stall_xs):
        for sy in (-2.4, 2.4):
            # Wooden stall counter
            b.box(sx, sy, 0.30, 2.8, 1.2, 0.95, MAT["wood_ochre"])
            # Produce crate stacks on counter
            b.box(sx - 0.7, sy, 1.25, 0.75, 0.65, 0.42, MAT["wood_red"])
            b.box(sx + 0.6, sy, 1.25, 0.75, 0.65, 0.38, MAT["hedge"])
            # Light metal canopy posts & tilted stall awning
            b.box(sx - 1.25, sy, 1.25, 0.09, 0.09, 1.45, MAT["steel"])
            b.box(sx + 1.25, sy, 1.25, 0.09, 0.09, 1.45, MAT["steel"])
            tilt = 0.22 if sy < 0 else -0.22
            b.box(sx, sy, 2.60, 2.95, 1.55, 0.12, awning_mats[(i + (1 if sy > 0 else 0)) % 4], rot_x=tilt)
    return b


# =============================================================================
# 5. civic_logistics_hub - Freight & Customs Distribution Depot
# =============================================================================
def build_civic_logistics_hub(far=False):
    b = ArchBuilder("civic_logistics_hub_far" if far else "civic_logistics_hub")
    if far:
        b.box(0, 0, -0.30, 22.0, 14.0, 0.55, MAT["asphalt"])
        b.box(-2.4, 1.4, 0.25, 16.0, 10.2, 7.6, MAT["white_clad"], top_rect=MAT["dark_roof"])
        b.box(-2.4, -4.6, 5.0, 15.6, 2.6, 0.45, MAT["dark_metal"])
        b.box(7.8, 1.5, 0.25, 4.8, 7.2, 5.2, MAT["cont_blue"])
        return b

    # Heavy asphalt logistics apron (-0.30 to 0.20m)
    b.box(0.0, 0.0, -0.30, 22.4, 14.4, 0.50, MAT["asphalt"])
    # Raised concrete loading dock platform along front (-Y)
    b.box(-2.6, 1.6, 0.20, 16.2, 10.8, 1.15, MAT["concrete_stain"], top_rect=MAT["limestone"])
    # Hazard-striped dock edge bumper facing -Y
    b.box(-2.6, -3.85, 0.85, 16.2, 0.25, 0.45, MAT["hazard"])

    # Main white corrugated warehouse hall
    b.box(-2.6, 2.2, 1.35, 15.8, 9.2, 6.6, MAT["white_clad"], top_rect=MAT["dark_roof"])
    # Dark steel structural roof cornice & clerestory strip
    b.box(-2.6, 2.2, 7.95, 16.2, 9.6, 0.45, MAT["dark_metal"])
    b.gable_x(-2.6, 2.2, 8.40, 16.2, 9.6, 1.35, MAT["light_metal"], MAT["dark_roof"])
    b.window_row([-7.6, -5.0, -2.4, 0.2, 2.8], -2.42, 6.4, 2.0, 1.1, 0.16, "-Y", MAT["dark_metal"], MAT["glass_light"])

    # 3 Recessed loading dock bays with roll-up doors & bumpers
    for dx in (-7.2, -2.6, 2.0):
        b.box(dx, -2.45, 1.35, 3.2, 0.28, 3.8, MAT["galv_rivet"])
        b.box(dx - 1.72, -2.55, 1.35, 0.24, 0.35, 3.9, MAT["dark_metal"])
        b.box(dx + 1.72, -2.55, 1.35, 0.24, 0.35, 3.9, MAT["dark_metal"])
        b.box(dx, -2.55, 5.15, 3.68, 0.35, 0.25, MAT["dark_metal"])

    # Cantilevered steel freight loading canopy over -Y apron
    b.box(-2.6, -4.4, 5.45, 15.8, 3.8, 0.24, MAT["dark_metal"], rot_x=0.06)
    for cx in (-9.6, -5.0, -0.4, 4.2):
        b.box(cx, -6.0, 0.20, 0.26, 0.26, 5.20, MAT["steel"])

    # Customs Control Office glass booth attached to front-right corner
    b.box(6.6, -3.2, 0.20, 3.8, 3.6, 1.15, MAT["granite_dark"])
    b.box(6.6, -3.2, 1.35, 3.6, 3.4, 2.80, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.window_row([6.6], -4.92, 2.2, 2.8, 1.5, 0.14, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row_side(8.42, [-3.2], 2.2, 2.6, 1.5, 0.14, "+X", MAT["dark_metal"], MAT["glass_light"])
    b.box(6.6, -3.2, 4.15, 4.0, 3.8, 0.28, MAT["dark_metal"])

    # Side container yard: stacked ISO intermodal shipping containers (2.44m x 6.06m x 2.59m)
    b.box(7.8, 2.8, 0.20, 2.45, 6.05, 2.55, MAT["cont_blue"])
    b.box(7.8, 2.8, 2.75, 2.45, 6.05, 2.55, MAT["cont_red"])
    b.box(10.0, 2.8, 0.20, 1.80, 5.80, 2.55, MAT["cont_olive"])
    # Wooden pallet cargo stacks near dock ramp
    for px, py in [(8.8, -1.2), (9.8, -1.2), (8.8, -2.5)]:
        b.box(px, py, 0.20, 1.1, 1.1, 0.20, MAT["wood_ochre"])
        b.box(px, py, 0.40, 0.95, 0.95, 0.85, MAT["wood_red"])
    return b


# =============================================================================
# 6. civic_clinic - Neighborhood Health & Research Clinic
# =============================================================================
def build_civic_clinic(far=False):
    b = ArchBuilder("civic_clinic_far" if far else "civic_clinic")
    if far:
        b.box(0, 0, -0.30, 16.4, 12.2, 0.65, MAT["paving"])
        b.box(0, 1.0, 0.35, 15.0, 9.2, 7.4, MAT["white_clad"], top_rect=MAT["limestone"])
        b.box(-2.8, -4.2, 3.6, 5.8, 2.6, 0.40, MAT["light_metal"])
        b.box(0, 1.2, 7.75, 7.6, 5.0, 1.6, MAT["dark_metal"])
        return b

    # Clean paved entry plaza (-0.30 to 0.35m) + gentle accessibility ramp & planters
    b.box(0.0, 0.0, -0.30, 16.6, 12.4, 0.65, MAT["paving"])
    for sx in (-6.2, 6.2):
        b.box(sx, -5.0, 0.35, 3.4, 1.4, 0.55, MAT["limestone"])
        b.box(sx, -5.0, 0.90, 3.0, 1.0, 0.45, MAT["hedge"])

    # Main 2-story clean contemporary clinic massing (lower + upper recessed articulation)
    b.box(0.0, 1.2, 0.35, 15.2, 9.0, 7.4, MAT["white_clad"], top_rect=MAT["limestone"])
    # Architectural horizontal concrete slab bands between floors & roof parapet
    b.box(0.0, 1.2, 3.85, 15.6, 9.4, 0.42, MAT["limestone"])
    b.box(0.0, 1.2, 7.55, 15.6, 9.4, 0.55, MAT["light_metal"])
    # Crisp glass entrance atrium bay (-Y center-left)
    b.box(-2.0, -3.55, 0.35, 5.4, 0.85, 7.2, MAT["light_metal"])
    b.box(-2.0, -3.98, 0.35, 4.6, 0.16, 3.4, MAT["glass_light"])
    b.box(-2.0, -3.98, 4.30, 4.6, 0.16, 2.8, MAT["glass_light"])

    # Cantilevered ambulance & patient drop-off canopy (-Y)
    b.box(-2.0, -5.0, 3.70, 6.2, 2.8, 0.32, MAT["light_metal"])
    for cx in (-4.7, 0.7):
        b.cylinder(cx, -6.0, 0.35, 0.16, 0.16, 3.35, 8, MAT["steel"])

    # Crisp red civic medical cross emblem on upper right front facade (-Y)
    b.box(4.2, -3.38, 5.05, 0.65, 0.20, 1.95, MAT["red_accent"])
    b.box(4.2, -3.38, 5.70, 1.95, 0.20, 0.65, MAT["red_accent"])

    # Broad horizontal ribbon windows on clinic wings
    b.window_row([3.2, 5.6], -3.32, 1.35, 2.0, 2.0, 0.18, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row([-6.0], -3.32, 1.35, 1.8, 2.0, 0.18, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row([-6.0], -3.32, 4.55, 1.8, 2.2, 0.18, "-Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row([-5.0, -1.7, 1.7, 5.0], 5.72, 1.4, 2.4, 2.0, 0.18, "+Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row([-5.0, -1.7, 1.7, 5.0], 5.72, 4.6, 2.4, 2.2, 0.18, "+Y", MAT["dark_metal"], MAT["glass_light"])
    b.window_row_side(-7.62, [-1.0, 2.6], 4.6, 2.6, 2.2, 0.18, "-X", MAT["dark_metal"], MAT["glass_light"])
    b.window_row_side( 7.62, [-1.0, 2.6], 4.6, 2.6, 2.2, 0.18, "+X", MAT["dark_metal"], MAT["glass_light"])

    # Rooftop mechanical/research penthouse + angled photovoltaic solar array
    b.box(-3.5, 2.0, 8.10, 6.2, 4.6, 1.55, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.box(-3.5, 2.0, 9.65, 6.5, 4.9, 0.22, MAT["dark_metal"])
    for sx in (1.4, 3.6, 5.8):
        for sy in (0.0, 2.8):
            b.box(sx, sy, 8.10, 1.6, 0.20, 0.55, MAT["steel"])
            b.box(sx, sy, 8.55, 1.85, 1.85, 0.12, MAT["solar"], rot_x=0.35)
    return b


# =============================================================================
# 7. civic_wte_plant - Clean Waste-to-Energy & Recycling Facility
# =============================================================================
def build_civic_wte_plant(far=False):
    b = ArchBuilder("civic_wte_plant_far" if far else "civic_wte_plant")
    if far:
        b.box(0, 0, -0.30, 20.0, 14.0, 0.60, MAT["concrete_stain"])
        b.box(-3.0, 0.8, 0.30, 12.8, 10.6, 8.6, MAT["light_metal"], top_rect=MAT["dark_roof"])
        b.cylinder(6.4, -1.6, 0.30, 2.3, 2.3, 9.2, 8, MAT["tank_steel"])
        b.cylinder(6.4,  3.6, 0.30, 2.3, 2.3, 9.2, 8, MAT["tank_steel"])
        b.cylinder(-5.2, 3.4, 8.9, 1.15, 0.75, 9.2, 8, MAT["galv_rivet"])
        return b

    # Heavy concrete industrial pad (-0.30 to 0.30m)
    b.box(0.0, 0.0, -0.30, 20.4, 14.4, 0.60, MAT["concrete_stain"], top_rect=MAT["asphalt"])

    # Clean Nordic-style turbine & combustion hall (left-center)
    b.box(-3.2, 1.2, 0.30, 12.8, 10.4, 7.6, MAT["light_metal"], top_rect=MAT["dark_roof"])
    b.box(-3.2, 1.2, 0.30, 13.1, 10.7, 1.8, MAT["granite_dark"])
    # Architectural sawtooth roof bays (3 pitched modules)
    for sx in (-7.2, -3.2, 0.8):
        b.gable_y(sx, 1.2, 7.90, 4.0, 10.4, 1.75, MAT["glass_light"], MAT["dark_roof"])
    # Architectural glass observation gallery along front (-Y)
    b.window_row([-6.8, -3.2, 0.4], -4.02, 4.8, 2.8, 2.1, 0.22, "-Y", MAT["dark_metal"], MAT["glass_light"])

    # Front sorting & recycling intake bay with 2 roll-up gates + color-coded recycling bins
    b.box(-5.6, -4.08, 0.30, 3.0, 0.24, 3.6, MAT["galv_rivet"])
    b.box(-1.6, -4.08, 0.30, 3.0, 0.24, 3.6, MAT["galv_rivet"])
    b.box(-3.6, -5.0, 4.05, 8.8, 2.0, 0.22, MAT["dark_metal"])
    # Color-coded recycling collection bins along front-right apron
    for bx, mat in [(1.4, MAT["bin_green"]), (2.7, MAT["bin_blue"]), (4.0, MAT["bin_green"]), (5.3, MAT["bin_blue"])]:
        b.box(bx, -5.4, 0.30, 1.0, 1.3, 1.25, mat)
        b.box(bx, -5.4, 1.55, 1.06, 1.36, 0.14, MAT["dark_metal"])

    # Two cylindrical anaerobic digester / flue-gas scrubber silos with base kerbs & pipe bridge
    for sy in (-1.6, 3.6):
        b.cylinder(6.4, sy, 0.30, 2.55, 2.55, 0.65, 12, MAT["granite_dark"])
        b.cylinder(6.4, sy, 0.95, 2.25, 2.25, 8.2, 12, MAT["tank_steel"], top_rect=MAT["dark_metal"])
        b.dome(6.4, sy, 9.15, 2.25, 0.95, 12, 2, MAT["light_metal"])
        # Overhead duct pipe connecting silo to main hall with wall collar
        b.box(4.4, sy, 6.2, 3.2, 0.65, 0.65, MAT["galv_rivet"])
        b.box(3.3, sy, 6.05, 0.35, 0.95, 0.95, MAT["dark_metal"])
    # Connecting pipe between both silos
    b.box(6.4, 1.0, 7.2, 0.55, 2.6, 0.55, MAT["galv_rivet"])

    # Lower sorting roof solar panels on rear-left annex
    b.box(-3.2, -5.1, 4.30, 7.2, 1.4, 0.12, MAT["solar"], rot_x=0.28)

    # Tall clean emissions scrubber stack (18m) with base collar & red aviation warning band
    b.cylinder(-6.2, 4.2, 0.30, 1.55, 1.45, 2.0, 10, MAT["granite_dark"])
    b.cylinder(-6.2, 4.2, 2.30, 1.25, 0.88, 12.2, 12, MAT["galv_rivet"])
    b.cylinder(-6.2, 4.2, 14.50, 0.89, 0.82, 1.4, 12, MAT["red_accent"])
    b.cylinder(-6.2, 4.2, 15.90, 0.82, 0.72, 2.1, 12, MAT["white_clad"], top_rect=MAT["dark_metal"])
    return b


# =============================================================================
# 8. defense_radar_pad - Modern Combined-Arms Radar & Air-Defense Pad
# =============================================================================
def build_defense_radar_pad(far=False):
    b = ArchBuilder("defense_radar_pad_far" if far else "defense_radar_pad")
    if far:
        b.cylinder(0, 0, -0.30, 8.2, 8.0, 0.85, 8, MAT["asphalt"])
        b.cylinder(0, 1.0, 0.55, 2.8, 2.4, 3.6, 8, MAT["concrete_stain"])
        b.dome(0, 1.0, 4.15, 2.3, 4.2, 8, 2, MAT["white_clad"])
        b.cylinder(0, 1.0, 8.35, 0.18, 0.08, 6.0, 6, MAT["steel"])
        b.box(-4.6, -2.4, 0.55, 2.2, 3.4, 3.0, MAT["cont_olive"])
        b.box( 4.6, -2.4, 0.55, 2.2, 3.4, 3.0, MAT["cont_olive"])
        return b

    # Octagonal reinforced concrete & asphalt hardened pad (-0.30 to 0.55m)
    b.cylinder(0.0, 0.0, -0.30, 8.4, 8.1, 0.85, 8, MAT["concrete_stain"], top_rect=MAT["asphalt"])
    # Hazard-striped vehicle access ramp facing -Y
    b.box(0.0, -7.6, -0.20, 4.6, 2.0, 0.65, MAT["hazard"], rot_x=0.18)

    # Angled perimeter blast-berm concrete walls (leaving -Y access gate open)
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
        # Skip front gate (-Y is angle -pi/2 = 3*pi/2)
        if abs(math.sin(a) + 1.0) < 0.18:
            continue
        bx = 7.15 * math.cos(a)
        by = 7.15 * math.sin(a)
        b.box(bx, by, 0.55, 0.75, 4.8, 1.55, MAT["concrete_stain"], top_rect=MAT["granite_dark"], rot_z=a)

    # Central armored radar tower pedestal + steel platform + phased-array & radome
    b.cylinder(0.0, 1.2, 0.55, 2.95, 2.55, 3.85, 8, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
    # Catwalk deck & corner posts around radar tower top
    b.cylinder(0.0, 1.2, 4.40, 3.25, 3.25, 0.25, 8, MAT["dark_metal"])
    for i in range(8):
        a = 2.0 * math.pi * i / 8.0
        b.box(3.05 * math.cos(a), 1.2 + 3.05 * math.sin(a), 4.65, 0.10, 0.10, 1.05, MAT["steel"])
    # Steel access stair climbing from pad to pedestal deck
    b.stairs(0.0, -3.2, 0.55, 1.35, 2.0, 3.85, 6, MAT["dark_metal"])

    # Rotating radar turntable housing + angled active phased-array panel facing -Y
    b.cylinder(0.0, 1.2, 4.65, 1.85, 1.75, 1.15, 8, MAT["cont_olive"])
    # White geodesic radome over secondary tracking dish
    b.dome(0.0, 1.2, 5.80, 2.15, 2.55, 12, 4, MAT["white_clad"])
    # Front-mounted angled AESA phased-array radar face (facing -Y, tilted back 22 deg)
    b.box(0.0, -0.75, 5.35, 3.1, 0.45, 2.15, MAT["light_metal"], rot_x=0.38)
    b.box(0.0, -0.96, 5.45, 2.7, 0.14, 1.75, MAT["dark_roof"], rot_x=0.38)
    # Tall tactical comms & IFF antenna mast on rear of tower
    b.cylinder(1.5, 2.8, 4.65, 0.14, 0.08, 9.85, 6, MAT["steel"])
    b.box(1.5, 2.8, 12.6, 1.8, 0.12, 0.12, MAT["steel"])
    b.box(1.5, 2.8, 13.6, 1.2, 0.12, 0.12, MAT["steel"])

    # Two flanking 4-tube SAM air-defense canister launcher pods (elevated 40 deg facing -Y)
    for sx in (-4.4, 4.4):
        # Armored turntable base
        b.cylinder(sx, -2.0, 0.55, 1.35, 1.20, 0.85, 8, MAT["granite_dark"])
        b.box(sx, -2.0, 1.40, 1.75, 1.95, 0.65, MAT["cont_olive"])
        # 4 elevated cylindrical launch canisters (2x2 cluster) tilted upward toward -Y
        for ox in (-0.42, 0.42):
            for oz in (0.0, 0.68):
                b.cylinder(
                    sx + ox, -2.2, 2.05 + oz,
                    0.26, 0.26, 3.25, 8,
                    MAT["cont_olive"], top_rect=MAT["red_accent"],
                    rot_x=0.72,
                )

    # Armored C2 command & generator shelter container on rear-left pad
    b.box(-4.0, 3.6, 0.55, 3.8, 2.4, 2.45, MAT["cont_olive"], top_rect=MAT["dark_metal"])
    b.box(-4.0, 2.38, 1.15, 1.2, 0.14, 1.1, MAT["galv_rivet"])
    b.box(-2.8, 3.6, 3.00, 0.9, 0.9, 0.55, MAT["dark_metal"])
    return b


BUILDERS = [
    ("civic_city_hall", build_civic_city_hall),
    ("civic_courthouse", build_civic_courthouse),
    ("civic_central_bank", build_civic_central_bank),
    ("civic_market_hall", build_civic_market_hall),
    ("civic_logistics_hub", build_civic_logistics_hub),
    ("civic_clinic", build_civic_clinic),
    ("civic_wte_plant", build_civic_wte_plant),
    ("defense_radar_pad", build_defense_radar_pad),
]


def main():
    argv = sys.argv
    if "--" in argv:
        out_dir = argv[argv.index("--") + 1]
    else:
        out_dir = os.getcwd()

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

    stats_path = os.path.join(out_dir, "mesh_stats.json")
    with open(stats_path, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(f"ALL_8_LANDMARKS_EXPORTED -> {stats_path}")


if __name__ == "__main__":
    main()
