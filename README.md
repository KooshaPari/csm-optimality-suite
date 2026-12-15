# CSM Optimality Suite (`csm-optimality-suite`)
Unified 8-mod gameplay, simulation, telemetry, asset, and geopolitics suite for **Citystate Metropolis** (verified against `Early Access v1.2`), backed by a pure, deterministic, integer-fixed-point C# 9.0 simulation core (`Csm.Optimality.Core`).
---
## Included Mods (All 8)
| # | Mod Title | Deployed Folder | `mod.json` ID | Hotkey / Access | Summary |
|---|---|---|---|---|---|
| 1 | **CSM: Statecraft** | `csm.statecraft` | `9a4e7c12d83f4b6ea12f8c503e9d4b71` | `F9` + Tool Button | Political Compass, 36 enactable policies across 6 domains, 25 government types, 5-bloc electorate conservation, 8-factor additive approval, Central Bank monetary policy & inflation, credit ratings (`AAA`ΓÇô`D`), exact discrete Gini, civil unrest, and painted spatial district ordinances (`11/11` Harmony postfixes). |
| 2 | **CSM: Civic Pulse** | `csm.civicpulse` | `7c31b5e94f2a48d69c0e6a1d5b8f2e43` | `F10` + Tool Button | InfoLoom-grade live city telemetry, ranked Causal Chain Inspector, Statecraft & Civis cross-mod telemetry links, and loopback-only HTTP + JSON-RPC 2.0 MCP News Bridge (`http://127.0.0.1:18642`). |
| 3 | **CSM: Living Blocks** | `csm.livingblocks` | `4f8c2a61b9e34d728a51c3e0d6b94f12` | `Ctrl+Shift+3` (rebindable) + Tool Button | Manor-Lords-style parcel extensions (10 backyard/ground/rooftop upgrades), 5-category Neighborhood Maturity Tier 1ΓÇô5 desirability engine, and University R&D (12 civic techs + 4 endgame megaprojects) (`3/3` Harmony postfixes). |
| 4 | **CSM: Real Economy & Lifelines** | `csm.realeconomy` | `6d1a9e43c7b2458f9e20a4d8b3c17e54` | `Ctrl+Shift+4` (rebindable) + Tool Button | 6-good double-entry FIFO supply chain with +20%ΓÇô+60% auto-import surcharges, Customs tariffs & foreign guest worker visas, convex congestion freight delays, seasonal utility lifelines, circular waste sorting, and Public Works maintenance (`1/1` Harmony postfix). |
| 5 | **CSM: Signal & Street Control** | `csm.signalcontrol` | `3b7e5f29a1d44c86b0f3e291c8a56d38` | `Ctrl+Shift+5` (rebindable) + Tool Button | Burst-safe TM:PE-lite traffic engineering (`0` Burst patches; main-thread `TrafficUpdated` only): junction control overrides, deterministic Green Wave corridors, speed limits, dynamic congestion toll gantries, scheduled Road Works zones, and `SGModDraw` overlays. |
| 6 | **CSM: Dynamic World** | `csm.dynamicworld` | `8e2d4c75f0a94b13a6c8d519e4b27f96` | `Ctrl+Shift+6` (rebindable) + Tool Button | 24-hour rush-hour & freight schedule synced to `Sun._.hour`, deterministic 4-season weather with safe HDRP VolumetricClouds/Fog hooks, 4 annual civic festivals with News & Fireworks, and opt-in urban disasters (disabled by default) (`2/2` Harmony postfixes). |
| 7 | **CSM: World Styles & Civic Variety ΓÇö Pack A** | `csm.civic.landmarks` | `c5a70001e4b84d92a31c7f8e2b6d904a` | Placeable Props Menu | 8 clean-room procedurally generated original CC0-1.0 civic, statecraft, infrastructure, and defense landmark props (`civic_city_hall`, `civic_courthouse`, `civic_central_bank`, `civic_market_hall`, `civic_logistics_hub`, `civic_clinic`, `civic_wte_plant`, `defense_radar_pad`) with LOD0 + LOD1 far models (`assets/csm.civic.landmarks/`). |
| 8 | **CSM: Civis Metropolis** | `csm.civismetropolis` | `c4e8a2f19b6d4057a3c8e1d7f2096b54` | `F11` + Tool Button | Continuous living-world combined-arms warfare, geopolitics, road-coupled physical supply convoys, WorldBox God Toolbar, WCON & 4-tier direct-control authority, and Cold War to Today's Modern 16-unit roster (`modern-default` + `<ModFolder>\packs\*.json` override seam) powered by `Wsii.Civis.Core`. |
> **Hotkey Note:** `F7` (Mod Console) and `F8` (Sandbox Menu) are left untouched for vanilla CSM. Mods 3ΓÇô6 use `Ctrl+Shift+3..6` by default and also register optional rebindable keys in CSM's Mod Settings.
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
- **Additive Soft-Stacking**: All Harmony hooks use `Priority.Low` additive postfixes, zero Burst patches, and `CrossModBus` soft-stacking across any subset of the 8 mods.
---
## Building & Testing
```powershell
dotnet build CsmOptimalitySuite.sln -c Release --no-incremental
dotnet test  CsmOptimalitySuite.sln -c Release --no-build
```
Suite test coverage (`63 / 63` passing):
- `tests/Csm.Optimality.Core.Tests` ΓÇö 51 tests (Statecraft, Civic Pulse, Living Blocks, Real Economy, Signal Control, Dynamic World, determinism, codec)
- `tests/Csm.CivisMetropolis.Tests` ΓÇö 9 tests (combined-arms roster & JSON override seam, atomic binary persistence, dynamic 8 kmΓÇô27 km bounds, 100-day peaceful coexistence, convoy escrow/custody/interdiction, WCON & Anti-X4 authority, conservative defense upkeep)
- `tests/Csm.CivicPulse.Bridge.Tests` ΓÇö 3 tests (loopback HTTP/MCP contract & headline sanitization)
---
## Transactional Mod Deployment (`scripts/deploy-mods.ps1`)
Deploys all 8 mods cleanly into `%USERPROFILE%\AppData\LocalLow\Andy Sztark\Citystate Metropolis\Mods\` using staged validation, forbidden-DLL hygiene checks (blocks `0Harmony.dll`, `Newtonsoft.Json.dll`, `Assembly-CSharp*.dll`, `UnityEngine*.dll`), pre-swap backups outside `Mods\`, and a SHA-256 manifest (`.deploy-manifest.json`). Never touches `Mods\disabled.txt` or any Workshop/third-party mods.
```powershell
# Build Release and deploy all 8 mods transactionally
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1
# Deploy already-built Release outputs without rebuilding
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\deploy-mods.ps1 -SkipBuild
# Roll back all 8 managed mod folders to their exact pre-deploy backup state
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
Runs official `"Citystate Metropolis.exe" -modcheck` interactively (never `-batchmode`) across all 8 deployed mods via a one-shot interactive Windows Scheduled Task so Unity initializes DX11 cleanly even over SSH, writing per-mod `build-report.json` and `Player.log` files to `C:\Users\koosh\CodeProjects\temp\csm-modcheck-verify\`:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\run-modcheck-all.ps1
```
See [DECISIONS.md](DECISIONS.md) for foundational architectural choices (`1A`, `2A`, `3A`).
