using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Simulation;

/// <summary>
/// Deterministic tick-by-tick telecom/cloud telemetry simulator.
/// Primary faults hit their target service at StartTick; downstream failure signals
/// propagate *upstream* along dependency edges with edge-specific delay and mode
/// (sync edges amplify latency and 5xx; async edges accumulate queue backlog).
/// </summary>
public sealed class TelemetrySimulator
{
    private readonly ServiceTopology _topology;
    private readonly Pcg32 _rng;
    private readonly DateTimeOffset _epochUtc;
    private readonly List<FaultInjection> _faults = new();
    private readonly Dictionary<string, Queue<double>> _severityHistory;
    private readonly Dictionary<string, double> _queueState;

    public int CurrentTick { get; private set; }
    public IReadOnlyList<FaultInjection> Faults => _faults;

    public TelemetrySimulator(ServiceTopology topology, ulong seed = 42, DateTimeOffset? epochUtc = null)
    {
        _topology = topology;
        _rng = new Pcg32(seed);
        _epochUtc = epochUtc ?? new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        _severityHistory = topology.Nodes.ToDictionary(n => n.Id, _ => new Queue<double>(), StringComparer.Ordinal);
        _queueState = topology.Nodes.ToDictionary(n => n.Id, _ => 0.0, StringComparer.Ordinal);
    }

    public FaultInjection InjectFault(ChaosScenario scenario, int? startTick = null)
    {
        var fault = new FaultInjection(
            FaultId: $"flt-{_rng.NextHexId(6)}",
            ScenarioId: scenario.Id,
            TargetServiceId: scenario.TargetServiceId,
            Kind: scenario.FaultKind,
            StartTick: startTick ?? CurrentTick + 1,
            DurationTicks: scenario.DurationTicks,
            Intensity: Math.Clamp(scenario.Intensity, 0.1, 1.0),
            TitleTr: scenario.TitleTr,
            TitleEn: scenario.TitleEn);
        _faults.Add(fault);
        return fault;
    }

    public void ClearFaults() => _faults.Clear();

    public (IReadOnlyList<ServiceMetricSample> Metrics, IReadOnlyList<EdgeTrafficSample> Edges, IReadOnlyList<TraceSpan> Traces, IReadOnlyList<FaultInjection> ActiveFaults) Step()
    {
        CurrentTick++;
        int tick = CurrentTick;
        var ts = _epochUtc.AddSeconds(tick);
        var activeFaults = _faults.Where(f => f.IsActiveAt(tick)).ToList();

        // 1. Compute primary fault impact per node (0..1)
        var primarySeverity = _topology.Nodes.ToDictionary(n => n.Id, _ => 0.0, StringComparer.Ordinal);
        var primaryFaultKind = new Dictionary<string, FaultKind>(StringComparer.Ordinal);

        foreach (var fault in activeFaults)
        {
            double elapsed = tick - fault.StartTick;
            // Smooth 2-tick ramp-up so onset is realistic yet fast
            double ramp = Math.Min(1.0, (elapsed + 1.0) / 2.0);
            // Taper gently in the last 3 ticks
            double remaining = (fault.StartTick + fault.DurationTicks) - tick;
            double taper = remaining <= 3 ? Math.Max(0.25, remaining / 3.0) : 1.0;
            double eff = fault.Intensity * ramp * taper;

            if (eff > primarySeverity[fault.TargetServiceId])
            {
                primarySeverity[fault.TargetServiceId] = eff;
                primaryFaultKind[fault.TargetServiceId] = fault.Kind;
            }
        }

        // 2. Compute propagated severity from dependencies using historical severity (models propagation delay)
        var totalSeverity = new Dictionary<string, double>(StringComparer.Ordinal);
        var asyncBacklogBoost = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var node in _topology.Nodes)
        {
            double prop = 0.0;
            double asyncPressure = 0.0;
            foreach (var edge in _topology.GetDependencies(node.Id))
            {
                double depSeverity = GetHistoricalSeverity(edge.To, edge.PropagationDelayTicks);
                if (depSeverity <= 0.05) continue;

                if (edge.Mode == EdgeMode.Sync)
                {
                    // Sync dependency failures propagate latency & errors upstream with attenuation
                    prop = Math.Max(prop, depSeverity * edge.Weight * 0.84);
                }
                else
                {
                    // Async dependencies back up queues and gently elevate latency
                    asyncPressure += depSeverity * edge.Weight;
                    prop = Math.Max(prop, depSeverity * edge.Weight * 0.42);
                }
            }

            double combined = Math.Clamp(primarySeverity[node.Id] + prop * (1.0 - primarySeverity[node.Id] * 0.4), 0.0, 1.0);
            totalSeverity[node.Id] = combined;
            asyncBacklogBoost[node.Id] = asyncPressure;
        }

        // Record severity for next ticks' delayed propagation
        foreach (var node in _topology.Nodes)
        {
            var q = _severityHistory[node.Id];
            q.Enqueue(totalSeverity[node.Id]);
            while (q.Count > 6) q.Dequeue();
        }

        // 3. Emit per-service metrics
        var metrics = new List<ServiceMetricSample>(_topology.Nodes.Count);
        var metricById = new Dictionary<string, ServiceMetricSample>(StringComparer.Ordinal);
        double diurnal = 1.0 + 0.04 * Math.Sin(tick * 0.07);

        foreach (var node in _topology.Nodes)
        {
            double sev = totalSeverity[node.Id];
            bool isPrimary = primarySeverity[node.Id] > 0.05;
            primaryFaultKind.TryGetValue(node.Id, out var kind);

            double noise = _rng.NextGaussian();
            double rpsFactor = diurnal * (1.0 + 0.025 * noise);
            if (isPrimary && kind == FaultKind.FlashSaleOverload)
                rpsFactor *= 1.0 + 2.8 * sev;
            else if (sev > 0.35)
                rpsFactor *= Math.Max(0.45, 1.0 - 0.35 * sev); // load shedding / client timeouts

            double rps = Math.Max(5.0, node.BaseRps * rpsFactor);

            double latencyMult = 1.0 + 0.06 * Math.Abs(noise);
            double errorAdd = 0.0;
            double satAdd = 0.0;

            if (sev > 0.02)
            {
                latencyMult += kind switch
                {
                    FaultKind.DbLockContention => sev * 14.0,
                    FaultKind.ConnectionPoolExhaustion => sev * 12.0,
                    FaultKind.CacheStampede => sev * 16.0,
                    FaultKind.ReplicationLag => sev * 11.0,
                    FaultKind.DnsPacketLoss => sev * 9.5,
                    FaultKind.MemoryLeakOom => sev * 10.5,
                    FaultKind.RateLimit429Storm => sev * 7.5,
                    FaultKind.ProviderOutage503 => sev * 6.0,
                    _ => sev * 9.0
                };

                errorAdd = kind switch
                {
                    FaultKind.ProviderOutage503 => sev * 0.42,
                    FaultKind.TlsHandshakeFailure => sev * 0.38,
                    FaultKind.RateLimit429Storm => sev * 0.34,
                    FaultKind.BadDeployRegression => sev * 0.28,
                    FaultKind.DnsPacketLoss => sev * 0.26,
                    FaultKind.DeadlockBurst => sev * 0.24,
                    _ => sev * 0.19
                };

                satAdd = sev * (isPrimary ? 0.62 : 0.34);
            }

            double p50 = Math.Round(node.BaseP50Ms * (1.0 + (latencyMult - 1.0) * 0.55) * (1.0 + 0.02 * noise), 2);
            double p99 = Math.Round(Math.Max(p50 * 1.4, node.BaseP99Ms * latencyMult * (1.0 + 0.03 * Math.Abs(noise))), 2);
            double errRate = Math.Round(Math.Clamp(node.BaseErrorRate + errorAdd + Math.Max(0, 0.0006 * noise), 0.0, 0.95), 4);
            double sat = Math.Round(Math.Clamp(node.BaseSaturation + satAdd + 0.015 * noise, 0.05, 0.99), 3);

            double queueDelta = (sev > 0.25 || asyncBacklogBoost[node.Id] > 0.15)
                ? (sev * 180.0 + asyncBacklogBoost[node.Id] * 240.0)
                : -Math.Max(15.0, _queueState[node.Id] * 0.45);
            _queueState[node.Id] = Math.Clamp(_queueState[node.Id] + queueDelta, 0.0, 12000.0);
            int queueDepth = (int)Math.Round(_queueState[node.Id]);

            double health = Math.Round(Math.Clamp(1.0 - sev * 0.92 - Math.Max(0, errRate - 0.02) * 0.5, 0.05, 1.0), 3);

            var sample = new ServiceMetricSample(
                Tick: tick,
                TimestampUtc: ts,
                ServiceId: node.Id,
                Rps: Math.Round(rps, 1),
                P50Ms: p50,
                P99Ms: p99,
                ErrorRate: errRate,
                Saturation: sat,
                QueueDepth: queueDepth,
                HealthScore: health);

            metrics.Add(sample);
            metricById[node.Id] = sample;
        }

        // 4. Emit per-edge traffic samples
        var edgeTraffic = new List<EdgeTrafficSample>(_topology.Edges.Count);
        foreach (var edge in _topology.Edges)
        {
            var src = metricById[edge.From];
            var dst = metricById[edge.To];
            edgeTraffic.Add(new EdgeTrafficSample(
                From: edge.From,
                To: edge.To,
                Rps: Math.Round(src.Rps * edge.Weight * 0.65, 1),
                ErrorRate: Math.Round(Math.Max(dst.ErrorRate, src.ErrorRate * 0.5), 4),
                LatencyMs: Math.Round(dst.P99Ms, 1)));
        }

        // 5. Generate sample distributed traces along the hot paths
        var traces = BuildSampleTraces(tick, metricById, totalSeverity, primaryFaultKind);
        return (metrics, edgeTraffic, traces, activeFaults);
    }

    private double GetHistoricalSeverity(string serviceId, int delayTicks)
    {
        var q = _severityHistory[serviceId];
        if (q.Count == 0) return 0.0;
        var arr = q.ToArray();
        int idx = Math.Max(0, arr.Length - Math.Max(1, delayTicks));
        return arr[idx];
    }

    private List<TraceSpan> BuildSampleTraces(
        int tick,
        Dictionary<string, ServiceMetricSample> metricById,
        Dictionary<string, double> severity,
        Dictionary<string, FaultKind> primaryFaultKind)
    {
        var spans = new List<TraceSpan>();
        // Pick the 2 most degraded paths (or healthy defaults) so evidence postmortems always cite real trace IDs
        var hottest = _topology.Nodes
            .OrderByDescending(n => severity[n.Id])
            .ThenBy(n => n.Id, StringComparer.Ordinal)
            .Take(2)
            .ToList();

        foreach (var leaf in hottest)
        {
            string traceId = $"tr-{tick:D4}-{_rng.NextHexId(6)}";
            var chain = WalkFromEdgeTo(leaf.Id);
            string? parentId = null;

            for (int i = 0; i < chain.Count; i++)
            {
                string svc = chain[i];
                string? target = i + 1 < chain.Count ? chain[i + 1] : null;
                var m = metricById[svc];
                string spanId = $"sp-{_rng.NextHexId(6)}";

                int status = m.ErrorRate > 0.08 ? 503 : (m.P99Ms > _topology.GetNode(svc).BaseP99Ms * 3.0 ? 504 : 200);
                string? errReason = status == 200
                    ? null
                    : primaryFaultKind.TryGetValue(svc, out var fk)
                        ? fk.ToString()
                        : (target != null ? $"upstream_timeout({target})" : "degraded_dependency");

                spans.Add(new TraceSpan(
                    TraceId: traceId,
                    SpanId: spanId,
                    ParentSpanId: parentId,
                    Tick: tick,
                    ServiceId: svc,
                    TargetServiceId: target,
                    DurationMs: m.P99Ms,
                    StatusCode: status,
                    ErrorReason: errReason));

                parentId = spanId;
            }
        }

        return spans;
    }

    private List<string> WalkFromEdgeTo(string targetId)
    {
        // BFS from edge-gateway to targetId to build a real call trace
        var queue = new Queue<List<string>>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { "edge-gateway" };
        queue.Enqueue(["edge-gateway"]);

        while (queue.Count > 0)
        {
            var path = queue.Dequeue();
            string last = path[^1];
            if (last == targetId) return path;

            foreach (var edge in _topology.GetDependencies(last).OrderByDescending(e => e.Weight))
            {
                if (!visited.Add(edge.To)) continue;
                var next = new List<string>(path) { edge.To };
                queue.Enqueue(next);
            }
        }

        return [targetId];
    }
}
