using Nobet.Core.Benchmark;
using Nobet.Core.Engine;
using Nobet.Core.Simulation;
using Nobet.Core.Topology;
using Xunit;

namespace Nobet.Core.Tests;

public sealed class EngineTests
{
    [Fact]
    public void Simulation_Is_Bit_Identical_Across_Identical_Seeds()
    {
        var r1 = new NobetRuntime(seed: 1337);
        var r2 = new NobetRuntime(seed: 1337);

        r1.InjectScenario("db-lock-storm");
        r2.InjectScenario("db-lock-storm");

        for (int i = 0; i < 30; i++)
        {
            var s1 = r1.Step();
            var s2 = r2.Step();
            Assert.Equal(s1.StateHash, s2.StateHash);
            Assert.Equal(s1.TickAlerts.Count, s2.TickAlerts.Count);
            Assert.Equal(s1.ActiveIncident?.PrimaryRootCause, s2.ActiveIncident?.PrimaryRootCause);
        }
    }

    [Fact]
    public void Healthy_Baseline_Produces_Zero_False_Incidents()
    {
        var runtime = new NobetRuntime(seed: 99);
        for (int i = 0; i < 60; i++)
        {
            var snap = runtime.Step();
            Assert.Null(snap.ActiveIncident);
        }
    }

    [Theory]
    [InlineData("db-lock-storm", "pg-primary")]
    [InlineData("redis-stampede", "redis-cache")]
    [InlineData("dns-packet-loss", "edge-gateway")]
    [InlineData("billing-bad-deploy", "billing-api")]
    [InlineData("smsc-congestion", "smsc-router")]
    [InlineData("payment-outage", "payment-gw")]
    public void Quick_Chaos_Scenarios_Identify_Exact_Root_Cause_And_Compress_Alerts(string scenarioId, string expectedRoot)
    {
        var runtime = new NobetRuntime(seed: 42);
        var fault = runtime.InjectScenario(scenarioId);
        Assert.NotNull(fault);

        for (int i = 0; i < 20; i++)
            runtime.Step();

        var incident = runtime.Latest.ActiveIncident;
        Assert.NotNull(incident);
        Assert.Equal(expectedRoot, incident!.PrimaryRootCause);
        Assert.True(incident.RawAlertCount >= 10, $"Expected alert storm (>=10), got {incident.RawAlertCount}");
        Assert.True(incident.CompressionRatio >= 0.90, $"Expected >=90% compression, got {incident.CompressionRatio}");
        Assert.NotEmpty(incident.PostmortemTr);
        Assert.NotEmpty(incident.PostmortemEn);
        Assert.NotEmpty(incident.RunbookTr);
        Assert.NotEmpty(incident.Candidates[0].EvidenceTraceIds);
    }

    [Fact]
    public void Incident_Resolves_After_Healing()
    {
        var runtime = new NobetRuntime(seed: 42);
        runtime.InjectScenario("payment-outage");
        for (int i = 0; i < 12; i++) runtime.Step();
        Assert.NotNull(runtime.Latest.ActiveIncident);

        runtime.HealAll();
        for (int i = 0; i < 20; i++) runtime.Step();

        Assert.Null(runtime.Latest.ActiveIncident);
        Assert.Single(runtime.GetResolvedIncidents());
        Assert.False(runtime.GetResolvedIncidents()[0].IsActive);
    }

    [Fact]
    public void Ring_Buffer_Supports_Time_Travel_Lookup_And_Respects_Capacity()
    {
        var runtime = new NobetRuntime(seed: 7, historyCapacity: 40);
        for (int i = 0; i < 50; i++) runtime.Step();

        var hist = runtime.GetHistory(100);
        Assert.Equal(40, hist.Count);
        int oldest = hist[0].Tick;
        int newest = hist[^1].Tick;

        Assert.Null(runtime.GetSnapshotAt(oldest - 1));
        Assert.NotNull(runtime.GetSnapshotAt(oldest));
        Assert.Equal(newest, runtime.GetSnapshotAt(newest)!.Tick);
    }

    [Fact]
    public void Benchmark_30_Scenarios_Meets_High_Accuracy_Gate()
    {
        var summary = BenchmarkRunner.RunAll(seedsPerScenario: 3);
        Assert.Equal(30, summary.ScenariosCount);
        Assert.Equal(90, summary.TotalTrials);
        Assert.True(summary.Top1Accuracy >= 0.90, $"Expected Top-1 >= 90%, got {summary.Top1Accuracy * 100:0.1}%");
        Assert.True(summary.Top3Accuracy >= 0.97, $"Expected Top-3 >= 97%, got {summary.Top3Accuracy * 100:0.1}%");
        Assert.True(summary.MeanCompressionRatio >= 0.95, $"Expected compression >= 95%, got {summary.MeanCompressionRatio * 100:0.1}%");
    }

    [Fact]
    public void Prometheus_Metrics_Contain_Core_Series()
    {
        var runtime = new NobetRuntime(seed: 12);
        var text = runtime.FormatPrometheusMetrics();
        Assert.Contains("nobet_events_processed_total", text);
        Assert.Contains("nobet_service_p99_latency_ms{service=\"pg-primary\"}", text);
        Assert.Contains("nobet_active_incident_compression_ratio", text);
    }

    [Fact]
    public void Topology_Has_Ten_Services_And_Valid_Graph()
    {
        var topo = ServiceTopology.CreateTelecomCloudDefault();
        Assert.Equal(10, topo.Nodes.Count);
        Assert.True(topo.Edges.Count >= 14);
        Assert.Equal(30, ScenarioCatalog.All.Count);
    }
}
