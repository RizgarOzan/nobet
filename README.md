# Nöbet

[![CI](https://github.com/RizgarOzan/nobet/actions/workflows/ci.yml/badge.svg)](https://github.com/RizgarOzan/nobet/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)

A deterministic telecom and cloud root-cause correlation engine with a live Chaos & Time-Travel Replay console.
**[Try the live interactive demo in your browser](https://rizgarozan.github.io/nobet/)** (zero install; runs the same deterministic engine client-side, or run the full ASP.NET Core + SSE + Prometheus server locally below).

<p align="center"><a href="https://rizgarozan.github.io/nobet/"><img src="docs/media/console.webp" width="900" alt="Nöbet console after injecting a DB lock storm: 136 raw alarms collapse to one incident, Postgres Primary ranked #1 root cause at 96.8%, with the evidence-backed postmortem and time-travel replay bar. The UI is Turkish with a TR / EN toggle."></a></p>

When a primary database lock or a carrier SMSC outage hits a 10-service telecom topology, alerting rules fire hundreds of downstream alarms across callers. Nöbet separates victims from the root cause using dependency-graph topology, temporal onset lead and frozen rolling baselines — compressing alert storms into a single correlated incident with an evidence-backed postmortem (zero LLM required) and Prometheus metrics.

## Run it

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download) (or Docker):

```bash
dotnet run --project src/Nobet.Server
```

Open `http://localhost:5000` (check the console URL), click any scenario in the **Inject fault** bar (e.g. *DB Lock Contention*, *SMSC Carrier Congestion*, *Payment Gateway 503*), watch the failure propagate across the service graph, inspect the Top-3 causal ranking, and scrub the **Time-Travel Replay** bar back to `t=0`.

CLI benchmark and deterministic replay:

```bash
dotnet test
dotnet run --project src/Nobet.Cli -c Release -- bench --seeds 3
dotnet run --project src/Nobet.Cli -- replay db-lock-storm
```

Docker, Kubernetes, and Azure Container Apps:

```bash
docker build -t nobet .
docker run --rm -p 8080:8080 nobet
kubectl apply -f deploy/k8s/nobet.yaml
```

Azure Container Apps IaC lives in [deploy/azure/containerapp.bicep](deploy/azure/containerapp.bicep) (Log Analytics, managed identity, HTTP autoscaling, and `/healthz` + `/readyz` probes). `Nobet.Server` also emits OpenTelemetry-compatible `System.Diagnostics.ActivitySource` spans (`Nobet.Server`).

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

- [ADR 0001 — Deterministic PCG32 simulation and FNV-1a state hashing](docs/decisions/0001-deterministic-simulation.md)
- [ADR 0002 — Graph-first causal ranking instead of LLM-only triage](docs/decisions/0002-graph-first-vs-llm.md)
- [ADR 0003 — Baseline freezing during active anomalies](docs/decisions/0003-baseline-freeze.md)
- [Architecture & tradeoff FAQ](docs/architecture-notes.md)

## Known limits

- **Simulated telemetry, not live OTLP ingestion yet.** The core engine consumes typed `ServiceMetricSample` and `TraceSpan` records, so plugging in an OpenTelemetry OTLP gRPC/HTTP receiver is a boundary adapter, not a rewrite — but this repo ships with the deterministic telecom simulator so anyone can run chaos scenarios locally with zero infrastructure.
- **Single-root correlation window.** The 30-scenario benchmark injects one primary fault per trial. Two simultaneous independent faults on unrelated branches of the graph currently collapse into one incident with both roots competing in the Top-3 list; splitting disconnected anomaly components into separate incidents is the clear next step.
- **Static topology.** The 10-service dependency graph is declared in `ServiceTopology.cs` rather than inferred dynamically from incoming spans.
- **In-memory ring buffer.** History holds the last 180 ticks in RAM; restarting the server resets state.

## Layout

```
src/Nobet.Core/       Pure C# engine (0 NuGet dependencies): Topology, Simulation, Engine, Benchmark
src/Nobet.Server/     ASP.NET Core Minimal API, SSE broadcaster, Prometheus /metrics, Web UI (wwwroot/)
src/Nobet.Cli/        CLI: bench, replay, scenarios
tests/Nobet.Core.Tests/ xUnit suite: determinism, 6 quick-chaos scenarios, healing, ring buffer, 30-scenario gate
docs/decisions/       Architecture Decision Records (ADRs)
```

## License

MIT — see [LICENSE](LICENSE).
