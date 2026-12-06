# ADR 0001 — Deterministic PCG32 simulation and FNV-1a state hashing

## Context
AIOps and anomaly-detection demos are notoriously hard to debug or regress-test when traffic noise relies on `System.Random` or wall-clock jitter. A ranking tweak might look better on one run purely by luck.

## Decision
- Use an in-repo **PCG32** generator (`src/Nobet.Core/Simulation/Pcg32.cs`) seeded explicitly per trial.
- Compute a 64-bit **FNV-1a** `StateHash` over integer-quantized metrics, alert counts, and the active incident root cause on every tick (`NobetRuntime.ComputeStateHash`).
- Enforce bit-identical state hashes across repeated runs in `EngineTests.Simulation_Is_Bit_Identical_Across_Identical_Seeds`.

## Consequence
Every chaos replay and every 90-trial benchmark run is reproducible down to the exact alert count and state hash, making CI regression gates meaningful without flaky thresholds.
