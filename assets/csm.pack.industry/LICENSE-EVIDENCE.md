# License Evidence — csm.pack.industry (Pack F: Supply Chains & Heavy Industry)

- **Pack**: `csm.pack.industry`
- **Title**: CSM: World Styles & Civic Variety — Pack F (Supply Chains & Heavy Industry)
- **Author**: KooshaPari
- **License**: CC0-1.0 (public domain dedication)
- **Date**: 2026-12-18
- **Build host**: `[mac]` (macOS arm64) with `/Applications/Blender.app/Contents/MacOS/Blender` 4.4.3 and Python/Pillow

## Provenance (clean-room)

All assets in this pack are original, procedurally generated, clean-room works created for this pack:

- All 3D meshes (`Source/Meshes/*.fbx`, 7 LOD0 + 7 LOD1 `_far.fbx`) were procedurally generated from scratch by `Source/Scripts/generate_pack_f_meshes.py` using Blender's Python API (`bpy`/`bmesh`). No third-party meshes, scans, photogrammetry, kitbash parts, or copyrighted game assets were used.
- UVs are mapped procedurally to generic rectangular atlas regions of the CSM shared `Prop_0` 8x8 atlas (no third-party texture images bundled; the game supplies the atlas).
- The preview (`preview.png`) was rendered from these same original meshes via `Source/Scripts/render_pack_f_preview.py` and composited by `Source/Scripts/generate_pack_f_meta_and_preview.py` (Pillow). Fonts used are system fonts for label text only.
- `mod.json` and per-item `Source/*.json` were authored for this pack.
- No proprietary logos, trademarks, or real-world branded signage are included.

## Included items (7)

1. `concrete_plant` — twin aggregate/cement silos, mixer tower, conveyor chute, truck loading bay
2. `brickworks` — Hoffmann kiln hall, brick smokestack, clay drying shed, brick pallets
3. `steel_mill` — structural bay with monitor roof, furnace stacks, overhead crane frame, slag/ingot yard
4. `timber_yard` — timber-framed sawmill shed, log gantry frame, stacked lumber cribs
5. `grain_silo` — clustered corrugated silos, elevator headhouse, receiving hopper, conveyor gallery
6. `rail_freight_terminal` — corrugated transfer shed with awning, rail-side dock, intermodal containers, gantry crane
7. `district_heating_plant` — boiler hall, dual insulated hot-water accumulator tanks, twin flues, pipe bridge manifold

## CC0-1.0 Summary

To the extent possible under law, the author has waived all copyright and related or neighboring rights to these assets under CC0 1.0 Universal. This work is published from: United States. You can copy, modify, distribute and perform the work, even for commercial purposes, all without asking permission.
