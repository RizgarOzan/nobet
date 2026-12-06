using System.Diagnostics;
using Nobet.Core.Engine;
using Nobet.Core.Simulation;
using Nobet.Core.Topology;

namespace Nobet.Core.Benchmark;

public sealed record ScenarioTrialResult(
    string ScenarioId,
    string ExpectedRoot,
    int Seed,
    bool Detected,
    bool Top1Hit,
    bool Top3Hit,
    string? PredictedTop1,
    double Top1Confidence,
    int MttdTicks,
    int RawAlerts,
    double CompressionRatio);

public sealed record BenchmarkSummary(
    int ScenariosCount,
    int SeedsPerScenario,
    int TotalTrials,
    int Top1Hits,
    int Top3Hits,
    double Top1Accuracy,
    double Top3Accuracy,
    double MeanMttdTicks,
    double MeanCompressionRatio,
    long TotalRawAlerts,
    long TotalTelemetrySamples,
    double ElapsedSeconds,
    double EventsPerSecond,
    IReadOnlyList<ScenarioTrialResult> Trials);

/// <summary>
/// Evaluates the root-cause engine across all 30 injected fault scenarios and N deterministic seeds.
/// Measures Top-1 accuracy, Top-3 accuracy, MTTD (ticks from fault start to first detection),
/// alert compression ratio and raw telemetry throughput.
/// </summary>
public static class BenchmarkRunner
{
    public static BenchmarkSummary RunAll(int seedsPerScenario = 3, ulong baseSeed = 1000)
    {
        var topology = ServiceTopology.CreateTelecomCloudDefault();
        var trials = new List<ScenarioTrialResult>(ScenarioCatalog.All.Count * seedsPerScenario);
        long totalSamples = 0;
        long totalRawAlerts = 0;

        var sw = Stopwatch.StartNew();

        foreach (var scenario in ScenarioCatalog.All)
        {
            for (int s = 0; s < seedsPerScenario; s++)
            {
                ulong seed = baseSeed + (ulong)(s * 7919 + scenario.Id.GetHashCode(StringComparison.Ordinal) & 0xFFFF);
                var sim = new TelemetrySimulator(topology, seed);
                var detector = new AnomalyDetector(topology);
                var correlator = new AlertCorrelator(topology);

                const int warmupTicks = 20;
                const int observeTicks = 25;

                // Warm up healthy baseline
                for (int t = 0; t < warmupTicks; t++)
                {
                    var (m, e, tr, _) = sim.Step();
                    var al = detector.Evaluate(m, tr);
                    correlator.ProcessTick(sim.CurrentTick, al);
                    totalSamples += m.Count + e.Count + tr.Count;
                }

                // Inject the fault at tick warmupTicks + 1
                var fault = sim.InjectFault(scenario, warmupTicks + 1);
                int? firstDetectedTick = null;
                Telemetry.CorrelatedIncident? finalIncident = null;

                for (int t = 0; t < observeTicks; t++)
                {
                    var (m, e, tr, _) = sim.Step();
                    var al = detector.Evaluate(m, tr);
                    var inc = correlator.ProcessTick(sim.CurrentTick, al);
                    totalSamples += m.Count + e.Count + tr.Count;

                    if (inc != null)
                    {
                        firstDetectedTick ??= sim.CurrentTick;
                        finalIncident = inc;
                    }
                }

                bool detected = finalIncident != null && finalIncident.Candidates.Count > 0;
                string? top1 = detected ? finalIncident!.PrimaryRootCause : null;
                double top1Conf = detected ? finalIncident!.Candidates[0].Confidence : 0.0;
                bool top1Hit = string.Equals(top1, scenario.TargetServiceId, StringComparison.Ordinal);
                bool top3Hit = detected && finalIncident!.Candidates.Any(c => c.ServiceId == scenario.TargetServiceId);
                int mttd = firstDetectedTick.HasValue ? Math.Max(0, firstDetectedTick.Value - fault.StartTick) : observeTicks;
                int rawCount = finalIncident?.RawAlertCount ?? 0;
                double comp = finalIncident?.CompressionRatio ?? 0.0;
                totalRawAlerts += rawCount;

                trials.Add(new ScenarioTrialResult(
                    ScenarioId: scenario.Id,
                    ExpectedRoot: scenario.TargetServiceId,
                    Seed: s,
                    Detected: detected,
                    Top1Hit: top1Hit,
                    Top3Hit: top3Hit,
                    PredictedTop1: top1,
                    Top1Confidence: top1Conf,
                    MttdTicks: mttd,
                    RawAlerts: rawCount,
                    CompressionRatio: comp));
            }
        }

        sw.Stop();
        int totalTrials = trials.Count;
        int top1Hits = trials.Count(t => t.Top1Hit);
        int top3Hits = trials.Count(t => t.Top3Hit);
        double elapsed = Math.Max(0.001, sw.Elapsed.TotalSeconds);

        return new BenchmarkSummary(
            ScenariosCount: ScenarioCatalog.All.Count,
            SeedsPerScenario: seedsPerScenario,
            TotalTrials: totalTrials,
            Top1Hits: top1Hits,
            Top3Hits: top3Hits,
            Top1Accuracy: Math.Round((double)top1Hits / totalTrials, 4),
            Top3Accuracy: Math.Round((double)top3Hits / totalTrials, 4),
            MeanMttdTicks: Math.Round(trials.Average(t => t.MttdTicks), 2),
            MeanCompressionRatio: Math.Round(trials.Average(t => t.CompressionRatio), 4),
            TotalRawAlerts: totalRawAlerts,
            TotalTelemetrySamples: totalSamples,
            ElapsedSeconds: Math.Round(elapsed, 3),
            EventsPerSecond: Math.Round(totalSamples / elapsed, 0),
            Trials: trials);
    }
}
