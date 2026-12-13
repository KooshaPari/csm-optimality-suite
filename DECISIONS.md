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
