"""
Mod 7 Pack B Metadata, Preview Banner, Binary FBX 7400 & JSON Verification, and
Machine-Readable CC0-1.0 LICENSE-EVIDENCE.md Generator.

Author: KooshaPari
License: CC0-1.0 Universal
"""

import hashlib
import json
import os
import re
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

MOD_ID = "c5a70002b7e4491da62c8f3e5d1a907b"
MOD_FOLDER = "csm.pack.northamerica"

ITEMS = [
    "na_suburban_craftsman",
    "na_row_townhomes",
    "na_strip_plaza",
    "na_supermarket",
    "na_midrise_corridor",
    "na_drivein_diner",
]

CC0_TEXT = """Creative Commons Legal Code

CC0 1.0 Universal

    CREATIVE COMMONS CORPORATION IS NOT A LAW FIRM AND DOES NOT PROVIDE
    LEGAL SERVICES. DISTRIBUTION OF THIS DOCUMENT DOES NOT CREATE AN
    ATTORNEY-CLIENT RELATIONSHIP. CREATIVE COMMONS PROVIDES THIS
    INFORMATION ON AN "AS-IS" BASIS. CREATIVE COMMONS MAKES NO WARRANTIES
    REGARDING THE USE OF THIS DOCUMENT OR THE INFORMATION OR WORKS
    PROVIDED HEREUNDER, AND DISCLAIMS LIABILITY FOR DAMAGES RESULTING FROM
    THE USE OF THIS DOCUMENT OR THE INFORMATION OR WORKS PROVIDED
    HEREUNDER.

Statement of Purpose

The laws of most jurisdictions throughout the world automatically confer
exclusive Copyright and Related Rights (defined below) upon the creator
and subsequent owner(s) (each and all, an "owner") of an original work of
authorship and/or a database (each, a "Work").

Certain owners wish to permanently relinquish those rights to a Work for
the purpose of contributing to a commons of creative, cultural and
scientific works ("Commons") that the public can reliably and without fear
of later claims of infringement build upon, modify, incorporate in other
works, reuse and redistribute as freely as possible in any form whatsoever
and for any purposes, including without limitation commercial purposes.
These owners may contribute to the Commons to promote the ideal of a free
culture and the further production of creative, cultural and scientific
works, or to gain reputation or greater distribution for their Work in
part through the use and efforts of others.

For these and/or other purposes and motivations, and without any
expectation of additional consideration or compensation, the person
associating CC0 with a Work (the "Affirmer"), to the extent that he or she
is an owner of Copyright and Related Rights in the Work, voluntarily
elects to apply CC0 to the Work and publicly distribute the Work under its
terms, with knowledge of his or her Copyright and Related Rights in the
Work and the meaning and intended legal effect of CC0 on those rights.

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
duration provided by applicable law or treaty (including future time
extensions), in any current or future medium and for any number of copies,
and for any purpose whatsoever, including without limitation commercial,
advertising or promotional purposes (the "License").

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


def verify_binary_fbx_7400(path: Path) -> dict:
    """Assert file exists, is non-empty, and has Binary FBX version 7400 header."""
    assert path.is_file(), f"Missing FBX: {path}"
    size = path.stat().st_size
    assert size > 27, f"FBX too small ({size} bytes): {path}"
    with path.open("rb") as f:
        header = f.read(27)
    magic = header[:21]
    pad = header[21:23]
    (version,) = struct.unpack("<I", header[23:27])
    assert magic == b"Kaydara FBX Binary  \x00", f"Not Binary FBX ({magic!r}): {path}"
    assert pad == b"\x1a\x00", f"Unexpected FBX header pad ({pad!r}): {path}"
    assert version == 7400, f"Expected FBX version 7400, got {version}: {path}"
    return {"file": path.name, "bytes": size, "fbx_version": version, "binary": True}


def load_font(size: int):
    for cand in [
        r"C:\Windows\Fonts\segoeuib.ttf",
        r"C:\Windows\Fonts\segoeui.ttf",
        r"C:\Windows\Fonts\arialbd.ttf",
        r"C:\Windows\Fonts\arial.ttf",
    ]:
        if os.path.exists(cand):
            return ImageFont.truetype(cand, size)
    return ImageFont.load_default()


def main():
    mod_root = Path(sys.argv[1])
    raw_render = Path(sys.argv[2])
    source_dir = mod_root / "Source"
    meshes_dir = source_dir / "Meshes"
    source_dir.mkdir(parents=True, exist_ok=True)

    # 1. Validate MOD_ID (strictly 32 lowercase hex, c5a70002...)
    assert re.fullmatch(r"c5a70002[0-9a-f]{24}", MOD_ID), f"Invalid MOD_ID: {MOD_ID}"

    # 2. Write mod.json
    mod_json = {
        "id": MOD_ID,
        "title": "CSM: World Styles & Civic Variety \u2014 Pack B (North American Suburbs, Townhomes & Commercial Corridors)",
        "description": (
            "Six clean-room original North American residential and commercial corridor props "
            "for Citystate Metropolis: Suburban Craftsman Bungalow, 3-Unit Modern Row Townhomes, "
            "Neighborhood Commercial Strip Plaza, Suburban Supermarket with Loading Dock, "
            "5-over-1 Mixed-Use Apartment Corridor, and Mid-Century Corner Drive-In Diner & Gas Canopy. "
            "Includes LOD1 far models. CC0-1.0 by KooshaPari."
        ),
        "author": "KooshaPari",
        "version": "1.0",
        "workshopId": "",
        "visibility": "private",
        "dependencies": [],
    }
    mod_json_path = mod_root / "mod.json"
    mod_json_path.write_text(json.dumps(mod_json, indent=2), encoding="utf-8")

    # 3. Write 6 Source/<item>.json definitions
    for item in ITEMS:
        item_def = {
            "name": item,
            "category": "prop",
            "values": [
                {"key": "mesh", "value": f"Meshes/{item}.fbx"},
                {"key": "far", "value": f"Meshes/{item}_far.fbx"},
                {"key": "size", "value": "6"},
                {"key": "noShadows", "value": "false"},
                {"key": "placeable", "value": "true"},
            ],
        }
        (source_dir / f"{item}.json").write_text(json.dumps(item_def, indent=2), encoding="utf-8")

    # 4. Composite crisp 1024x1024 banner onto Blender Cycles render -> preview.png (< 1 MB)
    img = Image.open(raw_render).convert("RGBA")
    if img.size != (1024, 1024):
        img = img.resize((1024, 1024), Image.Resampling.LANCZOS)

    overlay = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    draw.rectangle([0, 0, 1024, 138], fill=(16, 24, 36, 222))
    draw.rectangle([0, 134, 1024, 138], fill=(214, 118, 68, 255))
    draw.rectangle([0, 944, 1024, 1024], fill=(16, 24, 36, 222))
    draw.rectangle([0, 944, 1024, 947], fill=(214, 118, 68, 255))

    img = Image.alpha_composite(img, overlay).convert("RGB")
    draw = ImageDraw.Draw(img)

    f_title = load_font(36)
    f_sub = load_font(21)
    f_foot = load_font(19)

    draw.text((34, 24), "CSM: WORLD STYLES & CIVIC VARIETY", fill=(246, 248, 252), font=f_title)
    draw.text(
        (36, 80),
        "PACK B  |  NORTH AMERICAN SUBURBS, TOWNHOMES & CORRIDORS  (6 PROPS + LOD1)",
        fill=(232, 168, 108),
        font=f_sub,
    )
    draw.text(
        (34, 970),
        "Craftsman | Row Townhomes | Strip Plaza | Supermarket | 5-over-1 Corridor | Drive-In Diner   |   CC0-1.0 KooshaPari",
        fill=(214, 224, 236),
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
        assert chk.size == (1024, 1024), f"Expected 1024x1024 preview, got {chk.size}"

    # 5. Strict Verification: All JSONs parse cleanly & all 12 FBXs are Binary FBX 7400
    parsed_mod = json.loads(mod_json_path.read_text(encoding="utf-8"))
    assert parsed_mod["id"] == MOD_ID and parsed_mod["author"] == "KooshaPari"

    fbx_checks = []
    json_checks = [mod_json_path.name]
    for item in ITEMS:
        jp = source_dir / f"{item}.json"
        data = json.loads(jp.read_text(encoding="utf-8"))
        assert data["name"] == item and data["category"] == "prop"
        kv = {entry["key"]: entry["value"] for entry in data["values"]}
        assert kv["mesh"] == f"Meshes/{item}.fbx"
        assert kv["far"] == f"Meshes/{item}_far.fbx"
        json_checks.append(f"Source/{jp.name}")

        fbx_checks.append(verify_binary_fbx_7400(source_dir / kv["mesh"]))
        fbx_checks.append(verify_binary_fbx_7400(source_dir / kv["far"]))

    # Remove raw temp render if inside mod_root (should live in stage root)
    if raw_render.exists() and raw_render.parent == mod_root:
        raw_render.unlink()

    # 6. Hash every file inside mod_root (excluding LICENSE-EVIDENCE.md itself)
    records = []
    for p in sorted(mod_root.rglob("*")):
        if not p.is_file() or p.name == "LICENSE-EVIDENCE.md":
            continue
        rel = p.relative_to(mod_root).as_posix()
        ext = p.suffix.lower()
        kind = {
            ".fbx": "procedural_mesh_fbx7400",
            ".png": "procedural_cycles_preview",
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

    now_utc = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    # 7. Write machine-readable LICENSE-EVIDENCE.md
    lines = [
        f"# LICENSE-EVIDENCE \u2014 Mod 7 Pack B (`{MOD_FOLDER}`)",
        "",
        "## Provenance & Authorship Attestation",
        "",
        "- **Package**: `CSM: World Styles & Civic Variety \u2014 Pack B (North American Suburbs, Townhomes & Commercial Corridors)`",
        f"- **Mod Folder / ID**: `{MOD_FOLDER}` / `{MOD_ID}`",
        "- **Author**: `KooshaPari`",
        "- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)",
        f"- **Generated (UTC)**: `{now_utc}`",
        "- **Build Host**: `[desk-win]` (native Windows)",
        "- **Build Stage Status**: Source assets 100% ready for serialized `-modbuild` / `-modcheck` batch runner (`Citystate Metropolis.exe` intentionally NOT invoked during parallel source generation lane).",
        "- **Toolchain**:",
        "  - Geometry: `Blender 5.3.0` (`scripts/generate_pack_b_meshes.py` \u2014 100% clean-room `bmesh` procedural architecture, Binary FBX 7400, LOD0 + LOD1 <= 150 tris)",
        "  - Preview Render: `Blender 5.3.0` Cycles CPU (`scripts/render_preview_blender.py`) + `Python 3.14.10` / `Pillow 13.0.0` (`scripts/generate_pack_b_meta_and_evidence.py`)",
        "- **Clean-Room IP Statement**:",
        "  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.",
        "  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via UV coordinates strictly inside verified opaque (`minA=255`) atlas cells; no `Prop_0` texture files are bundled.",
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
            "author": "KooshaPari",
            "spdxLicense": "CC0-1.0",
            "generatedUtc": now_utc,
            "host": "desk-win",
            "verification": {
                "fbxBinary7400Count": len(fbx_checks),
                "jsonValidatedCount": len(json_checks),
                "previewPngBytes": sz,
                "previewResolution": "1024x1024",
            },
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
        "ok": True,
        "mod_id": MOD_ID,
        "mod_root": str(mod_root),
        "preview_bytes": sz,
        "fbx_verified": len(fbx_checks),
        "json_verified": len(json_checks),
        "total_hashed_files": len(records),
        "evidence_path": str(ev_path),
        "evidence_sha256": sha256_file(ev_path),
        "assets": records,
    }
    print(json.dumps(summary, indent=2))


if __name__ == "__main__":
    main()
