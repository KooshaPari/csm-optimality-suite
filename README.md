# CSM Optimality Suite (`csm-optimality-suite`)

Pure, deterministic, zero-dependency C# 9.0 simulation core (`Csm.Optimality.Core`) powering two City State Metropolis (CSM) mods:

- **Mod 1 — `CSM: Statecraft`**: Deep civic-political simulation featuring 36 modern policies across 6 domains, a 2D Political Compass mapping to 25 distinct Government Types, 5-bloc electorate conservation, 8-factor additive Approval Breakdown, Central Bank monetary policy & Phillips-curve inflation, credit ratings (`AAA`–`D`), exact discrete Gini inequality, multi-stage civil unrest, and 2D polygon district ordinances.
- **Mod 2 — `CSM: Civic Pulse`**: Macro telemetry snapshot DTO (`CityPulseSnapshot`) with pure-BCL JSON serialization, ranked causal chain analyzer (`CausalAnalyzer`), and a thread-safe, sanitized, rate-limited `HeadlineIngressQueue` for loopback HTTP/MCP news bridging.

## Architecture Highlights

- **Zero External Dependencies (`Csm.Optimality.Core`)**: Targets `net8.0;netstandard2.1` using C# 9.0 and pure .NET BCL only. Zero Unity, CSM, Harmony, or NuGet runtime dependencies — drop-in loadable as `Mods\<mod>\lib\Csm.Optimality.Core.dll` and 100% headlessly testable under `net8.0`.
- **Strict Integer Fixed-Point Math**: Zero floating-point numbers in economy, politics, approval, Gini, tax, or inflation calculations. All monetary values use `long` minor units (cents) and all rates/shares/scores use `int` basis points (`0..10_000 bp`, or signed `-10_000..+10_000 bp`). Floats are restricted strictly to 2D map polygon geometry coordinates (`Vec2` / `MapBounds`).
- **Deterministic & Tamper-Evident Persistence**: `KeyedSaveCodec` emits sorted-key binary blocks with `__csm_opt_save_version = 1`, SHA-256 integrity verification, lenient unknown-key skipping in production, and `StrictTagMismatch` validation in tests.

## Building & Testing

```bash
dotnet build CsmOptimalitySuite.sln -c Release
dotnet test CsmOptimalitySuite.sln -c Release
```

See [DECISIONS.md](DECISIONS.md) for foundational architectural choices (`1A`, `2A`, `3A`).
