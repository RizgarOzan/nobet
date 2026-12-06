using System.Globalization;
using System.Text;
using Nobet.Core.Simulation;
using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Engine;

/// <summary>
/// Thread-safe runtime coordinating the simulator, anomaly detector, alert correlator,
/// 180-tick time-travel ring buffer and Prometheus metrics exposition.
/// </summary>
public sealed class NobetRuntime
{
    public const int DefaultHistoryCapacity = 180;

    private readonly object _sync = new();
    private readonly int _historyCapacity;
    private readonly LinkedList<TickSnapshot> _history = new();
    private readonly TelemetrySimulator _simulator;
    private readonly AnomalyDetector _detector;
    private readonly AlertCorrelator _correlator;

    private long _totalEventsProcessed;
    private long _totalRawAlerts;
    private long _totalIncidentsOpened;
    private string? _lastIncidentId;

    public ServiceTopology Topology { get; }
    public bool IsPaused { get; set; }

    public NobetRuntime(ulong seed = 42, int historyCapacity = DefaultHistoryCapacity)
    {
        Topology = ServiceTopology.CreateTelecomCloudDefault();
        _historyCapacity = Math.Max(30, historyCapacity);
        _simulator = new TelemetrySimulator(Topology, seed);
        _detector = new AnomalyDetector(Topology);
        _correlator = new AlertCorrelator(Topology);

        // Warm up 15 healthy ticks so sparklines & time-travel have immediate history on launch
        for (int i = 0; i < 15; i++)
            StepInternal();
    }

    public TickSnapshot Step()
    {
        lock (_sync)
        {
            return StepInternal();
        }
    }

    public TickSnapshot Latest
    {
        get
        {
            lock (_sync)
            {
                return _history.Last!.Value;
            }
        }
    }

    public IReadOnlyList<TickSnapshot> GetHistory(int maxTicks = DefaultHistoryCapacity)
    {
        lock (_sync)
        {
            return _history.TakeLast(Math.Clamp(maxTicks, 1, _historyCapacity)).ToList();
        }
    }

    public TickSnapshot? GetSnapshotAt(int tick)
    {
        lock (_sync)
        {
            return _history.FirstOrDefault(s => s.Tick == tick);
        }
    }

    public IReadOnlyList<CorrelatedIncident> GetResolvedIncidents()
    {
        lock (_sync)
        {
            return _correlator.History.ToList();
        }
    }

    public FaultInjection? InjectScenario(string scenarioId)
    {
        var scenario = ScenarioCatalog.Find(scenarioId);
        if (scenario == null) return null;
        lock (_sync)
        {
            // Clear overlapping older manual faults so interactive chaos demo is crystal clear
            _simulator.ClearFaults();
            return _simulator.InjectFault(scenario);
        }
    }

    public void HealAll()
    {
        lock (_sync)
        {
            _simulator.ClearFaults();
        }
    }

    public string FormatPrometheusMetrics()
    {
        lock (_sync)
        {
            var latest = _history.Last!.Value;
            var sb = new StringBuilder(2048);
            sb.AppendLine("# HELP nobet_events_processed_total Total telemetry samples evaluated.");
            sb.AppendLine("# TYPE nobet_events_processed_total counter");
            sb.AppendLine($"nobet_events_processed_total {_totalEventsProcessed}");
            sb.AppendLine("# HELP nobet_raw_alerts_total Total raw alerts emitted before correlation.");
            sb.AppendLine("# TYPE nobet_raw_alerts_total counter");
            sb.AppendLine($"nobet_raw_alerts_total {_totalRawAlerts}");
            sb.AppendLine("# HELP nobet_incidents_total Total correlated incidents opened.");
            sb.AppendLine("# TYPE nobet_incidents_total counter");
            sb.AppendLine($"nobet_incidents_total {_totalIncidentsOpened}");
            sb.AppendLine("# HELP nobet_service_p99_latency_ms Current p99 latency per service.");
            sb.AppendLine("# TYPE nobet_service_p99_latency_ms gauge");
            foreach (var m in latest.Metrics)
            {
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"nobet_service_p99_latency_ms{{service=\"{m.ServiceId}\"}} {m.P99Ms:0.##}"));
            }
            sb.AppendLine("# HELP nobet_service_error_rate Current error rate (0..1) per service.");
            sb.AppendLine("# TYPE nobet_service_error_rate gauge");
            foreach (var m in latest.Metrics)
            {
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"nobet_service_error_rate{{service=\"{m.ServiceId}\"}} {m.ErrorRate:0.####}"));
            }
            sb.AppendLine("# HELP nobet_active_incident_compression_ratio Noise reduction ratio of the active incident.");
            sb.AppendLine("# TYPE nobet_active_incident_compression_ratio gauge");
            double comp = latest.ActiveIncident?.CompressionRatio ?? 0.0;
            sb.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"nobet_active_incident_compression_ratio {comp:0.####}"));
            return sb.ToString();
        }
    }

    private TickSnapshot StepInternal()
    {
        var (metrics, edges, traces, activeFaults) = _simulator.Step();
        var alerts = _detector.Evaluate(metrics, traces);
        var incident = _correlator.ProcessTick(_simulator.CurrentTick, alerts);

        _totalEventsProcessed += metrics.Count + edges.Count + traces.Count;
        _totalRawAlerts += alerts.Count;
        if (incident != null && incident.IncidentId != _lastIncidentId)
        {
            _lastIncidentId = incident.IncidentId;
            _totalIncidentsOpened++;
        }

        ulong hash = ComputeStateHash(_simulator.CurrentTick, metrics, alerts, incident);
        var snap = new TickSnapshot(
            Tick: _simulator.CurrentTick,
            TimestampUtc: metrics[0].TimestampUtc,
            Metrics: metrics,
            EdgeTraffic: edges,
            TickAlerts: alerts,
            SampleTraces: traces,
            ActiveFaults: activeFaults,
            ActiveIncident: incident,
            StateHash: hash);

        _history.AddLast(snap);
        while (_history.Count > _historyCapacity)
            _history.RemoveFirst();

        return snap;
    }

    private static ulong ComputeStateHash(
        int tick,
        IReadOnlyList<ServiceMetricSample> metrics,
        IReadOnlyList<RawAlert> alerts,
        CorrelatedIncident? incident)
    {
        // FNV-1a 64-bit over fixed-precision integer representations (bit-identical across runs)
        ulong h = 14695981039346656037UL;
        void Mix(long v)
        {
            for (int b = 0; b < 8; b++)
            {
                h ^= (byte)((ulong)v >> (b * 8));
                h = unchecked(h * 1099511628211UL);
            }
        }

        Mix(tick);
        foreach (var m in metrics)
        {
            Mix((long)Math.Round(m.P99Ms * 100));
            Mix((long)Math.Round(m.ErrorRate * 10000));
            Mix((long)Math.Round(m.Saturation * 1000));
            Mix(m.QueueDepth);
        }
        Mix(alerts.Count);
        if (incident != null)
        {
            Mix(incident.RawAlertCount);
            foreach (char ch in incident.PrimaryRootCause)
                Mix(ch);
        }
        return h;
    }
}
