using Nobet.Core.Telemetry;
using Nobet.Core.Topology;

namespace Nobet.Core.Engine;

/// <summary>
/// Graph-first causal root-cause ranker.
/// Combines four transparent, inspectable signals:
///   1. DirectAnomalyScore   - magnitude of the service's own z-scores and critical alerts
///   2. UpstreamPenalty      - strong penalty when a downstream dependency is already anomalous
///                             at the same time or earlier (distinguishes victims from roots)
///   3. DownstreamImpactScore- bonus when callers of this service are simultaneously degraded
///   4. TemporalLeadScore    - bonus for being the earliest anomalous node in the incident window
/// </summary>
public sealed class RootCauseRanker
{
    private readonly ServiceTopology _topology;

    public RootCauseRanker(ServiceTopology topology)
    {
        _topology = topology;
    }

    public IReadOnlyList<RootCauseCandidate> Rank(IReadOnlyList<RawAlert> windowAlerts)
    {
        if (windowAlerts.Count == 0)
            return [];

        var byService = windowAlerts
            .GroupBy(a => a.ServiceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var affectedSet = byService.Keys.ToHashSet(StringComparer.Ordinal);
        int earliestTickGlobal = windowAlerts.Min(a => a.Tick);
        int latestTickGlobal = windowAlerts.Max(a => a.Tick);
        double tickSpan = Math.Max(1.0, latestTickGlobal - earliestTickGlobal);

        // Per-service summary stats
        var firstTick = new Dictionary<string, int>(StringComparer.Ordinal);
        var directScore = new Dictionary<string, double>(StringComparer.Ordinal);

        foreach (var (svc, alerts) in byService)
        {
            firstTick[svc] = alerts.Min(a => a.Tick);
            double peakZ = alerts.Max(a => a.ZScore);
            double avgZ = alerts.Average(a => a.ZScore);
            int criticals = alerts.Count(a => a.Severity == AlertSeverity.Critical);
            int distinctKinds = alerts.Select(a => a.Kind).Distinct().Count();

            // Saturating transform so extreme single-metric spikes do not drown out graph topology
            double rawDirect = Math.Tanh(peakZ / 22.0) * 0.45
                             + Math.Tanh(avgZ / 14.0) * 0.25
                             + Math.Min(1.0, criticals / 6.0) * 0.15
                             + (distinctKinds / 4.0) * 0.15;
            directScore[svc] = rawDirect;
        }

        var rawCandidates = new List<(string Svc, double RawScore, double Direct, double UpPenalty, double DownImpact, double TempLead, List<RawAlert> Alerts)>();

        foreach (var (svc, alerts) in byService)
        {
            int myFirst = firstTick[svc];
            double myDirect = directScore[svc];

            // Temporal lead: 1.0 if earliest in window, decays rapidly if lagging behind
            double lag = myFirst - earliestTickGlobal;
            double tempLead = lag == 0 ? 1.0 : Math.Exp(-lag * 0.75);

            // Check downstream dependencies: if a dependency failed before or alongside me, I am likely a victim
            var deps = _topology.GetDependencies(svc);
            double upstreamPenalty = 0.0;
            foreach (var dep in deps)
            {
                if (!affectedSet.Contains(dep.To)) continue;
                int depFirst = firstTick[dep.To];
                double depDirect = directScore[dep.To];

                // Dependency broke before me, or broke at the same tick with comparable/stronger severity
                if (depFirst < myFirst)
                {
                    upstreamPenalty = Math.Max(upstreamPenalty, 0.85 * dep.Weight + 0.15 * depDirect);
                }
                else if (depFirst == myFirst)
                {
                    double ratio = depDirect / Math.Max(0.05, myDirect);
                    if (ratio >= 0.75)
                        upstreamPenalty = Math.Max(upstreamPenalty, 0.65 * dep.Weight * Math.Min(1.2, ratio));
                }
            }

            // Check upstream callers: if services that call me are also degraded after/with me, strong root evidence
            var callers = _topology.GetCallers(svc);
            double callerWeightTotal = callers.Sum(c => c.Weight);
            double affectedCallerWeight = 0.0;
            foreach (var caller in callers)
            {
                if (!affectedSet.Contains(caller.From)) continue;
                if (firstTick[caller.From] >= myFirst)
                    affectedCallerWeight += caller.Weight;
                else
                    affectedCallerWeight += caller.Weight * 0.35;
            }

            double downstreamImpact = callerWeightTotal > 0
                ? affectedCallerWeight / callerWeightTotal
                : 0.35; // Edge node has no upstream callers; neutral prior instead of 0

            // Check whether dependencies are healthy (clean-bottom bonus)
            bool allDepsHealthy = deps.All(d => !affectedSet.Contains(d.To));
            double cleanBottomBonus = allDepsHealthy ? 0.28 : 0.0;

            double combined = 0.30 * myDirect
                            + 0.32 * tempLead
                            + 0.24 * downstreamImpact
                            + cleanBottomBonus
                            - 0.62 * upstreamPenalty;

            rawCandidates.Add((svc, Math.Max(0.01, combined), myDirect, upstreamPenalty, downstreamImpact, tempLead, alerts));
        }

        // Softmax-style confidence calibration over Top candidates
        var ordered = rawCandidates
            .OrderByDescending(c => c.RawScore)
            .ThenBy(c => firstTick[c.Svc])
            .ThenBy(c => c.Svc, StringComparer.Ordinal)
            .Take(3)
            .ToList();

        double maxRaw = ordered[0].RawScore;
        var expScores = ordered.Select(c => Math.Exp((c.RawScore - maxRaw) * 4.5)).ToList();
        double sumExp = expScores.Sum();

        var results = new List<RootCauseCandidate>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++)
        {
            var c = ordered[i];
            double confidence = Math.Round(Math.Clamp(expScores[i] / sumExp, 0.01, 0.99), 3);
            var chain = _topology.BuildImpactChain(c.Svc, affectedSet);
            var alertIds = c.Alerts.OrderByDescending(a => a.ZScore).Take(6).Select(a => a.AlertId).ToList();
            var traceIds = c.Alerts.Select(a => a.SampleTraceId).Distinct(StringComparer.Ordinal).Take(4).ToList();

            results.Add(new RootCauseCandidate(
                ServiceId: c.Svc,
                Confidence: confidence,
                DirectAnomalyScore: Math.Round(c.Direct, 3),
                UpstreamPenalty: Math.Round(c.UpPenalty, 3),
                DownstreamImpactScore: Math.Round(c.DownImpact, 3),
                TemporalLeadScore: Math.Round(c.TempLead, 3),
                CausalPath: chain,
                SupportingAlertIds: alertIds,
                EvidenceTraceIds: traceIds));
        }

        return results;
    }
}
