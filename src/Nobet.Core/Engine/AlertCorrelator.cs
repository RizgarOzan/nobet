using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Engine;

/// <summary>
/// Compresses raw multi-service alert storms into a single correlated incident using a sliding window,
/// tracks cumulative alert compression ratio, and closes incidents after sustained recovery.
/// </summary>
public sealed class AlertCorrelator
{
    private const int CorrelationWindowTicks = 20;
    private const int QuietTicksToResolve = 6;

    private readonly ServiceTopology _topology;
    private readonly RootCauseRanker _ranker;
    private readonly List<RawAlert> _windowAlerts = new();
    private readonly List<CorrelatedIncident> _history = new();

    private int _incidentSeq;
    private string? _activeIncidentId;
    private int _activeOpenedTick;
    private int _cumulativeRawAlerts;
    private int _quietTicks;
    private CorrelatedIncident? _currentIncident;

    public IReadOnlyList<CorrelatedIncident> History => _history;
    public CorrelatedIncident? ActiveIncident => _currentIncident;

    public AlertCorrelator(ServiceTopology topology)
    {
        _topology = topology;
        _ranker = new RootCauseRanker(topology);
    }

    public CorrelatedIncident? ProcessTick(int tick, IReadOnlyList<RawAlert> tickAlerts)
    {
        // Prune alerts older than the sliding correlation window
        _windowAlerts.RemoveAll(a => tick - a.Tick > CorrelationWindowTicks);

        if (tickAlerts.Count > 0)
        {
            _quietTicks = 0;
            if (_activeIncidentId == null)
            {
                _incidentSeq++;
                _activeIncidentId = $"INC-{_incidentSeq:D4}";
                _activeOpenedTick = tick;
                _cumulativeRawAlerts = 0;
            }

            _windowAlerts.AddRange(tickAlerts);
            _cumulativeRawAlerts += tickAlerts.Count;

            var candidates = _ranker.Rank(_windowAlerts);
            var affected = _windowAlerts
                .Select(a => a.ServiceId)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

            double compression = _cumulativeRawAlerts > 1
                ? Math.Round(1.0 - (1.0 / _cumulativeRawAlerts), 4)
                : 0.0;

            var (pmTr, pmEn, rbTr, rbEn) = EvidencePostmortem.Build(
                _topology,
                _activeIncidentId,
                _activeOpenedTick,
                tick,
                _cumulativeRawAlerts,
                _windowAlerts,
                candidates);

            _currentIncident = new CorrelatedIncident(
                IncidentId: _activeIncidentId,
                OpenedTick: _activeOpenedTick,
                UpdatedTick: tick,
                IsActive: true,
                RawAlertCount: _cumulativeRawAlerts,
                CompressionRatio: compression,
                AffectedServices: affected,
                Candidates: candidates,
                PrimaryRootCause: candidates.Count > 0 ? candidates[0].ServiceId : affected[0],
                PostmortemTr: pmTr,
                PostmortemEn: pmEn,
                RunbookTr: rbTr,
                RunbookEn: rbEn);
        }
        else if (_currentIncident != null)
        {
            _quietTicks++;
            if (_quietTicks >= QuietTicksToResolve)
            {
                var closed = _currentIncident with { IsActive = false, UpdatedTick = tick };
                _history.Add(closed);
                _currentIncident = null;
                _activeIncidentId = null;
                _windowAlerts.Clear();
                _cumulativeRawAlerts = 0;
            }
        }

        return _currentIncident;
    }
}
