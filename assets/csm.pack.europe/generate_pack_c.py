"""
Clean-Room Procedural Asset Pipeline for Mod 7 Pack C
(CSM: World Styles & Civic Variety — Pack C: European Historic & Perimeter-Block Mixed-Use)

Mod Folder : csm.pack.europe
Mod ID     : c5a70003e9c441b8a72f6d19e84b3c05
Author     : KooshaPari
License    : CC0-1.0 Universal (100% clean-room original procedural geometry)

Modes:
  1) Blender 5.3.0 Mesh Export (LOD0 + LOD1 Binary FBX 7400):
       blender -b --python generate_pack_c.py -- meshes <mod_root> <stats_json>
  2) Blender 5.3.0 Cycles Studio Preview Render (1024x1024):
       blender -b --python generate_pack_c.py -- preview <mod_root> <raw_png>
  3) Blender 5.3.0 Round-Trip FBX Import Verification:
       blender -b --python generate_pack_c.py -- verify_fbx <mod_root> <verify_json>
  4) Python Metadata, Banner Composite, Validation & LICENSE-EVIDENCE.md:
       python generate_pack_c.py finalize <mod_root> <raw_png> <stats_json> <verify_json>

Conventions (Citystate Metropolis Docs/Blender.md & Docs/Content.md):
  - Metric units (1 Blender unit = 1 metre)
  - +Z up, front facing -Y, +X right when facing front
  - World origin (0, 0, 0) = center of base at ground level (plinth skirt down to -0.30 m)
  - Single UVMap mapped strictly to verified opaque (minA=255) regions of CSM shared Prop_0 8x8 atlas
  - Outward-facing normals, manifold closed primitives, zero loose geometry
  - Binary FBX exported via default bpy.ops.export_scene.fbx(filepath=...)
  - Each prop has LOD0 (<name>.fbx) + LOD1 (<name>_far.fbx, strictly <= 150 triangles)
"""

import hashlib
import json
import math
import os
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path

MOD_ID = "c5a70003e9c441b8a72f6d19e84b3c05"
MOD_FOLDER = "csm.pack.europe"
MOD_TITLE = "CSM: World Styles & Civic Variety — Pack C (European Historic & Perimeter-Block Mixed-Use)"
MOD_DESC = (
    "Six clean-room original European historic and perimeter-block mixed-use urban props for "
    "Citystate Metropolis: Haussmann Chamfered Corner Block, Central European Courtyard Perimeter "
    "Block, Old Town Corner Bakery & Cafe, Modernist Civic Hall & Library, Historic Tram Plaza "
    "Pavilion & Clock Tower Kiosk, and Dutch Stepped-Gable Canal Rowhouse Pair. Includes LOD1 far "
    "models. CC0-1.0 by KooshaPari."
)

ITEMS_META = [
    ("eu_haussmann_corner",     "Haussmann Corner",     (0.86, 0.82, 0.74, 1.0)),
    ("eu_courtyard_perimeter",  "Courtyard Perimeter",  (0.84, 0.72, 0.56, 1.0)),
    ("eu_corner_bakery_cafe",   "Corner Bakery & Cafe", (0.85, 0.66, 0.52, 1.0)),
    ("eu_modernist_civic_hall", "Modernist Civic Hall", (0.82, 0.85, 0.88, 1.0)),
    ("eu_tram_plaza_kiosk",     "Tram Plaza Kiosk",     (0.54, 0.66, 0.60, 1.0)),
    ("eu_canal_rowhouse",       "Canal Rowhouse Pair",  (0.72, 0.44, 0.36, 1.0)),
]

CC0_TEXT = """Creative Commons Legal Code — CC0 1.0 Universal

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
Canonical URL: https://creativecommons.org/publicdomain/zero/1.0/legalcode"""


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


# Verified opaque (minA=255) Prop_0 atlas sub-regions (reused verbatim from verified Pack A)
MAT = {
    "limestone":      atlas_rect(7, 4),
    "cornice":        atlas_rect(2, 5),
    "paving":         atlas_rect(3, 5),
    "sand_plaster":   atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95),
    "granite_dark":   atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95),
    "concrete_stain": atlas_rect(5, 4),
    "glass_light":    atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),
    "glass_dark":     atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),
    "terracotta":     atlas_rect(5, 0),
    "dark_roof":      atlas_rect(1, 1),
    "white_clad":     atlas_rect(0, 1),
    "light_metal":    atlas_rect(1, 5),
    "dark_metal":     atlas_rect(0, 5),
    "steel":          atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),
    "galv_rivet":     atlas_rect(4, 3),
    "bronze":         atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),
    "asphalt":        atlas_rect(6, 3),
    "wood_ochre":     atlas_rect(1, 0),
    "wood_brown":     atlas_rect(2, 0),
    "wood_red":       atlas_rect(3, 0),
    "brick":          atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),
    "cont_red":       atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),
    "cont_olive":     atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),
    "cont_blue":      atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),
    "red_accent":     atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),
    "bin_green":      atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),
    "bin_blue":       atlas_rect(1, 2, 0.55, 0.95, 0.05, 0.45),
    "hedge":          atlas_rect(4, 7),
}


# =============================================================================
# BLENDER STAGE FUNCTIONS (imported lazily when running inside Blender 5.3.0)
# =============================================================================
def run_blender_meshes(mod_root: str, stats_json: str):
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
            if abs(n.z) < 0.9:
                up = Vector((0.0, 0.0, 1.0))
                t_u = up.cross(n).normalized()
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
                (0, 3, 2, 1),
                (4, 5, 6, 7),
                (0, 1, 5, 4),
                (2, 3, 7, 6),
                (1, 2, 6, 5),
                (3, 0, 4, 7),
            ]
            frects = {1: top_rect} if top_rect else None
            return self._add_poly_mesh(pts, faces, rect, frects)

        def prism_poly(self, pts_2d, z0, h, rect, top_rect=None):
            """Extrude a CCW 2D convex polygon vertically from z0 to z0 + h."""
            n = len(pts_2d)
            pts = [(x, y, z0) for (x, y) in pts_2d] + [(x, y, z0 + h) for (x, y) in pts_2d]
            faces = [
                tuple(range(n - 1, -1, -1)),
                tuple(range(n, 2 * n)),
            ]
            for i in range(n):
                j = (i + 1) % n
                faces.append((i, j, n + j, n + i))
            frects = {1: top_rect} if top_rect else None
            return self._add_poly_mesh(pts, faces, rect, frects)

        def frustum_poly(self, pts_bot, pts_top, z0, h, rect, top_rect=None):
            """Tapered frustum between matching CCW 2D convex polygons."""
            n = len(pts_bot)
            assert len(pts_top) == n
            pts = [(x, y, z0) for (x, y) in pts_bot] + [(x, y, z0 + h) for (x, y) in pts_top]
            faces = [
                tuple(range(n - 1, -1, -1)),
                tuple(range(n, 2 * n)),
            ]
            for i in range(n):
                j = (i + 1) % n
                faces.append((i, j, n + j, n + i))
            frects = {1: top_rect} if top_rect else None
            return self._add_poly_mesh(pts, faces, rect, frects)

        def gable_y(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
            """Gable prism running along Y (gable triangles facing -Y and +Y)."""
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
            return self._add_poly_mesh(pts, faces, wall_rect, {3: roof_rect, 4: roof_rect})

        def gable_x(self, cx, cy, z0, sx, sy, ridge_h, wall_rect, roof_rect):
            """Gable prism running along X (gable triangles facing -X and +X)."""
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
                (0, 2, 1),
                (3, 4, 5),
                (0, 1, 4, 3),
                (0, 3, 5, 2),
                (1, 2, 5, 4),
            ]
            return self._add_poly_mesh(pts, faces, wall_rect, {3: roof_rect, 4: roof_rect})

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

        def dome(self, cx, cy, z0, radius, height, segs, rings, rect):
            pts = []
            for r in range(rings):
                phi = (math.pi * 0.5) * (r / float(rings))
                rr = radius * math.cos(phi)
                zz = z0 + height * math.sin(phi)
                for s in range(segs):
                    a = 2.0 * math.pi * s / segs
                    pts.append((cx + rr * math.cos(a), cy + rr * math.sin(a), zz))
            apex_idx = len(pts)
            pts.append((cx, cy, z0 + height))
            faces = [tuple(range(segs - 1, -1, -1))]
            for r in range(rings - 1):
                b0, b1 = r * segs, (r + 1) * segs
                for s in range(segs):
                    sn = (s + 1) % segs
                    faces.append((b0 + s, b0 + sn, b1 + sn, b1 + s))
            tb = (rings - 1) * segs
            for s in range(segs):
                sn = (s + 1) % segs
                faces.append((tb + s, tb + sn, apex_idx))
            return self._add_poly_mesh(pts, faces, rect)

        def stairs(self, cx, y_front, z0, width, depth, height, steps, rect):
            step_d = depth / steps
            step_h = height / steps
            for i in range(steps):
                d_rem = depth - i * step_d
                y_c = y_front + i * step_d + d_rem * 0.5
                self.box(cx, y_c, z0 + i * step_h, width, d_rem, step_h, rect)

        def window_row(self, xs, y_wall, z0, w, h, frame_d, facing, frame_rect, glass_rect, shutter_rect=None):
            sign = -1.0 if facing == "-Y" else 1.0
            for x in xs:
                self.box(x, y_wall + sign * (frame_d * 0.35), z0 - 0.10, w + 0.24, frame_d, 0.12, frame_rect)
                self.box(x, y_wall + sign * (frame_d * 0.35), z0 + h, w + 0.24, frame_d, 0.12, frame_rect)
                self.box(x - w * 0.5 - 0.06, y_wall + sign * (frame_d * 0.35), z0, 0.12, frame_d, h, frame_rect)
                self.box(x + w * 0.5 + 0.06, y_wall + sign * (frame_d * 0.35), z0, 0.12, frame_d, h, frame_rect)
                self.box(x, y_wall + sign * (frame_d * 0.15), z0, w, 0.08, h, glass_rect)
                if shutter_rect is not None:
                    sw = w * 0.36
                    self.box(x - w * 0.5 - 0.14 - sw * 0.5, y_wall + sign * 0.09, z0, sw, 0.06, h, shutter_rect)
                    self.box(x + w * 0.5 + 0.14 + sw * 0.5, y_wall + sign * 0.09, z0, sw, 0.06, h, shutter_rect)

        def window_row_side(self, x_wall, ys, z0, w, h, frame_d, facing, frame_rect, glass_rect, shutter_rect=None):
            sign = -1.0 if facing == "-X" else 1.0
            for y in ys:
                self.box(x_wall + sign * (frame_d * 0.35), y, z0 - 0.10, frame_d, w + 0.24, 0.12, frame_rect)
                self.box(x_wall + sign * (frame_d * 0.35), y, z0 + h, frame_d, w + 0.24, 0.12, frame_rect)
                self.box(x_wall + sign * (frame_d * 0.35), y - w * 0.5 - 0.06, z0, frame_d, 0.12, h, frame_rect)
                self.box(x_wall + sign * (frame_d * 0.35), y + w * 0.5 + 0.06, z0, frame_d, 0.12, h, frame_rect)
                self.box(x_wall + sign * (frame_d * 0.15), y, z0, 0.08, w, h, glass_rect)
                if shutter_rect is not None:
                    sw = w * 0.36
                    self.box(x_wall + sign * 0.09, y - w * 0.5 - 0.14 - sw * 0.5, z0, 0.06, sw, h, shutter_rect)
                    self.box(x_wall + sign * 0.09, y + w * 0.5 + 0.14 + sw * 0.5, z0, 0.06, sw, h, shutter_rect)

        def angled_window(self, cx, cy, z0, rot_z, w, h, frame_d, frame_rect, glass_rect):
            """Window oriented along local X (outward normal = rotated -Y)."""
            # Outward normal for local -Y rotated by rot_z is (sin(rot_z), -cos(rot_z))
            nx, ny = math.sin(rot_z), -math.cos(rot_z)
            tx, ty = math.cos(rot_z), math.sin(rot_z)
            off_f = frame_d * 0.35
            off_g = frame_d * 0.15
            self.box(cx + nx * off_f, cy + ny * off_f, z0 - 0.10, w + 0.24, frame_d, 0.12, frame_rect, rot_z=rot_z)
            self.box(cx + nx * off_f, cy + ny * off_f, z0 + h, w + 0.24, frame_d, 0.12, frame_rect, rot_z=rot_z)
            for sgn in (-1.0, 1.0):
                px = cx + nx * off_f + tx * sgn * (w * 0.5 + 0.06)
                py = cy + ny * off_f + ty * sgn * (w * 0.5 + 0.06)
                self.box(px, py, z0, 0.12, frame_d, h, frame_rect, rot_z=rot_z)
            self.box(cx + nx * off_g, cy + ny * off_g, z0, w, 0.08, h, glass_rect, rot_z=rot_z)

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

    def chamfer_poly(hx, hy, cut, margin=0.0):
        """5-vertex CCW rectangle with a 45-deg Haussmann chamfer at the front-right (+X, -Y) corner."""
        x0, x1 = -hx - margin, hx + margin
        y0, y1 = -hy - margin, hy + margin
        c = max(0.2, cut + margin * 0.42)
        return [
            (x0, y0),
            (x1 - c, y0),
            (x1, y0 + c),
            (x1, y1),
            (x0, y1),
        ]

    # =========================================================================
    # 1. eu_haussmann_corner — 5-story Parisian Haussmann Chamfered Corner Block
    # =========================================================================
    def build_eu_haussmann_corner(far=False):
        b = ArchBuilder("eu_haussmann_corner_far" if far else "eu_haussmann_corner")
        hx, hy, cut = 8.4, 7.4, 3.8

        if far:
            b.prism_poly(chamfer_poly(hx, hy, cut, 0.65), -0.30, 0.55, MAT["paving"])
            b.prism_poly(chamfer_poly(hx, hy, cut, 0.0), 0.25, 16.40, MAT["limestone"], top_rect=MAT["cornice"])
            b.prism_poly(chamfer_poly(hx, hy, cut, 0.35), 16.45, 0.45, MAT["cornice"])
            b.frustum_poly(
                chamfer_poly(hx, hy, cut, 0.15),
                chamfer_poly(hx - 1.5, hy - 1.5, cut - 0.6, 0.0),
                16.90, 3.55, MAT["dark_roof"], top_rect=MAT["light_metal"]
            )
            # Corner zinc belvedere domelet
            b.cylinder(hx - cut * 0.52, -hy + cut * 0.52, 20.10, 1.35, 0.45, 2.10, 8, MAT["dark_metal"])
            # Two classic Parisian chimney stacks
            b.box(-4.2, 2.2, 20.30, 1.35, 0.70, 1.65, MAT["brick"], top_rect=MAT["terracotta"])
            b.box(3.5, 3.4, 20.30, 1.35, 0.70, 1.65, MAT["brick"], top_rect=MAT["terracotta"])
            return b

        # Sidewalk plinth (-0.30..0.25 m)
        b.prism_poly(chamfer_poly(hx, hy, cut, 0.70), -0.30, 0.55, MAT["paving"], top_rect=MAT["paving"])

        # Ground-floor rusticated stone arcade base (0.25..4.45 m)
        b.prism_poly(chamfer_poly(hx, hy, cut, 0.0), 0.25, 4.20, MAT["limestone"])
        # Mezzanine stringcourse
        b.prism_poly(chamfer_poly(hx, hy, cut, 0.18), 4.35, 0.24, MAT["cornice"])

        # Ground-floor recessed commercial arcade bays along -Y (x = -6.2, -3.2, -0.2, +2.6)
        for ax in (-6.2, -3.2, -0.2, 2.6):
            # Recessed dark shopfront glazing & bronze transom
            b.box(ax, -hy - 0.05, 0.45, 2.15, 0.14, 3.30, MAT["glass_dark"])
            b.box(ax, -hy - 0.12, 3.65, 2.35, 0.20, 0.22, MAT["cornice"])
            b.box(ax, -hy - 0.09, 2.55, 2.15, 0.10, 0.12, MAT["bronze"])
            # Rusticated flanking piers
            b.box(ax - 1.24, -hy - 0.10, 0.25, 0.34, 0.22, 4.10, MAT["cornice"])
        b.box(3.85, -hy - 0.10, 0.25, 0.34, 0.22, 4.10, MAT["cornice"])

        # Ground-floor arcade bays along right street facade +X (y = -1.6, 1.4, 4.4)
        for ay in (-1.6, 1.4, 4.4):
            b.box(hx + 0.05, ay, 0.45, 0.14, 2.15, 3.30, MAT["glass_dark"])
            b.box(hx + 0.12, ay, 3.65, 0.20, 2.35, 0.22, MAT["cornice"])
            b.box(hx + 0.09, ay, 2.55, 0.10, 2.15, 0.12, MAT["bronze"])
            b.box(hx + 0.10, ay - 1.24, 0.25, 0.22, 0.34, 4.10, MAT["cornice"])
        b.box(hx + 0.10, 5.65, 0.25, 0.22, 0.34, 4.10, MAT["cornice"])

        # Ground-floor monumental chamfered corner entrance (facing +X/-Y, rot_z = +45 deg)
        cham_cx = hx - cut * 0.5
        cham_cy = -hy + cut * 0.5
        rot_cham = math.radians(45.0)
        b.angled_window(cham_cx, cham_cy, 0.45, rot_cham, 2.40, 3.35, 0.24, MAT["bronze"], MAT["glass_dark"])

        # Stories 2-5 main limestone facade volume (4.59..16.55 m, 4 upper floors ~3.0m each)
        b.prism_poly(chamfer_poly(hx, hy, cut, 0.0), 4.59, 11.96, MAT["limestone"], top_rect=MAT["cornice"])

        # Subtle horizontal Parisian ashlar stringcourses between floors
        for fz in (7.55, 10.55, 13.55):
            b.prism_poly(chamfer_poly(hx, hy, cut, 0.12), fz, 0.16, MAT["cornice"])

        # Iconic continuous 2nd-floor (z=4.55) and 5th-floor (z=13.55) wrought-iron balconies
        for bz in (4.55, 13.55):
            # Projecting stone balcony deck
            b.prism_poly(chamfer_poly(hx, hy, cut, 0.62), bz, 0.22, MAT["cornice"])
            # Wrought-iron top rail & dark railing band along -Y, chamfer, and +X
            b.box(-2.0, -hy - 0.56, bz + 0.22, 13.2, 0.08, 0.92, MAT["dark_metal"])
            b.box(hx + 0.56, 2.0, bz + 0.22, 0.08, 11.4, 0.92, MAT["dark_metal"])
            # Chamfer balcony rail
            nx_c, ny_c = math.sin(rot_cham), -math.cos(rot_cham)
            b.box(cham_cx + nx_c * 0.56, cham_cy + ny_c * 0.56, bz + 0.22, cut * 1.42, 0.08, 0.92, MAT["dark_metal"], rot_z=rot_cham)

        # Tall French windows on stories 2..5 (z = 4.95, 7.95, 10.95, 13.95)
        front_xs = [-6.2, -3.2, -0.2, 2.6]
        right_ys = [-1.6, 1.4, 4.4]
        left_ys = [-4.6, -1.6, 1.4, 4.4]
        back_xs = [-5.4, -1.8, 1.8, 5.4]
        for fi, fz in enumerate((4.95, 7.95, 10.95, 13.95)):
            wh = 2.05 if fi < 3 else 1.80
            b.window_row(front_xs, -hy, fz, 1.30, wh, 0.20, "-Y", MAT["cornice"], MAT["glass_light"])
            b.window_row_side(hx, right_ys, fz, 1.30, wh, 0.20, "+X", MAT["cornice"], MAT["glass_light"])
            b.window_row_side(-hx, left_ys, fz, 1.25, wh, 0.18, "-X", MAT["cornice"], MAT["glass_dark"])
            b.window_row(back_xs, hy, fz, 1.25, wh, 0.18, "+Y", MAT["cornice"], MAT["glass_dark"])
            b.angled_window(cham_cx, cham_cy, fz, rot_cham, 1.65, wh, 0.22, MAT["cornice"], MAT["glass_light"])

        # Bold crowning stone entablature cornice (16.55..17.05 m)
        b.prism_poly(chamfer_poly(hx, hy, cut, 0.42), 16.55, 0.50, MAT["cornice"])

        # Steep Parisian zinc/slate Mansard roof (lower steep slope + upper shallow deck)
        b.frustum_poly(
            chamfer_poly(hx, hy, cut, 0.12),
            chamfer_poly(hx - 1.35, hy - 1.35, cut - 0.50, 0.0),
            17.05, 3.15, MAT["dark_roof"], top_rect=MAT["light_metal"]
        )
        b.frustum_poly(
            chamfer_poly(hx - 1.35, hy - 1.35, cut - 0.50, 0.0),
            chamfer_poly(hx - 2.35, hy - 2.35, cut - 0.85, 0.0),
            20.20, 0.65, MAT["light_metal"], top_rect=MAT["dark_roof"]
        )

        # Stone-framed Mansard dormer windows on -Y, +X, and chamfer
        for dx in (-6.2, -3.2, -0.2, 2.6):
            b.box(dx, -hy + 0.55, 17.35, 1.25, 1.15, 1.85, MAT["limestone"], top_rect=MAT["dark_roof"])
            b.box(dx, -hy - 0.06, 17.55, 0.88, 0.10, 1.35, MAT["glass_light"])
            b.gable_y(dx, -hy + 0.45, 19.20, 1.35, 1.25, 0.55, MAT["cornice"], MAT["dark_roof"])
        for dy in (-1.6, 1.4, 4.4):
            b.box(hx - 0.55, dy, 17.35, 1.15, 1.25, 1.85, MAT["limestone"], top_rect=MAT["dark_roof"])
            b.box(hx + 0.06, dy, 17.55, 0.10, 0.88, 1.35, MAT["glass_light"])
            b.gable_x(hx - 0.45, dy, 19.20, 1.25, 1.35, 0.55, MAT["cornice"], MAT["dark_roof"])
        # Corner chamfer ornamental zinc cupola & finial
        cup_x, cup_y = hx - cut * 0.58, -hy + cut * 0.58
        b.cylinder(cup_x, cup_y, 17.25, 1.65, 1.50, 2.75, 8, MAT["dark_roof"])
        b.dome(cup_x, cup_y, 20.00, 1.55, 1.75, 8, 3, MAT["dark_metal"])
        b.cylinder(cup_x, cup_y, 21.70, 0.12, 0.04, 0.85, 6, MAT["bronze"])

        # Classic Parisian brick chimney stacks with terracotta pots
        for cx, cy in ((-4.8, 1.8), (1.8, 3.6), (-4.6, -3.2)):
            b.box(cx, cy, 20.65, 1.65, 0.70, 1.35, MAT["brick"], top_rect=MAT["cornice"])
            for ox in (-0.45, 0.0, 0.45):
                b.cylinder(cx + ox, cy, 22.00, 0.14, 0.11, 0.45, 6, MAT["terracotta"])
        return b

    # =========================================================================
    # 2. eu_courtyard_perimeter — Central European U-Shaped Courtyard Block
    # =========================================================================
    def build_eu_courtyard_perimeter(far=False):
        b = ArchBuilder("eu_courtyard_perimeter_far" if far else "eu_courtyard_perimeter")

        if far:
            b.box(0.0, 0.0, -0.30, 21.2, 17.2, 0.60, MAT["paving"])
            # Front street wing + pitched roof
            b.box(0.0, -5.0, 0.30, 20.2, 6.0, 11.8, MAT["sand_plaster"])
            b.gable_x(0.0, -5.0, 12.1, 20.6, 6.4, 4.1, MAT["sand_plaster"], MAT["terracotta"])
            # Left & right courtyard wings + pitched roofs
            for sx in (-7.2, 7.2):
                b.box(sx, 2.9, 0.30, 5.8, 10.2, 11.6, MAT["sand_plaster"])
                b.gable_y(sx, 2.9, 11.9, 6.2, 10.4, 3.9, MAT["sand_plaster"], MAT["terracotta"])
            # Carriage entry dark recess
            b.box(0.0, -8.05, 0.30, 3.2, 0.25, 3.8, MAT["granite_dark"])
            # Two chimneys
            b.box(-4.8, -5.0, 15.6, 0.9, 0.8, 1.4, MAT["brick"])
            b.box(4.8, -5.0, 15.6, 0.9, 0.8, 1.4, MAT["brick"])
            return b

        # Cobblestone perimeter plinth & inner courtyard paving (-0.30..0.30 m)
        b.box(0.0, 0.0, -0.30, 21.4, 17.4, 0.60, MAT["paving"], top_rect=MAT["paving"])
        b.box(0.0, 3.1, 0.30, 8.6, 9.6, 0.08, MAT["granite_dark"])
        # Courtyard centerpiece: stone planter curb + lush boxwood courtyard garden + fountain post
        b.box(0.0, 3.2, 0.38, 3.8, 3.8, 0.45, MAT["cornice"], top_rect=MAT["hedge"])
        b.box(0.0, 3.2, 0.83, 3.2, 3.2, 0.38, MAT["hedge"])
        b.cylinder(0.0, 3.2, 0.83, 0.55, 0.40, 0.95, 8, MAT["limestone"])

        # Front street wing (y = -8.0..-2.0, split around ground-level carriage entry passage)
        # Rusticated stone ground floor (0.30..3.60 m) left & right of carriage archway
        b.box(-6.0, -5.0, 0.30, 8.4, 6.0, 3.30, MAT["limestone"])
        b.box( 6.0, -5.0, 0.30, 8.4, 6.0, 3.30, MAT["limestone"])
        # Carriage tunnel floor & vaulted ceiling soffit (open passage through y=-8.0..-2.0)
        b.box(0.0, -5.0, 0.30, 3.6, 6.0, 0.12, MAT["asphalt"])
        # Arched carriage portal stonework on -Y street facade & +Y courtyard facade
        for py in (-8.05, -1.95):
            b.box(-1.95, py, 0.30, 0.55, 0.35, 3.40, MAT["cornice"])
            b.box( 1.95, py, 0.30, 0.55, 0.35, 3.40, MAT["cornice"])
            b.box(0.0, py, 3.55, 4.65, 0.42, 0.55, MAT["cornice"])
            b.box(0.0, py, 3.45, 0.70, 0.50, 0.78, MAT["limestone"])  # Keystone
        # Heavy timber carriage gate doors swung slightly open inside entry
        b.box(-1.45, -7.25, 0.42, 0.16, 1.35, 3.05, MAT["wood_brown"], rot_z=0.22)
        b.box( 1.45, -7.25, 0.42, 0.16, 1.35, 3.05, MAT["wood_brown"], rot_z=-0.22)

        # Front wing upper stories (3.60..12.10 m) in warm Central European ochre plaster
        b.box(0.0, -5.0, 3.60, 20.4, 6.0, 8.50, MAT["sand_plaster"])
        b.box(0.0, -5.0, 3.55, 20.7, 6.3, 0.22, MAT["cornice"])
        b.box(0.0, -5.0, 11.95, 20.9, 6.5, 0.32, MAT["cornice"])

        # Left and right courtyard wings (x = -7.3 and +7.3, y = -2.0..+8.2)
        for sx in (-7.3, 7.3):
            b.box(sx, 3.1, 0.30, 5.8, 10.2, 3.30, MAT["limestone"])
            b.box(sx, 3.1, 3.60, 5.8, 10.2, 8.30, MAT["sand_plaster"])
            b.box(sx, 3.1, 3.55, 6.05, 10.45, 0.20, MAT["cornice"])
            b.box(sx, 3.1, 11.80, 6.25, 10.65, 0.30, MAT["cornice"])

        # Rear courtyard low brick garden wall & iron gate closing +Y subtly
        b.box(-2.9, 8.0, 0.30, 3.0, 0.45, 2.20, MAT["brick"], top_rect=MAT["cornice"])
        b.box( 2.9, 8.0, 0.30, 3.0, 0.45, 2.20, MAT["brick"], top_rect=MAT["cornice"])
        b.box(0.0, 8.0, 0.30, 2.8, 0.12, 2.00, MAT["dark_metal"])

        # Front street facade windows (ground floor flanking portal + 3 upper stories across 7 bays)
        b.window_row([-8.2, -5.8, -3.5, 3.5, 5.8, 8.2], -8.0, 1.25, 1.15, 1.75, 0.20, "-Y", MAT["cornice"], MAT["glass_dark"])
        for fz in (4.35, 7.05, 9.75):
            b.window_row(
                [-8.2, -5.8, -3.5, 0.0, 3.5, 5.8, 8.2],
                -8.0, fz, 1.12, 1.65, 0.20, "-Y", MAT["cornice"], MAT["glass_light"], shutter_rect=MAT["wood_ochre"]
            )

        # Outer side facades (-X and +X) windows along full depth
        side_ys = [-6.2, -3.5, -0.5, 2.4, 5.4]
        for fz in (4.35, 7.05, 9.75):
            b.window_row_side(-10.2, side_ys, fz, 1.10, 1.60, 0.18, "-X", MAT["cornice"], MAT["glass_light"])
            b.window_row_side( 10.2, side_ys, fz, 1.10, 1.60, 0.18, "+X", MAT["cornice"], MAT["glass_light"])

        # Inner courtyard facades (facing into the central courtyard) + wooden Pawlatschen galleries
        for fz in (4.35, 7.05, 9.75):
            b.window_row([-3.0, 0.0, 3.0], -2.0, fz, 1.05, 1.55, 0.16, "+Y", MAT["cornice"], MAT["glass_dark"])
            b.window_row_side(-4.4, [0.4, 3.2, 6.0], fz, 1.05, 1.55, 0.16, "+X", MAT["cornice"], MAT["glass_dark"])
            b.window_row_side( 4.4, [0.4, 3.2, 6.0], fz, 1.05, 1.55, 0.16, "-X", MAT["cornice"], MAT["glass_dark"])
            # Wooden courtyard gallery walkways on floor 2 & 3
            if fz < 8.0:
                b.box(0.0, -1.55, fz - 0.35, 8.6, 0.90, 0.16, MAT["wood_brown"])
                b.box(0.0, -1.12, fz - 0.19, 8.6, 0.08, 0.85, MAT["dark_metal"])

        # Steep terracotta pitched tile roofs across front & side U-wings
        b.gable_x(0.0, -5.0, 12.25, 20.8, 6.5, 4.15, MAT["sand_plaster"], MAT["terracotta"])
        b.box(0.0, -5.0, 16.32, 20.8, 0.24, 0.20, MAT["brick"])  # Front ridge tile cap
        for sx in (-7.3, 7.3):
            b.gable_y(sx, 2.7, 12.10, 6.3, 11.2, 3.95, MAT["sand_plaster"], MAT["terracotta"])
            b.box(sx, 2.7, 15.98, 0.24, 11.2, 0.20, MAT["brick"])

        # Traditional Central European pitched roof dormers along front street roof
        for dx in (-6.0, 0.0, 6.0):
            b.box(dx, -6.9, 12.75, 1.45, 1.35, 1.50, MAT["sand_plaster"])
            b.box(dx, -7.60, 13.00, 0.92, 0.10, 1.00, MAT["glass_light"])
            b.gable_y(dx, -7.0, 14.25, 1.60, 1.55, 0.72, MAT["cornice"], MAT["terracotta"])

        # Brick chimneys
        for cx, cy in ((-5.2, -4.4), (5.2, -4.4), (-7.3, 4.6), (7.3, 4.6)):
            b.box(cx, cy, 15.50, 0.85, 0.85, 1.65, MAT["brick"], top_rect=MAT["cornice"])
        return b

    # =========================================================================
    # 3. eu_corner_bakery_cafe — Old Town 3-Story Corner Bakery/Cafe + Terrace
    # =========================================================================
    def build_eu_corner_bakery_cafe(far=False):
        b = ArchBuilder("eu_corner_bakery_cafe_far" if far else "eu_corner_bakery_cafe")

        if far:
            b.box(0.0, 0.0, -0.30, 14.2, 13.2, 0.50, MAT["paving"])
            b.box(-1.1, 0.9, 0.20, 10.0, 9.2, 9.5, MAT["sand_plaster"])
            # Iconic corner crimson awnings
            b.box(-1.1, -4.5, 3.05, 9.4, 1.8, 0.55, MAT["cont_red"], rot_x=-0.30)
            b.box(4.7, 0.9, 3.05, 1.8, 8.6, 0.55, MAT["cont_red"], rot_y=0.30)
            b.box(-1.1, 0.9, 9.70, 10.4, 9.6, 0.30, MAT["cornice"])
            b.hip_frustum(-1.1, 0.9, 10.0, 10.4, 9.6, 3.6, 2.8, 3.4, MAT["terracotta"], top_rect=MAT["brick"])
            b.box(-3.6, 3.0, 12.6, 0.95, 0.95, 1.5, MAT["brick"])
            return b

        # Old Town cobblestone sidewalk & cafe terrace plinth (-0.30..0.20 m)
        b.box(0.0, 0.0, -0.30, 14.4, 13.4, 0.50, MAT["paving"], top_rect=MAT["paving"])

        # Main 3-story Old Town corner building centered at (-1.1, +0.9), footprint 10.0 x 9.2 m
        bx, by, bw, bd = -1.1, 0.9, 10.0, 9.2
        y_front = by - bd * 0.5  # -3.7
        x_right = bx + bw * 0.5  # +3.9
        x_left  = bx - bw * 0.5  # -6.1
        y_back  = by + bd * 0.5  # +5.5

        # Ground floor timber & stone bakery storefront (0.20..3.80 m)
        b.box(bx, by, 0.20, bw, bd, 3.60, MAT["limestone"])
        # Timber shopfront fascia & pilasters on front (-Y) and right (+X)
        b.box(bx, y_front - 0.08, 3.32, bw + 0.16, 0.24, 0.48, MAT["wood_brown"])
        b.box(x_right + 0.08, by, 3.32, 0.24, bd + 0.16, 0.48, MAT["wood_brown"])
        for px in (-5.6, -2.6, 0.4, 3.5):
            b.box(px, y_front - 0.10, 0.20, 0.34, 0.22, 3.55, MAT["wood_brown"])
        for py in (-3.2, -0.3, 2.5, 5.1):
            b.box(x_right + 0.10, py, 0.20, 0.22, 0.34, 3.55, MAT["wood_brown"])

        # Wide bakery display windows + warm recessed corner entrance door
        b.box(-4.1, y_front - 0.06, 0.95, 2.40, 0.14, 2.25, MAT["glass_light"])
        b.box(-1.1, y_front - 0.06, 0.95, 2.40, 0.14, 2.25, MAT["glass_light"])
        b.box( 2.0, y_front - 0.08, 0.25, 1.35, 0.16, 2.75, MAT["wood_red"])   # Bakery door
        b.box( 2.0, y_front - 0.10, 1.65, 0.85, 0.16, 1.10, MAT["glass_light"])
        b.box(x_right + 0.06, -1.75, 0.95, 0.14, 2.25, 2.25, MAT["glass_light"])
        b.box(x_right + 0.06,  1.10, 0.95, 0.14, 2.25, 2.25, MAT["glass_light"])
        b.box(x_right + 0.06,  3.80, 0.95, 0.14, 2.15, 2.25, MAT["glass_light"])

        # Sloped crimson striped cafe awnings over front (-Y) and right (+X)
        b.box(-1.1, y_front - 1.05, 2.85, 9.6, 2.05, 0.12, MAT["cont_red"], rot_x=-0.30)
        b.box(-1.1, y_front - 2.00, 2.42, 9.6, 0.10, 0.34, MAT["red_accent"])  # Scalloped valance
        b.box(x_right + 1.05, 0.9, 2.85, 2.05, 8.8, 0.12, MAT["cont_red"], rot_y=0.30)
        b.box(x_right + 2.00, 0.9, 2.42, 0.10, 8.8, 0.34, MAT["red_accent"])
        # Hanging wrought-iron bakery sign at front-right corner
        b.box(x_right + 0.55, y_front - 0.55, 3.65, 1.10, 0.08, 0.08, MAT["dark_metal"], rot_z=-0.78)
        b.box(x_right + 0.72, y_front - 0.72, 3.05, 0.72, 0.08, 0.55, MAT["wood_ochre"], rot_z=-0.78)

        # Outdoor terrace bistro tables, chairs & boxwood planter boxes
        tables = [(-4.2, -5.2), (-1.4, -5.2), (1.8, -5.2), (5.5, -1.8), (5.5, 1.4), (5.5, 4.2)]
        for tx, ty in tables:
            b.cylinder(tx, ty, 0.20, 0.24, 0.10, 0.08, 6, MAT["dark_metal"])
            b.cylinder(tx, ty, 0.28, 0.05, 0.05, 0.72, 6, MAT["dark_metal"])
            b.cylinder(tx, ty, 1.00, 0.48, 0.48, 0.06, 8, MAT["limestone"])
            # Paired bistro chairs
            for ox in (-0.65, 0.65):
                b.box(tx + ox, ty, 0.20, 0.38, 0.38, 0.46, MAT["wood_brown"])
                b.box(tx + ox + (0.16 if ox > 0 else -0.16), ty, 0.66, 0.06, 0.36, 0.44, MAT["wood_brown"])

        # Sidewalk planter boxes framing the outdoor terrace edge
        for px, py, sx, sy in [(-5.6, -6.25, 1.6, 0.50), (0.2, -6.25, 1.6, 0.50), (6.7, -3.6, 0.50, 1.6), (6.7, 2.8, 0.50, 1.6)]:
            b.box(px, py, 0.20, sx, sy, 0.52, MAT["wood_brown"], top_rect=MAT["hedge"])
            b.box(px, py, 0.72, sx - 0.14, sy - 0.14, 0.42, MAT["hedge"])

        # Upper 2 stories (3.80..9.65 m) in warm Old Town ochre plaster + stone corner quoins
        b.box(bx, by, 3.80, bw, bd, 5.85, MAT["sand_plaster"])
        b.box(bx, by, 3.76, bw + 0.24, bd + 0.24, 0.20, MAT["cornice"])
        # Corner limestone quoins on all 4 vertical corners
        for qx in (x_left, x_right):
            for qy in (y_front, y_back):
                for qz in (4.15, 5.15, 6.15, 7.15, 8.15):
                    b.box(qx, qy, qz, 0.42, 0.42, 0.52, MAT["limestone"])

        # Shuttered Old Town windows on stories 2 & 3 + terracotta flower boxes
        for fz in (4.45, 7.20):
            b.window_row([-4.1, -1.1, 1.9], y_front, fz, 1.05, 1.55, 0.18, "-Y", MAT["cornice"], MAT["glass_dark"], shutter_rect=MAT["bin_green"])
            b.window_row_side(x_right, [-1.8, 1.0, 3.6], fz, 1.05, 1.55, 0.18, "+X", MAT["cornice"], MAT["glass_dark"], shutter_rect=MAT["bin_green"])
            b.window_row_side(x_left, [-1.2, 2.6], fz, 1.00, 1.45, 0.16, "-X", MAT["cornice"], MAT["glass_dark"])
            b.window_row([-3.6, 1.2], y_back, fz, 1.00, 1.45, 0.16, "+Y", MAT["cornice"], MAT["glass_dark"])
            if fz < 5.0:
                for wx in (-4.1, -1.1, 1.9):
                    b.box(wx, y_front - 0.22, fz - 0.26, 1.15, 0.24, 0.22, MAT["terracotta"])
                    b.box(wx, y_front - 0.22, fz - 0.04, 1.05, 0.22, 0.20, MAT["hedge"])

        # Stepped Old Town cornice & steep hipped terracotta roof
        b.box(bx, by, 9.65, bw + 0.48, bd + 0.48, 0.32, MAT["cornice"])
        b.hip_frustum(bx, by, 9.97, bw + 0.55, bd + 0.55, 3.8, 2.8, 3.45, MAT["terracotta"], top_rect=MAT["brick"])
        # Two cozy roof dormers facing -Y and +X
        b.box(-1.1, y_front + 0.85, 10.35, 1.35, 1.35, 1.35, MAT["sand_plaster"])
        b.box(-1.1, y_front + 0.15, 10.55, 0.85, 0.10, 0.90, MAT["glass_light"])
        b.gable_y(-1.1, y_front + 0.75, 11.70, 1.50, 1.55, 0.65, MAT["cornice"], MAT["terracotta"])

        b.box(x_right - 0.85, 0.9, 10.35, 1.35, 1.35, 1.35, MAT["sand_plaster"])
        b.box(x_right - 0.15, 0.9, 10.55, 0.10, 0.85, 0.90, MAT["glass_light"])
        b.gable_x(x_right - 0.75, 0.9, 11.70, 1.55, 1.50, 0.65, MAT["cornice"], MAT["terracotta"])

        # Tall bakery hearth brick chimney
        b.box(-3.6, 2.8, 12.20, 0.95, 0.95, 1.85, MAT["brick"], top_rect=MAT["cornice"])
        return b

    # =========================================================================
    # 4. eu_modernist_civic_hall — European Modernist Cultural Center / Library
    # =========================================================================
    def build_eu_modernist_civic_hall(far=False):
        b = ArchBuilder("eu_modernist_civic_hall_far" if far else "eu_modernist_civic_hall")

        if far:
            b.box(0.0, 0.0, -0.30, 22.0, 16.0, 0.90, MAT["paving"])
            b.box(0.0, -6.6, 0.10, 11.0, 2.0, 0.50, MAT["limestone"])
            # Recessed ground core + colonnade corners
            b.box(0.0, 1.2, 0.60, 17.6, 10.0, 4.40, MAT["glass_dark"])
            for sx in (-9.6, 9.6):
                for sy in (-5.0, 5.4):
                    b.box(sx, sy, 0.60, 0.95, 0.95, 4.40, MAT["white_clad"])
            # Bold cantilevered upper modernist gallery box
            b.box(0.0, 0.4, 5.00, 20.8, 12.6, 5.80, MAT["limestone"], top_rect=MAT["dark_roof"])
            # Central rising glass atrium lantern
            b.box(0.0, -0.8, 0.60, 7.6, 11.8, 13.40, MAT["glass_light"], top_rect=MAT["light_metal"])
            return b

        # Wide terraced travertine civic plaza plinth (-0.30..0.60 m)
        b.box(0.0, 0.0, -0.30, 22.2, 16.2, 0.90, MAT["paving"], top_rect=MAT["paving"])
        # Broad ceremonial entrance stairs facing -Y
        b.stairs(0.0, -8.1, 0.0, 10.6, 1.8, 0.60, 4, MAT["limestone"])
        # Minimalist civic signage monolith & planted plaza beds
        b.box(-8.6, -6.9, 0.60, 0.55, 1.25, 2.40, MAT["granite_dark"], top_rect=MAT["bronze"])
        for sx in (-7.4, 7.4):
            b.box(sx, -6.8, 0.60, 4.0, 1.4, 0.42, MAT["cornice"], top_rect=MAT["hedge"])
            b.box(sx, -6.8, 1.02, 3.6, 1.0, 0.35, MAT["hedge"])

        # Recessed glazed ground-floor foyer & reading room core (0.60..5.00 m)
        b.box(0.0, 1.4, 0.60, 16.8, 9.4, 4.40, MAT["glass_dark"])
        # Structural mullions on ground foyer
        for mx in (-7.5, -5.0, -2.5, 2.5, 5.0, 7.5):
            b.box(mx, -3.32, 0.60, 0.16, 0.16, 4.40, MAT["dark_metal"])
        # Warm oak acoustic soffit under the cantilevered colonnade overhang
        b.box(0.0, 0.4, 4.85, 20.6, 12.4, 0.20, MAT["wood_ochre"])

        # Monumental perimeter colonnade along front -Y and flank sides (-X/+X)
        col_xs = [-9.6, -6.6, -3.8, 3.8, 6.6, 9.6]
        for cx in col_xs:
            b.box(cx, -5.2, 0.60, 0.58, 0.58, 4.30, MAT["white_clad"])
            b.box(cx,  5.8, 0.60, 0.58, 0.58, 4.30, MAT["white_clad"])
        for cy in (-2.5, 0.2, 2.9):
            b.box(-9.6, cy, 0.60, 0.58, 0.58, 4.30, MAT["white_clad"])
            b.box( 9.6, cy, 0.60, 0.58, 0.58, 4.30, MAT["white_clad"])

        # Flanking cantilevered modernist library/cultural gallery wings (5.05..10.95 m)
        for sx in (-6.8, 6.8):
            b.box(sx, 0.4, 5.05, 7.2, 12.8, 5.90, MAT["limestone"], top_rect=MAT["dark_roof"])
            # Horizontal ribbon glazing band wrapping front & side of reading rooms
            b.box(sx, -6.04, 6.45, 6.2, 0.14, 2.95, MAT["glass_dark"])
            b.box(sx + (3.64 if sx > 0 else -3.64), 0.4, 6.45, 0.14, 11.2, 2.95, MAT["glass_dark"])
            # Vertical timber/bronze brise-soleil shading fins across front ribbon windows
            for fx in (-2.6, -1.7, -0.8, 0.1, 1.0, 1.9, 2.8):
                b.box(sx + fx, -6.14, 6.35, 0.12, 0.34, 3.15, MAT["wood_ochre"])
            for fy in (-4.4, -2.8, -1.2, 0.4, 2.0, 3.6, 5.2):
                b.box(sx + (3.74 if sx > 0 else -3.74), fy, 6.35, 0.34, 0.12, 3.15, MAT["wood_ochre"])
            # Crisp white parapet fascia
            b.box(sx, 0.4, 10.95, 7.45, 13.05, 0.38, MAT["white_clad"], top_rect=MAT["dark_roof"])

        # Central double-height glass atrium & cantilevered clerestory lantern (0.60..14.40 m)
        b.box(0.0, -0.6, 0.60, 6.8, 12.2, 13.60, MAT["glass_light"], top_rect=MAT["light_metal"])
        # Architectural steel portal frames & curtain-wall mullions around the glass atrium
        for ax in (-3.45, -1.72, 0.0, 1.72, 3.45):
            b.box(ax, -6.74, 0.60, 0.22, 0.26, 13.65, MAT["dark_metal"])
            b.box(ax,  5.54, 0.60, 0.22, 0.26, 13.65, MAT["dark_metal"])
        for az in (4.95, 8.20, 11.20, 14.05):
            b.box(0.0, -6.74, az, 7.15, 0.28, 0.24, MAT["dark_metal"])
            b.box(0.0,  5.54, az, 7.15, 0.28, 0.24, MAT["dark_metal"])
            b.box(-3.45, -0.6, az, 0.26, 12.4, 0.24, MAT["dark_metal"])
            b.box( 3.45, -0.6, az, 0.26, 12.4, 0.24, MAT["dark_metal"])
        # Cantilevered glass entry canopy over atrium entrance
        b.box(0.0, -7.65, 4.15, 6.4, 2.0, 0.18, MAT["light_metal"])
        # Atrium roof cap & flanking rooftop skylight monitors + green roof border strips
        b.box(0.0, -0.6, 14.20, 7.35, 12.75, 0.38, MAT["white_clad"], top_rect=MAT["light_metal"])
        for sx in (-6.8, 6.8):
            b.box(sx, 0.4, 11.33, 4.2, 6.4, 0.65, MAT["glass_light"], top_rect=MAT["light_metal"])
            b.box(sx, -4.6, 11.33, 5.8, 1.6, 0.32, MAT["hedge"])
            b.box(sx,  5.4, 11.33, 5.8, 1.6, 0.32, MAT["hedge"])
        return b

    # =========================================================================
    # 5. eu_tram_plaza_kiosk — Historic European Transit Pavilion & Clock Tower
    # =========================================================================
    def build_eu_tram_plaza_kiosk(far=False):
        b = ArchBuilder("eu_tram_plaza_kiosk_far" if far else "eu_tram_plaza_kiosk")

        if far:
            b.box(0.0, 0.0, -0.30, 13.0, 10.4, 0.65, MAT["paving"])
            # Octagonal ticket kiosk + cupola
            b.cylinder(-1.8, -0.6, 0.35, 2.35, 2.35, 3.65, 8, MAT["bin_green"], top_rect=MAT["dark_roof"])
            b.cylinder(-1.8, -0.6, 4.00, 2.65, 0.35, 2.45, 8, MAT["dark_roof"])
            # Cast-iron & glass tram waiting canopy
            b.box(3.3, -0.6, 3.45, 5.6, 3.6, 0.45, MAT["glass_light"], top_rect=MAT["dark_metal"])
            b.box(1.4, -0.6, 0.35, 0.45, 0.45, 3.10, MAT["dark_metal"])
            b.box(5.2, -0.6, 0.35, 0.45, 0.45, 3.10, MAT["dark_metal"])
            # Historic plaza clock tower + spire
            b.box(-4.4, 2.4, 0.35, 2.4, 2.4, 9.65, MAT["limestone"], top_rect=MAT["cornice"])
            b.hip_frustum(-4.4, 2.4, 10.0, 2.4, 2.4, 0.25, 0.25, 3.65, MAT["dark_roof"])
            return b

        # Raised granite-curbed transit island plaza plinth (-0.30..0.35 m)
        b.box(0.0, 0.0, -0.30, 13.2, 10.6, 0.65, MAT["granite_dark"], top_rect=MAT["paving"])
        b.box(0.0, 0.0, 0.35, 12.6, 10.0, 0.06, MAT["paving"])

        # 1) Belle Epoque octagonal ticket & newsstand kiosk at (-1.8, -0.6)
        kx, ky = -1.8, -0.6
        b.cylinder(kx, ky, 0.41, 2.35, 2.35, 1.05, 8, MAT["bin_green"], top_rect=MAT["bronze"])
        b.cylinder(kx, ky, 1.46, 2.48, 2.48, 0.14, 8, MAT["bronze"])          # Service counter ledge
        b.cylinder(kx, ky, 1.60, 2.15, 2.15, 1.85, 8, MAT["glass_light"])     # 360-deg glazed kiosk drum
        # 8 slender corner cast-iron mullions around kiosk
        for i in range(8):
            a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
            b.box(kx + 2.18 * math.cos(a), ky + 2.18 * math.sin(a), 1.55, 0.14, 0.14, 1.95, MAT["dark_metal"])
        # Ornate overhanging scalloped cornice + ribbed bell cupola + bronze finial
        b.cylinder(kx, ky, 3.45, 2.85, 2.85, 0.28, 8, MAT["dark_metal"])
        b.cylinder(kx, ky, 3.73, 2.75, 1.75, 1.10, 8, MAT["dark_roof"])
        b.dome(kx, ky, 4.83, 1.75, 1.55, 8, 3, MAT["bin_green"])
        b.cylinder(kx, ky, 6.35, 0.14, 0.04, 0.90, 6, MAT["bronze"])

        # 2) Cast-iron & glass tram waiting pavilion extending right (x = 0.8..5.8, y = -0.6)
        for sx in (1.1, 3.3, 5.5):
            for sy in (-2.0, 0.8):
                b.cylinder(sx, sy, 0.41, 0.18, 0.12, 0.45, 6, MAT["dark_metal"])
                b.cylinder(sx, sy, 0.86, 0.10, 0.09, 2.55, 6, MAT["dark_metal"])
        # Longitudinal iron beams & arched gable glazed roof
        b.box(3.3, -2.0, 3.38, 5.2, 0.18, 0.22, MAT["dark_metal"])
        b.box(3.3,  0.8, 3.38, 5.2, 0.18, 0.22, MAT["dark_metal"])
        b.gable_x(3.3, -0.6, 3.55, 5.4, 3.6, 1.15, MAT["dark_metal"], MAT["glass_light"])
        b.box(3.3, -0.6, 4.66, 5.4, 0.16, 0.14, MAT["dark_metal"])
        # Wooden slatted waiting benches & transit route display vitrine
        for bx in (2.2, 4.4):
            b.box(bx, -0.6, 0.86, 1.65, 0.55, 0.10, MAT["wood_brown"])
            b.box(bx, -0.36, 0.96, 1.65, 0.08, 0.48, MAT["wood_brown"])
            b.box(bx - 0.65, -0.6, 0.41, 0.10, 0.48, 0.46, MAT["dark_metal"])
            b.box(bx + 0.65, -0.6, 0.41, 0.10, 0.48, 0.46, MAT["dark_metal"])
        # Illuminated tram map board on the right end
        b.box(5.5, -0.6, 1.05, 0.22, 1.85, 2.05, MAT["dark_metal"])
        b.box(5.5, -0.6, 1.25, 0.26, 1.55, 1.65, MAT["white_clad"])

        # 3) Historic plaza clock tower at (-4.4, +2.4), rising to 13.8 m
        tx, ty = -4.4, 2.4
        b.box(tx, ty, 0.41, 2.65, 2.65, 1.60, MAT["granite_dark"], top_rect=MAT["cornice"])
        b.box(tx, ty, 2.01, 2.25, 2.25, 5.20, MAT["limestone"])
        b.box(tx, ty, 4.55, 2.45, 2.45, 0.22, MAT["cornice"])
        b.box(tx, ty, 7.15, 2.55, 2.55, 0.30, MAT["cornice"])
        # Clock housing drum (7.45..9.85 m) with 4-sided white clock dials + bronze bezels + hands
        b.box(tx, ty, 7.45, 2.35, 2.35, 2.40, MAT["brick"], top_rect=MAT["cornice"])
        for ox, oy, sx, sy in [
            (0.0, -1.20, 1.28, 0.10),
            (0.0,  1.20, 1.28, 0.10),
            (-1.20, 0.0, 0.10, 1.28),
            ( 1.20, 0.0, 0.10, 1.28),
        ]:
            b.box(tx + ox, ty + oy, 8.02, sx + (0.14 if sx > 0.5 else 0.0), sy + (0.14 if sy > 0.5 else 0.0), 1.38, MAT["bronze"])
            b.box(tx + ox * 1.04, ty + oy * 1.04, 8.10, sx, sy, 1.22, MAT["white_clad"])
            # Clock hands cross accent
            b.box(tx + ox * 1.08, ty + oy * 1.08, 8.66, 0.08 if sx > 0.5 else 0.06, 0.08 if sy > 0.5 else 0.06, 0.45, MAT["dark_metal"])
        # Steep copper/slate spire + bronze weathervane finial
        b.box(tx, ty, 9.85, 2.68, 2.68, 0.28, MAT["cornice"])
        b.hip_frustum(tx, ty, 10.13, 2.35, 2.35, 0.18, 0.18, 3.05, MAT["bin_green"])
        b.cylinder(tx, ty, 13.18, 0.08, 0.03, 0.72, 6, MAT["bronze"])

        # Period Belle Epoque cast-iron plaza lamp posts at corners
        for lx, ly in ((-5.8, -4.2), (5.8, -4.2), (5.8, 4.2)):
            b.cylinder(lx, ly, 0.41, 0.16, 0.08, 2.65, 6, MAT["dark_metal"])
            b.dome(lx, ly, 3.06, 0.22, 0.34, 6, 2, MAT["white_clad"])
        return b

    # =========================================================================
    # 6. eu_canal_rowhouse — Tall Narrow Dutch Stepped-Gable Canal Rowhouse Pair
    # =========================================================================
    def build_eu_canal_rowhouse(far=False):
        b = ArchBuilder("eu_canal_rowhouse_far" if far else "eu_canal_rowhouse")

        if far:
            b.box(0.0, 0.0, -0.30, 12.6, 12.0, 0.90, MAT["granite_dark"], top_rect=MAT["paving"])
            # Left tall narrow house + stepped gable & pitched roof
            b.box(-2.95, 0.5, 0.60, 5.5, 9.4, 12.2, MAT["brick"])
            b.gable_y(-2.95, 0.5, 12.8, 5.5, 9.4, 5.4, MAT["brick"], MAT["dark_roof"])
            b.box(-2.95, -4.25, 12.8, 4.6, 0.45, 3.6, MAT["brick"])
            # Right tall narrow house + stepped bell gable & pitched roof
            b.box( 2.95, 0.5, 0.60, 5.5, 9.4, 13.0, MAT["wood_red"])
            b.gable_y( 2.95, 0.5, 13.6, 5.5, 9.4, 5.2, MAT["wood_red"], MAT["terracotta"])
            b.box( 2.95, -4.25, 13.6, 4.2, 0.45, 4.0, MAT["wood_red"])
            # Twin chimneys
            b.box(-4.6, 1.5, 17.2, 0.75, 0.75, 1.5, MAT["brick"])
            b.box( 4.6, 1.5, 17.2, 0.75, 0.75, 1.5, MAT["brick"])
            return b

        # Brick/granite canal quay plinth (-0.30..0.60 m) + iron mooring bollards along -Y quay edge
        b.box(0.0, 0.0, -0.30, 12.8, 12.2, 0.90, MAT["granite_dark"], top_rect=MAT["paving"])
        for bx in (-4.8, 0.0, 4.8):
            b.cylinder(bx, -5.65, 0.60, 0.14, 0.12, 0.65, 6, MAT["dark_metal"])
            b.cylinder(bx, -5.65, 1.25, 0.18, 0.16, 0.12, 6, MAT["dark_metal"])

        # ---------------------------------------------------------------------
        # LEFT HOUSE (x = -2.95): Classic Amsterdam Dark-Brick Trapgevel (Stepped Gable)
        # ---------------------------------------------------------------------
        lx = -2.95
        b.box(lx, 0.5, 0.60, 5.65, 9.4, 1.35, MAT["granite_dark"])   # Souterrain plinth
        b.box(lx, 0.5, 1.95, 5.65, 9.4, 10.85, MAT["brick"])          # 4-story brick shaft
        # Sandstone horizontal bandcourses
        for sz in (1.92, 5.05, 7.85, 10.55, 12.75):
            b.box(lx, -4.22, sz, 5.75, 0.18, 0.16, MAT["limestone"])
        # Raised stone stoop steps & dark-green Dutch merchant door
        b.stairs(lx - 1.55, -5.35, 0.60, 1.55, 1.15, 1.25, 4, MAT["paving"])
        b.box(lx - 2.28, -4.85, 1.45, 0.08, 1.15, 0.85, MAT["dark_metal"])
        b.box(lx - 1.55, -4.25, 1.85, 1.05, 0.16, 2.35, MAT["bin_green"])
        b.box(lx - 1.55, -4.28, 3.65, 0.92, 0.16, 0.52, MAT["glass_light"])  # Fanlight transom
        # Ground-floor tall parlor windows right of stoop + basement window
        b.window_row([lx + 0.35, lx + 1.80], -4.2, 2.15, 1.02, 2.20, 0.18, "-Y", MAT["white_clad"], MAT["glass_light"])
        b.box(lx + 1.05, -4.25, 0.85, 1.60, 0.14, 0.72, MAT["glass_dark"])

        # Upper 3 stories of tall multi-pane Dutch sash windows (front & rear)
        for fz, wh in ((5.35, 2.05), (8.15, 1.95), (10.85, 1.65)):
            b.window_row([lx - 1.65, lx, lx + 1.65], -4.2, fz, 1.00, wh, 0.18, "-Y", MAT["white_clad"], MAT["glass_light"])
            b.window_row([lx - 1.50, lx + 1.50], 5.2, fz, 1.05, wh, 0.16, "+Y", MAT["white_clad"], MAT["glass_dark"])

        # Steep pitched dark-slate roof behind the stepped gable
        b.gable_y(lx, 0.65, 12.80, 5.55, 8.95, 5.20, MAT["brick"], MAT["dark_roof"])
        # Iconic 5-tier brick Trapgevel (Stepped Gable) with white sandstone coping stones
        tiers_l = [
            (12.80, 5.65, 1.15),
            (13.95, 4.55, 1.15),
            (15.10, 3.45, 1.15),
            (16.25, 2.35, 1.15),
            (17.40, 1.25, 1.15),
        ]
        for tz, tw, th in tiers_l:
            b.box(lx, -4.15, tz, tw, 0.52, th, MAT["brick"])
            b.box(lx, -4.15, tz + th - 0.10, tw + 0.18, 0.62, 0.14, MAT["cornice"])
        # Attic loading hatch with red shutters & protruding wooden hoisting beam (hijsbalk)
        b.box(lx, -4.44, 13.35, 1.15, 0.14, 1.75, MAT["wood_red"])
        b.box(lx, -4.46, 13.30, 1.32, 0.16, 0.14, MAT["white_clad"])
        b.box(lx, -4.85, 17.65, 0.22, 1.35, 0.22, MAT["wood_brown"])
        b.box(lx, -5.42, 17.25, 0.12, 0.12, 0.45, MAT["dark_metal"])  # Hoist hook

        # ---------------------------------------------------------------------
        # RIGHT HOUSE (x = +2.95): Warm Red-Brick Neck/Stepped Gable (Halsgevel)
        # ---------------------------------------------------------------------
        rx = 2.95
        b.box(rx, 0.5, 0.60, 5.65, 9.4, 1.50, MAT["limestone"])       # Raised sandstone base
        b.box(rx, 0.5, 2.10, 5.65, 9.4, 11.40, MAT["wood_red"])       # Distinct warm merchant brick
        for sz in (2.08, 5.25, 8.20, 11.05, 13.45):
            b.box(rx, -4.22, sz, 5.75, 0.18, 0.18, MAT["cornice"])
        # Stoop stairs on the right side + crimson door
        b.stairs(rx + 1.55, -5.35, 0.60, 1.55, 1.15, 1.35, 4, MAT["paving"])
        b.box(rx + 2.28, -4.85, 1.50, 0.08, 1.15, 0.85, MAT["dark_metal"])
        b.box(rx + 1.55, -4.25, 1.95, 1.05, 0.16, 2.40, MAT["red_accent"])
        b.box(rx + 1.55, -4.28, 3.78, 0.92, 0.16, 0.52, MAT["glass_light"])
        b.window_row([rx - 1.80, rx - 0.35], -4.2, 2.25, 1.02, 2.25, 0.18, "-Y", MAT["white_clad"], MAT["glass_dark"])
        b.box(rx - 1.05, -4.25, 0.90, 1.60, 0.14, 0.72, MAT["glass_dark"])

        # Upper 3 stories of tall narrow canal sash windows (front & rear)
        for fz, wh in ((5.55, 2.10), (8.50, 2.00), (11.35, 1.75)):
            b.window_row([rx - 1.65, rx, rx + 1.65], -4.2, fz, 1.00, wh, 0.18, "-Y", MAT["white_clad"], MAT["glass_dark"])
            b.window_row([rx - 1.50, rx + 1.50], 5.2, fz, 1.05, wh, 0.16, "+Y", MAT["white_clad"], MAT["glass_light"])

        # Steep terracotta pitched roof behind the right neck/stepped gable
        b.gable_y(rx, 0.65, 13.50, 5.55, 8.95, 5.20, MAT["wood_red"], MAT["terracotta"])
        # Ornate Dutch Neck-Stepped Gable (Halsgevel) with scrolled sandstone volute brackets + pediment
        b.box(rx, -4.15, 13.50, 5.65, 0.52, 0.95, MAT["wood_red"])
        b.box(rx, -4.15, 14.40, 5.82, 0.62, 0.16, MAT["cornice"])
        b.box(rx, -4.15, 14.45, 2.75, 0.52, 3.65, MAT["wood_red"])    # Tall central neck
        # Flanking sandstone volute scrolls stepping down from neck to eaves
        for sgn in (-1.0, 1.0):
            b.box(rx + sgn * 1.82, -4.15, 14.45, 0.92, 0.44, 1.95, MAT["cornice"])
            b.box(rx + sgn * 2.42, -4.15, 14.45, 0.62, 0.42, 0.95, MAT["cornice"])
        # Crowning triangular sandstone pediment & hoisting beam
        b.gable_y(rx, -4.15, 18.10, 3.05, 0.64, 1.15, MAT["cornice"], MAT["cornice"])
        b.box(rx, -4.44, 14.85, 1.18, 0.14, 1.85, MAT["glass_light"])
        b.box(rx, -4.46, 14.80, 1.36, 0.16, 0.14, MAT["white_clad"])
        b.box(rx, -4.85, 17.85, 0.22, 1.35, 0.22, MAT["wood_brown"])
        b.box(rx, -5.42, 17.45, 0.12, 0.12, 0.45, MAT["dark_metal"])

        # Side brick party-wall chimneys rising above the dual roofs
        b.box(-5.35, 1.4, 16.4, 0.78, 0.78, 2.15, MAT["brick"], top_rect=MAT["cornice"])
        b.box( 5.35, 1.4, 17.0, 0.78, 0.78, 2.15, MAT["brick"], top_rect=MAT["cornice"])
        return b

    BUILDERS = [
        ("eu_haussmann_corner",     build_eu_haussmann_corner),
        ("eu_courtyard_perimeter",  build_eu_courtyard_perimeter),
        ("eu_corner_bakery_cafe",   build_eu_corner_bakery_cafe),
        ("eu_modernist_civic_hall", build_eu_modernist_civic_hall),
        ("eu_tram_plaza_kiosk",     build_eu_tram_plaza_kiosk),
        ("eu_canal_rowhouse",       build_eu_canal_rowhouse),
    ]

    mesh_dir = os.path.join(mod_root, "Source", "Meshes")
    os.makedirs(mesh_dir, exist_ok=True)
    report = []

    for name, fn in BUILDERS:
        lod0_path = os.path.join(mesh_dir, f"{name}.fbx")
        lod1_path = os.path.join(mesh_dir, f"{name}_far.fbx")

        s0 = fn(far=False).finish_and_export(lod0_path)
        s1 = fn(far=True).finish_and_export(lod1_path)
        assert s1["triangles"] <= 150, f"{name}_far exceeds 150 tris: {s1['triangles']}"

        report.append({"item": name, "lod0": s0, "lod1": s1})
        print(
            f"[OK] {name}: LOD0={s0['triangles']} tris ({s0['bounds_m']['width_x']}x"
            f"{s0['bounds_m']['depth_y']}x{s0['bounds_m']['height_z']}m), "
            f"LOD1={s1['triangles']} tris"
        )

    os.makedirs(os.path.dirname(stats_json), exist_ok=True)
    with open(stats_json, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(f"ALL_6_EUROPEAN_PROPS_EXPORTED -> {stats_json}")


def run_blender_preview(mod_root: str, out_png: str):
    import bpy
    from mathutils import Vector

    mesh_dir = os.path.join(mod_root, "Source", "Meshes")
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

    # Warm European evening-slate architectural studio backdrop
    world = bpy.data.worlds.new("EuroStudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.14, 0.18, 0.24, 1.0)
        bg.inputs[1].default_value = 0.95

    # Ground studio plane
    bpy.ops.mesh.primitive_plane_add(size=240.0, location=(0, 0, -0.32))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("GroundMat")
    gmat.use_nodes = True
    bsdf = gmat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.17, 0.20, 0.24, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.88
    ground.data.materials.append(gmat)

    # Import all 6 European props in a balanced 3x2 architectural showcase diorama
    spacing_x = 25.5
    spacing_y = 22.0
    for idx, (name, _label, rgba) in enumerate(ITEMS_META):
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
        nt = mat.node_tree
        bsdf = nt.nodes.get("Principled BSDF")
        # Multiply ambient occlusion into base color for crisp architectural crevice depth
        ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
        ao.samples = 8
        ao.inputs["Distance"].default_value = 2.2
        ao.inputs["Color"].default_value = rgba
        mix = nt.nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 0.55
        mix.inputs[6].default_value = rgba
        nt.links.new(ao.outputs["AO"], mix.inputs[7])
        if bsdf:
            nt.links.new(mix.outputs[2], bsdf.inputs["Base Color"])
            bsdf.inputs["Roughness"].default_value = 0.60

        for obj in imported:
            obj.location = Vector((px, py, 0.0))
            if obj.type == 'MESH':
                obj.data.materials.clear()
                obj.data.materials.append(mat)

    # Golden key sun + cool azure fill sun
    sun_data = bpy.data.lights.new("KeySun", type='SUN')
    sun_data.energy = 4.0
    sun_data.color = (1.0, 0.94, 0.85)
    sun_obj = bpy.data.objects.new("KeySun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(46), math.radians(14), math.radians(-36))

    fill_data = bpy.data.lights.new("FillSun", type='SUN')
    fill_data.energy = 1.3
    fill_data.color = (0.72, 0.84, 1.0)
    fill_obj = bpy.data.objects.new("FillSun", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(60), math.radians(-12), math.radians(138))

    # Orthographic isometric camera framing all 6 European buildings cleanly
    cam_data = bpy.data.cameras.new("IsoCam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 88.0
    cam_obj = bpy.data.objects.new("IsoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_pos = Vector((52.0, -68.0, 56.0))
    target = Vector((0.0, 1.5, 4.5))
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = (target - cam_pos).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    os.makedirs(os.path.dirname(out_png), exist_ok=True)
    scene.render.filepath = out_png
    bpy.ops.render.render(write_still=True)
    print("PREVIEW_RENDERED_OK", out_png)


def run_blender_verify_fbx(mod_root: str, verify_json: str):
    import bpy

    mesh_dir = os.path.join(mod_root, "Source", "Meshes")
    results = []
    for name, _label, _rgba in ITEMS_META:
        for suffix in ("", "_far"):
            fname = f"{name}{suffix}.fbx"
            fpath = os.path.join(mesh_dir, fname)
            assert os.path.isfile(fpath), f"Missing FBX: {fpath}"
            size = os.path.getsize(fpath)
            assert size > 1024, f"FBX too small: {fpath} ({size} bytes)"
            with open(fpath, "rb") as fb:
                hdr = fb.read(27)
            assert hdr[:21] == b"Kaydara FBX Binary  \x00", f"Not Binary FBX: {fname}"
            fbx_ver = struct.unpack("<I", hdr[23:27])[0]
            assert fbx_ver == 7400, f"Unexpected FBX version {fbx_ver} in {fname}"

            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.fbx(filepath=fpath)
            meshes = [o for o in bpy.data.objects if o.type == 'MESH']
            assert len(meshes) == 1, f"{fname}: expected 1 mesh object, got {len(meshes)}"
            m = meshes[0].data
            m.calc_loop_triangles()
            tris = len(m.loop_triangles)
            verts = len(m.vertices)
            assert tris > 0 and verts > 0, f"{fname}: empty imported mesh"
            assert len(m.uv_layers) == 1, f"{fname}: expected 1 UV layer, got {len(m.uv_layers)}"
            u_vals = [d.uv.x for d in m.uv_layers[0].data]
            v_vals = [d.uv.y for d in m.uv_layers[0].data]
            assert min(u_vals) >= -1e-4 and max(u_vals) <= 1.0001, f"{fname}: U out of bounds"
            assert min(v_vals) >= -1e-4 and max(v_vals) <= 1.0001, f"{fname}: V out of bounds"
            if suffix == "_far":
                assert tris <= 150, f"{fname}: LOD1 exceeds 150 tris ({tris})"
            results.append({
                "file": fname,
                "bytes": size,
                "fbx_version": fbx_ver,
                "mesh_objects": len(meshes),
                "vertices": verts,
                "triangles": tris,
                "uv_layers": len(m.uv_layers),
                "uv_bounds": [round(min(u_vals), 4), round(min(v_vals), 4), round(max(u_vals), 4), round(max(v_vals), 4)],
                "ok": True,
            })
            print(f"[VERIFIED FBX] {fname}: {size} B, FBX {fbx_ver}, {tris} tris, {verts} verts, UV OK")

    with open(verify_json, "w", encoding="utf-8") as f:
        json.dump(results, f, indent=2)
    print(f"FBX_ROUNDTRIP_VERIFIED_12_OF_12 -> {verify_json}")


# =============================================================================
# PYTHON FINALIZE STAGE: mod.json, Source/*.json, preview.png, LICENSE-EVIDENCE.md
# =============================================================================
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


def run_finalize(mod_root_str: str, raw_png: str, stats_json: str, verify_json: str):
    from PIL import Image, ImageDraw

    mod_root = Path(mod_root_str)
    source_dir = mod_root / "Source"
    source_dir.mkdir(parents=True, exist_ok=True)

    # 1. Write mod.json
    assert len(MOD_ID) == 32 and all(c in "0123456789abcdef" for c in MOD_ID) and MOD_ID.startswith("c5a70003")
    mod_json = {
        "id": MOD_ID,
        "title": MOD_TITLE,
        "description": MOD_DESC,
        "author": "KooshaPari",
        "version": "1.0",
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    mod_json_path = mod_root / "mod.json"
    mod_json_path.write_text(json.dumps(mod_json, indent=2) + "\n", encoding="utf-8")

    # 2. Write 6 Source/<item>.json definitions
    for item_name, _label, _rgba in ITEMS_META:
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
        (source_dir / f"{item_name}.json").write_text(json.dumps(item_def, indent=2) + "\n", encoding="utf-8")

    # 3. Composite crisp European architectural banner onto 1024x1024 Cycles preview -> preview.png (< 1 MB)
    img = Image.open(raw_png).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    draw.rectangle([0, 0, 1024, 138], fill=(16, 22, 32, 222))
    draw.rectangle([0, 134, 1024, 138], fill=(208, 158, 76, 255))
    draw.rectangle([0, 944, 1024, 1024], fill=(16, 22, 32, 222))
    draw.rectangle([0, 944, 1024, 947], fill=(208, 158, 76, 255))

    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(38)
    f_sub = load_font(21)
    f_foot = load_font(18)

    draw.text((36, 24), "CSM: WORLD STYLES & CIVIC VARIETY", fill=(246, 248, 251), font=f_title)
    draw.text((38, 82), "PACK C  |  EUROPEAN HISTORIC & PERIMETER-BLOCK MIXED-USE  (6 PROPS + LOD1)", fill=(224, 182, 104), font=f_sub)
    draw.text(
        (36, 972),
        "Haussmann Corner · Courtyard Block · Bakery Cafe · Civic Hall · Tram Kiosk · Canal Rowhouse  |  CC0-1.0 KooshaPari",
        fill=(214, 222, 232),
        font=f_foot,
    )

    preview_path = mod_root / "preview.png"
    img.save(preview_path, format="PNG", optimize=True)
    sz = preview_path.stat().st_size
    if sz >= 1000000:
        img = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
        img.save(preview_path, format="PNG", optimize=True)
        sz = preview_path.stat().st_size
    assert sz < 1048576, f"preview.png exceeds 1 MB: {sz} bytes"
    with Image.open(preview_path) as chk:
        assert chk.size == (1024, 1024), f"preview.png unexpected size: {chk.size}"

    # 4. Validate all JSON files & cross-references
    parsed_mod = json.loads(mod_json_path.read_text(encoding="utf-8"))
    assert parsed_mod["id"] == MOD_ID and parsed_mod["author"] == "KooshaPari"
    for item_name, _label, _rgba in ITEMS_META:
        jp = source_dir / f"{item_name}.json"
        obj = json.loads(jp.read_text(encoding="utf-8"))
        assert obj["category"] == "prop"
        vals = {v["key"]: v["value"] for v in obj["values"]}
        for k in ("mesh", "far"):
            ref = source_dir / vals[k]
            assert ref.is_file() and ref.stat().st_size > 1024, f"Invalid referenced mesh {ref}"

    # 5. Compute SHA-256 of EVERY file in mod_root (excluding LICENSE-EVIDENCE.md itself)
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
            "author": "KooshaPari",
            "license": "CC0-1.0",
            "provenance": "100% clean-room procedurally generated original asset",
        })

    stats_data = json.loads(Path(stats_json).read_text(encoding="utf-8")) if Path(stats_json).is_file() else []
    verify_data = json.loads(Path(verify_json).read_text(encoding="utf-8")) if Path(verify_json).is_file() else []
    now_utc = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    lines = [
        f"# LICENSE-EVIDENCE — Mod 7 Pack C (`{MOD_FOLDER}`)",
        "",
        "## Provenance & Authorship Attestation",
        "",
        f"- **Package**: `{MOD_TITLE}`",
        f"- **Mod Folder / ID**: `{MOD_FOLDER}` / `{MOD_ID}`",
        "- **Author**: `KooshaPari`",
        "- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)",
        f"- **Generated (UTC)**: `{now_utc}`",
        "- **Build Host**: `[desk-win]` (native Windows)",
        "- **Toolchain**:",
        "  - Geometry & Round-Trip Verification: `Blender 5.3.0` (`generate_pack_c.py` — 100% clean-room `bmesh` procedural architecture, Binary FBX 7400)",
        "  - Preview Render: `Blender 5.3.0` Cycles CPU + `Python 3.14` / `Pillow` (`generate_pack_c.py`)",
        "  - CSM Build Status: Source-ready staged deliverables prepared for serialized batch `-modbuild` / `-modcheck` (`Citystate Metropolis.exe` intentionally not invoked during parallel asset generation)",
        "- **Clean-Room IP Statement**:",
        "  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.",
        "  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via verified opaque (`minA=255`) UV coordinates only; no `Prop_0` texture files are bundled.",
        "",
        "## Asset Inventory & SHA-256 Checksums",
        "",
        "| Relative Path | Kind | Bytes | Author | License | SHA-256 |",
        "|---|---|---:|---|---|---|",
    ]
    for r in records:
        lines.append(f"| `{r['path']}` | `{r['kind']}` | {r['bytes']} | `{r['author']}` | `{r['license']}` | `{r['sha256']}` |")

    lines += [
        "",
        "## Machine-Readable Manifest (JSON)",
        "",
        "```json",
        json.dumps({
            "schema": "csm-license-evidence/v1",
            "modId": MOD_ID,
            "modFolder": MOD_FOLDER,
            "author": "KooshaPari",
            "spdxLicense": "CC0-1.0",
            "generatedUtc": now_utc,
            "host": "desk-win",
            "csmBuildStatus": "ready-for-serialized-batch-modbuild",
            "assets": records,
            "meshStats": stats_data,
            "fbxRoundtripVerification": verify_data,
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
        "mod_root": str(mod_root),
        "mod_id": MOD_ID,
        "preview_bytes": sz,
        "file_count": len(records),
        "fbx_count": sum(1 for r in records if r["kind"] == "procedural_mesh"),
        "json_count": sum(1 for r in records if r["kind"] == "mod_metadata_or_item_def"),
        "evidence_path": str(ev_path),
        "evidence_sha256": sha256_file(ev_path),
        "assets": records,
    }
    print(json.dumps(summary, indent=2))


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else argv[1:]
    if not args:
        print("Usage: generate_pack_c.py [meshes|preview|verify_fbx|finalize] ...")
        sys.exit(2)

    cmd = args[0]
    if cmd == "meshes":
        run_blender_meshes(args[1], args[2])
    elif cmd == "preview":
        run_blender_preview(args[1], args[2])
    elif cmd == "verify_fbx":
        run_blender_verify_fbx(args[1], args[2])
    elif cmd == "finalize":
        run_finalize(args[1], args[2], args[3], args[4])
    else:
        raise ValueError(f"Unknown command: {cmd}")


if __name__ == "__main__":
    main()
