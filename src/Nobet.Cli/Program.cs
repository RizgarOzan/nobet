using System.Globalization;
using System.Text.Json;
using Nobet.Core.Benchmark;
using Nobet.Core.Engine;
using Nobet.Core.Simulation;
using Nobet.Core.Topology;

if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
{
    PrintHelp();
    return 0;
}

string cmd = args[0].ToLowerInvariant();
switch (cmd)
{
    case "bench":
    {
        int seeds = 3;
        bool jsonOut = args.Contains("--json");
        for (int i = 1; i < args.Length - 1; i++)
        {
            if (args[i] == "--seeds" && int.TryParse(args[i + 1], out int parsed))
                seeds = Math.Clamp(parsed, 1, 20);
        }

        var summary = BenchmarkRunner.RunAll(seedsPerScenario: seeds);
        if (jsonOut)
        {
            Console.WriteLine(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
            return summary.Top1Accuracy >= 0.90 ? 0 : 1;
        }

        Console.WriteLine($"nobet benchmark — {summary.ScenariosCount} scenarios x {summary.SeedsPerScenario} seeds ({summary.TotalTrials} trials)");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Top-1 accuracy    : {summary.Top1Hits}/{summary.TotalTrials} ({summary.Top1Accuracy * 100.0:0.0}%)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Top-3 accuracy    : {summary.Top3Hits}/{summary.TotalTrials} ({summary.Top3Accuracy * 100.0:0.0}%)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Mean MTTD         : {summary.MeanMttdTicks:0.00} ticks"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Alert compression : {summary.MeanCompressionRatio * 100.0:0.0}% ({summary.TotalRawAlerts} raw alerts -> {summary.TotalTrials} incidents)"));
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"  Throughput        : {summary.EventsPerSecond:N0} telemetry samples/sec ({summary.ElapsedSeconds:0.000}s)"));

        var misses = summary.Trials.Where(t => !t.Top1Hit).ToList();
        if (misses.Count > 0)
        {
            Console.WriteLine("\nTop-1 misses:");
            foreach (var m in misses)
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  - {m.ScenarioId} (seed {m.Seed}): expected={m.ExpectedRoot}, predicted={m.PredictedTop1 ?? "none"} ({m.Top1Confidence * 100.0:0.0}%)"));
        }
        return summary.Top1Accuracy >= 0.90 ? 0 : 1;
    }

    case "scenarios":
    {
        Console.WriteLine($"{"ID",-24} {"TARGET",-16} {"FAULT",-26} {"QUICK"}");
        Console.WriteLine(new string('-', 76));
        foreach (var s in ScenarioCatalog.All)
            Console.WriteLine($"{s.Id,-24} {s.TargetServiceId,-16} {s.FaultKind,-26} {(s.IsQuickChaos ? "yes" : "-")}");
        return 0;
    }

    case "replay":
    {
        string scenarioId = args.Length > 1 ? args[1] : "db-lock-storm";
        var scenario = ScenarioCatalog.Find(scenarioId);
        if (scenario == null)
        {
            Console.Error.WriteLine($"Unknown scenario: {scenarioId}. Run 'nobet scenarios' for valid IDs.");
            return 2;
        }

        var runtime = new NobetRuntime(seed: 42);
        runtime.InjectScenario(scenario.Id);
        for (int i = 0; i < 20; i++)
            runtime.Step();

        var snap = runtime.Latest;
        var inc = snap.ActiveIncident;
        Console.WriteLine($"Scenario: {scenario.Id} (expected root: {scenario.TargetServiceId})");
        Console.WriteLine($"Tick: {snap.Tick} | StateHash: 0x{snap.StateHash:x16}");
        if (inc == null)
        {
            Console.WriteLine("No active incident detected.");
            return 1;
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Incident {inc.IncidentId}: {inc.RawAlertCount} raw alerts -> 1 incident ({inc.CompressionRatio * 100.0:0.0}% noise reduction)"));
        Console.WriteLine("Candidates:");
        foreach (var c in inc.Candidates)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  - {c.ServiceId,-16} conf={c.Confidence * 100.0:0.0}% direct={c.DirectAnomalyScore:0.00} lead={c.TemporalLeadScore:0.00} upPen={c.UpstreamPenalty:0.00} impact={c.DownstreamImpactScore:0.00}"));
        }
        Console.WriteLine("\nPostmortem (TR):\n  " + inc.PostmortemTr);
        Console.WriteLine("\nPostmortem (EN):\n  " + inc.PostmortemEn);
        return inc.PrimaryRootCause == scenario.TargetServiceId ? 0 : 1;
    }

    default:
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintHelp();
        return 2;
}

static void PrintHelp()
{
    Console.WriteLine("""
    nobet — telecom & cloud root-cause correlation CLI

    Commands:
      bench [--seeds N] [--json]   Run the 30-scenario root-cause benchmark
      scenarios                    List all 30 chaos scenarios
      replay <scenario-id>         Run a deterministic replay and print evidence postmortem
    """);
}
