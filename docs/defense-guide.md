# Defense Guide — Interview Q&A for Nöbet

Short, code-grounded answers for deep-dive engineering interviews (Microsoft / Türk Telekom SRE, Backend, Cloud).

1. **Why is `EdgeGateway` not blamed when `PostgresPrimary` locks up, even though `EdgeGateway` has the highest RPS and fires alerts too?**
   In `RootCauseRanker.cs`, `EdgeGateway` suffers a heavy `UpstreamPenalty` (`-0.62 * upstreamPenalty`) because its downstream dependencies (`OrderService`, `BillingApi` → `PostgresPrimary`) broke earlier (`depFirst < myFirst`) and harder. `PostgresPrimary` gets both the earliest `TemporalLeadScore` (`1.0`), a `cleanBottomBonus` (`+0.28`, all its dependencies are healthy), and high `DownstreamImpactScore` because its callers degraded right after it.

2. **How do you distinguish sync vs async dependency failures?**
   In `ServiceTopology.cs`, edges carry `EdgeMode.Sync` or `EdgeMode.Async`. In `TelemetrySimulator.cs`, sync failures propagate high latency and 5xx directly upstream (`weight * 0.84`), whereas async edges (like `order-service -> notif-worker` or `pg-replica -> pg-primary`) primarily build `QueueDepth` and exert attenuated latency pressure (`weight * 0.42`).

3. **Why did you freeze the rolling baseline during anomalies?**
   See [ADR 0003](decisions/0003-baseline-freeze.md). Without freezing, a 45-second outage poisons the 30-tick rolling mean/stddev and silently clears the incident mid-outage.

4. **Why does the engine use a deterministic PCG32 + FNV-1a state hash?**
   See [ADR 0001](decisions/0001-deterministic-simulation.md). Reproducibility turns root-cause accuracy into a deterministic CI gate instead of a subjective demo.

5. **Why SSE (`/api/stream`) instead of WebSockets or polling?**
   Telemetry updates are strictly server-to-client (1 Hz snapshots), while control actions (`POST /api/chaos/{id}`, `/api/heal`, `/api/pause`) are standard idempotent/stateless HTTP calls. SSE uses standard HTTP, auto-reconnects natively in browsers, and backpressures slow clients via `Channel.CreateBounded(16, DropOldest)`.

6. **What breaks if two completely unrelated services fail at the exact same tick?**
   Listed honestly under **Known limits** in the README: `AlertCorrelator` uses a single global correlation window, so both faults merge into one incident and compete in the Top-3 ranking. Splitting the active anomaly set into connected components over `ServiceTopology` before ranking resolves this cleanly.

7. **How would you wire real OpenTelemetry (OTLP) data into this?**
   `Nobet.Core` has zero dependency on `TelemetrySimulator`. An OTLP gRPC/HTTP receiver in `Nobet.Server` would aggregate 1-second windows into `ServiceMetricSample` and `TraceSpan` records and pass them to the exact same `AnomalyDetector` and `AlertCorrelator`.

8. **Why is there no LLM call inside the core engine?**
   See [ADR 0002](decisions/0002-graph-first-vs-llm.md). During a P1 outage, you want sub-millisecond, zero-hallucination causal localization that never fails because an external model API is rate-limited.

9. **How does Time-Travel Replay work without unbounded memory growth?**
   `NobetRuntime` keeps a bounded `LinkedList<TickSnapshot>` ring buffer (default 180 ticks = 3 minutes). Each snapshot is an immutable record containing metrics, edge traffic, alerts, traces, active incident, and its FNV-1a hash.

10. **What was the trickiest bug you hit while building it?**
    Custom numeric format `0.1` in `Nobet.Cli` printed `1001%` instead of `100.0%` (`1` is a literal character in .NET custom format strings, not a precision specifier), and `tr-TR` locale emitted comma decimals in English postmortems. Fixing both to `0.0` with `CultureInfo.InvariantCulture` caught and resolved it during the first CLI verification run.
