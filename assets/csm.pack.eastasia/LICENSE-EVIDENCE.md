# LICENSE-EVIDENCE - Mod 7 Pack D (`csm.pack.eastasia`)

## Provenance & Authorship Attestation

- **Package**: `CSM: World Styles & Civic Variety - Pack D (East Asian & Global High-Density Mixed-Use)`
- **Mod Folder / ID**: `csm.pack.eastasia` / `c5a70004d8e24f71b9a63c50e17a842d`
- **Author**: `KooshaPari`
- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)
- **Generated (UTC)**: `2026-12-15T09:28:07Z`
- **Build Host**: `[desk-win]` (native Windows)
- **Build State**: Ready for serialized batch `Citystate Metropolis.exe -modbuild` / `-modcheck` (not invoked during parallel staging lane).
- **Toolchain**:
  - Geometry: `Blender 5.3.0` (`generate_pack_d.py --mode meshes` - 100% clean-room `bmesh` procedural architecture, Binary FBX 7400)
  - Preview Render: `Blender 5.3.0` Cycles CPU + `Python 3.14` / `Pillow` (`generate_pack_d.py --mode preview` & `--mode finalize`)
  - Verification: Standalone Blender 5.3.0 FBX re-import, binary header, UV-bounds, manifold/loose-vert, JSON schema, and PNG checks (`--mode verify-fbx`)
- **Clean-Room IP Statement**:
  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.
  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via verified opaque UV coordinates only; no `Prop_0` texture files are bundled.

## Asset Inventory & SHA-256 Checksums

| Relative Path | Kind | Bytes | Author | License | SHA-256 |
|---|---|---:|---|---|---|
| `generate_pack_d.py` | `procedural_generator_script` | 73165 | `KooshaPari` | `CC0-1.0` | `752297db2d56501090d5965da0987b5b79199650ff109e82a07bca3b9df5d587` |
| `mod.json` | `mod_metadata_or_item_def` | 654 | `KooshaPari` | `CC0-1.0` | `e3d3a7e6473d197f5137dedc3e18752524e7cfd38c4d8f5b2dc31ee4aee59539` |
| `preview.png` | `procedural_preview` | 555472 | `KooshaPari` | `CC0-1.0` | `847fdcdd1e1cbb07fa7658c713f4a3eb5938c20eda9864d4755a1f9e79783271` |
| `Source/ea_mansion_midrise.json` | `mod_metadata_or_item_def` | 442 | `KooshaPari` | `CC0-1.0` | `0538319cdd7e420a81a154a5f2be148f0fddf082efc3d96b954e32639e16a3a7` |
| `Source/ea_pencil_tower.json` | `mod_metadata_or_item_def` | 433 | `KooshaPari` | `CC0-1.0` | `6055683b6e8764e0e3ebe489d1586b4e12ff8bb5ddfe518575134a6280f62287` |
| `Source/ea_pocket_shrine_garden.json` | `mod_metadata_or_item_def` | 457 | `KooshaPari` | `CC0-1.0` | `e57e4c5e0bc6139386bd5dd8cac1713630c6e0ac5368c2b7c110ca0fd6a8c07d` |
| `Source/ea_shotengai_arcade.json` | `mod_metadata_or_item_def` | 445 | `KooshaPari` | `CC0-1.0` | `5f9b29359947ae1c040ef34a52590a521ff70932106a1cb1bc771b3bbfb404a8` |
| `Source/ea_tech_datacenter.json` | `mod_metadata_or_item_def` | 442 | `KooshaPari` | `CC0-1.0` | `8a114439ac73dc6807115a57a3b0488753de0802fef4dc2e45d8a5da07e6c974` |
| `Source/ea_transit_station_plaza.json` | `mod_metadata_or_item_def` | 460 | `KooshaPari` | `CC0-1.0` | `e117556b7e7f4fee2c72b14fc49ee7dd0ed1e9b8856ce964ca098a285e3c37b9` |
| `Source/Meshes/ea_mansion_midrise.fbx` | `procedural_mesh` | 38268 | `KooshaPari` | `CC0-1.0` | `dfd20aaa3306a042a291ec6e61e3323dab3d82e4a5da1e3b8d72db2ebef99b0d` |
| `Source/Meshes/ea_mansion_midrise_far.fbx` | `procedural_mesh` | 12812 | `KooshaPari` | `CC0-1.0` | `434467e5853027ea1432acfff7cedbb440adc7a81b5319b16bf7e92c737766b7` |
| `Source/Meshes/ea_pencil_tower.fbx` | `procedural_mesh` | 33996 | `KooshaPari` | `CC0-1.0` | `12816293d84054324c8d958602c85c6bfbe2a78bcfaa7bfad701411c751d5043` |
| `Source/Meshes/ea_pencil_tower_far.fbx` | `procedural_mesh` | 13148 | `KooshaPari` | `CC0-1.0` | `2e5362c70bac5fc8589e6ba80c1039a3784cdf9c8f6f2cefa774fd252238e8f9` |
| `Source/Meshes/ea_pocket_shrine_garden.fbx` | `procedural_mesh` | 28076 | `KooshaPari` | `CC0-1.0` | `9f5351d65b39454342355b38ceffb2d5a5bfc0de552c7cb4b1e3b52042f7d914` |
| `Source/Meshes/ea_pocket_shrine_garden_far.fbx` | `procedural_mesh` | 13372 | `KooshaPari` | `CC0-1.0` | `c82eddf620694200287cbaf94d43a93dd77b5c910678c6b7fe1ae4cb5228a3c3` |
| `Source/Meshes/ea_shotengai_arcade.fbx` | `procedural_mesh` | 33516 | `KooshaPari` | `CC0-1.0` | `fd5282e06e1b2cdba556ff9b9ed1af6046e82fb137c47efe0f33f5ea129daae0` |
| `Source/Meshes/ea_shotengai_arcade_far.fbx` | `procedural_mesh` | 12860 | `KooshaPari` | `CC0-1.0` | `27722165fcfaeb6542feb3ccf8eb72f0a40a1885b2cbd2eb19d631d161ac8abb` |
| `Source/Meshes/ea_tech_datacenter.fbx` | `procedural_mesh` | 28252 | `KooshaPari` | `CC0-1.0` | `eb8611dc5464bd2bf7f18211aa4f4cf7b6f344ef986f41cb7db6afa630baa364` |
| `Source/Meshes/ea_tech_datacenter_far.fbx` | `procedural_mesh` | 12876 | `KooshaPari` | `CC0-1.0` | `354dc952c1f362cf1c8f6c506907415fd768f7b9aeeeb352b6c6e4d7147c0bc6` |
| `Source/Meshes/ea_transit_station_plaza.fbx` | `procedural_mesh` | 23420 | `KooshaPari` | `CC0-1.0` | `0ac6cb15cf6daf2fdec29b552dc003dc7dfa62062a7ac90789f7371e46007bbd` |
| `Source/Meshes/ea_transit_station_plaza_far.fbx` | `procedural_mesh` | 12844 | `KooshaPari` | `CC0-1.0` | `0ddd229d7a043d386a48262dd3b223cc9598d8cc2103e78de71e459696448dbf` |

## Machine-Readable Manifest (JSON)

```json
{
  "schema": "csm-license-evidence/v1",
  "modId": "c5a70004d8e24f71b9a63c50e17a842d",
  "modFolder": "csm.pack.eastasia",
  "author": "KooshaPari",
  "spdxLicense": "CC0-1.0",
  "generatedUtc": "2026-12-15T09:28:07Z",
  "host": "desk-win",
  "buildState": "ready_for_batch_modbuild",
  "assets": [
    {
      "path": "generate_pack_d.py",
      "kind": "procedural_generator_script",
      "bytes": 73165,
      "sha256": "752297db2d56501090d5965da0987b5b79199650ff109e82a07bca3b9df5d587",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "mod.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 654,
      "sha256": "e3d3a7e6473d197f5137dedc3e18752524e7cfd38c4d8f5b2dc31ee4aee59539",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "preview.png",
      "kind": "procedural_preview",
      "bytes": 555472,
      "sha256": "847fdcdd1e1cbb07fa7658c713f4a3eb5938c20eda9864d4755a1f9e79783271",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_mansion_midrise.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 442,
      "sha256": "0538319cdd7e420a81a154a5f2be148f0fddf082efc3d96b954e32639e16a3a7",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_pencil_tower.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 433,
      "sha256": "6055683b6e8764e0e3ebe489d1586b4e12ff8bb5ddfe518575134a6280f62287",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_pocket_shrine_garden.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 457,
      "sha256": "e57e4c5e0bc6139386bd5dd8cac1713630c6e0ac5368c2b7c110ca0fd6a8c07d",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_shotengai_arcade.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 445,
      "sha256": "5f9b29359947ae1c040ef34a52590a521ff70932106a1cb1bc771b3bbfb404a8",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_tech_datacenter.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 442,
      "sha256": "8a114439ac73dc6807115a57a3b0488753de0802fef4dc2e45d8a5da07e6c974",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/ea_transit_station_plaza.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 460,
      "sha256": "e117556b7e7f4fee2c72b14fc49ee7dd0ed1e9b8856ce964ca098a285e3c37b9",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_mansion_midrise.fbx",
      "kind": "procedural_mesh",
      "bytes": 38268,
      "sha256": "dfd20aaa3306a042a291ec6e61e3323dab3d82e4a5da1e3b8d72db2ebef99b0d",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_mansion_midrise_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 12812,
      "sha256": "434467e5853027ea1432acfff7cedbb440adc7a81b5319b16bf7e92c737766b7",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_pencil_tower.fbx",
      "kind": "procedural_mesh",
      "bytes": 33996,
      "sha256": "12816293d84054324c8d958602c85c6bfbe2a78bcfaa7bfad701411c751d5043",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_pencil_tower_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 13148,
      "sha256": "2e5362c70bac5fc8589e6ba80c1039a3784cdf9c8f6f2cefa774fd252238e8f9",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_pocket_shrine_garden.fbx",
      "kind": "procedural_mesh",
      "bytes": 28076,
      "sha256": "9f5351d65b39454342355b38ceffb2d5a5bfc0de552c7cb4b1e3b52042f7d914",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_pocket_shrine_garden_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 13372,
      "sha256": "c82eddf620694200287cbaf94d43a93dd77b5c910678c6b7fe1ae4cb5228a3c3",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_shotengai_arcade.fbx",
      "kind": "procedural_mesh",
      "bytes": 33516,
      "sha256": "fd5282e06e1b2cdba556ff9b9ed1af6046e82fb137c47efe0f33f5ea129daae0",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_shotengai_arcade_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 12860,
      "sha256": "27722165fcfaeb6542feb3ccf8eb72f0a40a1885b2cbd2eb19d631d161ac8abb",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_tech_datacenter.fbx",
      "kind": "procedural_mesh",
      "bytes": 28252,
      "sha256": "eb8611dc5464bd2bf7f18211aa4f4cf7b6f344ef986f41cb7db6afa630baa364",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_tech_datacenter_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 12876,
      "sha256": "354dc952c1f362cf1c8f6c506907415fd768f7b9aeeeb352b6c6e4d7147c0bc6",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_transit_station_plaza.fbx",
      "kind": "procedural_mesh",
      "bytes": 23420,
      "sha256": "0ac6cb15cf6daf2fdec29b552dc003dc7dfa62062a7ac90789f7371e46007bbd",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/ea_transit_station_plaza_far.fbx",
      "kind": "procedural_mesh",
      "bytes": 12844,
      "sha256": "0ddd229d7a043d386a48262dd3b223cc9598d8cc2103e78de71e459696448dbf",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    }
  ]
}
```

## Full License Text (`CC0-1.0`)

```text
Creative Commons Legal Code - CC0 1.0 Universal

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
```
