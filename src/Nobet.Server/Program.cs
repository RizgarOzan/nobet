using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Channels;
using Nobet.Core.Benchmark;
using Nobet.Core.Engine;
using Nobet.Core.Simulation;
using Nobet.Core.Telemetry;

var builder = WebApplication.CreateBuilder(args);

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    Converters = { new JsonStringEnumConverter() }
};

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var runtime = new NobetRuntime(seed: 42);
var broker = new SnapshotBroadcaster();
BenchmarkSummary? cachedBenchmark = null;

builder.Services.AddSingleton(runtime);
builder.Services.AddSingleton(broker);
builder.Services.AddHostedService<SimulationTickerService>();

var app = builder.Build();

var activitySource = new ActivitySource("Nobet.Server", "1.0.0");

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/healthz", () => Results.Ok(new { status = "ok", tick = runtime.Latest.Tick }));
app.MapGet("/readyz", () => Results.Ok(new { status = "ready", services = runtime.Topology.Nodes.Count, tick = runtime.Latest.Tick }));

app.MapGet("/metrics", () => Results.Text(runtime.FormatPrometheusMetrics(), "text/plain; version=0.0.4; charset=utf-8"));

app.MapGet("/api/bootstrap", () => Results.Ok(new
{
    topology = new
    {
        nodes = runtime.Topology.Nodes,
        edges = runtime.Topology.Edges
    },
    scenarios = ScenarioCatalog.All,
    quickChaos = ScenarioCatalog.QuickChaos,
    paused = runtime.IsPaused,
    latest = runtime.Latest,
    history = runtime.GetHistory(120)
}));

app.MapGet("/api/history", (int? limit) =>
{
    int count = Math.Clamp(limit ?? 180, 1, NobetRuntime.DefaultHistoryCapacity);
    return Results.Ok(runtime.GetHistory(count));
});

app.MapGet("/api/snapshot/{tick:int}", (int tick) =>
{
    var snap = runtime.GetSnapshotAt(tick);
    return snap is null ? Results.NotFound(new { error = $"Tick {tick} is outside the ring buffer." }) : Results.Ok(snap);
});

app.MapPost("/api/chaos/{scenarioId}", (string scenarioId) =>
{
    using var span = activitySource.StartActivity("nobet.chaos.inject");
    span?.SetTag("nobet.scenario.id", scenarioId);
    var fault = runtime.InjectScenario(scenarioId);
    if (fault is null)
        return Results.NotFound(new { error = $"Unknown scenario '{scenarioId}'." });

    // Advance 2 ticks immediately so the user sees instant visual onset without waiting
    var s1 = runtime.Step();
    broker.Publish(s1);
    var s2 = runtime.Step();
    broker.Publish(s2);
    span?.SetTag("nobet.tick", s2.Tick);
    return Results.Ok(new { fault, latest = s2 });
});

app.MapPost("/api/heal", () =>
{
    runtime.HealAll();
    var snap = runtime.Step();
    broker.Publish(snap);
    return Results.Ok(new { status = "healed", latest = snap });
});

app.MapPost("/api/pause", (bool? paused) =>
{
    runtime.IsPaused = paused ?? !runtime.IsPaused;
    return Results.Ok(new { paused = runtime.IsPaused });
});

app.MapGet("/api/benchmark", () =>
{
    cachedBenchmark ??= BenchmarkRunner.RunAll(seedsPerScenario: 3);
    return Results.Ok(cachedBenchmark);
});

app.MapGet("/api/stream", async (HttpContext ctx, CancellationToken ct) =>
{
    ctx.Response.Headers.CacheControl = "no-cache";
    ctx.Response.Headers.ContentType = "text/event-stream";

    var (subId, reader) = broker.Subscribe();
    try
    {
        // Send current snapshot immediately on connect
        string initial = JsonSerializer.Serialize(runtime.Latest, jsonOptions);
        await ctx.Response.WriteAsync($"data: {initial}\n\n", ct);
        await ctx.Response.Body.FlushAsync(ct);

        await foreach (var snap in reader.ReadAllAsync(ct))
        {
            string payload = JsonSerializer.Serialize(snap, jsonOptions);
            await ctx.Response.WriteAsync($"data: {payload}\n\n", ct);
            await ctx.Response.Body.FlushAsync(ct);
        }
    }
    catch (OperationCanceledException)
    {
        // Client disconnected cleanly
    }
    finally
    {
        broker.Unsubscribe(subId);
    }
});

app.Run();

public sealed class SnapshotBroadcaster
{
    private readonly object _gate = new();
    private readonly Dictionary<Guid, Channel<TickSnapshot>> _subscribers = new();

    public (Guid Id, ChannelReader<TickSnapshot> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<TickSnapshot>(new BoundedChannelOptions(16)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });
        lock (_gate) _subscribers[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid id)
    {
        lock (_gate)
        {
            if (_subscribers.Remove(id, out var ch))
                ch.Writer.TryComplete();
        }
    }

    public void Publish(TickSnapshot snapshot)
    {
        lock (_gate)
        {
            foreach (var ch in _subscribers.Values)
                ch.Writer.TryWrite(snapshot);
        }
    }
}

public sealed class SimulationTickerService(NobetRuntime runtime, SnapshotBroadcaster broker) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (runtime.IsPaused) continue;
            var snap = runtime.Step();
            broker.Publish(snap);
        }
    }
}
