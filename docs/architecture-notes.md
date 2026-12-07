# Architecture & Tradeoff Notes

Design rationale and frequently asked engineering questions on Nöbet's causal correlation engine.

1. **Why is `EdgeGateway` not blamed when `PostgresPrimary` locks up, even though `EdgeGateway` has the highest RPS and fires alerts too?**
   In `RootCauseRanker.cs`, `EdgeGateway` receives a strong `UpstreamPenalty` (`-0.62 * upstreamPenalty`) because its downstream dependencies (`OrderService`, `BillingApi` → `PostgresPrimary`) broke earlier (`depFirst < myFirst`) and harder. `PostgresPrimary` gets the earliest `TemporalLeadScore` (`1.0`), a `cleanBottomBonus` (`+0.28`, all its dependencies remain healthy), and a high `DownstreamImpactScore` because its callers degraded immediately after it.

2. **How are synchronous vs asynchronous dependency failures modeled?**
   In `ServiceTopology.cs`, edges carry `EdgeMode.Sync` or `EdgeMode.Async`. In `TelemetrySimulator.cs`, synchronous failures propagate elevated latency and 5xx rates upstream (`weight * 0.84`), whereas asynchronous edges (such as `order-service -> notif-worker` or `pg-replica -> pg-primary`) accumulate `QueueDepth` and exert attenuated latency pressure (`weight * 0.42`).

3. **Why freeze the rolling baseline during active anomalies?**
   See [ADR 0003](decisions/0003-baseline-freeze.md). Without freezing, a 45-second outage shifts the 30-tick rolling mean and standard deviation upward until the anomaly appears "normal" and clears prematurely mid-outage.

4. **Why use a deterministic PCG32 PRNG and FNV-1a state hash?**
   See [ADR 0001](decisions/0001-deterministic-simulation.md). Deterministic state hashes turn root-cause ranking regressions into an exact CI gate rather than a visual spot-check.

5. **Why Server-Sent Events (`/api/stream`) instead of WebSockets or polling?**
   Telemetry updates flow strictly server-to-client (1 Hz snapshots), while fault injection and control actions (`POST /api/chaos/{id}`, `/api/heal`) are stateless HTTP requests. SSE runs over standard HTTP, reconnects natively in browsers, and sheds load cleanly for slow clients via `Channel.CreateBounded(16, DropOldest)`.

6. **What happens if two unrelated services fail on the exact same tick?**
   Documented under **Known limits** in the README: `AlertCorrelator` currently uses a single global correlation window, so simultaneous independent faults merge into one incident and compete in the Top-3 ranking. Partitioning active anomalies into connected components over `ServiceTopology` before ranking isolates independent incidents.

7. **How would live OpenTelemetry (OTLP) telemetry plug into the core?**
   `Nobet.Core` has zero dependency on `TelemetrySimulator`. An OTLP gRPC/HTTP receiver in `Nobet.Server` aggregates 1-second windows into `ServiceMetricSample` and `TraceSpan` records and feeds the same `AnomalyDetector` and `AlertCorrelator` pipeline.

8. **Why is there no LLM inside the correlation loop?**
   See [ADR 0002](decisions/0002-graph-first-vs-llm.md). During a production outage, causal localization must remain sub-millisecond, deterministic, and independent of external model API availability or rate limits.

9. **How does Time-Travel Replay bound memory growth?**
   `NobetRuntime` stores a fixed-capacity `LinkedList<TickSnapshot>` ring buffer (default 180 ticks = 3 minutes). Each snapshot is an immutable record holding service metrics, edge traffic, raw alerts, traces, active incident state, and its FNV-1a hash.

10. **Locale and numeric formatting pitfalls encountered on Turkish Windows (`tr-TR`):**
    Custom numeric format `"0.1"` in .NET treats `1` as a literal digit (`1001%` instead of `100.0%`), and default thread culture formats decimals with commas in metric/postmortem output. Formatting explicitly with `"0.0"` and `CultureInfo.InvariantCulture` keeps CLI and Prometheus output identical across locales.
