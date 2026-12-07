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

## Known limits

- **Simulated telemetry, not live OTLP ingestion yet.** The core engine consumes typed `ServiceMetricSample` and `TraceSpan` records, so plugging in an OpenTelemetry OTLP gRPC/HTTP receiver is a boundary adapter, not a rewrite — but this repo ships with the deterministic telecom simulator so anyone can run chaos scenarios locally with zero infrastructure.
- **Single-root correlation window.** The 30-scenario benchmark injects one primary fault per trial. Two simultaneous independent faults on unrelated branches of the graph currently collapse into one incident with both roots competing in the Top-3 list; splitting disconnected anomaly components into separate incidents is the clear next step.
- **Static topology.** The 10-service dependency graph is declared in `ServiceTopology.cs` rather than inferred dynamically from incoming spans.
- **In-memory ring buffer.** History holds the last 180 ticks in RAM; restarting the server resets state.

## License

MIT — see [LICENSE](LICENSE).

## More

Architecture, design notes, full measurements and everything else: **[docs/DETAILS.md](docs/DETAILS.md)**.
