# Architecture Decisions (`csm-optimality-suite`)

This document records the foundational engineering decisions for the CSM Optimality Suite.

## Decision 1A — Pure Zero-Dependency C# 9.0 BCL Core (`net8.0;netstandard2.1`)

- **Choice**: Isolate all simulation logic for **Mod 1 (`CSM: Statecraft`)** and **Mod 2 (`CSM: Civic Pulse`)** into a single pure managed assembly (`Csm.Optimality.Core`) multi-targeting `net8.0` and `netstandard2.1` with `<LangVersion>9.0</LangVersion>`, `<Nullable>enable</Nullable>`, and **zero** external NuGet, Unity, CSM, or Harmony references.
- **Rationale**:
  - Guarantees the compiled `netstandard2.1` binary is drop-in loadable in `Mods\<mod>\lib\Csm.Optimality.Core.dll` with zero transitive dependency DLL conflicts inside the game's Mono/Unity runtime.
  - Enables fast, 100% headless deterministic verification and defect-injection testing on `net8.0` without launching Unity or mocking engine internals.
  - Pure BCL JSON serialization (`CityPulseSnapshot.ToJson()`) and binary persistence (`KeyedSaveCodec`) avoid `Newtonsoft.Json` / `System.Text.Json` version skew on `netstandard2.1`.

## Decision 2A — Strict Integer Fixed-Point Math (Zero Floats in Simulation)

- **Choice**: Use `long` minor units (cents) for all currency/reserves/GDP/upkeep quantities and `int` basis points (`0..10_000 bp`, or signed `-10_000..+10_000 bp`) for all percentages, rates, voter shares, approval factors, Gini coefficients, inflation, tax modifiers, and unrest scores.
- **Scope Exception**: `float` is permitted **only** for 2D map geometry coordinates (`Vec2`, polygon vertices, point-in-polygon queries, and `MapBounds`).
- **Rationale**:
  - Eliminates cross-platform IEEE-754 rounding drift and non-associative accumulation errors.
  - Enforces exact algebraic conservation invariants (e.g., `VoterBlocShares.SumBp == 10_000`, `ApprovalBreakdown` exact factor summation, exact integer Lorenz-curve Gini monotonicity).
  - Pairs with an owned, domain-separated `SplitMix64` PRNG keyed by `(worldSeed, domainId, tick, entityId)` and deterministic FNV-1a 64-bit string hashing (never `string.GetHashCode()`).

## Decision 3A — Versioned Keyed Deterministic Persistence (`KeyedSaveCodec`)

- **Choice**: Persist all mod state through `KeyedSaveCodec` using sorted-key (`StringComparer.Ordinal`) length-prefixed binary records, mandatory `__csm_opt_save_version = 1` versioning, and an embedded 32-byte SHA-256 integrity trailer.
- **Read Modes**:
  - `SaveReadMode.LenientProduction`: Forward-compatible production mode that cleanly skips unknown keys and unrecognized length-prefixed wire tags while still rejecting truncated or SHA-256-corrupted payloads.
  - `SaveReadMode.StrictTagMismatch`: Test/audit mode that throws `SaveDecodeException` immediately on any type-tag mismatch, unrecognized wire tag, or unknown key.
- **Rationale**: Ensures save games never silently corrupt across mod upgrades, guarantees byte-for-byte deterministic serialization hashes for identical logical states, and lets automated tests catch schema regressions immediately.

## Decision 4A — Ownership Yield to Dedicated `civis.metropolis` Agent & Unified `Ctrl+Shift+1..6` Hotkeys

- **Choice**: Yield exclusive ownership of on-map warfare / `Civis Metropolis` to the dedicated `civis.metropolis` agent (`Mods\civis.metropolis`, `id = c1075a2e8f4b4d91a36e2f8b90d14c5e`, hotkeys `F9` Overlay / `F10` CivisTool). Exclude `src/Csm.CivisMetropolis.Mod` (`csm.civismetropolis`) from default deployment (`scripts/deploy-mods.ps1`), `-modcheck` sweeps (`scripts/run-modcheck-all.ps1`), and Workshop preview generation (`scripts/generate-code-mod-previews.py`). Standardize all **6 owned code mods** in `csm-optimality-suite` onto **`Ctrl+Shift+1` through `Ctrl+Shift+6`** (with optional `KeyCode.None` rebindable keys registered in `Settings > Input > Mods`).
- **Rationale**:
  - Prevents duplicate assembly loading, overlapping warfare mechanics, and conflicting Harmony hooks against the real `civis.metropolis` mod.
  - Guarantees **zero hotkey conflict** with vanilla `F7` (Mod Console), `F8` (Metropolis Sandbox Menu), and the dedicated `civis.metropolis` agent's `F9` / `F10` bindings.
  - Keeps `src/Csm.CivisMetropolis.Mod` in the repository strictly as archived reference/history without deploying it into `Mods\`.


## 2026-12-24: Scene-ready civic registration and physical service slots

- Verified Connected City 1.13.0, Workshop `2828020/3855728381/DataCenter.dll`,
  with `ilspycmd`: custom ServiceType claims are **29 (Cell Towers)** and
  **30 (Data Centers)**. Its other ServiceType values are **8/15** (donor
  presets), **13/15** (vanilla utility economics), and **250** (Cell on Wheels
  prop-tool button key, not a service-table slot).
- The supplied playtest log already showed DLC 2's three props and presets
  succeeding at scene readiness. The earlier zero-prop/missing-IList messages
  came from its premature OnLoad call, unlike DLC 1's OnSceneReady-only path.
  Remove that early call, rather than weakening verified prop-id filtering or
  changing the known working IList schema.
- Civic ids 27/28/30 remain stable logical identities for prop resolution and
  lot tracking. Physical ServiceType indices are dynamically discovered from
  free LEI entries, strictly below 32, never 16..22 or 29/30. Prefer 27/28/31,
  which DLC 1 now leaves available. Skip gracefully if no capacity remains.
- Translate at game-facing service writes, preset/button names and lot reads.
  Recover own locKey claims on repeated registration to retain mappings and
  avoid treating earlier civic registrations as foreign collisions.
- All build, test, decompilation and deployment work runs on native desk-win
  because the installed Windows game assemblies, Workshop DLL and interactive
  official modcheck are there. Mac is only the SSH control/report surface.
- Release verification exposed an existing BudgetUI API mismatch: the installed
  game has `debt`, not `debtToGdp` (verified with ilspycmd). Retarget the existing
  credit-rating/Gini annotation to the real debt text field to restore compilation.

## 2026-12-29: DLC 1 partial ServiceType capacity

The live 93-Workshop-mod log exposes only six safe LEI slots. Keep collision
reservations intact. Both DLC 1 native button surfaces now share one placement
router: assigned services select their physical ServiceType then Depot, while
unslotted logical services select only the exact verified loaded Pack F/A or era
prop through the native Props tool. Missing props report unavailable without
switching tools. Props fallback is decorative and does not register a service
lot or confer service simulation effects. Settings, registration logs, and the
native construction tooltip state this limitation explicitly.

Decompiled local game APIs confirm ApplyServicePreset parses the button name as
a ServiceType enum (not a named preset), ResolveProp(ref string, int) supplies
the runtime prop index, and PropTool.SelectNewPropType(int) is the native
selection path. This also corrects old logical None17-style preset selections
and the bottom-bar action that previously switched to Depot without selecting
a service. The supplied log shows no DLC 2/3 warnings or NREs. Mono dynamic-DLL
fallback chatter and the unowned Unity GraphicsBuffer disposal message are not
attributed to these DLCs and are not grounds for speculative patches.

## 2026-12-31: interactive isolated E2E launcher
- Force D3D11 and use a temporary InteractiveToken scheduled task, with explicit Session 1 RunEx and child ownership verified by unique logFile.
- Keep SW_SHOWMINNOACTIVE=7, primary-process guards, and protected-file manifests. No batchmode, screenshots, input, foreground, or cursor manipulation.
- Live validation is blocked by Task Scheduler: queued tasks return 0x800710E0, and explicit Session 1 COM scheduling returns RPC unavailable 0x800706BA. Do not restart host services or weaken isolation to bypass this.
- Release build: 0 warnings, 0 errors. Tests: 285 passed (261 + 3 + 21). Live HTTP/advisor/assertion checks remain unverified until scheduler recovery.
