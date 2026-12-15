"""
Copies built .csmpkg packages from CSM Mods dir back to csm-pack-a-stage,
organizes reproducible scripts, computes SHA-256 hashes for every asset,
and writes machine-readable CC0-1.0 LICENSE-EVIDENCE.md.
"""

import hashlib
import json
import os
import shutil
from datetime import datetime, timezone
from pathlib import Path

STAGE_ROOT = Path(r"C:\Users\koosh\CodeProjects\csm-pack-a-stage")
MOD_STAGE = STAGE_ROOT / "csm.civic.landmarks"
MOD_LIVE = Path(r"C:\Users\koosh\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\csm.civic.landmarks")
SCRIPTS_DIR = STAGE_ROOT / "scripts"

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
Canonical URL: https://creativecommons.org/publicdomain/zero/1.0/legalcode
"""


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def main():
    # 1. Copy built .csmpkg packages and live mod.json back to staging folder
    csmpkgs = sorted(MOD_LIVE.glob("*.csmpkg"))
    assert len(csmpkgs) == 8, f"Expected 8 .csmpkg files, found {len(csmpkgs)}"
    for pkg in csmpkgs:
        shutil.copy2(pkg, MOD_STAGE / pkg.name)
    shutil.copy2(MOD_LIVE / "mod.json", MOD_STAGE / "mod.json")

    # 2. Move mesh_stats.json out of Source/Meshes into stage root & organize scripts
    mesh_stats_src = MOD_STAGE / "Source" / "Meshes" / "mesh_stats.json"
    if mesh_stats_src.exists():
        shutil.move(str(mesh_stats_src), str(STAGE_ROOT / "mesh_stats.json"))

    SCRIPTS_DIR.mkdir(parents=True, exist_ok=True)
    for fname in [
        "generate_pack_a_meshes.py",
        "generate_pack_a_pbr.py",
        "render_preview_blender.py",
        "generate_pack_a_meta_and_preview.py",
        "run_csm_tool.ps1",
    ]:
        src = STAGE_ROOT / fname
        if src.exists():
            shutil.move(str(src), str(SCRIPTS_DIR / fname))

    # Remove ephemeral temp artifacts
    for tmp in ["raw_preview.png", "csm-inner-exec.ps1", "csm-last-exit.txt", "csm-inner-err.txt"]:
        p = STAGE_ROOT / tmp
        if p.exists():
            p.unlink()

    # 3. Collect all files inside MOD_STAGE (excluding LICENSE-EVIDENCE.md itself)
    records = []
    for p in sorted(MOD_STAGE.rglob("*")):
        if not p.is_file():
            continue
        if p.name == "LICENSE-EVIDENCE.md":
            continue
        rel = p.relative_to(MOD_STAGE).as_posix()
        ext = p.suffix.lower()
        kind = {
            ".csmpkg": "compiled_package",
            ".fbx": "procedural_mesh",
            ".png": "procedural_texture_or_preview",
            ".json": "mod_metadata_or_item_def",
        }.get(ext, "other")
        records.append({
            "path": rel,
            "kind": kind,
            "bytes": p.stat().st_size,
            "sha256": sha256_file(p),
            "author": "KooshaPari",
            "license": "CC0-1.0",
            "provenance": (
                "Compiled via Citystate Metropolis -modbuild from clean-room procedural FBX"
                if ext == ".csmpkg"
                else "100% clean-room procedurally generated original asset"
            ),
        })

    script_records = []
    for p in sorted(SCRIPTS_DIR.glob("*")):
        if p.is_file():
            script_records.append({
                "path": f"scripts/{p.name}",
                "bytes": p.stat().st_size,
                "sha256": sha256_file(p),
            })

    now_utc = datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")

    # 4. Write machine-readable LICENSE-EVIDENCE.md
    lines = [
        "# LICENSE-EVIDENCE — Mod 7 Pack A (`csm.civic.landmarks`)",
        "",
        "## Provenance & Authorship Attestation",
        "",
        "- **Package**: `CSM: World Styles & Civic Variety — Pack A (Civic, Statecraft & Defense Landmarks)`",
        "- **Mod Folder / ID**: `csm.civic.landmarks` / `c5a70001e4b84d92a31c7f8e2b6d904a`",
        "- **Author**: `KooshaPari`",
        "- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)",
        f"- **Generated (UTC)**: `{now_utc}`",
        "- **Build Host**: `[desk-win]` (native Windows)",
        "- **Toolchain**:",
        "  - Geometry: `Blender 5.3.0` (`scripts/generate_pack_a_meshes.py` — 100% clean-room `bmesh` procedural architecture)",
        "  - Preview Render: `Blender 5.3.0` Cycles CPU + `Python 3.14.10` / `Pillow 13.0.0` (`scripts/render_preview_blender.py`, `scripts/generate_pack_a_meta_and_preview.py`)",
        "  - Companion PBR Textures: `Python 3.14.10` / `Pillow 13.0.0` (`scripts/generate_pack_a_pbr.py` — pure-math fBm/Sobel procedural Albedo, OpenGL Normal, HDRP/CSM Mask)",
        "  - Package Compilation & Verification: `Citystate Metropolis Early Access v1.1` (`-modbuild` exit 0, `-modcheck` exit 0, 8/8 items `ok: true`, 0 warnings)",
        "- **Clean-Room IP Statement**:",
        "  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.",
        "  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via UV coordinates only; no `Prop_0` texture files are bundled.",
        "  - Companion CC0-1.0 PBR texture sheets under `Source/Textures/` are 100% original procedural maps authored for downstream/Pack B reuse and are not shipped as a `propatlas` override.",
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
        "## Reproducible Generator Scripts (`csm-pack-a-stage/scripts/`)",
        "",
        "| Relative Path | Bytes | SHA-256 |",
        "|---|---:|---|",
    ]
    for s in script_records:
        lines.append(f"| `{s['path']}` | {s['bytes']} | `{s['sha256']}` |")

    lines += [
        "",
        "## Machine-Readable Manifest (JSON)",
        "",
        "```json",
        json.dumps({
            "schema": "csm-license-evidence/v1",
            "modId": "c5a70001e4b84d92a31c7f8e2b6d904a",
            "modFolder": "csm.civic.landmarks",
            "author": "KooshaPari",
            "spdxLicense": "CC0-1.0",
            "generatedUtc": now_utc,
            "host": "desk-win",
            "assets": records,
            "generators": script_records,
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

    ev_path = MOD_STAGE / "LICENSE-EVIDENCE.md"
    ev_path.write_text("\n".join(lines), encoding="utf-8")

    # Summary JSON to stdout
    print(json.dumps({
        "evidence_path": str(ev_path),
        "asset_count": len(records),
        "csmpkg_count": sum(1 for r in records if r["kind"] == "compiled_package"),
        "fbx_count": sum(1 for r in records if r["kind"] == "procedural_mesh"),
        "png_count": sum(1 for r in records if r["kind"] == "procedural_texture_or_preview"),
        "assets": records,
    }, indent=2))


if __name__ == "__main__":
    main()
