using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Engine;

/// <summary>
/// Per-service rolling baseline anomaly detector.
/// Freezes baseline adaptation while a service is actively anomalous so prolonged outages
/// do not poison the normal reference window.
/// </summary>
public sealed class AnomalyDetector
{
    private const int WindowSize = 30;
    private readonly ServiceTopology _topology;
    private readonly Dictionary<string, RollingStats> _p99Stats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RollingStats> _errStats = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RollingStats> _satStats = new(StringComparer.Ordinal);
    private int _alertSeq;

    public AnomalyDetector(ServiceTopology topology)
    {
        _topology = topology;
        foreach (var node in topology.Nodes)
        {
            // Seed with nominal baseline so cold-start tick 1 already has realistic bounds
            _p99Stats[node.Id] = new RollingStats(WindowSize, node.BaseP99Ms, Math.Max(1.2, node.BaseP99Ms * 0.08));
            _errStats[node.Id] = new RollingStats(WindowSize, node.BaseErrorRate, Math.Max(0.0015, node.BaseErrorRate * 0.4));
            _satStats[node.Id] = new RollingStats(WindowSize, node.BaseSaturation, 0.025);
        }
    }

    public IReadOnlyList<RawAlert> Evaluate(
        IReadOnlyList<ServiceMetricSample> samples,
        IReadOnlyList<TraceSpan> traces)
    {
        var alerts = new List<RawAlert>();
        var traceByService = traces
            .GroupBy(t => t.ServiceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().TraceId, StringComparer.Ordinal);

        foreach (var s in samples)
        {
            var node = _topology.GetNode(s.ServiceId);
            string traceId = traceByService.TryGetValue(s.ServiceId, out var tid)
                ? tid
                : $"tr-{s.Tick:D4}-{s.ServiceId[..Math.Min(4, s.ServiceId.Length)]}";

            var p99Stat = _p99Stats[s.ServiceId];
            var errStat = _errStats[s.ServiceId];
            var satStat = _satStats[s.ServiceId];

            double zP99 = p99Stat.ZScore(s.P99Ms);
            double zErr = errStat.ZScore(s.ErrorRate);
            double zSat = satStat.ZScore(s.Saturation);

            bool anomalous = false;

            if (zP99 >= 4.0 && s.P99Ms >= node.BaseP99Ms * 1.9)
            {
                anomalous = true;
                alerts.Add(NewAlert(s.Tick, s.ServiceId, AlertKind.LatencySpike,
                    zP99 >= 9.0 ? AlertSeverity.Critical : AlertSeverity.Warn,
                    s.P99Ms, p99Stat.Mean, zP99, traceId));
            }

            if (zErr >= 4.0 && s.ErrorRate >= Math.Max(0.025, node.BaseErrorRate * 5.0))
            {
                anomalous = true;
                alerts.Add(NewAlert(s.Tick, s.ServiceId, AlertKind.ErrorRateBurst,
                    s.ErrorRate >= 0.08 ? AlertSeverity.Critical : AlertSeverity.Warn,
                    s.ErrorRate, errStat.Mean, zErr, traceId));
            }

            if (zSat >= 3.8 && s.Saturation >= Math.Max(0.58, node.BaseSaturation + 0.18))
            {
                anomalous = true;
                alerts.Add(NewAlert(s.Tick, s.ServiceId, AlertKind.SaturationHigh,
                    s.Saturation >= 0.78 ? AlertSeverity.Critical : AlertSeverity.Warn,
                    s.Saturation, satStat.Mean, zSat, traceId));
            }

            if (s.QueueDepth >= 180)
            {
                anomalous = true;
                double qz = Math.Round(s.QueueDepth / 40.0, 2);
                alerts.Add(NewAlert(s.Tick, s.ServiceId, AlertKind.QueueBacklog,
                    s.QueueDepth >= 600 ? AlertSeverity.Critical : AlertSeverity.Warn,
                    s.QueueDepth, 15.0, qz, traceId));
            }

            // Only update rolling baselines on healthy samples
            if (!anomalous)
            {
                p99Stat.Push(s.P99Ms);
                errStat.Push(s.ErrorRate);
                satStat.Push(s.Saturation);
            }
        }

        return alerts;
    }

    private RawAlert NewAlert(int tick, string serviceId, AlertKind kind, AlertSeverity severity,
        double value, double baseline, double z, string traceId)
    {
        _alertSeq++;
        return new RawAlert(
            AlertId: $"al-{_alertSeq:D5}",
            Tick: tick,
            ServiceId: serviceId,
            Kind: kind,
            Severity: severity,
            MetricValue: Math.Round(value, 4),
            BaselineValue: Math.Round(baseline, 4),
            ZScore: Math.Round(z, 2),
            SampleTraceId: traceId);
    }

    private sealed class RollingStats
    {
        private readonly int _capacity;
        private readonly Queue<double> _values = new();
        private readonly double _minStd;

        public RollingStats(int capacity, double initialMean, double minStd)
        {
            _capacity = capacity;
            _minStd = minStd;
            for (int i = 0; i < 10; i++)
                _values.Enqueue(initialMean);
        }

        public double Mean => _values.Count == 0 ? 0.0 : _values.Average();

        public double StdDev
        {
            get
            {
                if (_values.Count < 2) return _minStd;
                double mean = Mean;
                double sumSq = 0;
                foreach (var v in _values)
                {
                    double d = v - mean;
                    sumSq += d * d;
                }
                return Math.Max(_minStd, Math.Sqrt(sumSq / (_values.Count - 1)));
            }
        }

        public double ZScore(double value) => (value - Mean) / StdDev;

        public void Push(double value)
        {
            _values.Enqueue(value);
            while (_values.Count > _capacity)
                _values.Dequeue();
        }
    }
}
