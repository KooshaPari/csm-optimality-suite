"""
Clean-Room Procedural Generator for Mod 7 Pack E (csm.pack.defense)
Cold War to Today's Modern Defense, Fortification & Combined-Arms Kit
for Citystate Metropolis & Mod 8 (Civis Metropolis).

Author: KooshaPari
License: CC0-1.0 Universal (100% clean-room original procedural geometry)

Conventions (Citystate Metropolis Docs/Blender.md, Docs/Content.md & Pack A verified baseline):
  - Blender 5.3.0 headless Binary FBX (7400) export
  - Metric units (1 Blender unit = 1 metre), +Z up, front facing -Y, +X right
  - World origin (0, 0, 0) at ground center with -0.30 m foundation plinth skirt for sloped terrain
  - Single UVMap strictly inside verified opaque (minA=255) Prop_0 8x8 atlas regions
  - Outward-facing normals, closed manifold primitives, zero loose geometry
  - Each prop has LOD0 (<item>.fbx) + LOD1 far model (<item>_far.fbx, strictly <= 150 triangles)

Usage:
  1) Meshes (Blender):
     blender.exe -b --python generate_pack_e.py -- --mode meshes --mod-root <mod_dir> --stats-out <stats.json>
  2) Cycles Preview Render (Blender):
     blender.exe -b --python generate_pack_e.py -- --mode render --mod-root <mod_dir> --raw-render <raw.png>
  3) Metadata, Banner Preview, Verification & LICENSE-EVIDENCE.md (Python 3 + Pillow):
     python generate_pack_e.py --mode finalize --mod-root <mod_dir> --raw-render <raw.png> --stats-in <stats.json>
"""

import argparse
import hashlib
import json
import math
import os
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path

MOD_ID = "c5a70005d9e24b71a84f3c6e1b902d5e"
MOD_FOLDER = "csm.pack.defense"
MOD_TITLE = "CSM: Civis Metropolis \u2014 Pack E (Cold War to Modern Defense & Fortification Kit)"
MOD_DESCRIPTION = (
    "Eight clean-room original Cold-War-to-modern military, fortification, and combined-arms props "
    "for Citystate Metropolis and Mod 8 (Civis Metropolis): Reinforced FOB Command HQ, Layered "
    "Air-Defense SAM Launcher Pad, Modern MBT Hull-Down Revetment, Military Logistics & Munitions "
    "Depot, Hardened Aircraft Shelter (HAS), Tactical Helipad & Refuel Pad, Highway Customs & "
    "Military Checkpoint, and Coastal Naval Patrol Pier & Anti-Ship Missile Battery. Includes "
    "LOD1 far models. CC0-1.0 by KooshaPari."
)
AUTHOR = "KooshaPari"
LICENSE_SPDX = "CC0-1.0"

ITEMS = [
    ("def_command_hq",           (0.56, 0.58, 0.54, 1.0)),
    ("def_sam_launcher_pad",     (0.42, 0.49, 0.37, 1.0)),
    ("def_mbt_revetment",        (0.64, 0.59, 0.48, 1.0)),
    ("def_supply_depot",         (0.50, 0.54, 0.48, 1.0)),
    ("def_airbase_hangar",       (0.58, 0.60, 0.62, 1.0)),
    ("def_helipad_fob",          (0.46, 0.50, 0.54, 1.0)),
    ("def_border_checkpoint",    (0.62, 0.64, 0.66, 1.0)),
    ("def_coastal_pier_battery", (0.48, 0.53, 0.58, 1.0)),
]

CC0_TEXT = """Creative Commons Legal Code \u2014 CC0 1.0 Universal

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


# Verified opaque (minA=255) Prop_0 atlas sub-regions (reused from Pack A verified probe)
MAT = {
    "limestone": atlas_rect(7, 4),                            # warm neutral concrete/limestone
    "cornice": atlas_rect(2, 5),                              # concrete trim/moulding
    "paving": atlas_rect(3, 5),                               # concrete slab paving
    "sand_plaster": atlas_rect(5, 1, 0.05, 0.95, 0.55, 0.95), # Hesco desert sandbag/gabion tan
    "granite_dark": atlas_rect(6, 4, 0.05, 0.95, 0.55, 0.95), # dark fortified concrete blocks
    "concrete_stain": atlas_rect(5, 4),                       # heavy weathered bunker concrete
    "glass_light": atlas_rect(7, 0, 0.05, 0.95, 0.55, 0.95),  # blue-grey ballistic glass
    "glass_dark": atlas_rect(7, 0, 0.05, 0.95, 0.05, 0.45),   # dark armored vision slit glass
    "dark_roof": atlas_rect(1, 1),                            # dark grey standing seam / track steel
    "white_clad": atlas_rect(0, 1),                           # white markings / radome / stripes
    "light_metal": atlas_rect(1, 5),                          # light galvanized sheet / alloy
    "dark_metal": atlas_rect(0, 5),                           # dark gunmetal / armored steel
    "steel": atlas_rect(7, 5, 0.55, 0.95, 0.05, 0.95),        # solid structural steel strip
    "galv_rivet": atlas_rect(4, 3),                           # riveted blast doors & hatches
    "bronze": atlas_rect(7, 1, 0.55, 0.95, 0.05, 0.45),       # brass / copper comms accents
    "solar": atlas_rect(6, 1, 0.05, 0.95, 0.55, 0.95),        # solar photovoltaic array
    "tank_steel": atlas_rect(6, 1, 0.05, 0.95, 0.05, 0.45),   # welded fuel tank shell
    "asphalt": atlas_rect(6, 3),                              # dark asphalt tarmac / roadway
    "wood_ochre": atlas_rect(1, 0),                           # timber ammo crates / pallets
    "wood_brown": atlas_rect(2, 0),                           # dark pier fender timber
    "brick": atlas_rect(4, 4, 0.05, 0.95, 0.55, 0.95),        # dark masonry / earthen berm
    "cont_red": atlas_rect(5, 2, 0.05, 0.45, 0.05, 0.95),     # rust-red ISO shipping container
    "cont_olive": atlas_rect(6, 2, 0.05, 0.95, 0.55, 0.95),   # NATO olive drab armor/container
    "cont_blue": atlas_rect(6, 2, 0.05, 0.95, 0.05, 0.45),    # naval / UN blue container
    "red_accent": atlas_rect(7, 2, 0.05, 0.45, 0.05, 0.45),   # warning red / missile nose / boom
    "bin_green": atlas_rect(1, 2, 0.05, 0.45, 0.55, 0.95),    # open-lane green indicator
    "hazard": atlas_rect(4, 6, 0.05, 0.45, 0.55, 0.95),       # yellow-black hazard stripe
    "hedge": atlas_rect(4, 7),                                # camo / earth-covered berm turf
}


# =============================================================================
# BLENDER MESH GENERATION
# =============================================================================
def run_meshes_mode(mod_root: str, stats_out: str):
    import bpy
    import bmesh
    from mathutils import Euler, Vector

    class DefenseBuilder:
        """Clean procedural bmesh builder with planar Prop_0 UV mapping & closed shells."""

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

        def frustum_box(
            self, cx, cy, z0, bx, by, tx, ty, h, rect,
            top_rect=None, rot_z=0.0, off_tx=0.0, off_ty=0.0
        ):
            """Closed tapered trapezoid prism (battered walls, sloped armor, berms)."""
            bhx, bhy = bx * 0.5, by * 0.5
            thx, thy = tx * 0.5, ty * 0.5
            local = [
                Vector((-bhx, -bhy, 0.0)),
                Vector(( bhx, -bhy, 0.0)),
                Vector(( bhx,  bhy, 0.0)),
                Vector((-bhx,  bhy, 0.0)),
                Vector((off_tx - thx, off_ty - thy, h)),
                Vector((off_tx + thx, off_ty - thy, h)),
                Vector((off_tx + thx, off_ty + thy, h)),
                Vector((off_tx - thx, off_ty + thy, h)),
            ]
            rot = Euler((0.0, 0.0, rot_z), 'XYZ').to_matrix()
            origin = Vector((cx, cy, z0))
            pts = [origin + rot @ v for v in local]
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

        def cylinder(
            self, cx, cy, z0, r_bot, r_top, h, segs, rect,
            top_rect=None, rot_x=0.0, rot_y=0.0, rot_z=0.0
        ):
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
                b0 = r * segs
                b1 = (r + 1) * segs
                for s in range(segs):
                    sn = (s + 1) % segs
                    faces.append((b0 + s, b0 + sn, b1 + sn, b1 + s))
            tb = (rings - 1) * segs
            for s in range(segs):
                sn = (s + 1) % segs
                faces.append((tb + s, tb + sn, apex_idx))
            return self._add_poly_mesh(pts, faces, rect)

        def arch_vault(self, cx, cy, z0, span_x, length_y, wall_h, arch_h, segs, wall_rect, roof_rect):
            """Closed convex barrel-vault arch prism running along Y (hangars, ammo igloos)."""
            rx = span_x * 0.5
            hy = length_y * 0.5
            profile = []
            if wall_h > 1e-4:
                profile.append((-rx, 0.0))
            for i in range(segs + 1):
                a = math.pi * (1.0 - i / float(segs))
                profile.append((rx * math.cos(a), wall_h + arch_h * math.sin(a)))
            if wall_h > 1e-4:
                profile.append((rx, 0.0))

            n = len(profile)
            pts = []
            for px, pz in profile:
                pts.append((cx + px, cy - hy, z0 + pz))
            for px, pz in profile:
                pts.append((cx + px, cy + hy, z0 + pz))

            faces = []
            frects = {}
            # Front cap (-Y) and Back cap (+Y)
            faces.append(tuple(range(n)))
            frects[0] = wall_rect
            faces.append(tuple(range(2 * n - 1, n - 1, -1)))
            frects[1] = wall_rect
            # Side/arch facets
            for i in range(n):
                j = (i + 1) % n
                fidx = len(faces)
                faces.append((i, j, n + j, n + i))
                # Bottom closing edge is i == n-1 -> j == 0
                if i == n - 1:
                    frects[fidx] = wall_rect
                else:
                    frects[fidx] = roof_rect
            return self._add_poly_mesh(pts, faces, roof_rect, frects)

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
                assert 0.0 <= d.uv.x <= 1.0 and 0.0 <= d.uv.y <= 1.0, (
                    f"{self.name}: UV out of bounds {d.uv}"
                )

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

    # =========================================================================
    # 1. def_command_hq - Reinforced Forward Operating Base Command HQ
    # =========================================================================
    def build_def_command_hq(far=False):
        b = DefenseBuilder("def_command_hq_far" if far else "def_command_hq")
        if far:
            b.box(0.0, 0.0, -0.30, 19.6, 15.0, 0.75, MAT["paving"])
            b.frustum_box(0.0, 0.6, 0.45, 14.8, 10.6, 13.4, 9.4, 4.4, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
            b.box(0.0, -4.6, 0.45, 4.6, 2.2, 3.6, MAT["granite_dark"])
            b.frustum_box(0.0, 1.0, 4.85, 8.8, 6.2, 8.0, 5.6, 2.6, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
            b.cylinder(4.8, 2.4, 4.85, 0.35, 0.16, 11.4, 6, MAT["steel"])
            b.cylinder(-3.6, 1.4, 7.45, 1.3, 1.1, 1.8, 6, MAT["white_clad"])
            return b

        # Reinforced concrete compound apron (-0.30 to 0.45 m)
        b.box(0.0, 0.0, -0.30, 20.0, 15.2, 0.75, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Front vehicle/personnel hazard apron strip
        b.box(0.0, -6.5, 0.45, 7.2, 1.8, 0.08, MAT["hazard"])

        # Main battered brutalist reinforced concrete command bunker
        b.frustum_box(
            0.0, 0.8, 0.45, 15.0, 10.8, 13.6, 9.6, 4.45,
            MAT["concrete_stain"], top_rect=MAT["granite_dark"]
        )
        # Concrete blast-rib buttresses on left & right flanks
        for sx in (-7.25, 7.25):
            for by in (-2.4, 0.8, 4.0):
                b.frustum_box(sx, by, 0.45, 1.1, 0.9, 0.45, 0.7, 4.2, MAT["granite_dark"])

        # Armored entrance vestibule & double sliding steel blast doors facing -Y
        b.box(0.0, -4.85, 0.45, 5.2, 2.5, 3.75, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
        # Blast deflector wing walls protecting doorway
        b.box(-2.95, -5.85, 0.45, 0.75, 2.8, 3.4, MAT["concrete_stain"])
        b.box( 2.95, -5.85, 0.45, 0.75, 2.8, 3.4, MAT["concrete_stain"])
        # Heavy recessed riveted steel blast doors + hazard header
        b.box(-0.95, -6.08, 0.55, 1.75, 0.22, 2.75, MAT["galv_rivet"])
        b.box( 0.95, -6.08, 0.55, 1.75, 0.22, 2.75, MAT["galv_rivet"])
        b.box(0.0, -6.12, 3.40, 4.1, 0.16, 0.36, MAT["hazard"])
        # Entrance steps
        b.stairs(0.0, -7.2, 0.10, 4.0, 1.1, 0.45, 3, MAT["paving"])

        # Armored slit vision ports on front bunker flanks
        for vx in (-4.8, 4.8):
            b.box(vx, -4.45, 2.55, 2.2, 0.45, 0.78, MAT["dark_metal"])
            b.box(vx, -4.62, 2.68, 1.85, 0.14, 0.50, MAT["glass_dark"])

        # Upper Tactical Operations Center (TOC) armored penthouse
        b.frustum_box(
            -0.4, 1.1, 4.90, 9.2, 6.4, 8.4, 5.8, 2.65,
            MAT["concrete_stain"], top_rect=MAT["dark_roof"]
        )
        # Wrap-around armored observation slits on TOC front & sides
        for vx in (-3.0, -0.4, 2.2):
            b.box(vx, -1.95, 5.95, 2.0, 0.30, 0.85, MAT["steel"])
            b.box(vx, -2.06, 6.07, 1.75, 0.12, 0.60, MAT["glass_light"])
        for sy in (0.0, 2.3):
            b.box(-4.85, sy, 5.95, 0.28, 1.7, 0.80, MAT["steel"])
            b.box(-4.95, sy, 6.07, 0.12, 1.45, 0.56, MAT["glass_light"])
            b.box( 4.05, sy, 5.95, 0.28, 1.7, 0.80, MAT["steel"])
            b.box( 4.15, sy, 6.07, 0.12, 1.45, 0.56, MAT["glass_light"])

        # Rooftop defensive parapet rim
        b.box(0.0, -3.9, 4.90, 13.4, 0.40, 0.65, MAT["granite_dark"])
        b.box(0.0,  5.5, 4.90, 13.4, 0.40, 0.65, MAT["granite_dark"])
        b.box(-6.5, 0.8, 4.90, 0.40, 9.2, 0.65, MAT["granite_dark"])
        b.box( 6.5, 0.8, 4.90, 0.40, 9.2, 0.65, MAT["granite_dark"])

        # Rooftop SATCOM radome + NBC filtration/HVAC units + tactical solar array
        b.cylinder(-3.1, 1.4, 7.55, 1.15, 1.05, 0.75, 8, MAT["cont_olive"])
        b.dome(-3.1, 1.4, 8.30, 1.35, 1.55, 10, 4, MAT["white_clad"])
        b.box(1.5, 2.2, 7.55, 2.6, 1.8, 1.05, MAT["light_metal"], top_rect=MAT["dark_metal"])
        b.cylinder(2.1, 0.3, 7.55, 0.32, 0.32, 1.25, 8, MAT["steel"])
        b.box(0.6, -0.3, 7.55, 2.8, 1.5, 0.18, MAT["solar"], rot_x=0.30)

        # Tall tactical communications mast on east deck (reaches 16.5 m)
        b.box(5.0, 2.4, 4.90, 1.5, 1.5, 0.75, MAT["granite_dark"])
        b.cylinder(5.0, 2.4, 5.65, 0.30, 0.12, 10.65, 8, MAT["steel"])
        # Cross-arms, microwave drums & red obstacle beacon
        for z_arm, w_arm in [(11.4, 2.6), (13.4, 2.0), (15.0, 1.4)]:
            b.box(5.0, 2.4, z_arm, w_arm, 0.14, 0.14, MAT["light_metal"])
            b.box(5.0, 2.4, z_arm, 0.14, w_arm * 0.75, 0.14, MAT["light_metal"])
        b.cylinder(5.0, 1.65, 12.1, 0.45, 0.45, 0.35, 8, MAT["white_clad"], rot_x=math.pi * 0.5)
        b.cylinder(5.0, 2.4, 16.30, 0.16, 0.12, 0.25, 6, MAT["red_accent"])

        # Perimeter Hesco / concrete T-wall blast barriers at front corners
        for sx in (-8.2, 8.2):
            b.frustum_box(sx, -5.4, 0.45, 1.6, 3.6, 1.1, 3.4, 2.15, MAT["sand_plaster"], top_rect=MAT["granite_dark"])
        # Backup generator container on rear-west pad
        b.box(-5.6, 5.9, 0.45, 3.6, 2.1, 2.15, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        return b

    # =========================================================================
    # 2. def_sam_launcher_pad - Layered Air-Defense SAM TEL on Revetment Pad
    # =========================================================================
    def build_def_sam_launcher_pad(far=False):
        b = DefenseBuilder("def_sam_launcher_pad_far" if far else "def_sam_launcher_pad")
        if far:
            b.box(0.0, 0.0, -0.30, 18.0, 15.8, 0.70, MAT["asphalt"])
            b.frustum_box(-7.5, 0.5, 0.40, 2.2, 13.6, 1.1, 12.8, 2.6, MAT["concrete_stain"])
            b.frustum_box( 7.5, 0.5, 0.40, 2.2, 13.6, 1.1, 12.8, 2.6, MAT["concrete_stain"])
            b.frustum_box( 0.0, 6.6, 0.40, 16.4, 2.2, 15.4, 1.1, 2.6, MAT["concrete_stain"])
            b.box(0.0, -0.4, 0.90, 3.2, 9.6, 2.2, MAT["cont_olive"])
            b.box(0.0, 1.6, 3.2, 2.6, 6.6, 2.2, MAT["cont_olive"], rot_x=-0.82)
            b.box(-4.6, 3.0, 0.40, 2.4, 3.6, 2.5, MAT["cont_olive"])
            return b

        # Hardened tarmac & concrete launch pad (-0.30 to 0.40 m)
        b.box(0.0, 0.0, -0.30, 18.4, 16.0, 0.70, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Entry ramp & hazard apron at front (-Y)
        b.box(0.0, -7.2, 0.40, 6.8, 1.4, 0.08, MAT["hazard"])
        b.box(0.0, 0.0, 0.40, 4.6, 11.4, 0.06, MAT["paving"])

        # Three-sided sloped concrete/earthen blast revetment berms
        b.frustum_box(-7.6, 0.6, 0.40, 2.5, 13.8, 1.15, 13.0, 2.75, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        b.frustum_box( 7.6, 0.6, 0.40, 2.5, 13.8, 1.15, 13.0, 2.75, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        b.frustum_box( 0.0, 6.7, 0.40, 17.6, 2.5, 16.2, 1.15, 2.75, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        # Inner concrete blast-wall liners
        b.box(-6.2, 0.6, 0.40, 0.35, 12.2, 2.55, MAT["granite_dark"])
        b.box( 6.2, 0.6, 0.40, 0.35, 12.2, 2.55, MAT["granite_dark"])
        b.box( 0.0, 5.3, 0.40, 12.6, 0.35, 2.55, MAT["granite_dark"])

        # Heavy 8x8 SAM Transporter-Erector-Launcher (TEL) chassis centered at (0.6, -0.4)
        tx = 0.7
        # 4 pairs of heavy military off-road tires (cylinders rotated around Y so axis is X)
        for wy in (-4.4, -2.5, 1.3, 3.2):
            for wx in (-1.62, 1.14):
                b.cylinder(
                    tx + wx, wy, 1.05, 0.66, 0.66, 0.48, 10,
                    MAT["dark_roof"], top_rect=MAT["dark_metal"],
                    rot_y=math.pi * 0.5
                )
        # Main heavy armored truck chassis frame
        b.box(tx, -0.5, 1.15, 2.75, 10.0, 0.85, MAT["dark_metal"], top_rect=MAT["cont_olive"])
        # Deployed hydraulic outrigger stabilizer legs (4 corners)
        for oy in (-3.2, 3.6):
            for ox in (-2.0, 2.0):
                b.box(tx + ox, oy, 0.95, 1.5, 0.36, 0.36, MAT["dark_metal"])
                sx_pad = tx + ox + (0.65 if ox > 0 else -0.65)
                b.box(sx_pad, oy, 0.40, 0.55, 0.55, 0.78, MAT["hazard"])

        # Armored forward driver & fire-control cab (facing -Y)
        b.frustum_box(tx, -4.15, 2.00, 2.85, 2.65, 2.70, 2.10, 1.45, MAT["cont_olive"], top_rect=MAT["dark_metal"], off_ty=0.22)
        b.box(tx, -5.32, 2.55, 2.35, 0.16, 0.68, MAT["glass_dark"], rot_x=-0.26)
        b.box(tx, -5.58, 1.35, 2.85, 0.25, 0.55, MAT["dark_metal"])  # armored bumper
        # Mid-chassis turbine powerpack & electronics shelter
        b.box(tx, -1.65, 2.00, 2.65, 2.05, 1.35, MAT["cont_olive"], top_rect=MAT["galv_rivet"])
        b.box(tx - 0.85, -1.65, 3.35, 0.65, 1.25, 0.28, MAT["dark_metal"])  # exhaust muffler

        # Elevating armored turntable pedestal + hydraulic lift arms
        b.cylinder(tx, 2.25, 2.00, 1.25, 1.15, 0.65, 10, MAT["dark_metal"])
        b.box(tx, 2.25, 2.65, 2.35, 1.85, 0.55, MAT["cont_olive"])
        for hx in (-0.85, 0.85):
            b.cylinder(tx + hx, 0.65, 2.10, 0.13, 0.11, 2.95, 8, MAT["steel"], rot_x=-0.52)

        # Quad-pack cylindrical SAM launch canisters (2x2 cluster elevated ~54 deg toward -Y)
        tilt = 0.94  # radians (~54 deg upward from horizontal -> tilted forward/up)
        # Note: cylinder grows along +Z; rot_x = +0.63 tilts top toward -Y!
        # Let's verify: Ry/Rx: rotating (0, 0, h) by rot_x=+alpha gives (0, -h*sin(a), h*cos(a)) -> leans toward -Y and UP!
        rot_elev = 0.64  # ~37 deg from vertical = ~53 deg elevation above horizon, pointing -Y!
        for ox in (-0.54, 0.54):
            for oz in (0.0, 0.92):
                # Launch tube
                b.cylinder(
                    tx + ox, 2.85, 2.45 + oz, 0.36, 0.36, 6.25, 10,
                    MAT["cont_olive"], top_rect=MAT["red_accent"],
                    rot_x=rot_elev,
                )
                # Reinforced steel launch collar band near top
                b.cylinder(
                    tx + ox, 2.85 - 4.9 * math.sin(rot_elev), 2.45 + oz + 4.9 * math.cos(rot_elev),
                    0.41, 0.41, 0.42, 10,
                    MAT["dark_metal"], rot_x=rot_elev,
                )
        # Canister frame cross-braces
        b.box(tx, 1.95, 4.10, 2.05, 0.30, 1.85, MAT["dark_metal"], rot_x=rot_elev)
        b.box(tx, 0.35, 6.20, 2.05, 0.30, 1.85, MAT["dark_metal"], rot_x=rot_elev)

        # Side tactical fire-control & engagement radar shelter on west flank
        b.box(-4.2, 2.3, 0.40, 2.6, 4.0, 2.35, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        b.box(-4.2, 0.28, 1.05, 1.1, 0.14, 1.55, MAT["galv_rivet"])
        # Compact mast-mounted phased-array engagement radar
        b.cylinder(-4.2, 3.2, 2.75, 0.18, 0.14, 3.35, 8, MAT["steel"])
        b.box(-4.2, 3.0, 5.85, 1.85, 0.32, 1.25, MAT["light_metal"], rot_x=0.35)
        b.box(-4.2, 2.86, 5.92, 1.55, 0.12, 0.95, MAT["dark_roof"], rot_x=0.35)
        return b

    # =========================================================================
    # 3. def_mbt_revetment - Modern MBT Hull-Down in Hesco/Concrete Revetment
    # =========================================================================
    def build_def_mbt_revetment(far=False):
        b = DefenseBuilder("def_mbt_revetment_far" if far else "def_mbt_revetment")
        if far:
            b.box(0.0, 0.0, -0.30, 15.6, 14.8, 0.55, MAT["asphalt"])
            b.frustum_box(-5.6, -0.2, 0.25, 2.6, 12.2, 1.5, 11.4, 2.3, MAT["sand_plaster"])
            b.frustum_box( 5.6, -0.2, 0.25, 2.6, 12.2, 1.5, 11.4, 2.3, MAT["sand_plaster"])
            b.frustum_box( 0.0, -5.6, 0.25, 13.4, 2.4, 12.2, 1.3, 1.7, MAT["sand_plaster"])
            b.box(0.0, 0.3, 0.35, 3.8, 7.6, 1.45, MAT["cont_olive"])
            b.frustum_box(0.0, -0.1, 1.80, 3.4, 4.6, 2.6, 3.6, 1.15, MAT["cont_olive"])
            b.cylinder(0.0, -2.0, 2.35, 0.14, 0.12, 5.4, 6, MAT["dark_metal"], rot_x=math.pi * 0.5)
            return b

        # Compacted gravel & concrete armored firing position (-0.30 to 0.25 m)
        b.box(0.0, 0.0, -0.30, 15.8, 15.0, 0.55, MAT["concrete_stain"], top_rect=MAT["paving"])
        # Inner concrete firing pad + rear ramp (+Y)
        b.box(0.0, 0.6, 0.25, 8.2, 10.6, 0.10, MAT["asphalt"])

        # U-shaped Hesco bastion gabion revetment walls (front hull-down firing parapet at -Y, high flanks)
        # Left & right Hesco gabion cells (segmented sandbag-filled baskets + outer earthen berm)
        for sx in (-5.5, 5.5):
            # Outer sloped earthen blast berm
            out_x = sx + (-1.1 if sx < 0 else 1.1)
            b.frustum_box(out_x, -0.2, 0.25, 2.0, 12.6, 0.7, 11.4, 2.15, MAT["brick"], top_rect=MAT["hedge"])
            # 5 Hesco bastion blocks along each flank
            for hy in (-4.4, -2.2, 0.0, 2.2, 4.4):
                b.box(sx, hy, 0.25, 1.65, 2.05, 2.25, MAT["sand_plaster"], top_rect=MAT["concrete_stain"])
                b.box(sx, hy, 2.50, 1.68, 2.08, 0.08, MAT["steel"])
        # Front hull-down firing parapet (lower so cannon clears cleanly over berm facing -Y)
        b.frustum_box(0.0, -6.35, 0.25, 12.6, 1.9, 11.4, 0.85, 1.45, MAT["brick"], top_rect=MAT["hedge"])
        for hx in (-3.6, -1.8, 0.0, 1.8, 3.6):
            b.box(hx, -5.05, 0.25, 1.72, 1.45, 1.55, MAT["sand_plaster"], top_rect=MAT["concrete_stain"])

        # Modern Composite-Armor Main Battle Tank (facing -Y, hull-down behind front berm)
        ty = 0.25
        # Twin armored track assemblies + 6 pairs of roadwheels
        for tx in (-1.52, 1.52):
            b.box(tx, ty + 0.15, 0.35, 0.72, 7.15, 0.92, MAT["dark_roof"])
            # Armored ballistic side skirts
            b.box(tx + (-0.32 if tx < 0 else 0.32), ty + 0.15, 0.82, 0.14, 7.35, 0.88, MAT["cont_olive"])
            for ry in (-2.6, -1.55, -0.5, 0.55, 1.6, 2.65):
                b.cylinder(
                    tx - 0.21, ty + ry, 0.72, 0.34, 0.34, 0.42, 8,
                    MAT["dark_metal"], rot_y=math.pi * 0.5
                )
        # Main sloped glacis tank hull
        b.frustum_box(0.0, ty + 0.2, 0.78, 3.25, 7.6, 3.05, 6.4, 0.96, MAT["cont_olive"], top_rect=MAT["cont_olive"], off_ty=0.45)
        # Front composite glacis wedge
        b.frustum_box(0.0, ty - 3.35, 0.78, 3.15, 1.35, 3.05, 0.35, 0.88, MAT["cont_olive"], off_ty=0.48)
        # Rear engine deck louvers & dual exhaust grilles
        b.box(0.0, ty + 2.55, 1.74, 2.45, 2.15, 0.12, MAT["dark_metal"])
        b.box(0.0, ty + 3.92, 1.15, 2.6, 0.22, 0.52, MAT["dark_roof"])

        # Wide angular composite sloped turret (modern NATO/combined-arms silhouette)
        b.frustum_box(
            0.0, ty + 0.15, 1.74, 3.35, 4.45, 2.75, 3.55, 1.02,
            MAT["cont_olive"], top_rect=MAT["cont_olive"], off_ty=0.22
        )
        # Wedge-shaped front composite turret cheeks (left & right of gun mantlet)
        b.frustum_box(-0.92, ty - 2.15, 1.78, 1.25, 1.25, 1.05, 0.35, 0.92, MAT["cont_olive"], rot_z=0.14, off_ty=0.38)
        b.frustum_box( 0.92, ty - 2.15, 1.78, 1.25, 1.25, 1.05, 0.35, 0.92, MAT["cont_olive"], rot_z=-0.14, off_ty=0.38)
        # Armored gun mantlet
        b.box(0.0, ty - 2.05, 1.92, 0.95, 0.95, 0.78, MAT["dark_metal"])
        # Rear turret bustle ammo rack + stowage bins
        b.box(0.0, ty + 2.68, 1.98, 2.65, 1.05, 0.68, MAT["dark_metal"])
        # Commander's cupola, panoramic CITV sight, loader hatch & whip antennas
        b.cylinder(0.68, ty + 0.15, 2.76, 0.48, 0.44, 0.36, 8, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        b.cylinder(-0.72, ty - 0.55, 2.76, 0.28, 0.26, 0.48, 8, MAT["dark_metal"], top_rect=MAT["glass_dark"])
        b.cylinder(-0.55, ty + 0.65, 2.76, 0.38, 0.38, 0.18, 8, MAT["cont_olive"])
        # Smoke grenade discharger pods on turret cheeks
        for sx in (-1.68, 1.68):
            b.box(sx, ty - 1.15, 2.15, 0.32, 0.55, 0.34, MAT["dark_metal"], rot_x=0.35)
        # Dual comms whip antennas
        b.cylinder(-1.15, ty + 2.05, 2.76, 0.04, 0.02, 1.85, 6, MAT["steel"])
        b.cylinder( 1.15, ty + 2.05, 2.76, 0.04, 0.02, 1.85, 6, MAT["steel"])

        # 120mm smoothbore main cannon barrel pointing -Y over front revetment
        # Cylinder axis +Z; rot_x = +pi/2 points along -Y! Slight elevation (+0.05 rad above horizontal -> pi/2 - 0.05)
        bar_rot = math.pi * 0.5 - 0.04
        b.cylinder(0.0, ty - 2.25, 2.28, 0.14, 0.10, 5.55, 10, MAT["cont_olive"], top_rect=MAT["dark_roof"], rot_x=bar_rot)
        # Thermal sleeve bore evacuator (fume extractor) mid-barrel
        b.cylinder(0.0, ty - 4.25, 2.36, 0.21, 0.21, 0.95, 10, MAT["dark_metal"], rot_x=bar_rot)

        # Rear ready-ammo crates & fuel drums stacked inside revetment corner
        for ix, iy in [(-3.3, 4.2), (-3.3, 5.1), (-2.3, 4.8)]:
            b.box(ix, iy, 0.35, 0.85, 0.72, 0.68, MAT["wood_ochre"])
        for dx in (2.8, 3.55):
            b.cylinder(dx, 4.6, 0.35, 0.32, 0.32, 0.92, 8, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        return b

    # =========================================================================
    # 4. def_supply_depot - Military Logistics & Munitions Depot
    # =========================================================================
    def build_def_supply_depot(far=False):
        b = DefenseBuilder("def_supply_depot_far" if far else "def_supply_depot")
        if far:
            b.box(0.0, 0.0, -0.30, 21.8, 15.6, 0.60, MAT["asphalt"])
            b.arch_vault(-6.2, 2.4, 0.30, 6.2, 8.8, 1.2, 2.4, 5, MAT["concrete_stain"], MAT["hedge"])
            b.arch_vault( 0.6, 2.4, 0.30, 6.2, 8.8, 1.2, 2.4, 5, MAT["concrete_stain"], MAT["hedge"])
            b.box(7.2, 0.8, 0.30, 3.6, 10.6, 5.2, MAT["cont_olive"])
            b.box(-5.2, -4.6, 0.30, 7.6, 4.0, 1.5, MAT["tank_steel"])
            b.cylinder(9.2, -5.8, 0.30, 0.16, 0.10, 6.5, 5, MAT["steel"])
            return b

        # Concrete & asphalt depot yard (-0.30 to 0.30 m)
        b.box(0.0, 0.0, -0.30, 22.0, 15.8, 0.60, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Central truck turnaround lane hazard markings
        b.box(1.5, -5.2, 0.30, 4.2, 3.4, 0.06, MAT["hazard"])

        # Two earth-covered reinforced concrete arched munitions igloos (rear-left & rear-center)
        for bx in (-6.2, 0.6):
            # Earth-bermed arched bunker vault
            b.arch_vault(bx, 2.4, 0.30, 6.2, 8.8, 1.15, 2.55, 8, MAT["concrete_stain"], MAT["hedge"])
            # Concrete blast headwall facing -Y
            b.box(bx, -2.05, 0.30, 6.4, 0.45, 3.85, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
            # Armored steel blast door + hazard lintel
            b.box(bx, -2.30, 0.35, 2.6, 0.22, 2.55, MAT["galv_rivet"])
            b.box(bx, -2.32, 2.98, 2.9, 0.18, 0.28, MAT["hazard"])
            # Wing blast walls
            b.frustum_box(bx - 3.05, -2.65, 0.30, 0.45, 1.5, 0.38, 0.7, 2.5, MAT["granite_dark"])
            b.frustum_box(bx + 3.05, -2.65, 0.30, 0.45, 1.5, 0.38, 0.7, 2.5, MAT["granite_dark"])
            # Rooftop concrete ventilation chimney
            b.cylinder(bx, 3.6, 3.85, 0.35, 0.32, 0.95, 8, MAT["granite_dark"], top_rect=MAT["dark_metal"])

        # Stacked 20-ft Military ISO Shipping Containers (east logistics stack)
        # Ground row: olive, blue, red
        b.box(7.2,  3.2, 0.30, 2.5, 6.0, 2.6, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        b.box(7.2, -3.4, 0.30, 2.5, 6.0, 2.6, MAT["cont_blue"], top_rect=MAT["dark_metal"])
        b.box(9.8,  2.2, 0.30, 2.5, 6.0, 2.6, MAT["cont_red"], top_rect=MAT["dark_metal"])
        # Second-tier stacked containers (offset slightly for authentic depot silhouette)
        b.box(7.2,  2.6, 2.90, 2.5, 6.0, 2.6, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        b.box(9.8,  2.2, 2.90, 2.5, 6.0, 2.6, MAT["cont_olive"], top_rect=MAT["dark_metal"])

        # Bunded Tactical Fuel Bladder Farm (front-left)
        # Concrete spill-containment dike walls
        b.box(-5.4, -4.6, 0.30, 8.4, 4.8, 0.12, MAT["paving"])
        b.box(-5.4, -7.0, 0.30, 8.6, 0.38, 0.78, MAT["concrete_stain"])
        b.box(-5.4, -2.2, 0.30, 8.6, 0.38, 0.78, MAT["concrete_stain"])
        b.box(-9.6, -4.6, 0.30, 0.38, 4.8, 0.78, MAT["concrete_stain"])
        b.box(-1.2, -4.6, 0.30, 0.38, 4.8, 0.78, MAT["concrete_stain"])
        # Two pillowed flexible tactical fuel bladders (frustum pillows)
        for fx in (-7.2, -3.6):
            b.frustum_box(fx, -4.6, 0.42, 3.1, 3.6, 2.4, 2.9, 1.15, MAT["tank_steel"], top_rect=MAT["dark_metal"])
            # Brass/steel manifold fill port
            b.cylinder(fx, -6.1, 0.75, 0.16, 0.16, 0.48, 8, MAT["bronze"])
        # Pump & filter manifold skid beside bund
        b.box(-0.2, -4.8, 0.30, 1.35, 1.85, 1.05, MAT["hazard"], top_rect=MAT["dark_metal"])

        # Palletized munitions crate stacks & yard security floodlight mast
        for px, py, pz in [(4.2, -2.4, 0.30), (4.2, -1.2, 0.30), (4.2, -1.8, 1.18), (4.2, 1.2, 0.30)]:
            b.box(px, py, pz, 1.25, 1.05, 0.88, MAT["wood_ochre"])
        # Yard perimeter jersey barriers along rear
        for jx in (-8.4, -4.2, 0.0, 4.2, 8.4):
            b.frustum_box(jx, 7.35, 0.30, 3.6, 0.72, 3.5, 0.28, 1.05, MAT["concrete_stain"])
        # Tall depot security floodlight tower
        b.cylinder(9.6, -5.8, 0.30, 0.18, 0.10, 6.5, 8, MAT["steel"])
        b.box(9.6, -5.8, 6.75, 1.35, 0.35, 0.35, MAT["light_metal"])
        return b

    # =========================================================================
    # 5. def_airbase_hangar - Hardened Aircraft Shelter (HAS) Arch & Taxi Apron
    # =========================================================================
    def build_def_airbase_hangar(far=False):
        b = DefenseBuilder("def_airbase_hangar_far" if far else "def_airbase_hangar")
        if far:
            b.box(0.0, 0.0, -0.30, 22.0, 19.6, 0.60, MAT["asphalt"])
            b.arch_vault(0.0, 2.2, 0.30, 17.6, 13.8, 1.4, 7.6, 7, MAT["concrete_stain"], MAT["concrete_stain"])
            b.box(0.0, -4.8, 0.30, 18.2, 1.1, 8.6, MAT["granite_dark"])
            b.box(0.0, 9.4, 0.30, 5.2, 1.8, 4.6, MAT["granite_dark"])
            b.box(9.6, 3.2, 0.30, 2.8, 6.6, 3.2, MAT["concrete_stain"])
            return b

        # Wide aircraft taxi apron & reinforced slab (-0.30 to 0.30 m)
        b.box(0.0, 0.0, -0.30, 22.4, 19.8, 0.60, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Concrete hangar floor & taxiway centerline stripe facing -Y
        b.box(0.0, -7.2, 0.30, 0.45, 5.2, 0.05, MAT["hazard"])
        b.box(-6.8, -7.8, 0.30, 2.2, 0.35, 0.05, MAT["white_clad"])
        b.box( 6.8, -7.8, 0.30, 2.2, 0.35, 0.05, MAT["white_clad"])

        # Massive reinforced concrete TAB-VEE / NATO Hardened Aircraft Shelter arch
        b.arch_vault(0.0, 2.2, 0.30, 17.4, 13.6, 1.35, 7.65, 12, MAT["concrete_stain"], MAT["concrete_stain"])
        # Exterior reinforced concrete structural arch ribs (5 ribs along depth)
        for ry in (-3.6, -0.7, 2.2, 5.1, 8.0):
            b.arch_vault(0.0, ry, 0.30, 18.1, 0.72, 1.35, 7.95, 12, MAT["granite_dark"], MAT["granite_dark"])

        # Heavy sloped concrete flank buttresses / blast berms
        for sx in (-9.35, 9.35):
            b.frustum_box(sx, 2.2, 0.30, 2.1, 13.6, 0.65, 13.0, 3.1, MAT["granite_dark"], top_rect=MAT["concrete_stain"])

        # Thick front portal headwall & bi-parting armored sliding blast doors (-Y)
        b.box(-6.8, -4.85, 0.30, 4.8, 1.25, 8.2, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
        b.box( 6.8, -4.85, 0.30, 4.8, 1.25, 8.2, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
        b.box( 0.0, -4.85, 6.75, 9.2, 1.25, 2.35, MAT["granite_dark"], top_rect=MAT["concrete_stain"])
        # Sliding blast door tracks + hazard header bar
        b.box(0.0, -5.52, 6.48, 14.2, 0.32, 0.42, MAT["hazard"])
        # Massive armored bi-parting steel blast doors (recessed slightly for crisp architectural shadow)
        b.box(-2.45, -5.05, 0.35, 4.65, 0.48, 6.15, MAT["galv_rivet"])
        b.box( 2.45, -5.05, 0.35, 4.65, 0.48, 6.15, MAT["galv_rivet"])
        # Vertical steel stiffening ribs on blast doors
        for dx in (-4.1, -2.45, -0.8, 0.8, 2.45, 4.1):
            b.box(dx, -5.32, 0.35, 0.22, 0.14, 6.10, MAT["dark_metal"])
        # Personnel blast-door cutout on left front pillar
        b.box(-7.2, -5.50, 0.35, 1.25, 0.18, 2.25, MAT["dark_metal"])

        # Rear jet-blast exhaust deflector baffle & armored vent stack (+Y)
        b.frustum_box(0.0, 9.35, 0.30, 5.4, 2.0, 4.2, 1.2, 4.8, MAT["granite_dark"], top_rect=MAT["dark_metal"])
        b.box(0.0, 9.55, 5.10, 3.6, 0.9, 1.15, MAT["dark_metal"])

        # Side avionics / ground-crew annex room (east flank)
        b.box(9.6, 3.6, 0.30, 2.9, 6.4, 3.15, MAT["concrete_stain"], top_rect=MAT["dark_roof"])
        b.box(9.6, 0.38, 0.35, 1.15, 0.16, 2.15, MAT["galv_rivet"])
        b.box(9.6, 3.6, 3.45, 1.6, 1.8, 0.75, MAT["light_metal"])  # rooftop HVAC chiller

        # Rooftop red aircraft obstacle warning beacons & whip antenna
        b.cylinder(0.0, -4.6, 9.10, 0.16, 0.12, 0.55, 6, MAT["red_accent"])
        b.cylinder(0.0,  8.6, 9.10, 0.16, 0.12, 0.55, 6, MAT["red_accent"])
        # Wheel chocks & ground power cart on apron edge
        b.box(-8.2, -7.2, 0.30, 1.8, 1.1, 1.05, MAT["cont_olive"], top_rect=MAT["hazard"])
        return b

    # =========================================================================
    # 6. def_helipad_fob - Tactical Helipad & Rotorcraft Refuel Pad
    # =========================================================================
    def build_def_helipad_fob(far=False):
        b = DefenseBuilder("def_helipad_fob_far" if far else "def_helipad_fob")
        if far:
            b.box(0.0, 0.0, -0.30, 18.4, 18.4, 0.65, MAT["asphalt"])
            b.box(-2.2, -1.0, 0.35, 0.9, 6.2, 0.08, MAT["white_clad"])
            b.box( 2.2, -1.0, 0.35, 0.9, 6.2, 0.08, MAT["white_clad"])
            b.box( 0.0, -1.0, 0.35, 4.4, 0.9, 0.08, MAT["white_clad"])
            b.box(-5.2, 6.4, 0.35, 5.4, 3.2, 2.4, MAT["tank_steel"])
            b.box( 5.0, 6.8, 0.35, 3.2, 2.6, 2.6, MAT["cont_olive"])
            b.cylinder(7.4, -5.8, 0.35, 0.16, 0.09, 8.2, 6, MAT["steel"])
            b.cylinder(7.4, -5.8, 7.95, 0.35, 0.14, 2.4, 6, MAT["red_accent"], rot_y=math.pi * 0.45)
            return b

        # Elevated reinforced concrete & asphalt helipad deck (-0.30 to 0.35 m)
        b.box(0.0, 0.0, -0.30, 18.4, 18.4, 0.65, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Chamfered equipment/tug access ramp at -Y
        b.box(0.0, -8.8, -0.15, 5.4, 1.4, 0.50, MAT["paving"], rot_x=0.16)

        # Concrete landing circle boundary (octagonal low-profile painted curb segments)
        cx_h, cy_h = -0.4, -1.4
        rad = 6.2
        for i in range(8):
            a = 2.0 * math.pi * i / 8.0 + math.pi / 8.0
            sx = cx_h + rad * math.cos(a)
            sy = cy_h + rad * math.sin(a)
            b.box(sx, sy, 0.35, 0.35, 4.6, 0.06, MAT["hazard"], rot_z=a)
            # Perimeter inset landing light housing at vertices
            av = 2.0 * math.pi * i / 8.0
            b.cylinder(cx_h + (rad + 0.55) * math.cos(av), cy_h + (rad + 0.55) * math.sin(av), 0.35, 0.24, 0.18, 0.22, 6, MAT["steel"], top_rect=MAT["bin_green"])

        # Crisp raised inlaid 'H' helipad marking (white_clad)
        b.box(cx_h - 1.95, cy_h, 0.35, 0.88, 5.8, 0.06, MAT["white_clad"])
        b.box(cx_h + 1.95, cy_h, 0.35, 0.88, 5.8, 0.06, MAT["white_clad"])
        b.box(cx_h,        cy_h, 0.35, 3.90, 0.88, 0.06, MAT["white_clad"])

        # JP-8 Rotorcraft Refuel Station behind concrete blast wall (rear-left +Y/-X)
        # Concrete blast deflector wall separating tank from rotor wash
        b.frustum_box(-4.8, 4.5, 0.35, 6.4, 0.85, 6.1, 0.38, 2.35, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        # Containment dike slab & curbs
        b.box(-5.2, 6.8, 0.35, 6.0, 3.6, 0.16, MAT["paving"])
        b.box(-5.2, 8.55, 0.35, 6.0, 0.28, 0.55, MAT["concrete_stain"])
        b.box(-8.1, 6.8, 0.35, 0.28, 3.6, 0.55, MAT["concrete_stain"])
        b.box(-2.3, 6.8, 0.35, 0.28, 3.6, 0.55, MAT["concrete_stain"])
        # Concrete tank saddles + horizontal cylindrical JP-8 aviation fuel tank
        b.box(-6.6, 6.8, 0.51, 0.45, 2.0, 0.72, MAT["granite_dark"])
        b.box(-3.8, 6.8, 0.51, 0.45, 2.0, 0.72, MAT["granite_dark"])
        b.cylinder(-7.4, 6.8, 1.75, 0.98, 0.98, 4.4, 12, MAT["tank_steel"], top_rect=MAT["light_metal"], rot_y=math.pi * 0.5)
        # Hazard band & refuel pump cabinet + hose bollard
        b.box(-1.5, 6.0, 0.35, 1.15, 1.25, 1.45, MAT["hazard"], top_rect=MAT["dark_metal"])
        b.cylinder(-1.5, 4.8, 0.35, 0.22, 0.22, 1.05, 8, MAT["red_accent"])  # fire extinguisher/hose post

        # Flight-line marshalling & comms shelter booth (rear-right)
        b.box(5.0, 6.6, 0.35, 3.6, 2.8, 2.65, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        b.box(5.0, 5.18, 1.45, 2.6, 0.16, 1.05, MAT["glass_light"])
        b.box(5.0, 6.6, 3.00, 1.1, 1.1, 0.45, MAT["light_metal"])
        b.cylinder(6.2, 7.4, 3.00, 0.08, 0.05, 2.6, 6, MAT["steel"])

        # Tall Steel Windsock Mast with striped red/white tapered windsock (front-right corner)
        wx, wy = 7.4, -5.8
        b.box(wx, wy, 0.35, 0.95, 0.95, 0.45, MAT["granite_dark"])
        b.cylinder(wx, wy, 0.80, 0.15, 0.08, 7.65, 8, MAT["steel"])
        b.cylinder(wx, wy, 8.45, 0.14, 0.10, 0.25, 6, MAT["red_accent"])  # obstacle beacon
        # Swivel bracket + 3-segment striped tapered windsock blowing toward +X / slightly drooping
        b.box(wx + 0.32, wy, 7.95, 0.65, 0.10, 0.10, MAT["steel"])
        b.cylinder(wx + 0.62, wy, 7.95, 0.36, 0.28, 0.85, 8, MAT["red_accent"], rot_y=math.pi * 0.5 + 0.12)
        b.cylinder(wx + 1.45, wy, 7.85, 0.28, 0.20, 0.82, 8, MAT["white_clad"], rot_y=math.pi * 0.5 + 0.15)
        b.cylinder(wx + 2.25, wy, 7.73, 0.20, 0.13, 0.78, 8, MAT["red_accent"], rot_y=math.pi * 0.5 + 0.18)
        return b

    # =========================================================================
    # 7. def_border_checkpoint - Highway Customs & Military Checkpoint
    # =========================================================================
    def build_def_border_checkpoint(far=False):
        b = DefenseBuilder("def_border_checkpoint_far" if far else "def_border_checkpoint")
        if far:
            b.box(0.0, 0.0, -0.30, 22.0, 13.6, 0.55, MAT["asphalt"])
            b.box(-1.6, 0.0, 5.15, 16.4, 5.6, 1.05, MAT["light_metal"], top_rect=MAT["dark_roof"])
            b.box(-8.6, 0.0, 0.25, 1.2, 2.2, 4.9, MAT["concrete_stain"])
            b.box(-1.6, 0.0, 0.25, 2.6, 4.6, 4.9, MAT["concrete_stain"])
            b.box( 5.2, 0.0, 0.25, 1.2, 2.2, 4.9, MAT["concrete_stain"])
            b.box(8.8, 1.6, 0.25, 3.0, 3.0, 6.2, MAT["concrete_stain"])
            b.box(8.8, 1.6, 6.45, 3.6, 3.6, 2.8, MAT["cont_olive"])
            return b

        # Two-lane asphalt highway deck & concrete shoulders (-0.30 to 0.25 m)
        b.box(0.0, 0.0, -0.30, 22.0, 13.6, 0.55, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        # Raised concrete inspection islands
        b.box(-1.6, 0.0, 0.25, 2.9, 6.8, 0.24, MAT["paving"])
        b.box(-9.2, 0.0, 0.25, 2.8, 12.6, 0.24, MAT["paving"])
        b.box( 8.2, 0.0, 0.25, 5.4, 12.6, 0.24, MAT["paving"])

        # Reinforced concrete canopy support piers + steel inspection canopy over both lanes
        for px in (-8.4, 5.6):
            b.box(px, -1.6, 0.49, 0.85, 0.85, 4.75, MAT["concrete_stain"])
            b.box(px,  1.6, 0.49, 0.85, 0.85, 4.75, MAT["concrete_stain"])
        # Wide cantilever inspection canopy fascia & standing-seam roof
        b.box(-1.4, 0.0, 5.20, 16.6, 5.8, 0.92, MAT["light_metal"], top_rect=MAT["dark_roof"])
        b.box(-1.4, -2.92, 5.24, 16.6, 0.14, 0.30, MAT["hazard"])
        b.box(-1.4,  2.92, 5.24, 16.6, 0.14, 0.30, MAT["hazard"])
        # Overhead lane-status indicator boxes (green open / red inspection)
        b.box(-5.0, -2.98, 5.55, 1.25, 0.22, 0.52, MAT["bin_green"])
        b.box( 2.0, -2.98, 5.55, 1.25, 0.22, 0.52, MAT["red_accent"])

        # Central Armored Customs & Military Guard Booth
        b.box(-1.6, 0.0, 0.49, 2.25, 4.4, 1.18, MAT["concrete_stain"])
        b.box(-1.6, 0.0, 1.67, 2.15, 4.2, 1.35, MAT["glass_light"])
        b.box(-1.6, 0.0, 3.02, 2.45, 4.6, 0.38, MAT["dark_metal"])
        # Steel window mullions on booth
        for my in (-1.9, 0.0, 1.9):
            b.box(-2.68, my, 1.67, 0.12, 0.14, 1.35, MAT["dark_metal"])
            b.box(-0.52, my, 1.67, 0.12, 0.14, 1.35, MAT["dark_metal"])

        # Twin Drop-Arm Boom Barriers across both highway lanes
        # West lane (-Y entry): lowered arm blocking lane
        b.box(-2.85, -2.2, 0.49, 0.52, 0.52, 1.15, MAT["hazard"])
        b.box(-5.05, -2.2, 1.15, 4.0, 0.14, 0.16, MAT["red_accent"])
        b.box(-5.05, -2.2, 1.16, 1.6, 0.16, 0.18, MAT["white_clad"])
        # East lane (+Y exit): raised 35 deg arm
        b.box( 0.05,  2.2, 0.49, 0.52, 0.52, 1.15, MAT["hazard"])
        b.box( 2.10,  2.2, 2.15, 3.9, 0.14, 0.16, MAT["red_accent"], rot_y=-0.52)

        # Staggered Concrete Jersey Barriers & Anti-Ram Bollards (serpentine chicane)
        for jx, jy, jrot in [
            (-6.6, -5.6, 0.18), (-3.8, -5.2, -0.18),
            ( 1.2, -5.6, 0.15), ( 4.0, -5.2, -0.15),
            (-6.2,  5.5, -0.16), ( 2.6,  5.5, 0.16),
        ]:
            b.frustum_box(jx, jy, 0.25, 2.45, 0.65, 2.35, 0.24, 1.02, MAT["concrete_stain"], rot_z=jrot)
        for bx in (-7.6, -6.9, 4.6, 5.3):
            b.cylinder(bx, -3.4, 0.25, 0.14, 0.14, 0.95, 8, MAT["hazard"])

        # Elevated Armored Security Watchtower on East Flank (reaches 11.2 m)
        tx, ty = 8.8, 1.8
        # Concrete base bunker + 4 steel/concrete braced legs
        b.box(tx, ty, 0.49, 3.2, 3.2, 1.45, MAT["granite_dark"])
        for lx in (-1.2, 1.2):
            for ly in (-1.2, 1.2):
                b.box(tx + lx, ty + ly, 1.94, 0.34, 0.34, 4.25, MAT["steel"])
        # Mid-tower cross-bracing deck & access ladder frame
        b.box(tx, ty, 4.0, 2.7, 2.7, 0.22, MAT["dark_metal"])
        b.box(tx, ty, 6.19, 3.85, 3.85, 0.32, MAT["dark_metal"])  # catwalk platform
        # Armored observation cab (sloped ballistic glass + overhang roof)
        b.box(tx, ty, 6.51, 3.0, 3.0, 1.08, MAT["cont_olive"])
        b.frustum_box(tx, ty, 7.59, 2.85, 2.85, 3.15, 3.15, 1.15, MAT["glass_dark"])
        b.frustum_box(tx, ty, 8.74, 3.75, 3.75, 3.20, 3.20, 0.48, MAT["dark_roof"])
        # Rooftop searchlight + radar/comms antenna mast
        b.cylinder(tx - 1.0, ty - 1.1, 9.22, 0.24, 0.24, 0.45, 8, MAT["light_metal"])
        b.cylinder(tx + 0.9, ty + 0.9, 9.22, 0.08, 0.05, 2.05, 6, MAT["steel"])
        return b

    # =========================================================================
    # 8. def_coastal_pier_battery - Coastal Patrol Pier & Anti-Ship Battery
    # =========================================================================
    def build_def_coastal_pier_battery(far=False):
        b = DefenseBuilder("def_coastal_pier_battery_far" if far else "def_coastal_pier_battery")
        if far:
            b.box(0.0, 3.8, -0.30, 22.0, 8.0, 1.85, MAT["concrete_stain"])
            b.box(-4.2, -3.4, 0.95, 7.6, 8.8, 0.60, MAT["concrete_stain"])
            b.box(-4.2, -5.8, -0.30, 6.8, 1.2, 1.25, MAT["granite_dark"])
            b.box(-4.2, -1.6, -0.30, 6.8, 1.2, 1.25, MAT["granite_dark"])
            b.frustum_box(5.6, 3.4, 1.55, 7.2, 5.4, 6.4, 4.8, 2.8, MAT["concrete_stain"])
            b.box(5.6, 2.2, 4.35, 2.6, 4.6, 2.2, MAT["cont_olive"], rot_x=-0.55)
            b.cylinder(-4.2, 4.6, 1.55, 0.75, 0.55, 7.2, 6, MAT["steel"])
            b.box(-4.2, 4.6, 9.0, 3.2, 0.45, 0.55, MAT["white_clad"])
            return b

        # Heavy reinforced concrete coastal seawall quay (+Y side, -0.30 to 1.55 m)
        b.box(0.0, 3.8, -0.30, 22.4, 8.4, 1.85, MAT["concrete_stain"], top_rect=MAT["paving"])
        # Armored seawall wave-deflector coping along quay front edge
        b.box(0.0, -0.35, 1.35, 22.4, 0.55, 0.35, MAT["granite_dark"])
        # Vehicle access ramp at rear (+Y)
        b.box(-2.0, 7.8, 0.30, 5.4, 1.4, 1.15, MAT["asphalt"], rot_x=-0.35)

        # Projecting Reinforced Concrete Naval Patrol Pier (-Y seaward side, west half)
        px = -4.2
        # Heavy concrete deck supported on 3 rows x 3 columns of thick marine pilings
        b.box(px, -4.1, 1.00, 8.0, 8.0, 0.55, MAT["concrete_stain"], top_rect=MAT["asphalt"])
        for pil_x in (px - 3.2, px, px + 3.2):
            for pil_y in (-7.2, -4.4, -1.6):
                b.cylinder(pil_x, pil_y, -0.30, 0.46, 0.42, 1.32, 8, MAT["granite_dark"])
        # Timber/rubber marine dock fenders along pier sides & nose
        for fy in (-6.6, -4.2, -1.8):
            b.box(px - 4.08, fy, 0.55, 0.24, 1.45, 1.05, MAT["wood_brown"])
            b.box(px + 4.08, fy, 0.55, 0.24, 1.45, 1.05, MAT["wood_brown"])
        b.box(px, -8.18, 0.55, 6.4, 0.24, 1.05, MAT["wood_brown"])
        # Cast-iron mooring bollards + safety edge kerb
        for by in (-7.4, -4.4, -1.4):
            b.cylinder(px - 3.55, by, 1.55, 0.20, 0.24, 0.48, 8, MAT["dark_metal"])
            b.cylinder(px + 3.55, by, 1.55, 0.20, 0.24, 0.48, 8, MAT["dark_metal"])
        b.box(px - 3.85, -4.1, 1.55, 0.24, 7.8, 0.16, MAT["hazard"])
        b.box(px + 3.85, -4.1, 1.55, 0.24, 7.8, 0.16, MAT["hazard"])

        # Pier-side Patrol Boat Reload Davit Crane & Munitions Cradle
        b.cylinder(px + 2.4, -5.2, 1.55, 0.28, 0.24, 3.65, 8, MAT["hazard"], top_rect=MAT["dark_metal"])
        b.box(px + 2.4, -6.3, 4.95, 0.36, 2.8, 0.36, MAT["hazard"], rot_x=-0.22)
        b.box(px - 1.6, -5.6, 1.55, 2.4, 1.5, 1.15, MAT["cont_blue"], top_rect=MAT["dark_metal"])

        # Coastal Anti-Ship Missile Battery Emplacement (east reinforced quay blockhouse)
        bx, by = 5.4, 3.2
        # Fortified concrete battery casemate / fire-control bunker
        b.frustum_box(bx, by, 1.55, 8.6, 6.4, 7.6, 5.6, 2.55, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        # Rear armored bunker entry door + armored slit port
        b.box(bx, by + 3.15, 1.60, 1.85, 0.24, 2.15, MAT["galv_rivet"])
        b.box(bx - 2.4, by - 2.95, 2.85, 1.8, 0.28, 0.62, MAT["glass_dark"])
        # Concrete blast-deflector apron on battery roof
        b.box(bx, by + 2.35, 4.10, 6.2, 0.55, 1.15, MAT["granite_dark"])

        # Rotating Armored 4-Tube Anti-Ship Missile Box Launcher aimed seaward (-Y)
        b.cylinder(bx + 0.6, by - 0.2, 4.10, 1.45, 1.35, 0.65, 10, MAT["dark_metal"])
        b.box(bx + 0.6, by - 0.2, 4.75, 2.65, 2.15, 0.55, MAT["cont_olive"])
        # 4 inclined rectangular armored anti-ship missile launch canisters (2x2 elevated 33 deg toward -Y)
        rot_asm = 0.58
        for ox in (-0.68, 0.68):
            for oz in (0.0, 0.88):
                b.box(
                    bx + 0.6 + ox, by - 0.45, 5.45 + oz,
                    0.82, 4.85, 0.72,
                    MAT["cont_olive"], top_rect=MAT["dark_metal"],
                    rot_x=-rot_asm,
                )
                # Frangible red nose cap facing seaward (-Y, elevated upward)
                ny = (by - 0.45) - 2.46 * math.cos(rot_asm)
                nz = (5.45 + oz + 0.36) + 2.46 * math.sin(rot_asm)
                b.box(bx + 0.6 + ox, ny, nz - 0.32, 0.74, 0.14, 0.64, MAT["red_accent"], rot_x=-rot_asm)

        # Coastal Surface-Search Maritime Radar Tower (west quay behind pier)
        rx, ry = -4.2, 4.4
        b.frustum_box(rx, ry, 1.55, 3.8, 3.8, 3.1, 3.1, 2.65, MAT["concrete_stain"], top_rect=MAT["granite_dark"])
        b.cylinder(rx, ry, 4.20, 0.85, 0.58, 4.35, 8, MAT["steel"], top_rect=MAT["dark_metal"])
        # Catwalk & rotating slotted-waveguide maritime radar scanner bar
        b.cylinder(rx, ry, 8.55, 1.45, 1.45, 0.22, 8, MAT["dark_metal"])
        b.cylinder(rx, ry, 8.77, 0.55, 0.50, 0.72, 8, MAT["white_clad"])
        b.box(rx, ry, 9.52, 3.65, 0.42, 0.48, MAT["white_clad"], rot_z=0.32)
        b.cylinder(rx, ry, 10.02, 0.14, 0.10, 0.42, 6, MAT["red_accent"])
        # Auxiliary harbor patrol comms container on quay center
        b.box(-0.2, 4.8, 1.55, 3.2, 2.2, 2.35, MAT["cont_olive"], top_rect=MAT["dark_metal"])
        return b

    BUILDERS = [
        ("def_command_hq", build_def_command_hq),
        ("def_sam_launcher_pad", build_def_sam_launcher_pad),
        ("def_mbt_revetment", build_def_mbt_revetment),
        ("def_supply_depot", build_def_supply_depot),
        ("def_airbase_hangar", build_def_airbase_hangar),
        ("def_helipad_fob", build_def_helipad_fob),
        ("def_border_checkpoint", build_def_border_checkpoint),
        ("def_coastal_pier_battery", build_def_coastal_pier_battery),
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
            f"[OK] {name}: LOD0={s0['triangles']} tris "
            f"({s0['bounds_m']['width_x']}x{s0['bounds_m']['depth_y']}x{s0['bounds_m']['height_z']}m), "
            f"LOD1={s1['triangles']} tris"
        )

    os.makedirs(os.path.dirname(stats_out), exist_ok=True)
    with open(stats_out, "w", encoding="utf-8") as f:
        json.dump(report, f, indent=2)
    print(f"ALL_8_DEFENSE_PROPS_EXPORTED -> {stats_out}")


# =============================================================================
# BLENDER CYCLES CPU PREVIEW RENDERER
# =============================================================================
def run_render_mode(mod_root: str, raw_render: str):
    import bpy
    from mathutils import Vector

    mesh_dir = os.path.join(mod_root, "Source", "Meshes")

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

    world = bpy.data.worlds.new("DefenseStudioWorld")
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.11, 0.14, 0.18, 1.0)
        bg.inputs[1].default_value = 0.95

    bpy.ops.mesh.primitive_plane_add(size=260.0, location=(0, 0, -0.32))
    ground = bpy.context.active_object
    gmat = bpy.data.materials.new("GroundMat")
    gmat.use_nodes = True
    bsdf = gmat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (0.14, 0.16, 0.19, 1.0)
        bsdf.inputs["Roughness"].default_value = 0.88
    ground.data.materials.append(gmat)

    spacing_x = 27.5
    spacing_y = 23.5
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
            bsdf.inputs["Roughness"].default_value = 0.64

        for obj in imported:
            obj.location = Vector((px, py, 0.0))
            if obj.type == 'MESH':
                obj.data.materials.clear()
                obj.data.materials.append(mat)

    sun_data = bpy.data.lights.new("KeySun", type='SUN')
    sun_data.energy = 3.9
    sun_data.color = (1.0, 0.96, 0.90)
    sun_obj = bpy.data.objects.new("KeySun", sun_data)
    scene.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (math.radians(46), math.radians(16), math.radians(-38))

    fill_data = bpy.data.lights.new("FillSun", type='SUN')
    fill_data.energy = 1.3
    fill_data.color = (0.72, 0.82, 0.98)
    fill_obj = bpy.data.objects.new("FillSun", fill_data)
    scene.collection.objects.link(fill_obj)
    fill_obj.rotation_euler = (math.radians(58), math.radians(-12), math.radians(138))

    cam_data = bpy.data.cameras.new("IsoCam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 118.0
    cam_obj = bpy.data.objects.new("IsoCam", cam_data)
    scene.collection.objects.link(cam_obj)
    cam_pos = Vector((62.0, -80.0, 66.0))
    target = Vector((0.0, 1.5, 3.5))
    direction = target - cam_pos
    cam_obj.location = cam_pos
    cam_obj.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam_obj

    os.makedirs(os.path.dirname(raw_render), exist_ok=True)
    scene.render.filepath = raw_render
    bpy.ops.render.render(write_still=True)
    print("PREVIEW_RENDERED_OK", raw_render)


# =============================================================================
# FINALIZE: JSONS, PREVIEW BANNER, BINARY FBX VERIFICATION & LICENSE-EVIDENCE
# =============================================================================
def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def verify_binary_fbx(path: Path) -> dict:
    assert path.exists(), f"Missing FBX: {path}"
    data = path.read_bytes()
    assert len(data) > 512, f"FBX too small ({len(data)} bytes): {path}"
    magic = b"Kaydara FBX Binary  \x00\x1a\x00"
    assert data[:23] == magic, f"Not a valid Binary FBX header: {path} ({data[:23]!r})"
    version = struct.unpack("<I", data[23:27])[0]
    assert version == 7400, f"Unexpected FBX version {version} (expected 7400): {path}"
    return {"bytes": len(data), "fbx_version": version}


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


def run_finalize_mode(mod_root_str: str, raw_render_str: str, stats_in_str: str):
    from PIL import Image, ImageDraw

    mod_root = Path(mod_root_str)
    source_dir = mod_root / "Source"
    source_dir.mkdir(parents=True, exist_ok=True)

    # Validate unique 32-hex mod ID
    assert len(MOD_ID) == 32 and all(c in "0123456789abcdef" for c in MOD_ID), f"Bad MOD_ID: {MOD_ID}"
    assert MOD_ID.startswith("c5a70005"), f"MOD_ID must start with c5a70005: {MOD_ID}"

    # 1. Write mod.json
    mod_json = {
        "id": MOD_ID,
        "title": MOD_TITLE,
        "description": MOD_DESCRIPTION,
        "author": AUTHOR,
        "version": "1.0",
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    mod_json_path = mod_root / "mod.json"
    with mod_json_path.open("w", encoding="utf-8") as f:
        json.dump(mod_json, f, indent=2)

    # 2. Write 8 Source/<item>.json definitions
    for item_name, _ in ITEMS:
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
        with (source_dir / f"{item_name}.json").open("w", encoding="utf-8") as f:
            json.dump(item_def, f, indent=2)

    # 3. Composite tactical banner onto 1024x1024 Cycles preview render (< 1 MB)
    img = Image.open(raw_render_str).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    draw.rectangle([0, 0, 1024, 138], fill=(16, 20, 24, 224))
    draw.rectangle([0, 134, 1024, 138], fill=(156, 178, 92, 255))
    draw.rectangle([0, 944, 1024, 1024], fill=(16, 20, 24, 224))
    draw.rectangle([0, 944, 1024, 947], fill=(156, 178, 92, 255))

    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(36)
    f_sub = load_font(21)
    f_foot = load_font(17)

    draw.text((34, 26), "CSM: CIVIS METROPOLIS  \u2014  PACK E", fill=(242, 245, 248), font=f_title)
    draw.text((36, 82), "COLD WAR TO MODERN DEFENSE, FORTIFICATION & COMBINED-ARMS KIT (8 PROPS + LOD1)", fill=(176, 198, 114), font=f_sub)
    draw.text(
        (28, 972),
        "Command HQ \u00b7 SAM Pad \u00b7 MBT Revetment \u00b7 Supply Depot \u00b7 HAS Hangar \u00b7 Helipad FOB \u00b7 Border Checkpoint \u00b7 Coastal Pier  |  CC0-1.0 KooshaPari",
        fill=(212, 220, 226),
        font=f_foot,
    )

    preview_path = mod_root / "preview.png"
    img.save(preview_path, format="PNG", optimize=True)
    sz = preview_path.stat().st_size
    if sz >= 1_000_000:
        img = img.quantize(colors=256, method=Image.Quantize.MEDIANCUT)
        img.save(preview_path, format="PNG", optimize=True)
        sz = preview_path.stat().st_size
    assert sz < 1_048_576, f"preview.png too large: {sz} bytes"

    # Re-open preview.png to confirm valid 1024x1024 PNG
    with Image.open(preview_path) as check_im:
        assert check_im.size == (1024, 1024), f"Unexpected preview size: {check_im.size}"
        assert check_im.format == "PNG", f"Unexpected preview format: {check_im.format}"

    # 4. Verify all JSONs and all 16 Binary FBX 7400 files
    loaded_mod = json.loads(mod_json_path.read_text(encoding="utf-8"))
    assert loaded_mod["id"] == MOD_ID and loaded_mod["author"] == AUTHOR

    fbx_checks = {}
    for item_name, _ in ITEMS:
        jp = source_dir / f"{item_name}.json"
        jdata = json.loads(jp.read_text(encoding="utf-8"))
        assert jdata["name"] == item_name and jdata["category"] == "prop"
        kv = {entry["key"]: entry["value"] for entry in jdata["values"]}
        assert kv["size"] == "6" and kv["placeable"] == "true" and kv["noShadows"] == "false"
        for k in ("mesh", "far"):
            fbx_p = source_dir / kv[k]
            fbx_checks[fbx_p.relative_to(mod_root).as_posix()] = verify_binary_fbx(fbx_p)

    # Load mesh stats
    mesh_stats = json.loads(Path(stats_in_str).read_text(encoding="utf-8"))
    assert len(mesh_stats) == 8

    # 5. Hash every file in csm.pack.defense/ (excluding LICENSE-EVIDENCE.md itself)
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
            "author": AUTHOR,
            "license": LICENSE_SPDX,
            "provenance": "100% clean-room procedurally generated original asset (Blender 5.3.0 / Python)",
        })

    now_utc = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    lines = [
        f"# LICENSE-EVIDENCE \u2014 Mod 7 Pack E (`{MOD_FOLDER}`)",
        "",
        "## Provenance & Authorship Attestation",
        "",
        f"- **Package**: `{MOD_TITLE}`",
        f"- **Mod Folder / ID**: `{MOD_FOLDER}` / `{MOD_ID}`",
        f"- **Author**: `{AUTHOR}`",
        f"- **License**: `{LICENSE_SPDX}` (`SPDX-License-Identifier: {LICENSE_SPDX}`)",
        f"- **Generated (UTC)**: `{now_utc}`",
        "- **Build Host**: `[desk-win]` (native Windows)",
        "- **Build Status**: Source-complete & verified ready for serialized batch `-modbuild` / `-modcheck` (not invoked in parallel lane).",
        "- **Toolchain**:",
        "  - Geometry: `Blender 5.3.0` (`generate_pack_e.py` \u2014 100% clean-room `bmesh` procedural military architecture, Binary FBX 7400)",
        "  - Preview Render: `Blender 5.3.0` Cycles CPU (1024\u00d71024) + `Python 3.14.10` / `Pillow 13.0.0` banner overlay (< 1 MB)",
        "  - UV Contract: Single UVMap strictly within verified opaque (`minA=255`) `Prop_0` 8\u00d78 atlas cells; zero vanilla files bundled.",
        "- **Clean-Room IP Statement**:",
        "  - Zero base-game models, textures, or third-party assets are copied, extracted, or redistributed in this package.",
        "  - Every `.fbx` mesh, JSON definition, Cycles preview render, and generator script is 100% original work by `KooshaPari` dedicated under `CC0-1.0`.",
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
        "## Mesh Geometry Summary (LOD0 + LOD1)",
        "",
        "| Item | Dimensions (W\u00d7D\u00d7H m) | Min Z (m) | LOD0 Verts | LOD0 Tris | LOD1 Tris |",
        "|---|---:|---:|---:|---:|---:|",
    ]
    for ms in mesh_stats:
        b0 = ms["lod0"]["bounds_m"]
        lines.append(
            f"| `{ms['item']}` | {b0['width_x']} \u00d7 {b0['depth_y']} \u00d7 {b0['height_z']} | "
            f"{b0['min_z']} | {ms['lod0']['vertices']} | {ms['lod0']['triangles']} | {ms['lod1']['triangles']} |"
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
            "author": AUTHOR,
            "spdxLicense": LICENSE_SPDX,
            "generatedUtc": now_utc,
            "host": "desk-win",
            "readyForModbuild": True,
            "assets": records,
            "meshStats": mesh_stats,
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

    # Print structured verification summary to stdout
    print(json.dumps({
        "ok": True,
        "mod_id": MOD_ID,
        "mod_root": str(mod_root),
        "preview_bytes": sz,
        "asset_count": len(records),
        "fbx_count": len(fbx_checks),
        "fbx_all_v7400": all(v["fbx_version"] == 7400 for v in fbx_checks.values()),
        "evidence_path": str(ev_path),
        "evidence_sha256": sha256_file(ev_path),
        "mesh_stats": mesh_stats,
        "assets": records,
    }, indent=2))


def main():
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = argv[1:]

    parser = argparse.ArgumentParser(description="Mod 7 Pack E clean-room generator")
    parser.add_argument("--mode", required=True, choices=["meshes", "render", "finalize"])
    parser.add_argument("--mod-root", required=True)
    parser.add_argument("--stats-out", default="")
    parser.add_argument("--stats-in", default="")
    parser.add_argument("--raw-render", default="")
    args = parser.parse_args(argv)

    if args.mode == "meshes":
        run_meshes_mode(args.mod_root, args.stats_out)
    elif args.mode == "render":
        run_render_mode(args.mod_root, args.raw_render)
    elif args.mode == "finalize":
        run_finalize_mode(args.mod_root, args.raw_render, args.stats_in)


if __name__ == "__main__":
    main()
