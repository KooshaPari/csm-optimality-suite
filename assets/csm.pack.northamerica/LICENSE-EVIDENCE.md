# LICENSE-EVIDENCE — Mod 7 Pack B (`csm.pack.northamerica`)

## Provenance & Authorship Attestation

- **Package**: `CSM: World Styles & Civic Variety — Pack B (North American Suburbs, Townhomes & Commercial Corridors)`
- **Mod Folder / ID**: `csm.pack.northamerica` / `c5a70002b7e4491da62c8f3e5d1a907b`
- **Author**: `KooshaPari`
- **License**: `CC0-1.0` (`SPDX-License-Identifier: CC0-1.0`)
- **Generated (UTC)**: `2026-12-15T09:25:52Z`
- **Build Host**: `[desk-win]` (native Windows)
- **Build Stage Status**: Source assets 100% ready for serialized `-modbuild` / `-modcheck` batch runner (`Citystate Metropolis.exe` intentionally NOT invoked during parallel source generation lane).
- **Toolchain**:
  - Geometry: `Blender 5.3.0` (`scripts/generate_pack_b_meshes.py` — 100% clean-room `bmesh` procedural architecture, Binary FBX 7400, LOD0 + LOD1 <= 150 tris)
  - Preview Render: `Blender 5.3.0` Cycles CPU (`scripts/render_preview_blender.py`) + `Python 3.14.10` / `Pillow 13.0.0` (`scripts/generate_pack_b_meta_and_evidence.py`)
- **Clean-Room IP Statement**:
  - Zero base-game models, textures, or third-party assets are copied or redistributed in this package.
  - Per Citystate Metropolis `Modding/Docs/Content.md`, `prop` items have no per-prop texture slots and reference the runtime shared `Prop_0` material via UV coordinates strictly inside verified opaque (`minA=255`) atlas cells; no `Prop_0` texture files are bundled.

## Asset Inventory & SHA-256 Checksums

| Relative Path | Kind | Bytes | Author | License | SHA-256 |
|---|---|---:|---|---|---|
| `mod.json` | `mod_metadata_or_item_def` | 693 | `KooshaPari` | `CC0-1.0` | `415031344536df09a9dcfe407ae26460fc19073d00e23a89063eceefe5187070` |
| `preview.png` | `procedural_cycles_preview` | 994009 | `KooshaPari` | `CC0-1.0` | `e6f121c1236e309119588ea0fe7b2f9a322c55eaad99f42fac32f8498f417945` |
| `scripts/generate_pack_b_meshes.py` | `procedural_generator_script` | 50237 | `KooshaPari` | `CC0-1.0` | `aa72d1ffc33a9c722fa18af69013ee54bcbe9c73f33f45e873bbe203034ea5e8` |
| `scripts/generate_pack_b_meta_and_evidence.py` | `procedural_generator_script` | 15755 | `KooshaPari` | `CC0-1.0` | `d236c76e04b8508dc10cdf70c0b997ca458fd84aff489425ca974ff4b5314ad9` |
| `scripts/render_preview_blender.py` | `procedural_generator_script` | 4487 | `KooshaPari` | `CC0-1.0` | `dba69df471d9708f75b83cb8da2f857d466bbef535eb10debe49bd12afb7d83d` |
| `Source/Meshes/na_drivein_diner.fbx` | `procedural_mesh_fbx7400` | 23308 | `KooshaPari` | `CC0-1.0` | `f3a75b9a369eb55611e96ffff54d6291dc0e1c88c03be14167322a04233e2cf7` |
| `Source/Meshes/na_drivein_diner_far.fbx` | `procedural_mesh_fbx7400` | 13020 | `KooshaPari` | `CC0-1.0` | `7ccf3b1f5caed6284e06afc6e08130f5fd00d4391fc18de0e25e4d7c484e168d` |
| `Source/Meshes/na_midrise_corridor.fbx` | `procedural_mesh_fbx7400` | 42636 | `KooshaPari` | `CC0-1.0` | `0ba277a2d1e69784e573a4126ccd2a8d06263c9f4e274512190d1de90cbde9ee` |
| `Source/Meshes/na_midrise_corridor_far.fbx` | `procedural_mesh_fbx7400` | 12668 | `KooshaPari` | `CC0-1.0` | `6e776d26295091633b01284190641b2c3a54b80cdb4870710886cc3e004bead1` |
| `Source/Meshes/na_row_townhomes.fbx` | `procedural_mesh_fbx7400` | 42444 | `KooshaPari` | `CC0-1.0` | `4f39d0b03960a9b73c6106ff3f8accaf03a985a778f2c9d308a7d753a019aae5` |
| `Source/Meshes/na_row_townhomes_far.fbx` | `procedural_mesh_fbx7400` | 13324 | `KooshaPari` | `CC0-1.0` | `20a740313bfa82df9432bb270e37a99c7f8fe1fed0b60a643c4f2026a9746789` |
| `Source/Meshes/na_strip_plaza.fbx` | `procedural_mesh_fbx7400` | 25852 | `KooshaPari` | `CC0-1.0` | `f57c262f892bf38b9cad09f0d3966baf1e0f01e0e09b2c55c1e9f7f28454b350` |
| `Source/Meshes/na_strip_plaza_far.fbx` | `procedural_mesh_fbx7400` | 12620 | `KooshaPari` | `CC0-1.0` | `b0403e4f66b8484f8df4ca9ad9f066aa15fd6216ea9b0eb6710efda51104157e` |
| `Source/Meshes/na_suburban_craftsman.fbx` | `procedural_mesh_fbx7400` | 28268 | `KooshaPari` | `CC0-1.0` | `7e291b8c86ed24cf70b55353897bae0162ba3a5fcd02095f9069de66f65dc8ff` |
| `Source/Meshes/na_suburban_craftsman_far.fbx` | `procedural_mesh_fbx7400` | 13004 | `KooshaPari` | `CC0-1.0` | `8ffb03bbe75900b30f897af10bb709d7ea2c8c28da39bc6f988e59600c959587` |
| `Source/Meshes/na_supermarket.fbx` | `procedural_mesh_fbx7400` | 28988 | `KooshaPari` | `CC0-1.0` | `ea36d813d70831c1e367c149361c4450049d7ca6bd92e87c04bbf61f7e4e072c` |
| `Source/Meshes/na_supermarket_far.fbx` | `procedural_mesh_fbx7400` | 12668 | `KooshaPari` | `CC0-1.0` | `ef359d60904ffc5708c757460692d511494286be4bd2ac20fa3e44ec5c663616` |
| `Source/na_drivein_diner.json` | `mod_metadata_or_item_def` | 434 | `KooshaPari` | `CC0-1.0` | `8ccfaa29f063a13e660848d0829096ebd9b574bca021789e55addcf86628b4ab` |
| `Source/na_midrise_corridor.json` | `mod_metadata_or_item_def` | 443 | `KooshaPari` | `CC0-1.0` | `909157ebe4d079b0a6c5fcacf8c4184a5fdaf53b6b1613bc8b29006be6bd02c9` |
| `Source/na_row_townhomes.json` | `mod_metadata_or_item_def` | 434 | `KooshaPari` | `CC0-1.0` | `739f749119e09ec7be5b2c68c82d9403a5c7e970183418d0f69dc2a7153b9233` |
| `Source/na_strip_plaza.json` | `mod_metadata_or_item_def` | 428 | `KooshaPari` | `CC0-1.0` | `a69413a6ef117068b9bea8cf35265446e12d08a238c43bc05ef2bff7fc71f518` |
| `Source/na_suburban_craftsman.json` | `mod_metadata_or_item_def` | 449 | `KooshaPari` | `CC0-1.0` | `c461df4a97d2623f4a1b270015d0ee81c9b9fbf634080394486c79f35095ad5b` |
| `Source/na_supermarket.json` | `mod_metadata_or_item_def` | 428 | `KooshaPari` | `CC0-1.0` | `095dfb12dd035b73e5defc7d009127d73e65dc3e18383680caad9e537ffc42a8` |

## Machine-Readable Manifest (JSON)

```json
{
  "schema": "csm-license-evidence/v1",
  "modId": "c5a70002b7e4491da62c8f3e5d1a907b",
  "modFolder": "csm.pack.northamerica",
  "author": "KooshaPari",
  "spdxLicense": "CC0-1.0",
  "generatedUtc": "2026-12-15T09:25:52Z",
  "host": "desk-win",
  "verification": {
    "fbxBinary7400Count": 12,
    "jsonValidatedCount": 7,
    "previewPngBytes": 994009,
    "previewResolution": "1024x1024"
  },
  "assets": [
    {
      "path": "mod.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 693,
      "sha256": "415031344536df09a9dcfe407ae26460fc19073d00e23a89063eceefe5187070",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "preview.png",
      "kind": "procedural_cycles_preview",
      "bytes": 994009,
      "sha256": "e6f121c1236e309119588ea0fe7b2f9a322c55eaad99f42fac32f8498f417945",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "scripts/generate_pack_b_meshes.py",
      "kind": "procedural_generator_script",
      "bytes": 50237,
      "sha256": "aa72d1ffc33a9c722fa18af69013ee54bcbe9c73f33f45e873bbe203034ea5e8",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "scripts/generate_pack_b_meta_and_evidence.py",
      "kind": "procedural_generator_script",
      "bytes": 15755,
      "sha256": "d236c76e04b8508dc10cdf70c0b997ca458fd84aff489425ca974ff4b5314ad9",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "scripts/render_preview_blender.py",
      "kind": "procedural_generator_script",
      "bytes": 4487,
      "sha256": "dba69df471d9708f75b83cb8da2f857d466bbef535eb10debe49bd12afb7d83d",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_drivein_diner.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 23308,
      "sha256": "f3a75b9a369eb55611e96ffff54d6291dc0e1c88c03be14167322a04233e2cf7",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_drivein_diner_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 13020,
      "sha256": "7ccf3b1f5caed6284e06afc6e08130f5fd00d4391fc18de0e25e4d7c484e168d",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_midrise_corridor.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 42636,
      "sha256": "0ba277a2d1e69784e573a4126ccd2a8d06263c9f4e274512190d1de90cbde9ee",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_midrise_corridor_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 12668,
      "sha256": "6e776d26295091633b01284190641b2c3a54b80cdb4870710886cc3e004bead1",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_row_townhomes.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 42444,
      "sha256": "4f39d0b03960a9b73c6106ff3f8accaf03a985a778f2c9d308a7d753a019aae5",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_row_townhomes_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 13324,
      "sha256": "20a740313bfa82df9432bb270e37a99c7f8fe1fed0b60a643c4f2026a9746789",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_strip_plaza.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 25852,
      "sha256": "f57c262f892bf38b9cad09f0d3966baf1e0f01e0e09b2c55c1e9f7f28454b350",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_strip_plaza_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 12620,
      "sha256": "b0403e4f66b8484f8df4ca9ad9f066aa15fd6216ea9b0eb6710efda51104157e",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_suburban_craftsman.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 28268,
      "sha256": "7e291b8c86ed24cf70b55353897bae0162ba3a5fcd02095f9069de66f65dc8ff",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_suburban_craftsman_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 13004,
      "sha256": "8ffb03bbe75900b30f897af10bb709d7ea2c8c28da39bc6f988e59600c959587",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_supermarket.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 28988,
      "sha256": "ea36d813d70831c1e367c149361c4450049d7ca6bd92e87c04bbf61f7e4e072c",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/Meshes/na_supermarket_far.fbx",
      "kind": "procedural_mesh_fbx7400",
      "bytes": 12668,
      "sha256": "ef359d60904ffc5708c757460692d511494286be4bd2ac20fa3e44ec5c663616",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_drivein_diner.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 434,
      "sha256": "8ccfaa29f063a13e660848d0829096ebd9b574bca021789e55addcf86628b4ab",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_midrise_corridor.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 443,
      "sha256": "909157ebe4d079b0a6c5fcacf8c4184a5fdaf53b6b1613bc8b29006be6bd02c9",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_row_townhomes.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 434,
      "sha256": "739f749119e09ec7be5b2c68c82d9403a5c7e970183418d0f69dc2a7153b9233",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_strip_plaza.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 428,
      "sha256": "a69413a6ef117068b9bea8cf35265446e12d08a238c43bc05ef2bff7fc71f518",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_suburban_craftsman.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 449,
      "sha256": "c461df4a97d2623f4a1b270015d0ee81c9b9fbf634080394486c79f35095ad5b",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    },
    {
      "path": "Source/na_supermarket.json",
      "kind": "mod_metadata_or_item_def",
      "bytes": 428,
      "sha256": "095dfb12dd035b73e5defc7d009127d73e65dc3e18383680caad9e537ffc42a8",
      "author": "KooshaPari",
      "license": "CC0-1.0",
      "provenance": "100% clean-room procedurally generated original asset"
    }
  ]
}
```

## Full License Text (`CC0-1.0`)

```text
Creative Commons Legal Code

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
```
