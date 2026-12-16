# CSM Optimality Suite (`csm-optimality-suite`)

Unified **14-mod** (**6 owned code mods + 5 clean-room asset packs totaling 34 props + 3 procedural growable building styles**) gameplay, simulation, telemetry, and asset suite for **Citystate Metropolis** (verified against `Early Access v1.2`), backed by a pure, deterministic, integer-fixed-point C# 9.0 simulation core (`Csm.Optimality.Core`).

---

## Included Deployed Mods (14 Owned — 6 Code Mods + 5 Asset Packs [34 Props] + 3 Building Styles)

| # | Mod Title | Deployed Folder | `mod.json` ID | Hotkey / Access | Summary |
|---|---|---|---|---|---|
| 1 | **CSM: Statecraft** | `csm.statecraft` | `9a4e7c12d83f4b6ea12f8c503e9d4b71` | `Ctrl+Shift+1` (rebindable) + Tool Button | Political Compass, Coalition Parliament & Custom Policy Creator, 36+ enactable policies across 6 domains, 25 government types, 5-bloc electorate conservation, 8-factor additive approval, Central Bank monetary policy & inflation, credit ratings (`AAA`-`D`), exact discrete Gini, civil unrest, and painted spatial district ordinances (`11/11` Harmony postfixes). |
| 2 | **CSM: Civic Pulse** | `csm.civicpulse` | `7c31b5e94f2a48d69c0e6a1d5b8f2e43` | `Ctrl+Shift+2` (rebindable) + Tool Button | InfoLoom-grade live city telemetry, ranked Causal Chain Inspector, Statecraft & Civis cross-mod telemetry links, and loopback-only HTTP + JSON-RPC 2.0 MCP News Bridge (`http://127.0.0.1:18642`). |
| 3 | **CSM: District Placemaker & Platter** | `csm.livingblocks` | `4f8c2a61b9e34d728a51c3e0d6b94f12` | `Ctrl+Shift+3` (rebindable) + Tool Button | Block-scale urbanism & architectural style orchestration: whole-district procedural parcel subdivision over real road splines (7 platter presets), block platter capture/rotate/stamp, batch neighborhood Building Style & height-envelope painting, and live `SGModDraw` world previews (`3/3` Harmony postfixes). |
| 4 | **CSM: Anno/W&R Logistics & Ant-Hill Agents** | `csm.realeconomy` | `6d1a9e43c7b2458f9e20a4d8b3c17e54` | `Ctrl+Shift+4` (rebindable) + Tool Button | 17-good 3-tier Anno/W&R physical supply chain anchored to real city lots, `SplitMix64` terrain resource deposits, Distribution Offices, Border Customs, pooled HDRP 3D spline-routed freight/commuter/service agents, `SGModDraw` overlays, and Raycaster click inspection (`1/1` Harmony postfix). |
| 5 | **CSM: Signal & Street Control** | `csm.signalcontrol` | `3b7e5f29a1d44c86b0f3e291c8a56d38` | `Ctrl+Shift+5` (rebindable) + Tool Button | Burst-safe TM:PE-lite traffic engineering (`0` Burst patches; main-thread `TrafficUpdated` only): junction control overrides, deterministic Green Wave corridors, speed limits, dynamic congestion toll gantries, scheduled Road Works zones, and `SGModDraw` overlays. |
| 6 | **CSM: Dynamic World** | `csm.dynamicworld` | `8e2d4c75f0a94b13a6c8d519e4b27f96` | `Ctrl+Shift+6` (rebindable) + Tool Button | 24-hour rush-hour & freight schedule synced to `Sun._.hour`, deterministic 4-season weather with safe HDRP VolumetricClouds/Fog hooks, 4 annual civic festivals with News & Fireworks, and opt-in urban disasters (disabled by default) (`2/2` Harmony postfixes). |
| 7A | **CSM: World Styles & Civic Variety ΓÇö Pack A** | `csm.civic.landmarks` | `c5a70001e4b84d92a31c7f8e2b6d904a` | Placeable Props Menu | 8 clean-room procedurally generated original CC0-1.0 civic, statecraft, infrastructure, and defense landmark props (`civic_city_hall`, `civic_courthouse`, `civic_central_bank`, `civic_market_hall`, `civic_logistics_hub`, `civic_clinic`, `civic_wte_plant`, `defense_radar_pad`) with LOD0 + LOD1 far models (`assets/csm.civic.landmarks/`). |
| 7B | **CSM: World Styles & Civic Variety ΓÇö Pack B (North American Suburbs, Townhomes & Commercial Corridors)** | `csm.pack.northamerica` | `c5a70002b7e4491da62c8f3e5d1a907b` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 North American props (`na_suburban_craftsman`, `na_row_townhomes`, `na_midrise_corridor`, `na_strip_plaza`, `na_supermarket`, `na_drivein_diner`) with LOD0 + LOD1 far models (`assets/csm.pack.northamerica/`). |
| 7C | **CSM: World Styles & Civic Variety ΓÇö Pack C (European Historic & Perimeter-Block Mixed-Use)** | `csm.pack.europe` | `c5a70003e9c441b8a72f6d19e84b3c05` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 European props (`eu_haussmann_corner`, `eu_courtyard_perimeter`, `eu_canal_rowhouse`, `eu_corner_bakery_cafe`, `eu_modernist_civic_hall`, `eu_tram_plaza_kiosk`) with LOD0 + LOD1 far models (`assets/csm.pack.europe/`). |
| 7D | **CSM: World Styles & Civic Variety ΓÇö Pack D (East Asian & Global High-Density Mixed-Use)** | `csm.pack.eastasia` | `c5a70004d8e24f71b9a63c50e17a842d` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 East Asian high-density props (`ea_shotengai_arcade`, `ea_pencil_tower`, `ea_mansion_midrise`, `ea_transit_station_plaza`, `ea_tech_datacenter`, `ea_pocket_shrine_garden`) with LOD0 + LOD1 far models (`assets/csm.pack.eastasia/`). |
| 7E | **CSM: Civis Metropolis ΓÇö Pack E (Cold War to Modern Defense & Fortification Kit)** | `csm.pack.defense` | `c5a70005d9e24b71a84f3c6e1b902d5e` | Placeable Props Menu | 8 clean-room procedurally generated original CC0-1.0 defense & fortification props (`def_command_hq`, `def_sam_launcher_pad`, `def_airbase_hangar`, `def_mbt_revetment`, `def_helipad_fob`, `def_supply_depot`, `def_border_checkpoint`, `def_coastal_pier_battery`) with LOD0 + LOD1 far models (`assets/csm.pack.defense/`). |
| 8A | **North American 5-over-1 & Brick Townhome Style** | `csm.style.american` | `c5b80001000040008000000000000001` | Growable Building Style (`estate:MC:MidRise`) | Clean-room CC0-1.0 procedural North American mid-rise residential style (`American_5over1_Brick.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 28 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.american/`). |
| 8B | **European Haussmann & Courtyard Perimeter Style** | `csm.style.european` | `c5b80002000040008000000000000002` | Growable Building Style (`estate:UC:MidRise`) | Clean-room CC0-1.0 procedural European upper-class mid-rise residential style (`European_Haussmann_Perimeter.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 24 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.european/`). |
| 8C | **East Asian High-Density Mixed-Use Style** | `csm.style.eastasian` | `c5b80003000040008000000000000003` | Growable Building Style (`estate:MC:HighRise`) | Clean-room CC0-1.0 procedural East Asian high-rise residential & mixed-use style (`EastAsian_HighDensity_MixedUse.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 24 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.eastasian/`). |

> **Hotkey & Ownership Note:**
> - All **6 owned code mods** use **`Ctrl+Shift+1` through `Ctrl+Shift+6`** by default (plus optional rebindable keys under `Settings > Input > Mods`), guaranteeing **zero conflict** with vanilla `F7` (Mod Console), `F8` (Metropolis Sandbox Menu), and the dedicated `civis.metropolis` agent's `F9` / `F10` hotkeys.
> - **`civis.metropolis` Ownership Yield:** `Mods\civis.metropolis` (`F9` Overlay / `F10` CivisTool) is owned exclusively by its dedicated agent and must **never** be overlapped or overwritten by this suite. `src/Csm.CivisMetropolis.Mod` is retained in-repo for reference only and is excluded from default deployment (`scripts/deploy-mods.ps1`), `-modcheck` (`scripts/run-modcheck-all.ps1`), and preview generation.

---

## Loopback HTTP & MCP Bridge (`CSM: Civic Pulse`)

When `CSM: Civic Pulse` is loaded (enabled by default in Mod Settings), it starts a **loopback-only** (`127.0.0.1`) HTTP & JSON-RPC 2.0 MCP server at **`http://127.0.0.1:18642`** (configurable port):

- **REST Endpoints:**
  - `GET http://127.0.0.1:18642/health` ΓÇö bridge liveness & version
  - `GET http://127.0.0.1:18642/api/v1/snapshot` ΓÇö live `CityPulseSnapshot` JSON (macro, utilities, traffic, Statecraft & cross-mod telemetry)
  - `GET http://127.0.0.1:18642/api/v1/causal` ΓÇö ranked `CausalChain` root-cause diagnostics
  - `GET http://127.0.0.1:18642/api/v1/history` ΓÇö rolling telemetry history
  - `POST http://127.0.0.1:18642/api/v1/news/headline` ΓÇö sanitized, rate-limited news headline injection into in-game CSM News
- **JSON-RPC 2.0 MCP Endpoint:** `POST http://127.0.0.1:18642/mcp`
  - Tools: `get_city_snapshot`, `get_causal_diagnostics`, `get_statecraft_summary`, `inject_city_headline`

---

## Architecture Highlights

- **Zero External Dependencies (`Csm.Optimality.Core`)**: Targets `net8.0;netstandard2.1` using C# 9.0 and pure .NET BCL only ΓÇö zero Unity, CSM, Harmony, or NuGet runtime dependencies. Deployed cleanly under `Mods\<mod>\lib\` and 100% headlessly testable under `net8.0`.
- **Strict Integer Fixed-Point Math**: Zero floating-point numbers in economy, politics, approval, Gini, tax, or inflation calculations (`long` minor units and `int` basis points `0..10_000 bp`).
- **Deterministic & Tamper-Evident Persistence**: `KeyedSaveCodec` writes sorted-key binary blocks with SHA-256 integrity verification and atomic temp-file-replace persistence.
- **Additive Soft-Stacking**: All Harmony hooks use `Priority.Low` additive postfixes, zero Burst patches, and `CrossModBus` soft-stacking across any subset of the 14 owned mods.

---

## Building & Testing

```powershell
dotnet build CsmOptimalitySuite.sln -c Release --no-incremental
dotnet test  CsmOptimalitySuite.sln -c Release --no-build
```

Suite test coverage (`86 / 86` .NET tests + `14 / 14` Python advisor tests passing):
- `tests/Csm.Optimality.Core.Tests` - 74 tests (Statecraft, Coalition Parliament & Custom Policies, Civic Pulse, District Placemaker, Anno/W&R Logistics & Ant-Hill Agents, Signal Control, Dynamic World, determinism, codec)
- `tests/Csm.CivisMetropolis.Tests` - 9 tests (combined-arms roster & JSON override seam, atomic binary persistence, dynamic 8 km-27 km bounds, 100-day peaceful coexistence, convoy escrow/custody/interdiction, WCON & Anti-X4 authority, conservative defense upkeep)
- `tests/Csm.CivicPulse.Bridge.Tests` - 3 tests (loopback HTTP/MCP contract & headline sanitization)
- `tools/civic-advisor/tests` - 14 tests (`python -B -m unittest discover -s tools/civic-advisor/tests -v`) for the CivicPulse MCP/REST newspaper & advisor daemon

---

## Transactional Mod Deployment (`scripts/deploy-mods.ps1`)

Deploys all **14 owned mods** (**6 code mods + 5 clean-room asset packs totaling 34 props + 3 procedural growable building styles**) cleanly into `%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\` using staged validation, forbidden-DLL hygiene checks (blocks `0Harmony.dll`, `Newtonsoft.Json.dll`, `Assembly-CSharp*.dll`, `UnityEngine*.dll`), pre-swap backups outside `Mods\`, and a SHA-256 manifest (`.deploy-manifest.json`). Never touches `Mods\disabled.txt` or any Workshop/third-party mods.

```powershell
# Build Release and deploy all 14 owned mods transactionally
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1

# Deploy already-built Release outputs without rebuilding
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1 -SkipBuild

# Roll back all 14 managed mod folders to their exact pre-deploy backup state
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1 -Rollback
```

---

## `SaveInfo.cityName`-Safe Save Cloning (`scripts/clone-save-safe.ps1`)

Citystate Metropolis keys saves by the serialized MemoryPack `SaveInfo.cityName` inside each slot's `saveInfo.csm`, not just by folder name. `tools/CsmSaveRenamer/` + `scripts/clone-save-safe.ps1` clones a live city (default: `Praxis` ΓåÆ `Praxis_OptimalityTest`) safely so modded testing can never overwrite or collide with the live city:

1. Records SHA-256 hashes of every `saveInfo.csm` inside `Saves\<SourceCity>` before cloning.
2. Copies all slots into a staging directory and runs `CsmSaveRenamer --rename` on every slot's `saveInfo.csm` (verifying byte-exact baseline MemoryPack roundtrip before rewriting `SaveInfo.cityName` atomically, then reading back to confirm every field).
3. Atomically moves the verified clone into `Saves\<TargetCity>`.
4. Re-hashes every `saveInfo.csm` in `Saves\<SourceCity>` after cloning to prove the live source save was 100% untouched.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\clone-save-safe.ps1 -SourceCity Praxis -TargetCity Praxis_OptimalityTest -Force
```

---

## Official `-modcheck` Verification (`scripts/run-modcheck-all.ps1`)

Runs official `"Citystate Metropolis.exe" -modcheck` interactively (never `-batchmode`) across all 14 deployed mods via a one-shot interactive Windows Scheduled Task so Unity initializes DX11 cleanly even over SSH, writing per-mod `build-report.json` and `Player.log` files to `C:\Users\koosh\CodeProjects\temp\csm-modcheck-verify\`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-modcheck-all.ps1
```

See [DECISIONS.md](DECISIONS.md) for foundational architectural choices (`1A`, `2A`, `3A`, `4A`).

