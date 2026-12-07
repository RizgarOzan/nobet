# Details

The long-form documentation, moved out of the README so the front page stays short. [Back to README](../README.md)

## Architecture

```
TelemetrySimulator (PCG32, 10 services, 15 sync/async edges, delayed propagation)
        │
        ▼  ServiceMetricSample + EdgeTrafficSample + TraceSpan
AnomalyDetector (30-tick rolling baseline, frozen during active anomalies)
        │
        ▼  RawAlert storm
AlertCorrelator (20-tick sliding window, 6-tick quiet resolution)
        │
        ├──▶ RootCauseRanker (DirectAnomaly + TemporalLead + CallerImpact + CleanBottom - UpstreamPenalty)
        └──▶ EvidencePostmortem (deterministic TR/EN summary citing real trace & alert IDs + service runbook)
        │
        ▼
NobetRuntime (180-tick Time-Travel Ring Buffer + FNV-1a StateHash + /metrics Prometheus + SSE /api/stream)
```

## Measured benchmark

Reproduced by `dotnet run --project src/Nobet.Cli -c Release -- bench --seeds 3` (30 fault scenarios × 3 deterministic seeds = 90 trials across all 10 services and 12 fault modes):

| Metric | Measured |
|---|---|
| Top-1 root-cause accuracy (single-fault synthetic suite) | **90 / 90 (100.0%)** |
| Top-3 root-cause accuracy (single-fault synthetic suite) | **90 / 90 (100.0%)** |
| Alert compression | **99.6% mean** (21,915 raw alerts → 90 incidents) |
| Mean time to detect (MTTD) | **0.00 ticks** (detected on onset tick) |
| Engine throughput | **~92k telemetry samples/sec** (single laptop, Release) |

## API endpoints

| Endpoint | What it does |
|---|---|
| `GET /api/bootstrap` | Topology, 30 scenarios, latest snapshot and recent history |
| `GET /api/stream` | Server-Sent Events (SSE) live 1 Hz telemetry & incident stream |
| `POST /api/chaos/{scenarioId}` | Inject a fault scenario (`db-lock-storm`, `smsc-congestion`, etc.) |
| `POST /api/heal` | Clear active faults and let the incident resolve |
| `GET /api/snapshot/{tick}` | Fetch an exact historical tick from the 180-tick ring buffer |
| `GET /api/benchmark` | Run/return the 30-scenario × 3-seed benchmark report |
| `GET /metrics` | Prometheus exposition (`nobet_service_p99_latency_ms`, `nobet_raw_alerts_total`, …) |
| `GET /healthz` | Liveness probe with current tick |
| `GET /readyz` | Readiness probe with topology node count and tick |

## Design decisions & architecture notes

- [ADR 0001 — Deterministic PCG32 simulation and FNV-1a state hashing](decisions/0001-deterministic-simulation.md)
- [ADR 0002 — Graph-first causal ranking instead of LLM-only triage](decisions/0002-graph-first-vs-llm.md)
- [ADR 0003 — Baseline freezing during active anomalies](decisions/0003-baseline-freeze.md)
- [Architecture & tradeoff FAQ](architecture-notes.md)

## Layout

```
src/Nobet.Core/       Pure C# engine (0 NuGet dependencies): Topology, Simulation, Engine, Benchmark
src/Nobet.Server/     ASP.NET Core Minimal API, SSE broadcaster, Prometheus /metrics, Web UI (wwwroot/)
src/Nobet.Cli/        CLI: bench, replay, scenarios
tests/Nobet.Core.Tests/ xUnit suite: determinism, 6 quick-chaos scenarios, healing, ring buffer, 30-scenario gate
docs/decisions/       Architecture Decision Records (ADRs)
```
