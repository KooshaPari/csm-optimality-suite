# CSM Optimality Suite (`csm-optimality-suite`)

Unified **14 active owned mods** (**3 code mods + 11 clean-room asset/style packs [8 prop packs totaling 51 props + 3 procedural growable building styles]**) gameplay, simulation, telemetry, and asset suite for **Citystate Metropolis** (verified against `Early Access v1.2`), backed by a pure, deterministic, integer-fixed-point C# 9.0 simulation core (`Csm.Optimality.Core`).

> Two native DLC modules are **fused** replacements for the earlier floating-panel code mods: **DLC 1 `csm.logisticsmobility`** and **DLC 2 `csm.statecraftpulse`**. The five superseded floating-panel code mods (`csm.statecraft`, `csm.civicpulse`, `csm.realeconomy`, `csm.signalcontrol`, `csm.dynamicworld`) and any stray `csm.civismetropolis` folder are retired by `scripts\deploy-mods.ps1`. **`Mods\civis.metropolis` stays owned and untouched by its dedicated agent.** `csm.livingblocks` remains the upcoming pure-code DLC 3.

---

## Included Deployed Mods (14 Active Owned — 3 Code + 8 Asset Packs [51 Props] + 3 Building Styles)

| # | Mod Title | Deployed Folder | `mod.json` ID | Hotkey / Access | Summary |
|---|---|---|---|---|---|
| 1 | **CSM: Logistics & Mobility (DLC 1)** | `csm.logisticsmobility` | `a4f19c2e7b835d06c1e94f72a8d35b61` | `Ctrl+Shift+1` (rebindable) + Tool Button | Fused native DLC 1: build-bar placement for outside connections, resource and logistics buildings (service slots 17-26), and the Outside Connections + non-monetary construction gate core. Supersedes the floating `csm.realeconomy` / `csm.signalcontrol` panels. |
| 2 | **CSM: Statecraft, Central Bank & Civic Pulse (DLC 2)** | `csm.statecraftpulse` | `c8d4e91f2a604b389e7c5d10f3a84b27` | `Ctrl+Shift+2` (rebindable) + Tool Button | Fused native DLC 2: native build-bar Civic buildings (service slots 27-29), terrain-draped approval/unrest heatmap and 3D building-bar overlay, Census/BudgetUI/News/Fireworks native inspector integration, diegetic Smoke/VPIGPropManager rallies and festivals, `Sun._.hour` seasonal curves, and loopback `127.0.0.1:18642` JSON-RPC 2.0 `/mcp` bridge. Supersedes the floating `csm.statecraft` / `csm.civicpulse` / `csm.dynamicworld` panels. |
| 3 | **CSM: District Placemaker & Platter (DLC 3, upcoming)** | `csm.livingblocks` | `4f8c2a61b9e34d728a51c3e0d6b94f12` | `Ctrl+Shift+3` (rebindable) + Tool Button | Upcoming pure-code DLC 3: block-scale urbanism and architectural style orchestration, whole-district procedural parcel subdivision over real road splines (7 platter presets), block platter capture/rotate/stamp, batch neighborhood Building Style and height-envelope painting, and live `SGModDraw` world previews (`3/3` Harmony postfixes). |
| 4A | **CSM: World Styles & Civic Variety — Pack A** | `csm.civic.landmarks` | `c5a70001e4b84d92a31c7f8e2b6d904a` | Placeable Props Menu | 8 clean-room procedurally generated original CC0-1.0 civic, statecraft, infrastructure, and defense landmark props (`civic_city_hall`, `civic_courthouse`, `civic_central_bank`, `civic_market_hall`, `civic_logistics_hub`, `civic_clinic`, `civic_wte_plant`, `defense_radar_pad`) with LOD0 + LOD1 far models (`assets/csm.civic.landmarks/`). |
| 4B | **CSM: World Styles & Civic Variety — Pack B (North American Suburbs, Townhomes & Commercial Corridors)** | `csm.pack.northamerica` | `c5a70002b7e4491da62c8f3e5d1a907b` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 North American props (`na_suburban_craftsman`, `na_row_townhomes`, `na_midrise_corridor`, `na_strip_plaza`, `na_supermarket`, `na_drivein_diner`) with LOD0 + LOD1 far models (`assets/csm.pack.northamerica/`). |
| 4C | **CSM: World Styles & Civic Variety — Pack C (European Historic & Perimeter-Block Mixed-Use)** | `csm.pack.europe` | `c5a70003e9c441b8a72f6d19e84b3c05` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 European props (`eu_haussmann_corner`, `eu_courtyard_perimeter`, `eu_canal_rowhouse`, `eu_corner_bakery_cafe`, `eu_modernist_civic_hall`, `eu_tram_plaza_kiosk`) with LOD0 + LOD1 far models (`assets/csm.pack.europe/`). |
| 4D | **CSM: World Styles & Civic Variety — Pack D (East Asian & Global High-Density Mixed-Use)** | `csm.pack.eastasia` | `c5a70004d8e24f71b9a63c50e17a842d` | Placeable Props Menu | 6 clean-room procedurally generated original CC0-1.0 East Asian high-density props (`ea_shotengai_arcade`, `ea_pencil_tower`, `ea_mansion_midrise`, `ea_transit_station_plaza`, `ea_tech_datacenter`, `ea_pocket_shrine_garden`) with LOD0 + LOD1 far models (`assets/csm.pack.eastasia/`). |
| 4E | **CSM: World Styles & Civic Variety — Pack E (Cold War to Modern Defense & Fortification Kit)** | `csm.pack.defense` | `c5a70005d9e24b71a84f3c6e1b902d5e` | Placeable Props Menu | 8 clean-room procedurally generated original CC0-1.0 defense and fortification props (`def_command_hq`, `def_sam_launcher_pad`, `def_airbase_hangar`, `def_mbt_revetment`, `def_helipad_fob`, `def_supply_depot`, `def_border_checkpoint`, `def_coastal_pier_battery`) with LOD0 + LOD1 far models (`assets/csm.pack.defense/`). |
| 4F | **CSM: World Styles & Civic Variety — Pack F (Supply Chains & Heavy Industry)** | `csm.pack.industry` | `c6f60001e4b84d92a31c7f8e2b6f0001` | Placeable Props Menu | 7 clean-room original CC0-1.0 industrial and supply-chain props (`concrete_plant`, `brickworks`, `steel_mill`, `timber_yard`, `grain_silo`, `rail_freight_terminal`, `district_heating_plant`) with LOD0 + LOD1 far models, compiled via official `-modbuild` into 7 `.csmpkg` files (`assets/csm.pack.industry/`). |
| 4G | **CSM: World Styles & Civic Variety - Pack G (Ancient & Early Medieval)** | `csm.pack.era_ancient` | `e0a10001e4b84d92a31c7f8e2b6f0001` | Placeable Props Menu | 6 clean-room original CC0-1.0 ancient/early-medieval props (`era_encampment_tent`, `era_forager_camp`, `era_granary_storehouse`, `era_medieval_tavern`, `era_blacksmith_forge`, `era_river_timber_quay`) with LOD0 + LOD1 far models, compiled via official `-modbuild` into 6 `.csmpkg` files (`assets/csm.pack.era_ancient/`). |
| 4H | **CSM: World Styles & Civic Variety - Pack H (Industrial Revolution & Steam)** | `csm.pack.era_industrial` | `e2i20001e4b84d92a31c7f8e2b6f0002` | Placeable Props Menu | 4 clean-room original CC0-1.0 industrial-era props (`era_brick_foundry`, `era_coal_depot`, `era_steam_waterworks`, `era_steam_rail_depot`) with LOD0 + LOD1 far models, compiled via official `-modbuild` into 4 `.csmpkg` files (`assets/csm.pack.era_industrial/`). |
| 5A | **North American 5-over-1 & Brick Townhome Style** | `csm.style.american` | `c5b80001000040008000000000000001` | Growable Building Style (`estate:MC:MidRise`) | Clean-room CC0-1.0 procedural North American mid-rise residential style (`American_5over1_Brick.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 28 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.american/`). |
| 5B | **European Haussmann & Courtyard Perimeter Style** | `csm.style.european` | `c5b80002000040008000000000000002` | Growable Building Style (`estate:UC:MidRise`) | Clean-room CC0-1.0 procedural European upper-class mid-rise residential style (`European_Haussmann_Perimeter.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 24 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.european/`). |
| 5C | **East Asian High-Density Mixed-Use Style** | `csm.style.eastasian` | `c5b80003000040008000000000000003` | Growable Building Style (`estate:MC:HighRise`) | Clean-room CC0-1.0 procedural East Asian high-rise residential and mixed-use style (`EastAsian_HighDensity_MixedUse.csmpkg`, 34 LOD0 + 34 LOD1 blocks, 24 `SG_*` prop anchors, `Source/`, `preview.png`, generator scripts) (`assets/csm.style.eastasian/`). |

> **Hotkey & Ownership Note:**
> - The **3 active owned code mods** use **`Ctrl+Shift+1` through `Ctrl+Shift+3`** by default (plus optional rebindable keys under `Settings > Input > Mods`), guaranteeing **zero conflict** with vanilla `F7` (Mod Console), `F8` (Metropolis Sandbox Menu), and the dedicated `civis.metropolis` agent's `F9` / `F10` hotkeys.
> - **`civis.metropolis` Ownership Yield:** `Mods\civis.metropolis` (`F9` Overlay / `F10` CivisTool) is owned exclusively by its dedicated agent and must **never** be overlapped, retired, or overwritten by this suite. `src/Csm.CivisMetropolis.Mod` is retained in-repo for reference only and is excluded from default deployment (`scripts/deploy-mods.ps1`), `-modcheck` (`scripts/run-modcheck-all.ps1`), and preview generation.

---

## Loopback HTTP & MCP Bridge (`csm.statecraftpulse`, DLC 2)

The fused DLC 2 module starts a **loopback-only** (`127.0.0.1`) HTTP and JSON-RPC 2.0 MCP server at **`http://127.0.0.1:18642`** (configurable port):

- **REST Endpoints:**
  - `GET http://127.0.0.1:18642/health` — bridge liveness and version
  - `GET http://127.0.0.1:18642/api/v1/snapshot` — live `CityPulseSnapshot` JSON (macro, utilities, traffic, Statecraft and cross-mod telemetry)
  - `GET http://127.0.0.1:18642/api/v1/causal` — ranked `CausalChain` root-cause diagnostics
  - `GET http://127.0.0.1:18642/api/v1/history` — rolling telemetry history
  - `POST http://127.0.0.1:18642/api/v1/news/headline` — sanitized, rate-limited news headline injection into in-game CSM News
- **JSON-RPC 2.0 MCP Endpoint:** `POST http://127.0.0.1:18642/mcp`
  - Tools: `get_city_snapshot`, `get_causal_diagnostics`, `get_statecraft_summary`, `inject_city_headline`

---

## Architecture Highlights

- **Zero External Dependencies (`Csm.Optimality.Core`)**: Targets `net8.0;netstandard2.1` using C# 9.0 and pure .NET BCL only — zero Unity, CSM, Harmony, or NuGet runtime dependencies. Deployed cleanly under `Mods\<mod>\lib\` and 100% headlessly testable under `net8.0`.
- **Strict Integer Fixed-Point Math**: Zero floating-point numbers in economy, politics, approval, Gini, tax, or inflation calculations (`long` minor units and `int` basis points `0..10_000 bp`).
- **Deterministic & Tamper-Evident Persistence**: `KeyedSaveCodec` writes sorted-key binary blocks with SHA-256 integrity verification and atomic temp-file-replace persistence.
- **Additive Soft-Stacking**: All Harmony hooks use `Priority.Low` additive postfixes, zero Burst patches, and `CrossModBus` soft-stacking across any subset of the active owned mods.

---

## Building & Testing

```powershell
dotnet build CsmOptimalitySuite.sln -c Release --no-incremental --disable-build-servers -m:1
dotnet test  CsmOptimalitySuite.sln -c Release --no-build --disable-build-servers -m:1
python -B -m unittest discover -s tools/civic-advisor/tests -v
```

Suite test coverage (`174 / 174` .NET tests + `18 / 18` Python advisor tests passing):
- `tests/Csm.Optimality.Core.Tests` - core simulation, determinism, and codec tests
- `tests/Csm.CivisMetropolis.Tests` - combined-arms roster, persistence, bounds, coexistence, convoy escrow, authority, upkeep
- `tests/Csm.CivicPulse.Bridge.Tests` - loopback HTTP/MCP contract and headline sanitization
- `tools/civic-advisor/tests` - 18 tests for the loopback MCP/REST newspaper and advisor daemon

---

## Transactional Mod Deployment (`scripts/deploy-mods.ps1`)

Deploys all **14 active owned mods** (**3 code mods + 11 clean-room asset/style packs**) cleanly into `%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\` using staged validation, forbidden-DLL hygiene checks (blocks `0Harmony.dll`, `Newtonsoft.Json.dll`, `Assembly-CSharp*.dll`, `UnityEngine*.dll`), pre-swap backups outside `Mods\`, and a SHA-256 manifest (`.deploy-manifest.json`). Explicitly retires the 5 superseded floating-panel folders plus any stray `csm.civismetropolis`. Never touches `Mods\disabled.txt`, `Mods\civis.metropolis`, or any Workshop/third-party mods.

```powershell
# Build Release and deploy all 14 active owned mods transactionally
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1

# Deploy already-built Release outputs without rebuilding
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1 -SkipBuild

# Roll back all 14 managed mod folders to their exact pre-deploy backup state
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1 -Rollback
```

---

## `SaveInfo.cityName`-Safe Save Cloning (`scripts/clone-save-safe.ps1`)

Citystate Metropolis keys saves by the serialized MemoryPack `SaveInfo.cityName` inside each slot's `saveInfo.csm`, not just by folder name. `tools/CsmSaveRenamer/` + `scripts/clone-save-safe.ps1` clones a live city (default: `Praxis` → `Praxis_OptimalityTest`) safely so modded testing can never overwrite or collide with the live city:

1. Records SHA-256 hashes of every `saveInfo.csm` inside `Saves\<SourceCity>` before cloning.
2. Copies all slots into a staging directory and runs `CsmSaveRenamer --rename` on every slot's `saveInfo.csm` (verifying byte-exact baseline MemoryPack roundtrip before rewriting `SaveInfo.cityName` atomically, then reading back to confirm every field).
3. Atomically moves the verified clone into `Saves\<TargetCity>`.
4. Re-hashes every `saveInfo.csm` in `Saves\<SourceCity>` after cloning to prove the live source save was 100% untouched.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\clone-save-safe.ps1 -SourceCity Praxis -TargetCity Praxis_OptimalityTest -Force
```

---

## Official `-modcheck` Verification (`scripts/run-modcheck-all.ps1`)

Runs official `"Citystate Metropolis.exe" -modcheck` interactively (never `-batchmode`) across the 14 deployed mods via a one-shot interactive Windows Scheduled Task so Unity initializes DX11 cleanly even over SSH, writing per-mod `build-report.json` and `Player.log` files to `C:\Users\koosh\CodeProjects\temp\csm-modcheck-verify\`. To verify the two fused DLCs serially (one mod at a time):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-modcheck-all.ps1 -Mods csm.logisticsmobility,csm.statecraftpulse

# All 14 active owned mods (default)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-modcheck-all.ps1
```

See [DECISIONS.md](DECISIONS.md) for foundational architectural choices (`1A`, `2A`, `3A`, `4A`).

### Era growable styles

The owned deployment catalog contains **17 mods**: 3 code DLCs, 8 prop packs, and 6 building styles. The era styles are `csm.style.era_medieval` (Era 0–1), `csm.style.era_industrial` (Era 2), and `csm.style.era_midcentury` (Era 3). Build each style interactively with the official `-modbuild` tool, serialized, before deployment.
